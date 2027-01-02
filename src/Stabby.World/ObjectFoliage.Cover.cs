using System;
using System.Collections.Concurrent;

namespace Stabby.World
{
    public static partial class ObjectFoliage
    {
        const int CoverGrid = 128, CoverAtlas = 512, CoverTurns = 5, GrowthSteps = 6;
        public const int Levels = 3;
        const float GrowthReach = 1.5f;
        const float CardStep = 1.5f, TwigShare = 0.1f, EdgeShare = 0.06f;
        static readonly float[] Sag = { 0.5f, 0.2929f, 0.191f, 0.134f, 0.099f, 0.0761f };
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

        sealed class Crown
        {
            public readonly float[] Grow = new float[Levels];
            public readonly int[] Cards = new int[Levels];
        }

        static readonly ConcurrentDictionary<(ulong, ulong, ulong), Lazy<Crown>> crowns = new ConcurrentDictionary<(ulong, ulong, ulong), Lazy<Crown>>();

        static ulong Print(float[] leaf)
        {
            ulong h = 0;
            foreach (float v in leaf) h = Rng.Mix(h ^ (uint)BitConverter.SingleToInt32Bits(v));
            return h;
        }

        static Crown Fill(ulong key, TreeForm tree, float[] leaf)
        {
            var st = tree.Leaves;
            var limbs = Limbs(key, tree);
            bool dark = tree.Bark == TreeForm.FlakyBark;
            float scale = Fit(limbs, st), size = st.Card, want = 0;
            var crown = new Crown();
            for (int l = 0; l < Levels; l++)
            {
                Trim(limbs, leaf[l] / scale);
                if (l == 0) want = Cover(Leaves(key, limbs, st, true, dark, 1f, st.Count, st.Count, 1f));
                size = Math.Max(l > 0 ? size * CardStep : size, leaf[l] / scale);
                crown.Grow[l] = size / st.Card;
                crown.Cards[l] = Math.Min(l > 0 ? crown.Cards[l - 1] : st.Count, Enough(Leaves(key, limbs, st, true, dark, crown.Grow[l], st.Count, st.Count, 1f), want));
            }
            return crown;
        }

        static int Enough(ObjectMesh m, float want)
        {
            int wood = 0, triangles = m.Indices.Length / 3, k = 0;
            while (wood < triangles && m.Uvs[4 * m.Indices[3 * wood] + 3] < 0.5f) wood++;
            var gain = new int[triangles];
            float cover = Cover(m, gain), total = 0, sum = 0;
            foreach (int g in gain) total += g;
            float need = want / Math.Max(1e-9f, cover) * total;
            while (k < triangles && (sum < need || k < wood)) sum += gain[k++];
            return Math.Max(1, (k - wood + 1) / 2);
        }

        public static float Cover(ObjectMesh m) => Cover(m, null);

        static float Cover(ObjectMesh m, int[] gain)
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
                                if (gain != null) gain[k / 3]++;
                            }
                    }
                }
            float cell = 2 * half / n;
            return hit * cell * cell / (CoverRise.Length * CoverTurns);
        }
    }
}
