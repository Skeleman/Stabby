using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class ShoreDrift
    {
        public const float RiverSand = 0.15f, CliffSand = 0.35f;
        public const float SwashM = 60f;
        const float ReachM = 90f, WidestM = 240f, BermM = 2f, CoverM = 0.6f, LapM = 0.7f, ApronWidths = 3f;
        const float CalmLo = 0.45f, CalmHi = 0.6f, SteepGrade = 0.05f, LossShare = 0.01f, GrindShare = 0.01f, KeepShare = 0.2f;
        const int Passes = 400, NearReaches = 2, WideReaches = 6;

        readonly WorldConfig c;
        readonly BlockFailure blocks;
        readonly bool[] sea, pad, laid, beach, open;
        readonly int n, f, g;
        readonly float area;
        readonly float[] load, coarse, kept, rock, inland, offshore, carry;

        public ShoreDrift(WorldConfig c, BlockFailure blocks, bool[] sea, bool[] pad)
        {
            this.c = c; this.blocks = blocks; this.sea = sea; this.pad = pad;
            n = c.Size;
            f = Math.Max(1, (int)Math.Round(ReachM / c.CellMeters));
            g = (n + f - 1) / f;
            area = c.CellMeters * c.CellMeters;
            laid = new bool[n * n]; beach = new bool[n * n]; open = new bool[n * n];
            rock = new float[n * n]; inland = new float[n * n]; offshore = new float[n * n]; carry = new float[n * n];
            load = new float[g * g]; coarse = new float[g * g]; kept = new float[g * g];
        }

        public bool[] Beach => beach;
        public bool[] Laid => laid;

        public void Supply(int i, float m3, float grade)
        {
            int r = i / n / f * g + i % n / f;
            load[r] += m3;
            coarse[r] += m3 * grade;
        }

        public double Lay(float[] h, Sediment sed, float[] q)
        {
            float cm = c.CellMeters;
            for (int i = 0; i < open.Length; i++) open[i] = sea[i] || laid[i];
            WorldSketch.CoastDistance(n, open, false, rock);
            var calm = Calm(open);
            var near = new List<int>();
            float most = 1 + ApronWidths * WidestM / cm;
            for (int y = 2; y < n - 2; y++)
                for (int i = y * n + 2, end = y * n + n - 2; i < end; i++)
                    if (open[i] && rock[i] <= most) near.Add(i);
            var cells = near.ToArray();
            var width = new float[cells.Length];
            var key = new float[cells.Length];
            Workers.For(0, cells.Length, k =>
            {
                width[k] = WidestM * Shelter(Sample(calm, null, cells[k]));
                key[k] = rock[cells[k]];
            });
            var need = new float[g * g];
            var coast = new bool[g * g];
            for (int k = 0; k < cells.Length; k++)
            {
                int i = cells[k], r = Reach(i);
                float d = (rock[i] - 0.5f) * cm;
                coast[r] = true;
                if (d < width[k]) need[r] += Math.Max(0, Erosion.MinLandHeight + BermM / 2 - h[i]) * area;
                else need[r] += Apron(d, width[k]) * Math.Max(0, Bed(d - width[k]) - h[i]) * area;
            }
            var held = Drift(need, coast, calm, out var grade);
            var order = new int[cells.Length];
            for (int k = 0; k < order.Length; k++) order[k] = k;
            Array.Sort(key, order);
            double sand = 0;
            bool moved = false;
            var got = new float[cells.Length];
            Workers.For(0, cells.Length, k => got[k] = width[k] * Sample(held, coast, cells[k]));
            var waiting = new List<int>();
            bool Fill(int i)
            {
                if (!Joins(i)) return false;
                laid[i] = true; beach[i] = true; sea[i] = false; moved = true;
                float to = Erosion.MinLandHeight;
                sed.Add(i, to - h[i], Sample(grade, coast, i));
                h[i] = to;
                sand += to * area;
                return true;
            }
            foreach (int k in order)
            {
                int i = cells[k];
                float d = (rock[i] - 0.5f) * cm;
                if (laid[i])
                {
                    if (d < width[k]) continue;
                    laid[i] = false; beach[i] = false; sea[i] = true; moved = true;
                    sand -= h[i] * area;
                    sed.Strip(i, sed.Depth[i]);
                    h[i] = Bed(0);
                }
                else if (d < got[k] && !Fill(i)) waiting.Add(i);
            }
            for (int before = -1; waiting.Count != before;)
            {
                before = waiting.Count;
                waiting.RemoveAll(Fill);
            }
            Workers.Invoke(() => WorldSketch.CoastDistance(n, sea, true, inland), () => Erosion.Offshore(n, sea, offshore, carry));
            Workers.For(0, cells.Length, k =>
            {
                int i = cells[k];
                if (!sea[i] || got[k] <= 0) return;
                float to = Bed((offshore[i] - 1) * cm), d = (rock[i] - 0.5f) * cm, m = (to - h[i]) * Apron(d, got[k]);
                if (m <= 0) return;
                h[i] += m;
                sed.Add(i, m, Sample(grade, coast, i));
            });
            float flow = BlockFailure.StreamM2 * c.ErosionRainMm / 1000, swash = 1 + WidestM / cm;
            var rows = new double[n];
            Workers.For(2, n - 2, y =>
            {
                for (int i = y * n + 2, end = y * n + n - 2; i < end; i++)
                {
                    if (sea[i] || inland[i] > swash || pad != null && pad[i]) continue;
                    float full = Sample(held, coast, i), reach = WidestM * Shelter(Sample(calm, null, i)) * full, d = (inland[i] - 1) * cm;
                    if (d >= Math.Max(reach, SwashM * full) && !laid[i]) continue;
                    float mix = Sample(grade, coast, i), steep = c.BeachGrade + (SteepGrade - c.BeachGrade) * Grid.Smoothstep(Sediment.SandGrade, Sediment.GravelGrade, mix), to = Erosion.MinLandHeight + Math.Min(BermM, steep * d);
                    if (h[i] > Erosion.MinLandHeight + LapM + Math.Min(BermM, SteepGrade * inland[i] * cm) && !laid[i] || h[i] < to && q[i] >= flow) continue;
                    if (laid[i] || h[i] < to && d < reach)
                    {
                        rows[y] += (to - h[i]) * area;
                        sed.Strip(i, h[i] - to);
                        sed.Add(i, to - h[i], mix);
                        h[i] = to;
                    }
                    float cover = Math.Max(CoverM, sed.Depth[i]);
                    sed.Strip(i, sed.Depth[i]);
                    sed.Add(i, cover, mix);
                    beach[i] = true;
                }
            });
            foreach (double v in rows) sand += v;
            if (moved) blocks.Shift();
            return sand;
        }

        int Reach(int i) => i / n / f * g + i % n / f;

        float Bed(float d) => Erosion.WaveBase(c, d + c.CellMeters);

        static float Apron(float d, float width) => 1 - Grid.Smoothstep(width, ApronWidths * width + 1e-3f, d);

        bool Joins(int i)
        {
            if (pad != null && pad[i]) return false;
            int turns = 0;
            for (int d = 0; d < 8; d++) if (sea[i + Grid.DY[d] * n + Grid.DX[d]] != sea[i + Grid.DY[(d + 1) & 7] * n + Grid.DX[(d + 1) & 7]]) turns++;
            return turns == 2 || turns == 0 && !sea[i + 1];
        }

        float[] Calm(bool[] open)
        {
            var land = new float[g * g];
            Workers.For(0, g, ry =>
            {
                for (int rx = 0; rx < g; rx++)
                {
                    int dry = 0, all = 0;
                    for (int y = ry * f; y < Math.Min(n, ry * f + f); y++)
                        for (int x = rx * f; x < Math.Min(n, rx * f + f); x++) { all++; if (!open[y * n + x]) dry++; }
                    land[ry * g + rx] = (float)dry / all;
                }
            });
            var a = ClimateField.Blur(ClimateField.Blur(land, g, NearReaches), g, NearReaches);
            var b = ClimateField.Blur(ClimateField.Blur(land, g, WideReaches), g, WideReaches);
            for (int r = 0; r < a.Length; r++) a[r] = 0.5f * (a[r] + b[r]);
            return a;
        }

        static float Shelter(float share) => Grid.Smoothstep(CalmLo, CalmHi, share);

        int Beside(bool[] coast, int r, int d)
        {
            int x = r % g + Grid.DX[d], y = r / g + Grid.DY[d];
            return x >= 0 && y >= 0 && x < g && y < g && coast[y * g + x] ? y * g + x : -1;
        }

        float[] Drift(float[] need, bool[] coast, float[] calm, out float[] grade)
        {
            var list = new List<int>();
            for (int r = 0; r < need.Length; r++) if (coast[r]) list.Add(r);
            var at = list.ToArray();
            var ways = new int[g * g];
            foreach (int r in at)
                for (int d = 0; d < 8; d++) if (Beside(coast, r, d) >= 0) ways[r]++;
            var held = new float[g * g];
            var mix = new float[g * g];
            var next = new float[g * g];
            var nextMix = new float[g * g];
            for (int pass = 0; pass < Passes; pass++)
            {
                Workers.For(0, at.Length, k =>
                {
                    int r = at[k];
                    float take = Math.Min(load[r], need[r] - held[r]);
                    if (take > 0)
                    {
                        float q = coarse[r] / load[r];
                        held[r] += take;
                        mix[r] += take * q;
                        load[r] -= take;
                        coarse[r] = load[r] * q;
                    }
                });
                Workers.For(0, at.Length, k =>
                {
                    int r = at[k];
                    float s = KeepShare * load[r], m = KeepShare * coarse[r];
                    for (int d = 0; d < 8; d++)
                    {
                        int j = Beside(coast, r, d);
                        if (j < 0 || load[j] <= 0) continue;
                        float part = (1 - KeepShare) / ways[j];
                        s += part * load[j];
                        m += part * coarse[j];
                    }
                    float left = 1 - LossShare * (1 - Shelter(calm[r]));
                    s *= left; m *= left;
                    next[r] = s;
                    nextMix[r] = m + (s * Sediment.SandGrade - m) * GrindShare;
                });
                Workers.For(0, at.Length, k => { load[at[k]] = next[at[k]]; coarse[at[k]] = nextMix[at[k]]; });
            }
            grade = new float[g * g];
            for (int r = 0; r < held.Length; r++)
            {
                grade[r] = held[r] > 0 ? mix[r] / held[r] : Sediment.SandGrade;
                held[r] = kept[r] = Math.Max(kept[r], need[r] > 0 ? held[r] / need[r] : coast[r] ? Math.Min(1, load[r] / area) : 0);
                load[r] = 0;
                coarse[r] = 0;
            }
            return held;
        }

        float Sample(float[] v, bool[] mask, int i)
        {
            float u = Math.Max(0, Math.Min(g - 1.001f, (i % n + 0.5f) / f - 0.5f)), w = Math.Max(0, Math.Min(g - 1.001f, (i / n + 0.5f) / f - 0.5f));
            int x = (int)u, y = (int)w;
            float tx = u - x, ty = w - y, sum = 0, all = 0;
            for (int dy = 0; dy < 2; dy++)
                for (int dx = 0; dx < 2; dx++)
                {
                    int j = (y + dy) * g + x + dx;
                    if (mask != null && !mask[j]) continue;
                    float k = (dx == 0 ? 1 - tx : tx) * (dy == 0 ? 1 - ty : ty);
                    sum += k * v[j];
                    all += k;
                }
            if (all > 1e-6f || mask == null) return sum / all;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int a = i % n / f + dx, b = i / n / f + dy;
                    if (a < 0 || b < 0 || a >= g || b >= g || !mask[b * g + a]) continue;
                    sum += v[b * g + a];
                    all++;
                }
            return all > 0 ? sum / all : 0;
        }
    }
}
