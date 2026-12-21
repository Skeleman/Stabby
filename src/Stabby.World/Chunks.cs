using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading.Tasks;

namespace Stabby.World
{
    public static class WorldChunks
    {
        public const int Size = 64;
        public const int Version = 9;
        public const int HeadBytes = 8, CellBytes = 5, NodeBytes = 2;
        public const int MaxBytes = HeadBytes + Size * Size * (CellBytes + 2 * NodeBytes);

        public static int Across(int n) => (n + Size - 1) / Size;

        public static int FitHeights(GeneratedWorld w)
        {
            int n = w.Config.Size, a = Across(n);
            var lo = new float[a * a];
            var hi = new float[a * a];
            var hy = w.Water;
            bool grid = hy.LakeCells == null;
            Parallel.For(0, a * a, k =>
            {
                float l = float.MaxValue, h = float.MinValue;
                int x0 = k % a * Size, y0 = k / a * Size, x1 = Math.Min(n, x0 + Size), y1 = Math.Min(n, y0 + Size);
                for (int y = y0; y < y1; y++)
                    for (int i = y * n + x0, e = y * n + x1; i < e; i++)
                    {
                        float g = w.Height[i], s = grid ? hy.WaterSurface[i] : hy.Surface(i, w.Sea[i], g);
                        if (g < l) l = g;
                        if (g > h) h = g;
                        if (s < l) l = s;
                        if (s > h) h = s;
                    }
                lo[k] = l;
                hi[k] = h;
            });
            for (int scale = 0; scale <= ChunkCodes.MaxHeightScale; scale++)
            {
                double step = ChunkCodes.Step(scale);
                bool fits = true;
                for (int k = 0; k < lo.Length && fits; k++) fits = ChunkCodes.Height(hi[k], step) - ChunkCodes.Height(lo[k], step) <= 0xFFFF;
                if (fits) { w.HeightScale = scale; return scale; }
            }
            throw new InvalidOperationException("world heights span too far to store in 16 bits per chunk");
        }

        public static void Quantise(GeneratedWorld w)
        {
            w.Water.LakeCells = null;
            int scale = FitHeights(w), a = Across(w.Config.Size);
            var pool = new ConcurrentBag<byte[]>();
            Parallel.For(0, a * a, () => pool.TryTake(out var b) ? b : new byte[MaxBytes], (k, _, buf) =>
            {
                QuantiseWater(w, k % a, k / a, ChunkCodes.Step(scale));
                Pack(w, k % a, k / a, buf, 0);
                Unpack(w, k % a, k / a, buf, 0);
                return buf;
            }, pool.Add);
            Relink(w);
            WaterBlock.Bake(w);
        }

        static void QuantiseWater(GeneratedWorld w, int cx, int cy, double step)
        {
            var hy = w.Water;
            int n = w.Config.Size, x0 = cx * Size, y0 = cy * Size, x1 = Math.Min(n, x0 + Size), y1 = Math.Min(n, y0 + Size);
            var discharge = ChunkCodes.Discharge;
            for (int y = y0; y < y1; y++)
                for (int i = y * n + x0, e = y * n + x1; i < e; i++)
                {
                    float g = w.Height[i], s = hy.WaterSurface[i];
                    long hc = ChunkCodes.Height(g, step), wc = ChunkCodes.Height(s, step);
                    if (wc < hc && s >= g - WorldChecks.SurfaceTolerance) wc = hc;
                    hy.WaterSurface[i] = (float)(wc * step);
                    hy.DischargeM3s[i] = discharge[ChunkCodes.Nearest(discharge, hy.DischargeM3s[i])];
                    int dir = Direction(n, i, hy.Receiver[i]);
                    if (dir > 8) throw new InvalidOperationException($"cell {i} drains to a cell that is not a neighbour");
                    hy.Receiver[i] = Neighbour(n, i, dir);
                }
        }

        public static ulong[] Checksums(GeneratedWorld w)
        {
            Whole(w);
            FitHeights(w);
            int a = Across(w.Config.Size);
            var sums = new ulong[a * a + 1];
            sums[a * a] = Checksum(WaterBlock.Write(w));
            var pool = new ConcurrentBag<byte[]>();
            Parallel.For(0, a, () => pool.TryTake(out var b) ? b : new byte[MaxBytes], (cy, _, buf) =>
            {
                for (int cx = 0; cx < a; cx++) sums[cy * a + cx] = Checksum(buf, Pack(w, cx, cy, buf, 0));
                return buf;
            }, pool.Add);
            return sums;
        }

