using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Stabby.World
{
    public sealed class BlockFailure
    {
        public const float StreamM2 = 4e4f;
        const float MinDropM = 6f, ScanM = 4f, SoftFaceM = 12f, MinWidthM = 25f;
        public const float StandHi = 3f, TopSlender = 0.4f, TopLedge = 0.35f;
        const float StandLo = 1.4f, JointLo = 0.4f, JointHi = 1f, BedGrade = 0.3f, SeatLoss = 0.4f, JointPull = 0.7f, TopShare = 0.65f, RigidHold = 0.2f, DrainGrade = 0.03f, PlaneLo = 1.3f, PlaneHi = 1.45f, CrackLean = 0.4f, OffAxis = 1.0823922f, RestWide = 1.5f;
        const float PileHeightShare = 0.35f;
        const int ScanMax = 48;
        const float ShowsM = 0.5f, BuriedM = 4f, HeldLeastM3 = 30f, HeldMostM3 = 300f;
        const float PlatformM = -1.5f, HeapClearM = 50f, HeapCapM = 45f, BeachM = 4f, WaterlineM = 3f, FetchM = 1500f, FetchLo = 0.1f, FetchHi = 0.45f, WearFloor = 0.5f, SandFetch = 0.8f, SoftBankM = 25f, BankWearM = 16f, WrapLo = 0.4f, WrapHi = 3f, ReachM = 180f, HardWear = 0.3f, ShoalM = 500f;
        const float FacedGrade = 0.6f, RockShoreM = 3f, SettleShare = 0.5f, ShelfSandShare = 0.25f, FillEaseM = 10f;
        const int EdgeSplit = 5;
        const float FlatDet = 0.01f;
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
        int shelf;
        volatile bool moved = true;
        public readonly float[] Notch;
        public readonly bool[] Heap, Gone;
        public readonly List<Fall> Falls = new List<Fall>();
        public double HeldM3;
        public long HeapTicks;
        readonly List<float> raised = new List<float>();
        readonly MinHeap toe = new MinHeap();
        readonly HashSet<int> met = new HashSet<int>();
        readonly List<(int Cell, float Key)> pile = new List<(int Cell, float Key)>();

        readonly float[] crack;
        readonly Stack<int> open = new Stack<int>();
        float[] line;
        int[] stamp;
        int mark, footX, footY;

        public BlockFailure(WorldConfig c, RockMass rock, bool[] sea, float[] slope, bool[] pad, float[] crack = null)
        {
            this.crack = crack ?? new float[c.Size * c.Size];
            this.c = c; this.rock = rock; this.sea = sea; this.slope = slope; this.pad = pad;
            n = c.Size;
            bool parents = Blocks.Clusters(c.CellMeters);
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
            cut = new float[count]; fell = new float[count]; under = new float[count];
            foot = new int[count];
            Array.Fill(foot, -1);
            was = new bool[n * n]; shore = new float[n * n]; off = new float[n * n]; carry = new float[n * n]; dep = new float[n * n]; norm = new float[n * n]; spill = new float[count]; front = new int[count]; Notch = new float[count]; Heap = new bool[count]; Gone = new bool[count];
            inland = WorldSketch.CoastDistance(n, sea, true, new float[n * n]);
        }

        public void Enter(BlockFailure from, float[] h)
        {
            bool split = up == null && from.up != null;
            int f = n / from.n;
            float half = (f - 1) * 0.5f;
            for (int b = 0; b < count; b++)
            {
                int p = split ? from.up[b] : b;
                Heap[b] = from.Heap[p];
                Gone[b] = from.Gone[p];
                if (!Heap[b] && !Gone[b]) continue;
                for (int k = start[b]; k < start[b + 1]; k++)
                {
                    int i = cells[k], j = i / n / f * from.n + i % n / f;
                    if (Gone[b] || from.sea[j] && (from.inland[j] > 0 || from.Lost((i % n - half) / f, (i / n - half) / f))) Drown(i, h);
                }
            }
            if (!split)
            {
                Array.Copy(from.Notch, Notch, count);
                Array.Copy(from.cut, cut, count);
                return;
            }
            var d = WorldSketch.CoastDistance(n, sea, true, shore);
            Workers.For(0, count, b =>
            {
                float least = float.MaxValue;
                for (int k = start[b]; k < start[b + 1]; k++) if (!sea[cells[k]]) least = Math.Min(least, d[cells[k]]);
                if (least < float.MaxValue) Notch[b] = Math.Max(0, from.Notch[from.up[b]] - (least - 1) * c.CellMeters);
            });
        }

        bool Lost(float u, float v)
        {
            int x0 = Math.Max(0, Math.Min(n - 2, (int)u)), y0 = Math.Max(0, Math.Min(n - 2, (int)v));
            float tx = Math.Max(0, Math.Min(1, u - x0)), ty = Math.Max(0, Math.Min(1, v - y0)), gone = 0, held = 0;
            for (int d = 0; d < 4; d++)
            {
                int j = (y0 + d / 2) * n + x0 + d % 2;
                if (inland[j] <= 0) continue;
                float w = (d % 2 == 0 ? 1 - tx : tx) * (d < 2 ? 1 - ty : ty);
                if (sea[j]) gone += w;
                else held += w;
            }
            return gone > held;
        }

        public void Edges(float[] h, bool[] sand = null)
        {
            var from = (float[])h.Clone();
            var raise = new float[n * n];
            Workers.For(1, n - 1, y =>
            {
                var sum = new float[9]; var num = new int[9]; var lab = new int[9]; var midX = new float[9]; var midY = new float[9];
                for (int x = 1; x < n - 1; x++)
                {
                    int i = y * n + x, kinds = 0;
                    bool wash = false, shore = sea[i];
                    for (int d = 0; d < 8; d++) { int j = i + Grid.DY[d] * n + Grid.DX[d]; wash |= !sea[j] && from[j] < BeachM; shore |= sea[j]; }
                    if (sea[i] && wash || sand != null && sand[i]) continue;
                    float lo = float.MaxValue, hi = float.MinValue;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int j = i + dy * n + dx, l = sea[j] ? -1 : label[j], k = 0;
                            float v = Level(from, j);
                            lo = Math.Min(lo, v); hi = Math.Max(hi, v);
                            while (k < kinds && lab[k] != l) k++;
                            if (k == kinds) { lab[k] = l; sum[k] = 0; num[k] = 0; midX[k] = 0; midY[k] = 0; kinds++; }
                            sum[k] += v; num[k]++; midX[k] += dx; midY[k] += dy;
                        }
                    if (kinds < 2 || hi - lo < MinDropM) continue;
                    float xx = 0, xy = 0, yy = 0, xh = 0, yh = 0;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int j = i + dy * n + dx, k = 0;
                            if (sea[j]) continue;
                            while (lab[k] != label[j]) k++;
                            float ax = dx - midX[k] / num[k], ay = dy - midY[k] / num[k], rise = from[j] - sum[k] / num[k];
                            xx += ax * ax; xy += ax * ay; yy += ay * ay; xh += ax * rise; yh += ay * rise;
                        }
                    float det = xx * yy - xy * xy, gx = det > FlatDet ? (xh * yy - yh * xy) / det : 0, gy = det > FlatDet ? (yh * xx - xh * xy) / det : 0;
                    for (int k = 0; k < kinds; k++)
                        if (lab[k] != -1) sum[k] = num[k] * Math.Max(lo, Math.Min(hi, (sum[k] - gx * midX[k] - gy * midY[k]) / num[k]));
                    float total = 0, spread = shore ? ShoreSpread : EdgeSpread;
                    int dry = 0;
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
                            if (k < kinds && lab[k] != -1) dry++;
                            total += k == kinds || l == label[i] && !sea[i] ? from[i] : sum[k] / num[k];
                        }
                    total /= EdgeSplit * EdgeSplit;
                    if (!sea[i]) h[i] = Math.Max(Erosion.MinLandHeight, total);
                    else if (total > RockShoreM && 2 * dry > EdgeSplit * EdgeSplit) raise[i] = total;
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
            float most = c.ShelfMeters / c.CellMeters, deepest = -1f - c.WaveBaseM;
            shelf = 0;
            Array.Clear(norm, 0, norm.Length);
            for (int y = 1; y < n - 1; y++)
                for (int i = y * n + 1, end = y * n + n - 1; i < end; i++)
                    if (sea[i] && (off[i] <= most || h[i] > deepest && h[i] > WaveBase(off[i])))
                    {
                        if (shelf == order.Length)
                        {
                            Array.Resize(ref order, Math.Max(4096, 2 * shelf));
                            keys = new float[order.Length];
                        }
                        order[shelf++] = i;
                        norm[i] = 4;
                    }
            for (int k = 0; k < shelf; k++)
                for (int d = 0; d < 8; d++)
                {
                    int i = order[k], j = i + Grid.DY[d] * n + Grid.DX[d];
                    if (norm[j] > 0) norm[i] += d % 2 == 0 ? 2 : 1;
                }
            for (int k = 0; k < shelf; k++) keys[k] = off[order[k]];
            Array.Sort(keys, order, 0, shelf);
        }

        void Floor(float[] h, Sediment sed)
        {
            Array.Clear(carry, 0, carry.Length);
            for (int b = 0; b < count; b++) if (spill[b] > 0) carry[front[b]] += ShelfSandShare * spill[b];
            Array.Clear(dep, 0, dep.Length);
            Workers.For(0, shelf, k =>
            {
                int i = order[k];
                if (h[i] > WaveBase(off[i])) dep[i] = c.FloorWearM * RockMass.Erodible(rock.Sound(i, h[i]));
            });
            Workers.For(0, shelf, k =>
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
            Workers.For(0, shelf, k => room[order[k]] = SandRest(off[order[k]]) - h[order[k]]);
            for (int k = 0; k < shelf; k++)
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
            Workers.For(0, shelf, k =>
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
                bool all = up != null;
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
                if (drowned) Gone[b] = true;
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
                float back = ((i % n - mx) * dx + (i / n - my) * dy) / dl / half, lie = high * Math.Max(0.1f, 0.5f + 0.5f * back), to = Erosion.MinLandHeight + lie - Math.Min(0.6f * lie, c.ReposeSlope * c.CellMeters) * rock.Blocks.Draw(i, step, 20);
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

        public double Pass(float[] h, float[] src, float[] q, float[] power, int step, bool first, float[] flux, float[] fall, Sediment sed, float[] plucked = null)
        {
            Array.Copy(h, src, h.Length);
            Workers.For(0, count, b => fell[b] = (Heap[b] ? 0 : Try(b, h, src, q, power, step, first, sed)) + Take(b, plucked));
            double lost = 0;
            HeldM3 = 0;
            long began = Stopwatch.GetTimestamp();
            for (int b = 0; b < count; b++)
                if (fell[b] > 0)
                {
                    float loose = Pour(b, h, step, sed);
                    if (!sea[foot[b]])
                    {
                        flux[foot[b]] += loose;
                        fall[foot[b]] += loose;
                    }
                    else lost += loose;
                }
            HeapTicks += Stopwatch.GetTimestamp() - began;
            return lost;
        }


        public double Walls(float[] h, float[] flux, float[] fall, Sediment sed)
        {
            if (up != null) return 0;
            var rows = new List<(float Drop, int At)>[n];
            Workers.For(0, n, y =>
            {
                List<(float, int)> row = null;
                for (int i = y * n; i < y * n + n; i++)
                {
                    if (sea[i]) continue;
                    int j = Foot(h, i, out float drop, out float run);
                    if (j >= 0 && (Fails(h, i, j, drop, run, 0, out _, out _, out _) || Lone(h, i, drop, out _))) (row ??= new List<(float, int)>()).Add((drop, i));
                }
                rows[y] = row;
            });
            var walls = new List<(float Drop, int At)>();
            foreach (var row in rows) if (row != null) walls.AddRange(row);
            walls.Sort((a, b) => a.Drop != b.Drop ? b.Drop.CompareTo(a.Drop) : a.At.CompareTo(b.At));
            double lost = 0;
            for (int w = 0; w < walls.Count; w++)
            {
                int i = walls[w].At, j = Foot(h, i, out float drop, out float run);
                if (j < 0) continue;
                double volume = (Fails(h, i, j, drop, run, rock.Blocks.Draw(label[i], 0, 3), out float grade, out float dipX, out float dipY) ? Wedge(h, i, j, Level(h, j), grade, dipX, dipY, sed, walls) : Topple(h, i, drop, sed, walls)) * c.CellMeters * c.CellMeters;
                if (sea[j] || flux == null) { lost += volume; continue; }
                flux[j] += (float)volume;
                fall[j] += (float)volume;
            }
            return lost;
        }

        float Topple(float[] h, int i, float drop, Sediment sed, List<(float Drop, int At)> bared)
        {
            if (!Lone(h, i, drop, out float hold)) return 0;
            float fell = (h[i] - hold) * (1 - TopLedge * rock.Blocks.Draw(label[i], 0, 2));
            sed?.Strip(i, fell);
            h[i] -= fell;
            bared.Add((0, i));
            int x = i % n, y = i / n;
            for (int d = 0; d < 8; d++)
            {
                int nx = x + Grid.DX[d], ny = y + Grid.DY[d];
                if (nx >= 0 && ny >= 0 && nx < n && ny < n && !sea[ny * n + nx]) bared.Add((0, ny * n + nx));
            }
            return fell;
        }

        bool Lone(float[] h, int i, float drop, out float hold)
        {
            int x = i % n, y = i / n;
            float first = float.MinValue;
            hold = float.MinValue;
            for (int d = 0; d < 8; d++)
            {
                int nx = x + Grid.DX[d], ny = y + Grid.DY[d];
                if (nx < 0 || ny < 0 || nx >= n || ny >= n) continue;
                float v = Level(h, ny * n + nx);
                if (v > first) { hold = first; first = v; }
                else if (v > hold) hold = v;
            }
            return drop >= MinDropM && Slender(h[i] - hold, 1, Strength(label[i]));
        }

        float Strength(int b) => StandLo + (StandHi - StandLo) * rock.Blocks.Draw(b, 0, 1);

        bool Slender(float free, int above, float strength) => free > TopSlender * ((float)Math.Sqrt(Math.Max(1, above)) * c.CellMeters) * strength;

        bool Fails(float[] h, int i, int j, float drop, float run, float draw, out float grade, out float dipX, out float dipY)
        {
            dipX = dipY = 0;
            if (!Steep(c, rock, i, Level(h, j), drop, run, draw, out float mid, out grade, out float lean)) return false;
            if (drop > Stands(c, rock, i, mid, slope[i], rock.Blocks.Draw(label[i], 0, 1)) * lean) return true;
            float flattest = rock.JointLean(i, mid);
            if (flattest <= 0 || drop * OffAxis <= flattest * run) return false;
            float fallX = 0, fallY = 0;
            Fall(h, i, ref fallX, ref fallY);
            Fall(h, j, ref fallX, ref fallY);
            grade = rock.JointSlide(i, mid, fallX, fallY, out dipX, out dipY);
            return grade > 0 && h[i] > Rest(h, i, grade, dipX, dipY, stackalloc int[4]) + 0.01f;
        }

        void Fall(float[] h, int i, ref float fallX, ref float fallY)
        {
            int x = i % n, y = i / n;
            if (x < 1 || y < 1 || x >= n - 1 || y >= n - 1) return;
            float nw = Level(h, i - n - 1), ne = Level(h, i - n + 1), sw = Level(h, i + n - 1), se = Level(h, i + n + 1);
            fallX += nw + 2 * Level(h, i - 1) + sw - ne - 2 * Level(h, i + 1) - se;
            fallY += nw + 2 * Level(h, i - n) + ne - sw - 2 * Level(h, i + n) - se;
        }

        static bool Steep(WorldConfig c, RockMass rock, int i, float low, float drop, float run, float plane, out float mid, out float grade, out float lean)
        {
            mid = low + 0.5f * drop;
            grade = c.MassRockSlope * (PlaneLo + (PlaneHi - PlaneLo) * plane);
            lean = 1;
            if (drop < MinDropM || drop <= grade * run * (1 - CrackLean) || RockMass.Hold(c, rock.Hardness(i, mid)) < c.StandHold) return false;
            lean = 1 - CrackLean * rock.Fracture(i, low).Density;
            return drop > grade * run * lean;
        }

        static float Stands(WorldConfig c, RockMass rock, int i, float mid, float slope, float strength) => c.MassRockSlope * slope * rock.JointSpacing(i, mid) * (StandLo + (StandHi - StandLo) * strength);

        public static bool TooTall(WorldConfig c, RockMass rock, bool[] sea, float[] h, int i, out float drop) =>
            Foot(h, sea, c.Size, c.CellMeters, i, out drop, out float run) is var j && j >= 0 && Steep(c, rock, i, sea[j] ? 0 : h[j], drop, run, 1, out float mid, out _, out float lean) && drop > Stands(c, rock, i, mid, Erosion.MostSlope(c), 1) * lean;

        int Foot(float[] h, int i, out float drop, out float run) => Foot(h, sea, n, c.CellMeters, i, out drop, out run);

        static int Foot(float[] h, bool[] sea, int n, float cell, int i, out float drop, out float run)
        {
            int at = -1, x = i % n, y = i / n;
            float best = 0;
            drop = run = 0;
            for (int d = 0; d < 8; d++)
            {
                int nx = x + Grid.DX[d], ny = y + Grid.DY[d], j = ny * n + nx;
                if (nx < 0 || ny < 0 || nx >= n || ny >= n) continue;
                float l = cell * (Grid.DX[d] != 0 && Grid.DY[d] != 0 ? 1.41421356f : 1f), v = h[i] - (sea[j] ? 0 : h[j]);
                if (v / l > best) { best = v / l; at = j; drop = v; run = l; }
            }
            return at;
        }

        float Line(int k, float grade)
        {
            if (stamp[k] >= mark) return line[k];
            int dx = k % n - footX, dy = k / n - footY, m = Math.Max(Math.Abs(dx), Math.Abs(dy)), px = Near(dx, m), py = Near(dy, m);
            float z = Line((footY + py) * n + footX + px, grade), hard = rock.Bulk(k, z, out var zone);
            float rise = Math.Min(grade * (1 - CrackLean * zone.Density), slope[k] * RockMass.SlopeFactor(c, hard));
            stamp[k] = mark;
            return line[k] = z + rise * c.CellMeters * ((float)Math.Sqrt(dx * dx + dy * dy) - (float)Math.Sqrt(px * px + py * py));
        }

        static int Near(int d, int m) => d >= 0 ? (2 * d * (m - 1) + m) / (2 * m) : -((-2 * d * (m - 1) + m) / (2 * m));

        double Wedge(float[] h, int i, int j, float low, float grade, float dipX, float dipY, Sediment sed, List<(float Drop, int At)> bared)
        {
            line ??= new float[n * n];
            stamp ??= new int[n * n];
            footX = j % n; footY = j / n;
            mark += 2;
            stamp[j] = mark;
            line[j] = low;
            float least = low + Erosion.MinLandHeight;
            bool slide = dipX != 0 || dipY != 0;
            double sum = 0;
            Span<int> under = stackalloc int[4];
            open.Push(i);
            while (open.Count > 0)
            {
                int k = open.Pop(), x = k % n, y = k / n;
                under.Fill(k);
                if (sea[k] || h[k] <= least + 0.01f) continue;
                bool met = stamp[k] > mark;
                float to = !slide ? Math.Max(least, Line(k, grade)) : label[k] == label[i] ? Math.Max(least, Rest(h, k, grade, dipX, dipY, under)) : h[k];
                stamp[k] = mark + 1;
                bool rests = h[k] <= to + 0.01f;
                if (!met && (k != i || !rests)) bared.Add((0, k));
                if (rests) continue;
                if (slide && !met)
                {
                    open.Push(k);
                    foreach (int q in under) if (q != k) open.Push(q);
                    continue;
                }
                sum += h[k] - to;
                sed?.Strip(k, h[k] - to);
                h[k] = to;
                for (int d = 0; d < 8; d++)
                {
                    int nx = x + Grid.DX[d], ny = y + Grid.DY[d];
                    if (nx >= 0 && ny >= 0 && nx < n && ny < n) open.Push(ny * n + nx);
                }
            }
            return sum;
        }

        float Rest(float[] h, int k, float grade, float dipX, float dipY, Span<int> at)
        {
            int x = k % n, y = k / n, sx = dipX > 0 ? 1 : -1, sy = dipY > 0 ? 1 : -1;
            float ax = Math.Abs(dipX), ay = Math.Abs(dipY), far = Math.Max(ax, ay), near = Math.Min(ax, ay), side = near / far, sum = 0, all = 0;
            at.Fill(k);
            for (int o = -1; o <= 2; o++)
            {
                float w = RestWide - Math.Abs(o - side);
                if (w <= 0) continue;
                int qx = ax >= ay ? x + sx : x + o * sx, qy = ax >= ay ? y + o * sy : y + sy, q = qy * n + qx;
                bool beside = o < 0 || o >= side + 1;
                if (qx < 0 || qy < 0 || qx >= n || qy >= n)
                {
                    if (beside) continue;
                    return h[k];
                }
                if (beside && label[q] != label[k]) continue;
                at[o + 1] = q;
                sum += w * (Level(h, q) + grade * c.CellMeters * (far + o * near));
                all += w;
            }
            return sum / all;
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
                int a = start[b], e = start[b + 1];
                float sum = 0, sound = 0;
                if (a == e || sea[cells[a]]) return;
                for (int k = a; k < e; k++)
                {
                    float w = 1 - crack[cells[k]];
                    sum += w * hard[cells[k]];
                    sound += w;
                }
                if (sound <= 0) return;
                sum /= sound;
                float f = Faced(b, h);
                for (int k = a; k < e; k++) hard[cells[k]] += (sum - hard[cells[k]]) * f * (1 - crack[cells[k]]);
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
                    float w = (1 - crack[cells[k]]) * (1 - Grid.Smoothstep(bed, 4 * bed, q[cells[k]] / m2));
                    sum += w * flux[cells[k]]; weight += w;
                }
                if (weight <= 0) return;
                sum /= weight;
                for (int k = a; k < e; k++)
                {
                    int i = cells[k];
                    float w = firm * (1 - crack[i]) * (1 - Grid.Smoothstep(bed, 4 * bed, q[i] / m2));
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
            float width = Math.Max(MinWidthM, (float)Math.Sqrt(e - a) * c.CellMeters), strength = Strength(b);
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
            bool lone = Slender(free, above, strength);
            bool tall = need > width * strength || drop > c.MassRockSlope * steep * width * strength, loose = cut[b] > c.BlockHold * width * strength;
            if (!tall && !loose && !lone) return 0;
            float ledge, grade, pick = rock.Blocks.Draw(b, step, 2), tilt = rock.Blocks.Draw(b, step, 3);
            if (lone) { ledge = hold + TopLedge * pick * free; grade = BedGrade * tilt; }
            else if (loose && cap - seat > 0) { ledge = seat - SeatLoss * (0.3f + pick) * (seat - (state == 3 ? next : low)); grade = BedGrade * tilt; }
            else { ledge = low; grade = c.MassRockSlope * (JointLo + (JointHi - JointLo) * tilt); }
            float mx = 0, my = 0;
            for (int k = a; k < e; k++) { mx += cells[k] % n; my += cells[k] / n; }
            float fx = iF % n, fy = iF / n, ux = mx / (e - a) - fx, uy = my / (e - a) - fy, ul = (float)Math.Sqrt(ux * ux + uy * uy);
            if (ul < 1e-3f) { ux = 1; uy = 0; ul = 1; }
            ux /= ul; uy /= ul;
            if (!lone && rock.NearestJoint(iT, 0.5f * (top + low), ux, uy, out float jx, out float jy))
            {
                float px = ux + JointPull * (jx - ux), py = uy + JointPull * (jy - uy), ahead = Math.Max(1e-3f, px * ux + py * uy);
                ux = px / ahead; uy = py / ahead;
            }
            ux *= c.CellMeters; uy *= c.CellMeters;
            float volume = 0;
            for (int k = a; k < e; k++)
            {
                int i = cells[k];
                float along = Math.Max(0, (i % n - fx) * ux + (i / n - fy) * uy);
                float to = Math.Max(low + Erosion.MinLandHeight, ledge + grade * along);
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
            Falls.Add(new Fall { Cell = at, VolumeM3 = fell[b] - held - left, BoulderM3 = held, SourceY = h[cells[a]], Rock = rock.KindAt(cells[a], h[cells[a]]), Direction = (byte)dir, Age = (ushort)(c.ErosionSteps - 1 - step) });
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
