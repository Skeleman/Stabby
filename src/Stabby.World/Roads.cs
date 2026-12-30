using System;
using System.Collections.Generic;
using System.Threading;

namespace Stabby.World
{
    public struct RoadSegment
    {
        public const int Dirt = 0, Ford = 1, Lane = 2, Tunnel = 3, Bridge = 4, Yard = 5, Path = 6;
        public const float GroundLapM = 0.8f;
        public float X0, Z0, X1, Z1, HalfWidth;
        public int Kind;
        public int Steps;

        public float Distance(float x, float z) => (float)Math.Sqrt(ObjectField.PointSegment2(x, z, X0, Z0, X1, Z1));
        public float Outside(float x, float z)
        {
            float d = Distance(x, z) - HalfWidth;
            return Kind > Bridge ? Math.Max(d, -GroundLapM) : d;
        }
    }

    public struct RoadTone
    {
        readonly float reach;
        float near;
        int cls, id;

        public RoadTone(float r)
        {
            reach = near = 2f * Math.Max(r, ObjectField.RoadToneM);
            cls = id = 0;
        }

        public void Add(int k, in RoadSegment s, float x, float z)
        {
            if (s.Kind == RoadSegment.Tunnel || s.Kind == RoadSegment.Bridge) return;
            float d = s.Outside(x, z);
            if (d > near || (d == near && k >= id)) return;
            near = d;
            id = k;
            cls = ObjectField.RoadClass(s);
        }

        public readonly int Code
        {
            get
            {
                int share = (int)Math.Round(ObjectField.RoadShares * (1f - Grid.Smoothstep(0f, reach, near)));
                return share == 0 ? 0 : cls * ObjectField.RoadCodeStep + share;
            }
        }
    }

    public sealed partial class ObjectField
    {
        public const int RoadLinks = 2, RoadMarginCells = 12;
        public const float RoadSpanM = 67.5f, PullClimb = 1.05f, CostFloor = 0.9999f, SideFit = 0.7f, BedFit = 0.25f, NoBedCost = 1000f, RoadHalfM = 2f, RoadReachM = 9000f, RoadGrade = 0.25f, RoadBend = 6f, FordHalfM = 10f, FordCost = 4f, RoadEditY = 6f, RoadClearM = 0.5f, RoadMarginM = 600f, RoadOutCells = 1.5f, RoadSiteReachM = 1500f, RoadSideReachM = 120f, BridgeCost = 6f;
        public const float TrailHalfM = 1.2f, TrailGrade = 0.7f, LaneStairGrade = 1.1f, TrailBend = 9f, TrailTurnM = 60f, TurnBackMost = 0.99f, BedLeanMost = 3f, TrailReachM = 2000f, TrailMineReachM = 9000f, TrailMouthM = 40f, LaneGrade = 0.12f, LaneStepM = 4f;
        const int TrailMineTries = 4, TrailMineTargets = 48, TrailMineCells = 2, TrailTargetTries = 3, TrailTargetGapCells = 4, GateCellsOut = 2;
        const float GateEdgeM = 0.5f, MouthStepM = 0.25f, LaneSliverM = 1e-3f;
        public const string TunnelClass = "road-tunnel";
        public const int TunnelTries = 4;
        public const float TunnelMinM = 70f, TunnelMostM = 250f, TunnelGrade = 0.12f, TunnelCost = 1f, TunnelRise = 0.5f, TunnelSpanM = 150f, TunnelSocketM = 100f, TunnelCampMin = 14.5f, TunnelCampMax = 18f, TunnelWarp = 0.04f;
        public const float TunnelHalfM = DungeonLinks.RadiusMax, TunnelRoofM = Mines.RoofM, TunnelStubM = DungeonLinks.RadiusMax + Mines.RoofM + Underground.MouthM, TunnelCoverM = DungeonLinks.RadiusMax * (1f + Features.CaveHollow) + Mines.RoofM + 1f;

        readonly object roadLock = new object();
        readonly int rn, rstep;
        readonly float rcm;
        RoadSegment[] roads, roadDraft;
        readonly AsyncLocal<bool> drafting = new AsyncLocal<bool>();
        readonly HashSet<int> joinTowns = new HashSet<int>(), roadTowns = new HashSet<int>();
        readonly Dictionary<(int from, int to), (float x, float z)> townWays = new Dictionary<(int from, int to), (float x, float z)>();
        TownPlan[] townSpots;
        int[] roadStart, roadItems;
        ObjectInstance[][] roadSites;
        Dictionary<int, List<int>> siteCells;
        List<ObjectInstance> siteList;
        int[] siteChunkOf;
        HashSet<long> tunnelBan;
        HashSet<int> tunnelTiles, tunnelBlocked;
        int tileCells, tunnelPad;
        List<FeatureEdit> tunnelEdits = new List<FeatureEdit>();
        List<CaveGraph> tunnelGraphs = new List<CaveGraph>();
        CaveClass tunnelShape;
        ulong tunnelSeed;
        List<FeatureEdit> trailEdits;
        List<ObjectInstance> trailSites;
        float[] trailGaps;
        (float x, float z, float r)[] roadKeeps;
        Dictionary<int, List<int>> trailCells, keepCells;
        readonly object keepCellLock = new object();

        public static bool IsTunnel(CaveGraph g) => g.Class == TunnelClass;

        public static bool IsSquare(RoadSegment s) => s.Kind == RoadSegment.Lane && s.X0 == s.X1 && s.Z0 == s.Z1;
        public static bool IsTrail(RoadSegment s) => (s.Kind == RoadSegment.Dirt || s.Kind == RoadSegment.Ford) && s.HalfWidth < RoadHalfM;

        public const float RoadToneM = 1.5f;
        public const int RoadShares = 15, RoadCodeStep = 16;

        public static int RoadClass(RoadSegment s) => s.Steps != 0 ? 1 : IsSquare(s) || s.Kind == RoadSegment.Yard ? 3 : s.Kind == RoadSegment.Path ? 0 : s.Kind == RoadSegment.Lane ? 2 : IsTrail(s) ? 0 : 1;

        public bool RoadsIn(float x0, float z0, float x1, float z1)
        {
            builder.Roads();
            return new BinIds(roadStart, roadItems, EditGrid.CellsAcross(worldM), x0, z0, x1, z1).MoveNext();
        }

        public int RoadCode(float x, float z, float r)
        {
            var segs = builder.Roads();
            var tone = new RoadTone(r);
            foreach (int k in RoadsNear(x, z, 2f * Math.Max(r, RoadToneM))) tone.Add(k, segs[k], x, z);
            return tone.Code;
        }

        public static void RoadCells(RoadSegment[] segs, int across, out int[] start, out int[] items)
        {
            MetreBins.Build(segs.Length, k => RoadBox(segs[k], 2f * RoadToneM), across, out start, out items);
        }

        public static bool TrailLandmark(int kind) => kind == Ruin || kind == Monument || kind == Overlook || kind == Hilltop || kind == Hermit || kind == Dungeon || kind == SaltTower;

        public FeatureEdit[] TrailEdits()
        {
            var list = new List<FeatureEdit>();
            var segs = Roads();
            for (int i = 0; i < segs.Length; i++)
            {
                var pieces = TrailPiecesOf(segs, i);
                if (pieces != null) list.AddRange(pieces);
            }
            return list.ToArray();
        }

        FeatureEdit[] TrailPiecesOf(RoadSegment[] segs, int i)
        {
            var r = segs[i];
            if (r.Kind != RoadSegment.Dirt || r.Steps != 0 || !IsTrail(r)) return null;
            float ex = r.X1 - r.X0, ez = r.Z1 - r.Z0, len = (float)Math.Sqrt(ex * ex + ez * ez);
            if (len < 1e-3f) return null;
            int n = Math.Max(1, (int)Math.Ceiling(len / FeatureEdit.TrailPieceM));
            float w = r.HalfWidth + RoadClearM, nx = -ez / len * w, nz = ex / len * w;
            float apart = w + FeatureEdit.TrailWobbleM, step = TrailTrimM / len;
            var list = new List<FeatureEdit>(n);
            for (int k = 0; k < n; k++)
            {
                float t0 = (float)k / n, t1 = (float)(k + 1) / n;
                while (t0 < t1 && WiderRoad(segs, r, r.X0 + ex * t0, r.Z0 + ez * t0, apart)) t0 += step;
                while (t0 < t1 && WiderRoad(segs, r, r.X0 + ex * t1, r.Z0 + ez * t1, apart)) t1 -= step;
                if (t0 >= t1) continue;
                float ax = r.X0 + ex * t0, az = r.Z0 + ez * t0, bx = r.X0 + ex * t1, bz = r.Z0 + ez * t1;
                float low = float.MaxValue, high = float.MinValue;
                for (int a = 0; a <= 4; a++)
                    for (int b = -1; b <= 1; b++)
                    {
                        float u = a / 4f, x = ax + (bx - ax) * u + b * nx, z = az + (bz - az) * u + b * nz, h = GroundAt(detail, cm, x, z);
                        low = Math.Min(low, h);
                        high = Math.Max(high, h);
                    }
                ulong h64 = (stream ^ ((ulong)i * 0x9E3779B97F4A7C15UL) ^ ((ulong)k * 0xC2B2AE3D27D4EB4FUL)) * 0x94D049BB133111EBUL;
                list.Add(FeatureEdit.TrailPiece(ax, az, bx, bz, r.HalfWidth, RoadClearM, low, high, (h64 >> 40) / 16777216f));
            }
            return list.ToArray();
        }

        const float TrailTrimM = 0.5f;

        bool WiderRoad(RoadSegment[] segs, in RoadSegment trail, float x, float z, float apart)
        {
            foreach (int q in RoadsNear(x, z, apart))
                if (segs[q].HalfWidth > trail.HalfWidth && Trodden(segs[q]) && SegDist(segs[q], x, z) < segs[q].HalfWidth + apart) return true;
            return false;
        }

        public FeatureEdit[] TunnelEdits(out CaveGraph[] graphs)
        {
            Roads();
            graphs = tunnelGraphs.ToArray();
            return tunnelEdits.ToArray();
        }

        sealed class Bored
        {
            public int Tile;
            public List<FeatureEdit> Edits;
            public CaveGraph Graph;
        }

        void TunnelStart()
        {
            tileCells = Features.TileCells(cm);
            tunnelPad = Landforms.Pad(w, TunnelHalfM);
            tunnelBan = new HashSet<long>();
            tunnelTiles = new HashSet<int>();
            tunnelEdits.Clear();
            tunnelGraphs.Clear();
            tunnelSeed = Rng.Stream(w.Config.Seed, "road-tunnels").NextU64();
            tunnelShape = new CaveClass { Id = TunnelClass, Entrances = 2, RadiusMin = DungeonLinks.RadiusMin, RadiusMax = DungeonLinks.RadiusMax, ChamberMin = TunnelCampMin, ChamberMax = TunnelCampMax, Warp = TunnelWarp };
        }

        int RoadCell(float m) => Math.Min(rn - 1, (int)(m / rcm + 0.5f));

        int RoadCell(float x, float z) => RoadCell(z) * rn + RoadCell(x);

        int TileOfCell(int cx, int cz) => cz / tileCells * 65536 + cx / tileCells;

        bool TunnelEnd(int cx, int cz)
        {
            int m = tunnelPad, ix = cx % tileCells, iz = cz % tileCells;
            if (ix < m || iz < m || ix >= tileCells - m || iz >= tileCells - m) return false;
            int i = cz * n + cx;
            if (w.Sea[i] || w.Water.Lake(i) >= 0) return false;
            int tile = TileOfCell(cx, cz);
            return !tunnelTiles.Contains(tile) && !TunnelBlocked().Contains(tile);
        }

        HashSet<int> TunnelBlocked()
        {
            if (tunnelBlocked != null) return tunnelBlocked;
            var set = new HashSet<int>();
            float span = tileCells * cm;
            foreach (var e in edits)
            {
                if (!e.CaveCarve) continue;
                int a = (int)Math.Floor(e.MinX / span), b = (int)Math.Floor(e.MaxX / span), c = (int)Math.Floor(e.MinZ / span), d = (int)Math.Floor(e.MaxZ / span);
                for (int z = c; z <= d; z++)
                    for (int x = a; x <= b; x++) set.Add(z * 65536 + x);
            }
            return tunnelBlocked = set;
        }

        List<int> Route(int sx, int sz, int tx, int tz, bool tunnels, out List<byte> jumps, out List<Bored> bored) => Route(sx, sz, new[] { tz * rn + tx }, tunnels, out jumps, out bored, out _);

        List<int> Route(int sx, int sz, int[] goals, bool tunnels, out List<byte> jumps, out List<Bored> bored, out int reached, int[] box = null)
        {
            bored = new List<Bored>();
            for (int t = 0; ; t++)
            {
                Fallbacks.Add(Fallbacks.RoadSearches);
                Fallbacks.Add(Fallbacks.TunnelTries, tunnels && t == TunnelTries);
                var path = RoadPath(sx, sz, goals, tunnels && t < TunnelTries, out jumps, out reached, box);
                if (path == null) return null;
                bored.Clear();
                bool ok = true;
                for (int k = 1; k < path.Count && ok; k++)
                {
                    if (jumps[k] != 1) continue;
                    long key = (long)path[k - 1] * rn * rn + path[k];
                    var b = Bore(path[k - 1], path[k], key);
                    if (b == null || bored.Exists(o => o.Tile == b.Tile)) { tunnelBan.Add(key); ok = false; }
                    else bored.Add(b);
                }
                if (ok) return path;
            }
        }

