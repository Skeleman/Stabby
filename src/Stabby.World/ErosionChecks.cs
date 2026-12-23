using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class WorldChecks
    {
        public const float LedgerShare = 0.01f, FallShare = 1e-7f;
        static readonly int[] Handed = { ErosionLedger.River, ErosionLedger.SoftTrim, ErosionLedger.Carry, ErosionLedger.Breach, ErosionLedger.Falls, ErosionLedger.Exposure, ErosionLedger.Transport, ErosionLedger.Diffuse, ErosionLedger.Clamp, ErosionLedger.Regolith };

        static void CheckErosion(GeneratedWorld w, List<string> e)
        {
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
    }
}
