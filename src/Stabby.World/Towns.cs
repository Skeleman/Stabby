using System;
using System.Collections.Generic;
using System.Threading;

namespace Stabby.World
{
    public struct RoadCut
    {
        public float X, Z, Ux, Uz, T;
        public int Side;
    }

    public sealed class TownPlan : PlotHost
    {
        public const int Farm = 0, Mine = 1, Coast = 2, River = 3, Crossroads = 4, Pass = 5, Height = 6;
        public static readonly string[] Resources = { "farm", "mine", "coast", "river", "crossroads", "pass", "height" };
        public static bool Defended(int resource) => resource == Mine || resource == Pass || resource == Height;
        public int Resource;
        public float MineX, MineZ;
        public const int Ordinary = 0, Primary = 1, Capital = 2;
        public int Town, Landmark, Tier;
        public int People = -1, Rank;
        public float[] Mix = Array.Empty<float>();
        public float X, Z, Ux, Uz, Radius, WallM, GateM;
        public bool WallAsked;
        internal bool GateFeet, GateBed, WallFar;
        internal Dictionary<(float, float, float, float), bool> WallWalks;
        internal Dictionary<(float, float, float, float), byte[]> WallGrounds;
        public float[] Lanes = Array.Empty<float>(), Arrivals = Array.Empty<float>();
        public FeatureEdit[] Plots = Array.Empty<FeatureEdit>();
        public int[] MemberDistricts = Array.Empty<int>(), MemberPlots = Array.Empty<int>(), PlotDistricts = Array.Empty<int>(), PlotOrdinals = Array.Empty<int>(), QuarterRoles = Array.Empty<int>();
        public readonly List<ObjectInstance> Works = new List<ObjectInstance>();
        internal readonly List<FeatureEdit> Fields = new List<FeatureEdit>();

        public StreetClass[] LaneClass { get; set; }
        public RoadSegment[] Grounds { get; set; }

        public bool Paved(float x, float z, float r)
        {
            if (Grounds == null) return false;
            foreach (var g in Grounds)
                if (g.Distance(x, z) < g.HalfWidth + r) return true;
            return false;
        }

        public const int Rays = 16;
        public float[] Edge;
        public int Gates => Arrivals.Length / 2;
        public int RoleOf(int quarter) => quarter >= 0 && quarter < QuarterRoles.Length ? QuarterRoles[quarter] : -1;
        public int RoleAt(int member) => member < MemberDistricts.Length ? RoleOf(MemberDistricts[member]) : -1;

        public bool Settled(float x, float z, float r)
        {
            float dx = x - X, dz = z - Z, reach = WallM + r;
            return WallM > 0 && dx * dx + dz * dz < reach * reach && InsideGap(x, z) > -r;
        }

        public float WallAt(int k) => Edge == null ? WallM : Edge[k & (Rays - 1)];
        public void Ray(int k, float d, out float x, out float z)
        {
            float c = Structures.Cos16(k), s = Structures.Sin16(k);
            x = X + (Ux * c - Uz * s) * d;
            z = Z + (Uz * c + Ux * s) * d;
        }

        public override float InsideGap(float x, float z)
        {
            float dx = x - X, dz = z - Z;
            if (Edge == null) return Radius - (float)Math.Sqrt(dx * dx + dz * dz);
            float a = dx * Ux + dz * Uz, b = dx * -Uz + dz * Ux, best = float.MaxValue;
            bool inside = true;
            for (int k = 0; k < Rays; k++)
            {
                best = Math.Min(best, SideGap2(k, a, b, out bool holds, out bool within));
                if (holds) inside = within;
            }
            float gap = (float)Math.Sqrt(best);
            return inside ? gap : -gap;
        }

        float SideGap2(int k, float a, float b, out bool holds, out bool within)
        {
            float c0 = Structures.Cos16(k), s0 = Structures.Sin16(k), c1 = Structures.Cos16(k + 1), s1 = Structures.Sin16(k + 1);
            float p0a = c0 * Edge[k], p0b = s0 * Edge[k], p1a = c1 * Edge[(k + 1) & (Rays - 1)], p1b = s1 * Edge[(k + 1) & (Rays - 1)];
            float ea = p1a - p0a, eb = p1b - p0b, l2 = ea * ea + eb * eb;
            float t = l2 > 1e-9f ? Math.Max(0f, Math.Min(1f, ((a - p0a) * ea + (b - p0b) * eb) / l2)) : 0f;
            float qa = p0a + t * ea - a, qb = p0b + t * eb - b;
            holds = c0 * b - s0 * a >= 0 && c1 * b - s1 * a < 0;
            within = ea * (b - p0b) - eb * (a - p0a) >= 0;
            return qa * qa + qb * qb;
        }

        public void TakeLean(float x, float z, float r, float stepM)
        {
            if (Inside(x, z, r)) return;
            var had = Edge;
            var best = Edge = (float[])had.Clone();
            Take(x, z, r, stepM);
            float least = -1e-3f;
            for (int k = 0; k < Rays; k++) least += best[k] - had[k];
            float a = (x - X) * Ux + (z - Z) * Uz, b = (x - X) * -Uz + (z - Z) * Ux;
            for (int k = 0; k < Rays; k++)
            {
                SideGap2(k, a, b, out bool holds, out _);
                for (int c = k; holds && c <= k + 1; c++)
                {
                    int ray = c & (Rays - 1);
                    Edge = (float[])had.Clone();
                    float more = 0f;
                    while (more < least && !Inside(x, z, r)) Edge[ray] = had[ray] + (more += stepM);
                    if (more >= least) continue;
                    least = more;
                    best = Edge;
                }
            }
            Edge = best;
        }

        public void Take(float x, float z, float r, float stepM)
        {
            float dx = x - X, dz = z - Z, a = dx * Ux + dz * Uz, b = dx * -Uz + dz * Ux;
            while (!Inside(x, z, r))
            {
                uint near = 0;
                for (int k = 0; k < Rays; k++)
                {
                    if (SideGap2(k, a, b, out bool holds, out bool within) >= r * r && (!holds || within)) continue;
                    int next = (k + 1) & (Rays - 1);
                    if (Edge[k] <= Edge[next]) near |= 1u << k;
                    if (Edge[next] <= Edge[k]) near |= 1u << next;
                }
                for (int k = 0; k < Rays; k++) if ((near >> k & 1) != 0) Edge[k] += stepM;
            }
        }

        public const float DentShare = 0.1f;

        public float Straight(int k)
        {
            float best = 0f;
            for (int i = 1; i < Rays / 2; i++)
                for (int j = 1; i + j < Rays / 2; j++)
                {
                    float a = WallAt(k + Rays - i), b = WallAt(k + j), across = a * Structures.Sin16(i) + b * Structures.Sin16(j);
                    if (across > 1e-3f) best = Math.Max(best, (a * b * Structures.Sin16(i + j) - DentShare * (a * a + b * b - 2f * a * b * Structures.Cos16(i + j))) / across);
                }
            return best;
        }

        public void Bridge()
        {
            for (int k = 0, held = 0; held < Rays; k = (k + 1) & (Rays - 1), held++)
            {
                float line = Straight(k);
                if (line <= Edge[k] + WorldChecks.TownOutlineSlackM) continue;
                Edge[k] = line;
                held = -1;
            }
        }

        public bool HoldsBox(float minX, float minZ, float maxX, float maxZ)
        {
            float fx = Math.Max(minX, Math.Min(X, maxX)), fz = Math.Max(minZ, Math.Min(Z, maxZ));
            return (fx - X) * (fx - X) + (fz - Z) * (fz - Z) < Radius * Radius;
        }

        public void GateOut(int k, float d, out float x, out float z)
        {
            float dx = Arrivals[2 * k] - X, dz = Arrivals[2 * k + 1] - Z, l = (float)Math.Sqrt(dx * dx + dz * dz);
            x = l < 1e-3f ? X + Ux * d : X + dx / l * d;
            z = l < 1e-3f ? Z + Uz * d : Z + dz / l * d;
        }

        public override float GateGap(float x, float z)
        {
            float best = float.MaxValue;
            for (int k = 0; k < Gates; k++)
            {
                GateOut(k, Radius + ObjectField.GardenReachM, out float ox, out float oz);
                float ax = Arrivals[2 * k], az = Arrivals[2 * k + 1], dx = ox - ax, dz = oz - az, l2 = dx * dx + dz * dz;
                float t = l2 > 1e-9f ? Math.Max(0f, Math.Min(1f, ((x - ax) * dx + (z - az) * dz) / l2)) : 0f;
                float px = ax + t * dx - x, pz = az + t * dz - z;
                best = Math.Min(best, px * px + pz * pz);
            }
            return best == float.MaxValue ? best : (float)Math.Sqrt(best);
        }

        sealed class RunOuts
        {
            public float[] Lanes, Arrivals;
            public StreetClass[] Classes;
            public bool[] Road;
        }

        RunOuts runOuts;

        public bool GateRoad(int lane)
        {
            if (LaneClass[lane] <= StreetClass.Main) return true;
            var had = runOuts;
            if (had == null || had.Lanes != Lanes || had.Arrivals != Arrivals || had.Classes != LaneClass) runOuts = had = FindRunOuts();
            return had.Road[lane];
        }

        RunOuts FindRunOuts()
        {
            var runs = new RunOuts { Lanes = Lanes, Arrivals = Arrivals, Classes = LaneClass, Road = new bool[LaneClass.Length] };
            for (int g = 0; g < Gates; g++)
            {
                float x = Arrivals[2 * g], z = Arrivals[2 * g + 1];
                var way = new List<int>();
                for (bool main = false; !main;)
                {
                    int next = -1, ways = 0;
                    for (int k = 0; k < LaneClass.Length; k++)
                    {
                        if (way.Contains(k) || !(Lanes[4 * k] == x && Lanes[4 * k + 1] == z) && !(Lanes[4 * k + 2] == x && Lanes[4 * k + 3] == z)) continue;
                        main |= LaneClass[k] <= StreetClass.Main;
                        next = k;
                        ways++;
                    }
                    if (main) foreach (int k in way) runs.Road[k] = true;
                    if (main || ways != 1) break;
                    way.Add(next);
                    int far = Lanes[4 * next] == x && Lanes[4 * next + 1] == z ? 4 * next + 2 : 4 * next;
                    (x, z) = (Lanes[far], Lanes[far + 1]);
                }
            }
            return runs;
        }

