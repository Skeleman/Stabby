using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Stabby.World
{
    sealed class BlockFailure
    {
        public const float StreamM2 = 4e4f;
        const float MinDropM = 6f, ScanM = 4f, SoftFaceM = 12f, MinWidthM = 25f;
        const float StandLo = 1.4f, StandHi = 3f, LedgeLo = 0.5f, LedgeHi = 0.9f, LedgeSnapM = 100f, SeatReachM = 12f, SeatLoss = 0.4f, TopShare = 0.65f, TopSlender = 0.4f, RigidHold = 0.2f, DrainGrade = 0.03f;
        const float PileHeightShare = 0.35f, PileRepose = 0.75f, PileCellsLo = 1.8f, PileCellsHi = 3.2f, PileReach = 3.5f, LumpVolumeM3 = 4e4f;
        const int ScanMax = 48, MaxLumps = 5;
        const float ShowsM = 0.5f, BuriedM = 4f, HeldLeastM3 = 30f, HeldMostM3 = 300f;
        const float PlatformM = -1.5f, HeapClearM = 50f, HeapCapM = 45f, BeachM = 4f, WaterlineM = 3f, FetchM = 1500f, FetchLo = 0.1f, FetchHi = 0.45f, WearFloor = 0.5f, SandFetch = 0.8f, SoftBankM = 25f, BankWearM = 16f, WrapLo = 0.4f, WrapHi = 3f, ReachM = 180f, HardWear = 0.3f, ShoalM = 500f;
        const float FacedGrade = 0.6f, RockShoreM = 3f, SettleShare = 0.5f, ShelfSandShare = 0.25f, FillEaseM = 10f;
        const int EdgeSplit = 5;
        const float EdgeSpread = 1f, ShoreSpread = 1.5f;

        readonly WorldConfig c;
        readonly RockMass rock;
        readonly bool[] sea, pad;
        readonly float[] slope;
        readonly int n, count;
        readonly int[] label, start, cells, foot, up;
        readonly float[] cut, fell, under;
        readonly bool[] was;
        readonly float[] shore, inland, off, carry, spill, dep, norm;
        readonly int[] front;
        int[] order = Array.Empty<int>();
        volatile bool moved = true;
        public readonly float[] Notch;
        public readonly bool[] Heap, Gone;
        public readonly List<Fall> Falls = new List<Fall>();
        public double HeldM3;
        readonly List<float> raised = new List<float>();

        public BlockFailure(WorldConfig c, RockMass rock, bool[] sea, float[] slope, bool[] pad)
        {
            this.c = c; this.rock = rock; this.sea = sea; this.slope = slope; this.pad = pad;
            n = c.Size;
            bool parents = c.CellMeters > Blocks.CoarsestCellM;
            count = rock.Blocks.Count(parents);
            label = new int[n * n];
            if (parents)
            {
                up = new int[rock.Blocks.Count(false)];
                Parallel.For(0, up.Length, k => up[k] = rock.Blocks.Parent(k));
            }
            Parallel.For(0, n * n, i => label[i] = up == null ? rock.Block(i) : up[rock.Block(i)]);
            start = new int[count + 1];
            for (int i = 0; i < n * n; i++) if (!sea[i]) start[label[i] + 1]++;
            for (int b = 0; b < count; b++) start[b + 1] += start[b];
            cells = new int[start[count]];
            var at = (int[])start.Clone();
            for (int i = 0; i < n * n; i++) if (!sea[i]) cells[at[label[i]]++] = i;
            cut = new float[count]; fell = new float[count]; under = new float[count];
            foot = new int[count];
            Array.Fill(foot, -1);
            was = new bool[n * n]; shore = new float[n * n]; off = new float[n * n]; carry = new float[n * n]; dep = new float[n * n]; norm = new float[n * n]; spill = new float[count]; front = new int[count]; Notch = new float[count]; Heap = new bool[count]; Gone = new bool[count];
            var dry = new bool[n * n];
            for (int i = 0; i < n * n; i++) dry[i] = !sea[i];
            inland = WorldSketch.CoastDistance(n, dry);
        }

        public void Enter(bool[] gone, float[] notch, float[] h)
        {
            for (int b = 0; b < count; b++)
            {
                if (!gone[rock.Blocks.Parent(b)]) continue;
                for (int k = start[b]; k < start[b + 1]; k++) Drown(cells[k], h);
            }
            var land = new bool[n * n];
            for (int i = 0; i < n * n; i++) land[i] = !sea[i];
            var d = WorldSketch.CoastDistance(n, land);
            Parallel.For(0, count, b =>
            {
                float least = float.MaxValue;
                for (int k = start[b]; k < start[b + 1]; k++) if (!sea[cells[k]]) least = Math.Min(least, d[cells[k]]);
                if (least < float.MaxValue) Notch[b] = Math.Max(0, notch[rock.Blocks.Parent(b)] - (least - 1) * c.CellMeters);
            });
        }

        public void Edges(float[] h)
        {
            var from = (float[])h.Clone();
            var raise = new float[n * n];
            Parallel.For(1, n - 1, y =>
            {
                var sum = new float[9]; var num = new int[9]; var lab = new int[9];
                for (int x = 1; x < n - 1; x++)
                {
                    int i = y * n + x, kinds = 0;
                    bool wash = false, shore = sea[i];
                    for (int d = 0; d < 8; d++) { int j = i + Grid.DY[d] * n + Grid.DX[d]; wash |= !sea[j] && from[j] < BeachM; shore |= sea[j]; }
                    if (sea[i] && wash) continue;
                    float lo = float.MaxValue, hi = float.MinValue;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int j = i + dy * n + dx, l = sea[j] ? -1 : label[j], k = 0;
                            float v = Level(from, j);
                            lo = Math.Min(lo, v); hi = Math.Max(hi, v);
                            while (k < kinds && lab[k] != l) k++;
                            if (k == kinds) { lab[k] = l; sum[k] = 0; num[k] = 0; kinds++; }
                            sum[k] += v; num[k]++;
                        }
                    if (kinds < 2 || hi - lo < MinDropM) continue;
                    float total = 0, spread = shore ? ShoreSpread : EdgeSpread;
                    for (int b = 0; b < EdgeSplit; b++)
                        for (int a = 0; a < EdgeSplit; a++)
                        {
                            float u = 0.5f + spread * ((a + 0.5f) / EdgeSplit - 0.5f), v = 0.5f + spread * ((b + 0.5f) / EdgeSplit - 0.5f);
                            int l = rock.Blocks.At((x + u) * c.CellMeters, (y + v) * c.CellMeters), k = 0;
                            if (up != null) l = up[l];
                            bool cut = false;
                            for (int dy = -1; dy <= 1 && !cut; dy++)
                                for (int dx = -1; dx <= 1 && !cut; dx++) cut = sea[i + dy * n + dx] && label[i + dy * n + dx] == l;
                            if (cut)
                            {
                                float wet = 0, all = 0;
                                for (int dy = -1; dy <= 1; dy++)
                                    for (int dx = -1; dx <= 1; dx++)
                                    {
                                        float bell = Erosion.Bell(dx - u + 0.5f) * Erosion.Bell(dy - v + 0.5f);
                                        all += bell;
                                        if (sea[i + dy * n + dx]) wet += bell;
                                    }
                                if (wet > 0.5f * all) continue;
                            }
                            while (k < kinds && lab[k] != l) k++;
                            if (k == kinds) { k = 0; while (k < kinds && lab[k] != -1) k++; }
                            total += k == kinds || l == label[i] && !sea[i] ? from[i] : sum[k] / num[k];
                        }
                    total /= EdgeSplit * EdgeSplit;
                    if (!sea[i]) h[i] = Math.Max(Erosion.MinLandHeight, total);
                    else if (total > RockShoreM) raise[i] = total;
                }
            });
            for (int i = 0; i < n * n; i++)
            {
                if (raise[i] <= 0) continue;
                int turns = 0;
                for (int d = 0; d < 8; d++) if (sea[i + Grid.DY[d] * n + Grid.DX[d]] != sea[i + Grid.DY[(d + 1) & 7] * n + Grid.DX[(d + 1) & 7]]) turns++;
                if (turns != 2) continue;
                sea[i] = false;
                moved = true;
                h[i] = raise[i];
            }
        }

        void Drown(int i, float[] h) { if (pad != null && pad[i]) return; sea[i] = true; h[i] = PlatformM; moved = true; }

        float Firm(int i) => Grid.Smoothstep(c.StandHold, 1f, RockMass.Hold(c, rock.Hardness(i, WaterlineM)));

        public float Bluff(int i, int r) => Firm(i) * Fetch(r);

        public void Faces(float[] face)
        {
            Parallel.For(1, n - 1, y =>
            {
                for (int i = y * n + 1, end = y * n + n - 1; i < end; i++)
                {
                    face[i] = 0;
                    if (sea[i]) continue;
                    foreach (int j in new[] { i - 1, i + 1, i - n, i + n })
                        if (sea[j]) face[i] = Math.Max(face[i], Bluff(i, j));
                }
            });
        }

        float Fetch(int i)
        {
            int open = 0, reach = (int)(FetchM / c.CellMeters), x0 = i % n, y0 = i / n;
            for (int d = 0; d < 8; d++)
            {
                bool free = true;
                for (int r = 2; r <= reach && free; r += 2)
                {
                    int x = x0 + Grid.DX[d] * r, y = y0 + Grid.DY[d] * r;
                    if (x < 0 || y < 0 || x >= n || y >= n) break;
                    free = was[y * n + x];
                }
                if (free) open++;
            }
            return Grid.Smoothstep(FetchLo, FetchHi, open / 8f);
        }

        public void Waves(float[] h, Sediment sed, int step)
        {
            Array.Copy(sea, was, sea.Length);
            if (moved)
            {
                var land = new bool[n * n];
                for (int i = 0; i < land.Length; i++) land[i] = !sea[i];
                Array.Copy(WorldSketch.CoastDistance(n, land), shore, shore.Length);
                Shelf();
                moved = false;
            }
            Array.Clear(spill, 0, count);
            Parallel.For(0, count, b => Wave(b, h, sed, step));
            Floor(h, sed);
        }

        float WaveBase(float d) => -1f - c.WaveBaseM * (1 - (float)FMath.Exp(-d * c.CellMeters / c.WaveBaseMeters));

        float SandRest(float d)
        {
            float shelf = c.ShelfMeters / c.CellMeters;
            return WaveBase(d) - (c.ShelfDepth - c.WaveBaseM) * Grid.Smoothstep(0.5f * shelf, shelf, d);
        }

        void Shelf()
        {
            Array.Copy(Erosion.Offshore(n, sea), off, off.Length);
            float most = c.ShelfMeters / c.CellMeters;
            var near = new List<int>();
            for (int y = 1; y < n - 1; y++)
                for (int i = y * n + 1, end = y * n + n - 1; i < end; i++) if (sea[i] && off[i] <= most) near.Add(i);
            order = near.ToArray();
            Array.Clear(norm, 0, norm.Length);
            foreach (int i in order)
            {
                norm[i] = 4;
                for (int d = 0; d < 8; d++)
                {
                    int j = i + Grid.DY[d] * n + Grid.DX[d];
                    if (sea[j] && off[j] <= most) norm[i] += d % 2 == 0 ? 2 : 1;
                }
            }
            var keys = new float[order.Length];
            for (int k = 0; k < order.Length; k++) keys[k] = off[order[k]];
            Array.Sort(keys, order);
        }

        void Floor(float[] h, Sediment sed)
        {
            Array.Clear(carry, 0, carry.Length);
            for (int b = 0; b < count; b++) if (spill[b] > 0) carry[front[b]] += ShelfSandShare * spill[b];
            Parallel.For(0, order.Length, k =>
            {
                int i = order[k];
                float to = WaveBase(off[i]);
                if (h[i] <= to) return;
                float cut = Math.Min(h[i] - to, c.FloorWearM * RockMass.Erodible(rock.Hardness(i, h[i])));
                sed?.Strip(i, cut);
                h[i] -= cut;
                carry[i] += ShelfSandShare * cut;
            });
            Array.Clear(dep, 0, dep.Length);
            foreach (int i in order)
            {
                float sand = carry[i];
                if (sand <= 0) continue;
                float to = SandRest(off[i]);
                if (h[i] < to)
                {
                    float room = to - h[i], fill = Math.Min(room, SettleShare * sand * room / (room + FillEaseM));
                    dep[i] = fill;
                    sand -= fill;
                }
                float fall = 0;
                for (int d = 0; d < 8 && sand > 0; d++)
                {
                    int j = i + Grid.DY[d] * n + Grid.DX[d];
                    if (sea[j]) fall += Math.Max(0, off[j] - off[i]);
                }
                for (int d = 0; d < 8 && fall > 0; d++)
                {
                    int j = i + Grid.DY[d] * n + Grid.DX[d];
                    if (sea[j] && off[j] > off[i]) carry[j] += sand * (off[j] - off[i]) / fall;
                }
            }
            Parallel.For(0, order.Length, k =>
            {
                int i = order[k];
                float got = 4 * dep[i] / norm[i];
                for (int d = 0; d < 8; d++)
                {
                    int j = i + Grid.DY[d] * n + Grid.DX[d];
                    if (norm[j] > 0 && dep[j] > 0) got += (d % 2 == 0 ? 2 : 1) * dep[j] / norm[j];
                }
                if (got <= 0) return;
                h[i] += got;
                sed?.Add(i, got, Sediment.SandGrade);
            });
        }

        void Wave(int b, float[] h, Sediment sed, int step)
        {
            int a = start[b], e = start[b + 1], iF = -1, iB = -1, left = 0, wet = 0, rim = 0;
            float top = float.MinValue, mx = 0, my = 0;
            for (int k = a; k < e; k++)
            {
                int i = cells[k], x = i % n, y = i / n;
                if (sea[i]) continue;
                left++; mx += x; my += y;
                top = Math.Max(top, h[i]);
                if (x < 1 || y < 1 || x >= n - 1 || y >= n - 1) continue;
                bool best = iB < 0 || h[i] > h[iB];
                for (int d = 0; d < 4; d++)
                {
                    int j = d == 0 ? i - 1 : d == 1 ? i + 1 : d == 2 ? i - n : i + n;
                    if (was[j]) { wet++; rim++; if (best) { iF = j; iB = i; best = false; } }
                    else if (label[j] != b) rim++;
                }
            }
            if (iF < 0 || left == 0) return;
            float fetch = Fetch(iF) * (float)FMath.Exp(-inland[iF] * c.CellMeters / ShoalM);
            if (Heap[b])
            {
                bool all = c.CellMeters > Blocks.CoarsestCellM;
                float clear = HeapClearM * Math.Max(WearFloor, fetch), most = 0, sand = 0;
                bool stays = fetch < SandFetch;
                for (int k = a; k < e; k++)
                {
                    int i = cells[k];
                    if (sea[i]) continue;
                    float off = clear * (0.7f + 0.6f * rock.Blocks.Draw(i, step, 21));
                    sed?.Strip(i, off);
                    h[i] -= off;
                    sand += off;
                    most = Math.Max(most, h[i]);
                }
                bool drowned = !stays, spread = drowned;
                while (spread)
                {
                    spread = false;
                    for (int k = a; k < e; k++)
                    {
                        int i = cells[k];
                        if (sea[i] || pad != null && pad[i] || !(all ? most < MinDropM : h[i] < 1f) || !Open(i, b)) continue;
                        Drown(i, h);
                        spread = true;
                    }
                }
                for (int k = a; k < e; k++)
                {
                    int i = cells[k];
                    if (sea[i]) continue;
                    drowned = false;
                    float dx0 = i % n - iF % n, dy0 = i / n - iF / n;
                    sand = Settle(i, Profile((float)Math.Sqrt(dx0 * dx0 + dy0 * dy0)), h, sed, sand);
                }
                spill[b] = sand;
                front[b] = iF;
                if (all && drowned) Gone[b] = true;
                return;
            }
            float reach = Math.Max(1f, ReachM / c.CellMeters), wear = BankWearM * Math.Max(WearFloor, fetch), worn = 0;
            for (int k = a; k < e; k++)
            {
                int i = cells[k], x = i % n, y = i / n;
                float d = shore[i];
                if (sea[i] || d > reach || x < 1 || y < 1 || x >= n - 1 || y >= n - 1) continue;
                float to = Profile(d);
                if (h[i] <= to || h[i] > to + 2 * BeachM + (SoftBankM - 2 * BeachM) * (1 - Firm(i))) continue;
                float off = Math.Min(h[i] - to, wear * (HardWear + (1 - HardWear) * RockMass.Erodible(rock.Hardness(i, h[i]))) * (1 - Grid.Smoothstep(0, reach, d - 1)));
                sed?.Strip(i, off);
                h[i] -= off;
                worn += off;
            }
            for (int k = a; k < e && worn > 0; k++)
            {
                int i = cells[k], x = i % n, y = i / n;
                if (!sea[i] && shore[i] <= reach && x >= 1 && y >= 1 && x < n - 1 && y < n - 1) worn = Settle(i, Profile(shore[i]), h, sed, worn);
            }
            spill[b] = worn;
            front[b] = iF;
            if (top < MinDropM) return;
            fetch *= Math.Max(Firm(iB), Grid.Smoothstep(BeachM, 2 * BeachM, h[iB]));
            Notch[b] += c.TimeStepYears * c.WaveCut * fetch * (WrapLo + (WrapHi - WrapLo) * Grid.Smoothstep(0, 1, (float)wet / rim)) * RockMass.Erodible(rock.Hardness(iB, WaterlineM));
            float width = Math.Max(MinWidthM, (float)Math.Sqrt(left) * c.CellMeters), strength = StandLo + (StandHi - StandLo) * rock.Blocks.Draw(b, 0, 1);
            if (Notch[b] <= c.BlockHold * width * strength) return;
            mx /= left; my /= left;
            float dx = mx - iF % n, dy = my - iF / n, dl = (float)Math.Sqrt(dx * dx + dy * dy) + 1e-6f, high = Math.Min(HeapCapM, PileHeightShare * top), half = 0.6f * width / c.CellMeters;
            for (int k = a; k < e; k++)
            {
                int i = cells[k];
                if (sea[i]) continue;
                float back = ((i % n - mx) * dx + (i / n - my) * dy) / dl / half, lie = high * Math.Max(0.1f, 0.5f + 0.5f * back), to = Erosion.MinLandHeight + lie - Math.Min(0.6f * lie, PileRepose * c.CellMeters) * rock.Blocks.Draw(i, step, 20);
                if (h[i] <= to) continue;
                sed?.Strip(i, h[i]);
                sed?.Add(i, to, Sediment.TalusGrade(1f));
                h[i] = to;
            }
            Heap[b] = true;
            cut[b] = 0;
        }

        bool Open(int i, int b)
        {
            int x = i % n, y = i / n;
            if (x < 1 || y < 1 || x >= n - 1 || y >= n - 1) return false;
            for (int d = 0; d < 4; d++)
            {
                int j = d == 0 ? i - 1 : d == 1 ? i + 1 : d == 2 ? i - n : i + n;
                if (was[j] || label[j] == b && sea[j]) return true;
            }
            return false;
        }

        float Profile(float d) => Erosion.MinLandHeight + c.BeachGrade * c.CellMeters * (d - 1);

        static float Settle(int i, float to, float[] h, Sediment sed, float sand)
        {
            float fill = Math.Min(to - h[i], sand);
            if (fill <= 0) return sand;
            h[i] += fill;
            sed?.Add(i, fill, Sediment.SandGrade);
            return sand - fill;
        }

        [ThreadStatic] static float[] Rim;

        float Level(float[] h, int i) => sea[i] ? 0 : h[i];

        public double Pass(float[] h, float[] src, float[] q, float[] power, int step, bool first, float[] flux, Sediment sed, float[] plucked = null)
        {
            Array.Copy(h, src, h.Length);
            Parallel.For(0, count, b => fell[b] = (Heap[b] ? 0 : Try(b, h, src, q, power, step, first, sed)) + Take(b, plucked));
            double lost = 0;
            HeldM3 = 0;
            for (int b = 0; b < count; b++)
                if (fell[b] > 0)
                {
                    float piled = Pile(b, h, q, step, sed);
                    if (!sea[foot[b]]) flux[foot[b]] += Math.Max(0, fell[b] - piled);
                    else lost += Math.Max(0, fell[b] - piled);
                }
            return lost;
        }

        float Take(int b, float[] plucked)
        {
            if (plucked == null || foot[b] < 0) return 0;
            float sum = 0;
            for (int k = start[b]; k < start[b + 1]; k++)
            {
                sum += plucked[cells[k]];
                plucked[cells[k]] = 0;
            }
            return sum;
        }

        float Faced(int b, float[] h)
        {
            float most = 0;
            for (int k = start[b]; k < start[b + 1]; k++)
            {
                int i = cells[k], x = i % n, y = i / n;
                if (x < 1 || y < 1 || x >= n - 1 || y >= n - 1) continue;
                foreach (int d in new[] { 1, -1, n, -n }) most = Math.Max(most, Math.Abs(h[i] - Level(h, i + d)));
            }
            return Grid.Smoothstep(FacedGrade, 2 * FacedGrade, most / c.CellMeters);
        }

        public void Share(float[] hard, float[] h)
        {
            Parallel.For(0, count, b =>
            {
                int a = start[b], e = start[b + 1];
                float sum = 0;
                if (a == e || sea[cells[a]]) return;
                for (int k = a; k < e; k++) sum += hard[cells[k]];
                sum /= Math.Max(1, e - a);
                float f = Faced(b, h);
                for (int k = a; k < e; k++) hard[cells[k]] += (sum - hard[cells[k]]) * f;
            });
        }

        public void Carry(float[] h, float[] src, int[] recv, float[] flux, float[] q, float[] hard)
        {
            Array.Copy(h, src, h.Length);
            float area = c.CellMeters * c.CellMeters, m2 = c.ErosionRainMm / 1000f, bed = StreamM2;
            Parallel.For(0, count, b =>
            {
                int a = start[b], e = start[b + 1];
                if (a == e || sea[cells[a]] || Heap[b]) return;
                float firm = RockMass.Hold(c, hard[cells[a]]), sum = 0, weight = 0;
                firm = Grid.Smoothstep(0, RigidHold, firm) * Faced(b, src);
                if (firm <= 0) return;
                for (int k = a; k < e; k++)
                {
                    float w = 1 - Grid.Smoothstep(bed, 4 * bed, q[cells[k]] / m2);
                    sum += w * flux[cells[k]]; weight += w;
                }
                if (weight <= 0) return;
                sum /= weight;
                for (int k = a; k < e; k++)
                {
                    int i = cells[k];
                    float w = firm * (1 - Grid.Smoothstep(bed, 4 * bed, q[i] / m2));
                    float to = h[i] - w * (sum - flux[i]) / area;
                    if (to < h[i])
                    {
                        int r = recv[i], path = 1;
                        while (label[r] == b && recv[r] != r) { r = recv[r]; path++; }
                        to = Math.Max(to, Math.Min(h[i], Level(src, r) + path * c.CellMeters * DrainGrade));
                    }
                    flux[i] += (h[i] - to) * area;
                    h[i] = to;
                }
            });
        }

        float Try(int b, float[] h, float[] src, float[] q, float[] power, int step, bool first, Sediment sed)
        {
            int a = start[b], e = start[b + 1];
            if (a == e || sea[cells[a]]) return 0;
            float top = float.MinValue, low = float.MaxValue;
            int iT = -1, iF = -1, sides = 0;
            float[] rim = Rim ?? (Rim = new float[256]);
            if (rim.Length < 4 * (e - a)) rim = Rim = new float[4 * (e - a)];
            for (int k = a; k < e; k++)
            {
                int i = cells[k], x = i % n, y = i / n;
                if (src[i] > top) { top = src[i]; iT = i; }
                for (int d = -1; d < 8; d++)
                {
                    int j = i;
                    if (d >= 0)
                    {
                        int x1 = x + Grid.DX[d], y1 = y + Grid.DY[d];
                        if (x1 < 0 || y1 < 0 || x1 >= n || y1 >= n) continue;
                        j = y1 * n + x1;
                        if (label[j] == b && !sea[j]) continue;
                    }
                    float v = Level(src, j);
                    if (d >= 0 && (Grid.DX[d] == 0 || Grid.DY[d] == 0)) rim[sides++] = v;
                    if (v < low) { low = v; iF = j; }
                }
            }
            float drop = top - low;
            if (drop < MinDropM) { cut[b] = 0; return 0; }
            int steps = Math.Min(ScanMax, Math.Max(2, (int)(drop / ScanM)));
            float dz = drop / steps, need = 0, cap = top, seat = low, next = low, soft = 0, steep = slope[iT];
            int state = 0;
            for (int k = 0; k < steps; k++)
            {
                float z = top - (k + 0.5f) * dz, hard = rock.Hardness(iT, z);
                bool firm = RockMass.Hold(c, hard) >= c.StandHold;
                need += dz / (steep * RockMass.SlopeFactor(c, hard));
                if (state == 0 && firm) { state = 1; cap = z + 0.5f * dz; }
                else if (state == 1 && !firm) { state = 2; seat = z + 0.5f * dz; }
                else if (state == 2 && firm) { state = 3; next = z + 0.5f * dz; }
                if (state == 2) soft += RockMass.Erodible(hard) * dz;
            }
            if (state == 0) { cut[b] = 0; return 0; }
            float width = Math.Max(MinWidthM, (float)Math.Sqrt(e - a) * c.CellMeters), strength = StandLo + (StandHi - StandLo) * rock.Blocks.Draw(b, 0, 1);
            if (first)
            {
                float open = Math.Min(1f, soft / SoftFaceM);
                cut[b] = soft <= 0 ? 0 : cut[b] + c.TimeStepYears * open * c.WeatherCut + (sea[iF] ? 0 : c.UndercutRate * open * power[iF]);
            }
            float free = 0, hold = 0;
            if (sides > 0)
            {
                Array.Sort(rim, 0, sides);
                hold = rim[Math.Min(sides - 1, (int)(TopShare * sides))];
                free = top - hold;
            }
            int above = 0;
            for (int k = a; k < e; k++) if (src[cells[k]] > hold) above++;
            float bare = (float)Math.Sqrt(Math.Max(1, above)) * c.CellMeters;
            bool lone = free > TopSlender * bare * strength;
            bool tall = need > width * strength || drop > c.MassRockSlope * steep * width * strength, loose = cut[b] > c.BlockHold * width * strength;
            if (!tall && !loose && !lone) return 0;
            float ledge, pick = rock.Blocks.Draw(b, step, 2);
            if (lone) ledge = hold + 0.35f * pick * free;
            else if (loose && cap - seat > 0) ledge = seat - SeatLoss * (0.3f + pick) * (seat - (state == 3 ? next : low));
            else
            {
                ledge = low + drop * (LedgeLo + (LedgeHi - LedgeLo) * pick);
            }
            for (int k = 0; k * ScanM <= LedgeSnapM; k++)
            {
                float z = ledge - k * ScanM;
                if (z <= low) break;
                if (RockMass.Hold(c, rock.Hardness(iT, z)) < c.StandHold || RockMass.Hold(c, rock.Hardness(iT, z + ScanM)) >= c.StandHold) continue;
                ledge = z;
                break;
            }
            float volume = 0;
            for (int k = a; k < e; k++)
            {
                int i = cells[k];
                float to = Math.Max(low + Erosion.MinLandHeight, Seat(i, ledge, low, rock.Jointing(i) >= 0));
                if (h[i] <= to) continue;
                volume += h[i] - to;
                sed?.Strip(i, h[i] - to);
                h[i] = to;
            }
            cut[b] = 0;
            foot[b] = iF;
            under[b] = Math.Max(0, top - ledge);
            return volume * c.CellMeters * c.CellMeters;
        }

        float Seat(int i, float z, float low, bool holds)
        {
            float below = float.NaN, above = float.NaN, y = Math.Max(low, z - SeatReachM);
            bool firm = RockMass.Hold(c, rock.Hardness(i, y)) >= c.StandHold;
            for (; y < z + SeatReachM; y += ScanM)
            {
                bool next = RockMass.Hold(c, rock.Hardness(i, y + ScanM)) >= c.StandHold;
                if (!firm && next)
                {
                    if (y < z) below = y;
                    else { above = y; break; }
                }
                firm = next;
            }
            if (holds) return float.IsNaN(above) ? float.IsNaN(below) ? z : below : above;
            return float.IsNaN(below) ? float.IsNaN(above) ? z : above : below;
        }

        float Pile(int b, float[] h, float[] q, int step, Sediment sed)
        {
            int f = foot[b], fx = f % n, fy = f / n, a = start[b], e = start[b + 1];
            float mx = 0, my = 0, cm = c.CellMeters;
            for (int k = a; k < e; k++) { mx += cells[k] % n; my += cells[k] / n; }
            float dx = fx - mx / (e - a), dy = fy - my / (e - a), dl = (float)Math.Sqrt(dx * dx + dy * dy);
            if (dl < 1e-3f) return 0;
            dx /= dl; dy /= dl;
            int lumps = Math.Min(MaxLumps, 1 + (int)(fell[b] * c.DebrisShare / LumpVolumeM3));
            float piled = 0, spread = 0.5f * (float)Math.Sqrt(e - a), volume = fell[b] * c.DebrisShare * (1 - c.BoulderShare) / lumps;
            float held = Math.Min(HeldMostM3, fell[b] * c.DebrisShare * c.BoulderShare / lumps);
            if (held < HeldLeastM3) held = 0;
            for (int l = 0; l < lumps; l++)
            {
                float u = PileReach * rock.Blocks.Draw(b, step, 10 + l * 4), v = spread * (2 * rock.Blocks.Draw(b, step, 11 + l * 4) - 1);
                float r = PileCellsLo + (PileCellsHi - PileCellsLo) * rock.Blocks.Draw(b, step, 12 + l * 4), px = fx + dx * u - dy * v, py = fy + dy * u + dx * v;
                int cx = (int)Math.Round(px), cy = (int)Math.Round(py), reach = (int)Math.Ceiling(r);
                if (cx < reach || cy < reach || cx >= n - reach || cy >= n - reach) continue;
                int at = cy * n + cx;
                if (sea[at] || q[at] > c.TalusChannelM3) continue;
                float high = Math.Min(Math.Min(PileHeightShare * under[b], PileRepose * r * cm), 3f * volume / (3.1416f * r * r * cm * cm));
                if (high < ShowsM) continue;
                float limit = h[at] + high, sum = 0, peak = 0;
                for (int y = cy - reach; y <= cy + reach; y++)
                    for (int x = cx - reach; x <= cx + reach; x++)
                    {
                        int i = y * n + x;
                        float d = (float)Math.Sqrt((x - px) * (x - px) + (y - py) * (y - py)) / r;
                        if (d >= 1 || sea[i] || q[i] > c.TalusChannelM3) continue;
                        float add = Math.Min(limit - h[i], high * (1 - d) * (0.85f + 0.3f * rock.Blocks.Draw(i, step, 7)));
                        if (add <= 0) continue;
                        h[i] += add;
                        sed?.Add(i, add, Sediment.TalusGrade(1f));
                        sum += add;
                        if (i == at) peak = add;
                    }
                piled += sum * cm * cm;
                if (sed == null || peak < ShowsM) continue;
                int dir = 0;
                float best = float.MinValue;
                for (int d = 0; d < 8; d++)
                {
                    float m = (Grid.DX[d] * dx + Grid.DY[d] * dy) / Grid.Dist[d];
                    if (m > best) { best = m; dir = d; }
                }
                Falls.Add(new Fall { Cell = at, VolumeM3 = sum * cm * cm, BoulderM3 = held, SourceY = h[cells[a]], Rock = rock.KindAt(cells[a], h[cells[a]]), Direction = (byte)dir, Age = (ushort)(c.ErosionSteps - 1 - step) });
                piled += held;
                HeldM3 += held;
                raised.Add(peak);
            }
            return piled;
        }

        public Fall[] Shown(Sediment sed)
        {
            var list = new List<Fall>();
            var last = new HashSet<int>();
            for (int k = Falls.Count - 1; k >= 0; k--)
            {
                float d = sed.Depth[Falls[k].Cell];
                if (d >= 0.5f * raised[k] && d <= raised[k] + BuriedM && last.Add(Falls[k].Cell)) list.Add(Falls[k]);
            }
            list.Sort((a, b) => a.Cell.CompareTo(b.Cell));
            return list.ToArray();
        }

        public Stand[] Stands(float[] h)
        {
            var list = new List<Stand>();
            var seen = new bool[n * n];
            var part = new List<int>();
            var todo = new Stack<int>();
            for (int b = 0; b < count; b++)
            {
                if (!Heap[b]) continue;
                for (int k = start[b]; k < start[b + 1]; k++)
                {
                    int s = cells[k];
                    if (sea[s] || seen[s]) continue;
                    part.Clear();
                    bool alone = true;
                    float firm = 0;
                    seen[s] = true;
                    todo.Push(s);
                    while (todo.Count > 0)
                    {
                        int i = todo.Pop(), x = i % n, y = i / n;
                        part.Add(i);
                        firm = Math.Max(firm, Firm(i));
                        if (pad != null && pad[i] || x < 1 || y < 1 || x >= n - 1 || y >= n - 1) alone = false;
                        for (int d = 0; d < 8; d++)
                        {
                            int u = x + Grid.DX[d], v = y + Grid.DY[d];
                            if (u < 0 || v < 0 || u >= n || v >= n) continue;
                            int j = v * n + u;
                            if (sea[j]) continue;
                            if (label[j] != b) alone = false;
                            else if (!seen[j]) { seen[j] = true; todo.Push(j); }
                        }
                    }
                    if (!alone || firm <= 0) continue;
                    foreach (int i in part)
                    {
                        int f = front[label[i]];
                        float ox = f % n - i % n, oz = f / n - i / n, ol = (float)Math.Sqrt(ox * ox + oz * oz) + 1e-6f;
                        list.Add(new Stand { Cell = i, Top = h[i], Firm = Firm(i), Ox = ox / ol, Oz = oz / ol });
                        Drown(i, h);
                    }
                }
            }
            list.Sort((a, b) => a.Cell.CompareTo(b.Cell));
            return list.ToArray();
        }

        public void Standing(float[] h, float least, out int[] at, out float[] depth)
        {
            var found = new List<(int Cell, float Cut)>();
            for (int b = 0; b < count; b++)
            {
                if (Heap[b] || cut[b] < least && Notch[b] < least) continue;
                float steepest = 0, highest = 0;
                int lip = -1, shore = -1;
                for (int k = start[b]; k < start[b + 1]; k++)
                    for (int d = 0, i = cells[k]; d < 8 && !sea[i]; d++)
                    {
                        int x = i % n + Grid.DX[d], y = i / n + Grid.DY[d];
                        if (x < 0 || y < 0 || x >= n || y >= n) continue;
                        bool wet = sea[y * n + x];
                        float fall = (h[i] - Level(h, y * n + x)) / Grid.Dist[d];
                        if (fall > steepest) { steepest = fall; lip = i; }
                        if (wet && (d & 1) == 0 && fall > highest) { highest = fall; shore = i; }
                    }
                if (shore >= 0 && Notch[b] >= least) found.Add((shore, -Notch[b]));
                if (lip >= 0 && cut[b] >= least) found.Add((lip, cut[b]));
            }
            found.Sort();
            at = found.ConvertAll(f => f.Cell).ToArray();
            depth = found.ConvertAll(f => f.Cut).ToArray();
        }
    }
}
