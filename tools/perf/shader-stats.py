import argparse
import ctypes
import os
import re
import struct
import sys
import time
from concurrent.futures import ThreadPoolExecutor

STAT_FIELDS = ["instr", "temps", "defs", "dcls", "float", "int", "uint", "static_flow", "dynamic_flow", "macro",
               "temp_arrays", "array_instr", "cut", "emit", "tex_normal", "tex_load", "tex_comp", "tex_bias", "tex_grad",
               "mov", "movc", "conv"]


def stats(blob):
    if blob[:4] != b"DXBC":
        at = blob.find(b"DXBC")
        if at < 0:
            raise ValueError("no DXBC container")
        blob = blob[at:]
    count = struct.unpack_from("<I", blob, 28)[0]
    for i in range(count):
        off = struct.unpack_from("<I", blob, 32 + 4 * i)[0]
        if blob[off:off + 4] == b"STAT":
            size = struct.unpack_from("<I", blob, off + 4)[0]
            vals = struct.unpack_from("<%dI" % min(size // 4, len(STAT_FIELDS)), blob, off + 8)
            s = dict(zip(STAT_FIELDS, vals))
            s["samples"] = s["tex_normal"] + s["tex_load"] + s["tex_comp"] + s["tex_bias"] + s["tex_grad"]
            s["flow"] = s["static_flow"] + s["dynamic_flow"]
            return s
    raise ValueError("no STAT chunk")


def disassemble(blob):
    out = ctypes.c_void_p()
    hr = ctypes.WinDLL("d3dcompiler_47.dll").D3DDisassemble(blob, ctypes.c_size_t(len(blob)), ctypes.c_uint(0), None, ctypes.byref(out))
    if hr != 0:
        raise RuntimeError("D3DDisassemble 0x%08x" % (hr & 0xffffffff))
    return read_blob(out).rstrip(b"\0").decode(errors="replace")


def indexed(asm):
    return [(int(n), int(c)) for n, c in re.findall(r"dcl_indexableTemp x\d+\[(\d+)\], (\d+)", asm)]


def read_blob(blob):
    vt = ctypes.cast(ctypes.cast(blob, ctypes.POINTER(ctypes.c_void_p))[0], ctypes.POINTER(ctypes.c_void_p))
    ptr = ctypes.WINFUNCTYPE(ctypes.c_void_p, ctypes.c_void_p)(vt[3])(blob)
    size = ctypes.WINFUNCTYPE(ctypes.c_size_t, ctypes.c_void_p)(vt[4])(blob)
    return ctypes.string_at(ptr, size)


def pin(src, name, value):
    decl = re.compile(r"^(\s*(?:uniform\s+)?float\s+)([^;()]*\b%s\b[^;()]*);" % re.escape(name), re.M)
    m = decl.search(src)
    if not m:
        raise ValueError("no float declaration of " + name)
    rest = [v.strip() for v in m.group(2).split(",") if v.strip() != name]
    keep = (m.group(1) + ", ".join(rest) + ";") if rest else ""
    return src[:m.start()] + keep + " static const float %s = %s;" % (name, value) + src[m.end():]


class Includes:
    def __init__(self, project, root, pins=()):
        self.project = project
        self.root = root
        self.pins = list(pins)
        cache = os.path.join(project, "Library", "PackageCache")
        self.packages = {d.split("@")[0]: os.path.join(cache, d) for d in os.listdir(cache)} if os.path.isdir(cache) else {}
        self.keep = []
        self.dirs = {}
        open_t = ctypes.WINFUNCTYPE(ctypes.c_long, ctypes.c_void_p, ctypes.c_int, ctypes.c_char_p, ctypes.c_void_p,
                                    ctypes.POINTER(ctypes.c_void_p), ctypes.POINTER(ctypes.c_uint))
        close_t = ctypes.WINFUNCTYPE(ctypes.c_long, ctypes.c_void_p, ctypes.c_void_p)
        self.fns = (open_t(self.open), close_t(lambda this, data: 0))
        self.vtable = (ctypes.c_void_p * 2)(*[ctypes.cast(f, ctypes.c_void_p) for f in self.fns])
        self.obj = ctypes.c_void_p(ctypes.addressof(self.vtable))

    def resolve(self, name, parent):
        if name.startswith("Packages/"):
            pkg, rest = name[9:].split("/", 1)
            return os.path.join(self.packages[pkg], rest)
        if name.startswith("Assets/"):
            return os.path.join(self.project, name)
        return os.path.join(self.dirs.get(parent, self.root), name)

    def open(self, this, kind, name, parent, data, size):
        try:
            path = os.path.normpath(self.resolve(name.decode(), parent))
            text = re.sub(rb"#define\s+(\w+)\(\s*\)", rb"#define \1_zero_arg", open(path, "rb").read().replace(b"#include_with_pragmas", b"#include"))
        except Exception as e:
            print("include failed", name, e, file=sys.stderr)
            return -2147467259
        for k, v in self.pins:
            if re.search(rb"\bfloat\b[^;()]*\b%s\b" % k.encode(), text):
                text = pin(text.decode(), k, v).encode()
        buf = ctypes.create_string_buffer(text, len(text))
        self.keep.append(buf)
        self.dirs[ctypes.addressof(buf)] = os.path.dirname(path)
        data[0] = ctypes.addressof(buf)
        size[0] = len(text)
        return 0


def shader_pass(path, index):
    text = open(path).read()
    bodies = re.findall(r"HLSLPROGRAM(.*?)ENDHLSL", text, re.S)
    return bodies[index].replace("#include_with_pragmas", "#include")


UNITY_DEFINES = [("SHADER_API_D3D11", "1"), ("SHADER_TARGET", "45"), ("UNITY_VERSION", "60005"), ("SHADER_STAGE_FRAGMENT", "1"),
                 ("UNITY_COMPILER_HLSL", "1"), ("UNITY_ENABLE_REFLECTION_BUFFERS", "1")]


def compile_ps(src, entry, target, includes=None, defines=()):
    d3d = ctypes.WinDLL("d3dcompiler_47.dll")
    code, errs = ctypes.c_void_p(), ctypes.c_void_p()
    data = src.encode()

    class Macro(ctypes.Structure):
        _fields_ = [("Name", ctypes.c_char_p), ("Definition", ctypes.c_char_p)]

    macros = (Macro * (len(defines) + 1))(*[Macro(k.encode(), v.encode()) for k, v in defines], Macro(None, None))
    inc = ctypes.byref(includes.obj) if includes else None
    hr = d3d.D3DCompile(data, ctypes.c_size_t(len(data)), b"pre.hlsl", macros, inc, entry.encode(), target.encode(),
                        ctypes.c_uint((1 << 15) | (1 << 12)), ctypes.c_uint(0), ctypes.byref(code), ctypes.byref(errs))

    if hr != 0:
        msg = read_blob(errs).decode(errors="replace") if errs.value else ""
        raise RuntimeError("D3DCompile 0x%08x %s" % (hr & 0xffffffff, msg[-2000:]))
    return read_blob(code)


def main():
    ap = argparse.ArgumentParser(description="DXBC stats of a pixel shader, optionally with uniforms pinned to constants so dead paths drop out")
    ap.add_argument("input", help=".shader (pass body compiled with Unity's D3D11 defines and includes from unity/), preprocessed .hlsl (ShaderCompileTime STABBY_SHADER_DUMP) or a .dxbc blob")
    ap.add_argument("--pass-index", type=int, default=0)
    ap.add_argument("--define", action="append", default=[], help="NAME=VALUE keyword or macro for every compile")
    ap.add_argument("--entry", default="frag")
    ap.add_argument("--target", default="ps_5_0")
    ap.add_argument("--pin", action="append", default=[], help="label:NAME=VALUE[,NAME=VALUE]; one compile per label")
    ap.add_argument("--variant", action="append", default=[], help="label:NAME[=VALUE][,NAME...]; one compile per label with these extra keywords")
    ap.add_argument("--asm", help="folder that receives label.asm, the disassembly of every compile")
    ap.add_argument("--jobs", type=int, default=4)
    a = ap.parse_args()
    raw = open(a.input, "rb").read()
    if not a.input.endswith((".hlsl", ".shader")):
        s = stats(raw)
        print("dxbc instr %(instr)d temps %(temps)d samples %(samples)d flow %(flow)d" % s)
        return
    project = root = None
    defines = [tuple((d + "=1").split("=")[:2]) for d in a.define]
    if a.input.endswith(".shader"):
        src = shader_pass(a.input, a.pass_index)
        project = os.path.abspath(a.input)
        while not os.path.isdir(os.path.join(project, "Assets")):
            project = os.path.dirname(project)
        root = os.path.dirname(os.path.abspath(a.input))
        defines = UNITY_DEFINES + defines
    else:
        src = raw.decode()
    runs = [("base", [], [])] + [(p.split(":", 1)[0], [kv.split("=", 1) for kv in p.split(":", 1)[1].split(",")], []) for p in a.pin]
    runs += [(p.split(":", 1)[0], [], [tuple((d + "=1").split("=")[:2]) for d in p.split(":", 1)[1].split(",")]) for p in a.variant]

    def one(run):
        label, pins, extra = run
        s = src
        includes = None
        if a.input.endswith(".shader"):
            includes = Includes(project, root, pins)
        else:
            for k, v in pins:
                s = pin(s, k, v)
        t = time.time()
        blob = compile_ps(s, a.entry, a.target, includes, defines + extra)
        asm = disassemble(blob)
        if a.asm:
            open(os.path.join(a.asm, label + ".asm"), "w", newline="\n").write(asm)
        return label, stats(blob), indexed(asm), time.time() - t

    base = None
    with ThreadPoolExecutor(a.jobs) as ex:
        for label, s, arrays, secs in ex.map(one, runs):
            base = base or s
            print("%-14s instr %6d (%+6d) temps %3d indexed %d (%d regs) samples %4d (%+4d) flow %4d (%+4d) compile %.0f s" % (
                label, s["instr"], s["instr"] - base["instr"], s["temps"], len(arrays), sum(n for n, _ in arrays), s["samples"], s["samples"] - base["samples"],
                s["flow"], s["flow"] - base["flow"], secs))
            sys.stdout.flush()


if __name__ == "__main__":
    main()
