using System;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const int WeatherGrowth = 1, WeatherDust = 2, WeatherSalt = 3, WeatherSteps = 15, WeatherBlock = 8;
        public const float WeatherSaltM = 160f, WeatherSaltStepM = 40f, WeatherBrineMm = SaltDryMm, WeatherMin = 0.05f;

        public static int WeatherKind(int code) => code >> 4;
        public static float WeatherAmount(int code) => (code & 15) / (float)WeatherSteps;

        public int WeatherAt(float x, float z)
        {
            var g = w.Weather ?? (w.Climate != null ? w.Weather = WeatherGrid(w) : null);
            if (g == null) return 0;
            int bn = (n + WeatherBlock - 1) / WeatherBlock;
            int bx = Math.Max(0, Math.Min(bn - 1, Cell(Math.Max(0, x)) / WeatherBlock)), bz = Math.Max(0, Math.Min(bn - 1, Cell(Math.Max(0, z)) / WeatherBlock));
            return g[bz * bn + bx];
        }

        public int WeatherOn(in ObjectInstance o)
        {
            int code = WeatherAt(o.X, o.Z);
            return o.Def == WalkwayDef() ? code >> 4 << 4 | (code & 15) / 5 : code;
        }

        public static byte[] WeatherGrid(GeneratedWorld w)
        {
            int n = w.Config.Size, bn = (n + WeatherBlock - 1) / WeatherBlock;
            float cm = w.Config.CellMeters;
            var g = new byte[bn * bn];
            for (int bz = 0; bz < bn; bz++)
                for (int bx = 0; bx < bn; bx++)
                    g[bz * bn + bx] = (byte)Weather(w, (bx + 0.5f) * WeatherBlock * cm, (bz + 0.5f) * WeatherBlock * cm);
            return g;
        }

        static int Weather(GeneratedWorld w, float x, float z)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters, worldM = n * cm;
            int Cell(float m) => Math.Min(n - 1, (int)(Math.Min(m, worldM - 1) / cm + 0.5f));
            int i = Cell(z) * n + Cell(x);
            float p = w.Climate.PrecipitationMm[i], t = w.Climate.TemperatureC[i];
            bool brine = p <= WeatherBrineMm;
            float near = w.Sea[i] || (brine && w.Water.Lake(i) >= 0) ? 0 : float.MaxValue;
            for (float r = WeatherSaltStepM; r <= WeatherSaltM && near > r; r += WeatherSaltStepM)
                for (int k = 0; k < 8; k++)
                {
                    FanDir(k, 0.70710678f, out float ux, out float uz);
                    float sx = x + ux * r, sz = z + uz * r;
                    if (sx < 0 || sz < 0 || sx >= worldM || sz >= worldM) continue;
                    int j = Cell(sz) * n + Cell(sx);
                    if (w.Sea[j] || (brine && w.Water.Lake(j) >= 0)) { near = r; break; }
                }
            if (near <= WeatherSaltM) return Code(WeatherSalt, 1 - 0.7f * near / WeatherSaltM);
            float moist = p / (300 + 40 * Math.Max(t, 0));
            float dust = Math.Max(Smooth(700, 200, p), Smooth(0.8f, 0.35f, moist));
            float growth = Smooth(0.9f, 1.6f, moist) * Smooth(-2, 4, t) * Smooth(34, 24, t);
            return dust >= growth ? Code(WeatherDust, dust) : Code(WeatherGrowth, growth);
        }

        static int Code(int kind, float amount)
        {
            int q = (int)Math.Round(Math.Max(0, Math.Min(1, amount)) * WeatherSteps);
            return amount < WeatherMin || q == 0 ? 0 : kind << 4 | q;
        }

        static float Smooth(float a, float b, float v)
        {
            float s = Math.Max(0, Math.Min(1, (v - a) / (b - a)));
            return s * s * (3 - 2 * s);
        }
    }
}
