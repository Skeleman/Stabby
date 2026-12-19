using System;

namespace Stabby.World
{
    public static class NoiseTextures
    {
        public const int Cells = 64, TexelsPerCell = 8, Side = Cells * TexelsPerCell;

        static float[] gradient, value;
        static ushort[] gradientHalf, valueHalf;

        public static int Mips
        {
            get
            {
                int n = 1;
                for (int s = Side; s > 1; s >>= 1) n++;
                return n;
            }
        }

        public static int MipOffset(int mip)
        {
            int o = 0;
            for (int k = 0, s = Side; k < mip; k++, s >>= 1) o += s * s * 4;
            return o;
        }

        public static float[] Gradient() => gradient ??= Perlin(Rng.Stream(0, "noise-tex-gradient"));

        public static float[] Value() => value ??= ValueNoise(Rng.Stream(0, "noise-tex-value"));

        public static ushort[] GradientHalf() => gradientHalf ??= HalfChain(Gradient());

        public static ushort[] ValueHalf() => valueHalf ??= HalfChain(Value());

        static float Quintic(float t) => t * t * t * (t * (t * 6 - 15) + 10);

        static float QuinticD(float t) => 30 * t * t * (t * (t - 2) + 1);

        static float[] Perlin(Rng r)
        {
            var gx = new float[Cells * Cells];
            var gy = new float[Cells * Cells];
            for (int i = 0; i < gx.Length; i++) { gx[i] = r.Range(-1f, 1f); gy[i] = r.Range(-1f, 1f); }
            var o = new float[Side * Side * 4];
            for (int ty = 0; ty < Side; ty++)
                for (int tx = 0; tx < Side; tx++)
                {
                    int x0 = tx / TexelsPerCell, y0 = ty / TexelsPerCell, x1 = (x0 + 1) & (Cells - 1), y1 = (y0 + 1) & (Cells - 1);
                    float fx = (float)(tx % TexelsPerCell) / TexelsPerCell, fy = (float)(ty % TexelsPerCell) / TexelsPerCell;
                    int a = y0 * Cells + x0, b = y0 * Cells + x1, c = y1 * Cells + x0, d = y1 * Cells + x1;
                    float wa = gx[a] * fx + gy[a] * fy, wb = gx[b] * (fx - 1) + gy[b] * fy;
                    float wc = gx[c] * fx + gy[c] * (fy - 1), wd = gx[d] * (fx - 1) + gy[d] * (fy - 1);
                    float ux = Quintic(fx), uy = Quintic(fy), dx = QuinticD(fx), dy = QuinticD(fy);
                    float ka = (1 - ux) * (1 - uy), kb = ux * (1 - uy), kc = (1 - ux) * uy, kd = ux * uy;
                    float v = wa * ka + wb * kb + wc * kc + wd * kd;
                    float px = gx[a] * ka + gx[b] * kb + gx[c] * kc + gx[d] * kd + dx * ((wb - wa) * (1 - uy) + (wd - wc) * uy);
                    float py = gy[a] * ka + gy[b] * kb + gy[c] * kc + gy[d] * kd + dy * ((wc - wa) * (1 - ux) + (wd - wb) * ux);
                    int i = (ty * Side + tx) * 4;
                    o[i] = 2 * v; o[i + 1] = 2 * px; o[i + 2] = 2 * py; o[i + 3] = 0;
                }
            return o;
        }

        static float[] ValueNoise(Rng r)
        {
            var h = new float[Cells * Cells];
            for (int i = 0; i < h.Length; i++) h[i] = r.NextFloat();
            var o = new float[Side * Side * 4];
            for (int ty = 0; ty < Side; ty++)
                for (int tx = 0; tx < Side; tx++)
                {
                    int x0 = tx / TexelsPerCell, y0 = ty / TexelsPerCell, x1 = (x0 + 1) & (Cells - 1), y1 = (y0 + 1) & (Cells - 1);
                    float fx = (float)(tx % TexelsPerCell) / TexelsPerCell, fy = (float)(ty % TexelsPerCell) / TexelsPerCell;
                    float ha = h[y0 * Cells + x0], hb = h[y0 * Cells + x1], hc = h[y1 * Cells + x0], hd = h[y1 * Cells + x1];
                    float ux = Quintic(fx), uy = Quintic(fy);
                    int i = (ty * Side + tx) * 4;
                    o[i] = (ha * (1 - ux) + hb * ux) * (1 - uy) + (hc * (1 - ux) + hd * ux) * uy;
                    o[i + 1] = QuinticD(fx) * ((hb - ha) * (1 - uy) + (hd - hc) * uy);
                    o[i + 2] = QuinticD(fy) * ((hc - ha) * (1 - ux) + (hd - hb) * ux);
                    o[i + 3] = 0;
                }
            return o;
        }

        public static float[] Halve(float[] src, int side)
        {
            int s = side / 2;
            var o = new float[s * s * 4];
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                    for (int c = 0; c < 4; c++)
                    {
                        int i = (2 * y * side + 2 * x) * 4 + c;
                        o[(y * s + x) * 4 + c] = 0.25f * (src[i] + src[i + 4] + src[i + side * 4] + src[i + side * 4 + 4]);
                    }
            return o;
        }

        static ushort[] HalfChain(float[] mip0)
        {
            var o = new ushort[MipOffset(Mips)];
            var m = mip0;
            for (int k = 0, s = Side; k < Mips; k++, s >>= 1)
            {
                int at = MipOffset(k);
                for (int i = 0; i < m.Length; i++) o[at + i] = ToHalf(m[i]);
                if (s > 1) m = Halve(m, s);
            }
            return o;
        }

        public static ushort ToHalf(float f)
        {
            int b = BitConverter.SingleToInt32Bits(f);
            int s = (b >> 16) & 0x8000, e = ((b >> 23) & 0xff) - 112, m = b & 0x7fffff;
            if (e <= 0) return (ushort)s;
            if (e >= 31) return (ushort)(s | 0x7c00);
            int h = s | (e << 10) | (m >> 13), r = m & 0x1fff;
            if (r > 0x1000 || (r == 0x1000 && (h & 1) != 0)) h++;
            return (ushort)h;
        }

        public static float FromHalf(ushort h)
        {
            int s = (h & 0x8000) << 16, e = (h >> 10) & 0x1f, m = h & 0x3ff;
            if (e == 0) return 0;
            return BitConverter.Int32BitsToSingle(s | ((e + 112) << 23) | (m << 13));
        }
    }
}
