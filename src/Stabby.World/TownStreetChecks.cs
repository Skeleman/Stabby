using System;
using System.Collections.Generic;
using System.Globalization;

namespace Stabby.World
{
    public static class TownStreetChecks
    {
        public const int MaxFaults = 24;
        public const float DepthSlackM = 0.5f, GradeSlack = 0.001f;

        public static List<string> Faults(TownStreetPlan p, TerrainDetail detail)
        {
            var faults = new List<string>();
            Connected(p, faults);
            Streets(p, detail, faults);
            Depths(p, faults);
            return faults;
        }

        static void Add(List<string> faults, string text)
        {
            if (faults.Count < MaxFaults) faults.Add(text);
        }

        static string Text(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);

        static int Root(int[] up, int i)
        {
            while (up[i] != i)
            {
                up[i] = up[up[i]];
                i = up[i];
            }
            return i;
        }

        static void Connected(TownStreetPlan p, List<string> faults)
        {
            int nodes = p.Nodes.Length / 2, parts = nodes;
            if (nodes == 0)
            {
                Add(faults, "no streets");
                return;
            }
            var up = new int[nodes];
            for (int i = 0; i < nodes; i++) up[i] = i;
            foreach (var e in p.Edges)
            {
                int a = Root(up, e.A), b = Root(up, e.B);
                if (a == b) continue;
                up[a] = b;
                parts--;
            }
            if (parts > 1) Add(faults, "street graph has " + parts + " parts");
        }

        static void Streets(TownStreetPlan p, TerrainDetail detail, List<string> faults)
        {
            for (int s = 0; s < p.Streets; s++)
            {
                int a = p.StreetStart[s], b = p.StreetStart[s + 1] - 1;
                for (int i = a; i <= b; i++)
                {
                    byte kind = p.KindAt(i);
                    if (kind != TownStreetPlan.Land && kind != TownStreetPlan.Ford) Add(faults, "street " + s + " point " + (i - a) + " on ground kind " + kind);
                    if (i == b) break;
                    float g = TownStreets.WindowGrade(detail, p, a, b, i), cap = TownStreets.GradeCap(p.SegClass[i]);
                    if (g > cap + GradeSlack) Add(faults, "street " + s + " " + p.SegClass[i] + " grade " + Text(g) + " over " + Text(cap));
                }
            }
        }

        static float Distance(TownStreetPlan p, int i, float x, float z)
        {
            float ax = p.Points[2 * i], az = p.Points[2 * i + 1], bx = p.Points[2 * i + 2] - ax, bz = p.Points[2 * i + 3] - az, l2 = bx * bx + bz * bz;
            float at = l2 > 0f ? Math.Max(0f, Math.Min(1f, ((x - ax) * bx + (z - az) * bz) / l2)) : 0f, dx = ax + bx * at - x, dz = az + bz * at - z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        static void Depths(TownStreetPlan p, List<string> faults)
        {
            int n = p.RasterCells, side = p.Side;
            var head = new int[n];
            var next = new int[p.Points.Length / 2];
            var own = new short[p.Points.Length / 2];
            float longest = 0f;
            for (int c = 0; c < n; c++) head[c] = -1;
            for (int s = 0; s < p.Streets; s++)
                for (int i = p.StreetStart[s]; i < p.StreetStart[s + 1] - 1; i++)
                {
                    own[i] = p.StreetQuarter[s];
                    longest = Math.Max(longest, p.SegmentM(i));
                    int c = p.CellAt((p.Points[2 * i] + p.Points[2 * i + 2]) * 0.5f, (p.Points[2 * i + 1] + p.Points[2 * i + 3]) * 0.5f);
                    if (c < 0) continue;
                    next[i] = head[c];
                    head[c] = i;
                }
            for (int c = 0; c < n && faults.Count < MaxFaults; c++)
            {
                if (p.Block[c] < 0) continue;
                int q = p.Quarter[c], ci = c % side, cj = c / side;
                if (q < 0)
                {
                    Add(faults, "block cell " + c + " outside a quarter");
                    continue;
                }
                float cap = p.QuarterDepth[q] + DepthSlackM, x = p.OriginX + (ci + 0.5f) * p.CellM, z = p.OriginZ + (cj + 0.5f) * p.CellM, best = float.PositiveInfinity;
                int reach = (int)Math.Ceiling((cap + longest * 0.5f) / p.CellM) + 1;
                for (int j = Math.Max(0, cj - reach); j <= Math.Min(side - 1, cj + reach) && best > cap; j++)
                    for (int i = Math.Max(0, ci - reach); i <= Math.Min(side - 1, ci + reach) && best > cap; i++)
                        for (int k = head[j * side + i]; k >= 0 && best > cap; k = next[k])
                        {
                            if (own[k] != -1 && own[k] != q) continue;
                            best = Math.Min(best, Distance(p, k, x, z));
                        }
                if (best > cap) Add(faults, "quarter " + q + " block " + p.Block[c] + " cell " + c + " is " + Text(best) + " m from a street, cap " + Text(p.QuarterDepth[q]));
            }
        }
    }
}
