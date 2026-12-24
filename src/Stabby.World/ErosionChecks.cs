using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class WorldChecks
    {
        public const float LedgerShare = 0.01f, FallShare = 1e-7f, WallM = 60f, WallCellM = 12f, WallShare = 1e-4f;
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
            if (c.CellMeters > WallCellM) return;
            int n = c.Size, land = 0, walls = 0, at = -1;
            float most = 0;
            float Level(int j) => sea[j] ? 0 : h[j];
            for (int y = 1; y < n - 1; y++)
                for (int x = 1; x < n - 1; x++)
                {
                    int i = y * n + x;
                    if (sea[i]) continue;
                    land++;
                    float drop = h[i] - Math.Min(Math.Min(Level(i - 1), Level(i + 1)), Math.Min(Level(i - n), Level(i + n)));
                    if (drop <= WallM) continue;
                    walls++;
                    if (drop > most) { most = drop; at = i; }
                }
            if (walls > WallShare * land) e.Add($"{walls} land cells fall more than {WallM} m to the next cell, the most {most:F0} m at cell {at}");
        }
    }
}
