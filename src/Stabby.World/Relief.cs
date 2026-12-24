using System;

namespace Stabby.World
{
    public static class Relief
    {
        public const int Rolling = 0, Hummock = 1, Rugged = 2, Terrace = 3, Pan = 4, Plain = 5, Kinds = 6;
        public static readonly string[] Names = { "rolling", "hummock", "rugged", "terrace", "pan", "plain" };
        public static readonly float[] AmpScale = { 0.55f, 0.6f, 1f, 1f, 0.35f, 1f };
        public const float BlendM = 200f;
        public const float HummockM = 20f, HummockMaxM = 1f, HummockFrac = 0.5f, ReachFrac = HummockFrac;
        const uint SaltHummock = 0x4B33Du;

        public static int KindOf(BiomeDef d, int v) => d == null ? Plain : v < d.Variants.Count && d.Variants[v].ReliefKind >= 0 ? d.Variants[v].ReliefKind : d.ReliefKind;

        public static int[] KindTable(GeneratedWorld w)
        {
            int nb = w.BiomeIds == null ? 0 : w.BiomeIds.Length;
            var t = new int[nb * Biomes.MaxVariants];
            for (int b = 0; b < nb; b++)
            {
                var d = Biomes.Def(w, b);
                for (int v = 0; v < Biomes.MaxVariants; v++) t[b * Biomes.MaxVariants + v] = KindOf(d, v);
            }
            return t;
        }

        public static byte[] Build(GeneratedWorld w, out float[] scale)
        {
            int n = w.Config.Size, stride = w.Config.ReferenceStride, m = w.Config.ReferenceLayout.M, mm = m * m;
            scale = null;
            if (w.Biome == null || w.BiomeIds == null) return Array.Empty<byte>();
            var table = KindTable(w);
            const int Ch = 3;
            var sum = new float[mm * Ch];
            for (int o = 0; o < mm; o++)
            {
                int i = o / m * stride * n + o % m * stride;
                if (w.Biome[i] < 0) continue;
                int k = table[BiomeBorder.ZoneAt(w, i)];
                if (k == Hummock) sum[o * Ch] = 1;
                sum[o * Ch + 1] = AmpScale[k];
                sum[o * Ch + 2] = 1;
            }
            int r = Math.Max(1, (int)Math.Round(BlendM / w.Config.ReferenceCellMeters));
            sum = Blur(sum, m, Ch, r, true);
            sum = Blur(sum, m, Ch, r, false);
            var hummock = new byte[mm];
            scale = new float[mm];
            for (int o = 0; o < mm; o++)
            {
                float cnt = sum[o * Ch + 2];
                if (cnt <= 1e-4f) { scale[o] = 1; continue; }
                float inv = 1f / cnt;
                hummock[o] = (byte)Math.Min(255, (int)(sum[o * Ch] * inv * 255f + 0.5f));
                scale[o] = sum[o * Ch + 1] * inv;
            }
            return hummock;
        }

        static float[] Blur(float[] src, int n, int ch, int r, bool across)
        {
            var dst = new float[src.Length];
            Workers.For(0, n, line =>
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

        static float W(int p) => p * (1f / 255f);

        public static float At<T>(T c, float x, float z, float a, float gx, float gz) where T : struct, INearCells
        {
            NearField.ReferenceCell(c, gx, gz, out int i00, out int i10, out int i01, out int i11, out float tx, out float tz);
            float wk = W(c.Relief(i00)) * (1 - tx) * (1 - tz) + W(c.Relief(i10)) * tx * (1 - tz) + W(c.Relief(i01)) * (1 - tx) * tz + W(c.Relief(i11)) * tx * tz;
            if (wk < 1e-3f) return 0;
            uint seed = c.Seed ^ SaltHummock;
            float m = Noise.Gradient(seed, x / HummockM, z / HummockM) + 0.4f * Noise.Gradient(seed + 1u, 2.3f * x / HummockM, 2.3f * z / HummockM);
            return wk * Math.Min(HummockMaxM, HummockFrac * a) * (2f * Grid.Smoothstep(-0.15f, 0.65f, m) - 0.8f) / 1.2f;
        }
    }
}
