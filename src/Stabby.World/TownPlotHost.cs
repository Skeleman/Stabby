using System;
using System.Collections.Generic;

namespace Stabby.World
{
    sealed class StreetHost : PlotHost
    {
        public const float ReachM = 24f;
        readonly TownStreetPlan p;
        readonly StreetIndex index;

        public StreetHost(TownStreetPlan p, StreetIndex index, TownDef t)
        {
            this.p = p;
            this.index = index;
            LaneWidthM = t.LaneWidthM;
        }

        public override float InsideGap(float x, float z)
        {
            int c = p.CellAt(x, z);
            return c >= 0 && p.Extent[c] ? float.MaxValue : -1f;
        }

        public override float GateGap(float x, float z) => float.MaxValue;
        public override float LaneGap(float x, float z, out float qx, out float qz) => index.Gap(x, z, ReachM, out qx, out qz);
        public StreetHost Bare(TownDef t) => new StreetHost(p, index, t);
    }

    public sealed partial class ObjectField
    {
        public static ObjectField WithoutTowns(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, ObjectLibrary lib, ObjectInstance[] found, FieldCaches c) =>
            new ObjectField(w, detail, Array.FindAll(edits, e => e.Shape != FeatureEdit.Pad && e.Shape != FeatureEdit.Trail), lib, found).Adopt(new FieldCaches
            {
                BogPools = c.BogPools, QuicksandPools = c.QuicksandPools, OasisPools = c.OasisPools, Roads = Array.Empty<RoadSegment>(), Sites = c.Sites, SiteChunks = c.SiteChunks,
                Plans = Array.Empty<TownPlan>(), Towns = c.Towns, HotX = c.HotX, HotZ = c.HotZ, HotR = c.HotR,
            });

        static bool Natural(in FeatureEdit e) => e.Shape != FeatureEdit.Pad && e.Shape != FeatureEdit.Trail && e.Shape != FeatureEdit.Vault && !e.Link;

        FeatureEdit[] NearEdits(TownStreetPlan p)
        {
            float x = p.OriginX, z = p.OriginZ, side = p.Side * p.CellM;
            return Array.FindAll(edits, e => Natural(e) && e.MinX < x + side && e.MaxX > x && e.MinZ < z + side && e.MaxZ > z);
        }

        public TownPlotPlan LayTown(int town, int landmark, ulong key, float x, float z, int buildings, float[] rings, float[] arrivals, int hub, List<TownPlan> built, out TownStreetPlan p, out TownPlan plan)
        {
            var plots = LayStreets(town, landmark, key, x, z, buildings, rings, arrivals, out p, out plan);
            bool walled = Walled(plan, hub);
            if (!walled && RingLine(plan, TownStreets.BandM(buildings), out float inset) is { } line)
            {
                var held = LayStreets(town, landmark, key, x, z, buildings, rings, arrivals, out var q, out var next, (px, pz) => line.InsideGap(px, pz) < inset);
                if (next.X == plan.X && next.Z == plan.Z) (next.WallWalks, next.WallGrounds) = (plan.WallWalks, plan.WallGrounds);
                walled = (Walled(next, hub) || Walled(next, hub, line)) && next.WallAsked;
                Fallbacks.Add(Fallbacks.WallsRelaid);
                if (walled) (plots, p, plan) = (held, q, next);
            }
            Fallbacks.Add(Fallbacks.WallsOpen, !walled);
            Furnish(plan, built);
            return plots;
        }

        public TownPlotPlan LayStreets(int town, int landmark, ulong key, float x, float z, int buildings, float[] rings, float[] arrivals, out TownStreetPlan p, out TownPlan plan, Func<float, float, bool> bare = null)
        {
            var t = lib.Towns[town];
            var plots = CutStreets(t, landmark, key, x, z, buildings, buildings, rings, arrivals, bare, out p, out var kit);
            for (int grow = 1, lots = buildings; grow <= MostGrowths && Homes(plots) < buildings && p.BuiltM2 >= p.WantedM2; grow++)
            {
                lots += buildings - Homes(plots);
                var wider = CutStreets(t, landmark, key, x, z, buildings, lots, rings, arrivals, bare, out var q, out var next);
                if (Homes(wider) <= Homes(plots)) continue;
                plots = wider; p = q; kit = next;
            }
            Fallbacks.Enter("towns/grounds");
            TownStreets.DropIdle(p, plots);
            plan = StreetTown(p, detail, lib, town, landmark);
            plan.QuarterRoles = kit.QuarterRoles;
            Settle(p, plan, plots);
            Fallbacks.Leave("towns/grounds");
            return plots;
        }

        const int MostGrowths = 3;

        static int Homes(TownPlotPlan plots)
        {
            int n = 0;
            foreach (var q in plots.Plots) if (q.Building >= 0 && !q.House.Prop) n++;
            return n;
        }

        TownPlotPlan CutStreets(TownDef t, int landmark, ulong key, float x, float z, int buildings, int lots, float[] rings, float[] arrivals, Func<float, float, bool> bare, out TownStreetPlan p, out StreetKit kit)
        {
            p = TownStreets.Plan(w, detail, Rivers, key, x, z, buildings, rings, arrivals, keeps: StreetKeeps(t, x, z, TownStreets.HalfM(buildings)), front: t.Waterfront, lots: lots, bare: bare);
            Fallbacks.Enter("towns/plots");
            kit = StreetKit(p, t, landmark);
            var plots = TownPlots.Cut(p, TownPlots.Key(w, key), kit, rings, buildings, Stands(p, t));
            Fallbacks.Leave("towns/plots", plots.Plots.Length);
            Fallbacks.Enter("towns/seats");
            SeatPlots(p, plots, t);
            Fallbacks.Leave("towns/seats", plots.Buildings.Count);
            return plots;
        }

        bool SeatsLandmark(TownDef t, int landmark, ulong key, float x, float z)
        {
            var plots = CutStreets(t, landmark, key, x, z, t.Buildings, t.Buildings, t.Rings, null, null, out _, out var kit);
            return kit.Landmark == null || Array.Exists(plots.Plots, q => q.Landmark && q.Building >= 0);
        }