        Bored Bore(int a, int b, long key)
        {
            float ax = (a % rn) * rcm, az = (a / rn) * rcm, bx = (b % rn) * rcm, bz = (b / rn) * rcm;
            var r = new Rng(Rng.Mix(tunnelSeed ^ (ulong)key));
            var list = new List<FeatureEdit>();
            if (!Underground.Bore(w, detail, tunnelShape, ax, az, bx, bz, TunnelRoofM, TunnelSocketM, TunnelSpanM, ref r, list, out var g)) return null;
            int tile = Features.TileOf(list[0], cm);
            if (tile < 0 || tunnelTiles.Contains(tile) || TunnelBlocked().Contains(tile)) return null;
            float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                if (Features.TileOf(e, cm) != tile) return null;
                e.Link = true;
                list[i] = e;
                x0 = Math.Min(x0, e.MinX); x1 = Math.Max(x1, e.MaxX); z0 = Math.Min(z0, e.MinZ); z1 = Math.Max(z1, e.MaxZ);
            }
            if (SlotCanyons.Crosses(edits, list)) return null;
            foreach (var e in edits) if (Landforms.Of(e.Shape) && Features.Overlaps(e, list, 0)) return null;
            var near = new List<FeatureEdit>();
            foreach (var e in edits)
                if (e.Shape != FeatureEdit.Boulder && e.Shape != FeatureEdit.Spring && e.Shape != FeatureEdit.Vault && e.MinX < x1 && e.MaxX > x0 && e.MinZ < z1 && e.MaxZ > z0) near.Add(e);
            near.AddRange(list);
            var all = near.ToArray();
            foreach (var e in list) if (e.Shape == FeatureEdit.Cave && (detail.HeightAt(e.Bx / cm, e.Bz / cm) < e.By + e.R || Underground.PathFault(detail, all, e) != null)) return null;
            foreach (var edge in g.Edges) if (Underground.Cramped(detail, all, g, edge) != null) return null;
            if (Underground.Through(detail, all, g) != null || !DungeonLinks.Fits(DungeonLinks.Width(detail, all, g))) return null;
            g.Tile = tile;
            return new Bored { Tile = tile, Edits = list, Graph = g };
        }

        void Commit(List<Bored> bored)
        {
            foreach (var b in bored)
            {
                tunnelTiles.Add(b.Tile);
                tunnelEdits.AddRange(b.Edits);
                tunnelGraphs.Add(b.Graph);
            }
        }

        List<(List<float> x, List<float> z)> Runs(List<int> path, List<byte> jumps, out List<int> joins)
        {
            var runs = new List<(List<float> x, List<float> z)>();
            joins = new List<int>();
            var px = new List<float>(); var pz = new List<float>();
            for (int k = 0; k < path.Count; k++)
            {
                if (jumps[k] != 0) { runs.Add((px, pz)); px = new List<float>(); pz = new List<float>(); joins.Add(jumps[k] == 1 ? RoadSegment.Tunnel : RoadSegment.Bridge); }
                px.Add((path[k] % rn) * rcm); pz.Add((path[k] / rn) * rcm);
            }
            runs.Add((px, pz));
            foreach (var r in runs) { Pull(r.x, r.z); Smooth(r.x, r.z); }
            return runs;
        }

        public (List<float> x, List<float> z) Track(float ax, float az, float bx, float bz)
        {
            int a = RoadCell(ax, az), b = RoadCell(bx, bz);
            var path = RoadPath(a % rn, a / rn, new[] { b }, false, out var jumps, out _);
            return path == null ? (null, null) : Runs(path, jumps, out _)[0];
        }

        void EmitRuns(List<(List<float> x, List<float> z)> runs, List<int> joins, List<RoadSegment> list, bool site, float half = RoadHalfM)
        {
            for (int r = 0; r < runs.Count; r++)
            {
                var (px, pz) = runs[r];
                if (r > 0)
                {
                    var (qx, qz) = runs[r - 1];
                    int kind = joins[r - 1];
                    list.Add(new RoadSegment { X0 = qx[qx.Count - 1], Z0 = qz[qz.Count - 1], X1 = px[0], Z1 = pz[0], HalfWidth = kind == RoadSegment.Tunnel ? TunnelHalfM : RoadHalfM, Kind = kind });
                }
                for (int k = 0; k + 1 < px.Count; k++)
                {
                    if (site) { AddRun(px[k], pz[k], px[k + 1], pz[k + 1], list, half); continue; }
                    RoadFault(px[k], pz[k], px[k + 1], pz[k + 1], out bool ford);
                    list.Add(new RoadSegment { X0 = px[k], Z0 = pz[k], X1 = px[k + 1], Z1 = pz[k + 1], HalfWidth = RoadHalfM, Kind = ford ? RoadSegment.Ford : RoadSegment.Dirt });
                }
            }
        }

        public RoadSegment[] Roads()
        {
            var found = roads;
            if (found != null) return found;
            var draft = roadDraft;
            if (draft != null && drafting.Value) return draft;
            lock (roadLock)
            {
                if (roads != null) return roads;
                if (roadDraft != null) return roadDraft;
                Fallbacks.Enter("roads");
                var list = new List<RoadSegment>();
                laidBridges.Clear();
                var plans = TownPlans();
                roadTowns.Clear();
                Fallbacks.Enter("roads/tunnel start");
                TunnelStart();
                Fallbacks.Leave("roads/tunnel start");
                stepBlocks = stepBeds = null;
                Fallbacks.Enter("roads/lanes", list.Count);
                foreach (var p in plans)
                {
                    for (int k = 0; k + 3 < p.Lanes.Length; k += 4)
                        LaneRuns(p, k, 0.5f * p.LaneWidthM, list);
                }
                Fallbacks.Leave("roads/lanes", list.Count);
                Fallbacks.Enter("roads/town links", list.Count);
                var linked = new HashSet<int>();
                var order = new List<int>();
                for (int a = 0; a < plans.Length; a++)
                {
                    order.Clear();
                    for (int b = 0; b < plans.Length; b++)
                    {
                        if (b == a) continue;
                        float dx = plans[b].X - plans[a].X, dz = plans[b].Z - plans[a].Z;
                        if (dx * dx + dz * dz < RoadReachM * RoadReachM) order.Add(b);
                    }
                    var pa = plans[a];
                    order.Sort((u, v) =>
                    {
                        float du = (plans[u].X - pa.X) * (plans[u].X - pa.X) + (plans[u].Z - pa.Z) * (plans[u].Z - pa.Z);
                        float dv = (plans[v].X - pa.X) * (plans[v].X - pa.X) + (plans[v].Z - pa.Z) * (plans[v].Z - pa.Z);
                        return du != dv ? du.CompareTo(dv) : u.CompareTo(v);
                    });
                    for (int k = 0; k < Math.Min(RoadLinks, order.Count); k++)
                    {
                        int b = order[k];
                        if (!linked.Add(Math.Min(a, b) * plans.Length + Math.Max(a, b)) || !Link(plans, a, b, list)) continue;
                        roadTowns.Add(plans[a].Landmark);
                        roadTowns.Add(plans[b].Landmark);
                    }
                }
                landParts = null;
                Fallbacks.Leave("roads/town links", list.Count);
                Fallbacks.Enter("roads/index");
                roadDraft = list.ToArray();
                IndexRoads(roadDraft);
                Fallbacks.Leave("roads/index");
                Fallbacks.Enter("roads/sites");
                PlaceRoadSites();
                Fallbacks.Leave("roads/sites");
                stepBlocks = stepBeds = null;
                Fallbacks.Enter("roads/site links", list.Count);
                foreach (var o in siteList) LinkSite(o, plans, list);
                Fallbacks.Leave("roads/site links", list.Count);
                Fallbacks.Enter("roads/index");
                roadDraft = list.ToArray();
                IndexRoads(roadDraft);
                Fallbacks.Leave("roads/index");
                Fallbacks.Enter("roads/trails", list.Count);
                Trails(plans, list);
                Fallbacks.Leave("roads/trails", list.Count);
                stepBlocks = stepBeds = null; latticeBlocks = null; rangeBlocks = null; pathNodes = null; pathHeap = null;
                foreach (var p in plans) EndAtDoors(p, list);
                ShutGates(plans, list);
                WallsOnBeds();
                Fallbacks.Enter("roads/index");
                var segs = list.ToArray();
                IndexRoads(segs);
                Fallbacks.Leave("roads/index");
                Volatile.Write(ref roads, segs);
                roadDraft = null;
                Fallbacks.Leave("roads", segs.Length);
                return segs;
            }
        }

        public bool RoadSite(int d) => IsTownMember(d) && seats[d] != null && lib.Objects[d].Placement.PerHectare > 0;

        void PlaceRoadSites()
        {
            var all = new List<ObjectInstance>();
            var chunks = new List<int>();
            var scratch = new List<ObjectInstance>();
            for (int d = 0; d < lib.Objects.Count; d++)
            {
                if (!RoadSite(d)) continue;
                for (int c = 0; c < across * across; c++)
                {
                    scratch.Clear();
                    PlaceInto(c % across, c / across, false, scratch, null, false, false, d);
                    all.AddRange(scratch);
                    for (int k = 0; k < scratch.Count; k++) chunks.Add(c);
                }
            }
            IndexSites(all, chunks.ToArray());
        }

        void IndexSites(List<ObjectInstance> all, int[] chunks)
        {
            var bins = new ObjectInstance[across * across][];
            var count = new int[across * across];
            foreach (int c in chunks) count[c]++;
            var fill = new int[across * across];
            for (int k = 0; k < all.Count; k++)
            {
                int c = chunks[k];
                var bin = bins[c] ?? (bins[c] = new ObjectInstance[count[c]]);
                bin[fill[c]++] = all[k];
            }
            var cells = new Dictionary<int, List<int>>();
            for (int k = 0; k < all.Count; k++)
            {
                var o = all[k];
                float g = SiteDisc(o) + rcm;
                int a = Math.Max(0, (int)Math.Floor((o.X - g) / rcm)), b = Math.Min(rn - 1, (int)Math.Ceiling((o.X + g) / rcm));
                int c0 = Math.Max(0, (int)Math.Floor((o.Z - g) / rcm)), c1 = Math.Min(rn - 1, (int)Math.Ceiling((o.Z + g) / rcm));
                for (int gz = c0; gz <= c1; gz++)
                    for (int gx = a; gx <= b; gx++)
                    {
                        if (!cells.TryGetValue(gz * rn + gx, out var l)) cells[gz * rn + gx] = l = new List<int>();
                        l.Add(k);
                    }
            }
            roadSites = bins;
            siteList = all;
            siteChunkOf = chunks;
            siteCells = cells;
        }

        float SiteDisc(ObjectInstance o) => footprint[o.Def] * o.Size + RoadHalfM;

        public bool SiteBeside(float x, float z)
        {
            Roads();
            return siteList.Exists(o => (o.X - x) * (o.X - x) + (o.Z - z) * (o.Z - z) <= (SiteDisc(o) + 2f * RoadClearM) * (SiteDisc(o) + 2f * RoadClearM));
        }

        void EmitRoadSites(int d, int chunk, List<ObjectInstance> list, ref int ordinal)
        {
            Roads();
            var bin = roadSites[chunk];
            if (bin == null) return;
            foreach (var m in bin)
            {
                if (m.Def != d) continue;
                var o = m;
                o.Id = ObjectIds.Make(chunk, lib.Objects[d].Key, ordinal++);
                list.Add(o);
            }
        }

        void LinkSite(ObjectInstance o, TownPlan[] plans, List<RoadSegment> list)
        {
            float best = RoadSiteReachM * RoadSiteReachM, tx = 0, tz = 0, ex = 0, ez = 0;
            bool any = false, town = false;
            foreach (var p in plans)
                for (int g = 0; g < p.Gates; g++)
                {
                    LaneEnd(p, g, out float gx, out float gz, out float ox, out float oz);
                    float d2 = (ox - o.X) * (ox - o.X) + (oz - o.Z) * (oz - o.Z);
                    if (d2 >= best) continue;
                    best = d2; tx = ox; tz = oz; ex = gx; ez = gz; any = town = true;
                }
            foreach (var s in list)
            {
                if (s.Kind == RoadSegment.Lane || s.Kind == RoadSegment.Tunnel || s.Kind == RoadSegment.Bridge) continue;
                float dx = s.X1 - s.X0, dz = s.Z1 - s.Z0, l2 = dx * dx + dz * dz;
                float t = l2 > 1e-9f ? Math.Max(0f, Math.Min(1f, ((o.X - s.X0) * dx + (o.Z - s.Z0) * dz) / l2)) : 0f;
                float px = s.X0 + t * dx, pz = s.Z0 + t * dz, d2 = (px - o.X) * (px - o.X) + (pz - o.Z) * (pz - o.Z);
                if (d2 >= best) continue;
                best = d2; tx = px; tz = pz; any = true; town = false;
            }
            if (!any) return;
            float dist = (float)Math.Sqrt(best), ux = (tx - o.X) / dist, uz = (tz - o.Z) / dist, r = SiteDisc(o);
            float sx = o.X + ux * (r + RoadClearM), sz = o.Z + uz * (r + RoadClearM), ax = o.X + ux * (r + 2 * rcm), az = o.Z + uz * (r + 2 * rcm);
            if (ax < 0 || az < 0 || ax >= worldM || az >= worldM) return;
            var path = Route(RoadCell(ax), RoadCell(az), RoadCell(tx), RoadCell(tz), true, out var jumps, out var bored);
            if (path == null) return;
            var runs = Runs(path, jumps, out var joins);
            var (fx, fz) = runs[0];
            var (lx, lz) = runs[runs.Count - 1];
            int end = lx.Count - 1;
            if (RoadFault(sx, sz, fx[0], fz[0], out _) != null) return;
            if (!town && RoadFault(lx[end], lz[end], tx, tz, out _) != null) return;
            int i0 = list.Count;
            AddRun(sx, sz, fx[0], fz[0], list);
            EmitRuns(runs, joins, list, true);
            if (!town) AddRun(lx[end], lz[end], tx, tz, list);
            else if (!GateCut(lx[end], lz[end], tx, tz) && !GateCut(tx, tz, ex, ez)) Gateway(lx[end], lz[end], tx, tz, ex, ez, RoadHalfM, list);
            Finish(list, i0, bored);
        }

        void AddRun(float x0, float z0, float x1, float z1, List<RoadSegment> list, float half = RoadHalfM)
        {
            if ((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0) < 1e-6f) return;
            string f = RoadFault(x0, z0, x1, z1, out bool ford);
            int kind = ford ? RoadSegment.Ford : RoadSegment.Dirt;
            list.Add(new RoadSegment { X0 = x0, Z0 = z0, X1 = x1, Z1 = z1, HalfWidth = half, Kind = kind });
        }

