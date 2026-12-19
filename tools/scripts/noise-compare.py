import argparse
import numpy as np
from PIL import Image


def load(path, channels):
    a = np.asarray(Image.open(path).convert("RGB"), dtype=np.float64) / 255.0
    if channels == "grey":
        return a @ np.array([0.2126, 0.7152, 0.0722]), ["grey"]
    return a, ["r", "g", "b"]


def chans(a):
    return [a] if a.ndim == 2 else [a[..., c] for c in range(a.shape[2])]


def spectrum_slope(g, lo, hi):
    n = min(g.shape)
    g = g[:n, :n] - g[:n, :n].mean()
    w = np.hanning(n)
    p = np.abs(np.fft.fftshift(np.fft.fft2(g * np.outer(w, w)))) ** 2
    y, x = np.indices(p.shape) - n // 2
    r = np.hypot(x, y).astype(int)
    radial = np.bincount(r.ravel(), p.ravel()) / np.maximum(np.bincount(r.ravel()), 1)
    k = np.arange(len(radial))
    sel = (k >= max(1, int(lo * n))) & (k <= int(hi * n)) & (radial > 0)
    return np.polyfit(np.log(k[sel]), np.log(radial[sel]), 1)[0]


def hist_dist(a, b, bins):
    ha = np.histogram(a, bins, (0, 1))[0] / a.size
    hb = np.histogram(b, bins, (0, 1))[0] / b.size
    return 0.5 * np.abs(ha - hb).sum(), np.abs(np.cumsum(ha) - np.cumsum(hb)).sum() / bins


def side_by_side(paths, out, height):
    ims = [Image.open(p).convert("RGB") for p in paths]
    ims = [im.resize((max(1, round(im.width * height / im.height)), height), Image.LANCZOS) for im in ims]
    can = Image.new("RGB", (sum(im.width for im in ims) + 8 * (len(ims) - 1), height), (255, 255, 255))
    x = 0
    for im in ims:
        can.paste(im, (x, 0))
        x += im.width + 8
    can.save(out)


def main():
    ap = argparse.ArgumentParser(description="Compare a generated noise texture with a target image: per-channel mean and spread, histogram distance (total variation and 1D earth mover), radial power-spectrum slope, and a side-by-side PNG.")
    ap.add_argument("generated")
    ap.add_argument("target")
    ap.add_argument("--out", default="out/noise/compare.png")
    ap.add_argument("--channels", choices=["grey", "rgb"], default="grey")
    ap.add_argument("--bins", type=int, default=64)
    ap.add_argument("--band", type=float, nargs=2, default=[0.01, 0.25], metavar=("LO", "HI"), help="spectrum fit range as a fraction of the image size in cycles")
    ap.add_argument("--height", type=int, default=512)
    a = ap.parse_args()
    g, names = load(a.generated, a.channels)
    t, _ = load(a.target, a.channels)
    print(f"{'ch':5} {'gen mean':>9} {'gen sd':>8} {'tgt mean':>9} {'tgt sd':>8} {'hist tv':>8} {'hist emd':>9} {'gen slope':>10} {'tgt slope':>10}")
    for name, cg, ct in zip(names, chans(g), chans(t)):
        tv, emd = hist_dist(cg, ct, a.bins)
        print(f"{name:5} {cg.mean():9.4f} {cg.std():8.4f} {ct.mean():9.4f} {ct.std():8.4f} {tv:8.4f} {emd:9.4f} {spectrum_slope(cg, *a.band):10.3f} {spectrum_slope(ct, *a.band):10.3f}")
    side_by_side([a.generated, a.target], a.out, a.height)
    print(f"side-by-side {a.out}")


if __name__ == "__main__":
    main()
