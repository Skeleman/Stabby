using System;

namespace Stabby.World
{
    public struct StitchPoint
    {
        public float X, Y, Z, NX, NY, NZ;
    }

    public interface ISeam
    {
        int GetInt(int k);
        float GetNode(int k);
        int Corner(int ci, int cj, int ck);
        void AddTriangle(int a, int b, int c);
    }

    public static class LodStitch
    {
        public const int StitchReachCells = 1, BorderReachCells = 3, SeenInts = 2 << SeenBits;
        const int SeenBits = 11, RowBits = 3, Rows = 1 << RowBits;

        public static bool Target<TCols, TEdits>(TCols coarse, TEdits near, float s2, int x0, int z0, int i, int j, int k, float y, out StitchPoint p)
            where TCols : struct, IColumnField where TEdits : struct, IEditList
        {
            int cell = Cell(coarse, near, s2, CellOf(x0 + i), j >> 1, CellOf(z0 + k), out p);
            return Hits(cell, p, s2, j, y);
        }

        public static int CellOf(int node) => (node - 1) >> 1;

        public static bool Hits(int cell, in StitchPoint p, float s2, int j, float y) =>
            Math.Abs(cell - (j >> 1)) <= StitchReachCells && Math.Abs(p.Y - y) <= (StitchReachCells + 1) * s2;

        public static int Cell<TCols, TEdits>(TCols coarse, TEdits near, float s2, int ci, int cj, int ck, out StitchPoint p)
            where TCols : struct, IColumnField where TEdits : struct, IEditList
        {
            float r = SurfaceNets.CellReach;
            return Local(coarse, new CellEdits<TEdits>(near, (ci - r) * s2, (ck - r) * s2, (ci + 1 + r) * s2, (ck + 1 + r) * s2), s2, ci, cj, ck, out p);
        }

        public static void Row<TEdits>(TEdits near, ref EditRow row, float s2, int ck) where TEdits : struct, IEditList =>
            row.Fill(near, (ck - SurfaceNets.CellReach) * s2, (ck + 1 + SurfaceNets.CellReach) * s2, true);

        public static int Cell<TCols, TEdits>(TCols coarse, TEdits near, in EditRow row, float s2, int ci, int cj, int ck, out StitchPoint p)
            where TCols : struct, IColumnField where TEdits : struct, IEditList
            => Local(coarse, new CellEdits<TEdits>(near, row, (ci - SurfaceNets.CellReach) * s2, (ci + 1 + SurfaceNets.CellReach) * s2), s2, ci, cj, ck, out p);

        static int Local<TCols, TEdits>(TCols coarse, CellEdits<TEdits> cellEdits, float s2, int ci, int cj, int ck, out StitchPoint p)
            where TCols : struct, IColumnField where TEdits : struct, IEditList
            => SurfaceNets.CoarseVertex(coarse, cellEdits, s2, ci, cj, ck, StitchReachCells, out p.X, out p.Y, out p.Z, out p.NX, out p.NY, out p.NZ);

        public static bool OnEdge(int i, int k, int m) => i == 0 || k == 0 || i == m || k == m;

        public static bool OnBorder(NetsChunk c, int ci, int ck) => ci == CellOf(c.X0) || ci == CellOf(c.X0 + c.Cells) || ck == CellOf(c.Z0) || ck == CellOf(c.Z0 + c.Cells);

        public static void Nearest<TCols, TEdits>(TCols coarse, TEdits near, Span<int> seen, float s2, int ci, int cj, int ck, int cell, ref StitchPoint p)
            where TCols : struct, IColumnField where TEdits : struct, IEditList
        {
            if (Math.Abs(cell - cj) <= StitchReachCells) return;
            float r = SurfaceNets.CellReach + BorderReachCells, far = (BorderReachCells + 0.5f) * s2, best = far * far, x = (ci + 0.5f) * s2, y = (cj + 0.5f) * s2, z = (ck + 0.5f) * s2;
            var edits = new CellEdits<TEdits>(near, (ci - r) * s2, (ck - r) * s2, (ci + 1 + r) * s2, (ck + 1 + r) * s2);
            p = new StitchPoint { X = x, Y = y, Z = z, NY = 1f };
            int from = cj - BorderReachCells, first = from >> RowBits, last = cj + BorderReachCells + 1 >> RowBits;
            for (int n = 1; n <= BorderReachCells && best > (n - 0.5f) * (n - 0.5f) * s2 * s2; n++)
                for (int k = ck - n; k <= ck + n; k++)
                    for (int i = ci - n; i <= ci + n; i++)
                    {
                        int any = 0, all = -1, off = 0;
                        for (int q = 0; q < 4; q++)
                        {
                            int node = 0;
                            for (int b = first; b <= last; b++) node |= Solid(coarse, edits, seen, s2, i + (q & 1), b, k + (q >> 1)) << (b - first) * Rows;
                            any |= node;
                            all &= node;
                        }
                        int cross = ((any | any >> 1) & ~(all & all >> 1)) >> (from & Rows - 1), below = cross << 31 - BorderReachCells, above = cross >> BorderReachCells;
                        while (off <= n && below >= 0 && (above & 1) == 0) { off++; below <<= 1; above >>= 1; }
                        if (off > n || Math.Max(off, Math.Max(Math.Abs(i - ci), Math.Abs(k - ck))) < n) continue;
                        SurfaceNets.CrossingVertex(coarse, edits, s2, i, below < 0 ? cj - off : cj + off, k, out float qx, out float qy, out float qz, out float nx, out float ny, out float nz);
                        float d = (qx - x) * (qx - x) + (qy - y) * (qy - y) + (qz - z) * (qz - z);
                        if (d >= best) continue;
                        best = d;
                        p = new StitchPoint { X = qx, Y = qy, Z = qz, NX = nx, NY = ny, NZ = nz };
                    }
        }

