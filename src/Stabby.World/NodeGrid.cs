using System;

namespace Stabby.World
{
    public sealed class NodeLayout
    {
        public readonly int N, Stride, M;

        public NodeLayout(int n, int stride)
        {
            N = n;
            Stride = Math.Max(1, stride);
            M = Across(n, Stride);
        }

        public int Cells => N * N;

        public int Count => M * M;

        public int Nearest(int i) => Nearest(N, Stride, i);

        public static int Across(int n, int stride) => (n - 1) / stride + 1;

        public static int Nearest(int n, int stride, int i)
        {
            if (stride == 1) return i;
            int m = Across(n, stride), x = i % n, y = i / n, h = stride >> 1;
            return Math.Min((y + h) / stride, m - 1) * m + Math.Min((x + h) / stride, m - 1);
        }

        public static int First(int cell, int stride) => (cell + stride - 1) / stride;

        public void Corners(float x, float y, out int a, out int right, out int down, out float tx, out float ty)
        {
            float gx = Math.Max(0f, Math.Min(x / Stride, M - 1)), gy = Math.Max(0f, Math.Min(y / Stride, M - 1));
            int x0 = Math.Min((int)gx, Math.Max(0, M - 2)), y0 = Math.Min((int)gy, Math.Max(0, M - 2));
            a = y0 * M + x0;
            right = M > 1 ? 1 : 0;
            down = M > 1 ? M : 0;
            tx = gx - x0;
            ty = gy - y0;
        }

        public int[] Sources(Func<int, bool> usable)
        {
            var src = new int[Count];
            int h = Stride >> 1;
            for (int jy = 0; jy < M; jy++)
                for (int jx = 0; jx < M; jx++)
                {
                    int cy = jy * Stride, cx = jx * Stride, best = cy * N + cx;
                    if (!usable(best))
                    {
                        int bd = int.MaxValue;
                        for (int y = Math.Max(0, cy - h); y <= Math.Min(N - 1, cy + h); y++)
                            for (int x = Math.Max(0, cx - h); x <= Math.Min(N - 1, cx + h); x++)
                            {
                                int d = (x - cx) * (x - cx) + (y - cy) * (y - cy);
                                if (d < bd && usable(y * N + x)) { bd = d; best = y * N + x; }
                            }
                    }
                    src[jy * M + jx] = best;
                }
            return src;
        }

        public NodeGrid<T> Sample<T>(T[] fine, int[] src)
        {
            var g = new NodeGrid<T>(this);
            for (int k = 0; k < src.Length; k++) g.Nodes[k] = fine[src[k]];
            return g;
        }

        public NodeGrid<T> Sample<T>(T[] fine)
        {
            var g = new NodeGrid<T>(this);
            for (int jy = 0; jy < M; jy++)
                for (int jx = 0; jx < M; jx++)
                    g.Nodes[jy * M + jx] = fine[jy * Stride * N + jx * Stride];
            return g;
        }

        public NodeField Sample(float[] fine)
        {
            var g = new NodeField(this);
            for (int jy = 0; jy < M; jy++)
                for (int jx = 0; jx < M; jx++)
                    g.Nodes[jy * M + jx] = fine[jy * Stride * N + jx * Stride];
            return g;
        }
    }

    public sealed class NodeGrid<T>
    {
        public readonly NodeLayout Layout;
        public readonly T[] Nodes;

        public NodeGrid(NodeLayout layout) { Layout = layout; Nodes = new T[layout.Count]; }

        public int Cells => Layout.Cells;

        public T this[int i] => Nodes[Layout.Nearest(i)];
    }

    public sealed class NodeField
    {
        public readonly NodeLayout Layout;
        public readonly float[] Nodes;

        public NodeField(NodeLayout layout) { Layout = layout; Nodes = new float[layout.Count]; }

        public int Cells => Layout.Cells;

        public float this[int i] => Layout.Stride == 1 ? Nodes[i] : At(i % Layout.N, i / Layout.N);

        public float At(int x, int y)
        {
            Layout.Corners(x, y, out int a, out int right, out int down, out float tx, out float ty);
            float top = Nodes[a] + (Nodes[a + right] - Nodes[a]) * tx, bottom = Nodes[a + down] + (Nodes[a + down + right] - Nodes[a + down]) * tx;
            return top + (bottom - top) * ty;
        }
    }

    public sealed class ClimateNodes
    {
        public NodeField TemperatureC, PrecipitationMm;

        public static ClimateNodes Empty(WorldConfig c)
        {
            var l = c.ClimateLayout;
            return new ClimateNodes { TemperatureC = new NodeField(l), PrecipitationMm = new NodeField(l) };
        }

        public static ClimateNodes Sample(WorldConfig c, ClimateField f)
        {
            var l = c.ClimateLayout;
            return new ClimateNodes { TemperatureC = l.Sample(f.TemperatureC), PrecipitationMm = l.Sample(f.PrecipitationMm) };
        }
    }
}
