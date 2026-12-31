using System;
using System.Collections.Generic;
using System.Globalization;

namespace Stabby.World
{
    public static class TownStreetChecks
    {
        public const int MaxFaults = 24;
        public const float DepthSlackM = 0.5f, GradeSlack = 0.001f, LinkStepM = 0.3f;

        public static List<string> Faults(TownStreetPlan p, TerrainDetail detail)
        {
            var faults = new List<string>();
            Connected(p, faults);
            Streets(p, detail, faults);
            Depths(p, faults);
            return faults;
        }

        public static List<string> PlotFaults(TownStreetPlan p, TownPlotPlan plots, ObjectField field, int least, int most)
        {
            var faults = new List<string>();
            var index = new StreetIndex(p);
            var q = plots.Plots;
            for (int i = 0; i < q.Length; i++)
            {
                if (index.Gap(q[i].X, q[i].Z, 0.5f * plots.LaneWidthM + TownPlots.FrontGapM + TownPlots.StreetClearM, out _, out _) == float.MaxValue) Add(faults, $"plot {i} at {Text(q[i].X)}, {Text(q[i].Z)} fronts no street");
                if (q[i].Building < 0 != (q[i].Reason != TownPlot.Built)) Add(faults, $"plot {i} holds a building and a reason to be empty");
                if (q[i].Building < 0) continue;
                TownPlots.Ground(p, q[i].Bx, q[i].Bz, q[i].Br, out bool wet, out bool cliff);
                if (wet) Add(faults, $"building on plot {i} at {Text(q[i].Bx)}, {Text(q[i].Bz)} stands on water");
                if (cliff) Add(faults, $"building on plot {i} at {Text(q[i].Bx)}, {Text(q[i].Bz)} stands on a cliff");
                if (q[i].Pad < 0 ? !q[i].Level : plots.Pads[q[i].Pad].H - FeatureEdit.PadSlackM > ObjectField.PadCapM + GradeSlack) Add(faults, $"building on plot {i} at {Text(q[i].Bx)}, {Text(q[i].Bz)} has no pad levelled within {Text(ObjectField.PadCapM)} m");
                float along = q[i].Along(q[i].Bx, q[i].Bz), into = q[i].Into(q[i].Bx, q[i].Bz);
                if (Math.Abs(along) > 0.5f * q[i].Frontage || into < 0f || into > q[i].Depth) Add(faults, $"building on plot {i} has its middle outside the plot");
                for (int k = 0; k < i; k++)
                {
                    if (q[k].Building < 0) continue;
                    if (field.EavesGap(plots.Buildings[q[k].Building], plots.Buildings[q[i].Building]) < 0f && !field.Joined(plots.Buildings[q[k].Building], plots.Buildings[q[i].Building])) Add(faults, $"buildings on plots {k} and {i} overlap");
                }
            }
            for (int i = 0; i < q.Length; i++)
                for (int k = 0; k < i; k++)
                {
                    if (q[k].Edge != q[i].Edge || q[k].Side != q[i].Side) { if (TownPlots.Overlap(q[k], q[i])) Add(faults, $"plots {k} (block {q[k].Quarter}.{q[k].Block}) and {i} (block {q[i].Quarter}.{q[i].Block}) overlap at {Text(q[i].X)}, {Text(q[i].Z)}"); }
                    else if (Math.Min(q[k].At + q[k].Frontage, q[i].At + q[i].Frontage) - Math.Max(q[k].At, q[i].At) > TownPlots.OverlapSlackM) Add(faults, $"plots {k} and {i} share frontage on edge {q[i].Edge}");
                }
            int bare = 0;
            foreach (var u in q)
                if (u.Building >= 0 && Array.IndexOf(plots.Kit.Houses, u.House) >= 0 && Array.Exists(plots.Kit.Houses, h => TownPlots.Fits(plots.Kit, u, h) && TownPlots.Blanks(u.Seen, h) < TownPlots.Blanks(u.Seen, u.House))) bare++;
            if (bare > plots.Kinds) Add(faults, $"{bare} corner houses show a blank side wall where a look with windows fits, more than the {plots.Kinds} looks the town needs");
            var stood = new List<int>();
            for (int i = 0; i < q.Length; i++) if (q[i].Building >= 0) stood.Add(i);
            foreach (int i in stood)
            {
                var o = plots.Buildings[q[i].Building];
                ObjectField.Rotate(o, 0f, 0f, 1f, out float fx, out _, out float fz);
                if (fx * q[i].Nx + fz * q[i].Nz > -0.7f) Add(faults, $"building on plot {i} at {Text(q[i].Bx)}, {Text(q[i].Bz)} turns its front from the street");
                if (i + 1 < q.Length && q[i].Row > 0 && q[i + 1].Building >= 0 && q[i + 1].Row == q[i].Row && q[i + 1].Block == q[i].Block && q[i + 1].Quarter == q[i].Quarter)
                {
                    var m = plots.Buildings[q[i + 1].Building];
                    if (!field.Joined(o, m)) Add(faults, $"the row houses on plots {i} and {i + 1} at {Text(q[i].Bx)}, {Text(q[i].Bz)} share no party wall");
                    else if (Math.Abs(o.Y - m.Y) > Structures.PartyFootM) Add(faults, $"the row houses on plots {i} and {i + 1} at {Text(q[i].Bx)}, {Text(q[i].Bz)} step {Text(Math.Abs(o.Y - m.Y))} m, open under the party wall");
                }
                for (int side = -1; side <= 1 && field.IsRowHouse(o.Def); side += 2)
                    if ((Structures.RowOpenSides(o.Variant) & (side > 0 ? Structures.RowOpenEast : Structures.RowOpenWest)) == 0 && !plots.Buildings.Exists(m => field.PartyJoin(o, m, side)))
                        Add(faults, $"the row house on plot {i} at {Text(q[i].Bx)}, {Text(q[i].Bz)} shows a blind wall");
                int next = TownPlots.Beside(q, stood, i);
                if (next >= 0 && plots.Buildings[q[next].Building].Def == o.Def && plots.Buildings[q[next].Building].Variant == o.Variant) Add(faults, $"the same house stands on plots {i} and {next}, side by side");
            }
            Unbroken(p, plots, index, faults);
            int homes = stood.FindAll(i => !q[i].House.Prop).Count;
            if (homes < least || homes > most) Add(faults, $"{homes} buildings, outside {least} to {most}");
            return faults;
        }

