using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public enum StreetClass : byte { Spine, Main, Ring, Cross, Lane, Stair, Bridge, Waterside }

    public struct StreetEdge
    {
        public int A, B, First, Count, Quarter;
        public float Length;
        public StreetClass Class;
    }

    public struct TownSiteGround
    {
        public float ReachedM2, FlatM2, LandM2, PlotM2, EasyM2;
        public bool Open;
    }

    public sealed class StreetGround
    {
        internal float[] Heights;
    }

    public sealed class TownStreetPlan
    {
        public const byte Out = 0, Land = 1, Wet = 2, River = 3, Cliff = 4, Ford = 5;
        public const byte NoPlot = 0, FlatPlot = 1, WalledPlot = 2;

        public float X, Z, OriginX, OriginZ, CellM, WantedM2, BuiltM2, ReachedM2, FlatM2;
        public int Side, Quarters;
        public long RasterBytes;
        public float[] Height, Cost, Reach, QuarterDepth, Points, Nodes;
        public byte[] Kind, Plot;
        public bool[] Extent;
        public short[] Quarter, Block, StreetQuarter;
        public int[] StreetStart;
        public StreetClass[] SegClass, Role;
        public StreetEdge[] Edges;

        public float DepthCap(int c)
        {
            if (Kind[c] == Ford) return QuarterDepth[Quarter[c]];
            float sx = (Height[c + 1] - Height[c - 1]) / (2f * CellM), sz = (Height[c + Side] - Height[c - Side]) / (2f * CellM);
            return QuarterDepth[Quarter[c]] / TownStreets.LevelShare(sx * sx + sz * sz);
        }

        public int RasterCells => Side * Side;
        public int Streets => StreetStart.Length - 1;

        public int CellAt(float x, float z)
        {
            int i = (int)Math.Floor((x - OriginX) / CellM), j = (int)Math.Floor((z - OriginZ) / CellM);
            return i < 0 || j < 0 || i >= Side || j >= Side ? -1 : j * Side + i;
        }

        public byte KindAt(int point)
        {
            int c = CellAt(Points[2 * point], Points[2 * point + 1]);
            return c < 0 ? Out : Kind[c];
        }

        public float SegmentM(int point)
        {
            float dx = Points[2 * point + 2] - Points[2 * point], dz = Points[2 * point + 3] - Points[2 * point + 1];
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        public byte[] Bytes()
        {
            var s = new Sink();
            s.Put(X); s.Put(Z); s.Put(OriginX); s.Put(OriginZ); s.Put(CellM); s.Put(WantedM2); s.Put(BuiltM2); s.Put(ReachedM2); s.Put(FlatM2); s.Put(Side); s.Put(Quarters);
            s.Put(Height, 4); s.Put(Cost, 4); s.Put(Reach, 4); s.Put(QuarterDepth, 4); s.Put(Points, 4); s.Put(Nodes, 4);
            s.Put(Kind, 1); s.Put(Plot, 1); s.Put(Extent, 1); s.Put(Quarter, 2); s.Put(Block, 2); s.Put(StreetQuarter, 2); s.Put(StreetStart, 4);
            s.Put(SegClass.Length);
            foreach (var c in SegClass) s.Put((byte)c);
            foreach (var c in Role) s.Put((byte)c);
            s.Put(Edges.Length);
            foreach (var e in Edges)
            {
                s.Put(e.A); s.Put(e.B); s.Put(e.First); s.Put(e.Count); s.Put(e.Quarter); s.Put(e.Length); s.Put((byte)e.Class);
            }
            return s.Done();
        }

        public byte[] QuarterBytes(int q)
        {
            var s = new Sink();
            s.Put(QuarterDepth[q]);
            for (int c = 0; c < Quarter.Length; c++)
                if (Quarter[c] == q) { s.Put(c); s.Put((int)Block[c]); }
            for (int k = 0; k < Streets; k++)
            {
                if (StreetQuarter[k] != q) continue;
                s.Put(StreetStart[k + 1] - StreetStart[k]);
                for (int i = StreetStart[k]; i < StreetStart[k + 1]; i++)
                {
                    s.Put(Points[2 * i]); s.Put(Points[2 * i + 1]); s.Put((byte)SegClass[i]);
                }
            }
            return s.Done();
        }

        sealed class Sink
        {
            byte[] data = new byte[1024];
            int count;

            void Room(int more)
            {
                if (count + more > data.Length) Array.Resize(ref data, Math.Max(data.Length * 2, count + more));
            }

            public void Put(byte v) { Room(1); data[count++] = v; }

            public void Put(int v)
            {
                Room(4);
                data[count++] = (byte)v; data[count++] = (byte)(v >> 8); data[count++] = (byte)(v >> 16); data[count++] = (byte)(v >> 24);
            }

            public void Put(float v) => Put(BitConverter.SingleToInt32Bits(v));

            public void Put(Array a, int width)
            {
                int size = a.Length * width;
                Put(a.Length);
                Room(size);
                Buffer.BlockCopy(a, 0, data, count, size);
                count += size;
            }

            public byte[] Done()
            {
                Array.Resize(ref data, count);
                return data;
            }
        }
    }

    public static partial class TownStreets
    {
        public const float CellM = 4f, FineM = 2f, LotM2 = 600f, GentleGrade = 0.1f, StepM = 2f, SnapM = 3f, JoinM = 8f, StreetPull = 0.7f, Wander = 0.25f, WanderM = 96f, SpineTurn = 0.25f;
        public const float StreetSide = 1f, SideCapM = 40f, DepthLoM = 18f, DepthHiM = 25f, LongLoM = 70f, LongHiM = 110f, ShortM = 12f, KeepOff = 0.8f, AnchorRiseM = 8f, ContourM = 400f, Eps = 0.002f, CornerM = 0.05f, CornerOff = 0.4f, SlantGrade = 0.9f * ObjectField.RoadGrade, EaseGrade = 0.98f * ObjectField.RoadGrade, SlantCos = 0.996194698f, SlantSin = 0.0871557427f, TackM = 60f;
        public const int MaxSide = 320, SlantTurns = 17, MaxArrivals = 8, MaxSteps = 4096, MinCuts = 8, CutCells = 48, MaxStale = 2, MaxQuarters = 31, QuarterSliver = 12, BlockSliver = 6;

        public static ulong Key(GeneratedWorld w, int town) => Rng.Mix(Rng.Stream(w.Config.Seed, "towns").NextU64() ^ ((ulong)(town + 1) * 0x9E3779B97F4A7C15UL));

        public static float NominalM(int buildings) => (float)Math.Sqrt(buildings * LotM2 / 3.14159265f);

        public static int WantedSide(int buildings) => 2 * (int)Math.Ceiling((1.25f * NominalM(buildings) + 50f) / CellM);

        public static float LevelShare(float g2) => 1f - FeatureEdit.PadFaceGrade * (float)Math.Sqrt(g2);

        public static float HalfM(int buildings) => Math.Min(WantedSide(buildings), MaxSide) / 2 * CellM;
        public static float BandM(int buildings) => HalfM(buildings) - 3f * CellM;

        public static float GradeCap(StreetClass c) =>
            c == StreetClass.Bridge ? float.PositiveInfinity : c == StreetClass.Stair ? ObjectField.LaneStairGrade : MayStep(c) ? ObjectField.TrailGrade : ObjectField.RoadGrade;

        public static bool MayStep(StreetClass c) => c == StreetClass.Cross || c == StreetClass.Lane || c == StreetClass.Stair;

        public static float WindowGrade(TerrainDetail detail, TownStreetPlan p, int first, int last, int i)
        {
            float half = 0.5f * p.SegmentM(i), back = Reached(p, i + 1, first, -1, half, out float ax, out float az), on = Reached(p, i, last, 1, half, out float bx, out float bz);
            return back + on > 0f ? Math.Abs(detail.Sample(bx, bz) - detail.Sample(ax, az)) / (back + on) : 0f;
        }

        static float Reached(TownStreetPlan p, int v, int end, int way, float half, out float x, out float z)
        {
            float gone = -half;
            while (true)
            {
                int to = v + way;
                float len = p.SegmentM(Math.Min(v, to)), over = gone + len - ObjectField.BenchNodeM;
                if (over < 0f && to != end && p.KindAt(to + way) != TownStreetPlan.Ford)
                {
                    gone += len;
                    v = to;
                    continue;
                }
                float t = over > 0f && len > 0f ? 1f - over / len : 1f;
                x = p.Points[2 * v] + (p.Points[2 * to] - p.Points[2 * v]) * t;
                z = p.Points[2 * v + 1] + (p.Points[2 * to + 1] - p.Points[2 * v + 1]) * t;
                return gone + len * t;
            }
        }

        public static TownSiteGround Reach(GeneratedWorld w, TerrainDetail detail, RiverGrid rivers, ulong key, float x, float z, int buildings, float[] arrivals, float capM = ObjectField.PadCapM, float[] keeps = null)
        {
            var site = new Site(w, detail, rivers, key, x, z, buildings, capM);
            site.Raster(keeps);
            site.Mains(arrivals);
            return site.Measure();
        }

        public static TownStreetPlan Plan(GeneratedWorld w, TerrainDetail detail, RiverGrid rivers, ulong key, float x, float z, int buildings, float[] rings, float[] arrivals, int reroll = -1, float[] keeps = null, StreetGround ground = null, TownWaterfront front = null)
        {
            var site = new Site(w, detail, rivers, key, x, z, buildings, ObjectField.PadCapM);
            Fallbacks.Enter("towns/raster");
            site.Raster(keeps, ground);
            Fallbacks.Leave("towns/raster");
            Fallbacks.Enter("towns/streets");
            site.Mains(arrivals, front);
            site.Grow();
            site.Rings(rings);
            Fallbacks.Leave("towns/streets");
            Fallbacks.Enter("towns/blocks");
            site.Quarters();
            site.Blocks(reroll);
            Fallbacks.Leave("towns/blocks");
            return site.Finish();
        }

        static void Classify(TownStreetPlan p, TerrainDetail detail)
        {
            p.Role = new StreetClass[p.Streets];
            for (int s = 0; s < p.Streets; s++)
            {
                int a = p.StreetStart[s], b = p.StreetStart[s + 1] - 1;
                if (b < a) continue;
                p.Role[s] = p.SegClass[a];
                if (b == a) continue;
                bool Bridged(int i) => p.KindAt(i) == TownStreetPlan.Ford || p.KindAt(i + 1) == TownStreetPlan.Ford;
                var grade = new float[b - a];
                for (int i = a; i < b; i++) grade[i - a] = Bridged(i) ? 0f : WindowGrade(detail, p, a, b, i);
                for (int i = a; i < b; i++)
                {
                    if (Bridged(i)) { p.SegClass[i] = StreetClass.Bridge; continue; }
                    float most = grade[i - a];
                    for (int way = -1; way < 2; way += 2)
                    {
                        float gone = 0f;
                        for (int k = i + way; k >= a && k < b && gone < ObjectField.BenchNodeM && !Bridged(k); k += way)
                        {
                            most = Math.Max(most, grade[k - a]);
                            gone += p.SegmentM(k);
                        }
                    }
                    if (most > GradeCap(p.SegClass[i])) p.SegClass[i] = most > GradeCap(StreetClass.Lane) ? StreetClass.Stair : StreetClass.Lane;
                }
                p.SegClass[b] = p.SegClass[b - 1];
            }
        }

        static void Prune(TownStreetPlan p)
        {
            var served = new bool[p.Points.Length / 2];
            var index = new StreetIndex(p);
            for (int c = 0; c < p.RasterCells; c++)
                if (p.Block[c] >= 0 && p.Quarter[c] >= 0) index.Near(c, p.Quarter[c], p.DepthCap(c) + TownStreetChecks.DepthSlackM, DepthLoM, served);
            Graph(p, served);
            int nodes = p.Nodes.Length / 2, count = p.Edges.Length, kept = 0;
            var keep = new bool[count];
            int[] shared = new int[nodes], up = new int[nodes], deg = new int[nodes];
            for (int i = 0; i < nodes; i++) shared[i] = i;
            for (int k = 0; k < count; k++)
            {
                var e = p.Edges[k];
                if (e.Quarter >= 0) continue;
                keep[k] = true;
                shared[TownStreetChecks.Root(shared, e.A)] = TownStreetChecks.Root(shared, e.B);
            }
            var spare = new List<int>();
            var added = new List<int>();
            for (int q = 0; q < p.Quarters; q++)
            {
                Array.Copy(shared, up, nodes);
                spare.Clear(); added.Clear();
                for (int k = 0; k < count; k++)
                {
                    var e = p.Edges[k];
                    if (e.Quarter != q) continue;
                    if (!served[e.First]) { spare.Add(k); continue; }
                    keep[k] = true;
                    up[TownStreetChecks.Root(up, e.A)] = TownStreetChecks.Root(up, e.B);
                }
                if (spare.Count == 0) continue;
                spare.Sort((x, y) => p.Edges[x].Length != p.Edges[y].Length ? p.Edges[x].Length.CompareTo(p.Edges[y].Length) : x.CompareTo(y));
                foreach (int k in spare)
                {
                    int ra = TownStreetChecks.Root(up, p.Edges[k].A), rb = TownStreetChecks.Root(up, p.Edges[k].B);
                    if (ra == rb) continue;
                    up[ra] = rb;
                    keep[k] = true;
                    added.Add(k);
                }
                Array.Clear(deg, 0, nodes);
                for (int k = 0; k < count; k++)
                    if (keep[k] && (p.Edges[k].Quarter < 0 || p.Edges[k].Quarter == q)) { deg[p.Edges[k].A]++; deg[p.Edges[k].B]++; }
                for (bool again = true; again;)
                {
                    again = false;
                    foreach (int k in added)
                    {
                        if (!keep[k] || (deg[p.Edges[k].A] > 1 && deg[p.Edges[k].B] > 1)) continue;
                        keep[k] = false;
                        deg[p.Edges[k].A]--; deg[p.Edges[k].B]--;
                        again = true;
                    }
                }
            }
            for (int k = 0; k < count; k++)
                if (keep[k]) kept++;
            if (kept == count) return;
            var pts = new List<float>();
            var cls = new List<StreetClass>();
            var own = new List<short>();
            var from = new List<int>();
            for (int k = 0, s = 0; k < count; k++)
            {
                var e = p.Edges[k];
                while (e.First >= p.StreetStart[s + 1]) s++;
                if (!keep[k]) continue;
                bool joined = k > 0 && keep[k - 1] && p.Edges[k - 1].First >= p.StreetStart[s] && p.Edges[k - 1].First + p.Edges[k - 1].Count - 1 == e.First;
                if (joined) cls[cls.Count - 1] = p.SegClass[e.First];
                else { from.Add(pts.Count / 2); own.Add(p.StreetQuarter[s]); }
                for (int i = joined ? e.First + 1 : e.First; i < e.First + e.Count; i++)
                {
                    pts.Add(p.Points[2 * i]); pts.Add(p.Points[2 * i + 1]);
                    cls.Add(p.SegClass[i < e.First + e.Count - 1 ? i : i - 1]);
                }
            }
            from.Add(pts.Count / 2);
            p.Points = pts.ToArray(); p.SegClass = cls.ToArray(); p.StreetQuarter = own.ToArray(); p.StreetStart = from.ToArray();
        }

        static long Weld(float x, float z) => ((long)BitConverter.SingleToInt32Bits(x) << 32) | (uint)BitConverter.SingleToInt32Bits(z);

        static int Node(Dictionary<long, int> ids, List<float> nodes, float x, float z)
        {
            long key = Weld(x, z);
            if (ids.TryGetValue(key, out int id)) return id;
            id = nodes.Count / 2;
            ids[key] = id;
            nodes.Add(x); nodes.Add(z);
            return id;
        }

        static void Graph(TownStreetPlan p, bool[] mark)
        {
            var ids = new Dictionary<long, int>();
            var nodes = new List<float>();
            var edges = new List<StreetEdge>();
            for (int s = 0; s < p.Streets; s++)
            {
                int a = p.StreetStart[s], b = p.StreetStart[s + 1] - 1;
                if (b <= a) continue;
                Node(ids, nodes, p.Points[2 * a], p.Points[2 * a + 1]);
                Node(ids, nodes, p.Points[2 * b], p.Points[2 * b + 1]);
            }
            for (int s = 0; s < p.Streets; s++)
            {
                int a = p.StreetStart[s], b = p.StreetStart[s + 1] - 1, from = a;
                float len = 0f;
                for (int i = a + 1; i <= b; i++)
                {
                    len += p.SegmentM(i - 1);
                    if (i < b && p.SegClass[i] == p.SegClass[i - 1] && (mark == null || mark[i] == mark[i - 1]) && !ids.ContainsKey(Weld(p.Points[2 * i], p.Points[2 * i + 1]))) continue;
                    edges.Add(new StreetEdge
                    {
                        A = Node(ids, nodes, p.Points[2 * from], p.Points[2 * from + 1]), B = Node(ids, nodes, p.Points[2 * i], p.Points[2 * i + 1]),
                        First = from, Count = i - from + 1, Quarter = p.StreetQuarter[s], Length = len, Class = p.SegClass[from]
                    });
                    from = i;
                    len = 0f;
                }
            }
            p.Nodes = nodes.ToArray();
            p.Edges = edges.ToArray();
        }

        sealed partial class Site
        {
            const int Reached = 0, Snapped = 1, Stuck = 2;
            const float Inf = float.PositiveInfinity;

            readonly GeneratedWorld w;
            readonly TerrainDetail detail;
            readonly RiverGrid rivers;
            readonly ulong streetKey, quarterKey;
            readonly float cx, cz, ox, oz, wanted, nominal, capM, seatM, padM;
            readonly int side, n, fs;
            readonly int[] ring = new int[8];
            float[] fine;
            readonly float[] height, span, gx, gz, cost, ma, mb, mc, t, tx, tz, t0, d, ddx, ddz, e, ex, ez;
            readonly byte[] kind, plot;
            readonly bool[] pass, build, extent, mask, seen, inq, cut, dropped;
            readonly short[] quarter, block;
            readonly int[] head, comp;
            readonly MinHeap heap = new MinHeap();
            readonly List<float> pts = new List<float>(), sval = new List<float>(), along = new List<float>(), path = new List<float>(), leg = new List<float>(), split = new List<float>();
            readonly TownStreetPlan probe;
            readonly List<int> starts = new List<int>(), next = new List<int>(), joinV = new List<int>(), touched = new List<int>(), part = new List<int>(), cross = new List<int>(), stub = new List<int>(), patch = new List<int>(), patchFirst = new List<int>();
            readonly List<float> patchM2 = new List<float>();
            readonly List<bool> patchIn = new List<bool>();
            readonly List<short> owner = new List<short>(), pown = new List<short>();
            readonly List<StreetClass> cls = new List<StreetClass>();
            float[] depth = Array.Empty<float>();
            long bytes;
            int quarters, mains, arrived, landCells, plotCells, easyCells;
            float built, reached, flat;
            bool live;

            public Site(GeneratedWorld w, TerrainDetail detail, RiverGrid rivers, ulong key, float x, float z, int buildings, float capM)
            {
                this.w = w; this.detail = detail; this.rivers = rivers; this.capM = capM;
                if (w.Objects != null)
                    foreach (var o in w.Objects.Objects)
                        if (o.Parts.Count > 0 && o.Parts[0].Shape == ObjectPart.House) seatM = Math.Max(seatM, o.Placement.SizeMaxM);
                foreach (float at in Structures.HouseSeat) padM = Math.Max(padM, Math.Abs(at) * seatM);
                padM += ObjectField.PadApronM + ObjectField.PadBatterM;
                streetKey = Rng.Mix(Rng.Stream(w.Config.Seed, "town-streets").NextU64() ^ key);
                quarterKey = Rng.Mix(Rng.Stream(w.Config.Seed, "town-quarters").NextU64() ^ key);
                cx = x; cz = z;
                wanted = buildings * LotM2;
                nominal = NominalM(buildings);
                int want = WantedSide(buildings);
                Fallbacks.Add(Fallbacks.StreetRaster, want > MaxSide);
                side = Math.Min(want, MaxSide);
                n = side * side;
                ox = x - side / 2 * CellM; oz = z - side / 2 * CellM;
                for (int k = 0; k < 8; k++) ring[k] = Grid.DY[k] * side + Grid.DX[k];
                fs = 2 * side + 1;
                bytes += 4L * fs * fs;
                span = Floats(Inf);
                height = Floats(0f); gx = Floats(0f); gz = Floats(0f); cost = Floats(Inf);
                ma = Floats(1f); mb = Floats(0f); mc = Floats(1f);
                t = Floats(Inf); tx = Floats(0f); tz = Floats(0f); t0 = Floats(Inf);
                d = Floats(Inf); ddx = Floats(0f); ddz = Floats(0f);
                e = Floats(Inf); ex = Floats(0f); ez = Floats(0f);
                kind = new byte[n]; plot = new byte[n]; bytes += 2L * n;
                pass = Bools(); build = Bools(); extent = Bools(); mask = Bools(); seen = Bools(); inq = Bools(); cut = Bools(); dropped = Bools();
                quarter = Shorts(); block = Shorts();
                head = new int[n]; comp = new int[n]; bytes += 8L * n;
                for (int c = 0; c < n; c++) { head[c] = -1; comp[c] = -1; }
                probe = new TownStreetPlan { OriginX = ox, OriginZ = oz, CellM = CellM, Side = side, Kind = kind, Points = Array.Empty<float>() };
            }

            float[] Floats(float fill)
            {
                var a = new float[n];
                if (fill != 0f) for (int c = 0; c < n; c++) a[c] = fill;
                bytes += 4L * n;
                return a;
            }

            bool[] Bools()
            {
                bytes += n;
                return new bool[n];
            }

            short[] Shorts()
            {
                var a = new short[n];
                for (int c = 0; c < n; c++) a[c] = -1;
                bytes += 2L * n;
                return a;
            }

            float Px(int c) => ox + (c % side + 0.5f) * CellM;

            float Pz(int c) => oz + (c / side + 0.5f) * CellM;

            int CellAt(float x, float z)
            {
                int i = (int)Math.Floor((x - ox) / CellM), j = (int)Math.Floor((z - oz) / CellM);
                return i < 0 || j < 0 || i >= side || j >= side ? -1 : j * side + i;
            }

            int End(int s) => s + 1 < starts.Count ? starts[s + 1] : pts.Count / 2;

            float Norm(int c, float vx, float vz) => (float)Math.Sqrt(Math.Max(0f, ma[c] * vx * vx + 2f * mb[c] * vx * vz + mc[c] * vz * vz));

            static bool Good(float[] f, bool[] open, int c) => (open == null || open[c]) && !float.IsNaN(f[c]) && !float.IsPositiveInfinity(f[c]);

            static float Length(List<float> p)
            {
                float len = 0f;
                for (int k = 2; k < p.Count; k += 2) len += (float)Math.Sqrt((p[k] - p[k - 2]) * (p[k] - p[k - 2]) + (p[k + 1] - p[k - 1]) * (p[k + 1] - p[k - 1]));
                return len;
            }

            bool Corner(float[] f, bool[] open, float x, float z, out int c, out float fx, out float fz)
            {
                float u = (x - ox) / CellM - 0.5f, v = (z - oz) / CellM - 0.5f;
                int i = (int)Math.Floor(u), j = (int)Math.Floor(v);
                fx = u - i; fz = v - j; c = j * side + i;
                if (i < 0 || j < 0 || i >= side - 1 || j >= side - 1) return false;
                return Good(f, open, c) && Good(f, open, c + 1) && Good(f, open, c + side) && Good(f, open, c + side + 1);
            }

            float Val(float[] f, bool[] open, float x, float z)
            {
                if (Corner(f, open, x, z, out int c, out float fx, out float fz))
                    return (f[c] * (1f - fx) + f[c + 1] * fx) * (1f - fz) + (f[c + side] * (1f - fx) + f[c + side + 1] * fx) * fz;
                int h = CellAt(x, z);
                return h >= 0 && Good(f, open, h) ? f[h] : Inf;
            }

            float First(float[] f, float[] fx, float[] fz, bool unit, int c, float x, float z)
            {
                float dx = x - Px(c), dz = z - Pz(c), hx = fx[c], hz = fz[c];
                if (unit) return f[c] - hx * dx - hz * dz;
                float rate = Norm(c, hx, hz);
                return rate > 0f ? f[c] - ((ma[c] * hx + mb[c] * hz) * dx + (mb[c] * hx + mc[c] * hz) * dz) / rate : f[c];
            }

            float Extend(float[] f, float[] fx, float[] fz, bool[] open, bool unit, float x, float z)
            {
                if (Corner(f, open, x, z, out int at, out float ax, out float az))
                    return (f[at] * (1f - ax) + f[at + 1] * ax) * (1f - az) + (f[at + side] * (1f - ax) + f[at + side + 1] * ax) * az;
                int h = CellAt(x, z);
                if (h < 0 || !Good(f, open, h)) return Inf;
                int i = (int)Math.Floor((x - ox) / CellM - 0.5f), j = (int)Math.Floor((z - oz) / CellM - 0.5f);
                float sum = 0f, sw = 0f;
                for (int k = 0; k < 4; k++)
                {
                    int ci = i + (k & 1), cj = j + (k >> 1);
                    if (ci < 0 || cj < 0 || ci >= side || cj >= side) continue;
                    int c = cj * side + ci;
                    if (!Good(f, open, c)) continue;
                    float wgt = ((k & 1) == 0 ? 1f - ax : ax) * ((k >> 1) == 0 ? 1f - az : az);
                    sum += wgt * First(f, fx, fz, unit, c, x, z); sw += wgt;
                }
                return sw > 0f ? sum / sw : First(f, fx, fz, unit, h, x, z);
            }

            bool Gradient(float[] f, bool[] open, float x, float z, out float dx, out float dz, out float val)
            {
                dx = 0f; dz = 0f; val = 0f;
                if (!Corner(f, open, x, z, out int c, out float fx, out float fz)) return false;
                float a = f[c], b = f[c + 1], p = f[c + side], q = f[c + side + 1];
                dx = ((b - a) * (1f - fz) + (q - p) * fz) / CellM;
                dz = ((p - a) * (1f - fx) + (q - b) * fx) / CellM;
                val = (a * (1f - fx) + b * fx) * (1f - fz) + (p * (1f - fx) + q * fx) * fz;
                return true;
            }

            bool Heading(float[] f, float[] fx, float[] fz, bool[] open, float x, float z, out float hx, out float hz)
            {
                hx = 0f; hz = 0f;
                float u = (x - ox) / CellM - 0.5f, v = (z - oz) / CellM - 0.5f;
                int i = (int)Math.Floor(u), j = (int)Math.Floor(v);
                float ax = u - i, az = v - j, sx = 0f, sz = 0f, sw = 0f;
                for (int k = 0; k < 4; k++)
                {
                    int ci = i + (k & 1), cj = j + (k >> 1);
                    if (ci < 0 || cj < 0 || ci >= side || cj >= side) continue;
                    int c = cj * side + ci;
                    if (!Good(f, open, c)) continue;
                    float wgt = ((k & 1) == 0 ? 1f - ax : ax) * ((k >> 1) == 0 ? 1f - az : az);
                    sx += fx[c] * wgt; sz += fz[c] * wgt; sw += wgt;
                }
                float len = (float)Math.Sqrt(sx * sx + sz * sz);
                if (sw > 0f && len >= 0.5f * sw) { hx = sx / len; hz = sz / len; return true; }
                int h = CellAt(x, z);
                if (h < 0 || !Good(f, open, h)) return false;
                len = (float)Math.Sqrt(fx[h] * fx[h] + fz[h] * fz[h]);
                if (len < 0.5f) return false;
                hx = fx[h] / len; hz = fz[h] / len;
                return true;
            }

            bool Flooded(float x, float z, float h)
            {
                float cm = w.Config.CellMeters, level = float.MinValue;
                int size = w.Config.Size, wx = Math.Min(size - 1, Math.Max(0, (int)(x / cm))), wz = Math.Min(size - 1, Math.Max(0, (int)(z / cm)));
                for (int b = -1; b <= 1; b++)
                    for (int a = -1; a <= 1; a++)
                    {
                        int px = wx + a, pz = wz + b;
                        if (px >= 0 && pz >= 0 && px < size && pz < size && w.Sea[pz * size + px]) level = WaterQuery.SeaLevel + ObjectField.ShoreClearM;
                    }
                return h < Math.Max(level, WaterQuery.LakeHeight(w, wx, wz));
            }

            bool PadDry(float x, float z)
            {
                float cm = w.Config.CellMeters;
                int size = w.Config.Size;
                for (int b = Math.Max(0, (int)((z - padM) / cm) - 1); b <= Math.Min(size - 1, (int)((z + padM) / cm) + 1); b++)
                    for (int a = Math.Max(0, (int)((x - padM) / cm) - 1); a <= Math.Min(size - 1, (int)((x + padM) / cm) + 1); a++)
                        if (!Features.Dry(w, b * size + a)) return false;
                return true;
            }

            byte Stream(float x, float z)
            {
                if (rivers == null) return TownStreetPlan.Land;
                bool any = false, ford = true;
                foreach (int p in rivers.Near(x, z, ObjectField.RiverClearM))
                {
                    if (rivers.Distance(p, x, z) >= rivers.Half[p] + ObjectField.RiverClearM) continue;
                    any = true;
                    ford &= rivers.Half[p] <= ObjectField.FordHalfM;
                }
                return !any ? TownStreetPlan.Land : ford ? TownStreetPlan.Ford : TownStreetPlan.River;
            }

            public void Raster(float[] keeps = null, StreetGround ground = null)
            {
                float cm = w.Config.CellMeters, worldM = w.Config.Size * cm, half = side / 2 * CellM, rim = (side / 2 - 1.5f) * CellM, far = half + CellM;
                fine = ground?.Heights ?? new float[fs * fs];
                for (int l = 0; l < fs && ground?.Heights == null; l++)
                    for (int k = 0; k < fs; k++)
                    {
                        float x = ox + k * FineM, z = oz + l * FineM, dx = x - cx, dz = z - cz;
                        bool inside = dx * dx + dz * dz <= far * far && x >= cm && z >= cm && x <= worldM - cm && z <= worldM - cm;
                        fine[l * fs + k] = inside ? detail.Sample(x, z) : float.NaN;
                    }
                if (ground != null) ground.Heights = fine;
                for (int c = 0; c < n; c++)
                {
                    float x = Px(c), z = Pz(c), dx = x - cx, dz = z - cz;
                    bool inside = dx * dx + dz * dz <= half * half && x >= cm && z >= cm && x <= worldM - cm && z <= worldM - cm;
                    height[c] = inside ? fine[(2 * (c / side) + 1) * fs + 2 * (c % side) + 1] : float.NaN;
                }
                float easy = 2f * EdgeRule.WorkM, most = 2f * (capM - ObjectField.PlotCapSlackM);
                float bend = ObjectField.RoadBend * ObjectField.RoadGrade, atGrade = 1f + bend * bend, climb = (atGrade * atGrade - 1f) / (ObjectField.RoadGrade * ObjectField.RoadGrade);
                var frame = new Rng(Rng.Mix(streetKey ^ 0x9E3779B97F4A7C15UL));
                float ux = 1f, uz = 0f;
                for (int tries = 0; tries < 16; tries++)
                {
                    float a = frame.Range(-1f, 1f), b = frame.Range(-1f, 1f), l = a * a + b * b;
                    if (l > 1f || l < 0.01f) continue;
                    l = (float)Math.Sqrt(l);
                    ux = a / l; uz = b / l;
                    break;
                }
                uint grain = (uint)(streetKey >> 32);
                var kept = Kept(keeps);
                for (int j = 1; j < side - 1; j++)
                    for (int i = 1; i < side - 1; i++)
                    {
                        int c = j * side + i;
                        float x = Px(c), z = Pz(c), dx = x - cx, dz = z - cz, h = height[c];
                        if (dx * dx + dz * dz > rim * rim || float.IsNaN(h)) continue;
                        float east = height[c + 1], west = height[c - 1], south = height[c + side], north = height[c - side];
                        if (float.IsNaN(east) || float.IsNaN(west) || float.IsNaN(south) || float.IsNaN(north) || kept[c]) continue;
                        float sx = (east - west) / (2f * CellM), sz = (south - north) / (2f * CellM), g2 = sx * sx + sz * sz;
                        byte water = Flooded(x, z, h) ? TownStreetPlan.Wet : Stream(x, z);
                        kind[c] = water != TownStreetPlan.Land ? water : g2 > ObjectField.LaneStairGrade * ObjectField.LaneStairGrade || Face(i, j) ? TownStreetPlan.Cliff : TownStreetPlan.Land;
                        if (kind[c] != TownStreetPlan.Land && kind[c] != TownStreetPlan.Ford) continue;
                        bool ford = kind[c] == TownStreetPlan.Ford;
                        if (!ford)
                        {
                            span[c] = Seat(x, z, sx, sz, g2);
                            if (span[c] > Structures.SeatM && !PadDry(x, z)) span[c] = Inf;
                            plot[c] = span[c] <= easy ? TownStreetPlan.FlatPlot : span[c] <= most ? TownStreetPlan.WalledPlot : TownStreetPlan.NoPlot;
                            landCells++;
                            if (plot[c] != TownStreetPlan.NoPlot) plotCells++;
                            if (plot[c] == TownStreetPlan.FlatPlot) easyCells++;
                        }
                        if (ford) { sx = 0f; sz = 0f; g2 = 0f; }
                        gx[c] = sx; gz[c] = sz;
                        float tilt = g2 / (ObjectField.SideFit * ObjectField.SideFit);
                        float wander = Math.Max(-1f, Math.Min(1f, Noise.Gradient(grain, (dx * ux + dz * uz) / WanderM, (dz * ux - dx * uz) / WanderM)));
                        float scale = (1f + tilt * tilt) * (1f + Wander * wander) * (ford ? ObjectField.FordCost : 1f), s2 = scale * scale;
                        ma[c] = s2 * (1f + climb * sx * sx); mb[c] = s2 * climb * sx * sz; mc[c] = s2 * (1f + climb * sz * sz);
                        cost[c] = scale * (float)Math.Sqrt(1f + climb * g2);
                        pass[c] = true;
                        build[c] = plot[c] != TownStreetPlan.NoPlot;
                    }
            }

            bool[] Kept(float[] keeps)
            {
                var kept = new bool[n];
                for (int k = 0; keeps != null && k + 4 < keeps.Length; k += 5)
                {
                    float r = keeps[k + 4];
                    int i0 = Math.Max(0, (int)((keeps[k] - r - ox) / CellM)), i1 = Math.Min(side - 1, (int)((keeps[k + 2] + r - ox) / CellM));
                    int j0 = Math.Max(0, (int)((keeps[k + 1] - r - oz) / CellM)), j1 = Math.Min(side - 1, (int)((keeps[k + 3] + r - oz) / CellM));
                    for (int j = j0; j <= j1; j++)
                        for (int i = i0; i <= i1; i++)
                        {
                            float x = Px(j * side + i), z = Pz(j * side + i), dx = x - Math.Max(keeps[k], Math.Min(x, keeps[k + 2])), dz = z - Math.Max(keeps[k + 1], Math.Min(z, keeps[k + 3]));
                            if (dx * dx + dz * dz < r * r) kept[j * side + i] = true;
                        }
                }
                return kept;
            }

            bool Face(int i, int j)
            {
                float lim = ObjectField.LaneStairGrade * ObjectField.LaneStairGrade;
                for (int q = 0; q < 4; q++)
                {
                    int at = (2 * j + (q >> 1)) * fs + 2 * i + (q & 1);
                    float h00 = fine[at], h10 = fine[at + 1], h01 = fine[at + fs], h11 = fine[at + fs + 1];
                    float sx = (h10 + h11 - h00 - h01) / CellM, sz = (h01 + h11 - h00 - h10) / CellM;
                    if (sx * sx + sz * sz > lim) return true;
                }
                return false;
            }

            float Fine(float x, float z)
            {
                float u = (x - ox) / FineM, v = (z - oz) / FineM;
                int k = (int)Math.Floor(u), l = (int)Math.Floor(v);
                if (k < 0 || l < 0 || k >= fs - 1 || l >= fs - 1) return float.NaN;
                float fu = u - k, fv = v - l;
                int at = l * fs + k;
                return (fine[at] * (1f - fu) + fine[at + 1] * fu) * (1f - fv) + (fine[at + fs] * (1f - fu) + fine[at + fs + 1] * fu) * fv;
            }

            float Seat(float x, float z, float sx, float sz, float g2)
            {
                if (seatM <= 0f) return Inf;
                float fx = 0f, fz = 1f, lo = Inf, hi = -Inf;
                if (g2 > 1e-8f)
                {
                    float inv = 1f / (float)Math.Sqrt(g2);
                    fx = sx * inv; fz = sz * inv;
                }
                float[] seat = Structures.HouseSeat;
                for (int k = 0; k + 1 < seat.Length; k += 2)
                {
                    float a = seat[k] * seatM, b = seat[k + 1] * seatM, h = Fine(x - fz * a + fx * b, z + fx * a + fz * b);
                    if (float.IsNaN(h)) return Inf;
                    lo = Math.Min(lo, h); hi = Math.Max(hi, h);
                }
                return hi - lo;
            }

            float Update(float[] f, bool[] open, bool unit, int c, int j, out float ux, out float uz)
            {
                double a11 = unit ? 1.0 : ma[c], a12 = unit ? 0.0 : mb[c], a22 = unit ? 1.0 : mc[c], best = double.PositiveInfinity, bx = 0.0, bz = 0.0;
                for (int s = 0; s < 2; s++)
                {
                    int a = (j + 7 + s) & 7, b = (a + 1) & 7, ca = c + ring[a], cb = c + ring[b];
                    if (!open[(a & 1) == 0 ? ca : cb]) continue;
                    bool fa = open[ca] && !float.IsPositiveInfinity(f[ca]), fb = open[cb] && !float.IsPositiveInfinity(f[cb]);
                    if (!fa && !fb) continue;
                    double vax = Grid.DX[a] * CellM, vaz = Grid.DY[a] * CellM, vbx = Grid.DX[b] * CellM, vbz = Grid.DY[b] * CellM;
                    double qa = a11 * vax * vax + 2.0 * a12 * vax * vaz + a22 * vaz * vaz, qb = a11 * vbx * vbx + 2.0 * a12 * vbx * vbz + a22 * vbz * vbz;
                    double cand = double.PositiveInfinity, fx = 0.0, fz = 0.0;
                    if (fa) { cand = f[ca] + Math.Sqrt(qa); fx = vax; fz = vaz; }
                    if (fb)
                    {
                        double single = f[cb] + Math.Sqrt(qb);
                        if (single < cand) { cand = single; fx = vbx; fz = vbz; }
                    }
                    if (fa && fb)
                    {
                        double p = a11 * vax * vbx + a12 * (vax * vbz + vaz * vbx) + a22 * vaz * vbz, lin = p - qa, quad = qb - 2.0 * p + qa, dl = (double)f[cb] - f[ca];
                        if (quad > dl * dl)
                        {
                            double r = Math.Sqrt(Math.Max(0.0, qa * quad - lin * lin) / (quad - dl * dl)), at = (-lin - dl * r) / quad;
                            if (at > 0.0 && at < 1.0)
                            {
                                double both = f[ca] + at * dl + Math.Sqrt(Math.Max(0.0, qa + 2.0 * lin * at + quad * at * at));
                                if (both < cand) { cand = both; fx = vax + at * (vbx - vax); fz = vaz + at * (vbz - vaz); }
                            }
                        }
                    }
                    if (cand < best) { best = cand; bx = fx; bz = fz; }
                }
                double len = Math.Sqrt(bx * bx + bz * bz);
                ux = len > 0.0 ? (float)(bx / len) : 0f;
                uz = len > 0.0 ? (float)(bz / len) : 0f;
                return (float)best;
            }

            void Relax(float[] f, float[] fx, float[] fz, bool[] open, bool unit, float bound, List<int> log)
            {
                float least = unit ? 0.999f * CellM : 0f;
                while (heap.Count > 0)
                {
                    int c = heap.Pop(out float key);
                    if (key > f[c] || key > bound) continue;
                    for (int k = 0; k < 8; k++)
                    {
                        int nb = c + ring[k];
                        if (!open[nb] || least + Math.Min(f[c], Math.Min(f[nb + ring[(k + 3) & 7]], f[nb + ring[(k + 5) & 7]])) >= f[nb]) continue;
                        float tn = Update(f, open, unit, nb, (k + 4) & 7, out float ux, out float uz);
                        if (!(tn < f[nb] - Eps)) continue;
                        if (log != null && float.IsPositiveInfinity(f[nb])) log.Add(nb);
                        f[nb] = tn; fx[nb] = ux; fz[nb] = uz;
                        heap.Push(tn, nb);
                    }
                }
            }

            void Sow(float[] f, float[] fx, float[] fz, bool[] open, bool unit, int v, float from)
            {
                float x = pts[2 * v], z = pts[2 * v + 1];
                int at = CellAt(x, z);
                if (at < 0) return;
                int ci = at % side, cj = at / side;
                for (int j = Math.Max(1, cj - 1); j <= Math.Min(side - 2, cj + 1); j++)
                    for (int i = Math.Max(1, ci - 1); i <= Math.Min(side - 2, ci + 1); i++)
                    {
                        int c = j * side + i;
                        if (!open[c]) continue;
                        float dx = x - Px(c), dz = z - Pz(c), len = (float)Math.Sqrt(dx * dx + dz * dz), val = from + (unit ? len : Norm(c, dx, dz));
                        if (!(val < f[c] - Eps)) continue;
                        f[c] = val;
                        if (len > 1e-4f) { fx[c] = dx / len; fz[c] = dz / len; }
                        heap.Push(val, c);
                    }
            }

            void See(float[] f, float[] fx, float[] fz, bool[] open, int p, float r, List<int> log)
            {
                int pi = p % side, pj = p / side, n = (int)(r / CellM);
                float x = Px(p), z = Pz(p);
                for (int j = Math.Max(1, pj - n); j <= Math.Min(side - 2, pj + n); j++)
                    for (int i = Math.Max(1, pi - n); i <= Math.Min(side - 2, pi + n); i++)
                    {
                        int c = j * side + i;
                        if (c == p || !open[c]) continue;
                        float dx = x - Px(c), dz = z - Pz(c), len = (float)Math.Sqrt(dx * dx + dz * dz);
                        if (len > r || !(len < f[c] - Eps)) continue;
                        bool clear = true;
                        for (float m = StepM; m < len && clear; m += StepM)
                        {
                            int at = CellAt(x - dx / len * m, z - dz / len * m);
                            clear = at >= 0 && open[at];
                        }
                        if (!clear) continue;
                        if (float.IsPositiveInfinity(f[c])) log.Add(c);
                        f[c] = len; fx[c] = dx / len; fz[c] = dz / len;
                        heap.Push(len, c);
                    }
            }

            bool Clear(float x0, float z0, float x1, float z1)
            {
                float u0 = (x0 - ox) / CellM, v0 = (z0 - oz) / CellM, u1 = (x1 - ox) / CellM, v1 = (z1 - oz) / CellM;
                int i = (int)Math.Floor(u0), j = (int)Math.Floor(v0), i1 = (int)Math.Floor(u1), j1 = (int)Math.Floor(v1);
                int si = i1 > i ? 1 : -1, sj = j1 > j ? 1 : -1;
                float du = Math.Abs(u1 - u0), dv = Math.Abs(v1 - v0);
                float tu = i == i1 ? Inf : (si > 0 ? i + 1 - u0 : u0 - i) / du, tv = j == j1 ? Inf : (sj > 0 ? j + 1 - v0 : v0 - j) / dv;
                while (true)
                {
                    if (i < 0 || j < 0 || i >= side || j >= side || !pass[j * side + i]) return false;
                    if (i == i1 && j == j1) return true;
                    if (j == j1 || (i != i1 && tu < tv)) { i += si; tu += 1f / du; }
                    else { j += sj; tv += 1f / dv; }
                }
            }

            int Near(float x, float z, float r, int own, bool sight, float most = Inf)
            {
                int ci = (int)Math.Floor((x - ox) / CellM), cj = (int)Math.Floor((z - oz) / CellM), reach = (int)Math.Ceiling(r / CellM), best = -1;
                float bd = r * r;
                for (int j = Math.Max(0, cj - reach); j <= Math.Min(side - 1, cj + reach); j++)
                    for (int i = Math.Max(0, ci - reach); i <= Math.Min(side - 1, ci + reach); i++)
                        for (int v = head[j * side + i]; v >= 0; v = next[v])
                        {
                            if (pown[v] != -1 && pown[v] != own) continue;
                            float dx = pts[2 * v] - x, dz = pts[2 * v + 1] - z, dd = dx * dx + dz * dz;
                            if (!(dd < bd || (dd == bd && (best < 0 || v < best)))) continue;
                            if (sight && !Clear(x, z, pts[2 * v], pts[2 * v + 1]) || most < Inf && Laid(pts[2 * v], pts[2 * v + 1]) > most) continue;
                            bd = dd; best = v;
                        }
                return best;
            }

            int Nearest(float x, float z, float r, int own, float most = Inf)
            {
                int v = Near(x, z, r, own, false, most);
                return v < 0 || Clear(x, z, pts[2 * v], pts[2 * v + 1]) ? v : Near(x, z, r, own, true, most);
            }

            void Vertex(float x, float z, short own, StreetClass c)
            {
                int v = pts.Count / 2, cell = CellAt(x, z);
                pts.Add(x); pts.Add(z); pown.Add(own); cls.Add(c); sval.Add(0f); along.Add(0f);
                next.Add(cell >= 0 ? head[cell] : -1);
                if (cell >= 0) head[cell] = v;
            }

            void Split(List<float> p)
            {
                split.Clear();
                for (int k = 0; k < p.Count; k += 2)
                {
                    float x = p[k], z = p[k + 1];
                    if (k > 0)
                    {
                        float px = p[k - 2], pz = p[k - 1];
                        int parts = (int)Math.Ceiling(Math.Sqrt((x - px) * (x - px) + (z - pz) * (z - pz)) / (StepM * 1.25f));
                        for (int q = 1; q < parts; q++) { split.Add(px + (x - px) * q / parts); split.Add(pz + (z - pz) * q / parts); }
                    }
                    split.Add(x); split.Add(z);
                }
            }

            bool Steep(List<float> p)
            {
                Split(p);
                if (probe.Points.Length < split.Count) probe.Points = new float[2 * split.Count];
                split.CopyTo(probe.Points);
                int last = split.Count / 2 - 1;
                for (int i = 0; i < last; i++)
                {
                    if (probe.KindAt(i) == TownStreetPlan.Ford || probe.KindAt(i + 1) == TownStreetPlan.Ford) continue;
                    if (WindowGrade(detail, probe, 0, last, i) > GradeCap(StreetClass.Stair)) return true;
                }
                return false;
            }

            int Commit(List<float> p, short own, StreetClass c, int joined)
            {
                int s = starts.Count;
                starts.Add(pts.Count / 2); owner.Add(own); joinV.Add(joined);
                Split(p);
                for (int k = 0; k < split.Count; k += 2) Vertex(split[k], split[k + 1], own, c);
                return s;
            }

            void Close(float x, float z)
            {
                int m = path.Count;
                float dx = path[m - 2] - x, dz = path[m - 1] - z;
                if (dx * dx + dz * dz < 0.0025f) { path[m - 2] = x; path[m - 1] = z; }
                else { path.Add(x); path.Add(z); }
            }

            void Round(float x, float z, int h, int to, int via)
            {
                float vx = 0.5f * (Px(h) + Px(to)), vz = 0.5f * (Pz(h) + Pz(to)), dx = Px(to) - x, dz = Pz(to) - z;
                float corner = dx * (vz - z) - dz * (vx - x), far = dx * (Pz(via) - z) - dz * (Px(via) - x);
                if (far < 0f) corner = -corner;
                if (corner <= -CornerM * (float)Math.Sqrt(dx * dx + dz * dz)) return;
                path.Add(vx + (Px(via) - vx) * CornerOff); path.Add(vz + (Pz(via) - vz) * CornerOff);
            }

            bool Join(float x, float z, float r, int own, float most, out int joined)
            {
                joined = Nearest(x, z, r, own, most);
                if (joined >= 0) Close(pts[2 * joined], pts[2 * joined + 1]);
                return joined >= 0;
            }

            float Climb(float x, float z, float hx, float hz) => Math.Abs(Fine(x + hx * ObjectField.BenchNodeM, z + hz * ObjectField.BenchNodeM) - Fine(x, z)) / ObjectField.BenchNodeM;

            float Laid(float x, float z)
            {
                const float Reach = ObjectField.BenchNodeM;
                float toX = x, toZ = z, len = 0f, most = 0f, h = detail.Sample(x, z);
                for (int k = path.Count - 2; k >= 0 && len < 2f * Reach; k -= 2)
                {
                    int c = CellAt(path[k], path[k + 1]);
                    if (c >= 0 && kind[c] == TownStreetPlan.Ford) break;
                    float dx = path[k] - toX, dz = path[k + 1] - toZ, step = (float)Math.Sqrt(dx * dx + dz * dz), at = (Reach - len) / step;
                    if (at > 0f && at < 1f) most = Math.Abs(h - detail.Sample(toX + dx * at, toZ + dz * at)) / Reach;
                    len += step;
                    toX = path[k]; toZ = path[k + 1];
                    if (len >= Reach) most = Math.Max(most, Math.Abs(h - detail.Sample(toX, toZ)) / len);
                }
                return most;
            }

            float Next(float x, float z, float hx, float hz) => Math.Max(Climb(x, z, hx, hz), Laid(x + hx * StepM, z + hz * StepM));

            void Slant(float[] f, float[] fx, float[] fz, bool[] open, float x, float z, float cur, ref float hx, ref float hz, ref int tack, ref float leg)
            {
                const float Reach = ObjectField.BenchNodeM;
                bool easy = !(Next(x, z, hx, hz) > SlantGrade);
                float gx = Fine(x + Reach, z) - Fine(x - Reach, z), gz = Fine(x, z + Reach) - Fine(x, z - Reach), g = (float)Math.Sqrt(gx * gx + gz * gz);
                float up = gx * hx + gz * hz < 0f ? -1f : 1f, ux = up * gx / g, uz = up * gz / g, lean = ux * hz - uz * hx;
                if (!(g > 0f) || easy && (tack == 0 || lean * tack >= 0f || leg >= TackM)) { tack = 0; leg = 0f; return; }
                int first = tack != 0 ? tack : lean < 0f ? -1 : 1;
                float cos = 1f, sin = 0f;
                for (int k = 0; k < 2 * SlantTurns; k++)
                {
                    int way = k < SlantTurns ? first : -first;
                    if (k == SlantTurns) { cos = 1f; sin = 0f; }
                    float turned = cos * SlantCos - sin * SlantSin;
                    sin = sin * SlantCos + cos * SlantSin; cos = turned;
                    float kx = ux * cos - uz * sin * way, kz = ux * sin * way + uz * cos;
                    if (!(Next(x, z, kx, kz) <= SlantGrade) || !Clear(x, z, x + kx * Reach, z + kz * Reach)) continue;
                    if (!(Extend(f, fx, fz, open, false, x + kx * StepM, z + kz * StepM) < cur)) continue;
                    leg = way == tack ? leg + StepM : StepM;
                    hx = kx; hz = kz; tack = way;
                    return;
                }
                tack = 0; leg = 0f;
            }

            int Trace(float[] f, float[] fx, float[] fz, bool[] open, bool unit, float x, float z, int own, float snap, float goalX, float goalZ, out int joined)
            {
                joined = -1;
                path.Clear(); path.Add(x); path.Add(z);
                float cur = Extend(f, fx, fz, open, unit, x, z);
                bool goal = !float.IsNaN(goalX);
                int tack = 0;
                float leg = 0f, most = unit ? Inf : EaseGrade;
                for (int step = 0; step < MaxSteps; step++)
                {
                    if (goal && (goalX - x) * (goalX - x) + (goalZ - z) * (goalZ - z) <= 2.25f * CellM * CellM && Clear(x, z, goalX, goalZ) && (unit || Laid(goalX, goalZ) <= most))
                    {
                        Close(goalX, goalZ);
                        return Reached;
                    }
                    if (snap > 0f && Join(x, z, snap, own, most, out joined)) return Snapped;
                    bool moved = false;
                    if (Heading(f, fx, fz, open, x, z, out float hx, out float hz))
                    {
                        if (Heading(f, fx, fz, open, x + hx * StepM * 0.5f, z + hz * StepM * 0.5f, out float kx, out float kz)) { hx = kx; hz = kz; }
                        if (!unit) Slant(f, fx, fz, open, x, z, cur, ref hx, ref hz, ref tack, ref leg);
                        float nx = x + hx * StepM, nz = z + hz * StepM;
                        int c = CellAt(nx, nz);
                        if (c >= 0 && open[c])
                        {
                            float nv = Extend(f, fx, fz, open, unit, nx, nz);
                            if (nv < cur) { x = nx; z = nz; cur = nv; moved = true; }
                        }
                    }
                    if (!moved)
                    {
                        if (snap > 0f && Join(x, z, JoinM, own, most, out joined)) return Snapped;
                        int h = CellAt(x, z), best = -1, via = -1;
                        float bv = cur;
                        if (h < 0 || h % side < 1 || h % side > side - 2 || h / side < 1 || h / side > side - 2) return Stuck;
                        for (int k = -1; k < 8; k++)
                        {
                            int c = k < 0 ? h : h + ring[k], round = -1;
                            if (!open[c] || !(f[c] < bv)) continue;
                            if (k > 0 && (k & 1) == 1)
                            {
                                int left = h + ring[k - 1], right = h + ring[(k + 1) & 7];
                                if (!open[left] && !open[right]) continue;
                                if (!open[left] || !open[right]) round = open[left] ? left : right;
                            }
                            bv = f[c]; best = c; via = round;
                        }
                        if (best < 0) return Stuck;
                        if (via >= 0) Round(x, z, h, best, via);
                        x = Px(best); z = Pz(best); cur = bv;
                    }
                    path.Add(x); path.Add(z);
                }
                Fallbacks.Add(Fallbacks.StreetTries);
                return Stuck;
            }

            bool Start()
            {
                int mid = side / 2;
                for (int j = Math.Max(1, mid - 6); j < Math.Min(side - 1, mid + 6); j++)
                    for (int i = Math.Max(1, mid - 6); i < Math.Min(side - 1, mid + 6); i++)
                    {
                        int c = j * side + i;
                        if (!pass[c]) continue;
                        float x = Px(c), z = Pz(c), dx = cx - x, dz = cz - z, len = (float)Math.Sqrt(dx * dx + dz * dz), sum = 0f;
                        if (len > 6f * CellM) continue;
                        int parts = Math.Max(1, (int)Math.Ceiling(len));
                        bool clear = true;
                        for (int k = 0; k < parts && clear; k++)
                        {
                            float at = (k + 0.5f) / parts;
                            int on = CellAt(x + dx * at, z + dz * at);
                            clear = on >= 0 && pass[on];
                            if (clear) sum += Norm(on, dx / parts, dz / parts);
                        }
                        if (!clear) continue;
                        t[c] = sum; tx[c] = dx / len; tz[c] = dz / len;
                        heap.Push(sum, c);
                    }
                if (heap.Count == 0) return false;
                Relax(t, tx, tz, pass, false, Inf, null);
                Array.Copy(t, t0, n);
                return true;
            }

            int Arrival(float ax, float az, float bx, float bz, float band, float cos)
            {
                int best = -1;
                float bd = Inf;
                for (int c = 0; c < n; c++)
                {
                    if (!pass[c] || !(t0[c] < Inf)) continue;
                    float dx = Px(c) - cx, dz = Pz(c) - cz, r = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (r <= band || dx * bx + dz * bz < cos * r) continue;
                    float d = (Px(c) - ax) * (Px(c) - ax) + (Pz(c) - az) * (Pz(c) - az);
                    if (d < bd) { bd = d; best = c; }
                }
                return best;
            }

            int WayOut() => Arrival(cx, cz, 0f, 0f, (side / 2 - 3f) * CellM, -1f);

            bool Leaves()
            {
                int c = WayOut();
                return c >= 0 && Trace(t, tx, tz, pass, false, Px(c), Pz(c), -1, SnapM, cx, cz, out _) != Stuck;
            }

            int Anchor(bool water)
            {
                int best = -1;
                float bv = Inf, reach = 1.5f * nominal, centre = Val(height, null, cx, cz);
                for (int c = 0; c < n; c++)
                {
                    if (kind[c] != TownStreetPlan.Land || float.IsPositiveInfinity(t0[c])) continue;
                    float dx = Px(c) - cx, dz = Pz(c) - cz, v;
                    if (dx * dx + dz * dz > reach * reach) continue;
                    if (water)
                    {
                        bool shore = false;
                        for (int k = 0; k < 8; k += 2) shore |= kind[c + ring[k]] == TownStreetPlan.Wet || kind[c + ring[k]] == TownStreetPlan.River;
                        if (!shore) continue;
                        v = t0[c];
                    }
                    else
                    {
                        float rise = height[c] - centre;
                        if (!(rise >= AnchorRiseM)) continue;
                        v = 0.05f * t0[c] - rise;
                    }
                    if (v < bv) { bv = v; best = c; }
                }
                return best;
            }

            void Lay(int c)
            {
                if (c >= 0) Lay(Px(c), Pz(c));
            }

            void Lay(float x, float z)
            {
                int res = Trace(t, tx, tz, pass, false, x, z, -1, SnapM, cx, cz, out int joined);
                if (res == Stuck)
                {
                    Fallbacks.Add(Fallbacks.StreetTries);
                    return;
                }
                if (Length(path) < ShortM) return;
                Ease(path);
                Feed(Commit(path, -1, StreetClass.Main, joined), joined);
            }

            void Feed(int s, int joined)
            {
                int a = starts[s], b = End(s) - 1;
                sval[b] = joined < 0 ? 0f : sval[joined];
                along[b] = joined < 0 ? 0f : along[joined];
                for (int v = b - 1; v >= a; v--)
                {
                    float dx = pts[2 * v + 2] - pts[2 * v], dz = pts[2 * v + 3] - pts[2 * v + 1], len = (float)Math.Sqrt(dx * dx + dz * dz);
                    int on = CellAt(pts[2 * v] + dx * 0.5f, pts[2 * v + 1] + dz * 0.5f);
                    sval[v] = sval[v + 1] + StreetPull * (on >= 0 && pass[on] ? Norm(on, dx, dz) : len);
                    along[v] = along[v + 1] + len;
                }
                for (int v = a; v <= b; v++) Sow(t, tx, tz, pass, false, v, sval[v]);
                Relax(t, tx, tz, pass, false, Inf, null);
            }

            public void Mains(float[] arrivals, TownWaterfront front = null)
            {
                live = Start();
                if (!live) return;
                float band = (side / 2 - 3f) * CellM;
                int count = arrivals == null ? 0 : arrivals.Length / 2;
                Fallbacks.Add(Fallbacks.StreetArrivals, Math.Max(0, count - MaxArrivals));
                count = Math.Min(count, MaxArrivals);
                for (int a = 0; a < count; a++)
                {
                    float bx = arrivals[2 * a], bz = arrivals[2 * a + 1], x = cx + bx * band, z = cz + bz * band;
                    int at = CellAt(x, z);
                    if (at >= 0 && pass[at] && t0[at] < Inf)
                    {
                        Lay(x, z);
                        continue;
                    }
                    int c = Arrival(x, z, bx, bz, band, 0.978f);
                    if (c < 0) c = Arrival(x, z, bx, bz, band, 0.707f);
                    if (c < 0) Fallbacks.Add(Fallbacks.StreetArrivals);
                    Lay(c);
                }
                if (count > 0 && starts.Count == 0) Lay(WayOut());
                arrived = starts.Count;
                if (!Waterfront(front)) Lay(Anchor(true));
                Lay(Anchor(false));
                mains = starts.Count;
                Spine();
            }

            int StreetOf(int v)
            {
                int lo = 0, hi = starts.Count - 1;
                while (lo < hi)
                {
                    int at = (lo + hi + 1) / 2;
                    if (starts[at] <= v) lo = at; else hi = at - 1;
                }
                return lo;
            }

            void Chain(int s, List<int> into)
            {
                into.Clear();
                into.Add(s); into.Add(starts[s]);
                for (int v = joinV[s]; v >= 0;)
                {
                    int on = StreetOf(v);
                    into.Add(on); into.Add(v);
                    v = joinV[on];
                }
            }

            void Mark(List<int> chain, int merge)
            {
                int stop = merge < 0 ? -1 : StreetOf(merge);
                for (int k = 0; k < chain.Count; k += 2)
                {
                    int last = chain[k] == stop ? merge : End(chain[k]) - 1;
                    for (int i = chain[k + 1]; i < last; i++) cls[i] = StreetClass.Spine;
                    if (chain[k] == stop) return;
                }
            }

            void Spine()
            {
                if (arrived == 0) return;
                var ca = new List<int>();
                var cb = new List<int>();
                int ba = 0, bb = -1, bm = -1;
                float bl = -1f;
                for (int a = 0; a < arrived; a++)
                    for (int b = a + 1; b < arrived; b++)
                    {
                        Chain(a, ca); Chain(b, cb);
                        int merge = -1;
                        for (int i = 0; i < ca.Count && merge < 0; i += 2)
                            for (int j = 0; j < cb.Count && merge < 0; j += 2)
                                if (ca[i] == cb[j]) merge = Math.Max(ca[i + 1], cb[j + 1]);
                        float ax = pts[2 * starts[a]] - cx, az = pts[2 * starts[a] + 1] - cz, bx = pts[2 * starts[b]] - cx, bz = pts[2 * starts[b] + 1] - cz;
                        float span = (float)Math.Sqrt((ax * ax + az * az) * (bx * bx + bz * bz)), through = span > 0f ? 0.5f - 0.5f * (ax * bx + az * bz) / span : 0f;
                        float len = (along[starts[a]] + along[starts[b]] - 2f * (merge < 0 ? 0f : along[merge])) * (SpineTurn + (1f - SpineTurn) * through);
                        if (len > bl) { bl = len; ba = a; bb = b; bm = merge; }
                    }
                Chain(ba, ca);
                Mark(ca, bm);
                if (bb < 0) return;
                Chain(bb, cb);
                Mark(cb, bm);
            }

            void Ease(List<float> p)
            {
                int m = p.Count / 2, reach = (int)(ObjectField.BenchNodeM / StepM);
                var span = new int[m];
                var cap = new float[m];
                if (probe.Points.Length < p.Count) probe.Points = new float[2 * p.Count];
                for (int round = 0; round < ObjectField.RoadBenchSmooth; round++)
                {
                    split.Clear(); split.AddRange(p);
                    p.CopyTo(probe.Points);
                    for (int i = 0; i < m; i++) span[i] = Math.Min(reach, Math.Min(i, m - 1 - i));
                    for (int i = 0; i < m - 1; i++) cap[i] = Math.Max(EaseGrade, WindowGrade(detail, probe, 0, m - 1, i));
                    for (bool more = true; more;)
                    {
                        more = false;
                        for (int i = 1; i < m - 1; i++)
                        {
                            int r = span[i];
                            float x = 0f, z = 0f;
                            for (int k = i - r; k <= i + r; k++) { x += split[2 * k]; z += split[2 * k + 1]; }
                            x /= 2 * r + 1; z /= 2 * r + 1;
                            int c = CellAt(x, z);
                            if (c < 0 || !pass[c]) { x = split[2 * i]; z = split[2 * i + 1]; }
                            p[2 * i] = x; p[2 * i + 1] = z;
                        }
                        p.CopyTo(probe.Points);
                        for (int i = 0; i < m - 1; i++)
                        {
                            if (!(WindowGrade(detail, probe, 0, m - 1, i) > cap[i])) continue;
                            for (int way = -1; way < 2; way += 2)
                            {
                                float gone = 0.5f * probe.SegmentM(i);
                                for (int k = way < 0 ? i : i + 1; k >= 0 && k < m; k += way)
                                {
                                    if (span[k] > 0) { span[k]--; more = true; }
                                    if (gone >= ObjectField.BenchNodeM || k + way < 0 || k + way >= m) break;
                                    gone += probe.SegmentM(Math.Min(k, k + way));
                                }
                            }
                        }
                    }
                }
            }

            void Chamfer(float[] f)
            {
                float diag = CellM * 1.41421356f;
                for (int j = 1; j < side - 1; j++)
                    for (int i = 1; i < side - 1; i++)
                    {
                        int c = j * side + i;
                        float v = Math.Min(Math.Min(f[c - 1], f[c - side]) + CellM, Math.Min(f[c - side - 1], f[c - side + 1]) + diag);
                        if (v < f[c]) f[c] = v;
                    }
                for (int j = side - 2; j > 0; j--)
                    for (int i = side - 2; i > 0; i--)
                    {
                        int c = j * side + i;
                        float v = Math.Min(Math.Min(f[c + 1], f[c + side]) + CellM, Math.Min(f[c + side + 1], f[c + side - 1]) + diag);
                        if (v < f[c]) f[c] = v;
                    }
            }

            void Patches()
            {
                for (int c = 0; c < n; c++) ex[c] = build[c] ? 0f : Inf;
                Chamfer(ex);
                for (int c = 0; c < n; c++) ez[c] = kind[c] == TownStreetPlan.Out || ex[c] > DepthLoM ? 0f : Inf;
                Chamfer(ez);
                patchFirst.Add(0);
                for (int c = 0; c < n; c++)
                {
                    if (comp[c] != -1 || !pass[c] || !(build[c] || ez[c] > DepthLoM)) continue;
                    int id = patchM2.Count, cells = 0;
                    touched.Clear(); touched.Add(c);
                    comp[c] = id;
                    for (int i = 0; i < touched.Count; i++)
                    {
                        int at = touched[i];
                        if (build[at]) cells++;
                        for (int k = 0; k < 8; k += 2)
                        {
                            int nb = at + ring[k];
                            if (comp[nb] != -1 || !pass[nb] || !(build[nb] || ez[nb] > DepthLoM)) continue;
                            comp[nb] = id;
                            touched.Add(nb);
                        }
                    }
                    if (cells * CellM * CellM < DepthLoM * LongLoM)
                    {
                        foreach (int at in touched) comp[at] = -2;
                        continue;
                    }
                    patch.AddRange(touched);
                    patchFirst.Add(patch.Count);
                    patchM2.Add(cells * CellM * CellM);
                    patchIn.Add(false);
                }
                touched.Clear();
                for (int c = 0; c < n; c++) { ex[c] = 0f; ez[c] = 0f; }
            }

            void Accept()
            {
                int mid = side / 2;
                for (int k = 0; k < 4; k++)
                {
                    int c = (mid - 1 + (k >> 1)) * side + mid - 1 + (k & 1);
                    if (!pass[c]) continue;
                    e[c] = 0f;
                    heap.Push(0f, c);
                }
                for (int v = 0; v < pts.Count / 2; v++) Sow(e, ex, ez, pass, false, v, 0f);
                for (bool more = true; more;)
                {
                    Relax(e, ex, ez, pass, false, Inf, null);
                    more = false;
                    for (int k = 0; k < patchM2.Count; k++)
                    {
                        if (patchIn[k]) continue;
                        float best = Inf;
                        for (int i = patchFirst[k]; i < patchFirst[k + 1]; i++) best = Math.Min(best, e[patch[i]]);
                        if (!(best <= patchM2[k] / (2f * DepthLoM))) continue;
                        patchIn[k] = true;
                        more = true;
                        reached += patchM2[k];
                        for (int i = patchFirst[k]; i < patchFirst[k + 1]; i++)
                        {
                            int c = patch[i];
                            if (plot[c] == TownStreetPlan.FlatPlot) flat += CellM * CellM;
                            if (!(e[c] > 0f)) continue;
                            e[c] = 0f; ex[c] = 0f; ez[c] = 0f;
                            heap.Push(0f, c);
                        }
                    }
                }
                for (int c = 0; c < n; c++) { e[c] = Inf; ex[c] = 0f; ez[c] = 0f; }
            }

            public TownSiteGround Measure()
            {
                if (live)
                {
                    Patches();
                    Accept();
                }
                float cell = CellM * CellM;
                return new TownSiteGround { Open = live && Leaves(), ReachedM2 = reached, FlatM2 = flat, LandM2 = landCells * cell, PlotM2 = plotCells * cell, EasyM2 = easyCells * cell };
            }

            float Late(int c)
            {
                float easy = 2f * EdgeRule.WorkM, most = 2f * (capM - ObjectField.PlotCapSlackM);
                return e[c] + StreetSide * Math.Min(d[c], SideCapM) + SideCapM * Math.Max(0f, Math.Min(1f, (span[c] - easy) / (most - easy)));
            }

            public void Grow()
            {
                if (!live) return;
                for (int v = 0; v < pts.Count / 2; v++) Sow(d, ddx, ddz, pass, true, v, 0f);
                Relax(d, ddx, ddz, pass, true, Inf, null);
                Patches();
                Accept();
                int mid = side / 2;
                for (int k = 0; k < 4; k++)
                {
                    int c = (mid - 1 + (k >> 1)) * side + mid - 1 + (k & 1);
                    if (!pass[c] || float.IsPositiveInfinity(t0[c])) continue;
                    e[c] = 0f;
                    heap.Push(0f, c);
                }
                Relax(e, ex, ez, pass, true, Inf, null);
                for (int k = 0; k < 4; k++)
                {
                    int c = (mid - 1 + (k >> 1)) * side + mid - 1 + (k & 1);
                    if (!pass[c] || float.IsPositiveInfinity(t0[c])) continue;
                    seen[c] = true;
                    heap.Push(Late(c), c);
                }
                while (heap.Count > 0 && built < wanted)
                {
                    int c = heap.Pop(out _);
                    if (comp[c] >= 0 && patchIn[comp[c]] && !(strand != null && strand[c]))
                    {
                        extent[c] = true;
                        if (build[c]) built += CellM * CellM;
                    }
                    for (int k = 0; k < 8; k += 2)
                    {
                        int nb = c + ring[k];
                        if (!pass[nb] || seen[nb] || float.IsPositiveInfinity(t0[nb])) continue;
                        seen[nb] = true;
                        heap.Push(Late(nb), nb);
                    }
                }
                heap.Clear();
                Array.Clear(seen, 0, n);
                for (int c = 0; c < n; c++) { e[c] = Inf; ex[c] = 0f; ez[c] = 0f; }
                Connect();
            }

            void Connect()
            {
                for (int k = 0; k < patchM2.Count; k++)
                {
                    if (!patchIn[k]) continue;
                    int cells = 0, grown = 0, from = -1;
                    bool street = false;
                    float sx = 0f, sz = 0f, best = Inf;
                    for (int i = patchFirst[k]; i < patchFirst[k + 1]; i++)
                    {
                        int c = patch[i];
                        if (!extent[c]) continue;
                        cells++;
                        if (build[c]) grown++;
                        street |= head[c] >= 0;
                        sx += Px(c); sz += Pz(c);
                    }
                    if (cells == 0 || street) continue;
                    if (grown * CellM * CellM < DepthLoM * LongLoM)
                    {
                        for (int i = patchFirst[k]; i < patchFirst[k + 1]; i++)
                        {
                            int c = patch[i];
                            if (!extent[c]) continue;
                            extent[c] = false;
                            if (build[c]) built -= CellM * CellM;
                        }
                        continue;
                    }
                    sx /= cells; sz /= cells;
                    for (int i = patchFirst[k]; i < patchFirst[k + 1]; i++)
                    {
                        int c = patch[i];
                        float dx = Px(c) - sx, dz = Pz(c) - sz, far = dx * dx + dz * dz;
                        if (!extent[c] || !(far < best)) continue;
                        best = far; from = c;
                    }
                    Lay(Px(from), Pz(from));
                }
                mains = starts.Count;
            }
        }
    }
}
