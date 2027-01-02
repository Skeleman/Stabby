using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public readonly struct ClimateBelts
    {
        const int Samples = 256;
        const float EdgeShare = 0.05f;
        readonly float dirX, dirZ, perMeter, from, span;
        readonly uint bend;

        public ClimateBelts(WorldConfig c, bool[] land)
        {
            var rng = Rng.Stream(c.Seed, "warmth");
            float x, z, l;
            do { x = rng.Range(-1f, 1f); z = rng.Range(-1f, 1f); l = x * x + z * z; } while (l < 0.01f || l > 1f);
            l = (float)Math.Sqrt(l);
            (dirX, dirZ) = (x / l, z / l);
            bend = rng.NextU32();
            (from, span) = (0, 1);
            perMeter = c.ClimateBelts ? 1f / (c.Size * c.CellMeters) : 0;
            if (perMeter == 0) return;
            int n = c.Size, step = Math.Max(1, n / Samples);
            var along = new List<float>();
            for (int cz = step / 2; cz < n; cz += step)
                for (int cx = step / 2; cx < n; cx += step)
                    if (land[cz * n + cx]) along.Add(Along((cx + 0.5f) / n, (cz + 0.5f) / n));
            if (along.Count == 0) return;
            along.Sort();
            from = along[(int)(EdgeShare * (along.Count - 1))];
            span = Math.Max(0.1f, along[(int)((1 - EdgeShare) * (along.Count - 1))] - from);
        }

        float Along(float x, float z) => (x - 0.5f) * dirX + (z - 0.5f) * dirZ + 0.28f * Noise.Fbm(bend, x * 3.5f, z * 3.5f, 5);

        public bool Any => perMeter > 0;

        public float At(float xM, float zM) => (Along(xM * perMeter, zM * perMeter) - from) / span;

        public static float WarmerC(float at) =>
            5.5f * (Grid.Smoothstep(-0.05f, 0.22f, at) - 1) + 4f * Grid.Smoothstep(0.22f, 0.485f, at) + 15f * Grid.Smoothstep(0.485f, 0.59f, at);

        public static float RainFactor(float at) =>
            1 - 0.875f * Grid.Smoothstep(0.44f, 0.615f, at) + 0.775f * Grid.Smoothstep(0.65f, 0.74f, at) + 1.3f * Grid.Smoothstep(0.97f, 1.05f, at);
    }

    public sealed class ClimateField
    {
        public float[] TemperatureC;
        public float[] PrecipitationMm;

        public static float CoolingC(WorldConfig c, float heightM) => c.LapseRatePerMeter * Math.Max(0, heightM);

        public static float TemperatureAt(WorldConfig c, float heightM, float warmerC = 0) => c.SeaLevelTempC + warmerC - CoolingC(c, heightM);

        public static ClimateField Compute(WorldConfig c, float[] height, bool[] sea, ClimateBelts belts)
        {
            int n = c.Size;
            var f = new ClimateField { TemperatureC = new float[n * n] };
            var share = belts.Any ? new float[n * n] : null;
            Workers.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    int i = y * n + x;
                    if (share == null) { f.TemperatureC[i] = TemperatureAt(c, height[i]); continue; }
                    float at = belts.At((x + 0.5f) * c.CellMeters, (y + 0.5f) * c.CellMeters);
                    f.TemperatureC[i] = TemperatureAt(c, height[i], ClimateBelts.WarmerC(at));
                    share[i] = ClimateBelts.RainFactor(at);
                }
            });
            var p = Sweep(c, height, sea, share);
            if (share != null)
                Workers.For(0, n, y =>
                {
                    for (int i = y * n; i < (y + 1) * n; i++) p[i] = Math.Min(c.MaxRainMm, p[i] * share[i]);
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

        static float[] Sweep(WorldConfig c, float[] h, bool[] sea, float[] share)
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
                        float lift = share == null ? 1 : Math.Min(1, share[i]);
                        float rain = moisture * Math.Min(c.MaxRainMm, c.BaseRainMm + c.OrographicRainMm * rise * lift);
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