        public Func<TownPlot[], bool[]> Stands(TownStreetPlan p, TownDef t)
        {
            var index = new StreetIndex(p, JoinedLanes(p, StreetRadius(p, p.X, p.Z), out _, out _));
            var others = NearEdits(p);
            Keeps();
            float clear = Math.Max(RoadHalfM, 0.5f * t.LaneWidthM) + PadRoadM;
            int style = StyleAt(p.X, p.Z);
            return plots =>
            {
                var host = new StreetHost(p, index, t);
                var stood = new bool[plots.Length];
                for (int i = 0; i < plots.Length; i++) stood[i] = SeatOn(p, host, t, ref plots[i]) == TownPlot.Built;
                var stand = BuildingPlots(host);
                DropUnplotted(host, stand);
                var pads = new List<FeatureEdit>();
                for (int i = 0; i < plots.Length; i++)
                {
                    var q = plots[i];
                    if (!stood[i] || !(stood[i] = host.Members.Exists(o => o.X == q.Bx && o.Z == q.Bz))) continue;
                    int at = Array.FindIndex(stand, e => !e.Tread && e.Under(q.Bx, q.Bz) && e.PadGap(q.Bx, q.Bz, out _) <= 0f);
                    stood[i] = at < 0 || LevelPlot(stand[at], clear, style, others, pads, host);
                }
                return stood;
            };
        }

        public void SeatPlots(TownStreetPlan p, TownPlotPlan plots, TownDef t)
        {
            var cut = (TownPlot[])plots.Plots.Clone();
            for (int owed = 0, last = int.MaxValue, least = 0; ;)
            {
                int unseated = SeatPlots(p, plots, t, owed, least, out int shown, out int homes) - owed;
                if (unseated <= 0 || unseated >= last)
                {
                    int kinds = TownPlots.Kinds(homes);
                    if (homes < 2 || shown >= kinds || least >= kinds) return;
                    (last, least) = (int.MaxValue, kinds);
                }
                else
                {
                    last = unseated;
                    owed += unseated;
                }
                cut.CopyTo(plots.Plots, 0);
            }
        }

