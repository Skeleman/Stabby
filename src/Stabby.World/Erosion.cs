using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Stabby.World
{
    public static class Erosion
    {
        public const float MinLandHeight = 0.5f;
        public const float CorridorGradient = 0.003f;
        public const int OffshoreBlurPasses = 4;
        const float MaxDiffuseRate = 0.125f, LooseHardness = 0.1f, BreachM2 = 1e5f, RubbleGrade = 0.3f;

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

        public static void Run(WorldConfig c, WorldSketch s, MaterialLibrary lib, List<RockBody> bodies, RockMass rock, bool[] sea, float[] h, Func<WorldConfig, float[], bool[], ClimateField> climate, Sediment sed = null, ErosionLedger ledger = null)
        {
            var eruptions = new Eruptions(c, 1, s.Volcanoes, rock, sea);
            int n = c.Size, m = c.ErosionSize;
            int fine = Math.Min(c.FineSteps, c.ErosionSteps);
            if (m <= 0 || n <= m || n % m != 0)
            {
                ledger?.Open("early", n, c.CellMeters, h, sea);
                Steps(c, s, rock, sea, h, climate(c, h, sea), c.ErosionSteps - fine, 0, sed, null, ledger);
                ledger?.Open("late", n, c.CellMeters, h, sea);
                Steps(c, s, rock, sea, h, climate(c, h, sea), fine, c.ErosionSteps - fine, sed, null, ledger);
                SmoothRills(n, c.CellMeters, h, SeaOf(sea));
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
            var coarseRock = new RockMass(cc, f, bodies, lib, rock.Blocks);
            var coarseSea = SeaOf(cs.Land);
            var early = new Eruptions(cc, f, s.Volcanoes, coarseRock, coarseSea);
            var loose = new Sediment(m * m);
            ledger?.Open("coarse", m, cc.CellMeters, hc, coarseSea);
            var shore = Steps(cc, cs, coarseRock, coarseSea, hc, cl, c.ErosionSteps - fine, 0, null, null, ledger, loose);
            var grown = (float[])hc.Clone();
            ledger?.Open("fine", n, c.CellMeters, h, sea);
            for (int i = 0; i < m * m; i++) hc[i] = !coarseSea[i] ? hc[i] - start[i] : 0;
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
                    h[i] += Spline(hc, m, u, v);
                    sed?.Add(i, Bilerp(loose.Depth, a, m, tx, ty), Sediment.ColluviumGrade);
                }
            });
            eruptions.Enter(early, grown, h, f);
            ledger?.Note(ErosionLedger.Upsample, h, sea, null);
            if (fine > 0) Steps(c, s, rock, sea, h, p, fine, c.ErosionSteps - fine, sed, shore, ledger);
            else
                for (int i = 0; i < n * n; i++)
                    if (!sea[i]) h[i] = Math.Max(MinLandHeight, h[i]);
            var land = SeaOf(sea);
            SmoothRills(n, c.CellMeters, h, land);
            OpenMouths(n, h, land);
        }

        static float Spline(float[] v, int m, float x, float y)
        {
            int cx = Math.Max(1, Math.Min(m - 2, (int)(x + 0.5f))), cy = Math.Max(1, Math.Min(m - 2, (int)(y + 0.5f)));
            float tx = x - cx, ty = y - cy, sum = 0;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++) sum += v[(cy + dy) * m + cx + dx] * Bell(dx - tx) * Bell(dy - ty);
            return sum;
        }

        internal static float Bell(float d)
        {
            d = Math.Abs(d);
            return d < 0.5f ? 0.75f - d * d : d < 1.5f ? 0.5f * (1.5f - d) * (1.5f - d) : 0;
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

        public static void ClimateFactors(WorldConfig c, float precipitationMm, float temperatureC, out float erodibility, out float diffusion, out float slope, out float thresholdM3)
        {
            float w = Humidity(c, precipitationMm, temperatureC);
            erodibility = c.AridErodibility + (c.HumidErodibility - c.AridErodibility) * w;
            diffusion = c.AridDiffusion + (c.HumidDiffusion - c.AridDiffusion) * w;
            slope = c.AridSlope + (c.HumidSlope - c.AridSlope) * w;
            float dry = Math.Max(0, 1 - 2 * w);
            thresholdM3 = c.AridThresholdM2 * c.ErosionRainMm / 1000f * dry * dry;
        }

        const int RillPasses = 6;
        const float SpikeStep = 0.3f;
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
                Parallel.For(3, n - 3, y =>
                {
                    for (int x = 3; x < n - 3; x++)
                    {
                        int i = y * n + x;
                        if (!land[i]) continue;
                        float crest = Math.Max(0, -Math.Min(Rill(src, i, 1), Rill(src, i, n)));
                        if (crest > 0) crest *= SpikeStep * RillGate(src, i, n, cm);
                        float bank = Math.Max(Math.Max(Bank(src, land, i, 1, n, cm), Bank(src, land, i, -1, n, cm)), Math.Max(Bank(src, land, i, n, n, cm), Bank(src, land, i, -n, n, cm)));
                        float cut = Math.Max(crest, bank);
                        if (cut > 0) h[i] = Math.Max(MinLandHeight, src[i] - cut);
                    }
                });
            }
        }

        const float MouthM = 3f;

        static void OpenMouths(int n, float[] h, bool[] land)
        {
            for (int y = 1; y < n - 1; y++)
                for (int x = 1; x < n - 1; x++)
                {
                    int i = y * n + x, bank = -1;
                    if (!land[i] || h[i] > MouthM) continue;
                    for (int k = 0; k < 8 && bank != -2; k++)
                    {
                        int dx = Grid.DX[k], dy = Grid.DY[k], j = i + dy * n + dx;
                        if (land[j]) continue;
                        if (dx == 0 || dy == 0) { bank = -2; continue; }
                        int a = i + dx, b = i + dy * n, low = h[a] <= h[b] ? a : b;
                        if (bank < 0 || h[low] < h[bank]) bank = low;
                    }
                    if (bank >= 0) h[bank] = Math.Min(h[bank], h[i]);
                }
        }

        static float Bank(float[] h, bool[] land, int i, int s, int n, float cm)
        {
            int floor = i + s;
            if (!land[floor] || h[i] <= h[floor] || h[i] > h[floor + s]) return 0;
            float e = Rill(h, floor, Math.Abs(s));
            return e <= 0 ? 0 : Math.Min(e, h[i] - h[floor]) * RillGate(h, floor, n, cm);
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
                Size = m, Land = new bool[m * m], Uplift = new float[m * m], Rise = new float[m * m], Coast = new float[m * m],
                Beach = new float[m * m], Cliff = new float[m * m], Landmark = new bool[m * m],
            };
            float half = (f - 1) * 0.5f, area = f * f;
            foreach (var hl in s.Highlands)
                cs.Highlands.Add(new HighlandSketch { Plateau = hl.Plateau, X = (hl.X - half) / f, Y = (hl.Y - half) / f, Radius = hl.Radius / f });
            Parallel.For(0, m, cy =>
            {
                for (int cx = 0; cx < m; cx++)
                {
                    int land = 0;
                    float up = 0, rise = 0, coast = 0, beach = 0, cliff = 0;
                    for (int dy = 0; dy < f; dy++)
                        for (int dx = 0; dx < f; dx++)
                        {
                            int i = (cy * f + dy) * n + cx * f + dx;
                            if (s.Land[i]) land++;
                            if (s.Landmark[i]) cs.Landmark[cy * m + cx] = true;
                            up += s.Uplift[i]; rise += s.Rise[i]; coast += s.Coast[i]; beach += s.Beach[i]; cliff += s.Cliff[i];
                        }
                    int ci = cy * m + cx;
                    cs.Land[ci] = 2 * land > f * f;
                    cs.Uplift[ci] = up / area; cs.Rise[ci] = rise / area; cs.Coast[ci] = coast / area / f;
                    cs.Beach[ci] = beach / area; cs.Cliff[ci] = cliff / area;
                }
            });
            return cs;
        }

        static double Breach(WorldConfig c, int[] stack, int[] recv, bool[] sea, float[] before, float[] h, float[] flux, Sediment sed, float[] q, float least)
        {
            double cut = 0;
            for (int k = stack.Length - 1; k >= 0; k--)
            {
                int i = stack[k], r = recv[i];
                if (sea[i] || sea[r] || h[r] <= h[i] || before[r] > before[i] || q[i] < least) continue;
                if (flux != null) flux[r] += (h[r] - h[i]) * c.CellMeters * c.CellMeters;
                sed?.Strip(r, h[r] - h[i]);
                cut += h[r] - h[i];
                h[r] = h[i];
            }
            return cut * c.CellMeters * c.CellMeters;
        }

        static BlockFailure Steps(WorldConfig c, WorldSketch s, RockMass rock, bool[] sea, float[] h, ClimateField climate, int steps, int done, Sediment sed = null, BlockFailure coarse = null, ErosionLedger ledger = null, Sediment deposit = null)
        {
            float[] precipitationMm = climate.PrecipitationMm;
            int n = c.Size;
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
            Parallel.For(0, n * n, i =>
            {
                float m = s.Coast[i] * c.CellMeters;
                float w = s.Beach[i] * (1 - Grid.Smoothstep(0.5f, 1f, m / c.BeachMeters));
                beachCap[i] = BeachCap(c, m) + (1 - w) * 1e6f;
                ClimateFactors(c, precipitationMm[i], climate.TemperatureC[i], out float ke, out float kd, out float ks, out float qc);
                slope[i] = c.MaxSlope * ks;
                erod[i] = c.Erodibility * ke;
                diffuse[i] = kd;
                threshold[i] = qc;
            });

            var hard = new float[n * n];
            var blocks = new BlockFailure(c, rock, sea, slope, s.Landmark);
            var plucked = new float[n * n];
            var lift = blocks.Rise(s);
            if (coarse != null) blocks.Enter(coarse.Gone, coarse.Notch, h);
            ledger?.Note(ErosionLedger.Waves, h, sea, null);
            var exposure = new ExposureLoss(c, sea, diffuse, climate.TemperatureC);
            float stream = BlockFailure.StreamM2 * c.ErosionRainMm / 1000;
            float dt = c.TimeStepYears, rate = c.PlateUplift ? c.PlateUpliftRate : c.MaxUplift;
            var scratch = new DrainageScratch(n);
            var src = new float[n * n];
            var power = new float[n * n];
            var flux = new float[n * n];
            var pool = new float[n * n];
            var silt = new PoolSilt(n);
            var open = new float[n * n];
            var ground = deposit ?? sed;
            float area = c.CellMeters * c.CellMeters;
            var face = new float[n * n];
            for (int step = 0; step < steps; step++)
            {
                rock.Years = (done + step + 1) * dt;
                bool rec = sed != null && done + step >= c.ErosionSteps - c.FineSteps, net = deposit != null && !rec;
                ledger?.Step(flux);
                blocks.Waves(h, rec ? sed : null, done + step);
                ledger?.Note(ErosionLedger.Waves, h, sea, flux);
                var filled = Drainage.Fill(h, sea, n, 1e-3f, scratch);
                var recv = Drainage.Receivers(filled, sea, n, c.CellMeters, scratch.Recv);
                var stack = Drainage.Stack(recv, n, scratch);
                var q = Drainage.Accumulate(stack, recv, runoff, scratch.Acc);

                var kf = src;
                Parallel.For(0, n, y =>
                {
                    for (int i = y * n, end = i + n; i < end; i++)
                    {
                        if (sea[i]) { hard[i] = 0; continue; }
                        hard[i] = rock.Bulk(i, h[i]);
                        pool[i] = filled[i] - h[i] > 0.01f ? filled[i] + lift[i] * rate * dt : float.MinValue;
                        h[i] += lift[i] * rate * dt;
                        int r = recv[i];
                        if (r == i) continue;
                        power[i] = erod[i] * dt * (float)FMath.Pow(Math.Max(c.ThresholdFloor * q[i], q[i] - threshold[i]), c.AreaExponent);
                    }
                });
                ledger?.Note(ErosionLedger.Uplift, h, sea, flux);
                blocks.Share(hard, h);
                Parallel.For(0, n * n, i =>
                {
                    if (!sea[i] && recv[i] != i) kf[i] = rock.Softness(hard[i]) * power[i] / Drainage.StepLength(n, i, recv[i], c.CellMeters);
                });
                if (rec) Array.Copy(h, sed.Scratch, h.Length);

                foreach (int i in stack)
                {
                    int r = recv[i];
                    if (r == i || sea[i]) continue;
                    if (pool[i] > h[i]) continue;
                    float hr = !sea[r] ? h[r] : q[i] < stream ? Math.Max(s.Cliff[i], blocks.Bluff(i, r)) * h[i] : 0;
                    if (h[i] <= hr) continue;
                    float len = Drainage.StepLength(n, i, r, c.CellMeters);
                    float f = kf[i], h0 = h[i];
                    float bed = rec && sed.Grain[i] < RubbleGrade * sed.Depth[i] ? Math.Max(hr, h[i] - sed.Depth[i]) : h[i];
                    if (bed < h[i])
                    {
                        float loose = rock.Softness(LooseHardness) * power[i] / len, gone = (h[i] + loose * hr) / (1 + loose);
                        f *= gone >= bed ? 0 : 1 - (h[i] - bed) / (loose * Math.Max(1e-3f, bed - hr));
                        h[i] = Math.Max(bed, gone);
                    }
                    if (f > 0) h[i] = Math.Max(hr, (h[i] + f * hr) / (1 + f));
                    if (RockMass.Hold(c, hard[i]) < c.StandHold)
                    {
                        float top = h[i];
                        h[i] = rock.SoftTop(c, i, hr, h[i], len, slope[i]);
                        ledger?.Shift(ErosionLedger.River, ErosionLedger.SoftTrim, top - h[i]);
                    }
                    flux[i] = (h0 - h[i]) * area;
                    ground?.Strip(i, h0 - h[i]);
                }
                if (net) Array.Copy(h, ground.Scratch, h.Length);

                ledger?.Note(ErosionLedger.River, h, sea, flux);
                blocks.Carry(h, src, recv, flux, q, hard);
                ledger?.Note(ErosionLedger.Carry, h, sea, flux);
                Breach(c, stack, recv, sea, src, h, plucked, null, q, 0);
                ledger?.Note(ErosionLedger.Breach, h, sea, flux);
                Array.Copy(h, open, h.Length);
                for (int pass = 0; pass < c.BlockPasses; pass++)
                {
                    double lost = blocks.Pass(h, src, q, power, done + step, pass == 0, flux, rec ? sed : null, pass == 0 ? plucked : null);
                    ledger?.Out(ErosionLedger.Falls, true, lost);
                    ledger?.Drop(ErosionLedger.Falls, blocks.HeldM3);
                }
                Parallel.For(0, n * n, i =>
                {
                    flux[i] += plucked[i];
                    plucked[i] = 0;
                });
                ledger?.Note(ErosionLedger.Falls, h, sea, flux);
                if (c.ExposureRate > 0) exposure.Pass(h, hard, flux, rec ? sed : null);
                ledger?.Note(ErosionLedger.Exposure, h, sea, flux);
                Breach(c, stack, recv, sea, open, h, flux, rec ? sed : null, q, 0);
                ledger?.Note(ErosionLedger.Breach, h, sea, flux);
                Sediment.Transport(c, n, stack, recv, sea, power, pool, h, flux, silt, rec ? sed : null, ledger);
                ledger?.Note(ErosionLedger.Transport, h, sea, flux);
                if (rec) Array.Copy(h, sed.Scratch, h.Length);
                blocks.Faces(s.Cliff, face);
                double crept = Diffuse(c, face, diffuse, hard, h, sea, src);
                ledger?.Note(ErosionLedger.Diffuse, h, sea, flux);
                ledger?.Out(ErosionLedger.Diffuse, true, crept);
                double dropped = Breach(c, stack, recv, sea, open, h, null, null, q, BreachM2 * c.ErosionRainMm / 1000);
                ledger?.Drop(ErosionLedger.Breach, dropped);
                ledger?.Note(ErosionLedger.Breach, h, sea, flux);
                if (rec)
                    Parallel.For(0, n * n, i =>
                    {
                        if (sea[i]) return;
                        float dh = h[i] - sed.Scratch[i];
                        if (dh > 0) sed.Add(i, dh, Sediment.ColluviumGrade);
                        else sed.Strip(i, -dh);
                    });
                var clamped = new double[n];
                Parallel.For(0, n, y =>
                {
                    for (int i = y * n, end = i + n; i < end; i++)
                    {
                        if (sea[i]) continue;
                        float to = Math.Max(MinLandHeight, Math.Min(h[i], beachCap[i]));
                        clamped[y] += h[i] - to;
                        h[i] = to;
                    }
                });
                ledger?.Drop(ErosionLedger.Clamp, clamped.Sum() * area);
                ledger?.Note(ErosionLedger.Clamp, h, sea, flux);
                if (net)
                    Parallel.For(0, n * n, i =>
                    {
                        if (sea[i]) return;
                        float dh = h[i] - ground.Scratch[i];
                        if (dh > 0) ground.Add(i, dh, Sediment.ColluviumGrade);
                        else ground.Strip(i, -dh);
                    });
                rock.Eruptions?.Erupt(done + step, h);
                ledger?.Note(ErosionLedger.Uplift, h, sea, flux);
            }
            if (sed != null)
            {
                Array.Copy(h, open, h.Length);
                var down = Drainage.Receivers(Drainage.Fill(h, sea, n, 1e-3f, scratch), sea, n, c.CellMeters, scratch.Recv);
                var order = Drainage.Stack(down, n, scratch);
                blocks.Edges(h);
                ledger?.Note(ErosionLedger.Edges, h, sea, flux);
                double breached = Breach(c, order, down, sea, open, h, null, null, open, float.MinValue);
                ledger?.Drop(ErosionLedger.Breach, breached);
                ledger?.Note(ErosionLedger.Breach, h, sea, flux);
                sed.Falls = blocks.Shown(sed);
                blocks.Standing(h, Overhangs.MinCutM, out sed.UndercutCells, out sed.UndercutM);
            }
            if (ground != null) ledger?.Loose(ground.Depth);
            return blocks;
        }

        const float ShoreCells = 2f, LakeBasinDepth = 25f, FlatGrade = 0.05f;

        public static void CarveLakes(WorldConfig c, WorldSketch s, bool[] sea, float[] h)
        {
            int n = c.Size;
            if (s.Lakes.Count == 0) return;
            DrainPads(n, s.Landmark, sea, h);
            var land = new bool[sea.Length];
            for (int i = 0; i < land.Length; i++) land[i] = !sea[i];
            var coast = WorldSketch.CoastDistance(n, land);
            foreach (var lake in s.Lakes)
            {
                int x0 = Math.Max(1, (int)(lake.X - 3 * lake.Radius)), x1 = Math.Min(n - 2, (int)(lake.X + 3 * lake.Radius));
                int y0 = Math.Max(1, (int)(lake.Y - 3 * lake.Radius)), y1 = Math.Min(n - 2, (int)(lake.Y + 3 * lake.Radius));
                float level = float.MaxValue;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float g = lake.Gap(x, y, 1);
                        if (g >= 0 && g < ShoreCells && !sea[y * n + x]) level = Math.Min(level, h[y * n + x]);
                    }
                if (level == float.MaxValue) continue;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        int i = y * n + x;
                        float g = Math.Max(lake.Gap(x, y, 1), ShoreCells - coast[i]);
                        if (g >= 0 || sea[i]) continue;
                        h[i] = Math.Min(h[i], level - 1f - LakeBasinDepth * Math.Min(1f, -3f * g / lake.Radius));
                    }
            }
            var graded = Drainage.Fill(h, sea, n, 1e-3f);
            for (int i = 0; i < n * n; i++)
                if (!sea[i] && graded[i] > h[i] && graded[i] - h[i] < FlatGrade) h[i] = graded[i];
        }

        static void DrainPads(int n, bool[] pad, bool[] sea, float[] h)
        {
            var level = Drainage.Fill(h, sea, n, 0f);
            var queue = new List<int>();
            for (int s = 0; s < n * n; s++)
            {
                if (!pad[s] || sea[s] || level[s] <= h[s]) continue;
                float lv = level[s];
                queue.Clear(); queue.Add(s); h[s] = lv;
                for (int q = 0; q < queue.Count; q++)
                {
                    int x = queue[q] % n, y = queue[q] / n;
                    for (int k = 0; k < 8; k++)
                    {
                        int nx = x + Grid.DX[k], ny = y + Grid.DY[k], j = ny * n + nx;
                        if (nx < 0 || ny < 0 || nx >= n || ny >= n || sea[j] || level[j] != lv || h[j] >= lv) continue;
                        h[j] = lv; queue.Add(j);
                    }
                }
            }
        }

        static double Diffuse(WorldConfig c, float[] face, float[] diffuse, float[] hard, float[] h, bool[] sea, float[] src)
        {
            int n = c.Size;
            var lost = new double[n];
            float k = c.Diffusion * c.TimeStepYears / (c.CellMeters * c.CellMeters);
            var rate = hard;
            Parallel.For(0, n * n, i => rate[i] = sea[i] ? 0 : Math.Min(MaxDiffuseRate, k * diffuse[i]) * RockMass.Erodible(hard[i]) * Math.Max(0, 1 - RockMass.Hold(c, hard[i]) / c.StandHold));
            for (int pass = 0, passes = c.PlateUplift ? Math.Max(1, (int)Math.Ceiling(Math.Min(k, MaxDiffuseRate) * c.PlateDiffusion / MaxDiffuseRate)) : 1; pass < passes; pass++)
            {
                Array.Copy(h, src, h.Length);
                Parallel.For(1, n - 1, y =>
                {
                    for (int x = 1; x < n - 1; x++)
                    {
                        int i = y * n + x;
                        if (sea[i]) continue;
                        float wi = rate[i], wall = face[i] * src[i], flux = 0;
                        flux += Flow(sea, src, rate, i, i - 1, wi, wall);
                        flux += Flow(sea, src, rate, i, i + 1, wi, wall);
                        flux += Flow(sea, src, rate, i, i - n, wi, wall);
                        flux += Flow(sea, src, rate, i, i + n, wi, wall);
                        h[i] = src[i] + flux;
                        for (int d = 0; d < 4; d++)
                        {
                            int j = d == 0 ? i - 1 : d == 1 ? i + 1 : d == 2 ? i - n : i + n;
                            if (sea[j]) lost[y] -= Flow(sea, src, rate, i, j, wi, wall);
                        }
                    }
                });
            }
            double sum = 0;
            foreach (double v in lost) sum += v;
            return sum * c.CellMeters * c.CellMeters;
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
