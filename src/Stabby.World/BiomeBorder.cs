using System;

namespace Stabby.World
{
    public static class BiomeBorder
    {
        public const float WarpCells = 0.3f, WarpWavelengthCells = 2.5f;

        public static int At(GeneratedWorld w, float x, float z) => At(w.Biome.Nodes, w.Biome.Layout.M, w.Config.CellMeters * w.Biome.Layout.Stride, x, z);

        public static int At(int[] biome, int n, float cm, float x, float z)
        {
            float gx = x / cm, gz = z / cm;
            Warp(gx, gz, out float wx, out float wz);
            float top = n - 1;
            gx = Math.Max(0f, Math.Min(top, gx + wx));
            gz = Math.Max(0f, Math.Min(top, gz + wz));
            int x0 = Math.Min((int)gx, n - 2), z0 = Math.Min((int)gz, n - 2), i = z0 * n + x0;
            return Pick(biome[i], biome[i + 1], biome[i + n], biome[i + n + 1], gx - x0, gz - z0);
        }

        public static int Zone(GeneratedWorld w, float x, float z)
        {
            if (w.Variant == null) { int b = At(w, x, z); return b < 0 ? -1 : b * Biomes.MaxVariants; }
            int n = w.Biome.Layout.M;
            float cm = w.Config.CellMeters * w.Biome.Layout.Stride, gx = x / cm, gz = z / cm;
            Warp(gx, gz, out float wx, out float wz);
            float top = n - 1;
            gx = Math.Max(0f, Math.Min(top, gx + wx));
            gz = Math.Max(0f, Math.Min(top, gz + wz));
            int x0 = Math.Min((int)gx, n - 2), z0 = Math.Min((int)gz, n - 2), i = z0 * n + x0;
            float tx = gx - x0, tz = gz - z0;
            int[] bi = w.Biome.Nodes;
            int b0 = Pick(bi[i], bi[i + 1], bi[i + n], bi[i + n + 1], tx, tz);
            if (b0 < 0) return -1;
            int za = Only(w, i, b0), zb = Only(w, i + 1, b0), zc = Only(w, i + n, b0), zd = Only(w, i + n + 1, b0);
            float wa = (1f - tx) * (1f - tz), wb = tx * (1f - tz), wc = (1f - tx) * tz, wd = tx * tz;
            int best = -1;
            float top2 = -1f;
            Weigh(za, za, zb, zc, zd, wa, wb, wc, wd, ref best, ref top2);
            Weigh(zb, za, zb, zc, zd, wa, wb, wc, wd, ref best, ref top2);
            Weigh(zc, za, zb, zc, zd, wa, wb, wc, wd, ref best, ref top2);
            Weigh(zd, za, zb, zc, zd, wa, wb, wc, wd, ref best, ref top2);
            return best;
        }

        public static int ZoneAt(GeneratedWorld w, int i)
        {
            int b = w.Biome[i];
            return b < 0 ? -1 : b * Biomes.MaxVariants + (w.Variant == null ? 0 : w.Variant[i]);
        }

        public static int CellZone(GeneratedWorld w, int i)
        {
            int own = ZoneAt(w, i), n = w.Biome.Layout.N, m = w.Biome.Layout.M;
            if (own < 0) return own;
            float node = 1f / w.Biome.Layout.Stride, gx = i % n * node, gz = i / n * node;
            int x0 = Math.Max(0, (int)(gx - WarpCells)), x1 = Math.Min(m - 1, (int)(gx + WarpCells) + 1);
            int z0 = Math.Max(0, (int)(gz - WarpCells)), z1 = Math.Min(m - 1, (int)(gz + WarpCells) + 1);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                    if (Only(w, z * m + x, own / Biomes.MaxVariants) != own)
                    {
                        int at = Zone(w, i % n * w.Config.CellMeters, i / n * w.Config.CellMeters);
                        return at < 0 ? own : at;
                    }
            return own;
        }