        public static ulong[] EmptyChecksums(int n, float cellMeters, bool biomes)
        {
            int a = Across(n), fc = WorldConfig.StrideFor(cellMeters, WorldConfig.ClimateMeters), fz = WorldConfig.StrideFor(cellMeters, WorldConfig.ZoneMeters);
            var sums = new ulong[a * a + 1];
            sums[a * a] = Checksum(WaterBlock.Empty(n));
            var buf = new byte[MaxBytes];
            long lastShape = -1;
            ulong last = 0;
            for (int k = 0; k < a * a; k++)
            {
                int cells = Cells(n, k % a, k / a), cn = Nodes(n, fc, k % a, k / a), zn = Nodes(n, fz, k % a, k / a);
                long shape = ((long)cells * 8192 + cn) * 8192 + zn;
                if (shape != lastShape) { last = Checksum(buf, EmptyChunk(buf, cells, cn, zn, biomes)); lastShape = shape; }
                sums[k] = last;
            }
            return sums;
        }

        public static bool SeaFromHeight(GeneratedWorld w, int i) => w.Height[i] < WaterQuery.SeaLevel && w.Water.Lake(i) < 0;

        public static void DeriveSea(GeneratedWorld w)
        {
            int n = w.Config.Size;
            Parallel.For(0, n, y =>
            {
                for (int i = y * n, e = i + n; i < e; i++) w.Sea[i] = SeaFromHeight(w, i);
            });
        }

        public static int Count(int n) => Across(n) * Across(n) + 1;

        public static bool IsWater(int n, int k) => k == Across(n) * Across(n);

        public static byte[] PackWater(GeneratedWorld w, out ulong sum)
        {
            var raw = WaterBlock.Write(w);
            sum = Checksum(raw);
            var z = ChunkZip.Deflate(raw, raw.Length);
            var o = new byte[4 + z.Length];
            PutInt(o, 0, raw.Length);
            Buffer.BlockCopy(z, 0, o, 4, z.Length);
            return o;
        }

        public static byte[] InflateWater(byte[] data, int at, int len)
        {
            if (len < 4) throw new InvalidDataException("water block is too short");
            int raw = GetInt(data, at);
            if (raw < 0 || raw > 1 << 30) throw new InvalidDataException($"water block claims {raw} bytes");
            var u = new byte[raw];
            ChunkZip.Inflate(data, at + 4, len - 4, raw, u);
            return u;
        }

        public static ulong UnpackWater(GeneratedWorld w, byte[] data, int at, int len)
        {
            var u = InflateWater(data, at, len);
            WaterBlock.Read(w, u, u.Length);
            return Checksum(u);
        }

        public static ulong Checksum(byte[] data) => Checksum(data, data.Length);

        public static ulong Checksum(byte[] data, int length)
        {
            ulong h = 14695981039346656037UL ^ Version;
            for (int k = 0; k < length; k++) { h ^= data[k]; h *= 1099511628211UL; }
            return h;
        }

        public static byte[] Pack(GeneratedWorld w, int cx, int cy)
        {
            var data = new byte[Bytes(w.Config, cx, cy)];
            Pack(w, cx, cy, data, 0);
            return data;
        }

        static void Whole(GeneratedWorld w)
        {
            if (w.IsShed || w.Height == null) throw new InvalidOperationException("the world was shed or released after loading, so its chunks can no longer be packed or summed");
        }