        public float GateWay(float x, float z)
        {
            float best = GateGap(x, z);
            best = best == float.MaxValue ? best : best * best;
            for (int k = 0; k + 3 < Lanes.Length; k += 4)
                if (GateRoad(k / 4)) best = Math.Min(best, ObjectField.PointSegment2(x, z, Lanes[k], Lanes[k + 1], Lanes[k + 2], Lanes[k + 3]));
            return best == float.MaxValue ? best : (float)Math.Sqrt(best);
        }

        public List<RoadCut> WallRoads()
        {
            var cuts = new List<RoadCut>();
            for (int k = 0; k + 3 < Lanes.Length; k += 4)
                if (GateRoad(k / 4)) CutWall(cuts, Lanes[k], Lanes[k + 1], Lanes[k + 2], Lanes[k + 3]);
            for (int g = 0; g < Gates; g++)
            {
                GateOut(g, Radius + ObjectField.GardenReachM, out float ox, out float oz);
                CutWall(cuts, Arrivals[2 * g], Arrivals[2 * g + 1], ox, oz);
            }
            return cuts;
        }

        void CutWall(List<RoadCut> cuts, float x0, float z0, float x1, float z1)
        {
            float rx = x1 - x0, rz = z1 - z0, len = (float)Math.Sqrt(rx * rx + rz * rz);
            if (len < 1e-3f) return;
            rx /= len; rz /= len;
            for (int k = 0; k < Rays; k++)
            {
                Ray(k, WallAt(k), out float ax, out float az);
                Ray((k + 1) & (Rays - 1), WallAt(k + 1), out float bx, out float bz);
                float ex = bx - ax, ez = bz - az, cross = rx * ez - rz * ex, px = ax - x0, pz = az - z0;
                if (Math.Abs(cross) < 1e-4f) continue;
                float along = (px * ez - pz * ex) / cross, t = (px * rz - pz * rx) / cross;
                if (along < 0f || along > len || t < 0f || t >= 1f) continue;
                float x = x0 + rx * along, z = z0 + rz * along, sign = rx * (x - X) + rz * (z - Z) < 0f ? -1f : 1f;
                if (cuts.Exists(c => (c.X - x) * (c.X - x) + (c.Z - z) * (c.Z - z) < LaneWidthM * LaneWidthM)) continue;
                cuts.Add(new RoadCut { X = x, Z = z, Ux = sign * rx, Uz = sign * rz, Side = k, T = t });
            }
        }

        public override float LaneGap(float x, float z, out float qx, out float qz)
        {
            float best = float.MaxValue;
            qx = X; qz = Z;
            for (int k = 0; k + 3 < Lanes.Length; k += 4)
            {
                float ax = Lanes[k], az = Lanes[k + 1], dx = Lanes[k + 2] - ax, dz = Lanes[k + 3] - az, l2 = dx * dx + dz * dz;
                float t = l2 > 1e-9f ? Math.Max(0f, Math.Min(1f, ((x - ax) * dx + (z - az) * dz) / l2)) : 0f;
                float px = ax + t * dx, pz = az + t * dz, d2 = (px - x) * (px - x) + (pz - z) * (pz - z);
                if (d2 < best) { best = d2; qx = px; qz = pz; }
            }
            return best == float.MaxValue ? float.MaxValue : (float)Math.Sqrt(best);
        }

    }

    public sealed partial class ObjectField
    {
        public const int TownTries = 256, TownRing = 8, TownMinMembers = 3, TownSpots = 8, TownWallTier = 3, TownMineQ = 1;
        public const float TownLaneSlack = 0.05f, TownProminenceM = 15f, TownLandmarkStepM = 2f, TownSpaceM = 400f;
        public const float TownLampEdgeM = 0.1f, TownLampSpaceM = 4f, TownMineM = 2000f, TownFertileMin = 0.55f, TownHoldMin = 0.5f;
        public const float FootClearM = 2f, FootSampleM = 1f, WellPullM = 2f;
        public const float TownRiverM = 250f, TownCoastM = 600f, HarbourShoreM = 200f, TownFlatM = 12f, TownFlatRingM = 150f, TownHubM = 6000f;

        readonly object townLock = new object();
        TownPlan[] townPlans;
        Dictionary<int, List<ObjectInstance>> townChunks;
        Dictionary<ulong, int> anchorChunks;
        AreaStatic areaIndex;
        List<(float x, float z, float ux, float uz)> townMines;
        bool[] townMember, townGoods;
        int[] townWall, townFence;
        int[][] townSites;

        public int ChunkOf(ulong id)
        {
            if (ObjectIds.IsScatter(id)) return ObjectIds.Chunk(id);
            if (!ObjectIds.IsAnchor(id)) return -1;
            TownPlans();
            var map = anchorChunks;
            if (map == null)
            {
                map = new Dictionary<ulong, int>();
                foreach (var bin in townChunks)
                    foreach (var o in bin.Value)
                        if (ObjectIds.IsAnchor(o.Id)) map[o.Id] = bin.Key;
                foreach (var a in LoneAnchors())
                    if (ObjectIds.IsLone(a.Id)) map[a.Id] = a.Chunk;
                if (loneAnchors != null) anchorChunks = map;
            }
            return map.TryGetValue(id, out int c) ? c : -1;
        }

        public AreaStatic AreaIndex() => areaIndex ??= AreaStatic.Build(TownPlans());

        public TownPlan[] TownPlans()
        {
            if (roads == null && !drafting.Value && !Monitor.IsEntered(roadLock) && !Monitor.IsEntered(townLock)) Roads();
            return LaidTowns();
        }

        TownPlan[] LaidTowns()
        {
            var found = townPlans;
            if (found != null) return found;
            lock (townLock)
            {
                if (townPlans != null) return townPlans;
                Fallbacks.Enter("towns");
                var plans = new List<TownPlan>();
                if (lib.Towns.Count > 0)
                {
                    Fallbacks.Enter("towns/landmarks");
                    var marks = LandmarkTowns();
                    Fallbacks.Leave("towns/landmarks", marks.Count);
                    var spots = SiteTowns(marks);
                    TownWays(spots);
                    TownPlan Lay(int i, List<TownPlan> built)
                    {
                        var s = spots[i];
                        var t = lib.Towns[s.Town];
                        LayTown(s.Town, s.Landmark, TownStreets.Key(w, s.Landmark), s.X, s.Z, t.Buildings, t.Rings, ArrivalsOf(spots, i), s.Hub, built, out _, out var plan);
                        return plan;
                    }
                    for (int i = 0; i < spots.Count; i++) plans.Add(Lay(i, plans));
                    RejoinTowns(plans, Lay);
                }
                RankPeoples(plans);
                plans.Sort((a, b) => a.Landmark.CompareTo(b.Landmark));
                townChunks = BinTowns(plans);
                Fallbacks.Leave("towns", plans.Count);
                return townPlans = plans.ToArray();
            }
        }

        Dictionary<int, List<ObjectInstance>> BinTowns(IReadOnlyList<TownPlan> plans)
        {
            float span = ChunkMeters;
            var byChunk = new Dictionary<int, List<ObjectInstance>>();
            foreach (var p in plans)
                foreach (var o in Concat(p.Members, p.Works))
                {
                    int c = Math.Min(across - 1, (int)(o.Z / span)) * across + Math.Min(across - 1, (int)(o.X / span));
                    if (!byChunk.TryGetValue(c, out var bin)) byChunk[c] = bin = new List<ObjectInstance>();
                    bin.Add(o);
                }
            return byChunk;
        }

        public const float PadMinM = 0.08f, PadCapM = 1.5f, PadBatterM = 1.5f, PadApronM = 0.4f, PadWallM = 0.3f, PadRoadM = 0.3f, PadClearM = 0.2f, PadProbeM = 0.25f, LaneSillM = 0.6f;
        public const float WallRimM = 0.25f;

        public bool IsHouse(int def) => lib.Objects[def].Parts.Count > 0 && lib.Objects[def].Parts[0].Shape is ObjectPart.House or ObjectPart.RowHouse;

        public bool Plotted(int def) => lib.Objects[def].Parts.Count > 0 && lib.Objects[def].Parts[0].Shape is ObjectPart.House or ObjectPart.RowHouse or ObjectPart.TownBuilding or ObjectPart.TownLandmark or ObjectPart.Inn;

        public bool OnPad(int def) => Plotted(def) || IsGoods(def) || def == TollDef();

        bool SeatPlot(in ObjectInstance o, out FeatureEdit plot, bool always = false, PlotHost plan = null) => SeatPlot(o, out plot, out _, always, plan);

        bool SeatPlot(ObjectInstance o, out FeatureEdit plot, out PlotFit fit, bool always = false, PlotHost plan = null)
        {
            plot = default;
            fit = default;
            var seat = seats[o.Def];
            if (seat == null) return false;
            SeatRange(detail, cm, SeatOf(o.Def, o.Variant), o, out fit.Lo, out fit.Hi);
            if (!always && fit.Hi - fit.Lo <= PadMinM) return false;
            if (!RectUnder(o, StandBox(o.Def, o.Variant, o.Size), PadApronM, out plot)) return false;
            PlotRange(plan, plot, o, out fit.Least, out fit.Most);
            plot.Ay = plot.By = Math.Max(fit.Hi - PadCapM, Math.Min(fit.Lo + PadCapM, Math.Max(fit.Least, Math.Min(fit.Most, LaneLevel(plan, plot, o, 0.5f * (fit.Lo + fit.Hi))))));
            return true;
        }

