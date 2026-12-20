using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static class SeaStacks
    {
        public const float MinOffM = 20f, BeachM = 4f, ClearM = 250f, CheckClearM = 150f, SinkM = 4f;
        public const float MinD = 2.5f, MaxD = 12.5f, MinRise = 8f, MaxRise = 40f, StumpMaxRise = 4f, Slender = 3f, StumpGirth = 0.6f, Thin = 0.3f;
        public const float ArchOffM = 40f, ArchMinD = 10f, ArchMinP = 6.5f, ArchDeckM = 7f, ArchShare = 0.5f, ArchHole = 0.6f, ArchHoleVary = 0.12f, ArchLen = 1.4f;
        public const int MinStacks = 2;

        public static bool Beachy(GeneratedWorld w, int i)
        {
            if (w.Sea[i] || w.Height[i] >= BeachM) return false;
            int n = w.Config.Size, x = i % n, y = i / n;
            for (int k = 0; k < 8; k++)
            {
                int u = x + Grid.DX[k], v = y + Grid.DY[k];
                if (u >= 0 && v >= 0 && u < n && v < n && !w.Sea[v * n + u] && w.Height[v * n + u] >= 2f * BeachM) return false;
            }
            return true;
        }

        public static bool Clear(GeneratedWorld w, float x, float z, float reachM)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            int cx = (int)(x / cm), cz = (int)(z / cm), r = (int)Math.Ceiling(reachM / cm);
            for (int v = Math.Max(0, cz - r); v <= Math.Min(n - 1, cz + r); v++)
                for (int u = Math.Max(0, cx - r); u <= Math.Min(n - 1, cx + r); u++)
                {
                    int i = v * n + u;
                    if (w.Water.River(i) || w.Water.Lake(i) >= 0 || Beachy(w, i)) return false;
                }
            return true;
        }

        public static bool Offshore(GeneratedWorld w, float x, float z, float reachM)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            int r = (int)Math.Ceiling(reachM / cm), cx = (int)(x / cm), cz = (int)(z / cm);
            for (int v = cz - r; v <= cz + r; v++)
                for (int u = cx - r; u <= cx + r; u++)
                {
                    float dx = (u + 0.5f) * cm - x, dz = (v + 0.5f) * cm - z;
                    if (dx * dx + dz * dz > reachM * reachM) continue;
                    if (u < 0 || v < 0 || u >= n || v >= n || !w.Sea[v * n + u]) return false;
                }
            return true;
        }

        public static float ArchReach(FeatureEdit e)
        {
            float len = (float)Math.Sqrt((e.Bx - e.Ax) * (e.Bx - e.Ax) + (e.Bz - e.Az) * (e.Bz - e.Az));
            return 0.5f * len + e.D * (1f + FeatureEdit.StackLobe) + FeatureEdit.StackFootM + ArchOffM;
        }

        public static bool Wet(GeneratedWorld w, TerrainDetail detail, float x, float z, float reachM)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            for (int k = -1; k < 8; k++)
            {
                float px = (x + (k < 0 ? 0f : Grid.DX[k] * reachM * (Grid.DX[k] != 0 && Grid.DY[k] != 0 ? 0.7071f : 1f))) / cm;
                float pz = (z + (k < 0 ? 0f : Grid.DY[k] * reachM * (Grid.DX[k] != 0 && Grid.DY[k] != 0 ? 0.7071f : 1f))) / cm;
                int u = (int)px, v = (int)pz;
                if (u < 0 || v < 0 || u >= n || v >= n || !w.Sea[v * n + u] || detail.HeightAt(px, pz) >= -0.5f) return false;
            }
            return true;
        }

        public static void Place(GeneratedWorld w, TerrainDetail detail, List<FeatureEdit> list)
        {
            if (w.Water == null || w.Stands == null) return;
            var c = w.Config;
            foreach (var st in w.Stands)
            {
                float d0 = MinD + (MaxD - MinD) * st.Firm, cut = BlockFailure.StandCut(c, st), q = cut / BlockFailure.Holds(c, st.Width, st.Draw);
                if (q >= 2) continue;
                bool stump = q >= 1, hole = !stump && d0 >= ArchMinD && q >= ArchShare;
                float d = stump ? StumpGirth * d0 : d0 * (1 - Thin * q);
                float rise = stump ? Math.Max(1f, StumpMaxRise * (2 - q)) : Math.Min(Math.Min(st.Top, MaxRise), MinRise + Slender * d);
                if (rise <= 0) continue;
                float rag = stump ? 0.6f : 0.4f + (Math.Min(3f, 0.12f * rise) - 0.4f) * st.Draw, taper = stump ? 0.1f : Thin * Frac(7 * st.Draw);
                var e = new FeatureEdit { Kind = FeatureEdit.Add, Shape = FeatureEdit.SeaStack, D = d, R = FeatureEdit.StackReach(d), H = SinkM, F = rag, N = taper, S = Frac(13 * st.Draw), Ax = st.X, Az = st.Z, Bx = st.X, Bz = st.Z };
                if (hole)
                {
                    var a = e;
                    float half = ArchLen * d;
                    a.Ax = st.X - st.Ox * half; a.Az = st.Z - st.Oz * half; a.Bx = st.X + st.Ox * half; a.Bz = st.Z + st.Oz * half;
                    a.P = Math.Max(ArchMinP, (ArchHole + ArchHoleVary * st.Draw) * d);
                    a.T = 0.3f * a.P;
                    if (Offshore(w, st.X, st.Z, ArchReach(a)) && Site(w, detail, ref a, Math.Max(rise, a.T + 1.25f * a.P + ArchDeckM)) && a.Ay <= a.T - a.P - 1f && Fits(a, list, c.CellMeters))
                    {
                        list.Add(a);
                        continue;
                    }
                }
                if (Site(w, detail, ref e, rise) && Fits(e, list, c.CellMeters)) list.Add(e);
            }
        }

        static bool Fits(FeatureEdit e, List<FeatureEdit> list, float cm) => Features.Inside(e, cm) && !Features.Overlaps(e, list, 0);

        static float Frac(float v) => v - (float)Math.Floor(v);

        static bool Site(GeneratedWorld w, TerrainDetail detail, ref FeatureEdit e, float rise)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters, foot = e.D * (1f + FeatureEdit.StackLobe) + FeatureEdit.StackFootM;
            float len = (float)Math.Sqrt((e.Bx - e.Ax) * (e.Bx - e.Ax) + (e.Bz - e.Az) * (e.Bz - e.Az));
            float mx = 0.5f * (e.Ax + e.Bx), mz = 0.5f * (e.Az + e.Bz);
            int u = (int)(mx / cm), v = (int)(mz / cm);
            if (u < 0 || v < 0 || u >= n || v >= n) return false;
            if (!Wet(w, detail, mx, mz, 0.5f * len + foot + MinOffM)) return false;
            if (!Wet(w, detail, e.Ax, e.Az, foot) || !Wet(w, detail, e.Bx, e.Bz, foot) || !Clear(w, mx, mz, ClearM)) return false;
            float lo = float.MaxValue;
            for (int s = 0; s <= 2; s++)
            {
                float px = s == 0 ? e.Ax : s == 1 ? mx : e.Bx, pz = s == 0 ? e.Az : s == 1 ? mz : e.Bz;
                lo = Math.Min(lo, detail.HeightAt(px / cm, pz / cm));
                for (int k = 0; k < 8; k++) lo = Math.Min(lo, detail.HeightAt((px + Grid.DX[k] * foot) / cm, (pz + Grid.DY[k] * foot) / cm));
            }
            if (lo > -1f) return false;
            e.Ay = lo;
            e.By = rise;
            return true;
        }
    }
}
