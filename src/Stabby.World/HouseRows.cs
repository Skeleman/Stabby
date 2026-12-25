using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float RowGrade = 0.08f, RowTurnCos = 0.9f, RowKnotM = 12f, RowLean = 0.7f, RowBendM = 0.08f, RowWallM = 2f, RowStairM = 1f, RowShiftM = 4f, RowShiftStepM = 0.25f, RowLevelM = 0.08f, RowPullM = 0.05f, RowSpreadM = 3f, RowSlackM = 6f, RowShortest = 0.6f, RowSpare = 1.5f, RowGapShare = 0.15f, RowBackShare = 0.5f, RowTightM = 1.5f, RowYardM = 7f, RowLaneM = 2f, RowEndM = 4f, RowSeekM = 1.5f, RowSteep = 0.25f, RowTryM = 3f, RowClimbMost = 0.4f;
        public const int RowMost = 6, RowLeans = 12, RowLinkApart = 3, RowTries = 5, RowDraws = 8, RowShares = 2;

        bool HillAxis(float bx, float bz, float reach, ref float ux, ref float uz)
        {
            float gx = 0, gz = 0, sum = 0;
            for (int ring = 1; ring <= 2; ring++)
                for (int k = 0; k < TownRing; k++)
                {
                    FanDir(k, 0.70710678f, out float fu, out float fv);
                    float dx = fu * reach * ring * 0.5f, dz = fv * reach * ring * 0.5f, y = GroundAt(detail, cm, bx + dx, bz + dz);
                    gx += dx * y; gz += dz * y; sum += dx * dx;
                }
            gx /= sum; gz /= sum;
            float grade = (float)Math.Sqrt(gx * gx + gz * gz);
            if (grade < RowGrade) return false;
            float dir = -gz * ux + gx * uz < 0 ? -1f : 1f;
            ux = -gz / grade * dir; uz = gx / grade * dir;
            return true;
        }

        float RowGapM(TownDef t)
        {
            float deep = 0;
            foreach (var s in t.Sites)
                if (s.Place == TownSite.Lane) deep = Math.Max(deep, 0.64f * lib.Objects[lib.Objects.FindIndex(o => o.Id == s.ObjectId)].Placement.SizeMaxM);
            return t.LaneWidthM + 2 * t.SetbackM + deep + RowStairM + RowShiftM + RowWallM;
        }

        float[] RowLanes(TownDef t, float bx, float bz, float ux, float uz, Rng rng)
        {
            float px = -uz, pz = ux, len = t.LaneM, gap = RowGapM(t);
            if (GroundAt(detail, cm, bx + px * len, bz + pz * len) < GroundAt(detail, cm, bx - px * len, bz - pz * len)) { px = -px; pz = -pz; }
            int n = Math.Max(2, (int)Math.Round(len / RowKnotM)), knots = 2 * n + 1;
            float step = len / n, want = 0, holds = 0, slot = t.SlotM;
            foreach (var s in t.Sites)
                if (s.Place == TownSite.Lane) { want += s.Max; int d = lib.Objects.FindIndex(o => o.Id == s.ObjectId); slot = Math.Max(slot, 2 * footprint[d] * lib.Objects[d].Placement.SizeMaxM + t.SlotM); }
            int house = t.Sites.Find(s => s.Place == TownSite.Lane) is TownSite home ? lib.Objects.FindIndex(o => o.Id == home.ObjectId) : -1;
            var lanes = new List<float>();
            bool Free(int i, float v, float side)
            {
                float x = bx + ux * (i - n) * step + px * (v + side * 0.5f * gap), z = bz + uz * (i - n) * step + pz * (v + side * 0.5f * gap);
                return house < 0 || (Open(house, x, z) && SlopeAt(x, z) <= RowSteep);
            }
            float Level(int i, float v) => GroundAt(detail, cm, bx + ux * (i - n) * step + px * v, bz + uz * (i - n) * step + pz * v);
            void Add(int i, float v, int j, float q)
            {
                lanes.Add(bx + ux * (i - n) * step + px * v); lanes.Add(bz + uz * (i - n) * step + pz * v);
                lanes.Add(bx + ux * (j - n) * step + px * q); lanes.Add(bz + uz * (j - n) * step + pz * q);
            }
            float Follow(int i, float v, float level, float lo, float hi)
            {
                float best = float.MaxValue, at = Math.Max(lo, Math.Min(hi, v));
                for (int c = -RowLeans; c <= RowLeans; c++)
                {
                    float q = Math.Max(lo, Math.Min(hi, v + c * RowLean * step / RowLeans)), cost = Math.Abs(Level(i, q) - level) + RowBendM * Math.Abs(c) / RowLeans;
                    if (cost < best) { best = cost; at = q; }
                }
                return at;
            }
            bool Holds(int i, float v, int j, float q) => Math.Abs(Level(i, v) - Level(j, q)) <= LaneGrade * (float)Math.Sqrt(step * step + (v - q) * (v - q));
            var main = new float[knots];
            float y0 = Level(n, 0);
            for (int dir = -1; dir <= 1; dir += 2)
                for (int i = n + dir; i >= 0 && i < knots; i += dir)
                {
                    float most = RowLean * step * (n - Math.Abs(i - n));
                    main[i] = Follow(i, main[i - dir], y0, -most, most);
                    Add(i - dir, main[i - dir], i, main[i]);
                }
            for (int i = 0; i < knots; i++)
                for (int side = -1; side <= 1; side += 2)
                    if (Math.Abs(i - n) * step > t.PlazaM && Free(i, main[i], side)) holds += step / slot;
            var edge = new[] { main, main };
            var first = new[] { 0, 0 };
            var last = new[] { knots - 1, knots - 1 };
            var linked = new[] { -1, -1 };
            for (int row = 0; row < RowMost && holds < RowSpare * want; row++)
            {
                int side = row & 1, s = -1, from = 0, to = 0;
                float sgn = side == 0 ? 1f : -1f, least = gap + rng.Range(0f, RowSpreadM) + (rng.NextFloat() < RowBackShare ? gap - t.LaneWidthM - t.SetbackM : 0f), best = 0;
                float shortA = rng.Range(RowShortest, 1f), shortB = rng.Range(RowShortest, 1f);
                uint draw = rng.NextU32();
                var under = edge[side];
                var v0 = new float[knots];
                float Wide(int i)
                {
                    float lean = 0;
                    if (i > first[side]) lean = Math.Max(lean, Math.Abs(under[i] - under[i - 1]) / step);
                    if (i < last[side]) lean = Math.Max(lean, Math.Abs(under[i + 1] - under[i]) / step);
                    return (float)Math.Sqrt(1f + lean * lean);
                }
                for (int c = 0; c < RowTries; c++)
                {
                    float apart = least + c * RowTryM;
                    var starts = new List<int>();
                    for (int i = first[side]; i <= last[side]; i++)
                    {
                        float u = (i - n) * step, v = under[i] + sgn * apart * Wide(i);
                        if (i != n && Math.Abs(i - linked[side]) >= 2 && Math.Abs(i - n) <= (n + 1) / 2 && u * u + v * v <= len * len) starts.Add(i);
                    }
                    if (starts.Count == 0) break;
                    int at = starts[(int)(draw % (uint)starts.Count)], lo = at, hi = at;
                    var tried = new float[knots];
                    tried[at] = under[at] + sgn * apart * Wide(at);
                    float level = Level(at, tried[at]), free = Free(at, tried[at], sgn) ? 1f : 0f;
                    for (int dir = -1; dir <= 1; dir += 2)
                        for (int i = at + dir; i >= first[side] && i <= last[side]; i += dir)
                        {
                            float a = under[i] + sgn * apart * Wide(i), b = a + sgn * RowSlackM;
                            float v = Follow(i, tried[i - dir], level, Math.Min(a, b), Math.Max(a, b)), u = (i - n) * step, reach = len * (dir < 0 ? shortA : shortB);
                            if (u * u + v * v > len * len || u * dir > reach || !Holds(i, v, i - dir, tried[i - dir])) break;
                            tried[i] = v;
                            if (Free(i, v, sgn)) free++;
                            if (dir < 0) lo = i; else hi = i;
                        }
                    if (free - 0.5f * c <= best) continue;
                    best = free - 0.5f * c;
                    s = at; from = lo; to = hi; v0 = tried;
                }
                if (s < 0) continue;
                Add(s, under[s], s, v0[s]);
                for (int i = s - 1; i >= from; i--) Add(i + 1, v0[i + 1], i, v0[i]);
                for (int i = s + 1; i <= to; i++) Add(i - 1, v0[i - 1], i, v0[i]);
                int far = s - from > to - s ? from : to;
                if (Math.Abs(far - s) > RowLinkApart) { int e = far + Math.Sign(s - far); if (e != n) Add(e, under[e], e, v0[e]); }
                for (int i = from; i <= to; i++) if (Free(i, v0[i], sgn)) holds += step / slot;
                edge[side] = v0; first[side] = from; last[side] = to; linked[side] = s;
            }
            return lanes.ToArray();
        }

        (float least, float most) RowRange(TownPlan plan, in ObjectInstance o)
        {
            if (!Plotted(o.Def) || !SeatPlot(o, out _, out var fit, true, plan)) return (0f, 0f);
            return (Math.Max(fit.Least, fit.Hi - PadCapM + PlotCapSlackM), Math.Min(fit.Most, fit.Lo + PadCapM - PlotCapSlackM));
        }

        public int Neighbours(TownPlan plan) => Neighbours(BuildingPlots(plan));

        static int Neighbours(FeatureEdit[] plots)
        {
            int shared = 0;
            foreach (var a in plots)
                foreach (var b in plots)
                    if ((a.Ax != b.Ax || a.Az != b.Az) && Math.Abs(a.Ay - b.Ay) < 0.005f && RectGap(a, b, 2f * PlotJoinM) <= 2f * PlotJoinM) { shared++; break; }
            return shared;
        }

        public static bool RowLink(TownPlan plan, int g)
        {
            var l = plan.Lanes;
            float dx = l[g + 2] - l[g], dz = l[g + 3] - l[g + 1];
            return Math.Abs(dx * plan.Ux + dz * plan.Uz) < 0.5f * (float)Math.Sqrt(dx * dx + dz * dz);
        }

        public float RowClimb(TownPlan plan) => Climb(plan, false);

        bool RowsHold(TownPlan plan)
        {
            float climb = RowClimb(plan);
            return climb <= RowClimbMost && (climb == 0 || climb < LinkClimb(plan));
        }

        public float LinkClimb(TownPlan plan) => Climb(plan, true);

        float Climb(TownPlan plan, bool links)
        {
            var l = plan.Lanes;
            float rows = 0, steep = 0;
            for (int g = 0; g + 3 < l.Length; g += 4)
            {
                if (RowLink(plan, g) != links) continue;
                rows += (float)Math.Sqrt((l[g + 2] - l[g]) * (l[g + 2] - l[g]) + (l[g + 3] - l[g + 1]) * (l[g + 3] - l[g + 1]));
                steep += LaneSteepM(l[g], l[g + 1], l[g + 2], l[g + 3]);
            }
            return rows > 0 ? steep / rows : 0f;
        }

        sealed class RowRun
        {
            public List<int> Pieces = new List<int>();
            public int Row, Side, Piece;
            public float At;
            public bool Open;
            public (float least, float most) Held;
        }

        static List<RowRun> RowRuns(TownPlan plan)
        {
            var runs = new List<RowRun>();
            var l = plan.Lanes;
            int row = 0;
            for (int g = 0; g + 3 < l.Length; g += 4)
            {
                float dx = l[g + 2] - l[g], dz = l[g + 3] - l[g + 1];
                if (RowLink(plan, g)) { row++; continue; }
                bool on = g > 0 && l[g - 2] == l[g] && l[g - 1] == l[g + 1] && !RowLink(plan, g - 4);
                int turn = dx * plan.Ux + dz * plan.Uz > 0 ? 1 : -1;
                if (!on)
                    for (int side = -1; side <= 1; side += 2)
                        runs.Add(new RowRun { Row = row, Side = side * turn });
                for (int k = runs.Count - 2; k < runs.Count; k++) runs[k].Pieces.Add(g);
            }
            return runs;
        }

        static float RowBack(TownDef t, float size) => 0.5f * t.LaneWidthM + t.SetbackM + 0.32f * size;

        bool RowHouse(TownPlan plan, TownDef t, RowRun run, int d, Rng rng, List<float> feet)
        {
            var l = plan.Lanes;
            float size = lib.Objects[d].Placement.SizeMaxM, width = 2f * footprint[d] * size + t.GapM, back = RowBack(t, size), clear = back - TownLaneSlack;
            while (run.Piece < run.Pieces.Count)
            {
                int g = run.Pieces[run.Piece];
                float ax = l[g], az = l[g + 1], dx = l[g + 2] - ax, dz = l[g + 3] - az, sl = (float)Math.Sqrt(dx * dx + dz * dz);
                if (run.At > sl) { run.At -= sl; run.Piece++; continue; }
                dx /= sl; dz /= sl;
                float at = run.At, fx = ax + dx * at, fz = az + dz * at, ox = -dz * run.Side, oz = dx * run.Side, rise = GroundAt(detail, cm, fx + ox * back, fz + oz * back) - GroundAt(detail, cm, fx, fz);
                float first = back + (rise > 0 ? RowStairM : 0f), shared = float.MinValue, spread = float.MinValue, join = first, alone = first;
                Facing(-ox, -oz, out float qa, out float qb);
                (float least, float most) joined = default, own = default;
                for (float m = first; m <= first + RowShiftM; m += RowShiftStepM)
                {
                    var range = RowRange(plan, new ObjectInstance { Def = d, X = fx + ox * m, Z = fz + oz * m, Size = size, Qw = qa, Qy = qb });
                    float pull = RowPullM * (m - first), both = Math.Min(range.most, run.Held.most) - Math.Max(range.least, run.Held.least) - pull;
                    if (range.most - range.least - pull > spread) { spread = range.most - range.least - pull; alone = m; own = range; }
                    if (both > shared) { shared = both; join = m; joined = range; }
                }
                bool joins = run.Open && shared > RowLevelM;
                for (int go = joins ? 0 : 1; go < 2; go++)
                {
                    float m = go == 0 ? join : alone, x = fx + ox * m, z = fz + oz * m;
                    var range = go == 0 ? joined : own;
                    if (range.most < range.least || SlopeAt(x, z) > RowSteep || plan.LaneGap(x, z, out float qx, out float qz) < clear || (qx - fx) * (qx - fx) + (qz - fz) * (qz - fz) > 0.25f || plan.GateGap(x, z) < clear || !TryMember(plan, d, x, z, size, qa, qb)) continue;
                    run.Held = go == 0 ? (Math.Max(run.Held.least, range.least), Math.Min(run.Held.most, range.most)) : range;
                    run.Open = rng.NextFloat() >= RowGapShare;
                    run.At += width + (run.Open ? rng.Range(0f, RowTightM) : rng.Range(RowTightM, RowYardM));
                    feet.Add(fx); feet.Add(fz);
                    return true;
                }
                run.At += RowSeekM;
            }
            return false;
        }

        void FillRows(TownPlan plan, TownDef t, List<int> bag, Rng rng)
        {
            var runs = RowRuns(plan);
            var feet = new List<float>();
            foreach (var run in runs) run.At = run.Row == 0 ? t.PlazaM : RowLaneM;
            int rows = 0;
            foreach (var run in runs) rows = Math.Max(rows, run.Row + 1);
            for (int k = bag.Count - 1; k > 0; k--) { int j = (int)(rng.NextU32() % (uint)(k + 1)); int held = bag[k]; bag[k] = bag[j]; bag[j] = held; }
            for (int row = 0; row < rows && bag.Count > 0; row++)
            {
                var open = runs.FindAll(q => q.Row == row);
                while (open.Count > 0 && bag.Count > 0)
                {
                    for (int k = 0; k < open.Count && bag.Count > 0;)
                        if (RowHouse(plan, t, open[k], bag[bag.Count - 1], new Rng(rng.NextU64()), feet)) { bag.RemoveAt(bag.Count - 1); k++; }
                        else open.RemoveAt(k);
                }
            }
            TrimRows(plan, feet);
        }

        TownPlan Rowed(TownPlan plan, Func<int, TownPlan> lay, Func<TownPlan, bool> fits)
        {
            int Joined(TownPlan p) => p.AllPlotted ? Neighbours(p.Plots) : Neighbours(p);
            var best = plan;
            int homes = Homes(plan), shared = Math.Max(RowShares, Joined(plan));
            float metres = LaneMetres(plan), most = 0;
            for (int draw = 1; draw <= RowDraws; draw++)
            {
                var rows = lay(draw);
                if (rows == null || !fits(rows)) continue;
                int held = Homes(rows), joined = Joined(rows);
                float run = LaneMetres(rows), score = (held + joined) * (held + joined) / run;
                if (held < homes || joined < shared || held * metres < homes * run || score <= most) continue;
                best = rows; most = score;
            }
            Fallbacks.Add(Fallbacks.RowDraws, ReferenceEquals(best, plan));
            return best;
        }

        static float LaneMetres(TownPlan plan)
        {
            var l = plan.Lanes;
            float metres = 1f;
            for (int g = 0; g + 3 < l.Length; g += 4) metres += (float)Math.Sqrt((l[g + 2] - l[g]) * (l[g + 2] - l[g]) + (l[g + 3] - l[g + 1]) * (l[g + 3] - l[g + 1]));
            return metres;
        }

        int Homes(TownPlan plan)
        {
            int homes = 0;
            foreach (var m in plan.Members) if (Plotted(m.Def)) homes++;
            return homes;
        }

        static void TrimRows(TownPlan plan, List<float> feet)
        {
            var l = new List<float>(plan.Lanes);
            int main = 0;
            while (main + 3 < l.Count && !RowLink(plan, main)) main += 4;
            var ties = new List<float>();
            for (int g = l.Count - 4; g >= main; g -= 4)
            {
                if (!RowLink(plan, g)) continue;
                bool shut = false;
                for (int k = 2; k < g && !shut; k += 4) shut = l[k] == l[g + 2] && l[k + 1] == l[g + 3];
                if (!shut) continue;
                ties.AddRange(l.GetRange(g, 4));
                l.RemoveRange(g, 4);
            }
            for (int g = l.Count - 4; g >= main; g -= 4)
            {
                float ex = l[g + 2], ez = l[g + 3], dx = ex - l[g], dz = ez - l[g + 1], len = (float)Math.Sqrt(dx * dx + dz * dz), keep = 0;
                bool open = true;
                for (int k = 0; k + 1 < l.Count && open; k += 2) open = k == g + 2 || l[k] != ex || l[k + 1] != ez;
                if (!open) continue;
                for (int k = 0; k < feet.Count; k += 2)
                    if (PointSegment2(feet[k], feet[k + 1], l[g], l[g + 1], ex, ez) < 1e-4f) keep = Math.Max(keep, ((feet[k] - l[g]) * dx + (feet[k + 1] - l[g + 1]) * dz) / len);
                if (keep <= 0.01f) { l.RemoveRange(g, 4); continue; }
                keep = Math.Min(len, keep + RowEndM) / len;
                l[g + 2] = l[g] + dx * keep; l[g + 3] = l[g + 1] + dz * keep;
            }
            bool Meets(float x, float z)
            {
                for (int k = 0; k + 1 < l.Count; k += 2) if (l[k] == x && l[k + 1] == z) return true;
                return false;
            }
            for (int g = 0; g < ties.Count; g += 4)
                if (Meets(ties[g], ties[g + 1]) && Meets(ties[g + 2], ties[g + 3])) l.AddRange(ties.GetRange(g, 4));
            plan.Lanes = l.ToArray();
        }
    }
}
