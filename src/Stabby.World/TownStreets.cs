using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public enum StreetClass : byte { Spine, Main, Ring, Cross, Lane, Stair, Bridge }

    public struct StreetEdge
    {
        public int A, B, First, Count, Quarter;
        public float Length;
        public StreetClass Class;
    }

    public sealed class TownStreetPlan
    {
        public const byte Out = 0, Land = 1, Wet = 2, River = 3, Cliff = 4, Ford = 5;

        public float X, Z, OriginX, OriginZ, CellM, WantedM2, BuiltM2;
        public int Side, Quarters;
        public long RasterBytes;
        public float[] Height, Cost, Reach, QuarterDepth, Points, Nodes;
        public byte[] Kind;
        public bool[] Extent;
        public short[] Quarter, Block, StreetQuarter;
        public int[] StreetStart;
        public StreetClass[] SegClass;
        public StreetEdge[] Edges;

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
            s.Put(X); s.Put(Z); s.Put(OriginX); s.Put(OriginZ); s.Put(CellM); s.Put(WantedM2); s.Put(BuiltM2); s.Put(Side); s.Put(Quarters);
            s.Put(Height, 4); s.Put(Cost, 4); s.Put(Reach, 4); s.Put(QuarterDepth, 4); s.Put(Points, 4); s.Put(Nodes, 4);
            s.Put(Kind, 1); s.Put(Extent, 1); s.Put(Quarter, 2); s.Put(Block, 2); s.Put(StreetQuarter, 2); s.Put(StreetStart, 4);
            s.Put(SegClass.Length);
            foreach (var c in SegClass) s.Put((byte)c);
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
        public const float CellM = 4f, LotM2 = 600f, GentleGrade = 0.1f, StepM = 2f, SnapM = 3f, JoinM = 8f, StreetPull = 0.7f, Wander = 0.25f, WanderM = 96f, SpineTurn = 0.25f;
        public const float StreetSide = 1f, SideCapM = 40f, DepthLoM = 18f, DepthHiM = 25f, LongLoM = 70f, LongHiM = 110f, ShortM = 12f, KeepOff = 0.8f, AnchorRiseM = 8f, ContourM = 400f, Eps = 0.002f, CornerM = 0.05f, CornerOff = 0.4f;
        public const int MaxSide = 320, MaxArrivals = 8, MaxSteps = 4096, MinCuts = 8, CutCells = 48, MaxStale = 2, MaxQuarters = 31, QuarterSliver = 12, BlockSliver = 6;

        public static ulong Key(GeneratedWorld w, int town) => Rng.Mix(Rng.Stream(w.Config.Seed, "towns").NextU64() ^ ((ulong)(town + 1) * 0x9E3779B97F4A7C15UL));

        public static float NominalM(int buildings) => (float)Math.Sqrt(buildings * LotM2 / 3.14159265f);

        public static int WantedSide(int buildings) => 2 * (int)Math.Ceiling((1.25f * NominalM(buildings) + 50f) / CellM);

        public static float BandM(int buildings) => (Math.Min(WantedSide(buildings), MaxSide) / 2 - 3f) * CellM;

        public static float GradeCap(StreetClass c) =>
            c == StreetClass.Bridge ? float.PositiveInfinity : c == StreetClass.Stair ? ObjectField.LaneStairGrade : c == StreetClass.Lane ? ObjectField.TrailGrade : ObjectField.RoadGrade;

        public static float WindowGrade(TerrainDetail detail, TownStreetPlan p, int first, int last, int i)
        {
            int a = i, b = i + 1;
            while (a > first && a > i - 2 && p.KindAt(a - 1) != TownStreetPlan.Ford) a--;
            while (b < last && b < i + 3 && p.KindAt(b + 1) != TownStreetPlan.Ford) b++;
            float len = 0f;
            for (int k = a; k < b; k++) len += p.SegmentM(k);
            float rise = Math.Abs(detail.Sample(p.Points[2 * b], p.Points[2 * b + 1]) - detail.Sample(p.Points[2 * a], p.Points[2 * a + 1]));
            return len > 0f ? rise / len : 0f;
        }

        public static TownStreetPlan Plan(GeneratedWorld w, TerrainDetail detail, RiverGrid rivers, ulong key, float x, float z, int buildings, float[] rings, float[] arrivals, int reroll = -1)
        {
            var site = new Site(w, detail, rivers, key, x, z, buildings);
            Fallbacks.Enter("towns/raster");
            site.Raster();
            Fallbacks.Leave("towns/raster");
            Fallbacks.Enter("towns/streets");
            site.Mains(arrivals);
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
            for (int s = 0; s < p.Streets; s++)
            {
                int a = p.StreetStart[s], b = p.StreetStart[s + 1] - 1;
                for (int i = a; i < b; i++)
                {
                    if (p.KindAt(i) == TownStreetPlan.Ford || p.KindAt(i + 1) == TownStreetPlan.Ford) { p.SegClass[i] = StreetClass.Bridge; continue; }
                    float g = WindowGrade(detail, p, a, b, i);
                    if (g > ObjectField.TrailGrade) p.SegClass[i] = StreetClass.Stair;
                    else if (g > ObjectField.RoadGrade) p.SegClass[i] = StreetClass.Lane;
                }
                if (b > a) p.SegClass[b] = p.SegClass[b - 1];
            }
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

        static void Graph(TownStreetPlan p)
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
                    if (i < b && p.SegClass[i] == p.SegClass[i - 1] && !ids.ContainsKey(Weld(p.Points[2 * i], p.Points[2 * i + 1]))) continue;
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
            readonly float cx, cz, ox, oz, wanted, nominal;
            readonly int side, n;
            readonly int[] ring = new int[8];
            readonly float[] height, gx, gz, cost, ma, mb, mc, t, tx, tz, t0, d, ddx, ddz, e, ex, ez;
            readonly byte[] kind;
            readonly bool[] pass, build, extent, mask, seen, inq, cut, dropped;
            readonly short[] quarter, block;
            readonly int[] head;
            readonly MinHeap heap = new MinHeap();
            readonly List<float> pts = new List<float>(), sval = new List<float>(), along = new List<float>(), path = new List<float>(), leg = new List<float>(), split = new List<float>();
            readonly TownStreetPlan probe;
            readonly List<int> starts = new List<int>(), next = new List<int>(), joinV = new List<int>(), touched = new List<int>(), part = new List<int>(), cross = new List<int>(), stub = new List<int>();
            readonly List<short> owner = new List<short>(), pown = new List<short>();
            readonly List<StreetClass> cls = new List<StreetClass>();
            float[] depth = Array.Empty<float>();
            long bytes;
            int quarters, mains, arrived;
            float built;
            bool live;

            public Site(GeneratedWorld w, TerrainDetail detail, RiverGrid rivers, ulong key, float x, float z, int buildings)
            {
                this.w = w; this.detail = detail; this.rivers = rivers;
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
                height = Floats(0f); gx = Floats(0f); gz = Floats(0f); cost = Floats(Inf);
                ma = Floats(1f); mb = Floats(0f); mc = Floats(1f);
                t = Floats(Inf); tx = Floats(0f); tz = Floats(0f); t0 = Floats(Inf);
                d = Floats(Inf); ddx = Floats(0f); ddz = Floats(0f);
                e = Floats(Inf); ex = Floats(0f); ez = Floats(0f);
                kind = new byte[n]; bytes += n;
                pass = Bools(); build = Bools(); extent = Bools(); mask = Bools(); seen = Bools(); inq = Bools(); cut = Bools(); dropped = Bools();
                quarter = Shorts(); block = Shorts();
                head = new int[n]; bytes += 4L * n;
                for (int c = 0; c < n; c++) head[c] = -1;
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

            public void Raster()
            {
                float cm = w.Config.CellMeters, worldM = w.Config.Size * cm, half = side / 2 * CellM, rim = (side / 2 - 1.5f) * CellM;
                for (int c = 0; c < n; c++)
                {
                    float x = Px(c), z = Pz(c), dx = x - cx, dz = z - cz;
                    bool inside = dx * dx + dz * dz <= half * half && x >= cm && z >= cm && x <= worldM - cm && z <= worldM - cm;
                    height[c] = inside ? detail.Sample(x, z) : float.NaN;
                }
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
                for (int j = 1; j < side - 1; j++)
                    for (int i = 1; i < side - 1; i++)
                    {
                        int c = j * side + i;
                        float x = Px(c), z = Pz(c), dx = x - cx, dz = z - cz, h = height[c];
                        if (dx * dx + dz * dz > rim * rim || float.IsNaN(h)) continue;
                        float east = height[c + 1], west = height[c - 1], south = height[c + side], north = height[c - side];
                        if (float.IsNaN(east) || float.IsNaN(west) || float.IsNaN(south) || float.IsNaN(north)) continue;
                        float sx = (east - west) / (2f * CellM), sz = (south - north) / (2f * CellM), g2 = sx * sx + sz * sz;
                        byte water = Flooded(x, z, h) ? TownStreetPlan.Wet : Stream(x, z);
                        kind[c] = water != TownStreetPlan.Land ? water : g2 > ObjectField.LaneStairGrade * ObjectField.LaneStairGrade ? TownStreetPlan.Cliff : TownStreetPlan.Land;
                        if (kind[c] != TownStreetPlan.Land && kind[c] != TownStreetPlan.Ford) continue;
                        bool ford = kind[c] == TownStreetPlan.Ford;
                        if (ford) { sx = 0f; sz = 0f; g2 = 0f; }
                        gx[c] = sx; gz[c] = sz;
                        float tilt = g2 / (ObjectField.SideFit * ObjectField.SideFit);
                        float wander = Math.Max(-1f, Math.Min(1f, Noise.Gradient(grain, (dx * ux + dz * uz) / WanderM, (dz * ux - dx * uz) / WanderM)));
                        float scale = (1f + tilt * tilt) * (1f + Wander * wander) * (ford ? ObjectField.FordCost : 1f), s2 = scale * scale;
                        ma[c] = s2 * (1f + climb * sx * sx); mb[c] = s2 * climb * sx * sz; mc[c] = s2 * (1f + climb * sz * sz);
                        cost[c] = scale * (float)Math.Sqrt(1f + climb * g2);
                        pass[c] = true;
                        build[c] = !ford && g2 <= ObjectField.RoadGrade * ObjectField.RoadGrade;
                    }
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
                while (heap.Count > 0)
                {
                    int c = heap.Pop(out float key);
                    if (key > f[c] || key > bound) continue;
                    for (int k = 0; k < 8; k++)
                    {
                        int nb = c + ring[k];
                        if (!open[nb]) continue;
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

            int Near(float x, float z, float r, int own, bool sight)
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
                            if (sight && !Clear(x, z, pts[2 * v], pts[2 * v + 1])) continue;
                            bd = dd; best = v;
                        }
                return best;
            }

            int Nearest(float x, float z, float r, int own)
            {
                int v = Near(x, z, r, own, false);
                return v < 0 || Clear(x, z, pts[2 * v], pts[2 * v + 1]) ? v : Near(x, z, r, own, true);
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

            bool Join(float x, float z, float r, int own, out int joined)
            {
                joined = Nearest(x, z, r, own);
                if (joined >= 0) Close(pts[2 * joined], pts[2 * joined + 1]);
                return joined >= 0;
            }

            int Trace(float[] f, float[] fx, float[] fz, bool[] open, bool unit, float x, float z, int own, float snap, float goalX, float goalZ, out int joined)
            {
                joined = -1;
                path.Clear(); path.Add(x); path.Add(z);
                float cur = Extend(f, fx, fz, open, unit, x, z);
                bool goal = !float.IsNaN(goalX);
                for (int step = 0; step < MaxSteps; step++)
                {
                    if (goal && (goalX - x) * (goalX - x) + (goalZ - z) * (goalZ - z) <= 2.25f * CellM * CellM && Clear(x, z, goalX, goalZ))
                    {
                        Close(goalX, goalZ);
                        return Reached;
                    }
                    if (snap > 0f && Join(x, z, snap, own, out joined)) return Snapped;
                    bool moved = false;
                    if (Heading(f, fx, fz, open, x, z, out float hx, out float hz))
                    {
                        if (Heading(f, fx, fz, open, x + hx * StepM * 0.5f, z + hz * StepM * 0.5f, out float kx, out float kz)) { hx = kx; hz = kz; }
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
                        if (snap > 0f && Join(x, z, JoinM, own, out joined)) return Snapped;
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
                int s = Commit(path, -1, StreetClass.Main, joined), a = starts[s], b = End(s) - 1;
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

            public void Mains(float[] arrivals)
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
                arrived = starts.Count;
                Lay(Anchor(true));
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

            public void Grow()
            {
                if (!live) return;
                for (int v = 0; v < pts.Count / 2; v++) Sow(d, ddx, ddz, pass, true, v, 0f);
                Relax(d, ddx, ddz, pass, true, Inf, null);
                int mid = side / 2;
                for (int k = 0; k < 4; k++)
                {
                    int c = (mid - 1 + (k >> 1)) * side + mid - 1 + (k & 1);
                    if (!pass[c] || float.IsPositiveInfinity(t0[c])) continue;
                    seen[c] = true;
                    heap.Push(t0[c] + StreetSide * Math.Min(d[c], SideCapM), c);
                }
                while (heap.Count > 0 && built < wanted)
                {
                    int c = heap.Pop(out _);
                    extent[c] = true;
                    if (build[c]) built += CellM * CellM;
                    for (int k = 0; k < 8; k += 2)
                    {
                        int nb = c + ring[k];
                        if (!pass[nb] || seen[nb] || float.IsPositiveInfinity(t0[nb])) continue;
                        seen[nb] = true;
                        heap.Push(t0[nb] + StreetSide * Math.Min(d[nb], SideCapM), nb);
                    }
                }
                heap.Clear();
                Fallbacks.Add(Fallbacks.StreetRaster, built < wanted);
            }
        }
    }
}
