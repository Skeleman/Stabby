using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Stabby.World
{
    sealed class ExposureLoss
    {
        static readonly float[] ReachM = { 12f, 30f, 60f };
        const float OpenGrade = 2f, ShareLo = 0.5f, ShareHi = 1f, FrostWarmC = 14f, FrostColdC = 2f, FrostShare = 0.6f;

        readonly WorldConfig c;
        readonly bool[] sea;
        readonly float[] climate;
        readonly int n, reach;
        readonly List<float> runs = new List<float>();
        readonly List<int[]> rings = new List<int[]>();
        readonly float[] src;

        public ExposureLoss(WorldConfig c, bool[] sea, float[] diffuse, float[] temperatureC)
        {
            this.c = c; this.sea = sea;
            n = c.Size;
            src = new float[n * n];
            climate = new float[n * n];
            int last = 0;
            foreach (float m in ReachM)
            {
                int r = Math.Max(1, (int)Math.Round(m / c.CellMeters)), diag = Math.Max(1, (int)Math.Round(0.7071f * r));
                if (r == last) continue;
                last = r;
                var ring = new int[8];
                for (int k = 0; k < 8; k++) ring[k] = (Grid.DY[k] * n + Grid.DX[k]) * (Grid.DX[k] != 0 && Grid.DY[k] != 0 ? diag : r);
                rings.Add(ring); runs.Add(r * c.CellMeters);
                reach = r;
            }
            Parallel.For(0, n * n, i => climate[i] = diffuse[i] * (1 + FrostShare * Grid.Smoothstep(FrostWarmC, FrostColdC, temperatureC[i])));
        }

        public void Pass(float[] h, float[] hard, float[] flux, Sediment sed)
        {
            Array.Copy(h, src, h.Length);
            float most = c.ExposureRate * c.TimeStepYears, area = c.CellMeters * c.CellMeters;
            Parallel.For(reach, n - reach, y =>
            {
                for (int i = y * n + reach, end = y * n + n - reach; i < end; i++)
                {
                    if (sea[i]) continue;
                    float loss = 0, drop = 0;
                    for (int r = 0; r < rings.Count; r++)
                    {
                        float share = 0, fall = 0, face = OpenGrade * runs[r];
                        foreach (int d in rings[r])
                        {
                            float v = src[i] - (sea[i + d] ? 0 : src[i + d]);
                            if (v <= 0) continue;
                            share += Math.Min(1, v / face); fall += v;
                        }
                        share = Grid.Smoothstep(ShareLo, ShareHi, share / 8);
                        loss += share; drop += share * fall / 8;
                    }
                    if (loss <= 0) continue;
                    drop /= loss;
                    loss *= most * climate[i] * RockMass.Erodible(hard[i]) / rings.Count;
                    loss /= 1 + loss / drop;
                    h[i] = src[i] - loss;
                    flux[i] += loss * area;
                    sed?.Strip(i, loss);
                }
            });
        }
    }
}
