using System;

namespace Stabby.World
{
    public interface ILakeCells
    {
        int N { get; }
        float CellMeters { get; }
        int LakeOf(int cell);
        float Own(int cell);
        float HeightOf(int cell);
        float Level(int id);
        float Swell(int id);
        int Liquid(int id);
        WaterMix Mix(int id, float x, float y);
    }

    public struct LakeCorner
    {
        public float Height, Swell, Fetch, Depth;
        public WaterMix Mix;
        public int Liquid, Count;
    }

    public readonly struct GroundLakes<T, TWater> : ILakeCells where T : struct, ICountedCells where TWater : struct, IWaterCells
    {
        readonly struct Inflows : IInflows
        {
            readonly TWater w;
            readonly int first, count;

            public Inflows(TWater w, int first, int count) { this.w = w; this.first = first; this.count = count; }

            public int Count => count;
            public LakeInflow this[int i] => w.Inflow(first + i);
        }

        readonly T g;
        readonly TWater w;

        public GroundLakes(T g, TWater w) { this.g = g; this.w = w; }

        public int N => g.N;
        public float CellMeters => g.CellMeters;

        public int LakeOf(int cell)
        {
            int k = NearField.LakeIndex(g, cell);
            return k < 0 ? -1 : g.LakeAt(k);
        }

        public float Own(int cell)
        {
            int id = LakeOf(cell);
            return id < 0 ? float.MinValue : Level(id) + WaterQuery.LakeLift;
        }

        public float HeightOf(int cell) => g.Height(cell);
        public float Level(int id) => w.Lake(id).Level;
        public float Swell(int id) => w.Lake(id).Swell;
        public int Liquid(int id) => w.Lake(id).Liquid;

        public WaterMix Mix(int id, float x, float y)
        {
            var l = w.Lake(id);
            return WaterTint.MixAt(new Inflows(w, l.First, l.Count), l.Mix, g.N, x, y);
        }
    }

    public readonly struct WorldLakes : ILakeCells
    {
        readonly GeneratedWorld w;

        public WorldLakes(GeneratedWorld world) { w = world; }

        public int N => w.Config.Size;
        public float CellMeters => w.Config.CellMeters;
        public int LakeOf(int cell) => w.Sea[cell] ? -1 : WaterQuery.LakeOf(w.Water, cell);

        public float Own(int cell)
        {
            int id = LakeOf(cell);
            if (id < 0) return float.MinValue;
            return (w.Water.Lake(cell) >= 0 ? Math.Max(w.Surface(cell), w.HeightOf(cell)) : Level(id)) + WaterQuery.LakeLift;
        }

        public float HeightOf(int cell) => w.Sea[cell] ? float.MinValue : w.HeightOf(cell);
        public float Level(int id) => w.Water.Lakes[id].Level;
        public float Swell(int id) => WaterQuery.LakeSwell(w.Config, w.Water.Lakes[id]);
        public int Liquid(int id) => w.Water.Lakes[id].Liquid;
        public WaterMix Mix(int id, float x, float y) => WaterTint.MixAt(w.Water.Lakes[id], w.Config.Size, x, y);
    }

    public static class LakeSheet
    {
        public const int MaxQuads = 64;
        const int MaxSplit = 4;

        public static float Height<TCells>(TCells c, int x, int y) where TCells : struct, ILakeCells
        {
            int n = c.N, cell = y * n + x;
            float h = c.Own(cell);
            if (h != float.MinValue) return h;
            float ground = c.HeightOf(cell);
            for (int k = 0; k < 8; k++)
            {
                int nx = x + Grid.DX[k], ny = y + Grid.DY[k];
                if (nx < 0 || ny < 0 || nx >= n || ny >= n) continue;
                int id = c.LakeOf(ny * n + nx);
                if (id >= 0 && ground >= c.Level(id) - WaterQuery.LakeLift) h = Math.Max(h, c.Level(id) + WaterQuery.LakeLift);
            }
            return h;
        }

        public static int At<TCells>(TCells c, int x, int y) where TCells : struct, ILakeCells
        {
            int n = c.N, id = c.LakeOf(y * n + x);
            for (int k = 0; k < 8 && id < 0; k++)
            {
                int nx = x + Grid.DX[k], ny = y + Grid.DY[k];
                if (nx >= 0 && ny >= 0 && nx < n && ny < n) id = c.LakeOf(ny * n + nx);
            }
            return id;
        }

        public static LakeCorner Corner<TCells>(TCells c, int X, int Y) where TCells : struct, ILakeCells
        {
            int n = c.N, had = -1;
            var k = new LakeCorner { Swell = 1, Liquid = -1 };
            WaterMix mix = default, sum = default;
            for (int j = Y - 1; j <= Y; j++)
                for (int i = X - 1; i <= X; i++)
                {
                    float h = i < 0 || j < 0 || i >= n || j >= n ? float.MinValue : Height(c, i, j);
                    if (h == float.MinValue) { k.Swell = 0; continue; }
                    int own = c.LakeOf(j * n + i), id = own >= 0 ? own : At(c, i, j);
                    k.Swell = Math.Min(k.Swell, own < 0 ? 0 : c.Swell(own));
                    if (id < 0) continue;
                    k.Fetch = Math.Max(k.Fetch, c.Swell(id));
                    if (id != had) mix = c.Mix(id, X - 0.5f, Y - 0.5f);
                    had = id;
                    Add(ref sum, mix, 1);
                    k.Height += h;
                    k.Depth += Math.Max(0, h - c.HeightOf(j * n + i));
                    if (k.Count++ == 0) k.Liquid = c.Liquid(id);
                }
            if (k.Count == 0) return k;
            k.Height /= k.Count;
            k.Depth /= k.Count;
            Add(ref k.Mix, sum, 1f / k.Count);
            return k;
        }

