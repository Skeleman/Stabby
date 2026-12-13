using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Stabby.World
{
    sealed class BlockFailure
    {
        const float MinDropM = 6f, ScanM = 4f, SoftFaceM = 12f, MinWidthM = 25f;
        const float StandLo = 1.4f, StandHi = 3f, LedgeLo = 0.5f, LedgeHi = 0.9f, LedgeSnapM = 100f, SeatedTilt = 0.2f, TiltLo = 0.02f, TiltHi = 0.16f, RoughM = 0.8f, SeatLoss = 0.4f, TopShare = 0.65f, TopSlender = 0.4f, RigidHold = 0.2f, StreamM2 = 2e5f, DrainGrade = 0.03f;
        const float PileHeightShare = 0.35f, PileRepose = 0.75f, PileCellsLo = 1.8f, PileCellsHi = 3.2f, PileReach = 3.5f, LumpVolumeM3 = 4e4f;
        const int ScanMax = 48, MaxLumps = 5;
        const float ShowsM = 0.5f, BuriedM = 4f;

        readonly WorldConfig c;
        readonly RockMass rock;
        readonly bool[] sea;
        readonly float[] slope;
        readonly int n, count;
        readonly int[] label, start, cells, foot;
        readonly float[] cut, fell, under;
        public readonly List<Fall> Falls = new List<Fall>();
        readonly List<float> raised = new List<float>();

        public BlockFailure(WorldConfig c, RockMass rock, bool[] sea, float[] slope)
        {
            this.c = c; this.rock = rock; this.sea = sea; this.slope = slope;
            n = c.Size;
            bool parents = c.CellMeters > Blocks.CoarsestCellM;
            count = rock.Blocks.Count(parents);
            label = new int[n * n];
            int[] up = null;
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
        }

        [ThreadStatic] static float[] Rim;

        float Level(float[] h, int i) => sea[i] ? 0 : h[i];

        public void Pass(float[] h, float[] src, float[] q, float[] power, int step, bool first, float[] flux, Sediment sed)
        {
            Array.Copy(h, src, h.Length);
            Parallel.For(0, count, b => fell[b] = Try(b, h, src, q, power, step, first, sed));
            for (int b = 0; b < count; b++)
                if (fell[b] > 0)
                {
                    Pile(b, h, q, step, sed);
                    if (!sea[foot[b]]) flux[foot[b]] += fell[b] * (1 - c.DebrisShare);
                }
        }

        public void Share(float[] hard)
        {
            Parallel.For(0, count, b =>
            {
                int a = start[b], e = start[b + 1];
                float sum = 0;
                for (int k = a; k < e; k++) sum += hard[cells[k]];
                sum /= Math.Max(1, e - a);
                for (int k = a; k < e; k++) hard[cells[k]] = sum;
            });
        }

        public void Carry(float[] h, float[] src, int[] recv, float[] flux, float[] q, float[] hard)
        {
            Array.Copy(h, src, h.Length);
            float area = c.CellMeters * c.CellMeters, m2 = c.ErosionRainMm / 1000f, bed = StreamM2;
            Parallel.For(0, count, b =>
            {
                int a = start[b], e = start[b + 1];
                if (a == e) return;
                float firm = RockMass.Hold(c, hard[cells[a]]), sum = 0, weight = 0;
                firm = Grid.Smoothstep(0, RigidHold, firm);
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
                    h[i] = to;
                }
            });
        }

        float Try(int b, float[] h, float[] src, float[] q, float[] power, int step, bool first, Sediment sed)
        {
            int a = start[b], e = start[b + 1];
            if (a == e) return 0;
            float top = float.MinValue, low = float.MaxValue, mx = 0, my = 0;
            int iT = -1, iF = -1, sides = 0;
            float[] rim = Rim ?? (Rim = new float[256]);
            if (rim.Length < 4 * (e - a)) rim = Rim = new float[4 * (e - a)];
            for (int k = a; k < e; k++)
            {
                int i = cells[k], x = i % n, y = i / n;
                mx += x; my += y;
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
            mx /= e - a; my /= e - a;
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
                cut[b] = soft <= 0 ? 0 : cut[b] + c.TimeStepYears * open * (c.WeatherCut + (sea[iF] ? c.WaveCut : 0)) + (sea[iF] ? 0 : c.UndercutRate * open * power[iF]);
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
            bool seated = false;
            for (int k = 0; k * ScanM <= LedgeSnapM; k++)
            {
                float z = ledge - k * ScanM;
                if (z <= low) break;
                if (RockMass.Hold(c, rock.Hardness(iT, z)) < c.StandHold || RockMass.Hold(c, rock.Hardness(iT, z + ScanM)) >= c.StandHold) continue;
                ledge = z;
                seated = true;
                break;
            }
            float dx = mx - iF % n + rock.Blocks.Draw(b, step, 3) * 2 - 1, dy = my - iF / n + rock.Blocks.Draw(b, step, 4) * 2 - 1, dl = (float)Math.Sqrt(dx * dx + dy * dy) + 1e-6f;
            float tilt = (TiltLo + (TiltHi - TiltLo) * rock.Blocks.Draw(b, step, 5)) * c.CellMeters / dl * (seated ? SeatedTilt : 1), volume = 0;
            for (int k = a; k < e; k++)
            {
                int i = cells[k];
                float to = Math.Max(low + Erosion.MinLandHeight, ledge + tilt * ((i % n - mx) * dx + (i / n - my) * dy) + RoughM * (2 * rock.Blocks.Draw(i, step, 6) - 1));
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

        void Pile(int b, float[] h, float[] q, int step, Sediment sed)
        {
            int f = foot[b], fx = f % n, fy = f / n, a = start[b], e = start[b + 1];
            float mx = 0, my = 0, cm = c.CellMeters;
            for (int k = a; k < e; k++) { mx += cells[k] % n; my += cells[k] / n; }
            float dx = fx - mx / (e - a), dy = fy - my / (e - a), dl = (float)Math.Sqrt(dx * dx + dy * dy);
            if (dl < 1e-3f) return;
            dx /= dl; dy /= dl;
            int lumps = Math.Min(MaxLumps, 1 + (int)(fell[b] * c.DebrisShare / LumpVolumeM3));
            float spread = 0.5f * (float)Math.Sqrt(e - a), volume = fell[b] * c.DebrisShare * (1 - c.BoulderShare) / lumps;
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
                if (sed == null || peak < ShowsM) continue;
                int dir = 0;
                float best = float.MinValue;
                for (int d = 0; d < 8; d++)
                {
                    float m = (Grid.DX[d] * dx + Grid.DY[d] * dy) / Grid.Dist[d];
                    if (m > best) { best = m; dir = d; }
                }
                Falls.Add(new Fall { Cell = at, VolumeM3 = sum * cm * cm, Rock = rock.KindAt(cells[a], h[cells[a]]), Direction = (byte)dir, Age = (ushort)(c.ErosionSteps - 1 - step) });
                raised.Add(peak);
            }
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

        public void Standing(float[] h, float least, out int[] at, out float[] depth)
        {
            var found = new List<(int Cell, float Cut)>();
            for (int b = 0; b < count; b++)
            {
                if (cut[b] < least) continue;
                float steepest = 0;
                int lip = -1;
                for (int k = start[b]; k < start[b + 1]; k++)
                    for (int d = 0, i = cells[k]; d < 8; d++)
                    {
                        int x = i % n + Grid.DX[d], y = i / n + Grid.DY[d];
                        if (x < 0 || y < 0 || x >= n || y >= n) continue;
                        float fall = (h[i] - Level(h, y * n + x)) / Grid.Dist[d];
                        if (fall > steepest) { steepest = fall; lip = i; }
                    }
                if (lip >= 0) found.Add((lip, cut[b]));
            }
            found.Sort();
            at = found.ConvertAll(f => f.Cell).ToArray();
            depth = found.ConvertAll(f => f.Cut).ToArray();
        }
    }
}