        float LaneLevel(PlotHost plan, in FeatureEdit plot, in ObjectInstance o, float level)
        {
            if (plan == null) return level;
            DoorEdge(plot, o, out float x, out float z);
            if (plan.LaneGap(x, z, out float lx, out float lz) > 0.5f * plan.LaneWidthM + FeatureEdit.PadSteepM + PadWallProbeM + DoorMeetM) return level;
            float lane = GroundAt(detail, cm, lx, lz);
            return Math.Max(lane - LaneSillM, Math.Min(lane + LaneSillM, level));
        }

        static float[] SeatBox(float[] seat)
        {
            float a0 = float.MaxValue, a1 = float.MinValue, b0 = float.MaxValue, b1 = float.MinValue;
            for (int k = 0; k < seat.Length; k += 2)
            {
                a0 = Math.Min(a0, seat[k]); a1 = Math.Max(a1, seat[k]);
                b0 = Math.Min(b0, seat[k + 1]); b1 = Math.Max(b1, seat[k + 1]);
            }
            return new[] { a0, a1, b0, b1 };
        }

        static bool RectUnder(in ObjectInstance o, float[] box, float apron, out FeatureEdit plot)
        {
            plot = default;
            float a0 = box[0], a1 = box[1], b0 = box[2], b1 = box[3];
            Rotate(o, 0.5f * (a0 + a1) * o.Size, 0, 0.5f * (b0 + b1) * o.Size, out float mx, out _, out float mz);
            Rotate(o, 1, 0, 0, out float ux, out _, out float uz);
            float ul = (float)Math.Sqrt(ux * ux + uz * uz), half = 0.5f * (a1 - a0) * o.Size + apron;
            if (ul < 1e-4f) return false;
            ux /= ul; uz /= ul;
            plot = new FeatureEdit
            {
                Kind = FeatureEdit.Carve, Shape = FeatureEdit.Pad, R = 0.5f, T = PadBatterM,
                Ax = o.X + mx - ux * half, Az = o.Z + mz - uz * half, Bx = o.X + mx + ux * half, Bz = o.Z + mz + uz * half,
                W = 0.5f * (b1 - b0) * o.Size + apron,
            };
            return true;
        }

        public FeatureEdit[] PadEdits(FeatureEdit[] existing)
        {
            var pads = new List<FeatureEdit>();
            var others = Array.FindAll(existing ?? Array.Empty<FeatureEdit>(), e => e.Shape != FeatureEdit.Pad && e.Shape != FeatureEdit.Trail);
            foreach (var p in TownPlans())
                foreach (var q in p.Plots)
                    LevelPlot(q, Math.Max(RoadHalfM, 0.5f * p.LaneWidthM) + (q.Tilled && !IsField(p, q) ? GardenRoadM : PadRoadM), TownStyle(p), others, pads);
            foreach (var o in TollHouses())
                if (TollPlot(o, out var plot)) LevelPlot(plot, RoadHalfM + PadRoadM, o.Variant, others, pads);
            return pads.ToArray();
        }

        bool OnTreads(in FeatureEdit plot)
        {
            float ex = plot.Bx - plot.Ax, ez = plot.Bz - plot.Az, len = (float)Math.Sqrt(ex * ex + ez * ez), ux = ex / len, uz = ez / len;
            float cx = 0.5f * (plot.Ax + plot.Bx), cz = 0.5f * (plot.Az + plot.Bz);
            for (int j = 0; j < 25; j++)
            {
                float a = (j % 5 - 2) * 0.25f * len, b = (j / 5 - 2) * 0.5f * plot.W, x = cx + ux * a - uz * b, z = cz + uz * a + ux * b;
                if (AnyTread(x, z, 0f, false)) return true;
            }
            return false;
        }

        public bool LevelPlot(FeatureEdit plot, float clear, int style, FeatureEdit[] others, List<FeatureEdit> pads, PlotHost lanes = null)
        {
            bool bedded = plot.Bank && plot.T <= PadWallM;
            if (!bedded) foreach (var (x, z) in PadRim(plot))
            {
                float d = lanes == null ? RoadSide(x, z, out _, out _) : lanes.LaneGap(x, z, out _, out _);
                if (d != float.MaxValue) plot.T = Math.Min(plot.T, d - clear);
            }
            if (plot.T < PadWallM || OnFoot(plot)) return false;
            int work = PadWork(plot, (x, z) => GroundAt(detail, cm, x, z));
            plot.F = ((int)plot.F & (FeatureEdit.PadTilled | FeatureEdit.PadBank | FeatureEdit.PadFooting)) | (work > 0 ? work | style << 8 : 0);
            plot.D = EdgeSoil(plot);
            return Features.Pad(w, detail, plot, bedded ? RoadBenchCapM : PadCapM, others, pads);
        }

        public static int PadWork(in FeatureEdit plot, Func<float, float, float> ground, int allow = 15)
        {
            int mask = 0;
            for (int side = 0; side < 4; side++)
            {
                if ((allow & (1 << side)) == 0) continue;
                var s = PadSide.Of(plot, side);
                int n = Math.Max(1, (int)Math.Ceiling((s.Hi - s.Lo) / EdgeStepM));
                for (int k = 0; k <= n; k++)
                {
                    float t = s.Lo + (s.Hi - s.Lo) * k / n, x = s.X(s.Reach + PadProbeM, t), z = s.Z(s.Reach + PadProbeM, t), cut = ground(x, z) - s.Top(plot, x, z);
                    if (cut > EdgeRule.WorkM) mask |= 1 << side;
                    if (-cut > EdgeRule.WorkM) mask |= 16 << side;
                }
            }
            return mask;
        }

        List<LandmarkSketch> LandmarkTowns()
        {
            var list = new List<LandmarkSketch>();
            foreach (var l in Towns) if (l.Kind == "town") list.Add(l);
            return list;
        }

        public bool IsCanopy(int def) => canopy[def];

        public bool IsTownMember(int def) => townMember != null && townMember[def];

        public bool IsTownWall(int def) => townWall != null && (Array.IndexOf(townWall, def) >= 0 || Array.IndexOf(townFence, def) >= 0 || IsYardWall(def));

        public bool IsRingWall(int def) => townWall != null && Array.IndexOf(townWall, def) >= 0;

        public int Housed(TownPlan p)
        {
            int n = 0;
            foreach (var m in p.Members) if (!IsTownWall(m.Def)) n++;
            int mark = LandmarkDef(lib.Towns[p.Town]);
            foreach (var o in p.Works) if (o.Def == mark) n++;
            return n;
        }

        float WallGap(in ObjectInstance o, float x, float z)
        {
            Rotate(o, 0.5f * Structures.WallSpan * o.Size, 0, 0, out float dx, out _, out float dz);
            return (float)Math.Sqrt(PointSegment2(x, z, o.X - dx, o.Z - dz, o.X + dx, o.Z + dz)) - TownWallHalf(o.Def, o.Size);
        }

        public float TownWallHalf(int def, float size) => 0.5f * Structures.WallBase * size * lib.Objects[def].Parts[0].ScaleZ;

        void InitTowns()
        {
            townMember = new bool[lib.Objects.Count];
            townGoods = new bool[lib.Objects.Count];
            townWall = new int[lib.Towns.Count];
            townFence = new int[lib.Towns.Count];
            townGate = new int[lib.Towns.Count];
            townYard = new int[lib.Towns.Count];
            townSites = new int[lib.Towns.Count][];
            for (int ti = 0; ti < lib.Towns.Count; ti++)
            {
                var t = lib.Towns[ti];
                var sites = new List<int>();
                foreach (var s in t.Sites)
                {
                    int d = lib.Objects.FindIndex(o => o.Id == s.ObjectId);
                    if (d >= 0) { townMember[d] = true; sites.Add(d); }
                }
                townSites[ti] = sites.ToArray();
                townWall[ti] = string.IsNullOrEmpty(t.Wall) ? -1 : lib.Objects.FindIndex(o => o.Id == t.Wall);
                if (townWall[ti] >= 0) townMember[townWall[ti]] = true;
                townGate[ti] = string.IsNullOrEmpty(t.Gate) ? -1 : lib.Objects.FindIndex(o => o.Id == t.Gate);
                if (townGate[ti] >= 0) townMember[townGate[ti]] = true;
                townYard[ti] = string.IsNullOrEmpty(t.YardWall) ? -1 : lib.Objects.FindIndex(o => o.Id == t.YardWall);
                if (townYard[ti] >= 0) townMember[townYard[ti]] = true;
                string fence = string.IsNullOrEmpty(t.Fence) ? t.BedFence : t.Fence;
                townFence[ti] = string.IsNullOrEmpty(fence) ? -1 : lib.Objects.FindIndex(o => o.Id == fence);
                if (townFence[ti] >= 0) townMember[townFence[ti]] = true;
                int lamp = string.IsNullOrEmpty(t.LaneLight) ? -1 : lib.Objects.FindIndex(o => o.Id == t.LaneLight);
                if (lamp >= 0) townMember[lamp] = true;
                if (t.Waterfront == null) continue;
                foreach (var s in t.Waterfront.Goods)
                {
                    int d = lib.Objects.FindIndex(o => o.Id == s.ObjectId);
                    if (d >= 0) townGoods[d] = true;
                }
            }
            InitTownWorks();
        }

        int SiteQuality(float x, float z) => SiteQuality(x, z, 0, out _, out _, out _);