        int SeatPlots(TownStreetPlan p, TownPlotPlan plots, TownDef t, int owed, int least, out int shown, out int homes)
        {
            var index = new StreetIndex(p, JoinedLanes(p, StreetRadius(p, p.X, p.Z), out _, out _));
            var others = NearEdits(p);
            var all = new List<FeatureEdit>();
            Keeps();
            float clear = Math.Max(RoadHalfM, 0.5f * t.LaneWidthM) + PadRoadM;
            int style = StyleAt(p.X, p.Z);
            plots.Buildings.Clear();
            plots.PadFails = plots.Dropped = plots.Padded = plots.Levelled = plots.Walled = 0;
            var looks = new int[plots.Kit.Houses.Length];
            int homesWanted = 0;
            foreach (var block in plots.Blocks)
            {
                int single = 0, civic = 0;
                for (int i = block.First; i < block.First + block.Count; i++)
                {
                    if (Array.IndexOf(plots.Kit.Houses, plots.Plots[i].House) >= 0) single++;
                    else if (plots.Plots[i].House.Civic && !plots.Plots[i].House.Prop) civic++;
                }
                homesWanted += Math.Max(0, Math.Min(single, block.Lots - civic));
            }
            plots.Kinds = Math.Max(least, TownPlots.Kinds(homesWanted));
            void Count(int[] uses, int i)
            {
                int look = Array.IndexOf(plots.Kit.Houses, plots.Plots[i].House);
                if (look >= 0) uses[look]++;
            }
            for (int b = 0; b < plots.Blocks.Length; b++)
            {
                var block = plots.Blocks[b];
                int lots = block.Lots + owed;
                var pads = new List<FeatureEdit>();
                var host = new StreetHost(p, index, t);
                var order = new List<int>();
                for (int i = block.First; i < block.First + block.Count; i++)
                {
                    plots.Plots[i].Building = plots.Plots[i].Pad = -1;
                    plots.Plots[i].Level = false;
                    if (plots.Plots[i].Reason == TownPlot.Spare) order.Add(i);
                }
                int standing = 0;
                float Out(int i) => (plots.Plots[i].X - p.X) * (plots.Plots[i].X - p.X) + (plots.Plots[i].Z - p.Z) * (plots.Plots[i].Z - p.Z);
                var inner = new Dictionary<int, int>();
                foreach (int i in order)
                    if (!inner.TryGetValue(plots.Plots[i].Row, out int k) || Out(i) < Out(k)) inner[plots.Plots[i].Row] = i;
                int Lead(int i) => plots.Plots[i].Row > 0 ? inner[plots.Plots[i].Row] : i;
                order.Sort((u, v) =>
                {
                    int a = Lead(u), b = Lead(v);
                    if (plots.Plots[u].Order != plots.Plots[v].Order) return plots.Plots[u].Order.CompareTo(plots.Plots[v].Order);
                    if (a == b) return Math.Abs(u - a) != Math.Abs(v - a) ? Math.Abs(u - a).CompareTo(Math.Abs(v - a)) : u.CompareTo(v);
                    return Out(a) != Out(b) ? Out(a).CompareTo(Out(b)) : a.CompareTo(b);
                });
                var seated = new List<int>();
                var failed = new List<int>();
                FeatureEdit[] stand;
                bool EndRows()
                {
                    var bare = new List<(int plot, int sides)>();
                    foreach (int i in seated)
                    {
                        if (plots.Plots[i].Row == 0) continue;
                        int sides = RowBare(plots.Plots, i, seated);
                        if ((sides & ~Structures.RowOpenSides(plots.Plots[i].House.Variant)) != 0) bare.Add((i, sides));
                    }
                    foreach (var (i, sides) in bare)
                    {
                        if (RowEnd(plots.Kit, ref plots.Plots[i], sides)) continue;
                        plots.Plots[i].Reason = TownPlot.NoPad;
                        plots.Plots[i].Pad = -1;
                        seated.Remove(i);
                        standing--;
                    }
                    return bare.Count > 0;
                }
                for (int next = 0; ;)
                {
                    for (; next < order.Count && (standing < lots || plots.Plots[order[next]].Landmark || plots.Plots[order[next]].House.Prop); next++)
                    {
                        bool rowed = plots.Plots[order[next]].Row > 0;
                        if (rowed && !RowMayStand(plots.Plots, order[next], seated, lots - standing)) continue;
                        var asCut = plots.Plots[order[next]];
                        var uses = (int[])looks.Clone();
                        foreach (int i in seated) Count(uses, i);
                        var refused = new List<StreetHouse>();
                        bool built = false, own = false;
                        while (!built && !own)
                        {
                            ref var q = ref plots.Plots[order[next]];
                            q = asCut;
                            if (!rowed) q = TownPlots.Look(plots, block, order[next], uses, refused);
                            own = q.House == asCut.House;
                            built = SeatOn(p, host, t, ref q) == TownPlot.Built;
                            refused.Add(q.House);
                        }
                        if (!built) continue;
                        seated.Add(order[next]);
                        if (!plots.Plots[order[next]].House.Prop) standing++;
                    }
                    stand = BuildingPlots(host);
                    if (DropUnplotted(host, stand))
                    {
                        for (int k = seated.Count - 1; k >= 0; k--)
                        {
                            var q = plots.Plots[seated[k]];
                            if (host.Members.Exists(o => o.X == q.Bx && o.Z == q.Bz)) continue;
                            host.Terraces.RemoveAll(e => e.PadGap(q.Bx, q.Bz, out _) <= 0f);
                            plots.Plots[seated[k]].Reason = TownPlot.NoPad;
                            plots.Plots[seated[k]].Pad = -1;
                            plots.Dropped++;
                            if (!q.House.Prop) standing--;
                            seated.RemoveAt(k);
                        }
                        continue;
                    }
                    pads.Clear();
                    failed.Clear();
                    foreach (int i in seated)
                    {
                        ref var q = ref plots.Plots[i];
                        float x = q.Bx, z = q.Bz;
                        int at = Array.FindIndex(stand, e => !e.Tread && e.Under(x, z) && e.PadGap(x, z, out _) <= 0f);
                        q.Pad = -1;
                        if (at < 0) continue;
                        if (LevelPlot(stand[at], clear, style, others, pads, host)) q.Pad = pads.Count - 2;
                        else failed.Add(i);
                    }
                    int twin = failed.Count == 0 ? TownPlots.Twins(plots.Plots, seated) : -1;
                    if (twin >= 0) failed.Add(twin);
                    if (failed.Count == 0)
                    {
                        if (!EndRows()) break;
                        host = new StreetHost(p, index, t);
                        seated.RemoveAll(i =>
                        {
                            if (SeatOn(p, host, t, ref plots.Plots[i]) == TownPlot.Built) return false;
                            if (!plots.Plots[i].House.Prop) standing--;
                            return true;
                        });
                        continue;
                    }
                    foreach (int i in failed)
                    {
                        float x = plots.Plots[i].Bx, z = plots.Plots[i].Bz;
                        host.Members.RemoveAll(o => o.X == x && o.Z == z);
                        host.Terraces.RemoveAll(e => e.PadGap(x, z, out _) <= 0f);
                        plots.Plots[i].Reason = twin < 0 ? TownPlot.NoPad : TownPlot.NoFit;
                        plots.Plots[i].Pad = -1;
                        if (twin < 0) plots.PadFails++;
                        if (!plots.Plots[i].House.Prop) standing--;
                        seated.Remove(i);
                    }
                }
                foreach (int i in seated)
                {
                    Count(looks, i);
                    ref var q = ref plots.Plots[i];
                    float x = q.Bx, z = q.Bz;
                    var held = host.Members.Find(o => o.X == x && o.Z == z);
                    q.Building = plots.Buildings.Count;
                    plots.Buildings.Add(held);
                    q.Level = q.Pad < 0 && (!Plotted(held.Def) || SeatedLevel(held));
                    if (q.Pad < 0) continue;
                    plots.Padded++;
                    var pad = pads[q.Pad];
                    q.Pad += all.Count;
                    float moved = 0f;
                    for (int k = 0; k < 12; k++)
                    {
                        var s = PadSide.Of(pad, k / 3);
                        float px = s.X(s.Reach, s.Lo + 0.5f * (k % 3) * (s.Hi - s.Lo)), pz = s.Z(s.Reach, s.Lo + 0.5f * (k % 3) * (s.Hi - s.Lo));
                        moved = Math.Max(moved, Math.Abs(GroundAt(detail, cm, px, pz) - s.Top(pad, px, pz)));
                    }
                    if (pad.PadCuts != 0 || pad.PadFills != 0) plots.Walled++;
                    else if (moved > EdgeRule.TinyM) plots.Levelled++;
                }
                all.AddRange(pads);
                owed = Math.Max(0, lots - standing);
            }
            plots.Pads = all.ToArray();
            shown = homes = 0;
            foreach (int uses in looks)
            {
                homes += uses;
                if (uses > 0) shown++;
            }
            return owed;
        }

        public static TownPlan StreetTown(TownStreetPlan p, TerrainDetail detail, ObjectLibrary lib, int town, int landmark)
        {
            var t = lib.Towns[town];
            var plan = new TownPlan { Town = town, Tier = t.Tier, Landmark = landmark, X = p.X, Z = p.Z, Ux = 1f, LaneWidthM = t.LaneWidthM, Edge = new float[TownPlan.Rays] };
            plan.Radius = plan.WallM = StreetRadius(p, p.X, p.Z);
            plan.Lanes = JoinedLanes(p, plan.Radius, out var classes, out var cuts);
            plan.LaneClass = classes;
            ReachLanes(plan);
            PaveOver(detail, plan);
            plan.Arrivals = GatesOf(cuts, plan);
            return plan;
        }

