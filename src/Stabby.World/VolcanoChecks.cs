using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class WorldChecks
    {
        public const int VolcanoFootDirs = 64;
        public const float VolcanoBiomeShare = 0.75f, VolcanoBuiltShare = 0.5f, VolcanoTownPadM = 200f;

        public static List<string> VolcanoFaults(GeneratedWorld w, ObjectField field)
        {
            var e = new List<string>();
            CheckVolcanoes(w, e);
            CheckVolcanoPools(w, field, e);
            return e;
        }

        static void CheckVolcanoes(GeneratedWorld w, List<string> e)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            var volcanic = Biomes.Mask(w, Biomes.Volcano);
            foreach (var v in w.Sketch.Volcanoes)
            {
                string at = $"volcano at {v.X:F0},{v.Z:F0}";
                bool big = Volcanoes.Big(v);
                if (big ? v.Ro < Volcanoes.BigMinRoM || v.Ro > Volcanoes.BigMaxRoM : v.Ro < Volcanoes.MinRoM) { e.Add(at + $" has base radius {v.Ro:F0} m"); continue; }
                if (v.H < (big ? Volcanoes.MinBigRiseM : Volcanoes.MinSmallRiseM)) e.Add(at + $" rises only {v.H:F0} m over its foot");
                if (!Climbable(w, v)) e.Add(at + " has no walkable flank");
                int cx = (int)Math.Round(v.X / cm), cz = (int)Math.Round(v.Z / cm), rr = (int)Math.Ceiling(v.Ro / cm), cells = 0, open = 0, built = 0, all = 0;
                bool river = false;
                for (int dz = -rr; dz <= rr; dz++)
                    for (int dx = -rr; dx <= rr; dx++)
                    {
                        int x = cx + dx, z = cz + dz;
                        float d = (dx * dx + dz * dz) * cm * cm;
                        if (x < 0 || z < 0 || x >= n || z >= n || d > v.Ro * v.Ro) continue;
                        int i = z * n + x;
                        all++;
                        if (Erupted(w, x, z)) built++;
                        if (Volcanoes.HasCrater(v) && w.Water != null && w.Water.River(i) && d <= v.Rc * v.Rc && w.Height[i] < v.RimLow - Volcanoes.TopPadM) river = true;
                        if (w.Biome == null || w.BiomeIds == null || w.Biome[i] < 0) continue;
                        cells++;
                        if (Biomes.In(volcanic, w.Biome[i])) open++;
                    }
                if (river) e.Add(at + " has a river in its crater");
                if (!big && cells > 0 && open < VolcanoBiomeShare * cells) e.Add(at + $" stands in {open}/{cells} dry open cells");
                if (built < VolcanoBuiltShare * all) e.Add(at + $" keeps lava or ash on only {built}/{all} cells");
                foreach (var l in w.Sketch.Landmarks)
                {
                    float dx = l.X * cm - v.X, dz = l.Y * cm - v.Z;
                    if (dx * dx + dz * dz < Volcanoes.LandmarkGapM * Volcanoes.LandmarkGapM) e.Add(at + " is too close to a landmark");
                }
            }
        }

        static bool Erupted(GeneratedWorld w, int x, int z)
        {
            if (w.Erupted != null)
                foreach (var e in w.Erupted)
                    if (e.Inside(x, z) && e.Start[(z - e.Y0) * e.W + x - e.X0 + 1] > e.Start[(z - e.Y0) * e.W + x - e.X0]) return true;
            return false;
        }

        static bool Climbable(GeneratedWorld w, VolcanoSketch v)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters, rise = Underground.FloorSlope * cm;
            int cx = (int)Math.Round(v.X / cm), cz = (int)Math.Round(v.Z / cm), reach = (int)Math.Ceiling(v.Ro / cm);
            float goal = v.Rc / cm + 1f;
            var seen = new HashSet<int>();
            var open = new Queue<int>();
            for (int k = 0; k < VolcanoFootDirs; k++)
            {
                Volcanoes.Ring(k, VolcanoFootDirs, out float ux, out float uz);
                int x = (int)Math.Round((v.X + ux * v.Ro) / cm), z = (int)Math.Round((v.Z + uz * v.Ro) / cm);
                if (x > 0 && z > 0 && x < n - 1 && z < n - 1 && !w.Sea[z * n + x] && seen.Add(z * n + x)) open.Enqueue(z * n + x);
            }
            while (open.Count > 0)
            {
                int i = open.Dequeue(), x = i % n, z = i / n;
                if ((x - cx) * (x - cx) + (z - cz) * (z - cz) <= goal * goal) return true;
                for (int k = 0; k < 8; k++)
                {
                    int ax = x + Grid.DX[k], az = z + Grid.DY[k], a = az * n + ax;
                    if ((ax - cx) * (ax - cx) + (az - cz) * (az - cz) > (reach + 1) * (reach + 1) || ax < 1 || az < 1 || ax >= n - 1 || az >= n - 1 || seen.Contains(a)) continue;
                    if (Math.Abs(w.Height[a] - w.Height[i]) > rise * Grid.Dist[k]) continue;
                    seen.Add(a);
                    open.Enqueue(a);
                }
            }
            return false;
        }

        static void CheckVolcanoPools(GeneratedWorld w, ObjectField field, List<string> e)
        {
            if (w.Sketch == null || w.Sketch.Volcanoes.Count == 0) return;
            var pools = field.VolcanoPools();
            int n = w.Config.Size, lava = w.Materials == null ? 0 : Math.Max(0, w.Materials.Liquid("lava"));
            float cm = w.Config.CellMeters;
            var towns = field.TownPlans();
            var roads = field.Roads();
            foreach (var v in w.Sketch.Volcanoes)
            {
                string at = $"volcano at {v.X:F0},{v.Z:F0}";
                foreach (var t in towns)
                    if ((t.X - v.X) * (t.X - v.X) + (t.Z - v.Z) * (t.Z - v.Z) < (t.Radius + v.Ro) * (t.Radius + v.Ro)) e.Add(at + " overlaps a town");
                foreach (var s in roads)
                    if (Volcanoes.SegmentGap(v.X, v.Z, s.X0, s.Z0, s.X1, s.Z1) < v.Rc + s.HalfWidth) e.Add(at + " has a road through its crater");
                LiquidPool p = null;
                foreach (var q in pools) if (field.VolcanoOf(q) == v) p = q;
                if (p == null) { if (Volcanoes.HasPool(w, v)) e.Add(at + " has no crater pool"); continue; }
                if ((p.Liquid == lava) != v.Active) e.Add(at + $" holds the wrong liquid for an {(v.Active ? "active" : "inactive")} cone");
                if (p.Level >= v.RimLow + Volcanoes.RimSlackM) e.Add(at + $" pool level {p.Level:F1} is not below its rim {v.RimLow:F1}");
                bool outside = false, touches = false;
                for (int j = 0; j < p.Nz && !outside; j++)
                    for (int i = 0; i < p.Nx; i++)
                    {
                        if (!p.Wet[j * p.Nx + i]) continue;
                        float x = p.NodeX(i), z = p.NodeZ(j);
                        if ((x - v.X) * (x - v.X) + (z - v.Z) * (z - v.Z) > v.Rc * v.Rc) { outside = true; break; }
                        if (!v.Active || touches) continue;
                        int ci = Math.Max(0, Math.Min(n - 1, (int)Math.Round(x / cm))), cj = Math.Max(0, Math.Min(n - 1, (int)Math.Round(z / cm)));
                        if (w.Water != null && w.Water.River(cj * n + ci)) touches = true;
                        foreach (var t in towns)
                            if ((t.X - x) * (t.X - x) + (t.Z - z) * (t.Z - z) < (t.Radius + VolcanoTownPadM) * (t.Radius + VolcanoTownPadM)) touches = true;
                    }
                if (outside) e.Add(at + " pool spills past its crater");
                if (touches) e.Add(at + " lava touches a river or a town");
            }
        }
    }
}
