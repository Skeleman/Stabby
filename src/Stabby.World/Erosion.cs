using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Stabby.World
{
    public static class Erosion
    {
        public const float MinLandHeight = 0.5f;
        public const float CorridorGradient = 0.003f;
        public const int OffshoreBlurPasses = 4;
        const float MaxDiffuseRate = 0.125f, EdgeFloor = 1e-4f;
        const int MaxMassCells = 32;

        public static float[] InitialHeight(WorldConfig c, WorldSketch s)
        {
            int n = c.Size;
            var h = new float[n * n];
            uint seed = Rng.Stream(c.Seed, "initial-height").NextU32();
            var sea = SeaOf(s.Land);
            var offshore = Offshore(n, sea);
            var inland = s.Coast;
            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    int i = y * n + x;
                    if (!s.Land[i])
                    {
                        h[i] = Seabed(c, s, seed, x, y, offshore[i] * c.CellMeters, s.Cliff[i], s.Beach[i]);
                        continue;
                    }
                    h[i] = 2f + s.Uplift[i] * (c.PlateUplift ? c.PlateStartRelief : c.InitialRelief) + 25f * (1 + Noise.Fbm(seed, x * 16f / n, y * 16f / n, 3));
                    float m = inland[i] * c.CellMeters;
                    if (s.Cliff[i] > 0)
                    {
                        float rise = Math.Max(0, c.CliffRise * Math.Min(1, m / c.CliffTiltMeters)
                            + 0.25f * c.CliffRise * Noise.Fbm(seed ^ 0xC11Fu, x * 12f / n, y * 12f / n, 3));
                        float step = rise / c.CliffStepMeters, tread = (float)Math.Floor(step);
                        float top = c.PlateauHeight + c.CliffStepMeters * (tread + Grid.Smoothstep(0.7f, 1f, step - tread))
                            + 3f * Noise.Fbm(seed ^ 0x7AB1u, x * 48f / n, y * 48f / n, 4);
                        h[i] += (top - h[i]) * s.Cliff[i];
                    }
                    float beach = s.Beach[i] * (1 - Grid.Smoothstep(0.5f, 1f, m / c.BeachMeters));
                    if (beach > 0) h[i] += (Math.Min(h[i], BeachCap(c, m)) - h[i]) * beach;
                    if (s.Land[i] && s.Valley[i] > 0)
                    {
                        float floor = 1f + s.ValleyRun[i] * c.CellMeters * CorridorGradient;
                        h[i] += (Math.Min(h[i], floor) - h[i]) * s.Valley[i];
                    }
                }
            });
            AddSeaRidges(c, s, h, seed ^ 0x51DEu);
            SmoothSeabed(n, h, sea);
            return h;
        }

        public static void DeepenNearShore(WorldConfig c, bool[] sea, float[] h)
        {
            var offshore = Offshore(c.Size, sea);
            for (int i = 0; i < h.Length; i++)
                if (sea[i]) h[i] -= c.NearShoreDepth * (1 - (float)FMath.Exp(-offshore[i] * c.CellMeters / c.NearShoreMeters));
        }

        public static float[] Offshore(int n, bool[] sea)
        {
            var d = WorldSketch.CoastDistance(n, sea);
            var src = new float[d.Length];
            for (int pass = 0; pass < OffshoreBlurPasses; pass++)
            {
                Array.Copy(d, src, d.Length);
                Parallel.For(1, n - 1, y =>
                {
                    for (int x = 1; x < n - 1; x++)
                    {
                        int i = y * n + x;
                        if (!sea[i]) continue;
                        float sum = 0;
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++) sum += src[i + dy * n + dx];
                        d[i] = sum / 9;
                    }
                });
            }
            return d;
        }

        static float BeachCap(WorldConfig c, float metersInland) => MinLandHeight + c.BeachGrade * metersInland;

        static float Seabed(WorldConfig c, WorldSketch s, uint seed, int x, int y, float d, float cliff, float beach)
        {
            int n = c.Size;
            float shelf = c.ShelfMeters * (1 - 0.85f * cliff) * (1 + beach);
            float depth = c.ShelfDepth * Grid.Smoothstep(0, shelf, d)
                + (c.DeepDepth - c.ShelfDepth) * Grid.Smoothstep(shelf, shelf + c.SlopeMeters, d)
                + c.CliffFootDepth * cliff;
            depth *= 1 + 0.25f * Noise.Fbm(seed ^ 0x5EAu, x * 10f / n, y * 10f / n, 4);
            return -1f - depth;
        }

        static void AddSeaRidges(WorldConfig c, WorldSketch s, float[] h, uint seed)
        {
            int n = c.Size;
            foreach (var r in s.Ranges)
            {
                int last = r.X.Length - 1;
                if (last < 1) continue;
                float total = 0;
                for (int p = 1; p <= last; p++) total += Dist(r.X[p] - r.X[p - 1], r.Y[p] - r.Y[p - 1]);
                float reach = c.RidgeReach * total, width = 3 * r.Width;
                for (int end = 0; end < 2; end++)
                {
                    int a = end == 0 ? 0 : last, b = end == 0 ? 1 : last - 1;
                    float ex = r.X[a], ey = r.Y[a], dx = ex - r.X[b], dy = ey - r.Y[b], dl = Dist(dx, dy);
                    if (dl < 1e-3f) continue;
                    dx /= dl; dy /= dl;
                    uint sd = seed + (uint)end * 7919u;
                    float span = reach + width;
                    int x0 = Math.Max(0, (int)(ex - span)), x1 = Math.Min(n - 1, (int)(ex + span));
                    int y0 = Math.Max(0, (int)(ey - span)), y1 = Math.Min(n - 1, (int)(ey + span));
                    for (int y = y0; y <= y1; y++)
                        for (int x = x0; x <= x1; x++)
                        {
                            int i = y * n + x;
                            if (s.Land[i]) continue;
                            float px = x - ex, py = y - ey;
                            float t = px * dx + py * dy;
                            if (t <= -width || t >= reach) continue;
                            float side = px * -dy + py * dx;
                            side += r.Width * 1.5f * Noise.Fbm(sd, t * 3f / n + ex * 0.01f, ey * 0.01f, 2);
                            float across = 1 - Grid.Smoothstep(0, width, Math.Abs(side));
                            float run = Math.Max(0, t) / reach;
                            float w = across * Grid.Smoothstep(-width, width, t) * (1 - Grid.Smoothstep(0.5f, 1f, run));
                            if (w <= 0) continue;
                            float crest = -c.RidgeCrestDepth - c.ShelfDepth * run;
                            if (crest > h[i]) h[i] = Math.Min(-1f, h[i] + (crest - h[i]) * w);
                        }
                }
            }
        }

        static void SmoothSeabed(int n, float[] h, bool[] sea)
        {
            var src = new float[h.Length];
            for (int pass = 0; pass < 3; pass++)
            {
                Array.Copy(h, src, h.Length);
                Parallel.For(1, n - 1, y =>
                {
                    for (int x = 1; x < n - 1; x++)
                    {
                        int i = y * n + x;
                        float blend = sea[i] ? Grid.Smoothstep(6f, 14f, -src[i]) : 0;
                        if (blend <= 0) continue;
                        float sum = 0; int count = 0;
                        for (int k = 0; k < 8; k++)
                        {
                            int j = i + Grid.DY[k] * n + Grid.DX[k];
                            if (sea[j]) { sum += src[j]; count++; }
                        }
                        h[i] = Math.Min(-1f, src[i] + ((src[i] + sum) / (1 + count) - src[i]) * blend);
                    }
                });
            }
        }

        static float Dist(float x, float y) => (float)Math.Sqrt(x * x + y * y);

        public static void Run(WorldConfig c, WorldSketch s, MaterialLibrary lib, List<RockBody> bodies, RockMass rock, float[] h, Func<WorldConfig, float[], bool[], ClimateField> climate, Sediment sed = null, float[] cut = null)
        {
            int n = c.Size, m = c.ErosionSize;
            int fine = Math.Min(c.FineSteps, c.ErosionSteps);
            if (m <= 0 || n <= m || n % m != 0)
            {
                var sea = SeaOf(s.Land);
                Steps(c, s, rock, h, climate(c, h, sea), c.ErosionSteps - fine, 0, sed);
                Steps(c, s, rock, h, climate(c, h, sea), fine, c.ErosionSteps - fine, sed, cut);
                SmoothRills(n, c.CellMeters, h, s.Land);
                return;
            }
            int f = n / m;
            var cc = c.Clone();
            cc.Size = m;
            cc.CellMeters = c.CellMeters * f;
            var cs = Coarse(s, f, m);
            var hc = new float[m * m];
            Parallel.For(0, m, cy =>
            {
                for (int cx = 0; cx < m; cx++)
                {
                    int ci = cy * m + cx;
                    bool land = cs.Land[ci];
                    double sum = 0; int count = 0;
                    for (int dy = 0; dy < f; dy++)
                        for (int dx = 0; dx < f; dx++)
                        {
                            int i = (cy * f + dy) * n + cx * f + dx;
                            if (s.Land[i] != land) continue;
                            sum += h[i]; count++;
                        }
                    hc[ci] = (float)(sum / count);
                }
            });
            var cl = climate(cc, hc, SeaOf(cs.Land));
            float[] pc = cl.PrecipitationMm, tc = cl.TemperatureC;
            var start = (float[])hc.Clone();
            var coarseRock = new RockMass(cc, f, bodies, lib);
            Steps(cc, cs, coarseRock, hc, cl, c.ErosionSteps - fine, 0);
            var holdC = new float[m * m];
            Parallel.For(0, m * m, i => holdC[i] = cs.Land[i] ? RockMass.Hold(c, coarseRock.Hardness(i, hc[i])) : 0);
            for (int i = 0; i < m * m; i++) hc[i] = cs.Land[i] ? hc[i] - start[i] : 0;
            rock.Years = (c.ErosionSteps - fine) * c.TimeStepYears;
            var p = fine > 0 ? new ClimateField { PrecipitationMm = new float[n * n], TemperatureC = new float[n * n] } : null;
            float half = (f - 1) * 0.5f;
            Parallel.For(0, n, y =>
            {
                float v = Math.Max(0, Math.Min(m - 1, (y - half) / f));
                int y0 = Math.Min(m - 2, (int)v);
                float ty = v - y0;
                for (int x = 0; x < n; x++)
                {
                    int i = y * n + x;
                    float u = Math.Max(0, Math.Min(m - 1, (x - half) / f));
                    int x0 = Math.Min(m - 2, (int)u);
                    float tx = u - x0;
                    int a = y0 * m + x0;
                    if (p != null)
                    {
                        p.PrecipitationMm[i] = Bilerp(pc, a, m, tx, ty);
                        p.TemperatureC[i] = Bilerp(tc, a, m, tx, ty);
                    }
                    if (!s.Land[i]) continue;
                    float guess = Bilerp(hc, a, m, tx, ty);
                    float hold = RockMass.Hold(c, rock.Hardness(i, h[i] + guess));
                    float w0 = (1 - tx) * (1 - ty) * Edge(c, hold - holdC[a]), w1 = tx * (1 - ty) * Edge(c, hold - holdC[a + 1]);
                    float w2 = (1 - tx) * ty * Edge(c, hold - holdC[a + m]), w3 = tx * ty * Edge(c, hold - holdC[a + m + 1]), sum = w0 + w1 + w2 + w3;
                    h[i] += sum > EdgeFloor ? (w0 * hc[a] + w1 * hc[a + 1] + w2 * hc[a + m] + w3 * hc[a + m + 1]) / sum : guess;
                }
            });
            if (fine > 0) Steps(c, s, rock, h, p, fine, c.ErosionSteps - fine, sed, cut);
            else
                for (int i = 0; i < n * n; i++)
                    if (s.Land[i]) h[i] = Math.Max(MinLandHeight, h[i]);
            SmoothRills(n, c.CellMeters, h, s.Land);
        }

        static float Edge(WorldConfig c, float gap)
        {
            float q = gap * gap / (c.HoldEdgeWidth * c.HoldEdgeWidth);
            return 1f / (1f + q * q);
        }

        static float Bilerp(float[] v, int a, int m, float tx, float ty)
        {
            float top = v[a] + (v[a + 1] - v[a]) * tx, bottom = v[a + m] + (v[a + m + 1] - v[a + m]) * tx;
            return top + (bottom - top) * ty;
        }

        public static float Humidity(WorldConfig c, float precipitationMm, float temperatureC)
        {
            float demand = c.EvaporationMm + c.EvaporationPerC * Math.Max(0, temperatureC);
            return Grid.Smoothstep(c.AridMoisture, c.HumidMoisture, precipitationMm / demand);
        }

        public static void ClimateFactors(WorldConfig c, float precipitationMm, float temperatureC, out float erodibility, out float diffusion, out float slope, out float thresholdM3, out float floor)
        {
            float w = Humidity(c, precipitationMm, temperatureC);
            erodibility = c.AridErodibility + (c.HumidErodibility - c.AridErodibility) * w;
            diffusion = c.AridDiffusion + (c.HumidDiffusion - c.AridDiffusion) * w;
            slope = c.AridSlope + (c.HumidSlope - c.AridSlope) * w;
            float dry = Math.Max(0, 1 - 2 * w);
            thresholdM3 = c.AridThresholdM2 * c.ErosionRainMm / 1000f * dry * dry;
            floor = c.ThresholdFloor - (c.ThresholdFloor - c.AridThresholdFloor) * dry;
        }

        const int RillPasses = 4;
        public const float RillMaxCellM = 23f, RillSteepLo = 1f, RillSteepHi = 1.4f, RillCheckSlope = 0.7f, RillCheckShare = 0.005f;

        public static float RillGate(float[] h, int i, int n, float cm)
        {
            float gx = h[i + 1] - h[i - 1], gy = h[i + n] - h[i - n];
            return 1 - Grid.Smoothstep(RillSteepLo, RillSteepHi, (float)Math.Sqrt(gx * gx + gy * gy) / (2 * cm));
        }

        static void SmoothRills(int n, float cm, float[] h, bool[] land)
        {
            if (cm > RillMaxCellM) return;
            var src = new float[n * n];
            for (int pass = 0; pass < RillPasses; pass++)
            {
                Array.Copy(h, src, h.Length);
                Parallel.For(2, n - 2, y =>
                {
                    for (int x = 2; x < n - 2; x++)
                    {
                        int i = y * n + x;
                        if (!land[i] || !land[i - 1] || !land[i + 1] || !land[i - 2] || !land[i + 2] || !land[i - n] || !land[i + n] || !land[i - 2 * n] || !land[i + 2 * n]) continue;
                        float gate = RillGate(src, i, n, cm);
                        if (gate <= 0) continue;
                        float mx = Rill(src, i, 1), my = Rill(src, i, n);
                        if (mx > 0 && my > 0 && Sink(src, i, n)) continue;
                        h[i] = Math.Max(MinLandHeight, src[i] + 0.5f * gate * (Math.Abs(mx) > Math.Abs(my) ? mx : my));
                    }
                });
            }
        }

        public static bool Sink(float[] h, int i, int n)
        {
            float c = h[i];
            return c < h[i - 1] && c < h[i + 1] && c < h[i - n] && c < h[i + n] && c < h[i - n - 1] && c < h[i - n + 1] && c < h[i + n - 1] && c < h[i + n + 1];
        }

        public static float Rill(float[] h, int i, int s)
        {
            float a = h[i - s], b = h[i + s], c = h[i];
            if ((c - a) * (c - b) <= 0) return 0;
            float d1 = a + b - 2 * c, e = d1 - 0.25f * (h[i - 2 * s] + h[i + 2 * s] - 2 * c);
            return e * d1 > 0 ? e : 0;
        }

        static WorldSketch Coarse(WorldSketch s, int f, int m)
        {
            int n = s.Size;
            var cs = new WorldSketch
            {
                Size = m, Land = new bool[m * m], Uplift = new float[m * m], Coast = new float[m * m],
                Beach = new float[m * m], Cliff = new float[m * m],
            };
            float half = (f - 1) * 0.5f, area = f * f;
            foreach (var hl in s.Highlands)
                cs.Highlands.Add(new HighlandSketch { Plateau = hl.Plateau, X = (hl.X - half) / f, Y = (hl.Y - half) / f, Radius = hl.Radius / f });
            Parallel.For(0, m, cy =>
            {
                for (int cx = 0; cx < m; cx++)
                {
                    int land = 0;
                    float up = 0, coast = 0, beach = 0, cliff = 0;
                    for (int dy = 0; dy < f; dy++)
                        for (int dx = 0; dx < f; dx++)
                        {
                            int i = (cy * f + dy) * n + cx * f + dx;
                            if (s.Land[i]) land++;
                            up += s.Uplift[i]; coast += s.Coast[i]; beach += s.Beach[i]; cliff += s.Cliff[i];
                        }
                    int ci = cy * m + cx;
                    cs.Land[ci] = 2 * land > f * f;
                    cs.Uplift[ci] = up / area; cs.Coast[ci] = coast / area / f;
                    cs.Beach[ci] = beach / area; cs.Cliff[ci] = cliff / area;
                }
            });
            return cs;
        }

        static void Steps(WorldConfig c, WorldSketch s, RockMass rock, float[] h, ClimateField climate, int steps, int done, Sediment sed = null, float[] cut = null)
        {
            float[] precipitationMm = climate.PrecipitationMm;
            int n = c.Size;
            bool[] sea = SeaOf(s.Land);
            float cellArea = c.CellMeters * c.CellMeters;
            double sum = 0; int land = 0;
            for (int i = 0; i < n * n; i++) if (!sea[i]) { sum += precipitationMm[i]; land++; }
            float scale = land > 0 && sum > 0 ? (float)(c.ErosionRainMm * land / sum) : 0;
            var runoff = new float[n * n];
            for (int i = 0; i < n * n; i++) runoff[i] = sea[i] ? 0 : cellArea * precipitationMm[i] * scale / 1000f;

            var beachCap = new float[n * n];
            var slope = new float[n * n];
            var erod = new float[n * n];
            var diffuse = new float[n * n];
            var threshold = new float[n * n];
            var least = new float[n * n];
            Parallel.For(0, n * n, i =>
            {
                float m = s.Coast[i] * c.CellMeters;
                float w = s.Beach[i] * (1 - Grid.Smoothstep(0.5f, 1f, m / c.BeachMeters));
                beachCap[i] = BeachCap(c, m) + (1 - w) * 1e6f;
                ClimateFactors(c, precipitationMm[i], climate.TemperatureC[i], out float ke, out float kd, out float ks, out float qc, out least[i]);
                slope[i] = c.MaxSlope * ks;
                erod[i] = c.Erodibility * ke;
                diffuse[i] = kd;
                threshold[i] = qc;
            });

            var hard = new float[n * n];
            float dt = c.TimeStepYears, rate = c.PlateUplift ? c.PlateUpliftRate : c.MaxUplift;
            var scratch = new DrainageScratch(n);
            var src = new float[n * n];
            var power = new float[n * n];
            var flux = new float[n * n];
            for (int step = 0; step < steps; step++)
            {
                rock.Years = (done + step + 1) * dt;
                var filled = Drainage.Fill(h, sea, n, 1e-3f, scratch);
                var recv = Drainage.Receivers(filled, sea, n, c.CellMeters, scratch.Recv);
                var stack = Drainage.Stack(recv, n, scratch);
                var q = Drainage.Accumulate(stack, recv, runoff, scratch.Acc);

                bool rec = sed != null && done + step >= c.ErosionSteps - c.FineSteps;
                var kf = src;
                Parallel.For(0, n, y =>
                {
                    for (int i = y * n, end = i + n; i < end; i++)
                    {
                        if (sea[i]) { hard[i] = 0; continue; }
                        h[i] += s.Uplift[i] * rate * dt;
                        hard[i] = rock.Hardness(i, h[i]);
                        int r = recv[i];
                        if (r == i) continue;
                        power[i] = erod[i] * dt * (float)FMath.Pow(Math.Max(least[i] * q[i], q[i] - threshold[i]), c.AreaExponent);
                        kf[i] = rock.Softness(hard[i]) * power[i] / Drainage.StepLength(n, i, r, c.CellMeters);
                    }
                });
                if (rec) Array.Copy(h, sed.Scratch, h.Length);

                foreach (int i in stack)
                {
                    int r = recv[i];
                    if (r == i || sea[i]) continue;
                    if (filled[i] - h[i] > 0.01f) continue;
                    float hr = sea[r] ? s.Cliff[i] * h[i] : h[r];
                    if (h[i] <= hr) continue;
                    float len = Drainage.StepLength(n, i, r, c.CellMeters);
                    float f = kf[i], h0 = h[i];
                    h[i] = Math.Max(hr, (h[i] + f * hr) / (1 + f));
                    flux[i] = (h0 - h[i]) * c.CellMeters * c.CellMeters;
                    float top = rock.MaxTop(c, i, hr, h[i], len, slope[i]);
                    float held = Math.Min(h[i], hr + slope[i] * RockMass.SlopeFactor(c, hard[i]) * len);
                    if (top < held && RockMass.Hold(c, hard[i]) >= c.TalusHold) Talus(c, n, rock, recv, sea, q, h, i, held - top, top, rec ? sed : null, hard[i]);
                    if (top > hr + slope[i] * c.SoftRockSlope * len) top = Math.Min(top, MassTop(c, n, recv, sea, h, r, len, slope[i]));
                    if (rec && h[i] > top && !sea[r] && q[r] <= c.TalusChannelM3) sed.Add(r, h[i] - top, Sediment.TalusGrade(hard[i]));
                    h[i] = Math.Min(h[i], top);
                    if (cut != null) Undercut(c, n, rock, recv, sea, q, h, i, hr, len, slope[i], power[i], hard[i], cut, rec ? sed : null);
                    if (rec) sed.Strip(i, h0 - h[i]);
                }

                Sediment.Transport(c, n, stack, recv, sea, power, filled, h, flux, rec ? sed : null);
                if (rec) Array.Copy(h, sed.Scratch, h.Length);
                Diffuse(c, s, diffuse, hard, h, sea, src);
                if (rec)
                    Parallel.For(0, n * n, i =>
                    {
                        if (sea[i]) return;
                        float dh = h[i] - sed.Scratch[i];
                        if (dh > 0) sed.Add(i, dh, Sediment.ColluviumGrade);
                        else sed.Strip(i, -dh);
                    });
                Parallel.For(0, n, y =>
                {
                    for (int i = y * n, end = i + n; i < end; i++)
                        if (!sea[i]) h[i] = Math.Max(MinLandHeight, Math.Min(h[i], beachCap[i]));
                });
            }
        }

        const float ShoreCells = 2f, LakeBasinDepth = 25f, FlatGrade = 0.05f;

        public static void FlattenTableland(WorldConfig c, WorldSketch s, float[] h)
        {
            int n = c.Size;
            uint seed = Rng.Stream(c.Seed, "tableland").NextU32();
            foreach (var hl in s.Highlands)
            {
                if (!hl.Plateau) continue;
                int r = (int)Math.Ceiling(hl.Radius * 1.5f);
                int x0 = Math.Max(0, (int)hl.X - r), x1 = Math.Min(n - 1, (int)hl.X + r);
                int y0 = Math.Max(0, (int)hl.Y - r), y1 = Math.Min(n - 1, (int)hl.Y + r);
                double sum = 0; int count = 0;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                        if (s.Plateau[y * n + x] > 0.9f && Cone(s, x, y) == 0) { sum += h[y * n + x]; count++; }
                if (count == 0) continue;
                float summit = 0;
                for (int i = 0; i < n * n; i++)
                    if (Cone(s, i % n, i / n) > 0.99f) summit = Math.Max(summit, h[i]);
                float level = Math.Max((float)(sum / count), c.TablelandShare * summit);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        int i = y * n + x;
                        if (s.Plateau[i] <= 0 || !s.Land[i]) continue;
                        float d = (float)Math.Sqrt((x - hl.X) * (x - hl.X) + (y - hl.Y) * (y - hl.Y)) / hl.Radius;
                        float top = level * (1 - c.TablelandFall * d)
                            + c.TablelandRelief * (Noise.Fbm(seed, x * 14f / n, y * 14f / n, 3) + 0.3f * Noise.Fbm(seed ^ 0x9E37u, x * 48f / n, y * 48f / n, 4));
                        h[i] += (top - h[i]) * s.Plateau[i] * (top > h[i] ? 1 : 1 - Cone(s, x, y));
                    }
            }
        }

        static float Cone(WorldSketch s, int x, int y)
        {
            float w = 0;
            foreach (var hl in s.Highlands)
                if (!hl.Plateau)
                {
                    float d = (float)Math.Sqrt((x - hl.X) * (x - hl.X) + (y - hl.Y) * (y - hl.Y)) / hl.Radius;
                    w = Math.Max(w, 1 - Grid.Smoothstep(0.5f, 1f, d));
                }
            return w;
        }

        public static void CarveLakes(WorldConfig c, WorldSketch s, float[] h)
        {
            int n = c.Size;
            foreach (var lake in s.Lakes)
            {
                int x0 = Math.Max(1, (int)(lake.X - 3 * lake.Radius)), x1 = Math.Min(n - 2, (int)(lake.X + 3 * lake.Radius));
                int y0 = Math.Max(1, (int)(lake.Y - 3 * lake.Radius)), y1 = Math.Min(n - 2, (int)(lake.Y + 3 * lake.Radius));
                float level = float.MaxValue;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float g = lake.Gap(x, y, 1);
                        if (g >= 0 && g < ShoreCells && s.Land[y * n + x]) level = Math.Min(level, h[y * n + x]);
                    }
                if (level == float.MaxValue) continue;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float g = lake.Gap(x, y, 1);
                        int i = y * n + x;
                        if (g >= 0 || !s.Land[i]) continue;
                        h[i] = Math.Min(h[i], level - 1f - LakeBasinDepth * Math.Min(1f, -3f * g / lake.Radius));
                    }
            }
            if (s.Lakes.Count == 0) return;
            var sea = SeaOf(s.Land);
            var graded = Drainage.Fill(h, sea, n, 1e-3f);
            for (int i = 0; i < n * n; i++)
                if (!sea[i] && graded[i] > h[i] && graded[i] - h[i] < FlatGrade) h[i] = graded[i];
        }

        static float MassTop(WorldConfig c, int n, int[] recv, bool[] sea, float[] h, int j, float run, float slope)
        {
            int cells = Math.Min(MaxMassCells, (int)(c.MassRunM / c.CellMeters));
            for (int k = 0; k < cells && run < c.MassRunM; k++)
            {
                int r = recv[j];
                if (r == j || sea[r]) return float.MaxValue;
                run += Drainage.StepLength(n, j, r, c.CellMeters);
                j = r;
            }
            return h[j] + slope * c.MassRockSlope * run;
        }

        static void Undercut(WorldConfig c, int n, RockMass rock, int[] recv, bool[] sea, float[] q, float[] h, int i, float hr, float len, float slope, float power, float cap, float[] cut, Sediment sed)
        {
            float drop = h[i] - hr, mid = hr + 0.5f * drop, hold = RockMass.Hold(c, cap);
            bool face = drop > slope * c.SoftRockSlope * len, shore = sea[recv[i]];
            float wave = shore && face ? c.WaveCut * c.TimeStepYears * (1 - rock.Hardness(i, hr + MinLandHeight)) : 0;
            if (hold < c.TalusHold) { cut[i] = 0; h[i] = Math.Max(hr + MinLandHeight, h[i] - wave); return; }
            float grow = face ? c.UndercutRate * (rock.Softness(rock.Hardness(i, mid)) - rock.Softness(cap)) * power / len * drop + wave : 0;
            if (grow <= 0) { cut[i] = 0; return; }
            cut[i] += grow;
            if (cut[i] <= hold * (h[i] - mid)) return;
            float top = h[i] - Math.Min(1f, cut[i] / c.CellMeters) * (h[i] - mid);
            cut[i] = 0;
            Talus(c, n, rock, recv, sea, q, h, i, h[i] - top, top, sed, cap);
        }

        static void Talus(WorldConfig c, int n, RockMass rock, int[] recv, bool[] sea, float[] q, float[] h, int i, float load, float top, Sediment sed, float hard)
        {
            h[i] = top;
            for (int k = 0, j = i; k < c.TalusCells && load > 0; k++)
            {
                int r = recv[j];
                if (r == j || sea[r] || q[r] > c.TalusChannelM3) return;
                float rest = top - c.TalusRepose * Drainage.StepLength(n, j, r, c.CellMeters);
                if (rest <= h[r]) return;
                float add = Math.Min(load, rest - h[r]);
                if (RockMass.Hold(c, rock.Hardness(r, h[r] + add)) >= c.TalusHold) return;
                h[r] += add;
                sed?.Add(r, add, Sediment.TalusGrade(hard));
                load -= add;
                top = h[r];
                j = r;
            }
        }

        static void Diffuse(WorldConfig c, WorldSketch s, float[] diffuse, float[] hard, float[] h, bool[] sea, float[] src)
        {
            int n = c.Size;
            float k = c.Diffusion * c.TimeStepYears / (c.CellMeters * c.CellMeters);
            var rate = hard;
            Parallel.For(0, n * n, i => rate[i] = sea[i] ? 0 : Math.Min(MaxDiffuseRate, k * diffuse[i]) * RockMass.Erodible(hard[i]));
            for (int pass = 0, passes = c.PlateUplift ? Math.Max(1, (int)Math.Ceiling(Math.Min(k, MaxDiffuseRate) * c.PlateDiffusion / MaxDiffuseRate)) : 1; pass < passes; pass++)
            {
                Array.Copy(h, src, h.Length);
                Parallel.For(1, n - 1, y =>
                {
                    for (int x = 1; x < n - 1; x++)
                    {
                        int i = y * n + x;
                        if (sea[i]) continue;
                        float wi = rate[i], wall = s.Cliff[i] * src[i], flux = 0;
                        flux += Flow(sea, src, rate, i, i - 1, wi, wall);
                        flux += Flow(sea, src, rate, i, i + 1, wi, wall);
                        flux += Flow(sea, src, rate, i, i - n, wi, wall);
                        flux += Flow(sea, src, rate, i, i + n, wi, wall);
                        h[i] = src[i] + flux;
                    }
                });
            }
        }

        static float Flow(bool[] sea, float[] src, float[] rate, int i, int j, float wi, float wall) =>
            sea[j] ? wi * (wall - src[i]) : Math.Min(wi, rate[j]) * (src[j] - src[i]);

        public static bool[] SeaOf(bool[] land)
        {
            var sea = new bool[land.Length];
            for (int i = 0; i < land.Length; i++) sea[i] = !land[i];
            return sea;
        }
    }
}
