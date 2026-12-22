using System;

namespace Stabby.World
{
    public struct StitchPoint
    {
        public float X, Y, Z, NX, NY, NZ;
    }

    public static class LodStitch
    {
        public const int StitchReachCells = 1;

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

        public static void Follow(ReadOnlySpan<int> tris, ReadOnlySpan<int> nodes, int m, Span<int> from, Span<int> links, Span<int> open)
        {
            links.Fill(-1);
            for (int t = 0; t < tris.Length; t += 3)
                for (int q = 0; q < 3; q++)
                {
                    int a = tris[t + q], b = tris[t + (q + 1) % 3];
                    if (from[a] < 0) Link(nodes, m, links, a, b);
                    if (from[b] < 0) Link(nodes, m, links, b, a);
                }
            int left = 0;
            for (int v = 0; v < from.Length; v++)
            {
                if (from[v] >= 0) continue;
                if (Corner(nodes, v, m)) from[v] = Nearest(nodes, from, v);
                else open[left++] = v;
            }
            while (left > 0)
            {
                int kept = 0;
                for (int q = 0; q < left; q++)
                    for (int d = 4 * open[q], e = d + 4; d < e && from[open[q]] == -1; d++)
                        if (links[d] >= 0 && from[links[d]] >= 0) from[open[q]] = -2 - from[links[d]];
                for (int q = 0; q < left; q++)
                    if (from[open[q]] == -1) open[kept++] = open[q];
                    else from[open[q]] = -2 - from[open[q]];
                if (kept == left)
                {
                    kept--;
                    from[open[kept]] = open[kept];
                }
                left = kept;
            }
        }

        static bool Corner(ReadOnlySpan<int> nodes, int v, int m) => (nodes[3 * v] == 0 || nodes[3 * v] == m) && (nodes[3 * v + 2] == 0 || nodes[3 * v + 2] == m);

        static int Nearest(ReadOnlySpan<int> nodes, Span<int> from, int v)
        {
            int best = v, gap = int.MaxValue;
            for (int step = -1; step <= 1; step += 2)
                for (int u = v + step; u >= 0 && u < from.Length && nodes[3 * u] == nodes[3 * v] && nodes[3 * u + 2] == nodes[3 * v + 2]; u += step)
                    if (from[u] == u && Math.Abs(nodes[3 * u + 1] - nodes[3 * v + 1]) < gap) { best = u; gap = Math.Abs(nodes[3 * u + 1] - nodes[3 * v + 1]); }
            return best;
        }

        static void Link(ReadOnlySpan<int> nodes, int m, Span<int> links, int v, int u)
        {
            int i = nodes[3 * v], k = nodes[3 * v + 2], di = nodes[3 * u] - i, dj = nodes[3 * u + 1] - nodes[3 * v + 1], dk = nodes[3 * u + 2] - k;
            if (Math.Abs(di) + Math.Abs(dj) + Math.Abs(dk) != 1 || !(di == 0 && (i == 0 || i == m) || dk == 0 && (k == 0 || k == m))) return;
            int at = 4 * v + (dj != 0 ? (dj + 1) >> 1 : 2 + ((di + dk + 1) >> 1));
            links[at] = links[at] == u ? -1 : u;
        }
    }
}
