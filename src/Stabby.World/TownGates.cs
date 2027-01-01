using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const byte GateStands = 0, GateSteep = 1, GateHouse = 2, GateRoad = 3, GateWater = 4, GateNoWall = 5;
        public static readonly string[] GateWhys = { "built", "too steep", "too near a house", "a road runs into a pier", "in water", "the wall cannot reach it" };
        public const float GateBuryM = 0.3f, GateUphillM = 1.4f, GateSinkM = 0.6f, GateWallsM = 45f;
        const float GateRelayM = 26f, GateKinkCos = 0.6f, GateSideM = 0.8f, PlainVergeM = 0.5f, GateFeetT = 0.6f, GateFeetSpareM = 0.1f, GateSeatSpareM = 0.02f, GateBedApronM = 0.1f;
        const int GateShifts = 5, GateDrops = 6, GateTurns = 2;

        int[] townGate;

        public bool IsTownGate(int def) => townGate != null && Array.IndexOf(townGate, def) >= 0 && def >= 0;

        public List<ObjectInstance> GatesOf(TownPlan plan) => plan.Works.FindAll(o => IsTownGate(o.Def));

        float TownGateSize(TownPlan plan, int gate, int wall)
        {
            var pl = lib.Objects[gate].Placement;
            float need = Math.Max((0.5f * plan.LaneWidthM + 0.2f) / Structures.GateHalfM, lib.Towns[plan.Town].WallHeightM / Structures.GateMeetM) / Structures.TownGateU;
            return Math.Max(pl.SizeMinM, Math.Min(pl.SizeMaxM, need));
        }

        static void GateAt(in ObjectInstance o, float x, float z, out float wx, out float wz)
        {
            float u = o.Size * Structures.TownGateU;
            Rotate(o, x * u, 0f, z * u, out float rx, out _, out float rz);
            wx = o.X + rx;
            wz = o.Z + rz;
        }

        static void GateIn(in ObjectInstance o, float x, float z, out float lx, out float lz)
        {
            float u = o.Size * Structures.TownGateU;
            Rotate(o, 1f, 0f, 0f, out float ax, out _, out float az);
            Rotate(o, 0f, 0f, 1f, out float bx, out _, out float bz);
            lx = ((x - o.X) * ax + (z - o.Z) * az) / u;
            lz = ((x - o.X) * bx + (z - o.Z) * bz) / u;
        }

        static void WallEnds(in ObjectInstance m, out float ax, out float az, out float bx, out float bz)
        {
            Rotate(m, 0.5f * Structures.WallSpan * m.Size, 0f, 0f, out float hx, out _, out float hz);
            ax = m.X - hx; az = m.Z - hz;
            bx = m.X + hx; bz = m.Z + hz;
        }

        void WallGates(TownPlan plan, int wall)
        {
            int gate = townGate[plan.Town];
            if (gate < 0) return;
            var cuts = plan.WallRoads();
            foreach (var cut in cuts)
                if (TryGate(plan, gate, wall, cut, cuts, true) != GateStands)
                {
                    Fallbacks.Add(Fallbacks.GatesPlain);
                    for (int hand = -1; hand <= 1; hand += 2) PlainFlank(plan, wall, cut, cuts, hand);
                }
        }

        void ShutGates(TownPlan[] plans, List<RoadSegment> list)
        {
            Fallbacks.Enter("roads/shut gates");
            int shut = 0;
            foreach (var p in plans)
            {
                bool walled = p.GateM > 0f;
                if (walled && p.Gates < 2) continue;
                var kept = new List<float>();
                for (int g = 0; g < p.Gates; g++)
                {
                    float x = p.Arrivals[2 * g], z = p.Arrivals[2 * g + 1];
                    if (list.FindAll(r => r.X0 == x && r.Z0 == z || r.X1 == x && r.Z1 == z).Count < 2) continue;
                    kept.Add(x);
                    kept.Add(z);
                }
                if (walled && kept.Count == 0) { kept.Add(p.Arrivals[0]); kept.Add(p.Arrivals[1]); }
                if (kept.Count == p.Arrivals.Length) continue;
                if (!walled)
                {
                    float ax = p.Arrivals[0], az = p.Arrivals[1];
                    p.Arrivals = kept.ToArray();
                    EndLanes(p);
                    if (kept.Count == 0) p.Arrivals = LaneEndBy(p, ax, az);
                    continue;
                }
                int gone = p.Gates - kept.Count / 2;
                if (Rewall(p, kept.ToArray())) shut += gone;
            }
            if (shut > 0) townChunks = BinTowns(plans);
            Fallbacks.Leave("roads/shut gates", shut);
        }

        static float[] LaneEndBy(TownPlan p, float x, float z)
        {
            int best = 0;
            float least = float.MaxValue;
            for (int k = 0; k + 1 < p.Lanes.Length; k += 2)
            {
                float dx = p.Lanes[k] - x, dz = p.Lanes[k + 1] - z, off = dx * dx + dz * dz;
                if (off < least) { least = off; best = k; }
            }
            return least < float.MaxValue ? new[] { p.Lanes[best], p.Lanes[best + 1] } : new[] { x, z };
        }

        public bool Rewall(TownPlan plan, float[] arrivals)
        {
            int d = townWall[plan.Town], first = plan.Members.FindIndex(m => m.Def == d), work = plan.Works.FindIndex(o => IsTownGate(o.Def));
            var (hadArrivals, hadLanes, hadClass, hadEdge, radius) = (plan.Arrivals, plan.Lanes, plan.LaneClass, (float[])plan.Edge.Clone(), plan.Radius);
            var (hadPlots, hadDistricts, hadOrdinals) = (plan.Plots, plan.PlotDistricts, plan.PlotOrdinals);
            var members = new List<ObjectInstance>(plan.Members);
            var works = new List<ObjectInstance>(plan.Works);
            var districts = new List<int>();
            var plots = new List<int>();
            for (int i = 0; i < members.Count; i++)
                if (members[i].Def != d) { districts.Add(plan.MemberDistricts[i]); plots.Add(plan.MemberPlots[i]); }
            plan.Members.RemoveAll(m => m.Def == d);
            plan.Works.RemoveAll(o => IsTownGate(o.Def));
            DropFeet(plan);
            int others = plan.Members.Count, rest = plan.Works.Count;
            plan.Arrivals = arrivals;
            EndLanes(plan);
            TakeEnds(plan, WallClear(plan, d) + OutlineStepM);
            foreach (float reach in plan.Edge) plan.Radius = Math.Max(plan.Radius, reach + footprint[d] * lib.Objects[d].Placement.SizeMaxM + WallRimM);
            bool stands = true;
            for (int k = 0; k < TownPlan.Rays && stands; k++) stands = WallSide(plan, d, k);
            stands = stands && WallsHung(plan, d, others).Count == 0 && WallGap(plan) == null;
            if (stands) WallGates(plan, d);
            else
            {
                plan.Members.RemoveRange(others, plan.Members.Count - others);
                plan.WallWalks = new Dictionary<(float, float, float, float), bool>();
                plan.WallGrounds = new Dictionary<(float, float, float, float), byte[]>();
                stands = OutlineWall(plan, d, false, townGate[plan.Town] >= 0, out _);
                plan.WallWalks = null;
                plan.WallGrounds = null;
            }
            if (!stands)
            {
                plan.Members.Clear(); plan.Members.AddRange(members);
                plan.Works.Clear(); plan.Works.AddRange(works);
                (plan.Arrivals, plan.Lanes, plan.LaneClass, plan.Edge, plan.Radius) = (hadArrivals, hadLanes, hadClass, hadEdge, radius);
                (plan.Plots, plan.PlotDistricts, plan.PlotOrdinals) = (hadPlots, hadDistricts, hadOrdinals);
                return false;
            }
            plan.Radius = Math.Max(plan.Radius, radius);
            var walls = plan.Members.GetRange(others, plan.Members.Count - others);
            plan.Members.RemoveRange(others, walls.Count);
            plan.Members.InsertRange(first, walls);
            var none = new int[walls.Count];
            Array.Fill(none, -1);
            districts.InsertRange(first, none);
            plots.InsertRange(first, none);
            plan.MemberDistricts = districts.ToArray();
            plan.MemberPlots = plots.ToArray();
            var gates = plan.Works.GetRange(rest, plan.Works.Count - rest);
            plan.Works.RemoveRange(rest, gates.Count);
            plan.Works.InsertRange(work < 0 ? rest : work, gates);
            WallTops(plan);
            TownAnchors.Assign(plan, lib);
            return true;
        }

        void PlainFlank(TownPlan plan, int wall, in RoadCut cut, List<RoadCut> cuts, int hand)
        {
            var near = FlankWalls(plan, wall, cut, cuts, hand, new List<int>());
            if (near.Count == 0) return;
            plan.Ray(cut.Side, plan.WallAt(cut.Side), out float ax, out float az);
            plan.Ray(cut.Side + 1, plan.WallAt(cut.Side + 1), out float bx, out float bz);
            float ex = bx - ax, ez = bz - az, el = (float)Math.Sqrt(ex * ex + ez * ez);
            ex /= el; ez /= el;
            if (Turn(plan, cut, hand, cut.X + ex, cut.Z + ez) < 0f) { ex = -ex; ez = -ez; }
            var pl = lib.Objects[wall].Placement;
            float least = (Structures.WallSpan - Structures.WallOverlap) * pl.SizeMinM, open = float.MaxValue;
            var asks = new List<(float cost, int j, float ax, float az, float px, float pz)>();
            for (int j = 0; j < Math.Min(GateDrops, near.Count); j++)
            {
                FlankEnds(plan, near[j].at, cut, hand, out ax, out az, out bx, out bz);
                float ox = bx - ax, oz = bz - az, ol = (float)Math.Sqrt(ox * ox + oz * oz);
                if (j == 0) open = (float)Math.Sqrt((ax - cut.X) * (ax - cut.X) + (az - cut.Z) * (az - cut.Z));
                for (float off = (0.5f * plan.LaneWidthM + TownWallHalf(wall, pl.SizeMaxM) + PlainVergeM) / Math.Max(0.1f, Math.Abs(ex * cut.Uz - ez * cut.Ux)); off < open - WallSampleM; off += WallSampleM)
                {
                    float px = cut.X + ex * off, pz = cut.Z + ez * off, dx = ax - px, dz = az - pz, len = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (len < least || len > GateRelayM || dx * ox + dz * oz < GateKinkCos * len * ol) continue;
                    asks.Add((off + 0.08f * j, j, ax, az, px, pz));
                }
            }
            var had = new List<ObjectInstance>(plan.Members);
            var drop = new List<int>();
            if (!FlankRelay(plan, wall, near, asks, drop, Array.Empty<FeatureEdit>())) return;
            drop.Sort();
            for (int k = drop.Count - 1; k >= 0; k--) plan.Members.RemoveAt(drop[k]);
            if (WallGap(plan) == null) return;
            plan.Members.Clear();
            plan.Members.AddRange(had);
        }

        public byte GateWhy(TownPlan plan, in RoadCut cut)
        {
            int gate = townGate[plan.Town], wall = townWall[plan.Town];
            return gate < 0 || wall < 0 ? GateNoWall : TryGate(plan, gate, wall, cut, plan.WallRoads(), false);
        }

        bool GatePose(TownPlan plan, int gate, int wall, in RoadCut cut, int turn, int s, out ObjectInstance o)
        {
            plan.Ray(cut.Side, plan.WallAt(cut.Side), out float ax, out float az);
            plan.Ray(cut.Side + 1, plan.WallAt(cut.Side + 1), out float bx, out float bz);
            float nx = bz - az, nz = ax - bx, len = (float)Math.Sqrt(nx * nx + nz * nz), part = 0.5f * turn / GateTurns;
            if (nx * cut.Ux + nz * cut.Uz < 0f) len = -len;
            Facing(cut.Ux + part * (nx / len - cut.Ux), cut.Uz + part * (nz / len - cut.Uz), out float qa, out float qb);
            if (!Accept(gate, cut.X - s * cut.Ux, cut.Z - s * cut.Uz, turn > 0 || plan.GateBed ? lib.Objects[gate].Placement.SizeMaxM : TownGateSize(plan, gate, wall), qa, qb, out o, town: true, banked: plan.GateBed)) return false;
            if (plan.GateBed) o.Y = GroundAt(detail, cm, o.X, o.Z);
            return true;
        }

        bool GateSpot(TownPlan plan, in RoadCut cut)
        {
            for (int turn = 0; turn <= GateTurns; turn++)
                for (int s = 1 - GateShifts; s < GateShifts; s++)
                    if (GatePose(plan, townGate[plan.Town], townWall[plan.Town], cut, turn, s, out var o) && GateStand(plan, ref o, out _) == GateStands) return true;
            return false;
        }

        bool GateMeets(TownPlan plan, int wall, in RoadCut cut)
        {
            int start = plan.Members.Count;
            for (int k = -1; k <= 1; k++) WallSide(plan, wall, (cut.Side + k + TownPlan.Rays) % TownPlan.Rays);
            bool meets = GateWhy(plan, cut) == GateStands;
            plan.Members.RemoveRange(start, plan.Members.Count - start);
            return meets;
        }

        byte TryGate(TownPlan plan, int gate, int wall, in RoadCut cut, List<RoadCut> cuts, bool keep)
        {
            float radius = plan.Radius;
            byte why = GateStands;
            int per = Math.Max(1, lib.Objects[gate].Variants / Structures.Styles);
            for (int turn = 0; turn <= GateTurns; turn++) for (int t = 0; t < 2 * GateShifts - 1; t++)
            {
                int s = t < GateShifts ? t : GateShifts - 1 - t;
                byte now = GateSteep;
                int start = plan.Members.Count;
                if (GatePose(plan, gate, wall, cut, turn, s, out var o))
                {
                    now = GateStand(plan, ref o, out var feet);
                    if (now == GateStands)
                    {
                        plan.Radius = radius;
                        for (int c = 0; c < 4; c++)
                        {
                            GateAt(o, c < 2 ? 5.2f : -5.2f, c % 2 == 0 ? 1.5f : -1.5f, out float px, out float pz);
                            plan.Radius = Math.Max(plan.Radius, (float)Math.Sqrt((px - plan.X) * (px - plan.X) + (pz - plan.Z) * (pz - plan.Z)) + footprint[wall] * lib.Objects[wall].Placement.SizeMaxM + WallRimM);
                        }
                        var drop = new List<int>();
                        if (GateFlank(plan, wall, o, cut, cuts, 1, drop, feet) && GateFlank(plan, wall, o, cut, cuts, -1, drop, feet) && FeetClear(plan, feet, drop))
                        {
                            if (keep)
                            {
                                var had = new List<ObjectInstance>(plan.Members);
                                drop.Sort();
                                for (int k = drop.Count - 1; k >= 0; k--) plan.Members.RemoveAt(drop[k]);
                                o.Variant = TownStyle(plan) + Structures.Styles * (int)(MemberDraw(plan) % (ulong)per);
                                plan.Works.Add(o);
                                if (WallGap(plan) == null)
                                {
                                    AddPlots(plan, feet);
                                    return GateStands;
                                }
                                plan.Works.RemoveAt(plan.Works.Count - 1);
                                plan.Members.Clear();
                                plan.Members.AddRange(had);
                            }
                            else
                            {
                                plan.Members.RemoveRange(start, plan.Members.Count - start);
                                plan.Radius = radius;
                                return GateStands;
                            }
                        }
                        now = GateNoWall;
                    }
                }
                plan.Members.RemoveRange(start, plan.Members.Count - start);
                plan.Radius = radius;
                if (why == GateStands) why = now;
            }
            return why;
        }

        bool FeetClear(TownPlan plan, FeatureEdit[] feet, List<int> drop)
        {
            for (int i = 0; i < plan.Members.Count; i++)
            {
                var m = plan.Members[i];
                if (drop.Contains(i) || IsYardWall(m.Def)) continue;
                if (Moved(plan, feet, m)) return false;
            }
            return true;
        }

        static bool Moved(TownPlan plan, FeatureEdit[] feet, in ObjectInstance m)
        {
            foreach (var f in feet) if (Moves(f, m)) return true;
            foreach (var f in plan.Plots) if (f.Footing && Moves(f, m)) return true;
            return false;
        }

        static bool Moves(in FeatureEdit foot, in ObjectInstance m) => foot.Under(m.X, m.Z) && foot.PadGap(m.X, m.Z, out _) > 0f;

        static void DropFeet(TownPlan plan)
        {
            for (int k = plan.Plots.Length - 1; k >= 0; k--)
            {
                if (!plan.Plots[k].Footing) continue;
                plan.Plots = Without(plan.Plots, k);
                plan.PlotDistricts = Without(plan.PlotDistricts, k);
                plan.PlotOrdinals = Without(plan.PlotOrdinals, k);
            }
        }

        FeatureEdit[] GateFeet(TownPlan plan, in ObjectInstance o)
        {
            var feet = new List<FeatureEdit>();
            float u = o.Size * Structures.TownGateU, clear = Math.Max(RoadHalfM, 0.5f * plan.LaneWidthM) + PadRoadM;
            for (int side = -1; side <= 1; side += 2)
            {
                float low = float.MaxValue, high = float.MinValue;
                for (int j = 0; j < 9; j++)
                {
                    GateAt(o, side * (Structures.GateHalfM + 0.5f * (j % 3) * Structures.GatePierM), 0.5f * (j / 3 - 1) * Structures.GateDeepM, out float x, out float z);
                    float up = GroundAt(detail, cm, x, z) - o.Y;
                    low = Math.Min(low, up);
                    high = Math.Max(high, up);
                }
                float least = -GateReach(o), most = GateUphillM * u;
                if (low >= least && high <= most) continue;
                GateAt(o, side * (Structures.GateHalfM - (plan.GateBed ? GateBedApronM : PadApronM) / u), 0f, out float ax, out float az);
                GateAt(o, side * (Structures.GateHalfM + Structures.GatePierM + PadApronM / u), 0f, out float bx, out float bz);
                float level = o.Y + Math.Max(least + GateFeetSpareM, Math.Min(most - GateFeetSpareM, 0.5f * (low + high)));
                var foot = new FeatureEdit
                {
                    Kind = FeatureEdit.Carve, Shape = FeatureEdit.Pad, R = 0.5f, T = GateFeetT, W = 0.5f * Structures.GateDeepM * u + PadApronM, F = FeatureEdit.PadFooting,
                    Ax = ax, Az = az, Bx = bx, Bz = bz, Ay = level, By = level,
                };
                if (Array.Exists(plan.Plots, e => RectGap(foot, e, e.T + foot.T) < e.T + foot.T) || !LevelPlot(foot, clear, TownStyle(plan), null, null, plan)) return Array.Empty<FeatureEdit>();
                feet.Add(foot);
            }
            return feet.ToArray();
        }

        float FootingAt(FeatureEdit[] plots, float x, float z)
        {
            foreach (var e in plots) if (e.Footing && e.PadGap(x, z, out float top) <= 0f) return top;
            return GroundAt(detail, cm, x, z);
        }

        byte GateStand(TownPlan plan, ref ObjectInstance o, out FeatureEdit[] feet)
        {
            feet = Array.Empty<FeatureEdit>();
            var t = lib.Towns[plan.Town];
            float u = o.Size * Structures.TownGateU, hz = 0.5f * Structures.GateDeepM, far = Structures.GateHalfM + Structures.GatePierM;
            GateAt(o, -far, 0f, out float ax, out float az);
            GateAt(o, far, 0f, out float bx, out float bz);
            foreach (var m in plan.Members)
                if (!IsTownWall(m.Def) && (float)Math.Sqrt(PointSegment2(m.X, m.Z, ax, az, bx, bz)) < footprint[m.Def] * m.Size + hz * u + t.GapM) return GateHouse;
            foreach (var (ox, oz, r) in OasisKeeps())
                if (PointSegment2(ox, oz, ax, az, bx, bz) < (r + hz * u) * (r + hz * u)) return GateHouse;
            SeatRange(detail, cm, SeatOf(o.Def, o.Variant), o, out _, out float high);
            float spare = SeatSpare(o, high) - GateSeatSpareM;
            if (spare < 0f) return GateSteep;
            if (!plan.GateFeet) o.Y -= Math.Max(0f, Math.Min(Math.Min(GateSinkM, spare), 0.02f - GateReach(o) - GateLow(o, GroundAt)));
            if (plan.GateFeet) feet = GateFeet(plan, o);
            byte pier = GatePiers(plan, o, feet);
            if (pier != GateStands) return pier;
            if (!GateHigh(o, GroundAt)) return GateSteep;
            for (int side = -1; side <= 1; side += 2)
            {
                GateAt(o, side * (far - 0.5f * Structures.GatePierM), 0f, out float x, out float z);
                if (!OffTerraces(plan, x, z, hz * u) || FeetWithin(x, z, 0.5f * plan.LaneWidthM + t.SetbackM)) return GateHouse;
            }
            return GateStands;
        }

        static float GateReach(in ObjectInstance o) => (Structures.GateFootM - GateBuryM) * o.Size * Structures.TownGateU;

        float GateOnBench(ref ObjectInstance o)
        {
            SeatRange(BenchGround, SeatOf(o.Def, o.Variant), o, out float low, out float high);
            if (high - low <= Structures.SeatM) o.Y = Math.Min(o.Y, low);
            o.Y -= Math.Max(0f, -GateReach(o) - Math.Min(low - o.Y, GateLow(o, BenchGround)));
            return high;
        }

        public string GateSeatFault(in ObjectInstance o)
        {
            SeatRange(BenchGround, SeatOf(o.Def, o.Variant), o, out float low, out float high);
            float loose = -Math.Min(low - o.Y, GateLow(o, BenchGround)) - GateReach(o);
            if (loose > 0.01f) return $" has a pier {loose:F2} m short of its ground";
            if (Buried(o, high)) return $" is buried {high - o.Y:F2} m at its highest seat";
            return GateHigh(o, BenchGround) ? null : $" leaves less than {Structures.GateClearM} m of clear height";
        }

        static float GateLow(in ObjectInstance o, Func<float, float, float> ground)
        {
            float low = float.MaxValue;
            for (int side = -1; side <= 1; side += 2)
                for (int i = 0; i <= 2; i++)
                    for (int j = -1; j <= 1; j++)
                    {
                        GateAt(o, side * (Structures.GateHalfM + 0.5f * i * Structures.GatePierM), 0.5f * j * Structures.GateDeepM, out float x, out float z);
                        low = Math.Min(low, ground(x, z) - o.Y);
                    }
            return low;
        }

        static bool GateHigh(in ObjectInstance o, Func<float, float, float> ground)
        {
            for (int i = -5; i <= 5; i++)
                for (int j = -3; j <= 3; j++)
                {
                    GateAt(o, 0.5f * i, 0.5f * j, out float x, out float z);
                    if (o.Y + Structures.GateBeamM * o.Size * Structures.TownGateU - ground(x, z) < Structures.GateClearM) return false;
                }
            return true;
        }

        byte GatePiers(TownPlan plan, in ObjectInstance o, FeatureEdit[] feet)
        {
            float u = o.Size * Structures.TownGateU, hz = 0.5f * Structures.GateDeepM;
            for (int side = -1; side <= 1; side += 2)
                for (int i = 0; i <= 2; i++)
                    for (int j = -1; j <= 1; j++)
                    {
                        GateAt(o, side * (Structures.GateHalfM + 0.5f * i * Structures.GatePierM), j * hz, out float x, out float z);
                        float up = FootingAt(feet, x, z) - o.Y;
                        if (InWater(x, z)) return GateWater;
                        if (up < -GateReach(o) || up > GateUphillM * u) return GateSteep;
                        if (Math.Min(plan.GateWay(x, z), plan.LaneGap(x, z, out _, out _)) < 0.5f * plan.LaneWidthM) return GateRoad;
                    }
            return GateStands;
        }

        public string GateFault(TownPlan plan)
        {
            var gates = GatesOf(plan);
            var cuts = plan.WallRoads();
            if (plan.GateM > 0f && townGate[plan.Town] >= 0)
                foreach (var c in cuts)
                    if (!gates.Exists(o => (c.X - o.X) * (c.X - o.X) + (c.Z - o.Z) * (c.Z - o.Z) < GateShifts * GateShifts)) return $"has a wall open at {c.X:F0},{c.Z:F0} with no gate: {GateWhys[GateWhy(plan, c)]}";
            foreach (var o in gates)
            {
                byte pier = GatePiers(plan, o, plan.Plots);
                if (pier != GateStands) return $"has a town gate at {o.X:F0},{o.Z:F0} whose pier fails: {GateWhys[pier]}";
                if (!cuts.Exists(c => (c.X - o.X) * (c.X - o.X) + (c.Z - o.Z) * (c.Z - o.Z) < GateShifts * GateShifts)) return $"has a town gate at {o.X:F0},{o.Z:F0} with no road through it";
                if (!GateHigh(o, GroundAt)) return $"has a town gate at {o.X:F0},{o.Z:F0} with less than {Structures.GateClearM} m of clear height";
            }
            return null;
        }

        bool GateFlank(TownPlan plan, int wall, in ObjectInstance gate, in RoadCut cut, List<RoadCut> cuts, int hand, List<int> drop, FeatureEdit[] feet)
        {
            var near = FlankWalls(plan, wall, cut, cuts, hand, drop);
            GateAt(gate, 1f, 0f, out float tx, out float tz);
            float sign = Turn(plan, cut, hand, tx, tz) > Turn(plan, cut, hand, gate.X, gate.Z) ? 1f : -1f, u = gate.Size * Structures.TownGateU, far = Structures.GateHalfM + Structures.GatePierM;
            var pl = lib.Objects[wall].Placement;
            float least = (Structures.WallSpan - Structures.WallOverlap) * pl.SizeMinM;
            var asks = new List<(float cost, int j, float ax, float az, float px, float pz)>();
            for (int j = 0; j < Math.Min(GateDrops, near.Count); j++)
            {
                FlankEnds(plan, near[j].at, cut, hand, out float ax, out float az, out float bx, out float bz);
                float ox = bx - ax, oz = bz - az, ol = (float)Math.Sqrt(ox * ox + oz * oz);
                for (int v = -1; v <= 1; v++)
                    for (int b = 0; b < 2; b++)
                    {
                        GateAt(gate, sign * (far - (b == 0 ? 0.35f : 0.95f)), v * GateSideM, out float px, out float pz);
                        float dx = ax - px, dz = az - pz, len = (float)Math.Sqrt(dx * dx + dz * dz);
                        if (len < 1f || len > GateRelayM) continue;
                        float bend = (dx * ox + dz * oz) / (len * ol);
                        GateIn(gate, ax, az, out float lx, out float lz);
                        GateIn(gate, px, pz, out float qx, out float qz);
                        float face = sign * (lx - qx) * u / len;
                        if (bend < GateKinkCos || face < GateKinkCos) continue;
                        float small = Math.Max(0f, least - len);
                        if (small > (b == 0 ? 1.2f : 0.6f) * u) continue;
                        asks.Add((4f * (1f - bend) + (1f - face) + 0.08f * j + small / least + 0.02f * Math.Abs(v), j, ax, az, px, pz));
                    }
            }
            return FlankRelay(plan, wall, near, asks, drop, feet);
        }

        static float Turn(TownPlan plan, in RoadCut cut, int hand, float x, float z)
        {
            float cx = cut.X - plan.X, cz = cut.Z - plan.Z, dx = x - plan.X, dz = z - plan.Z, dot = cx * dx + cz * dz;
            return dot <= 0f ? float.MaxValue : hand * (cx * dz - cz * dx) / dot;
        }

        static List<(float turn, int at)> FlankWalls(TownPlan plan, int wall, in RoadCut cut, List<RoadCut> cuts, int hand, List<int> drop)
        {
            float limit = float.MaxValue;
            foreach (var c in cuts)
            {
                float turn = Turn(plan, cut, hand, c.X, c.Z);
                if (turn > 1e-4f) limit = Math.Min(limit, 0.5f * turn);
            }
            var near = new List<(float turn, int at)>();
            for (int i = 0; i < plan.Members.Count; i++)
            {
                var m = plan.Members[i];
                if (m.Def != wall || drop.Contains(i)) continue;
                float turn = Turn(plan, cut, hand, m.X, m.Z);
                if (turn > 0f && turn < limit && (m.X - cut.X) * (m.X - cut.X) + (m.Z - cut.Z) * (m.Z - cut.Z) < GateWallsM * GateWallsM) near.Add((turn, i));
            }
            near.Sort();
            return near;
        }

        static void FlankEnds(TownPlan plan, int at, in RoadCut cut, int hand, out float ax, out float az, out float bx, out float bz)
        {
            WallEnds(plan.Members[at], out ax, out az, out bx, out bz);
            if (Turn(plan, cut, hand, bx, bz) < Turn(plan, cut, hand, ax, az)) (ax, az, bx, bz) = (bx, bz, ax, az);
        }

        bool FlankRelay(TownPlan plan, int wall, List<(float turn, int at)> near, List<(float cost, int j, float ax, float az, float px, float pz)> asks, List<int> drop, FeatureEdit[] feet)
        {
            float least = (Structures.WallSpan - Structures.WallOverlap) * lib.Objects[wall].Placement.SizeMinM, turn0 = WallTurnM(wall);
            asks.Sort();
            for (int part = WallTurnParts; part >= 0; part--) foreach (var a in asks)
            {
                int start = plan.Members.Count;
                float dx = a.px - a.ax, dz = a.pz - a.az, len = (float)Math.Sqrt(dx * dx + dz * dz);
                float end = Math.Max(len, least);
                if (!WallPieces(plan, wall, a.ax, a.az, dx / len, dz / len, -turn0 * part / WallTurnParts, end, true)) continue;
                bool inside = part == 0 || WallShut(plan.Members[near[a.j].at], plan.Members[start]);
                for (int k = start; k < plan.Members.Count; k++) inside &= plan.InsideGap(plan.Members[k].X, plan.Members[k].Z) >= -WorldChecks.TownWallSlackM && !Moved(plan, feet, plan.Members[k]);
                for (int k = a.j; k < near.Count; k++) inside &= !Moved(plan, feet, plan.Members[near[k].at]);
                if (!inside) { plan.Members.RemoveRange(start, plan.Members.Count - start); continue; }
                for (int k = 0; k < a.j; k++) drop.Add(near[k].at);
                return true;
            }
            return false;
        }

        static string GateChain(TownPlan plan, List<ObjectInstance> walls, in ObjectInstance gate, float sign, out float ex, out float ez)
        {
            float far = Structures.GateHalfM + Structures.GatePierM, deep = 0.5f * Structures.GateDeepM, body = 2f * Walk.Radius;
            ex = gate.X; ez = gate.Z;
            var seen = new HashSet<int>();
            int at = -1;
            float nx = 0f, nz = 0f, fx = 0f, fz = 0f;
            for (int i = 0; i < walls.Count && at < 0; i++)
            {
                WallEnds(walls[i], out float ax, out float az, out float bx, out float bz);
                for (int e = 0; e < 2 && at < 0; e++)
                {
                    GateIn(gate, e == 0 ? ax : bx, e == 0 ? az : bz, out float lx, out float lz);
                    if (sign * lx < Structures.GateHalfM || sign * lx > far || Math.Abs(lz) > deep) continue;
                    at = i;
                    (nx, nz, fx, fz) = e == 0 ? (ax, az, bx, bz) : (bx, bz, ax, az);
                }
            }
            while (at >= 0)
            {
                ex = nx; ez = nz;
                seen.Add(at);
                if (Math.Abs(plan.InsideGap(nx, nz)) < GateOnLineM && Math.Abs(plan.InsideGap(fx, fz)) < GateOnLineM) return null;
                at = -1;
                float best = body * body;
                float tx = fx, tz = fz, ox = nx, oz = nz, gx = 0f, gz = 0f, hx = 0f, hz = 0f;
                for (int i = 0; i < walls.Count; i++)
                {
                    if (seen.Contains(i)) continue;
                    WallEnds(walls[i], out float ax, out float az, out float bx, out float bz);
                    float near = PointSegment2(tx, tz, ax, az, bx, bz);
                    if (near >= best) continue;
                    best = near;
                    at = i;
                    (gx, gz, hx, hz) = (bx - ax) * (tx - ox) + (bz - az) * (tz - oz) > 0f ? (ax, az, bx, bz) : (bx, bz, ax, az);
                }
                (nx, nz, fx, fz) = (gx, gz, hx, hz);
                ex = tx; ez = tz;
            }
            return $"has a wall with a walkable gap beside the gate at {gate.X:F0},{gate.Z:F0}";
        }

        const float GateOnLineM = 0.3f;

        string GateGaps(TownPlan plan, List<ObjectInstance> walls, List<(float ax, float az, float bx, float bz)> spans)
        {
            foreach (var g in GatesOf(plan))
            {
                string gap = GateChain(plan, walls, g, -1f, out float ax, out float az) ?? "";
                if (gap.Length > 0) return gap;
                gap = GateChain(plan, walls, g, 1f, out float bx, out float bz);
                if (gap != null) return gap;
                ax -= plan.X; az -= plan.Z; bx -= plan.X; bz -= plan.Z;
                spans.Add(ax * bz - az * bx >= 0f ? (ax, az, bx, bz) : (bx, bz, ax, az));
            }
            return null;
        }

        static bool InSpan(List<(float ax, float az, float bx, float bz)> spans, float x, float z)
        {
            foreach (var (ax, az, bx, bz) in spans)
                if (ax * z - az * x >= 0f && x * bz - z * bx >= 0f && x * (ax + bx) + z * (az + bz) > 0f) return true;
            return false;
        }
    }
}