        static void Add(ref WaterMix to, WaterMix m, float k)
        {
            to.A += m.A * k;
            to.B += m.B * k;
            to.C += m.C * k;
        }

        static int CellAt(float m, float cm) => (int)Math.Floor(m / cm + 0.5f);

        static bool Wet<TCells>(TCells c, float x, float z) where TCells : struct, ILakeCells
        {
            int i = CellAt(x, c.CellMeters), j = CellAt(z, c.CellMeters);
            return i >= 0 && j >= 0 && i < c.N && j < c.N && Height(c, i, j) != float.MinValue;
        }

        public static void Sheet<TCells, TSink>(TCells c, float x0, float z0, float quad, int count, ref TSink sink) where TCells : struct, ILakeCells where TSink : struct, ISheetSink
        {
            float cm = c.CellMeters;
            int split = quad <= 0.5f * cm ? 1 : quad <= cm ? 2 : MaxSplit, width = count * split + 1;
            float sub = quad / split;
            Span<int> ids = stackalloc int[(MaxSplit + 1) * (MaxQuads * MaxSplit + 1)];
            Span<bool> wet = stackalloc bool[MaxSplit * MaxSplit];
            for (int i = 0; i < width; i++) ids[i] = -1;
            for (int r = 0; r < count; r++)
            {
                for (int i = width; i < (split + 1) * width; i++) ids[i] = -1;
                for (int q = 0; q < count; q++)
                {
                    int many = 0;
                    for (int b = 0; b < split; b++)
                        for (int a = 0; a < split; a++)
                            if (wet[b * split + a] = Wet(c, x0 + (q * split + a + 0.5f) * sub, z0 + (r * split + b + 0.5f) * sub)) many++;
                    if (many == 0) continue;
                    bool whole = many == split * split;
                    int size = whole ? split : 1;
                    for (int b = 0; b < split; b += size)
                        for (int a = 0; a < split; a += size)
                        {
                            if (!wet[b * split + a]) continue;
                            int col = q * split + a, row = r * split + b;
                            float mx = x0 + (col + 0.5f) * sub, mz = z0 + (row + 0.5f) * sub;
                            int v00 = Vertex(c, ids, width, b, col, row, x0, z0, sub, quad, mx, mz, ref sink), v01 = Vertex(c, ids, width, b + size, col, row + size, x0, z0, sub, quad, mx, mz, ref sink);
                            int v10 = Vertex(c, ids, width, b, col + size, row, x0, z0, sub, quad, mx, mz, ref sink), v11 = Vertex(c, ids, width, b + size, col + size, row + size, x0, z0, sub, quad, mx, mz, ref sink);
                            sink.Triangle(v00, v01, v10, false);
                            sink.Triangle(v10, v01, v11, false);
                        }
                }
                for (int i = 0; i < width; i++) ids[i] = ids[split * width + i];
            }
        }

        static int Vertex<TCells, TSink>(TCells c, Span<int> ids, int width, int line, int col, int row, float x0, float z0, float sub, float quad, float mx, float mz, ref TSink sink) where TCells : struct, ILakeCells where TSink : struct, ISheetSink
        {
            int at = line * width + col;
            if (ids[at] >= 0) return ids[at];
            float cm = c.CellMeters, x = x0 + col * sub, z = z0 + row * sub, gx = x / cm + 0.5f, gz = z / cm + 0.5f;
            int X = (int)Math.Floor(gx), Z = (int)Math.Floor(gz);
            float u = gx - X, v = gz - Z, sum = 0;
            var to = new LakeCorner { Liquid = -1 };
            for (int k = 0; k < 4; k++)
            {
                float t = ((k & 1) == 0 ? 1 - u : u) * (k < 2 ? 1 - v : v);
                if (t <= 0) continue;
                var p = Corner(c, X + (k & 1), Z + (k >> 1));
                if (p.Count == 0) continue;
                to.Height += t * p.Height;
                to.Swell += t * p.Swell;
                to.Fetch = Math.Max(to.Fetch, p.Fetch);
                to.Depth += t * p.Depth;
                Add(ref to.Mix, p.Mix, t);
                if (to.Liquid < 0) to.Liquid = p.Liquid;
                sum += t;
            }
            if (sum <= 0)
            {
                int i = CellAt(mx, cm), j = CellAt(mz, cm), id = At(c, i, j);
                to.Height = Height(c, i, j);
                to.Depth = Math.Max(0, to.Height - c.HeightOf(j * c.N + i));
                to.Mix = c.Mix(id, i, j);
                to.Liquid = c.Liquid(id);
                to.Fetch = c.Swell(id);
                sum = 1;
            }
            ids[at] = sink.Vertices;
            sink.Add(new WaterVertex
            {
                X = x, Y = to.Height / sum, Z = z, R = 0.5f, G = 0.5f, A = LiquidCodes.Lake, U = to.Fetch,
                Reach = new WaterVec(0, 0, 0, to.Liquid),
                Fall = new WaterVec(to.Swell / sum, 1 + to.Depth / sum, quad, 0),
                Tint = new WaterVec(to.Mix.A / sum, to.Mix.B / sum, to.Mix.C / sum, 0),
            });
            return ids[at];
        }
    }
}
