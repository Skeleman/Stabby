using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float TerraceShare = 0.4f, TerraceFrom = 0.1f, TerraceTo = 0.2f, DoorSunkM = 0.3f, TerraceBackM = 1.5f, SeatBackM = 3f * TerraceBackM;
        public const float DoorFallM = 8 * StairRiseM;
        public const float PlotYardM = 2.5f, PlotPorchM = 1.2f, PlotGrowM = 0.25f, PlotEdgeM = 1f, PlotShareM = 1.2f, PlotJoinM = 5f, PlotCapSlackM = 0.2f, PadRimStepM = 2f, PadRoundM = 0.02f, DoorSetM = 2f + PlotPorchM;

        readonly Dictionary<int, (int left, int right)> doorEnds = new Dictionary<int, (int left, int right)>();

        float TerraceSlope(int landmark)
        {
            var r = new Rng(Rng.Mix(Rng.Stream(w.Config.Seed, "town-terraces").NextU64() ^ ((ulong)(landmark + 1) * 0x9E3779B97F4A7C15UL)));
            return r.Range(0f, 1f) < TerraceShare ? r.Range(TerraceFrom, TerraceTo) : 0f;
        }

        bool Terrace(PlotHost plan, in ObjectInstance o)
        {
            float r = footprint[o.Def] * o.Size;
            if (!StandClear(plan, o)) return false;
            if (!Plotted(o.Def)) return true;
            if (SeatedLevel(o)) return true;
            if (!SeatPlot(o, out var plot, out var fit, plan: plan)) return false;
            foreach (var m in plan.Members) plot.T = Math.Min(plot.T, MemberGap(plan, plot, m));
            foreach (var e in plan.Terraces)
            {
                float gap = RectGap(plot, e, Math.Max(PadWallM, plot.T));
                if (gap < PadWallM) return false;
                plot.T = Math.Min(plot.T, gap);
            }
            if (!PlotFitsTown(plan, fit, ref plot)) return false;
            plan.Terraces.Add(plot);
            foreach (var (dx, dz) in DoorPlaces(plot, o, plan))
            {
                var front = PadSide.Of(plot, NearestSide(plot, dx, dz));
                int steps = 0;
                while (steps < DoorSteps && plot.Ay - steps * StairRiseM > GroundAt(detail, cm, dx + front.Ox * steps * StairGoingM, dz + front.Oz * steps * StairGoingM)) steps++;
                float run = 0.5f * Math.Max(DoorFlightM, (steps + 1) * StairGoingM);
                plan.Approaches.Add((dx + front.Ox * run, dz + front.Oz * run, run));
            }
            return true;
        }

        bool PlotFitsTown(PlotHost plan, in PlotFit fit, ref FeatureEdit plot)
        {
            if (plot.Ay < fit.Least || plot.Ay > fit.Most) return false;
            plot.T = Math.Min(plot.T, LaneRoom(plan, plot));
            return PlotStands(plot);
        }

        internal bool SeatedLevel(in ObjectInstance o)
        {
            SeatRange(detail, cm, SeatOf(o.Def, o.Variant), o, out float lo, out float hi);
            return hi - lo <= Structures.SeatM && SlopeAt(o.X, o.Z) <= lib.Objects[o.Def].Placement.SlopeMax;
        }

        float SlopeAt(float x, float z)
        {
            float s = SlopeStepM, dx = (GroundAt(detail, cm, x + s, z) - GroundAt(detail, cm, x - s, z)) / (2 * s), dz = (GroundAt(detail, cm, x, z + s) - GroundAt(detail, cm, x, z - s)) / (2 * s);
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        static bool OffTerraces(PlotHost plan, float x, float z, float r)
        {
            foreach (var e in plan.Terraces)
                if (e.PadGap(x, z, out _) < Math.Max(r + PadWallM, e.T)) return false;
            foreach (var (ax, az, ar) in plan.Approaches)
                if ((ax - x) * (ax - x) + (az - z) * (az - z) < (ar + r) * (ar + r)) return false;
            return true;
        }

        FeatureEdit[] padBlockers, footBlockers;

        FeatureEdit[] FootBlockers => footBlockers ??= Array.FindAll(edits, f => f.Footprinted && !f.Link);

        EditGrid footBins;

        EditGrid FootBins => footBins ??= new EditGrid(FootBlockers, worldM);

        bool FeetWithin(float x, float z, float r)
        {
            var bins = FootBins;
            foreach (int id in bins.Ids(x - r, z - r, x + r, z + r))
                if (bins.Edits[id].FootGap(x, z) < r) return true;
            return false;
        }

        bool OnFeet(float x, float z, float r)
        {
            var bins = FootBins;
            foreach (int id in bins.Ids(x - r, z - r, x + r, z + r))
                if (!bins.Edits[id].Oasis && Touches(bins.Edits[id], x, z, r)) return true;
            return false;
        }

        bool Touches(in FeatureEdit f, float x, float z, float r)
        {
            if (f.FootGap(x, z) >= r) return false;
            for (int k = 0; k <= 8; k++)
            {
                float s = k == 8 ? 0f : r / (float)Math.Sqrt(Grid.DX[k] * Grid.DX[k] + Grid.DY[k] * Grid.DY[k]);
                float px = k == 8 ? x : x + s * Grid.DX[k], pz = k == 8 ? z : z + s * Grid.DY[k], g = GroundAt(detail, cm, px, pz);
                for (float y = g; y == g || f.Kind == FeatureEdit.Add && y < f.MaxY; y += 1f)
                    if (f.Reach(px, y, pz, out _)) return true;
            }
            return false;
        }

        bool OnFoot(in FeatureEdit plot)
        {
            foreach (var f in FootBlockers)
            {
                f.FootBox(out float x0, out float z0, out float x1, out float z1);
                if (plot.MinX < x1 + FootClearM && plot.MaxX > x0 - FootClearM && plot.MinZ < z1 + FootClearM && plot.MaxZ > z0 - FootClearM) return true;
            }
            return false;
        }

        bool PlotStands(FeatureEdit plot)
        {
            if (plot.T < PadWallM) return false;
            if (OnFoot(plot)) return false;
            foreach (var (v, r) in Keeps())
                if (plot.PadGap(v.X, v.Z, out _) < plot.T + r) return false;
            int work = PadWork(plot, (x, z) => GroundAt(detail, cm, x, z));
            if (work > 0) plot.F = work | 1 << 8;
            return Features.Pad(w, detail, plot, PadCapM, padBlockers ??= Array.FindAll(edits, f => f.Shape != FeatureEdit.Spring && f.Shape != FeatureEdit.Vault), null);
        }

        static float LaneRoom(PlotHost plan, in FeatureEdit plot)
        {
            float clear = Math.Max(RoadHalfM, 0.5f * plan.LaneWidthM) + PadRoadM, room = float.MaxValue;
            foreach (var (x, z) in PadRim(plot)) room = Math.Min(room, Math.Min(plan.LaneGap(x, z, out _, out _), plan.GateGap(x, z)) - clear);
            return room;
        }

        static IEnumerable<(float x, float z)> PadRim(FeatureEdit plot)
        {
            float ex = plot.Bx - plot.Ax, ez = plot.Bz - plot.Az, len = (float)Math.Sqrt(ex * ex + ez * ez), ux = ex / len, uz = ez / len;
            float cx = 0.5f * (plot.Ax + plot.Bx), cz = 0.5f * (plot.Az + plot.Bz), half = 0.5f * len;
            for (int side = 0; side < 4; side++)
            {
                bool ends = side > 1;
                float run = ends ? plot.W : half, flip = (side & 1) == 0 ? -1f : 1f;
                int steps = Math.Max(3, (int)Math.Ceiling(2f * run / PadRimStepM));
                for (int k = 0; k <= steps; k++)
                {
                    float s = (float)k / steps * 2f - 1f, a = ends ? flip * half : s * half, b = ends ? s * plot.W : flip * plot.W;
                    yield return (cx + ux * a - uz * b, cz + uz * a + ux * b);
                }
            }
        }

        (float x, float z)[] DoorPlaces(in FeatureEdit plot, ObjectInstance o, PlotHost plan = null)
        {
            if (plan != null)
            {
                DoorEdge(plot, o, out float x, out float z);
                return new[] { (x, z) };
            }
            DoorEnds(o.Def, out int left, out int right);
            var places = new (float x, float z)[2];
            o.Variant = left;
            DoorEdge(plot, o, out places[0].x, out places[0].z);
            o.Variant = right;
            DoorEdge(plot, o, out places[1].x, out places[1].z);
            return places;
        }

        void DoorEnds(int def, out int left, out int right)
        {
            if (!doorEnds.TryGetValue(def, out var ends))
            {
                float lo = float.MaxValue, hi = float.MinValue;
                for (int v = 0; v < lib.Objects[def].Variants; v++)
                {
                    float x = WayIn(def, v).x;
                    if (x < lo) { lo = x; ends.left = v; }
                    if (x > hi) { hi = x; ends.right = v; }
                }
                doorEnds[def] = ends;
            }
            left = ends.left;
            right = ends.right;
        }

        int WayInPart(int def) => Math.Max(0, lib.Objects[def].Parts.FindIndex(p => p.Shape == ObjectPart.InnYard));

        (float x, float z) WayIn(int def, int variant)
        {
            var o = lib.Objects[def];
            int at = WayInPart(def);
            var part = o.Parts[at];
            var door = Structures.Door(part.Shape, ObjectMeshes.Key(o.Id, at, variant));
            return (part.ScaleX * door.x, part.OffsetZ + part.ScaleZ * door.z);
        }

        public void DoorSpot(in ObjectInstance o, out float x, out float z)
        {
            var door = WayIn(o.Def, o.Variant);
            Rotate(o, door.x * o.Size, 0, door.z * o.Size, out float dx, out _, out float dz);
            x = o.X + dx;
            z = o.Z + dz;
        }

        void DoorEdge(in FeatureEdit plot, in ObjectInstance o, out float x, out float z)
        {
            DoorSpot(o, out float dx, out float dz);
            PadEdge(plot, dx, dz, out x, out z);
        }

        static void PadEdge(in FeatureEdit plot, float dx, float dz, out float x, out float z)
        {
            var s = PadSide.Of(plot, NearestSide(plot, dx, dz));
            float t = (dx - s.Cx) * s.Tx + (dz - s.Cz) * s.Tz, off = s.Reach + FeatureEdit.PadSteepM + PadWallProbeM;
            x = s.X(off, t);
            z = s.Z(off, t);
        }

        void PlotRange(PlotHost plan, in FeatureEdit plot, in ObjectInstance o, out float least, out float most)
        {
            least = float.MinValue;
            most = float.MaxValue;
            foreach (var (x, z) in DoorPlaces(plot, o, plan)) DoorRange(plan, plot, o, x, z, ref least, ref most);
            if (plan != null) BackDoorRange(plan, plot, o, ref most);
        }

        void DoorRange(PlotHost plan, in FeatureEdit plot, in ObjectInstance o, float x, float z, ref float least, ref float most)
        {
            float g = GroundAt(detail, cm, x, z), top = g;
            least = Math.Max(least, g - DoorSunkM);
            if (plan != null)
            {
                float room = Math.Min(plan.LaneGap(x, z, out _, out _), plan.GateGap(x, z)) - Math.Max(RoadHalfM, 0.5f * plan.LaneWidthM);
                room = Math.Min(room - FeatureEdit.PadSteepM - StairGoingM, ApproachRoom(plan, plot, o, x, z));
                var s = PadSide.Of(plot, NearestSide(plot, x, z));
                for (int i = 1; i < DoorSteps && i * StairGoingM <= room; i++)
                    top = Math.Max(top, GroundAt(detail, cm, x + s.Ox * i * StairGoingM, z + s.Oz * i * StairGoingM) + i * StairRiseM);
            }
            most = Math.Min(most, Math.Min(top, g + DoorFallM));
        }

        float ApproachRoom(PlotHost plan, in FeatureEdit plot, in ObjectInstance o, float x, float z)
        {
            var s = PadSide.Of(plot, NearestSide(plot, x, z));
            float room = float.MaxValue;
            foreach (var m in plan.Members)
            {
                float dx = m.X - x, dz = m.Z - z, off = dx * s.Ox + dz * s.Oz, r = footprint[m.Def] * m.Size, side = Math.Max(0f, Math.Abs(dx * s.Tx + dz * s.Tz) - 0.5f * DoorFlightM);
                if (off <= 0f || side >= r || (m.X == o.X && m.Z == o.Z)) continue;
                room = Math.Min(room, off - (float)Math.Sqrt(r * r - side * side) - StairGoingM);
            }
            return room;
        }

        struct PlotFit
        {
            public float Lo, Hi, Least, Most;
        }

        struct PlotSeat
        {
            public int Front, Group;
            public FeatureEdit Plot, Sited;
            public float Least, Most;
            public bool Seated, Grown, Terraced, Alone;
        }

        FeatureEdit[] BuildingPlots(PlotHost plan)
        {
            var held = new PlotSeat[plan.Members.Count];
            for (int i = 0; i < held.Length; i++)
            {
                held[i].Group = i;
                var o = plan.Members[i];
                if (!Plotted(o.Def) || !SeatPlot(o, out var plot, out var fit, plan: plan)) continue;
                RealDoorRange(plan, plot, o, out float least, out float most);
                Rotate(o, 0, 0, 1, out float fx, out _, out float fz);
                var s = PadSide.Of(plot, 0);
                int sited = plan.Terraces.FindIndex(e => e.PadGap(o.X, o.Z, out _) <= 0f);
                least = Math.Max(least, fit.Hi - PadCapM + PlotCapSlackM);
                most = Math.Min(most, fit.Lo + PadCapM - PlotCapSlackM);
                held[i] = new PlotSeat
                {
                    Seated = true, Front = s.Ox * fx + s.Oz * fz > 0f ? 0 : 1, Group = i, Plot = plot, Sited = sited < 0 ? plot : plan.Terraces[sited], Grown = fit.Hi - fit.Lo > EdgeRule.WorkM, Terraced = sited >= 0,
                    Least = least, Most = most,
                };
            }
            ShareLevels(held);
            var level = (PlotSeat[])held.Clone();
            var plots = new List<FeatureEdit>();
            for (bool settled = false; !settled;)
            {
                settled = true;
                plots.Clear();
                Array.Copy(level, held, held.Length);
                for (int i = 0; i < held.Length; i++)
                    if (held[i].Grown) GrowPlot(plan, held, i);
                for (int i = 0; i < held.Length; i++)
                    if (held[i].Grown) CloseSeams(plan, held, i);
                for (int i = 0; i < held.Length; i++)
                {
                    if (!held[i].Seated) continue;
                    var plot = held[i].Plot;
                    FitEdge(plan, held, i, ref plot);
                    if (level[i].Alone ? level[i].Terraced && plot.T >= PadWallM : plot.Ay >= held[i].Least && plot.Ay <= held[i].Most && PlotStands(plot) && DoorsReach(plan, plot, plan.Members[i])) plots.Add(MeetLane(plan, plot, plan.Members[i]));
                    else if (!level[i].Alone)
                    {
                        level[i].Plot = level[i].Sited;
                        level[i].Group = -1 - i;
                        level[i].Grown = false;
                        level[i].Alone = true;
                        settled = false;
                    }
                }
            }
            return plots.ToArray();
        }

        bool DoorsReach(PlotHost plan, in FeatureEdit plot, in ObjectInstance o)
        {
            RealDoorRange(plan, plot, o, out float least, out float most);
            return plot.Ay >= least && plot.Ay <= most;
        }

        void RealDoorRange(PlotHost plan, in FeatureEdit plot, in ObjectInstance o, out float least, out float most)
        {
            least = float.MinValue;
            most = float.MaxValue;
            DoorEdge(plot, o, out float x, out float z);
            DoorRange(plan, plot, o, x, z, ref least, ref most);
            BackDoorRange(plan, plot, o, ref most);
        }

        void BackDoorRange(PlotHost plan, in FeatureEdit plot, in ObjectInstance o, ref float most)
        {
            DoorSpot(o, out float fx, out float fz);
            foreach (var d in DoorYards(o.Def, o.Variant))
            {
                Rotate(o, d[0] * o.Size, 0, d[1] * o.Size, out float dx, out _, out float dz);
                if (Math.Abs(o.X + dx - fx) + Math.Abs(o.Z + dz - fz) <= DoorFlightM) continue;
                PadEdge(plot, o.X + dx, o.Z + dz, out float x, out float z);
                float least = float.MinValue, top = float.MaxValue;
                DoorRange(plan, plot, o, x, z, ref least, ref top);
                most = Math.Min(most, Math.Max(top, least + DoorSunkM + DoorDropM));
            }
        }

        bool DropUnplotted(PlotHost plan, FeatureEdit[] plots)
        {
            int had = plan.Members.Count;
            for (int i = plan.Members.Count - 1; i >= 0; i--)
            {
                var m = plan.Members[i];
                if (!Plotted(m.Def) || seats[m.Def] == null || SeatedLevel(m) || Array.Exists(plots, q => !q.Tread && q.Under(m.X, m.Z) && q.PadGap(m.X, m.Z, out _) <= 0f)) continue;
                plan.Members.RemoveAt(i);
            }
            return plan.Members.Count < had;
        }

        static void ShareLevels(PlotSeat[] held)
        {
            var pairs = new List<(float gap, int a, int b)>();
            for (int a = 0; a < held.Length; a++)
                for (int b = a + 1; b < held.Length; b++)
                {
                    if (!held[a].Seated || !held[b].Seated || !(held[a].Grown || held[b].Grown)) continue;
                    float step = Math.Abs(held[a].Plot.Ay - held[b].Plot.Ay);
                    if (step <= PlotShareM && RectGap(held[a].Plot, held[b].Plot, 2f * PlotJoinM) <= 2f * PlotJoinM) pairs.Add((step, a, b));
                }
            pairs.Sort((x, y) => x.gap != y.gap ? x.gap.CompareTo(y.gap) : x.a != y.a ? x.a.CompareTo(y.a) : x.b.CompareTo(y.b));
            foreach (var (_, a, b) in pairs)
            {
                int ga = held[a].Group, gb = held[b].Group;
                if (ga == gb) continue;
                float least = float.MinValue, most = float.MaxValue, lo = float.MaxValue, hi = float.MinValue;
                foreach (var h in held)
                {
                    if (h.Group != ga && h.Group != gb) continue;
                    least = Math.Max(least, h.Least);
                    most = Math.Min(most, h.Most);
                    lo = Math.Min(lo, h.Plot.Ay);
                    hi = Math.Max(hi, h.Plot.Ay);
                }
                if (least > most || hi - lo > PlotShareM) continue;
                float level = Math.Max(least, Math.Min(most, 0.5f * (lo + hi)));
                for (int k = 0; k < held.Length; k++)
                {
                    if (held[k].Group != ga && held[k].Group != gb) continue;
                    held[k].Group = ga;
                    held[k].Grown = true;
                    held[k].Plot.Ay = held[k].Plot.By = level;
                }
            }
        }

        void GrowPlot(PlotHost plan, PlotSeat[] held, int i)
        {
            int open = 15;
            for (float grown = PlotGrowM; grown <= PlotJoinM && open != 0; grown += PlotGrowM)
                for (int side = 0; side < 4; side++)
                {
                    if ((open & 1 << side) == 0) continue;
                    var wider = Widened(held[i].Plot, side, PlotGrowM);
                    if ((side == held[i].Front && grown > PlotPorchM) || (grown > PlotYardM && !Joins(held, i, side)) || !PlotRoom(plan, held, i, wider, side)) { open &= ~(1 << side); continue; }
                    held[i].Plot = wider;
                }
        }

        void CloseSeams(PlotHost plan, PlotSeat[] held, int i)
        {
            for (int side = 0; side < 4; side++)
            {
                float by = 0f;
                var s = PadSide.Of(held[i].Plot, side);
                for (int q = 0; q < held.Length; q++)
                {
                    if (q == i || held[q].Group != held[i].Group && !Seamed(held[i], held[q]) || !Facing(s, held[i].Plot, held[q].Plot)) continue;
                    int n = Math.Max(1, (int)Math.Ceiling((s.Hi - s.Lo) / EdgeStepM));
                    for (int k = 0; k <= n; k++)
                    {
                        float t = s.Lo + (s.Hi - s.Lo) * k / n, gap = held[q].Plot.PadGap(s.X(s.Reach, t), s.Z(s.Reach, t), out _);
                        if (gap <= 2f * FeatureEdit.PadSteepM) by = Math.Max(by, gap);
                    }
                }
                if (by <= 0f) continue;
                var wider = Widened(held[i].Plot, side, by + PadRoundM);
                FitEdge(plan, held, i, ref wider);
                if (LaneRoom(plan, wider) >= PadWallM && DoorsReach(plan, wider, plan.Members[i]) && PlotStands(wider)) held[i].Plot = Widened(held[i].Plot, side, by + PadRoundM);
            }
        }

        FeatureEdit MeetLane(PlotHost plan, FeatureEdit plot, in ObjectInstance o)
        {
            float clear = Math.Max(RoadHalfM, 0.5f * plan.LaneWidthM) + PadRoadM;
            for (int side = 0; side < 4; side++)
            {
                float by = 0f;
                var s = PadSide.Of(plot, side);
                int n = Math.Max(1, (int)Math.Ceiling((s.Hi - s.Lo) / EdgeStepM));
                for (int k = 0; k <= n; k++)
                {
                    float t = s.Lo + (s.Hi - s.Lo) * k / n, x = s.X(s.Reach, t), z = s.Z(s.Reach, t), gap = plan.LaneGap(x, z, out float qx, out float qz) - clear;
                    if (gap <= by || gap > 2f * FeatureEdit.PadSteepM || (qx - x) * s.Ox + (qz - z) * s.Oz <= Math.Abs((qx - x) * s.Tx + (qz - z) * s.Tz)) continue;
                    if (Math.Abs(GroundAt(detail, cm, qx, qz) - plot.Ay) <= PlotShareM) by = gap;
                }
                if (by <= 0f) continue;
                var wider = Widened(plot, side, by);
                if (DoorsReach(plan, wider, o) && PlotStands(wider)) plot = wider;
            }
            return plot;
        }

        static bool Seamed(in PlotSeat a, in PlotSeat b) => a.Grown && b.Grown && Math.Abs(a.Plot.Ay - b.Plot.Ay) <= EdgeRule.TinyM && RectGap(a.Plot, b.Plot, 1f) <= 2f * FeatureEdit.PadSteepM;

        static bool Joins(PlotSeat[] held, int i, int side)
        {
            var s = PadSide.Of(held[i].Plot, side);
            for (int q = 0; q < held.Length; q++)
                if (q != i && held[q].Group == held[i].Group && Facing(s, held[i].Plot, held[q].Plot) && RectGap(held[i].Plot, held[q].Plot, 0f) > 0f) return true;
            return false;
        }

        public static FeatureEdit Widened(FeatureEdit plot, int side, float by)
        {
            var s = PadSide.Of(plot, side);
            float mx = 0.5f * by * s.Ox, mz = 0.5f * by * s.Oz;
            if (side < 2)
            {
                plot.W += 0.5f * by;
                plot.Ax += mx; plot.Bx += mx;
                plot.Az += mz; plot.Bz += mz;
            }
            else if (side == 2) { plot.Ax += 2f * mx; plot.Az += 2f * mz; }
            else { plot.Bx += 2f * mx; plot.Bz += 2f * mz; }
            return plot;
        }

        bool PlotRoom(PlotHost plan, PlotSeat[] held, int i, in FeatureEdit plot, int side)
        {
            var s = PadSide.Of(plot, side);
            for (int k = 0; k <= 4; k++)
            {
                float t = s.Lo + (s.Hi - s.Lo) * 0.25f * k, x = s.X(s.Reach + PadWallM, t), z = s.Z(s.Reach + PadWallM, t);
                if (Math.Abs(GroundAt(detail, cm, x, z) - plot.Ay) > PadCapM - PlotCapSlackM || plan.InsideGap(x, z) < PlotEdgeM) return false;
            }
            for (int k = 0; k < held.Length; k++)
            {
                if (k == i) continue;
                var m = plan.Members[k];
                if (held[k].Group != held[i].Group)
                {
                    if (MemberGap(plan, plot, m) < PlotEdgeM) return false;
                    if (held[k].Seated && RectGap(plot, held[k].Plot, 2f * PlotEdgeM) < 2f * PlotEdgeM) return false;
                }
                else if (Facing(s, plot, held[k].Plot) && RectGap(held[i].Plot, held[k].Plot, 0f) <= 0f && RectGap(plot, held[k].Plot, 0f) <= 0f) return false;
            }
            return LaneRoom(plan, plot) >= PlotEdgeM && DoorsOffLanes(plan, plot, plan.Members[i], side) && DoorsReach(plan, plot, plan.Members[i]);
        }

        static bool Facing(in PadSide s, in FeatureEdit plot, in FeatureEdit other)
        {
            float dx = 0.5f * (other.Ax + other.Bx - plot.Ax - plot.Bx), dz = 0.5f * (other.Az + other.Bz - plot.Az - plot.Bz);
            return dx * s.Ox + dz * s.Oz > Math.Abs(dx * s.Tx + dz * s.Tz);
        }

        float MemberGap(PlotHost plan, in FeatureEdit plot, in ObjectInstance m)
        {
            if (seats[m.Def] != null) return RectGap(plot, Stand(m), Math.Max(plot.T, PlotJoinM));
            if (!IsTownWall(m.Def)) return plot.PadGap(m.X, m.Z, out _) - footprint[m.Def] * m.Size;
            Rotate(m, 0.5f * Structures.WallSpan * m.Size, 0, 0, out float dx, out _, out float dz);
            float gap = float.MaxValue;
            for (int k = -2; k <= 2; k++) gap = Math.Min(gap, plot.PadGap(m.X + dx * 0.5f * k, m.Z + dz * 0.5f * k, out _));
            return gap - TownWallHalf(m.Def, m.Size);
        }

        void FitEdge(PlotHost plan, PlotSeat[] held, int i, ref FeatureEdit plot)
        {
            for (int k = 0; k < held.Length; k++)
            {
                if (held[k].Group == held[i].Group) continue;
                plot.T = Math.Min(plot.T, MemberGap(plan, plot, plan.Members[k]));
                if (held[k].Seated && !Seamed(held[i], held[k])) plot.T = Math.Min(plot.T, RectGap(plot, held[k].Plot, plot.T));
            }
        }

        static float PadReach(in FeatureEdit e) => 0.5f * (float)Math.Sqrt((e.Bx - e.Ax) * (e.Bx - e.Ax) + (e.Bz - e.Az) * (e.Bz - e.Az) + 4f * e.W * e.W) + PadRoundM;

        static float RectGap(in FeatureEdit a, in FeatureEdit b, float within)
        {
            float dx = 0.5f * (b.Ax + b.Bx - a.Ax - a.Bx), dz = 0.5f * (b.Az + b.Bz - a.Az - a.Bz), apart = (float)Math.Sqrt(dx * dx + dz * dz) - PadReach(a) - PadReach(b);
            return apart > within ? apart : RectGap(a, b);
        }

        public static float RectGap(in FeatureEdit a, in FeatureEdit b)
        {
            float gap = float.MaxValue;
            foreach (var (x, z) in PadRim(a)) gap = Math.Min(gap, b.PadGap(x, z, out _));
            foreach (var (x, z) in PadRim(b)) gap = Math.Min(gap, a.PadGap(x, z, out _));
            return gap;
        }
    }
}
