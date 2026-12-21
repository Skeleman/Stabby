import argparse
import os
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as ndi
from scipy.cluster.vq import kmeans2

PAIRS = [
    ("sandstone-face", "rock-sandstone"),
    ("granite-face", "rock-granite"),
    ("limestone-face", "rock-limestone"),
    ("basalt-face", "rock-basalt"),
    ("shale-face", "rock-shale"),
    ("dry-gravel", "ground-gravel"),
    ("cliff-scree", "ground-stone-debris"),
    ("meadow-soil", "ground-herb-floor"),
    ("meadow-soil", "ground-coat-grass"),
    ("dry-steppe", "ground-dry-grass"),
    ("tundra-grass", "ground-sedge-turf"),
    ("tundra-soil", "ground-silt"),
    ("lichen-moss", "ground-moss"),
    ("tundra-ground", "ground-lichen-mat"),
    ("forest-floor", "ground-leaf-litter"),
    ("needle-litter", "ground-needle-litter"),
    ("bare-soil", "ground-dry-earth"),
    ("bare-soil", "ground-forest-soil"),
    ("bare-soil", "ground-red-earth"),
    ("bare-soil", "ground-stony-soil"),
    ("bare-soil", "ground-coat-soil"),
    ("wet-mud", "ground-wet-loam"),
    ("wet-mud", "ground-peat-ground"),
    ("wet-mud", "ground-tidal-mud"),
    ("clay-pan", "ground-clay-pan"),
    ("sand", "ground-sand"),
    ("sand", "ground-coat-sand"),
    ("snow", "ground-snow"),
    ("snow", "ground-coat-snow"),
    ("desert-pavement", "ground-desert-pavement"),
    ("sphagnum", "ground-sphagnum"),
    ("volcanic-ash", "ground-volcanic-ash"),
    ("lava-scoria", "ground-weathered-lava"),
    ("lava-scoria", "ground-scoria"),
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


def tangent(prefix, px):
    n = load(prefix + "-normal.png", px) * 2 - 1
    fr = frame(prefix)
    if fr is not None:
        n = n @ fr.T
    n /= np.maximum(np.linalg.norm(n, axis=2, keepdims=True), 1e-6)
    return n


def bandpass(g, px, metres):
    ppc = px / (100.0 * metres)
    b = [ndi.gaussian_filter(g, s * ppc, mode="wrap") for s in (0.25, 1, 4, 16)]
    return [b[i] - b[i + 1] for i in range(3)]


def coherence(gx, gy):
    jxx, jyy, jxy = (gx * gx).sum(), (gy * gy).sum(), (gx * gy).sum()
    return float(np.sqrt((jxx - jyy) ** 2 + 4 * jxy * jxy) / max(jxx + jyy, 1e-12))


def valleys(c, d):
    return np.dstack([np.minimum(np.roll(c, (dy, dx), (0, 1)), np.roll(c, (-dy, -dx), (0, 1))) - c
                      for dy, dx in ((0, d), (d, 0), (d, d), (d, -d))])


def pattern(prefix, px, metres):
    alb = load(prefix + "-albedo.png", px)
    lum = alb @ LUM
    c = lum / max(lum.mean(), 1e-6)
    ab = bandpass(c, px, metres)
    n = tangent(prefix, px)
    bx, by = bandpass(n[..., 0], px, metres), bandpass(n[..., 1], px, metres)
    nb = [np.hypot(x, y) for x, y in zip(bx, by)]
    ne = [float(np.sqrt((v * v).mean())) for v in nb]
    m = {"a_fine": float(ab[0].std()), "a_mid": float(ab[1].std()), "a_coarse": float(ab[2].std()),
         "n_fine": ne[0], "n_mid": ne[1], "n_coarse": ne[2]}
    tot = max(sum(ne), 1e-9)
    m["n_share"] = (ne[0] / tot, ne[1] / tot, ne[2] / tot)
    m["n_band"] = ne
    t = n[..., :2] - n[..., :2].mean((0, 1))
    m["tilt"] = float(np.sqrt((t * t).sum(2).mean()))
    mid = ab[1] + ab[2]
    m["aniso_a"] = coherence(ndi.sobel(mid, 1, mode="wrap"), ndi.sobel(mid, 0, mode="wrap"))
    m["aniso_n"] = coherence(bx[1] + bx[2], by[1] + by[2])
    cs = ndi.gaussian_filter(c, 0.7, mode="wrap")
    d = max(1, int(round(0.6 * px / (100.0 * metres))))
    v = valleys(cs, d)
    hit = v > 0.07
    cnt = hit.sum(2)
    m["lines"] = float(((cnt >= 1) & (cnt <= 2) & (v.max(2) > 0.1)).mean())
    pits = 0
    for r in (d, 4 * d):
        mask = (valleys(cs, r) > 0.06).all(2)
        lab, k = ndi.label(mask)
        if k:
            pits += int((np.bincount(lab.ravel())[1:] >= 3).sum())
    m["pits"] = pits / (100.0 * metres * metres)
    rgb = alb / max(lum.mean(), 1e-6)
    o1, o2 = rgb[..., 0] - rgb[..., 1], 0.5 * (rgb[..., 0] + rgb[..., 1]) - rgb[..., 2]
    m["chroma"] = float(np.hypot(o1.std(), o2.std()))
    sub = rgb[:: max(1, px // 128), :: max(1, px // 128)].reshape(-1, 3)
    cen, lab = kmeans2(sub, 4, seed=7, minit="++")
    w = np.bincount(lab, minlength=4) / len(lab)
    m["clusters"] = float((w * np.linalg.norm(cen - sub.mean(0), axis=1)).sum())
    return m


PKEYS = ["a_fine", "a_mid", "a_coarse", "aniso_a", "aniso_n", "lines", "pits", "chroma", "clusters"]


def pdist(r, o):
    t = [abs(np.log(max(o[k], 1e-3) / max(r[k], 1e-3))) for k in PKEYS]
    t += [abs(np.log(max(a, 1e-3) / max(b, 1e-3))) for a, b in zip(o["n_share"], r["n_share"])]
    return float(np.mean(t))


def ptable(ref_dir, our_dir, px, metres):
    head = "| ref | " + " | ".join(PKEYS) + " | n fine/mid/coarse share | pattern dist |"
    rows = ["## Pattern", "", "Each cell: ref / ours.", "", head, "|" + "---|" * (len(PKEYS) + 3)]
    out = {}
    rel = ["## Relief", "", "Each cell: ref / ours. tilt: rms tangent normal tilt about the patch mean; bands as below.", "",
           "| ref | ours | tilt | n_fine | n_mid | n_coarse | tilt ratio |", "|---|---|---|---|---|---|---|"]
    for rid, oid in PAIRS:
        got = pick(our_dir, oid)
        if got is None:
            continue
        r, o = pattern(os.path.join(ref_dir, rid), px, metres), pattern(os.path.join(our_dir, got), px, metres)
        out[rid] = pdist(r, o)
        rel.append(f"| {rid} | {got} | {r['tilt']:.3f} / {o['tilt']:.3f} | " + " | ".join(f"{a:.3f} / {b:.3f}" for a, b in zip(r["n_band"], o["n_band"]))
                   + f" | {o['tilt'] / max(r['tilt'], 1e-6):.2f} |")
        sh = lambda s: "/".join(f"{x:.2f}" for x in s)
        rows.append(f"| {rid} | " + " | ".join(f"{r[k]:.3g} / {o[k]:.3g}" for k in PKEYS) + f" | {sh(r['n_share'])} / {sh(o['n_share'])} | {out[rid]:.2f} |")
    rows += ["", "a_*: luminance contrast band-pass rms at 0.25-1, 1-4, 4-16 cm. n share: normal band-pass energy split over the same bands (relief depth left out). "
             "aniso: orientation coherence of albedo (1-16 cm) and normals (0 isotropic, 1 one direction). lines: share of thin dark valley pixels (cracks, joints, laminae). "
             "pits: dark blobs per dm2 at 0.6 and 2.4 cm. chroma: opponent colour spread. clusters: weighted k-means(4) centre spread. "
             "pattern dist: mean |ln(ours/ref)| over all of them (0 = same).", ""]
    return "\n".join(rows + [""] + rel + [""]), out


def sheet(ref_dir, before_dir, after_dir, out_dir, cell=336):
    os.makedirs(out_dir, exist_ok=True)
    shared = {rid for rid, _ in PAIRS if sum(r == rid for r, _ in PAIRS) > 1}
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
        can.save(os.path.join(out_dir, (rid + "--" + oid if rid in shared else rid) + ".png"))


def main():
    ap = argparse.ArgumentParser(description="Compare exported terrain layers with reference textures per material: colour mean and spread, feature size, roughness, height correlations, and pattern character (band contrast, anisotropy, dark lines, pits, colour clusters); write a markdown table and optional reference/before/after sheets.")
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
    pm, _ = ptable(a.refs, a.ours, a.px, a.metres)
    md += "\n" + pm
    os.makedirs(os.path.dirname(a.out) or ".", exist_ok=True)
    with open(a.out, "w", newline="\n") as f:
        f.write(md)
    print(md)
    if a.before:
        sheet(a.refs, a.before, a.ours, a.sheets)
        print(f"sheets {a.sheets}")


if __name__ == "__main__":
    main()
