using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class TownPlan : PlotHost
    {
        public const int Straight = 0, Bend = 1, Tee = 2, Fork = 3, Cross = 4, Layouts = 5;
        public const int Farm = 0, Mine = 1, Coast = 2, River = 3, Crossroads = 4, Pass = 5, Height = 6;
        public static readonly string[] Resources = { "farm", "mine", "coast", "river", "crossroads", "pass", "height" };
        public static bool Defended(int resource) => resource == Mine || resource == Pass || resource == Height;
        public int Resource;
        public float MineX, MineZ;
        public const int Ordinary = 0, Primary = 1, Capital = 2;
        public int Town, Landmark, Layout, Tier;
        public int People = -1, Rank;
        public float[] Mix = Array.Empty<float>();
        public float X, Z, Ux, Uz, Radius, PlazaM, LaneM, SquareM, WallM, GateM;
        public float[] Lanes = Array.Empty<float>(), Nodes = Array.Empty<float>();
        public FeatureEdit[] Plots = Array.Empty<FeatureEdit>();
        public int[] MemberDistricts = Array.Empty<int>(), PlotDistricts = Array.Empty<int>();
        public readonly List<ObjectInstance> Works = new List<ObjectInstance>();
        internal readonly List<FeatureEdit> Fields = new List<FeatureEdit>();
        internal override float GapM(ObjectLibrary lib) => lib.Towns[Town].GapM;

        public bool Rows { get; internal set; }
        public bool Fronted { get; internal set; }
        public StreetClass[] LaneClass { get; internal set; }
        public RoadSegment[] Grounds { get; internal set; }
        internal bool AllPlotted;

        public const int Rays = 16;
        public float[] Edge;
        public int Stops, CraftFrom, CraftArc, HarbourFrom, HarbourArc;
        public bool InCraft(int k) => InArc(k, CraftFrom, CraftArc);
        public bool InHarbour(int k) => InArc(k, HarbourFrom, HarbourArc);
        public static bool InArc(int k, int from, int arc) => arc > 0 && ((k - from) & (Rays - 1)) < arc;

        public bool Settled(float x, float z, float r)
        {
            float dx = x - X, dz = z - Z, reach = WallM + r;
            return WallM > 0 && dx * dx + dz * dz < reach * reach && InsideGap(x, z) > -r;
        }

        public bool Closed(int k) => Natural(k);
        public float WallAt(int k) => Edge == null ? WallM : Edge[k & (Rays - 1)];
        public int Sector(float x, float z)
        {
            float dx = x - X, dz = z - Z, a = dx * Ux + dz * Uz, b = dz * Ux - dx * Uz;
            int best = 0;
            float top = float.MinValue;
            for (int k = 0; k < Rays; k++)
            {
                float c = Structures.Cos16(k) + Structures.Cos16(k + 1), s = Structures.Sin16(k) + Structures.Sin16(k + 1), d = a * c + b * s;
                if (d > top) { top = d; best = k; }
            }
            return best;
        }
        public bool Natural(int k) => (Stops >> (k & (Rays - 1)) & 1) != 0;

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
                float c0 = Structures.Cos16(k), s0 = Structures.Sin16(k), c1 = Structures.Cos16(k + 1), s1 = Structures.Sin16(k + 1);
                float p0a = c0 * Edge[k], p0b = s0 * Edge[k], p1a = c1 * Edge[(k + 1) & (Rays - 1)], p1b = s1 * Edge[(k + 1) & (Rays - 1)];
                float ea = p1a - p0a, eb = p1b - p0b, l2 = ea * ea + eb * eb;
                float t = l2 > 1e-9f ? Math.Max(0f, Math.Min(1f, ((a - p0a) * ea + (b - p0b) * eb) / l2)) : 0f;
                float qa = p0a + t * ea - a, qb = p0b + t * eb - b;
                best = Math.Min(best, qa * qa + qb * qb);
                if (c0 * b - s0 * a >= 0 && c1 * b - s1 * a < 0) inside = ea * (b - p0b) - eb * (a - p0a) >= 0;
            }
            float gap = (float)Math.Sqrt(best);
            return inside ? gap : -gap;
        }


        public bool HoldsBox(float minX, float minZ, float maxX, float maxZ, bool outline = true)
        {
            float fx = Math.Max(minX, Math.Min(X, maxX)), fz = Math.Max(minZ, Math.Min(Z, maxZ));
            return (fx - X) * (fx - X) + (fz - Z) * (fz - Z) < Radius * Radius && (!outline || Inside(fx, fz, 0));
        }

        public override bool AtNode(float x, float z)
        {
            if (x == X && z == Z) return true;
            for (int k = 0; k + 2 < Nodes.Length; k += 3)
                if (x == Nodes[k] && z == Nodes[k + 1]) return true;
            return false;
        }

        public override float SquareGap(float x, float z)
        {
            float best = float.MaxValue;
            if (SquareM > 0) best = (float)Math.Sqrt((x - X) * (x - X) + (z - Z) * (z - Z)) - SquareM;
            for (int k = 0; k + 2 < Nodes.Length; k += 3)
            {
                float dx = x - Nodes[k], dz = z - Nodes[k + 1];
                best = Math.Min(best, (float)Math.Sqrt(dx * dx + dz * dz) - Nodes[k + 2]);
            }
            return best;
        }

        public override float GateGap(float x, float z)
        {
            float best = float.MaxValue;
            for (int s = -1; s <= 1; s += 2)
            {
                float ax = X + s * Ux * LaneM, az = Z + s * Uz * LaneM, dx = s * Ux * (Radius - LaneM), dz = s * Uz * (Radius - LaneM), l2 = dx * dx + dz * dz;
                float t = l2 > 1e-9f ? Math.Max(0f, Math.Min(1f, ((x - ax) * dx + (z - az) * dz) / l2)) : 0f;
                float px = ax + t * dx - x, pz = az + t * dz - z;
                best = Math.Min(best, px * px + pz * pz);
            }
            return (float)Math.Sqrt(best);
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

        public bool Frames(float x, float z, float r)
        {
            for (int k = 0; k + 3 < Lanes.Length; k += 4)
                for (int e = 0; e < 4; e += 2)
                {
                    float ax = Lanes[k + e], az = Lanes[k + e + 1], bx = Lanes[k + 2 - e], bz = Lanes[k + 3 - e], dx = bx - ax, dz = bz - az, l = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (l < ObjectField.TownFrameLegM) continue;
                    float ahead = ((x - bx) * dx + (z - bz) * dz) / l, side = Math.Abs((x - bx) * dz - (z - bz) * dx) / l;
                    if (ahead > 0 && side < r + ObjectField.TownFrameTan * (ahead + l)) return true;
                }
            return false;
        }

        public bool StraightLanes()
        {
            for (int k = 0; k + 3 < Lanes.Length; k += 4)
                for (int e = 0; e < 4; e += 2)
                {
                    float dx = Lanes[k + e] - X, dz = Lanes[k + e + 1] - Z;
                    if (Math.Abs(dx * Uz - dz * Ux) > 0.5f) return false;
                }
            return true;
        }
    }

    public sealed partial class ObjectField
    {
        public const int TownTries = 256, TownRing = 8, TownMinMembers = 3, TownSpots = 8;
        public const float TownBendM = 0.12f, TownBendSpanM = 0.12f, TownKneeM = 0.55f, TownBranchM = 0.75f, TownForkAtM = 0.35f, TownForkM = 0.6f, TownPlazaLaneM = 0.6f, TownLaneSlack = 0.05f, TownNodeM = 0.7f;
        public const float TownEyeM = 1.7f, TownProminenceM = 15f, TownLandmarkSightM = 15f, TownLandmarkStepM = 2f, TownLandmarkEdgeM = 0.5f, TownLandmarkCentreM = 12f, TownLandmarkRiseW = 2f, TownFrameM = 1f, TownFrameTan = 0.1f, TownFrameLegM = 12f;
        public const int TownLandmarkRadii = 7, TownLandmarkInnerRadii = 3, TownSightSteps = 8;
        public const float TownSpaceM = 400f;
        public const float TownSideM = 0.4f, TownLampEdgeM = 0.1f, TownLampSpaceM = 4f;
        public const float TownMineM = 2000f, TownWindM = 0.15f;
        public const int TownWindLegs = 4, TownWindWidths = 4;
        public const int TownMineQ = 1;
        public const float TownFertileMin = 0.55f, TownHoldMin = 0.5f;
        static readonly int[] TownTurns = { 0, 4, 2, 6 };
        public const int TownWallTier = 3, TownClipSteps = 32;
        public const float FootClearM = 2f, FootSampleM = 1f, WellPullM = 2f;
        public const float TownOutlineStepM = 2f, TownOutlineRelief = 0.5f, TownOutlineGrade = 0.5f;
        public const float TownHugM = 2f, TownHugTierM = 1f, TownHugStepM = 2f, TownHugReachM = 10f, TownHugCos = 1.0196f, TownHugTan = 0.41421356f;
        public const int TownHugPasses = 2, TownHugFits = 16;
        public const float TownRiverM = 250f, TownCoastM = 600f, HarbourShoreM = 200f, TownFlatM = 12f, TownFlatRingM = 150f, TownHubM = 6000f, TownGradeM = 10f, TownGrade = 0.03f;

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
                    ulong root = Rng.Stream(w.Config.Seed, "towns").NextU64(), laneRoot = Rng.Stream(w.Config.Seed, "town-lanes").NextU64();
                    var hub = new int[marks.Count];
                    var order = new List<(int q, int k)>();
                    for (int k = 0; k < marks.Count; k++)
                    {
                        int near = 0;
                        for (int j = 0; j < marks.Count; j++)
                        {
                            float dx = (marks[j].X - marks[k].X) * cm, dz = (marks[j].Y - marks[k].Y) * cm;
                            if (j != k && dx * dx + dz * dz < TownHubM * TownHubM) near++;
                        }
                        hub[k] = near >= 2 ? 1 : 0;
                        order.Add((SiteQuality(marks[k].X * cm, marks[k].Y * cm) + hub[k], k));
                    }
                    order.Sort((a, b) => a.q != b.q ? b.q.CompareTo(a.q) : a.k.CompareTo(b.k));
                    var tiers = new List<int>();
                    for (int ti = 0; ti < lib.Towns.Count; ti++) tiers.Add(ti);
                    tiers.Sort((a, b) => lib.Towns[a].Tier != lib.Towns[b].Tier ? lib.Towns[b].Tier.CompareTo(lib.Towns[a].Tier) : a.CompareTo(b));
                    var used = new int[lib.Towns.Count];
                    foreach (var (_, k) in order)
                    {
                        TownPlan Sited(float slope) => PlanTown(k, marks[k].X * cm, marks[k].Y * cm, hub[k], marks.Count, tiers, used, new Rng(Rng.Mix(root ^ ((ulong)(k + 1) * 0x9E3779B97F4A7C15UL))), new Rng(Rng.Mix(laneRoot ^ ((ulong)(k + 1) * 0x9E3779B97F4A7C15UL))), plans, slope);
                        Fallbacks.Enter("towns/site");
                        float slope = TerraceSlope(k);
                        var plan = Sited(slope);
                        if (plan == null && slope > 0f) plan = Sited(0f);
                        Fallbacks.Leave("towns/site");
                        if (plan == null) continue;
                        EmptyQuarters(plan);
                        SiteQuality(plan.X, plan.Z, hub[k], out plan.Resource, out plan.MineX, out plan.MineZ);
                        Fallbacks.Enter("towns/districts");
                        TownDistricts(plan);
                        Fallbacks.Leave("towns/districts");
                        Fallbacks.Enter("towns/works");
                        TownWorks(plan, plans);
                        Fallbacks.Leave("towns/works");
                        Fallbacks.Enter("towns/gardens");
                        TownGardens(plan);
                        Fallbacks.Leave("towns/gardens");
                        Fallbacks.Enter("towns/anchors");
                        TownAnchors.Assign(plan, lib);
                        Fallbacks.Leave("towns/anchors");
                        plans.Add(plan);
                    }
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

        public const float PadMinM = 0.08f, PadCapM = 1.5f, PadBatterM = 1.5f, PadApronM = 0.4f, PadWallM = 0.3f, PadRoadM = 0.3f, PadClearM = 0.2f, PadProbeM = 0.25f;
        public const float WallRimM = 0.25f;

        public bool IsHouse(int def) => lib.Objects[def].Parts.Count > 0 && lib.Objects[def].Parts[0].Shape is ObjectPart.House or ObjectPart.RowHouse;

        public bool Plotted(int def) => lib.Objects[def].Parts.Count > 0 && lib.Objects[def].Parts[0].Shape is ObjectPart.House or ObjectPart.RowHouse or ObjectPart.TownBuilding or ObjectPart.TownLandmark;

        public bool OnPad(int def) => Plotted(def) || IsGoods(def) || def == TollDef();

        bool SeatPlot(in ObjectInstance o, out FeatureEdit plot, bool always = false, PlotHost plan = null) => SeatPlot(o, out plot, out _, always, plan);

        bool SeatPlot(ObjectInstance o, out FeatureEdit plot, out PlotFit fit, bool always = false, PlotHost plan = null)
        {
            plot = default;
            fit = default;
            var seat = seats[o.Def];
            if (seat == null) return false;
            RowRange(plan, o, out fit.Lo, out fit.Hi);
            if (!always && fit.Hi - fit.Lo <= PadMinM) return false;
            if (!RectUnder(o, RowBox(plan, o), PadApronM, out plot)) return false;
            PlotRange(plan, plot, o, out fit.Least, out fit.Most);
            plot.Ay = plot.By = Math.Max(fit.Hi - PadCapM, Math.Min(fit.Lo + PadCapM, Math.Max(fit.Least, Math.Min(fit.Most, 0.5f * (fit.Lo + fit.Hi)))));
            return true;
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
            foreach (var (x, z) in PadRim(plot))
            {
                float d = lanes == null ? RoadSide(x, z, out _, out _) : lanes.LaneGap(x, z, out _, out _);
                if (d != float.MaxValue) plot.T = Math.Min(plot.T, d - clear);
            }
            if (plot.T < PadWallM) return false;
            int work = PadWork(plot, (x, z) => GroundAt(detail, cm, x, z));
            plot.F = ((int)plot.F & (FeatureEdit.PadTilled | FeatureEdit.PadBank)) | (work > 0 ? work | style << 8 : 0);
            plot.D = EdgeSoil(plot);
            return Features.Pad(w, detail, plot, PadCapM, others, pads);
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

        public bool IsTownWall(int def) => townWall != null && (Array.IndexOf(townWall, def) >= 0 || Array.IndexOf(townFence, def) >= 0);

        static int TownNeed(TownDef t)
        {
            int need = 0;
            foreach (var st in t.Sites) need += st.Min;
            return Math.Max(TownMinMembers, need);
        }

        public int Housed(TownPlan p)
        {
            int n = 0;
            foreach (var m in p.Members) if (!IsTownWall(m.Def)) n++;
            int mark = LandmarkDef(lib.Towns[p.Town]);
            foreach (var o in p.Works) if (o.Def == mark) n++;
            return n;
        }

        bool CentreMet(TownPlan p)
        {
            foreach (var s in lib.Towns[p.Town].Sites)
            {
                if (s.Place != TownSite.Centre || s.Min <= 0) continue;
                int d = lib.Objects.FindIndex(o => o.Id == s.ObjectId), have = 0;
                foreach (var m in p.Members) if (m.Def == d) have++;
                if (have < s.Min) return false;
            }
            return true;
        }

        int Buildings(TownPlan p, out int n)
        {
            int extra = 0;
            n = 0;
            foreach (var m in p.Members)
                if (Array.IndexOf(townSites[p.Town], m.Def) >= 0) n++;
                else if (!IsTownWall(m.Def)) extra++;
            return n + Math.Min(n, extra);
        }

        public float TownWallHalf(int def, float size) => 0.5f * Structures.WallBase * size * lib.Objects[def].Parts[0].ScaleZ;

        void InitTowns()
        {
            townMember = new bool[lib.Objects.Count];
            townGoods = new bool[lib.Objects.Count];
            townWall = new int[lib.Towns.Count];
            townFence = new int[lib.Towns.Count];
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
                townFence[ti] = string.IsNullOrEmpty(t.Fence) ? -1 : lib.Objects.FindIndex(o => o.Id == t.Fence);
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

        public static float TownRadius(TownDef t) => Math.Max(t.PlazaM, t.LaneM) + 0.5f * t.LaneWidthM + t.SetbackM + t.YardM;

        static float TownExtent(TownDef t) => TownRadius(t) + (t.GateM > 0 && !string.IsNullOrEmpty(t.Wall) ? t.WallGapM + t.WallOutM : 0) + (t.FieldsMax > 0 ? t.FieldM : 0);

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

        TownPlan PlanTown(int landmark, float lx, float lz, int hub, int count, List<int> tiers, int[] used, Rng rng, Rng lanes, List<TownPlan> placed, float slope)
        {
            bool bent = false;
            foreach (var p in placed) bent |= p.Layout != TownPlan.Straight;
            uint draw = lanes.NextU32();
            int free = bent ? (int)(draw % (uint)TownPlan.Layouts) : 1 + (int)(draw % (uint)(TownPlan.Layouts - 1));
            var offsets = new List<(float x, float z)>();
            for (int k = 0; k <= TownTries; k++)
            {
                float ox = rng.Range(-1f, 1f), oz = rng.Range(-1f, 1f);
                if (k > 0 && ox * ox + oz * oz > 1) continue;
                offsets.Add(k == 0 ? (0f, 0f) : (ox, oz));
            }
            var quality = new Dictionary<int, int>();
            foreach (int ti in tiers)
            {
                var t = lib.Towns[ti];
                if (used[ti] >= Math.Max(1, (int)Math.Round(t.Share * count))) continue;
                float radius = TownExtent(t);
                int need = TownNeed(t), floor = 0;
                foreach (var lower in lib.Towns) if (lower.Tier < t.Tier) floor = Math.Max(floor, TownNeed(lower));
                int least = 0, most = int.MaxValue;
                foreach (var p in placed)
                {
                    if (p.Tier < t.Tier) least = Math.Max(least, Housed(p));
                    if (p.Tier > t.Tier) most = Math.Min(most, Housed(p));
                }
                bool Fits(TownPlan plan)
                {
                    int housed = Housed(plan);
                    return Buildings(plan, out int sited) >= need && sited >= floor && housed >= least && housed <= most && CentreMet(plan);
                }
                int layout = t.Layouts.Count > 0 ? t.Layouts[(int)(draw % (uint)t.Layouts.Count)] : free;
                var at = new List<(float x, float z)>();
                foreach (var o in offsets) at.Add((lx + o.x * t.SeekM, lz + o.z * t.SeekM));
                foreach (var (sx, sz, sr, _) in Wells())
                {
                    float dx = lx - sx, dz = lz - sz, reach = sr + TownCoreM(t) + 2 * FootClearM;
                    if (dx * dx + dz * dz > t.SeekM * t.SeekM || reach >= radius) continue;
                    for (int k = 0; k < TownRing; k++)
                    {
                        FanDir(k, 0.70710678f, out float ux, out float uz);
                        at.Add((sx + ux * reach, sz + uz * reach));
                    }
                }
                var spots = new List<(float score, int k)>();
                for (int k = 0; k < at.Count; k++)
                {
                    float score = TownScore(t, at[k].x, at[k].z, radius, placed, slope);
                    if (score < float.MaxValue) spots.Add((k >= offsets.Count ? score - WellPullM : score, k));
                }
                Fallbacks.Add(Fallbacks.TownScored, at.Count);
                spots.Sort((a, b) => a.score != b.score ? a.score.CompareTo(b.score) : a.k.CompareTo(b.k));
                TownPlan best = null;
                int tried = 0;
                for (int j = 0; j < spots.Count && best == null && tried < TownSpots; j++)
                {
                    int k = spots[j].k;
                    float x = at[k].x, z = at[k].z;
                    if (t.Quality > 0)
                    {
                        int q = k < offsets.Count && quality.TryGetValue(k, out int seen) ? seen : SiteQuality(x, z) + hub;
                        if (k < offsets.Count) quality[k] = q;
                        if (q < t.Quality) continue;
                    }
                    tried++;
                    var plan = LayTown(ti, t, landmark, layout, x, z, radius, hub, rng, lanes, 0);
                    if (plan == null) continue;
                    if (Fits(plan) && Fits(Settle(plan))) best = plan;
                }
                Fallbacks.Add(Fallbacks.TownLaid, tried);
                Fallbacks.Add(Fallbacks.TownSpots, best == null && tried >= TownSpots);
                Fallbacks.Add(Fallbacks.TownTries, best == null && tried < TownSpots);
                if (best == null) continue;
                float px = best.X, pz = best.Z;
                best = Rowed(best, draw => { var rows = LayTown(ti, t, landmark, layout, px, pz, radius, hub, rng, lanes, draw); return rows != null && Fits(rows) ? Settle(rows) : rows; }, Fits);
                used[ti]++;
                return best;
            }
            return null;
        }

        TownPlan Settle(TownPlan p)
        {
            StyleTown(p);
            Quarters(p);
            SiteRoles(p);
            p.Plots = BuildingPlots(p);
            p.AllPlotted = !DropUnplotted(p, p.Plots);
            return p;
        }

        void Orient(float bx, float bz, float reach, ref float ux, ref float uz)
        {
            float dx = 0, dz = 0, best = float.MaxValue;
            for (int p = 0; p < Rivers.Count; p++)
            {
                float d = Rivers.Distance(p, bx, bz) - Rivers.Half[p];
                if (d < reach && d < best) { best = d; dx = Rivers.Bx[p] - Rivers.Ax[p]; dz = Rivers.Bz[p] - Rivers.Az[p]; }
            }
            if (best == float.MaxValue)
            {
                float gx = GroundAt(detail, cm, bx + TownGradeM, bz) - GroundAt(detail, cm, bx - TownGradeM, bz);
                float gz = GroundAt(detail, cm, bx, bz + TownGradeM) - GroundAt(detail, cm, bx, bz - TownGradeM);
                if (gx * gx + gz * gz < 4 * TownGradeM * TownGradeM * TownGrade * TownGrade) return;
                dx = -gz; dz = gx;
            }
            float l = (float)Math.Sqrt(dx * dx + dz * dz);
            if (l < 1e-6f) return;
            dx /= l; dz /= l;
            if (dx * ux + dz * uz < 0) { dx = -dx; dz = -dz; }
            ux = dx; uz = dz;
        }

        static float[] SideLanes(float[] lanes, TownDef t, float bx, float bz, Rng rng)
        {
            if (t.SideLanes <= 0) return lanes;
            var s = new List<float>(lanes);
            for (int i = 0; i < t.SideLanes; i++)
            {
                var starts = new List<int>();
                for (int k = 0; k + 3 < s.Count; k += 4) if (s[k] == bx && s[k + 1] == bz) starts.Add(k);
                if (starts.Count == 0) break;
                int g = starts[(int)(rng.NextU32() % (uint)starts.Count)];
                float a = rng.NextU32() % 2 == 0 ? rng.Range(0.45f, 0.55f) : rng.Range(0.7f, 0.8f), side = rng.NextU32() % 2 == 0 ? 1f : -1f;
                float ax = s[g], az = s[g + 1], cx = s[g + 2], cz = s[g + 3], dx = cx - ax, dz = cz - az, l = (float)Math.Sqrt(dx * dx + dz * dz);
                if (l < 1e-3f) continue;
                float mx = ax + dx * a, mz = az + dz * a, reach = TownSideM * t.LaneM, px = -dz / l * side, pz = dx / l * side;
                bool Blocked() => CrossesAny(new[] { mx, mz, mx + px * reach, mz + pz * reach }, null, s.ToArray(), 0);
                if (Blocked())
                {
                    px = -px; pz = -pz;
                    if (Blocked()) continue;
                }
                s.RemoveRange(g, 4);
                s.InsertRange(g, new[] { ax, az, mx, mz, mx, mz, mx + px * reach, mz + pz * reach, mx, mz, cx, cz });
            }
            return s.ToArray();
        }

        public static bool LegsCross(float ax, float az, float bx, float bz, float cx, float cz, float dx, float dz, out float x, out float z)
        {
            x = z = 0;
            float rx = bx - ax, rz = bz - az, sx = dx - cx, sz = dz - cz, den = rx * sz - rz * sx;
            if (Math.Abs(den) < 1e-6f) return false;
            float qx = cx - ax, qz = cz - az, t = (qx * sz - qz * sx) / den, u = (qx * rz - qz * rx) / den;
            const float end = 0.02f;
            if (t <= end || t >= 1 - end || u <= end || u >= 1 - end) return false;
            x = ax + t * rx; z = az + t * rz;
            return true;
        }

        static bool CrossesAny(float[] pts, List<float> wound, float[] lanes, int from)
        {
            for (int i = 0; i + 3 < pts.Length; i += 2)
            {
                float ax = pts[i], az = pts[i + 1], bx = pts[i + 2], bz = pts[i + 3];
                bool Hit(float cx, float cz, float dx, float dz)
                {
                    if ((cx == ax && cz == az) || (cx == bx && cz == bz) || (dx == ax && dz == az) || (dx == bx && dz == bz)) return false;
                    return LegsCross(ax, az, bx, bz, cx, cz, dx, dz, out _, out _);
                }
                if (wound != null)
                    for (int k = 0; k + 3 < wound.Count; k += 4) if (Hit(wound[k], wound[k + 1], wound[k + 2], wound[k + 3])) return true;
                for (int k = wound == null ? 0 : from; k + 3 < lanes.Length; k += 4)
                    if (k != from - 4 && Hit(lanes[k], lanes[k + 1], lanes[k + 2], lanes[k + 3])) return true;
            }
            return false;
        }

        float[] Wind(float[] lanes, float bx, float bz)
        {
            List<float> s = null;
            for (int k = 0; k + 3 < lanes.Length; k += 4)
            {
                var path = WindLane(lanes[k], lanes[k + 1], lanes[k + 2], lanes[k + 3], bx, bz, s, lanes, k + 4);
                if (path == null) { s?.AddRange(new[] { lanes[k], lanes[k + 1], lanes[k + 2], lanes[k + 3] }); continue; }
                if (s == null) { s = new List<float>(); for (int i = 0; i < k; i++) s.Add(lanes[i]); }
                for (int i = 0; i + 3 < path.Length; i += 2) { s.Add(path[i]); s.Add(path[i + 1]); s.Add(path[i + 2]); s.Add(path[i + 3]); }
            }
            return s == null ? lanes : s.ToArray();
        }

        float[] WindLane(float ax, float az, float cx, float cz, float bx, float bz, List<float> wound, float[] lanes, int from)
        {
            float dx = cx - ax, dz = cz - az, len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len < 2 * LaneStepM) return null;
            float best = LaneSteepM(ax, az, cx, cz), bestLen = len;
            if (best <= 0) return null;
            float nx = -dz / len, nz = dx / len, far2 = Math.Max((ax - bx) * (ax - bx) + (az - bz) * (az - bz), (cx - bx) * (cx - bx) + (cz - bz) * (cz - bz));
            float[] pick = null;
            for (int legs = 2; legs <= TownWindLegs; legs++)
                for (int wi = 1; wi <= TownWindWidths; wi++)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var pts = new float[2 * (legs + 1)];
                        pts[0] = ax; pts[1] = az; pts[2 * legs] = cx; pts[2 * legs + 1] = cz;
                        bool inside = true;
                        for (int i = 1; i < legs && inside; i++)
                        {
                            float off = (i % 2 == 1 ? side : -side) * wi * TownWindM * len, f = (float)i / legs;
                            float qx = ax + dx * f + nx * off, qz = az + dz * f + nz * off;
                            inside = (qx - bx) * (qx - bx) + (qz - bz) * (qz - bz) <= far2;
                            pts[2 * i] = qx; pts[2 * i + 1] = qz;
                        }
                        if (!inside || CrossesAny(pts, wound, lanes, from)) continue;
                        float steep = 0, walk = 0;
                        for (int i = 0; i < legs && steep <= best; i++)
                        {
                            steep += LaneSteepM(pts[2 * i], pts[2 * i + 1], pts[2 * i + 2], pts[2 * i + 3]);
                            float lx = pts[2 * i + 2] - pts[2 * i], lz = pts[2 * i + 3] - pts[2 * i + 1];
                            walk += (float)Math.Sqrt(lx * lx + lz * lz);
                        }
                        if (steep < best - 0.01f || (pick != null && Math.Abs(steep - best) <= 0.01f && walk < bestLen))
                        {
                            best = steep; bestLen = walk; pick = pts;
                        }
                    }
            return pick;
        }

        bool TryWall(TownPlan plan, int d, float x, float z, float size, float dx, float dz)
        {
            var t = lib.Towns[plan.Town];
            float rx = x - plan.X, rz = z - plan.Z, rd = (float)Math.Sqrt(rx * rx + rz * rz), over = rd + footprint[d] * size - plan.Radius + WallRimM;
            if (over > 0 && rd > over) { x -= rx / rd * over; z -= rz / rd * over; }
            float half = 0.5f * Structures.WallSpan * size, thick = TownWallHalf(d, size);
            float ax = x - dx * half, az = z - dz * half, bx = x + dx * half, bz = z + dz * half;
            foreach (var m in plan.Members)
                if (!IsTownWall(m.Def) && (float)Math.Sqrt(PointSegment2(m.X, m.Z, ax, az, bx, bz)) < footprint[m.Def] * m.Size + thick + t.GapM) return false;
            float clear = 0.5f * plan.LaneWidthM + t.SetbackM + thick;
            for (int k = 0; k <= 4; k++)
            {
                float sx = ax + (bx - ax) * 0.25f * k, sz = az + (bz - az) * 0.25f * k;
                if (plan.LaneGap(sx, sz, out _, out _) < clear || plan.GateGap(sx, sz) < RoadHalfM + thick + t.GapM || !OffTerraces(plan, sx, sz, thick)) return false;
            }
            Facing(-dz, dx, out float qa, out float qb);
            if (!Accept(d, x, z, size, qa, qb, out var o, town: true)) return false;
            int per = Math.Max(1, lib.Objects[d].Variants / Structures.Styles);
            o.Variant = TownStyle(plan) + Structures.Styles * (int)(Rng.Mix(key[d] ^ ((ulong)(uint)(int)Math.Floor(x * 4) << 32) ^ (uint)(int)Math.Floor(z * 4)) % (ulong)per);
            plan.Members.Add(o);
            return true;
        }

        void Snug(TownPlan plan)
        {
            float reach = plan.SquareM;
            var gaps = new float[plan.Members.Count];
            for (int i = 0; i < plan.Members.Count; i++)
            {
                var m = plan.Members[i];
                gaps[i] = plan.LaneGap(m.X, m.Z, out float qx, out float qz);
                var parts = lib.Objects[m.Def].Parts;
                if ((m.X != plan.X || m.Z != plan.Z) && parts.Count > 0 && (parts[0].Shape == ObjectPart.House || parts[0].Shape == ObjectPart.TownBuilding))
                    reach = Math.Max(reach, (float)Math.Sqrt((qx - plan.X) * (qx - plan.X) + (qz - plan.Z) * (qz - plan.Z)));
            }
            var whole = plan.Lanes;
            float laneM = Math.Min(plan.LaneM, reach);
            float reach2 = reach * reach;
            var clipped = new List<float>(ClipLanes(whole, plan.X, plan.Z, (x, z) => (x - plan.X) * (x - plan.X) + (z - plan.Z) * (z - plan.Z) <= reach2));
            for (int s = -1; s <= 1; s += 2)
            {
                float ex = plan.X + s * plan.Ux * laneM, ez = plan.Z + s * plan.Uz * laneM, best = float.MaxValue, px = ex, pz = ez;
                plan.Lanes = clipped.ToArray();
                if (plan.LaneGap(ex, ez, out _, out _) <= 0.005f) continue;
                for (int k = 2; k + 1 < clipped.Count; k += 4)
                {
                    float d2 = (clipped[k] - ex) * (clipped[k] - ex) + (clipped[k + 1] - ez) * (clipped[k + 1] - ez);
                    if (d2 < best) { best = d2; px = clipped[k]; pz = clipped[k + 1]; }
                }
                clipped.Add(px); clipped.Add(pz); clipped.Add(ex); clipped.Add(ez);
            }
            plan.Lanes = clipped.ToArray();
            bool kept = true;
            for (int i = 0; i < plan.Members.Count && kept; i++)
            {
                var m = plan.Members[i];
                float gap = plan.LaneGap(m.X, m.Z, out float lx, out float lz);
                if (gap < gaps[i] - 0.001f) kept = false;
                var parts = lib.Objects[m.Def].Parts;
                if ((m.X != plan.X || m.Z != plan.Z) && parts.Count > 0 && (parts[0].Shape == ObjectPart.House || parts[0].Shape == ObjectPart.TownBuilding))
                {
                    float fx = 2 * (m.Qx * m.Qz + m.Qw * m.Qy), fz = 1 - 2 * (m.Qx * m.Qx + m.Qy * m.Qy);
                    if (fx * (lx - m.X) + fz * (lz - m.Z) < 0.9f * gap) kept = false;
                }
            }
            if (kept) plan.LaneM = laneM;
            else plan.Lanes = whole;
        }

        static float[] Junctions(TownPlan plan)
        {
            var nodes = new List<float>();
            if (plan.SquareM <= 0) return nodes.ToArray();
            float r = TownNodeM * plan.SquareM, l = plan.Lanes.Length;
            for (int k = 0; k + 1 < l; k += 2)
            {
                float x = plan.Lanes[k], z = plan.Lanes[k + 1], near = plan.PlazaM + r;
                if ((x - plan.X) * (x - plan.X) + (z - plan.Z) * (z - plan.Z) < near * near || !plan.Inside(x, z, r)) continue;
                int ends = 0;
                for (int e = 0; e + 1 < l; e += 2) if (plan.Lanes[e] == x && plan.Lanes[e + 1] == z) ends++;
                bool clear = ends >= 3;
                for (int n = 0; n + 2 < nodes.Count && clear; n += 3)
                    clear = (x - nodes[n]) * (x - nodes[n]) + (z - nodes[n + 1]) * (z - nodes[n + 1]) >= 4 * r * r;
                if (clear) { nodes.Add(x); nodes.Add(z); nodes.Add(r); }
            }
            return nodes.ToArray();
        }

        void NodeFeatures(TownPlan plan, TownDef t)
        {
            var now = Junctions(plan);
            var kept = new List<float>();
            for (int k = 0; k + 2 < plan.Nodes.Length; k += 3)
                for (int n = 0; n + 2 < now.Length; n += 3)
                    if (now[n] == plan.Nodes[k] && now[n + 1] == plan.Nodes[k + 1]) { kept.Add(now[n]); kept.Add(now[n + 1]); kept.Add(now[n + 2]); break; }
            plan.Nodes = kept.ToArray();
            var kit = new List<int>();
            foreach (var s in t.Sites)
                if (s.Place == TownSite.Centre || s.Place == TownSite.Square) kit.Add(lib.Objects.FindIndex(o => o.Id == s.ObjectId));
            for (int k = 0; k + 2 < plan.Nodes.Length && kit.Count > 0; k += 3)
            {
                float x = plan.Nodes[k], z = plan.Nodes[k + 1];
                ulong h = Rng.Mix(w.Config.Seed ^ ((ulong)(uint)(int)Math.Floor(x * 4) << 32) ^ (uint)(int)Math.Floor(z * 4));
                int pick = (int)(h % (ulong)(kit.Count + 1));
                if (pick == kit.Count || kit[pick] < 0) continue;
                var pl = lib.Objects[kit[pick]].Placement;
                if (NearLaneTip(plan, x, z, footprint[kit[pick]] * pl.SizeMinM + RoadHalfM)) continue;
                Facing(plan.Ux, plan.Uz, out float qa, out float qb);
                TryMember(plan, kit[pick], x, z, pl.SizeMinM, qa, qb);
            }
        }

        static bool NearLaneTip(TownPlan plan, float x, float z, float reach)
        {
            var l = plan.Lanes;
            for (int k = 0; k + 1 < l.Length; k += 2)
            {
                float ex = l[k], ez = l[k + 1];
                if ((ex - x) * (ex - x) + (ez - z) * (ez - z) >= reach * reach || (ex == plan.X && ez == plan.Z)) continue;
                int ends = 0;
                for (int e = 0; e + 1 < l.Length; e += 2) if (l[e] == ex && l[e + 1] == ez) ends++;
                if (ends == 1) return true;
            }
            return false;
        }

        static float[] ClipLanes(float[] l, float cx, float cz, Func<float, float, bool> inside)
        {
            var s = new List<float>();
            bool Joined(float x, float z)
            {
                if (x == cx && z == cz) return true;
                for (int k = 0; k + 3 < s.Count; k += 4)
                    if ((s[k] == x && s[k + 1] == z) || (s[k + 2] == x && s[k + 3] == z)) return true;
                return false;
            }
            for (int k = 0; k + 3 < l.Length; k += 4)
            {
                float ax = l[k], az = l[k + 1], bx = l[k + 2], bz = l[k + 3], dx = bx - ax, dz = bz - az;
                if (!inside(ax, az) || !Joined(ax, az)) continue;
                float lo = 0, hi = 1;
                bool cut = false;
                for (int q = 1; q <= TownClipSteps && !cut; q++)
                {
                    float t = (float)q / TownClipSteps;
                    if (inside(ax + dx * t, az + dz * t)) lo = t;
                    else { hi = t; cut = true; }
                }
                if (cut)
                {
                    for (int it = 0; it < 30; it++)
                    {
                        float t = 0.5f * (lo + hi);
                        if (inside(ax + dx * t, az + dz * t)) lo = t; else hi = t;
                    }
                    if (lo * lo * (dx * dx + dz * dz) < 1e-6f) continue;
                    bx = ax + dx * lo; bz = az + dz * lo;
                }
                s.Add(ax); s.Add(az); s.Add(bx); s.Add(bz);
            }
            return s.ToArray();
        }

        bool Outline(TownPlan plan, TownDef t)
        {
            int rays = TownPlan.Rays;
            var edge = new float[rays];
            float r = plan.Radius, y0 = GroundAt(detail, cm, plan.X, plan.Z);
            int steps = Math.Max(1, (int)Math.Ceiling(r / TownOutlineStepM));
            float stepM = r / steps, inner = Math.Max(plan.PlazaM, plan.SquareM) + plan.LaneWidthM, relief = TownOutlineRelief * t.ReliefM, grade = TownOutlineGrade * stepM;
            var near = new List<int>();
            for (int p = 0; p < Rivers.Count; p++)
                if (Rivers.Distance(p, plan.X, plan.Z) < r + 2 * Rivers.Half[p] + BankReachM + RiverClearM) near.Add(p);
            plan.Stops = 0;
            for (int k = 0; k < rays; k++)
            {
                float good = 0, prev = y0;
                edge[k] = r;
                for (int q = 1; q <= steps; q++)
                {
                    plan.Ray(k, q * stepM, out float x, out float z);
                    bool stop = x < 0 || z < 0 || x >= worldM || z >= worldM;
                    if (!stop) { int i = Cell(z) * n + Cell(x); stop = w.Sea[i] || w.Water.Lake(i) >= 0; }
                    float g = stop ? y0 : GroundAt(detail, cm, x, z);
                    if (!stop) stop = Math.Abs(g - y0) > relief || Math.Abs(g - prev) > grade;
                    foreach (int p in near)
                    {
                        if (stop) break;
                        float d = Rivers.Distance(p, x, z);
                        stop = d < Rivers.Half[p] + RiverClearM || (d < 2 * Rivers.Half[p] + BankReachM && g < Rivers.Surface[p] + ShoreClearM);
                    }
                    if (stop) { edge[k] = good; plan.Stops |= 1 << k; break; }
                    good = q * stepM; prev = g;
                }
            }
            foreach (var (sx, sz, keep) in OasisKeeps())
            {
                float dx = sx - plan.X, dz = sz - plan.Z, a = dx * plan.Ux + dz * plan.Uz, b = dz * plan.Ux - dx * plan.Uz;
                if (a * a + b * b >= (r + keep) * (r + keep)) continue;
                float clear = (float)Math.Sqrt(a * a + b * b) - keep;
                for (int k = 0; k < rays; k++)
                {
                    if (!WedgeHits(k, a, b, keep) || edge[k] <= clear) continue;
                    edge[k] = Math.Max(0f, clear);
                    plan.Stops |= 1 << k;
                }
            }
            plan.Edge = edge;
            if (plan.Natural(0) || plan.Natural(TownPlan.Rays / 2)) return false;
            for (int k = 0; k < TownPlan.Rays; k++) if (plan.Natural(k) && edge[k] < inner) return false;
            float lane = 0.5f * plan.LaneWidthM;
            var feet = Feet(plan.X, plan.Z, plan.Radius);
            plan.Lanes = ClipLanes(plan.Lanes, plan.X, plan.Z, (x, z) => plan.InsideGap(x, z) >= lane && FeetGap(feet, x, z) >= lane + FootClearM && KeepGap(x, z) >= lane + FootClearM);
            for (int s = -1; s <= 1; s += 2)
                if (plan.LaneGap(plan.X + s * plan.Ux * plan.LaneM, plan.Z + s * plan.Uz * plan.LaneM, out _, out _) > 0.005f) return false;
            return true;
        }

        static bool WedgeHits(int k, float a, float b, float r)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                float c = Structures.Cos16(k + s), n = Structures.Sin16(k + s), along = Math.Max(0f, a * c + b * n), qa = a - along * c, qb = b - along * n;
                if (qa * qa + qb * qb < r * r) return true;
            }
            float c0 = Structures.Cos16(k - 1), s0 = Structures.Sin16(k - 1), c1 = Structures.Cos16(k + 1), s1 = Structures.Sin16(k + 1);
            return c0 * b - s0 * a >= 0 && c1 * b - s1 * a <= 0;
        }

        public List<(float x, float z, float r)> TownItems(TownPlan plan, float ringSlackM)
        {
            var items = new List<(float x, float z, float r)> { (plan.X, plan.Z, plan.PlazaM) };
            foreach (var (sx, sz, sr, oasis) in Wells())
                if (!oasis && (sx - plan.X) * (sx - plan.X) + (sz - plan.Z) * (sz - plan.Z) < plan.Radius * plan.Radius) items.Add((sx, sz, sr + FootClearM));
            foreach (var m in plan.Members)
                if (ringSlackM < 0 || !IsTownWall(m.Def) || Math.Abs(plan.InsideGap(m.X, m.Z)) > ringSlackM) items.Add((m.X, m.Z, footprint[m.Def] * m.Size));
            float side = 0.5f * plan.LaneWidthM + lib.Towns[plan.Town].SetbackM;
            for (int k = 0; k + 3 < plan.Lanes.Length; k += 4)
            {
                float ax = plan.Lanes[k], az = plan.Lanes[k + 1], dx = plan.Lanes[k + 2] - ax, dz = plan.Lanes[k + 3] - az;
                int count = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(dx * dx + dz * dz) / TownHugStepM));
                for (int q = 0; q <= count; q++) items.Add((ax + dx * q / count, az + dz * q / count, side));
            }
            return items;
        }

        void Hug(TownPlan plan, TownDef t, float margin)
        {
            int rays = TownPlan.Rays;
            var budget = plan.Edge;
            int stops = plan.Stops;
            var items = TownItems(plan, -1);
            var need = new float[rays];
            float inner = Math.Max(plan.PlazaM, plan.SquareM) + plan.LaneWidthM;
            for (int k = 0; k < rays; k++) need[k] = inner;
            foreach (var (x, z, r) in items)
            {
                float dx = x - plan.X, dz = z - plan.Z, a = dx * plan.Ux + dz * plan.Uz, b = dz * plan.Ux - dx * plan.Uz;
                for (int k = 0; k < rays; k++)
                {
                    float along = a * Structures.Cos16(k) + b * Structures.Sin16(k), across = Math.Abs(b * Structures.Cos16(k) - a * Structures.Sin16(k));
                    if (along > -r && across <= r + TownHugTan * Math.Max(0f, along)) need[k] = Math.Max(need[k], (Math.Max(0f, along) + r) * TownHugCos + margin);
                }
            }
            for (int pass = 0; pass < TownHugPasses; pass++)
            {
                var prev = (float[])need.Clone();
                for (int k = 0; k < rays; k++)
                    need[k] = Math.Max(prev[k], 0.5f * prev[k] + 0.25f * (prev[(k + 1) % rays] + prev[(k + rays - 1) % rays]));
            }
            var edge = new float[rays];
            plan.Stops = 0;
            for (int k = 0; k < rays; k++)
            {
                bool stop = (stops >> k & 1) != 0 && need[k] + t.WallOutM + Math.Max(margin, TownHugReachM) >= budget[k];
                edge[k] = stop ? budget[k] : Math.Min(need[k], budget[k]);
                if (stop) plan.Stops |= 1 << k;
            }
            plan.Edge = edge;
            for (int fit = 0; fit < TownHugFits; fit++)
            {
                bool moved = false;
                foreach (var (x, z, r) in items)
                {
                    float gap = plan.InsideGap(x, z);
                    if (gap >= r + margin) continue;
                    int k = plan.Sector(x, z);
                    for (int e = k; e <= k + 1; e++)
                    {
                        int j = e % rays;
                        float grown = Math.Min(budget[j], edge[j] + (r + margin - gap) * TownHugCos + 0.01f);
                        if (grown > edge[j]) { edge[j] = grown; moved = true; }
                    }
                }
                if (!moved) break;
            }
        }

        void OutlineWall(TownPlan plan, int d)
        {
            var t = lib.Towns[plan.Town];
            int rays = TownPlan.Rays;
            var closed = new bool[rays];
            var rad = new float[rays];
            for (int k = 0; k < rays; k++) { closed[k] = plan.Closed(k); rad[k] = plan.WallAt(k); }
            var pl = lib.Objects[d].Placement;
            float step = Structures.WallSpan - Structures.WallOverlap, longest = step * pl.SizeMaxM;
            for (int k = 0; k < rays; k++)
            {
                int k1 = (k + 1) % rays;
                if (closed[k] && closed[k1]) continue;
                plan.Ray(k, rad[k], out float ax, out float az);
                plan.Ray(k1, rad[k1], out float bx, out float bz);
                float dx = bx - ax, dz = bz - az, len = (float)Math.Sqrt(dx * dx + dz * dz);
                if (len < 1e-3f) continue;
                int count = Math.Max(1, (int)Math.Ceiling(len / longest));
                float size = len / (count * step);
                for (int i = 0; i < count; i++)
                {
                    float f = (i + 0.5f) / count;
                    TryWall(plan, d, ax + dx * f, az + dz * f, size, dx / len, dz / len);
                }
            }
        }

        void Paddocks(TownPlan plan, TownDef t, int d, Rng rng)
        {
            var pl = lib.Objects[d].Placement;
            var lanes = plan.Lanes;
            int want = t.FieldsMin + (int)(rng.NextU32() % (uint)(t.FieldsMax - t.FieldsMin + 1)), got = 0, segs = lanes.Length / 4;
            var boxes = new List<(float x, float z, float r)>();
            for (int tries = 0; tries < 6 * want && got < want && segs > 0; tries++)
            {
                int g = 4 * (int)(rng.NextU32() % (uint)segs);
                float a = rng.Range(0.3f, 0.8f), side = rng.NextU32() % 2 == 0 ? 1f : -1f, size = rng.Range(pl.SizeMinM, pl.SizeMaxM);
                float ax = lanes[g], az = lanes[g + 1], dx = lanes[g + 2] - ax, dz = lanes[g + 3] - az, l = (float)Math.Sqrt(dx * dx + dz * dz);
                if (l < 1e-3f) continue;
                dx /= l; dz /= l;
                float nx = -dz * side, nz = dx * side, len = (Structures.WallSpan - Structures.WallOverlap) * size, thick = TownWallHalf(d, size);
                float o1 = 0.5f * plan.LaneWidthM + t.SetbackM + t.FieldGapM, hu = 1.5f * len, hn = len;
                float cx = ax + dx * a * l + nx * (o1 + len), cz = az + dz * a * l + nz * (o1 + len), reach = (float)Math.Sqrt(hu * hu + hn * hn);
                bool ok = true;
                for (int su = -1; su <= 1 && ok; su += 2)
                    for (int sn = -1; sn <= 1 && ok; sn += 2)
                    {
                        float px = cx + dx * su * hu + nx * sn * hn, pz = cz + dz * su * hu + nz * sn * hn;
                        if (!plan.Inside(px, pz, footprint[d] * size)) ok = false;
                    }
                foreach (var m in plan.Members)
                {
                    if (!ok) break;
                    float rr = footprint[m.Def] * m.Size + t.GapM + thick, lu = (m.X - cx) * dx + (m.Z - cz) * dz, ln = (m.X - cx) * nx + (m.Z - cz) * nz;
                    if (Math.Abs(lu) < hu + rr && Math.Abs(ln) < hn + rr) ok = false;
                }
                foreach (var b in boxes)
                    if (ok && (b.x - cx) * (b.x - cx) + (b.z - cz) * (b.z - cz) < (b.r + reach + t.GapM) * (b.r + reach + t.GapM)) ok = false;
                if (!ok) continue;
                if (LevelField(plan, d, size, cx, cz, dx, dz, nx, nz, len, 3, 2))
                {
                    boxes.Add((cx, cz, reach));
                    got++;
                    continue;
                }
                if (!FenceField(plan, d, size, cx, cz, dx, dz, nx, nz, len, hu, 2)) continue;
                boxes.Add((cx, cz, reach));
                got++;
            }
            if (got < t.FieldsMin) HillFields(plan, d, t.FieldsMin - got);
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

        void StyleTown(TownPlan p)
        {
            int style = TownStyle(p);
            var roles = TownRoles(Rng.Stream((ulong)p.Landmark ^ w.Config.Seed, "town-roles"), p.Tier);
            var hr = Rng.Stream((ulong)p.Landmark ^ w.Config.Seed, "town-house-styles");
            int next = 0;
            uint used = 0;
            var done = new List<int>();
            var near = new List<int>();
            var dist = new List<float>();
            for (int i = 0; i < p.Members.Count; i++)
            {
                var o = p.Members[i];
                var shape = lib.Objects[o.Def].Parts[0].Shape;
                if (shape == ObjectPart.House)
                {
                    near.Clear();
                    dist.Clear();
                    foreach (int j in done)
                    {
                        float dx = p.Members[j].X - o.X, dz = p.Members[j].Z - o.Z, d = dx * dx + dz * dz;
                        int at = dist.Count;
                        while (at > 0 && dist[at - 1] > d) at--;
                        if (at >= 4) continue;
                        dist.Insert(at, d);
                        near.Insert(at, p.Members[j].Variant);
                        if (near.Count > 4) { near.RemoveAt(4); dist.RemoveAt(4); }
                    }
                    o.Variant = Structures.ChooseHouse(style, hr.NextU64(), used, near);
                    used = (used == (1u << Structures.StyledHouses) - 1 ? 0 : used) | 1u << o.Variant % Structures.StyledHouses;
                    done.Add(i);
                }
                else if (shape == ObjectPart.TownBuilding)
                {
                    int role = !Structures.RoleInTier(Structures.Smithy, p.Tier) ? roles[next % roles.Count] : next == 0 ? Structures.Smithy : roles[(next - 1) % roles.Count];
                    next++;
                    o.Variant = Structures.TownBuildingVariant(role, style);
                }
                else if (shape == ObjectPart.Inn && lib.Objects[o.Def].Variants == Structures.InnVariants) o.Variant = Structures.InnVariant(style, o.Variant);
                else if (shape == ObjectPart.TownLandmark) o.Variant = Structures.LandmarkVariant(Structures.LandmarkKindFor(p.Resource, p.Tier), style);
                else continue;
                p.Members[i] = o;
            }
        }

        public static float MarketReachM(TownDef t) => t.PlazaM + 0.5f * t.LaneWidthM + t.SetbackM + t.YardM;

        public bool InCraftQuarter(TownPlan p, float x, float z) => InQuarter(p, x, z, p.CraftFrom, p.CraftArc);

        public bool InHarbourQuarter(TownPlan p, float x, float z) => InQuarter(p, x, z, p.HarbourFrom, p.HarbourArc);

        bool InQuarter(TownPlan p, float x, float z, int from, int arc)
        {
            var t = lib.Towns[p.Town];
            float dx = x - p.X, dz = z - p.Z, d2 = dx * dx + dz * dz, near = MarketReachM(t), far = TownRadius(t);
            return TownPlan.InArc(p.Sector(x, z), from, arc) && d2 > near * near && d2 <= far * far;
        }

        static int QuarterArc(TownDef t, int role)
        {
            foreach (var d in t.Districts) if (d.Role == role) return Math.Min(d.Arc, TownPlan.Rays / 2);
            return 0;
        }

        void Quarters(TownPlan p)
        {
            var t = lib.Towns[p.Town];
            p.CraftArc = p.HarbourArc = 0;
            int craftArc = QuarterArc(t, TownDistrict.Craft), harbourArc = QuarterArc(t, TownDistrict.Harbour), mark = -1;
            if (craftArc <= 0 && harbourArc <= 0) return;
            float near = MarketReachM(t), far = TownRadius(t), mid = 0.5f * (near + far);
            var shops = new bool[TownPlan.Rays];
            var homes = new bool[TownPlan.Rays];
            foreach (var m in p.Members)
            {
                if (lib.Objects[m.Def].Parts.Count == 0) continue;
                int shape = lib.Objects[m.Def].Parts[0].Shape;
                float dx = m.X - p.X, dz = m.Z - p.Z, d2 = dx * dx + dz * dz;
                bool ring = d2 > near * near && d2 <= far * far;
                if (shape == ObjectPart.TownLandmark) mark = p.Sector(m.X, m.Z);
                else if (ring && shape == ObjectPart.TownBuilding) shops[p.Sector(m.X, m.Z)] = homes[p.Sector(m.X, m.Z)] = true;
                else if (ring && shape == ObjectPart.House) homes[p.Sector(m.X, m.Z)] = true;
            }
            var ground = new float[TownPlan.Rays];
            var score = new float[TownPlan.Rays];
            var open = new bool[TownPlan.Rays];
            var taken = new bool[TownPlan.Rays];
            bool[] wet = new bool[TownPlan.Rays];
            float lo = float.MaxValue, hi = float.MinValue;
            for (int k = 0; k < TownPlan.Rays; k++)
            {
                p.Ray(k, mid, out float ax, out float az);
                p.Ray(k + 1, mid, out float bx, out float bz);
                float x = 0.5f * (ax + bx), z = 0.5f * (az + bz);
                ground[k] = GroundAt(detail, cm, x, z);
                wet[k] = TownWater(x, z, t.WaterM) < t.WaterM;
                lo = Math.Min(lo, ground[k]); hi = Math.Max(hi, ground[k]);
                if (harbourArc <= 0) continue;
                p.Ray(k, far, out ax, out az);
                p.Ray(k + 1, far, out bx, out bz);
                float gap = HarbourGap(0.5f * (ax + bx), 0.5f * (az + bz), HarbourShoreM);
                open[k] = gap <= HarbourShoreM;
                score[k] = -gap;
            }
            if (harbourArc > 0)
            {
                int from = Wedge(harbourArc, score, open, homes);
                if (from >= 0)
                {
                    p.HarbourFrom = from;
                    p.HarbourArc = harbourArc;
                    for (int j = 0; j < harbourArc; j++) taken[(from + j) & (TownPlan.Rays - 1)] = true;
                }
            }
            if (craftArc <= 0) return;
            float relief = Math.Max(hi - lo, 1e-3f);
            for (int k = 0; k < TownPlan.Rays; k++)
            {
                open[k] = k != mark && !taken[k];
                score[k] = (wet[k] ? 1 : 0) - (ground[k] - lo) / relief;
            }
            int best = Wedge(craftArc, score, open, shops);
            if (best < 0) return;
            p.CraftFrom = best;
            p.CraftArc = craftArc;
        }

        void EmptyQuarters(TownPlan p)
        {
            bool craft = false, harbour = false;
            foreach (var m in p.Members)
            {
                int d = MemberDistrict(p, m);
                if (d < 0) continue;
                int role = lib.Towns[p.Town].Districts[d].Role;
                harbour |= role == TownDistrict.Harbour;
                craft |= role == TownDistrict.Craft;
            }
            if (!harbour) p.HarbourArc = 0;
            if (!craft) p.CraftArc = 0;
        }

        static int Wedge(int arc, float[] score, bool[] open, bool[] need)
        {
            float top = float.MinValue;
            int best = -1;
            for (int s = 0; s < TownPlan.Rays; s++)
            {
                bool any = false, shut = false;
                float sum = 0;
                for (int j = 0; j < arc; j++)
                {
                    int k = (s + j) & (TownPlan.Rays - 1);
                    any |= need[k];
                    shut |= !open[k];
                    sum += score[k];
                }
                if (any && !shut && sum > top) { top = sum; best = s; }
            }
            return best;
        }

        int DistrictAt(TownPlan p, float x, float z, int place)
        {
            var t = lib.Towns[p.Town];
            if (t.Districts.Count == 0) return -1;
            float dx = x - p.X, dz = z - p.Z, d = (float)Math.Sqrt(dx * dx + dz * dz);
            int want = d <= MarketReachM(t) ? TownDistrict.Market : d > TownRadius(t) ? TownDistrict.Farm : InHarbourQuarter(p, x, z) ? TownDistrict.Harbour : InCraftQuarter(p, x, z) ? TownDistrict.Craft : TownDistrict.Residential;
            int fit = -1;
            for (int k = 0; k < t.Districts.Count; k++)
            {
                var district = t.Districts[k];
                bool fits = place < 0 ? district.Role == want : district.Fits(place);
                if (!fits) continue;
                if (district.Role == want) return k;
                if (fit < 0) fit = k;
            }
            return fit >= 0 ? fit : place < 0 ? -1 : DistrictAt(p, x, z, -1);
        }

        int MemberDistrict(TownPlan p, in ObjectInstance m)
        {
            var t = lib.Towns[p.Town];
            int place = -1;
            foreach (var s in t.Sites)
                if (lib.Objects[m.Def].Id == s.ObjectId) { place = s.Place; break; }
            if (place < 0 && townFence[p.Town] == m.Def) return t.Districts.FindIndex(d => d.Role == TownDistrict.Farm);
            if (place < 0 && townWall[p.Town] == m.Def) return -1;
            return DistrictAt(p, m.X, m.Z, place < 0 ? TownSite.Lane : place);
        }

        void TownDistricts(TownPlan p)
        {
            p.MemberDistricts = new int[p.Members.Count];
            for (int i = 0; i < p.Members.Count; i++) p.MemberDistricts[i] = MemberDistrict(p, p.Members[i]);
            p.PlotDistricts = new int[p.Plots.Length];
            for (int i = 0; i < p.Plots.Length; i++)
                p.PlotDistricts[i] = DistrictAt(p, 0.5f * (p.Plots[i].Ax + p.Plots[i].Bx), 0.5f * (p.Plots[i].Az + p.Plots[i].Bz), TownSite.Lane);
        }

        static readonly int[] SiteRoleOrder = { Structures.Shrine, Structures.Market, Structures.Townhouse, Structures.Smithy, Structures.Workshop, Structures.Granary };
        static readonly int[] CraftRoleOrder = { Structures.Smithy, Structures.Workshop, Structures.Shrine, Structures.Market, Structures.Townhouse, Structures.Granary };

        void SiteRoles(TownPlan p)
        {
            var t = lib.Towns[p.Town];
            var sites = new List<int>();
            var roles = new List<int>();
            for (int i = 0; i < p.Members.Count; i++)
                if (lib.Objects[p.Members[i].Def].Parts[0].Shape == ObjectPart.TownBuilding) { sites.Add(i); roles.Add(p.Members[i].Variant / Structures.Styles); }
            if (sites.Count < 2) return;
            var ground = new float[sites.Count];
            var reach = new float[sites.Count];
            var wet = new bool[sites.Count];
            var craft = new bool[sites.Count];
            float lo = float.MaxValue, hi = float.MinValue, far = 1e-3f;
            for (int k = 0; k < sites.Count; k++)
            {
                var m = p.Members[sites[k]];
                ground[k] = GroundAt(detail, cm, m.X, m.Z);
                reach[k] = (float)Math.Sqrt((m.X - p.X) * (m.X - p.X) + (m.Z - p.Z) * (m.Z - p.Z));
                wet[k] = TownWater(m.X, m.Z, t.WaterM) < t.WaterM;
                craft[k] = InCraftQuarter(p, m.X, m.Z);
                lo = Math.Min(lo, ground[k]); hi = Math.Max(hi, ground[k]); far = Math.Max(far, reach[k]);
            }
            float relief = Math.Max(hi - lo, 1e-3f);
            var taken = new bool[sites.Count];
            var given = new int[sites.Count];
            foreach (int role in p.CraftArc > 0 ? CraftRoleOrder : SiteRoleOrder)
            {
                if (!roles.Contains(role)) continue;
                int best = -1;
                float top = float.MinValue;
                for (int k = 0; k < sites.Count; k++)
                {
                    if (taken[k]) continue;
                    float h = (ground[k] - lo) / relief, r = reach[k] / far;
                    float score = role == Structures.Shrine ? h
                        : role == Structures.Market || role == Structures.Townhouse ? -r
                        : role == Structures.Granary ? r
                        : r - h + (wet[k] ? 1 : 0) + (craft[k] ? 3 : 0);
                    if (score > top) { top = score; best = k; }
                }
                taken[best] = true;
                given[best] = role;
            }
            for (int k = 0; k < sites.Count; k++)
            {
                var m = p.Members[sites[k]];
                m.Variant = Structures.TownBuildingVariant(given[k], m.Variant % Structures.Styles);
                p.Members[sites[k]] = m;
            }
        }

        float[] TownLanes(int layout, TownDef t, float bx, float bz, float ux, float uz, Rng rng)
        {
            float px = -uz, pz = ux, len = t.LaneM, y0 = GroundAt(detail, cm, bx, bz);
            var s = new List<float>();
            void Add(float ax, float az, float cx, float cz) { s.Add(ax); s.Add(az); s.Add(cx); s.Add(cz); }
            float Lean(float ox, float oz, float dx, float dz, float reach)
            {
                float y = GroundAt(detail, cm, ox, oz);
                return Math.Abs(GroundAt(detail, cm, ox + dx * reach, oz + dz * reach) - y) + rng.Range(0f, 1f);
            }
            float forkDir = layout == TownPlan.Fork ? (rng.NextU32() % 2 == 0 ? 1f : -1f) : 0f, at = TownForkAtM * len;
            float fx = bx + forkDir * ux * at, fz = bz + forkDir * uz * at;
            for (int dir = -1; dir <= 1; dir += 2)
            {
                float ex = bx + dir * ux * len, ez = bz + dir * uz * len;
                if (dir == forkDir) { Add(bx, bz, fx, fz); Add(fx, fz, ex, ez); continue; }
                if (layout != TownPlan.Bend) { Add(bx, bz, ex, ez); continue; }
                float ym = 0.5f * (y0 + GroundAt(detail, cm, ex, ez)), best = float.MaxValue, kx = ex, kz = ez;
                for (int side = -1; side <= 1; side += 2)
                {
                    float off = side * len * (TownBendM + rng.Range(0f, TownBendSpanM));
                    float qx = bx + dir * ux * TownKneeM * len + px * off, qz = bz + dir * uz * TownKneeM * len + pz * off;
                    float cost = Math.Abs(GroundAt(detail, cm, qx, qz) - ym) + rng.Range(0f, 1f);
                    if (cost < best) { best = cost; kx = qx; kz = qz; }
                }
                Add(bx, bz, kx, kz); Add(kx, kz, ex, ez);
            }
            if (layout == TownPlan.Tee || layout == TownPlan.Cross)
            {
                float reach = TownBranchM * len;
                int side = Lean(bx, bz, px, pz, reach) <= Lean(bx, bz, -px, -pz, reach) ? 1 : -1;
                Add(bx, bz, bx + side * px * reach, bz + side * pz * reach);
                if (layout == TownPlan.Cross) Add(bx, bz, bx - side * px * reach, bz - side * pz * reach);
            }
            else if (layout == TownPlan.Fork)
            {
                float dir = forkDir, reach = TownForkM * len, h = 0.70710678f;
                float ax = h * (dir * ux + px), az = h * (dir * uz + pz), cx = h * (dir * ux - px), cz = h * (dir * uz - pz);
                if (Lean(fx, fz, ax, az, reach) > Lean(fx, fz, cx, cz, reach)) { ax = cx; az = cz; }
                Add(fx, fz, fx + ax * reach, fz + az * reach);
            }
            return s.ToArray();
        }

        TownPlan LayTown(int ti, TownDef t, int landmark, int layout, float bx, float bz, float radius, int hub, Rng rng, Rng laneRng, int rowDraw)
        {
            float ux = rng.Range(-1f, 1f), uz = rng.Range(-1f, 1f), ul = (float)Math.Sqrt(ux * ux + uz * uz);
            if (ul < 1e-3f) { ux = 1; uz = 0; ul = 1; }
            ux /= ul; uz /= ul;
            float core = TownRadius(t);
            Orient(bx, bz, 2 * core, ref ux, ref uz);
            bool inRows = rowDraw > 0;
            float hx = ux, hz = uz;
            var rowRng = new Rng(Rng.Mix(Rng.Stream(w.Config.Seed, "town-rows").NextU64() ^ ((ulong)(landmark + 1) * 0x9E3779B97F4A7C15UL) ^ (ulong)rowDraw));
            if (inRows)
            {
                if (!HillAxis(bx, bz, core, ref hx, ref hz)) return null;
                ux = hx; uz = hz;
            }
            bool walled = townWall[ti] >= 0 && t.GateM > 0;
            TownPlan plan = null;
            float ox = ux, oz = uz;
            int people = TownPeople(landmark, bx, bz);
            foreach (int turn in TownTurns)
            {
                float c = Structures.Cos16(turn), sn = Structures.Sin16(turn);
                ux = ox * c - oz * sn; uz = oz * c + ox * sn;
                plan = new TownPlan { Town = ti, Landmark = landmark, People = people, Layout = layout, Tier = t.Tier, X = bx, Z = bz, Ux = ux, Uz = uz, Radius = radius, PlazaM = t.PlazaM, LaneM = t.LaneM, LaneWidthM = t.LaneWidthM, SquareM = t.SquareM, GateM = walled ? t.GateM : 0, WallM = walled ? core + t.WallGapM : 0 };
                var lanes = SideLanes(TownLanes(layout, t, bx, bz, ux, uz, laneRng), t, bx, bz, laneRng);
                plan.Rows = inRows;
                if (inRows && ux * hx + uz * hz <= RowTurnCos) return null;
                plan.Lanes = inRows ? RowLanes(t, bx, bz, ux, uz, rowRng) : Wind(lanes, bx, bz);
                if ((!inRows || RowClimb(plan) <= RowClimbMost) && Outline(plan, t)) { if (!inRows) plan.Nodes = Junctions(plan); break; }
                plan = null;
            }
            if (plan == null) return null;
            float px = -uz, pz = ux;
            if (!SiteLandmark(plan, t, bx, bz)) return null;
            var bag = new List<int>();
            bool natural = false;
            for (int k = 0; k < TownPlan.Rays; k++) natural |= plan.Natural(k);
            walled &= t.Tier >= TownWallTier || TownPlan.Defended(plan.Resource) || hub > 0 || natural;
            if (!walled) { plan.GateM = 0; plan.WallM = 0; }
            foreach (var s in t.Sites)
            {
                int d = lib.Objects.FindIndex(o => o.Id == s.ObjectId);
                if (s.Place == TownSite.Landmark) continue;
                int want = s.Min + (int)(rng.NextU32() % (uint)(s.Max - s.Min + 1));
                var pl = lib.Objects[d].Placement;
                if (s.Place == TownSite.Centre)
                {
                    float qa = rng.Range(-1f, 1f), qb = rng.Range(-1f, 1f);
                    if (want > 0) TryMember(plan, d, bx, bz, pl.SizeMinM, qa, qb);
                    continue;
                }
                if (inRows && s.Place == TownSite.Lane)
                {
                    for (int k = 0; k < want; k++) bag.Add(d);
                    continue;
                }
                var slots = new List<float>();
                float clear;
                if (s.Place == TownSite.Plaza)
                {
                    float r = footprint[d] * pl.SizeMaxM, ring = t.PlazaM + 0.6f * r, h = 0.70710678f;
                    clear = 0.5f * t.LaneWidthM + t.SetbackM + TownPlazaLaneM * r;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        for (int a = -1; a <= 1; a++) { slots.Add(bx + ux * a * 0.7f * r + px * side * ring); slots.Add(bz + uz * a * 0.7f * r + pz * side * ring); slots.Add(ux); slots.Add(uz); }
                        for (int a = -1; a <= 1; a += 2) { slots.Add(bx + h * ring * (ux * a + px * side)); slots.Add(bz + h * ring * (uz * a + pz * side)); slots.Add(ux); slots.Add(uz); }
                    }
                }
                else if (s.Place == TownSite.Square)
                {
                    float r = footprint[d] * pl.SizeMaxM, ring2 = t.SquareM + r + t.JitterM;
                    clear = 0.5f * t.LaneWidthM + t.SetbackM + TownPlazaLaneM * r;
                    for (int k = 0; k < TownRing; k++)
                        for (int half = 0; half < 2; half++)
                        {
                            FanDir(k, 0.70710678f, out float fu, out float fv);
                            if (half == 1) { float f0 = fu * 0.92387953f - fv * 0.38268343f; fv = fu * 0.38268343f + fv * 0.92387953f; fu = f0; }
                            slots.Add(bx + (ux * fu + px * fv) * ring2); slots.Add(bz + (uz * fu + pz * fv) * ring2); slots.Add(ux); slots.Add(uz);
                        }
                }
                else
                {
                    float step = footprint[d] * 2 * pl.SizeMaxM + t.SlotM, back = 0.5f * t.LaneWidthM + t.SetbackM + 0.32f * pl.SizeMaxM;
                    float near = t.PlazaM + 0.5f * step - TownLaneSlack;
                    clear = back - TownLaneSlack;
                    var lanes = plan.Lanes;
                    for (int g = 0; g + 3 < lanes.Length; g += 4)
                    {
                        float ax = lanes[g], az = lanes[g + 1], dx = lanes[g + 2] - ax, dz = lanes[g + 3] - az, sl = (float)Math.Sqrt(dx * dx + dz * dz);
                        if (sl < 1e-3f) continue;
                        dx /= sl; dz /= sl;
                        bool fromCentre = (ax - bx) * (ax - bx) + (az - bz) * (az - bz) < 1e-4f;
                        for (float a = (fromCentre ? t.PlazaM : 0f) + 0.5f * step; a <= sl; a += step)
                            for (int side = -1; side <= 1; side += 2)
                            {
                                float sx = ax + dx * a - dz * side * back, sz = az + dz * a + dx * side * back;
                                if ((sx - bx) * (sx - bx) + (sz - bz) * (sz - bz) < near * near) continue;
                                slots.Add(sx); slots.Add(sz); slots.Add(dx); slots.Add(dz);
                            }
                    }
                }
                for (int k = slots.Count / 4 - 1; k > 0; k--)
                {
                    int j = (int)(rng.NextU32() % (uint)(k + 1));
                    for (int c = 0; c < 4; c++) { float a0 = slots[4 * k + c]; slots[4 * k + c] = slots[4 * j + c]; slots[4 * j + c] = a0; }
                }
                int got = 0;
                for (int k = 0; k < slots.Count && got < want; k += 4)
                {
                    float along = rng.Range(-t.JitterM, t.JitterM), outward = rng.Range(0f, t.JitterM);
                    float size = rng.Range(pl.SizeMinM, pl.SizeMaxM);
                    float mx = slots[k] + slots[k + 2] * along, mz = slots[k + 1] + slots[k + 3] * along;
                    plan.LaneGap(mx, mz, out float lx, out float lz);
                    float fx = mx - lx, fz = mz - lz, fl = (float)Math.Sqrt(fx * fx + fz * fz);
                    if (s.Place == TownSite.Lane && fl > 1e-4f) { mx += fx / fl * outward; mz += fz / fl * outward; }
                    if (plan.LaneGap(mx, mz, out lx, out lz) < clear || plan.GateGap(mx, mz) < clear) continue;
                    if (s.Place != TownSite.Lane) { fx = bx - mx; fz = bz - mz; }
                    else { fx = lx - mx; fz = lz - mz; }
                    Facing(fx, fz, out float qa, out float qb);
                    bool set = TryMember(plan, d, mx, mz, size, qa, qb);
                    for (float back = TerraceBackM; !set && s.Place == TownSite.Lane && fl > 1e-4f && SlopeAt(mx, mz) > pl.SlopeMax && back <= 3f * TerraceBackM; back += TerraceBackM)
                    {
                        float sx = mx - fx / fl * back, sz = mz - fz / fl * back;
                        plan.LaneGap(sx, sz, out float nx, out float nz);
                        set = (nx - lx) * (nx - lx) + (nz - lz) * (nz - lz) < 0.01f && TryMember(plan, d, sx, sz, size, qa, qb);
                    }
                    if (set) got++;
                }
            }
            if (inRows) { FillRows(plan, t, bag, rowRng); if (!RowsHold(plan)) return null; } else Snug(plan);
            NodeFeatures(plan, t);
            if (t.LaneLightM > 0) LaneLights(plan, t, lib.Objects.FindIndex(o => o.Id == t.LaneLight));
            if (t.FieldsMax > 0 && townFence[ti] >= 0) Paddocks(plan, t, townFence[ti], rng);
            float margin = TownHugM + TownHugTierM * t.Tier;
            if (walled) margin = Math.Max(margin, t.WallGapM + TownWallHalf(townWall[ti], lib.Objects[townWall[ti]].Placement.SizeMaxM));
            Hug(plan, t, margin);
            if (walled)
            {
                plan.WallM = 0;
                foreach (float e in plan.Edge) plan.WallM = Math.Max(plan.WallM, e);
                OutlineWall(plan, townWall[ti]);
            }
            return plan;
        }

        bool SiteLandmark(TownPlan plan, TownDef t, float bx, float bz)
        {
            int d = LandmarkDef(t);
            if (d < 0) return true;
            SiteQuality(bx, bz, 0, out plan.Resource, out _, out _);
            LandmarkRings(t, plan.Radius, d, out float inner, out float outer, out _);
            var spots = LandmarkSpots(plan, d);
            float y0 = GroundAt(detail, cm, bx, bz), eye = y0 + TownEyeM;
            var score = new float[spots.Count / 3];
            for (int i = 0; i < score.Length; i++)
            {
                float x = spots[3 * i], z = spots[3 * i + 1], rad = spots[3 * i + 2], gy = GroundAt(detail, cm, x, z);
                float top = gy + TownLandmarkSightM, blocked = 0;
                for (int q = 1; q < TownSightSteps; q++)
                {
                    float f = (float)q / TownSightSteps, line = eye + (top - eye) * f;
                    blocked = Math.Max(blocked, GroundAt(detail, cm, bx + (x - bx) * f, bz + (z - bz) * f) - line);
                }
                score[i] = TownLandmarkRiseW * (gy - y0) + 0.5f * Prominence(x, z, gy) - blocked - TownLandmarkCentreM * (rad - inner) / Math.Max(1f, outer - inner) + (plan.Frames(x, z, footprint[d] * lib.Objects[d].Placement.SizeMinM) ? TownFrameM : 0);
            }
            var order = new int[score.Length];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            Array.Sort(order, (p, q) => { int c = score[q].CompareTo(score[p]); return c != 0 ? c : p.CompareTo(q); });
            float size = lib.Objects[d].Placement.SizeMaxM, least = lib.Objects[d].Placement.SizeMinM, near = LandmarkInnerM(inner, outer);
            for (int pass = 0; pass < 2; pass++)
                for (float fit = size; fit >= least; fit -= TownLandmarkStepM)
                    foreach (int i in order)
                    {
                        float x = spots[3 * i], z = spots[3 * i + 1];
                        if (LandmarkInside(x - bx, z - bz, near) != (pass == 0)) continue;
                        if (!LandmarkSpotFits(plan, t, d, x, z, fit, out float qa, out float qb)) continue;
                        if (TryMember(plan, d, x, z, fit, qa, qb)) return true;
                    }
            return false;
        }

        int LandmarkDef(TownDef t)
        {
            int d = -1;
            foreach (var s in t.Sites) if (s.Place == TownSite.Landmark) d = lib.Objects.FindIndex(o => o.Id == s.ObjectId);
            return d;
        }

        static bool LandmarkInside(float dx, float dz, float near) => dx * dx + dz * dz <= near * near;

        List<float> LandmarkSpots(TownPlan plan, int d)
        {
            LandmarkRings(lib.Towns[plan.Town], plan.Radius, d, out float inner, out float outer, out float lim);
            var spots = new List<float>();
            for (int ri = 0; ri < TownLandmarkRadii; ri++)
            {
                float rad = inner + (outer - inner) * ri / (TownLandmarkRadii - 1);
                if (rad > lim) continue;
                for (int k = 0; k < 16; k++) { spots.Add(plan.X + Structures.Cos16(k) * rad); spots.Add(plan.Z + Structures.Sin16(k) * rad); spots.Add(rad); }
            }
            return spots;
        }

        bool LandmarkSpotFits(TownPlan plan, TownDef t, int d, float x, float z, float fit, out float qa, out float qb)
        {
            float clear = 0.5f * t.LaneWidthM + t.SetbackM + TownPlazaLaneM * footprint[d] * lib.Objects[d].Placement.SizeMaxM;
            Facing(plan.X - x, plan.Z - z, out qa, out qb);
            if (plan.LaneGap(x, z, out _, out _) < clear || plan.GateGap(x, z) < clear) return false;
            return Accept(d, x, z, fit, qa, qb, out var o, town: true, terraced: true) && (!Plotted(d) || SeatedLevel(o) || (SeatPlot(o, out var plot, out var seat, plan: plan) && PlotFitsTown(plan, seat, ref plot)));
        }

        public bool LandmarkInnerFits(TownPlan plan, int d)
        {
            var t = lib.Towns[plan.Town];
            var spots = LandmarkSpots(plan, d);
            float near = LandmarkInnerM(plan, d);
            for (float fit = lib.Objects[d].Placement.SizeMaxM; fit >= lib.Objects[d].Placement.SizeMinM; fit -= TownLandmarkStepM)
                for (int i = 0; i < spots.Count; i += 3)
                    if (LandmarkInside(spots[i] - plan.X, spots[i + 1] - plan.Z, near) && LandmarkSpotFits(plan, t, d, spots[i], spots[i + 1], fit, out _, out _)) return true;
            return false;
        }

        void LandmarkRings(TownDef t, float radius, int d, out float inner, out float outer, out float lim)
        {
            float r = footprint[d] * lib.Objects[d].Placement.SizeMaxM;
            inner = t.PlazaM + r;
            lim = Math.Min(TownRadius(t), radius) - r - TownLandmarkEdgeM;
            outer = Math.Max(inner, lim);
        }

        static float LandmarkInnerM(float inner, float outer) => inner + (outer - inner) * (TownLandmarkInnerRadii - 1) / (TownLandmarkRadii - 1) + TownLandmarkEdgeM;

        public float LandmarkInnerM(TownPlan plan, int d)
        {
            LandmarkRings(lib.Towns[plan.Town], plan.Radius, d, out float inner, out float outer, out _);
            return LandmarkInnerM(inner, outer);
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
            var rng = Rng.Stream(Rng.Mix(w.Config.Seed ^ ((ulong)(uint)(int)Math.Floor(plan.X) << 32) ^ (uint)(int)Math.Floor(plan.Z)), "town-lights");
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
                bool runs = plan.Rows && g > 0 && plan.Lanes[g - 2] == ax && plan.Lanes[g - 1] == az;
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
            if (c - r < plan.SquareM + TownLampEdgeM || plan.SquareGap(x, z) < r + TownLampEdgeM || c + r > plan.Radius - TownLampEdgeM || !plan.Inside(x, z, r + TownLampEdgeM) || !OffTerraces(plan, x, z, r)) return false;
            foreach (var m in plan.Members)
            {
                float dx = m.X - x, dz = m.Z - z, g = r + footprint[m.Def] * m.Size + (m.Def == d ? TownLampSpaceM : TownLampEdgeM);
                if (dx * dx + dz * dz < g * g) return false;
            }
            Facing(-fz, fx, out float qa, out float qb);
            if (!Accept(d, x, z, size, qa, qb, out var o, town: true)) return false;
            o.Variant = (int)(Rng.Mix(key[d] ^ ((ulong)(uint)(int)Math.Floor(x * 4) << 32) ^ (uint)(int)Math.Floor(z * 4)) % (ulong)lib.Objects[d].Variants);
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
            float r = footprint[d] * size, apart = plan.GapM(lib);
            if (plan.Boxed)
            {
                var front = new ObjectInstance { Def = d, Variant = variant, X = x, Z = z, Size = size, Qy = qb, Qw = qa };
                foreach (var m in plan.Members) if (RowGap(plan, front, m) < EavesClearM) return false;
                if (plan.Mates != null && plan.Mates.TryGetValue((x, z), out var row))
                    for (int k = 0; k < row.Length; k++)
                        if (!plan.Inside(row[k].X, row[k].Z, r) || !Accept(d, row[k].X, row[k].Z, size, qa, qb, out row[k], town: true, terraced: true, variant: row[k].Variant)) return false;
            }
            else foreach (var m in plan.Members)
            {
                float dx = m.X - x, dz = m.Z - z, g = r + footprint[m.Def] * m.Size + apart;
                if (dx * dx + dz * dz < g * g) return false;
            }
            if ((!banked && !plan.Inside(x, z, r)) || (!plan.AtNode(x, z) && plan.SquareGap(x, z) < r)) return false;
            float least = lib.Objects[d].Placement.SizeMinM;
            if (!Accept(d, x, z, size, qa, qb, out var o, town: true, terraced: true, variant: variant, banked: banked) || !Terrace(plan, o)) return size > least && TryMember(plan, d, x, z, least, qa, qb, variant, banked);
            if (plan.Boxed)
            {
                plan.Members.Add(o);
                return true;
            }
            int same = 0;
            foreach (var m in plan.Members) if (m.Def == d) same++;
            ulong start = Rng.Mix(key[d] ^ ((ulong)(uint)(int)Math.Floor(x * 4) << 32) ^ (uint)(int)Math.Floor(z * 4));
            if (same > 0) start = (ulong)plan.Members.Find(m => m.Def == d).Variant;
            o.Variant = (int)((start + 5UL * (ulong)same) % (ulong)lib.Objects[d].Variants);
            plan.Members.Add(o);
            return true;
        }

        float TownScore(TownDef t, float x, float z, float radius, List<TownPlan> placed, float slope)
        {
            if (x - radius < 0 || z - radius < 0 || x + radius >= worldM || z + radius >= worldM) return float.MaxValue;
            foreach (var p in placed)
            {
                float dx = p.X - x, dz = p.Z - z, g = p.Radius + radius + TownSpaceM;
                if (dx * dx + dz * dz < g * g) return float.MaxValue;
            }
            int b = w.Biome[Cell(z) * n + Cell(x)];
            if (b < 0 || !t.Biomes.Contains(w.BiomeIds[b])) return float.MaxValue;
            if (detail.DuneNear(x - radius, z - radius, x + radius, z + radius)) return float.MaxValue;
            if (Volcanoes.Near(Cones, x, z) < radius) return float.MaxValue;
            var moraines = MoraineShapes;
            if (moraines != null)
                foreach (var m in moraines)
                    if (Glacial.CrestGap(m, x, z) < radius + m.W) return float.MaxValue;
            float y0 = GroundAt(detail, cm, x, z), lo = y0, hi = y0;
            for (int ring = 1; ring <= 2; ring++)
                for (int k = 0; k < TownRing; k++)
                {
                    FanDir(k, 0.70710678f, out float ux, out float uz);
                    float rx = x + ux * radius * ring * 0.5f, rz = z + uz * radius * ring * 0.5f;
                    int i = Cell(rz) * n + Cell(rx);
                    if (w.Biome[i] < 0 || !t.Biomes.Contains(w.BiomeIds[w.Biome[i]])) return float.MaxValue;
                    if (ring > 1) continue;
                    if (w.Sea[i] || w.Water.Lake(i) >= 0) return float.MaxValue;
                    float g = GroundAt(detail, cm, rx, rz);
                    lo = Math.Min(lo, g); hi = Math.Max(hi, g);
                }
            if (hi - lo > t.ReliefM) return float.MaxValue;
            for (int p = 0; p < Rivers.Count; p++)
            {
                float d = Rivers.Distance(p, x, z) - 0.5f * radius;
                if (d < Rivers.Half[p] + RiverClearM || (d < 2 * Rivers.Half[p] + BankReachM && lo < Rivers.Surface[p] + ShoreClearM)) return float.MaxValue;
            }
            float water = TownWater(x, z, t.WaterM);
            if (water > t.WaterM) return float.MaxValue;
            foreach (var f in edits)
            {
                if (f.Shape == FeatureEdit.Vault || f.Link) continue;
                if (f.FootGap(x, z) < (f.Footprinted ? TownCoreM(t) + FootClearM : radius)) return float.MaxValue;
            }
            if (KeepGap(x, z) < TownCoreM(t) + FootClearM) return float.MaxValue;
            if (NaturalFindGap(x, z) < radius + GardenReachM) return float.MaxValue;
            return Math.Abs(hi - lo - slope * radius) + 0.02f * water;
        }

        static float TownCoreM(TownDef t) => Math.Max(t.PlazaM, t.SquareM) + t.LaneWidthM;

        List<FeatureEdit> Feet(float x, float z, float reach)
        {
            var feet = new List<FeatureEdit>();
            foreach (var f in edits)
                if (f.Footprinted && !f.Link && f.FootGap(x, z) < reach) feet.Add(f);
            return feet;
        }

        static float FeetGap(List<FeatureEdit> feet, float x, float z)
        {
            float best = float.MaxValue;
            foreach (var f in feet) best = Math.Min(best, f.FootGap(x, z));
            return best;
        }

        public static bool FootOnTown(TownPlan p, in FeatureEdit f)
        {
            foreach (var plot in p.Plots)
                if (plot.MinX < f.MaxX && plot.MaxX > f.MinX && plot.MinZ < f.MaxZ && plot.MaxZ > f.MinZ) return true;
            if (f.FootGap(p.X, p.Z) < Math.Max(p.PlazaM, p.SquareM)) return true;
            float lane = 0.5f * p.LaneWidthM;
            for (int k = 0; k + 3 < p.Lanes.Length; k += 4)
            {
                float dx = p.Lanes[k + 2] - p.Lanes[k], dz = p.Lanes[k + 3] - p.Lanes[k + 1];
                int steps = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(dx * dx + dz * dz) / FootSampleM));
                for (int q = 0; q <= steps; q++)
                    if (f.FootGap(p.Lanes[k] + dx * q / steps, p.Lanes[k + 1] + dz * q / steps) < lane) return true;
            }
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

        public bool OnTownGround(TownPlan p, float x, float z, float r, bool whole, bool canopy = false)
        {
            float dx = x - p.X, dz = z - p.Z;
            float reach = p.Radius + r, far = reach + GardenReachM;
            if (p.Works.Count > 0 && WorkUnder(p, townQuay, x, z, r)) return true;
            if (dx * dx + dz * dz >= far * far) return false;
            foreach (var plot in p.Plots)
                if (plot.PadGap(x, z, out _) < plot.T + r) return true;
            if (dx * dx + dz * dz >= reach * reach) return false;
            if ((whole && p.InsideGap(x, z) > -r) || (canopy && p.Settled(x, z, r))) return true;
            float pr = p.PlazaM + r;
            if (dx * dx + dz * dz < pr * pr || p.SquareGap(x, z) < r) return true;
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
                if ((seats[d] != null && Plotted(d) || IsTownWall(d) || IsGoods(d)) && OnPlot(o.X, o.Z, out float top)) o.Y = top - lib.Objects[d].Placement.Sink * o.Size;
                list.Add(o);
            }
        }

        public bool Unpadded(in ObjectInstance o) => seats[o.Def] != null && Plotted(o.Def) && !OnPlot(o.X, o.Z, out _) && !SeatedLevel(o);
    }
}
