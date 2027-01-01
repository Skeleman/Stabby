using System;

namespace Stabby.World
{
    public readonly struct Warmth
    {
        readonly float dirX, dirZ, perMeter;
        readonly uint bend;

        public Warmth(WorldConfig c)
        {
            var rng = Rng.Stream(c.Seed, "warmth");
            float x, z, l;
            do { x = rng.Range(-1f, 1f); z = rng.Range(-1f, 1f); l = x * x + z * z; } while (l < 0.01f || l > 1f);
            l = (float)Math.Sqrt(l);
            (dirX, dirZ) = (x / l, z / l);
            bend = rng.NextU32();
            perMeter = c.WarmRiseC > 0 ? 1f / (c.Size * c.CellMeters) : 0;
        }

        public float At(float xM, float zM)
        {
            if (perMeter == 0) return 0;
            float x = xM * perMeter, z = zM * perMeter;
            return Grid.Smoothstep(-0.07f, 0.35f, (x - 0.5f) * dirX + (z - 0.5f) * dirZ + 0.28f * Noise.Fbm(bend, x * 3.5f, z * 3.5f, 4));
        }

        public static float RainFactor(float warmth) =>
            1 - 0.78f * Grid.Smoothstep(0.2f, 0.5f, warmth) + 0.65f * Grid.Smoothstep(0.6f, 0.72f, warmth) + 1.9f * Grid.Smoothstep(0.88f, 1f, warmth);
    }

    public sealed class ClimateField
    {
        public float[] TemperatureC;
        public float[] PrecipitationMm;

        public static float TemperatureAt(WorldConfig c, float heightM, float warmth = 0) => c.SeaLevelTempC + c.WarmRiseC * warmth - c.LapseRatePerMeter * Math.Max(0, heightM);

        public static ClimateField Compute(WorldConfig c, float[] height, bool[] sea)
        {
            int n = c.Size;
            var f = new ClimateField { TemperatureC = new float[n * n] };
            var p = Sweep(c, height, sea);
            var warm = new Warmth(c);
            Workers.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    int i = y * n + x;
                    float w = warm.At((x + 0.5f) * c.CellMeters, (y + 0.5f) * c.CellMeters);
                    f.TemperatureC[i] = TemperatureAt(c, height[i], w);
                    p[i] = Math.Min(c.MaxRainMm, p[i] * Warmth.RainFactor(w));
                }
            });
            int r = Math.Max(1, (int)Math.Round(240f / c.CellMeters));
            f.PrecipitationMm = Blur(Blur(p, n, r), n, r);
            return f;
        }

        public static ClimateField Uniform(WorldConfig c, float[] height, float rainMm)
        {
            var f = new ClimateField { TemperatureC = new float[height.Length], PrecipitationMm = new float[height.Length] };
            for (int i = 0; i < height.Length; i++)
            {
                f.TemperatureC[i] = TemperatureAt(c, height[i]);
                f.PrecipitationMm[i] = rainMm;
            }
            return f;
        }

        static float[] Sweep(WorldConfig c, float[] h, bool[] sea)
        {
            int n = c.Size;
            var p = new float[n * n];
            float km = c.CellMeters / 1000f;
            int back = Math.Max(1, (int)Math.Round(c.UpwindMeters / c.CellMeters));
            var line_h = new float[n];
            for (int line = 0; line < n; line++)
            {
                float moisture = 1f;
                for (int t = 0; t < n; t++)
                {
                    int x, y;
                    switch (c.PrevailingWind)
                    {
                        case Wind.FromWest: x = t; y = line; break;
                        case Wind.FromEast: x = n - 1 - t; y = line; break;
                        case Wind.FromSouth: x = line; y = t; break;
                        default: x = line; y = n - 1 - t; break;
                    }
                    int i = y * n + x;
                    float hi = Math.Max(0, h[i]);
                    line_h[t] = hi;
                    if (sea[i])
                    {
                        moisture = Math.Min(1f, moisture + c.SeaRecharge * km);
                        p[i] = c.BaseRainMm * moisture;
                    }
                    else
                    {
                        float rise = Math.Max(0, hi - line_h[Math.Max(0, t - back)]) / (back * c.CellMeters);
                        float rain = moisture * Math.Min(c.MaxRainMm, c.BaseRainMm + c.OrographicRainMm * rise);
                        p[i] = rain;
                        moisture = Math.Max(0.05f, Math.Min(1f, moisture - rain * c.CellMeters / c.RainoutMm + c.LandRecharge * km));
                    }
                }
            }
            return p;
        }

        internal static float[] Blur(float[] src, int n, int r)
        {
            var tmp = new float[n * n];
            var dst = new float[n * n];
            Workers.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    float s = 0; int k = 0;
                    for (int d = -r; d <= r; d++) { int xx = x + d; if (xx < 0 || xx >= n) continue; s += src[y * n + xx]; k++; }
                    tmp[y * n + x] = s / k;
                }
            });
            Workers.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    float s = 0; int k = 0;
                    for (int d = -r; d <= r; d++) { int yy = y + d; if (yy < 0 || yy >= n) continue; s += tmp[yy * n + x]; k++; }
                    dst[y * n + x] = s / k;
                }
            });
            return dst;
        }
    }
}
