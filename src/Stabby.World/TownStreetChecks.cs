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

        public static List<string> PlotFaults(TownStreetPlan p, TownPlotPlan plots, ObjectField field, int least, int most)
        {
            var faults = new List<string>();
            var index = new StreetIndex(p);
            var q = plots.Plots;
            for (int i = 0; i < q.Length; i++)
            {
                if (index.Gap(q[i].X, q[i].Z, 0.5f * plots.LaneWidthM + TownPlots.FrontGapM + TownPlots.StreetClearM, out _, out _) == float.MaxValue) Add(faults, $"plot {i} at {Text(q[i].X)}, {Text(q[i].Z)} fronts no street");
                if (q[i].Building < 0 != (q[i].Reason != TownPlot.Built)) Add(faults, $"plot {i} holds a building and a reason to be empty");
                if (q[i].Building < 0) continue;
                TownPlots.Ground(p, q[i].Bx, q[i].Bz, q[i].Br, out bool wet, out bool cliff);
                if (wet) Add(faults, $"building on plot {i} at {Text(q[i].Bx)}, {Text(q[i].Bz)} stands on water");
                if (cliff) Add(faults, $"building on plot {i} at {Text(q[i].Bx)}, {Text(q[i].Bz)} stands on a cliff");
                if (q[i].Pad < 0 ? !q[i].Level : plots.Pads[q[i].Pad].H - FeatureEdit.PadSlackM > ObjectField.PadCapM + GradeSlack) Add(faults, $"building on plot {i} at {Text(q[i].Bx)}, {Text(q[i].Bz)} has no pad levelled within {Text(ObjectField.PadCapM)} m");
                float along = q[i].Along(q[i].Bx, q[i].Bz), into = q[i].Into(q[i].Bx, q[i].Bz);
                if (Math.Abs(along) > 0.5f * q[i].Frontage || into < 0f || into > q[i].Depth) Add(faults, $"building on plot {i} has its middle outside the plot");
                for (int k = 0; k < i; k++)
                {
                    if (q[k].Building < 0) continue;
                    if (field.EavesGap(plots.Buildings[q[k].Building], plots.Buildings[q[i].Building]) < 0f) Add(faults, $"buildings on plots {k} and {i} overlap");
                }
            }
            for (int i = 0; i < q.Length; i++)
                for (int k = 0; k < i; k++)
                {
                    if (q[k].Edge != q[i].Edge || q[k].Side != q[i].Side) { if (TownPlots.Overlap(q[k], q[i])) Add(faults, $"plots {k} (block {q[k].Quarter}.{q[k].Block}) and {i} (block {q[i].Quarter}.{q[i].Block}) overlap at {Text(q[i].X)}, {Text(q[i].Z)}"); }
                    else if (Math.Min(q[k].At + q[k].Frontage, q[i].At + q[i].Frontage) - Math.Max(q[k].At, q[i].At) > TownPlots.OverlapSlackM) Add(faults, $"plots {k} and {i} share frontage on edge {q[i].Edge}");
                }
            var stood = new List<int>();
            for (int i = 0; i < q.Length; i++) if (q[i].Building >= 0) stood.Add(i);
            foreach (int i in stood)
            {
                var o = plots.Buildings[q[i].Building];
                ObjectField.Rotate(o, 0f, 0f, 1f, out float fx, out _, out float fz);
                if (fx * q[i].Nx + fz * q[i].Nz > -0.7f) Add(faults, $"building on plot {i} at {Text(q[i].Bx)}, {Text(q[i].Bz)} turns its front from the street");
                int next = TownPlots.Beside(q, stood, i);
                if (next >= 0 && plots.Buildings[q[next].Building].Def == o.Def && plots.Buildings[q[next].Building].Variant == o.Variant) Add(faults, $"the same house stands on plots {i} and {next}, side by side");
            }
            if (plots.Buildings.Count < least || plots.Buildings.Count > most) Add(faults, $"{plots.Buildings.Count} buildings, outside {least} to {most}");
            return faults;
        }

        static void Add(List<string> faults, string text)
        {
            if (faults.Count < MaxFaults) faults.Add(text);
        }

        static string Text(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);

        internal static int Root(int[] up, int i)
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
                    if (i == b || p.SegClass[i] != StreetClass.Stair) continue;
                    float g = TownStreets.WindowGrade(detail, p, a, b, i), cap = TownStreets.GradeCap(StreetClass.Stair);
                    if (g > cap + GradeSlack) Add(faults, "street " + s + " " + p.SegClass[i] + " grade " + Text(g) + " over " + Text(cap));
                }
                if (b <= a) continue;
                float[] at = TownStreets.Arc(p, a, b), raw = TownStreets.Bed(detail, p, a, at, out float step), top = new float[raw.Length];
                int n = raw.Length - 1;
                bool[] want = new bool[n], bad = new bool[n];
                for (int tier = 0; tier < 2; tier++)
                {
                    for (int k = 0; k < n; k++)
                    {
                        var c = p.SegClass[a + TownStreets.SegmentAt(at, (k + 0.5f) * step)];
                        want[k] = tier == 1 ? c == StreetClass.Lane : c != StreetClass.Lane && c != StreetClass.Stair && c != StreetClass.Bridge;
                    }
                    if (!TownStreets.Fit(raw, want, top, bad, tier == 1, step)) continue;
                    for (int k = 0; k < n; k++)
                        if (bad[k]) Add(faults, "street " + s + (tier == 1 ? " lane" : " road") + " bed at " + Text(k * step) + " m cannot be levelled");
                }
            }
        }

        static void Depths(TownStreetPlan p, List<string> faults)
        {
            var index = new StreetIndex(p);
            for (int c = 0; c < p.RasterCells && faults.Count < MaxFaults; c++)
            {
                if (p.Block[c] < 0) continue;
                int q = p.Quarter[c];
                if (q < 0)
                {
                    Add(faults, "block cell " + c + " outside a quarter");
                    continue;
                }
                float cap = p.DepthCap(c) + DepthSlackM, best = index.Near(c, q, cap, 0f, null);
                if (best > cap) Add(faults, "quarter " + q + " block " + p.Block[c] + " cell " + c + " is " + Text(best) + " m from a street, cap " + Text(cap - DepthSlackM));
            }
        }
    }

    internal sealed class StreetIndex
    {
        readonly TownStreetPlan p;
        readonly float[] points;
        readonly int step;
        readonly int[] head;
        readonly List<(int seg, int next)> hung = new List<(int seg, int next)>();
        readonly short[] own;
        float longest;

        public StreetIndex(TownStreetPlan p) : this(p, p.Points, 2)
        {
            for (int s = 0; s < p.Streets; s++)
                for (int i = p.StreetStart[s]; i < p.StreetStart[s + 1] - 1; i++)
                {
                    own[i] = p.StreetQuarter[s];
                    Hang(i, 1);
                }
        }

        public StreetIndex(TownStreetPlan p, float[] lanes) : this(p, lanes, 4)
        {
            for (int i = 0; i < own.Length; i++) Hang(i, (int)Math.Ceiling(LengthM(i) / p.CellM));
        }

        StreetIndex(TownStreetPlan p, float[] points, int step)
        {
            this.p = p;
            this.points = points;
            this.step = step;
            head = new int[p.RasterCells];
            own = new short[points.Length / step];
            for (int c = 0; c < head.Length; c++) head[c] = -1;
        }

        float LengthM(int i)
        {
            float dx = points[step * i + 2] - points[step * i], dz = points[step * i + 3] - points[step * i + 1];
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        void Hang(int i, int parts)
        {
            longest = Math.Max(longest, LengthM(i) / parts);
            for (int k = 0; k < parts; k++)
            {
                float t = (k + 0.5f) / parts;
                int at = step * i, c = p.CellAt(points[at] + (points[at + 2] - points[at]) * t, points[at + 1] + (points[at + 3] - points[at + 1]) * t);
                if (c < 0) continue;
                hung.Add((i, head[c]));
                head[c] = hung.Count - 1;
            }
        }

        float Distance(int i, float x, float z) => Distance(i, x, z, out _, out _);

        float Distance(int i, float x, float z, out float qx, out float qz)
        {
            float ax = points[step * i], az = points[step * i + 1], bx = points[step * i + 2] - ax, bz = points[step * i + 3] - az, l2 = bx * bx + bz * bz;
            float at = l2 > 0f ? Math.Max(0f, Math.Min(1f, ((x - ax) * bx + (z - az) * bz) / l2)) : 0f, dx = ax + bx * at - x, dz = az + bz * at - z;
            qx = ax + bx * at; qz = az + bz * at;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        public float Gap(float x, float z, float reachM, out float qx, out float qz)
        {
            qx = x; qz = z;
            int side = p.Side, ci = (int)Math.Floor((x - p.OriginX) / p.CellM), cj = (int)Math.Floor((z - p.OriginZ) / p.CellM), reach = (int)Math.Ceiling((reachM + longest * 0.5f) / p.CellM) + 1;
            float best = float.MaxValue;
            for (int ring = 0; ring <= reach && best > (ring - 1) * p.CellM - 0.5f * longest; ring++)
                for (int j = Math.Max(0, cj - ring); j <= Math.Min(side - 1, cj + ring); j++)
                    for (int i = ci - ring; i <= ci + ring; i += Math.Abs(j - cj) == ring ? 1 : 2 * ring)
                    {
                        if (i < 0 || i >= side) continue;
                        for (int h = head[j * side + i]; h >= 0; h = hung[h].next)
                        {
                            float at = Distance(hung[h].seg, x, z, out float px, out float pz);
                            if (at > reachM || !(at < best)) continue;
                            best = at; qx = px; qz = pz;
                        }
                    }
            return best;
        }

        public float Near(int c, int q, float cap, float frontM, bool[] served)
        {
            int side = p.Side, ci = c % side, cj = c / side, nearest = -1;
            float x = p.OriginX + (ci + 0.5f) * p.CellM, z = p.OriginZ + (cj + 0.5f) * p.CellM, best = float.PositiveInfinity;
            int reach = (int)Math.Ceiling((cap + longest * 0.5f) / p.CellM) + 1;
            bool all = served != null;
            for (int j = Math.Max(0, cj - reach); j <= Math.Min(side - 1, cj + reach) && (all || best > cap); j++)
                for (int i = Math.Max(0, ci - reach); i <= Math.Min(side - 1, ci + reach) && (all || best > cap); i++)
                    for (int h = head[j * side + i]; h >= 0 && (all || best > cap); h = hung[h].next)
                    {
                        int k = hung[h].seg;
                        if (own[k] != -1 && own[k] != q) continue;
                        float at = Distance(k, x, z);
                        if (all && at <= frontM) served[k] = true;
                        if (!(at < best)) continue;
                        best = at; nearest = k;
                    }
            if (all && nearest >= 0) served[nearest] = true;
            return best;
        }
    }
}
