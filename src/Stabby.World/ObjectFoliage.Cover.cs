using System;
using System.Collections.Concurrent;

namespace Stabby.World
{
    public static partial class ObjectFoliage
    {
        const int CoverGrid = 128, CoverAtlas = 512, CoverTurns = 5, GrowthSteps = 6;
        public const int Levels = 3;
        const float GrowthReach = 1.5f;
        public const float CutBase = 0.5f, CutRise = 0.2f, CutFrom = 0.72f, CutSlope = 3.6f, CutFlat = 0.55f, CutVary = 0.45f;
        static readonly float[] CoverRise = { 0.17364818f, 0.57357644f }, CoverRun = { 0.98480775f, 0.81915204f };
        static readonly Lazy<byte[]> LeafAlpha = new Lazy<byte[]>(() =>
        {
            int total = 0;
            for (int s = CoverAtlas; s >= 1; s >>= 1) total += s * s;
            var px = new uint[total];
            LeafAtlas.Fill(CoverAtlas, px);
            var a = new byte[CoverAtlas * CoverAtlas];
            for (int i = 0; i < a.Length; i++) a[i] = (byte)(px[i] >> 24);
            return a;
        });
        [ThreadStatic] static bool[] coverSeen;
        [ThreadStatic] static float[] coverX, coverY;

        static readonly ConcurrentDictionary<int, (float, float)> solid = new ConcurrentDictionary<int, (float, float)>();

        static (float, float) Solid(int cell) => solid.GetOrAdd(cell, c =>
        {
            var alpha = LeafAlpha.Value;
            int wide = CoverAtlas / CellsAcross, left = c % CellsAcross * wide, low = c / CellsAcross * wide, best = -1, bestX = wide / 2, bestY = wide / 2;
            for (int y = 2; y < wide - 2; y++)
                for (int x = 2; x < wide - 2; x++)
                {
                    int least = 255, dx = x - wide / 2, dy = y - wide / 2;
                    for (int j = -2; j <= 2; j++)
                        for (int i = -2; i <= 2; i++) least = Math.Min(least, alpha[(low + y + j) * CoverAtlas + left + x + i]);
                    int score = least * wide * wide - dx * dx - dy * dy;
                    if (score <= best) continue;
                    best = score;
                    bestX = x;
                    bestY = y;
                }
            return ((left + bestX + 0.5f) / CoverAtlas, (low + bestY + 0.5f) / CoverAtlas);
        });

        delegate ObjectMesh Level(int lod, float grow, float keep);
        static readonly ConcurrentDictionary<(int, ulong, ulong), Lazy<float[]>> growth = new ConcurrentDictionary<(int, ulong, ulong), Lazy<float[]>>();

        static ObjectMesh Grown(int shape, ulong key, ulong form, int lod, bool thin, Level build)
        {
            lod = Math.Max(0, Math.Min(Levels - 1, lod));
            if (lod == 0 && !thin) return build(0, 1f, 1f);
            var g = growth.GetOrAdd((shape, key, form), _ => new Lazy<float[]>(() => Growth(build))).Value;
            return build(lod, g[lod], g[Math.Min(Levels - 1, lod + 1)] / g[lod]);
        }

        static float[] Growth(Level build)
        {
            var g = new float[Levels];
            g[0] = 1f;
            float want = Cover(build(0, 1f, 1f));
            for (int l = 1; l < Levels; l++)
            {
                float lo = g[l - 1], hi = lo, seen = Cover(build(l, lo, 1f)), last = -1f;
                while (seen < want && seen > last)
                {
                    lo = hi;
                    hi *= GrowthReach;
                    last = seen;
                    seen = Cover(build(l, hi, 1f));
                }
                for (int s = 0; s < GrowthSteps && hi > lo; s++)
                {
                    float mid = (float)Math.Sqrt(lo * hi);
                    if (Cover(build(l, mid, 1f)) < want) lo = mid; else hi = mid;
                }
                g[l] = (float)Math.Sqrt(lo * hi);
            }
            return g;
        }

