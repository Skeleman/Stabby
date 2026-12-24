using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class WorldChecks
    {
        public const float LedgerShare = 0.01f, FallShare = 1e-7f, NeedleCells = 3f;
        static readonly int[] Handed = { ErosionLedger.River, ErosionLedger.SoftTrim, ErosionLedger.Carry, ErosionLedger.Breach, ErosionLedger.Falls, ErosionLedger.Exposure, ErosionLedger.Transport, ErosionLedger.Diffuse, ErosionLedger.Clamp, ErosionLedger.Regolith };

        static void CheckErosion(GeneratedWorld w, List<string> e)
        {
            CheckWalls(w.Config, RockMass.Of(w), w.Height, w.Sea, e, !w.Authored);
            if (w.Ledger == null) return;
            foreach (var s in w.Ledger.Stages)
            {
                double removed = Math.Max(1, s.Removed);
                foreach (int k in Handed)
                {
                    double u = s.Unaccounted(k);
                    if (Math.Abs(u) > (k == ErosionLedger.Falls ? FallShare : LedgerShare) * removed) e.Add($"erosion {s.Name}: {ErosionLedger.Names[k]} leaves {u / 1e6:F1} Mm3 unaccounted ({100 * u / removed:0.0###}% of {removed / 1e6:F0} Mm3 removed)");
                }
            }
        }

        public static void CheckWalls(WorldConfig c, RockMass rock, float[] h, CellBits sea, List<string> e, bool eroded = true)
        {
            int n = c.Size, walls = 0, at = -1, needles = 0, tip = -1;
            float most = 0, tallest = 0, needle = NeedleCells * c.CellMeters;
            float Level(int j) => sea[j] ? 0 : h[j];
            if (eroded && !Blocks.Clusters(c.CellMeters))
            {
                var water = sea.Dense();
                var rows = new (int Count, float Most, int At)[n];
                Workers.For(0, n, y =>
                {
                    int count = 0, worst = -1;
                    float far = 0;
                    for (int i = y * n; i < y * n + n; i++)
                    {
                        if (water[i] || !BlockFailure.TooTall(c, rock, water, h, i, out float fall)) continue;
                        count++;
                        if (fall > far) { far = fall; worst = i; }
                    }
                    rows[y] = (count, far, worst);
                });
                foreach (var row in rows)
                {
                    walls += row.Count;
                    if (row.Most > most) { most = row.Most; at = row.At; }
                }
            }
            for (int y = 1; y < n - 1; y++)
                for (int x = 1; x < n - 1; x++)
                {
                    int i = y * n + x;
                    if (sea[i]) continue;
                    float west = Level(i - 1), east = Level(i + 1), north = Level(i - n), south = Level(i + n);
                    float drop = h[i] - Math.Min(Math.Min(west, east), Math.Min(north, south));
                    if (drop <= needle) continue;
                    float rise = h[i] - Math.Max(Math.Max(Math.Max(west, east), Math.Max(north, south)), Math.Max(Math.Max(Level(i - n - 1), Level(i - n + 1)), Math.Max(Level(i + n - 1), Level(i + n + 1))));
                    if (rise <= needle) continue;
                    needles++;
                    if (rise > tallest) { tallest = rise; tip = i; }
                }
            if (walls > 0) e.Add($"{walls} land cells fall further to the next cell than their rock holds, the most {most:F0} m at cell {at}");
            if (needles > 0) e.Add($"{needles} land cells stand more than {NeedleCells} cell sizes above all eight neighbours, the most {tallest / c.CellMeters:F1} cell sizes ({tallest:F0} m) at cell {tip}");
        }
    }
}
