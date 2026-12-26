using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class BlockFailure
    {
        public const float StreamM2 = 4e4f;
        const float MinDropM = 6f, ScanM = 4f, SoftFaceM = 12f, MinWidthM = 25f;
        const float StandLo = 1.4f, StandHi = 3f, JointLo = 0.4f, JointHi = 1f, BedGrade = 0.3f, SeatLoss = 0.4f, TopShare = 0.65f, TopSlender = 0.4f, RigidHold = 0.2f, DrainGrade = 0.03f;
        const float PileHeightShare = 0.35f;
        const int ScanMax = 48;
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
        float[] keys = Array.Empty<float>();
        int ordered;
        volatile bool moved = true;
        public readonly float[] Notch;
        public readonly bool[] Heap, Gone;
        public readonly List<Fall> Falls = new List<Fall>();
        public double HeldM3;
        readonly List<float> raised = new List<float>();
        readonly MinHeap toe = new MinHeap();
        readonly HashSet<int> met = new HashSet<int>();
        readonly List<(int Cell, float Key)> pile = new List<(int Cell, float Key)>();

        readonly Joints joints;

        public BlockFailure(WorldConfig c, RockMass rock, bool[] sea, float[] slope, bool[] pad)
        {
            this.c = c; this.rock = rock; this.sea = sea; this.slope = slope; this.pad = pad;
            n = c.Size;
            joints = new Joints(c.Seed);
            bool parents = c.CellMeters > Blocks.CoarsestCellM;
            count = rock.Blocks.Count(parents);
            label = new int[n * n];
            if (parents)
            {
                up = new int[rock.Blocks.Count(false)];
                Workers.For(0, up.Length, k => up[k] = rock.Blocks.Parent(k));
            }
            Workers.For(0, n * n, i => label[i] = up == null ? rock.Block(i) : up[rock.Block(i)]);
            start = new int[count + 1];
            for (int i = 0; i < n * n; i++) if (!sea[i]) start[label[i] + 1]++;
            for (int b = 0; b < count; b++) start[b + 1] += start[b];
            cells = new int[start[count]];
            var at = (int[])start.Clone();
            for (int i = 0; i < n * n; i++) if (!sea[i]) cells[at[label[i]]++] = i;
            if (up == null) Workers.For(0, count, b => Array.Sort(cells, start[b], start[b + 1] - start[b], new BySlab { Rock = rock }));
            cut = new float[count]; fell = new float[count]; under = new float[count];
            foot = new int[count];
            Array.Fill(foot, -1);
            was = new bool[n * n]; shore = new float[n * n]; off = new float[n * n]; carry = new float[n * n]; dep = new float[n * n]; norm = new float[n * n]; spill = new float[count]; front = new int[count]; Notch = new float[count]; Heap = new bool[count]; Gone = new bool[count];
            var dry = new bool[n * n];
            for (int i = 0; i < n * n; i++) dry[i] = !sea[i];
            inland = WorldSketch.CoastDistance(n, dry);
        }

        sealed class BySlab : IComparer<int>
        {
            public RockMass Rock;

            public int Compare(int a, int b)
            {
                int d = Rock.Slab(a).CompareTo(Rock.Slab(b));
                return d != 0 ? d : a.CompareTo(b);
            }
        }

        int Slab(int i) => up == null ? rock.Slab(i) : label[i];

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
            Workers.For(0, count, b =>
            {
                float least = float.MaxValue;
                for (int k = start[b]; k < start[b + 1]; k++) if (!sea[cells[k]]) least = Math.Min(least, d[cells[k]]);
                if (least < float.MaxValue) Notch[b] = Math.Max(0, notch[rock.Blocks.Parent(b)] - (least - 1) * c.CellMeters);
            });
        }

        public void Edges(float[] h, WorldSketch s, Sediment sed, ShoreDrift drift)
        {
            bool[] sand = drift?.Beach, laid = drift?.Laid;
            bool Wet(int i) => sea[i] || laid != null && laid[i];
            var from = (float[])h.Clone();
            var raise = new float[n * n];
            Workers.For(1, n - 1, y =>
            {
                var sum = new float[9]; var num = new int[9]; var lab = new int[9];
                for (int x = 1; x < n - 1; x++)
                {
                    int i = y * n + x, kinds = 0;
                    bool wash = false, shore = Wet(i);
                    for (int d = 0; d < 8; d++) { int j = i + Grid.DY[d] * n + Grid.DX[d]; wash |= !sea[j] && from[j] < BeachM; shore |= Wet(j); }
                    bool foot = laid != null && laid[i];
                    if (sea[i] && wash || sand != null && sand[i] && !foot) continue;
                    float lo = float.MaxValue, hi = float.MinValue;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int j = i + dy * n + dx, l = Wet(j) ? -1 : Slab(j), k = 0;
                            float v = Level(from, j);
                            lo = Math.Min(lo, v); hi = Math.Max(hi, v);
                            while (k < kinds && lab[k] != l) k++;
                            if (k == kinds) { lab[k] = l; sum[k] = 0; num[k] = 0; kinds++; }
                            sum[k] += v; num[k]++;
                        }
                    if (kinds < 2 || hi - lo < MinDropM) continue;
                    float total = 0, line = Coast(s, i, Wet), spread = shore ? ShoreSpread : EdgeSpread;
                    int dry = 0;
                    for (int b = 0; b < EdgeSplit; b++)
                        for (int a = 0; a < EdgeSplit; a++)
                        {
                            float u = 0.5f + spread * ((a + 0.5f) / EdgeSplit - 0.5f), v = 0.5f + spread * ((b + 0.5f) / EdgeSplit - 0.5f);
                            int l = rock.Blocks.Slab(rock.OriginX + (x + u) * c.CellMeters, rock.OriginY + (y + v) * c.CellMeters), k = 0, own = rock.Blocks.Block(l);
                            if (up != null) l = own = up[own];
                            bool cut = false;
                            for (int dy = -1; dy <= 1 && !cut; dy++)
                                for (int dx = -1; dx <= 1 && !cut; dx++) cut = Wet(i + dy * n + dx) && label[i + dy * n + dx] == own;
                            float part = 1;
                            if (cut && line >= 0) part = line;
                            else if (cut)
                            {
                                float wet = 0, all = 0;
                                for (int dy = -1; dy <= 1; dy++)
                                    for (int dx = -1; dx <= 1; dx++)
                                    {
                                        float bell = Erosion.Bell(dx - u + 0.5f) * Erosion.Bell(dy - v + 0.5f);
                                        all += bell;
                                        if (Wet(i + dy * n + dx)) wet += bell;
                                    }
                                if (wet > 0.5f * all) continue;
                            }
                            while (k < kinds && lab[k] != l) k++;
                            if (k == kinds) { k = 0; while (k < kinds && lab[k] != -1) k++; }
                            if (k < kinds && lab[k] != -1) dry++;
                            total += part * (k == kinds || l == Slab(i) && !Wet(i) ? from[i] : sum[k] / num[k]);
                        }
                    total /= EdgeSplit * EdgeSplit;
                    if (foot) { if (total > RockShoreM) raise[i] = total; }
                    else if (!sea[i]) h[i] = Math.Max(Erosion.MinLandHeight, total);
                    else if (total > RockShoreM && 2 * dry > EdgeSplit * EdgeSplit) raise[i] = total;
                }
            });
            for (int i = 0; i < n * n; i++)
            {
                if (raise[i] <= 0) continue;
                if (!sea[i])
                {
                    sed.Strip(i, sed.Depth[i]);
                    sand[i] = false;
                    h[i] = raise[i];
                    continue;
                }
                int turns = 0;
                for (int d = 0; d < 8; d++) if (sea[i + Grid.DY[d] * n + Grid.DX[d]] != sea[i + Grid.DY[(d + 1) & 7] * n + Grid.DX[(d + 1) & 7]]) turns++;
                if (turns != 2) continue;
                sea[i] = false;
                moved = true;
                h[i] = raise[i];
            }
        }

        float Coast(WorldSketch s, int i, Func<int, bool> wet)
        {
            if (s.LandShare == null) return -1;
            bool edge = false;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int j = i + dy * n + dx;
                    if (label[j] != label[i]) continue;
                    if (wet(j) == s.Land[j]) return -1;
                    edge |= s.Land[j] != s.Land[i];
                }
            return edge ? s.LandShare[i] : -1;
        }

        void Drown(int i, float[] h) { if (pad != null && pad[i]) return; sea[i] = true; h[i] = PlatformM; moved = true; }

        float Firm(int i) => Grid.Smoothstep(c.StandHold, 1f, RockMass.Hold(c, rock.Hardness(i, WaterlineM)));

        public float Bluff(int i, int r) => Firm(i) * Fetch(r);

        public void Faces(float[] face)
        {
            Workers.For(1, n - 1, y =>
            {
                for (int i = y * n + 1, end = y * n + n - 1; i < end; i++)
                {
                    face[i] = 0;
                    if (sea[i]) continue;
                    for (int d = 0; d < 8; d += 2)
                    {
                        int j = i + Grid.DY[d] * n + Grid.DX[d];
                        if (sea[j]) face[i] = Math.Max(face[i], Bluff(i, j));
                    }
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
                Workers.Invoke(() => WorldSketch.CoastDistance(n, sea, true, shore), () => Shelf(h));
                moved = false;
            }
            Array.Clear(spill, 0, count);
            Workers.For(0, count, b => Wave(b, h, sed, step));
            Floor(h, sed);
        }

        public void Shift() => moved = true;

        public void Shed(ShoreDrift drift)
        {
            for (int b = 0; b < count; b++) if (spill[b] > 0) drift.Supply(front[b], ShoreDrift.CliffSand * spill[b] * c.CellMeters * c.CellMeters, Sediment.GravelGrade);
        }

        float WaveBase(float d) => Erosion.WaveBase(c, d * c.CellMeters);

        float SandRest(float d)
        {
            float shelf = c.ShelfMeters / c.CellMeters;
            return WaveBase(d) - (c.ShelfDepth - c.WaveBaseM) * Grid.Smoothstep(0.5f * shelf, shelf, d);
        }

        void Shelf(float[] h)
        {
            Erosion.Offshore(n, sea, off, carry);
            float most = c.ShelfMeters / c.CellMeters;
            Array.Clear(norm, 0, norm.Length);
            ordered = 0;
            for (int y = 1; y < n - 1; y++)
                for (int i = y * n + 1, end = y * n + n - 1; i < end; i++)
                    if (sea[i] && (off[i] <= most || h[i] > WaveBase(off[i])))
                    {
                        if (ordered == order.Length) Array.Resize(ref order, Math.Max(n, 2 * ordered));
                        order[ordered++] = i;
                        norm[i] = 4;
                    }
            for (int k = 0; k < ordered; k++)
                for (int d = 0, i = order[k]; d < 8; d++)
                {
                    int j = i + Grid.DY[d] * n + Grid.DX[d];
                    if (norm[j] > 0) norm[i] += d % 2 == 0 ? 2 : 1;
                }
            if (keys.Length < ordered) keys = new float[order.Length];
            for (int k = 0; k < ordered; k++) keys[k] = off[order[k]];
            Array.Sort(keys, order, 0, ordered);
        }

        void Floor(float[] h, Sediment sed)
        {
            Array.Clear(carry, 0, carry.Length);
            for (int b = 0; b < count; b++) if (spill[b] > 0) carry[front[b]] += ShelfSandShare * spill[b];
            Array.Clear(dep, 0, dep.Length);
            Workers.For(0, ordered, k =>
            {
                int i = order[k];
                if (h[i] > WaveBase(off[i])) dep[i] = c.FloorWearM * RockMass.Erodible(rock.Bulk(i, h[i]));
            });
            Workers.For(0, ordered, k =>
            {
                int i = order[k];
                if (dep[i] <= 0) return;
                float rate = 4 * dep[i], all = 4;
                for (int d = 0; d < 8; d++)
                {
                    float near = dep[i + Grid.DY[d] * n + Grid.DX[d]];
                    if (near <= 0) continue;
                    int share = d % 2 == 0 ? 2 : 1;
                    rate += share * near;
                    all += share;
                }
                float cut = Math.Min(h[i] - WaveBase(off[i]), rate / all);
                sed?.Strip(i, cut);
                h[i] -= cut;
                carry[i] += ShelfSandShare * cut;
            });
            var room = dep;
            Workers.For(0, ordered, k => room[order[k]] = SandRest(off[order[k]]) - h[order[k]]);
            for (int k = 0; k < ordered; k++)
            {
                int i = order[k];
                float sand = carry[i];
                if (sand <= 0) continue;
                float part = SettleShare * sand / norm[i];
                for (int d = -1; d < 8; d++)
                {
                    int j = d < 0 ? i : i + Grid.DY[d] * n + Grid.DX[d];
                    if (norm[j] <= 0 || room[j] <= 0) continue;
                    float fill = Math.Min(room[j], (d < 0 ? 4 : d % 2 == 0 ? 2 : 1) * part * room[j] / (room[j] + FillEaseM));
                    room[j] -= fill;
                    sand -= fill;
                }
                float level = Math.Max(0, room[i]);
                part = sand / norm[i];
                for (int d = 0; d < 8; d++)
                {
                    int j = i + Grid.DY[d] * n + Grid.DX[d];
                    if (norm[j] <= 0) continue;
                    float gift = (d % 2 == 0 ? 2 : 1) * Math.Min(part, (room[j] - level) / norm[j]);
                    if (gift <= 0) continue;
                    room[j] -= gift;
                    sand -= gift;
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
            Workers.For(0, ordered, k =>
            {
                int i = order[k];
                float got = SandRest(off[i]) - h[i] - room[i];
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
                float clear = HeapClearM * Math.Max(WearFloor, fetch) * (0.7f + 0.6f * rock.Blocks.Draw(b, step, 21)), most = 0, sand = 0;
                bool stays = fetch < SandFetch;
                for (int k = a; k < e; k++)
                {
                    int i = cells[k];
                    if (sea[i]) continue;
                    sed?.Strip(i, clear);
                    h[i] -= clear;
                    sand += clear;
                    most = Math.Max(most, h[i]);
                }
                bool drowned = !stays, spread = drowned;
                while (spread)
                {
                    spread = false;
                    for (int k = a; k < e; k++)
                    {
                        int i = cells[k];
                        if (sea[i] || pad != null && pad[i] || !(all ? most < MinDropM : Mass(h, i, b) < 1f) || !Open(i, b)) continue;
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
            Notch[b] += c.YearsOf(step) * c.WaveCut * fetch * (WrapLo + (WrapHi - WrapLo) * Grid.Smoothstep(0, 1, (float)wet / rim)) * RockMass.Erodible(rock.Hardness(iB, WaterlineM));
            float width = Math.Max(MinWidthM, (float)Math.Sqrt(left) * c.CellMeters), strength = StandLo + (StandHi - StandLo) * rock.Blocks.Draw(b, 0, 1);
            if (Notch[b] <= c.BlockHold * width * strength) return;
            mx /= left; my /= left;
            float dx = mx - iF % n, dy = my - iF / n, dl = (float)Math.Sqrt(dx * dx + dy * dy) + 1e-6f, high = Math.Min(HeapCapM, PileHeightShare * top), half = 0.6f * width / c.CellMeters;
            for (int k = a; k < e; k++)
            {
                int i = cells[k];
                if (sea[i]) continue;
                float back = ((i % n - mx) * dx + (i / n - my) * dy) / dl / half, lie = high * Math.Max(0.1f, 0.5f + 0.5f * back), to = Erosion.MinLandHeight + lie - Math.Min(0.6f * lie, c.ReposeSlope * c.CellMeters) * rock.Blocks.Draw(i, step, 20);
                if (h[i] <= to) continue;
                sed?.Strip(i, h[i]);
                sed?.Add(i, to, Sediment.TalusGrade(1f));
                h[i] = to;
            }
            Heap[b] = true;
            cut[b] = 0;
        }

        float Mass(float[] h, int i, int b)
        {
            int x = i % n, y = i / n, near = 0;
            float sum = 0;
            for (int v = Math.Max(0, y - 1); v <= Math.Min(n - 1, y + 1); v++)
                for (int u = Math.Max(0, x - 1); u <= Math.Min(n - 1, x + 1); u++)
                {
                    int j = v * n + u;
                    if (label[j] != b || sea[j]) continue;
                    sum += h[j];
                    near++;
                }
            return sum / near;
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

        [ThreadStatic] static float[] Sides;

        float Level(float[] h, int i) => sea[i] ? 0 : h[i];

        public double Pass(float[] h, float[] src, float[] q, float[] power, int step, bool first, float[] flux, Sediment sed, float[] plucked = null)
        {
            Array.Copy(h, src, h.Length);
            Workers.For(0, count, b => fell[b] = (Heap[b] ? 0 : Try(b, h, src, q, power, step, first, sed)) + Take(b, plucked));
            double lost = 0;
            HeldM3 = 0;
            for (int b = 0; b < count; b++)
                if (fell[b] > 0)
                {
                    float loose = Pour(b, h, step, sed);
                    if (!sea[foot[b]]) flux[foot[b]] += loose;
                    else lost += loose;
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
                for (int d = 0; d < 8; d += 2) most = Math.Max(most, Math.Abs(h[i] - Level(h, i + Grid.DY[d] * n + Grid.DX[d])));
            }
            return Grid.Smoothstep(FacedGrade, 2 * FacedGrade, most / c.CellMeters);
        }

        public void Share(float[] hard, float[] h)
        {
            Workers.For(0, count, b =>
            {
                int e = start[b + 1];
                if (start[b] == e || sea[cells[start[b]]]) return;
                float f = Faced(b, h);
                for (int k = start[b]; k < e;)
                {
                    int from = k, own = Slab(cells[k]);
                    float sum = 0;
                    for (; k < e && Slab(cells[k]) == own; k++) sum += hard[cells[k]];
                    sum /= k - from;
                    for (int m = from; m < k; m++) hard[cells[m]] += (sum - hard[cells[m]]) * f;
                }
            });
        }

        public void Carry(float[] h, float[] src, int[] recv, float[] flux, float[] q, float[] hard)
        {
            Array.Copy(h, src, h.Length);
            float area = c.CellMeters * c.CellMeters, m2 = c.ErosionRainMm / 1000f, bed = StreamM2;
            Workers.For(0, count, b =>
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
            var all = Rim(b, a, e, h, src);
            if (all.Top - all.Low < MinDropM) { cut[b] = 0; return 0; }
            var beds = Column(all);
            float strength = Strength(all.Peak), width = Width(a, e);
            if (beds.State == 0) cut[b] = 0;
            else if (first)
            {
                float open = Math.Min(1f, beds.Soft / SoftFaceM);
                cut[b] = beds.Soft <= 0 ? 0 : cut[b] + c.YearsOf(step) * open * c.WeatherCut + (sea[all.Foot] ? 0 : c.UndercutRate * open * power[all.Foot]);
            }
            bool whole = beds.Cap > beds.Seat && cut[b] > c.BlockHold * width * strength;
            var order = Order ?? (Order = new List<(float Key, int From, int To)>());
            order.Clear();
            for (int k = a; k < e;)
            {
                int from = k, own = Slab(cells[k]);
                float mx = 0, my = 0;
                for (; k < e && Slab(cells[k]) == own; k++) { mx += cells[k] % n - all.Foot % n; my += cells[k] / n - all.Foot / n; }
                order.Add(((mx * mx + my * my) / ((k - from) * (k - from)), from, k));
            }
            order.Sort();
            float volume = 0, deep = 0;
            foreach (var (_, from, to) in order) volume += Break(b, from, to, h, src, step, whole ? beds.Seat : float.MaxValue, whole ? beds.Next : 0, sed, ref deep);
            if (volume > 0) { foot[b] = all.Foot; under[b] = Math.Min(deep, all.Top - all.Low); }
            if (whole) cut[b] = 0;
            return volume * c.CellMeters * c.CellMeters + Slices(b, h, src, strength, rock.Blocks.Draw(b, step, 2), deep, sed);
        }

        struct Face
        {
            public float Top, Low, Hold;
            public int Peak, Foot;
        }

        struct Beds
        {
            public float Need, Cap, Seat, Next, Soft;
            public int State;
        }

        [ThreadStatic] static List<(float Key, int From, int To)> Order;

        float Strength(int i) => StandLo + (StandHi - StandLo) * Math.Max(0f, Math.Min(1f, 0.5f + 0.5f * rock.Jointing(i)));

        float Width(int a, int e) => Math.Max(MinWidthM, (float)Math.Sqrt(e - a) * c.CellMeters);

        Face Rim(int b, int a, int e, float[] h, float[] src)
        {
            var f = new Face { Top = float.MinValue, Low = float.MaxValue, Peak = -1, Foot = -1 };
            var rim = Sides ?? (Sides = new float[256]);
            if (rim.Length < 4 * (e - a)) rim = Sides = new float[4 * (e - a)];
            int sides = 0, own = Slab(cells[a]);
            bool slab = own == Slab(cells[e - 1]);
            for (int k = a; k < e; k++)
            {
                int i = cells[k], x = i % n, y = i / n;
                if (h[i] > f.Top) { f.Top = h[i]; f.Peak = i; }
                for (int d = -1; d < 8; d++)
                {
                    int j = i;
                    if (d >= 0)
                    {
                        int x1 = x + Grid.DX[d], y1 = y + Grid.DY[d];
                        if (x1 < 0 || y1 < 0 || x1 >= n || y1 >= n) continue;
                        j = y1 * n + x1;
                        if (label[j] == b && !sea[j] && (!slab || Slab(j) == own)) continue;
                    }
                    float v = Level(label[j] == b ? h : src, j);
                    if (d >= 0 && (d & 1) == 0) rim[sides++] = v;
                    if (v < f.Low) { f.Low = v; f.Foot = j; }
                }
            }
            Array.Sort(rim, 0, sides);
            f.Hold = sides > 0 ? rim[Math.Min(sides - 1, (int)(TopShare * sides))] : f.Top;
            return f;
        }

        Beds Column(in Face f)
        {
            float drop = f.Top - f.Low;
            int steps = Math.Min(ScanMax, Math.Max(2, (int)(drop / ScanM)));
            float dz = drop / steps;
            var s = new Beds { Cap = f.Top, Seat = f.Low, Next = f.Low };
            for (int k = 0; k < steps; k++)
            {
                float z = f.Top - (k + 0.5f) * dz, hard = rock.Hardness(f.Peak, z);
                bool firm = RockMass.Hold(c, hard) >= c.StandHold;
                s.Need += dz / (slope[f.Peak] * RockMass.SlopeFactor(c, hard));
                if (s.State == 0 && firm) { s.State = 1; s.Cap = z + 0.5f * dz; }
                else if (s.State == 1 && !firm) { s.State = 2; s.Seat = z + 0.5f * dz; }
                else if (s.State == 2 && firm) { s.State = 3; s.Next = z + 0.5f * dz; }
                if (s.State == 2) s.Soft += RockMass.Erodible(hard) * dz;
            }
            return s;
        }

        float Break(int b, int a, int e, float[] h, float[] src, int step, float seat, float next, Sediment sed, ref float deep)
        {
            var f = Rim(b, a, e, h, src);
            float drop = f.Top - f.Low;
            if (drop < MinDropM) return 0;
            var beds = Column(f);
            if (beds.State == 0) return 0;
            float strength = Strength(f.Peak), width = Width(a, e), free = f.Top - f.Hold;
            int above = 0;
            for (int k = a; k < e; k++) if (h[cells[k]] > f.Hold) above++;
            bool lone = free > TopSlender * (float)Math.Sqrt(Math.Max(1, above)) * c.CellMeters * strength;
            bool tall = beds.Need > width * strength || drop > c.MassRockSlope * slope[f.Peak] * width * strength;
            if (!tall && !lone && f.Top <= seat) return 0;
            int own = Slab(cells[a]);
            float ledge, grade, pick = rock.Blocks.Draw(own, step, 2), tilt = rock.Blocks.Draw(own, step, 3);
            if (lone) { ledge = f.Hold + 0.35f * pick * free; grade = 0; }
            else if (f.Top > seat) { ledge = seat - SeatLoss * (0.3f + pick) * (seat - next); grade = BedGrade * tilt; }
            else { ledge = f.Low; grade = c.MassRockSlope * (JointLo + (JointHi - JointLo) * tilt); }
            float mx = 0, my = 0;
            for (int k = a; k < e; k++) { mx += cells[k] % n; my += cells[k] / n; }
            float fx = f.Foot % n, fy = f.Foot / n, ux = mx / (e - a) - fx, uy = my / (e - a) - fy, ul = (float)Math.Sqrt(ux * ux + uy * uy);
            if (ul < 1e-3f) { ux = 1; uy = 0; ul = 1; }
            ux *= c.CellMeters / ul; uy *= c.CellMeters / ul;
            var aim = Aims(e - a);
            for (int k = a; k < e; k++)
            {
                float along = Math.Max(0, (cells[k] % n - fx) * ux + (cells[k] / n - fy) * uy);
                aim[k - a] = Math.Max(f.Low + Erosion.MinLandHeight, ledge + grade * along);
            }
            if (lone) Tilt(a, e, f.Peak, f.Top, aim, 0);
            float volume = Drop(b, a, e, h, src, aim, sed);
            if (volume > 0) deep = Math.Max(deep, f.Top - ledge);
            return volume;
        }

        void Tilt(int a, int e, int peak, float top, float[] aim, int off)
        {
            var fractures = rock.FormationAt(peak, top)?.Fractures;
            if (fractures == null) return;
            for (int s = 0; s < fractures.Count; s++)
            {
                if (!fractures[s].Gentle) continue;
                var j = joints.Set(Slab(cells[a]), fractures[s], s);
                float low = float.MaxValue;
                for (int pass = 0; pass < 2; pass++)
                    for (int k = a; k < e; k++)
                    {
                        if (aim[off + k - a] == float.MaxValue) continue;
                        float at = (j.SlopeX * (cells[k] % n - cells[a] % n) + j.SlopeZ * (cells[k] / n - cells[a] / n)) * c.CellMeters;
                        if (pass == 0) low = Math.Min(low, at);
                        else aim[off + k - a] += at - low;
                    }
                return;
            }
        }

        [ThreadStatic] static float[] Aim;
        [ThreadStatic] static int[] Feet;

        static float[] Aims(int count) => Aim == null || Aim.Length < 2 * count ? Aim = new float[Math.Max(256, 2 * count)] : Aim;

        float Drop(int b, int a, int e, float[] h, float[] src, float[] aim, Sediment sed)
        {
            int count = e - a;
            for (int k = a; k < e; k++) aim[count + k - a] = h[cells[k]];
            for (bool more = true; more;)
            {
                more = false;
                for (int k = a; k < e; k++)
                {
                    int i = cells[k], x = i % n, y = i / n;
                    if (aim[k - a] >= h[i]) continue;
                    float low = float.MaxValue;
                    for (int d = 0; d < 8; d++)
                    {
                        int x1 = x + Grid.DX[d], y1 = y + Grid.DY[d], j = y1 * n + x1;
                        if (x1 >= 0 && y1 >= 0 && x1 < n && y1 < n) low = Math.Min(low, Level(label[j] == b ? h : src, j));
                    }
                    float to = Math.Max(low, aim[k - a]);
                    if (to >= h[i]) continue;
                    h[i] = to;
                    more = true;
                }
            }
            float volume = 0;
            for (int k = a; k < e; k++)
            {
                float gone = aim[count + k - a] - h[cells[k]];
                if (gone <= 0) continue;
                volume += gone;
                sed?.Strip(cells[k], gone);
            }
            return volume;
        }

        float Slices(int b, float[] h, float[] src, float strength, float pick, float most, Sediment sed)
        {
            int from = start[b], edge = start[b + 1];
            var aim = Aims(edge - from);
            var feet = Feet == null || Feet.Length < edge - from ? Feet = new int[Math.Max(256, edge - from)] : Feet;
            bool any = false;
            for (int k = from; k < edge; k++)
            {
                int i = cells[k], x = i % n, y = i / n, at = -1;
                float to = src[i];
                for (int d = 0; d < 4; d++)
                {
                    float step = Grid.Dist[d] * c.CellMeters;
                    int wide = (int)(MinWidthM / step), dx = Grid.DX[d], dy = Grid.DY[d];
                    if (x < wide || y < wide || x >= n - wide || y >= n - wide) continue;
                    for (int w = 1; w <= wide; w++)
                        for (int a = 1; a <= w; a++)
                        {
                            int l = i - a * (dy * n + dx), r = i + (w + 1 - a) * (dy * n + dx);
                            float hl = Level(src, l), hr = Level(src, r), hold = Math.Max(hl, hr), free = src[i] - hold;
                            if (free <= w * step * strength || hold + 0.35f * pick * free >= to) continue;
                            to = hold + 0.35f * pick * free;
                            at = hl < hr ? l : r;
                        }
                }
                aim[k - from] = at < 0 || h[i] <= Math.Max(to, Erosion.MinLandHeight) ? float.MaxValue : Math.Max(to, Erosion.MinLandHeight);
                feet[k - from] = at;
            }
            for (int k = from; k < edge;)
            {
                int first = k, own = Slab(cells[k]), peak = cells[k];
                for (; k < edge && Slab(cells[k]) == own; k++) if (h[cells[k]] > h[peak]) peak = cells[k];
                Tilt(first, k, peak, h[peak], aim, first - from);
            }
            for (int k = from; k < edge; k++)
            {
                float gone = h[cells[k]] - aim[k - from];
                if (gone <= 0) { aim[k - from] = h[cells[k]]; continue; }
                any = true;
                if (gone <= most) continue;
                most = gone;
                foot[b] = feet[k - from];
                under[b] = gone;
            }
            return any ? Drop(b, from, edge, h, src, aim, sed) * c.CellMeters * c.CellMeters : 0;
        }

        float Pour(int b, float[] h, int step, Sediment sed)
        {
            int f = foot[b], at = f, a = start[b], e = start[b + 1];
            float area = c.CellMeters * c.CellMeters, drop = c.ReposeSlope * c.CellMeters, top = h[f], most = top + under[b], peak = 0;
            float held = sed == null ? 0 : Math.Min(HeldMostM3, fell[b] * c.BoulderShare);
            if (held < HeldLeastM3) held = 0;
            float left = (fell[b] - held) / area;
            toe.Clear(); met.Clear(); pile.Clear();
            toe.Push(top, f);
            met.Add(f);
            while (toe.Count > 0)
            {
                int i = toe.Pop(out float key);
                if (key < top) break;
                float to = Math.Min(key, most), need = pile.Count * (to - top);
                if (need >= left)
                {
                    top += left / pile.Count;
                    left = 0;
                    break;
                }
                left -= need;
                top = to;
                if (key >= most) break;
                if (!sea[i]) pile.Add((i, key));
                for (int d = 0; d < 8; d++)
                {
                    int x = i % n + Grid.DX[d], y = i / n + Grid.DY[d], j = y * n + x, dx = x - f % n, dy = y - f / n;
                    if (x < 0 || y < 0 || x >= n || y >= n || sea[j] || !met.Add(j)) continue;
                    toe.Push(h[j] + drop * (float)Math.Sqrt(dx * dx + dy * dy), j);
                }
            }
            foreach (var (i, key) in pile)
            {
                float add = top - key;
                if (add <= 0) continue;
                if (add > peak) { peak = add; at = i; }
                h[i] += add;
                sed?.Add(i, add, Sediment.TalusGrade(1f));
            }
            left *= area;
            if (sed == null || peak < ShowsM) return left + held;
            float mx = 0, my = 0;
            for (int k = a; k < e; k++) { mx += cells[k] % n; my += cells[k] / n; }
            float ox = at % n - mx / (e - a), oy = at / n - my / (e - a);
            int dir = 0;
            float best = float.MinValue;
            for (int d = 0; d < 8; d++)
            {
                float m = (Grid.DX[d] * ox + Grid.DY[d] * oy) / Grid.Dist[d];
                if (m > best) { best = m; dir = d; }
            }
            Falls.Add(new Fall { Cell = at, VolumeM3 = fell[b] - held - left, BoulderM3 = held, SourceY = h[cells[a]], Rock = rock.KindAt(cells[a], h[cells[a]]), Direction = (byte)dir, Age = (ushort)(c.StepCount - 1 - step) });
            HeldM3 += held;
            raised.Add(peak);
            return left;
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

        public void Standing(float[] h, float least, bool[] sand, out int[] at, out float[] depth)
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
                        bool front = sea[y * n + x] || sand != null && sand[y * n + x] && !sand[i];
                        float fall = (h[i] - Level(h, y * n + x)) / Grid.Dist[d];
                        if (fall > steepest) { steepest = fall; lip = i; }
                        if (front && (d & 1) == 0 && fall > highest) { highest = fall; shore = i; }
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
