using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        const float YardStripM = 5f, YardJoinM = 3f, YardLapM = 0.3f, PathHalfM = 0.7f, BedGapM = 0.6f, BedFrontM = 0.6f, TurfHalfM = 10f, SameWay = 0.98f;
        const int BedColsMin = 2, BedCols = 3, BedRows = 2, TurfRows = 2;

        public RoadSegment[] DrawnRoads()
        {
            var roads = Roads();
            List<RoadSegment> all = null;
            for (int pass = 0; pass < 2; pass++)
                foreach (var p in TownPlans())
                {
                    if (p.Grounds == null) continue;
                    all ??= new List<RoadSegment>(roads);
                    foreach (var s in p.Grounds) if (s.Kind == RoadSegment.Turf == (pass == 1)) all.Add(s);
                }
            return all == null ? roads : all.ToArray();
        }

        void LayGrounds(TownStreetPlan p, TownPlan plan, TownPlotPlan plots, List<RoadSegment> list)
        {
            var streets = new StreetHost(p, new StreetIndex(p, plan.Lanes), lib.Towns[plan.Town]);
            var t = lib.Towns[plan.Town];
            ulong root = Rng.Mix(Rng.Stream(w.Config.Seed, "town-grounds").NextU64() ^ ((ulong)(plan.Landmark + 1) * 0x9E3779B97F4A7C15UL));
            int fence = townFence[plan.Town] >= 0 ? townFence[plan.Town] : townWall[plan.Town];
            var others = Array.FindAll(edits, e => e.Shape != FeatureEdit.Pad && e.Shape != FeatureEdit.Trail);
            var pads = new List<FeatureEdit>(plots.Pads);
            var laid = new List<FeatureEdit>(plan.Plots);
            plan.Terraces.AddRange(plan.Plots);
            foreach (var block in plots.Blocks)
            {
                var rows = new List<int>();
                for (int i = block.First; i < block.First + block.Count; i++)
                    if (plots.Plots[i].Reason != TownPlot.Water && plots.Plots[i].Reason != TownPlot.Slope) rows.Add(i);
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
                        if (yard || fence < 0 || new Rng(Rng.Mix(root ^ q.Key ^ 0x9E3779B97F4A7C15UL)).NextFloat() >= front.Garden) continue;
                        if (FenceBed(plan, streets, q, fence, built ? into + Math.Max(q.House.BackM, q.House.StandBackM) + BedGapM : BedFrontM, others, pads)) laid.Add(pads[pads.Count - 2]);
                    }
                }
            }
            plan.Terraces.Clear();
            plan.Plots = laid.ToArray();
            TurfStrips(p, list);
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
                    if (plan.Terraces.FindIndex(e => e.T > PadWallM && RectGap(plot, e, e.T) < e.T) == plan.Terraces.Count - 1 && LevelPlot(plot, Math.Max(RoadHalfM, 0.5f * plan.LaneWidthM) + PadRoadM, TownStyle(plan), others, pads)) return true;
                    plan.Members.RemoveRange(had, plan.Members.Count - had);
                    plan.Terraces.RemoveAt(plan.Terraces.Count - 1);
                    plan.Fields.RemoveAt(plan.Fields.Count - 1);
                }
            return false;
        }

        static void TurfStrips(TownStreetPlan p, List<RoadSegment> list)
        {
            for (int row = 0; row + TurfRows <= p.Side; row += TurfRows)
            {
                float z = p.OriginZ + (row + 0.5f * TurfRows) * p.CellM;
                for (int i = 0, from = -1; i <= p.Side; i++)
                {
                    int held = 0;
                    for (int j = 0; j < TurfRows && i < p.Side; j++) if (p.Extent[(row + j) * p.Side + i]) held++;
                    if (held >= TurfRows / 2 && from < 0) from = i;
                    if (held >= TurfRows / 2 || from < 0) continue;
                    float x0 = p.OriginX + from * p.CellM, x1 = p.OriginX + i * p.CellM, inset = Math.Min(0.5f * TurfHalfM, 0.5f * (x1 - x0));
                    list.Add(new RoadSegment { X0 = x0 + inset, Z0 = z, X1 = x1 - inset, Z1 = z, HalfWidth = TurfHalfM, Kind = RoadSegment.Turf });
                    from = -1;
                }
            }
        }
    }
}