        static void Unbroken(TownStreetPlan p, TownPlotPlan plots, StreetIndex index, List<string> faults)
        {
            const float step = TownPlots.NudgeM;
            var kit = plots.Kit;
            var q = plots.Plots;
            if (kit.Rows.Length == 0) return;
            var set = kit.Rows[0];
            foreach (var narrow in kit.Rows) if (narrow.HomeM < set.HomeM) set = narrow;
            float half = 0.5f * plots.LaneWidthM, deep = 0f;
            foreach (var row in new[] { set.West, set.East }) foreach (var h in row) deep = Math.Max(deep, kit.DepthM(h, 0f));
            foreach (var b in plots.Blocks)
                for (int i = b.First; i + 1 < b.First + b.Count; i++)
                {
                    var u = q[i];
                    var v = q[i + 1];
                    if (u.Edge != v.Edge || u.Side != v.Side || u.Front.RowLo < StreetKit.RowLeast) continue;
                    float width = StreetKit.RowLeast * set.HomeM + set.EndsM(u.Front.GapLoM) + step, free = 0f;
                    for (float at = u.At + u.Frontage; at + width <= v.At; at += step)
                        if (Takes(at, width)) free = Math.Max(free, at + width - u.At - u.Frontage);
                    if (free > 0f) Add(faults, $"a row in the centre breaks for {Text(v.At - u.At - u.Frontage)} m between plots {i} and {i + 1} at {Text(u.X)}, {Text(u.Z)}, where two more homes fit");
                    bool Takes(float at, float wide)
                    {
                        if (!TownPlots.Along(p, p.Edges[u.Edge], at, out float x0, out float z0, out _, out _) || !TownPlots.Along(p, p.Edges[u.Edge], at + wide, out float x1, out float z1, out _, out _)) return false;
                        float ux = (x1 - x0) / wide, uz = (z1 - z0) / wide, nx = -uz * u.Side, nz = ux * u.Side;
                        for (float s = 0f; s <= wide; s += step)
                        {
                            if (!TownPlots.Along(p, p.Edges[u.Edge], at + s, out float x, out float z, out _, out _) || Math.Abs((x - x0) * nx + (z - z0) * nz) > 0.5f * TownPlots.RowBendM) return false;
                            for (float t = half + TownPlots.RowBendM; t <= half + 2f * deep + TownPlots.ProbeM; t += step)
                            {
                                float px = x0 + ux * s + nx * t, pz = z0 + uz * s + nz * t;
                                int c = p.CellAt(px, pz);
                                if (c < 0 || p.Quarter[c] != u.Quarter || p.Block[c] != u.Block || index.Gap(px, pz, half + TownPlots.StreetClearM + step, out _, out _) != float.MaxValue) return false;
                                if (t > half + deep + step) continue;
                                for (int k = b.First; k < b.First + b.Count; k++)
                                {
                                    float along = Math.Abs(q[k].Along(px, pz)), into = q[k].Into(px, pz);
                                    if (along < 0.5f * q[k].Frontage && into > 0f && into < q[k].Depth) return false;
                                }
                            }
                        }
                        return true;
                    }
                }
        }