        public static int Pack(GeneratedWorld w, int cx, int cy, byte[] data, int at)
        {
            Whole(w);
            var c = w.Config;
            int n = c.Size, scale = w.HeightScale >= 0 ? w.HeightScale : FitHeights(w);
            double step = ChunkCodes.Step(scale);
            int x0 = cx * Size, y0 = cy * Size, x1 = Math.Min(n, x0 + Size), y1 = Math.Min(n, y0 + Size), cells = (x1 - x0) * (y1 - y0);
            long low = long.MaxValue;
            for (int y = y0; y < y1; y++)
                for (int i = y * n + x0, e = y * n + x1; i < e; i++)
                    low = Math.Min(low, ChunkCodes.Height(w.Height[i], step));
            if (low < int.MinValue || low > int.MaxValue) throw new InvalidOperationException($"chunk {cx},{cy} heights are out of range");
            PutInt(data, at, (int)low);
            PutInt(data, at + 4, scale);
            int hp = at + HeadBytes, rp = hp + 2 * cells, gp = rp + cells, lp = gp + cells, np = lp + cells;
            int ph = 0, j = 0;
            for (int y = y0; y < y1; y++)
                for (int i = y * n + x0, e = y * n + x1; i < e; i++, j++)
                {
                    int hc = Code16(ChunkCodes.Height(w.Height[i], step) - low, cx, cy);
                    Put16(data, hp, cells, j, hc - ph);
                    ph = hc;
                    data[rp + j] = w.Rest != null ? w.Rest[i] : (byte)0;
                    data[gp + j] = w.Ground != null ? w.Ground[i] : SurfaceDetail.NoGround;
                    data[lp + j] = w.Loose != null ? w.Loose[i] : (byte)0;
                }
            var cl = c.ClimateLayout;
            Span(cl, x0, x1, y0, y1, out int jx0, out int jy0, out int cnx, out int cny);
            int cn = cnx * cny, k = 0;
            for (int jy = 0; jy < cny; jy++)
                for (int jx = 0; jx < cnx; jx++, k++)
                {
                    int p = (jy0 + jy) * cl.M + jx0 + jx;
                    data[np + k] = (byte)ChunkCodes.Nearest(ChunkCodes.Temperature, w.Climate.TemperatureC.Nodes[p]);
                    data[np + cn + k] = (byte)ChunkCodes.Nearest(ChunkCodes.Precipitation, w.Climate.PrecipitationMm.Nodes[p]);
                }
            var zl = c.ZoneLayout;
            Span(zl, x0, x1, y0, y1, out jx0, out jy0, out int znx, out int zny);
            int zn = znx * zny, zp = np + 2 * cn;
            k = 0;
            for (int jy = 0; jy < zny; jy++)
                for (int jx = 0; jx < znx; jx++, k++)
                {
                    int p = (jy0 + jy) * zl.M + jx0 + jx;
                    int biome = w.Biome != null ? w.Biome.Nodes[p] : -1;
                    if (biome >= ChunkCodes.NoBiome) throw new InvalidOperationException($"biome {biome} does not fit a byte");
                    data[zp + k] = (byte)(biome < 0 ? ChunkCodes.NoBiome : biome);
                    data[zp + zn + k] = w.Variant != null ? w.Variant.Nodes[p] : (byte)0;
                }
            return zp + 2 * zn - at;
        }

        public static void Unpack(GeneratedWorld w, int cx, int cy, byte[] data)
        {
            if (data.Length != Bytes(w.Config, cx, cy)) throw new ArgumentException($"chunk {cx},{cy} has {data.Length} bytes");
            Unpack(w, cx, cy, data, 0);
        }

        public static void Unpack(GeneratedWorld w, int cx, int cy, byte[] data, int at)
        {
            var c = w.Config;
            int n = c.Size;
            long low = GetInt(data, at);
            int scale = GetInt(data, at + 4);
            if (scale < 0 || scale > ChunkCodes.MaxHeightScale) throw new InvalidDataException($"chunk {cx},{cy} has height scale {scale}");
            w.HeightScale = scale;
            double step = ChunkCodes.Step(scale);
            int x0 = cx * Size, y0 = cy * Size, x1 = Math.Min(n, x0 + Size), y1 = Math.Min(n, y0 + Size), cells = (x1 - x0) * (y1 - y0);
            int hp = at + HeadBytes, rp = hp + 2 * cells, gp = rp + cells, lp = gp + cells, np = lp + cells;
            int ph = 0, j = 0;
            for (int y = y0; y < y1; y++)
                for (int i = y * n + x0, e = y * n + x1; i < e; i++, j++)
                {
                    ph = (ph + Get16(data, hp, cells, j)) & 0xFFFF;
                    w.Height[i] = (float)((low + ph) * step);
                    if (w.Rest != null) w.Rest[i] = data[rp + j];
                    if (w.Ground != null) w.Ground[i] = data[gp + j];
                    if (w.Loose != null) w.Loose.Set(i, data[lp + j]);
                }
            var cl = c.ClimateLayout;
            Span(cl, x0, x1, y0, y1, out int jx0, out int jy0, out int cnx, out int cny);
            int cn = cnx * cny, k = 0;
            var temperature = w.Climate.TemperatureC.Nodes;
            var rain = w.Climate.PrecipitationMm.Nodes;
            for (int jy = 0; jy < cny; jy++)
                for (int jx = 0; jx < cnx; jx++, k++)
                {
                    int p = (jy0 + jy) * cl.M + jx0 + jx;
                    temperature[p] = ChunkCodes.Temperature[data[np + k]];
                    rain[p] = ChunkCodes.Precipitation[data[np + cn + k]];
                }
            var zl = c.ZoneLayout;
            Span(zl, x0, x1, y0, y1, out jx0, out jy0, out int znx, out int zny);
            int zn = znx * zny, zp = np + 2 * cn;
            k = 0;
            for (int jy = 0; jy < zny; jy++)
                for (int jx = 0; jx < znx; jx++, k++)
                {
                    int p = (jy0 + jy) * zl.M + jx0 + jx;
                    if (w.Biome != null) { int b = data[zp + k]; w.Biome.Nodes[p] = b == ChunkCodes.NoBiome ? -1 : b; }
                    if (w.Variant != null) w.Variant.Nodes[p] = data[zp + zn + k];
                }
        }

