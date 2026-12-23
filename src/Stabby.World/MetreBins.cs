using System;

namespace Stabby.World
{
    public struct MetreBox
    {
        public float X0, Z0, X1, Z1;
    }

    public struct BinIds
    {
        readonly int[] start, items;
        readonly int across, x0, x1, z1;
        int x, z, k, end;

        internal BinIds(int[] start, int[] items, int across, float ax, float az, float bx, float bz)
        {
            this.start = start; this.items = items; this.across = across;
            x0 = EditGrid.CellOf(ax, across); x1 = EditGrid.CellOf(bx, across);
            z = EditGrid.CellOf(az, across); z1 = EditGrid.CellOf(bz, across);
            x = x0;
            k = start[z * across + x]; end = start[z * across + x + 1];
        }

        public BinIds GetEnumerator() => this;

        public int Current => items[k - 1];

        public bool MoveNext()
        {
            while (k == end)
            {
                if (x < x1) x++;
                else if (z < z1) { z++; x = x0; }
                else return false;
                k = start[z * across + x]; end = start[z * across + x + 1];
            }
            k++;
            return true;
        }
    }

    static class MetreBins
    {
        public static void Build(int count, Func<int, MetreBox> boxOf, int across, out int[] start, out int[] items)
        {
            start = new int[across * across + 1];
            for (int q = 0; q < count; q++)
            {
                Span(boxOf(q), across, out int x0, out int x1, out int z0, out int z1);
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++) start[z * across + x + 1]++;
            }
            for (int c = 0; c < across * across; c++) start[c + 1] += start[c];
            items = new int[start[across * across]];
            var fill = (int[])start.Clone();
            for (int q = 0; q < count; q++)
            {
                Span(boxOf(q), across, out int x0, out int x1, out int z0, out int z1);
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++) items[fill[z * across + x]++] = q;
            }
        }

        static void Span(MetreBox b, int across, out int x0, out int x1, out int z0, out int z1)
        {
            x0 = EditGrid.CellOf(b.X0, across); x1 = EditGrid.CellOf(b.X1, across);
            z0 = EditGrid.CellOf(b.Z0, across); z1 = EditGrid.CellOf(b.Z1, across);
        }
    }

    public sealed class RiverGrid
    {
        public readonly float[] Ax, Az, Bx, Bz, Half, Surface;
        public readonly int Across;
        public readonly int[] Start, Items;

        public int Count => Ax.Length;

        public RiverGrid(Hydrology water, float cm, float worldM)
        {
            int count = 0;
            foreach (var r in water.Rivers) count += Math.Max(0, r.X.Count - 1);
            Ax = new float[count]; Az = new float[count]; Bx = new float[count]; Bz = new float[count]; Half = new float[count]; Surface = new float[count];
            int p = 0;
            foreach (var r in water.Rivers)
                for (int k = 0; k + 1 < r.X.Count; k++, p++)
                {
                    Ax[p] = r.X[k] * cm; Az[p] = r.Y[k] * cm; Bx[p] = r.X[k + 1] * cm; Bz[p] = r.Y[k + 1] * cm;
                    Half[p] = 0.5f * Math.Max(r.Width[k], r.Width[k + 1]); Surface[p] = Math.Max(r.Surface[k], r.Surface[k + 1]);
                }
            Across = EditGrid.CellsAcross(worldM);
            MetreBins.Build(count, q => Box(q, BankPad(q)), Across, out Start, out Items);
        }

        public float BankPad(int p) => 2 * Half[p] + ObjectField.RiverClearM + ObjectField.BankReachM;

        public MetreBox Box(int p, float pad) => new MetreBox { X0 = Math.Min(Ax[p], Bx[p]) - pad, Z0 = Math.Min(Az[p], Bz[p]) - pad, X1 = Math.Max(Ax[p], Bx[p]) + pad, Z1 = Math.Max(Az[p], Bz[p]) + pad };

        public BinIds Near(float x, float z, float r) => Near(x - r, z - r, x + r, z + r);

        public BinIds Near(float x0, float z0, float x1, float z1) => new BinIds(Start, Items, Across, x0, z0, x1, z1);

        public float Distance(int p, float x, float z)
        {
            float ax = Ax[p], az = Az[p], bx = Bx[p] - ax, bz = Bz[p] - az;
            float l2 = bx * bx + bz * bz;
            float t = l2 > 0 ? Math.Max(0, Math.Min(1, ((x - ax) * bx + (z - az) * bz) / l2)) : 0;
            float ex = x - ax - bx * t, ez = z - az - bz * t;
            return (float)Math.Sqrt(ex * ex + ez * ez);
        }
    }
}