        public static float Cover(ObjectMesh m)
        {
            var alpha = LeafAlpha.Value;
            V lo = new V(float.MaxValue, float.MaxValue, float.MaxValue), hi = new V(float.MinValue, float.MinValue, float.MinValue);
            for (int i = 0; i < m.Positions.Length; i += 3)
            {
                lo = new V(Math.Min(lo.X, m.Positions[i]), Math.Min(lo.Y, m.Positions[i + 1]), Math.Min(lo.Z, m.Positions[i + 2]));
                hi = new V(Math.Max(hi.X, m.Positions[i]), Math.Max(hi.Y, m.Positions[i + 1]), Math.Max(hi.Z, m.Positions[i + 2]));
            }
            var centre = (lo + hi) * 0.5f;
            float half = (hi - lo).Length * 0.51f;
            if (!(half > 0)) return 0;
            int n = CoverGrid, verts = m.VertexCount, hit = 0;
            var seen = coverSeen ??= new bool[n * n];
            if (coverX == null || coverX.Length < verts) { coverX = new float[verts]; coverY = new float[verts]; }
            float[] sx = coverX, sy = coverY, p = m.Positions, uv = m.Uvs;
            float inv = n / (2 * half);
            for (int e = 0; e < CoverRise.Length; e++)
                for (int t = 0; t < CoverTurns; t++)
                {
                    var flat = Around(new V(1, 0, 0), (t + 0.37f * e) / CoverTurns);
                    var d = flat * CoverRun[e] + new V(0, CoverRise[e], 0);
                    var right = new V(-flat.Z, 0, flat.X);
                    var up = V.Cross(d, right);
                    Array.Clear(seen, 0, n * n);
                    for (int v = 0; v < verts; v++)
                    {
                        var q = new V(p[3 * v], p[3 * v + 1], p[3 * v + 2]) - centre;
                        sx[v] = (V.Dot(q, right) + half) * inv;
                        sy[v] = (V.Dot(q, up) + half) * inv;
                    }
                    for (int k = 0; k < m.Indices.Length; k += 3)
                    {
                        int a = m.Indices[k], b = m.Indices[k + 1], c = m.Indices[k + 2];
                        float ax = sx[a], ay = sy[a], bx = sx[b], by = sy[b], cx = sx[c], cy = sy[c];
                        float area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
                        if (Math.Abs(area) < 1e-9f) continue;
                        int x0 = Math.Max(0, (int)Math.Ceiling(Math.Min(ax, Math.Min(bx, cx)) - 0.5f)), x1 = Math.Min(n - 1, (int)Math.Floor(Math.Max(ax, Math.Max(bx, cx)) - 0.5f));
                        int y0 = Math.Max(0, (int)Math.Ceiling(Math.Min(ay, Math.Min(by, cy)) - 0.5f)), y1 = Math.Min(n - 1, (int)Math.Floor(Math.Max(ay, Math.Max(by, cy)) - 0.5f));
                        bool leaf = uv[4 * a + 3] > 0.5f;
                        float j = (uv[4 * a + 3] - 1f) * 3.333f, ia = 1f / area;
                        for (int y = y0; y <= y1; y++)
                            for (int x = x0; x <= x1; x++)
                            {
                                if (seen[y * n + x]) continue;
                                float px = x + 0.5f, py = y + 0.5f;
                                float wa = ((bx - px) * (cy - py) - (by - py) * (cx - px)) * ia, wb = ((cx - px) * (ay - py) - (cy - py) * (ax - px)) * ia, wc = 1f - wa - wb;
                                if (wa < 0 || wb < 0 || wc < 0) continue;
                                if (leaf)
                                {
                                    float u = wa * uv[4 * a] + wb * uv[4 * b] + wc * uv[4 * c], w = wa * uv[4 * a + 1] + wb * uv[4 * b + 1] + wc * uv[4 * c + 1];
                                    float ao = wa * uv[4 * a + 2] + wb * uv[4 * b + 2] + wc * uv[4 * c + 2];
                                    int tx = Math.Max(0, Math.Min(CoverAtlas - 1, (int)(u * CoverAtlas))), ty = Math.Max(0, Math.Min(CoverAtlas - 1, (int)(w * CoverAtlas)));
                                    float cut = CutBase + CutRise * Math.Max(0f, Math.Min(1f, (ao - CutFrom) * CutSlope)) * (CutFlat + CutVary * j);
                                    if (alpha[ty * CoverAtlas + tx] < cut * 255f) continue;
                                }
                                seen[y * n + x] = true;
                                hit++;
                            }
                    }
                }
            float cell = 2 * half / n;
            return hit * cell * cell / (CoverRise.Length * CoverTurns);
        }
    }
}
