# usage: python tools/scripts/rib-spacing.py <wall residual png>...
import os
import sys
import numpy as np
from PIL import Image
from scipy import ndimage

LAG = int(os.environ.get("RIB_LAG", "16"))
WIN = int(os.environ.get("RIB_WIN", "40"))
FULL = float(os.environ.get("RIB_FULL", "0.9"))


def load(path):
    a = np.asarray(Image.open(path).convert("RGB")).astype(np.float64)
    bad = (a[..., 0] != a[..., 1]) | (a[..., 1] != a[..., 2])
    v = a[..., 0] - 128.0
    v[bad] = 0.0
    return v, (~bad).astype(np.float64)


def corr(v, m):
    n = v.shape[0]
    s = (2 * n, 2 * n)
    fv, fm = np.fft.fft2(v * m, s=s), np.fft.fft2(m, s=s)
    num = np.real(np.fft.ifft2(fv * np.conj(fv)))
    cnt = np.real(np.fft.ifft2(fm * np.conj(fm)))
    ac = np.where(cnt > 0.25 * n * n, num / np.maximum(cnt, 1.0), 0.0)
    ac = np.fft.fftshift(ac)
    c = n
    ac = ac[c - LAG:c + LAG + 1, c - LAG:c + LAG + 1]
    return ac / ac[LAG, LAG]


def peak(ac, cx, cy):
    prof = ndimage.map_coordinates(ac, [LAG + np.arange(LAG + 1) * cy, LAG + np.arange(LAG + 1) * cx], order=1)
    if not (prof < 0).any():
        return 0.0, 0
    z = int(np.argmax(prof < 0))
    k = z + int(np.argmax(prof[z:]))
    return float(prof[k]), k


def secondary(ac, w, mm):
    gy, gx = np.gradient(w)
    jxx, jyy, jxy = (gx * gx * mm).sum(), (gy * gy * mm).sum(), (gx * gy * mm).sum()
    ang = 0.5 * np.arctan2(2 * jxy, jxx - jyy)
    best = max(peak(ac, np.cos(a), np.sin(a)) for a in np.radians(np.arange(0, 180, 5)))
    coh = float(np.hypot(jxx - jyy, 2 * jxy) / max(jxx + jyy, 1e-9))
    return peak(ac, np.cos(ang), np.sin(ang))[0], coh, best[0], best[1]


def main():
    for path in sys.argv[1:]:
        v, m = load(path)
        if m.mean() < 0.5:
            print(f"{path}: wall mostly missing")
            continue
        n = v.shape[0]
        out = []
        for j in range(0, n - WIN + 1, WIN // 2):
            for i in range(0, n - WIN + 1, WIN // 2):
                mm = m[j:j + WIN, i:i + WIN]
                if mm.mean() < FULL:
                    continue
                w = v[j:j + WIN, i:i + WIN]
                w = (w - (w * mm).sum() / mm.sum()) * mm
                if (w * w).sum() <= 0:
                    continue
                out.append(secondary(corr(w, mm), w, mm))
        if not out:
            print(f"{path}: no windows")
            continue
        out = np.array(out)
        print(f"{path}: windows {len(out)}, spacing peak median {np.median(out[:, 0]):.2f} p75 {np.percentile(out[:, 0], 75):.2f}, one direction median {np.median(out[:, 1]):.2f} p75 {np.percentile(out[:, 1], 75):.2f}, any-direction peak median {np.median(out[:, 2]):.2f} at {np.median(out[:, 3]):.0f} m")


main()