        public static List<string> WaterFaults(TownStreetPlan p, TownPlotPlan plots, TownPlan plan, ObjectField field, WorldConfig c, bool edge, bool landing)
        {
            var faults = new List<string>();
            var front = new List<int>();
            float length = 0f;
            for (int s = 0; s < p.Streets; s++)
                for (int i = p.StreetStart[s]; i + 1 < p.StreetStart[s + 1]; i++)
                {
                    if (p.SegClass[i] != StreetClass.Waterside) continue;
                    front.Add(i);
                    length += p.SegmentM(i);
                }
            if (length < TownStreets.SideCapM) Add(faults, $"the water street is {Text(length)} m long");
            for (int k = 0; k < p.Edges.Length; k++)
            {
                var e = p.Edges[k];
                int street = Array.BinarySearch(p.StreetStart, e.First);
                if (street < 0) street = ~street - 1;
                if (p.Role[street] != StreetClass.Waterside) continue;
                foreach (int node in new[] { e.A, e.B })
                {
                    if (Array.FindAll(p.Edges, o => o.A == node || o.B == node).Length > 1) continue;
                    float x = p.Nodes[2 * node], z = p.Nodes[2 * node + 1];
                    float past = float.MaxValue;
                    foreach (var q in plots.Plots) if (q.Edge == k) past = Math.Min(past, Math.Abs(q.Along(x, z)) - 0.5f * q.Frontage);
                    if (e.Class != StreetClass.Waterside || past > TownPlots.FrontHiM) Add(faults, $"the water street runs on as {e.Class} to {Text(x)}, {Text(z)}, {Text(past)} m past its last plot, {Text(e.Length)} m long");
                }
            }
            int edges = 0;
            foreach (var e in plan.Plots)
            {
                if (e.Bank) edges++;
                for (int k = 0; k < 9; k++)
                {
                    float along = 0.5f * (k % 3), across = k / 3 - 1f, dx = e.Bx - e.Ax, dz = e.Bz - e.Az, l = Math.Max(1e-3f, (float)Math.Sqrt(dx * dx + dz * dz));
                    float x = e.Ax + dx * along - dz / l * e.W * across, z = e.Az + dz * along + dx / l * e.W * across;
                    int at = p.CellAt(x, z);
                    if (at >= 0 && (p.Kind[at] == TownStreetPlan.Wet || p.Kind[at] == TownStreetPlan.River)) { Add(faults, $"{(e.Bank ? "water edge" : "pad")} at {Text(x)}, {Text(z)} lies under water"); break; }
                }
            }
            if (edge && edges == 0) Add(faults, "the water street has no built edge");
            int goods = 0;
            foreach (var m in plan.Members)
            {
                if (!plan.Inside(m.X, m.Z, 0f)) Add(faults, $"{field.Library.Objects[m.Def].Id} at {Text(m.X)}, {Text(m.Z)} stands outside the town outline");
                if (!field.IsGoods(m.Def) || plots.Buildings.Exists(o => o.X == m.X && o.Z == m.Z)) continue;
                goods++;
                if (plan.LaneGap(m.X, m.Z, out _, out _) < 0.5f * plan.LaneWidthM + field.Library.Towns[plan.Town].SetbackM) Add(faults, $"{field.Library.Objects[m.Def].Id} at {Text(m.X)}, {Text(m.Z)} stands in the water street");
                if (Array.Exists(plan.Grounds, g => g.HalfWidth == ObjectField.LinkHalfM && g.Kind == RoadSegment.Yard && g.Distance(m.X, m.Z) < g.HalfWidth)) Add(faults, $"{field.Library.Objects[m.Def].Id} at {Text(m.X)}, {Text(m.Z)} stands on the way to the quay");
                if (!Array.Exists(plan.Plots, e => e.Bank && e.PadGap(m.X, m.Z, out _) <= 0f)) Add(faults, $"{field.Library.Objects[m.Def].Id} at {Text(m.X)}, {Text(m.Z)} stands off the water edge");
                if (Array.Exists(plan.Plots, e => ObjectField.Shoves(e, m.X, m.Z))) Add(faults, $"{field.Library.Objects[m.Def].Id} at {Text(m.X)}, {Text(m.Z)} stands on a pad's batter");
            }
            if (edges > 0 && goods == 0 && field.Library.Towns[plan.Town].Waterfront.Goods.Count > 0) Add(faults, "the water edge is bare");
            foreach (var e in plan.Plots)
            {
                if (!e.Tilled) continue;
                float bx = 0.5f * (e.Ax + e.Bx), bz = 0.5f * (e.Az + e.Bz);
                if (!Array.Exists(plots.Plots, q => q.Building >= 0 && q.Into(bx, bz) >= 0f && q.Into(bx, bz) <= q.Depth && Math.Abs(q.Along(bx, bz)) <= 0.5f * q.Frontage)) Add(faults, $"the bed at {Text(bx)}, {Text(bz)} belongs to no house");
            }
            if (landing)
            {
                int quay = plan.Works.FindIndex(o => o.Def == field.TownQuay);
                bool reached = false;
                if (quay >= 0)
                    foreach (var g in plan.Grounds)
                    {
                        float dx = g.X1 - plan.Works[quay].X, dz = g.Z1 - plan.Works[quay].Z;
                        if (g.Kind != RoadSegment.Yard || dx * dx + dz * dz > (Structures.QuayLandM + DepthSlackM) * (Structures.QuayLandM + DepthSlackM) || !front.Exists(i => OffM(p, i, g.X0, g.Z0) <= DepthSlackM)) continue;
                        reached = true;
                        string stop = LinkFault(plan, field, g, plan.Works[quay].Y);
                        if (stop != null) Add(faults, stop);
                    }
                if (!reached) Add(faults, quay < 0 ? "no quay at the water street" : "the water street does not reach the quay");
            }
            var pads = field.PadEdits(Array.Empty<FeatureEdit>());
            var grid = new EditGrid(pads, c.Size * c.CellMeters);
            field.GroundsOffCuts(pads);
            foreach (var fault in WorldChecks.EdgeFaults(grid, field.Fresh(grid, Array.Empty<ObjectInstance>()))) Add(faults, fault);
            var beds = field.BenchEdits(Array.Empty<FeatureEdit>(), pads);
            if (field.BanksOnBeds()) pads = field.PadEdits(Array.Empty<FeatureEdit>());
            foreach (var fault in WorldChecks.BankFaults(new EditGrid(Features.Concat(beds, pads), c.Size * c.CellMeters), field, plan)) Add(faults, fault);
            return faults;
        }

