import argparse
import os
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as ndi
from scipy.cluster.vq import kmeans2

PAIRS = [
    ("sandstone-face", "rock-sandstone", 1),
    ("granite-face", "rock-granite", 1),
    ("limestone-face", "rock-limestone", 1),
    ("basalt-face", "rock-basalt", 1),
    ("shale-face", "rock-shale", 1),
    ("dry-gravel", "ground-gravel", 1),
    ("cliff-scree", "ground-stone-debris", 1),
    ("meadow-soil", "ground-herb-floor", 1),
    ("meadow-soil", "ground-coat-grass", 1),
    ("dry-steppe", "ground-dry-grass", 1),
    ("tundra-grass", "ground-sedge-turf", 1),
    ("tundra-soil", "ground-silt", 1),
    ("lichen-moss", "ground-moss", 1),
    ("tundra-ground", "ground-lichen-mat", 1),
    ("forest-floor", "ground-leaf-litter", 1),
    ("needle-litter", "ground-needle-litter", 1),
    ("bare-soil", "ground-dry-earth", 1),
    ("bare-soil", "ground-forest-soil", 1),
    ("bare-soil", "ground-red-earth", 1),
    ("bare-soil", "ground-stony-soil", 1),
    ("bare-soil", "ground-coat-soil", 1),
    ("wet-mud", "ground-wet-loam", 1),
    ("wet-mud", "ground-peat-ground", 1),
    ("wet-mud", "ground-tidal-mud", 1),
    ("clay-pan", "ground-clay-pan", 1),
    ("sand", "ground-sand", 1),
    ("sand", "ground-coat-sand", 1),
    ("snow", "ground-snow", 1),
    ("snow", "ground-coat-snow", 1),
    ("desert-pavement", "ground-desert-pavement", 1),
    ("sphagnum", "ground-sphagnum", 1),
    ("volcanic-ash", "ground-volcanic-ash", 1),
    ("lava-scoria", "ground-weathered-lava", 1),
    ("lava-scoria", "ground-scoria", 1),
    ("sawn-planks", "object-sawn-plank", 1),
    ("hewn-beam-2", "object-hewn-timber", 0.5),
    ("charred-wood", "object-burnt-wood", 1),
    ("furrowed-bark", "object-oak-bark", 1),
    ("smooth-bark", "object-beech-bark", 1),
    ("scaly-bark", "object-spruce-bark", 1),
    ("straw-thatch-roof", "object-straw-thatch", 1),
    ("adobe-wall", "object-sun-mud", 1),
    ("lime-plaster-wall", "object-lime-plaster", 1),
    ("wrought-iron-plate", "object-wrought-iron", 0.3),
    ("wool-cloth", "object-undyed-cloth", 0.2),
    ("mossy-boulder", "object-mossy-stone", 1),
    ("mineral-crust", "surface-sinter-crust", 1),
    ("glacier-ice", "object-ice", 1),
    ("banded-agate", "object-agate-rust", 0.2),
    ("short-fur", "object-rufous-fur", 0.3),
    ("fieldstone-wall", "object-rough-masonry", 2),
    ("dressed-stone-wall", "object-dressed-masonry", 2),
    ("cobble-street", "surface-town-lane", 2),
    ("flagstone-paving", "surface-flagged-square", 2),
    ("dirt-road-surface", "surface-cart-road", 2),
]
LEFT_OUT = [
    ("weathered-wood", "dry-wood", "only on round sticks 11 to 18 cm thick, with the grain drawn around the stick, so there is no flat metre of it"),
    ("turf-roof", "roof-turf", "no roof of ours carries turf; our only turf is on the mounds of the ancient and fallen trees, where no flat metre is free of roots"),
    ("brick-paving", "none", "no street or floor surface of ours has bricks"),
    ("broad-leaf", "oak-leaf", "4 cm is only about 20 texels of our leaf picture"),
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
    return {"ref": r["mean"], "our": o["mean"], "rough": (r["rough"][0], o["rough"][0]), "dcol": float(np.abs(r["mean"] - o["mean"]).mean()),
            "sdratio": float(o["sd"].mean() / max(r["sd"].mean(), 1e-6)),
            "featratio": o["feat"] / r["feat"],
            "lumemd": emd(o["lum"], r["lum"]),
            "drough": o["rough"][0] - r["rough"][0]}


def hexc(c):
    return "#" + "".join(f"{int(round(v * 255)):02x}" for v in np.clip(c, 0, 1))


def valid(prefix):
    if not os.path.exists(prefix + "-albedo.png"):
        return False
    if os.path.basename(prefix).startswith("object-"):
        return True
    a = load(prefix + "-albedo.png", 128)
    return (a[..., 2] > a[..., 0] + 0.08).mean() < 0.05


def pick(our_dir, oid):
    for tag in ("", "-2", "-3"):
        if valid(os.path.join(our_dir, oid + tag)):
            return oid + tag
    return None


def shot(prefix):
    path = os.path.join(os.path.dirname(prefix), "frames.txt")
    for line in open(path, encoding="utf-8") if os.path.exists(path) else ():
        f = line.split()
        if f and f[0] == os.path.basename(prefix):
            return np.array([float(x) for x in f[1:10]]).reshape(3, 3), float(f[13]) if len(f) > 13 else None, " ".join(f[14:])
    return None, None, ""


def found(our_dir):
    have, gone = [], []
    for rid, oid, metres in PAIRS:
        got = pick(our_dir, oid)
        size = shot(os.path.join(our_dir, got))[1] if got else None
        if got and size in (None, metres):
            have += [(rid, got, metres)] + [(rid, n, metres) for n in (f"{oid}.{k}" for k in range(1, 10)) if shot(os.path.join(our_dir, n))[1] == metres]
        else:
            gone.append(oid + (f" ({size:g} m instead of {metres:g} m)" if got else ""))
    kinds = {oid.split("-")[0] for _, oid, _ in have}
    return have, [g for g in gone if g.split("-")[0] in kinds]


def table(ref_dir, our_dir, px, have):
    rows = ["## Layers", "",
            "| ref | ours | ref mean | our mean | ref sd rgb | our sd rgb | ref feat cm | our feat cm | ref rough | our rough | ref r~h / ao~h / lum~h | our r~h / ao~h / lum~h | d colour | sd ratio | feat ratio | lum emd |",
            "|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|"]
    out = {}
    for rid, oid, metres in have:
        rp, op = os.path.join(ref_dir, rid), os.path.join(our_dir, oid)
        r, o = stats(rp, px, metres), stats(op, px, metres)
        sc = score(r, o)
        out[rid, oid] = sc
        f3 = lambda v: "/".join(f"{x:.3f}" for x in v)
        rows.append(f"| {rid} | {oid} | {hexc(r['mean'])} | {hexc(o['mean'])} | {f3(r['sd'])} | {f3(o['sd'])} | {r['feat']:.1f} | {o['feat']:.1f} | "
                    f"{r['rough'][0]:.2f}+-{r['rough'][1]:.2f} | {o['rough'][0]:.2f}+-{o['rough'][1]:.2f} | {r['r_h']:+.2f} / {r['ao_h']:+.2f} / {r['l_h']:+.2f} | "
                    f"{o['r_h']:+.2f} / {o['ao_h']:+.2f} / {o['l_h']:+.2f} | {sc['dcol']:.3f} | {sc['sdratio']:.2f} | {sc['featratio']:.2f} | {sc['lumemd']:.3f} |")
    rows += ["", "d colour: mean abs rgb difference. sd ratio: our spread over ref spread. feat: luminance spectral centroid wavelength. r~h, ao~h, lum~h: correlation with height.", ""]
    return "\n".join(rows), out


def lit(prefix, px):
    alb = load(prefix + "-albedo.png", px)
    n = load(prefix + "-normal.png", px) * 2 - 1
    fr = shot(prefix)[0]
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
    fr = shot(prefix)[0]
    if fr is not None:
        n = n @ fr.T
    n /= np.maximum(np.linalg.norm(n, axis=2, keepdims=True), 1e-6)
    return n


def bandpass(g, px):
    b = [ndi.gaussian_filter(g, s * px / 100.0, mode="wrap") for s in (0.25, 1, 4, 16)]
    return [b[i] - b[i + 1] for i in range(3)]


def coherence(gx, gy):
    jxx, jyy, jxy = (gx * gx).sum(), (gy * gy).sum(), (gx * gy).sum()
    return float(np.sqrt((jxx - jyy) ** 2 + 4 * jxy * jxy) / max(jxx + jyy, 1e-12))


def valleys(c, d):
    return np.dstack([np.minimum(np.roll(c, (dy, dx), (0, 1)), np.roll(c, (-dy, -dx), (0, 1))) - c
                      for dy, dx in ((0, d), (d, 0), (d, d), (d, -d))])


def pattern(prefix, px):
    alb = load(prefix + "-albedo.png", px)
    lum = alb @ LUM
    c = lum / max(lum.mean(), 1e-6)
    ab = bandpass(c, px)
    n = tangent(prefix, px)
    bx, by = bandpass(n[..., 0], px), bandpass(n[..., 1], px)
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
    d = max(1, int(round(0.6 * px / 100.0)))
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
    m["pits"] = pits / 100.0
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


def ptable(ref_dir, our_dir, px, have):
    head = "| ref | ours | " + " | ".join(PKEYS) + " | n fine/mid/coarse share | pattern dist |"
    rows = ["## Pattern", "", "Each cell: ref / ours.", "", head, "|" + "---|" * (len(PKEYS) + 4)]
    out = {}
    rel = ["## Relief", "", "Each cell: ref / ours. tilt: rms tangent normal tilt about the patch mean; bands as below.", "",
           "| ref | ours | tilt | n_fine | n_mid | n_coarse | tilt ratio |", "|---|---|---|---|---|---|---|"]
    for rid, oid, _ in have:
        r, o = pattern(os.path.join(ref_dir, rid), px), pattern(os.path.join(our_dir, oid), px)
        out[rid, oid] = {"dist": pdist(r, o), "tiltratio": o["tilt"] / max(r["tilt"], 1e-6)}
        rel.append(f"| {rid} | {oid} | {r['tilt']:.3f} / {o['tilt']:.3f} | " + " | ".join(f"{a:.3f} / {b:.3f}" for a, b in zip(r["n_band"], o["n_band"]))
                   + f" | {out[rid, oid]['tiltratio']:.2f} |")
        sh = lambda s: "/".join(f"{x:.2f}" for x in s)
        rows.append(f"| {rid} | {oid} | " + " | ".join(f"{r[k]:.3g} / {o[k]:.3g}" for k in PKEYS) + f" | {sh(r['n_share'])} / {sh(o['n_share'])} | {out[rid, oid]['dist']:.2f} |")
    rows += ["", "a_*: luminance contrast band-pass rms at 0.25-1, 1-4, 4-16 hundredths of the patch side (cm at 1 m). n share: normal band-pass energy split over the same bands (relief depth left out). "
             "aniso: orientation coherence of albedo (1-16 hundredths) and normals (0 isotropic, 1 one direction). lines: share of thin dark valley pixels (cracks, joints, laminae). "
             "pits: dark blobs per hundredth of the patch at 0.6 and 2.4 hundredths of its side. chroma: opponent colour spread. clusters: weighted k-means(4) centre spread. "
             "pattern dist: mean |ln(ours/ref)| over all of them (0 = same).", ""]
    return "\n".join(rows + [""] + rel + [""]), out


OFF_COLOUR, OFF_GLOSS, OFF_TIMES, OFF_CAP = 0.06, 0.15, 1.6, 3.0


def judge(s):
    k = np.log(OFF_TIMES)
    t = {"colour": s["dcol"] / OFF_COLOUR, "gloss": s["drough"] / OFF_GLOSS, "pattern": s["dist"] / k}
    t.update({n: np.log(max(s[v], 1e-3)) / k for n, v in (("spread", "sdratio"), ("feature", "featratio"), ("relief", "tiltratio"))})
    d = s["our"] - s["ref"]
    tone = [w for v, w in ((d @ LUM / 0.04, "light"), (-d @ LUM / 0.04, "dark"), ((d[0] - d[2]) / 0.06, "warm"), ((d[2] - d[0]) / 0.06, "cold"), ((d[1] - (d[0] + d[2]) / 2) / 0.03, "green")) if v >= 1]
    say = [(t["colour"], "wrong colour" + (" (too " + ", too ".join(tone) + ")") * bool(tone))] if t["colour"] >= 1 else []
    for n, low, high in (("spread", "too uniform", "too patchy"), ("feature", "too fine", "too coarse"), ("relief", "too flat", "too bumpy"), ("gloss", "wrong gloss (too shiny)", "wrong gloss (too matt)")):
        if abs(t[n]) >= 1:
            say.append((abs(t[n]), low if t[n] < 0 else high))
    return float(np.nanmean([min(abs(v), OFF_CAP) for v in t.values()])), ", ".join(w for _, w in sorted(say, reverse=True)) or "close"


def worst(our_dir, have, gone, sc, px, title):
    draws = {}
    for rid, oid, metres in have:
        draws.setdefault((rid, oid.split(".")[0], metres), []).append(sc[rid, oid])
    offs = {p: [judge(s)[0] for s in d] for p, d in draws.items()}
    order = sorted(draws, key=lambda p: -np.mean(offs[p]))
    rows = [f"# {title}", "", f"{len(order)} pairs, each {px} px across one patch, worst first.", "",
            "| # | target | ours | side m | off | lowest to highest | what is off | colour target / ours | spread | feature | relief | roughness target / ours | pattern | sampled from |", "|" + "---|" * 14]
    for i, (rid, oid, metres) in enumerate(order):
        d = draws[rid, oid, metres]
        s = {k: np.mean([v[k] for v in d], axis=0) for k in d[0]}
        o = offs[rid, oid, metres]
        span = f"{min(o):.2f} to {max(o):.2f}" if len(o) > 1 else "one place"
        rough = "n/a" if np.isnan(s["drough"]) else f"{s['rough'][0]:.2f} / {s['rough'][1]:.2f}"
        rows.append(f"| {i + 1} | {rid} | {oid} | {metres:g} | {np.mean(o):.2f} | {span} | {judge(s)[1]} | {hexc(s['ref'])} / {hexc(s['our'])} | {s['sdratio']:.2f} | {s['featratio']:.2f} | {s['tiltratio']:.2f} | {rough} | {s['dist']:.2f} | {shot(os.path.join(our_dir, oid))[2]} |")
    rows += ["", f"off: mean of the six differences, where 1 is a mean rgb difference of {OFF_COLOUR}, a roughness difference of {OFF_GLOSS} or a factor of {OFF_TIMES} in the other columns; each counts at most {OFF_CAP:g}. "
             "A flat panel is drawn in several places with other seeds: its row is their mean, and pairs whose ranges overlap are ties. "
             "spread, feature, relief: ours over target for colour spread, feature size and normal tilt. Too coarse means larger features or no fine grain. pattern: see pattern dist below. "
             "The targets' normals and roughness are estimates, so relief and gloss are less sure than colour and feature size.", "", "## Left out", ""]
    rows += [f"- {rid} ({ours}): {why}" for rid, ours, why in LEFT_OUT]
    return "\n".join(rows + [f"- not in this export: {', '.join(gone)}"] * bool(gone) + ["", ""]), order


def board(ref_dir, our_dir, order, path, cell=240, across=3):
    wide, tall = 2 * cell + 16, cell + 24
    can = Image.new("RGB", (across * wide, -(-len(order) // across) * tall), (255, 255, 255))
    dr = ImageDraw.Draw(can)
    for i, (rid, oid, metres) in enumerate(order):
        x, y = i % across * wide, i // across * tall
        for p, label in ((os.path.join(ref_dir, rid), f"{i + 1}. {rid}, {metres:g} m"), (os.path.join(our_dir, oid), oid)):
            can.paste(lit(p, cell), (x, y + 16))
            dr.text((x + 2, y + 2), label, fill=(0, 0, 0))
            x += cell + 2
    can.save(path)


def sheet(ref_dir, before_dir, after_dir, out_dir, cell=336):
    os.makedirs(out_dir, exist_ok=True)
    shared = {rid for rid, _, _ in PAIRS if sum(r == rid for r, _, _ in PAIRS) > 1}
    for rid, oid, _ in PAIRS:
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
    ap = argparse.ArgumentParser(description="Compare exported material layers with reference textures per material: colour mean and spread, feature size, roughness, height correlations, and pattern character (band contrast, anisotropy, dark lines, pits, colour clusters); write a markdown table, worst pair first, an optional target and ours sheet, and optional reference/before/after sheets.")
    ap.add_argument("ours", help="layer export dir (out/layers)")
    ap.add_argument("--refs", default="out/ref-targets")
    ap.add_argument("--px", type=int, default=512)
    ap.add_argument("--out", default="out/tex-match/table.md")
    ap.add_argument("--title", default="tex-match")
    ap.add_argument("--sheet", help="png to write with target and ours side by side for every pair, worst first")
    ap.add_argument("--before", help="before layer dir; with it, write sheets comparing before and ours as after")
    ap.add_argument("--sheets", default="out/tex-match/sheets")
    a = ap.parse_args()
    have, gone = found(a.ours)
    layers, sc = table(a.refs, a.ours, a.px, have)
    shapes, pat = ptable(a.refs, a.ours, a.px, have)
    for k in sc:
        sc[k].update(pat[k])
    top, order = worst(a.ours, have, gone, sc, a.px, a.title)
    md = top + layers + "\n" + shapes
    os.makedirs(os.path.dirname(a.out) or ".", exist_ok=True)
    with open(a.out, "w", newline="\n") as f:
        f.write(md)
    print(md)
    if a.sheet:
        board(a.refs, a.ours, order, a.sheet)
    if a.before:
        sheet(a.refs, a.before, a.ours, a.sheets)
        print(f"sheets {a.sheets}")


if __name__ == "__main__":
    main()
