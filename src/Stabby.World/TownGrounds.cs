using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        const float YardStripM = 5f, YardJoinM = 3f, YardLapM = RoadSegment.GroundLapM, PathHalfM = 0.7f, BedGapM = 0.6f, SameWay = 0.98f;
        internal const float PaveProbeM = 0.5f, PaveStepM = EdgeRule.RockShowM, PaveSlackM = 0.1f;
        const int BedColsMin = 2, BedCols = 3, BedRows = 2, PaveFine = 2, PaveOut = 3;

        public RoadSegment[] DrawnRoads()
        {
            var roads = Roads();
            List<RoadSegment> all = null;
            foreach (var p in TownPlans())
            {
                if (p.Grounds == null) continue;
                all ??= new List<RoadSegment>(roads);
                all.AddRange(p.Grounds);
            }
            return all == null ? roads : all.ToArray();
        }

        public bool GroundsOffCuts(FeatureEdit[] edits)
        {
            var strips = new List<(TownPlan plan, RoadSegment strip)>();
            foreach (var p in TownPlans())
                foreach (var g in p.Grounds ?? Array.Empty<RoadSegment>()) strips.Add((p, g));
            if (strips.Count == 0) return false;
            var grid = new EditGrid(edits, worldM);
            var kept = new RoadSegment[strips.Count][];
            Workers.For(0, kept.Length, k => kept[k] = OffCuts(grid, strips[k].strip));
            if (!Array.Exists(kept, l => l != null)) return false;
            for (int a = 0, b; a < kept.Length; a = b)
            {
                var list = new List<RoadSegment>();
                for (b = a; b < kept.Length && strips[b].plan == strips[a].plan; b++)
                    if (kept[b] == null) list.Add(strips[b].strip);
                    else list.AddRange(kept[b]);
                strips[a].plan.Grounds = list.ToArray();
            }
            return true;
        }

        internal static bool OnCut(float high, float highWas, float low, float lowWas, float step, float slack = 0f) => high - low > step && highWas - high > -EdgeRule.TinyM - slack && lowWas - low > EdgeRule.TinyM - slack;

        RoadSegment[] OffCuts(EditGrid grid, in RoadSegment g)
        {
            bool yard = g.Kind == RoadSegment.Yard;
            float dx = g.X1 - g.X0, dz = g.Z1 - g.Z0, len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len <= 0f || yard && g.HalfWidth == LinkHalfM) return null;
            float ux = dx / len, uz = dz / len, half = yard ? g.HalfWidth - YardLapM : g.HalfWidth, over = yard ? half : 0f, full = len + 2f * over;
            int cols = Math.Max(1, (int)Math.Round(full)), rows = yard ? Math.Max(1, (int)Math.Round(2f * half)) : 1;
            float cu = full / cols, cv = 2f * half / rows, x0 = g.X0 - ux * over + uz * half, z0 = g.Z0 - uz * over - ux * half;
            int along = PaveFine * Math.Max(1, (int)Math.Round(cu / PaveProbeM)), across = PaveFine * Math.Max(1, (int)Math.Round(cv / PaveProbeM)), w = along * cols + 2 * PaveOut + 1, h = across * rows + 2 * PaveOut + 1;
            float su = cu / along, sv = cv / across, reach = 0.5f * (RoadSegment.GroundLapM + PaveProbeM);
            var top = new float[w * h];
            var was = new float[w * h];
            var ground = new DetailGround { Detail = detail };
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                {
                    float a = (i - PaveOut) * su, b = (j - PaveOut) * sv, x = x0 + ux * a - uz * b, z = z0 + uz * a + ux * b, y = ground.HeightAt(x, z);
                    was[j * w + i] = y;
                    top[j * w + i] = Walk.Surface(ground, grid.Cell(x, z), Features.LatticeStepM, x, z, y + PadCapM + 1f, y - PadCapM - 1f);
                }
            var free = new bool[cols * rows];
            for (int k = 0; k < free.Length; k++)
            {
                float a = (k % cols + 0.5f) * cu, b = (k / cols + 0.5f) * cv;
                free[k] = g.Distance(x0 + ux * a - uz * b, z0 + uz * a + ux * b) <= half;
            }
            bool all = true;
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                    for (int way = 0; way < 2; way++)
                    {
                        if ((way == 0 ? i : j) + PaveFine >= (way == 0 ? w : h)) continue;
                        int p = j * w + i, q = p + PaveFine * (way == 0 ? 1 : w);
                        if (top[p] < top[q]) (p, q) = (q, p);
                        if (!OnCut(top[p], was[p], top[q], was[q], PaveStepM, PaveSlackM)) continue;
                        float a = (i - PaveOut + 0.5f * PaveFine * (1 - way)) * su, b = (j - PaveOut + 0.5f * PaveFine * way) * sv;
                        for (int v = Math.Max(0, (int)Math.Floor((b - reach) / cv)); v < rows && v * cv < b + reach; v++)
                            for (int u = Math.Max(0, (int)Math.Floor((a - reach) / cu)); u < cols && u * cu < a + reach; u++) free[v * cols + u] = all = false;
                    }
            if (all) return null;
            var kept = new List<RoadSegment>();
            int least = Math.Min(2, rows);
            while (Widest(free, cols, rows, yard ? 2 : 1, least, out int c0, out int r0, out int c1, out int r1))
            {
                for (int v = r0; v < r1; v++)
                    for (int u = c0; u < c1; u++) free[v * cols + u] = false;
                float a0 = c0 * cu, a1 = c1 * cu, b0 = r0 * cv, b1 = r1 * cv;
                bool longer = a1 - a0 >= b1 - b0;
                float wide = 0.5f * (longer ? b1 - b0 : a1 - a0), end = yard ? Math.Min(wide, 0.5f * ((longer ? a1 - a0 : b1 - b0) - PaveProbeM)) : 0f, am = 0.5f * (a0 + a1), bm = 0.5f * (b0 + b1);
                if (!yard) (longer, wide) = (true, half);
                float ua = longer ? a0 + end : am, ub = longer ? a1 - end : am, va = longer ? bm : b0 + end, vb = longer ? bm : b1 - end;
                kept.Add(new RoadSegment
                {
                    X0 = x0 + ux * ua - uz * va, Z0 = z0 + uz * ua + ux * va, X1 = x0 + ux * ub - uz * vb, Z1 = z0 + uz * ub + ux * vb, HalfWidth = yard ? wide + YardLapM : half, Kind = g.Kind,
                });
            }
            return kept.ToArray();
        }

        static bool Widest(bool[] free, int cols, int rows, int across, int least, out int c0, out int r0, out int c1, out int r1)
        {
            int best = 0;
            c0 = r0 = c1 = r1 = 0;
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                    for (int v = r, wide = cols - c; v < rows && wide >= across; v++)
                    {
                        int run = 0;
                        while (run < wide && free[v * cols + c + run]) run++;
                        wide = run;
                        if (wide < across || v - r + 1 < least || wide * (v - r + 1) <= best) continue;
                        best = wide * (v - r + 1);
                        (c0, r0, c1, r1) = (c, r, c + wide, v + 1);
                    }
            return best > 0;
        }

        void LayGrounds(TownStreetPlan p, TownPlan plan, TownPlotPlan plots, List<RoadSegment> list)
        {
            var streets = new StreetHost(p, new StreetIndex(p, plan.Lanes), lib.Towns[plan.Town]);
            var t = lib.Towns[plan.Town];
            ulong root = Rng.Mix(Rng.Stream(w.Config.Seed, "town-grounds").NextU64() ^ ((ulong)(plan.Landmark + 1) * 0x9E3779B97F4A7C15UL));
            int fence = townFence[plan.Town];
            var others = NearEdits(p);
            var pads = new List<FeatureEdit>(plots.Pads);
            var laid = new List<FeatureEdit>(plan.Plots);
            plan.Terraces.AddRange(plan.Plots);
            foreach (var block in plots.Blocks)
            {
                var rows = new List<int>();
                for (int i = block.First; i < block.First + block.Count; i++)
                    if (plots.Plots[i].Reason != TownPlot.Water && plots.Plots[i].Reason != TownPlot.Slope && plots.Plots[i].Edge >= 0) rows.Add(i);
                rows.Sort((a, b) =>
                {
                    var u = plots.Plots[a];
                    var v = plots.Plots[b];
                    return u.Edge != v.Edge ? u.Edge.CompareTo(v.Edge) : u.Side != v.Side ? u.Side.CompareTo(v.Side) : u.At != v.At ? u.At.CompareTo(v.At) : a.CompareTo(b);
                });
                for (int a = 0, b; a < rows.Count; a = b)
                {
                    b = a + 1;
                    var front = p.Edges[plots.Plots[rows[a]].Edge].Class == StreetClass.Waterside && t.Waterfront != null ? t.Waterfront.Front : t.Fronts[block.Band];
                    while (b < rows.Count && OneRow(plots.Plots[rows[a]], plots.Plots[rows[b - 1]], plots.Plots[rows[b]])) b++;
                    bool yard = new Rng(Rng.Mix(root ^ plots.Plots[rows[a]].Key)).NextFloat() < front.Yard;
                    float paved = yard ? PaveRow(plots.Plots, rows, a, b, list) : 0f;
                    for (int i = a; i < b; i++)
                    {
                        var q = plots.Plots[rows[i]];
                        bool built = q.Reason == TownPlot.Built;
                        float into = built ? q.Into(q.Bx, q.Bz) : 0f, at = built ? q.Along(q.Bx, q.Bz) : 0f;
                        if (built && into > paved) list.Add(Strip(q, at, -YardLapM, at, into, PathHalfM, RoadSegment.Path));
                        if (!built || yard || fence < 0 || new Rng(Rng.Mix(root ^ q.Key ^ 0x9E3779B97F4A7C15UL)).NextFloat() >= front.Garden) continue;
                        if (FenceBed(plan, streets, q, fence, into + Math.Max(q.House.BackM, q.House.StandBackM) + BedGapM, others, pads)) laid.Add(pads[pads.Count - 2]);
                    }
                }
            }
            plan.Terraces.Clear();
            plan.Plots = laid.ToArray();
            plan.Grounds = list.ToArray();
        }

        static bool OneRow(in TownPlot first, in TownPlot a, in TownPlot b)
        {
            float dx = b.X - a.X, dz = b.Z - a.Z;
            return a.Edge == b.Edge && a.Side == b.Side && first.Ux * b.Ux + first.Uz * b.Uz > SameWay && Math.Abs(first.Into(b.X, b.Z)) < 1f && Math.Sqrt(dx * dx + dz * dz) < 0.5f * (a.Frontage + b.Frontage) + YardJoinM;
        }

        static RoadSegment Strip(in TownPlot q, float u0, float v0, float u1, float v1, float half, int kind) => new RoadSegment
        {
            X0 = q.X + q.Ux * u0 + q.Nx * v0, Z0 = q.Z + q.Uz * u0 + q.Nz * v0, X1 = q.X + q.Ux * u1 + q.Nx * v1, Z1 = q.Z + q.Uz * u1 + q.Nz * v1, HalfWidth = half, Kind = kind,
        };

        static float PaveRow(TownPlot[] plots, List<int> rows, int a, int b, List<RoadSegment> list)
        {
            var q = plots[rows[a]];
            float lo = float.MaxValue, hi = float.MinValue, deep = float.MaxValue;
            for (int i = a; i < b; i++)
            {
                var r = plots[rows[i]];
                float at = q.Along(r.X, r.Z);
                lo = Math.Min(lo, at - 0.5f * r.Frontage);
                hi = Math.Max(hi, at + 0.5f * r.Frontage);
                deep = Math.Min(deep, r.Depth);
            }
            bool along = hi - lo >= deep;
            float wide = along ? deep : hi - lo;
            int n = Math.Max(1, (int)Math.Ceiling(wide / YardStripM));
            float half = 0.5f * wide / n, end = 0.5f * half;
            for (int k = 0; k < n; k++)
            {
                float m = (2 * k + 1) * half;
                list.Add(along ? Strip(q, lo + end, m, hi - end, m, half + YardLapM, RoadSegment.Yard) : Strip(q, lo + m, end, lo + m, deep - end, half + YardLapM, RoadSegment.Yard));
            }
            return deep;
        }

        bool FenceBed(TownPlan plan, PlotHost streets, in TownPlot q, int d, float from, FeatureEdit[] others, List<FeatureEdit> pads)
        {
            float size = lib.Objects[d].Placement.SizeMinM, len = (Structures.WallSpan - Structures.WallOverlap) * size, rim = TownWallHalf(d, size) + PadApronM;
            for (int cells = BedCols * BedRows; cells >= BedColsMin; cells--)
                for (int rows = BedRows; rows > 0; rows--)
                {
                    int cols = cells / rows;
                    if (cols * rows != cells || cols < BedColsMin || cols > BedCols || cols * len + 2f * rim > q.Frontage || from + rows * len + 2f * rim > q.Depth) continue;
                    float v = from + rim + 0.5f * rows * len;
                    int had = plan.Members.Count;
                    if (!LevelField(plan, d, size, q.X + q.Nx * v, q.Z + q.Nz * v, q.Ux, q.Uz, q.Nx, q.Nz, len, cols, rows, streets)) continue;
                    var plot = plan.Terraces[plan.Terraces.Count - 1];
                    if (plan.Terraces.FindIndex(e => e.T > PadWallM && RectGap(plot, e, e.T) < e.T) == plan.Terraces.Count - 1 && LevelPlot(plot, Math.Max(RoadHalfM, 0.5f * plan.LaneWidthM) + PadRoadM, TownStyle(plan), others, pads, streets)) return true;
                    plan.Members.RemoveRange(had, plan.Members.Count - had);
                    plan.Terraces.RemoveAt(plan.Terraces.Count - 1);
                    plan.Fields.RemoveAt(plan.Fields.Count - 1);
                }
            return false;
        }
    }
}
