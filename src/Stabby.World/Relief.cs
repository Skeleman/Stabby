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
        public const float BlendM = 200f, ReachFrac = 0.75f;
        public const float SwellM = 85f, SwellFrac = 0.7f;
        public const float HummockM = 20f, HummockMaxM = 1f, HummockFrac = 0.5f;
        public const float RuggedM = 60f, RuggedFrac = 0.4f, RuggedMaxM = 6f;
        public const float TerraceM = 5f, TerraceWarpM = 45f, TerraceRiser = 0.6f, TerraceFrac = 0.5f;
        const uint SaltSwell = 0x51E11u, SaltHummock = 0x4B33Du, SaltRugged = 0x2C6A7u, SaltTerrace = 0x7E44Bu;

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

        public static float At<T>(T c, float x, float z, float h, float a, int i00, int i10, int i01, int i11, float tx, float tz) where T : struct, INearCells
        {
            uint p00 = c.Relief(i00), p10 = c.Relief(i10), p01 = c.Relief(i01), p11 = c.Relief(i11);
            if ((p00 | p10 | p01 | p11) == 0) return 0;
            float w00 = (1 - tx) * (1 - tz), w10 = tx * (1 - tz), w01 = (1 - tx) * tz, w11 = tx * tz;
            float v = 0;
            for (int k = 0; k < 4; k++)
            {
                float wk = W(p00, k) * w00 + W(p10, k) * w10 + W(p01, k) * w01 + W(p11, k) * w11;
                if (wk < 1e-3f) continue;
                v += wk * Kind(c.Seed, k, x, z, h, a);
            }
            return v;
        }

        static float Kind(uint seed, int k, float x, float z, float h, float a)
        {
            switch (k)
            {
                case Rolling:
                    return SwellFrac * a * Clamp1(Noise.Fbm(seed ^ SaltSwell, x / SwellM, z / SwellM, 2));
                case Hummock:
                {
                    float m = Noise.Gradient(seed ^ SaltHummock, x / HummockM, z / HummockM) + 0.4f * Noise.Gradient((seed ^ SaltHummock) + 1u, 2.3f * x / HummockM, 2.3f * z / HummockM);
                    return Math.Min(HummockMaxM, HummockFrac * a) * (2f * Grid.Smoothstep(-0.15f, 0.65f, m) - 0.8f) / 1.2f;
                }
                case Rugged:
                {
                    float r1 = 1 - Ridge(Noise.Gradient(seed ^ SaltRugged, x / RuggedM, z / RuggedM));
                    float r2 = 1 - Ridge(Noise.Gradient((seed ^ SaltRugged) + 1u, 2.1f * x / RuggedM, 2.1f * z / RuggedM));
                    return Math.Min(RuggedMaxM, RuggedFrac * a) * Clamp1(1.3f * (r1 * r1 + 0.5f * r2 * r2) - 1f);
                }
                default:
                {
                    float u = (h + 0.3f * TerraceM * Noise.Gradient(seed ^ SaltTerrace, x / TerraceWarpM, z / TerraceWarpM)) / TerraceM;
                    float f = u - (float)Math.Floor(u);
                    float d = TerraceM * (Grid.Smoothstep(TerraceRiser, 1f, f) - f + 0.5f * (1f - TerraceRiser));
                    float cap = TerraceFrac * a;
                    return Math.Max(-cap, Math.Min(cap, d));
                }
            }
        }

        static float Ridge(float n) => (float)Math.Sqrt(n * n + 0.04f);

        static float Clamp1(float v) => Math.Max(-1f, Math.Min(1f, v));
    }
}
