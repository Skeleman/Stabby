using System;
using System.Threading.Tasks;

namespace Stabby.World
{
    public sealed class Sediment
    {
        public const float TalusHardGrade = 0.06f, TalusSoftGrade = 0.24f, ColluviumGrade = 0.42f, GravelGrade = 0.6f, SiltGrade = 0.94f;
        public const float MinRestM = 0.4f, RaisedM = 2f, CarvedM = 12f;
        public const int SmoothCells = 2;
        public readonly float[] Depth, Grain, Scratch, Load;
        public float[] Top;

        public Sediment(int cells)
        {
            Depth = new float[cells];
            Grain = new float[cells];
            Scratch = new float[cells];
            Load = new float[cells];
        }

        public static float TalusGrade(float hard) => TalusSoftGrade + (TalusHardGrade - TalusSoftGrade) * Math.Max(0f, Math.Min(1f, hard));

        public void Add(int i, float m, float grade)
        {
            if (m <= 0) return;
            Depth[i] += m;
            Grain[i] += m * grade;
        }

        public void Strip(int i, float m)
        {
            float d = Depth[i];
            if (d <= 0 || m <= 0) return;
            float k = Math.Max(0f, d - m) / d;
            Depth[i] = d * k;
            Grain[i] *= k;
        }

        public void Settle(WorldConfig c, int n, int[] stack, int[] recv, bool[] sea, float[] q, float[] filled, float[] h)
        {
            var flux = Load;
            for (int k = stack.Length - 1; k >= 0; k--)
            {
                int i = stack[k], r = recv[i];
                float f = flux[i];
                flux[i] = 0;
                if (sea[i] || f <= 0) continue;
                float slope = r == i ? 0 : (h[i] - h[r]) / Drainage.StepLength(n, i, r, c.CellMeters);
                float keep = r == i || filled[i] - Scratch[i] > 0.01f ? 0 : Math.Max(0f, Math.Min(1f, slope / c.SettleSlope));
                float share = keep <= 0 ? 1 : c.SettleShare * (1 - keep);
                if (share > 0)
                {
                    Add(i, f * share, SiltGrade + (GravelGrade - SiltGrade) * keep);
                    f -= f * share;
                }
                if (r != i && !sea[r]) flux[r] += f;
            }
        }

        public byte[] Grades(int n, float[] h, bool[] sea)
        {
            var g = new byte[h.Length];
            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    int i = y * n + x;
                    if (sea[i]) continue;
                    if (Top != null && (h[i] - Top[i] > RaisedM || Top[i] - h[i] > CarvedM)) continue;
                    float d = 0, gr = 0;
                    int k = 0, m = 0;
                    for (int dy = Math.Max(0, y - SmoothCells); dy <= Math.Min(n - 1, y + SmoothCells); dy++)
                        for (int dx = Math.Max(0, x - SmoothCells); dx <= Math.Min(n - 1, x + SmoothCells); dx++)
                        {
                            int j = dy * n + dx;
                            if (sea[j]) continue;
                            d += Depth[j];
                            gr += Grain[j];
                            k++;
                            if (Depth[j] >= MinRestM) m++;
                        }
                    if (2 * m <= k) continue;
                    g[i] = (byte)(1 + Math.Round(254f * Math.Max(0f, Math.Min(1f, gr / d))));
                }
            });
            return g;
        }
    }
}
