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
                        for (int side = 0; side < 4; side++) Seam(PadSide.Of(all[i], side), all[i], all[q], seams);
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

        void Seam(in PadSide s, in FeatureEdit bed, in FeatureEdit by, List<FeatureEdit> into)
        {
            int n = Math.Max(1, (int)Math.Ceiling((s.Hi - s.Lo) / SeamStepM)), first = -1;
            float step = (s.Hi - s.Lo) / n, wide = 0f, deep = 0f, from = 0f, to = 0f;
            for (int k = 0; k <= n + 1; k++)
            {
                float t = s.Lo + step * k, x = s.X(s.Reach, t), z = s.Z(s.Reach, t), gap = k > n ? float.MaxValue : by.PadGap(x, z, out _);
                bool faces = gap > PadRoundM && gap <= SeamM && by.PadGap(s.X(s.Reach + gap, t), s.Z(s.Reach + gap, t), out _) <= SeamTurn * gap;
                float level = 0f;
                if (faces)
                {
                    by.PadGap(x, z, out float top);
                    float low = Math.Min(top, s.Line(bed, t)), high = Math.Max(top, s.Line(bed, t));
                    level = high - low > EdgeRule.WorkM ? low : Math.Min(high, low + EdgeRule.RockShowM);
                }
                if (faces)
                {
                    if (first < 0) (first, from, wide, deep) = (k, level, 0f, 0f);
                    to = level;
                    wide = Math.Max(wide, gap);
                    deep = Math.Max(deep, level - GroundAt(s.X(s.Reach + 0.5f * gap, t), s.Z(s.Reach + 0.5f * gap, t)));
                    continue;
                }
                if (first >= 0 && k - 2 > first && wide > EdgeRule.TinyM && deep > EdgeRule.TinyM)
                {
                    float off = s.Reach + 0.5f * wide, a = s.Lo + step * first, b = s.Lo + step * (k - 1);
                    int seg = by.PadRoad ? (int)by.P - 1 : RoadBy(s.X(off, 0.5f * (a + b)), s.Z(off, 0.5f * (a + b)));
                    if (seg >= 0) into.Add(new FeatureEdit { Ax = s.X(off, a), Az = s.Z(off, a), Bx = s.X(off, b), Bz = s.Z(off, b), Ay = from, By = to, W = 0.5f * wide, T = BenchStartT, P = seg + 1, F = SeamEnds });
                }
                first = -1;
            }
        }
    }
}
