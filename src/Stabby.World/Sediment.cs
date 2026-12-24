using System;

namespace Stabby.World
{
    public sealed class Sediment
    {
        public const float TalusHardGrade = 0.06f, TalusSoftGrade = 0.24f, ColluviumGrade = 0.42f, GravelGrade = 0.6f, SandGrade = 0.8f, SiltGrade = 0.94f;
        public const float MinRestM = 0.4f, RaisedM = 2f, CarvedM = 12f;
        public const int SmoothCells = 2;
        public readonly float[] Depth, Grain, Scratch;
        public float[] Top;
        public Fall[] Falls = Array.Empty<Fall>();
        public bool[] Beach;
        public int[] UndercutCells = Array.Empty<int>();
        public float[] UndercutM = Array.Empty<float>();

        public Sediment(int cells)
        {
            Depth = new float[cells];
            Grain = new float[cells];
            Scratch = new float[cells];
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

        public static void Transport(WorldConfig c, int n, int[] stack, int[] recv, bool[] sea, float[] power, float[] pool, float[] h, float[] flux, PoolSilt silt, Sediment sed, float[] fall, float[] low, float[] q, float stream, ErosionLedger ledger = null, ShoreDrift drift = null)
        {
            silt.Mark(stack, recv, sea, pool, h);
            float area = c.CellMeters * c.CellMeters, most = c.DepositRateM * c.TimeStepYears;
            Workers.For(0, n * n, i =>
            {
                low[i] = float.MaxValue;
                int r = recv[i];
                if (sea[i] || r == i) { fall[i] = 0; return; }
                bool steep = h[i] - (sea[r] ? 0 : h[r]) > c.ReposeSlope * Drainage.StepLength(n, i, r, c.CellMeters);
                fall[i] = steep ? flux[i] : Math.Min(fall[i], flux[i]);
                flux[i] -= fall[i];
            });
            for (int k = stack.Length - 1; k >= 0; k--)
            {
                int i = stack[k], r = recv[i], end = silt.End[i];
                if (fall[i] > 0) Rest(c, n, i, r, end < 0, q[i] < stream ? 0 : power[i], sea, h, flux, sed, fall, low);
                low[r] = Math.Min(low[r], h[i]);
                if (end >= 0)
                {
                    if (end != i) continue;
                    float over = silt.Settle(c, i, pool, h, flux, sed);
                    if (!sea[r] && r != i) flux[r] += over;
                    else if (over > 0) ledger?.Out(ErosionLedger.Transport, sea[r], over);
                    continue;
                }
                float f = flux[i];
                flux[i] = 0;
                if (sea[i] || f <= 0) { if (f > 0) ledger?.Out(ErosionLedger.Transport, true, f); continue; }
                if (r == i) { ledger?.Out(ErosionLedger.Transport, false, f); continue; }
                float len = Drainage.StepLength(n, i, r, c.CellMeters), slope = Math.Max(0f, (h[i] - h[r]) / len);
                float spare = f - c.TransportCapacityM2 * power[i] * slope;
                if (spare > 0)
                {
                    float dep = Math.Min((1 - (float)FMath.Exp(-len / c.DepositLengthM)) * spare / area, most);
                    h[i] += dep;
                    f -= dep * area;
                    sed?.Add(i, dep, SiltGrade + (GravelGrade - SiltGrade) * Math.Min(1f, slope / c.SettleSlope));
                }
                if (!sea[r]) flux[r] += f;
                else
                {
                    ledger?.Out(ErosionLedger.Transport, true, f);
                    drift?.Supply(r, ShoreDrift.RiverSand * f, SandGrade + (GravelGrade - SandGrade) * Math.Min(1f, slope / c.SettleSlope));
                }
            }
        }

        static void Rest(WorldConfig c, int n, int i, int r, bool open, float power, bool[] sea, float[] h, float[] flux, Sediment sed, float[] fall, float[] low)
        {
            float f = fall[i], area = c.CellMeters * c.CellMeters;
            fall[i] = 0;
            if (open && !sea[i] && r != i)
            {
                float len = Drainage.StepLength(n, i, r, c.CellMeters), foot = sea[r] ? 0 : h[r];
                float taken = Math.Min(f, Math.Max(0, c.TransportCapacityM2 * power * Math.Max(0, (h[i] - foot) / len) - flux[i]));
                flux[i] += taken;
                f -= taken;
                float to = Math.Min(low[i], foot + c.ReposeSlope * len);
                float dep = Math.Min(f / area, Math.Max(0, to - h[i]));
                h[i] += dep;
                sed?.Add(i, dep, TalusGrade(1f));
                f -= dep * area;
                if (!sea[r]) { fall[r] += f; return; }
            }
            flux[i] += f;
        }

        public byte[] Grades(int n, float[] h, bool[] sea)
        {
            var g = new byte[h.Length];
            Workers.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    int i = y * n + x;
                    if (sea[i]) continue;
                    if (Top != null && (h[i] - Top[i] > RaisedM || Top[i] - h[i] > CarvedM)) continue;
                    if (Beach != null && Beach[i] && Depth[i] >= MinRestM)
                    {
                        g[i] = (byte)(1 + Math.Round(254f * Math.Max(0f, Math.Min(1f, Grain[i] / Depth[i]))));
                        continue;
                    }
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
