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
            int cell = SurfaceNets.CoarseVertex(coarse, near, s2, (x0 + i - 1) >> 1, j >> 1, (z0 + k - 1) >> 1, out p.X, out p.Y, out p.Z, out p.NX, out p.NY, out p.NZ);
            return Math.Abs(cell - (j >> 1)) <= StitchReachCells && Math.Abs(p.Y - y) <= (StitchReachCells + 1) * s2;
        }
    }
}
