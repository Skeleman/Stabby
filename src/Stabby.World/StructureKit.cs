using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const float ArrisM = 0.07f, FlushInsetM = 0.004f;
        public const int Stone = 0, Timber = 1, Plank = 2, Plaster = 3, Thatch = 4, Iron = 5, Cloth = 6, Fungus = 8, Turf = 9, Soil = 11, Petrified = 12, Adobe = 14, Glass = 15;
        const float PaneM = 0.03f, FillM = 0.05f;
        const int GX = 0, GV = 1, GZ = 2;
        internal const int RoundLog = 1, RoundDisc = 2, RoundStem = 3, RoundDome = 4, RoundTube = 5, RoundBroken = 6, RoundSnag = 7, RoundScorch = 8, RoundPane = 9, RoundSheet = 10, RoundRing = 11, HalfRound = 3;
        const float RingInner = 0.713f;
        static readonly float[] DomeR = { 1f, 0.93f, 0.74f, 0.43f }, DomeY = { -0.8f, -0.15f, 0.42f, 0.84f };
        static readonly float[] DomeLowR = { 1f, 0.8f }, DomeLowY = { -0.8f, 0.3f };

        static readonly float[] UnitBox = MakeUnitBox();
        static readonly int[] UnitBoxIdx = MakeUnitBoxIdx();

        static float[] Arrised(in StructurePiece p, StructurePiece[] all, int tier, out int[] idx, float least = 0)
        {
            idx = null;
            if (tier >= Tiers - 1 || p.Coursed || p.R != 0 || p.Unit <= 0) return null;
            float hx = 0.5f * p.Sx, hy = 0.5f * p.Sy, hz = 0.5f * p.Sz;
            float r = ArrisR(p);
            if (r <= 0) return null;
            if (!Eased(p, all, tier, r, out bool nx, out bool px, out bool nz, out bool pz, out bool top)) return null;
            float fi = Stucco(p) ? 0 : FlushInsetM * p.Unit;
            float[] sc = new float[3], of = new float[3], fl = { nx ? fi : 0, 0, nz ? fi : 0 }, fh = { px ? fi : 0, top ? fi : 0, pz ? fi : 0 };
            int steps = tier > 0 && least > 0 ? 1 : (tier == 0 ? 2 : 1) * (p.Arris > 2 * ArrisM ? 2 : 1);
            var gx = ArrisGrid(hx, nx ? r : 0, px ? r : 0, steps);
            var gy = ArrisGrid(hy, 0, top ? r : 0, steps);
            var gz = ArrisGrid(hz, nz ? r : 0, pz ? r : 0, steps);
            float[] lo = { -hx + (nx ? r : 0), -hy, -hz + (nz ? r : 0) }, hi = { hx - (px ? r : 0), hy - (top ? r : 0), hz - (pz ? r : 0) }, h = { hx, hy, hz };
            var g = new[] { gx, gy, gz };
            for (int k = 0; k < 3; k++) { sc[k] = 1 - (fl[k] + fh[k]) / (2 * h[k]); of[k] = (fl[k] - fh[k]) / (2 * h[k]); }
            var pos = new List<float>();
            var ind = new List<int>();
            var weld = new Dictionary<long, int>();
            var q = new float[3];
            for (int f = 0; f < 6; f++)
            {
                int ax = f >> 1, ua = (ax + 1) % 3, va = (ax + 2) % 3;
                float sg = (f & 1) == 0 ? 1 : -1;
                bool bottom = ax == 1 && sg < 0, soft = sg > 0 ? hi[ax] < h[ax] : lo[ax] > -h[ax];
                var gu = g[ua]; var gv = g[va];
                var vid = new int[gu.Length * gv.Length];
                for (int i = 0; i < gu.Length; i++)
                    for (int j = 0; j < gv.Length; j++)
                    {
                        q[ax] = sg * h[ax]; q[ua] = gu[i]; q[va] = gv[j];
                        float dx, dl = 0;
                        var c = new float[3];
                        for (int k = 0; k < 3; k++) { c[k] = Math.Max(lo[k], Math.Min(hi[k], q[k])); dx = q[k] - c[k]; dl += dx * dx; }
                        dl = (float)Math.Sqrt(dl);
                        if (dl > 1e-7f) for (int k = 0; k < 3; k++) q[k] = c[k] + (q[k] - c[k]) * (r / dl);
                        float ux = q[0] / hx, uy = q[1] / hy, uz = q[2] / hz;
                        long key = ((long)Math.Round(ux * 20000) + 40000) * 6400000000L + ((long)Math.Round(uy * 20000) + 40000) * 80000L + ((long)Math.Round(uz * 20000) + 40000);
                        if (!soft) key ^= (long)(f + 1) << 56;
                        if (bottom || !weld.TryGetValue(key, out int id))
                        {
                            id = pos.Count / 3;
                            pos.Add(ux * sc[0] + of[0]); pos.Add(uy * sc[1] + of[1]); pos.Add(uz * sc[2] + of[2]);
                            if (!bottom) weld[key] = id;
                        }
                        vid[i * gv.Length + j] = id;
                    }
                for (int i = 0; i + 1 < gu.Length; i++)
                    for (int j = 0; j + 1 < gv.Length; j++)
                    {
                        int a = vid[i * gv.Length + j], b = vid[(i + 1) * gv.Length + j], cc = vid[(i + 1) * gv.Length + j + 1], d = vid[i * gv.Length + j + 1];
                        if (sg > 0) { ArrisTri(ind, pos, a, b, cc); ArrisTri(ind, pos, a, cc, d); }
                        else { ArrisTri(ind, pos, a, cc, b); ArrisTri(ind, pos, a, d, cc); }
                    }
            }
            idx = ind.ToArray();
            return pos.ToArray();
        }

        static bool Eased(in StructurePiece p, StructurePiece[] all, int tier, float r, out bool nx, out bool px, out bool nz, out bool pz, out bool top)
        {
            if (!Stucco(p)) return Flush(p, all, tier, out nx, out px, out nz, out pz, out top);
            nx = Open(p, all, tier, -1, 0, 0, r); px = Open(p, all, tier, 1, 0, 0, r); nz = Open(p, all, tier, 0, 0, -1, r); pz = Open(p, all, tier, 0, 0, 1, r); top = Open(p, all, tier, 0, 1, 0, r);
            return nx || px || nz || pz || top;
        }

        static void ArrisTri(List<int> ind, List<float> pos, int a, int b, int c)
        {
            if (a == b || b == c || a == c) return;
            ind.Add(a); ind.Add(b); ind.Add(c);
        }

        static float[] ArrisGrid(float h, float rlo, float rhi, int steps)
        {
            var g = new List<float> { -h };
            if (rlo > 0) { for (int s = 1; s < steps; s++) g.Add(-h + rlo * (1 - (float)Math.Tan(Math.PI / 4 * s / steps))); g.Add(-h + rlo); }
            if (rhi > 0) { g.Add(h - rhi); for (int s = steps - 1; s >= 1; s--) g.Add(h - rhi * (1 - (float)Math.Tan(Math.PI / 4 * s / steps))); }
            g.Add(h);
            return g.ToArray();
        }

        static bool Stucco(in StructurePiece p) => !p.Coursed && p.R == 0 && p.Unit > 0 && (p.M == Plaster || p.M == Adobe);

        static float ArrisR(in StructurePiece p) => Math.Min((p.Arris > 0 ? p.Arris : ArrisM) * p.Unit, 0.45f * Math.Min(Math.Min(p.Sx, p.Sz), p.Sy));

        static bool Flush(in StructurePiece q, StructurePiece[] all, int tier, out bool nx, out bool px, out bool nz, out bool pz, out bool top)
        {
            var f = new bool[6];
            float qx = 0.5f * q.Sx, qz = 0.5f * q.Sz, qreach = qx + qz + 0.5f * q.Sy * (Math.Abs(q.L) + Math.Abs(q.B));
            float[] qa = { q.C, 0, q.S, 0, 1, 0, -q.S, 0, q.C };
            var v = new float[3];
            for (int at = 0; at < all.Length; at++)
            {
                ref readonly var o = ref all[at];
                if (o.Key == q.Key || tier < o.Lo || tier > o.Hi || !Stucco(o)) continue;
                float r = ArrisR(o), ox = 0.5f * o.Sx, oy = 0.5f * o.Sy, oz = 0.5f * o.Sz, e = 2e-3f * o.Unit;
                float reach = qreach + ox + oz + oy * (Math.Abs(o.L) + Math.Abs(o.B));
                if (r <= 0 || Math.Abs(q.X - o.X) > reach || Math.Abs(q.Z - o.Z) > reach || q.Y > o.Y + o.Sy + e || q.Y + q.Sy < o.Y - e) continue;
                float[] lo = null, hi = null, oh = { ox, oy, oz }, oa = { o.C, 0, o.S, 0, 1, 0, -o.S, 0, o.C };
                for (int c = 0; c < 8; c++)
                {
                    float cx = ((c & 1) == 0 ? -qx : qx), cy = (c & 2) == 0 ? 0 : q.Sy, cz = ((c & 4) == 0 ? -qz : qz), dy = cy - 0.5f * q.Sy;
                    float lx = cx + q.L * dy, lz = cz + q.B * dy;
                    float wx = q.X + q.C * lx - q.S * lz - o.X, wz = q.Z + q.S * lx + q.C * lz - o.Z;
                    v[1] = q.Y + cy - o.Y - oy;
                    v[0] = o.C * wx + o.S * wz - o.L * v[1];
                    v[2] = o.C * wz - o.S * wx - o.B * v[1];
                    if (Math.Abs(v[0]) > ox + e || Math.Abs(v[1]) > oy + e || Math.Abs(v[2]) > oz + e) continue;
                    if (lo == null)
                    {
                        bool onx = Open(o, all, tier, -1, 0, 0, r), opx = Open(o, all, tier, 1, 0, 0, r), onz = Open(o, all, tier, 0, 0, -1, r), opz = Open(o, all, tier, 0, 0, 1, r), otop = Open(o, all, tier, 0, 1, 0, r);
                        lo = new[] { -ox + (onx ? r : 0), -oy, -oz + (onz ? r : 0) };
                        hi = new[] { ox - (opx ? r : 0), oy - (otop ? r : 0), oz - (opz ? r : 0) };
                    }
                    float d2 = 0;
                    for (int k = 0; k < 3; k++) { float d = v[k] - Math.Max(lo[k], Math.Min(hi[k], v[k])); d2 += d * d; }
                    if (d2 <= (r + e) * (r + e)) continue;
                    for (int k = 0; k < 3; k++)
                    {
                        if (v[k] >= lo[k] - e && v[k] <= hi[k] + e) continue;
                        float sg = v[k] > 0 ? 1 : -1;
                        int best = 0; float bd = 0;
                        for (int j = 0; j < 3; j++)
                        {
                            float d = sg * (oa[3 * k] * qa[3 * j] + oa[3 * k + 1] * qa[3 * j + 1] + oa[3 * k + 2] * qa[3 * j + 2]);
                            if (Math.Abs(d) > Math.Abs(bd)) { bd = d; best = j; }
                        }
                        bool pos = bd > 0, corner = (c & (1 << best)) != 0;
                        if (pos == corner && !(best == 1 && !pos)) f[2 * best + (pos ? 1 : 0)] = true;
                    }
                }
            }
            nx = f[0]; px = f[1]; top = f[3]; nz = f[4]; pz = f[5];
            return ((nx || px) && (nz || pz)) || (top && (nx || px || nz || pz));
        }

        static bool Open(in StructurePiece p, StructurePiece[] all, int tier, int fx, int fy, int fz, float r)
        {
            float hx = 0.5f * p.Sx, hz = 0.5f * p.Sz, e = 0.6f * r;
            for (int sa = -1; sa <= 1; sa++)
                for (int sb = -1; sb <= 1; sb += 2)
                {
                    float lx, ly, lz;
                    if (fy != 0) { lx = sa * (hx - r); lz = sb * (hz - r); ly = p.Sy + e; }
                    else
                    {
                        ly = p.Sy * (sb < 0 ? 0.3f : 0.8f);
                        float t = sa * (fx != 0 ? hz - r : hx - r);
                        lx = fx != 0 ? fx * (hx + e) : t;
                        lz = fz != 0 ? fz * (hz + e) : t;
                    }
                    float dy = ly - 0.5f * p.Sy, x = lx + p.L * dy, z = lz + p.B * dy;
                    float wx = p.X + p.C * x - p.S * z, wy = p.Y + ly, wz = p.Z + p.S * x + p.C * z;
                    for (int at = 0; at < all.Length; at++)
                    {
                        ref readonly var o = ref all[at];
                        if (o.Key != p.Key && tier >= o.Lo && tier <= o.Hi && Inside(in o, wx, wy, wz)) return false;
                    }
                }
            return true;
        }

        static float[] MakeUnitBox()
        {
            var u = new float[72];
            float[] cu = { -1, 1, 1, -1 }, cv = { -1, -1, 1, 1 };
            for (int f = 0; f < 6; f++)
            {
                int ax = f >> 1, ua = (ax + 1) % 3, va = (ax + 2) % 3;
                float sg = (f & 1) == 0 ? 1 : -1;
                for (int k = 0; k < 4; k++)
                {
                    int c = sg > 0 ? k : 3 - k, o = (f * 4 + k) * 3;
                    u[o + ax] = sg; u[o + ua] = cu[c]; u[o + va] = cv[c];
                }
            }
            return u;
        }

        static void RoundDir(int i, int n, out float c, out float s)
        {
            int k = i * 32 / n, h = k >> 1;
            c = Cos16(h); s = Sin16(h);
            if ((k & 1) == 0) return;
            c += Cos16(h + 1); s += Sin16(h + 1);
            float inv = 1 / (float)Math.Sqrt(c * c + s * s);
            c *= inv; s *= inv;
        }

        static float[] RoundNoise(ref Rng rng, int n, float lo, float hi)
        {
            var r = new float[n];
            var t = new float[n];
            for (int i = 0; i < n; i++) r[i] = rng.NextFloat();
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < n; i++) t[i] = 0.25f * r[(i + n - 1) % n] + 0.5f * r[i] + 0.25f * r[(i + 1) % n];
                Array.Copy(t, r, n);
            }
            float mn = 1, mx = 0;
            for (int i = 0; i < n; i++) { mn = Math.Min(mn, r[i]); mx = Math.Max(mx, r[i]); }
            float k = mx > mn ? 1 / (mx - mn) : 0;
            for (int i = 0; i < n; i++) r[i] = lo + (hi - lo) * (r[i] - mn) * k;
            return r;
        }

        static float[] ArchMesh(int shape, int stride, out int[] idx, out float[] lift)
        {
            bool half = shape >= RoundPane + HalfRound;
            int kind = half ? shape - HalfRound : shape, steps = half ? 16 : 32;
            var pos = new System.Collections.Generic.List<float>();
            var id = new System.Collections.Generic.List<int>();
            lift = null;
            void Add(float x, float y, float z) { pos.Add(x); pos.Add(half ? 2 * y - 1 : y); pos.Add(z); }
            void Quad(int first) { foreach (int k in new[] { 0, 1, 2, 0, 2, 3 }) id.Add(first + k); }
            if (kind == RoundPane)
            {
                var at = new System.Collections.Generic.List<int>();
                if (half || stride > 1) at.Add(0);
                for (int i = stride > 1 ? stride : 1; i < steps; i += Math.Max(2, stride)) at.Add(i);
                if (half) at.Add(steps);
                int n = at.Count;
                for (int e = -1; e <= 1; e += 2)
                {
                    int first = pos.Count / 3;
                    foreach (int i in at) { RoundDir(i, 32, out float c, out float s); Add(e, s, c); }
                    for (int k = 1; k + 1 < n; k++) { id.Add(first); id.Add(first + (e < 0 ? k : k + 1)); id.Add(first + (e < 0 ? k + 1 : k)); }
                }
                for (int k = 0; k < (half ? n - 1 : n); k++)
                {
                    RoundDir(at[k], 32, out float c0, out float s0);
                    RoundDir(at[(k + 1) % n], 32, out float c1, out float s1);
                    int first = pos.Count / 3;
                    Add(-1, s0, c0); Add(1, s0, c0); Add(1, s1, c1); Add(-1, s1, c1);
                    Quad(first);
                }
            }
            else
                for (int i = 0; i < steps; i += stride)
                {
                    RoundDir(i, 32, out float c0, out float s0);
                    RoundDir((i + stride) % 32, 32, out float c1, out float s1);
                    float r = kind == RoundRing ? RingInner : 1, o0 = 1, o1 = 1;
                    if (kind == RoundSheet) { o0 = 1 / Math.Max(Math.Abs(c0), Math.Abs(s0)); o1 = 1 / Math.Max(Math.Abs(c1), Math.Abs(s1)); }
                    int first = pos.Count / 3;
                    Add(-1, r * s0, r * c0); Add(-1, o0 * s0, o0 * c0); Add(-1, o1 * s1, o1 * c1); Add(-1, r * s1, r * c1);
                    Quad(first);
                    if (kind != RoundRing) continue;
                    Add(-1, s0, c0); Add(1, s0, c0); Add(1, s1, c1); Add(-1, s1, c1);
                    Quad(first + 4);
                    Add(1, r * s0, r * c0); Add(-1, r * s0, r * c0); Add(-1, r * s1, r * c1); Add(1, r * s1, r * c1);
                    Quad(first + 8);
                }
            idx = id.ToArray();
            return pos.ToArray();
        }

        static float[] RoundMesh(ulong key, int shape, int tier, out int[] idx, out float[] lift, int stride = 1)
        {
            var rng = Rng.Stream(key, "round");
            if (shape >= RoundPane) return ArchMesh(shape, Math.Max(1, stride), out idx, out lift);
            if (shape == RoundTube) return TubeMesh(ref rng, tier, out idx, out lift);
            int sides = shape == RoundDisc ? 32 : shape == RoundScorch ? 72 : tier < (shape >= RoundStem ? 1 : 2) ? 16 : 8;
            var dc = new float[sides];
            var ds = new float[sides];
            for (int i = 0; i < sides; i++) RoundDir(i, sides, out dc[i], out ds[i]);
            if (shape == RoundDome) return DomeMesh(ref rng, sides, tier, dc, ds, out idx, out lift);
            if (shape == RoundDisc || shape == RoundScorch)
            {
                var r = RoundNoise(ref rng, sides, shape == RoundScorch ? 0.72f : 0.66f, 1f);
                if (shape == RoundScorch) for (int i = 0; i < sides; i++) r[i] *= rng.Range(0.93f, 1.04f);
                var u = new float[3 * (sides + 1)];
                lift = new float[sides + 1];
                idx = new int[3 * sides];
                u[1] = 1; lift[0] = 4;
                for (int i = 0; i < sides; i++)
                {
                    u[3 + 3 * i] = r[i] * dc[i]; u[4 + 3 * i] = 1; u[5 + 3 * i] = r[i] * ds[i];
                    lift[1 + i] = 7;
                    idx[3 * i] = 0; idx[3 * i + 1] = 1 + (i + 1) % sides; idx[3 * i + 2] = 1 + i;
                }
                return u;
            }
            int rings = tier < 2 ? 5 : 2, side = rings * sides, cap = sides + 1;
            var rad = new float[side];
            var cy = new float[rings];
            var cz = new float[rings];
            bool stem = shape == RoundStem || shape == RoundSnag, broken = shape >= RoundBroken;
            float bend = rng.Range(-0.03f, 0.03f), sway = rng.Range(-0.03f, 0.03f), pitch = shape == RoundBroken ? rng.Range(-0.12f, 0.12f) : 0;
            for (int j = 0; j < rings; j++)
            {
                float t = rings > 1 ? 2f * j / (rings - 1) - 1 : 0, taper = 1 - 0.03f * t * t;
                var ring = RoundNoise(ref rng, sides, 0.86f, 0.97f);
                for (int i = 0; i < sides; i++) rad[j * sides + i] = ring[i] * taper;
                cy[j] = bend * (1 - t * t) + pitch * t; cz[j] = sway * (1 - t * t);
            }
            var w = new float[3 * (side + 2 * cap)];
            lift = new float[side + 2 * cap];
            var id = new System.Collections.Generic.List<int>();
            for (int j = 0; j < rings; j++)
            {
                float x = rings > 1 ? 2f * j / (rings - 1) - 1 : 0;
                for (int i = 0; i < sides; i++)
                {
                    int v = j * sides + i;
                    float r = rad[v];
                    w[3 * v] = x; w[3 * v + 1] = cy[j] + r * dc[i]; w[3 * v + 2] = cz[j] + r * ds[i];
                    lift[v] = 8;
                }
            }
            if (broken)
                for (int e = 0; e < 2; e++)
                {
                    if (shape == RoundSnag && e == 0) continue;
                    int j = e == 0 ? 0 : rings - 1;
                    float tilt = rng.Range(0.05f, 0.45f), jag = rng.Range(0.06f, 0.24f), sign = e == 0 ? 1 : -1;
                    RoundDir(rng.Range(0, sides), sides, out float tc, out float ts);
                    for (int i = 0; i < sides; i++)
                    {
                        float plane = 0.5f + 0.5f * (dc[i] * tc + ds[i] * ts), spike = (i & 1) == 0 ? rng.Range(0f, 1f) : rng.Range(0.4f, 1f);
                        w[3 * (j * sides + i)] += sign * (tilt * plane + jag * spike);
                    }
                }
            for (int j = 0; j + 1 < rings; j++)
                for (int i = 0; i < sides; i++)
                {
                    int a = j * sides + i, b = j * sides + (i + 1) % sides, c = b + sides, d = a + sides;
                    id.Add(a); id.Add(b); id.Add(c);
                    id.Add(a); id.Add(c); id.Add(d);
                }
            for (int e = 0; e < 2; e++)
            {
                int j = e == 0 ? 0 : rings - 1, o = side + e * cap;
                float x = e == 0 ? -1 : 1;
                w[3 * o] = x; w[3 * o + 1] = cy[j]; w[3 * o + 2] = cz[j];
                if (broken && !(shape == RoundSnag && e == 0))
                {
                    w[3 * o] -= (e == 0 ? -1 : 1) * rng.Range(0f, 0.3f);
                    w[3 * o + 1] += rng.Range(-0.35f, 0.35f); w[3 * o + 2] += rng.Range(-0.35f, 0.35f);
                }
                lift[o] = 4;
                for (int i = 0; i < sides; i++)
                {
                    int v = o + 1 + i, src = j * sides + i;
                    w[3 * v] = w[3 * src]; w[3 * v + 1] = w[3 * src + 1]; w[3 * v + 2] = w[3 * src + 2];
                    lift[v] = 7;
                    int n1 = o + 1 + (i + 1) % sides;
                    id.Add(o);
                    if (e == 0) { id.Add(n1); id.Add(v); }
                    else { id.Add(v); id.Add(n1); }
                }
            }
            idx = id.ToArray();
            if (stem)
                for (int v = 0; v < w.Length; v += 3)
                {
                    float y = w[v], k = 1.12f - 0.08f * (y + 1);
                    w[v] = k * w[v + 1]; w[v + 1] = y; w[v + 2] *= k;
                }
            if (stem)
                for (int t = 0; t < idx.Length; t += 3) { int a = idx[t + 1]; idx[t + 1] = idx[t + 2]; idx[t + 2] = a; }
            return w;
        }

        static bool InHollow(in StructurePiece p, float px, float py, float pz)
        {
            float dx = px - p.X, dz = pz - p.Z, x = p.C * dx + p.S * dz, z = p.C * dz - p.S * dx;
            float t = 2 * x / p.Sx, uy = 2 * (py - p.Y) / p.Sy - 1, uz = 2 * z / p.Sz;
            if (t <= -1 || t >= 1) return false;
            float k = 1 - TreeTaper * 0.5f * (t + 1), cy = -TreeSag * (1 - t * t) - TreeDrop * (1 - k);
            return (uy - cy) * (uy - cy) + uz * uz < 0.56f * k * k;
        }

        public static float[] SurfaceTris(StructureLayout l, bool stone = false)
        {
            var t = new System.Collections.Generic.List<float>();
            foreach (var p in l.Pieces)
            {
                if (p.Lo > 0) continue;
                float[] u;
                int[] idx;
                if (p.R > 0) u = RoundMesh(p.Key, p.R, 0, out idx, out _);
                else if (p.M == Stone ? stone || p.Coursed : p.M != Soil || p.Coursed) { u = UnitBox; idx = UnitBoxIdx; }
                else continue;
                foreach (int i in idx)
                {
                    float y = 0.5f * (u[3 * i + 1] + 1) * p.Sy, dy = y - 0.5f * p.Sy, x = 0.5f * u[3 * i] * p.Sx + p.L * dy, z = 0.5f * u[3 * i + 2] * (p.Sz - 2 * p.T * dy + 0.5f * p.F * u[3 * i] * p.Sx) + p.B * dy;
                    t.Add(p.X + p.C * x - p.S * z); t.Add(p.Y + y); t.Add(p.Z + p.S * x + p.C * z);
                }
            }
            return t.ToArray();
        }

        static int SurfaceAt(float[] t, int k, float px, float pz, out float y)
        {
            float ax = t[k] - px, az = t[k + 2] - pz, bx = t[k + 3] - px, bz = t[k + 5] - pz, cx = t[k + 6] - px, cz = t[k + 8] - pz;
            y = 0;
            if (Math.Min(ax, Math.Min(bx, cx)) > 0 || Math.Max(ax, Math.Max(bx, cx)) < 0 || Math.Min(az, Math.Min(bz, cz)) > 0 || Math.Max(az, Math.Max(bz, cz)) < 0) return 0;
            float wa = bx * cz - bz * cx, wb = cx * az - cz * ax, wc = ax * bz - az * bx, sum = wa + wb + wc;
            if (Math.Abs(sum) < 1e-9f || (wa < 0 || wb < 0 || wc < 0) && (wa > 0 || wb > 0 || wc > 0)) return 0;
            y = (wa * t[k + 1] + wb * t[k + 4] + wc * t[k + 7]) / sum;
            return Math.Sign(sum);
        }

        static float SurfaceTop(float[] t, in Frame f, float x, float z, float below)
        {
            float px = f.X + f.U * (f.C * x - f.S * z), pz = f.Z + f.U * (f.S * x + f.C * z), lim = f.Y + f.U * below, best = float.NegativeInfinity;
            for (int k = 0; k < t.Length; k += 9)
                if (SurfaceAt(t, k, px, pz, out float y) != 0 && y < lim && y > best) best = y;
            return (best - f.Y) / f.U;
        }

        public sealed class SurfaceGrid
        {
            const int PerCell = 2, Most = 96;
            public readonly float[] T;
            readonly float x0, z0, x1, z1, perX, perZ;
            readonly int nx, nz;
            readonly int[] first, tris;

            public SurfaceGrid(float[] t)
            {
                T = t;
                x0 = z0 = float.MaxValue;
                x1 = z1 = float.MinValue;
                for (int i = 0; i < t.Length; i += 3) { x0 = Math.Min(x0, t[i]); x1 = Math.Max(x1, t[i]); z0 = Math.Min(z0, t[i + 2]); z1 = Math.Max(z1, t[i + 2]); }
                nx = nz = Math.Max(1, Math.Min(Most, (int)Math.Sqrt(t.Length / 9 / PerCell)));
                perX = nx / Math.Max(x1 - x0, 1e-6f);
                perZ = nz / Math.Max(z1 - z0, 1e-6f);
                first = new int[nx * nz + 1];
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int k = 0; k < t.Length; k += 9)
                    {
                        int ax = Cell(Math.Min(t[k], Math.Min(t[k + 3], t[k + 6])), x0, perX, nx), bx = Cell(Math.Max(t[k], Math.Max(t[k + 3], t[k + 6])), x0, perX, nx);
                        int az = Cell(Math.Min(t[k + 2], Math.Min(t[k + 5], t[k + 8])), z0, perZ, nz), bz = Cell(Math.Max(t[k + 2], Math.Max(t[k + 5], t[k + 8])), z0, perZ, nz);
                        for (int z = az; z <= bz; z++)
                            for (int x = ax; x <= bx; x++)
                                if (pass == 0) first[z * nx + x]++; else tris[--first[z * nx + x]] = k;
                    }
                    if (pass > 0) break;
                    for (int c = 1; c < first.Length; c++) first[c] += first[c - 1];
                    tris = new int[first[nx * nz]];
                }
            }

            static int Cell(float v, float from, float per, int n) => Math.Max(0, Math.Min(n - 1, (int)((v - from) * per)));

            public float Over(float x, float z, float above)
            {
                float best = float.PositiveInfinity;
                if (!(x >= x0 && x <= x1 && z >= z0 && z <= z1)) return best;
                int c = Cell(z, z0, perZ, nz) * nx + Cell(x, x0, perX, nx);
                for (int i = first[c]; i < first[c + 1]; i++)
                    if (SurfaceAt(T, tris[i], x, z, out float y) > 0 && y > above && y < best) best = y;
                return best;
            }

            public float Under(float x, float z, float below)
            {
                float best = float.NegativeInfinity;
                if (!(x >= x0 && x <= x1 && z >= z0 && z <= z1)) return best;
                int c = Cell(z, z0, perZ, nz) * nx + Cell(x, x0, perX, nx);
                for (int i = first[c]; i < first[c + 1]; i++)
                    if (SurfaceAt(T, tris[i], x, z, out float y) < 0 && y < below && y > best) best = y;
                return best;
            }
        }

        static float[] TubeMesh(ref Rng rng, int tier, out int[] idx, out float[] lift)
        {
            int sides = tier < 1 ? 32 : tier < 2 ? 16 : 8, rings = tier < 1 ? 13 : tier < 2 ? 7 : 3, wall = rings * sides, rim = 2 * wall;
            var dc = new float[sides];
            var ds = new float[sides];
            for (int i = 0; i < sides; i++) RoundDir(i, sides, out dc[i], out ds[i]);
            float sway = rng.Range(-0.08f, 0.08f), wob = rng.Range(-0.05f, 0.05f);
            var w = new float[3 * (rim + 4 * sides)];
            lift = new float[rim + 4 * sides];
            var rag = new float[2][];
            for (int e = 0; e < 2; e++)
            {
                rag[e] = new float[sides];
                var tear = new float[sides];
                for (int i = 0; i < sides; i++) tear[i] = rng.NextFloat() < 0.4f ? rng.Range(0.06f, 0.15f) : rng.Range(0f, 0.04f);
                for (int i = 0; i < sides; i++) rag[e][i] = 0.01f + 0.25f * tear[(i + sides - 1) % sides] + 0.5f * tear[i] + 0.25f * tear[(i + 1) % sides];
            }
            var outer = RoundNoise(ref rng, sides, 0.93f, 1f);
            float floor = 2 * (TreeFloorM - TreeCy) / TreeSy;
            var inner = RoundNoise(ref rng, sides, 0.78f, 0.84f);
            for (int j = 0; j < rings; j++)
            {
                float t = 2f * j / (rings - 1) - 1, k = 1 - TreeTaper * 0.5f * (t + 1), cy = -TreeSag * (1 - t * t) - TreeDrop * (1 - k), cz = sway * (1 - t * t) + wob * t * (1 - t * t);
                float fl = Math.Max(0, -0.55f - t) / 0.45f, flare = 1 + 0.12f * fl * fl, bump = j == 0 || j == rings - 1 ? 0 : rng.Range(-0.045f, 0.045f);
                bool end = j == 0 || j == rings - 1;
                for (int i = 0; i < sides; i++)
                {
                    float x = j == 0 ? -1 + rag[0][i] : j == rings - 1 ? 1 - rag[1][i] : t, ro = outer[i] * k * flare * (1 - 0.025f * rng.NextFloat() + bump * Math.Max(0, dc[i]) * Math.Max(0, dc[i])), ri = inner[i] * k * (1 - 0.03f * rng.NextFloat());
                    float xi = end ? x - t * rng.Range(0.02f, 0.06f) : x;
                    int o = j * sides + i, n = wall + o;
                    w[3 * o] = x; w[3 * o + 1] = cy + ro * dc[i]; w[3 * o + 2] = cz + ro * ds[i];
                    w[3 * n] = xi; w[3 * n + 1] = Math.Max(cy + ri * dc[i], floor); w[3 * n + 2] = cz + ri * ds[i];
                    lift[o] = 9; lift[n] = 3;
                    if (!end) continue;
                    int b = rim + (j == 0 ? 0 : 2 * sides) + i;
                    Array.Copy(w, 3 * o, w, 3 * b, 3);
                    Array.Copy(w, 3 * n, w, 3 * (b + sides), 3);
                    lift[b] = 7; lift[b + sides] = 5.6f;
                }
            }
            var id = new System.Collections.Generic.List<int>();
            for (int j = 0; j + 1 < rings; j++)
                for (int i = 0; i < sides; i++)
                {
                    int a = j * sides + i, b = j * sides + (i + 1) % sides, c = b + sides, d = a + sides;
                    id.Add(a); id.Add(b); id.Add(c);
                    id.Add(a); id.Add(c); id.Add(d);
                    id.Add(wall + a); id.Add(wall + c); id.Add(wall + b);
                    id.Add(wall + a); id.Add(wall + d); id.Add(wall + c);
                }
            for (int e = 0; e < 2; e++)
                for (int i = 0; i < sides; i++)
                {
                    int oa = rim + 2 * e * sides + i, ob = rim + 2 * e * sides + (i + 1) % sides, ia = oa + sides, ib = ob + sides;
                    if (e == 0) { id.Add(ia); id.Add(ob); id.Add(oa); id.Add(ia); id.Add(ib); id.Add(ob); }
                    else { id.Add(ia); id.Add(oa); id.Add(ob); id.Add(ia); id.Add(ob); id.Add(ib); }
                }
            idx = id.ToArray();
            return w;
        }

        static float[] DomeMesh(ref Rng rng, int sides, int tier, float[] dc, float[] ds, out int[] idx, out float[] lift)
        {
            var pr = tier < 2 ? DomeR : DomeLowR;
            var py = tier < 2 ? DomeY : DomeLowY;
            int rings = pr.Length, top = rings * sides, apex = top, under = top + 1, centre = under + sides;
            var r = RoundNoise(ref rng, sides, 0.88f, 1f);
            float tx = rng.Range(-0.06f, 0.06f), tz = rng.Range(-0.06f, 0.06f), ay = rng.Range(0.94f, 1.04f);
            var w = new float[3 * (centre + 1)];
            lift = new float[centre + 1];
            var id = new System.Collections.Generic.List<int>();
            for (int j = 0; j < rings; j++)
            {
                float t = (py[j] + 0.8f) / 1.8f;
                for (int i = 0; i < sides; i++)
                {
                    int v = j * sides + i;
                    float rr = pr[j] * (r[i] + (1 - r[i]) * 0.5f * t);
                    w[3 * v] = rr * dc[i] + tx * t; w[3 * v + 1] = py[j]; w[3 * v + 2] = rr * ds[i] + tz * t;
                    lift[v] = 9 + (int)Math.Round(4f * j / rings);
                }
            }
            w[3 * apex] = tx; w[3 * apex + 1] = ay; w[3 * apex + 2] = tz;
            lift[apex] = 13;
            for (int j = 0; j < rings; j++)
                for (int i = 0; i < sides; i++)
                {
                    int a = j * sides + i, b = j * sides + (i + 1) % sides;
                    if (j + 1 == rings) { id.Add(a); id.Add(apex); id.Add(b); continue; }
                    int c = b + sides, d = a + sides;
                    id.Add(a); id.Add(c); id.Add(b);
                    id.Add(a); id.Add(d); id.Add(c);
                }
            for (int i = 0; i < sides; i++)
            {
                int v = under + i;
                w[3 * v] = w[3 * i]; w[3 * v + 1] = w[3 * i + 1]; w[3 * v + 2] = w[3 * i + 2];
                lift[v] = 7;
                id.Add(centre); id.Add(v); id.Add(under + (i + 1) % sides);
            }
            w[3 * centre + 1] = -0.55f;
            lift[centre] = 4;
            idx = id.ToArray();
            return w;
        }

        static int[] MakeUnitBoxIdx()
        {
            var idx = new int[36];
            for (int f = 0; f < 6; f++)
            {
                int b = f * 4, o = f * 6;
                idx[o] = b; idx[o + 1] = b + 1; idx[o + 2] = b + 2;
                idx[o + 3] = b; idx[o + 4] = b + 2; idx[o + 5] = b + 3;
            }
            return idx;
        }

        struct Frame
        {
            public float X, Y, Z, C, S, U, Size;
            public int Lo, Hi;

            public Frame(float x, float y, float z, float c, float s, float u, int lo, int hi, float size = 8)
            {
                X = x; Y = y; Z = z; C = c; S = s; U = u; Lo = lo; Hi = hi; Size = size;
            }

            public static Frame Root(float u, float size = 8) => new Frame(0, 0, 0, 1, 0, u, 0, Tiers - 1, size);

            public float Metres => U * Size;

            public Frame Child(float x, float y, float z, float c = 1, float s = 0, int lo = 0, int hi = Tiers - 1, float scale = 1) =>
                new Frame(X + U * (C * x - S * z), Y + U * y, Z + U * (S * x + C * z), C * c - S * s, S * c + C * s, U * scale, Math.Max(Lo, lo), Math.Min(Hi, hi), Size);
        }

        static void Cover(StructureLayout l, in Frame f, float hx, float hz, float y)
        {
            float c = Math.Abs(f.C), s = Math.Abs(f.S), ax, az;
            if (Math.Min(c, s) < 1e-3f) { ax = s > c ? hz : hx; az = s > c ? hx : hz; }
            else ax = az = Math.Min(hx, hz) / (c + s);
            ax *= f.U; az *= f.U;
            if (l.Roof.Valid && ax * az <= l.Roof.Hx * l.Roof.Hz) return;
            l.Roof = new RoofTemplate { OffsetX = f.X, OffsetZ = f.Z, Hx = ax, Hz = az, Y = f.Y + f.U * y, Valid = true };
        }

        static void Pane(StructureLayout l, ulong key, in Frame f, float x, float y, float z, float sx, float sy, int lo, int hi) => Box(l, key, f, x, y, z, sx, sy, PaneM, Glass, GX, lo, hi);

        static void PaneArch(StructureLayout l, ulong key, in Frame f, float x, float y, float z, float d, int lo, int hi, int m = Glass) => Round(l, key, f, x, y, z, m == Glass ? PaneM : FillM, d, d, m, GX, RoundLog, lo, hi, 0, 1);

        static void Fill(StructureLayout l, ulong key, in Frame f, float x, float y, float z, float sx, float sy, int lo, int hi) => Box(l, key, f, x, y, z, sx, sy, FillM, Plank, GV, lo, hi);

        const float MasonryLowM = 0.35f, MasonryLongM = 1f;

        static void Box(StructureLayout l, ulong key, in Frame f, float x, float y, float z, float sx, float sy, float sz, int m, int g, int lo = 0, int hi = Tiers - 1, float c = 1, float s = 0, float lean = 0, float batter = 0, float taper = 0, float arris = 0, bool whole = false)
        {
            int a = Math.Max(f.Lo, lo), b = Math.Min(f.Hi, hi);
            if (a > b || sx <= 0 || sy <= 0 || sz <= 0) return;
            float mid = Math.Max(Math.Min(sx, sy), Math.Min(Math.Max(sx, sy), sz));
            ulong k = Rng.Mix(key ^ ((ulong)(l.Pieces.Count + 1) * 0x9E3779B97F4A7C15UL));
            l.Pieces.Add(new StructurePiece
            {
                Key = k,
                X = f.X + f.U * (f.C * x - f.S * z), Y = f.Y + f.U * y, Z = f.Z + f.U * (f.S * x + f.C * z),
                Sx = f.U * sx, Sy = f.U * sy, Sz = f.U * sz,
                C = f.C * c - f.S * s, S = f.S * c + f.C * s,
                L = lean, B = batter, T = taper, Arris = arris,
                Q = m == Stone ? StoneSquare : 1,
                A = f.U * Math.Min(0.5f * mid, 0.5f),
                Unit = f.U,
                Lo = a, Hi = b, M = m, G = g,
                Coursed = m == Stone && !whole && lean == 0 && taper == 0 && arris == 0 && sy >= MasonryLowM && Math.Max(sy, Math.Max(sx, sz)) >= MasonryLongM,
            });
        }

        public const float WallInner = 0.14f;
        public const int InsideDoor = 0, InsideFurnish = 1;

        static void Room(StructureLayout l, in Frame f, float hx, float hz, float y0, float y1, int floor)
        {
            if (l.Rooms.Count == 0) { l.RoomCos = f.C; l.RoomSin = f.S; }
            float c = l.RoomCos * f.C + l.RoomSin * f.S, s = l.RoomCos * f.S - l.RoomSin * f.C;
            float ax = f.U * (Math.Abs(c) * hx + Math.Abs(s) * hz), az = f.U * (Math.Abs(s) * hx + Math.Abs(c) * hz);
            ToRoom(l.RoomCos, l.RoomSin, f.X, f.Z, out float x, out float z);
            l.RoomUnit = f.U;
            l.Rooms.Add(new StructureRoom { X0 = x - ax, X1 = x + ax, Y0 = f.Y + f.U * y0, Y1 = f.Y + f.U * y1, Z0 = z - az, Z1 = z + az, Floor = (byte)floor });
        }

        static void Floor(StructureLayout l, ulong key, in Frame f, float hx, float hz, float top, int m)
        {
            const float Tuck = 0.02f;
            Box(l, key, f, 0, top - 0.05f, 0, 2 * (hx - WallInner + Tuck), 0.05f, 2 * (hz - WallInner + Tuck), m, GX, 0, 0);
        }

        static void BoardFloor(StructureLayout l, ulong key, ref Rng rng, in Frame f, float hx, float hz)
        {
            const float Board = 0.2f, Joint = 0.01f, Edge = 0.15f;
            Floor(l, key, f, hx, hz, Fy - 0.05f, Timber);
            int n = (int)Math.Ceiling((2 * hz - 0.35f) / Board);
            float x1 = hx - Edge, pitch = 2 * (hz - Edge) / n;
            for (int i = 0; i < n; i++)
            {
                float cut = rng.Range(-0.6f * hx, 0.6f * hx), z = -hz + Edge + pitch * (i + 0.5f);
                Box(l, key, f, 0.5f * (cut - x1), Fy - 0.05f, z, cut + x1 - Joint, 0.05f, pitch - Joint, Plank, GX, 0, 0);
                Box(l, key, f, 0.5f * (cut + x1), Fy - 0.05f, z, x1 - cut - Joint, 0.05f, pitch - Joint, Plank, GX, 0, 0);
            }
        }

        public const int PortalDoor = 0, PortalWindow = 1, PortalStair = 2;
        const float DoorLaneM = 1.2f;
        public const int SlotHearth = 0, SlotBar = 1, SlotMug = 2, SlotShelf = 3, SlotWare = 4, SlotBarrel = 5, SlotTable = 6, SlotBench = 7, SlotCrate = 8, SlotBed = 9, SlotStool = 10;

        static bool WholeRound(float hw, float hh) => hh - hw < 0.05f * hw;

        public static float OpeningEdge(float x, float y, float hw, float hh, bool arched)
        {
            float up = y - (hh - hw);
            return arched && (up > 0 || WholeRound(hw, hh)) ? hw - (float)Math.Sqrt(x * x + up * up) : Math.Min(hw - Math.Abs(x), hh - Math.Abs(y));
        }

        static void ArchedWindow(StructureLayout l, ulong key, in Frame w, float x, float y0, float y1, float z, float hw)
        {
            float d = 2 * hw, hh = 0.5f * (y1 - y0);
            bool whole = WholeRound(hw, hh);
            if (!whole) Pane(l, key, w, x, y0, z, d, y1 - hw - y0, 0, 1);
            Round(l, key, w, x, whole ? y0 : y1 - hw, z, PaneM, whole ? d : hw, d, Glass, GX, whole ? RoundPane : RoundPane + HalfRound, 0, 1, 0, 1);
            Portal(l, w, x, 0.5f * (y0 + y1), hw, hh, PortalWindow, true);
        }

        static void Portal(StructureLayout l, in Frame w, float x, float y, float hw, float hh, int kind, bool arched = false)
        {
            l.Arched.Add(arched);
            var p = w.Child(x, y, 0);
            int facing = 0;
            for (int k = 1; k < 16; k++)
                if (-w.S * Cos16(k) + w.C * Sin16(k) > -w.S * Cos16(facing) + w.C * Sin16(facing)) facing = k;
            l.Portals.Add(new InteriorPortal
            {
                X = p.X, Y = p.Y, Z = p.Z, HalfW = NoiseTextures.ToHalf(w.U * hw), HalfH = NoiseTextures.ToHalf(w.U * hh),
                Facing = (byte)facing, Kind = (byte)kind, RoomA = InteriorTemplate.Outside, RoomB = InteriorTemplate.Outside,
            });
            if (kind == PortalDoor) Lane(l, w, x, DoorLaneM, x, -DoorLaneM, y - hh);
        }

        static void Lane(StructureLayout l, in Frame f, float x0, float z0, float x1, float z1, float y)
        {
            if (f.Lo > 0) return;
            var a = f.Child(x0, y, z0);
            var b = f.Child(x1, y, z1);
            l.Lanes.Add(new StructureLane { X0 = a.X, Z0 = a.Z, X1 = b.X, Z1 = b.Z, Y = a.Y });
        }

        static float BodyRoom(in Frame f) => (Walk.Radius + Walk.Skin) / f.Metres;

        static float DoorHead(float metresPerUnit) => Fy + Walk.Height / metresPerUnit + 0.04f;

        static float EaveEdge(float plate, float drop, float metresPerUnit) => Math.Max(plate - drop, DoorHead(metresPerUnit) + 0.12f);

        static float LaneGap(StructureLayout l, in Frame f, float x, float z)
        {
            var p = f.Child(x, 0, z);
            float best = float.MaxValue;
            foreach (var w in l.Lanes)
            {
                float dx = w.X1 - w.X0, dz = w.Z1 - w.Z0, t = Math.Max(0, Math.Min(1, ((p.X - w.X0) * dx + (p.Z - w.Z0) * dz) / Math.Max(dx * dx + dz * dz, 1e-9f)));
                float ex = p.X - w.X0 - t * dx, ez = p.Z - w.Z0 - t * dz;
                best = Math.Min(best, (float)Math.Sqrt(ex * ex + ez * ez) / f.U);
            }
            return best;
        }

        static float Aside(StructureLayout l, in Frame f, float x, float z, float r)
        {
            float keep = r + BodyRoom(f);
            foreach (var w in l.Lanes)
            {
                float ax = (f.C * (w.X0 - f.X) + f.S * (w.Z0 - f.Z)) / f.U, az = (f.C * (w.Z0 - f.Z) - f.S * (w.X0 - f.X)) / f.U;
                float bx = (f.C * (w.X1 - f.X) + f.S * (w.Z1 - f.Z)) / f.U, bz = (f.C * (w.Z1 - f.Z) - f.S * (w.X1 - f.X)) / f.U;
                float dz = Math.Max(0, Math.Max(Math.Min(az, bz) - z, z - Math.Max(az, bz)));
                if (dz >= keep) continue;
                float h = (float)Math.Sqrt(keep * keep - dz * dz), lo = Math.Min(ax, bx) - h, hi = Math.Max(ax, bx) + h;
                if (x > lo && x < hi) x = x - lo < hi - x ? lo : hi;
            }
            return x;
        }

        static void Slot(StructureLayout l, in Frame f, int role)
        {
            l.Slots.Add(new InteriorSlot
            {
                X = NoiseTextures.ToHalf(f.X), Y = NoiseTextures.ToHalf(f.Y), Z = NoiseTextures.ToHalf(f.Z),
                Dx = (sbyte)Math.Round(127 * f.C), Dz = (sbyte)Math.Round(127 * f.S), Role = (byte)role, Room = InteriorTemplate.Outside,
            });
        }

        static void Col(StructureLayout l, in Frame f, float x, float z, float r, float bottom, float top)
        {
            if (f.Lo > 0) return;
            l.Columns.Add(new ObjectColumn { X = f.X + f.U * (f.C * x - f.S * z), Z = f.Z + f.U * (f.S * x + f.C * z), R = f.U * r, Bottom = f.Y + f.U * bottom, Top = f.Y + f.U * top });
        }

        static void Solid(StructureLayout l, in Frame f, int from, float x, float z, float hx, float hz, float bottom, float top)
        {
            if (f.Lo > 0) return;
            l.Boxes.Add(new SolidBox { From = from, To = l.Columns.Count, X = f.X + f.U * (f.C * x - f.S * z), Z = f.Z + f.U * (f.S * x + f.C * z), Hx = f.U * hx, Hz = f.U * hz, C = f.C, S = f.S, Bottom = f.Y + f.U * bottom, Top = f.Y + f.U * top });
        }

        static void Touch(StructureLayout l, in Frame f, float x, float y, float z, float r)
        {
            if (f.Lo > 0) return;
            l.Contacts.Add(new ObjectColumn { X = f.X + f.U * (f.C * x - f.S * z), Z = f.Z + f.U * (f.S * x + f.C * z), R = f.U * r, Bottom = f.Y + f.U * y, Top = f.Y + f.U * y });
        }

        static void Band(StructureLayout l, in Frame f, float x, float z, float r, float width)
        {
            if (f.Lo > 0) return;
            l.Lush.Add(new ObjectColumn { X = f.X + f.U * (f.C * x - f.S * z), Z = f.Z + f.U * (f.S * x + f.C * z), R = f.U * r, Bottom = f.U * width, Top = f.Y });
        }

        static bool Boarded(in StructurePiece p)
        {
            float board = p.M == Plank ? 0.45f : p.M == Timber || p.M == Charred ? 0.6f : 0;
            return board > 0 && Math.Max(p.G == GX ? 0 : p.Sx, Math.Max(p.G == GV ? 0 : p.Sy, p.G == GZ ? 0 : p.Sz)) > board * p.Unit;
        }

        static void Grain(in StructurePiece p, out float gx, out float gz)
        {
            if (p.G == GX) { gx = p.C; gz = p.S; return; }
            if (p.G == GZ) { gx = -p.S; gz = p.C; return; }
            float x = p.C * p.L - p.S * p.B, z = p.S * p.L + p.C * p.B, len = (float)Math.Sqrt(x * x + 1 + z * z);
            gx = x / len; gz = z / len;
        }

        static void Table(StructureLayout l, ulong key, in Frame f)
        {
            var rng = Rng.Stream(key, "table");
            for (int i = 0; i < 4; i++)
                Box(l, key, f, rng.Range(-0.01f, 0.01f), 0.7f + rng.Range(-0.004f, 0.004f), -0.3f + 0.2f * i, 1.6f + rng.Range(-0.02f, 0.02f), 0.05f, 0.19f, Plank, GX, 0, 0);
            Box(l, key, f, 0, 0.69f, 0, 1.6f, 0.06f, 0.8f, Plank, GX, 1, 2);
            for (int i = 0; i < 4; i++)
            {
                float sx = (i & 1) == 0 ? -1 : 1, sz = (i & 2) == 0 ? -1 : 1;
                Box(l, key, f, sx * 0.68f, 0, sz * 0.3f, 0.08f, 0.7f, 0.08f, Timber, GV, 0, 1);
            }
            for (int i = -1; i <= 1; i += 2)
            {
                Box(l, key, f, 0, 0.58f, i * 0.3f, 1.28f, 0.11f, 0.04f, Timber, GX, 0, 0);
                Box(l, key, f, i * 0.68f, 0.58f, 0, 0.04f, 0.11f, 0.52f, Timber, GZ, 0, 0);
                Box(l, key, f, i * 0.62f, 0, 0, 0.1f, 0.69f, 0.6f, Timber, GV, 2, 2);
            }
            for (int i = -1; i <= 1; i += 2) Col(l, f, i * 0.4f, 0, 0.4f, 0, 0.75f);
        }

        static void Bench(StructureLayout l, ulong key, in Frame f)
        {
            var rng = Rng.Stream(key, "bench");
            for (int i = -1; i <= 1; i += 2)
                Box(l, key, f, rng.Range(-0.01f, 0.01f), 0.4f, i * 0.076f, 1.4f, 0.05f, 0.148f, Plank, GX, 0, 0);
            Box(l, key, f, 0, 0.4f, 0, 1.4f, 0.05f, 0.3f, Plank, GX, 1, 1);
            for (int i = 0; i < 4; i++)
            {
                float sx = (i & 1) == 0 ? -1 : 1, sz = (i & 2) == 0 ? -1 : 1;
                Box(l, key, f, sx * 0.55f, 0, sz * 0.08f, 0.06f, 0.41f, 0.06f, Timber, GV, 0, 0, 1, 0, -0.12f * sx);
            }
            Box(l, key, f, 0, 0.15f, 0, 1.0f, 0.05f, 0.04f, Timber, GX, 0, 0);
            for (int i = -1; i <= 1; i += 2) Box(l, key, f, i * 0.55f, 0, 0, 0.06f, 0.4f, 0.26f, Timber, GV, 1, 1);
            Box(l, key, f, 0, 0, 0, 1.4f, 0.45f, 0.3f, Plank, GX, 2, 2);
            for (int i = -1; i <= 1; i += 2) Col(l, f, i * 0.4f, 0, 0.3f, 0, 0.45f);
        }

        static void Barrel(StructureLayout l, ulong key, in Frame f)
        {
            var rng = Rng.Stream(key, "barrel");
            for (int k = 0; k < 16; k += 2)
            {
                float dx = Cos16(k), dz = Sin16(k), c = dz, s = -dx, w = 0.22f + rng.Range(-0.01f, 0.01f);
                Box(l, key, f, dx * 0.275f, 0, dz * 0.275f, w, 0.425f, 0.026f, Plank, GV, 0, 0, c, s, 0, 0.12f);
                Box(l, key, f, dx * 0.275f, 0.425f, dz * 0.275f, w, 0.425f, 0.026f, Plank, GV, 0, 0, c, s, 0, -0.12f);
                Box(l, key, f, dx * 0.27f, 0, dz * 0.27f, 0.23f, 0.85f, 0.03f, Plank, GV, 1, 1, c, s);
                Box(l, key, f, dx * 0.285f, 0.13f, dz * 0.285f, 0.24f, 0.045f, 0.014f, Iron, GX, 0, 0, c, s);
                Box(l, key, f, dx * 0.292f, 0.6f, dz * 0.292f, 0.245f, 0.045f, 0.014f, Iron, GX, 0, 0, c, s);
            }
            Box(l, key, f, 0, 0.77f, 0, 0.35f, 0.04f, 0.35f, Plank, GX, 0, 1);
            Box(l, key, f, 0, 0, 0, 0.5f, 0.85f, 0.5f, Plank, GV, 2, 2);
            Box(l, key, f, 0, 0, 0, 0.5f, 0.85f, 0.5f, Plank, GV, 2, 2, Cos16(2), Sin16(2));
            Col(l, f, 0, 0, 0.3f, 0, 0.85f);
        }

        static void Crate(StructureLayout l, ulong key, in Frame f)
        {
            var rng = Rng.Stream(key, "crate");
            float h = 0.7f * rng.Range(0.9f, 1.05f);
            Box(l, key, f, 0, 0.03f, 0, 0.64f, h - 0.06f, 0.64f, Plank, GX);
            for (int i = 0; i < 4; i++)
            {
                float sx = (i & 1) == 0 ? -1 : 1, sz = (i & 2) == 0 ? -1 : 1;
                Box(l, key, f, sx * 0.315f, 0, sz * 0.315f, 0.07f, h, 0.07f, Timber, GV, 0, 1);
            }
            for (int j = 0; j < 2; j++)
                for (int i = -1; i <= 1; i += 2)
                {
                    float y = j * (h - 0.07f);
                    Box(l, key, f, 0, y, i * 0.315f, 0.56f, 0.07f, 0.07f, Timber, GX, 0, 0);
                    Box(l, key, f, i * 0.315f, y, 0, 0.07f, 0.07f, 0.56f, Timber, GZ, 0, 0);
                }
            int from = l.Columns.Count;
            Col(l, f, 0, 0, 0.35f, 0, h);
            Solid(l, f, from, 0, 0, 0.35f, 0.35f, 0, h);
        }

        static void Stall(StructureLayout l, ulong key, in Frame f)
        {
            var rng = Rng.Stream(key, "market-stall");
            for (int i = 0; i < 4; i++)
            {
                float sx = (i & 1) == 0 ? -1 : 1, sz = (i & 2) == 0 ? -1 : 1, h = sz > 0 ? 2.4f : 2.62f;
                Box(l, key, f, sx * 1.4f, 0, sz * 0.9f, 0.12f, h, 0.12f, Timber, GV, 0, sz > 0 ? 2 : 1);
                Col(l, f, sx * 1.4f, sz * 0.9f, 0.1f, 0, h);
            }
            for (int i = 0; i < 3; i++)
                Box(l, key, f, rng.Range(-0.01f, 0.01f), 0.9f, 0.4f + 0.2f * i, 2.84f, 0.05f, 0.19f, Plank, GX, 0, 0);
            for (int i = 0; i < 4; i++)
                Box(l, key, f, 0, 0.04f + 0.21f * i, 0.88f, 2.8f, 0.2f, 0.03f, Plank, GX, 0, 0);
            Box(l, key, f, 0, 0.85f, 0.6f, 2.8f, 0.06f, 0.6f, Timber, GX, 0, 0);
            Box(l, key, f, 0, 0, 0.6f, 2.84f, 0.95f, 0.6f, Plank, GX, 1, 2);
            float bb = -2.15f / 0.3f, zc = 1.15f - 0.1075f - 1.075f;
            for (int i = 0; i < 5; i++)
            {
                float x = -1.16f + 0.58f * i;
                Box(l, key, f, x, 2.3f + rng.Range(-0.01f, 0.01f), zc, 0.58f, 0.3f, 0.215f, Cloth, GZ, 0, 0, 1, 0, 0, bb);
                Box(l, key, f, x, 2.1f, 1.16f, 0.58f, 0.2f, 0.02f, Cloth, GX, 0, 0);
            }
            Box(l, key, f, 0, 2.3f, zc, 2.95f, 0.3f, 0.215f, Cloth, GZ, 1, 2, 1, 0, 0, bb);
            for (int i = -1; i <= 1; i += 2) Box(l, key, f, i * 1.4f, 2.22f, 0, 0.06f, 0.08f, 1.9f, Timber, GZ, 0, 0);
            int goods = rng.Range(4, 7);
            for (int i = 0; i < goods; i++)
            {
                float w = rng.Range(0.15f, 0.32f), x = -1.2f + 2.4f * (i + rng.Range(0.2f, 0.8f)) / goods;
                Box(l, key, f, x, 0.95f, rng.Range(0.45f, 0.75f), w, w * rng.Range(0.6f, 1.2f), w * rng.Range(0.8f, 1.1f), rng.NextFloat() < 0.5f ? Cloth : Plank, GX, 0, 0);
            }
            for (float x = -1.3f; x <= 1.31f; x += 0.52f) Col(l, f, x, 0.6f, 0.32f, 0, 0.95f);
            Cover(l, f, 1.4f, 0.9f, 2.2f);
            var lamp = Rng.Stream(key, "stall-lantern");
            if (lamp.NextFloat() < 0.75f) HangingLantern(l, lamp.NextU64(), f.Child((lamp.NextFloat() < 0.5f ? -1 : 1) * 1.15f, 2.1f, 1.02f));
        }

        static void Well(StructureLayout l, ulong key, in Frame f)
        {
            var rng = Rng.Stream(key, "well");
            for (int j = 0; j < 3; j++)
                for (int k = j & 1; k < 16; k += 2)
                {
                    float dx = Cos16(k), dz = Sin16(k), r = 0.62f * rng.Range(0.98f, 1.03f);
                    Box(l, key, f, dx * r, 0.22f * j - (j == 0 ? 0.08f : 0), dz * r, 0.5f * rng.Range(0.95f, 1.05f), 0.22f * rng.Range(0.92f, 1.04f) + (j == 0 ? 0.08f : 0), 0.28f * rng.Range(0.9f, 1.05f), Stone, GX, 0, 0, dz, -dx);
                }
            for (int k = 0; k < 16; k += 2)
            {
                float dx = Cos16(k), dz = Sin16(k);
                Box(l, key, f, dx * 0.64f, 0.65f, dz * 0.64f, 0.52f, 0.11f, 0.36f, Stone, GX, 0, 0, dz, -dx);
                Box(l, key, f, dx * 0.62f, -0.05f, dz * 0.62f, 0.52f, 0.76f, 0.3f, Stone, GX, 1, 1, dz, -dx);
            }
            Box(l, key, f, 0, 0.3f, 0, 0.92f, 0.02f, 0.92f, Iron, GX, 0, 1);
            Box(l, key, f, 0, 0.3f, 0, 0.92f, 0.02f, 0.92f, Iron, GX, 0, 1, Cos16(2), Sin16(2));
            for (int k = 0; k < 2; k++)
                Box(l, key, f, 0, -0.05f, 0, 1.3f, 0.8f, 1.3f, Stone, GX, 2, 2, Cos16(2 * k), Sin16(2 * k), whole: true);
            for (int i = -1; i <= 1; i += 2)
            {
                Box(l, key, f, i * 0.85f, 0, 0, 0.12f, 2.0f, 0.12f, Timber, GV, 0, 1);
                Col(l, f, i * 0.85f, 0, 0.1f, 0, 2.0f);
                float sz = 0.04f * 0.55f / 0.4f;
                Box(l, key, f, 0, 1.92f, i * 0.325f, 2.1f, 0.4f, sz + 0.02f, Plank, GV, 0, 2, 1, 0, 0, -i * 0.55f / 0.4f);
                Box(l, key, f, i * 0.9f, 1.25f, 0.12f, 0.04f, 0.04f, 0.24f, Iron, GZ, 0, 0);
            }
            Box(l, key, f, 0, 1.88f, 0, 1.9f, 0.1f, 0.1f, Timber, GX, 0, 1);
            Box(l, key, f, 0, 1.3f, 0, 1.7f, 0.12f, 0.12f, Timber, GX, 0, 0);
            Box(l, key, f, 0.95f, 1.22f, 0.25f, 0.04f, 0.2f, 0.04f, Iron, GV, 0, 0);
            Box(l, key, f, 0, 0.78f, 0, 0.015f, 0.52f, 0.015f, Cloth, GV, 0, 0);
            Box(l, key, f, 0, 0.5f, 0, 0.24f, 0.28f, 0.24f, Plank, GV, 0, 0);
            Col(l, f, 0, 0, 0.75f, 0, 0.76f);
            var lamp = Rng.Stream(key, "well-lantern");
            if (lamp.NextFloat() < 0.6f) HangingLantern(l, lamp.NextU64(), f.Child((lamp.NextFloat() < 0.5f ? -1 : 1) * 0.55f, 1.88f, 0));
        }
    }
}
