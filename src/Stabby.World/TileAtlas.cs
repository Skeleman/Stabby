using System;
using System.Threading.Tasks;

namespace Stabby.World
{
    public sealed class TileAtlas
    {
        public const float TileM = SparseBytes.TileM;

        public readonly int N, Tile, Across, Per, Side, Held;
        public readonly float[] Table;

        public TileAtlas(int n, float cellM, Func<int, int> code, float tileM = TileM)
        {
            N = n;
            Tile = Math.Max(1, (int)Math.Round(tileM / cellM));
            Across = (n + Tile - 1) / Tile;
            Table = new float[Across * Across];
            Parallel.For(0, Table.Length, q =>
            {
                int first = code(Cell(q, 0, 0));
                for (int j = 0; j <= Tile && first <= 0; j++)
                    for (int i = 0; i <= Tile; i++)
                        if (code(Cell(q, i, j)) != first) { first = 1; break; }
                Table[q] = first;
            });
            for (int q = 0; q < Table.Length; q++) if (Table[q] > 0) Table[q] = ++Held;
            Per = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(Held)));
            Side = Per * (Tile + 1);
        }

        int Cell(int q, int i, int j) => Math.Min(q / Across * Tile + j, N - 1) * N + Math.Min(q % Across * Tile + i, N - 1);

        public void Fill(Action<int, int> put) => Parallel.For(0, Table.Length, q =>
        {
            if (Table[q] < 0.5f) return;
            int k = (int)Table[q] - 1, at = (k / Per * Side + k % Per) * (Tile + 1);
            for (int j = 0; j <= Tile; j++)
                for (int i = 0; i <= Tile; i++) put(at + j * Side + i, Cell(q, i, j));
        });
    }
}