        public static void Relink(GeneratedWorld w, LoadTimes times = null)
        {
            Hydrology.Relink(w.Config, w.Height, w.Sea, w.Water, times);
            WaterTint.Apply(w);
            times?.Mark("tint");
        }

        public static int Bytes(WorldConfig c, int cx, int cy) => Bytes(c.Size, c.CellMeters, cx, cy);

        public static int Bytes(int n, float cellMeters, int cx, int cy) => HeadBytes + Cells(n, cx, cy) * CellBytes + Nodes(n, WorldConfig.StrideFor(cellMeters, WorldConfig.ClimateMeters), cx, cy) * NodeBytes + Nodes(n, WorldConfig.StrideFor(cellMeters, WorldConfig.ZoneMeters), cx, cy) * NodeBytes;

        static int Cells(int n, int cx, int cy) => (Math.Min(n, (cx + 1) * Size) - cx * Size) * (Math.Min(n, (cy + 1) * Size) - cy * Size);

        static int Nodes(int n, int f, int cx, int cy)
        {
            int x0 = cx * Size, y0 = cy * Size, x1 = Math.Min(n, x0 + Size), y1 = Math.Min(n, y0 + Size);
            return Math.Max(0, NodeLayout.First(x1, f) - NodeLayout.First(x0, f)) * Math.Max(0, NodeLayout.First(y1, f) - NodeLayout.First(y0, f));
        }

        static void Span(NodeLayout l, int x0, int x1, int y0, int y1, out int jx0, out int jy0, out int nx, out int ny)
        {
            jx0 = NodeLayout.First(x0, l.Stride);
            jy0 = NodeLayout.First(y0, l.Stride);
            nx = Math.Max(0, NodeLayout.First(x1, l.Stride) - jx0);
            ny = Math.Max(0, NodeLayout.First(y1, l.Stride) - jy0);
        }

        static int EmptyChunk(byte[] d, int cells, int cn, int zn, bool biomes)
        {
            int length = HeadBytes + cells * CellBytes + (cn + zn) * NodeBytes;
            Array.Clear(d, 0, length);
            int gp = HeadBytes + 3 * cells, np = gp + 2 * cells, zp = np + 2 * cn;
            for (int j = 0; j < cells; j++) d[gp + j] = SurfaceDetail.NoGround;
            byte t = (byte)ChunkCodes.Nearest(ChunkCodes.Temperature, 0), r = (byte)ChunkCodes.Nearest(ChunkCodes.Precipitation, 0);
            for (int k = 0; k < cn; k++) { d[np + k] = t; d[np + cn + k] = r; }
            for (int k = 0; k < zn; k++) d[zp + k] = (byte)(biomes ? 0 : ChunkCodes.NoBiome);
            return length;
        }

        static int Code16(long v, int cx, int cy)
        {
            if (v < 0 || v > 0xFFFF) throw new InvalidOperationException($"chunk {cx},{cy} height code {v} outside 16 bits");
            return (int)v;
        }

        static void Put16(byte[] d, int plane, int cells, int j, int v) { d[plane + j] = (byte)v; d[plane + cells + j] = (byte)(v >> 8); }

        static int Get16(byte[] d, int plane, int cells, int j) => d[plane + j] | d[plane + cells + j] << 8;

        static int Direction(int n, int i, int r)
        {
            if (r == i) return 8;
            for (int k = 0; k < 8; k++)
                if (r == i + Grid.DY[k] * n + Grid.DX[k] && Grid.Adjacent(n, i, r)) return k;
            throw new InvalidOperationException($"cell {i} drains to non-neighbour {r}");
        }

        static int Neighbour(int n, int i, int k) => k == 8 ? i : i + Grid.DY[k] * n + Grid.DX[k];

        static void PutInt(byte[] d, int o, int v) { d[o] = (byte)v; d[o + 1] = (byte)(v >> 8); d[o + 2] = (byte)(v >> 16); d[o + 3] = (byte)(v >> 24); }

        static int GetInt(byte[] d, int o) => d[o] | d[o + 1] << 8 | d[o + 2] << 16 | d[o + 3] << 24;
    }
}