        void Trails(TownPlan[] plans, List<RoadSegment> list)
        {
            var net = list.ToArray();
            var found = new List<ObjectInstance>();
            drafting.Value = true;
            try
            {
                found.AddRange(Discoveries());
                Fallbacks.Enter("roads/trail objects", found.Count);
                var built = new ObjectInstance[across * across][];
                Workers.For(0, built.Length, c => built[c] = Built(c % across, c / across));
                foreach (var b in built) found.AddRange(b);
                Fallbacks.Leave("roads/trail objects", found.Count);
            }
            finally { drafting.Value = false; }
            Fallbacks.Enter("roads/trail blockers");
            TrailBlockers(found);
            Fallbacks.Leave("roads/trail blockers");
            onTrail = true; grade = TrailGrade; bend = TrailBend;
            stepBlocks = stepBeds = null;
            Fallbacks.Enter("roads/mine trails", list.Count);
            foreach (var (mx, mz, ux, uz) in MineMouths())
            {
                float hx = mx, hz = mz;
                var heads = new List<(float d, float x, float z)>();
                for (float d = 0; d <= TrailMouthM && heads.Count == 0; d += 1f)
                {
                    hx = mx + ux * d; hz = mz + uz * d;
                    if (hx < 0 || hz < 0 || hx >= worldM || hz >= worldM || StepFault(hx, hz, hx, hz, out _) != null) continue;
                    int cx = RoadCell(hx), cz = RoadCell(hz);
                    for (int dz = -TrailMineCells; dz <= TrailMineCells; dz++)
                        for (int dx = -TrailMineCells; dx <= TrailMineCells; dx++)
                        {
                            float x = (cx + dx) * rcm, z = (cz + dz) * rcm;
                            if (cx + dx < 0 || cz + dz < 0 || cx + dx >= rn || cz + dz >= rn || RoadFault(hx, hz, x, z, out _) != null) continue;
                            heads.Add(((x - hx) * (x - hx) + (z - hz) * (z - hz) - ((x - hx) * ux + (z - hz) * uz) * rcm, x, z));
                        }
                }
                heads.Sort((a, b) => a.d.CompareTo(b.d));
                TownPlan own = null;
                foreach (var p in plans) if (p.Resource == TownPlan.Mine && p.MineX == mx && p.MineZ == mz) { own = p; break; }
                for (int k = 0; k < heads.Count && k < TrailMineTries; k++)
                    if (MineTrail(hx, hz, heads[k].x, heads[k].z, plans, net, own, list)) break;
            }
            Fallbacks.Leave("roads/mine trails", list.Count);
            Fallbacks.Enter("roads/landmark trails", list.Count);
            foreach (var o in found)
            {
                if (!TrailLandmark(lib.Objects[o.Def].Placement.Discovery)) continue;
                if (!TrailTarget(o.X, o.Z, TrailReachM, plans, net, out float tx, out float tz, out _, out _, out _)) continue;
                float dist = (float)Math.Sqrt((tx - o.X) * (tx - o.X) + (tz - o.Z) * (tz - o.Z));
                if (dist < 1e-3f) continue;
                float ux = (tx - o.X) / dist, uz = (tz - o.Z) / dist, r = TrailHeadM(o);
                Trail(o.X + ux * r, o.Z + uz * r, o.X + ux * (r + 2 * rcm), o.Z + uz * (r + 2 * rcm), TrailReachM, plans, net, list);
            }
            Fallbacks.Leave("roads/landmark trails", list.Count);
            trailEdits = null; trailSites = null; trailGaps = null; trailCells = null; onTrail = false; grade = RoadGrade; bend = RoadBend;
        }

        public float TrailHeadM(ObjectInstance o) => TrailClearM(o) + RoadClearM;

        float TrailBodyM(ObjectInstance o) => Math.Max(SiteRadius(o), footprint[o.Def] * o.Size);

        bool TrailTarget(float x, float z, float reach, TownPlan[] plans, RoadSegment[] net, out float tx, out float tz, out float ex, out float ez, out bool town)
        {
            var all = TrailTargets(x, z, reach, plans, net, TrailTargetTries);
            tx = tz = ex = ez = 0;
            town = false;
            if (all.Count == 0) return false;
            (_, tx, tz, ex, ez, town) = all[0];
            return true;
        }

        List<(float d2, float tx, float tz, float ex, float ez, bool town)> TrailTargets(float x, float z, float reach, TownPlan[] plans, RoadSegment[] net, int tries)
        {
            var all = new List<(float d2, float tx, float tz, float ex, float ez, bool town)>();
            float best = reach * reach;
            foreach (var p in plans)
                for (int g = 0; g < p.Gates; g++)
                {
                    LaneEnd(p, g, out float gx, out float gz, out float ox, out float oz);
                    float d2 = (ox - x) * (ox - x) + (oz - z) * (oz - z);
                    if (d2 < best) all.Add((d2, ox, oz, gx, gz, true));
                }
            foreach (var s in net)
            {
                if ((s.Kind != RoadSegment.Dirt && s.Kind != RoadSegment.Ford) || IsTrail(s)) continue;
                float dx = s.X1 - s.X0, dz = s.Z1 - s.Z0, l2 = dx * dx + dz * dz;
                float t = l2 > 1e-9f ? Math.Max(0f, Math.Min(1f, ((x - s.X0) * dx + (z - s.Z0) * dz) / l2)) : 0f;
                float px = s.X0 + t * dx, pz = s.Z0 + t * dz, d2 = (px - x) * (px - x) + (pz - z) * (pz - z);
                if (d2 < best) all.Add((d2, px, pz, 0, 0, false));
            }
            var order = new int[all.Count];
            for (int k = 0; k < order.Length; k++) order[k] = k;
            Array.Sort(order, (u, v) => all[u].d2 != all[v].d2 ? all[u].d2.CompareTo(all[v].d2) : u.CompareTo(v));
            var picked = new List<(float d2, float tx, float tz, float ex, float ez, bool town)>();
            float gap = TrailTargetGapCells * rcm;
            foreach (int k in order)
            {
                var c = all[k];
                bool near = false;
                foreach (var q in picked) if ((q.tx - c.tx) * (q.tx - c.tx) + (q.tz - c.tz) * (q.tz - c.tz) < gap * gap) { near = true; break; }
                if (near) continue;
                picked.Add(c);
                if (picked.Count == tries) break;
            }
            return picked;
        }

        bool onTrail;
        float grade = RoadGrade, bend = RoadBend;
        bool Trail(float sx, float sz, float ax, float az, float reach, TownPlan[] plans, RoadSegment[] net, List<RoadSegment> list)
        {
            if (ax < 0 || az < 0 || ax >= worldM || az >= worldM) return false;
            foreach (var (_, tx, tz, ex, ez, town) in TrailTargets(sx, sz, reach, plans, net, TrailTargetTries))
                if (TrailTo(sx, sz, ax, az, tx, tz, ex, ez, town, list)) return true;
            return false;
        }

        bool MineTrail(float sx, float sz, float ax, float az, TownPlan[] plans, RoadSegment[] net, TownPlan own, List<RoadSegment> list)
        {
            if (ax < 0 || az < 0 || ax >= worldM || az >= worldM) return false;
            var targets = TrailTargets(sx, sz, TrailMineReachM, plans, net, TrailMineTargets);
            Fallbacks.Add(Fallbacks.MineHeads);
            Fallbacks.Add(Fallbacks.TrailMineTargets, targets.Count == TrailMineTargets);
            if (own != null)
            {
                var spur = TrailTargets(sx, sz, TrailMineReachM, new[] { own }, Array.Empty<RoadSegment>(), 2);
                targets.RemoveAll(t => spur.Exists(g => g.tx == t.tx && g.tz == t.tz));
                targets.InsertRange(0, spur);
            }
            int head = RoadCell(az) * rn + RoadCell(ax);
            for (int tries = 0; tries < TrailMineTargets && targets.Count > 0; tries++)
            {
                Fallbacks.Add(Fallbacks.MineSearches);
                var goals = new int[targets.Count];
                for (int k = 0; k < goals.Length; k++) goals[k] = RoadCell(targets[k].tz) * rn + RoadCell(targets[k].tx);
                List<int> path; List<byte> jumps; List<Bored> bored;
                int reached = Array.IndexOf(goals, head) >= 0 ? head : -1;
                if (reached >= 0) { path = new List<int> { head }; jumps = new List<byte> { 0 }; bored = new List<Bored>(); }
                else path = Route(RoadCell(ax), RoadCell(az), goals, false, out jumps, out bored, out reached);
                if (path == null) return false;
                int at = Array.IndexOf(goals, reached);
                var t = targets[at];
                if (Lay(sx, sz, path, jumps, bored, t.tx, t.tz, t.ex, t.ez, t.town, list)) return true;
                targets.RemoveAt(at);
            }
            Fallbacks.Add(Fallbacks.TrailMineTargets, targets.Count > 0);
            return false;
        }

        bool TrailTo(float sx, float sz, float ax, float az, float tx, float tz, float ex, float ez, bool town, List<RoadSegment> list)
        {
            List<int> path; List<byte> jumps; List<Bored> bored;
            if (RoadCell(ax) == RoadCell(tx) && RoadCell(az) == RoadCell(tz)) { path = new List<int> { RoadCell(az) * rn + RoadCell(ax) }; jumps = new List<byte> { 0 }; bored = new List<Bored>(); }
            else path = Route(RoadCell(ax), RoadCell(az), RoadCell(tx), RoadCell(tz), false, out jumps, out bored);
            return path != null && Lay(sx, sz, path, jumps, bored, tx, tz, ex, ez, town, list);
        }

        bool Lay(float sx, float sz, List<int> path, List<byte> jumps, List<Bored> bored, float tx, float tz, float ex, float ez, bool town, List<RoadSegment> list)
        {
            var runs = Runs(path, jumps, out var joins);
            var (fx, fz) = runs[0];
            var (lx, lz) = runs[runs.Count - 1];
            while (fx.Count >= 2 && (fx[0] - sx) * (fx[1] - fx[0]) + (fz[0] - sz) * (fz[1] - fz[0]) < 0)
            {
                fx.RemoveAt(0);
                fz.RemoveAt(0);
            }
            for (int m = lx.Count - 1; m > 0 && (tx - lx[m]) * (lx[m] - lx[m - 1]) + (tz - lz[m]) * (lz[m] - lz[m - 1]) < 0; m--)
            {
                if (town && RoadFault(lx[m - 1], lz[m - 1], tx, tz, out _) != null)
                {
                    float ax = lx[m] - lx[m - 1], az = lz[m] - lz[m - 1], at = ((tx - lx[m - 1]) * ax + (tz - lz[m - 1]) * az) / (ax * ax + az * az);
                    if (at > 0f) { lx[m] = lx[m - 1] + ax * at; lz[m] = lz[m - 1] + az * at; break; }
                }
                lx.RemoveAt(m);
                lz.RemoveAt(m);
            }
            int end = lx.Count - 1;
            if (!town && runs.Count == 1 && lx.Count == 1 && (tx - lx[0]) * (lx[0] - sx) + (tz - lz[0]) * (lz[0] - sz) < 0)
            {
                if (RoadFault(sx, sz, tx, tz, out _) != null) return false;
                AddRun(sx, sz, tx, tz, list, TrailHalfM);
                return Finish(list, list.Count - 1, bored);
            }
            if (RoadFault(sx, sz, fx[0], fz[0], out _) != null) return false;
            if (!town && RoadFault(lx[end], lz[end], tx, tz, out _) != null) return false;
            if (town && (!SitesClear(lx[end], lz[end], ex, ez) || !SitesClear(lx[end], lz[end], tx, tz) || !SitesClear(tx, tz, ex, ez) || GateCut(lx[end], lz[end], tx, tz) || GateCut(tx, tz, ex, ez))) return false;
            for (int r = 1; r < runs.Count; r++)
                if (joins[r - 1] == RoadSegment.Bridge && !SitesClear(runs[r - 1].x[runs[r - 1].x.Count - 1], runs[r - 1].z[runs[r - 1].z.Count - 1], runs[r].x[0], runs[r].z[0])) return false;
            int i0 = list.Count;
            AddRun(sx, sz, fx[0], fz[0], list, TrailHalfM);
            EmitRuns(runs, joins, list, true, TrailHalfM);
            if (town) Gateway(lx[end], lz[end], tx, tz, ex, ez, TrailHalfM, list);
            else AddRun(lx[end], lz[end], tx, tz, list, TrailHalfM);
            return Finish(list, i0, bored);
        }

        bool Finish(List<RoadSegment> list, int i0, List<Bored> bored)
        {
            if (!KeepPath(list, i0)) return false;
            int tunnels = 0;
            for (int i = i0; i < list.Count; i++) if (list[i].Kind == RoadSegment.Tunnel) tunnels++;
            bored.RemoveRange(tunnels, bored.Count - tunnels);
            Commit(bored);
            return true;
        }

        public bool KeepPath(List<RoadSegment> list, int i0, bool through = false)
        {
            var path = list.GetRange(i0, list.Count - i0);
            list.RemoveRange(i0, path.Count);
            var laid = list.FindAll(s => Open(s));
            var joins = new List<PathJoin>();
            bool kept = EndAtPaths(list, laid, path, through, joins);
            if (!kept) list.RemoveRange(i0, list.Count - i0);
            else for (int k = joins.Count - 1; k >= 0; k--) Stub(list, laid, joins[k], joins[k].Leaving ? k == joins.Count - 1 : k == 0);
            RecordBridges(list, i0);
            return kept;
        }

        internal static bool Open(in RoadSegment s) => s.Kind == RoadSegment.Dirt || s.Kind == RoadSegment.Ford;

        struct PathJoin
        {
            public int At;
            public float X, Z, DirX, DirZ, Half;
            public bool Leaving;
        }

        static PathJoin JoinOf(in RoadSegment a, float t, int at, bool leaving)
        {
            float dx = a.X1 - a.X0, dz = a.Z1 - a.Z0, len = (leaving ? -1f : 1f) * (float)Math.Sqrt(dx * dx + dz * dz);
            return new PathJoin { At = at, X = a.X0 + t * dx, Z = a.Z0 + t * dz, DirX = dx / len, DirZ = dz / len, Half = a.HalfWidth, Leaving = leaving };
        }

        bool EndAtPaths(List<RoadSegment> list, List<RoadSegment> laid, List<RoadSegment> path, bool through, List<PathJoin> joins)
        {
            const float least = WorldChecks.TrailJoinM;
            var met = new List<(float from, float to)>();
            bool inside = false;
            foreach (var a in path)
            {
                if (!Open(a))
                {
                    if (inside && a.Kind == RoadSegment.Bridge && Beside(laid, a.X1, a.Z1, a.HalfWidth)) continue;
                    if (inside) joins.Add(JoinOf(a, 0f, list.Count, true));
                    inside = false;
                    list.Add(a);
                    continue;
                }
                float dx = a.X1 - a.X0, dz = a.Z1 - a.Z0, len = (float)Math.Sqrt(dx * dx + dz * dz), at = 0f;
                met.Clear();
                foreach (var b in laid) if (Within(a, b, a.HalfWidth + b.HalfWidth, out float from, out float to)) met.Add((from, to));
                met.Sort();
                met.Add((1f, 1f));
                for (int k = 0; k < met.Count; k++)
                {
                    var (from, to) = met[k];
                    if ((from - at) * len > least)
                    {
                        if (inside) joins.Add(JoinOf(a, at, list.Count, true));
                        inside = false;
                        if (!AddPart(a, at, from, len, list)) return false;
                    }
                    if (k == met.Count - 1) break;
                    if (!inside) joins.Add(JoinOf(a, from, list.Count, false));
                    inside = true;
                    if (!through) return true;
                    at = Math.Max(at, to);
                }
            }
            return true;
        }

