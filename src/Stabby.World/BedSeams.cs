using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float SeamM = 2f * (Walk.Radius + FeatureEdit.PadSteepM - EdgeSetM);
        const float SeamStepM = 0.5f * EdgeStepM, SeamTurn = 0.71f;
        const int SeamEnds = 12;

        List<FeatureEdit> SeamPlots(FeatureEdit[] pads, List<FeatureEdit> beds, out int between)
        {
            var all = beds.FindAll(e => e.Kind == FeatureEdit.Carve);
            int roads = all.Count, across = EditGrid.CellsAcross(worldM);
            foreach (var e in pads) if (e.Kind == FeatureEdit.Carve && e.HousePlot) all.Add(e);
            var seams = new List<FeatureEdit>();
            between = 0;
            if (all.Count == 0) return seams;
            MetreBins.Build(all.Count, i => new MetreBox { X0 = all[i].MinX, Z0 = all[i].MinZ, X1 = all[i].MaxX, Z1 = all[i].MaxZ }, across, out var start, out var items);
            var seen = new HashSet<int>();
            for (int i = 0; i < all.Count; i++)
            {
                if (i == roads) between = seams.Count;
                seen.Clear();
                foreach (int q in new BinIds(start, items, across, all[i].MinX - SeamM, all[i].MinZ - SeamM, all[i].MaxX + SeamM, all[i].MaxZ + SeamM))
                    if ((i >= roads && q < roads || q > i && q < roads == i < roads && !all[i].PadSeam && !all[q].PadSeam) && seen.Add(q))
                    {
                        int one = i, two = q;
                        for (int side = 0; side < 4; side++)
                        {
                            var s = PadSide.Of(all[i], side);
                            bool Covered(float t, float gap)
                            {
                                float x = s.X(s.Reach, t), z = s.Z(s.Reach, t), fx = s.X(s.Reach + gap, t), fz = s.Z(s.Reach + gap, t);
                                foreach (int c in new BinIds(start, items, across, Math.Min(x, fx), Math.Min(z, fz), Math.Max(x, fx), Math.Max(z, fz)))
                                    if (c != one && c != two && (all[c].PadGap(0.5f * (x + fx), 0.5f * (z + fz), out _) <= 0f || all[c].PadGap(fx, fz, out _) <= 0f && all[c].PadGap(x, z, out _) < gap)) return true;
                                return false;
                            }
                            Seam(s, all[i], all[q], Covered, seams);
                        }
                    }
            }
            if (roads == all.Count) between = seams.Count;
            return seams;
        }

        int RoadBy(float x, float z)
        {
            int best = -1;
            float least = float.MaxValue;
            foreach (int k in RoadsNear(x, z, RoadSideReachM))
            {
                float d = SegDist(Roads()[k], x, z);
                if (d < least) (least, best) = (d, k);
            }
            return best;
        }

        void Seam(in PadSide s, in FeatureEdit bed, in FeatureEdit by, Func<float, float, bool> covered, List<FeatureEdit> into)
        {
            int n = Math.Max(1, (int)Math.Ceiling((s.Hi - s.Lo) / SeamStepM)), start = -1, first = -1;
            float step = (s.Hi - s.Lo) / n, least = 0f, wide = 0f, deep = 0f, from = 0f, to = 0f, lastGap = 0f, lastLow = 0f, lastHigh = 0f;
            bool falls = false;
            for (int k = 0; k <= n + 1; k++)
            {
                float t = s.Lo + step * k, x = s.X(s.Reach, t), z = s.Z(s.Reach, t), gap = k > n ? float.MaxValue : by.PadGap(x, z, out _), low = 0f, high = 0f, top = 0f;
                bool faces = gap > PadRoundM && gap <= SeamM && by.PadGap(s.X(s.Reach + gap, t), s.Z(s.Reach + gap, t), out _) <= SeamTurn * gap && !covered(t, gap);
                if (faces)
                {
                    by.PadGap(x, z, out top);
                    (low, high) = (Math.Min(top, s.Line(bed, t)), Math.Max(top, s.Line(bed, t)));
                }
                bool wall = high - low > EdgeRule.WorkM, split = faces && first >= 0 && (wall != falls || wall && top > low && Math.Max(wide, gap) - Math.Min(least, gap) > LaneBenchEdgeM);
                if (first >= 0 && (!faces || split) && k - 1 > first && (split || first > start || k - 2 > first) && wide > EdgeRule.TinyM && deep > EdgeRule.TinyM)
                {
                    float off = s.Reach + 0.5f * wide, a = s.Lo + step * first, b = s.Lo + step * (k - 1);
                    int seg = by.PadRoad ? (int)by.P - 1 : RoadBy(s.X(off, 0.5f * (a + b)), s.Z(off, 0.5f * (a + b)));
                    if (seg >= 0) into.Add(new FeatureEdit { Ax = s.X(off, a), Az = s.Z(off, a), Bx = s.X(off, b), Bz = s.Z(off, b), Ay = from, By = to, W = 0.5f * wide, T = BenchStartT, P = seg + 1, F = SeamEnds });
                }
                if (!faces)
                {
                    (start, first) = (-1, -1);
                    continue;
                }
                if (split) (first, falls, from, least, wide, deep) = (k - 1, wall, SeamLevel(lastLow, lastHigh, wall), lastGap, lastGap, 0f);
                else if (first < 0) (start, first, falls, from, least, wide, deep) = (k, k, wall, SeamLevel(low, high, wall), gap, gap, 0f);
                to = SeamLevel(low, high, wall);
                (least, wide, deep) = (Math.Min(least, gap), Math.Max(wide, gap), Math.Max(deep, to - GroundAt(s.X(s.Reach + 0.5f * gap, t), s.Z(s.Reach + 0.5f * gap, t))));
                (lastGap, lastLow, lastHigh) = (gap, low, high);
            }
        }

        static float SeamLevel(float low, float high, bool wall) => wall ? low : Math.Min(high, low + EdgeRule.RockShowM);
    }
}
