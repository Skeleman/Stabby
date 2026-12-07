using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class WorldChecks
    {
        public const float CliffJoinM = 0.01f, TalusMinHeadM = 0.5f, TalusWalkShare = 0.5f, TalusSlackM = 0.5f;

        public static string TalusWalk(DetailGround ground, EditArray list, float px, float pz, float top, float bottom, float ux, float uz, float len, out float py)
        {
            py = Walk.Surface(ground, list, Features.LatticeStepM, px, pz, top, bottom);
            if (float.IsNaN(py) || float.IsNegativeInfinity(py)) return "has no talus at its toe";
            return TalusClimb(ground, list, ref px, ref py, ref pz, ux, uz, len);
        }

        public static string TalusClimb(DetailGround ground, EditArray list, ref float px, ref float py, ref float pz, float ux, float uz, float len)
        {
            int steps = (int)(len / WalkStride);
            float sx = ux * WalkStride, sz = uz * WalkStride, fall = Walk.FallSpeed * WalkStride / 6f;
            for (int t = 0; t < steps; t++)
            {
                float ox = px, oz = pz;
                Walk.Step(ground, list, Features.LatticeStepM, ref px, ref py, ref pz, sx, sz, fall);
                if (Math.Abs(px - ox - sx) > 1e-3f || Math.Abs(pz - oz - sz) > 1e-3f) return $"talus walker is stopped at {px:F1},{py:F1},{pz:F1}";
            }
            return null;
        }

        public static void CheckCliffs(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, ObjectField field, List<string> e)
        {
            if (detail == null) return;
            float cm = w.Config.CellMeters;
            int n = w.Config.Size;
            var ground = new DetailGround { Detail = detail };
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
                    if (c.Ax != h.Ax || c.Ay != h.Ay || c.Az != h.Az || c.Bx != h.Bx || c.By != h.By || c.Bz != h.Bz || c.R != h.R || c.W != h.W || c.H != h.H || c.P != h.P || c.T != h.T || c.D != h.D || c.F != h.F || c.N != h.N || c.ScreeA != h.ScreeA || c.ScreeB != h.ScreeB)
                    { e.Add(at + " add and carve halves differ"); return; }
                    if (!(c.W > 0f) || Math.Abs(c.N) > 1f) { e.Add(at + " has no width"); return; }
                    if (Math.Abs(c.D) > FeatureEdit.CliffMaxMitre + 1e-3f || Math.Abs(c.F) > FeatureEdit.CliffMaxMitre + 1e-3f) { e.Add($"{at} turns too sharply for its joints ({c.D:F2}, {c.F:F2})"); return; }
                    if (Math.Min(c.Ay, c.By) < Math.Max(c.P, c.T) - Math.Abs(c.Ay - c.By) - Math.Abs(c.P - c.T)) { e.Add($"{at} rim {Math.Min(c.Ay, c.By):F1} m lies under its foot {Math.Max(c.P, c.T):F1} m"); return; }
                    int i0 = Math.Max(0, (int)Math.Floor(c.MinX / cm)), i1 = Math.Min(n - 1, (int)Math.Ceiling(c.MaxX / cm));
                    int j0 = Math.Max(0, (int)Math.Floor(c.MinZ / cm)), j1 = Math.Min(n - 1, (int)Math.Ceiling(c.MaxZ / cm));
                    for (int j = j0; j <= j1; j++)
                        for (int i = i0; i <= i1; i++)
                            if (c.CliffFrame(i * cm, j * cm, out _, out _, out _) && !Features.Dry(w, j * n + i)) { e.Add(at + " stands in water"); return; }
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
                    string talus = CliffTalusFault(w, ground, c, h);
                    if (talus != null) { e.Add($"{at} {talus}"); return; }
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

        public static string CliffTalusFault(GeneratedWorld w, DetailGround ground, FeatureEdit c, FeatureEdit h)
        {
            float cm = w.Config.CellMeters;
            int n = w.Config.Size;
            var list = new EditArray { Items = new[] { c, h } };
            for (int m = 1; m < 4; m++)
            {
                float t = 0.25f * m, wd = c.CliffWidthA + (c.CliffWidthB - c.CliffWidthA) * t, head = c.CliffHead(t, wd), reach = Talus.Reach(head), foot = c.P + (c.T - c.P) * t;
                if (head < TalusMinHeadM) continue;
                float toe = c.CliffToe(t, wd);
                if (toe + reach > FeatureEdit.CliffRimShare * wd + 1e-3f) return $"talus reaches {toe + reach:F1} m, past its foot sample";
                c.CliffPoint(t, (toe + reach) / wd, out float tx, out float tz);
                c.CliffPoint(t, (toe + TalusWalkShare * reach) / wd, out float mx, out float mz);
                int ti = Math.Max(0, Math.Min(n - 1, (int)Math.Round(tx / cm))), tj = Math.Max(0, Math.Min(n - 1, (int)Math.Round(tz / cm)));
                if (!Features.Dry(w, tj * n + ti)) return $"talus toe lies in water at {tx:F0},{tz:F0}";
                float dx = mx - tx, dz = mz - tz, len = (float)Math.Sqrt(dx * dx + dz * dz);
                if (len <= WalkStride) continue;
                float py = Walk.Surface(ground, list, Features.LatticeStepM, tx, tz, foot + head + 2f, foot - 2f * head - 4f);
                if (float.IsNaN(py) || float.IsNegativeInfinity(py)) return $"has no ground at its talus toe {tx:F0},{tz:F0}";
                float want = foot + Talus.Rise(head, (1f - TalusWalkShare) * reach) - Talus.GullyShare * head - FeatureEdit.CliffSink(wd) - TalusSlackM;
                string stop = TalusClimb(ground, list, ref tx, ref py, ref tz, dx / len, dz / len, len);
                if (py < want) return $"talus is missing or blocked: walker reaches {py:F1} m of {want:F1} m{(stop != null ? ", " + stop : "")}";
            }
            return null;
        }

        public static bool CliffMoves(FeatureEdit add, FeatureEdit carve, float x, float y, float z, float d)
        {
            float after = carve.Apply(add.Apply(d, x, y, z), x, y, z);
            return after > 0f != d > 0f;
        }
    }
}
