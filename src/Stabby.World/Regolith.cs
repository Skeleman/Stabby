using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Stabby.World
{
    public sealed class Regolith
    {
        const float CardShare = 1f / 6, DiagShare = 1f / 12, SlideShare = 0.5f, CreepMost = 20f, DeepShare = 8f, SlideReachM = 45f, ThinM = 1e-4f, FaceMost = 4f, FailShare = 0.5f, SlipM = 0.01f;
        public const float LooseMaxM = 64f;

        readonly WorldConfig c;
        readonly RockMass rock;
        readonly bool[] sea;
        readonly int n, passes;
        readonly float[] sent, share, depth, grain, height;
        readonly double[] lost;
        readonly MinHeap slides = new MinHeap();

        public Regolith(WorldConfig c, RockMass rock, bool[] sea)
        {
            this.c = c;
            this.rock = rock;
            this.sea = sea;
            n = c.Size;
            passes = Math.Max(2, (int)Math.Ceiling(SlideReachM / c.CellMeters));
            sent = new float[n * n];
            share = new float[n * n];
            depth = new float[n * n];
            grain = new float[n * n];
            height = new float[n * n];
            lost = new double[n];
        }

        public void Produce(float[] h, Sediment g, float[] climate)
        {
            float most = c.RegolithRate * c.TimeStepYears, deep = DeepShare * c.RegolithDepthM, run = 2 * c.CellMeters;
            Parallel.For(1, n - 1, y =>
            {
                for (int i = y * n + 1, end = y * n + n - 1; i < end; i++)
                {
                    if (sea[i]) continue;
                    float d = g.Depth[i];
                    if (d >= deep) continue;
                    float hard = rock.Bulk(i, h[i] - d), sx = (h[i + 1] - h[i - 1]) / run, sy = (h[i + n] - h[i - n]) / run;
                    float s2 = sx * sx + sy * sy, face = Math.Min(FaceMost, (float)Math.Sqrt(1 + s2));
                    float stand = c.ReposeSlope + (c.MassRockSlope - c.ReposeSlope) * RockMass.Hold(c, hard), over = (float)Math.Sqrt(s2) - stand;
                    float fail = over > 0 ? Math.Min(c.RegolithDepthM * DeepShare - d, FailShare * over * c.CellMeters) : 0;
                    g.Add(i, most * face * climate[i] * RockMass.Erodible(hard) * (float)FMath.Exp(-d / c.RegolithDepthM) + fail, Sediment.TalusGrade(hard));
                }
            });
        }

        public double Creep(float[] h, Sediment g, float[] climate)
        {
            float k = c.Diffusion * c.TimeStepYears / (c.CellMeters * c.CellMeters), sc = c.ReposeSlope, cm = c.CellMeters;
            var D = g.Depth;
            var G = g.Grain;
            double gone = 0;
            for (int pass = 0; pass < passes; pass++)
            {
                Parallel.For(1, n - 1, y =>
                {
                    double off = 0;
                    for (int i = y * n + 1, end = y * n + n - 1; i < end; i++)
                    {
                        sent[i] = 0;
                        share[i] = 0;
                        float room = Math.Min(D[i], h[i] - Erosion.MinLandHeight);
                        if (sea[i] || room <= ThinM) continue;
                        float o = 0, wet = 0;
                        for (int d = 0; d < 8; d++)
                        {
                            int j = i + Grid.DY[d] * n + Grid.DX[d];
                            float m = Move(h, i, j, d, k * climate[i], sc, cm);
                            o += m;
                            if (sea[j]) wet += m;
                        }
                        if (o <= 0) continue;
                        float s = Math.Min(1f, room / o);
                        sent[i] = o;
                        share[i] = s;
                        off += wet * s;
                    }
                    lost[y] = off;
                });
                Parallel.For(1, n - 1, y =>
                {
                    for (int i = y * n + 1, end = y * n + n - 1; i < end; i++)
                    {
                        depth[i] = D[i];
                        grain[i] = G[i];
                        height[i] = h[i];
                        if (sea[i]) continue;
                        float loss = sent[i] * share[i], gain = 0, fine = 0;
                        for (int d = 0; d < 8; d++)
                        {
                            int j = i - Grid.DY[d] * n - Grid.DX[d];
                            if (sea[j] || share[j] <= 0) continue;
                            float m = share[j] * Move(h, j, i, d, k * climate[j], sc, cm);
                            if (m <= 0) continue;
                            gain += m;
                            fine += m * G[j] / D[j];
                        }
                        if (loss <= 0 && gain <= 0) continue;
                        float left = D[i] - loss;
                        depth[i] = Math.Max(0f, left + gain);
                        grain[i] = (left > 0 ? G[i] * left / D[i] : 0) + fine;
                        height[i] = h[i] - loss + gain;
                    }
                });
                Parallel.For(1, n - 1, y =>
                {
                    for (int i = y * n + 1, end = y * n + n - 1; i < end; i++)
                    {
                        if (sea[i]) continue;
                        D[i] = depth[i];
                        G[i] = grain[i];
                        h[i] = height[i];
                    }
                });
                foreach (double v in lost) gone += v;
                Array.Clear(lost, 0, n);
            }
            return gone * c.CellMeters * c.CellMeters;
        }

        public double Cascade(float[] h, Sediment g, int[] stack, int[] recv)
        {
            var D = g.Depth;
            var G = g.Grain;
            double gone = 0;
            for (int s = stack.Length - 1; s >= 0; s--)
            {
                int i = stack[s], r = recv[i];
                if (r == i || sea[i] || D[i] <= ThinM) continue;
                float rest = c.ReposeSlope * Drainage.StepLength(n, i, r, c.CellMeters), lr = sea[r] ? 0 : h[r];
                float m = Math.Min(D[i], sea[r] ? h[i] - lr - rest : 0.5f * (h[i] - lr - rest));
                if (m <= 0) continue;
                float grade = G[i] / D[i];
                g.Strip(i, m);
                h[i] -= m;
                if (sea[r]) { gone += m; continue; }
                g.Add(r, m, grade);
                h[r] += m;
            }
            return gone * c.CellMeters * c.CellMeters;
        }

        public void Settle(float[] h, Sediment g, float[] flux, float[] fall)
        {
            float cm = c.CellMeters, area = cm * cm;
            float Rise(int d) => c.ReposeSlope * cm * Grid.Dist[d];
            Parallel.For(0, n * n, i => height[i] = h[i] - g.Depth[i]);
            var rows = new List<(float To, int At)>[n];
            Parallel.For(1, n - 1, y =>
            {
                List<(float, int)> row = null;
                for (int i = y * n + 1, end = y * n + n - 1; i < end; i++)
                {
                    if (sea[i] || h[i] - height[i] < SlipM) continue;
                    float to = float.MaxValue;
                    for (int d = 0; d < 8; d++)
                    {
                        int j = i + Grid.DY[d] * n + Grid.DX[d];
                        to = Math.Min(to, (sea[j] ? 0 : h[j]) + Rise(d));
                    }
                    if (h[i] > to + SlipM) (row ??= new List<(float, int)>()).Add((to, i));
                }
                rows[y] = row;
            });
            slides.Clear();
            foreach (var row in rows)
                if (row != null)
                    foreach (var (to, i) in row) slides.Push(to, i);
            while (slides.Count > 0)
            {
                int i = slides.Pop(out float to), x = i % n, y = i / n;
                float at = Math.Max(height[i], to), m = h[i] - at;
                if (m <= SlipM) continue;
                g.Strip(i, m);
                h[i] = at;
                flux[i] += m * area;
                fall[i] += m * area;
                if (x < 1 || y < 1 || x >= n - 1 || y >= n - 1) continue;
                for (int d = 0; d < 8; d++)
                {
                    int j = i + Grid.DY[d] * n + Grid.DX[d];
                    if (!sea[j] && h[j] > at + Rise(d) + SlipM && h[j] - height[j] >= SlipM) slides.Push(at + Rise(d), j);
                }
            }
        }

        float Move(float[] h, int i, int j, int d, float k, float sc, float cm)
        {
            float drop = h[i] - (sea[j] ? 0 : h[j]);
            if (drop <= 0) return 0;
            bool diagonal = Grid.Dist[d] > 1.1f;
            float run = Grid.Dist[d] * cm, r = drop / run / sc, f = r < 1 ? Math.Min(CreepMost, 1f / (1f - r * r)) : CreepMost;
            float creep = (diagonal ? 2f : 4f) * k * drop * f, slide = r > 1 ? drop - sc * run : 0;
            return (diagonal ? DiagShare : CardShare) * Math.Min(SlideShare * drop, creep + slide);
        }

        public static byte Code(float depthM) => (byte)Math.Round(255f * Math.Sqrt(Math.Max(0f, Math.Min(LooseMaxM, depthM)) / LooseMaxM));

        public static float Depth(byte code)
        {
            float t = code / 255f;
            return LooseMaxM * t * t;
        }

        public static byte[] Codes(Sediment g, bool[] sea)
        {
            var b = new byte[g.Depth.Length];
            for (int i = 0; i < b.Length; i++) b[i] = sea[i] ? (byte)0 : Code(g.Depth[i]);
            return b;
        }
    }
}
