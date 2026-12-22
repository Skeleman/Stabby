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

        public const int EdgeRings = 3;

        public static int RingColumns(int ring) => ring == 0 ? 1 : 8 * ring;

        public static void Column(int ring, int d, out int di, out int dk)
        {
            int side = 2 * ring, at = ring == 0 ? 0 : d % side - ring, arm = ring == 0 ? 0 : d / side;
            di = arm == 0 ? at : arm == 1 ? ring : arm == 2 ? -at : -ring;
            dk = arm == 0 ? -ring : arm == 1 ? at : arm == 2 ? ring : -at;
        }

        public static float Gap(in StitchPoint p, float x, float y, float z) => (p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y) + (p.Z - z) * (p.Z - z);

        public static bool Edge<TCols, TEdits>(TCols coarse, TEdits near, float s2, int ci, int ck, int j, float x, float y, float z, out StitchPoint p)
            where TCols : struct, IColumnField where TEdits : struct, IEditList
        {
            p = default;
            float best = float.MaxValue;
            for (int ring = 0; ring <= EdgeRings && best == float.MaxValue; ring++)
                for (int d = 0; d < RingColumns(ring); d++)
                {
                    Column(ring, d, out int di, out int dk);
                    int cell = Cell(coarse, near, s2, ci + di, j >> 1, ck + dk, out var q);
                    if (!Hits(cell, q, s2, j, y)) continue;
                    float gap = Gap(q, x, y, z);
                    if (gap < best) { best = gap; p = q; }
                }
            return best < float.MaxValue;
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
    }
}
