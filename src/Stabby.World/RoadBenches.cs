using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float BenchNodeM = 8f, BenchBank = 1.5f, BenchFlat = 0.1f, BenchStepM = 1f, BenchBinM = 16f, BenchStartT = 0.25f;
        public const float RoadBenchCapM = 5f, TrailBenchCapM = 3.5f, RoadBenchEdgeM = 0.5f, TrailBenchEdgeM = 0.3f;
        const int BenchTilts = 3, RoadBenchSmooth = 3, TrailBenchSmooth = 1, BenchProfilePasses = 3;

        FeatureEdit[] benches;
        int[][] benchBins;
        int benchAcross;

        public FeatureEdit[] BenchEdits(FeatureEdit[] existing, FeatureEdit[] pads)
        {
            var segs = Roads();
            var others = new List<FeatureEdit>();
            foreach (var e in existing ?? Array.Empty<FeatureEdit>())
                if (e.Shape != FeatureEdit.Pad && e.Shape != FeatureEdit.Trail) others.Add(e);
            others.AddRange(pads ?? Array.Empty<FeatureEdit>());
            var near = others.ToArray();
            var into = new List<FeatureEdit>();
            for (int k = 0; k < segs.Length; k++)
                if (Steppable(segs[k])) Bench(segs[k], k, near, into);
            var result = into.ToArray();
            lock (roadLock) { benches = Array.FindAll(result, e => e.Kind == FeatureEdit.Carve); benchBins = null; }
            return result;
        }

        public static float BenchFit(in RoadSegment s) => Math.Min(WorldChecks.CliffSlope, (IsTrail(s) ? TrailBenchCapM : RoadBenchCapM) / BenchReach(s));

        public static float BenchReach(in RoadSegment s)
        {
            bool trail = IsTrail(s);
            float cap = trail ? TrailBenchCapM : RoadBenchCapM;
            return s.HalfWidth + (trail ? TrailBenchEdgeM : RoadBenchEdgeM) + (cap + FeatureEdit.PadSlackM) / BenchBank;
        }

        void Bench(in RoadSegment s, int k, FeatureEdit[] near, List<FeatureEdit> into)
        {
            bool trail = IsTrail(s);
            float dx = s.X1 - s.X0, dz = s.Z1 - s.Z0, len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len < BenchNodeM) return;
            int n = Math.Max(1, (int)Math.Round(len / BenchNodeM));
            float step = len / n, ux = dx / len, uz = dz / len, px = -uz, pz = ux;
            float wide = s.HalfWidth + (trail ? TrailBenchEdgeM : RoadBenchEdgeM), cap = trail ? TrailBenchCapM : RoadBenchCapM;
            float rise = (trail ? TrailGrade : RoadGrade) * step;
            int style = Math.Max(0, Math.Min(PadSpoilVariant - 1, StyleAt(0.5f * (s.X0 + s.X1), 0.5f * (s.Z0 + s.Z1))));
            var raw = new float[n + 1];
            for (int i = 0; i <= n; i++) raw[i] = GroundAt(detail, cm, s.X0 + ux * step * i, s.Z0 + uz * step * i);
            var want = new bool[n];
            for (int i = 0; i < n; i++)
            {
                for (int q = 0; q < BenchTilts && !want[i]; q++)
                {
                    float t = step * (i + (q + 0.5f) / BenchTilts), cx = s.X0 + ux * t, cz = s.Z0 + uz * t;
                    want[i] = Math.Abs(GroundAt(detail, cm, cx + px * wide, cz + pz * wide) - GroundAt(detail, cm, cx - px * wide, cz - pz * wide)) > BenchFlat * 2f * wide;
                }
            }
            float pad = BenchReach(s);
            float minX = Math.Min(s.X0, s.X1) - pad, maxX = Math.Max(s.X0, s.X1) + pad, minZ = Math.Min(s.Z0, s.Z1) - pad, maxZ = Math.Max(s.Z0, s.Z1) + pad;
            near = Array.FindAll(near, e => e.MinX < maxX && e.MaxX > minX && e.MinZ < maxZ && e.MaxZ > minZ);
            var top = new float[n + 1];
            var fit = new List<FeatureEdit>();
            for (bool dropped = true; dropped;)
            {
                dropped = false;
                fit.Clear();
                Profile(raw, want, top, trail ? TrailBenchSmooth : RoadBenchSmooth, rise);
                for (int i = 0; i < n; i++)
                {
                    if (!want[i]) continue;
                    var plot = new FeatureEdit
                    {
                        Ax = s.X0 + ux * step * i, Az = s.Z0 + uz * step * i, Bx = s.X0 + ux * step * (i + 1), Bz = s.Z0 + uz * step * (i + 1),
                        Ay = top[i], By = top[i + 1], W = wide, T = BenchStartT, P = k + 1,
                    };
                    int work = PadWork(plot, (x, z) => GroundAt(detail, cm, x, z), 3);
                    if (work > 0) plot.F = work | style << 8;
                    plot.D = EdgeSoil(plot);
                    if (!Features.Pad(w, detail, plot, cap, near, fit, BenchBank, BenchStepM)) { want[i] = false; dropped = true; }
                }
            }
            into.AddRange(fit);
        }

        static void Profile(float[] raw, bool[] want, float[] top, int r, float rise)
        {
            Array.Copy(raw, top, raw.Length);
            for (int i = 0, n = want.Length; i < n;)
            {
                if (!want[i]) { i++; continue; }
                int j = i;
                while (j < n && want[j]) j++;
                for (int q = i + 1; q < j; q++)
                {
                    int a = Math.Max(i, q - r), b = Math.Min(j, q + r);
                    float sum = 0f;
                    for (int c = a; c <= b; c++) sum += raw[c];
                    top[q] = sum / (b - a + 1);
                }
                for (int pass = 0; pass < BenchProfilePasses; pass++)
                {
                    for (int q = i + 1; q < j; q++) top[q] = Math.Max(top[q - 1] - rise, Math.Min(top[q - 1] + rise, top[q]));
                    for (int q = j - 1; q > i; q--) top[q] = Math.Max(top[q + 1] - rise, Math.Min(top[q + 1] + rise, top[q]));
                }
                i = j;
            }
        }

        int[][] BenchBins()
        {
            var bins = benchBins;
            if (bins != null) return bins;
            lock (roadLock)
            {
                if (benchBins != null) return benchBins;
                int a = Math.Max(1, (int)Math.Ceiling(worldM / BenchBinM));
                var lists = new List<int>[a * a];
                for (int q = 0; q < benches.Length; q++)
                {
                    var e = benches[q];
                    for (int bz = Bin(e.MinZ, a); bz <= Bin(e.MaxZ, a); bz++)
                        for (int bx = Bin(e.MinX, a); bx <= Bin(e.MaxX, a); bx++)
                            (lists[bz * a + bx] ??= new List<int>()).Add(q);
                }
                bins = new int[a * a][];
                for (int i = 0; i < bins.Length; i++) bins[i] = lists[i]?.ToArray();
                benchAcross = a;
                return benchBins = bins;
            }
        }

        static int Bin(float m, int a) => Math.Max(0, Math.Min(a - 1, (int)(m / BenchBinM)));

        public bool OnBench(float x, float z, float r)
        {
            if (benches.Length == 0) return false;
            var bins = BenchBins();
            int a = benchAcross;
            for (int bz = Bin(z - r, a); bz <= Bin(z + r, a); bz++)
                for (int bx = Bin(x - r, a); bx <= Bin(x + r, a); bx++)
                {
                    var list = bins[bz * a + bx];
                    if (list == null) continue;
                    foreach (int q in list)
                        if (benches[q].PadGap(x, z, out _) < benches[q].T + r) return true;
                }
            return false;
        }

        public float BenchGround(float x, float z, float h)
        {
            if (benches.Length == 0) return h;
            var list = BenchBins()[Bin(z, benchAcross) * benchAcross + Bin(x, benchAcross)];
            if (list == null) return h;
            foreach (int q in list)
            {
                var e = benches[q];
                float p = e.PadGap(x, z, out float top);
                if (p >= e.T) continue;
                float lift = e.H * p / e.T;
                h = Math.Max(top - lift, Math.Min(top + lift, h));
            }
            return h;
        }
    }
}