        static string LinkFault(TownPlan plan, ObjectField field, in RoadSegment g, float deck)
        {
            float dx = g.X1 - g.X0, dz = g.Z1 - g.Z0, was = field.GroundAt(g.X0, g.Z0);
            int n = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(dx * dx + dz * dz)));
            for (int k = 0; k <= n; k++)
            {
                float x = g.X0 + dx * k / n, z = g.Z0 + dz * k / n, y = field.GroundAt(x, z);
                foreach (var e in plan.Plots)
                    if (e.PadGap(x, z, out _) < g.HalfWidth) return $"a {(e.Bank ? "water edge" : "pad")} stands on the way to the quay at {Text(x)}, {Text(z)}";
                if (Math.Abs(y - was) > ObjectField.RoadGrade) return $"the way to the quay steps {Text(y - was)} m at {Text(x)}, {Text(z)}";
                was = y;
            }
            return Math.Abs(deck - was) > LinkStepM ? $"the quay stands {Text(deck - was)} m off the end of its way" : null;
        }

        static float OffM(TownStreetPlan p, int i, float x, float z)
        {
            float ax = p.Points[2 * i], az = p.Points[2 * i + 1], dx = p.Points[2 * i + 2] - ax, dz = p.Points[2 * i + 3] - az, t = Math.Max(0f, Math.Min(1f, ((x - ax) * dx + (z - az) * dz) / Math.Max(1e-6f, dx * dx + dz * dz)));
            dx = ax + dx * t - x; dz = az + dz * t - z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        static void Add(List<string> faults, string text)
        {
            if (faults.Count < MaxFaults) faults.Add(text);
        }

        static string Text(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);

        internal static int Root(int[] up, int i)
        {
            while (up[i] != i)
            {
                up[i] = up[up[i]];
                i = up[i];
            }
            return i;
        }

        static void Connected(TownStreetPlan p, List<string> faults)
        {
            int nodes = p.Nodes.Length / 2, parts = nodes;
            if (nodes == 0)
            {
                Add(faults, "no streets");
                return;
            }
            var up = new int[nodes];
            for (int i = 0; i < nodes; i++) up[i] = i;
            foreach (var e in p.Edges)
            {
                int a = Root(up, e.A), b = Root(up, e.B);
                if (a == b) continue;
                up[a] = b;
                parts--;
            }
            if (parts > 1) Add(faults, "street graph has " + parts + " parts");
        }

        static void Streets(TownStreetPlan p, TerrainDetail detail, List<string> faults)
        {
            for (int s = 0; s < p.Streets; s++)
            {
                int a = p.StreetStart[s], b = p.StreetStart[s + 1] - 1;
                for (int i = a; i <= b; i++)
                {
                    byte kind = p.KindAt(i);
                    if (kind != TownStreetPlan.Land && kind != TownStreetPlan.Ford) Add(faults, "street " + s + " point " + (i - a) + " on ground kind " + kind);
                    if (i == b || p.SegClass[i] == StreetClass.Bridge) continue;
                    float g = TownStreets.WindowGrade(detail, p, a, b, i), cap = TownStreets.GradeCap(p.SegClass[i]);
                    if (g > cap + GradeSlack) Add(faults, "street " + s + " " + p.SegClass[i] + " grade " + Text(g) + " over " + Text(cap));
                }
            }
        }

        static void Depths(TownStreetPlan p, List<string> faults)
        {
            var index = new StreetIndex(p);
            for (int c = 0; c < p.RasterCells && faults.Count < MaxFaults; c++)
            {
                if (p.Block[c] < 0) continue;
                int q = p.Quarter[c];
                if (q < 0)
                {
                    Add(faults, "block cell " + c + " outside a quarter");
                    continue;
                }
                float cap = p.DepthCap(c) + DepthSlackM, best = index.Near(c, q, cap, 0f, null);
                if (best > cap) Add(faults, "quarter " + q + " block " + p.Block[c] + " cell " + c + " is " + Text(best) + " m from a street, cap " + Text(cap - DepthSlackM));
            }
        }
    }

    internal sealed class StreetIndex
    {
        readonly TownStreetPlan p;
        readonly float[] points;
        readonly int step;
        readonly int[] head;
        readonly List<(int seg, int next)> hung = new List<(int seg, int next)>();
        readonly short[] own;
        float longest;

        public StreetIndex(TownStreetPlan p) : this(p, p.Points, 2)
        {
            for (int s = 0; s < p.Streets; s++)
                for (int i = p.StreetStart[s]; i < p.StreetStart[s + 1] - 1; i++)
                {
                    own[i] = p.StreetQuarter[s];
                    Hang(i, 1);
                }
        }

        public StreetIndex(TownStreetPlan p, float[] lanes) : this(p, lanes, 4)
        {
            for (int i = 0; i < own.Length; i++) Hang(i, (int)Math.Ceiling(LengthM(i) / p.CellM));
        }

        StreetIndex(TownStreetPlan p, float[] points, int step)
        {
            this.p = p;
            this.points = points;
            this.step = step;
            head = new int[p.RasterCells];
            own = new short[points.Length / step];
            for (int c = 0; c < head.Length; c++) head[c] = -1;
        }

        float LengthM(int i)
        {
            float dx = points[step * i + 2] - points[step * i], dz = points[step * i + 3] - points[step * i + 1];
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        void Hang(int i, int parts)
        {
            longest = Math.Max(longest, LengthM(i) / parts);
            for (int k = 0; k < parts; k++)
            {
                float t = (k + 0.5f) / parts;
                int at = step * i, c = p.CellAt(points[at] + (points[at + 2] - points[at]) * t, points[at + 1] + (points[at + 3] - points[at + 1]) * t);
                if (c < 0) continue;
                hung.Add((i, head[c]));
                head[c] = hung.Count - 1;
            }
        }

        float Distance(int i, float x, float z) => Distance(i, x, z, out _, out _);

        float Distance(int i, float x, float z, out float qx, out float qz)
        {
            float ax = points[step * i], az = points[step * i + 1], bx = points[step * i + 2] - ax, bz = points[step * i + 3] - az, l2 = bx * bx + bz * bz;
            float at = l2 > 0f ? Math.Max(0f, Math.Min(1f, ((x - ax) * bx + (z - az) * bz) / l2)) : 0f, dx = ax + bx * at - x, dz = az + bz * at - z;
            qx = ax + bx * at; qz = az + bz * at;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        public float Gap(float x, float z, float reachM, out float qx, out float qz)
        {
            qx = x; qz = z;
            int side = p.Side, ci = (int)Math.Floor((x - p.OriginX) / p.CellM), cj = (int)Math.Floor((z - p.OriginZ) / p.CellM), reach = (int)Math.Ceiling((reachM + longest * 0.5f) / p.CellM) + 1;
            float best = float.MaxValue;
            for (int ring = 0; ring <= reach && best > (ring - 1) * p.CellM - 0.5f * longest; ring++)
                for (int j = Math.Max(0, cj - ring); j <= Math.Min(side - 1, cj + ring); j++)
                    for (int i = ci - ring; i <= ci + ring; i += Math.Abs(j - cj) == ring ? 1 : 2 * ring)
                    {
                        if (i < 0 || i >= side) continue;
                        for (int h = head[j * side + i]; h >= 0; h = hung[h].next)
                        {
                            float at = Distance(hung[h].seg, x, z, out float px, out float pz);
                            if (at > reachM || !(at < best)) continue;
                            best = at; qx = px; qz = pz;
                        }
                    }
            return best;
        }

        public float Near(int c, int q, float cap, float frontM, bool[] served)
        {
            int side = p.Side, ci = c % side, cj = c / side, nearest = -1;
            float x = p.OriginX + (ci + 0.5f) * p.CellM, z = p.OriginZ + (cj + 0.5f) * p.CellM, best = float.PositiveInfinity;
            int reach = (int)Math.Ceiling((cap + longest * 0.5f) / p.CellM) + 1;
            bool all = served != null;
            for (int j = Math.Max(0, cj - reach); j <= Math.Min(side - 1, cj + reach) && (all || best > cap); j++)
                for (int i = Math.Max(0, ci - reach); i <= Math.Min(side - 1, ci + reach) && (all || best > cap); i++)
                    for (int h = head[j * side + i]; h >= 0 && (all || best > cap); h = hung[h].next)
                    {
                        int k = hung[h].seg;
                        if (own[k] != -1 && own[k] != q) continue;
                        float at = Distance(k, x, z);
                        if (all && at <= frontM) served[k] = true;
                        if (!(at < best)) continue;
                        best = at; nearest = k;
                    }
            if (all && nearest >= 0) served[nearest] = true;
            return best;
        }
    }
}
