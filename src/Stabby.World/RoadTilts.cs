using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public struct RoadTilt
    {
        public int Seg;
        public float X, Z, Span, Tilt, Natural, Twist, Surface, Step;
        public bool Levelled;
    }

    public struct BedEnd
    {
        public int Seg;
        public float X, Z, Step;
    }

    public struct StreetFault
    {
        public int Seg;
        public float X, Z, Step, Climb, Rise, Stepped;
        public bool Steep => Climb > ObjectField.RoadGrade + WorldChecks.StreetSlack && Rise > Walk.ObjectStep;
        public bool Climbs => Steep && Stepped < WorldChecks.StreetStepShare;
    }

    public static partial class WorldChecks
    {
        public const float TiltStepM = 2f, TiltProbeM = 7f, EndStepM = 0.25f, EndBackM = 4f, StreetStepMost = 0.35f, StreetSlack = 0.01f;
        const int SquareRays = 8;

        public static List<RoadTilt>[] RoadTilts(EditGrid grid, ObjectField field)
        {
            var segs = field.Roads();
            var found = new List<RoadTilt>[segs.Length];
            Workers.For(0, segs.Length, k => found[k] = ObjectField.Trodden(segs[k]) ? Tilts(grid, field, segs[k], k) : new List<RoadTilt>());
            return found;
        }

        static List<RoadTilt> Tilts(EditGrid grid, ObjectField field, in RoadSegment s, int k)
        {
            var list = new List<RoadTilt>();
            var ground = new DetailGround { Detail = field.GroundDetail };
            float dx = s.X1 - s.X0, dz = s.Z1 - s.Z0, len = (float)Math.Sqrt(dx * dx + dz * dz), half = s.HalfWidth;
            float At(float x, float z) => SurfaceAt(field, ground, grid.Cell(x, z), x, z);
            if (len <= 0f)
            {
                float tilt = Plane(s.X0, s.Z0, half, At, out _, out _, out float twist, out float mid), natural = Plane(s.X0, s.Z0, half, field.GroundAt, out _, out _, out _, out _);
                list.Add(new RoadTilt { Seg = k, X = s.X0, Z = s.Z0, Span = 2f * half, Tilt = tilt, Twist = twist, Natural = natural, Surface = mid, Levelled = OnRoadPad(grid, k, s.X0, s.Z0, out _) });
                return list;
            }
            int n = Math.Max(1, (int)Math.Round(len / TiltStepM));
            float ux = dx / len, uz = dz / len;
            for (int i = 0; i < n; i++)
            {
                float t = (i + 0.5f) * len / n, cx = s.X0 + ux * t, cz = s.Z0 + uz * t, lx = cx + uz * half, lz = cz - ux * half, rx = cx - uz * half, rz = cz + ux * half;
                list.Add(new RoadTilt
                {
                    Seg = k, X = cx, Z = cz, Span = len / n, Surface = At(cx, cz), Tilt = Math.Abs(At(rx, rz) - At(lx, lz)) / (2f * half),
                    Natural = Math.Abs(field.GroundAt(rx, rz) - field.GroundAt(lx, lz)) / (2f * half), Levelled = OnRoadPad(grid, k, cx, cz, out _), Step = BedStep(grid, k, cx, cz, uz * half, -ux * half),
                });
            }
            return list;
        }

        public const float StreetProbeM = 0.5f, QuayProbeM = 0.25f, QuayFacingMin = 0.9f, StreetStepShare = 0.5f;

        public static List<StreetFault> StreetFaults(EditGrid grid, ObjectField field)
        {
            var segs = field.Roads();
            var beds = Array.FindAll(grid.Edits, e => e.PadRoad && !e.Tread && e.Kind == FeatureEdit.Carve && segs[(int)e.P - 1].Kind == RoadSegment.Lane && !ObjectField.AcrossRoad(e, segs[(int)e.P - 1]));
            var worst = new StreetFault[beds.Length];
            Workers.For(0, beds.Length, i => worst[i] = StreetFaultOf(grid, segs, beds[i]));
            var found = new List<StreetFault>();
            foreach (var f in worst) if (f.Steep || f.Step > ObjectField.StepRiseMax) found.Add(f);
            return found;
        }

        static StreetFault StreetFaultOf(EditGrid grid, RoadSegment[] segs, in FeatureEdit e)
        {
            var s = segs[(int)e.P - 1];
            var worst = new StreetFault { Seg = (int)e.P - 1, X = 0.5f * (e.Ax + e.Bx), Z = 0.5f * (e.Az + e.Bz), Climb = e.PadClimb, Rise = Math.Abs(e.By - e.Ay) };
            float dx = e.Bx - e.Ax, dz = e.Bz - e.Az, len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len <= 0f) return worst;
            int along = Math.Max(1, (int)Math.Ceiling(len / StreetProbeM)), across = (int)Math.Ceiling(s.HalfWidth / StreetProbeM);
            int middle = 0, stepped = 0;
            for (int i = 0; i <= along; i++)
                for (int j = -across; j <= across; j++)
                {
                    float t = (float)i / along, off = s.HalfWidth * j / across, x = e.Ax + t * dx + off * dz / len, z = e.Az + t * dz - off * dx / len;
                    if (e.PadGap(x, z, out float own) > 0f || ObjectField.SegDist(s, x, z) > s.HalfWidth) continue;
                    var c = grid.Cell(x, z);
                    bool tread = false;
                    for (int q = 0; q < c.Count && !tread; q++)
                    {
                        var f = c.At(q);
                        tread = f.Tread && f.PadGap(x, z, out _) <= ObjectField.StepPadInM;
                    }
                    if (j == 0) middle++;
                    if (j == 0 && tread) stepped++;
                    if (tread) continue;
                    for (int q = 0; q < c.Count; q++)
                    {
                        var f = c.At(q);
                        if (!f.PadRoad || f.Tread || f.Kind != FeatureEdit.Carve || f.PadGap(x, z, out float top) > 0f || Math.Abs(top - own) <= worst.Step || ObjectField.AcrossRoad(f, segs[(int)f.P - 1])) continue;
                        (worst.X, worst.Z, worst.Step) = (x, z, Math.Abs(top - own));
                    }
                }
            worst.Stepped = (float)stepped / Math.Max(1, middle);
            return worst;
        }

        public static List<string> BankFaults(EditGrid grid, ObjectField field, TownPlan plan)
        {
            var found = new List<string>();
            var ground = new DetailGround { Detail = field.GroundDetail };
            foreach (var e in grid.Edits)
            {
                if (!e.Bank || e.Kind != FeatureEdit.Carve || !Array.Exists(plan.Plots, q => q.Bank && q.Ax == e.Ax && q.Az == e.Az)) continue;
                ObjectField.BankSide(plan, e, out float nx, out float nz);
                float dx = e.Bx - e.Ax, dz = e.Bz - e.Az, worst = 0f, wx = 0f, wz = 0f;
                int along = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(dx * dx + dz * dz)));
                for (int k = 0; k <= along; k++)
                {
                    float x = e.Ax + dx * k / along - nx * (e.W - StreetProbeM), z = e.Az + dz * k / along - nz * (e.W - StreetProbeM);
                    float gap = plan.LaneGap(x, z, out float qx, out float qz), lo = float.MaxValue, hi = float.MinValue;
                    if ((x - qx) * nx + (z - qz) * nz < QuayFacingMin * gap) continue;
                    int across = (int)Math.Ceiling((gap - 0.5f * plan.LaneWidthM + StreetProbeM) / QuayProbeM);
                    for (int j = 0; j <= across; j++)
                    {
                        float px = x + (qx - x) / gap * j * QuayProbeM, pz = z + (qz - z) / gap * j * QuayProbeM, h = ground.HeightAt(px, pz);
                        float y = Walk.Surface(ground, grid.Cell(px, pz), Features.LatticeStepM, px, pz, h + ObjectField.RoadBenchCapM, h - ObjectField.RoadBenchCapM);
                        lo = Math.Min(lo, y); hi = Math.Max(hi, y);
                    }
                    if (hi - lo > worst) (worst, wx, wz) = (hi - lo, x, z);
                }
                if (worst > ObjectField.StepRiseMin) found.Add($"water edge at {wx:F0},{wz:F0} stands a step of {worst:F2} m from its street");
            }
            return found;
        }

        public static BedEnd[] BedEnds(EditGrid grid, ObjectField field)
        {
            var beds = Array.FindAll(grid.Edits, e => e.PadRoad && !e.Tread && e.Kind == FeatureEdit.Carve);
            var ends = new BedEnd[2 * beds.Length];
            Workers.For(0, ends.Length, i => ends[i] = EndOf(grid, field, beds[i / 2], i % 2 == 0));
            return Array.FindAll(ends, e => e.Seg >= 0);
        }

        static BedEnd EndOf(EditGrid grid, ObjectField field, in FeatureEdit e, bool first)
        {
            int k = (int)e.P - 1;
            var s = field.Roads()[k];
            var worst = new BedEnd { Seg = -1 };
            float dx = first ? e.Ax - e.Bx : e.Bx - e.Ax, dz = first ? e.Az - e.Bz : e.Bz - e.Az, len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len <= 0f || ObjectField.IsSquare(s)) return worst;
            float ex = first ? e.Ax : e.Bx, ez = first ? e.Az : e.Bz, sx = s.X1 - s.X0, sz = s.Z1 - s.Z0, sl = (float)Math.Sqrt(sx * sx + sz * sz);
            dx /= len; dz /= len;
            if (ObjectField.AcrossRoad(e, s))
            {
                float sign = first ? -1f : 1f, along = ((0.5f * (e.Ax + e.Bx) - s.X0) * sx + (0.5f * (e.Az + e.Bz) - s.Z0) * sz) / sl;
                (dx, dz) = (sign * sx / sl, sign * sz / sl);
                (ex, ez) = (s.X0 + along * sx / sl + e.W * dx, s.Z0 + along * sz / sl + e.W * dz);
            }
            if (BedAt(grid, ex + WalkStride * dx, ez + WalkStride * dz, -1, false)) return worst;
            var ground = new DetailGround { Detail = field.GroundDetail };
            int n = (int)Math.Ceiling((EndBackM + e.T + WalkStride) / EndStepM), wide = (int)(WalkStride / EndStepM);
            var carried = new bool[n + 1];
            for (int q = 0; q <= n; q++)
            {
                float x = ex + (q * EndStepM - EndBackM) * dx, z = ez + (q * EndStepM - EndBackM) * dz;
                carried[q] = field.OnWalkway(x, z, s.HalfWidth) && !BedAt(grid, x, z, -1, false);
            }
            var h = new float[n + 1];
            var on = new bool[n + 1];
            for (int side = -2; side <= 2; side++)
            {
                (float x, float z) Spot(int q) => (ex + (q * EndStepM - EndBackM) * dx + 0.5f * side * s.HalfWidth * dz, ez + (q * EndStepM - EndBackM) * dz - 0.5f * side * s.HalfWidth * dx);
                float Bare(int q)
                {
                    var (x, z) = Spot(q);
                    return SurfaceAt(field, ground, new EditArray { Items = WithoutRoads(grid.Cell(x, z)) }, x, z);
                }
                for (int q = 0; q <= n; q++)
                {
                    var (x, z) = Spot(q);
                    on[q] = field.OnTread(field.Roads(), x, z) && !BedAt(grid, x, z, k, true) && !carried[q];
                    h[q] = SurfaceAt(field, ground, grid.Cell(x, z), x, z);
                }
                for (int q = wide; q <= n; q++)
                {
                    float step = Math.Abs(h[q] - h[q - wide]);
                    if (!on[q] || !on[q - wide] || worst.Seg >= 0 && step <= worst.Step) continue;
                    bool natural = false;
                    for (int w = Math.Max(wide, q - wide); w <= Math.Min(n, q + wide) && step > ObjectField.BedStepMost && !natural; w++) natural = Math.Abs(Bare(w) - Bare(w - wide)) > ObjectField.BedStepMost;
                    if (natural) continue;
                    var (x, z) = Spot(q);
                    worst = new BedEnd { Seg = k, X = x, Z = z, Step = step };
                }
            }
            return worst;
        }

        internal static float SurfaceAt<TE>(ObjectField field, DetailGround ground, TE edits, float x, float z) where TE : struct, IEditList
        {
            float raw = field.GroundAt(x, z);
            return Walk.Surface(ground, edits, Features.LatticeStepM, x, z, raw + TiltProbeM, raw - TiltProbeM);
        }

        static FeatureEdit[] WithoutRoads(EditIds cell)
        {
            var kept = new List<FeatureEdit>();
            for (int q = 0; q < cell.Count; q++) if (!cell.At(q).PadRoad && !cell.At(q).Tread) kept.Add(cell.At(q));
            return kept.ToArray();
        }

        static bool BedAt(EditGrid grid, float x, float z, int but, bool walls)
        {
            var cell = grid.Cell(x, z);
            for (int q = 0; q < cell.Count; q++)
            {
                var f = cell.At(q);
                if (f.PadRoad && !f.Tread && f.Kind == FeatureEdit.Carve && (int)f.P - 1 != but && f.PadGap(x, z, out _) <= (walls ? f.T : 0f)) return true;
            }
            return false;
        }

        static float BedStep(EditGrid grid, int k, float x, float z, float ox, float oz)
        {
            float step = 0f;
            for (int side = -2; side <= 2; side++)
            {
                float px = x + 0.5f * side * ox, pz = z + 0.5f * side * oz, low = float.MaxValue, high = float.MinValue;
                bool own = false;
                var c = grid.Cell(px, pz);
                for (int q = 0; q < c.Count; q++)
                {
                    var f = c.At(q);
                    if (!f.PadRoad || f.Tread || f.Kind != FeatureEdit.Carve || f.PadGap(px, pz, out float top) > 0f) continue;
                    own |= f.P == k + 1;
                    low = Math.Min(low, top);
                    high = Math.Max(high, top);
                }
                if (own) step = Math.Max(step, high - low);
            }
            return step;
        }

        internal static float Plane(float x, float z, float r, Func<float, float, float> at, out float gx, out float gz, out float twist, out float mid)
        {
            var h = new float[SquareRays];
            float sum = 0f;
            gx = 0f; gz = 0f;
            for (int q = 0; q < SquareRays; q++)
            {
                float ox = Structures.Cos16(2 * q), oz = Structures.Sin16(2 * q);
                h[q] = at(x + r * ox, z + r * oz);
                gx += h[q] * ox; gz += h[q] * oz; sum += h[q];
            }
            gx *= 2f / (SquareRays * r); gz *= 2f / (SquareRays * r);
            mid = sum / SquareRays;
            twist = 0f;
            for (int q = 0; q < SquareRays; q++) twist = Math.Max(twist, Math.Abs(h[q] - mid - r * (gx * Structures.Cos16(2 * q) + gz * Structures.Sin16(2 * q))) / r);
            return (float)Math.Sqrt(gx * gx + gz * gz);
        }
    }
}
