import argparse
import ctypes
import json
import os
import sys
import time
import urllib.error
import urllib.parse
import urllib.request

MAP_NAMES = {
    "texture": "texture",
    "basecolor": "albedo",
    "normal": "normal",
    "height": "height",
    "roughness": "roughness",
    "ao": "ao",
}
DEFAULT_SEED = 20240601
TIMEOUT_S = 20 * 60


def free_ram_gb():
    if os.name == "nt":
        class Status(ctypes.Structure):
            _fields_ = [
                ("length", ctypes.c_ulong),
                ("load", ctypes.c_ulong),
                ("total_phys", ctypes.c_ulonglong),
                ("avail_phys", ctypes.c_ulonglong),
                ("total_page", ctypes.c_ulonglong),
                ("avail_page", ctypes.c_ulonglong),
                ("total_virtual", ctypes.c_ulonglong),
                ("avail_virtual", ctypes.c_ulonglong),
                ("avail_ext", ctypes.c_ulonglong),
            ]
        s = Status()
        s.length = ctypes.sizeof(Status)
        ctypes.windll.kernel32.GlobalMemoryStatusEx(ctypes.byref(s))
        return s.avail_phys / 2**30
    with open("/proc/meminfo") as f:
        for line in f:
            if line.startswith("MemAvailable:"):
                return int(line.split()[1]) / 2**20
    return float("inf")


def patch_workflow(base, entry, seed):
    wf = json.loads(json.dumps(base))
    changes = []
    pos = wf["positive"]["inputs"]
    pos["prompt"] = entry["prompt"]
    pos["width"] = 2048
    pos["height"] = 2048
    changes.append("positive: prompt, width=2048, height=2048")
    wf["ks"]["inputs"]["seed"] = seed
    changes.append("ks: seed=%d" % seed)
    saves = {}
    for nid, node in wf.items():
        prefix = node.get("inputs", {}).get("filename_prefix")
        if not isinstance(prefix, str):
            continue
        key = prefix.rsplit("-", 1)[-1]
        if key not in MAP_NAMES:
            raise SystemExit("unknown save map suffix %r on node %s" % (key, nid))
        node["inputs"]["filename_prefix"] = "stabby-ref/%s-%s" % (entry["id"], MAP_NAMES[key])
        saves[nid] = MAP_NAMES[key]
        changes.append("%s: filename_prefix=%s" % (nid, node["inputs"]["filename_prefix"]))
    return wf, saves, changes


def http_json(url, data=None):
    req = urllib.request.Request(url)
    if data is not None:
        req = urllib.request.Request(url, data=json.dumps(data).encode(), headers={"Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=60) as r:
        return json.loads(r.read())


def free_models(host):
    try:
        req = urllib.request.Request("http://%s/free" % host, data=json.dumps({"unload_models": True, "free_memory": True}).encode(), headers={"Content-Type": "application/json"})
        with urllib.request.urlopen(req, timeout=60) as r:
            r.read()
    except (urllib.error.URLError, OSError) as e:
        raise SystemExit("ComfyUI /free failed at %s (%s)" % (host, e))


def generate(host, wf, saves, out_dir, entry_id):
    base = "http://%s" % host
    try:
        reply = http_json(base + "/prompt", {"prompt": wf})
    except urllib.error.HTTPError as e:
        raise SystemExit("ComfyUI rejected the workflow: %s" % e.read().decode(errors="replace")[:2000])
    except (urllib.error.URLError, OSError) as e:
        raise SystemExit("ComfyUI is not reachable at %s (%s). Start it first." % (host, e))
    pid = reply["prompt_id"]
    deadline = time.time() + TIMEOUT_S
    while True:
        if time.time() > deadline:
            raise SystemExit("%s: timed out after 20 minutes" % entry_id)
        try:
            hist = http_json("%s/history/%s" % (base, pid))
        except (urllib.error.URLError, OSError) as e:
            raise SystemExit("lost connection to ComfyUI: %s" % e)
        item = hist.get(pid)
        if item and item.get("status", {}).get("completed", item.get("outputs")):
            break
        if item and item.get("status", {}).get("status_str") == "error":
            raise SystemExit("%s: ComfyUI reported an error" % entry_id)
        time.sleep(3)
    outputs = item["outputs"]
    for nid, name in saves.items():
        images = outputs.get(nid, {}).get("images", [])
        if not images:
            raise SystemExit("%s: no output from node %s (%s)" % (entry_id, nid, name))
        img = images[0]
        q = urllib.parse.urlencode({"filename": img["filename"], "subfolder": img.get("subfolder", ""), "type": img.get("type", "output")})
        with urllib.request.urlopen("%s/view?%s" % (base, q), timeout=120) as r:
            data = r.read()
        with open(os.path.join(out_dir, "%s-%s.png" % (entry_id, name)), "wb") as f:
            f.write(data)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--workflow", required=True)
    ap.add_argument("--prompts", required=True)
    ap.add_argument("--out", default="out/ref-targets")
    ap.add_argument("--host", default="127.0.0.1:8188")
    ap.add_argument("--only", nargs="+")
    ap.add_argument("--seed", type=int)
    ap.add_argument("--force", action="store_true")
    ap.add_argument("--min-free-gb", type=float, default=30.0)
    ap.add_argument("--dry-run", action="store_true")
    ap.add_argument("--free", action="store_true", help="POST /free to unload ComfyUI models before and after each item")
    a = ap.parse_args()

    with open(a.workflow, encoding="utf-8") as f:
        base = json.load(f)
    with open(a.prompts, encoding="utf-8") as f:
        entries = json.load(f)
    if a.only:
        entries = [e for e in entries if e["id"] in a.only]
        missing = set(a.only) - {e["id"] for e in entries}
        if missing:
            raise SystemExit("unknown ids: %s" % ", ".join(sorted(missing)))
    os.makedirs(a.out, exist_ok=True)

    for e in entries:
        seed = e.get("seed", a.seed if a.seed is not None else DEFAULT_SEED)
        wf, saves, changes = patch_workflow(base, e, seed)
        if a.dry_run:
            path = os.path.join(a.out, "%s-workflow.json" % e["id"])
            with open(path, "w", encoding="utf-8", newline="\n") as f:
                json.dump(wf, f, indent=1)
            print("\n".join(changes))
            print("wrote", path)
            return
        files = [os.path.join(a.out, "%s-%s.png" % (e["id"], n)) for n in saves.values()]
        if not a.force and all(os.path.exists(p) for p in files):
            print("%s: skipped, all maps exist" % e["id"])
            continue
        if a.free:
            free_models(a.host)
        free = free_ram_gb()
        print("%s: free RAM %.1f GB" % (e["id"], free))
        if free < a.min_free_gb:
            raise SystemExit("refusing to start: %.1f GB free, need %.1f (--min-free-gb)" % (free, a.min_free_gb))
        t = time.time()
        generate(a.host, wf, saves, a.out, e["id"])
        if a.free:
            free_models(a.host)
        print("%s: done in %.0f s" % (e["id"], time.time() - t))


if __name__ == "__main__":
    main()
