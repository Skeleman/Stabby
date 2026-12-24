using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class WorldChecks
    {
        public const float CliffJoinM = 0.01f;

        public static void CheckCliffs(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, ObjectField field, List<string> e)
        {
            if (detail == null) return;
            float cm = w.Config.CellMeters;
            int n = w.Config.Size;
            var groups = new List<List<FeatureEdit>>();
            foreach (var c in edits)
            {
                if (c.Shape != FeatureEdit.Cliff) continue;
                if (groups.Count == 0 || groups[groups.Count - 1][0].S != c.S) groups.Add(new List<FeatureEdit>());
                groups[groups.Count - 1].Add(c);
            }
            foreach (var g in groups)
            {
                var adds = new List<FeatureEdit>();
                var carves = new List<FeatureEdit>();
                foreach (var c in g)
                {
                    if (c.Kind == FeatureEdit.Add && carves.Count > 0) { e.Add($"cliff at {c.Ax:F0},{c.Az:F0} adds rock after its group carves"); return; }
                    (c.Kind == FeatureEdit.Add ? adds : carves).Add(c);
                }
                if (adds.Count != carves.Count) { e.Add($"cliff at {g[0].Ax:F0},{g[0].Az:F0} has {adds.Count} add and {carves.Count} carve segments"); return; }
                for (int k = 0; k < adds.Count; k++)
                {
                    FeatureEdit c = adds[k], h = carves[k];
                    string at = $"cliff at {c.Ax:F0},{c.Az:F0}";
                    if (c.Ax != h.Ax || c.Ay != h.Ay || c.Az != h.Az || c.Bx != h.Bx || c.By != h.By || c.Bz != h.Bz || c.R != h.R || c.W != h.W || c.H != h.H || c.P != h.P || c.T != h.T || c.D != h.D || c.F != h.F || c.N != h.N || c.Above != h.Above)
                    { e.Add(at + " add and carve halves differ"); return; }
                    if (!(c.W > 0f) || Math.Abs(c.N) > 1f) { e.Add(at + " has no width"); return; }
                    if (Math.Abs(c.D) > FeatureEdit.CliffMaxMitre + 1e-3f || Math.Abs(c.F) > FeatureEdit.CliffMaxMitre + 1e-3f) { e.Add($"{at} turns too sharply for its joints ({c.D:F2}, {c.F:F2})"); return; }
                    if (Math.Min(c.Ay, c.By) < Math.Max(c.P, c.T) - Math.Abs(c.Ay - c.By) - Math.Abs(c.P - c.T)) { e.Add($"{at} rim {Math.Min(c.Ay, c.By):F1} m lies under its foot {Math.Max(c.P, c.T):F1} m"); return; }
                    int i0 = Math.Max(0, (int)Math.Floor(c.MinX / cm)), i1 = Math.Min(n - 1, (int)Math.Ceiling(c.MaxX / cm));
                    int j0 = Math.Max(0, (int)Math.Floor(c.MinZ / cm)), j1 = Math.Min(n - 1, (int)Math.Ceiling(c.MaxZ / cm));
                    for (int j = j0; j <= j1; j++)
                        for (int i = i0; i <= i1; i++)
                            if (c.CliffFrame(i * cm, j * cm, out _, out _, out _) && Wet(w, c, j * n + i)) { e.Add(at + " stands in water"); return; }
                    for (int end = 0; end < 2; end++)
                    {
                        float x = end == 0 ? c.Ax : c.Bx, z = end == 0 ? c.Az : c.Bz, wd = end == 0 ? c.CliffWidthA : c.CliffWidthB, rim = end == 0 ? c.Ay : c.By, foot = end == 0 ? c.P : c.T;
                        if (wd <= CliffJoinM) continue;
                        bool joined = false;
                        for (int m = 0; m < adds.Count && !joined; m++)
                        {
                            if (m == k) continue;
                            var o = adds[m];
                            float ox = end == 0 ? o.Bx : o.Ax, oz = end == 0 ? o.Bz : o.Az, ow = end == 0 ? o.CliffWidthB : o.CliffWidthA, orim = end == 0 ? o.By : o.Ay, ofoot = end == 0 ? o.T : o.P;
                            joined = Math.Abs(ox - x) <= CliffJoinM && Math.Abs(oz - z) <= CliffJoinM && Math.Abs(ow - wd) <= CliffJoinM && Math.Abs(orim - rim) <= CliffJoinM && Math.Abs(ofoot - foot) <= CliffJoinM;
                        }
                        if (!joined) { e.Add($"{at} ends open at {x:F0},{z:F0}, {wd:F1} m wide"); return; }
                    }
                    for (int m = 1; m < 4; m++)
                        for (int side = -1; side <= 1; side += 2)
                        {
                            c.CliffPoint(0.25f * m, side, out float x, out float z);
                            float y = detail.Sample(x, z);
                            if (CliffMoves(c, h, x, y - 1f, z, 1f) || CliffMoves(c, h, x, y + 1f, z, -1f)) { e.Add($"{at} moves the ground outside its footprint at {x:F0},{z:F0}"); return; }
                        }
                    if (field != null)
                        for (int m = 0; m <= 4; m++)
                            for (int side = -1; side <= 1; side++)
                            {
                                c.CliffPoint(0.25f * m, FeatureEdit.CliffRimShare * side, out float x, out float z);
                                float r = 0.5f * FeatureEdit.CliffRimShare * c.W;
                                if (field.OnRoad(x, z, r) || field.InTownGround(x, z, r, false)) { e.Add($"{at} crosses a road or town at {x:F0},{z:F0}"); return; }
                            }
                }
            }
        }

        static bool Wet(GeneratedWorld w, FeatureEdit c, int i) => !Features.Dry(w, i) && !(w.Sea[i] && Math.Min(c.P, c.T) < WaterQuery.SeaLevel);

        public static bool CliffMoves(FeatureEdit add, FeatureEdit carve, float x, float y, float z, float d)
        {
            float after = carve.Apply(add.Apply(d, x, y, z), x, y, z);
            return after > 0f != d > 0f;
        }
    }
}
