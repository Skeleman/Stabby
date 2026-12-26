using System;

namespace Stabby.World
{
    public sealed class TileAtlas
    {
        public const float TileM = SparseBytes.TileM;

        public readonly int N, Tile, Across;
        public readonly float[] Table;

        public int Per { get; private set; }
        public int Side { get; private set; }
        public int Held { get; private set; }

        public delegate void Row(int tile, int row, Span<byte> to);

        TileAtlas(int n, int tile)
        {
            N = n;
            Tile = tile;
            Across = (n + Tile - 1) / Tile;
            Table = new float[Across * Across];
        }

        public TileAtlas(int n, float cellM, Func<int, int> code) : this(n, TileOf(cellM))
        {
            Workers.For(0, Table.Length, q => Table[q] = Whole((i, j) => code(Cell(q, i, j))));
            Number();
        }

        public TileAtlas(TileAtlas from, Func<int, int> code) : this(from.N, from.Tile)
        {
            Workers.For(0, Table.Length, q =>
            {
                int at = from.Slot(q);
                Table[q] = at < 0 ? from.Table[q] : Whole((i, j) => code(at + j * from.Side + i));
            });
            Number();
        }

        public TileAtlas(TileAtlas like, Row read, out byte[] atlas) : this(like.N, like.Tile)
        {
            Workers.For(0, Table.Length, q =>
            {
                Span<byte> row = stackalloc byte[Tile + 1];
                read(q, 0, row);
                byte first = row[0];
                int code = first == 255 ? 0 : first == 0 ? -1 : 1;
                for (int j = 0; code <= 0 && j <= Tile; j++)
                {
                    read(q, j, row);
                    foreach (byte b in row) if (b != first) code = 1;
                }
                Table[q] = code;
            });
            Number();
            var all = atlas = new byte[Side * Side];
            Workers.For(0, Table.Length, q =>
            {
                int at = Slot(q);
                for (int j = 0; at >= 0 && j <= Tile; j++) read(q, j, all.AsSpan(at + j * Side, Tile + 1));
            });
        }

        public TileAtlas(int n, float cellM, float[] table) : this(n, TileOf(cellM))
        {
            if (table == null || table.Length != Table.Length) throw new FormatException($"tile table holds {table?.Length ?? 0} tiles, {Table.Length} expected");
            table.CopyTo(Table, 0);
            Number();
        }

        static int TileOf(float cellM) => Math.Max(1, (int)Math.Round(TileM / cellM));

        int Whole(Func<int, int, int> code)
        {
            int first = code(0, 0);
            for (int j = 0; j <= Tile && first <= 0; j++)
                for (int i = 0; i <= Tile; i++)
                    if (code(i, j) != first) return 1;
            return first;
        }

        void Number()
        {
            for (int q = 0; q < Table.Length; q++) if (Table[q] > 0) Table[q] = ++Held;
            Per = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(Held)));
            Side = Per * (Tile + 1);
        }

        public int Cell(int q, int i, int j) => Math.Min(q / Across * Tile + j, N - 1) * N + Math.Min(q % Across * Tile + i, N - 1);

        public int Slot(int q)
        {
            int k = (int)Table[q] - 1;
            return k < 0 ? -1 : (k / Per * Side + k % Per) * (Tile + 1);
        }

        public void Fill(Action<int, int> put, TileAtlas from = null) => Workers.For(0, Table.Length, q =>
        {
            int at = Slot(q), f = from?.Slot(q) ?? 0;
            if (at < 0) return;
            for (int j = 0; j <= Tile; j++)
                for (int i = 0; i <= Tile; i++) put(at + j * Side + i, from == null ? Cell(q, i, j) : f + j * from.Side + i);
        });
    }

    public sealed class LevelAtlas
    {
        public readonly TileAtlas[] Levels;
        public readonly (int x, int y)[] At;
        public readonly int Across, Width, Height;
        public readonly float[] Table;
        public readonly byte[] Atlas;

        public LevelAtlas(int n, float cellM, params Func<int, byte>[] codes)
        {
            Levels = new TileAtlas[codes.Length];
            At = new (int, int)[codes.Length];
            for (int l = 0, x = 0; l < codes.Length; l++)
            {
                var code = codes[l];
                var t = Levels[l] = new TileAtlas(n >> l, cellM * (1 << l), i => -code(i));
                if (l > 0)
                {
                    At[l] = (x, Levels[0].Side);
                    x += t.Side;
                }
                Across = Math.Max(Across, t.Across);
                Width = Math.Max(Width, At[l].x + t.Side);
                Height = Math.Max(Height, At[l].y + t.Side);
            }
            Table = new float[Across * Across * codes.Length];
            Atlas = new byte[Width * Height];
            for (int l = 0; l < codes.Length; l++)
            {
                var (t, code, at) = (Levels[l], codes[l], At[l]);
                for (int y = 0; y < t.Across; y++) Array.Copy(t.Table, y * t.Across, Table, (l * Across + y) * Across, t.Across);
                t.Fill((to, i) => Atlas[(at.y + to / t.Side) * Width + at.x + to % t.Side] = code(i));
            }
        }

        public byte CodeAt(int level, int x, int y)
        {
            var t = Levels[level];
            float k = Table[(level * Across + y / t.Tile) * Across + x / t.Tile];
            if (k < 0.5f) return (byte)-k;
            int s = (int)k - 1;
            return Atlas[(At[level].y + s / t.Per * (t.Tile + 1) + y % t.Tile) * Width + At[level].x + s % t.Per * (t.Tile + 1) + x % t.Tile];
        }
    }
}
