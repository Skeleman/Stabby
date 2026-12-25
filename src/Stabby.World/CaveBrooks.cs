using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class CaveBrook
    {
        public const int Spring = 0, Pool = 1, Sink = 2, Plunge = 3, Stride = 6;
        public const int Upwell = 0, Inflow = 1, Wall = 2;
        public int Graph, End, Outlet = -1, Fall = -1, Source;
        public float Flow, BasinX, BasinZ, BasinReach, PoolR, HeadX, HeadZ, HeadReach, HeadLevel, LipX, LipY, LipZ;
        public float[] Points, Tops;
        public int[] Nodes;

        public int Rows => Points.Length / Stride;
        public string EndName => End switch { Spring => "spring", Pool => "pool", Sink => "sink", Plunge => "plunge", _ => "end kind " + End };
    }

    public static class CaveBrooks
    {
        public const float RowM = 1f, DepthM = 0.25f, MinRunM = 30f, MinRainMm = 300f, CatchmentM2 = 250000f, Infiltration = 0.3f;
        public const float HalfPerRootFlow = 12f, MinHalfM = 0.35f, MaxHalfM = 1.2f, FloorShare = 0.4f, PoolInsetM = 0.3f, PoolSkimM = 0.02f;
        public const float TaperM = 6f, TaperFloor = 0.2f, KnotM = 7f, WidthSwing = 0.35f, WanderShare = 0.6f, BuryMinM = 0.04f, BuryMaxM = 0.22f, HugM = 8f, Spread = 1.5f;
        public const float SpillProbeM = 0.5f, SpillReachM = 2f;
        public const float RecessM = 0.2f, BedM = 0.5f, BankPadM = 0.2f, BankRun = 1f, ChannelRound = 0.2f, EdgeInM = 0.05f, ChannelLumpM = 0.04f, BankOutM = 0.3f, FineStepM = 0.5f, MeshPadM = 0.02f;
        public const int Raw = 5;
        const int ChannelRows = 2, SpillRows = 12;
        const float SecondsPerYear = 31557600f;

        public const float SinkHoleM = 0.75f, SinkOffM = 1.7f, SinkNarrow = 0.6f, SinkClearM = Underground.ClearSide + SinkHoleM + 0.15f, SinkTopM = 0.15f, SinkLeanM = 1f, SinkDeepM = 3f, SinkLumps = 0.08f, SinkProbeM = 0.5f;
        public const float HeadMinR = 1.2f, HeadMaxR = 2.2f, HeadClearM = 0.5f, HeadGatherM = 6f, InflowMinM = 1.5f, InflowMaxM = 9f, InflowHoleM = 0.45f, InflowInM = 0.3f, InflowUpM = 2.5f, InflowLipM = 0.8f, InflowLumps = 0.1f, InflowWallM = 0.6f, InflowWidthM = 0.5f, HeadDipM = 1f;
        public const float WallMaxM = 10f, WallStepM = 0.25f, WallUpM = 0.4f, WallHoleM = 0.35f, WallOutM = 0.3f, WallInM = 0.25f, WallDeepM = 2.5f, WallRiseM = 0.3f, WallSinkM = 0.08f, WallLeadM = 1.5f, WallLumps = 0.1f, WallLookM = 2f, WallSlackM = 0.05f, WallDropM = 0.3f, WallSteep = 0.4f;
        static readonly float[] HeadAlong = { 0.5f, 0.25f, 0.75f, 0f }, HeadInM = { 0f, 2f, 4f };
        public const float PlungeChance = 0.5f, PlungeRoomR = 20f, PlungeHoleM = 2.2f, PlungeOffM = 5f, PlungeDropMinM = 3.5f, PlungeDropMaxM = 4.5f, PlungeScanM = 3f, PlungeDeepM = 12f, PlungeStepM = 0.25f, PlungeLipM = 0.25f, PlungeLumpM = 0.15f, PlungeProbeM = 0.5f, PlungeFar = 0.6f, PlungeClearM = Underground.ClearSide + PlungeHoleM + 0.15f;

        public static CaveBrook[] Build(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, CaveGraph[] caves)
        {
            edits = Array.FindAll(edits, e => !Channel(e));
            var list = Traces(w, detail, edits, caves);
            if (list.Count == 0) return list.ToArray();
            var floor = new Floor { Ground = new DetailGround { Detail = detail }, Grid = new EditGrid(edits, w.Config.Size * w.Config.CellMeters) };
            var kept = new List<CaveBrook>(list.Count);
            foreach (var s in list)
            {
                var r = Rng.Stream(w.Config.Seed ^ Rng.Mix((ulong)s.Graph), "cave-brooks");
                var keep = r;
                int rows = s.Points.Length / Raw;
                var pts = Shape(s, s.Points, rows, floor, ref r, out s.Tops);
                bool walled = false;
                var spilled = s.End == CaveBrook.Spring ? Spill(s.Points, caves[s.Graph].Nodes[s.Nodes[s.Nodes.Length - 1]], pts[pts.Length - CaveBrook.Stride + 1], floor, out walled) : null;
                if (walled) continue;
                if (spilled != null)
                {
                    r = keep;
                    pts = Shape(s, spilled, rows, floor, ref r, out s.Tops);
                }
                s.Points = pts;
                kept.Add(s);
            }
            return kept.ToArray();
        }

        public static FeatureEdit[] Sinks(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, CaveGraph[] caves)
        {
            var holes = new List<FeatureEdit>();
            float cm = w.Config.CellMeters;
            foreach (var s in Traces(w, detail, edits, caves))
            {
                var end = caves[s.Graph].Nodes[s.Nodes[s.Nodes.Length - 1]];
                if (s.End == CaveBrook.Plunge)
                {
                    int c = s.Fall * Raw;
                    holes.Add(Shaft(w, s.Graph, s.Points[c], s.Points[c + 2], s.Points[c + 1]));
                    continue;
                }
                if (s.End != CaveBrook.Sink) continue;
                int last = s.Points.Length - Raw;
                float x = s.Points[last], z = s.Points[last + 2], tx = x - end.X, tz = z - end.Z, tl = (float)Math.Sqrt(tx * tx + tz * tz);
                if (tl < 1e-3f) continue;
                tx /= tl; tz /= tl;
                float r = SinkHoleM / Features.CaveHollow;
                var hole = new FeatureEdit
                {
                    Kind = FeatureEdit.Carve, Shape = FeatureEdit.Sink, R = r, N = SinkLumps * r,
                    Ax = x, Ay = end.Y - SinkTopM, Az = z,
                    Bx = x + tx * SinkLeanM, By = end.Y - SinkDeepM, Bz = z + tz * SinkLeanM,
                    S = Rng.Stream(w.Config.Seed ^ Rng.Mix((ulong)s.Graph), "cave-sinks").NextFloat(),
                }.Finer();
                if (Features.Inside(hole, cm)) holes.Add(hole);
            }
            return holes.ToArray();
        }

        public static FeatureEdit[] Heads(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, CaveGraph[] caves)
        {
            var made = new List<FeatureEdit>();
            Traces(w, detail, edits, caves, made);
            return made.ToArray();
        }

        static List<CaveBrook> Traces(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, CaveGraph[] caves, List<FeatureEdit> made = null)
        {
            var list = new List<CaveBrook>();
            if (caves == null || w.Climate == null) return list;
            var rock = new Rocks { Ground = new DetailGround { Detail = detail }, Grid = new EditGrid(Array.FindAll(edits, e => e.CaveCarve), w.Config.Size * w.Config.CellMeters) };
            for (int gi = 0; gi < caves.Length; gi++)
            {
                var g = caves[gi];
                if (Mines.IsMine(g) || DungeonLinks.IsLink(g) || ObjectField.IsTunnel(g)) continue;
                var order = new List<int>();
                for (int k = 0; k < g.Nodes.Count; k++) if (!g.Nodes[k].Entrance) order.Add(k);
                order.Sort((a, b) => g.Nodes[b].Y.CompareTo(g.Nodes[a].Y) != 0 ? g.Nodes[b].Y.CompareTo(g.Nodes[a].Y) : a.CompareTo(b));
                foreach (int src in order)
                {
                    var s = Trace(w, rock, edits, caves, gi, src);
                    if (s == null) continue;
                    if (made != null ? !Seat(w, rock, edits, caves, gi, src, s, made) : !Headed(edits, g.Nodes[src], s)) continue;
                    list.Add(s);
                    break;
                }
            }
            return list;
        }

        public static bool Channel(FeatureEdit e) => e.Kind == FeatureEdit.Carve && e.Shape == FeatureEdit.Spring && (e.Bx != e.Ax || e.Bz != e.Az);

        public static FeatureEdit[] Channels(GeneratedWorld w, CaveBrook[] brooks)
        {
            var list = new List<FeatureEdit>();
            foreach (var s in brooks)
            {
                var r = Rng.Stream(w.Config.Seed ^ Rng.Mix((ulong)s.Graph), "cave-brook-channels");
                float seed = r.NextFloat();
                var q = s.Points;
                int rows = s.Rows, st = CaveBrook.Stride;
                float pool = s.End == CaveBrook.Pool ? q[(rows - 1) * st + 1] + PoolSkimM : float.MinValue;
                int stop = s.End == CaveBrook.Plunge ? s.Fall : rows;
                var banks = Banks(q, stop, pool);
                for (int a = 0, b; a < stop - 1; a = b)
                {
                    b = Math.Min(a + ChannelRows, stop - 1);
                    float inner = Fit(q, banks, a, b), one = Fit(q, banks, a, a + 1);
                    if (Math.Min(one, BedM + EdgeInM) > inner) { inner = one; b = a + 1; }
                    int oa = a * st, ob = b * st;
                    float wa = q[oa + 1], wb = q[ob + 1], half = Math.Max(EdgeInM, inner - EdgeInM);
                    float rise = Math.Max(s.Tops[a] - wa, s.Tops[b] - wb);
                    float ex = Math.Min(Math.Abs(q[oa] - s.BasinX), Math.Abs(q[ob] - s.BasinX)), ez = Math.Min(Math.Abs(q[oa + 2] - s.BasinZ), Math.Abs(q[ob + 2] - s.BasinZ));
                    float near = s.BasinReach + ObjectField.PoolPadM + half + BankRun * Math.Max(rise, 2f * FeatureEdit.MinMeshSteps * FineStepM) + ChannelRound;
                    float dry = ex < near && ez < near ? pool : float.MinValue;
                    if (Head(s, q[oa], q[oa + 2], half, rise) || Head(s, q[ob], q[ob + 2], half, rise)) dry = Math.Max(dry, s.HeadLevel + 2f * PoolSkimM);
                    float sink = Math.Max(0f, Math.Min(Math.Min(BedM, half), Math.Min(wa, wb) - dry));
                    var e = Cut(q[oa], q[oa + 2], wa, half, ref rise, sink, seed);
                    e.W += Math.Max(0f, FeatureEdit.MinMeshSteps * FineStepM + MeshPadM - e.Thick);
                    e.Bx = q[ob];
                    e.Bz = q[ob + 2];
                    e.By = e.Ay + wb - wa;
                    list.Add(e.Finer());
                }
            }
            return list.ToArray();
        }

        static bool Head(CaveBrook s, float x, float z, float half, float rise)
        {
            float near = s.HeadReach + ObjectField.PoolPadM + half + BankRun * Math.Max(rise, 2f * FeatureEdit.MinMeshSteps * FineStepM) + ChannelRound;
            return s.HeadReach > 0f && Math.Abs(x - s.HeadX) < near && Math.Abs(z - s.HeadZ) < near;
        }

        static FeatureEdit Cut(float x, float z, float wa, float half, ref float rise, float sink, float seed)
        {
            rise = Math.Max(rise, 2f * FeatureEdit.MinMeshSteps * FineStepM + MeshPadM - sink);
            float grow = ChannelRound * (1f - Features.CaveHollow);
            return ObjectField.Disc(FeatureEdit.Carve, x, z, wa + rise, wa - sink - grow, half + BankRun * rise, ChannelRound, -BankRun, 0f, ChannelLumpM, seed, 0f, 0f);
        }

        static List<(int Row, float X, float Z)> Banks(float[] q, int stop, float pool)
        {
            int st = CaveBrook.Stride;
            var banks = new List<(int Row, float X, float Z)>();
            for (int m = 0; m < stop; m++)
            {
                int o = m * st, a = Math.Max(m - 1, 0) * st, b = Math.Min(m + 1, q.Length / st - 1) * st;
                float nx = q[b] - q[a], nz = q[b + 2] - q[a + 2], nl = (float)Math.Sqrt(nx * nx + nz * nz), r = q[o + 3] + BankOutM;
                if (nl <= 0f || q[o + 1] <= pool) continue;
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = q[o] - side * nz / nl * r, z = q[o + 2] + side * nx / nl * r;
                    bool wet = false;
                    for (int j = 0; j < (stop - 1) * st && !wet; j += st)
                        wet = Math.Abs(q[j + 1] - q[o + 1]) <= BuryMinM && Segment(x, z, q[j], q[j + 2], q[j + st], q[j + st + 2], out _) < Math.Min(q[j + 3], q[j + st + 3]);
                    if (!wet) banks.Add((m, x, z));
                }
            }
            return banks;
        }

        static float Fit(float[] q, List<(int Row, float X, float Z)> banks, int a, int b)
        {
            int st = CaveBrook.Stride, oa = a * st, ob = b * st;
            float wa = q[oa + 1], wb = q[ob + 1], inner = Math.Min(q[oa + 3], q[ob + 3]);
            foreach (var (m, x, z) in banks)
            {
                if (m == a || m == b) continue;
                float d = Segment(x, z, q[oa], q[oa + 2], q[ob], q[ob + 2], out float t);
                inner = Math.Min(inner, d - BankOutM - BankRun * Math.Max(0f, q[m * st + 1] - (wa + (wb - wa) * t)));
            }
            return inner;
        }

        public static int CellOf(GeneratedWorld w, float x, float z)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            int i = Math.Min(n - 1, Math.Max(0, (int)(x / cm + 0.5f))), j = Math.Min(n - 1, Math.Max(0, (int)(z / cm + 0.5f)));
            return j * n + i;
        }

        public static bool Open(GeneratedWorld w, CaveNode n) => !n.Entrance || !w.Sea[CellOf(w, n.X, n.Z)];

        public static int Lower(GeneratedWorld w, CaveGraph g, int at, ICollection<int> seen, out CaveEdge via)
        {
            int best = -1;
            via = null;
            foreach (var e in g.Edges)
            {
                int o = e.A == at ? e.B : e.B == at ? e.A : -1;
                if (o < 0 || seen.Contains(o) || !(g.Nodes[o].Y < g.Nodes[at].Y) || !Open(w, g.Nodes[o])) continue;
                if (best < 0 || g.Nodes[o].Y < g.Nodes[best].Y) { best = o; via = e; }
            }
            return best;
        }

        static CaveBrook Trace(GeneratedWorld w, Rocks rock, FeatureEdit[] edits, CaveGraph[] caves, int gi, int src)
        {
            var g = caves[gi];
            if (g.Obsidian) return null;
            var start = g.Nodes[src];
            float rain = w.Climate.PrecipitationMm[CellOf(w, start.X, start.Z)];
            if (rain < MinRainMm) return null;
            float flow = rain / 1000f * CatchmentM2 * Infiltration / SecondsPerYear;
            float half = Math.Min(MaxHalfM, Math.Max(MinHalfM, HalfPerRootFlow * (float)Math.Sqrt(flow)));
            var pts = new List<float>();
            var nodes = new List<int> { src };
            float surface = float.MaxValue, run = 0f;
            int at = src, end = CaveBrook.Sink, fall = -1;
            FeatureEdit basin = default;
            bool pooled = false;
            while (true)
            {
                if (at != src && Basin(edits, g.Nodes[at], out basin)) { end = CaveBrook.Pool; pooled = true; break; }
                if (at != src && Ledge(w, rock, edits, caves, gi, at, pts, ref surface, out fall)) { end = CaveBrook.Plunge; break; }
                if (at != src && g.Nodes[at].Entrance) { end = CaveBrook.Spring; break; }
                int next = Lower(w, g, at, nodes, out var edge);
                if (next < 0) break;
                float room = 1.183f * Features.CaveHollow * edge.R;
                Leg(pts, Path(g, edge, at), Math.Min(half, FloorShare * room), room, ref surface, ref run);
                nodes.Add(next);
                at = next;
            }
            if (run < MinRunM || pts.Count < 2 * Raw) return null;
            if (pooled) Inlet(pts, basin, ref surface);
            if (end == CaveBrook.Sink && !Drain(pts, g, g.Nodes[at], ref surface)) return null;
            return new CaveBrook
            {
                Graph = gi, End = end, Flow = flow, Points = pts.ToArray(), Nodes = nodes.ToArray(), Fall = fall, PoolR = fall > 0 ? Hydrology.PlungePool(pts[(fall - 1) * Raw + 1] - pts[fall * Raw + 1], flow, 2 * pts[(fall - 1) * Raw + 3], pts[(fall - 1) * Raw + 3], 0, PlungeHoleM, out _) : 0f,
                Outlet = end == CaveBrook.Spring ? CellOf(w, g.Nodes[at].X, g.Nodes[at].Z) : -1,
                BasinX = basin.Ax, BasinZ = basin.Az, BasinReach = pooled ? Underground.BasinReach(basin) : 0f,
            };
        }

        static bool Ledge(GeneratedWorld w, Rocks rock, FeatureEdit[] edits, CaveGraph[] caves, int gi, int at, List<float> pts, ref float surface, out int fall)
        {
            fall = -1;
            var g = caves[gi];
            var n = g.Nodes[at];
            float big = 0f, hx = 0f, hz = 0f;
            foreach (var e in edits)
                if (e.Kind == FeatureEdit.Carve && FeatureEdit.IsRoom(e.Shape) && Math.Abs(e.Ax - n.X) < 1e-2f && Math.Abs(e.Az - n.Z) < 1e-2f && e.R > big) { big = e.R; hx = e.Bx - e.Ax; hz = e.Bz - e.Az; }
            if (!n.Hall && big < PlungeRoomR) return false;
            var r = Rng.Stream(w.Config.Seed ^ Rng.Mix(((ulong)gi << 20) ^ (ulong)at), "cave-brook-ledges");
            if (r.NextFloat() >= PlungeChance) return false;
            float drop = r.Range(PlungeDropMinM, PlungeDropMaxM), hl = (float)Math.Sqrt(hx * hx + hz * hz);
            if (hl < 1e-3f) return false;
            hx /= hl; hz /= hl;
            const float Diag = 0.70710678f;
            float[] ways = { hx, hz, Diag * (hx - hz), Diag * (hz + hx), Diag * (hx + hz), Diag * (hz - hx), -hz, hx, hz, -hx };
            float wet = Math.Min(surface, Wet(rock, pts));
            float ring = PlungeHoleM + PlungeProbeM, lip = PlungeOffM - PlungeHoleM - PlungeLipM;
            for (int k = 0; k < ways.Length; k += 2)
            {
                float cx = n.X + ways[k] * PlungeOffM, cz = n.Z + ways[k + 1] * PlungeOffM, lx = n.X + ways[k] * lip, lz = n.Z + ways[k + 1] * lip;
                if (Clear(caves, cx, cz) < PlungeClearM) continue;
                float lf = float.NaN;
                if (!rock.At(lx, n.Y + PlungeScanM, lz))
                    for (float y = n.Y + PlungeScanM; y >= n.Y - PlungeDeepM; y -= PlungeStepM)
                        if (rock.At(lx, y, lz)) { lf = y; break; }
                if (float.IsNaN(lf)) continue;
                float pool = Math.Min(lf, wet - DepthM) - RecessM - PlungeStepM - drop, low = pool - PlungeHoleM - PlungeProbeM;
                var sh = Shaft(w, gi, cx, cz, pool);
                if (!Features.Inside(sh, w.Config.CellMeters) || Crowded(edits, sh)) continue;
                bool solid = true;
                for (float y = pool + PlungeProbeM; y >= low && solid; y -= 1f)
                    solid = (y >= pool - PlungeHoleM || rock.At(cx, y, cz)) && rock.At(cx + ring, y, cz) && rock.At(cx - ring, y, cz) && rock.At(cx, y, cz + ring) && rock.At(cx, y, cz - ring);
                if (!solid) continue;
                int last = pts.Count - Raw;
                float x0 = pts[last], z0 = pts[last + 2], half = pts[last + 3], room = pts[last + 4], go = (float)Math.Sqrt((lx - x0) * (lx - x0) + (lz - z0) * (lz - z0));
                int steps = Math.Max(1, (int)Math.Ceiling(go / RowM));
                for (int t = 1; t <= steps; t++)
                {
                    float f = (float)t / steps;
                    Row(pts, x0 + (lx - x0) * f, lf + DepthM, z0 + (lz - z0) * f, half, room, ref surface);
                }
                fall = pts.Count / Raw;
                Row(pts, cx, pool, cz, half, room, ref surface);
                Row(pts, cx + ways[k] * PlungeFar * PlungeHoleM, pool, cz + ways[k + 1] * PlungeFar * PlungeHoleM, half, room, ref surface);
                return true;
            }
            return false;
        }

        static float Wet(Rocks rock, List<float> pts)
        {
            var floor = new Floor { Ground = rock.Ground, Grid = rock.Grid };
            float wet = float.MaxValue;
            for (int o = 0, rows = pts.Count / Raw; o < rows * Raw; o += Raw)
            {
                int a = Math.Max(o - Raw, 0), b = Math.Min(o + Raw, (rows - 1) * Raw);
                float tx = pts[b] - pts[a], tz = pts[b + 2] - pts[a + 2], tl = (float)Math.Sqrt(tx * tx + tz * tz);
                float px = tl > 0f ? -tz / tl : 0f, pz = tl > 0f ? tx / tl : 0f, raised = pts[o + 1], reach = Spread * (1f + WidthSwing) * pts[o + 3] + BankOutM;
                for (int j = -2; j <= 2; j++)
                {
                    float f = floor.At(pts[o] + 0.5f * j * reach * px, pts[o + 2] + 0.5f * j * reach * pz, raised, HugM);
                    if (f > raised - HugM && f < raised + 1f) wet = Math.Min(wet, f + DepthM);
                }
            }
            return wet;
        }

        struct Rocks
        {
            public DetailGround Ground;
            public EditGrid Grid;

            public bool At(float x, float y, float z) => Walk.Solid(Ground, Grid.Cell(x, z), Features.LatticeStepM, x, y, z) > 0f;
        }

        public static bool PlungeShaft(FeatureEdit e) => e.Kind == FeatureEdit.Carve && e.Shape == FeatureEdit.Sink && e.R == PlungeHoleM / Features.CaveHollow && e.N == PlungeLumpM;

        public static bool InShaft(IList<FeatureEdit> near, float x, float y, float z)
        {
            foreach (var e in near)
                if (PlungeShaft(e) && e.Apply(1f, x, y, z) < 0f) return true;
            return false;
        }

        static FeatureEdit Shaft(GeneratedWorld w, int gi, float x, float z, float pool)
        {
            float r = PlungeHoleM / Features.CaveHollow;
            return new FeatureEdit
            {
                Kind = FeatureEdit.Carve, Shape = FeatureEdit.Sink, R = r, N = PlungeLumpM,
                Ax = x, Ay = pool + PlungeDropMaxM + PlungeHoleM, Az = z, Bx = x, By = pool, Bz = z,
                S = Rng.Stream(w.Config.Seed ^ Rng.Mix((ulong)gi), "cave-sinks").NextFloat(),
            }.Finer();
        }

        static bool Seat(GeneratedWorld w, Rocks rock, FeatureEdit[] edits, CaveGraph[] caves, int gi, int src, CaveBrook b, List<FeatureEdit> made)
        {
            var n = caves[gi].Nodes[src];
            var holds = new List<FeatureEdit>();
            FeatureEdit room = default;
            float big = 0f;
            foreach (var e in edits)
            {
                if (e.Kind != FeatureEdit.Carve) continue;
                if (FeatureEdit.IsRoom(e.Shape) && Underground.Same(e.Ax, e.Az, n.X, n.Z) && e.R > big) { big = e.R; room = e; }
                else if (e.Shape == FeatureEdit.Cave && (Underground.Same(e.Ax, e.Az, n.X, n.Z) || Underground.Same(e.Bx, e.Bz, n.X, n.Z))) holds.Add(Underground.Same(e.Ax, e.Az, n.X, n.Z) ? e : Flip(e));
            }
            if (big > 0f) holds.Insert(0, room);
            if (holds.Count == 0) return Spring(w, rock, edits, caves, gi, b, made);
            float m = HeadGatherM, x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
            foreach (var h in holds) { x0 = Math.Min(x0, h.MinX); x1 = Math.Max(x1, h.MaxX); z0 = Math.Min(z0, h.MinZ); z1 = Math.Max(z1, h.MaxZ); }
            var near = new List<FeatureEdit>();
            foreach (var o in edits)
                if (o.MaxX >= x0 - m && o.MinX <= x1 + m && o.MaxZ >= z0 - m && o.MinZ <= z1 + m) near.Add(o);
            if (Basin(edits, n, out var basin))
            {
                if (!Feeds(b, Underground.BasinLevel(basin))) return false;
                Inflow(w, rock, near, gi, basin, made);
                return true;
            }
            var keep = new List<FeatureEdit>(made);
            foreach (var o in near)
                if (PoolDisc(o)) keep.Add(o);
            var r = new Rng(Rng.Mix(Rng.Stream(w.Config.Seed, "cave-brook-heads").NextU64() ^ (ulong)gi));
            float rp = r.Range(HeadMinR, HeadMaxR), depth = r.Range(Underground.PoolMinDepthM, Underground.PoolMaxDepthM), seed = r.NextFloat();
            var list = new EditArray { Items = near.ToArray() };
            for (int i = 0; i < holds.Count; i++)
            {
                var c = holds[i];
                bool tunnel = big == 0f || i > 0;
                float ex = c.Bx - c.Ax, ez = c.Bz - c.Az, len = (float)Math.Sqrt(ex * ex + ez * ez);
                foreach (float a in tunnel ? HeadInM : HeadAlong)
                {
                    float t = tunnel ? (len > 0f ? Math.Min(1f, a / len) : 0f) : a;
                    float x = c.Ax + ex * t, z = c.Az + ez * t, floor = c.Ay + (c.By - c.Ay) * t - c.HoleR;
                    float reach = Underground.PoolReach(rp, floor - Underground.PoolDipM, floor + Underground.PoolTopM);
                    floor = Low(rock, list, x, z, floor, reach + Underground.PoolSealM);
                    float bottom = floor - Underground.PoolDipM - depth;
                    var e = Underground.PoolDisc(x, z, floor, rp, depth, seed);
                    if (!Feeds(b, Underground.BasinLevel(e)) || !Underground.Seated(rock.Ground, list, Features.LatticeStepM, e, floor, reach, bottom, near, 0, keep)) continue;
                    if (Narrows(w, rock.Ground.Detail, edits, caves, made, e)) continue;
                    made.Add(e);
                    Inflow(w, rock, near, gi, e, made);
                    return true;
                }
            }
            return Spring(w, rock, edits, caves, gi, b, made);
        }

        static bool Spring(GeneratedWorld w, Rocks rock, FeatureEdit[] edits, CaveGraph[] caves, int gi, CaveBrook b, List<FeatureEdit> made)
        {
            var p = b.Points;
            int rows = p.Length / Raw, k = 1;
            while (k < rows - 1 && PlanTo(p, k, p[0], p[2]) < WallLookM) k++;
            float x0 = p[0], z0 = p[2], ux = x0 - p[k * Raw], uz = z0 - p[k * Raw + 2], ul = (float)Math.Sqrt(ux * ux + uz * uz), s = Features.LatticeStepM;
            if (rows < 2 || ul <= 0f) return false;
            ux /= ul; uz /= ul;
            var near = new List<FeatureEdit>();
            float m = WallMaxM + WallDeepM + WallHoleM + InflowWallM;
            foreach (var o in edits)
                if (o.Shape != FeatureEdit.Speleothem && o.MaxX >= x0 - m && o.MinX <= x0 + m && o.MaxZ >= z0 - m && o.MinZ <= z0 + m) near.Add(o);
            foreach (var o in made)
                if (o.MaxX >= x0 - m && o.MinX <= x0 + m && o.MaxZ >= z0 - m && o.MinZ <= z0 + m) near.Add(o);
            var list = new EditArray { Items = near.ToArray() };
            float f = Walk.Surface(rock.Ground, list, s, x0, z0, p[1] + 1f, p[1] - HeadDipM), wall = -1f;
            if (float.IsNaN(f)) return false;
            for (float t = WallStepM; t <= WallMaxM; t += WallStepM)
            {
                float x = x0 + ux * t, z = z0 + uz * t;
                if (Walk.Solid(rock.Ground, list, s, x, f + WallUpM, z) >= 0f) { wall = t; break; }
                float g = Walk.Surface(rock.Ground, list, s, x, z, f + WallUpM, f - HeadDipM);
                if (float.IsNaN(g) || g < f - WallSlackM) return false;
                if (g - f > WallSteep * WallStepM) { wall = t; break; }
                f = g;
            }
            if (wall < 0f) return false;
            float back = Math.Max(0f, wall - WallLeadM), lead = Walk.Surface(rock.Ground, list, s, x0 + ux * back, z0 + uz * back, f + WallUpM, f - HeadDipM);
            if (float.IsNaN(lead) || f - lead > WallDropM) return false;
            float level = lead - RecessM, ay = level - WallSinkM + WallHoleM, ring = WallHoleM + InflowWallM;
            if (!Feeds(b, WallLevel(ay))) return false;
            float ax = x0 + ux * (wall - WallOutM), az = z0 + uz * (wall - WallOutM), bx = x0 + ux * (wall + WallDeepM), bz = z0 + uz * (wall + WallDeepM);
            float bed = -1f;
            for (float t = 0f; t <= WallDeepM + InflowWallM; t += 0.25f)
            {
                float x = x0 + ux * (wall + t), z = z0 + uz * (wall + t), y = ay + WallRiseM * Math.Min(1f, t / WallDeepM);
                if (bed < 0f && Walk.Solid(rock.Ground, list, s, x, y, z) > 0f) bed = t;
                if (bed < 0f) { if (t > 0.5f * WallDeepM) return false; continue; }
                if (t < bed + ring) continue;
                if (Walk.Solid(rock.Ground, list, s, x, y, z) <= 0f || Walk.Solid(rock.Ground, list, s, x, y - ring, z) <= 0f
                    || Walk.Solid(rock.Ground, list, s, x - uz * ring, y, z + ux * ring) <= 0f || Walk.Solid(rock.Ground, list, s, x + uz * ring, y, z - ux * ring) <= 0f) return false;
            }
            float r = WallHoleM / Features.CaveHollow;
            var hole = new FeatureEdit
            {
                Kind = FeatureEdit.Carve, Shape = FeatureEdit.Sink, R = r, N = WallLumps * r,
                Ax = ax, Ay = ay, Az = az, Bx = bx, By = ay + WallRiseM, Bz = bz,
                S = new Rng(Rng.Mix(Rng.Stream(w.Config.Seed, "cave-brook-walls").NextU64() ^ (ulong)gi)).NextFloat(),
            }.Finer();
            if (!Features.Inside(hole, w.Config.CellMeters) || Narrows(w, rock.Ground.Detail, edits, caves, made, hole)) return false;
            made.Add(hole);
            return true;
        }

        static bool Narrows(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, CaveGraph[] caves, List<FeatureEdit> made, FeatureEdit hole)
        {
            float cm = w.Config.CellMeters;
            int tile = Features.TileOf(hole, cm);
            var holes = made.FindAll(e => Features.TileOf(e, cm) == tile);
            holes.Add(hole);
            var all = Features.Sunk(Array.FindAll(edits, e => Features.TileOf(e, cm) == tile), holes.ToArray());
            foreach (var g in caves)
                if (g.Tile == tile)
                    foreach (var edge in g.Edges)
                        if (Underground.Along(new[] { hole }, edge).Length > 0 && Underground.Cramped(detail, all, g, edge) != null) return true;
            return false;
        }

        public static bool WallHole(FeatureEdit e) => e.Kind == FeatureEdit.Carve && e.Shape == FeatureEdit.Sink && e.R == WallHoleM / Features.CaveHollow;

        static float WallLevel(float y) => y - WallHoleM + WallSinkM;

        static bool Walled(FeatureEdit[] edits, CaveNode n, CaveBrook s)
        {
            float far = WallMaxM + WallOutM + 1f;
            foreach (var e in edits)
            {
                if (!WallHole(e) || (e.Ax - n.X) * (e.Ax - n.X) + (e.Az - n.Z) * (e.Az - n.Z) > far * far) continue;
                var p = s.Points;
                float ux = e.Bx - e.Ax, uz = e.Bz - e.Az, ul = (float)Math.Sqrt(ux * ux + uz * uz);
                ux /= ul; uz /= ul;
                float hx = e.Ax + ux * (WallOutM + WallInM), hz = e.Az + uz * (WallOutM + WallInM), level = WallLevel(e.Ay);
                if (!Feeds(s, level)) continue;
                float go = PlanTo(p, 0, hx, hz);
                int steps = Math.Max(1, (int)Math.Ceiling(go / RowM));
                var pts = new List<float>(steps * Raw + p.Length);
                for (int t = 0; t < steps; t++)
                {
                    float a = (float)t / steps;
                    pts.Add(hx + (p[0] - hx) * a); pts.Add(level + (p[1] - level) * a); pts.Add(hz + (p[2] - hz) * a); pts.Add(p[3]); pts.Add(p[4]);
                }
                pts.AddRange(p);
                s.Points = pts.ToArray();
                if (s.Fall > 0) s.Fall += steps;
                s.Source = CaveBrook.Wall; s.HeadX = hx; s.HeadZ = hz; s.HeadReach = WallHoleM; s.HeadLevel = level;
                s.LipX = hx; s.LipY = e.Ay; s.LipZ = hz;
                return true;
            }
            return false;
        }

        static float Low(Rocks rock, EditArray list, float x, float z, float floor, float rr)
        {
            float low = floor, s = Features.LatticeStepM;
            for (int p = 0; p < 8; p++)
            {
                ObjectField.FanDir(p, 0.70710678f, out float ux, out float uz);
                float g = Walk.Surface(rock.Ground, list, s, x + ux * rr, z + uz * rr, floor + Underground.PoolTopM, floor - HeadDipM);
                if (!float.IsNaN(g)) low = Math.Min(low, g);
            }
            return low;
        }

        static FeatureEdit Flip(FeatureEdit e)
        {
            (e.Ax, e.Bx) = (e.Bx, e.Ax);
            (e.Ay, e.By) = (e.By, e.Ay);
            (e.Az, e.Bz) = (e.Bz, e.Az);
            return e;
        }

        static void Inflow(GeneratedWorld w, Rocks rock, List<FeatureEdit> near, int gi, FeatureEdit b, List<FeatureEdit> made)
        {
            float x = b.Ax, z = b.Az, level = Underground.BasinLevel(b), s = Features.LatticeStepM;
            var list = new EditArray { Items = near.FindAll(e => e.Shape != FeatureEdit.Speleothem).ToArray() };
            float roof = Underground.Ceiling(rock.Ground, list, s, x, level + 0.5f, z, level + InflowMaxM);
            if (float.IsNaN(roof) || roof - level < InflowMinM || !Underground.Dissolves(list.Items, 0, list.Items.Length, x, roof, z)) return;
            float ring = InflowHoleM + InflowWallM;
            for (float y = roof + 0.5f; y <= roof + InflowUpM + InflowWallM; y += 0.5f)
                if (Walk.Solid(rock.Ground, list, s, x, y, z) <= 0f || Walk.Solid(rock.Ground, list, s, x + ring, y, z) <= 0f || Walk.Solid(rock.Ground, list, s, x - ring, y, z) <= 0f || Walk.Solid(rock.Ground, list, s, x, y, z + ring) <= 0f || Walk.Solid(rock.Ground, list, s, x, y, z - ring) <= 0f) return;
            float r = InflowHoleM / Features.CaveHollow;
            var hole = new FeatureEdit
            {
                Kind = FeatureEdit.Carve, Shape = FeatureEdit.Sink, R = r, N = InflowLumps * r,
                Ax = x, Ay = roof - InflowInM, Az = z, Bx = x, By = roof + InflowUpM, Bz = z,
                S = new Rng(Rng.Mix(Rng.Stream(w.Config.Seed, "cave-brook-inflows").NextU64() ^ (ulong)gi)).NextFloat(),
            }.Finer();
            if (Features.Inside(hole, w.Config.CellMeters)) made.Add(hole);
        }

        public static bool InflowHole(FeatureEdit e) => e.Kind == FeatureEdit.Carve && e.Shape == FeatureEdit.Sink && e.R == InflowHoleM / Features.CaveHollow;

        static bool PoolDisc(FeatureEdit e) => e.Kind == FeatureEdit.Carve && e.Shape == FeatureEdit.Spring && e.F == 0f && e.R == Underground.PoolRound && e.T == -Underground.PoolBank;

        static float PlanTo(float[] p, int k, float x, float z) => (float)Math.Sqrt((p[k * Raw] - x) * (p[k * Raw] - x) + (p[k * Raw + 2] - z) * (p[k * Raw + 2] - z));

        static bool Feeds(CaveBrook s, float level) => s.End != CaveBrook.Pool || level + PoolSkimM >= s.Points[s.Points.Length - Raw + 1];

        static bool Headed(FeatureEdit[] edits, CaveNode n, CaveBrook s)
        {
            if (!Basin(edits, n, out var b)) return Walled(edits, n, s);
            if (!Feeds(s, Underground.BasinLevel(b))) return false;
            float reach = Underground.BasinReach(b), rim = reach - PoolInsetM;
            var p = s.Points;
            int rows = p.Length / Raw, lim = s.Fall > 0 ? s.Fall - 2 : rows - 3, j = 0;
            float span = 2f * (PlanTo(p, 0, b.Ax, b.Az) + reach), along = 0f, best = float.MaxValue;
            for (int k = 0; k <= lim; k++)
            {
                if (k > 0) along += PlanTo(p, k, p[(k - 1) * Raw], p[(k - 1) * Raw + 2]);
                if (along > span) break;
                float d = PlanTo(p, k, b.Ax, b.Az);
                if (d < best) { best = d; j = k; }
            }
            while (j <= lim && PlanTo(p, j, b.Ax, b.Az) < reach + HeadClearM) j++;
            if (j > lim) return false;
            int o = j * Raw;
            float dist = PlanTo(p, j, b.Ax, b.Az), ux = (p[o] - b.Ax) / dist, uz = (p[o + 2] - b.Az) / dist, go = dist - rim;
            int steps = Math.Max(1, (int)Math.Ceiling(go / RowM));
            var pts = new List<float>((steps + rows - j) * Raw);
            for (int t = 0; t < steps; t++)
            {
                float f = rim + go * t / steps;
                pts.Add(b.Ax + ux * f); pts.Add(p[o + 1]); pts.Add(b.Az + uz * f); pts.Add(p[o + 3]); pts.Add(p[o + 4]);
            }
            for (int k = o; k < p.Length; k++) pts.Add(p[k]);
            s.Points = pts.ToArray();
            if (s.Fall > 0) s.Fall += steps - j;
            s.HeadX = b.Ax; s.HeadZ = b.Az; s.HeadReach = reach; s.HeadLevel = Underground.BasinLevel(b);
            foreach (var e in edits)
                if (InflowHole(e) && Underground.Same(e.Ax, e.Az, b.Ax, b.Az)) { s.Source = CaveBrook.Inflow; s.LipX = e.Ax; s.LipY = e.Ay + InflowInM + InflowLipM; s.LipZ = e.Az; }
            return true;
        }

        static bool Basin(FeatureEdit[] edits, CaveNode n, out FeatureEdit basin)
        {
            var rooms = new List<FeatureEdit>();
            foreach (var e in edits)
                if (e.Kind == FeatureEdit.Carve && FeatureEdit.IsRoom(e.Shape) && Underground.Same(e.Ax, e.Az, n.X, n.Z)) rooms.Add(e);
            basin = default;
            float far = HeadInM[HeadInM.Length - 1] + HeadClearM;
            foreach (var e in edits)
                if (rooms.Count > 0 ? Underground.PoolBasin(rooms, e) : PoolDisc(e) && (e.Ax - n.X) * (e.Ax - n.X) + (e.Az - n.Z) * (e.Az - n.Z) <= far * far) { basin = e; return true; }
            return false;
        }

        static List<float> Path(CaveGraph g, CaveEdge e, int from)
        {
            var a = g.Nodes[from];
            var b = g.Nodes[e.A == from ? e.B : e.A];
            var p = new List<float> { a.X, a.Y, a.Z };
            var q = e.Points;
            if (q != null && q.Length >= 3)
            {
                bool flip = Plan(q[0], q[2], a) > Plan(q[q.Length - 3], q[q.Length - 1], a);
                for (int k = 0; k < q.Length / 3; k++)
                {
                    int i = flip ? q.Length - 3 - 3 * k : 3 * k;
                    p.Add(q[i]); p.Add(q[i + 1]); p.Add(q[i + 2]);
                }
            }
            p.Add(b.X); p.Add(b.Y); p.Add(b.Z);
            return p;
        }

        static float Plan(float x, float z, CaveNode n) => (x - n.X) * (x - n.X) + (z - n.Z) * (z - n.Z);

        static void Leg(List<float> pts, List<float> p, float half, float room, ref float surface, ref float run)
        {
            for (int k = 0; k + 3 < p.Count; k += 3)
            {
                float x0 = p[k], y0 = p[k + 1], z0 = p[k + 2], x1 = p[k + 3], y1 = p[k + 4], z1 = p[k + 5];
                float len = (float)Math.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0));
                if (len < 1e-3f) continue;
                int steps = Math.Max(1, (int)Math.Ceiling(len / RowM));
                for (int s = pts.Count == 0 ? 0 : 1; s <= steps; s++)
                {
                    float t = (float)s / steps;
                    Row(pts, x0 + (x1 - x0) * t, y0 + (y1 - y0) * t + DepthM, z0 + (z1 - z0) * t, half, room, ref surface);
                }
                run += len;
            }
        }

        static void Row(List<float> pts, float x, float y, float z, float half, float room, ref float surface)
        {
            surface = Math.Min(surface, y);
            pts.Add(x); pts.Add(surface); pts.Add(z); pts.Add(half); pts.Add(room);
        }

        public static void Inlet(List<float> pts, FeatureEdit basin, ref float surface)
        {
            int last = pts.Count - Raw;
            float x0 = pts[last], z0 = pts[last + 2], half = pts[last + 3], room = pts[last + 4];
            float dx = basin.Ax - x0, dz = basin.Az - z0, d = (float)Math.Sqrt(dx * dx + dz * dz);
            float stop = Underground.BasinReach(basin) - PoolInsetM, go = d - stop;
            float level = Math.Min(surface, Underground.BasinLevel(basin) + PoolSkimM), from = surface;
            int steps = (int)Math.Ceiling(Math.Max(0f, go) / RowM);
            for (int s = 1; s <= steps; s++)
            {
                float t = (float)s / steps;
                Row(pts, x0 + dx / d * go * t, from + (level - from) * t, z0 + dz / d * go * t, half, room, ref surface);
            }
            for (int o = last; o >= 0 && (pts[o] - basin.Ax) * (pts[o] - basin.Ax) + (pts[o + 2] - basin.Az) * (pts[o + 2] - basin.Az) <= stop * stop; o -= Raw) pts[o + 1] = level;
            surface = level;
        }

        public static bool Walled(GeneratedWorld w, TerrainDetail detail, float[] raw, CaveNode mouth, float level)
        {
            Spill(raw, mouth, level, new Floor { Ground = new DetailGround { Detail = detail }, Grid = new EditGrid(Array.Empty<FeatureEdit>(), w.Config.Size * w.Config.CellMeters) }, out bool walled);
            return walled;
        }

        static float[] Spill(float[] raw, CaveNode mouth, float level, Floor floor, out bool walled)
        {
            walled = false;
            float hl = (float)Math.Sqrt(mouth.Hx * mouth.Hx + mouth.Hz * mouth.Hz);
            if (hl < 1e-3f) return null;
            float ox = -mouth.Hx / hl, oz = -mouth.Hz / hl;
            int last = raw.Length - Raw;
            var pts = new List<float>(raw);
            for (int t = 1; t <= SpillRows; t++)
            {
                float x = raw[last] + ox * RowM * t, z = raw[last + 2] + oz * RowM * t;
                bool low = true;
                for (float u = 0f; u <= SpillReachM && low; u += SpillProbeM) low = floor.At(x + ox * u, z + oz * u, level, HugM) <= level;
                if (low && t == 1) return null;
                pts.Add(x); pts.Add(level + RecessM); pts.Add(z); pts.Add(raw[last + 3]); pts.Add(raw[last + 3]);
                if (low) return pts.ToArray();
            }
            walled = true;
            return null;
        }

        static bool Drain(List<float> pts, CaveGraph g, CaveNode n, ref float surface)
        {
            int last = pts.Count - Raw, prev = Math.Max(0, last - 2 * Raw);
            float tx = pts[last] - pts[prev], tz = pts[last + 2] - pts[prev + 2], tl = (float)Math.Sqrt(tx * tx + tz * tz);
            if (tl < 1e-3f) return false;
            tx /= tl; tz /= tl;
            const float Diag = 0.70710678f;
            float[] ways = { tx, tz, Diag * (tx - tz), Diag * (tz + tx), Diag * (tx + tz), Diag * (tz - tx), -tz, tx, tz, -tx };
            for (int k = 0; k < ways.Length; k += 2)
            {
                float hx = n.X + ways[k] * SinkOffM, hz = n.Z + ways[k + 1] * SinkOffM;
                if (Clearance(g, hx, hz) < SinkClearM) continue;
                float x0 = pts[last], z0 = pts[last + 2], half = pts[last + 3], room = pts[last + 4];
                int steps = Math.Max(1, (int)Math.Ceiling(SinkOffM / RowM));
                for (int t = 1; t <= steps; t++)
                {
                    float f = (float)t / steps;
                    Row(pts, x0 + (hx - x0) * f, n.Y + DepthM, z0 + (hz - z0) * f, half + (Math.Min(half, SinkNarrow * SinkHoleM) - half) * f, room, ref surface);
                }
                return true;
            }
            return false;
        }

        static float Clear(CaveGraph[] caves, float x, float z)
        {
            float best = float.MaxValue;
            foreach (var g in caves) best = Math.Min(best, Clearance(g, x, z));
            return best;
        }

        static bool Crowded(FeatureEdit[] edits, FeatureEdit sh)
        {
            float m = PlungeClearM;
            foreach (var e in edits)
                if (e.Kind == FeatureEdit.Carve && e.Shape == FeatureEdit.Spring && e.F == 0f && e.R == Underground.PoolRound && e.T == -Underground.PoolBank && e.MaxX >= sh.MinX - m && e.MinX <= sh.MaxX + m && e.MaxZ >= sh.MinZ - m && e.MinZ <= sh.MaxZ + m && e.MaxY >= sh.MinY - m && e.MinY <= sh.MaxY + m) return true;
            return false;
        }

        static float Clearance(CaveGraph g, float x, float z)
        {
            float best = float.MaxValue;
            foreach (var e in g.Edges)
            {
                var a = g.Nodes[e.A];
                var b = g.Nodes[e.B];
                float px = a.X, pz = a.Z;
                var q = e.Points;
                int m = q == null ? 0 : q.Length / 3;
                for (int k = 0; k <= m; k++)
                {
                    float nx = k < m ? q[3 * k] : b.X, nz = k < m ? q[3 * k + 2] : b.Z;
                    best = Math.Min(best, Segment(x, z, px, pz, nx, nz, out _));
                    px = nx; pz = nz;
                }
            }
            return best;
        }

        static float Segment(float x, float z, float ax, float az, float bx, float bz, out float t)
        {
            float ex = bx - ax, ez = bz - az, ll = ex * ex + ez * ez;
            t = ll > 0f ? Math.Max(0f, Math.Min(1f, ((x - ax) * ex + (z - az) * ez) / ll)) : 0f;
            float dx = x - ax - t * ex, dz = z - az - t * ez;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        struct Floor
        {
            public DetailGround Ground;
            public EditGrid Grid;

            public float At(float x, float z, float surface, float drop = DepthM + 2f * BuryMaxM)
            {
                return Walk.Surface(Ground, Grid.Cell(x, z), Features.LatticeStepM, x, z, surface + 1f, surface - drop);
            }
        }

        static float[] Knots(int n, ref Rng r)
        {
            var k = new float[n];
            for (int i = 0; i < n; i++) k[i] = r.Range(-1f, 1f);
            return k;
        }

        static float Smooth(float[] knots, float s)
        {
            float u = s / KnotM;
            int i = Math.Min(knots.Length - 2, (int)u);
            float t = Math.Min(1f, u - i);
            t = t * t * (3f - 2f * t);
            return knots[i] + (knots[i + 1] - knots[i]) * t;
        }

        static float Ease(float d)
        {
            float t = Math.Min(1f, d / TaperM);
            return t * t * (3f - 2f * t);
        }

        static float[] Shape(CaveBrook s, float[] raw, int spill, Floor floor, ref Rng r, out float[] tops)
        {
            int rows = raw.Length / Raw, end = s.End, fall = s.Fall;
            float rim = s.PoolR, spring = s.HeadLevel + PoolSkimM;
            bool lead = true;
            var along = new float[rows];
            for (int k = 1; k < rows; k++)
            {
                float dx = raw[k * Raw] - raw[(k - 1) * Raw], dz = raw[k * Raw + 2] - raw[(k - 1) * Raw + 2];
                along[k] = along[k - 1] + (float)Math.Sqrt(dx * dx + dz * dz);
            }
            float total = along[Math.Min(spill, rows) - 1], last = raw[(rows - 1) * Raw + 1], stop = fall > 0 ? along[fall - 1] : total;
            float cx = fall > 0 ? raw[fall * Raw] : 0f, cz = fall > 0 ? raw[fall * Raw + 2] : 0f;
            int n = (int)(total / KnotM) + 2;
            var width = Knots(n, ref r);
            var wander = Knots(n, ref r);
            var pts = new float[rows * CaveBrook.Stride];
            tops = new float[rows];
            for (int k = 0; k < rows; k++)
            {
                int o = k * Raw, a = Math.Max(k - 1, 0) * Raw, b = Math.Min(k + 1, rows - 1) * Raw;
                float tx = raw[b] - raw[a], tz = raw[b + 2] - raw[a + 2], tl = (float)Math.Sqrt(tx * tx + tz * tz);
                float px = tl > 0f ? -tz / tl : 0f, pz = tl > 0f ? tx / tl : 0f;
                float head = along[k], tail = end == CaveBrook.Pool ? TaperM : end == CaveBrook.Plunge ? stop - along[k] + 0.5f * TaperM : total - along[k];
                float ease = Ease(Math.Min(head, tail)), still = Ease(Math.Max(0f, Math.Min(head, stop - along[k])));
                float room = raw[o + 4];
                float half = Spread * raw[o + 3] * (TaperFloor + (1f - TaperFloor) * ease) * (1f + WidthSwing * Smooth(width, along[k]));
                float shift = WanderShare * Math.Max(0f, room - raw[o + 3]) * Smooth(wander, along[k]) * still;
                if (fall > 0)
                {
                    float dx = raw[o] - cx, dz = raw[o + 2] - cz;
                    half = k < fall ? Math.Min(half, 0.5f * rim + 0.5f * (stop - along[k])) : (float)Math.Sqrt(Math.Max(0f, rim * rim - dx * dx - dz * dz));
                }
                int p = k * CaveBrook.Stride;
                if (k >= spill) { shift = 0f; half = pts[p - CaveBrook.Stride + 3]; }
                pts[p] = raw[o] + px * shift; pts[p + 2] = raw[o + 2] + pz * shift; pts[p + 3] = half;
            }
            for (int k = 0; k < rows; k++)
            {
                int p = k * CaveBrook.Stride, a = Math.Max(k - 1, 0) * CaveBrook.Stride, b = Math.Min(k + 1, rows - 1) * CaveBrook.Stride;
                float tx = pts[b] - pts[a], tz = pts[b + 2] - pts[a + 2], tl = (float)Math.Sqrt(tx * tx + tz * tz);
                float px = tl > 0f ? -tz / tl : 0f, pz = tl > 0f ? tx / tl : 0f;
                float x = pts[p], z = pts[p + 2], half = pts[p + 3], raised = raw[k * Raw + 1], low = float.MaxValue, high = float.MinValue;
                for (int j = 0; j < 5 && (fall < 0 || k < fall); j++)
                {
                    float off = j == 0 ? 0f : (j < 3 ? half : half + BankOutM) * (j % 2 == 1 ? -1f : 1f), sx = x + off * px, sz = z + off * pz;
                    if (fall > 0 && (sx - cx) * (sx - cx) + (sz - cz) * (sz - cz) < (rim + 0.15f) * (rim + 0.15f)) continue;
                    float f = floor.At(sx, sz, raised, HugM);
                    if (f <= raised - HugM || f >= raised + 1f) continue;
                    low = Math.Min(low, f);
                    high = Math.Max(high, f);
                }
                float surface = fall > 0 && k >= fall ? raised : k >= spill ? float.MaxValue : low < float.MaxValue ? low - RecessM : raised - DepthM - RecessM;
                if (k > 0) surface = Math.Min(surface, pts[(k - 1) * CaveBrook.Stride + 1]);
                if (end == CaveBrook.Pool) surface = Math.Max(surface, last);
                lead = lead && Head(s, x, z, 0f, 0f);
                if (lead) surface = spring;
                pts[p + 1] = surface;
                pts[p + 4] = surface - r.Range(BuryMinM, BuryMaxM);
                pts[p + 5] = surface - r.Range(BuryMinM, BuryMaxM);
                tops[k] = Math.Max(surface + RecessM, high) + BankPadM;
            }
            return pts;
        }
    }
}
