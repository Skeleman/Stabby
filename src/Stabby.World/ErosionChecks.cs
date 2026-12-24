using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class WorldChecks
    {
        public const float LedgerShare = 0.01f, FallShare = 1e-7f, WallM = 60f, WallCellM = 12f, WallShare = 1e-4f, NeedleCells = 3f;
        static readonly int[] Handed = { ErosionLedger.River, ErosionLedger.SoftTrim, ErosionLedger.Carry, ErosionLedger.Breach, ErosionLedger.Falls, ErosionLedger.Exposure, ErosionLedger.Transport, ErosionLedger.Diffuse, ErosionLedger.Clamp, ErosionLedger.Regolith };

        static void CheckErosion(GeneratedWorld w, List<string> e)
        {
            CheckWalls(w.Config, w.Height, w.Sea, e);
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

        public static void CheckWalls(WorldConfig c, float[] h, CellBits sea, List<string> e)
        {
            int n = c.Size, land = 0, walls = 0, at = -1, needles = 0, tip = -1;
            float most = 0, tallest = 0, needle = NeedleCells * c.CellMeters;
            bool fine = c.CellMeters <= WallCellM;
            float Level(int j) => sea[j] ? 0 : h[j];
            for (int y = 1; y < n - 1; y++)
                for (int x = 1; x < n - 1; x++)
                {
                    int i = y * n + x;
                    if (sea[i]) continue;
                    land++;
                    float west = Level(i - 1), east = Level(i + 1), north = Level(i - n), south = Level(i + n);
                    float drop = h[i] - Math.Min(Math.Min(west, east), Math.Min(north, south));
                    if (fine && drop > WallM)
                    {
                        walls++;
                        if (drop > most) { most = drop; at = i; }
                    }
                    if (drop <= needle) continue;
                    float rise = h[i] - Math.Max(Math.Max(Math.Max(west, east), Math.Max(north, south)), Math.Max(Math.Max(Level(i - n - 1), Level(i - n + 1)), Math.Max(Level(i + n - 1), Level(i + n + 1))));
                    if (rise <= needle) continue;
                    needles++;
                    if (rise > tallest) { tallest = rise; tip = i; }
                }
            if (fine && walls > WallShare * land) e.Add($"{walls} land cells fall more than {WallM} m to the next cell, the most {most:F0} m at cell {at}");
            if (needles > 0) e.Add($"{needles} land cells stand more than {NeedleCells} cell sizes above all eight neighbours, the most {tallest / c.CellMeters:F1} cell sizes ({tallest:F0} m) at cell {tip}");
        }
    }
}
