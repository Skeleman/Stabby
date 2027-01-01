using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float SeamM = 2f * (Walk.Radius + FeatureEdit.PadSteepM - EdgeSetM);
        const float SeamBedM = 2f * FeatureEdit.PadSteepM, SeamStepM = 0.5f * EdgeStepM, SeamTurn = 0.5f;
        const int SeamEnds = 12;

        List<FeatureEdit> SeamPlots(FeatureEdit[] pads, List<FeatureEdit> beds)
        {
            var all = beds.FindAll(e => e.Kind == FeatureEdit.Carve);
            int roads = all.Count, across = EditGrid.CellsAcross(worldM);
            foreach (var e in pads) if (e.Kind == FeatureEdit.Carve && e.HousePlot) all.Add(e);
            var seams = new List<FeatureEdit>();
            if (all.Count == 0) return seams;
            MetreBins.Build(all.Count, i => new MetreBox { X0 = all[i].MinX, Z0 = all[i].MinZ, X1 = all[i].MaxX, Z1 = all[i].MaxZ }, across, out var start, out var items);
            var seen = new HashSet<int>();
            for (int i = 0; i < all.Count; i++)
            {
                seen.Clear();
                foreach (int q in new BinIds(start, items, across, all[i].MinX - SeamM, all[i].MinZ - SeamM, all[i].MaxX + SeamM, all[i].MaxZ + SeamM))
                    if ((i >= roads ? q < roads || q > i : q > i && q < roads && Math.Min(all[i].W, all[q].W) > FeatureEdit.PadSteepM) && seen.Add(q))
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

        struct SeamAt
        {
            public float T, Gap, Low, High, Top;
            public bool Faces;
        }

        void Seam(PadSide s, FeatureEdit bed, FeatureEdit by, Func<float, float, bool> covered, List<FeatureEdit> into)
        {
            int n = Math.Max(1, (int)Math.Ceiling((s.Hi - s.Lo) / SeamStepM)), first = -1;
            var way = PadSide.Of(by, 0);
            bool falls = false, beds = bed.PadRoad && by.PadRoad;
            float step = (s.Hi - s.Lo) / n, least = 0f, wide = 0f, deep = 0f, from = 0f, to = 0f;
            float most = !beds || s.Side >= 2 && Math.Abs(s.Ox * way.Ox + s.Oz * way.Oz) < WallStraight && Math.Abs((s.X(s.Reach, 0f) - way.Cx) * way.Ox + (s.Z(s.Reach, 0f) - way.Cz) * way.Oz) <= WallJogM ? SeamM : SeamBedM;
            var row = new List<SeamAt>();
            for (int k = 0; k <= n; k++)
            {
                var at = Face(s.Lo + step * k);
                if (!beds && k > 0 && at.Faces != row[row.Count - 1].Faces)
                {
                    var (mouth, past) = at.Faces ? (at, row[row.Count - 1].T) : (row[row.Count - 1], at.T);
                    for (int h = 0; h < WallHalves; h++)
                    {
                        var mid = Face(0.5f * (mouth.T + past));
                        if (mid.Faces) mouth = mid;
                        else past = mid.T;
                    }
                    row.Add(mouth);
                }
                row.Add(at);
            }
            row.Add(default);
            for (int k = 0; k < row.Count; k++)
            {
                var at = row[k];
                bool wall = at.High - at.Low > EdgeRule.WorkM, split = at.Faces && first >= 0 && (wall != falls || wall && at.Top > at.Low && Math.Max(wide, at.Gap) - Math.Min(least, at.Gap) > LaneBenchEdgeM);
                if (first >= 0 && (!at.Faces || split) && row[k - 1].T - row[first].T > (beds ? 1.5f : 0.5f) * step && wide > EdgeRule.TinyM && deep > (beds ? EdgeRule.RockShowM : EdgeRule.TinyM))
                {
                    float off = s.Reach + 0.5f * wide, a = row[first].T, b = row[k - 1].T;
                    int seg = by.PadRoad ? (int)by.P - 1 : RoadBy(s.X(off, 0.5f * (a + b)), s.Z(off, 0.5f * (a + b)));
                    if (seg >= 0) into.Add(new FeatureEdit { Ax = s.X(off, a), Az = s.Z(off, a), Bx = s.X(off, b), Bz = s.Z(off, b), Ay = from, By = to, W = 0.5f * wide, T = BenchStartT, P = seg + 1, F = SeamEnds });
                }
                if (!at.Faces)
                {
                    first = -1;
                    continue;
                }
                if (split) (first, falls, from, least, wide, deep) = (k - 1, wall, SeamLevel(row[k - 1], wall), row[k - 1].Gap, row[k - 1].Gap, 0f);
                else if (first < 0) (first, falls, from, least, wide, deep) = (k, wall, SeamLevel(at, wall), at.Gap, at.Gap, 0f);
                to = SeamLevel(at, wall);
                (least, wide, deep) = (Math.Min(least, at.Gap), Math.Max(wide, at.Gap), Math.Max(deep, to - GroundAt(s.X(s.Reach + 0.5f * at.Gap, at.T), s.Z(s.Reach + 0.5f * at.Gap, at.T))));
            }

            SeamAt Face(float t)
            {
                float x = s.X(s.Reach, t), z = s.Z(s.Reach, t), gap = by.PadGap(x, z, out float top), line = s.Line(bed, t);
                var at = new SeamAt { T = t, Gap = gap, Low = Math.Min(top, line), High = Math.Max(top, line), Top = top };
                at.Faces = gap > PadRoundM && gap <= most && by.PadGap(s.X(s.Reach + gap, t), s.Z(s.Reach + gap, t), out _) <= Math.Min(SeamTurn * gap, FeatureEdit.PadSteepM) && (beds ? at.High - at.Low <= (gap > SeamBedM ? WallPlainM : EdgeRule.WorkM) : !covered(t, gap));
                return at;
            }
        }

        static float SeamLevel(in SeamAt at, bool wall) => wall ? at.Low : Math.Min(at.High, at.Low + EdgeRule.RockShowM);
    }
}