        public int SiteQuality(float x, float z, int hub, out int resource, out float mineX, out float mineZ)
        {
            int q = hub;
            bool river = false, mine = false;
            mineX = mineZ = 0;
            float near = TownMineM * TownMineM;
            foreach (var (mx, mz, _, _) in townMines ??= MineMouths())
            {
                float d2 = (mx - x) * (mx - x) + (mz - z) * (mz - z);
                if (d2 < near) { near = d2; mineX = mx; mineZ = mz; mine = true; }
            }
            if (mine) q += TownMineQ;
            bool water = false;
            for (int p = 0; p < Rivers.Count && !river; p++)
                if (Rivers.Distance(p, x, z) - Rivers.Half[p] < TownRiverM) { water = true; river = Millable(p); }
            if (water || WellGap(x, z) < TownRiverM) q++;
            float y0 = GroundAt(detail, cm, x, z), lo = y0, hi = y0, fertile = NeedTerm(NeedFertile, x, z);
            bool coast = false;
            for (int k = 0; k < TownRing; k++)
            {
                FanDir(k, 0.70710678f, out float ux, out float uz);
                for (int ring = 1; ring <= 2 && !coast; ring++)
                {
                    float rx = x + ux * TownCoastM * 0.5f * ring, rz = z + uz * TownCoastM * 0.5f * ring;
                    if (rx >= 0 && rz >= 0 && rx < worldM && rz < worldM && w.Sea[Cell(rz) * n + Cell(rx)]) coast = true;
                }
                float fx = Math.Max(0, Math.Min(worldM - 1, x + ux * TownFlatRingM)), fz = Math.Max(0, Math.Min(worldM - 1, z + uz * TownFlatRingM));
                float g = GroundAt(detail, cm, fx, fz);
                lo = Math.Min(lo, g); hi = Math.Max(hi, g);
                fertile += NeedTerm(NeedFertile, fx, fz);
            }
            if (coast) q++;
            if (hi - lo < TownFlatM) q++;
            fertile /= TownRing + 1;
            Shape(x, z, out float height, out _, out float pass);
            bool farmland = fertile >= TownFertileMin;
            resource = mine ? TownPlan.Mine : coast ? TownPlan.Coast : river ? TownPlan.River : pass >= TownHoldMin && pass >= height ? TownPlan.Pass : height >= TownHoldMin ? TownPlan.Height
                : farmland ? TownPlan.Farm : hub > 0 ? TownPlan.Crossroads : TownPlan.Farm;
            return q;
        }

        public static bool LegsCross(float ax, float az, float bx, float bz, float cx, float cz, float dx, float dz, out float x, out float z, float end = 0.02f)
        {
            x = z = 0;
            float rx = bx - ax, rz = bz - az, sx = dx - cx, sz = dz - cz, den = rx * sz - rz * sx;
            if (Math.Abs(den) < 1e-6f) return false;
            float qx = cx - ax, qz = cz - az, t = (qx * sz - qz * sx) / den, u = (qx * rz - qz * rx) / den;
            if (t <= end || t >= 1 - end || u <= end || u >= 1 - end) return false;
            x = ax + t * rx; z = az + t * rz;
            return true;
        }

        ulong MemberDraw(TownPlan plan) => Rng.Mix(TownStreets.Key(w, plan.Landmark) ^ (ulong)(plan.Members.Count + 1) * 0x9E3779B97F4A7C15UL);

        bool TryWall(TownPlan plan, int d, float x, float z, float size, float dx, float dz, bool atGate = false)
        {
            var t = lib.Towns[plan.Town];
            float rx = x - plan.X, rz = z - plan.Z, rd = (float)Math.Sqrt(rx * rx + rz * rz), over = rd + footprint[d] * size - plan.Radius + WallRimM;
            if (over > 0 && rd > over) { x -= rx / rd * over; z -= rz / rd * over; }
            float half = 0.5f * Structures.WallSpan * size, thick = TownWallHalf(d, size);
            float ax = x - dx * half, az = z - dz * half, bx = x + dx * half, bz = z + dz * half;
            foreach (var m in plan.Members)
                if (!IsTownWall(m.Def) && (float)Math.Sqrt(PointSegment2(m.X, m.Z, ax, az, bx, bz)) < footprint[m.Def] * m.Size + thick + t.GapM) return false;
            if (!IsTownWall(d))
                foreach (var g in plan.Works)
                    if (IsTownGate(g.Def) && (float)Math.Sqrt(PointSegment2(g.X, g.Z, ax, az, bx, bz)) < footprint[g.Def] * g.Size + thick + t.GapM) return false;
            float clear = 0.5f * plan.LaneWidthM + t.SetbackM + thick, lane = atGate ? clear - t.SetbackM : clear, road = atGate ? lane : RoadHalfM + thick + t.GapM;
            if (!IsRingWall(d))
                foreach (var (ox, oz, r) in OasisKeeps())
                    if (PointSegment2(ox, oz, ax, az, bx, bz) < (r + thick) * (r + thick)) return false;
            for (int k = 0; k <= 4; k++)
            {
                float sx = ax + (bx - ax) * 0.25f * k, sz = az + (bz - az) * 0.25f * k;
                if (plan.LaneGap(sx, sz, out _, out _) < lane || plan.GateGap(sx, sz) < road || !OffTerraces(plan, sx, sz, thick) || (IsRingWall(d) ? OnFeet(sx, sz, thick) : FeetWithin(sx, sz, clear))) return false;
            }
            Facing(-dz, dx, out float qa, out float qb);
            if (!Accept(d, x, z, size, qa, qb, out var o, town: true)) return false;
            int per = Math.Max(1, lib.Objects[d].Variants / Structures.Styles);
            o.Variant = TownStyle(plan) + (IsRingWall(d) ? 0 : Structures.Styles * (int)(MemberDraw(plan) % (ulong)per));
            plan.Members.Add(o);
            return true;
        }

        public const float WallSampleM = 0.25f, CrossM = 3f, CrossStrideM = 0.1f;
        const int CrossSteps = 600;

        public const byte WallStands = 0, WallGate = 1, WallWater = 2, WallCliff = 3, WallSteep = 4;

        float WallClear(TownPlan plan, int d)
        {
            var t = lib.Towns[plan.Town];
            return 0.5f * plan.LaneWidthM + t.SetbackM + TownWallHalf(d, lib.Objects[d].Placement.SizeMaxM);
        }

        public byte WallAsk(TownPlan plan, int d, float x, float z, float dx, float dz)
        {
            byte ask = WallGround(plan, d, x, z);
            return ask == WallSteep ? WalksIn(plan, x, z, dx, dz) ? WallStands : WallCliff : ask;
        }

        byte WallGround(TownPlan plan, int d, float x, float z) => WallAtGate(plan, d, x, z) ? WallGate : WallTerrain(d, x, z);

        bool WallAtGate(TownPlan plan, int d, float x, float z)
        {
            float road = RoadHalfM + TownWallHalf(d, lib.Objects[d].Placement.SizeMaxM) + lib.Towns[plan.Town].GapM;
            return plan.GateWay(x, z) < Math.Max(0.5f * plan.GateM, Math.Max(WallClear(plan, d), road));
        }

        byte WallTerrain(int d, float x, float z) => InWater(x, z) ? WallWater : SlopeAt(x, z) > lib.Objects[d].Placement.SlopeMax ? WallSteep : WallStands;

        public bool WalksIn(TownPlan plan, float x, float z, float dx, float dz)
        {
            var known = plan.WallWalks;
            if (known == null) return WalkIn(plan, x, z, dx, dz);
            if (!known.TryGetValue((x, z, dx, dz), out bool walks)) known[(x, z, dx, dz)] = walks = WalkIn(plan, x, z, dx, dz);
            return walks;
        }

        void WalkAll(TownPlan plan, List<int> steps, float ax, float az, float dx, float dz, float h)
        {
            var known = plan.WallWalks;
            if (known == null) return;
            steps.RemoveAll(s => known.ContainsKey((ax + dx * h * s, az + dz * h * s, dx, dz)));
            var walks = new bool[steps.Count];
            Workers.For(0, walks.Length, i => walks[i] = WalkIn(plan, ax + dx * h * steps[i], az + dz * h * steps[i], dx, dz));
            for (int i = 0; i < walks.Length; i++) known[(ax + dx * h * steps[i], az + dz * h * steps[i], dx, dz)] = walks[i];
        }

        bool WalkIn(TownPlan plan, float x, float z, float dx, float dz)
        {
            float ix = -dz, iz = dx;
            if (ix * (plan.X - x) + iz * (plan.Z - z) < 0f) { ix = -ix; iz = -iz; }
            var ground = new DetailGround { Detail = detail };
            float px = x - CrossM * ix, pz = z - CrossM * iz, py = detail.Sample(px, pz);
            for (int k = 0; k < CrossSteps; k++)
            {
                Walk.Step(ground, EditBins.Cell(px, pz), Features.LatticeStepM, ref px, ref py, ref pz, CrossStrideM * ix, CrossStrideM * iz, Walk.Reach);
                if ((px - x) * ix + (pz - z) * iz >= CrossM) return true;
            }
            return false;
        }

        const int WallTurnParts = 3;
        const float WallProud = 1.015f;
        public const float WallPushM = 3f, WallShyM = 1.5f * Walk.Radius;
        const int WallPushes = 9, WallFarPushes = 21;

