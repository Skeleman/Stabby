using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float YardLeastM = 1.9f, YardMostM = 12f, YardLaneM = 7f, YardSetM = 0.4f, YardTuckM = 0.1f, YardGapM = 0.3f;
        const float YardTouchM = 0.3f, YardTurn = 0.2f, YardApartM = 1.5f, YardStepM = 0.25f, YardShowM = 0.6f, YardSlackM = 0.05f;

        int[] townYard;

        public bool IsYardWall(int def) => townYard != null && Array.IndexOf(townYard, def) >= 0;

        FeatureEdit YardBox(in ObjectInstance o)
        {
            RectUnder(o, SeatBox(SeatOf(o.Def, o.Variant)), 0f, out var box);
            return box;
        }

        static void NearestOn(in FeatureEdit box, float x, float z, out float qx, out float qz)
        {
            float ux = box.Bx - box.Ax, uz = box.Bz - box.Az, l = (float)Math.Sqrt(ux * ux + uz * uz);
            ux /= l; uz /= l;
            float a = Math.Max(0f, Math.Min(l, (x - box.Ax) * ux + (z - box.Az) * uz)), b = Math.Max(-box.W, Math.Min(box.W, (z - box.Az) * ux - (x - box.Ax) * uz));
            qx = box.Ax + ux * a - uz * b;
            qz = box.Az + uz * a + ux * b;
        }

        public bool YardBlocked(in ObjectInstance home, float ax, float az, float bx, float bz, float thick)
        {
            var box = YardBox(home);
            float dx = bx - ax, dz = bz - az, reach = PadReach(box) + thick + 2f * DoorSetM;
            if (PointSegment2(home.X, home.Z, ax, az, bx, bz) > reach * reach) return false;
            var way = WayIn(home.Def, home.Variant);
            var doors = new List<float[]>(DoorYards(home.Def, home.Variant)) { new[] { way.x, way.z, 1f } };
            var yards = new List<FeatureEdit>();
            foreach (var d in doors)
            {
                RectUnder(home, DoorYard(home, d), 0f, out var yard);
                yards.Add(yard);
            }
            int steps = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(dx * dx + dz * dz) / YardStepM));
            for (int k = 0; k <= steps; k++)
            {
                float x = ax + dx * k / steps, z = az + dz * k / steps;
                if (box.PadGap(x, z, out _) < -YardTuckM - YardSlackM) return true;
                foreach (var yard in yards) if (yard.PadGap(x, z, out _) < thick) return true;
            }
            return false;
        }

        void YardWalls(TownPlan plan)
        {
            int d = townYard[plan.Town];
            if (d < 0) return;
            var homes = plan.Members.FindAll(m => Plotted(m.Def) && seats[m.Def] != null);
            var boxes = homes.ConvertAll(m => YardBox(m));
            var closed = new List<(float ax, float az, float bx, float bz)>();
            for (int a = 0; a < homes.Count; a++)
            {
                Rotate(homes[a], 1f, 0f, 0f, out float ux, out _, out float uz);
                float cx = 0.5f * (boxes[a].Ax + boxes[a].Bx), cz = 0.5f * (boxes[a].Az + boxes[a].Bz), half = 0.5f * PadLong(boxes[a]), deep = boxes[a].W - YardSetM;
                for (int side = -1; side <= 1; side += 2)
                {
                    float ax = cx + side * half * ux - deep * uz, az = cz + side * half * uz + deep * ux;
                    if (closed.Exists(c => PointSegment2(ax, az, c.ax, c.az, c.bx, c.bz) < YardApartM * YardApartM)) continue;
                    var ways = new List<(float gap, int to, float x, float z)>();
                    for (int b = 0; b < homes.Count; b++)
                    {
                        if (b == a) continue;
                        NearestOn(boxes[b], ax, az, out float qx, out float qz);
                        float gx = qx - ax, gz = qz - az, gap = (float)Math.Sqrt(gx * gx + gz * gz);
                        if (gap < YardMostM && (gap <= YardTouchM || side * (gx * ux + gz * uz) >= YardTurn * gap)) ways.Add((gap, b, qx, qz));
                    }
                    ways.Sort();
                    foreach (var (gap, to, x, z) in ways)
                    {
                        if (gap < YardLeastM) break;
                        if (!IsRowHouse(homes[a].Def) && !IsRowHouse(homes[to].Def)) continue;
                        float mx = 0.5f * (ax + x), mz = 0.5f * (az + z), dx = YardTuckM * (x - ax) / gap, dz = YardTuckM * (z - az) / gap;
                        if (plan.LaneGap(mx, mz, out _, out _) > 0.5f * plan.LaneWidthM + YardLaneM) continue;
                        if (closed.Exists(c => PointSegment2(mx, mz, c.ax, c.az, c.bx, c.bz) < YardApartM * YardApartM || PointSegment2(0.5f * (c.ax + c.bx), 0.5f * (c.az + c.bz), ax, az, x, z) < YardApartM * YardApartM)) break;
                        if (!YardWall(plan, d, homes, ax - dx, az - dz, x + dx, z + dz)) continue;
                        closed.Add((ax, az, x, z));
                        break;
                    }
                }
            }
        }

        bool YardWall(TownPlan plan, int d, List<ObjectInstance> homes, float ax, float az, float bx, float bz)
        {
            var pl = lib.Objects[d].Placement;
            float dx = bx - ax, dz = bz - az, l = (float)Math.Sqrt(dx * dx + dz * dz), thick = TownWallHalf(d, pl.SizeMaxM);
            float lane = Math.Max(RoadHalfM, 0.5f * plan.LaneWidthM) + thick;
            foreach (var h in homes) if (YardBlocked(h, ax, az, bx, bz, thick)) return false;
            foreach (var m in Concat(plan.Members, plan.Works))
            {
                float r = footprint[m.Def] * m.Size + thick;
                if (!IsRingWall(m.Def) && !(Plotted(m.Def) && seats[m.Def] != null) && PointSegment2(m.X, m.Z, ax, az, bx, bz) < r * r) return false;
            }
            foreach (var (x, z, r) in plan.Approaches) if (PointSegment2(x, z, ax, az, bx, bz) < (r + thick) * (r + thick)) return false;
            foreach (var (x, z, r) in OasisKeeps()) if (PointSegment2(x, z, ax, az, bx, bz) < (r + thick) * (r + thick)) return false;
            int samples = (int)Math.Ceiling(l / YardStepM);
            for (int k = 0; k <= samples; k++)
            {
                float x = ax + dx * k / samples, z = az + dz * k / samples;
                if (plan.LaneGap(x, z, out _, out _) < lane || plan.GateGap(x, z) < lane || FeetWithin(x, z, 0.5f * plan.LaneWidthM) || InWater(x, z)) return false;
                if (plan.GateM > 0f && plan.InsideGap(x, z) < YardGapM + thick) return false;
                foreach (var q in plan.Plots) if ((q.Tilled || q.Bank || q.Footing) && q.PadGap(x, z, out _) < YardGapM + thick) return false;
            }
            Facing(-dz, dx, out float qa, out float qb);
            for (int count = Math.Max(1, (int)Math.Ceiling(l / (Structures.WallSpan * pl.SizeMaxM))); l / count >= Structures.WallSpan * pl.SizeMinM; count++)
            {
                var pieces = new List<ObjectInstance>();
                for (int k = 0; k < count; k++)
                {
                    float t = (k + 0.5f) / count;
                    var o = new ObjectInstance { Def = d, Variant = TownStyle(plan), X = ax + dx * t, Z = az + dz * t, Size = l / count / Structures.WallSpan, Qy = qb, Qw = qa };
                    if (!YardSeat(plan.Plots, ref o, beds: false)) break;
                    float level = o.Y;
                    if (!Accept(d, o.X, o.Z, o.Size, qa, qb, out var stood, town: true, banked: true)) return false;
                    stood.Variant = o.Variant;
                    stood.Y = level;
                    pieces.Add(stood);
                }
                if (pieces.Count < count) continue;
                plan.Members.AddRange(pieces);
                return true;
            }
            return false;
        }

        void YardRange(IReadOnlyList<FeatureEdit> plan, in ObjectInstance o, bool beds, out float lo, out float hi)
        {
            Rotate(o, 1f, 0f, 0f, out float ux, out _, out float uz);
            float half = 0.5f * Structures.WallSpan * o.Size, thick = TownWallHalf(o.Def, o.Size);
            var near = new List<FeatureEdit>();
            foreach (var q in plan)
            {
                float dx = 0.5f * (q.Ax + q.Bx) - o.X, dz = 0.5f * (q.Az + q.Bz) - o.Z, reach = PadReach(q) + q.T + half + thick;
                if (dx * dx + dz * dz < reach * reach) near.Add(q);
            }
            lo = float.MaxValue; hi = float.MinValue;
            int steps = (int)Math.Ceiling(2f * half / YardStepM);
            for (int k = 0; k <= steps; k++)
                for (int side = -1; side <= 1; side += 2)
                {
                    float a = half * (2f * k / steps - 1f), x = o.X + ux * a - uz * side * thick, z = o.Z + uz * a + ux * side * thick;
                    float ground = GroundAt(x, z), bed = beds ? BenchGround(x, z, ground) : ground, low = Math.Min(ground, bed), high = Math.Max(ground, bed);
                    foreach (var q in near)
                    {
                        float gap = q.PadGap(x, z, out float top);
                        if (gap > q.T) continue;
                        if (gap <= 0f && !q.Tread) { low = high = top; break; }
                        low = Math.Min(low, top);
                        high = Math.Max(high, top);
                    }
                    lo = Math.Min(lo, low);
                    hi = Math.Max(hi, high);
                }
        }

        float YardTop(in ObjectInstance o) => o.Y + Structures.RingTop * lib.Objects[o.Def].Parts[0].ScaleY * o.Size;

        bool YardSeat(IReadOnlyList<FeatureEdit> plan, ref ObjectInstance o, bool beds = true)
        {
            YardRange(plan, o, beds, out float lo, out float hi);
            o.Y = lo - lib.Objects[o.Def].Placement.Sink * o.Size;
            return YardTop(o) >= hi + YardShowM;
        }

        bool YardWallCut(ObjectInstance o) => !YardSeat(plots, ref o);

        public string YardWallFault(in ObjectInstance o)
        {
            YardRange(plots, o, true, out float lo, out float hi);
            if (o.Y > lo + YardSlackM) return $" floats above its lowest seat ({o.Y:F2} vs {lo:F2})";
            return YardTop(o) < hi + YardShowM - YardSlackM ? $" shows {YardTop(o) - hi:F2} m above its highest ground" : null;
        }
    }
}