        static float StreetRadius(TownStreetPlan p, float x, float z)
        {
            float radius = 0f;
            for (int c = 0; c < p.Extent.Length; c++)
            {
                if (!p.Extent[c]) continue;
                float dx = p.OriginX + (c % p.Side + 0.5f) * p.CellM - x, dz = p.OriginZ + (c / p.Side + 0.5f) * p.CellM - z;
                radius = Math.Max(radius, (float)Math.Sqrt(dx * dx + dz * dz) + p.CellM);
            }
            foreach (var line in WaterChains(p))
                for (int i = 0; i < line.Count; i++)
                {
                    float dx = line.Pts[2 * i] - x, dz = line.Pts[2 * i + 1] - z;
                    radius = Math.Max(radius, (float)Math.Sqrt(dx * dx + dz * dz) + p.CellM);
                }
            return radius;
        }

        const float OutlineStepM = 0.5f;
        const float StreetBendM = Stabby.World.StreetKit.SlackM;

        static float[] JoinedLanes(TownStreetPlan p, float radiusM, out StreetClass[] classes, out List<float> cuts)
        {
            var kinds = new List<StreetClass>();
            var uses = new Dictionary<(float, float), int>();
            for (int i = 0; i < p.Points.Length; i += 2)
            {
                uses.TryGetValue((p.Points[i], p.Points[i + 1]), out int n);
                uses[(p.Points[i], p.Points[i + 1])] = n + 1;
            }
            var lanes = new List<float>();
            var reached = new HashSet<(float x, float z)> { (p.X, p.Z) };
            var left = new List<(int a, int b)>();
            var mains = new List<int>();
            float band = (p.Side / 2 - 3f) * p.CellM - 0.5f;
            bool AtBand(int i) => (p.Points[2 * i] - p.X) * (p.Points[2 * i] - p.X) + (p.Points[2 * i + 1] - p.Z) * (p.Points[2 * i + 1] - p.Z) >= band * band;
            bool Inside(int i) => (p.Points[2 * i] - p.X) * (p.Points[2 * i] - p.X) + (p.Points[2 * i + 1] - p.Z) * (p.Points[2 * i + 1] - p.Z) <= radiusM * radiusM;
            for (int k = 0; k < p.Streets; k++)
            {
                int a = p.StreetStart[k], b = p.StreetStart[k + 1] - 1;
                while (a < b && !Inside(a) && !Joins(a)) a++;
                while (b > a && !Inside(b) && !Joins(b)) b--;
                if (p.Role[k] is StreetClass.Main or StreetClass.Spine)
                {
                    if (a > p.StreetStart[k] || AtBand(a) && !Joins(a)) mains.Add(a);
                    if (b < p.StreetStart[k + 1] - 1 || AtBand(b) && !Joins(b)) mains.Add(b);
                }
                if (b > a) left.Add((a, b));
            }
            void Piece(int a, int b)
            {
                lanes.Add(p.Points[2 * a]); lanes.Add(p.Points[2 * a + 1]); lanes.Add(p.Points[2 * b]); lanes.Add(p.Points[2 * b + 1]);
                kinds.Add(p.SegClass[Math.Min(a, b)]);
                reached.Add((p.Points[2 * a], p.Points[2 * a + 1])); reached.Add((p.Points[2 * b], p.Points[2 * b + 1]));
            }
            bool Joins(int i) => uses[(p.Points[2 * i], p.Points[2 * i + 1])] > 1;
            bool Straight(int a, int b)
            {
                for (int i = Math.Min(a, b) + 1; i < Math.Max(a, b); i++)
                    if (Joins(i) || p.SegClass[i] != p.SegClass[i - 1] || TownStreets.MayStep(p.SegClass[i]) && (Joins(i - 1) || Joins(i + 1))
                        || PointSegment2(p.Points[2 * i], p.Points[2 * i + 1], p.Points[2 * a], p.Points[2 * a + 1], p.Points[2 * b], p.Points[2 * b + 1]) > StreetBendM * StreetBendM) return false;
                return true;
            }
            void Run(int from, int to)
            {
                for (int a = from, way = Math.Sign(to - from), b; a != to; a = b)
                {
                    b = a + way;
                    while (b != to && Straight(a, b + way)) b += way;
                    Piece(a, b);
                }
            }
            for (bool all = false; left.Count > 0;)
            {
                int had = left.Count;
                left.RemoveAll(s =>
                {
                    int at = s.a;
                    while (at <= s.b && !reached.Contains((p.Points[2 * at], p.Points[2 * at + 1]))) at++;
                    if (at > s.b && !all) return false;
                    if (at > s.b) at = s.a;
                    Run(at, s.b);
                    Run(at, s.a);
                    return true;
                });
                all = left.Count == had;
            }
            classes = kinds.ToArray();
            cuts = new List<float>();
            foreach (int i in mains)
                if (reached.Contains((p.Points[2 * i], p.Points[2 * i + 1]))) { cuts.Add(p.Points[2 * i]); cuts.Add(p.Points[2 * i + 1]); }
            return lanes.ToArray();
        }

        static float Steepest(TerrainDetail detail, TownPlan plan, int k)
        {
            var l = plan.Lanes;
            int pieces = LanePieces(l[k], l[k + 1], l[k + 2], l[k + 3]);
            float most = 0f;
            for (int i = 0; i < pieces; i++) most = Math.Max(most, StreetClimb(detail, plan, k, (i + 0.5f) / pieces));
            return most;
        }

        static void KeepGrades(TerrainDetail detail, TownPlan plan)
        {
            for (int k = 0; k < plan.Lanes.Length; k += 4)
            {
                var c = plan.LaneClass[k / 4];
                float cap = TownStreets.GradeCap(c);
                if (TownStreets.MayStep(c) || float.IsInfinity(cap)) continue;
                float most = Steepest(detail, plan, k);
                if (most > cap) plan.LaneClass[k / 4] = most > TownStreets.GradeCap(StreetClass.Lane) ? StreetClass.Stair : StreetClass.Lane;
            }
        }