        bool OutlineWall(TownPlan plan, int d, bool level, bool gated, out RoadCut? refused)
        {
            refused = null;
            const int rays = TownPlan.Rays;
            int all = plan.WallFar ? WallFarPushes : WallPushes;
            var edge = (float[])plan.Edge.Clone();
            float size = lib.Objects[d].Placement.SizeMaxM, radius = plan.Radius;
            foreach (float reach in edge) plan.Radius = Math.Max(plan.Radius, reach + all * WallPushM + footprint[d] * size + WallRimM);
            var tried = new sbyte[rays * all * all];
            var first = new int[rays + 1];
            var known = new Dictionary<(float, float, float, float, float), float[][]>();
            int[] push;
            bool open;
            int lays = 0;
            do
            {
                push = StandingRing(plan, d, tried, all, edge, new int[rays]);
                if (push == null) break;
                open = false;
                for (int k = 0; level && k < rays; k++)
                {
                    if (plan.Straight(k) <= plan.Edge[k] + WorldChecks.TownWallSlackM) continue;
                    int last = (k + rays - 1) % rays;
                    tried[(last * all + push[last]) * all + push[k]] = tried[(k * all + push[k]) * all + push[(k + 1) % rays]] = -1;
                    open = true;
                }
                if (open) continue;
                if (gated)
                    foreach (var cut in plan.WallRoads())
                    {
                        if (GateSpot(plan, cut) && GateMeets(plan, d, cut)) continue;
                        refused = cut;
                        tried[(cut.Side * all + push[cut.Side]) * all + push[(cut.Side + 1) % rays]] = -1;
                        open = true;
                    }
                if (open) continue;
                float wide = plan.Radius;
                plan.Radius = radius;
                foreach (float reach in plan.Edge) plan.Radius = Math.Max(plan.Radius, reach + footprint[d] * size + WallRimM);
                first[0] = plan.Members.Count;
                for (int k = 0; k < rays; k++)
                {
                    if (!WallSide(plan, d, k)) return false;
                    first[k + 1] = plan.Members.Count;
                }
                if (gated)
                    foreach (var cut in plan.WallRoads())
                    {
                        if (GateWhy(plan, cut) == GateStands) continue;
                        refused = cut;
                        tried[(cut.Side * all + push[cut.Side]) * all + push[(cut.Side + 1) % rays]] = -1;
                        open = true;
                    }
                if (open && ++lays > all) return false;
                if (!open) open = LooseRing(plan, d, tried, all, push, first, known);
                if (!open && WallGap(plan, out int gap) != null)
                {
                    if (gap < 0) return false;
                    tried[(gap * all + push[gap]) * all + push[(gap + 1) % rays]] = -1;
                    open = true;
                }
                if (!open) break;
                plan.Members.RemoveRange(first[0], plan.Members.Count - first[0]);
                plan.Radius = wide;
            }
            while (open);
            if (push == null) return false;
            if (WorldChecks.TownAreaRatio(this, plan) > WorldChecks.TownAreaRatioMax) return false;
            WallGates(plan, d);
            return true;
        }

        int[] StandingRing(TownPlan plan, int d, sbyte[] tried, int all, float[] edge, int[] home)
        {
            const int rays = TownPlan.Rays;
            var order = new List<int>();
            for (int k = 0; k < rays; k++) order.Add(k);
            for (int[] ring; (ring = WallRing(tried, all, home)) != null;)
            {
                for (int k = 0; k < rays; k++) plan.Edge[k] = edge[k] + ring[k] * WallPushM;
                int fell = -1;
                for (int i = 0; i < rays && (fell < 0 || all > WallFarPushes); i++)
                {
                    int k = order[i], at = (k * all + ring[k]) * all + ring[(k + 1) % rays], start = plan.Members.Count;
                    if (tried[at] == 0) tried[at] = WallSide(plan, d, k) ? (sbyte)1 : (sbyte)-1;
                    plan.Members.RemoveRange(start, plan.Members.Count - start);
                    if (tried[at] < 0) fell = i;
                }
                if (fell < 0) return ring;
                int side = order[fell];
                order.RemoveAt(fell);
                order.Insert(0, side);
            }
            return null;
        }

        bool LooseRing(TownPlan plan, int d, sbyte[] tried, int all, int[] push, int[] first, Dictionary<(float, float, float, float, float), float[][]> known)
        {
            var loose = WallsHung(plan, d, first[0], known);
            loose.AddRange(WallsSlit(plan.Members.GetRange(first[0], plan.Members.Count - first[0])));
            foreach (int i in loose)
            {
                int k = Array.FindLastIndex(first, from => from <= first[0] + i);
                tried[(k * all + push[k]) * all + push[(k + 1) % TownPlan.Rays]] = -1;
            }
            return loose.Count > 0;
        }

        static int[] WallRing(sbyte[] tried, int all, int[] home)
        {
            const int rays = TownPlan.Rays, none = int.MaxValue / 2;
            int least = none;
            int[] ring = null;
            var cost = new int[all];
            var next = new int[all];
            var back = new int[rays * all];
            for (int first = 0; first < all; first++)
            {
                for (int i = 0; i < all; i++) cost[i] = i == first ? 0 : none;
                for (int k = 0; k < rays; k++)
                {
                    for (int j = 0; j < all; j++)
                    {
                        next[j] = none;
                        int off = Math.Abs(j - home[(k + 1) % rays]);
                        for (int i = 0; i < all; i++)
                            if (tried[(k * all + i) * all + j] >= 0 && cost[i] + off < next[j]) { next[j] = cost[i] + off; back[k * all + j] = i; }
                    }
                    (cost, next) = (next, cost);
                }
                if (cost[first] >= least) continue;
                least = cost[first];
                ring = new int[rays];
                for (int k = rays - 1, j = first; k >= 0; k--) ring[k] = j = back[k * all + j];
            }
            return ring;
        }

        TownPlan RingLine(TownPlan plan, float bandM, out float inset)
        {
            const int rays = TownPlan.Rays;
            var t = lib.Towns[plan.Town];
            int d = townWall[plan.Town], all = (int)(bandM / WallPushM) + 1, side = 2 * all - 1;
            var pl = lib.Objects[d].Placement;
            float half = TownWallHalf(d, pl.SizeMaxM), snug = t.WallGapM + half, thick = half + 0.5f * WallPushM, piece = (Structures.WallSpan - Structures.WallOverlap) * pl.SizeMaxM, core = (float)Math.Sqrt(TownStreets.CoreM2 / Math.PI);
            var edge = plan.Edge;
            plan.Edge = (float[])edge.Clone();
            TakeGround(plan, t, WallClear(plan, d), false);
            var home = Array.ConvertAll(plan.Edge, r => Math.Min(all - 1, (int)((r + snug) / WallPushM + 0.5f)));
            plan.Edge = edge;
            var keeps = Keeps();
            OnFeet(plan.X, plan.Z, thick);
            float At(int c) => (c - all + 1) * WallPushM;
            var ground = new byte[side * side];
            Workers.For(0, ground.Length, c =>
            {
                float dx = At(c % side), dz = At(c / side), x = plan.X + dx, z = plan.Z + dz, l = Math.Max(1e-3f, (float)Math.Sqrt(dx * dx + dz * dz));
                bool kept = OnFeet(x, z, thick);
                foreach (var (site, r) in keeps)
                {
                    float reach = SiteRadius(site) + r + thick;
                    kept |= (site.X - x) * (site.X - x) + (site.Z - z) * (site.Z - z) < reach * reach;
                }
                ground[c] = kept ? WallGate : InWater(x, z) ? WallWater : SlopeAt(x, z) <= pl.SlopeMax ? WallStands : WalkIn(plan, x, z, -dz / l, dx / l) ? WallSteep : WallCliff;
            });
            bool Holds(int k, float a, float b)
            {
                if (a < core || b < core) return false;
                plan.Ray(k, a, out float ax, out float az);
                plan.Ray(k + 1, b, out float bx, out float bz);
                float len = (float)Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
                int most = Math.Max(1, (int)Math.Ceiling(len / WallPushM));
                for (int s = 0, from = 0; s <= most; s++)
                {
                    float share = (float)s / most;
                    int gx = (int)Math.Round((ax + (bx - ax) * share - plan.X) / WallPushM) + all - 1, gz = (int)Math.Round((az + (bz - az) * share - plan.Z) / WallPushM) + all - 1;
                    byte ask = ground[gz * side + gx];
                    if (ask == WallGate) return false;
                    if (ask != WallSteep) from = s + 1;
                    else if ((s - from + 1) * len / most > piece) return false;
                }
                return true;
            }
            var tried = new sbyte[rays * all * all];
            Workers.For(0, rays * all, at =>
            {
                for (int j = 0; j < all; j++) if (!Holds(at / all, at % all * WallPushM, j * WallPushM)) tried[at * all + j] = -1;
            });
            var line = new TownPlan { Town = plan.Town, X = plan.X, Z = plan.Z, Ux = plan.Ux, Uz = plan.Uz, LaneWidthM = plan.LaneWidthM, Edge = Array.ConvertAll(home, r => r * WallPushM) };
            line.Radius = all * WallPushM + footprint[d] * pl.SizeMaxM + WallRimM;
            line.WallWalks = plan.WallWalks;
            line.WallGrounds = plan.WallGrounds;
            line.GateM = t.GateM;
            var first = new int[rays + 1];
            var known = new Dictionary<(float, float, float, float, float), float[][]>();
            int Room(float within)
            {
                int n = 0;
                for (int c = 0; c < ground.Length; c++) if (ground[c] == WallStands && line.InsideGap(plan.X + At(c % side), plan.Z + At(c / side)) >= within) n++;
                return n;
            }
            inset = WallClear(plan, d) + half + OutlineStepM + 0.5f * TownStreets.CellM;
            float[] best = null;
            for (int more = 0, held = 0, wanted = Room(snug); more < all && held < wanted; more++)
            {
                int[] ring;
                do
                {
                    line.Members.Clear();
                    ring = StandingRing(line, d, tried, all, new float[rays], Array.ConvertAll(home, r => Math.Min(all - 1, r + more)));
                    for (int k = 0; ring != null && k < rays; k++)
                    {
                        WallSide(line, d, k);
                        first[k + 1] = line.Members.Count;
                    }
                }
                while (ring != null && Room(inset) > held && LooseRing(line, d, tried, all, ring, first, known));
                if (ring == null) break;
                int room = Room(inset);
                if (room <= held) continue;
                held = room;
                best = (float[])line.Edge.Clone();
            }
            line.Edge = best;
            return best == null ? null : line;
        }

