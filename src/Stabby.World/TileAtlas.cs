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

        int Cell(int q, int i, int j) => Math.Min(q / Across * Tile + j, N - 1) * N + Math.Min(q % Across * Tile + i, N - 1);

        int Slot(int q)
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
}
