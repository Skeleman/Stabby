using System;
using System.Collections.Generic;
using System.Linq;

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

        public static void Run(WorldConfig c, WorldSketch s, MaterialLibrary lib, List<RockBody> bodies, RockMass rock, bool[] sea, float[] h, Func<WorldConfig, float[], bool[], ClimateField> climate, Sediment sed = null, ErosionLedger ledger = null)
        {
            var eruptions = new Eruptions(c, 1, s.Volcanoes, rock, sea);
            int n = c.Size, m = c.ErosionSize;
            int fine = Math.Min(c.FineSteps, c.ErosionSteps), late = fine + c.YoungYears.Length;
            if (m <= 0 || n <= m || n % m != 0)
            {
                ledger?.Open("early", n, c.CellMeters, h, sea);
                Steps(c, s, rock, sea, h, climate(c, h, sea), c.ErosionSteps - fine, 0, sed, null, ledger);
                ledger?.Open("late", n, c.CellMeters, h, sea);
                Steps(c, s, rock, sea, h, climate(c, h, sea), late, c.ErosionSteps - fine, sed, null, ledger);
                SmoothRills(n, c.CellMeters, h, SeaOf(sea));
                return;
            }
            int f = n / m;
            var cc = c.Clone();
            cc.Size = m;
            cc.CellMeters = c.CellMeters * f;
            var cs = Coarse(s, f, m);
            var hc = Fold(h, s.Land, n, n, f, out _);
            var cl = climate(cc, hc, SeaOf(cs.Land));
            float[] pc = cl.PrecipitationMm, tc = cl.TemperatureC;
            var start = (float[])hc.Clone();
            var coarseRock = new RockMass(cc, f, bodies, lib, s.Structure, rock.Blocks);
            var coarseSea = SeaOf(cs.Land);
            var wet = (bool[])coarseSea.Clone();
            var early = new Eruptions(cc, f, s.Volcanoes, coarseRock, coarseSea);
            var loose = new Sediment(m * m);
            ledger?.Open("coarse", m, cc.CellMeters, hc, coarseSea);
            var shore = Steps(cc, cs, coarseRock, coarseSea, hc, cl, c.ErosionSteps - fine, 0, null, null, ledger, loose);
            var grown = (float[])hc.Clone();
            ledger?.Open("fine", n, c.CellMeters, h, sea);
            var floor = new float[m * m];
            for (int i = 0; i < m * m; i++)
            {
                if (wet[i]) floor[i] = hc[i] - start[i];
                hc[i] = !coarseSea[i] ? hc[i] - start[i] : 0;
            }
            rock.Years = c.YearsAfter(c.ErosionSteps - fine);
            var p = late > 0 ? new ClimateField { PrecipitationMm = new float[n * n], TemperatureC = new float[n * n] } : null;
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
                    if (p != null)
                    {
                        p.PrecipitationMm[i] = Bilerp(pc, a, m, tx, ty);
                        p.TemperatureC[i] = Bilerp(tc, a, m, tx, ty);
                    }
                    if (!s.Land[i])
                    {
                        if (sea[i]) h[i] = Math.Min(-1f, h[i] + Bilerp(floor, a, m, tx, ty));
                        continue;
                    }
                    h[i] += Spline(hc, m, m, u, v);
                    float lie = Bilerp(loose.Depth, a, m, tx, ty);
                    if (lie > 0) sed?.Add(i, lie, Math.Max(0f, Bilerp(loose.Grain, a, m, tx, ty)) / lie);
                }
            });
            eruptions.Enter(early, grown, h, f);
            ledger?.Note(ErosionLedger.Upsample, h, sea, null);
            if (late > 0) Steps(c, s, rock, sea, h, p, late, c.ErosionSteps - fine, sed, shore, ledger);
            else
                for (int i = 0; i < n * n; i++)
                    if (!sea[i]) h[i] = Math.Max(MinLandHeight, h[i]);
            var land = SeaOf(sea);
            SmoothRills(n, c.CellMeters, h, land);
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
                            up += s.Uplift[i] * (s.LandShare == null ? 1f : s.LandShare[i]);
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
                if (sea[i] || sea[r] || h[r] <= h[i] || before[r] > before[i] || q[i] < least) continue;
                if (flux != null) flux[r] += (h[r] - h[i]) * c.CellMeters * c.CellMeters;
                sed?.Strip(r, h[r] - h[i]);
                cut += h[r] - h[i];
                h[r] = h[i];
            }
            return cut * c.CellMeters * c.CellMeters;
        }

        const float SheetM = 45f;

        static void Wash(WorldConfig c, bool[] sea, float[] h, float[] q, float stream, float[] power, float[] src)
        {
            int n = c.Size, r = (int)(0.5f * SheetM / c.CellMeters + 0.5f), wide = (2 * r + 1) * (2 * r + 1);
            if (r < 1) return;
            Array.Copy(power, src, power.Length);
            var gx = new float[n * n];
            var gy = new float[n * n];
            Workers.For(r, n - r, y =>
            {
                for (int i = y * n + r, end = y * n + n - r; i < end; i++)
                {
                    if (sea[i] || q[i] >= stream) continue;
                    gx[i] = h[i + r] - h[i - r];
                    gy[i] = h[i + r * n] - h[i - r * n];
                }
            });
            Workers.For(2 * r, n - 2 * r, y =>
            {
                for (int i = y * n + 2 * r, end = y * n + n - 2 * r; i < end; i++)
                {
                    float ax = gx[i], ay = gy[i], own = src[i], sum = 0;
                    if (ax == 0 && ay == 0) continue;
                    for (int dy = -r; dy <= r; dy++)
                        for (int j = i + dy * n - r, last = j + 2 * r; j <= last; j++)
                            if (ax * gx[j] + ay * gy[j] > 0) sum += src[j] - own;
                    power[i] = own + sum / wide;
                }
            });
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
            var blocks = new BlockFailure(c, rock, sea, slope, s.Landmark);
            var plucked = new float[n * n];
            if (coarse != null) blocks.Enter(coarse.Gone, coarse.Notch, h);
            ledger?.Note(ErosionLedger.Waves, h, sea, null);
            var exposure = new ExposureLoss(c, sea, diffuse, climate.TemperatureC);
            float stream = BlockFailure.StreamM2 * c.ErosionRainMm / 1000;
            float rate = c.PlateUplift ? c.PlateUpliftRate : c.MaxUplift;
            var scratch = new DrainageScratch(n);
            var fallen = new DrainageScratch(n);
            var src = new float[n * n];
            var power = new float[n * n];
            var flux = new float[n * n];
            var pool = new float[n * n];
            var silt = new PoolSilt(n);
            var open = new float[n * n];
            var ground = deposit ?? sed;
            var regolith = ground != null ? new Regolith(c, rock, sea) : null;
            float area = c.CellMeters * c.CellMeters;
            var face = new float[n * n];
            var drift = sed != null && done + steps > c.ErosionSteps - c.FineSteps ? new ShoreDrift(c, blocks, sea, s.Landmark) : null;
            for (int step = 0; step < steps; step++)
            {
                float dt = c.YearsOf(done + step);
                float moved = rock.Faults.Share(c.YearsAfter(done + step + 1)) - rock.Faults.Share(c.YearsAfter(done + step));
                rock.Years = c.YearsAfter(done + step + 1);
                bool rec = sed != null && done + step >= c.ErosionSteps - c.FineSteps, net = deposit != null && !rec;
                ledger?.Step(flux);
                blocks.Waves(h, rec ? sed : null, done + step);
                ledger?.Note(ErosionLedger.Waves, h, sea, flux);
                var filled = Drainage.Fill(h, sea, n, 1e-3f, scratch);
                var recv = Drainage.Receivers(filled, sea, n, c.CellMeters, scratch.Recv);
                var stack = Drainage.Stack(recv, n, scratch);
                var q = Drainage.Accumulate(stack, recv, runoff, scratch.Acc);

                var kf = src;
                Workers.For(0, n, y =>
                {
                    var row = moved > 0 ? rock.Faults.Row((y + 0.5f) * c.CellMeters) : null;
                    for (int i = y * n, end = i + n; i < end; i++)
                    {
                        if (sea[i]) { hard[i] = 0; continue; }
                        hard[i] = rock.Bulk(i, h[i]);
                        float slip = moved > 0 ? moved * rock.Faults.Slip(row, (i - y * n + 0.5f) * c.CellMeters, (y + 0.5f) * c.CellMeters) : 0;
                        float lift = s.Land[i] ? (s.Uplift[i] * rate * dt + slip) * (s.LandShare == null ? 1f : s.LandShare[i]) : 0;
                        pool[i] = filled[i] - h[i] > 0.01f ? filled[i] + lift : float.MinValue;
                        h[i] += lift;
                        int r = recv[i];
                        if (r == i) continue;
                        power[i] = erod[i] * dt * (float)FMath.Pow(Math.Max(c.ThresholdFloor * q[i], q[i] - threshold[i]), c.AreaExponent);
                    }
                });
                ledger?.Note(ErosionLedger.Uplift, h, sea, flux);
                if (done + step >= c.ErosionSteps - c.FineSteps) Wash(c, sea, h, q, stream, power, open);
                blocks.Share(hard, h);
                Workers.For(0, n * n, i =>
                {
                    if (!sea[i] && recv[i] != i) kf[i] = rock.Softness(hard[i]) * power[i] / Drainage.StepLength(n, i, recv[i], c.CellMeters);
                });
                if (rec) Array.Copy(h, sed.Scratch, h.Length);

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
                blocks.Carry(h, src, recv, flux, q, hard);
                ledger?.Note(ErosionLedger.Carry, h, sea, flux);
                Breach(c, stack, recv, sea, src, h, plucked, null, q, 0);
                ledger?.Note(ErosionLedger.Breach, h, sea, flux);
                ledger?.Hand(ErosionLedger.Breach, ErosionLedger.Falls, plucked);
                Array.Copy(h, open, h.Length);
                for (int pass = 0; pass < c.BlockPasses; pass++)
                {
                    double lost = blocks.Pass(h, src, q, power, done + step, pass == 0, flux, rec ? sed : null, pass == 0 ? plucked : null);
                    ledger?.Out(ErosionLedger.Falls, true, lost);
                    ledger?.Drop(ErosionLedger.Falls, blocks.HeldM3);
                }
                Workers.For(0, n * n, i =>
                {
                    flux[i] += plucked[i];
                    plucked[i] = 0;
                });
                ledger?.Note(ErosionLedger.Falls, h, sea, flux);
                if (c.ExposureRate > 0) exposure.Pass(h, hard, flux, rec ? sed : null, dt);
                ledger?.Note(ErosionLedger.Exposure, h, sea, flux);
                var paths = Drainage.Receivers(Drainage.Fill(h, sea, n, 1e-3f, fallen), sea, n, c.CellMeters, fallen.Recv);
                var order = Drainage.Stack(paths, n, fallen);
                var water = Drainage.Accumulate(order, paths, runoff, fallen.Acc);
                Breach(c, order, paths, sea, open, h, flux, rec ? sed : null, water, 0);
                ledger?.Note(ErosionLedger.Breach, h, sea, flux);
                Sediment.Transport(c, dt, n, stack, recv, sea, power, pool, h, flux, silt, rec ? sed : null, ledger, rec ? drift : null);
                ledger?.Note(ErosionLedger.Transport, h, sea, flux);
                if (rec) Array.Copy(h, sed.Scratch, h.Length);
                blocks.Faces(face);
                double crept = Diffuse(c, dt, face, diffuse, hard, h, sea, src);
                ledger?.Note(ErosionLedger.Diffuse, h, sea, flux);
                ledger?.Out(ErosionLedger.Diffuse, true, crept);
                double dropped = Breach(c, order, paths, sea, open, h, null, null, water, BreachM2 * c.ErosionRainMm / 1000);
                ledger?.Drop(ErosionLedger.Breach, dropped);
                ledger?.Note(ErosionLedger.Breach, h, sea, flux);
                if (rec)
                    Workers.For(0, n * n, i =>
                    {
                        if (sea[i]) return;
                        float dh = h[i] - sed.Scratch[i];
                        if (dh > 0) sed.Add(i, dh, Sediment.ColluviumGrade);
                        else sed.Strip(i, -dh);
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
                if (ground != null)
                {
                    regolith.Produce(h, ground, diffuse, dt);
                    double slid = regolith.Creep(h, ground, diffuse, dt) + regolith.Cascade(h, ground, stack, recv);
                    ledger?.Note(ErosionLedger.Regolith, h, sea, flux);
                    ledger?.Out(ErosionLedger.Regolith, true, slid);
                }
                rock.Eruptions?.Erupt(done + step, h);
                ledger?.Note(ErosionLedger.Uplift, h, sea, flux);
                if (rec)
                {
                    blocks.Shed(drift);
                    double sand = drift.Lay(h, sed, q);
                    ledger?.Note(ErosionLedger.Drift, h, sea, flux);
                    ledger?.Out(ErosionLedger.Drift, true, -sand);
                }
            }
            if (sed != null)
            {
                Array.Copy(h, open, h.Length);
                blocks.Edges(h, s, sed, drift);
                ledger?.Note(ErosionLedger.Edges, h, sea, flux);
                var down = Drainage.Receivers(Drainage.Fill(h, sea, n, 1e-3f, scratch), sea, n, c.CellMeters, scratch.Recv);
                var order = Drainage.Stack(down, n, scratch);
                double breached = Breach(c, order, down, sea, open, h, null, null, open, float.MinValue);
                ledger?.Drop(ErosionLedger.Breach, breached);
                ledger?.Note(ErosionLedger.Breach, h, sea, flux);
                sed.Beach = drift?.Beach;
                sed.Falls = blocks.Shown(sed);
                blocks.Standing(h, Overhangs.MinCutM, drift?.Beach, out sed.UndercutCells, out sed.UndercutM);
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

        static double Diffuse(WorldConfig c, float years, float[] face, float[] diffuse, float[] hard, float[] h, bool[] sea, float[] src)
        {
            int n = c.Size;
            var lost = new double[n];
            float k = c.Diffusion * years / (c.CellMeters * c.CellMeters);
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
