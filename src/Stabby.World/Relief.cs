using System;

namespace Stabby.World
{
    public static class Relief
    {
        public const int Rolling = 0, Hummock = 1, Rugged = 2, Terrace = 3, Pan = 4, Plain = 5, Kinds = 6;
        public static readonly string[] Names = { "rolling", "hummock", "rugged", "terrace", "pan", "plain" };
        public static readonly string[][] Families =
        {
            new[] { "steppe", "savanna" },
            new[] { "tundra", "boreal", "wetland", "alpine/heath" },
            new[] { "alpine", "desert/hamada" },
            new[] { "shrubland", "cold-desert" },
            new[] { "desert", "mangrove" },
            new[] { "desert/reg", "savanna/open" },
        };
        public static readonly float[] AmpScale = { 0.55f, 0.6f, 1f, 1f, 0.35f, 1f };
        public const float BlendM = 200f;
        public const float HummockM = 20f, HummockMaxM = 1f, HummockFrac = 0.5f, ReachFrac = HummockFrac;
        const uint SaltHummock = 0x4B33Du;

        public static int KindOf(string zone)
        {
            for (int k = 0; k < Families.Length; k++)
                if (Array.IndexOf(Families[k], zone) >= 0) return k;
            string biome = Biomes.BiomeOf(zone);
            if (biome != zone) return KindOf(biome);
            return Plain;
        }

        public static int[] KindTable(string[] biomeIds)
        {
            var t = new int[biomeIds == null ? 0 : biomeIds.Length];
            for (int b = 0; b < t.Length; b++) t[b] = KindOf(biomeIds[b]);
            return t;
        }

        public static uint[] Build(GeneratedWorld w, out float[] scale)
        {
            int n = w.Config.Size, nn = n * n;
            scale = null;
            if (w.Biome == null || w.BiomeIds == null) return Array.Empty<uint>();
            var table = KindTable(w.Zones);
            const int Ch = 6;
            var sum = new float[nn * Ch];
            for (int i = 0; i < nn; i++)
            {
                if (w.Biome[i] < 0) continue;
                int k = table[BiomeBorder.ZoneAt(w, i)];
                if (k < Terrace + 1) sum[i * Ch + k] = 1;
                sum[i * Ch + 4] = AmpScale[k];
                sum[i * Ch + 5] = 1;
            }
            int r = Math.Max(1, (int)Math.Round(BlendM / w.Config.CellMeters));
            sum = Blur(sum, n, Ch, r, true);
            sum = Blur(sum, n, Ch, r, false);
            var packed = new uint[nn];
            scale = new float[nn];
            for (int i = 0; i < nn; i++)
            {
                float cnt = sum[i * Ch + 5];
                if (cnt <= 1e-4f) { scale[i] = 1; continue; }
                float inv = 1f / cnt;
                uint p = 0;
                for (int k = 0; k < 4; k++)
                {
                    uint q = (uint)Math.Min(255, (int)(sum[i * Ch + k] * inv * 255f + 0.5f));
                    p |= q << (8 * k);
                }
                packed[i] = p;
                scale[i] = sum[i * Ch + 4] * inv;
            }
            return packed;
        }

        static float[] Blur(float[] src, int n, int ch, int r, bool across)
        {
            var dst = new float[src.Length];
            System.Threading.Tasks.Parallel.For(0, n, line =>
            {
                var acc = new float[ch];
                for (int t = -r; t <= r; t++)
                {
                    int s = Math.Max(0, Math.Min(n - 1, t));
                    int i = across ? line * n + s : s * n + line;
                    for (int c = 0; c < ch; c++) acc[c] += src[i * ch + c];
                }
                for (int t = 0; t < n; t++)
                {
                    int i = across ? line * n + t : t * n + line;
                    for (int c = 0; c < ch; c++) dst[i * ch + c] = acc[c];
                    int add = Math.Min(n - 1, t + r + 1), sub = Math.Max(0, t - r);
                    int ia = across ? line * n + add : add * n + line, isb = across ? line * n + sub : sub * n + line;
                    for (int c = 0; c < ch; c++) acc[c] += src[ia * ch + c] - src[isb * ch + c];
                }
            });
            return dst;
        }

        static float W(uint p, int k) => ((p >> (8 * k)) & 255u) * (1f / 255f);

        public static float At<T>(T c, float x, float z, float a, int i00, int i10, int i01, int i11, float tx, float tz) where T : struct, INearCells
        {
            float wk = W(c.Relief(i00), Hummock) * (1 - tx) * (1 - tz) + W(c.Relief(i10), Hummock) * tx * (1 - tz) + W(c.Relief(i01), Hummock) * (1 - tx) * tz + W(c.Relief(i11), Hummock) * tx * tz;
            if (wk < 1e-3f) return 0;
            uint seed = c.Seed ^ SaltHummock;
            float m = Noise.Gradient(seed, x / HummockM, z / HummockM) + 0.4f * Noise.Gradient(seed + 1u, 2.3f * x / HummockM, 2.3f * z / HummockM);
            return wk * Math.Min(HummockMaxM, HummockFrac * a) * (2f * Grid.Smoothstep(-0.15f, 0.65f, m) - 0.8f) / 1.2f;
        }
    }
}