        static void PaveOver(TerrainDetail detail, TownPlan plan)
        {
            var l = plan.Lanes;
            KeepGrades(detail, plan);
            var mains = new Dictionary<(float, float), StreetClass>();
            for (int k = 0; k < l.Length; k += 2)
                if (!TownStreets.MayStep(plan.LaneClass[k / 4])) mains[(l[k], l[k + 1])] = plan.LaneClass[k / 4] == StreetClass.Waterside ? StreetClass.Main : plan.LaneClass[k / 4];
            for (int k = 0; k < l.Length; k += 4)
                if (plan.LaneClass[k / 4] == StreetClass.Cross && (mains.TryGetValue((l[k], l[k + 1]), out var main) || mains.TryGetValue((l[k + 2], l[k + 3]), out main))
                    && Steepest(detail, plan, k) <= TownStreets.GradeCap(main)) plan.LaneClass[k / 4] = main;
            plan.LaneClass = (StreetClass[])plan.LaneClass.Clone();
        }

        public float[] StreetKeeps(TownDef t, float x, float z, float halfM)
        {
            var o = new List<float>();
            float clear = 0.5f * t.LaneWidthM + FootClearM + TownStreets.CellM;
            void Keep(float x0, float z0, float x1, float z1, float r)
            {
                if (x0 - r < x + halfM && x1 + r > x - halfM && z0 - r < z + halfM && z1 + r > z - halfM) o.AddRange(new[] { x0, z0, x1, z1, r });
            }
            foreach (var (ox, oz, r) in OasisKeeps()) Keep(ox, oz, ox, oz, r + clear);
            foreach (var (site, r) in Keeps()) Keep(site.X, site.Z, site.X, site.Z, r + clear);
            foreach (var f in edits)
                if (Natural(f) && !f.Oasis)
                {
                    f.FootBox(out float x0, out float z0, out float x1, out float z1);
                    Keep(x0, z0, x1, z1, clear);
                }
            return o.ToArray();
        }

        public void Settle(TownStreetPlan p, TownPlan plan, TownPlotPlan plots)
        {
            plan.Members.AddRange(plots.Buildings);
            plan.Plots = new FeatureEdit[plots.Pads.Length / 2];
            for (int k = 0; k < plan.Plots.Length; k++) plan.Plots[k] = plots.Pads[2 * k];
            EndLanes(plan);
            plan.People = TownPeople(plan.Landmark, plan.X, plan.Z);
            var strips = new List<RoadSegment>();
            var bank = Waterside(p, plan, strips);
            Array.Resize(ref plan.Plots, plan.Plots.Length + bank.Count);
            bank.CopyTo(plan.Plots, plan.Plots.Length - bank.Count);
            LayGrounds(p, plan, plots, strips);
            Name(plan, plots);
            Recentre(p, plan);
            Enclose(plan);
        }

        const float CentreStepM = 2f;

