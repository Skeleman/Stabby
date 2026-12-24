# usage: python tools/scripts/lattice-score.py <relief .f32 or .npy>...
import os
import sys
import numpy as np
from scipy import ndimage

LAG = int(os.environ.get("LAT_LAG", "60"))
STEP = int(os.environ.get("LAT_STEP", "5"))
APART = float(os.environ.get("LAT_APART", "30"))
NEAR = int(os.environ.get("LAT_NEAR", "3"))
EDGE = os.environ.get("LAT_EDGE", "1") == "1"


def load(path):
    if path.endswith(".npy"):
        a = np.load(path).astype(np.float64)
    else:
        raw = np.fromfile(path, dtype="<f4")
        n = int(round(len(raw) ** 0.5))
        a = raw.reshape(n, n).astype(np.float64)
    m = np.isfinite(a).astype(np.float64)
    a = np.where(m > 0, a, 0.0)
    return a, m


def corr(v, m):
    n = v.shape[0]
    v = np.where(m > 0, v - (v * m).sum() / max(m.sum(), 1.0), 0.0)
    var = (v * v * m).sum() / max(m.sum(), 1.0)
    s = (2 * n, 2 * n)
    fv, fm = np.fft.fft2(v * m, s=s), np.fft.fft2(m, s=s)
    num = np.fft.fftshift(np.real(np.fft.ifft2(fv * np.conj(fv))))
    cnt = np.fft.fftshift(np.real(np.fft.ifft2(fm * np.conj(fm))))
    c = n
    num, cnt = num[c - LAG:c + LAG + 1, c - LAG:c + LAG + 1], cnt[c - LAG:c + LAG + 1, c - LAG:c + LAG + 1]
    ok = cnt > 0.2 * m.sum()
    return np.where(ok, num / np.maximum(cnt, 1.0) / max(var, 1e-12), 0.0), ok


def profiles(r, ok):
    y, x = np.mgrid[-LAG:LAG + 1, -LAG:LAG + 1]
    out = []
    for deg in range(0, 180, STEP):
        a = np.radians(deg)
        s = np.rint(np.abs(-x * np.sin(a) + y * np.cos(a))).astype(int)
        g = np.full(LAG + 1, np.nan)
        for k in range(LAG + 1):
            sel = ok & (s == k)
            if sel.any():
                g[k] = r[sel].mean()
        best, at, low = 0.0, 0, g[0]
        for k in range(1, LAG + 1):
            if np.isnan(g[k]):
                break
            low = min(low, g[k])
            if k >= NEAR and g[k] - low > best:
                best, at = g[k] - low, k
        out.append((deg, best, at))
    return out


def edges(v, m):
    v = ndimage.gaussian_filter(v, 1.0)
    g = np.hypot(ndimage.sobel(v, 0), ndimage.sobel(v, 1))
    return g, ndimage.binary_erosion(m > 0, iterations=2).astype(np.float64)


def score(v, m):
    if EDGE:
        v, m = edges(v, m)
    r, ok = corr(v, m)
    p = profiles(r, ok)
    d1, p1, t1 = max(p, key=lambda q: q[1])
    rest = [q for q in p if min(abs(q[0] - d1), 180 - abs(q[0] - d1)) >= APART]
    d2, p2, t2 = max(rest, key=lambda q: q[1])
    return min(p1, p2), (d1, p1, t1), (d2, p2, t2)


if __name__ == "__main__":
    for path in sys.argv[1:]:
        s, a, b = score(*load(path))
        print(f"{os.path.basename(path)}: lattice {s:.3f}  first {a[1]:.3f} at {a[0]} deg, {a[2]} m  second {b[1]:.3f} at {b[0]} deg, {b[2]} m")
