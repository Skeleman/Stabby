using System;

namespace Stabby.World
{
    public sealed class SparseBytes
    {
        public const float TileM = 180f;

        public readonly int N, Tile, Across;
        readonly byte[][] tiles;

        public SparseBytes(int n, float cellM)
        {
            N = n;
            Tile = Math.Max(1, (int)Math.Round(TileM / cellM));
            Across = (n + Tile - 1) / Tile;
            tiles = new byte[Across * Across][];
        }

        public static SparseBytes Of(byte[] dense, int n, float cellM)
        {
            var s = new SparseBytes(n, cellM);
            for (int i = 0; i < dense.Length; i++)
                if (dense[i] != 0) s.Set(i, dense[i]);
            return s;
        }

        public int Length => N * N;

        public byte this[int i]
        {
            get
            {
                int x = i % N, y = i / N;
                var t = tiles[y / Tile * Across + x / Tile];
                return t == null ? (byte)0 : t[y % Tile * Tile + x % Tile];
            }
        }

        public void Set(int i, byte v)
        {
            int x = i % N, y = i / N, k = y / Tile * Across + x / Tile;
            var t = tiles[k];
            if (t == null)
            {
                if (v == 0) return;
                t = tiles[k] = new byte[Tile * Tile];
            }
            t[y % Tile * Tile + x % Tile] = v;
        }

        public int Occupied
        {
            get
            {
                int c = 0;
                foreach (var t in tiles) if (t != null) c++;
                return c;
            }
        }

        public long Bytes => (long)Occupied * Tile * Tile + (long)tiles.Length * IntPtr.Size;

        public byte[] Dense()
        {
            var d = new byte[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    var t = tiles[y / Tile * Across + x / Tile];
                    if (t != null) d[y * N + x] = t[y % Tile * Tile + x % Tile];
                }
            return d;
        }
    }
}
