using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public struct TownPlot
    {
        public const byte Built = 0, Water = 1, Slope = 2, Shallow = 3, NoFit = 4, Spare = 5, NoPad = 6, Reasons = 7;
        public static readonly string[] ReasonNames = { "built", "water", "slope", "depth", "no member fits", "spare", "pad" };
        public int Edge, Run, Building, Pad, Order, Row;
        public float At, Frontage, Depth, X, Z, Ux, Uz, Nx, Nz, Bx, Bz, Br, Shift, Off;
        public ulong Key;
        public short Quarter, Block;
        public sbyte Side;
        public bool Corner, Landmark, Level;
        public byte Reason;
        public StreetHouse House;

        public float Along(float x, float z) => (x - X) * Ux + (z - Z) * Uz;
        public float Into(float x, float z) => (x - X) * Nx + (z - Z) * Nz;
    }

    public struct TownBlock
    {
        public short Quarter, Block;
        public int First, Count, Lots, Band;
        public float FrontM;
    }

    public sealed class TownPlotPlan
    {
        public TownPlot[] Plots = Array.Empty<TownPlot>();
        public TownBlock[] Blocks = Array.Empty<TownBlock>();
        public FeatureEdit[] Pads = Array.Empty<FeatureEdit>();
        public readonly List<ObjectInstance> Buildings = new List<ObjectInstance>();
        public int Landmark = -1, Wanted, Lots, Capped, LandmarkMisses, PadFails, Dropped, Padded, Levelled, Walled;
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
                    Real(q.At); Real(q.Frontage); Real(q.Depth); Real(q.Bx); Real(q.Bz); Real(q.Br); o.Add(q.House.Def); o.Add(q.House.Variant); Real(q.Shift); Real(q.Off);
                    if (q.Building >= 0) { o.Add(Buildings[q.Building].Def); o.Add(Buildings[q.Building].Variant); Real(Buildings[q.Building].Size); }
                    if (q.Pad >= 0) { Real(Pads[q.Pad].Ay); Real(Pads[q.Pad].F); }
                }
            }
            return o.ToArray();
        }
    }

    public static class TownPlots
    {
        public const float FrontHiM = 12f, DepthHiM = 25f;
        public const float StepM = 1f, NudgeM = 0.5f, ProbeM = 2f, GraceM = 6f, CornerM = 10f, CornerSlideM = 3f, StreetClearM = 0.5f, FrontGapM = 2f, RowBendM = 0.6f, ColumnM = 6f, OverlapSlackM = 0.25f, RowSlackM = 0.05f, BackStreetM = 14f, SideStreetM = 4f, FarTwinM = 24f, RoomShare = 0.85f;
        public const float LandmarkDepthM = 12.5f;
        public const int MaxPlots = 2047, LandmarkTries = 16, DepthRows = 5;
        const int Twin = 1000000, Blank = 100000, Waste = 10000, FarTwin = 2000, BlankBack = 300, Used = 40000;

        public static ulong Key(GeneratedWorld w, ulong town) => Rng.Mix(Rng.Stream(w.Config.Seed, "town-plots").NextU64() ^ town);
        public static int Least(int wanted) => wanted * 3 / 5;
        public static int Most(int wanted) => wanted + 1;
        public static ulong Child(ulong parent, int ordinal) => Rng.Mix(parent ^ ((ulong)(ordinal + 1) * 0x9E3779B97F4A7C15UL));

        sealed class Run
        {
            public int Id, Edge, Side, Order;
            public float From, To, D2;
            public bool CornerA, CornerB;
            public TownFront Front;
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

        static int Shown(StreetClass k) => k == StreetClass.Waterside ? 0 : k <= StreetClass.Main ? 1 : 2;

        internal static bool Fronts(TownStreetPlan p, float x, float z, float ux, float uz) => Room(p, x, z, -uz, ux) || Room(p, x, z, uz, -ux);

        static bool Room(TownStreetPlan p, float x, float z, float nx, float nz)
        {
            const float half = ObjectField.RoadHalfM;
            int label = Label(p, x, z, nx, nz, half);
            for (float t = half + 1.5f * ProbeM; label >= 0 && t <= half + 0.5f * TownStreets.DepthLoM; t += 0.5f * ProbeM)
            {
                int c = p.CellAt(x + nx * t, z + nz * t);
                if (c < 0 || (p.Quarter[c] << 16 | (ushort)p.Block[c]) != label) label = -1;
            }
            return label >= 0;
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

        static TownPlot Share(TownPlot plot, float arc, int k, int id)
        {
            var all = plot.House;
            var h = all.Row[k];
            float way = plot.Side > 0 ? -1f : 1f, half = 0.5f * plot.Frontage, middle = plot.Shift + way * all.At[k];
            float lo = k == 0 ? -way * half : middle + way * (h.Lo + 0.5f * Structures.RowLapM), hi = k == all.Row.Length - 1 ? way * half : middle + way * (h.Hi - 0.5f * Structures.RowLapM);
            float from = Math.Min(lo, hi), to = Math.Max(lo, hi), mid = 0.5f * (from + to);
            plot.X += plot.Ux * mid; plot.Z += plot.Uz * mid;
            plot.At += arc * (from + half) / plot.Frontage;
            plot.Frontage = to - from;
            plot.Shift = middle - mid;
            plot.House = h;
            plot.Row = id;
            plot.Key = Child(plot.Key, k);
            return plot;
        }

        static bool Split(float dx, float dz, float ax, float az, in TownPlot a, in TownPlot b, float slack)
        {
            float ra = 0.5f * a.Frontage * Math.Abs(a.Ux * ax + a.Uz * az) + 0.5f * a.Depth * Math.Abs(a.Nx * ax + a.Nz * az);
            float rb = 0.5f * b.Frontage * Math.Abs(b.Ux * ax + b.Uz * az) + 0.5f * b.Depth * Math.Abs(b.Nx * ax + b.Nz * az);
            return Math.Abs(dx * ax + dz * az) > ra + rb - slack;
        }

        public static int Beside(TownPlot[] plots, IReadOnlyList<int> stood, int i)
        {
            int next = -1;
            foreach (int k in stood)
                if (plots[k].Edge == plots[i].Edge && plots[k].Side == plots[i].Side && plots[k].At > plots[i].At && (next < 0 || plots[k].At < plots[next].At)) next = k;
            return next;
        }

        public static int Twins(TownPlot[] plots, IReadOnlyList<int> stood)
        {
            foreach (int i in stood)
            {
                int next = Beside(plots, stood, i);
                if (next >= 0 && plots[next].House.Def == plots[i].House.Def && plots[next].House.Variant == plots[i].House.Variant) return plots[next].Order > plots[i].Order ? next : i;
            }
            return -1;
        }

        public static bool Overlap(in TownPlot a, in TownPlot b, float slack = OverlapSlackM)
        {
            float dx = (b.X - a.X) + 0.5f * (b.Depth * b.Nx - a.Depth * a.Nx), dz = (b.Z - a.Z) + 0.5f * (b.Depth * b.Nz - a.Depth * a.Nz);
            return !Split(dx, dz, a.Ux, a.Uz, a, b, slack) && !Split(dx, dz, a.Nx, a.Nz, a, b, slack) && !Split(dx, dz, b.Ux, b.Uz, a, b, slack) && !Split(dx, dz, b.Nx, b.Nz, a, b, slack);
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

        static Dictionary<int, int> Bands(TownStreetPlan p, float[] rings)
        {
            var sum = new Dictionary<int, (double reach, int cells)>();
            for (int c = 0; c < p.RasterCells; c++)
            {
                if (p.Block[c] < 0 || p.Quarter[c] < 0 || !(p.Reach[c] < 1e9f)) continue;
                sum.TryGetValue(p.Quarter[c], out var had);
                sum[p.Quarter[c]] = (had.reach + p.Reach[c], had.cells + 1);
            }
            var bands = new Dictionary<int, int>();
            foreach (var pair in sum)
            {
                int band = 0;
                while (band < rings.Length && pair.Value.reach > rings[band] * (double)pair.Value.cells) band++;
                bands[pair.Key] = band;
            }
            return bands;
        }

        public static TownPlotPlan Cut(TownStreetPlan p, ulong key, StreetKit kit, float[] rings, int buildings, int rerollQuarter = -1, int rerollBlock = -1)
        {
            var plan = new TownPlotPlan { Wanted = buildings, LaneWidthM = kit.LaneWidthM };
            var index = new StreetIndex(p);
            float half = 0.5f * kit.LaneWidthM, lo = kit.LeastM(0f);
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
                                var run = new Run { Id = runIds++, Edge = ei, Side = side, From = from, To = to, D2 = bestD2, CornerA = from <= CornerM && degree[e.A] >= 3, CornerB = e.Length - to <= CornerM && degree[e.B] >= 3 };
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
            var owner = Owners(p);
            var perQuarter = new int[Math.Max(1, p.Quarters) + 1];
            bool Clear(in TownPlot plot)
            {
                int columns = Math.Max(3, 1 + (int)Math.Ceiling(plot.Frontage / ColumnM));
                for (int k = 0; k < columns * DepthRows; k++)
                {
                    float along = ((float)(k % columns) / (columns - 1) - 0.5f) * plot.Frontage, into = plot.Depth * (k / columns + 1) / DepthRows;
                    if (index.Gap(plot.X + plot.Ux * along + plot.Nx * into, plot.Z + plot.Uz * along + plot.Nz * into, half + StreetClearM, out _, out _) != float.MaxValue) return false;
                }
                return true;
            }
            bool Place(int label, List<TownPlot> made, List<float> deep, Run run, float a, int end, StreetHouse h, float gap, float setback, float deepM, bool corner, ulong plotKey, bool keep, out float f)
            {
                var e = p.Edges[run.Edge];
                bool landmark = h == kit.Landmark;
                float width = landmark ? Math.Max(FrontHiM, h.WidthM(gap)) : h.WidthM(gap), x0 = 0f, z0 = 0f, ux = 0f, uz = 0f, fl = 0f, at = a;
                f = width;
                for (int k = 0; k < 4 && fl < width - RowSlackM; k++)
                {
                    if (k > 0) f += width - fl;
                    at = end == 0 ? a : a - f;
                    if (at < run.From - 1e-3f || at + f > run.To + 1e-3f || f > 1.25f * width) return false;
                    if (!Along(p, e, Math.Max(0f, at), out x0, out z0, out _, out _) || !Along(p, e, at + f, out float x1, out float z1, out _, out _)) return false;
                    ux = x1 - x0; uz = z1 - z0;
                    fl = (float)Math.Sqrt(ux * ux + uz * uz);
                }
                if (fl < width - RowSlackM) return false;
                ux /= fl; uz /= fl;
                float nx = -uz * run.Side, nz = ux * run.Side, free = 2f * DepthHiM, mx = x0 + 0.5f * fl * ux, mz = z0 + 0.5f * fl * uz, bulge = 0f, sag = 0f;
                for (int k = 1; k < 8; k++)
                {
                    if (!Along(p, e, Math.Max(0f, at) + 0.125f * k * f, out float xm, out float zm, out _, out _)) return false;
                    float off = (xm - x0) * nx + (zm - z0) * nz;
                    bulge = Math.Max(bulge, off);
                    sag = Math.Max(sag, -off);
                }
                if (sag > FrontGapM || (h.Row != null && sag + bulge > RowBendM)) return false;
                float fx = mx + nx * (half + bulge), fz = mz + nz * (half + bulge), least = kit.DepthM(h, 0f);
                bool faced = false;
                int ways = h.Row == null ? 2 : h.Row.Length;
                for (int k = -ways; k <= ways; k++)
                    for (float t = 1f; t < free; t += ProbeM)
                    {
                        float way = 0.48f * k / ways * fl;
                        int c = p.CellAt(fx + ux * way + nx * t, fz + uz * way + nz * t);
                        if (c >= 0 && owner[c] == label) continue;
                        byte kind = c < 0 ? TownStreetPlan.Out : p.Kind[c];
                        bool open = kind == TownStreetPlan.Land && p.Extent[c];
                        if (open && t < GraceM) continue;
                        free = t - 1f;
                        faced = open;
                        break;
                    }
                if (faced && free >= 2f * least) free *= 0.5f;
                h.Span(gap, run.Side, out float low, out float high);
                var plot = new TownPlot
                {
                    Edge = run.Edge, Run = run.Id, Building = -1, Pad = -1, At = at, Frontage = fl, Depth = Math.Min(kit.DepthM(h, setback), free), X = fx, Z = fz, Ux = ux, Uz = uz, Nx = nx, Nz = nz,
                    Key = plotKey, Quarter = (short)(label >> 16), Block = (short)(label & 0xFFFF), Side = (sbyte)run.Side, Corner = corner, Landmark = landmark, Reason = TownPlot.Spare,
                    House = h, Shift = -0.5f * (low + high), Order = landmark ? 0 : h.Civic ? 1 : 2 + run.Order,
                };
                while (plot.Depth >= least)
                {
                    bool fits = true;
                    for (int k = 0; k < made.Count && fits; k++) fits = !Overlap(made[k], plot, RowSlackM);
                    fits = fits && Clear(plot);
                    if (fits) break;
                    plot.Depth = plot.Depth > least ? Math.Max(least, plot.Depth - NudgeM) : 0f;
                }
                if (plot.Depth < least) return false;
                plot.Off = Math.Min(kit.OffM(h, setback), kit.OffM(h, 0f) + plot.Depth - least);
                if (!keep) return true;
                int homes = h.Row == null ? 1 : h.Row.Length;
                if (perQuarter[label >> 16] + homes > MaxPlots) { plan.Capped++; return true; }
                perQuarter[label >> 16] += homes;
                int id = made.Count + 1;
                for (int k = 0; k < homes; k++)
                {
                    made.Add(h.Row == null ? plot : Share(plot, f, k, id));
                    deep.Add(Math.Min(deepM, free));
                }
                return true;
            }
            central.Sort((u, v) => u.d2 != v.d2 ? u.d2.CompareTo(v.d2) : u.run.Id.CompareTo(v.run.Id));
            Run square = null;
            float squareAt = 0f;
            var none = new List<TownPlot>();
            for (int k = 0; k < central.Count && square == null && kit.Landmark != null; k++)
            {
                if (k >= LandmarkTries) { plan.LandmarkMisses++; break; }
                var run = central[k].run;
                int label = -1;
                foreach (var pair in runs) if (pair.Value.Contains(run)) label = pair.Key;
                float a = Math.Max(run.From, Math.Min(run.To - FrontHiM, central[k].at - 0.5f * FrontHiM));
                for (int j = 0; j <= 2 * (int)(run.To - run.From) && square == null; j++)
                {
                    float at = a + (j % 2 == 0 ? 1 : -1) * ((j + 1) / 2) * StepM;
                    if (at < run.From || at + FrontHiM > run.To || !Place(label, none, null, run, at, 0, kit.Landmark, 0f, kit.Fronts[0].SetbackHiM, DepthHiM, false, 0UL, false, out _)) continue;
                    square = run;
                    squareAt = at;
                }
            }
            var bands = Bands(p, rings);
            var blocks = new List<TownBlock>();
            var labels = new List<int>(runs.Keys);
            var nearest = new List<(float d2, int block)>();
            var sides = new List<(int block, float frontM, TownFront front)>();
            foreach (int label in labels)
            {
                var block = new TownBlock { Quarter = (short)(label >> 16), Block = (short)(label & 0xFFFF), Band = Math.Min(kit.Fronts.Length - 1, bands.TryGetValue(label >> 16, out int band) ? band : 0) };
                float d2 = float.MaxValue;
                float shoreM = 0f;
                foreach (var run in runs[label])
                {
                    bool shore = kit.Waterside != null && p.Edges[run.Edge].Class == StreetClass.Waterside;
                    run.Front = shore ? kit.Waterside.Value : kit.Fronts[block.Band];
                    block.FrontM += run.To - run.From;
                    if (shore) shoreM += run.To - run.From;
                    d2 = Math.Min(d2, run.D2);
                }
                if (shoreM > 0f) sides.Add((blocks.Count, shoreM, kit.Waterside.Value));
                if (block.FrontM > shoreM) sides.Add((blocks.Count, block.FrontM - shoreM, kit.Fronts[block.Band]));
                nearest.Add((d2, blocks.Count));
                blocks.Add(block);
            }
            Lots(plan, blocks, sides, kit);
            nearest.Sort((u, v) => u.d2 != v.d2 ? u.d2.CompareTo(v.d2) : u.block.CompareTo(v.block));
            nearest.RemoveAll(u => blocks[u.block].Lots < 2);
            var civic = new List<StreetHouse>[blocks.Count];
            foreach (var h in kit.Civic)
            {
                int best = -1, low = int.MaxValue;
                for (int k = 0; k < nearest.Count; k++)
                {
                    int q = blocks[nearest[k].block].Quarter, cost = k;
                    if (h.Role >= 0 && (q >= kit.QuarterRoles.Length || kit.QuarterRoles[q] != h.Role)) cost += MaxPlots * MaxPlots;
                    if (!h.Prop) cost += MaxPlots * (civic[nearest[k].block]?.Count ?? 0);
                    if (cost < low) { low = cost; best = nearest[k].block; }
                }
                if (best >= 0) (civic[best] ??= new List<StreetHouse>()).Add(h);
            }
            var plots = new List<TownPlot>();
            int kinds = kit.Houses.Length, before = 0;
            var rank = new int[kinds];
            for (int v = 0; v < kinds; v++)
                for (int u = 0; u < kinds; u++)
                    if (u != v && (Child(key, u), u).CompareTo((Child(key, v), v)) < 0) rank[v]++;
            for (int bi = 0; bi < blocks.Count; bi++)
            {
                var block = blocks[bi];
                int q = block.Quarter, b = block.Block, label = labels[bi], n = 0, turn = before;
                before += Math.Max(0, block.Lots - (civic[bi]?.Count ?? 0));
                ulong blockKey = Child(Child(key, q), b);
                if (q == rerollQuarter && b == rerollBlock) blockKey = Rng.Mix(blockKey ^ 0xA24BAED4963EE407UL);
                var asked = civic[bi];
                var made = new List<TownPlot>();
                var deep = new List<float>();
                var uses = new int[kinds];
                var rowUses = new int[Structures.RowLooks];
                var list = runs[label];
                list.Sort((u, v) =>
                {
                    int mu = Shown(p.Edges[u.Edge].Class), mv = Shown(p.Edges[v.Edge].Class);
                    return mu != mv ? mu.CompareTo(mv) : u.D2 != v.D2 ? u.D2.CompareTo(v.D2) : u.Id.CompareTo(v.Id);
                });
                for (int k = 0; k < list.Count; k++) list[k].Order = k;
                float Left(float room, float gap)
                {
                    if (room > 2f * FrontHiM) return 0f;
                    float left = room;
                    foreach (var h in kit.Houses)
                    {
                        float after = room - h.WidthM(gap);
                        if (after >= 0f) left = Math.Min(left, after);
                    }
                    return left;
                }
                StreetHouse Pick(Run run, float a, int end, float rest, float gap, int mask)
                {
                    if (asked != null)
                        foreach (var h in asked) if (h.WidthM(gap) <= rest && (mask == 0 || (h.Open & mask) != 0)) return h;
                    if (!Along(p, p.Edges[run.Edge], a + (end == 0 ? 0.5f : -0.5f) * Math.Min(rest, kit.MeanM(gap)), out float x, out float z, out float tx, out float tz)) return null;
                    float nx = -tz * run.Side, nz = tx * run.Side, reach = half + BackStreetM;
                    bool behind = index.Gap(x + nx * reach, z + nz * reach, BackStreetM - half, out _, out _) != float.MaxValue;
                    float probe = 0.5f * kit.MeanM(0f) + SideStreetM, deeper = half + 0.5f * kit.MeanM(0f);
                    bool Beside(int way) => index.Gap(x + tx * way * probe + nx * deeper, z + tz * way * probe + nz * deeper, SideStreetM, out _, out _) != float.MaxValue;
                    if (Beside(-1)) mask |= run.Side > 0 ? StreetHouse.SideP : StreetHouse.SideN;
                    if (Beside(1)) mask |= run.Side > 0 ? StreetHouse.SideN : StreetHouse.SideP;
                    int due = turn % Math.Max(1, kinds);
                    float tight = float.MaxValue;
                    foreach (var h in kit.Houses) if (h.WidthM(gap) <= rest) tight = Math.Min(tight, Left(rest - h.WidthM(gap), gap));
                    StreetHouse best = null, before = null, after = null;
                    float left = float.MinValue, right = float.MaxValue;
                    foreach (var m in made)
                    {
                        if (m.Edge != run.Edge || m.Side != run.Side) continue;
                        if (m.At < a && m.At > left) { left = m.At; before = m.House; }
                        if (m.At >= a && m.At < right) { right = m.At; after = m.House; }
                    }
                    int low = int.MaxValue;
                    for (int v = 0; v < kinds; v++)
                    {
                        var h = kit.Houses[v];
                        float width = h.WidthM(gap);
                        if (width > rest) continue;
                        int cost = Used * uses[v] + (rank[v] - due + kinds) % kinds * Used / kinds;
                        int blank = mask & ~h.Open;
                        if (blank != 0) cost += blank == mask ? 2 * Blank : Blank;
                        if (h == before || h == after) cost += Twin;
                        if (behind && (h.Open & StreetHouse.Back) == 0) cost += BlankBack;
                        if (Left(rest - width, gap) > tight + run.Front.GapHiM) cost += Waste;
                        foreach (var m in made)
                        {
                            if (m.House != h) continue;
                            float dx = m.X - x, dz = m.Z - z, near = 0.5f * (m.Frontage + width) + ProbeM, d2 = dx * dx + dz * dz;
                            cost += d2 < near * near ? Twin : d2 < FarTwinM * FarTwinM ? FarTwin : 0;
                        }
                        if (cost >= low) continue;
                        low = cost;
                        best = h;
                    }
                    return best;
                }
                bool SetRow(Run run, float a, int end, float rest, float gap, float setback, float deepM, bool corner, out float f)
                {
                    f = 0f;
                    var rng = new Rng(Child(Child(blockKey, n), rowUses.Length));
                    if (rng.Range(0f, 1f) >= StreetKit.RowShare) return false;
                    StreetHouse Next(StreetHouse[] from)
                    {
                        StreetHouse best = null;
                        float low = float.MaxValue;
                        foreach (var h in from)
                        {
                            float cost = rowUses[Structures.RowLook(h.Variant)] + rng.Range(0f, 0.9f);
                            if (cost < low) { low = cost; best = h; }
                        }
                        rowUses[Structures.RowLook(best.Variant)]++;
                        return best;
                    }
                    var had = (int[])rowUses.Clone();
                    int most = StreetKit.RowLeast + (int)rng.Range(0f, StreetKit.RowMost - StreetKit.RowLeast + 0.99f), tries = most - StreetKit.RowLeast + 1;
                    for (int t = 0; t < 2 * tries; t++)
                    {
                        int count = most - t % tries;
                        var row = new StreetHouse[count];
                        for (int k = 0; k < count; k++) row[k] = Next(k == 0 ? kit.RowWest : k == count - 1 ? kit.RowEast : kit.RowMid);
                        var all = StreetHouse.Joined(row);
                        float after = rest - all.WidthM(gap);
                        if (after >= 0f && (t >= tries || Left(after, gap) <= run.Front.GapHiM + 1f) && Place(label, made, deep, run, a, end, all, gap, setback, deepM, corner, Child(blockKey, n), true, out f)) return true;
                        Array.Copy(had, rowUses, had.Length);
                    }
                    return false;
                }
                bool Set(Run run, float a, int end, int mask, bool corner, out float f)
                {
                    var rng = new Rng(Child(blockKey, n));
                    var front = run.Front;
                    float gap = rng.Range(front.GapLoM, front.GapHiM), setback = rng.Range(front.SetbackLoM, front.SetbackHiM), deepM = rng.Range(0.5f * DepthHiM, DepthHiM), rest = end == 0 ? run.To - a : a - run.From;
                    f = 0f;
                    if (kit.Rowed(front) && (asked == null || asked.Count == 0) && SetRow(run, a, end, rest, gap, setback, deepM, corner, out f)) { n++; return true; }
                    var h = Pick(run, a, end, rest, gap, mask);
                    if (h == null) h = Pick(run, a, end, rest, gap = front.GapLoM, mask);
                    if (h == null || !Place(label, made, deep, run, a, end, h, gap, setback, deepM, corner, Child(blockKey, n), true, out f)) return false;
                    if (h.Civic) asked.Remove(h); else { uses[Array.IndexOf(kit.Houses, h)]++; turn++; }
                    n++;
                    return true;
                }
                int held = list.IndexOf(square);
                if (held >= 0 && Place(label, made, deep, square, squareAt, 0, kit.Landmark, 0f, kit.Fronts[0].SetbackHiM, DepthHiM, false, Child(blockKey, n), true, out float taken))
                {
                    n++;
                    list.Insert(held + 1, new Run { Id = square.Id, Edge = square.Edge, Side = square.Side, Order = square.Order, D2 = square.D2, Front = square.Front, From = squareAt + taken, To = square.To, CornerB = square.CornerB });
                    square.To = squareAt;
                    square.CornerB = false;
                }
                foreach (var run in list)
                    for (int end = 0; end < 2; end++)
                    {
                        if (!(end == 0 ? run.CornerA : run.CornerB)) continue;
                        for (float slide = 0f; slide <= CornerSlideM; slide += NudgeM)
                        {
                            float a = end == 0 ? run.From + slide : run.To - slide;
                            if (!Set(run, a, end, (end == 0) == (run.Side > 0) ? StreetHouse.SideP : StreetHouse.SideN, true, out float f)) continue;
                            if (end == 0) run.From = a + f; else run.To = a - f;
                            break;
                        }
                    }
                foreach (var run in list)
                    for (float a = run.From; run.To - a >= lo;)
                        a += Set(run, a, 0, 0, false, out float f) ? f : NudgeM;
                for (int i = 0; i < made.Count; i++)
                {
                    var plot = made[i];
                    while (plot.Depth + ProbeM <= deep[i])
                    {
                        plot.Depth += ProbeM;
                        bool fits = true;
                        for (int k = 0; k < made.Count && fits; k++) fits = k == i || !Overlap(made[k], plot, RowSlackM);
                        fits = fits && Clear(plot);
                        if (fits) continue;
                        plot.Depth -= ProbeM;
                        break;
                    }
                    made[i] = plot;
                }
                made.Sort((u, v) => u.Edge != v.Edge ? u.Edge.CompareTo(v.Edge) : u.Side != v.Side ? v.Side.CompareTo(u.Side) : u.At.CompareTo(v.At));
                block.First = plots.Count;
                block.Count = made.Count;
                blocks[bi] = block;
                plots.AddRange(made);
            }
            plan.Plots = plots.ToArray();
            plan.Blocks = blocks.ToArray();
            plan.Landmark = Array.FindIndex(plan.Plots, u => u.Landmark);
            return plan;
        }

        static void Lots(TownPlotPlan plan, List<TownBlock> blocks, List<(int block, float frontM, TownFront front)> sides, StreetKit kit)
        {
            var room = new double[sides.Count];
            double all = 0, low = 0, high = 1;
            for (int s = 0; s < room.Length; s++) all += room[s] = RoomShare * sides[s].frontM / kit.LotM(sides[s].front);
            plan.Lots = (int)Math.Min(plan.Wanted, all);
            double Given(double by)
            {
                double sum = 0;
                for (int s = 0; s < room.Length; s++) sum += room[s] * Math.Min(1, by * sides[s].front.Fill);
                return sum;
            }
            while (high < 1024 && Given(high) < plan.Lots) high *= 2;
            for (int k = 0; k < 48; k++)
            {
                double mid = 0.5 * (low + high);
                if (Given(mid) < plan.Lots) low = mid; else high = mid;
            }
            var lots = new double[blocks.Count];
            for (int s = 0; s < room.Length; s++) lots[sides[s].block] += room[s] * Math.Min(1, high * sides[s].front.Fill);
            var left = new List<(double part, int block)>();
            int given = 0;
            for (int b = 0; b < lots.Length; b++)
            {
                var block = blocks[b];
                block.Lots = (int)Math.Floor(lots[b]);
                blocks[b] = block;
                given += block.Lots;
                left.Add((lots[b] - Math.Floor(lots[b]), b));
            }
            left.Sort((u, v) => u.part != v.part ? v.part.CompareTo(u.part) : u.block.CompareTo(v.block));
            for (int k = 0; k < plan.Lots - given && k < left.Count; k++)
            {
                var block = blocks[left[k].block];
                block.Lots++;
                blocks[left[k].block] = block;
            }
        }
    }
}