        bool AddPart(in RoadSegment a, float from, float to, float len, List<RoadSegment> list)
        {
            float dx = a.X1 - a.X0, dz = a.Z1 - a.Z0, least = WorldChecks.TrailJoinM / len;
            int pieces = Math.Max(1, (int)Math.Ceiling(len / rcm));
            var cuts = new List<float> { from, to };
            if (RoadFault(a.X0 + from * dx, a.Z0 + from * dz, a.X0 + to * dx, a.Z0 + to * dz, out _) != null)
            {
                float first = (float)Math.Ceiling(from * pieces) / pieces, last = (float)Math.Floor(to * pieces) / pieces;
                if (last - from > least && to - last > least) cuts.Insert(1, last);
                if (first - from > least && last - first > least) cuts.Insert(1, first);
            }
            for (int k = 0; k + 1 < cuts.Count; k++)
            {
                float t = cuts[k + 1], x0 = a.X0 + cuts[k] * dx, z0 = a.Z0 + cuts[k] * dz, x1 = t < 1f ? a.X0 + t * dx : a.X1, z1 = t < 1f ? a.Z0 + t * dz : a.Z1;
                if (RoadFault(x0, z0, x1, z1, out _) != null) return false;
                AddRun(x0, z0, x1, z1, list, a.HalfWidth);
            }
            return true;
        }

        static bool Beside(List<RoadSegment> laid, float x, float z, float half)
        {
            foreach (var b in laid) if (SegDist(b, x, z) <= half + b.HalfWidth) return true;
            return false;
        }

        static float ToEdge(List<RoadSegment> laid, float x, float z, out float ex, out float ez)
        {
            float gap = float.MaxValue;
            ex = x; ez = z;
            foreach (var b in laid)
            {
                float dx = b.X1 - b.X0, dz = b.Z1 - b.Z0, l2 = dx * dx + dz * dz;
                float t = l2 > 1e-9f ? Math.Max(0f, Math.Min(1f, ((x - b.X0) * dx + (z - b.Z0) * dz) / l2)) : 0f;
                float qx = b.X0 + t * dx - x, qz = b.Z0 + t * dz - z, d = (float)Math.Sqrt(qx * qx + qz * qz);
                if (d - b.HalfWidth >= gap) continue;
                gap = d - b.HalfWidth;
                float part = d > 1e-6f ? gap / d : 0f;
                ex = x + qx * part; ez = z + qz * part;
            }
            return gap;
        }

        void Stub(List<RoadSegment> list, List<RoadSegment> laid, in PathJoin j, bool alone)
        {
            float gap = ToEdge(laid, j.X, j.Z, out float ex, out float ez);
            if (gap < WorldChecks.TrailJoinM) return;
            float into = (ex - j.X) * j.DirX + (ez - j.Z) * j.DirZ;
            if (alone && 2f * into * into < gap * gap)
            {
                ToEdge(laid, j.X + gap * j.DirX, j.Z + gap * j.DirZ, out float lx, out float lz);
                if (RoadFault(j.X, j.Z, lx, lz, out _) == null) { ex = lx; ez = lz; }
            }
            if (RoadFault(j.X, j.Z, ex, ez, out _) != null) return;
            var piece = new List<RoadSegment>();
            if (j.Leaving) AddRun(ex, ez, j.X, j.Z, piece, j.Half);
            else AddRun(j.X, j.Z, ex, ez, piece, j.Half);
            list.InsertRange(j.At, piece);
        }

        internal static bool Within(in RoadSegment a, in RoadSegment b, float r, out float from, out float to)
        {
            from = to = 0f;
            if (Math.Min(a.X0, a.X1) - r > Math.Max(b.X0, b.X1) || Math.Max(a.X0, a.X1) + r < Math.Min(b.X0, b.X1) || Math.Min(a.Z0, a.Z1) - r > Math.Max(b.Z0, b.Z1) || Math.Max(a.Z0, a.Z1) + r < Math.Min(b.Z0, b.Z1)) return false;
            float ax = a.X0, az = a.Z0, dx = a.X1 - a.X0, dz = a.Z1 - a.Z0, bx0 = b.X0, bz0 = b.Z0, bx1 = b.X1, bz1 = b.Z1, r2 = r * r;
            float Far2(float t) => PointSegment2(ax + t * dx, az + t * dz, bx0, bz0, bx1, bz1);
            float lo = 0f, hi = 1f;
            for (int k = 0; k < 40; k++)
            {
                float u = lo + (hi - lo) / 3f, v = hi - (hi - lo) / 3f;
                if (Far2(u) <= Far2(v)) hi = v; else lo = u;
            }
            float near = 0.5f * (lo + hi);
            if (Far2(0f) <= Far2(near)) near = 0f;
            if (Far2(1f) < Far2(near)) near = 1f;
            if (Far2(near) > r2) return false;
            float Edge(float outer)
            {
                if (Far2(outer) <= r2) return outer;
                float inner = near;
                for (int k = 0; k < 24; k++)
                {
                    float m = 0.5f * (inner + outer);
                    if (Far2(m) <= r2) inner = m; else outer = m;
                }
                return inner;
            }
            from = Edge(0f);
            to = Edge(1f);
            return true;
        }

        bool GateCut(float x0, float z0, float x1, float z1)
        {
            if (CutsCanyon(x0, z0, x1, z1)) return true;
            foreach (var (x, z, r) in RoadKeeps())
            {
                float g = r + RoadHalfM + RoadClearM;
                if (PointSegment2(x, z, x0, z0, x1, z1) < g * g) return true;
            }
            return false;
        }

        (float x, float z, float r)[] RoadKeeps()
        {
            var found = roadKeeps;
            if (found != null) return found;
            var list = new List<(float x, float z, float r)>();
            foreach (var (v, r) in Keeps()) list.Add((v.X, v.Z, r));
            list.AddRange(OasisKeeps());
            return roadKeeps = list.ToArray();
        }

        Dictionary<int, List<int>> KeepCells()
        {
            var found = keepCells;
            if (found != null) return found;
            lock (keepCellLock)
            {
                if (keepCells != null) return keepCells;
                var all = RoadKeeps();
                var cells = new Dictionary<int, List<int>>();
                for (int k = 0; k < all.Length; k++)
                {
                    var (x, z, r) = all[k];
                    float g = r + RoadHalfM + RoadClearM + rcm;
                    int a = Math.Max(0, (int)Math.Floor((x - g) / rcm)), b = Math.Min(rn - 1, (int)Math.Ceiling((x + g) / rcm));
                    int c0 = Math.Max(0, (int)Math.Floor((z - g) / rcm)), c1 = Math.Min(rn - 1, (int)Math.Ceiling((z + g) / rcm));
                    for (int gz = c0; gz <= c1; gz++)
                        for (int gx = a; gx <= b; gx++)
                        {
                            if (!cells.TryGetValue(gz * rn + gx, out var l)) cells[gz * rn + gx] = l = new List<int>();
                            l.Add(k);
                        }
                }
                return keepCells = cells;
            }
        }

