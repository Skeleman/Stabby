import argparse
import os
import numpy as np
from PIL import Image, ImageDraw

PAIRS = [
    ("sandstone-face", "rock-sandstone"),
    ("granite-face", "rock-granite"),
    ("limestone-face", "rock-limestone"),
    ("basalt-face", "rock-basalt"),
    ("shale-face", "rock-shale"),
    ("river-gravel", "ground-gravel"),
    ("meadow-soil", "ground-herb-floor"),
    ("dry-steppe", "ground-dry-grass"),
    ("tundra-grass", "ground-sedge-turf"),
    ("tundra-soil", "ground-silt"),
    ("lichen-moss", "ground-moss"),
]
LUM = np.array([0.2126, 0.7152, 0.0722])


def load(path, px, grey=False):
    im = Image.open(path)
    if im.mode.startswith("I"):
        a = np.asarray(im, dtype=np.float64) / 65535.0
        im = Image.fromarray((a * 255).astype(np.uint8))
    im = im.convert("L" if grey else "RGB")
    if im.width != px:
        im = im.resize((px, px), Image.BOX)
    return np.asarray(im, dtype=np.float64) / 255.0


def radial(g):
    n = min(g.shape)
    g = g[:n, :n] - g[:n, :n].mean()
    w = np.hanning(n)
    p = np.abs(np.fft.fftshift(np.fft.fft2(g * np.outer(w, w)))) ** 2
    y, x = np.indices(p.shape) - n // 2
    r = np.hypot(x, y).astype(int)
    rad = np.bincount(r.ravel(), p.ravel()) / np.maximum(np.bincount(r.ravel()), 1)
    return rad[: n // 2]


def feature_cm(g, metres):
    rad = radial(g)
    k = np.arange(len(rad))
    sel = k >= 2
    kc = (rad[sel] * k[sel] ** 2).sum() / max((rad[sel] * k[sel]).sum(), 1e-12)
    return 100.0 * metres / kc


def slope(g):
    rad = radial(g)
    n = len(rad) * 2
    k = np.arange(len(rad))
    sel = (k >= max(1, int(0.01 * n))) & (k <= int(0.25 * n)) & (rad > 0)
    return np.polyfit(np.log(k[sel]), np.log(rad[sel]), 1)[0]


def emd(a, b, bins=64):
    ha = np.histogram(a, bins, (0, 1))[0] / a.size
    hb = np.histogram(b, bins, (0, 1))[0] / b.size
    return np.abs(np.cumsum(ha) - np.cumsum(hb)).sum() / bins


def corr(a, b):
    a = a.ravel() - a.mean()
    b = b.ravel() - b.mean()
    d = np.sqrt((a * a).sum() * (b * b).sum())
    return float((a * b).sum() / d) if d > 0 else 0.0


def stats(prefix, px, metres):
    alb = load(prefix + "-albedo.png", px)
    lum = alb @ LUM
    s = {"mean": alb.reshape(-1, 3).mean(0), "sd": alb.reshape(-1, 3).std(0), "lum": lum,
         "feat": feature_cm(lum, metres), "slope": slope(lum)}
    for k in ("roughness", "ao", "height"):
        p = prefix + "-" + k + ".png"
        s[k] = load(p, px, grey=True) if os.path.exists(p) else None
    h = s["height"]
    s["rough"] = (s["roughness"].mean(), s["roughness"].std()) if s["roughness"] is not None else (np.nan, np.nan)
    s["r_h"] = corr(s["roughness"], h) if h is not None and s["roughness"] is not None else np.nan
    s["ao_h"] = corr(s["ao"], h) if h is not None and s["ao"] is not None else np.nan
    s["l_h"] = corr(lum, h) if h is not None else np.nan
    return s


def score(r, o):
    return {"dcol": float(np.abs(r["mean"] - o["mean"]).mean()),
            "sdratio": float(o["sd"].mean() / max(r["sd"].mean(), 1e-6)),
            "featratio": o["feat"] / r["feat"],
            "lumemd": emd(o["lum"], r["lum"]),
            "drough": o["rough"][0] - r["rough"][0]}


def hexc(c):
    return "#" + "".join(f"{int(round(v * 255)):02x}" for v in np.clip(c, 0, 1))


def valid(prefix):
    if not os.path.exists(prefix + "-albedo.png"):
        return False
    a = load(prefix + "-albedo.png", 128)
    return (a[..., 2] > a[..., 0] + 0.08).mean() < 0.05


def pick(our_dir, oid):
    for tag in ("", "-2", "-3"):
        if valid(os.path.join(our_dir, oid + tag)):
            return oid + tag
    return None


def table(ref_dir, our_dir, px, metres, title):
    rows = [f"# {title}", "", f"ours: {our_dir}, refs: {ref_dir}, {px} px for {metres} m", "",
            "| ref | ours | ref mean | our mean | ref sd rgb | our sd rgb | ref feat cm | our feat cm | ref rough | our rough | ref r~h / ao~h / lum~h | our r~h / ao~h / lum~h | d colour | sd ratio | feat ratio | lum emd |",
            "|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|"]
    out = {}
    for rid, oid in PAIRS:
        got = pick(our_dir, oid)
        if got is None:
            rows.append(f"| {rid} | {oid} | missing |")
            continue
        oid = got
        rp, op = os.path.join(ref_dir, rid), os.path.join(our_dir, oid)
        r, o = stats(rp, px, metres), stats(op, px, metres)
        sc = score(r, o)
        out[rid] = sc
        f3 = lambda v: "/".join(f"{x:.3f}" for x in v)
        rows.append(f"| {rid} | {oid} | {hexc(r['mean'])} | {hexc(o['mean'])} | {f3(r['sd'])} | {f3(o['sd'])} | {r['feat']:.1f} | {o['feat']:.1f} | "
                    f"{r['rough'][0]:.2f}+-{r['rough'][1]:.2f} | {o['rough'][0]:.2f}+-{o['rough'][1]:.2f} | {r['r_h']:+.2f} / {r['ao_h']:+.2f} / {r['l_h']:+.2f} | "
                    f"{o['r_h']:+.2f} / {o['ao_h']:+.2f} / {o['l_h']:+.2f} | {sc['dcol']:.3f} | {sc['sdratio']:.2f} | {sc['featratio']:.2f} | {sc['lumemd']:.3f} |")
    rows += ["", "d colour: mean abs rgb difference. sd ratio: our spread over ref spread. feat: luminance spectral centroid wavelength. r~h, ao~h, lum~h: correlation with height.", ""]
    return "\n".join(rows), out


def frame(prefix):
    path = os.path.join(os.path.dirname(prefix), "frames.txt")
    if not os.path.exists(path):
        return None
    name = os.path.basename(prefix)
    for line in open(path, encoding="utf-8"):
        f = line.split()
        if f and f[0] == name:
            return np.array([float(x) for x in f[1:10]]).reshape(3, 3)
    return None


def lit(prefix, px):
    alb = load(prefix + "-albedo.png", px)
    n = load(prefix + "-normal.png", px) * 2 - 1
    fr = frame(prefix)
    if fr is not None:
        n = n @ fr.T
    n /= np.maximum(np.linalg.norm(n, axis=2, keepdims=True), 1e-6)
    l = np.array([-0.5, 0.5, 0.7])
    l /= np.linalg.norm(l)
    d = np.clip(n @ l, 0, 1)
    ao = load(prefix + "-ao.png", px, grey=True) if os.path.exists(prefix + "-ao.png") else 1.0
    c = alb * (0.25 + 0.9 * d[..., None]) * (ao[..., None] if np.ndim(ao) else 1.0)
    return Image.fromarray((np.clip(c, 0, 1) * 255).astype(np.uint8))


def sheet(ref_dir, before_dir, after_dir, out_dir, cell=336):
    os.makedirs(out_dir, exist_ok=True)
    for rid, oid in PAIRS:
        b, a = pick(before_dir, oid), pick(after_dir, oid)
        if b is None or a is None:
            continue
        srcs = [(os.path.join(ref_dir, rid), "reference"), (os.path.join(before_dir, b), "before"), (os.path.join(after_dir, a), "after")]
        can = Image.new("RGB", (3 * cell + 2 * 8, 2 * cell + 8 + 16), (255, 255, 255))
        dr = ImageDraw.Draw(can)
        for i, (p, label) in enumerate(srcs):
            x = i * (cell + 8)
            can.paste(Image.fromarray((load(p + "-albedo.png", cell) * 255).astype(np.uint8)), (x, 16))
            can.paste(lit(p, cell), (x, 16 + cell + 8))
            dr.text((x + 2, 2), f"{label} {rid if i == 0 else oid}", fill=(0, 0, 0))
        can.save(os.path.join(out_dir, rid + ".png"))


def main():
    ap = argparse.ArgumentParser(description="Compare exported terrain layers with reference textures per material: colour mean and spread, feature size, roughness, height correlations; write a markdown table and optional reference/before/after sheets.")
    ap.add_argument("ours", help="layer export dir (out/layers)")
    ap.add_argument("--refs", default="out/ref-targets")
    ap.add_argument("--px", type=int, default=512)
    ap.add_argument("--metres", type=float, default=1.0)
    ap.add_argument("--out", default="out/tex-match/table.md")
    ap.add_argument("--title", default="tex-match")
    ap.add_argument("--before", help="before layer dir; with it, write sheets comparing before and ours as after")
    ap.add_argument("--sheets", default="out/tex-match/sheets")
    a = ap.parse_args()
    md, sc = table(a.refs, a.ours, a.px, a.metres, a.title)
    os.makedirs(os.path.dirname(a.out) or ".", exist_ok=True)
    with open(a.out, "w", newline="\n") as f:
        f.write(md)
    print(md)
    if a.before:
        sheet(a.refs, a.before, a.ours, a.sheets)
        print(f"sheets {a.sheets}")


if __name__ == "__main__":
    main()