        bool WallSide(TownPlan plan, int d, int side)
        {
            int k1 = (side + 1) % TownPlan.Rays;
            plan.Ray(side, plan.WallAt(side), out float ax, out float az);
            plan.Ray(k1, plan.WallAt(k1), out float bx, out float bz);
            float dx = bx - ax, dz = bz - az, len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len < 1e-3f) return true;
            dx /= len; dz /= len;
            int most = Math.Max(1, (int)Math.Ceiling(len / WallSampleM)), from = -1;
            float h = len / most;
            var asks = new byte[most + 1];
            byte[] ground = null;
            if (plan.WallGrounds?.TryGetValue((ax, az, bx, bz), out ground) != true)
            {
                ground = new byte[asks.Length];
                Workers.For(0, ground.Length, s => ground[s] = WallTerrain(d, ax + dx * h * s, az + dz * h * s));
                if (plan.WallGrounds != null) plan.WallGrounds[(ax, az, bx, bz)] = ground;
            }
            for (int s = 0; s < asks.Length; s++) asks[s] = WallAtGate(plan, d, ax + dx * h * s, az + dz * h * s) ? WallGate : ground[s];
            if (SteepAcross(plan, d, asks, ax, az, dx, dz, h)) return false;
            var steep = new List<int>();
            for (int s = 0; s <= most; s++) if (asks[s] == WallSteep) steep.Add(s);
            WalkAll(plan, steep, ax, az, dx, dz, h);
            byte before = WallStands;
            for (int s = 0; s <= most + 1; s++)
            {
                byte ask = s > most ? WallStands : asks[s];
                if (ask == WallSteep) ask = WalksIn(plan, ax + dx * h * s, az + dz * h * s, dx, dz) ? WallStands : WallCliff;
                if (s <= most && ask == WallStands) { if (from < 0) from = s; continue; }
                if (from >= 0 && !WallRun(plan, d, side, ax, az, dx, dz, len, h * from, h * (s - 1), before, ask)) return false;
                from = -1;
                before = ask;
            }
            return true;
        }

        bool SteepAcross(TownPlan plan, int d, byte[] asks, float ax, float az, float dx, float dz, float h)
        {
            int need = (int)Math.Ceiling(((Structures.WallSpan - Structures.WallOverlap) * lib.Objects[d].Placement.SizeMaxM + WallShyM) / h), body = Math.Max(1, (int)(2f * Walk.Radius / h));
            for (int s = 0, from = 0; s < asks.Length; s++)
            {
                if (asks[s] != WallSteep) { from = s + 1; continue; }
                if (s - from < need) continue;
                int at = from;
                var across = new List<int>();
                for (int k = from; k <= s; k += body) across.Add(k);
                WalkAll(plan, across, ax, az, dx, dz, h);
                while (at <= s && WalksIn(plan, ax + dx * h * at, az + dz * h * at, dx, dz)) at += body;
                if (at > s) return true;
                from = at + 1;
            }
            return false;
        }

        bool WallRun(TownPlan plan, int d, int k, float ax, float az, float dx, float dz, float side, float lo, float hi, byte before, byte after)
        {
            bool gateLo = before == WallGate, gateHi = after == WallGate;
            var pl = lib.Objects[d].Placement;
            float step = Structures.WallSpan - Structures.WallOverlap, least = step * pl.SizeMinM;
            if (hi - lo < least && !(gateLo && gateHi))
            {
                float more = least - (hi - lo), share = gateLo ? 0f : gateHi ? 1f : 0.5f;
                lo -= more * share;
                hi += more * (1f - share);
            }
            if (hi - lo < WallSampleM) return true;
            float mid = 0.5f * (lo + hi), back = Math.Max(0f, Math.Min(side, mid)) - mid;
            lo += back;
            hi += back;
            float wadeLo = before == WallWater ? WallSampleM : 0f, wadeHi = after == WallWater ? WallSampleM : 0f;
            float turnLo = lo < 1e-3f ? WallTurnM(d) : wadeLo, turnHi = hi > side - 1e-3f ? WallTurnM(d) : wadeHi;
            for (int part = WallTurnParts; part > 0; part--)
            {
                float f = part / (float)WallTurnParts, tl = Math.Max(wadeLo, turnLo * f), th = Math.Max(wadeHi, turnHi * f);
                if (tl + th > 0f && WallPieces(plan, d, ax, az, dx, dz, lo - tl, hi + th)) return true;
                if (tl > wadeLo && th > wadeHi && (WallPieces(plan, d, ax, az, dx, dz, lo - tl, hi + wadeHi) || WallPieces(plan, d, ax, az, dx, dz, lo - wadeLo, hi + th))) return true;
            }
            if (wadeLo + wadeHi > 0f && WallPieces(plan, d, ax, az, dx, dz, lo - wadeLo, hi + wadeHi)) return true;
            if (WallPieces(plan, d, ax, az, dx, dz, lo, hi)) return true;
            if ((gateLo && back < 0f || gateHi && back > 0f) && WallRoundCorner(plan, d, k, ax, az, dx, dz, gateLo ? lo - back : hi - back, least, gateLo)) return true;
            if (before == WallWater) lo += WallShyM;
            if (after == WallWater) hi -= WallShyM;
            if (before != WallWater && after != WallWater || hi - lo < least) return false;
            for (int part = WallTurnParts; part >= 0; part--)
            {
                float f = part / (float)WallTurnParts, tl = before == WallWater ? 0f : turnLo * f, th = after == WallWater ? 0f : turnHi * f;
                if (WallPieces(plan, d, ax, az, dx, dz, lo - tl, hi + th)) return true;
                if (tl + th <= 0f) return false;
            }
            return false;
        }

        bool WallRoundCorner(TownPlan plan, int d, int k, float ax, float az, float dx, float dz, float gate, float least, bool ahead)
        {
            int corner = ahead ? k + 1 : k, next = (ahead ? k + 2 : k + TownPlan.Rays - 1) % TownPlan.Rays;
            plan.Ray(corner % TownPlan.Rays, plan.WallAt(corner), out float cx, out float cz);
            plan.Ray(next, plan.WallAt(next), out float nx, out float nz);
            nx -= cx; nz -= cz;
            float px = ax + dx * gate, pz = az + dz * gate, sx = cx - px, sz = cz - pz, len = (float)Math.Sqrt(nx * nx + nz * nz), apart = least * least - sx * sx - sz * sz;
            if (len < 1e-3f || apart <= 0f) return false;
            nx /= len; nz /= len;
            float along = sx * nx + sz * nz, t = (float)Math.Sqrt(along * along + apart) - along;
            if (t > len) return false;
            float qx = cx + nx * t, qz = cz + nz * t, ux = (qx - px) / least, uz = (qz - pz) / least;
            return ahead ? WallPieces(plan, d, px, pz, ux, uz, 0f, least) : WallPieces(plan, d, qx, qz, -ux, -uz, 0f, least);
        }

        float WallTurnM(int d) => 0.8f * TownWallHalf(d, lib.Objects[d].Placement.SizeMaxM);

        bool WallPieces(TownPlan plan, int d, float ax, float az, float dx, float dz, float lo, float hi, bool atGate = false)
        {
            var pl = lib.Objects[d].Placement;
            float len = hi - lo, step = Structures.WallSpan - Structures.WallOverlap;
            int count = Math.Max(1, (int)Math.Ceiling(len / (step * pl.SizeMaxM))), start = plan.Members.Count;
            for (int more = 0; more < 2; more++)
            {
                bool all = true;
                float slot = len / count, least = Math.Max(pl.SizeMinM, slot / step), apart = count > 1 ? (len - least * step) / (count - 1) : 0f, first = count > 1 ? 0.5f * least * step : 0.5f * len;
                for (int i = 0; i < count && all; i++)
                {
                    float at = lo + first + i * apart, size = slot < least * step - 1e-3f && (i & 1) == 1 ? least * WallProud : least;
                    all = size <= pl.SizeMaxM && TryWall(plan, d, ax + dx * at, az + dz * at, size, dx, dz, atGate);
                }
                if (all) return true;
                plan.Members.RemoveRange(start, plan.Members.Count - start);
                count++;
            }
            return false;
        }

