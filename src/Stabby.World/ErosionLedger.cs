using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class ErosionLedger
    {
        public const int Uplift = 0, Waves = 1, River = 2, SoftTrim = 3, Carry = 4, Breach = 5, Falls = 6, Exposure = 7, Transport = 8, Diffuse = 9, Clamp = 10, Edges = 11, Upsample = 12, Regolith = 13, Drift = 14, Lakes = 15, Rills = 16, Kinds = 17;
        public static readonly string[] Names = { "uplift", "waves", "river", "soft trim", "block carry", "breach", "block falls", "exposure", "transport", "diffuse", "clamp", "block edges", "upsample", "regolith", "shore drift", "lakes", "rills" };

        public sealed class Stage
        {
            public string Name;
            public int Size, Steps;
            public float CellM;
            public readonly double[] Cut = new double[Kinds], Fill = new double[Kinds], Load = new double[Kinds], Sea = new double[Kinds], Pit = new double[Kinds], Dropped = new double[Kinds];
            public double LeftM3, LooseM3;
            public float[] CutMap, FillMap, FallMap;

            public double Gap(int k) => k == Uplift ? 0 : Cut[k] - Fill[k] - Load[k] - Sea[k] - Pit[k] - Dropped[k];
            public double Unaccounted(int k) => k == Waves ? Pit[k] : Gap(k) + Pit[k];
            public double ToSea(int k) => k == Waves ? Gap(k) + Sea[k] : Sea[k];
            public double Deposited => Fill[Transport] + Fill[Falls] + Fill[Diffuse];

            public double Removed
            {
                get
                {
                    double r = 0;
                    for (int k = 0; k < Kinds; k++) if (k != Uplift && k != Upsample && k != Lakes) r += Cut[k];
                    return r;
                }
            }

            public double Unaccounted()
            {
                double r = 0;
                for (int k = 0; k < Kinds; k++) if (k != Upsample && k != Uplift) r += Math.Abs(Unaccounted(k));
                return r;
            }
        }

        public readonly List<Stage> Stages = new List<Stage>();
        Stage at;
        float[] last;
        bool[] lastSea;
        double lastLoad;
        float area;
        int n;

        internal void Open(string name, int size, float cellM, float[] h, bool[] sea)
        {
            at = new Stage { Name = name, Size = size, CellM = cellM, CutMap = new float[size * size], FillMap = new float[size * size], FallMap = new float[size * size] };
            Stages.Add(at);
            n = size;
            area = cellM * cellM;
            last = (float[])h.Clone();
            lastSea = (bool[])sea.Clone();
            lastLoad = 0;
        }

        internal void Step(float[] flux)
        {
            at.Steps++;
            lastLoad = Sum(flux);
            at.LeftM3 += lastLoad;
        }

        internal void Note(int kind, float[] h, bool[] sea, float[] flux)
        {
            var cut = new double[n];
            var fill = new double[n];
            bool maps = kind != Uplift;
            Workers.For(0, n, y =>
            {
                double cu = 0, fi = 0;
                for (int i = y * n, end = i + n; i < end; i++)
                {
                    float a = lastSea[i] ? 0 : last[i], b = sea[i] ? 0 : h[i], d = b - a;
                    if (d < 0) { cu -= d; if (maps) at.CutMap[i] -= d; if (kind == Falls) at.FallMap[i] -= d; }
                    else if (d > 0) { fi += d; if (maps) at.FillMap[i] += d; }
                    last[i] = h[i];
                    lastSea[i] = sea[i];
                }
                cut[y] = cu;
                fill[y] = fi;
            });
            double c = 0, f = 0;
            for (int y = 0; y < n; y++) { c += cut[y]; f += fill[y]; }
            at.Cut[kind] += c * area;
            at.Fill[kind] += f * area;
            double load = Sum(flux);
            at.Load[kind] += load - lastLoad;
            lastLoad = load;
        }

        internal void Stamp(int kind, float[] h, bool[] sea, float[] flux)
        {
            double net = at.Fill[kind] - at.Cut[kind];
            Note(kind, h, sea, flux);
            at.Dropped[kind] += net - (at.Fill[kind] - at.Cut[kind]);
        }

        internal void Shift(int from, int to, double m) { at.Cut[from] -= m * area; at.Cut[to] += m * area; at.Load[from] -= m * area; at.Load[to] += m * area; }

        internal void Hand(int from, int to, float[] m3)
        {
            double v = Sum(m3);
            at.Load[from] += v;
            at.Load[to] -= v;
        }

        internal void Loose(float[] depth)
        {
            at.LooseM3 = Sum(depth) * area;
        }

        internal void Drop(int kind, double m3) => at.Dropped[kind] += m3;

        internal void Out(int kind, bool sea, double m3)
        {
            if (sea) at.Sea[kind] += m3;
            else at.Pit[kind] += m3;
        }

        static double Sum(float[] flux)
        {
            if (flux == null) return 0;
            double s = 0;
            foreach (float v in flux) s += v;
            return s;
        }

        public IEnumerable<string> Report()
        {
            foreach (var s in Stages)
            {
                yield return $"{s.Name}: {s.Size} cells at {s.CellM:F1} m, {s.Steps} steps, removed {s.Removed / 1e9:F3} km3, uplift {s.Fill[Uplift] / 1e9:F3} km3, deposited {s.Deposited / 1e9:F3} km3, load left at step start {s.LeftM3 / 1e9:F4} km3";
                yield return $"  {"process",-12} {"cut km3",10} {"fill km3",10} {"to load",10} {"to sea",10} {"deleted",10} {"unaccounted",12} {"share",7}";
                double removed = Math.Max(1, s.Removed);
                for (int k = 0; k < Kinds; k++)
                {
                    if (s.Cut[k] == 0 && s.Fill[k] == 0 && s.Load[k] == 0 && s.Sea[k] == 0 && s.Pit[k] == 0 && s.Dropped[k] == 0) continue;
                    double u = k == Uplift ? 0 : s.Unaccounted(k);
                    yield return $"  {Names[k],-12} {s.Cut[k] / 1e9,10:F4} {s.Fill[k] / 1e9,10:F4} {s.Load[k] / 1e9,10:F4} {s.ToSea(k) / 1e9,10:F4} {s.Dropped[k] / 1e9,10:F4} {u / 1e9,12:F4} {100 * u / removed,6:F1}%";
                }
            }
        }
    }
}
