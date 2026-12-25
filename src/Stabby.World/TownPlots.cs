using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public struct TownPlot
    {
        public const byte Built = 0, Water = 1, Slope = 2, Shallow = 3, NoFit = 4, Spare = 5, NoPad = 6, Reasons = 7;
        public static readonly string[] ReasonNames = { "built", "water", "slope", "depth", "no member fits", "spare", "pad" };
        public int Edge, Run, Building, Pad;
        public float At, Frontage, Depth, X, Z, Ux, Uz, Nx, Nz, Bx, Bz, Br;
        public ulong Key;
        public short Quarter, Block;
        public sbyte Side;
        public bool Corner, Landmark, Level;
        public byte Reason;

        public float Along(float x, float z) => (x - X) * Ux + (z - Z) * Uz;
        public float Into(float x, float z) => (x - X) * Nx + (z - Z) * Nz;
    }

    public struct TownBlock
    {
        public short Quarter, Block;
        public int First, Count, Lots;
        public float AreaM2;
    }

    public sealed class TownPlotPlan
    {
        public TownPlot[] Plots = Array.Empty<TownPlot>();
        public TownBlock[] Blocks = Array.Empty<TownBlock>();
        public FeatureEdit[] Pads = Array.Empty<FeatureEdit>();
        public readonly List<ObjectInstance> Buildings = new List<ObjectInstance>();
        public int Landmark = -1, Wanted, Lots, Capped, LandmarkMisses, PadFails, Dropped, Narrow, Padded, Levelled, Walled;
        public float LaneWidthM;

        public int[] Reasons()
        {
            var n = new int[TownPlot.Reasons];
            foreach (var q in Plots) n[q.Reason]++;
            return n;
        }

        public long[] Record(int block = -1)
        {
            var o = new List<long>();
            void Real(float v) => o.Add(BitConverter.SingleToInt32Bits(v));
            for (int b = 0; b < Blocks.Length; b++)
            {
                if (block >= 0 && b != block) continue;
                o.Add(Blocks[b].Quarter); o.Add(Blocks[b].Block); o.Add(Blocks[b].Lots);
                for (int i = Blocks[b].First; i < Blocks[b].First + Blocks[b].Count; i++)
                {
                    var q = Plots[i];
                    o.Add(q.Edge); o.Add(q.Side); o.Add((q.Corner ? 1 : 0) | (q.Landmark ? 2 : 0) | (q.Building >= 0 ? 4 : 0) | (q.Pad >= 0 ? 8 : 0) | (q.Level ? 16 : 0)); o.Add(q.Reason);
                    Real(q.At); Real(q.Frontage); Real(q.Depth); Real(q.Bx); Real(q.Bz); Real(q.Br);
                    if (q.Building >= 0) { o.Add(Buildings[q.Building].Def); o.Add(Buildings[q.Building].Variant); Real(Buildings[q.Building].Size); }
                    if (q.Pad >= 0) { Real(Pads[q.Pad].Ay); Real(Pads[q.Pad].F); }
                }
            }
            return o.ToArray();
        }
    }

    public static class TownPlots
    {
        public const float FrontLoM = 5f, FrontHiM = 12f, DepthLoM = 10f, DepthHiM = 25f;
        public const float StepM = 1f, ProbeM = 2f, GraceM = 6f, CornerM = 10f, StreetClearM = 0.5f, FrontGapM = 2f, OverlapSlackM = 0.25f, ChordSlackM = 0.01f;
        public const float LandmarkDepthM = 12.5f;
        public const int MaxPlots = 2047, LandmarkTries = 16, DepthRows = 5;

        public static ulong Key(GeneratedWorld w, ulong town) => Rng.Mix(Rng.Stream(w.Config.Seed, "town-plots").NextU64() ^ town);
        public static int Least(int wanted) => wanted * 3 / 5;
        public static int Most(int wanted) => wanted + 1;
        public static ulong Child(ulong parent, int ordinal) => Rng.Mix(parent ^ ((ulong)(ordinal + 1) * 0x9E3779B97F4A7C15UL));

        sealed class Run
        {
            public int Id, Edge, Side;
            public float From, To;
            public bool CornerA, CornerB;
        }

        static bool Along(TownStreetPlan p, in StreetEdge e, float s, out float x, out float z, out float tx, out float tz)
        {
            x = z = tx = tz = 0f;
            int last = e.First + e.Count - 2;
            for (int i = e.First; i <= last; i++)
            {
                float l = p.SegmentM(i);
                if ((s > l || l < 1e-4f) && i < last) { s -= l; continue; }
                if (l < 1e-4f) return false;
                tx = (p.Points[2 * i + 2] - p.Points[2 * i]) / l; tz = (p.Points[2 * i + 3] - p.Points[2 * i + 1]) / l;
                x = p.Points[2 * i] + tx * s; z = p.Points[2 * i + 1] + tz * s;
                return true;
            }
            return false;
        }

        static int Label(TownStreetPlan p, float x, float z, float nx, float nz, float half)
        {
            for (int k = 1; k <= 3; k++)
            {
                int c = p.CellAt(x + nx * (half + ProbeM * k), z + nz * (half + ProbeM * k));
                if (c >= 0 && p.Block[c] >= 0 && p.Quarter[c] >= 0) return p.Quarter[c] << 16 | (ushort)p.Block[c];
            }
            return -1;
        }

        static bool Split(float dx, float dz, float ax, float az, in TownPlot a, in TownPlot b)
        {
            float ra = 0.5f * a.Frontage * Math.Abs(a.Ux * ax + a.Uz * az) + 0.5f * a.Depth * Math.Abs(a.Nx * ax + a.Nz * az);
            float rb = 0.5f * b.Frontage * Math.Abs(b.Ux * ax + b.Uz * az) + 0.5f * b.Depth * Math.Abs(b.Nx * ax + b.Nz * az);
            return Math.Abs(dx * ax + dz * az) > ra + rb - OverlapSlackM;
        }

        public static bool Overlap(in TownPlot a, in TownPlot b)
        {
            float dx = (b.X - a.X) + 0.5f * (b.Depth * b.Nx - a.Depth * a.Nx), dz = (b.Z - a.Z) + 0.5f * (b.Depth * b.Nz - a.Depth * a.Nz);
            return !Split(dx, dz, a.Ux, a.Uz, a, b) && !Split(dx, dz, a.Nx, a.Nz, a, b) && !Split(dx, dz, b.Ux, b.Uz, a, b) && !Split(dx, dz, b.Nx, b.Nz, a, b);
        }

        public static void Ground(TownStreetPlan p, float x, float z, float r, out bool wet, out bool cliff)
        {
            wet = cliff = false;
            float step = 0.5f * p.CellM;
            int n = (int)Math.Ceiling(r / step);
            for (int j = -n; j <= n; j++)
                for (int i = -n; i <= n; i++)
                {
                    if ((i * i + j * j) * step * step > r * r) continue;
                    int c = p.CellAt(x + i * step, z + j * step);
                    byte kind = c < 0 ? TownStreetPlan.Out : p.Kind[c];
                    if (kind == TownStreetPlan.Wet || kind == TownStreetPlan.River || kind == TownStreetPlan.Ford) wet = true;
                    else if (kind != TownStreetPlan.Land) cliff = true;
                }
        }

        static int[] Owners(TownStreetPlan p)
        {
            var owner = new int[p.RasterCells];
            var queue = new Queue<int>();
            for (int c = 0; c < owner.Length; c++)
            {
                owner[c] = p.Block[c] >= 0 && p.Quarter[c] >= 0 ? p.Quarter[c] << 16 | (ushort)p.Block[c] : -1;
                if (owner[c] >= 0) queue.Enqueue(c);
            }
            while (queue.Count > 0)
            {
                int c = queue.Dequeue(), cx = c % p.Side, cz = c / p.Side;
                for (int k = 0; k < 4; k++)
                {
                    int nx = cx + (k == 0 ? 1 : k == 1 ? -1 : 0), nz = cz + (k == 2 ? 1 : k == 3 ? -1 : 0), n = nz * p.Side + nx;
                    if (nx < 0 || nz < 0 || nx >= p.Side || nz >= p.Side || owner[n] >= 0 || p.Kind[n] != TownStreetPlan.Land || !p.Extent[n] || p.Plot[n] != TownStreetPlan.NoPlot) continue;
                    owner[n] = owner[c];
                    queue.Enqueue(n);
                }
            }
            return owner;
        }

        public static TownPlotPlan Cut(TownStreetPlan p, ulong key, float laneWidthM, int buildings, float leastFrontM = FrontLoM, int rerollQuarter = -1, int rerollBlock = -1)
        {
            var plan = new TownPlotPlan { Wanted = buildings, LaneWidthM = laneWidthM };
            var index = new StreetIndex(p);
            float half = 0.5f * laneWidthM, lo = Math.Max(FrontLoM, Math.Min(FrontHiM, leastFrontM + ChordSlackM));
            var degree = new int[p.Nodes.Length / 2];
            foreach (var e in p.Edges) { degree[e.A]++; degree[e.B]++; }
            var runs = new SortedDictionary<int, List<Run>>();
            var central = new List<(float d2, Run run, float at)>();
            int runIds = 0;
            for (int ei = 0; ei < p.Edges.Length; ei++)
            {
                var e = p.Edges[ei];
                if (e.Class == StreetClass.Bridge || e.Length < lo) continue;
                for (int side = 1; side >= -1; side -= 2)
                {
                    int held = -1;
                    float from = 0f, bestAt = 0f, bestD2 = float.MaxValue;
                    for (float s = 0.5f * StepM; ; s += StepM)
                    {
                        bool end = s > e.Length;
                        int label = -1;
                        float d2 = float.MaxValue;
                        if (!end && Along(p, e, s, out float x, out float z, out float tx, out float tz))
                        {
                            label = Label(p, x, z, -tz * side, tx * side, half);
                            d2 = (x - p.X) * (x - p.X) + (z - p.Z) * (z - p.Z);
                        }
                        if (label != held)
                        {
                            float to = Math.Min(e.Length, s - 0.5f * StepM);
                            if (held >= 0 && to - from >= lo)
                            {
                                var run = new Run { Id = runIds++, Edge = ei, Side = side, From = from, To = to, CornerA = from <= CornerM && degree[e.A] >= 3, CornerB = e.Length - to <= CornerM && degree[e.B] >= 3 };
                                if (!runs.TryGetValue(held, out var list)) runs[held] = list = new List<Run>();
                                list.Add(run);
                                if (to - from >= FrontHiM) central.Add((bestD2, run, bestAt));
                            }
                            held = label;
                            from = s - 0.5f * StepM;
                            bestD2 = float.MaxValue;
                        }
                        if (d2 < bestD2) { bestD2 = d2; bestAt = s; }
                        if (end) break;
                    }
                }
            }
            var area = new Dictionary<int, int>();
            for (int c = 0; c < p.RasterCells; c++)
                if (p.Block[c] >= 0 && p.Quarter[c] >= 0 && p.Plot[c] != TownStreetPlan.NoPlot)
                {
                    int label = p.Quarter[c] << 16 | (ushort)p.Block[c];
                    area[label] = area.TryGetValue(label, out int had) ? had + 1 : 1;
                }
            var owner = Owners(p);
            var perQuarter = new int[Math.Max(1, p.Quarters) + 1];
            bool Place(int q, int b, List<TownPlot> made, Run run, float a, float f, float deep, float least, bool corner, bool landmark, ulong plotKey, bool keep)
            {
                var e = p.Edges[run.Edge];
                if (!Along(p, e, a, out float x0, out float z0, out _, out _) || !Along(p, e, a + f, out float x1, out float z1, out _, out _)) return false;
                float ux = x1 - x0, uz = z1 - z0, fl = (float)Math.Sqrt(ux * ux + uz * uz);
                if (fl < Math.Max(0.8f * f, lo - ChordSlackM)) return false;
                ux /= fl; uz /= fl;
                float nx = -uz * run.Side, nz = ux * run.Side, free = 2f * DepthHiM;
                if (!Along(p, e, a + 0.5f * f, out float xm, out float zm, out _, out _)) return false;
                float bulge = (xm - 0.5f * (x0 + x1)) * nx + (zm - 0.5f * (z0 + z1)) * nz;
                if (-bulge > FrontGapM) return false;
                float fx = 0.5f * (x0 + x1) + nx * (half + Math.Max(0f, bulge)), fz = 0.5f * (z0 + z1) + nz * (half + Math.Max(0f, bulge));
                bool faced = false;
                for (int k = -2; k <= 2; k++)
                    for (float t = 1f; t < free; t += ProbeM)
                    {
                        int c = p.CellAt(fx + ux * 0.24f * k * fl + nx * t, fz + uz * 0.24f * k * fl + nz * t);
                        if (c >= 0 && owner[c] == (q << 16 | b)) continue;
                        byte kind = c < 0 ? TownStreetPlan.Out : p.Kind[c];
                        bool open = kind == TownStreetPlan.Land && p.Extent[c];
                        if (open && t < GraceM) continue;
                        free = t - 1f;
                        faced = open;
                        break;
                    }
                if (faced && free >= 2f * DepthLoM) free *= 0.5f;
                var plot = new TownPlot
                {
                    Edge = run.Edge, Run = run.Id, Building = -1, Pad = -1, At = a, Frontage = fl, Depth = Math.Min(deep, free), X = fx, Z = fz, Ux = ux, Uz = uz, Nx = nx, Nz = nz,
                    Key = plotKey, Quarter = (short)q, Block = (short)b, Side = (sbyte)run.Side, Corner = corner, Landmark = landmark, Reason = TownPlot.Spare,
                };
                for (; plot.Depth >= least; plot.Depth -= ProbeM)
                {
                    bool fits = true;
                    for (int k = 0; k < 3 * DepthRows && fits; k++)
                    {
                        float along = (k % 3 - 1) * 0.5f * fl, into = plot.Depth * (k / 3 + 1) / DepthRows;
                        fits = index.Gap(fx + ux * along + nx * into, fz + uz * along + nz * into, half + StreetClearM, out _, out _) == float.MaxValue;
                    }
                    for (int k = 0; k < made.Count && fits; k++) fits = !Overlap(made[k], plot);
                    if (fits) break;
                }
                if (plot.Depth < least) return false;
                if (!keep) return true;
                if (perQuarter[q] >= MaxPlots) { plan.Capped++; return true; }
                perQuarter[q]++;
                made.Add(plot);
                return true;
            }
            central.Sort((u, v) => u.d2 != v.d2 ? u.d2.CompareTo(v.d2) : u.run.Id.CompareTo(v.run.Id));
            Run landmark = null;
            float landmarkAt = 0f;
            var none = new List<TownPlot>();
            for (int k = 0; k < central.Count && landmark == null; k++)
            {
                if (k >= LandmarkTries) { plan.LandmarkMisses++; break; }
                var run = central[k].run;
                int label = -1;
                foreach (var pair in runs) if (pair.Value.Contains(run)) label = pair.Key;
                float a = Math.Max(run.From, Math.Min(run.To - FrontHiM, central[k].at - 0.5f * FrontHiM));
                for (int j = 0; j <= 2 * (int)(run.To - run.From) && landmark == null; j++)
                {
                    float at = a + (j % 2 == 0 ? 1 : -1) * ((j + 1) / 2) * StepM;
                    if (at < run.From || at + FrontHiM > run.To || !Place(label >> 16, label & 0xFFFF, none, run, at, FrontHiM, DepthHiM, LandmarkDepthM, false, true, 0UL, false)) continue;
                    landmark = run;
                    landmarkAt = at;
                }
            }
            var plots = new List<TownPlot>();
            var blocks = new List<TownBlock>();
            foreach (var pair in runs)
            {
                int q = pair.Key >> 16, b = pair.Key & 0xFFFF;
                ulong blockKey = Child(Child(key, q), b);
                if (q == rerollQuarter && b == rerollBlock) blockKey = Rng.Mix(blockKey ^ 0xA24BAED4963EE407UL);
                var made = new List<TownPlot>();
                var list = pair.Value;
                int n = 0, held = list.IndexOf(landmark);
                if (held >= 0 && Place(q, b, made, landmark, landmarkAt, FrontHiM, DepthHiM, LandmarkDepthM, false, true, Child(blockKey, n), true))
                {
                    n++;
                    list.Insert(held + 1, new Run { Id = landmark.Id, Edge = landmark.Edge, Side = landmark.Side, From = landmarkAt + FrontHiM, To = landmark.To, CornerB = landmark.CornerB });
                    landmark.To = landmarkAt;
                    landmark.CornerB = false;
                }
                foreach (var run in list)
                    for (int end = 0; end < 2; end++)
                    {
                        float room = run.To - run.From;
                        if (!(end == 0 ? run.CornerA : run.CornerB) || room < lo) continue;
                        var rng = new Rng(Child(blockKey, n));
                        float f = Math.Min(room, rng.Range(0.5f * (lo + FrontHiM), FrontHiM)), deep = rng.Range(DepthLoM, DepthHiM);
                        if (room - f < lo && room <= FrontHiM) f = room;
                        if (!Place(q, b, made, run, end == 0 ? run.From : run.To - f, f, deep, DepthLoM, true, false, Child(blockKey, n), true)) continue;
                        n++;
                        if (end == 0) run.From += f; else run.To -= f;
                    }
                foreach (var run in list)
                    for (float a = run.From; run.To - a >= lo;)
                    {
                        var rng = new Rng(Child(blockKey, n));
                        float rest = run.To - a, f = rng.Range(lo, FrontHiM), deep = rng.Range(DepthLoM, DepthHiM);
                        if (rest - f < lo) f = rest >= 2f * lo ? 0.5f * rest : Math.Min(FrontHiM, rest);
                        bool drawn = Place(q, b, made, run, a, f, deep, DepthLoM, false, false, Child(blockKey, n), true);
                        if (!drawn && !Place(q, b, made, run, a, lo, deep, DepthLoM, false, false, Child(blockKey, n), true)) { a += StepM; continue; }
                        a += drawn ? f : lo;
                        n++;
                    }
                made.Sort((u, v) => u.Edge != v.Edge ? u.Edge.CompareTo(v.Edge) : u.Side != v.Side ? v.Side.CompareTo(u.Side) : u.At.CompareTo(v.At));
                blocks.Add(new TownBlock { Quarter = (short)q, Block = (short)b, First = plots.Count, Count = made.Count, AreaM2 = (area.TryGetValue(pair.Key, out int cells) ? cells : 0) * p.CellM * p.CellM });
                plots.AddRange(made);
            }
            plan.Plots = plots.ToArray();
            plan.Blocks = blocks.ToArray();
            plan.Landmark = Array.FindIndex(plan.Plots, u => u.Landmark);
            Lots(plan);
            return plan;
        }

        static void Lots(TownPlotPlan plan)
        {
            double all = 0;
            foreach (var b in plan.Blocks) all += b.AreaM2;
            plan.Lots = all > 0 ? plan.Wanted : 0;
            if (plan.Lots <= 0) return;
            var left = new List<(double part, int block)>();
            int given = 0;
            for (int b = 0; b < plan.Blocks.Length; b++)
            {
                double share = plan.Lots * plan.Blocks[b].AreaM2 / all;
                plan.Blocks[b].Lots = (int)Math.Floor(share);
                given += plan.Blocks[b].Lots;
                left.Add((share - Math.Floor(share), b));
            }
            left.Sort((u, v) => u.part != v.part ? v.part.CompareTo(u.part) : u.block.CompareTo(v.block));
            for (int k = 0; k < plan.Lots - given && k < left.Count; k++) plan.Blocks[left[k].block].Lots++;
        }
    }
}