        static int Solid<TCols, TEdits>(TCols coarse, TEdits edits, Span<int> seen, float s2, int i, int b, int k)
            where TCols : struct, IColumnField where TEdits : struct, IEditList
        {
            int key = int.MinValue | (b & 2047) << 20 | (k & 1023) << 10 | i & 1023, at = (int)((uint)key * 2654435769u >> 32 - SeenBits) * 2;
            if (seen[at] == key) return seen[at + 1];
            Span<float> d = stackalloc float[Rows], hole = stackalloc float[Rows], low = stackalloc float[Rows], kk = stackalloc float[Rows], cut = stackalloc float[Rows];
            var l = Lie.Of(coarse.Height(i + 1, k), coarse.Height(i - 1, k), coarse.Height(i, k + 1), coarse.Height(i, k - 1), s2);
            Features.EditColumn(edits, coarse.Height(i, k), l, i * s2, k * s2, s2, b * Rows, Rows, d, hole, low, kk, cut);
            int bits = 0;
            for (int t = 0; t < Rows; t++) if (d[t] > 0) bits |= 1 << t;
            seen[at] = key;
            return seen[at + 1] = bits;
        }

        public static void Close<TSeam, TCols, TEdits>(ref TSeam seam, NetsChunk c, int side, int from, int to, TCols coarse, TEdits near)
            where TSeam : struct, ISeam where TCols : struct, IColumnField where TEdits : struct, IEditList
        {
            const int b = Features.ColumnBlock;
            Span<float> d = stackalloc float[b], hole = stackalloc float[b], low = stackalloc float[b], kk = stackalloc float[b], cut = stackalloc float[b];
            float s2 = 2 * c.StepM;
            int at = (side & 1) * (c.Cells / 2), x0 = c.X0 / 2 + (side < 2 ? at : from), z0 = c.Z0 / 2 + (side < 2 ? from : at);
            var strip = new CellEdits<TEdits>(near, x0 * s2, z0 * s2, (side < 2 ? x0 : x0 + to - from) * s2, (side < 2 ? z0 + to - from : z0) * s2);
            for (int t = from; t < to; t++)
            {
                int i = side < 2 ? at : t, k = side < 2 ? t : at, x = c.X0 / 2 + i, z = c.Z0 / 2 + k;
                int node = SurfaceNets.NodeAt(c, 2 * i + 1, 2 * k + 1), off = seam.GetInt(node + 2), lo = seam.GetInt(node + 3), hi = seam.GetInt(node + 4);
                float h = coarse.Height(x, z);
                var l = Lie.Of(coarse.Height(x + 1, z), coarse.Height(x - 1, z), coarse.Height(x, z + 1), coarse.Height(x, z - 1), s2);
                SurfaceNets.NodeRange(strip, h, l.L, s2, x, z, out int farLo, out int farHi);
                for (int j = Math.Min(farLo, (lo + 1) >> 1), end = Math.Max(farHi, hi >> 1); j <= end; j += b)
                {
                    int m = Math.Min(b, end - j + 1);
                    Features.EditColumn(strip, h, l, x * s2, z * s2, s2, j, m, d, hole, low, kk, cut);
                    for (int q = 0, y = j; q < m; q++, y++)
                    {
                        bool far = y < farLo || y <= farHi && d[q] > 0, own = 2 * y < lo || 2 * y <= hi && seam.GetNode(off + 2 * y) > 0;
                        if (far == own) continue;
                        int v0 = seam.Corner(x - 1, y - 1, z - 1), v2 = side < 2 ? seam.Corner(x - 1, y, z) : seam.Corner(x, y, z - 1);
                        int v1 = side < 2 ? seam.Corner(x - 1, y, z - 1) : seam.Corner(x, y - 1, z - 1), v3 = side < 2 ? seam.Corner(x - 1, y - 1, z) : seam.Corner(x - 1, y, z - 1);
                        if (at == 0 ? far : own) { seam.AddTriangle(v0, v1, v3); seam.AddTriangle(v3, v1, v2); }
                        else { seam.AddTriangle(v0, v3, v1); seam.AddTriangle(v3, v2, v1); }
                    }
                }
            }
        }
    }
}
