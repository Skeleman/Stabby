using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float RowGrade = 0.08f, RowTurnCos = 0.9f, RowKnotM = 12f, RowLean = 0.7f, RowBendM = 0.08f, RowWallM = 2f, RowStairM = 1f, RowShiftM = 4f, RowShiftStepM = 0.25f, RowLevelM = 0.08f, RowPullM = 0.05f, RowSpreadM = 3f, RowSlackM = 6f, RowShortest = 0.6f, RowSpare = 1.5f, RowGapShare = 0.2f, RowEndM = 4f, RowSeekM = 1.5f, RowSteep = 0.25f, RowTryM = 3f, RowLoneShare = 0.8f, RowPairShare = 0.3f, RowClimbMost = 0.4f;
        public const int RowMost = 6, RowLeans = 12, RowLinkApart = 3, RowTries = 5;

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
                float sgn = side == 0 ? 1f : -1f, least = gap + rng.Range(0f, RowSpreadM), best = 0;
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
                    float level = Level(at, tried[at]), free = Free(at, tried[at], 1f) ? 1f : 0f;
                    for (int dir = -1; dir <= 1; dir += 2)
                        for (int i = at + dir; i >= first[side] && i <= last[side]; i += dir)
                        {
                            float a = under[i] + sgn * apart * Wide(i), b = a + sgn * RowSlackM;
                            float v = Follow(i, tried[i - dir], level, Math.Min(a, b), Math.Max(a, b)), u = (i - n) * step, reach = len * (dir < 0 ? shortA : shortB);
                            if (u * u + v * v > len * len || u * dir > reach) break;
                            tried[i] = v;
                            if (Free(i, v, 1f)) free++;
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
                for (int i = from; i <= to; i++) if (Free(i, v0[i], 1f)) holds += step / slot;
                edge[side] = v0; first[side] = from; last[side] = to; linked[side] = s;
            }
            return lanes.ToArray();
        }

        (float least, float most) RowRange(TownPlan plan, in ObjectInstance o)
        {
            if (!Plotted(o.Def) || !SeatPlot(o, out var plot, true, plan)) return (0f, 0f);
            SeatRange(detail, cm, seats[o.Def], o, out float lo, out float hi);
            PlotRange(plan, plot, o, out float least, out float most);
            return (Math.Max(least, hi - PadCapM + PlotCapSlackM), Math.Min(most, lo + PadCapM - PlotCapSlackM));
        }

        public int Neighbours(TownPlan plan)
        {
            var plots = BuildingPlots(plan);
            int shared = 0;
            foreach (var a in plots)
                foreach (var b in plots)
                    if ((a.Ax != b.Ax || a.Az != b.Az) && Math.Abs(a.Ay - b.Ay) < 0.005f && RectGap(a, b) <= 2f * PlotJoinM) { shared++; break; }
            return shared;
        }

        public static bool RowLink(TownPlan plan, int g)
        {
            var l = plan.Lanes;
            float dx = l[g + 2] - l[g], dz = l[g + 3] - l[g + 1];
            return Math.Abs(dx * plan.Ux + dz * plan.Uz) < 0.5f * (float)Math.Sqrt(dx * dx + dz * dz);
        }

        public float RowClimb(TownPlan plan)
        {
            var l = plan.Lanes;
            float rows = 0, steep = 0;
            for (int g = 0; g + 3 < l.Length; g += 4)
            {
                if (RowLink(plan, g)) continue;
                rows += (float)Math.Sqrt((l[g + 2] - l[g]) * (l[g + 2] - l[g]) + (l[g + 3] - l[g + 1]) * (l[g + 3] - l[g + 1]));
                steep += LaneSteepM(l[g], l[g + 1], l[g + 2], l[g + 3]);
            }
            return rows > 0 ? steep / rows : 0f;
        }

        List<float> RowSlots(TownPlan plan, TownDef t, int d, float step, float back, float near, Rng rng)
        {
            var found = new List<(int run, float far, float x, float z, float dx, float dz)>();
            var open = new[] { -1, -1 };
            int runs = 0;
            var l = plan.Lanes;
            float px = -plan.Uz, pz = plan.Ux, rise = GroundAt(detail, cm, plan.X + px * plan.LaneM, plan.Z + pz * plan.LaneM) - GroundAt(detail, cm, plan.X - px * plan.LaneM, plan.Z - pz * plan.LaneM);
            if (rise < 0) { px = -px; pz = -pz; }
            float gap = RowGapM(t);
            var next = new[] { 0.5f * step, 0.5f * step };
            var held = new (float least, float most)[2];
            for (int g = 0; g + 3 < l.Length; g += 4)
            {
                if (RowLink(plan, g)) continue;
                float ax = l[g], az = l[g + 1], dx = l[g + 2] - ax, dz = l[g + 3] - az, sl = (float)Math.Sqrt(dx * dx + dz * dz);
                if (sl < 1e-3f) continue;
                dx /= sl; dz /= sl;
                if (g == 0 || l[g - 2] != ax || l[g - 1] != az)
                {
                    next[0] = next[1] = 0.5f * step + (ax == plan.X && az == plan.Z ? plan.PlazaM : 0f);
                    open[0] = open[1] = -1;
                }
                for (int run = 0; run < 2; run++)
                {
                    int side = 2 * run - 1;
                    while (next[run] <= sl)
                    {
                        float at = next[run];
                        next[run] += RowSeekM;
                        float along = at + rng.Range(-t.JitterM, t.JitterM), ox = -dz * side, oz = dx * side, first = back + (ox * px + oz * pz > 0 ? RowStairM : 0f), set = first, best = float.MinValue, spread = float.MinValue, from = first;
                        Facing(-ox, -oz, out float qa, out float qb);
                        (float least, float most) fit = default, alone = default;
                        for (float m = first; m <= first + RowShiftM; m += RowShiftStepM)
                        {
                            var range = RowRange(plan, new ObjectInstance { Def = d, X = ax + dx * along + ox * m, Z = az + dz * along + oz * m, Size = lib.Objects[d].Placement.SizeMaxM, Qw = qa, Qy = qb });
                            float pull = RowPullM * Math.Abs(m - first - 0.5f * RowShiftM), shared = Math.Min(range.most, held[run].most) - Math.Max(range.least, held[run].least) - pull;
                            if (range.most - range.least - pull > spread) { spread = range.most - range.least - pull; from = m; alone = range; }
                            if (shared > best) { best = shared; set = m; fit = range; }
                        }
                        bool joins = open[run] >= 0 && best > RowLevelM;
                        if (!joins) { set = from; held[run] = alone; open[run] = -1; }
                        else held[run] = (Math.Max(held[run].least, fit.least), Math.Min(held[run].most, fit.most));
                        float x = ax + dx * along + ox * set, z = az + dz * along + oz * set;
                        bool spare = rng.Range(0f, 1f) < RowGapShare;
                        if ((x - plan.X) * (x - plan.X) + (z - plan.Z) * (z - plan.Z) < near * near || !Open(d, x, z) || SlopeAt(x, z) > RowSteep || held[run].most < held[run].least) { open[run] = -1; continue; }
                        if (ox * px + oz * pz < 0 && plan.LaneGap(ax + dx * at + ox * gap, az + dz * at + oz * gap, out _, out _) < gap - 0.1f) { open[run] = -1; continue; }
                        float far = (float)Math.Sqrt((x - plan.X) * (x - plan.X) + (z - plan.Z) * (z - plan.Z));
                        if (spare || open[run] < 0) open[run] = runs++;
                        found.Add((open[run], far, x, z, dx, dz));
                        if (spare) open[run] = -1;
                        next[run] = at + step;
                    }
                    next[run] -= sl;
                }
            }
            var size = new int[runs];
            var key = new float[runs];
            for (int k = 0; k < runs; k++) key[k] = float.MaxValue;
            foreach (var f in found) { size[f.run]++; key[f.run] = Math.Min(key[f.run], f.far); }
            for (int k = 0; k < runs; k++) key[k] += size[k] == 1 ? RowLoneShare * plan.Radius : size[k] == 2 ? RowPairShare * plan.Radius : 0f;
            var order = new int[found.Count];
            for (int k = 0; k < order.Length; k++) order[k] = k;
            Array.Sort(order, (a, b) => { int c = key[found[a].run].CompareTo(key[found[b].run]); return c != 0 ? c : found[a].run != found[b].run ? found[a].run.CompareTo(found[b].run) : a.CompareTo(b); });
            var slots = new List<float>();
            foreach (int k in order) { slots.Add(found[k].x); slots.Add(found[k].z); slots.Add(found[k].dx); slots.Add(found[k].dz); }
            return slots;
        }

        void TrimRows(TownPlan plan)
        {
            var l = new List<float>(plan.Lanes);
            int main = 0;
            while (main + 3 < l.Count && !RowLink(plan, main)) main += 4;
            var ties = new List<float>();
            for (int g = l.Count - 4; g >= main; g -= 4)
            {
                if (!RowLink(plan, g)) continue;
                bool shut = false, used = false;
                for (int k = 2; k < g && !shut; k += 4) shut = l[k] == l[g + 2] && l[k + 1] == l[g + 3];
                foreach (var m in plan.Members)
                {
                    if (!shut || used || !Plotted(m.Def)) continue;
                    plan.LaneGap(m.X, m.Z, out float qx, out float qz);
                    used = PointSegment2(qx, qz, l[g], l[g + 1], l[g + 2], l[g + 3]) < 1e-4f;
                }
                if (!shut || used) continue;
                ties.AddRange(l.GetRange(g, 4));
                l.RemoveRange(g, 4);
            }
            for (int g = l.Count - 4; g >= main; g -= 4)
            {
                float ex = l[g + 2], ez = l[g + 3], dx = ex - l[g], dz = ez - l[g + 1], len = (float)Math.Sqrt(dx * dx + dz * dz), keep = 0;
                bool open = true;
                for (int k = 0; k + 1 < l.Count && open; k += 2) open = k == g + 2 || l[k] != ex || l[k + 1] != ez;
                if (!open) continue;
                plan.Lanes = l.ToArray();
                foreach (var m in plan.Members)
                {
                    if (!Plotted(m.Def)) continue;
                    plan.LaneGap(m.X, m.Z, out float qx, out float qz);
                    if (PointSegment2(qx, qz, l[g], l[g + 1], ex, ez) < 1e-4f) keep = Math.Max(keep, ((qx - l[g]) * dx + (qz - l[g + 1]) * dz) / len);
                }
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