        bool CutsCanyon(float x0, float z0, float x1, float z1)
        {
            float g = RoadHalfM + RoadClearM;
            foreach (var f in edits)
            {
                if ((f.Shape != FeatureEdit.SlotCanyon && f.Shape != FeatureEdit.Cliff && f.Shape != FeatureEdit.Scar) || Math.Max(x0, x1) + g < f.MinX || Math.Min(x0, x1) - g > f.MaxX || Math.Max(z0, z1) + g < f.MinZ || Math.Min(z0, z1) - g > f.MaxZ) continue;
                int steps = Math.Max(1, (int)Math.Ceiling(Math.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0)) / 2f));
                for (int k = 0; k <= steps; k++)
                {
                    float x = x0 + (x1 - x0) * k / steps, z = z0 + (z1 - z0) * k / steps;
                    if (x + g >= f.MinX && x - g <= f.MaxX && z + g >= f.MinZ && z - g <= f.MaxZ) return true;
                }
            }
            return false;
        }

        bool SitesClear(float x0, float z0, float x1, float z1)
        {
            for (int k = 0; k < trailSites.Count; k++)
            {
                var o = trailSites[k];
                float d = trailGaps[k];
                if (PointSegment2(o.X, o.Z, x0, z0, x1, z1) < d * d) return false;
            }
            return true;
        }

        public List<(float x, float z, float ux, float uz)> MineMouths()
        {
            var mines = new List<FeatureEdit>();
            foreach (var e in edits) if (e.Shape == FeatureEdit.Mine && !Mines.Vertical(e)) mines.Add(e);
            var mouths = new List<(float x, float z, float ux, float uz)>();
            foreach (var e in mines)
            {
                bool inner = false;
                foreach (var f in mines) if (Underground.Same(e.Ax, e.Az, f.Bx, f.Bz)) { inner = true; break; }
                if (inner) continue;
                float dx = e.Ax - e.Bx, dz = e.Az - e.Bz, l = (float)Math.Sqrt(dx * dx + dz * dz);
                if (l > 1e-4f) mouths.Add((e.Ax, e.Az, dx / l, dz / l));
            }
            return mouths;
        }

        void TrailBlockers(List<ObjectInstance> found)
        {
            trailEdits = new List<FeatureEdit>();
            foreach (var group in new[] { SpringEdits(), DungeonEdits() })
                foreach (var f in group)
                    if (f.Shape != FeatureEdit.Boulder && f.Shape != FeatureEdit.Spring && f.Shape != FeatureEdit.Vault && !f.Link) trailEdits.Add(f);
            trailSites = new List<ObjectInstance>(found);
            trailGaps = new float[found.Count];
            for (int k = 0; k < found.Count; k++) trailGaps[k] = TrailGapM(found[k]);
            trailCells = new Dictionary<int, List<int>>();
            for (int k = 0; k < trailEdits.Count + trailSites.Count; k++)
            {
                float x0, z0, x1, z1;
                if (k < trailEdits.Count) { var f = trailEdits[k]; x0 = f.MinX; z0 = f.MinZ; x1 = f.MaxX; z1 = f.MaxZ; }
                else { var o = trailSites[k - trailEdits.Count]; float g = trailGaps[k - trailEdits.Count]; x0 = o.X - g; z0 = o.Z - g; x1 = o.X + g; z1 = o.Z + g; }
                float m = RoadHalfM + rcm;
                int a = Math.Max(0, (int)Math.Floor((x0 - m) / rcm)), b = Math.Min(rn - 1, (int)Math.Ceiling((x1 + m) / rcm));
                int c0 = Math.Max(0, (int)Math.Floor((z0 - m) / rcm)), c1 = Math.Min(rn - 1, (int)Math.Ceiling((z1 + m) / rcm));
                for (int gz = c0; gz <= c1; gz++)
                    for (int gx = a; gx <= b; gx++)
                    {
                        if (!trailCells.TryGetValue(gz * rn + gx, out var l)) trailCells[gz * rn + gx] = l = new List<int>();
                        l.Add(k);
                    }
            }
        }

        float TrailClearM(ObjectInstance o)
        {
            int kind = lib.Objects[o.Def].Placement.Discovery;
            float g = TrailBodyM(o) + RoadHalfM + RoadClearM;
            if (kind == Shrine) g = Math.Max(g, ShrineRoadMinM + RoadClearM);
            if (kind == LoneInn) g = Math.Max(g, LoneInnRoadMinM + RoadClearM);
            if (kind == Monument) g = Math.Max(g, MonumentRoadMinM + RoadClearM);
            return g;
        }

        float TrailGapM(ObjectInstance o)
        {
            float g = TrailClearM(o);
            int kind = lib.Objects[o.Def].Placement.Discovery;
            if (kind != Shrine && kind != LoneInn) return g;
            float d = RoadSide(o.X, o.Z, out _, out _);
            return d == float.MaxValue ? g : Math.Max(g, d + RoadClearM);
        }

        public float RoadSide(float x, float z, out float rx, out float rz)
        {
            var segs = builder.Roads();
            float best = RoadSideReachM * RoadSideReachM;
            rx = x; rz = z;
            bool any = false;
            foreach (int k in RoadsNear(x, z, RoadSideReachM))
            {
                var s = segs[k];
                if (s.Kind == RoadSegment.Tunnel) continue;
                float dx = s.X1 - s.X0, dz = s.Z1 - s.Z0, l2 = dx * dx + dz * dz;
                float t = l2 > 1e-9f ? Math.Max(0f, Math.Min(1f, ((x - s.X0) * dx + (z - s.Z0) * dz) / l2)) : 0f;
                float px = s.X0 + t * dx, pz = s.Z0 + t * dz, d2 = (px - x) * (px - x) + (pz - z) * (pz - z);
                if (d2 < best) { best = d2; rx = px; rz = pz; any = true; }
            }
            return any ? (float)Math.Sqrt(best) : float.MaxValue;
        }

        public bool OnRoad(float x, float z, float r)
        {
            var segs = builder.Roads();
            foreach (int k in RoadsNear(x, z, r + RoadClearM))
            {
                var s = segs[k];
                float g = s.HalfWidth + r + RoadClearM;
                if (s.Kind == RoadSegment.Tunnel)
                {
                    float dx = s.X1 - s.X0, dz = s.Z1 - s.Z0, l = (float)Math.Sqrt(dx * dx + dz * dz), f = l > TunnelStubM ? TunnelStubM / l : 1f;
                    if (PointSegment2(x, z, s.X0, s.Z0, s.X0 + dx * f, s.Z0 + dz * f) < g * g || PointSegment2(x, z, s.X1, s.Z1, s.X1 - dx * f, s.Z1 - dz * f) < g * g) return true;
                    continue;
                }
                if (PointSegment2(x, z, s.X0, s.Z0, s.X1, s.Z1) < g * g) return true;
            }
            return false;
        }

        public static int LanePieces(float x0, float z0, float x1, float z1) => Math.Max(1, (int)Math.Ceiling(Math.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0)) / LaneStepM));

        public float LaneClimb(float x0, float z0, float x1, float z1, int k, int pieces)
        {
            float dx = x1 - x0, dz = z1 - z0, len = (float)Math.Sqrt(dx * dx + dz * dz), ta = (float)k / pieces, tb = (float)(k + 1) / pieces;
            if (len < 1e-6f) return 0;
            return Math.Abs(GroundAt(detail, cm, x0 + dx * tb, z0 + dz * tb) - GroundAt(detail, cm, x0 + dx * ta, z0 + dz * ta)) * pieces / len;
        }

        public float LaneSteepM(float x0, float z0, float x1, float z1)
        {
            int pieces = LanePieces(x0, z0, x1, z1);
            float steep = 0, step = (float)Math.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0)) / pieces;
            for (int k = 0; k < pieces; k++) if (LaneClimb(x0, z0, x1, z1, k, pieces) > LaneGrade) steep += step;
            return steep;
        }

        public bool LaneStepped(TownPlan p, int k, int piece, int pieces, out float climb)
        {
            var l = p.Lanes;
            climb = StreetClimb(detail, p, k, (piece + 0.5f) / pieces);
            return TownStreets.MayStep(p.LaneClass[k / 4]) && climb > StepGrade && !InMouth(p, k, (piece + 0.5f) / pieces * LaneM(l, k));
        }

        static bool InMouth(TownPlan p, int k, float along)
        {
            var l = p.Lanes;
            float len = LaneM(l, k), half = 0.5f * p.LaneWidthM;
            if (len < 1e-6f) return false;
            float dx = (l[k + 2] - l[k]) / len, dz = (l[k + 3] - l[k + 1]) / len, x = l[k] + dx * along, z = l[k + 1] + dz * along;
            for (int o = 0; o + 3 < l.Length; o += 4)
            {
                if (o == k || TownStreets.MayStep(p.LaneClass[o / 4])) continue;
                for (int side = -1; side <= 1; side++)
                    if (PointSegment2(x - dz * half * side, z + dx * half * side, l[o], l[o + 1], l[o + 2], l[o + 3]) < half * half) return true;
            }
            return false;
        }

        static float StreetClimb(TerrainDetail detail, TownPlan p, int k, float at)
        {
            var l = p.Lanes;
            float back = StreetRunM(p, k, -1, at * LaneM(l, k), out float ax, out float az), on = StreetRunM(p, k, 1, (1f - at) * LaneM(l, k), out float bx, out float bz), len = back + on;
            return len < 1e-6f ? 0f : Math.Abs(detail.Sample(bx, bz) - detail.Sample(ax, az)) / len;
        }

        static float LaneM(float[] l, int k) => (float)Math.Sqrt((l[k + 2] - l[k]) * (l[k + 2] - l[k]) + (l[k + 3] - l[k + 1]) * (l[k + 3] - l[k + 1]));

        static float StreetRunM(TownPlan p, int k, int way, float left, out float x, out float z)
        {
            var l = p.Lanes;
            int end = way > 0 ? 2 : 0;
            for (float gone = left; ; k += 4 * way)
            {
                int next = k + 4 * way;
                bool last = next < 0 || next + 3 >= l.Length || l[k + end] != l[next + 2 - end] || l[k + end + 1] != l[next + 3 - end]
                    || (p.LaneClass[k / 4] == StreetClass.Bridge) != (p.LaneClass[next / 4] == StreetClass.Bridge);
                if (gone < BenchNodeM && !last)
                {
                    gone += LaneM(l, next);
                    continue;
                }
                float len = LaneM(l, k), over = Math.Max(0f, gone - BenchNodeM), t = len < 1e-6f ? 0f : Math.Min(1f, over / len);
                x = l[k + end] + (l[k + 2 - end] - l[k + end]) * t;
                z = l[k + end + 1] + (l[k + 3 - end] - l[k + end + 1]) * t;
                return Math.Min(gone, BenchNodeM);
            }
        }

        void LaneRuns(TownPlan p, int lane, float half, List<RoadSegment> list)
        {
            float x0 = p.Lanes[lane], z0 = p.Lanes[lane + 1], x1 = p.Lanes[lane + 2], z1 = p.Lanes[lane + 3];
            int pieces = LanePieces(x0, z0, x1, z1);
            float len = LaneM(p.Lanes, lane), at = 0f;
            bool run = false;
            void Lay(float to)
            {
                float a = at / len, b = to >= len ? 1f : to / len;
                list.Add(new RoadSegment { X0 = x0 + (x1 - x0) * a, Z0 = z0 + (z1 - z0) * a, X1 = to >= len ? x1 : x0 + (x1 - x0) * b, Z1 = to >= len ? z1 : z0 + (z1 - z0) * b, HalfWidth = half, Kind = RoadSegment.Lane, Steps = run ? 1 : 0 });
            }
            void Turn(float m, bool steps)
            {
                if (steps == run) return;
                if (m - at > LaneSliverM) { Lay(m); at = m; }
                run = steps;
            }
            for (int k = 0; k < pieces; k++)
            {
                float from = len * k / pieces, to = len * (k + 1) / pieces;
                if (!LaneStepped(p, lane, k, pieces, out _)) { Turn(from, false); continue; }
                float lo = 0.5f * (from + to), hi = lo;
                while (lo > from && !InMouth(p, lane, Math.Max(from, lo - MouthStepM))) lo = Math.Max(from, lo - MouthStepM);
                while (hi < to && !InMouth(p, lane, Math.Min(to, hi + MouthStepM))) hi = Math.Min(to, hi + MouthStepM);
                if (lo > from) Turn(from, false);
                Turn(lo, true);
                if (hi < to) Turn(hi, false);
            }
            Lay(len);
        }

        public string RoadFault(float x0, float z0, float x1, float z1, out bool ford, float most = 0)
        {
            ford = false;
            float dx = x1 - x0, dz = z1 - z0, len = (float)Math.Sqrt(dx * dx + dz * dz);
            int pieces = Math.Max(1, (int)Math.Ceiling(len / rcm));
            for (int k = 0; k < pieces; k++)
            {
                float ta = (float)k / pieces, tb = (float)(k + 1) / pieces;
                string f = StepFault(x0 + dx * ta, z0 + dz * ta, x0 + dx * tb, z0 + dz * tb, out bool wet, most);
                if (f != null) return f;
                ford |= wet;
            }
            return null;
        }

        string KnightFault(float x0, float z0, float x1, float z1, float h0, float h1, out bool ford)
        {
            ford = false;
            float dx = x1 - x0, dz = z1 - z0, len = (float)Math.Sqrt(dx * dx + dz * dz);
            int pieces = Math.Max(1, (int)Math.Ceiling(len / rcm));
            float xa = x0, za = z0, ha = h0;
            for (int k = 0; k < pieces; k++)
            {
                float tb = (float)(k + 1) / pieces, xb = x0 + dx * tb, zb = z0 + dz * tb;
                float hb = xb == x1 && zb == z1 ? h1 : GroundAt(detail, cm, xb, zb);
                string f = StepFault(xa, za, xb, zb, ha, hb, out bool wet);
                if (f != null) return f;
                ford |= wet;
                xa = xb; za = zb; ha = hb;
            }
            return null;
        }

        string StepFault(float x0, float z0, float x1, float z1, out bool ford, float most = 0) => StepFault(x0, z0, x1, z1, GroundAt(detail, cm, x0, z0), GroundAt(detail, cm, x1, z1), out ford, most);

        string StepFault(float x0, float z0, float x1, float z1, float h0, float h1, out bool ford, float most = 0) => StepFault(x0, z0, x1, z1, h0, h1, h0, h1, out ford, false, most);

        string StepFault(float x0, float z0, float x1, float z1, float h0, float h1, float u0, float u1, out bool ford, bool bridge, float most = 0)
        {
            ford = false;
            int last;
            float len = (float)Math.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0));
            if (!bridge && Math.Abs(h1 - h0) > (most > 0 ? most : grade) * len) return "is too steep";
            if (detail.DuneNear(Math.Min(x0, x1), Math.Min(z0, z1), Math.Max(x0, x1), Math.Max(z0, z1))) return "crosses dunes";
            for (int t = 0; t <= 2; t++)
            {
                float x = x0 + (x1 - x0) * 0.5f * t, z = z0 + (z1 - z0) * 0.5f * t;
                if (x < 0 || z < 0 || x >= worldM || z >= worldM) return "leaves the map";
                int i = Cell(z) * n + Cell(x);
                if (w.Sea[i] || w.Water.Lake(i) >= 0) return "crosses standing water";
            }
            float bx0 = Math.Min(x0, x1) - RoadHalfM, bz0 = Math.Min(z0, z1) - RoadHalfM, bx1 = Math.Max(x0, x1) + RoadHalfM, bz1 = Math.Max(z0, z1) + RoadHalfM;
            foreach (int e in EditBins.Ids(bx0, bz0, bx1, bz1))
            {
                ref var f = ref EditBins.Edits[e];
                if (!Bulk(f) || f.Shape == FeatureEdit.Vault || f.Link || bx1 < f.MinX || bx0 > f.MaxX || bz1 < f.MinZ || bz0 > f.MaxZ) continue;
                if (f.MinY < Math.Max(h0, h1) + RoadEditY && f.MaxY > Math.Min(u0, u1) - RoadEditY) return $"meets a feature edit of shape {f.Shape}";
            }
            if (!bridge)
                foreach (int p in Rivers.Near(bx0, bz0, bx1, bz1))
                {
                    float g = Rivers.Half[p] + RoadHalfM;
                    if (SegmentSegment2(x0, z0, x1, z1, Rivers.Ax[p], Rivers.Az[p], Rivers.Bx[p], Rivers.Bz[p]) >= g * g) continue;
                    if (Rivers.Half[p] > FordHalfM) return "crosses a river too wide to ford";
                    ford = true;
                }
            foreach (var p in RoadTowns())
            {
                float g = p.Radius + RoadHalfM;
                if (PointSegment2(p.X, p.Z, x0, z0, x1, z1) < g * g) return "crosses a town";
            }
            var cones = Cones;
            if (cones != null)
                foreach (var v in cones)
                    if (Volcanoes.SegmentGap(v.X, v.Z, x0, z0, x1, z1) < v.Rc + RoadHalfM) return "enters a volcano crater";
            var moraines = MoraineShapes;
            if (moraines != null)
                foreach (var m in moraines)
                    for (int k = 0; k < m.Kettles.Count; k += 4)
                    {
                        float g = Glacial.WaterShare * m.Kettles[k + 2] + Math.Max(RoadHalfM, TunnelHalfM) + RoadClearM;
                        if (PointSegment2(m.Kettles[k], m.Kettles[k + 1], x0, z0, x1, z1) < g * g) return "floods in a kettle";
                    }
            if (siteCells != null)
            {
                last = -1;
                for (int t = 0; t <= 2; t++)
                {
                    int i = RoadCell(z0 + (z1 - z0) * 0.5f * t) * rn + RoadCell(x0 + (x1 - x0) * 0.5f * t);
                    if (i == last || !siteCells.TryGetValue(i, out var near)) continue;
                    last = i;
                    foreach (int k in near)
                    {
                        var o = siteList[k];
                        float g = SiteDisc(o);
                        if (PointSegment2(o.X, o.Z, x0, z0, x1, z1) < g * g) return "crosses a building";
                    }
                }
            }
            var vc = KeepCells();
            var keep = RoadKeeps();
            last = -1;
            for (int t = 0; t <= 2 && vc.Count > 0; t++)
            {
                int i = RoadCell(z0 + (z1 - z0) * 0.5f * t) * rn + RoadCell(x0 + (x1 - x0) * 0.5f * t);
                if (i == last || !vc.TryGetValue(i, out var near)) continue;
                last = i;
                foreach (int k in near)
                {
                    var (x, z, r) = keep[k];
                    float g = r + RoadHalfM + RoadClearM;
                    if (PointSegment2(x, z, x0, z0, x1, z1) < g * g) return "crosses a natural site";
                }
            }
            if (trailCells == null) return null;
            last = -1;
            for (int t = 0; t <= 2; t++)
            {
                int i = RoadCell(z0 + (z1 - z0) * 0.5f * t) * rn + RoadCell(x0 + (x1 - x0) * 0.5f * t);
                if (i == last || !trailCells.TryGetValue(i, out var near)) continue;
                last = i;
                foreach (int k in near)
                {
                    if (k < trailEdits.Count)
                    {
                        var f = trailEdits[k];
                        if (Math.Max(x0, x1) + RoadHalfM < f.MinX || Math.Min(x0, x1) - RoadHalfM > f.MaxX || Math.Max(z0, z1) + RoadHalfM < f.MinZ || Math.Min(z0, z1) - RoadHalfM > f.MaxZ) continue;
                        if (f.MinY < Math.Max(h0, h1) + RoadEditY && f.MaxY > Math.Min(u0, u1) - RoadEditY) return $"meets a feature edit of shape {f.Shape}";
                        continue;
                    }
                    var s = trailSites[k - trailEdits.Count];
                    float d = trailGaps[k - trailEdits.Count];
                    if (PointSegment2(s.X, s.Z, x0, z0, x1, z1) < d * d) return "crosses a discovery";
                }
            }
            return null;
        }

        bool Dry(int x, int z)
        {
            int i = Cell(z * rcm) * n + Cell(x * rcm);
            return !w.Sea[i] && w.Water.Lake(i) < 0;
        }

        public bool LandJoins(float ax, float az, float bx, float bz) => LandJoins(RoadCell(ax, az), RoadCell(bx, bz));

        bool LandJoins(int from, int to)
        {
            landParts ??= new int[rn * rn];
            if (landParts[from] == 0) FloodLand(from);
            return landParts[to] == landParts[from];
        }

        void FloodLand(int from)
        {
            int part = from + 1;
            var open = new Stack<int>();
            void Reach(int x, int z)
            {
                int i = z * rn + x;
                if (landParts[i] != 0) return;
                landParts[i] = part;
                open.Push(i);
            }
            bool Inside(int x, int z) => x >= 0 && z >= 0 && x < rn && z < rn;
            Reach(from % rn, from / rn);
            int most = (int)(Math.Max(TunnelMostM, lib.Roads.SpanM) / rcm);
            while (open.Count > 0)
            {
                int cur = open.Pop(), cx = cur % rn, cz = cur / rn;
                bool shore = false;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int k = 1;
                        while (k <= most && Inside(cx + k * dx, cz + k * dz) && landParts[(cz + k * dz) * rn + cx + k * dx] == 0 && !Dry(cx + k * dx, cz + k * dz)) k++;
                        if (k <= most && Inside(cx + k * dx, cz + k * dz)) Reach(cx + k * dx, cz + k * dz);
                        shore |= k > 1;
                    }
                if (!shore) continue;
                for (int dz = -2; dz <= 2; dz++)
                    for (int dx = -2; dx <= 2; dx++)
                        if (Math.Abs(dx) + Math.Abs(dz) == 3 && Inside(cx + dx, cz + dz) && Dry(cx + dx, cz + dz)) Reach(cx + dx, cz + dz);
            }
        }

        bool Proved(int from, int to)
        {
            if (!floodFailed || !InFlood(from, out int f) || !InFlood(to, out int t)) return false;
            return Done(pathNodes, f, pathStamp) && !Done(pathNodes, t, pathStamp);
        }

        bool InFlood(int cell, out int i)
        {
            int x = cell % rn - floodX, z = cell / rn - floodZ;
            i = z * floodW + x;
            return x >= 0 && z >= 0 && x < floodW && z < floodH;
        }

        TownPlan[] RoadTowns() => townPlans ?? (Monitor.IsEntered(townLock) ? townSpots : null) ?? TownPlans();

        public int[] CutOffTowns()
        {
            Roads();
            var cut = new List<int>(joinTowns);
            cut.RemoveAll(roadTowns.Contains);
            cut.Sort();
            return cut.ToArray();
        }

        void TownWays(List<TownSpot> spots)
        {
            townWays.Clear();
            joinTowns.Clear();
            Fallbacks.Enter("towns/ways");
            townSpots = spots.ConvertAll(s => new TownPlan { Landmark = s.Landmark, X = s.X, Z = s.Z, Radius = s.Radius }).ToArray();
            TunnelStart();
            stepBlocks = stepBeds = null;
            for (int a = 0; a < spots.Count; a++)
                for (int b = a + 1; b < spots.Count; b++)
                    if (RoadPicks(spots, a, b) || RoadPicks(spots, b, a)) TownWay(a, b);
            townSpots = null;
            stepBlocks = stepBeds = null;
            bridgeSeen = null;
            Fallbacks.Leave("towns/ways", townWays.Count);
        }

        void TownWay(int a, int b)
        {
            var pa = townSpots[a]; var pb = townSpots[b];
            float[] wa = SidesTo(pa, pb), wb = SidesTo(pb, pa);
            floodFailed = false;
            int[] sa = GatesTo(pa, pb), sb = GatesTo(pb, pa);
            var starts = new int[sa.Length][];
            var stops = new int[sb.Length][];
            int u = 0, v = 0;
            foreach (var pair in GatePairs(sa.Length, sb.Length))
            {
                var from = starts[pair.u] ??= GateCells(pa, sa[pair.u]);
                var to = stops[pair.v] ??= GateCells(pb, sb[pair.v]);
                if (GateRoute(from, to, null, out _, out _) == null) continue;
                (u, v) = pair;
                joinTowns.Add(pa.Landmark); joinTowns.Add(pb.Landmark);
                break;
            }
            townWays[(a, b)] = (wa[2 * sa[u]], wa[2 * sa[u] + 1]);
            townWays[(b, a)] = (wb[2 * sb[v]], wb[2 * sb[v] + 1]);
        }

        void RejoinTowns(List<TownPlan> plans, Func<int, List<TownPlan>, TownPlan> lay)
        {
            if (joinTowns.Count == 0) return;
            Fallbacks.Enter("towns/rejoin");
            var tried = new HashSet<(int from, int to, float x, float z)>();
            foreach (var way in townWays) tried.Add((way.Key.from, way.Key.to, way.Value.x, way.Value.z));
            int laid = 0;
            for (bool moved = true; moved;)
            {
                moved = false;
                townSpots = plans.ToArray();
                ResetWays();
                var joined = new HashSet<int>();
                foreach (var (a, b) in townWays.Keys)
                    if (a < b && !(joined.Contains(a) && joined.Contains(b)) && Link(townSpots, a, b, new List<RoadSegment>())) { joined.Add(a); joined.Add(b); }
                var again = new HashSet<int>();
                foreach (var (a, b) in new List<(int from, int to)>(townWays.Keys))
                {
                    if (!joinTowns.Contains(plans[a].Landmark) || joined.Contains(a) || again.Contains(a) || again.Contains(b)) continue;
                    if (OtherSide(a, b, tried)) again.Add(a);
                    else if (OtherSide(b, a, tried)) again.Add(b);
                }
                foreach (int k in again)
                {
                    plans[k] = lay(k, plans.FindAll(p => p.Landmark != plans[k].Landmark));
                    laid++;
                    moved = true;
                }
            }
            townSpots = null;
            ResetWays();
            Fallbacks.Leave("towns/rejoin", laid);
        }

        bool OtherSide(int from, int to, HashSet<(int from, int to, float x, float z)> tried)
        {
            var laid = townSpots[from];
            var p = townSpots[from] = new TownPlan { Landmark = laid.Landmark, X = laid.X, Z = laid.Z, Radius = laid.Radius };
            var other = townSpots[to];
            var sides = SidesTo(p, other);
            floodFailed = false;
            bool found = false;
            foreach (int gate in GatesTo(p, other))
            {
                var way = (from, to, sides[2 * gate], sides[2 * gate + 1]);
                if (tried.Contains(way)) continue;
                var cells = GateCells(p, gate);
                foreach (int back in GatesTo(other, p))
                    if (GateRoute(cells, GateCells(other, back), null, out _, out _) != null) { found = true; break; }
                if (!found) continue;
                tried.Add(way);
                townWays[(from, to)] = (way.Item3, way.Item4);
                break;
            }
            townSpots[from] = laid;
            return found;
        }

        void ResetWays()
        {
            TunnelStart();
            laidBridges.Clear();
            stepBlocks = stepBeds = null;
            bridgeSeen = null;
        }

        static float[] SidesTo(TownPlan p, TownPlan to)
        {
            var sides = new float[2 * TownRing + 2];
            float dx = to.X - p.X, dz = to.Z - p.Z, l = (float)Math.Sqrt(dx * dx + dz * dz);
            sides[0] = dx / l; sides[1] = dz / l;
            for (int k = 0; k < TownRing; k++) FanDir(k, 0.70710678f, out sides[2 * k + 2], out sides[2 * k + 3]);
            p.Arrivals = new float[sides.Length];
            for (int k = 0; k < sides.Length; k += 2) { p.Arrivals[k] = p.X + sides[k] * p.Radius; p.Arrivals[k + 1] = p.Z + sides[k + 1] * p.Radius; }
            return sides;
        }

        static List<(int u, int v)> GatePairs(int us, int vs)
        {
            var pairs = new List<(int u, int v)>();
            for (int u = 0; u < us; u++) for (int v = 0; v < vs; v++) pairs.Add((u, v));
            pairs.Sort((p, q) => p.u + p.v != q.u + q.v ? (p.u + p.v).CompareTo(q.u + q.v) : p.u.CompareTo(q.u));
            return pairs;
        }

        bool Link(TownPlan[] plans, int a, int b, List<RoadSegment> list)
        {
            var pa = plans[a]; var pb = plans[b];
            floodFailed = false;
            int[] sa = GatesTo(pa, pb), sb = GatesTo(pb, pa);
            var starts = Array.ConvertAll(sa, g => GateCells(pa, g));
            var stops = Array.ConvertAll(sb, g => GateCells(pb, g));
            var box = new List<int>();
            foreach (var cells in starts) box.AddRange(cells);
            foreach (var cells in stops) box.AddRange(cells);
            var ends = box.ToArray();
            foreach (var (u, v) in GatePairs(sa.Length, sb.Length))
            {
                LaneEnd(pa, sa[u], out float ax, out float az, out float aox, out float aoz);
                LaneEnd(pb, sb[v], out float bx, out float bz, out float bgx, out float bgz);
                var path = GateRoute(starts[u], stops[v], ends, out var jumps, out var bored);
                if (path == null) continue;
                if (path[0] != starts[u][0]) GateEdge(pa, sa[u], out aox, out aoz);
                if (path[path.Count - 1] != stops[v][0]) GateEdge(pb, sb[v], out bgx, out bgz);
                var runs = Runs(path, jumps, out var joins);
                var (fx, fz) = runs[0];
                var (lx, lz) = runs[runs.Count - 1];
                if (GateCut(fx[0], fz[0], aox, aoz) || GateCut(aox, aoz, ax, az) || GateCut(lx[lx.Count - 1], lz[lz.Count - 1], bgx, bgz) || GateCut(bgx, bgz, bx, bz)) continue;
                int gate = list.Count;
                Gateway(fx[0], fz[0], aox, aoz, ax, az, RoadHalfM, list);
                int laid = list.Count;
                EmitRuns(runs, joins, list, false);
                if (!KeepPath(list, laid, true)) { list.RemoveRange(gate, list.Count - gate); continue; }
                Gateway(lx[lx.Count - 1], lz[lz.Count - 1], bgx, bgz, bx, bz, RoadHalfM, list);
                Commit(bored);
                return true;
            }
            return false;
        }

        List<int> GateRoute(int[] starts, int[] stops, int[] box, out List<byte> jumps, out List<Bored> bored)
        {
            jumps = null; bored = null;
            foreach (int from in starts)
                foreach (int to in stops)
                {
                    if (from == to || !LandJoins(from, to) || Proved(from, to)) continue;
                    var path = Route(from % rn, from / rn, new[] { to }, true, out jumps, out bored, out _, box);
                    if (path != null) return path;
                }
            return null;
        }

        int[] GateCells(TownPlan p, int gate)
        {
            LaneEnd(p, gate, out _, out _, out float ox, out float oz);
            GateEdge(p, gate, out float ex, out float ez);
            int first = RoadCell(ox, oz), cx = first % rn, cz = first / rn;
            var near = new List<(float d, int cell)>();
            for (int z = Math.Max(0, cz - GateCellsOut); z <= Math.Min(rn - 1, cz + GateCellsOut); z++)
                for (int x = Math.Max(0, cx - GateCellsOut); x <= Math.Min(rn - 1, cx + GateCellsOut); x++)
                    if (z * rn + x != first && RoadFault(ex, ez, x * rcm, z * rcm, out _) == null)
                        near.Add(((x * rcm - ox) * (x * rcm - ox) + (z * rcm - oz) * (z * rcm - oz), z * rn + x));
            near.Sort();
            var cells = new int[near.Count + 1];
            cells[0] = first;
            for (int k = 0; k < near.Count; k++) cells[k + 1] = near[k].cell;
            return cells;
        }

        const int LatticeBlock = 64, StepBlock = 32, BedTile = 8, BedShades = 250;
        float[][] latticeBlocks;
        byte[][] stepBlocks, stepBeds;

        float LatticeAt(int hx, int hz)
        {
            int across = 2 * rn / LatticeBlock + 1;
            latticeBlocks ??= new float[across * across][];
            ref var b = ref latticeBlocks[hz / LatticeBlock * across + hx / LatticeBlock];
            if (b == null) { b = new float[LatticeBlock * LatticeBlock]; for (int i = 0; i < b.Length; i++) b[i] = float.NaN; }
            ref float h = ref b[hz % LatticeBlock * LatticeBlock + hx % LatticeBlock];
            if (float.IsNaN(h)) h = GroundAt(detail, cm, 0.5f * hx * rcm, 0.5f * hz * rcm);
            return h;
        }

        ref byte StepSeen(ref byte[][] blocks, int cx, int cz, int dir)
        {
            int across = (rn + StepBlock - 1) / StepBlock;
            blocks ??= new byte[across * across][];
            ref var b = ref blocks[cz / StepBlock * across + cx / StepBlock];
            if (b == null) b = new byte[StepBlock * StepBlock * 25];
            return ref b[(cz % StepBlock * StepBlock + cx % StepBlock) * 25 + dir];
        }

        List<(float x, float z)> DoorsteadsOn(TownPlan p)
        {
            var found = new List<(float x, float z)>();
            foreach (var o in p.Members)
            {
                if (!Plotted(o.Def)) continue;
                DoorSpot(o, out float x, out float z);
                p.LaneGap(x, z, out float qx, out float qz);
                found.Add((qx, qz));
            }
            return found;
        }

        void EndAtDoors(TownPlan p, List<RoadSegment> list)
        {
            var doors = DoorsteadsOn(p);
            for (int g = 0; g < p.Gates; g++) EndAtDoor(p.Arrivals[2 * g], p.Arrivals[2 * g + 1], list, doors);
        }

        void EndLanes(TownPlan p)
        {
            var doors = DoorsteadsOn(p);
            if (doors.Count == 0) return;
            var classes = new List<StreetClass>(p.LaneClass);
            var list = new List<RoadSegment>();
            for (int k = 0; k + 3 < p.Lanes.Length; k += 4)
                list.Add(new RoadSegment { X0 = p.Lanes[k], Z0 = p.Lanes[k + 1], X1 = p.Lanes[k + 2], Z1 = p.Lanes[k + 3], HalfWidth = 0.5f * p.LaneWidthM, Kind = RoadSegment.Lane });
            for (int k = 0; k + 1 < p.Lanes.Length; k += 2) EndAtDoor(p.Lanes[k], p.Lanes[k + 1], list, doors, p, classes);
            p.LaneClass = classes.ToArray();
            p.Lanes = new float[4 * list.Count];
            for (int k = 0; k < list.Count; k++) { p.Lanes[4 * k] = list[k].X0; p.Lanes[4 * k + 1] = list[k].Z0; p.Lanes[4 * k + 2] = list[k].X1; p.Lanes[4 * k + 3] = list[k].Z1; }
        }

        static bool AtGate(TownPlan p, float x, float z)
        {
            for (int g = 0; g < p.Gates; g++) if (p.Arrivals[2 * g] == x && p.Arrivals[2 * g + 1] == z) return true;
            return false;
        }

        static void EndAtDoor(float x, float z, List<RoadSegment> list, List<(float x, float z)> doors, TownPlan town = null, List<StreetClass> classes = null)
        {
            for (bool on = true; on && (town == null || !AtGate(town, x, z));)
            {
                int at = -1, met = 0;
                for (int k = 0; k < list.Count; k++)
                    if (list[k].X0 == x && list[k].Z0 == z || list[k].X1 == x && list[k].Z1 == z) { at = k; met++; }
                if (met != 1 || list[at].Kind != RoadSegment.Lane) break;
                var s = list[at];
                bool tail = s.X1 == x && s.Z1 == z;
                float nx = tail ? s.X0 : s.X1, nz = tail ? s.Z0 : s.Z1, dx = nx - x, dz = nz - z, len = (float)Math.Sqrt(dx * dx + dz * dz), keep = len;
                if (len < LaneSliverM) break;
                void Serve(float px, float pz, float wide)
                {
                    float t = Math.Max(0f, ((px - x) * dx + (pz - z) * dz) / len), ox = x + dx * t / len - px, oz = z + dz * t / len - pz;
                    if (t < len && ox * ox + oz * oz <= wide * wide) keep = Math.Min(keep, Math.Max(0f, t - s.HalfWidth));
                }
                foreach (var d in doors) Serve(d.x, d.z, 0.5f * s.HalfWidth);
                for (int k = 0; k < list.Count; k++)
                {
                    if (k == at) continue;
                    var o = list[k];
                    if (o.X0 != nx || o.Z0 != nz) Serve(o.X0, o.Z0, WorldChecks.LaneJoinM);
                    if (o.X1 != nx || o.Z1 != nz) Serve(o.X1, o.Z1, WorldChecks.LaneJoinM);
                }
                on = keep >= len;
                if (on) { list.RemoveAt(at); classes?.RemoveAt(at); x = nx; z = nz; continue; }
                x += dx * keep / len; z += dz * keep / len;
                if (tail) { s.X1 = x; s.Z1 = z; } else { s.X0 = x; s.Z0 = z; }
                list[at] = s;
            }
        }

        public bool DoorsAt(TownPlan p, float x, float z, float reach) =>
            DoorsteadsOn(p).Exists(d => (d.x - x) * (d.x - x) + (d.z - z) * (d.z - z) <= reach * reach);

        static void Gateway(float rx, float rz, float ox, float oz, float ex, float ez, float half, List<RoadSegment> list)
        {
            if ((ox - rx) * (ox - rx) + (oz - rz) * (oz - rz) > 0.01f) list.Add(new RoadSegment { X0 = rx, Z0 = rz, X1 = ox, Z1 = oz, HalfWidth = half, Kind = RoadSegment.Lane });
            list.Add(new RoadSegment { X0 = ox, Z0 = oz, X1 = ex, Z1 = ez, HalfWidth = half, Kind = RoadSegment.Lane });
        }

        static int[] GatesTo(TownPlan p, TownPlan to)
        {
            var order = new int[p.Gates];
            var turn = new float[p.Gates];
            for (int k = 0; k < order.Length; k++)
            {
                order[k] = k;
                p.GateOut(k, 1f, out float x, out float z);
                turn[k] = (x - p.X) * (to.X - p.X) + (z - p.Z) * (to.Z - p.Z);
            }
            Array.Sort(order, (a, b) => turn[a] != turn[b] ? turn[b].CompareTo(turn[a]) : a.CompareTo(b));
            return order;
        }

        static void GateEdge(TownPlan p, int gate, out float x, out float z) => p.GateOut(gate, p.Radius + RoadHalfM + GateEdgeM, out x, out z);

        void LaneEnd(TownPlan p, int gate, out float x, out float z, out float ox, out float oz)
        {
            x = p.Arrivals[2 * gate]; z = p.Arrivals[2 * gate + 1];
            p.GateOut(gate, p.Radius + RoadHalfM + RoadOutCells * rcm, out ox, out oz);
        }

        List<int> RoadPath(int sx, int sz, int[] goals, bool tunnels, out List<byte> jumps, out int reached, int[] box = null)
        {
            jumps = null;
            reached = -1;
            floodFailed = false;
            int lx = sx, hx = sx, lz = sz, hz = sz;
            foreach (int g in goals)
            {
                if (g == sz * rn + sx) return null;
                lx = Math.Min(lx, g % rn); hx = Math.Max(hx, g % rn); lz = Math.Min(lz, g / rn); hz = Math.Max(hz, g / rn);
            }
            if (box != null)
                foreach (int g in box) { lx = Math.Min(lx, g % rn); hx = Math.Max(hx, g % rn); lz = Math.Min(lz, g / rn); hz = Math.Max(hz, g / rn); }
            int margin = Math.Max(RoadMarginCells, (int)(RoadMarginM / rcm));
            int x0 = Math.Max(0, lx - margin), x1 = Math.Min(rn - 1, hx + margin);
            int z0 = Math.Max(0, lz - margin), z1 = Math.Min(rn - 1, hz + margin);
            int bw = x1 - x0 + 1, bh = z1 - z0 + 1, size = bw * bh;
            floodX = x0; floodZ = z0; floodW = bw; floodH = bh;
            if (pathNodes == null || pathNodes.Length < size) { pathNodes = new PathNode[size]; pathStamp = 0; }
            var node = pathNodes;
            int stamp = ++pathStamp;
            foreach (int g in goals) { int gi = (g / rn - z0) * bw + g % rn - x0; Touch(node, gi, stamp); node[gi].Goal = true; }
            bool multi = goals.Length > 1;
            float H(int ax, int az)
            {
                if (!multi) return Heuristic(ax, az, goals[0] % rn, goals[0] / rn);
                int i = (az - z0) * bw + ax - x0;
                Touch(node, i, stamp);
                if (node[i].Hs > 0) return node[i].Hs - 1;
                int best = int.MaxValue;
                foreach (int g in goals)
                {
                    int dx = ax - g % rn, dz = az - g / rn;
                    best = Math.Min(best, dx * dx + dz * dz);
                }
                float h = (float)Math.Sqrt(best) * rcm;
                node[i].Hs = h + 1;
                return h;
            }
            bool bridges = BridgeDef() >= 0;
            float Lattice(int hx, int hz) => LatticeAt(hx, hz);
            var heap = pathHeap ??= new PathHeap();
            heap.Count = 0;
            float Turn(int cur, int cx, int cz, int dx, int dz)
            {
                int f = node[cur].From;
                if (!onTrail || f < 0) return 0f;
                int fx = f % bw + x0, fz = f / bw + z0;
                float at = Lattice(2 * cx, 2 * cz);
                return TurnCost((cx - fx) * rcm, at - Lattice(2 * fx, 2 * fz), (cz - fz) * rcm, dx * rcm, Lattice(2 * (cx + dx), 2 * (cz + dz)) - at, dz * rcm);
            }
            void Jump(int cur, int cx, int cz, int dx, int dz, float ha)
            {
                float step = (dx != 0 && dz != 0 ? 1.41421356f : 1f) * rcm;
                int most = (int)(TunnelMostM / step);
                if (!TunnelEnd(cx * rstep, cz * rstep)) return;
                for (int k = Math.Max(2, (int)Math.Ceiling(TunnelMinM / step)); k <= most; k++)
                {
                    int nx = cx + k * dx, nz = cz + k * dz;
                    if (nx < x0 || nz < z0 || nx > x1 || nz > z1) return;
                    int j = (nz - z0) * bw + (nx - x0);
                    float dist = k * step, hb = Lattice(2 * nx, 2 * nz);
                    if (Done(node, j, stamp) || Math.Abs(hb - ha) > TunnelGrade * dist || TileOfCell(nx * rstep, nz * rstep) != TileOfCell(cx * rstep, cz * rstep) || !TunnelEnd(nx * rstep, nz * rstep)) continue;
                    bool deep = true;
                    for (int m = 1; m < 2 * k && deep; m++)
                    {
                        float t = m / (2f * k), d0 = t * dist, gr = Lattice(2 * cx + m * dx, 2 * cz + m * dz);
                        if (d0 < TunnelStubM) deep = gr >= ha;
                        else if (dist - d0 < TunnelStubM) deep = gr >= hb;
                        else deep = gr >= ha + (hb - ha) * t + TunnelCoverM;
                    }
                    if (!deep || tunnelBan.Contains((long)(cz * rn + cx) * rn * rn + nz * rn + nx)) continue;
                    float c = node[cur].Cost + dist * TunnelCost;
                    if (c < CostOf(node, j, stamp))
                    {
                        Touch(node, j, stamp);
                        node[j].Cost = c; node[j].From = cur; node[j].Tun = 1;
                        heap.Push(c + H(nx, nz), j);
                    }
                    return;
                }
            }
            void Span(int cur, int cx, int cz, int dx, int dz)
            {
                float step = (dx != 0 && dz != 0 ? 1.41421356f : 1f) * rcm, ax = cx * rcm, az = cz * rcm;
                if (Footing(ax, az) != null) return;
                int most = (int)(lib.Roads.SpanM / step), tries = 0;
                bool wet = false;
                for (int k = 1; k <= most; k++)
                {
                    int nx = cx + k * dx, nz = cz + k * dz;
                    if (nx < x0 || nz < z0 || nx > x1 || nz > z1) return;
                    if (RiverUnder(nx * rcm, nz * rcm, 0, out _, out _)) { wet = true; continue; }
                    if (!wet) { if (k >= BridgeLookCells) return; continue; }
                    int j = (nz - z0) * bw + (nx - x0);
                    if (k < 2 || Done(node, j, stamp)) continue;
                    if (!BridgeOk(cz * rn + cx, nz * rn + nx)) { if (++tries >= BridgeTries) { Fallbacks.Add(Fallbacks.BridgeTries); return; } continue; }
                    if (Crowded(ax, az, nx * rcm, nz * rcm) || CrowdedOnPath(cur, ax, az, nx * rcm, nz * rcm)) return;
                    float c = node[cur].Cost + k * step * BridgeCost;
                    if (c < CostOf(node, j, stamp))
                    {
                        Touch(node, j, stamp);
                        node[j].Cost = c; node[j].From = cur; node[j].Tun = 2;
                        heap.Push(c + H(nx, nz), j);
                    }
                    return;
                }
            }
            bool CrowdedOnPath(int cur, float ax, float az, float bx, float bz)
            {
                for (int k = cur; k >= 0 && node[k].From >= 0; k = node[k].From)
                {
                    if (node[k].Tun != 2) continue;
                    int f = node[k].From;
                    if (ObjectField.BridgesCrowd(ax, az, bx, bz, (f % bw + x0) * rcm, (f / bw + z0) * rcm, (k % bw + x0) * rcm, (k / bw + z0) * rcm, BridgeSpacingM)) return true;
                }
                return false;
            }
            int start = (sz - z0) * bw + (sx - x0), end = -1;
            Touch(node, start, stamp);
            node[start].Cost = 0;
            heap.Push(H(sx, sz), start);
            while (heap.Count > 0)
            {
                int cur = heap.Pop();
                if (node[cur].Done) continue;
                node[cur].Done = true;
                Fallbacks.Add(Fallbacks.RoadCells);
                if (node[cur].Goal) { end = cur; break; }
                float here = node[cur].Cost;
                int cx = cur % bw + x0, cz = cur / bw + z0;
                for (int dz = -2; dz <= 2; dz++)
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        int ad = Math.Abs(dx) + Math.Abs(dz);
                        if (ad == 0 || (ad == 2 && dx != 0 && dz == 0) || (ad == 2 && dz != 0 && dx == 0) || ad == 4) continue;
                        int nx = cx + dx, nz = cz + dz;
                        if (nx < x0 || nz < z0 || nx > x1 || nz > z1) continue;
                        int j = (nz - z0) * bw + (nx - x0);
                        if (Done(node, j, stamp)) continue;
                        float ax = cx * rcm, az = cz * rcm, bx = nx * rcm, bz = nz * rcm;
                        float len = (ad == 3 ? 2.23606798f : ad == 2 ? 1.41421356f : 1f) * rcm;
                        float ha = Lattice(2 * cx, 2 * cz), hb = Lattice(2 * nx, 2 * nz), rise = Math.Abs(hb - ha);
                        if (tunnels && ad < 3 && hb > ha && rise > TunnelRise * RoadGrade * len) Jump(cur, cx, cz, dx, dz, ha);
                        bool spanable = bridges && ad < 3;
                        if (rise > grade * len) { if (spanable && WideAhead(cx, cz, dx, dz)) Span(cur, cx, cz, dx, dz); continue; }
                        float floor = here + len * ClimbCost(rise / len) * CostFloor;
                        if (!spanable && floor >= CostOf(node, j, stamp)) continue;
                        bool ford;
                        string why;
                        int dir = (dz + 2) * 5 + dx + 2;
                        ref byte seen = ref StepSeen(ref stepBlocks, cx, cz, dir);
                        if (seen != 0) { why = seen == 3 ? "" : null; ford = seen == 2; }
                        else if (ad == 3) why = KnightFault(ax, az, bx, bz, ha, hb, out ford);
                        else if (dx != 0 && dz != 0)
                        {
                            float hm = Lattice(2 * cx + dx, 2 * cz + dz), mx = (cx + 0.5f * dx) * rcm, mz = (cz + 0.5f * dz) * rcm;
                            why = StepFault(ax, az, mx, mz, ha, hm, out bool f0);
                            bool f1 = false;
                            if (why == null) why = StepFault(mx, mz, bx, bz, hm, hb, out f1);
                            ford = why == null && (f0 || f1);
                        }
                        else why = StepFault(ax, az, bx, bz, ha, hb, out ford);
                        seen = why != null ? (byte)3 : ford ? (byte)2 : (byte)1;
                        if (why != null) { if (spanable && WideAhead(cx, cz, dx, dz)) Span(cur, cx, cz, dx, dz); continue; }
                        if (floor >= CostOf(node, j, stamp)) continue;
                        float mid = Lattice(2 * cx + dx, 2 * cz + dz);
                        float climb = 0.5f * (ClimbCost(Math.Abs(mid - ha) / (0.5f * len)) + ClimbCost(Math.Abs(hb - mid) / (0.5f * len)));
                        float own = len * climb * (ford ? FordCost : 1f), from = here + Turn(cur, cx, cz, dx, dz);
                        if (from + own >= CostOf(node, j, stamp)) continue;
                        float c = from + BedCost(own, len, BedShade(cx, cz, dx, dz));
                        if (c >= CostOf(node, j, stamp)) continue;
                        Touch(node, j, stamp);
                        node[j].Cost = c; node[j].From = cur; node[j].Tun = 0;
                        heap.Push(c + H(nx, nz), j);
                    }
            }
            floodFailed = tunnels && end < 0;
            if (end < 0) return null;
            reached = (end / bw + z0) * rn + end % bw + x0;
            var path = new List<int>();
            jumps = new List<byte>();
            for (int k = end; k >= 0; k = node[k].From) { path.Add((k / bw + z0) * rn + k % bw + x0); jumps.Add(node[k].Tun); }
            path.Reverse();
            jumps.Reverse();
            return path;
        }

        float Heuristic(int ax, int az, int bx, int bz) => (float)Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz)) * rcm;

        float ClimbCost(float slope)
        {
            float s = bend * slope;
            return 1 + s * s;
        }

        static float TurnCost(float ax, float ay, float az, float bx, float by, float bz)
        {
            float la = (float)Math.Sqrt(ax * ax + az * az), lb = (float)Math.Sqrt(bx * bx + bz * bz), fold = -(ax * bx + az * bz) / (la * lb), back = 0.5f + 0.5f * fold;
            float cost = TrailTurnM * back * back / (1f - Math.Min(back, TurnBackMost));
            if (fold <= 0f) return cost;
            float side = Math.Min(Math.Min(la, lb), 2f * (TrailHalfM + TrailBenchEdgeM) * la * lb / Math.Max(Math.Abs(ax * bz - az * bx), 1e-3f)), apart = Math.Abs(ay / la + by / lb);
            return cost + NoBedCost * Math.Max(0f, side - StepRiseMax / Math.Max(apart, 1e-3f));
        }

        float BedCost(float own, float len, float need)
        {
            float t = onTrail ? need : need / BedFit, t4 = t * t * (t * t);
            if (onTrail) return own + len * NoBedCost * (need < 1f ? t4 * t4 : need);
            return own * (need >= 1f ? NoBedCost : 1 + t4);
        }

        float BedShade(int cx, int cz, int dx, int dz)
        {
            if (dz < 0 || dz == 0 && dx < 0) { cx += dx; cz += dz; dx = -dx; dz = -dz; }
            byte shade = StepSeen(ref stepBeds, cx, cz, (dz + 2) * 5 + dx + 2);
            if (shade == 0)
            {
                ShadeBeds(cx - cx % BedTile, cz - cz % BedTile);
                shade = StepSeen(ref stepBeds, cx, cz, (dz + 2) * 5 + dx + 2);
            }
            return (shade - 1f) / BedShades * (onTrail ? BedLeanMost : 1f);
        }

        void ShadeBeds(int tx, int tz)
        {
            _ = EditBins;
            Workers.For(0, BedTile * BedTile, k =>
            {
                int cx = tx + k % BedTile, cz = tz + k / BedTile;
                if (cx >= rn || cz >= rn) return;
                float ax = cx * rcm, az = cz * rcm, ha = GroundAt(ax, az);
                for (int dz = 0; dz <= 2; dz++)
                    for (int dx = dz == 0 ? 1 : -2; dx <= 2; dx++)
                    {
                        int ad = Math.Abs(dx) + dz, nx = cx + dx, nz = cz + dz;
                        if (ad == 4 || ad == 2 && (dx == 0 || dz == 0) || nx < 0 || nx >= rn || nz >= rn) continue;
                        float bx = nx * rcm, bz = nz * rcm;
                        float need = Math.Abs(GroundAt(bx, bz) - ha) > grade * rcm * (float)Math.Sqrt(dx * dx + dz * dz) * 1.001f ? 1f : BedNeed(ax, az, bx, bz);
                        StepSeen(ref stepBeds, cx, cz, (dz + 2) * 5 + dx + 2) = (byte)(1 + (int)Math.Round(BedShades * need / (onTrail ? BedLeanMost : 1f)));
                    }
            });
        }

        float BedNeed(float x0, float z0, float x1, float z1)
        {
            var road = new RoadSegment { X0 = x0, Z0 = z0, X1 = x1, Z1 = z1, HalfWidth = onTrail ? TrailHalfM : RoadHalfM, Kind = RoadSegment.Dirt };
            float len = Length(road), cap = BenchCap(road), wide = BenchWide(road), side = wide + FeatureEdit.PadSteepM, most = 0f, lean = 0f;
            if (len <= 0f) return 0f;
            float dx = (x1 - x0) / len, dz = (z1 - z0) / len, ha = GroundAt(x0, z0);
            int pieces = Math.Max(1, (int)Math.Round(len / BenchNodeM));
            float span = len / pieces;
            int probes = Math.Max(1, (int)Math.Ceiling(span / BenchProbeM));
            Span<float> ground = stackalloc float[3 * (probes + 1)];
            for (int k = 0; k < pieces && (onTrail || most < cap); k++)
            {
                float ax = x0 + dx * span * k, az = z0 + dz * span * k, bx = ax + dx * span, bz = az + dz * span, hb = GroundAt(bx, bz), least = float.MaxValue;
                for (int i = 0; i < ground.Length; i++)
                {
                    float t = (float)(i / 3) / probes, off = side * (i % 3 - 1);
                    ground[i] = GroundAt(ax + dx * span * t - dz * off, az + dz * span * t + dx * off);
                    if (i % 3 != 1) least = Math.Min(least, ground[i]);
                }
                float ya = onTrail ? Math.Min(ha, BedMost(least + BenchFillM, ha, cap)) : ha, yb = onTrail ? Math.Min(hb, BedMost(least + BenchFillM, hb, cap)) : hb;
                float rise = Math.Max(-grade * span, Math.Min(grade * span, yb - ya)), low = 0.5f * (ya + yb - rise);
                var plot = new FeatureEdit { Shape = FeatureEdit.Pad, Ax = ax, Az = az, Bx = bx, Bz = bz, Ay = low, By = low + rise, W = wide, T = BenchStartT, H = cap, P = 1 };
                if (Features.PadBlock(w, plot, null, out _, false) == Features.PadWater) return 1f;
                foreach (int e in EditBins.Ids(plot.MinX, plot.MinZ, plot.MaxX, plot.MaxZ))
                {
                    ref var f = ref EditBins.Edits[e];
                    if (Bulk(f) && f.Shape != FeatureEdit.Vault && !f.Link && f.MinX < plot.MaxX && f.MaxX > plot.MinX && f.MinZ < plot.MaxZ && f.MaxZ > plot.MinZ && f.MinY < plot.MaxY && f.MaxY > plot.MinY) return 1f;
                }
                for (int i = 0; i < ground.Length; i++) most = Math.Max(most, Math.Abs(ground[i] - low - rise * ((float)(i / 3) / probes)));
                for (int i = 0; i < ground.Length; i += 3) lean = Math.Max(lean, Math.Abs(ground[i + 2] - ground[i]) / (2 * side));
                ha = hb;
            }
            if (onTrail && most >= cap) return Math.Min(BedLeanMost, Math.Max(1f, lean));
            return Math.Min(1f, most / cap);
        }

        struct PathNode
        {
            public int Stamp, From;
            public float Cost, Hs;
            public byte Tun;
            public bool Done, Goal;
        }

        int[] landParts;
        int floodX, floodZ, floodW, floodH;
        bool floodFailed;
        PathNode[] pathNodes;
        int pathStamp;
        PathHeap pathHeap;

        static void Touch(PathNode[] node, int j, int stamp)
        {
            if (node[j].Stamp == stamp) return;
            node[j] = new PathNode { Stamp = stamp, From = -1, Cost = float.MaxValue };
        }

        static bool Done(PathNode[] node, int j, int stamp) => node[j].Stamp == stamp && node[j].Done;

        static float CostOf(PathNode[] node, int j, int stamp) => node[j].Stamp == stamp ? node[j].Cost : float.MaxValue;

        sealed class PathHeap
        {
            float[] f = new float[256];
            int[] i = new int[256];
            public int Count;

            static bool Before(float fa, int ia, float fb, int ib) => fa < fb || (fa == fb && ia < ib);

            public void Push(float fv, int iv)
            {
                if (Count == f.Length) { Array.Resize(ref f, 2 * Count); Array.Resize(ref i, 2 * Count); }
                int k = Count++;
                while (k > 0)
                {
                    int p = (k - 1) >> 1;
                    if (!Before(fv, iv, f[p], i[p])) break;
                    f[k] = f[p]; i[k] = i[p];
                    k = p;
                }
                f[k] = fv; i[k] = iv;
            }

            public int Pop()
            {
                int top = i[0];
                int n = --Count;
                if (n == 0) return top;
                float fv = f[n]; int iv = i[n];
                int k = 0;
                while (true)
                {
                    int l = 2 * k + 1;
                    if (l >= n) break;
                    int m = l + 1 < n && Before(f[l + 1], i[l + 1], f[l], i[l]) ? l + 1 : l;
                    if (!Before(f[m], i[m], fv, iv)) break;
                    f[k] = f[m]; i[k] = i[m];
                    k = m;
                }
                f[k] = fv; i[k] = iv;
                return top;
            }
        }

        float StepCost(float x0, float z0, float x1, float z1)
        {
            float dx = x1 - x0, dz = z1 - z0, len = (float)Math.Sqrt(dx * dx + dz * dz), cost = 0f, ha = GroundAt(detail, cm, x0, z0);
            int pieces = Math.Max(1, (int)Math.Ceiling(len / rcm));
            for (int k = 1; k <= pieces; k++)
            {
                float s = (k - 1f) / pieces, t = (float)k / pieces, hb = GroundAt(detail, cm, x0 + dx * t, z0 + dz * t);
                cost += BedCost(len / pieces * ClimbCost(Math.Abs(hb - ha) * pieces / len), len / pieces, BedNeed(x0 + dx * s, z0 + dz * s, x0 + dx * t, z0 + dz * t));
                ha = hb;
            }
            return cost;
        }

        public void Pull(List<float> px, List<float> pz)
        {
            float[] climb = new float[px.Count], y = new float[px.Count];
            for (int k = 0; onTrail && k < y.Length; k++) y[k] = GroundAt(detail, cm, px[k], pz[k]);
            for (int k = 1; k < px.Count; k++) climb[k] = climb[k - 1] + StepCost(px[k - 1], pz[k - 1], px[k], pz[k]) + Corner(k - 1, k, k + 1);
            var ox = new List<float> { px[0] }; var oz = new List<float> { pz[0] };
            int at = 0, was = -1, span = WorldConfig.StrideFor(rcm, RoadSpanM, 6);
            while (at < px.Count - 1)
            {
                int next = at + 1, from = was;
                for (int j = Math.Min(px.Count - 1, at + span); j > at + 1; j--)
                    if (Corner(from, at, j) + StepCost(px[at], pz[at], px[j], pz[j]) + Corner(at, j, j + 1) <= PullClimb * (Corner(from, at, at + 1) + climb[j] - climb[at]) && RoadFault(px[at], pz[at], px[j], pz[j], out _) == null && !Folds(at, j)) { next = j; break; }
                ox.Add(px[next]); oz.Add(pz[next]);
                was = at;
                at = next;
            }
            px.Clear(); px.AddRange(ox); pz.Clear(); pz.AddRange(oz);

            float Corner(int a, int b, int c) => !onTrail || a < 0 || c >= px.Count ? 0f : TurnCost(px[b] - px[a], y[b] - y[a], pz[b] - pz[a], px[c] - px[b], y[c] - y[b], pz[c] - pz[b]);

            bool Folds(int from, int to)
            {
                var cut = new RoadSegment { X0 = px[from], Z0 = pz[from], X1 = px[to], Z1 = pz[to] };
                for (int k = 1; k < ox.Count; k++) if (Along(cut, ox, oz, k)) return true;
                for (int k = to + 1; k < px.Count; k++) if (Along(cut, px, pz, k)) return true;
                return false;
            }

            static bool Along(in RoadSegment cut, List<float> x, List<float> z, int k)
            {
                var o = new RoadSegment { X0 = x[k - 1], Z0 = z[k - 1], X1 = x[k], Z1 = z[k] };
                return Math.Max(WorldChecks.Alongside(cut, o), WorldChecks.Alongside(o, cut)) > WorldChecks.TrailAlongMaxM;
            }
        }

        void Smooth(List<float> px, List<float> pz)
        {
            if (px.Count < 3) return;
            var sx = new List<float> { px[0] }; var sz = new List<float> { pz[0] };
            for (int k = 0; k + 1 < px.Count; k++)
            {
                sx.Add(0.75f * px[k] + 0.25f * px[k + 1]); sz.Add(0.75f * pz[k] + 0.25f * pz[k + 1]);
                sx.Add(0.25f * px[k] + 0.75f * px[k + 1]); sz.Add(0.25f * pz[k] + 0.75f * pz[k + 1]);
            }
            sx.Add(px[px.Count - 1]); sz.Add(pz[pz.Count - 1]);
            float was = 0f, now = 0f;
            for (int k = 0; k + 1 < px.Count; k++) was += StepCost(px[k], pz[k], px[k + 1], pz[k + 1]);
            for (int k = 0; k + 1 < sx.Count; k++)
            {
                if (RoadFault(sx[k], sz[k], sx[k + 1], sz[k + 1], out _) != null) return;
                now += StepCost(sx[k], sz[k], sx[k + 1], sz[k + 1]);
            }
            if (now > PullClimb * was) return;
            px.Clear(); px.AddRange(sx); pz.Clear(); pz.AddRange(sz);
        }

        static MetreBox RoadBox(in RoadSegment s, float pad = 0f)
        {
            pad += s.HalfWidth;
            return new MetreBox { X0 = Math.Min(s.X0, s.X1) - pad, Z0 = Math.Min(s.Z0, s.Z1) - pad, X1 = Math.Max(s.X0, s.X1) + pad, Z1 = Math.Max(s.Z0, s.Z1) + pad };
        }

        void IndexRoads(RoadSegment[] segs)
        {
            MetreBins.Build(segs.Length, k => RoadBox(segs[k]), EditGrid.CellsAcross(worldM), out var start, out var items);
            roadStart = start;
            roadItems = items;
        }

        BinIds RoadsNear(float x, float z, float r) => new BinIds(roadStart, roadItems, EditGrid.CellsAcross(worldM), x - r, z - r, x + r, z + r);

        public static float PointSegment2(float x, float z, float ax, float az, float bx, float bz)
        {
            float dx = bx - ax, dz = bz - az, l2 = dx * dx + dz * dz;
            float t = l2 > 1e-9f ? Math.Max(0f, Math.Min(1f, ((x - ax) * dx + (z - az) * dz) / l2)) : 0f;
            float ex = ax + t * dx - x, ez = az + t * dz - z;
            return ex * ex + ez * ez;
        }

        static float SegmentSegment2(float ax, float az, float bx, float bz, float cx, float cz, float dx, float dz)
        {
            float o1 = (bx - ax) * (cz - az) - (bz - az) * (cx - ax), o2 = (bx - ax) * (dz - az) - (bz - az) * (dx - ax);
            float o3 = (dx - cx) * (az - cz) - (dz - cz) * (ax - cx), o4 = (dx - cx) * (bz - cz) - (dz - cz) * (bx - cx);
            if (o1 * o2 < 0 && o3 * o4 < 0) return 0f;
            return Math.Min(Math.Min(PointSegment2(ax, az, cx, cz, dx, dz), PointSegment2(bx, bz, cx, cz, dx, dz)), Math.Min(PointSegment2(cx, cz, ax, az, bx, bz), PointSegment2(dx, dz, ax, az, bx, bz)));
        }
    }
}