        public string WallFold(TownPlan plan)
        {
            int d = townWall[plan.Town];
            if (plan.GateM <= 0f || d < 0) return null;
            for (int k = 0; k < TownPlan.Rays; k++)
            {
                float line = plan.Straight(k);
                if (line <= plan.Edge[k] + WorldChecks.TownWallSlackM) continue;
                plan.Ray(k, line, out float x, out float z);
                bool barred = false;
                for (int from = -1; from <= 1 && !barred; from++)
                {
                    plan.Ray((k + from + TownPlan.Rays) % TownPlan.Rays, plan.WallAt(k + from + TownPlan.Rays), out float ax, out float az);
                    float dx = x - ax, dz = z - az;
                    int most = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(dx * dx + dz * dz) / WallSampleM));
                    for (int s = 0; s <= most && !barred; s++)
                    {
                        byte ask = WallGround(plan, d, ax + dx * s / most, az + dz * s / most);
                        barred = ask == WallWater || ask == WallSteep;
                    }
                }
                if (!barred) return $"has a wall folded in to {plan.Edge[k]:F0} m where its straight line needs {line:F0} m, at {x:F0},{z:F0}";
            }
            return null;
        }

        public string WallGap(TownPlan plan) => WallGap(plan, out _);

        string WallGap(TownPlan plan, out int side)
        {
            int d = townWall[plan.Town];
            side = -1;
            if (plan.GateM <= 0f || d < 0) return null;
            var walls = plan.Members.FindAll(m => m.Def == d);
            var spans = new List<(float ax, float az, float bx, float bz)>();
            string beside = GateGaps(plan, walls, spans);
            if (beside != null) return beside;
            float open = 0f;
            for (int k = 0; k < 2 * TownPlan.Rays; k++)
            {
                plan.Ray(k & (TownPlan.Rays - 1), plan.WallAt(k), out float ax, out float az);
                plan.Ray((k + 1) & (TownPlan.Rays - 1), plan.WallAt(k + 1), out float bx, out float bz);
                float dx = bx - ax, dz = bz - az, len = (float)Math.Sqrt(dx * dx + dz * dz);
                if (len < 1e-3f) continue;
                int most = Math.Max(1, (int)Math.Ceiling(len / WallSampleM));
                for (int s = 0; s < most; s++)
                {
                    float x = ax + dx * s / most, z = az + dz * s / most;
                    if (InSpan(spans, x - plan.X, z - plan.Z) || walls.Exists(m => WallCovers(m, x, z)) || WallAsk(plan, d, x, z, dx / len, dz / len) != WallStands) { open = 0f; continue; }
                    open += len / most;
                    if (open <= 2f * Walk.Radius) continue;
                    side = k & (TownPlan.Rays - 1);
                    return $"has a wall with a walkable gap that is no gate at {x:F0},{z:F0}";
                }
            }
            return WallHole(plan, d, walls, spans, out side);
        }

        string WallHole(TownPlan plan, int d, List<ObjectInstance> walls, List<(float ax, float az, float bx, float bz)> spans, out int side)
        {
            side = -1;
            var cuts = plan.WallRoads();
            float open = 0f;
            bool road = true;
            for (int k = 0; k <= 2 * TownPlan.Rays; k++)
            {
                plan.Ray(k & (TownPlan.Rays - 1), plan.WallAt(k), out float ax, out float az);
                plan.Ray((k + 1) & (TownPlan.Rays - 1), plan.WallAt(k + 1), out float bx, out float bz);
                float dx = bx - ax, dz = bz - az, len = (float)Math.Sqrt(dx * dx + dz * dz);
                if (len < 1e-3f) continue;
                int most = Math.Max(1, (int)Math.Ceiling(len / WallSampleM));
                for (int s = 0; s < most; s++)
                {
                    float x = ax + dx * s / most, z = az + dz * s / most;
                    if (WallGround(plan, d, x, z) == WallGate && !walls.Exists(m => WallCovers(m, x, z)))
                    {
                        open += len / most;
                        side = k & (TownPlan.Rays - 1);
                        road |= InSpan(spans, x - plan.X, z - plan.Z) || cuts.Exists(c => (c.X - x) * (c.X - x) + (c.Z - z) * (c.Z - z) < WallSampleM * WallSampleM);
                        continue;
                    }
                    if (!road && open > 2f * Walk.Radius) return $"has a wall open by {x:F0},{z:F0} where no road goes through";
                    open = 0f;
                    road = false;
                }
            }
            side = -1;
            return null;
        }

        public bool WallCovers(in ObjectInstance m, float x, float z)
        {
            float half = 0.5f * Structures.WallSpan * m.Size, thick = TownWallHalf(m.Def, m.Size);
            Rotate(m, half, 0f, 0f, out float hx, out _, out float hz);
            return PointSegment2(x, z, m.X - hx, m.Z - hz, m.X + hx, m.Z + hz) <= thick * thick;
        }

        bool FenceField(TownPlan plan, int d, float size, float cx, float cz, float dx, float dz, float nx, float nz, float len, float hu, int rows)
        {
            int start = plan.Members.Count;
            bool all = true;
            void Piece(float u, float v, bool across)
            {
                if (!all) return;
                float px = cx + dx * u + nx * v, pz = cz + dz * u + nz * v;
                all = across ? TryWall(plan, d, px, pz, size, nx, nz) : TryWall(plan, d, px, pz, size, dx, dz);
            }
            float hn = 0.5f * rows * len;
            for (int k = -1; k <= 1; k++) Piece(k * len, hn, false);
            for (int k = -1; k <= 1; k += 2) Piece(k * len, -hn, false);
            for (int k = -1; k <= 1; k += 2)
                for (int j = 0; j < rows; j++) Piece(k * hu, (j + 0.5f) * len - hn, true);
            if (!all) plan.Members.RemoveRange(start, plan.Members.Count - start);
            return all;
        }

        public int TownStyle(TownPlan p) => lib.StyleFor(BiomeAt(p.X, p.Z), p.People >= 0 && p.People < lib.Peoples.Count ? lib.Peoples[p.People] : null);

        public string StyleFamily(int style) => lib.FamilyOf(style);

        public string FamilyOfStyle(string id) => lib.Styles.Find(s => s.Id == id)?.Family;

        int StyleAt(float x, float z) => lib.StyleFor(BiomeAt(x, z));

        int LandmarkDef(TownDef t)
        {
            int d = -1;
            foreach (var s in t.Sites) if (s.Place == TownSite.Landmark) d = lib.Objects.FindIndex(o => o.Id == s.ObjectId);
            return d;
        }

        float Prominence(float x, float z, float gy)
        {
            float around = 0;
            for (int j = 0; j < 16; j += 2) around += GroundAt(detail, cm, x + Structures.Cos16(j) * TownProminenceM, z + Structures.Sin16(j) * TownProminenceM);
            return gy - around / 8;
        }

        void LaneLights(TownPlan plan, TownDef t, int d)
        {
            if (d < 0) return;
            var rng = new Rng(Rng.Mix(Rng.Stream(w.Config.Seed, "town-lights").NextU64() ^ ((ulong)(plan.Landmark + 1) * 0x9E3779B97F4A7C15UL)));
            float size = lib.Objects[d].Placement.SizeMinM, edge = 0.5f * t.LaneWidthM + t.SetbackM + TownLampEdgeM;
            int lanes = plan.Lanes.Length;
            float rest = 0;
            int side = (rng.NextU32() & 1) == 0 ? -1 : 1;
            var fronts = new List<(float ax, float az, float bx, float bz, float ox, float oz)>();
            foreach (var m in plan.Members)
            {
                if (!Plotted(m.Def) || !SeatPlot(m, out var plot, true, plan)) continue;
                var doors = DoorPlaces(plot, m);
                var s = PadSide.Of(plot, NearestSide(plot, doors[0].x, doors[0].z));
                fronts.Add((doors[0].x, doors[0].z, doors[1].x, doors[1].z, s.Ox, s.Oz));
            }
            for (int g = 0; g + 3 < lanes; g += 4)
            {
                float ax = plan.Lanes[g], az = plan.Lanes[g + 1], dx = plan.Lanes[g + 2] - ax, dz = plan.Lanes[g + 3] - az, sl = (float)Math.Sqrt(dx * dx + dz * dz);
                if (sl < 1e-3f) continue;
                dx /= sl; dz /= sl;
                bool runs = g > 0 && plan.Lanes[g - 2] == ax && plan.Lanes[g - 1] == az;
                float a = runs ? rest : rng.Range(0.3f, 0.8f) * t.LaneLightM;
                for (; a <= sl; a += t.LaneLightM * rng.Range(0.8f, 1.2f))
                {
                    side = -side;
                    for (int shift = 0; shift < 3; shift++)
                    {
                        float at = a + (shift == 0 ? 0 : (shift == 1 ? 1.5f : -1.5f));
                        float x = ax + dx * at - dz * side * edge, z = az + dz * at + dx * side * edge;
                        if (plan.LaneGap(x, z, out float lx, out float lz) < edge - TownLaneSlack || plan.GateGap(x, z) < edge - TownLaneSlack) continue;
                        if (!AtDoor(fronts, x, z, footprint[d] * size) && TryLamp(plan, d, x, z, size, lx - x, lz - z)) break;
                    }
                }
                rest = a - sl;
            }
        }

        static bool AtDoor(List<(float ax, float az, float bx, float bz, float ox, float oz)> fronts, float x, float z, float r)
        {
            foreach (var (ax, az, bx, bz, ox, oz) in fronts)
            {
                float off = (x - ax) * ox + (z - az) * oz, at = (x - ax) * oz - (z - az) * ox, other = (bx - ax) * oz - (bz - az) * ox;
                if (off > -r && off < DoorClearM + r && at > Math.Min(0f, other) - 0.5f * DoorFlightM - r && at < Math.Max(0f, other) + 0.5f * DoorFlightM + r) return true;
            }
            return false;
        }

        bool TryLamp(TownPlan plan, int d, float x, float z, float size, float fx, float fz)
        {
            float r = footprint[d] * size, c = (float)Math.Sqrt((x - plan.X) * (x - plan.X) + (z - plan.Z) * (z - plan.Z));
            if (c + r > plan.Radius - TownLampEdgeM || !plan.Inside(x, z, r + TownLampEdgeM) || !OffTerraces(plan, x, z, r)) return false;
            foreach (var m in plan.Members)
            {
                float dx = m.X - x, dz = m.Z - z, g = r + footprint[m.Def] * m.Size + (m.Def == d ? TownLampSpaceM : TownLampEdgeM);
                if (dx * dx + dz * dz < g * g) return false;
            }
            foreach (var g in plan.Works)
            {
                float dx = g.X - x, dz = g.Z - z, gap = r + footprint[g.Def] * g.Size + TownLampEdgeM;
                if (dx * dx + dz * dz < gap * gap) return false;
            }
            Facing(-fz, fx, out float qa, out float qb);
            if (!Accept(d, x, z, size, qa, qb, out var o, town: true)) return false;
            o.Variant = (int)(MemberDraw(plan) % (ulong)lib.Objects[d].Variants);
            plan.Members.Add(o);
            return true;
        }

        static void Facing(float fx, float fz, out float qa, out float qb)
        {
            float fl = (float)Math.Sqrt(fx * fx + fz * fz);
            if (fl < 1e-4f) { qa = 1; qb = 0; return; }
            float ux = fz / fl, uz = -fx / fl;
            qa = (float)Math.Sqrt(Math.Max(0, 0.5f * (1 + ux)));
            qb = (uz > 0 ? -1f : 1f) * (float)Math.Sqrt(Math.Max(0, 0.5f * (1 - ux)));
        }

        bool TryMember(PlotHost plan, int d, float x, float z, float size, float qa, float qb, int variant = 0, bool banked = false)
        {
            float r = footprint[d] * size;
            var front = new ObjectInstance { Def = d, Variant = variant, X = x, Z = z, Size = size, Qy = qb, Qw = qa };
            foreach (var m in plan.Members)
            {
                if (EavesGap(front, m) < EavesClearM && !Joined(front, m)) return false;
                if (!DoorsClear(front, m) || !DoorsClear(m, front)) return false;
            }
            if (!DoorsOffLanes(plan, front)) return false;
            if (!banked && !plan.Inside(x, z, r)) return false;
            float least = lib.Objects[d].Placement.SizeMinM;
            if (!Accept(d, x, z, size, qa, qb, out var o, town: true, terraced: true, variant: variant, banked: banked) || !Terrace(plan, o)) return size > least && TryMember(plan, d, x, z, least, qa, qb, variant, banked);
            plan.Members.Add(o);
            return true;
        }

        public string FootOnTown(TownPlan p, in FeatureEdit f)
        {
            f.FootBox(out float x0, out float z0, out float x1, out float z1);
            foreach (var plot in p.Plots)
                if (plot.MinX < x1 && plot.MaxX > x0 && plot.MinZ < z1 && plot.MaxZ > z0) return $"the plot at {0.5f * (plot.Ax + plot.Bx):F0},{0.5f * (plot.Az + plot.Bz):F0}";
            float lane = 0.5f * p.LaneWidthM;
            for (int k = 0; k + 3 < p.Lanes.Length; k += 4)
            {
                float dx = p.Lanes[k + 2] - p.Lanes[k], dz = p.Lanes[k + 3] - p.Lanes[k + 1];
                int steps = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(dx * dx + dz * dz) / FootSampleM));
                for (int q = 0; q <= steps; q++)
                    if (f.FootGap(p.Lanes[k] + dx * q / steps, p.Lanes[k + 1] + dz * q / steps) < lane) return $"the lane at {p.Lanes[k] + dx * q / steps:F0},{p.Lanes[k + 1] + dz * q / steps:F0}";
            }
            foreach (var m in p.Members)
                if (IsRingWall(m.Def) ? !f.Oasis && FootOnWall(m, f) : f.FootGap(m.X, m.Z) < (IsTownWall(m.Def) ? 0.5f * p.LaneWidthM : footprint[m.Def] * m.Size)) return $"{lib.Objects[m.Def].Id} at {m.X:F0},{m.Z:F0}";
            return null;
        }

        bool FootOnWall(in ObjectInstance m, in FeatureEdit f)
        {
            WallEnds(m, out float ax, out float az, out float bx, out float bz);
            for (int k = 0; k <= 4; k++)
                if (Touches(f, ax + (bx - ax) * 0.25f * k, az + (bz - az) * 0.25f * k, TownWallHalf(m.Def, m.Size))) return true;
            return false;
        }

        public float TownWater(float x, float z, float reach)
        {
            float best = WaterCells(x, z, reach, false);
            for (int p = 0; p < Rivers.Count; p++)
            {
                float ax = Math.Min(Rivers.Ax[p], Rivers.Bx[p]), bx = Math.Max(Rivers.Ax[p], Rivers.Bx[p]), az = Math.Min(Rivers.Az[p], Rivers.Bz[p]), bz = Math.Max(Rivers.Az[p], Rivers.Bz[p]);
                if (x < ax - reach || x > bx + reach || z < az - reach || z > bz + reach) continue;
                best = Math.Min(best, Math.Max(0, Rivers.Distance(p, x, z) - Rivers.Half[p]));
            }
            return Math.Min(best, WellGap(x, z));
        }

        float WellGap(float x, float z)
        {
            float best = float.MaxValue;
            foreach (var (sx, sz, sr, _) in Wells())
                best = Math.Min(best, Math.Max(0, (float)Math.Sqrt((sx - x) * (sx - x) + (sz - z) * (sz - z)) - sr));
            return best;
        }

        (float x, float z, float r, bool oasis)[] wells;

        float KeepGap(float x, float z)
        {
            float best = float.MaxValue;
            foreach (var (v, r) in Keeps()) best = Math.Min(best, (float)Math.Sqrt((v.X - x) * (v.X - x) + (v.Z - z) * (v.Z - z)) - r);
            return best;
        }

        float NaturalFindGap(float x, float z)
        {
            float best = float.MaxValue;
            foreach (var o in SharedFinds() ?? discoveries ?? Array.Empty<ObjectInstance>())
                if (NaturalFind(lib.Objects[o.Def].Placement.Discovery)) best = Math.Min(best, (float)Math.Sqrt((o.X - x) * (o.X - x) + (o.Z - z) * (o.Z - z)) - SiteRadius(o));
            return best;
        }

        IEnumerable<(float x, float z, float r)> OasisKeeps()
        {
            foreach (var (sx, sz, sr, oasis) in Wells())
                if (oasis) yield return (sx, sz, sr + FootClearM);
        }

        (float x, float z, float r, bool oasis)[] Wells()
        {
            if (wells != null) return wells;
            var list = new List<(float x, float z, float r, bool oasis)>();
            foreach (var o in vents ?? SharedFinds() ?? discoveries ?? Array.Empty<ObjectInstance>())
            {
                if (!IsSpring(o)) continue;
                float r = SiteRadius(o);
                foreach (var f in edits)
                    if (f.Shape == FeatureEdit.Spring && f.FootGap(o.X, o.Z) <= 0f) r = Math.Max(r, f.FootReach + (float)Math.Sqrt((f.Ax - o.X) * (f.Ax - o.X) + (f.Az - o.Z) * (f.Az - o.Z)));
                list.Add((o.X, o.Z, r, false));
            }
            var b = oasisPools ?? (discoveries != null || !natural ? OasisPools() : Array.Empty<float>());
            for (int k = 0; k < b.Length; k += OasisStride) list.Add((b[k], b[k + 1], OasisFootM(b, k), true));
            return wells = list.ToArray();
        }

        public float HarbourGap(float x, float z, float reach) => WaterCells(x, z, reach, true);

        float WaterCells(float x, float z, float reach, bool sea)
        {
            float best = float.MaxValue;
            int cells = (int)Math.Ceiling(reach / cm), gx = Cell(x), gz = Cell(z);
            for (int dz = -cells; dz <= cells; dz++)
                for (int dx = -cells; dx <= cells; dx++)
                {
                    int ax = gx + dx, az = gz + dz;
                    if (ax < 0 || az < 0 || ax >= n || az >= n) continue;
                    int i = az * n + ax;
                    if (w.Water.Lake(i) < 0 && !(sea && w.Sea[i])) continue;
                    best = Math.Min(best, (float)Math.Sqrt(dx * dx + dz * dz) * cm);
                }
            return best;
        }

        public bool InTownGround(float x, float z, float r, bool whole, bool canopy = false)
        {
            foreach (var p in builder.Plans())
                if (OnTownGround(p, x, z, r, whole, canopy)) return true;
            return false;
        }

        bool ByTownWall(TownPlan p, float x, float z, float r) => p.Members.Exists(m => IsTownWall(m.Def) && WallGap(m, x, z) < r);

        public bool OnTownGround(TownPlan p, float x, float z, float r, bool whole, bool canopy = false)
        {
            float dx = x - p.X, dz = z - p.Z;
            float reach = p.Radius + r, far = reach + GardenReachM;
            if (p.Works.Count > 0 && WorkUnder(p, townQuay, x, z, r)) return true;
            if (dx * dx + dz * dz >= far * far) return false;
            foreach (var plot in p.Plots)
                if (plot.PadGap(x, z, out _) < plot.T + r) return true;
            if (p.Paved(x, z, r)) return true;
            if (dx * dx + dz * dz >= reach * reach) return false;
            if (whole && ByTownWall(p, x, z, r)) return true;
            if ((whole && p.InsideGap(x, z) > -r) || (canopy && p.Settled(x, z, r))) return true;
            float pr = 0.5f * p.LaneWidthM + r;
            if (dx * dx + dz * dz < pr * pr) return true;
            return p.LaneGap(x, z, out _, out _) < 0.5f * p.LaneWidthM + r;
        }

        void EmitTown(int d, int chunk, List<ObjectInstance> list, ref int ordinal)
        {
            TownPlans();
            if (!townChunks.TryGetValue(chunk, out var bin)) return;
            foreach (var m in bin)
            {
                if (m.Def != d) continue;
                var o = m;
                if (Unpadded(o)) continue;
                ulong scatter = ObjectIds.Make(chunk, lib.Objects[d].Key, ordinal++);
                o.Id = m.Id != 0 ? m.Id : scatter;
                if (IsYardWall(d)) YardSeat(plots, ref o);
                else if ((seats[d] != null && Plotted(d) || IsTownWall(d) && !IsRingWall(d) || IsGoods(d)) && OnPlot(o.X, o.Z, out float top)) o.Y = top - lib.Objects[d].Placement.Sink * o.Size;
                else if (!IsRingWall(d) && !OnPlot(o.X, o.Z, out _))
                {
                    if (Plotted(d)) SeatOn(ref o);
                    SeatOnBench(ref o);
                }
                list.Add(o);
            }
        }

        public bool Unpadded(in ObjectInstance o) => IsYardWall(o.Def) ? YardWallCut(o) : seats[o.Def] != null && !IsRingWall(o.Def) && !OnPlot(o.X, o.Z, out _) && (Plotted(o.Def) ? !SeatedLevel(o) : CutUnder(o));

        internal string SeatText(ObjectInstance o)
        {
            if (SeatOf(o.Def, o.Variant) == null) return "no seat";
            float cut = SeatOnBench(ref o) - o.Y;
            SeatRange(detail, cm, SeatOf(o.Def, o.Variant), o, out float lo, out float hi);
            return FormattableString.Invariant($"{hi - lo:F2} m height difference and slope {SlopeAt(o.X, o.Z):F2} under its seat, {cut:F2} m buried");
        }

        bool CutUnder(ObjectInstance o) => Buried(o, SeatOnBench(ref o));

        public bool Buried(in ObjectInstance o, float high) => SeatSpare(o, high) < 0f;

        float SeatSpare(in ObjectInstance o, float high) => Structures.SeatM + lib.Objects[o.Def].Placement.Sink * o.Size + 0.05f - (high - o.Y);

        float SeatOnBench(ref ObjectInstance o)
        {
            if (IsTownGate(o.Def)) return GateOnBench(ref o);
            var seat = SeatOf(o.Def, o.Variant);
            float bare = GroundAt(o.X, o.Z), benched = BenchGround(o.X, o.Z), high = benched;
            if (seat != null)
            {
                SeatRange(GroundAt, seat, o, out bare, out _);
                SeatRange(BenchGround, seat, o, out benched, out high);
            }
            o.Y += benched - bare;
            return high;
        }
    }
}