        public static bool[] NearOther(GeneratedWorld w, float withinM)
        {
            int m = w.Biome.Layout.M, r = (int)Math.Ceiling(withinM / (w.Config.CellMeters * w.Biome.Layout.Stride) + WarpCells);
            int[] biome = w.Biome.Nodes, low = new int[m * m], high = new int[m * m];
            Workers.For(0, m, z =>
            {
                for (int x = 0; x < m; x++)
                {
                    int lo = int.MaxValue, hi = -1;
                    for (int u = Math.Max(0, x - r); u <= Math.Min(m - 1, x + r); u++)
                        if (biome[z * m + u] >= 0) { int at = Only(w, z * m + u, biome[z * m + u]); lo = Math.Min(lo, at); hi = Math.Max(hi, at); }
                    low[z * m + x] = lo;
                    high[z * m + x] = hi;
                }
            });
            var near = new bool[m * m];
            Workers.For(0, m, z =>
            {
                for (int x = 0; x < m; x++)
                {
                    int lo = int.MaxValue, hi = -1;
                    for (int v = Math.Max(0, z - r); v <= Math.Min(m - 1, z + r); v++) { lo = Math.Min(lo, low[v * m + x]); hi = Math.Max(hi, high[v * m + x]); }
                    near[z * m + x] = lo < hi;
                }
            });
            return near;
        }

        public const int SlotBits = 5, CellCodes = Biomes.MaxVariants << SlotBits;

        public static int CellCode(GeneratedWorld w, int i)
        {
            int z = w.Sea[i] || w.Biome == null ? -1 : CellZone(w, i);
            return z >= 0 ? CodeOf(z) : w.Sea[i] ? 0 : 1;
        }

        public static LevelAtlas Codes(GeneratedWorld w) => new LevelAtlas(w.Config.Size, w.Config.CellMeters, i => (byte)CellCode(w, i));

        public static int CodeOf(int zone) => 2 + zone / Biomes.MaxVariants | zone % Biomes.MaxVariants << SlotBits;

        static int Only(GeneratedWorld w, int i, int b) => w.Biome.Nodes[i] == b ? w.Biome.Nodes[i] * Biomes.MaxVariants + (w.Variant == null ? 0 : w.Variant.Nodes[i]) : -1;

        static void Weigh(int z, int a, int b, int c, int d, float wa, float wb, float wc, float wd, ref int best, ref float top)
        {
            if (z < 0 || z == best) return;
            float s = (a == z ? wa : 0f) + (b == z ? wb : 0f) + (c == z ? wc : 0f) + (d == z ? wd : 0f);
            if (s > top) { best = z; top = s; }
        }

        static int Pick(int a, int b, int c, int d, float tx, float tz)
        {
            if (a == b && a == c && a == d) return a;
            float wa = (1f - tx) * (1f - tz), wb = tx * (1f - tz), wc = (1f - tx) * tz, wd = tx * tz;
            float sa = wa + (b == a ? wb : 0f) + (c == a ? wc : 0f) + (d == a ? wd : 0f);
            float sb = b == a ? -1f : wb + (c == b ? wc : 0f) + (d == b ? wd : 0f);
            float sc = c == a || c == b ? -1f : wc + (d == c ? wd : 0f);
            float sd = d == a || d == b || d == c ? -1f : wd;
            int best = a;
            float top2 = sa;
            if (sb > top2) { best = b; top2 = sb; }
            if (sc > top2) { best = c; top2 = sc; }
            if (sd > top2) best = d;
            return best;
        }

        public static void Warp(float gx, float gz, out float wx, out float wz)
        {
            float px = gx * (1f / WarpWavelengthCells), pz = gz * (1f / WarpWavelengthCells);
            wx = WarpCells * Value(px, pz, 0x2f6bu);
            wz = WarpCells * Value(px, pz, 0x9c41u);
        }

        static float Value(float px, float pz, uint salt)
        {
            float fx = (float)Math.Floor(px), fz = (float)Math.Floor(pz);
            int ix = (int)fx, iz = (int)fz;
            float tx = px - fx, tz = pz - fz;
            tx = tx * tx * (3f - 2f * tx);
            tz = tz * tz * (3f - 2f * tz);
            float v00 = Lattice(ix, iz, salt), v10 = Lattice(ix + 1, iz, salt), v01 = Lattice(ix, iz + 1, salt), v11 = Lattice(ix + 1, iz + 1, salt);
            float lo = v00 + (v10 - v00) * tx, hi = v01 + (v11 - v01) * tx;
            return lo + (hi - lo) * tz;
        }

        static float Lattice(int x, int z, uint salt)
        {
            uint h = unchecked((uint)x * 0x8da6b343u ^ (uint)z * 0xd8163841u ^ salt);
            h ^= h >> 16; h = unchecked(h * 0x7feb352du);
            h ^= h >> 15; h = unchecked(h * 0x846ca68bu);
            h ^= h >> 16;
            return (h >> 8) * (2f / 16777216f) - 1f;
        }
    }
}
