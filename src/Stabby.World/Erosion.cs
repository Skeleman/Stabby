using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Stabby.World
{
    public static class Erosion
    {
        public const float MinLandHeight = 0.5f;
        public const float CorridorGradient = 0.003f;
        public const int OffshoreBlurPasses = 4;
        public const float JointRun = 1.5f, JointFlow = 0.75f;
        const float MaxDiffuseRate = 0.125f, LooseHardness = 0.1f, BreachM2 = 1e5f, RubbleGrade = 0.3f;

        public static float[] InitialHeight(WorldConfig c, WorldSketch s)
        {
            int n = c.Size;
            var h = new float[n * n];
            uint seed = Rng.Stream(c.Seed, "initial-height").NextU32();
            var sea = SeaOf(s.Land);
            var offshore = Offshore(n, sea);
            var drape = ClimateField.Blur(s.Uplift, n, Math.Max(1, (int)(c.ShelfMeters / c.CellMeters)));
            Workers.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    int i = y * n + x;
                    if (!s.Land[i])
                    {
                        h[i] = Seabed(c, offshore[i] * c.CellMeters, drape[i]);
                        continue;
                    }
                    h[i] = 2f + s.Uplift[i] * (c.PlateUplift ? c.PlateStartRelief : c.InitialRelief) + 25f * (1 + Noise.Fbm(seed, x * 16f / n, y * 16f / n, 3));
                    if (s.Land[i] && s.Valley[i] > 0)
                    {
                        float floor = 1f + s.ValleyRun[i] * c.CellMeters * CorridorGradient;
                        h[i] += (Math.Min(h[i], floor) - h[i]) * s.Valley[i];
                    }
                }
            });
            return h;
        }

        public static float[] Offshore(int n, bool[] sea) => Offshore(n, sea, new float[n * n], new float[n * n]);

        public static float[] Offshore(int n, bool[] sea, float[] d, float[] src)
        {
            WorldSketch.CoastDistance(n, sea, false, d);
            for (int pass = 0; pass < OffshoreBlurPasses; pass++)
            {
                Array.Copy(d, src, d.Length);
                Workers.For(1, n - 1, y =>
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

        public static float WaveBase(WorldConfig c, float metres) => -1f - c.WaveBaseM * (1 - (float)FMath.Exp(-metres / c.WaveBaseMeters));

        static float Seabed(WorldConfig c, float d, float uplift)
        {
            float shelf = c.ShelfMeters;
            float depth = c.ShelfDepth * Grid.Smoothstep(0, shelf, d)
                + (c.DeepDepth - c.ShelfDepth) * Grid.Smoothstep(shelf, shelf + c.SlopeMeters, d);
            return -1f - depth * (1 - c.DrownedRelief * Grid.Smoothstep(0, 1, uplift));
        }

        static float Dist(float x, float y) => (float)Math.Sqrt(x * x + y * y);

        sealed class Level
        {
            public WorldConfig C;
            public WorldSketch S;
            public RockMass Rock;
            public Eruptions Lava;
            public Sediment Ground;
            public ClimateField Climate;
            public bool[] Sea, Wet;
            public float[] H, Start;
        }

        const int LeastStageCells = 16;
        const float LeastUnits = 4f;

        public static List<(int F, int Steps)> Plan(WorldConfig c)
        {
            var plan = new List<(int F, int Steps)>();
            int n = c.Size;
            for (int k = 0; k < c.ErosionStages.Length; k++)
            {
                var stage = c.ErosionStages[k];
                int f = k == c.ErosionStages.Length - 1 ? 1 : Math.Max(1, (int)Math.Round(stage.CellM / c.CellMeters)), at = plan.Count - 1;
                if (at >= 0) f = Math.Min(f, plan[at].F);
                while (f > 1 && (n % f != 0 || n / f < LeastStageCells || n * c.CellMeters < LeastUnits * Blocks.UnitM(c.CellMeters * f) || at >= 0 && plan[at].F % f != 0)) f--;
                if (at >= 0 && plan[at].F == f) plan[at] = (f, plan[at].Steps + c.StepsIn(stage.Years));
                else plan.Add((f, c.StepsIn(stage.Years)));
            }
            for (int at = plan.Count - 1, record = c.StepsIn(c.RecordYears); at > 0 && plan[at].Steps < record;)
            {
                int take = Math.Min(record - plan[at].Steps, plan[at - 1].Steps);
                plan[at] = (plan[at].F, plan[at].Steps + take);
                plan[at - 1] = (plan[at - 1].F, plan[at - 1].Steps - take);
                if (plan[at - 1].Steps == 0) plan.RemoveAt(--at);
            }
            return plan;
        }

        public static void Run(WorldConfig c, WorldSketch s, MaterialLibrary lib, List<RockBody> bodies, RockMass rock, bool[] sea, float[] h, Func<WorldConfig, float[], bool[], ClimateField> climate, Sediment sed = null, ErosionLedger ledger = null)
        {
            var eruptions = new Eruptions(c, 1, s.Volcanoes, rock, sea);
            var plan = Plan(c);
            int n = c.Size, done = 0;
            Level from = null;
            BlockFailure blocks = null;
            for (int k = 0; k < plan.Count; k++)
            {
                int f = plan[k].F;
                bool last = k == plan.Count - 1;
                string name = "stage " + (k + 1).ToString(CultureInfo.InvariantCulture);
                ErosionCost.Open(name, n / f, c.CellMeters * f);
                var to = last ? new Level { C = c, S = s, Rock = rock, Lava = eruptions, Ground = sed, Sea = sea, H = h } : Coarser(c, s, lib, bodies, rock, h, f);
                ledger?.Open(name, n / f, to.C.CellMeters, to.H, to.Sea);
                if (from == null) to.Climate = climate(to.C, to.H, to.Sea);
                else
                {
                    Refine(from, to, done);
                    ledger?.Note(ErosionLedger.Upsample, to.H, to.Sea, null);
                }
                from = null;
                blocks = Steps(to.C, to.S, to.Rock, to.Sea, to.H, to.Climate, plan[k].Steps, done, to.Ground, last, ref blocks, ledger);
                done += plan[k].Steps;
                from = to;
            }
            ErosionCost.Lap(ErosionCost.Setup);
        }

        static Level Coarser(WorldConfig c, WorldSketch s, MaterialLibrary lib, List<RockBody> bodies, RockMass rock, float[] h, int f)
        {
            int n = c.Size, m = n / f;
            var cc = c.Clone();
            cc.Size = m;
            cc.CellMeters = c.CellMeters * f;
            var cs = Coarse(s, f, m);
            var hc = Fold(h, s.Land, n, n, f, out _);
            var coarseRock = new RockMass(cc, f, bodies, lib, s.Structure, rock.Blocks);
            var coarseSea = SeaOf(cs.Land);
            return new Level
            {
                C = cc, S = cs, Rock = coarseRock, Lava = new Eruptions(cc, f, s.Volcanoes, coarseRock, coarseSea), Ground = new Sediment(m * m),
                Sea = coarseSea, Wet = (bool[])coarseSea.Clone(), H = hc, Start = (float[])hc.Clone(),
            };
        }

        static void Refine(Level from, Level to, int done)
        {
            int n = to.C.Size, m = from.C.Size, f = n / m;
            float[] h = to.H, change = new float[m * m], floor = new float[m * m];
            for (int i = 0; i < m * m; i++)
            {
                if (from.Wet[i]) floor[i] = from.H[i] - from.Start[i];
                if (!from.Wet[i]) change[i] = from.H[i] - from.Start[i];
            }
            to.Rock.Years = done * to.C.TimeStepYears;
            float[] pc = from.Climate.PrecipitationMm, tc = from.Climate.TemperatureC;
            var p = new ClimateField { PrecipitationMm = new float[n * n], TemperatureC = new float[n * n] };
            Sediment loose = from.Ground, sed = to.Ground;
            bool[] land = to.S.Land, sea = to.Sea;
            float half = (f - 1) * 0.5f;
            Workers.For(0, n, y =>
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
                    p.PrecipitationMm[i] = Bilerp(pc, a, m, tx, ty);
                    p.TemperatureC[i] = Bilerp(tc, a, m, tx, ty);
                    if (!land[i])
                    {
                        if (sea[i]) h[i] = Math.Min(-1f, h[i] + Bilerp(floor, a, m, tx, ty));
                        continue;
                    }
                    h[i] += Spline(change, m, m, u, v);
                    float lie = Bilerp(loose.Depth, a, m, tx, ty);
                    if (lie > 0) sed?.Add(i, lie, Math.Max(0f, Bilerp(loose.Grain, a, m, tx, ty)) / lie);
                }
            });
            to.Climate = p;
            to.Lava.Enter(from.Lava, from.H, h, f);
        }

        internal static float[] Fold(float[] v, bool[] land, int w, int h, int f, out bool[] dry)
        {
            int cw = w / f, ch = h / f;
            var mean = new float[cw * ch];
            var own = dry = new bool[cw * ch];
            Workers.For(0, ch, cy =>
            {
                for (int cx = 0; cx < cw; cx++)
                {
                    double up = 0, down = 0;
                    int count = 0, ci = cy * cw + cx;
                    for (int dy = 0; dy < f; dy++)
                        for (int dx = 0; dx < f; dx++)
                        {
                            int i = (cy * f + dy) * w + cx * f + dx;
                            if (land[i]) { up += v[i]; count++; }
                            else down += v[i];
                        }
                    own[ci] = 2 * count > f * f;
                    mean[ci] = (float)(own[ci] ? up / count : down / (f * f - count));
                }
            });
            return mean;
        }

        internal static float Spline(float[] v, int w, int h, float x, float y)
        {
            int cx = Math.Max(1, Math.Min(w - 2, (int)(x + 0.5f))), cy = Math.Max(1, Math.Min(h - 2, (int)(y + 0.5f)));
            float tx = x - cx, ty = y - cy, sum = 0;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++) sum += v[(cy + dy) * w + cx + dx] * Bell(dx - tx) * Bell(dy - ty);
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

        public static float MostSlope(WorldConfig c) => c.MaxSlope * Math.Max(c.AridSlope, c.HumidSlope);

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
                Workers.For(3, n - 3, y =>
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
                Size = m, Land = new bool[m * m], Uplift = new float[m * m], Landmark = new bool[m * m],
            };
            float half = (f - 1) * 0.5f, area = f * f;
            foreach (var hl in s.Highlands)
                cs.Highlands.Add(new HighlandSketch { Plateau = hl.Plateau, X = (hl.X - half) / f, Y = (hl.Y - half) / f, Radius = hl.Radius / f });
            Workers.For(0, m, cy =>
            {
                for (int cx = 0; cx < m; cx++)
                {
                    int land = 0;
                    float up = 0;
                    for (int dy = 0; dy < f; dy++)
                        for (int dx = 0; dx < f; dx++)
                        {
                            int i = (cy * f + dy) * n + cx * f + dx;
                            if (s.Landmark[i]) cs.Landmark[cy * m + cx] = true;
                            if (!s.Land[i]) continue;
                            land++;
                            up += s.Uplift[i];
                        }
                    int ci = cy * m + cx;
                    cs.Land[ci] = 2 * land > f * f;
                    cs.Uplift[ci] = up / area;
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
                if (sea[i] || sea[r] || before[r] > before[i] || q[i] < least) continue;
                float to = Math.Max(h[i], before[r]);
                if (h[r] <= to) continue;
                if (flux != null) flux[r] += (h[r] - to) * c.CellMeters * c.CellMeters;
                sed?.Strip(r, h[r] - to);
                cut += h[r] - to;
                h[r] = to;
            }
            return cut * c.CellMeters * c.CellMeters;
        }

        static float JointWay(float[] h, int i, int n, in FractureZone zone)
        {
            int x = i % n, y = i / n;
            if (x < 1 || y < 1 || x >= n - 1 || y >= n - 1) return 1;
            float gx = h[i + 1] - h[i - 1], gy = h[i + n] - h[i - n], g = gx * gx + gy * gy, across = gx * zone.X + gy * zone.Z;
            return (1 + (g <= 0 ? 0 : JointRun * zone.Density * (1 - across * across / g))) / (1 + JointFlow * JointRun * zone.Mean);
        }

        static BlockFailure Steps(WorldConfig c, WorldSketch s, RockMass rock, bool[] sea, float[] h, ClimateField climate, int steps, int done, Sediment ground, bool last, ref BlockFailure earlier, ErosionLedger ledger = null)
        {
            float[] precipitationMm = climate.PrecipitationMm;
            int n = c.Size;
            float cellArea = c.CellMeters * c.CellMeters;
            double sum = 0; int land = 0;
            for (int i = 0; i < n * n; i++) if (!sea[i]) { sum += precipitationMm[i]; land++; }
            float scale = land > 0 && sum > 0 ? (float)(c.ErosionRainMm * land / sum) : 0;
            var runoff = new float[n * n];
            for (int i = 0; i < n * n; i++) runoff[i] = sea[i] ? 0 : cellArea * precipitationMm[i] * scale / 1000f;

            var slope = new float[n * n];
            var erod = new float[n * n];
            var diffuse = new float[n * n];
            var threshold = new float[n * n];
            Workers.For(0, n * n, i =>
            {
                ClimateFactors(c, precipitationMm[i], climate.TemperatureC[i], out float ke, out float kd, out float ks, out float qc);
                slope[i] = c.MaxSlope * ks;
                erod[i] = c.Erodibility * ke;
                diffuse[i] = kd;
                threshold[i] = qc;
            });

            var hard = new float[n * n];
            var run = new float[n * n];
            var blocks = new BlockFailure(c, rock, sea, slope, s.Landmark);
            var plucked = new float[n * n];
            if (earlier != null) blocks.Enter(earlier, h);
            earlier = null;
            ledger?.Note(ErosionLedger.Waves, h, sea, null);
            var exposure = new ExposureLoss(c, sea, diffuse, climate.TemperatureC);
            float stream = BlockFailure.StreamM2 * c.ErosionRainMm / 1000;
            float spread = Math.Max(1f, c.ErosionStages[0].CellM / c.CellMeters);
            float dt = c.TimeStepYears, rate = c.PlateUplift ? c.PlateUpliftRate : c.MaxUplift;
            var scratch = new DrainageScratch(n);
            var src = new float[n * n];
            var power = new float[n * n];
            var flux = new float[n * n];
            var pool = new float[n * n];
            var silt = new PoolSilt(n);
            var open = new float[n * n];
            var fall = new float[n * n];
            var low = new float[n * n];
            var regolith = ground != null ? new Regolith(c, rock, sea) : null;
            float area = c.CellMeters * c.CellMeters;
            var face = new float[n * n];
            var drift = last && ground != null ? new ShoreDrift(c, blocks, sea, s.Landmark) : null;
            ErosionCost.Lap(ErosionCost.Setup);
            for (int step = 0; step < steps; step++)
            {
                rock.Years = (done + step + 1) * dt;
                bool rec = last && ground != null && done + step >= c.ErosionSteps - c.StepsIn(c.RecordYears), net = ground != null && !rec;
                ledger?.Step(flux);
                blocks.Waves(h, rec ? ground : null, done + step);
                ledger?.Note(ErosionLedger.Waves, h, sea, flux);
                ErosionCost.Lap(ErosionCost.Waves);
                var filled = Drainage.Fill(h, sea, n, 1e-3f, scratch);
                ErosionCost.Lap(ErosionCost.Fill);
                var recv = Drainage.Receivers(filled, sea, n, c.CellMeters, scratch.Recv);
                ErosionCost.Lap(ErosionCost.Receivers);
                var stack = Drainage.Stack(recv, n, scratch);
                var q = Drainage.Accumulate(stack, recv, runoff, scratch.Acc);
                ErosionCost.Lap(ErosionCost.Stack);

                var kf = src;
                Workers.For(0, n, y =>
                {
                    for (int i = y * n, end = i + n; i < end; i++)
                    {
                        if (sea[i]) { hard[i] = 0; continue; }
                        hard[i] = rock.Bulk(i, h[i], out var zone);
                        run[i] = JointWay(filled, i, n, zone);
                        float lift = s.Land[i] ? s.Uplift[i] * rate * dt : 0;
                        pool[i] = filled[i] - h[i] > 0.01f ? filled[i] + lift : float.MinValue;
                        h[i] += lift;
                        int r = recv[i];
                        if (r == i) continue;
                        float sheet = Math.Min(Math.Max(q[i], stream), q[i] * spread);
                        power[i] = erod[i] * dt * (float)FMath.Pow(Math.Max(c.ThresholdFloor * sheet, sheet - threshold[i]), c.AreaExponent);
                    }
                });
                ledger?.Note(ErosionLedger.Uplift, h, sea, flux);
                ErosionCost.Lap(ErosionCost.Rock);
                blocks.Share(hard, h);
                ErosionCost.Lap(ErosionCost.Blocks);
                Workers.For(0, n * n, i =>
                {
                    if (!sea[i] && recv[i] != i) kf[i] = rock.Softness(hard[i]) * run[i] * power[i] / Drainage.StepLength(n, i, recv[i], c.CellMeters);
                });
                if (rec) Array.Copy(h, ground.Scratch, h.Length);

                foreach (int i in stack)
                {
                    int r = recv[i];
                    if (r == i || sea[i]) continue;
                    if (pool[i] > h[i]) continue;
                    float hr = !sea[r] ? h[r] : q[i] < stream ? blocks.Bluff(i, r) * h[i] : 0;
                    if (h[i] <= hr) continue;
                    float len = Drainage.StepLength(n, i, r, c.CellMeters);
                    float f = kf[i], h0 = h[i];
                    float bed = ground != null && ground.Grain[i] < RubbleGrade * ground.Depth[i] ? Math.Max(hr, h[i] - ground.Depth[i]) : h[i];
                    if (bed < h[i])
                    {
                        float loose = rock.Softness(LooseHardness) * power[i] / len, gone = (h[i] + loose * hr) / (1 + loose);
                        f *= gone >= bed ? 0 : 1 - (h[i] - bed) / (loose * Math.Max(1e-3f, bed - hr));
                        h[i] = Math.Max(bed, gone);
                    }
                    if (f > 0) h[i] = Math.Max(hr, (h[i] + f * hr) / (1 + f));
                    flux[i] = (h0 - h[i]) * area;
                    ground?.Strip(i, h0 - h[i]);
                    if (RockMass.Hold(c, hard[i]) < c.StandHold)
                    {
                        float top = h[i], line = rock.SoftTop(c, i, hr, h[i], len, slope[i]);
                        if (ground != null) ground.Add(i, top - line - ground.Depth[i], Sediment.TalusGrade(hard[i]));
                        else
                        {
                            h[i] = line;
                            flux[i] = (h0 - h[i]) * area;
                            ledger?.Shift(ErosionLedger.River, ErosionLedger.SoftTrim, top - h[i]);
                        }
                    }
                }
                if (net) Array.Copy(h, ground.Scratch, h.Length);

                ledger?.Note(ErosionLedger.River, h, sea, flux);
                ErosionCost.Lap(ErosionCost.River);
                blocks.Carry(h, src, recv, flux, q, hard);
                ledger?.Note(ErosionLedger.Carry, h, sea, flux);
                ErosionCost.Lap(ErosionCost.Blocks);
                Breach(c, stack, recv, sea, src, h, plucked, null, q, 0);
                ledger?.Note(ErosionLedger.Breach, h, sea, flux);
                ledger?.Hand(ErosionLedger.Breach, ErosionLedger.Falls, plucked);
                if (done + step == c.ErosionSteps - 1)
                {
                    ErosionCost.Lap(ErosionCost.Carry);
                    CarveLakes(c, s, sea, h, pool, src, ground);
                    ledger?.Stamp(ErosionLedger.Lakes, h, sea, flux);
                    ErosionCost.Lap(ErosionCost.Setup);
                }
                Array.Copy(h, open, h.Length);
                ErosionCost.Lap(ErosionCost.Carry);
                long heaped = blocks.HeapTicks;
                for (int pass = 0; pass < c.BlockPasses; pass++)
                {
                    double lost = blocks.Pass(h, src, q, power, done + step, pass == 0, flux, fall, rec ? ground : null, pass == 0 ? plucked : null);
                    ErosionCost.Lap(ErosionCost.Blocks);
                    lost += blocks.Walls(h, flux, fall, rec ? ground : null);
                    ErosionCost.Lap(ErosionCost.Walls);
                    ledger?.Out(ErosionLedger.Falls, true, lost);
                    ledger?.Drop(ErosionLedger.Falls, blocks.HeldM3);
                }
                Workers.For(0, n * n, i =>
                {
                    flux[i] += plucked[i];
                    plucked[i] = 0;
                });
                ErosionCost.Lap(ErosionCost.Blocks);
                ErosionCost.Move(ErosionCost.Blocks, ErosionCost.Heaps, blocks.HeapTicks - heaped);
                if (rec)
                {
                    regolith.Produce(h, ground, diffuse);
                    regolith.Settle(h, ground, flux, fall);
                }
                ledger?.Note(ErosionLedger.Falls, h, sea, flux);
                ErosionCost.Lap(ErosionCost.Soil);
                if (c.ExposureRate > 0) exposure.Pass(h, hard, flux, rec ? ground : null);
                ledger?.Note(ErosionLedger.Exposure, h, sea, flux);
                Breach(c, stack, recv, sea, open, h, flux, rec ? ground : null, q, 0);
                ledger?.Note(ErosionLedger.Breach, h, sea, flux);
                Sediment.Transport(c, n, stack, recv, sea, power, pool, h, flux, silt, rec ? ground : null, fall, low, q, stream, ledger, rec ? drift : null);
                ledger?.Note(ErosionLedger.Transport, h, sea, flux);
                if (rec) Array.Copy(h, ground.Scratch, h.Length);
                ErosionCost.Lap(ErosionCost.Carry);
                blocks.Faces(face);
                ErosionCost.Lap(ErosionCost.Faces);
                double crept = Diffuse(c, face, diffuse, hard, h, sea, src);
                ledger?.Note(ErosionLedger.Diffuse, h, sea, flux);
                ledger?.Out(ErosionLedger.Diffuse, true, crept);
                ErosionCost.Lap(ErosionCost.Soil);
                double dropped = Breach(c, stack, recv, sea, open, h, null, null, q, BreachM2 * c.ErosionRainMm / 1000);
                ledger?.Drop(ErosionLedger.Breach, dropped);
                ledger?.Note(ErosionLedger.Breach, h, sea, flux);
                ErosionCost.Lap(ErosionCost.Carry);
                if (rec)
                    Workers.For(0, n * n, i =>
                    {
                        if (sea[i]) return;
                        float dh = h[i] - ground.Scratch[i];
                        if (dh > 0) ground.Add(i, dh, Sediment.ColluviumGrade);
                        else ground.Strip(i, -dh);
                    });
                var clamped = new double[n];
                Workers.For(0, n, y =>
                {
                    for (int i = y * n, end = i + n; i < end; i++)
                    {
                        if (sea[i]) continue;
                        float to = Math.Max(MinLandHeight, h[i]);
                        clamped[y] += h[i] - to;
                        h[i] = to;
                    }
                });
                ledger?.Drop(ErosionLedger.Clamp, clamped.Sum() * area);
                ledger?.Note(ErosionLedger.Clamp, h, sea, flux);
                if (net)
                    Workers.For(0, n * n, i =>
                    {
                        if (sea[i]) return;
                        float dh = h[i] - ground.Scratch[i];
                        if (dh > 0) ground.Add(i, dh, Sediment.ColluviumGrade);
                        else ground.Strip(i, -dh);
                    });
                ErosionCost.Lap(ErosionCost.Book);
                if (ground != null)
                {
                    if (!rec) regolith.Produce(h, ground, diffuse);
                    double slid = regolith.Creep(h, ground, diffuse) + (rec ? 0 : regolith.Cascade(h, ground, stack, recv));
                    ledger?.Note(ErosionLedger.Regolith, h, sea, flux);
                    ledger?.Out(ErosionLedger.Regolith, true, slid);
                }
                ErosionCost.Lap(ErosionCost.Soil);
                rock.Eruptions?.Erupt(done + step, h);
                ledger?.Note(ErosionLedger.Uplift, h, sea, flux);
                ErosionCost.Lap(ErosionCost.Lava);
                if (rec)
                {
                    blocks.Shed(drift);
                    double sand = drift.Lay(h, ground, q);
                    ledger?.Note(ErosionLedger.Drift, h, sea, flux);
                    ledger?.Out(ErosionLedger.Drift, true, -sand);
                    ErosionCost.Lap(ErosionCost.Drift);
                }
                ErosionCost.Step();
            }
            if (last)
            {
                SmoothRills(n, c.CellMeters, h, SeaOf(sea));
                ledger?.Stamp(ErosionLedger.Rills, h, sea, flux);
            }
            if (last && ground != null)
            {
                Array.Copy(h, open, h.Length);
                var down = Drainage.Receivers(Drainage.Fill(h, sea, n, 1e-3f, scratch), sea, n, c.CellMeters, scratch.Recv);
                var order = Drainage.Stack(down, n, scratch);
                blocks.Edges(h, drift?.Beach);
                ledger?.Note(ErosionLedger.Edges, h, sea, flux);
                ErosionCost.Lap(ErosionCost.Setup);
                double fallen = blocks.Walls(h, null, null, ground);
                ErosionCost.Lap(ErosionCost.Walls);
                ledger?.Drop(ErosionLedger.Falls, fallen);
                ledger?.Note(ErosionLedger.Falls, h, sea, flux);
                double breached = Breach(c, order, down, sea, open, h, null, null, open, float.MinValue);
                ledger?.Drop(ErosionLedger.Breach, breached);
                ledger?.Note(ErosionLedger.Breach, h, sea, flux);
                ground.Beach = drift?.Beach;
                ground.Falls = blocks.Shown(ground);
                blocks.Standing(h, Overhangs.MinCutM, drift?.Beach, out ground.UndercutCells, out ground.UndercutM);
            }
            if (ground != null) ledger?.Loose(ground.Depth);
            return blocks;
        }

        const float ShoreM = 22.5f, LakeBasinDepth = 25f, FlatGrade = 0.05f;

        static void CarveLakes(WorldConfig c, WorldSketch s, bool[] sea, float[] h, float[] pool, float[] coast, Sediment ground)
        {
            int n = c.Size;
            if (s.Lakes.Count == 0) return;
            DrainPads(n, s.Landmark, sea, h);
            WorldSketch.CoastDistance(n, sea, true, coast);
            float shore = ShoreM / c.CellMeters;
            foreach (var lake in s.Lakes)
            {
                int x0 = Math.Max(1, (int)(lake.X - 3 * lake.Radius)), x1 = Math.Min(n - 2, (int)(lake.X + 3 * lake.Radius));
                int y0 = Math.Max(1, (int)(lake.Y - 3 * lake.Radius)), y1 = Math.Min(n - 2, (int)(lake.Y + 3 * lake.Radius));
                float level = float.MaxValue;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float g = lake.Gap(x, y, 1);
                        if (g >= 0 && g < shore && !sea[y * n + x]) level = Math.Min(level, h[y * n + x]);
                    }
                if (level == float.MaxValue) continue;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        int i = y * n + x;
                        float g = Math.Max(lake.Gap(x, y, 1), shore - coast[i]);
                        if (g >= 0 || sea[i]) continue;
                        float bed = Math.Max(MinLandHeight, level - 1f - LakeBasinDepth * Math.Min(1f, -3f * g / lake.Radius));
                        if (bed >= h[i]) continue;
                        ground?.Strip(i, h[i] - bed);
                        h[i] = bed;
                        pool[i] = float.MinValue;
                    }
            }
        }

        public static void GradeFlats(WorldConfig c, WorldSketch s, bool[] sea, float[] h)
        {
            int n = c.Size;
            if (s.Lakes.Count == 0) return;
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
            Workers.For(0, n * n, i => rate[i] = sea[i] ? 0 : Math.Min(MaxDiffuseRate, k * diffuse[i]) * RockMass.Erodible(hard[i]) * Math.Max(0, 1 - RockMass.Hold(c, hard[i]) / c.StandHold));
            for (int pass = 0, passes = c.PlateUplift ? Math.Max(1, (int)Math.Ceiling(Math.Min(k, MaxDiffuseRate) * c.PlateDiffusion / MaxDiffuseRate)) : 1; pass < passes; pass++)
            {
                Array.Copy(h, src, h.Length);
                Workers.For(1, n - 1, y =>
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
