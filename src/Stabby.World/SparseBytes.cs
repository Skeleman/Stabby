using System;

namespace Stabby.World
{
    public sealed class SparseBytes
    {
        public const float TileM = 180f;

        public readonly int N, Tile, Across;
        readonly byte[][] tiles;
        readonly byte[] flat;

        public SparseBytes(int n, float cellM, byte fill = 0) : this(n, TileOf(cellM))
        {
            Array.Fill(flat, fill);
        }

        static int TileOf(float cellM)
        {
            int t = 1;
            while (t < WorldChunks.Size && t * cellM * 1.42f < TileM) t *= 2;
            return t;
        }

        SparseBytes(int n, int tile)
        {
            N = n;
            Tile = tile;
            Across = (n + Tile - 1) / Tile;
            tiles = new byte[Across * Across][];
            flat = new byte[Across * Across];
        }

        public static SparseBytes Of(byte[] dense, int n, float cellM)
        {
            if (dense.Length != n * n) throw new ArgumentException($"{dense.Length} bytes do not fill {n} x {n} cells");
            var s = new SparseBytes(n, cellM);
            s.Put(0, 0, n, n, dense, 0);
            return s;
        }

        public int Length => N * N;

        public byte this[int i]
        {
            get
            {
                int y = i / N, x = i - y * N, ty = y / Tile, tx = x / Tile, k = ty * Across + tx;
                var t = tiles[k];
                return t == null ? flat[k] : t[(y - ty * Tile) * Tile + x - tx * Tile];
            }
        }

        public void Put(int x0, int y0, int w, int h, byte[] from, int at)
        {
            if (x0 % Tile != 0 || y0 % Tile != 0 || (w % Tile != 0 && x0 + w != N) || (h % Tile != 0 && y0 + h != N)) throw new ArgumentException($"block {x0},{y0} of {w} x {h} cells does not fill tiles of {Tile}");
            for (int ty = 0; ty < h; ty += Tile)
                for (int tx = 0; tx < w; tx += Tile)
                {
                    int k = (y0 + ty) / Tile * Across + (x0 + tx) / Tile, tw = Math.Min(Tile, w - tx), th = Math.Min(Tile, h - ty), o = at + ty * w + tx;
                    byte v = from[o];
                    bool same = true;
                    for (int y = 0; y < th && same; y++)
                        for (int i = o + y * w, e = i + tw; i < e && same; i++) same = from[i] == v;
                    if (same) { flat[k] = v; tiles[k] = null; continue; }
                    var t = new byte[Tile * Tile];
                    for (int y = 0; y < th; y++) Buffer.BlockCopy(from, o + y * w, t, y * Tile, tw);
                    tiles[k] = t;
                    flat[k] = v;
                }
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

        public long Bytes => (long)Occupied * Tile * Tile + (long)tiles.Length * (IntPtr.Size + 1);

        public byte[] Dense()
        {
            var d = new byte[N * N];
            Workers.For(0, Across, ty =>
            {
                for (int k = ty * Across, x = 0; x < N; k++, x += Tile)
                    for (int y = ty * Tile, end = Math.Min(N, y + Tile), row = 0; y < end; y++, row += Tile)
                        if (tiles[k] == null) Array.Fill(d, flat[k], y * N + x, Math.Min(Tile, N - x));
                        else Buffer.BlockCopy(tiles[k], row, d, y * N + x, Math.Min(Tile, N - x));
            });
            return d;
        }
    }
}