        void Recentre(TownStreetPlan p, TownPlan plan)
        {
            float mx = 0f, mz = 0f;
            int homes = 0;
            foreach (var m in plan.Members)
                if (!IsTownWall(m.Def)) { mx += m.X; mz += m.Z; homes++; }
            if (homes == 0 || AmongHomes(plan, plan.X, plan.Z)) return;
            float x = mx /= homes, z = mz /= homes, best = float.MaxValue, reach = lib.Towns[plan.Town].WaterM;
            for (int k = 0; k < plan.Lanes.Length; k += 4)
            {
                float ax = plan.Lanes[k], az = plan.Lanes[k + 1], bx = plan.Lanes[k + 2] - ax, bz = plan.Lanes[k + 3] - az, l2 = bx * bx + bz * bz;
                float t = l2 > 0f ? Math.Max(0f, Math.Min(1f, ((mx - ax) * bx + (mz - az) * bz) / l2)) : 0f, px = ax + t * bx, pz = az + t * bz;
                float d2 = (px - mx) * (px - mx) + (pz - mz) * (pz - mz);
                if (d2 < best && AmongHomes(plan, px, pz)) { best = d2; x = px; z = pz; }
            }
            if (TownWater(x, z, reach) > reach)
            {
                best = float.MaxValue;
                for (int k = 0; k < plan.Lanes.Length; k += 4)
                {
                    float ax = plan.Lanes[k], az = plan.Lanes[k + 1], bx = plan.Lanes[k + 2] - ax, bz = plan.Lanes[k + 3] - az;
                    int steps = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(bx * bx + bz * bz) / CentreStepM));
                    for (int j = 0; j <= steps; j++)
                    {
                        float px = ax + bx * j / steps, pz = az + bz * j / steps, d2 = (px - mx) * (px - mx) + (pz - mz) * (pz - mz);
                        if (d2 < best && AmongHomes(plan, px, pz) && TownWater(px, pz, reach) <= reach) { best = d2; x = px; z = pz; }
                    }
                }
            }
            plan.X = x;
            plan.Z = z;
            plan.Radius = plan.WallM = StreetRadius(p, x, z);
            ReachLanes(plan);
        }

        static void ReachLanes(TownPlan plan)
        {
            for (int i = 0; i < plan.Lanes.Length; i += 2)
                plan.Radius = Math.Max(plan.Radius, (float)Math.Sqrt((plan.Lanes[i] - plan.X) * (plan.Lanes[i] - plan.X) + (plan.Lanes[i + 1] - plan.Z) * (plan.Lanes[i + 1] - plan.Z)));
        }

        public bool AmongHomes(TownPlan plan, float x, float z)
        {
            for (int k = 0; k < TownPlan.Rays; k++)
            {
                float c = Structures.Cos16(k), s = Structures.Sin16(k), most = float.MinValue;
                foreach (var m in plan.Members)
                    if (!IsTownWall(m.Def)) most = Math.Max(most, (m.X - x) * c + (m.Z - z) * s + footprint[m.Def] * m.Size);
                if (most < 0f) return false;
            }
            return true;
        }

        static void Name(TownPlan plan, TownPlotPlan plots)
        {
            int built = plots.Pads.Length / 2;
            var next = new Dictionary<int, int>();
            plan.MemberDistricts = new int[plots.Buildings.Count];
            plan.MemberPlots = new int[plots.Buildings.Count];
            plan.PlotDistricts = new int[plan.Plots.Length];
            plan.PlotOrdinals = new int[plan.Plots.Length];
            for (int i = 0; i < plan.Plots.Length; i++)
            {
                plan.PlotDistricts[i] = -1;
                plan.PlotOrdinals[i] = i - built;
            }
            foreach (var q in plots.Plots)
            {
                next.TryGetValue(q.Quarter, out int at);
                next[q.Quarter] = at + 1;
                if (q.Building < 0) continue;
                plan.MemberDistricts[q.Building] = q.Quarter;
                plan.MemberPlots[q.Building] = at;
                if (q.Pad < 0 || plan.PlotDistricts[q.Pad / 2] >= 0) continue;
                plan.PlotDistricts[q.Pad / 2] = q.Quarter;
                plan.PlotOrdinals[q.Pad / 2] = at;
            }
        }

        const float GateApartM = 4f * RoadHalfM;

        static float[] GatesOf(List<float> cuts, TownPlan plan)
        {
            var found = new List<float>();
            void Gate(float x, float z)
            {
                for (int k = 0; k < found.Count; k += 2)
                    if ((found[k] - x) * (found[k] - x) + (found[k + 1] - z) * (found[k + 1] - z) < GateApartM * GateApartM) return;
                found.Add(x);
                found.Add(z);
            }
            for (int k = 0; k < cuts.Count; k += 2) Gate(cuts[k], cuts[k + 1]);
            if (found.Count > 0) return found.ToArray();
            float far = -1f, fx = plan.X, fz = plan.Z;
            for (int k = 0; k + 1 < plan.Lanes.Length; k += 2)
            {
                float dx = plan.Lanes[k] - plan.X, dz = plan.Lanes[k + 1] - plan.Z, d2 = dx * dx + dz * dz;
                if (d2 > far) { far = d2; fx = plan.Lanes[k]; fz = plan.Lanes[k + 1]; }
            }
            Gate(fx, fz);
            return found.ToArray();
        }

        public void Finish(TownPlan plan, int hub, List<TownPlan> built)
        {
            Fallbacks.Add(Fallbacks.WallsOpen, !Walled(plan, hub));
            Furnish(plan, built);
        }

        bool Walled(TownPlan plan, int hub, TownPlan line = null)
        {
            SiteQuality(plan.X, plan.Z, hub, out plan.Resource, out plan.MineX, out plan.MineZ);
            plan.Terraces.Clear();
            plan.Terraces.AddRange(plan.Plots);
            WallTown(plan, lib.Towns[plan.Town], hub, line);
            return !plan.WallAsked || plan.GateM > 0f;
        }

        void Furnish(TownPlan plan, List<TownPlan> built)
        {
            var t = lib.Towns[plan.Town];
            plan.WallWalks = null;
            plan.WallGrounds = null;
            FarmFields(plan, t);
            LaneLights(plan, t, string.IsNullOrEmpty(t.LaneLight) ? -1 : lib.Objects.FindIndex(o => o.Id == t.LaneLight));
            Fallbacks.Enter("towns/works");
            TownWorks(plan, built);
            Fallbacks.Leave("towns/works");
            Fallbacks.Enter("towns/gardens");
            TownGardens(plan);
            Fallbacks.Leave("towns/gardens");
            WallTops(plan);
            YardWalls(plan);
            Fallbacks.Enter("towns/anchors");
            Unplaced(ref plan.MemberDistricts, plan.Members.Count);
            Unplaced(ref plan.MemberPlots, plan.Members.Count);
            TownAnchors.Assign(plan, lib);
            Fallbacks.Leave("towns/anchors");
        }

        static void Unplaced(ref int[] of, int count)
        {
            int had = of.Length;
            Array.Resize(ref of, count);
            for (int i = had; i < count; i++) of[i] = -1;
        }

        void DropArrival(TownPlan plan, in RoadCut cut)
        {
            int at = 0;
            float best = float.MaxValue;
            for (int g = 0; g < plan.Gates; g++)
            {
                float dx = plan.Arrivals[2 * g] - cut.X, dz = plan.Arrivals[2 * g + 1] - cut.Z, d2 = dx * dx + dz * dz;
                if (d2 < best) { best = d2; at = g; }
            }
            var kept = new List<float>(plan.Arrivals);
            kept.RemoveRange(2 * at, 2);
            plan.Arrivals = kept.ToArray();
            EndLanes(plan);
        }

        void WallTown(TownPlan plan, TownDef t, int hub, TownPlan line)
        {
            int d = townWall[plan.Town];
            plan.GateM = 0f;
            plan.WallAsked = d >= 0 && t.GateM > 0f && (t.Tier >= TownWallTier || TownPlan.Defended(plan.Resource) || hub > 0);
            if (plan.WallAsked)
            {
                float size = lib.Objects[d].Placement.SizeMaxM, off = t.WallGapM + TownWallHalf(d, size);
                var edge = (float[])plan.Edge.Clone();
                float radius = plan.Radius;
                int members = plan.Members.Count;
                plan.Works.RemoveAll(o => IsTownGate(o.Def));
                DropFeet(plan);
                plan.GateFeet = plan.GateBed = plan.WallFar = false;
                bool round = false;
                float[] Tight(bool lean)
                {
                    var from = line == null ? edge : Array.ConvertAll(line.Edge, r => r - off);
                    plan.Edge = (float[])from.Clone();
                    if (line != null) TakeMembers(plan);
                    TakeGround(plan, t, WallClear(plan, d), lean);
                    for (int k = 0; k < TownPlan.Rays; k++) plan.Edge[k] = line != null && plan.Edge[k] == from[k] ? line.Edge[k] : plan.Edge[k] + off;
                    for (bool more = round; more;)
                    {
                        more = false;
                        foreach (var (site, r) in Keeps())
                        {
                            float reach = SiteRadius(site) + r + TownWallHalf(d, size), gap = plan.InsideGap(site.X, site.Z);
                            if (gap <= -reach || gap >= reach) continue;
                            plan.Take(site.X, site.Z, reach, OutlineStepM);
                            more = true;
                        }
                    }
                    return (float[])plan.Edge.Clone();
                }
                var tight = Tight(false);
                plan.GateM = t.GateM;
                bool stands = false, gateless = false, leaner = false;
                plan.WallWalks ??= new Dictionary<(float, float, float, float), bool>();
                plan.WallGrounds ??= new Dictionary<(float, float, float, float), byte[]>();
                for (int k = 0; k < 4 && !stands; k++)
                {
                    bool level = (k & 1) == 0;
                    RoadCut? refused = null;
                    if (k == 2)
                    {
                        var lean = Tight(true);
                        leaner = !lean.AsSpan().SequenceEqual(tight);
                        tight = lean;
                    }
                    plan.Members.RemoveRange(members, plan.Members.Count - members);
                    plan.Edge = (float[])tight.Clone();
                    plan.Radius = radius;
                    if (level) plan.Bridge();
                    stands = (k < 2 || leaner) && OutlineWall(plan, d, level, townGate[plan.Town] >= 0, out refused);
                    gateless |= !stands && refused is RoadCut;
                    if (!stands && refused is RoadCut cut && plan.Gates > 1)
                    {
                        DropArrival(plan, cut);
                        tight = Tight(false);
                        k = -1;
                        continue;
                    }
                    if (!stands && k == 3 && gateless && !plan.GateFeet)
                    {
                        plan.GateFeet = true;
                        tight = Tight(false);
                        k = -1;
                        continue;
                    }
                    if (!stands && k == 3 && !round)
                    {
                        var near = Tight(false);
                        round = true;
                        tight = Tight(false);
                        if (!near.AsSpan().SequenceEqual(tight)) { k = -1; continue; }
                    }
                    if (!stands && k == 3 && gateless && !plan.GateBed)
                    {
                        plan.GateBed = true;
                        tight = Tight(false);
                        k = -1;
                        continue;
                    }
                    if (!stands && k == 3 && !plan.WallFar)
                    {
                        plan.WallFar = true;
                        tight = Tight(false);
                        k = -1;
                        continue;
                    }
                    if (stands) Fallbacks.Add(Fallbacks.WallsFolded, !level);
                }
                if (!stands)
                {
                    plan.Members.RemoveRange(members, plan.Members.Count - members);
                    plan.Edge = edge;
                    plan.Radius = radius;
                    plan.GateM = 0f;
                }
            }
            Surround(plan);
        }

        static void TakeGround(TownPlan plan, TownDef t, float clear, bool lean)
        {
            void Take(float x, float z, float r)
            {
                if (lean) plan.TakeLean(x, z, r, OutlineStepM);
                else plan.Take(x, z, r, OutlineStepM);
            }
            foreach (var q in plan.Plots)
                for (int s = 0; s < 4; s++)
                {
                    var e = PadSide.Of(q, s);
                    for (int c = 0; c <= 2; c++)
                    {
                        float run = e.Lo + 0.5f * c * (e.Hi - e.Lo);
                        Take(e.X(e.Reach, run), e.Z(e.Reach, run), Math.Max(OutlineStepM, q.T + PadWallM - t.WallGapM));
                    }
                }
            for (int k = 0; k + 3 < plan.Lanes.Length; k += 4)
                if (!plan.GateRoad(k / 4))
                    for (int c = 0; c <= 4; c++)
                        Take(plan.Lanes[k] + 0.25f * c * (plan.Lanes[k + 2] - plan.Lanes[k]), plan.Lanes[k + 1] + 0.25f * c * (plan.Lanes[k + 3] - plan.Lanes[k + 1]), clear - t.WallGapM + OutlineStepM);
            TakeEnds(plan, clear - t.WallGapM + OutlineStepM);
        }

        static void TakeEnds(TownPlan plan, float clear)
        {
            var mains = new List<(float x, float z, float tx, float tz)>();
            for (int k = 0; k + 3 < plan.Lanes.Length; k += 4)
                if (plan.GateRoad(k / 4)) mains.Add((plan.Lanes[k], plan.Lanes[k + 1], plan.Lanes[k + 2], plan.Lanes[k + 3]));
            var inner = new HashSet<(float x, float z)>();
            for (int g = 0; g < plan.Gates; g++)
            {
                var way = new List<(float x, float z)> { (plan.Arrivals[2 * g], plan.Arrivals[2 * g + 1]) };
                var seen = new HashSet<(float x, float z)>(way);
                float Off((float x, float z) p) => (p.x - plan.X) * (p.x - plan.X) + (p.z - plan.Z) * (p.z - plan.Z);
                var near = way[0];
                for (int i = 0; i < way.Count; i++)
                {
                    var at = way[i];
                    if (Off(at) < Off(near)) near = at;
                    foreach (var m in mains)
                    {
                        if ((m.x, m.z) == at && seen.Add((m.tx, m.tz))) way.Add((m.tx, m.tz));
                        if ((m.tx, m.tz) == at && seen.Add((m.x, m.z))) way.Add((m.x, m.z));
                    }
                }
                inner.Add(near);
            }
            bool Ends(float x, float z) => !AtGate(plan, x, z) && !inner.Contains((x, z)) && mains.FindAll(m => m.x == x && m.z == z || m.tx == x && m.tz == z).Count == 1;
            for (int at; (at = mains.FindIndex(m => Ends(m.x, m.z) || Ends(m.tx, m.tz))) >= 0; mains.RemoveAt(at))
            {
                var m = mains[at];
                if (Ends(m.x, m.z)) plan.Take(m.x, m.z, clear, OutlineStepM);
                if (Ends(m.tx, m.tz)) plan.Take(m.tx, m.tz, clear, OutlineStepM);
            }
        }

        static void Surround(TownPlan plan)
        {
            plan.WallM = 0f;
            for (int k = 0; k < TownPlan.Rays; k++) plan.WallM = Math.Max(plan.WallM, plan.Edge[k]);
            plan.Radius = Math.Max(plan.Radius, plan.WallM);
        }

        void FarmFields(TownPlan plan, TownDef t)
        {
            int d = townFence[plan.Town];
            if (d < 0) return;
            foreach (var q in t.Districts)
            {
                if (q.Role != TownDistrict.Farm || q.FieldsMax <= 0) continue;
                float had = plan.Radius;
                int beds = plan.Fields.Count, members = plan.Members.Count;
                plan.Radius += GardenReachM;
                var rng = new Rng(Rng.Mix(Rng.Stream(w.Config.Seed, "town-farms").NextU64() ^ ((ulong)(plan.Landmark + 1) * 0x9E3779B97F4A7C15UL)));
                HillFields(plan, d, q.FieldsMin + (int)(rng.NextU32() % (uint)(q.FieldsMax - q.FieldsMin + 1)));
                var more = plan.Fields.GetRange(beds, plan.Fields.Count - beds).ToArray();
                for (int i = 0; i < more.Length; i++)
                    foreach (var plot in plan.Plots) more[i].T = Math.Min(more[i].T, RectGap(more[i], plot, more[i].T));
                AddPlots(plan, Array.FindAll(more, f => f.T >= PadWallM));
                float reach = had;
                for (int i = members; i < plan.Members.Count; i++)
                {
                    var m = plan.Members[i];
                    reach = Math.Max(reach, (float)Math.Sqrt((m.X - plan.X) * (m.X - plan.X) + (m.Z - plan.Z) * (m.Z - plan.Z)) + footprint[m.Def] * m.Size + WallRimM);
                }
                plan.Radius = reach;
            }
        }

        void Enclose(TownPlan plan)
        {
            foreach (var m in plan.Members)
            {
                float r = footprint[m.Def] * m.Size, dx = m.X - plan.X, dz = m.Z - plan.Z;
                plan.Radius = Math.Max(plan.Radius, (float)Math.Sqrt(dx * dx + dz * dz) + r + OutlineStepM);
            }
            Outline(plan);
        }

        void Outline(TownPlan plan)
        {
            Array.Fill(plan.Edge, TownStreets.CellM);
            TakeMembers(plan);
        }

        void TakeMembers(TownPlan plan)
        {
            foreach (var m in plan.Members)
                if (!IsTownWall(m.Def)) plan.Take(m.X, m.Z, footprint[m.Def] * m.Size, OutlineStepM);
        }

        byte SeatOn(TownStreetPlan p, StreetHost host, TownDef t, ref TownPlot q)
        {
            q.Reason = Seated(p, host, t, ref q);
            return q.Reason;
        }

        byte Seated(TownStreetPlan p, StreetHost host, TownDef t, ref TownPlot q)
        {
            var h = q.House;
            float back = Math.Max(h.BackM, h.StandBackM);
            Facing(-q.Nx, -q.Nz, out float qa, out float qb);
            bool set = false, alone = false;
            for (float step = 0f; !set && step <= SeatBackM; step += TerraceBackM)
            {
                if (step > 0f && (q.Row > 0 || q.Off + step + back > q.Depth)) break;
                float x = q.X + q.Ux * q.Shift + q.Nx * (q.Off + step), z = q.Z + q.Uz * q.Shift + q.Nz * (q.Off + step);
                TownPlots.Ground(p, x, z, footprint[h.Def] * h.Size, out bool wet, out bool cliff);
                if (step == 0f && (wet || cliff)) return wet ? TownPlot.Water : TownPlot.Slope;
                if (wet || cliff) break;
                set = TryMember(host, h.Def, x, z, h.Size, qa, qb, h.Variant);
                if (!set) alone |= TryMember(host.Bare(t), h.Def, x, z, h.Size, qa, qb, h.Variant);
                if (SlopeAt(x, z) <= lib.Objects[h.Def].Placement.SlopeMax) break;
            }
            if (!set) return alone ? TownPlot.NoFit : TownPlot.NoPad;
            var held = host.Members[host.Members.Count - 1];
            q.Bx = held.X; q.Bz = held.Z; q.Br = footprint[held.Def] * held.Size;
            return TownPlot.Built;
        }

        static int RowNext(TownPlot[] plots, int i, int side)
        {
            int k = i + (plots[i].Side > 0 ? -side : side);
            return k >= 0 && k < plots.Length && plots[k].Row == plots[i].Row && plots[k].Edge == plots[i].Edge && plots[k].Side == plots[i].Side && plots[k].Quarter == plots[i].Quarter && plots[k].Block == plots[i].Block ? k : -1;
        }

        static int RowBare(TownPlot[] plots, int i, List<int> seated)
        {
            int bare = 0;
            for (int side = -1; side <= 1; side += 2)
                if (!seated.Contains(RowNext(plots, i, side))) bare |= side > 0 ? Structures.RowOpenEast : Structures.RowOpenWest;
            return bare;
        }

        static bool RowMayStand(TownPlot[] plots, int i, List<int> seated, int room)
        {
            const int both = Structures.RowOpenEast | Structures.RowOpenWest;
            if (RowBare(plots, i, seated) == both) return room >= Stabby.World.StreetKit.RowLeast;
            for (int side = -1; side <= 1; side += 2)
            {
                int k = RowNext(plots, i, side);
                if (seated.Contains(k) && (Structures.RowOpenSides(plots[k].House.Variant) & (side > 0 ? Structures.RowOpenWest : Structures.RowOpenEast)) != 0) return false;
            }
            return true;
        }

        static bool RowEnd(StreetKit kit, ref TownPlot q, int bare)
        {
            const int both = Structures.RowOpenEast | Structures.RowOpenWest;
            if (bare == both) return false;
            StreetHouse to = null;
            float had = q.House.Hi - q.House.Lo;
            var held = q.House;
            var set = Array.Find(kit.Rows, s => s.Holds(held));
            foreach (var h in bare == Structures.RowOpenEast ? set.East : set.West)
                if (h.WidthM(0f) <= q.Frontage + TownPlots.OverlapSlackM && (to == null || Math.Abs(h.Hi - h.Lo - had) < Math.Abs(to.Hi - to.Lo - had))) to = h;
            if (to == null || kit.OffM(to, 0f) > q.Off + RowOffM) return false;
            float way = q.Side > 0 ? -1f : 1f;
            q.Shift += way * (bare == Structures.RowOpenEast ? q.House.Lo - to.Lo : q.House.Hi - to.Hi);
            q.House = to;
            return true;
        }

        const float RowOffM = 0.3f;
    }
}
