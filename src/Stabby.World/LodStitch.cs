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
            var cellEdits = new CellEdits<TEdits>(near, (ci - 1) * s2, (ck - 1) * s2, (ci + 2) * s2, (ck + 2) * s2);
            return SurfaceNets.CoarseVertex(coarse, cellEdits, s2, ci, cj, ck, StitchReachCells, out p.X, out p.Y, out p.Z, out p.NX, out p.NY, out p.NZ);
        }
    }
}
