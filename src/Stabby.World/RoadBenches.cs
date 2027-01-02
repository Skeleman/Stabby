using System;
using System.Collections.Generic;
using System.Linq;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float RoadTiltMost = 0.03f, TrailTiltMost = 0.06f, BedClimbMost = 1f, BedStepMost = 1f;
        public const float BenchNodeM = 8f, BenchBank = 1.5f, BenchStepM = 1f, BenchBinM = 16f, BenchStartT = 0.25f;
        public const float RoadBenchCapM = 5f, TrailBenchCapM = 3.5f, RoadBenchEdgeM = 0.5f, TrailBenchEdgeM = 0.3f, LaneBenchEdgeM = 0.3f;
        const float BenchFillM = 1.1f, BenchWantShare = 0.75f, BenchProbeM = 2f, BedProbeM = 1f, RiverByM = 8f, BenchPitchShare = 0.6f, StraightCos = -0.995f, AcuteCos = 0.9f, PartCos = 0.3f, SameSpotM = 0.5f, CornerMost = 1.5f, CornerShare = 0.4f, WaterRimM = 0.05f, BenchMeetM = 0.02f, WaterWallM = 3f, DoorMeetM = 0.5f, PlotDropM = 0.4f, PlotGiveM = 0.15f, DoorGiveM = 0.08f, BenchLeast = 0.5f, BenchLeastGrade = 0.05f, BenchOver = 0.02f, PitchAlong = 0.7f, BenchJoinM = 12f, BedsApartM = 0.1f, StrainShare = 0.95f;
        const float SteepClimb = 0.95f * BedClimbMost, StreetClimbStep = 0.05f;
        const string TooDeep = "too deep", TooSteep = "too steep", TooWet = "water";
        internal const int RoadBenchSmooth = 3;
        const int RoadBenchPasses = 8, TrailBenchPasses = 2, BenchSweeps = 64, PlateTries = 4;

        public static float TiltMost(in RoadSegment s) => RoadClass(s) == 0 ? TrailTiltMost : RoadTiltMost;

        public static bool Trodden(in RoadSegment s) => s.Kind != RoadSegment.Tunnel && s.Kind != RoadSegment.Bridge && s.Kind != RoadSegment.Ford && s.Steps == 0;

        public static bool Benched(in RoadSegment s) => s.Steps == 0 && (s.Kind == RoadSegment.Dirt || s.Kind == RoadSegment.Lane);

        static float BenchWide(in RoadSegment s) => s.HalfWidth + (IsTrail(s) ? TrailBenchEdgeM : s.Kind == RoadSegment.Lane ? LaneBenchEdgeM : RoadBenchEdgeM);

        static float BenchCap(in RoadSegment s) => IsTrail(s) ? TrailBenchCapM : RoadBenchCapM;

        public struct BenchGap
        {
            public int Seg;
            public float From, To;
            public string Why;
        }

        sealed class BenchNode
        {
            public float X, Z, Raw, Most = float.MaxValue, Least = float.MinValue, H, Ax, Az, Pitch, PitchMost, L, Back, W;
            public bool Pinned, Fixed, Kept, Landing, Carried;
            public readonly List<(int piece, bool far)> Arms = new List<(int, bool)>();
            public BenchPad Pad;
        }

        sealed class BenchPiece
        {
            public int Seg, A, B;
            public float From, To, Dx, Dz, Wide, Rise, BackA, BackB, Above, Below, Grade;
            public bool Want, Squeezed, Steep, Deep, Fell, Sheer, Lost, Strain;
            public BenchPad Pad;
            public float Len => To - From;
        }

        sealed class BenchPad
        {
            public FeatureEdit Plot;
            public FeatureEdit[] Edits;
            public string Why;
            public int Hold;
        }

        struct BenchDoor
        {
            public float X, Z, Ground, Above, Below;
        }

        struct BenchLink
        {
            public int Node, Piece, Tries;
            public float Share, Off;
        }

        struct BenchSquare
        {
            public int Seg;
            public float X, Z, R, H, Ux, Uz, Pitch;
            public float At(float x, float z) => H + Pitch * Math.Max(-R, Math.Min(R, (x - X) * Ux + (z - Z) * Uz));
        }

        FeatureEdit[] benches;
        int[] benchStart, benchItems;
        ILookup<int, FeatureEdit> steepBeds;
        List<BenchGap> benchGaps;

        public List<BenchGap> BenchGaps => benchGaps;

        public FeatureEdit[] BenchEdits(FeatureEdit[] existing, FeatureEdit[] pads)
        {
            var segs = Roads();
            var near = Array.FindAll(existing ?? Array.Empty<FeatureEdit>(), e => e.Shape != FeatureEdit.Pad && e.Shape != FeatureEdit.Trail);
            var squares = BenchSquares(segs);
            var nodes = new List<BenchNode>();
            var pieces = BenchPieces(segs, squares, nodes);
            var gaps = new List<BenchGap>();
            var doors = BenchDoors(Array.FindAll(pads, e => e.Kind == FeatureEdit.Carve));
            BenchWants(segs, pieces, nodes, doors, gaps);
            MetreBins.Build(doors.Count, i => new MetreBox { X0 = doors[i].X, Z0 = doors[i].Z, X1 = doors[i].X, Z1 = doors[i].Z }, EditGrid.CellsAcross(worldM), out var doorStart, out var doorItems);
            bool AtDoor(BenchPad pad, BenchNode a, BenchNode b, ref bool moved)
            {
                if (!Blocks(pad, doors, doorStart, doorItems, EditGrid.CellsAcross(worldM), out var d)) return false;
                bool kept = Keep(a, d, pieces) | Keep(b, d, pieces);
                moved |= kept;
                return !kept;
            }
            var links = BenchLinks(pieces, nodes);
            for (bool dropped = true; dropped;)
            {
                do BenchHeights(segs, pieces, nodes, links); while (Closer(segs, pieces, nodes, links));
                BenchJoints(segs, pieces, nodes);
                LetGo(pieces, nodes);
                Workers.For(0, pieces.Count, i => { if (pieces[i].Want) Fit(segs, PiecePlot(pieces[i], nodes, segs), ref pieces[i].Pad, near); });
                Workers.For(0, nodes.Count, i => { if (nodes[i].Landing) Fit(segs, LandingPlot(nodes[i], pieces), ref nodes[i].Pad, near); });
                dropped = false;
                foreach (var p in pieces) p.Deep = Fault(p, nodes) == TooDeep;
                for (int i = 0; i < pieces.Count; i++)
                {
                    var p = pieces[i];
                    if (!p.Want) continue;
                    string why = Fault(p, nodes);
                    BenchNode a = nodes[p.A], b = nodes[p.B];
                    if (why == null && p.Pad.Plot.PadClimb > BedClimbMost) why = TooSteep;
                    if (why == null && (AtDoor(p.Pad, a, b, ref dropped) || a.Landing && AtDoor(a.Pad, a, a, ref dropped) || b.Landing && AtDoor(b.Pad, b, b, ref dropped))) why = "blocks a door";
                    if (why == null) continue;
                    if (p.Deep && (!p.Steep || !Deepest(i, pieces, nodes)))
                    {
                        Steepen(segs, p);
                        dropped = true;
                        continue;
                    }
                    gaps.Add(new BenchGap { Seg = p.Seg, From = p.From, To = p.To, Why = why });
                    p.Want = false;
                    p.Lost = true;
                    p.Sheer = why == TooDeep || why == TooSteep;
                    p.Fell = p.Sheer || why == TooWet;
                    dropped = true;
                }
                dropped |= Separate(pieces, nodes, links, gaps);
                if (dropped) continue;
                LayWalks(PlanWalks(segs, pieces, nodes, near));
                HoldWalls(segs, pieces, nodes, near);
                dropped = RunOuts(segs, pieces, nodes, near, gaps);
            }
            var into = new List<FeatureEdit>();
            foreach (var v in nodes) if (v.Landing) into.AddRange(v.Pad.Edits);
            foreach (var p in pieces) if (p.Want) into.AddRange(p.Pad.Edits);
            foreach (var q in squares)
            {
                BenchPad pad = null;
                Fit(segs, SquarePlot(q), ref pad, near);
                if (pad.Why == null) into.AddRange(pad.Edits);
                else gaps.Add(new BenchGap { Seg = q.Seg, Why = pad.Why });
            }
            foreach (var plot in SeamPlots(pads, into))
            {
                BenchPad pad = null;
                Fit(segs, plot, ref pad, near, (BenchCap(segs[(int)plot.P - 1]) + FeatureEdit.PadSlackM) / FeatureEdit.PadSteepM);
                if (pad.Why == null) into.AddRange(pad.Edits);
            }
            benchGaps = gaps;
            var result = InOrder(into.ToArray(), 0);
            IndexBenches(Array.FindAll(result, e => e.Kind == FeatureEdit.Carve));
            return result;
        }

        static string Fault(BenchPiece p, List<BenchNode> nodes)
        {
            BenchNode a = nodes[p.A], b = nodes[p.B];
            return !p.Want ? null : p.Pad.Why ?? (a.Landing ? a.Pad.Why : null) ?? (b.Landing ? b.Pad.Why : null);
        }

        static (float, float, int) Moved(int i, List<BenchPiece> pieces, List<BenchNode> nodes)
        {
            BenchNode a = nodes[pieces[i].A], b = nodes[pieces[i].B];
            return (Math.Max(Math.Abs(a.H - a.Raw), Math.Abs(b.H - b.Raw)), Math.Abs(a.Raw - b.Raw) / pieces[i].Len, -i);
        }

        static bool Deepest(int i, List<BenchPiece> pieces, List<BenchNode> nodes)
        {
            var own = Moved(i, pieces, nodes);
            foreach (int v in new[] { pieces[i].A, pieces[i].B })
                foreach (var a in nodes[v].Arms)
                    if (a.piece != i && pieces[a.piece].Deep && Moved(a.piece, pieces, nodes).CompareTo(own) > 0) return false;
            return true;
        }

        static bool Blocks(BenchPad pad, List<BenchDoor> doors, int[] start, int[] items, int across, out BenchDoor door)
        {
            door = default;
            if (pad.Why != null) return false;
            foreach (var e in pad.Edits)
            {
                if (e.Kind != FeatureEdit.Carve) continue;
                foreach (int i in new BinIds(start, items, across, e.MinX, e.MinZ, e.MaxX, e.MaxZ))
                {
                    door = doors[i];
                    float h = BenchTo(e, door.X, door.Z, door.Ground);
                    if (h > door.Below + DoorGiveM || Math.Min(h, e.CutTo(door.X, door.Z, door.Ground)) < door.Above - DoorGiveM) return true;
                }
            }
            return false;
        }

        static bool Keep(BenchNode v, in BenchDoor d, List<BenchPiece> pieces)
        {
            float h = Math.Max(d.Above, Math.Min(d.Below, v.H));
            if (v.Pinned || v.Fixed || v.Kept || h == v.H || h > v.Most || h < v.Least || v.Arms.Exists(a => !pieces[a.piece].Want)) return false;
            v.Raw = v.H = h;
            return v.Kept = true;
        }

        static float BenchTo(in FeatureEdit e, float x, float z, float h)
        {
            float p = e.PadGap(x, z, out float top);
            if (p >= e.T) return h;
            float lift = e.H * p / e.T;
            return Math.Max(top - lift, Math.Min(top + lift, h));
        }

        public string TiltCause(in RoadTilt t)
        {
            var s = Roads()[t.Seg];
            if (!Benched(s)) return "class not covered";
            float along = IsSquare(s) ? 0f : (t.X - s.X0) * (s.X1 - s.X0) / Length(s) + (t.Z - s.Z0) * (s.Z1 - s.Z0) / Length(s);
            foreach (var g in benchGaps ?? new List<BenchGap>()) if (g.Seg == t.Seg && along >= g.From && along <= g.To) return g.Why;
            return OnPlot(t.X, t.Z, out _) ? "under a plot" : t.Levelled ? "levelled bed, still tilts" : "no bed";
        }

        static float Length(in RoadSegment s) => (float)Math.Sqrt((s.X1 - s.X0) * (s.X1 - s.X0) + (s.Z1 - s.Z0) * (s.Z1 - s.Z0));

        List<BenchSquare> BenchSquares(RoadSegment[] segs)
        {
            var list = new List<BenchSquare>();
            for (int k = 0; k < segs.Length; k++)
            {
                if (!Benched(segs[k]) || !IsSquare(segs[k])) continue;
                var s = segs[k];
                float tilt = WorldChecks.Plane(s.X0, s.Z0, s.HalfWidth, GroundAt, out float gx, out float gz, out float twist, out float mid), most = BenchWantShare * TiltMost(s);
                if (tilt <= most && twist <= most) continue;
                float ux = tilt > 0f ? gx / tilt : 1f, uz = tilt > 0f ? gz / tilt : 0f;
                list.Add(new BenchSquare { Seg = k, X = s.X0, Z = s.Z0, R = BenchWide(s), H = mid, Ux = ux, Uz = uz, Pitch = Math.Min(tilt, most) });
            }
            return list;
        }

        List<BenchPiece> BenchPieces(RoadSegment[] segs, List<BenchSquare> squares, List<BenchNode> nodes)
        {
            var pieces = new List<BenchPiece>();
            var at = new Dictionary<(int, int), int>();
            int Node(float x, float z)
            {
                var key = ((int)Math.Round(8f * x), (int)Math.Round(8f * z));
                if (at.TryGetValue(key, out int v)) return v;
                nodes.Add(new BenchNode { X = x, Z = z, Raw = GroundAt(x, z) });
                return at[key] = nodes.Count - 1;
            }
            var cuts = new List<(float t, int node)>[segs.Length];
            for (int k = 0; k < segs.Length; k++)
            {
                var s = segs[k];
                if (s.Kind == RoadSegment.Yard || s.Kind == RoadSegment.Path || IsSquare(s)) continue;
                for (int end = 0; end < 2; end++)
                {
                    float x = end == 0 ? s.X0 : s.X1, z = end == 0 ? s.Z0 : s.Z1;
                    int v = Node(x, z);
                    if (!Benched(s)) { nodes[v].Pinned = true; continue; }
                    foreach (int o in RoadsNear(x, z, 0f))
                    {
                        var r = segs[o];
                        float dx = r.X1 - r.X0, dz = r.Z1 - r.Z0, len = (float)Math.Sqrt(dx * dx + dz * dz);
                        if (o == k || !Benched(r) || len <= 0f) continue;
                        float t = ((x - r.X0) * dx + (z - r.Z0) * dz) / len, off = Math.Abs((x - r.X0) * dz - (z - r.Z0) * dx) / len;
                        if (t > r.HalfWidth && t < len - r.HalfWidth && off < r.HalfWidth) (cuts[o] ??= new List<(float, int)>()).Add((t, v));
                    }
                }
            }
            for (int k = 0; k < segs.Length; k++)
                for (int end = 0; end < 2; end++)
                    Split(k, end == 0);
            void Split(int k, bool start)
            {
                var s = segs[k];
                if (!Benched(s) || IsSquare(s)) return;
                float x = start ? s.X0 : s.X1, z = start ? s.Z0 : s.Z1, len = Length(s), ux = (start ? s.X1 - s.X0 : s.X0 - s.X1) / len, uz = (start ? s.Z1 - s.Z0 : s.Z0 - s.Z1) / len;
                foreach (int o in RoadsNear(x, z, 0f))
                {
                    var r = segs[o];
                    if (o == k || !Benched(r) || IsSquare(r)) continue;
                    int own = Node(x, z);
                    bool first = Node(r.X0, r.Z0) == own, joins = first || Node(r.X1, r.Z1) == own;
                    if (!joins && !(cuts[o]?.Exists(c => c.node == own) ?? false)) continue;
                    float span = Length(r), cos = (ux * (r.X1 - r.X0) + uz * (r.Z1 - r.Z0)) / span;
                    cos = !joins ? Math.Abs(cos) : first ? cos : -cos;
                    float sin = (float)Math.Sqrt(Math.Max(0f, 1f - cos * cos));
                    float t = (BenchWide(r) + BenchWide(s) * cos) / Math.Max(sin, 1e-3f);
                    if (cos <= PartCos || t <= CornerShare * BenchNodeM || t >= len - s.HalfWidth || t * cos > span) continue;
                    nodes.Add(new BenchNode { X = x + ux * t, Z = z + uz * t, Raw = GroundAt(x + ux * t, z + uz * t) });
                    (cuts[k] ??= new List<(float, int)>()).Add((start ? t : len - t, nodes.Count - 1));
                }
            }
            for (int k = 0; k < segs.Length; k++)
            {
                var s = segs[k];
                if (!Benched(s) || IsSquare(s)) continue;
                float dx = s.X1 - s.X0, dz = s.Z1 - s.Z0, len = (float)Math.Sqrt(dx * dx + dz * dz), ux = dx / len, uz = dz / len;
                var stops = new List<(float t, int node, bool inside)> { (0f, Node(s.X0, s.Z0), false) };
                if (cuts[k] != null)
                {
                    cuts[k].Sort((a, b) => a.t != b.t ? a.t.CompareTo(b.t) : a.node.CompareTo(b.node));
                    foreach (var (t, v) in cuts[k]) if (t - stops[stops.Count - 1].t > s.HalfWidth) stops.Add((t, v, false));
                }
                stops.Add((len, Node(s.X1, s.Z1), false));
                foreach (var q in squares)
                {
                    if (!Crosses(q, s.X0, s.Z0, ux, uz, len, out float t0, out float t1)) continue;
                    stops.RemoveAll(p => p.t >= t0 && p.t <= t1);
                    foreach (var (t, enters) in new[] { (t0, true), (t1, false) })
                    {
                        if (t <= 0f || t >= len) continue;
                        float x = s.X0 + ux * t, z = s.Z0 + uz * t;
                        nodes.Add(new BenchNode { X = x, Z = z, Raw = q.At(x, z), Fixed = true });
                        stops.Add((t, nodes.Count - 1, enters));
                    }
                    stops.Sort((a, b) => a.t.CompareTo(b.t));
                }
                for (int i = 0; i + 1 < stops.Count; i++)
                {
                    if (stops[i].inside) continue;
                    float from = stops[i].t, span = stops[i + 1].t - from;
                    int n = Math.Max(1, (int)Math.Round(span / BenchNodeM)), last = stops[i].node;
                    for (int j = 1; j <= n; j++)
                    {
                        float to = from + span * j / n;
                        int v = stops[i + 1].node;
                        if (j < n)
                        {
                            nodes.Add(new BenchNode { X = s.X0 + ux * to, Z = s.Z0 + uz * to, Raw = GroundAt(s.X0 + ux * to, s.Z0 + uz * to) });
                            v = nodes.Count - 1;
                        }
                        nodes[last].Arms.Add((pieces.Count, false));
                        nodes[v].Arms.Add((pieces.Count, true));
                        pieces.Add(new BenchPiece { Seg = k, A = last, B = v, From = from + span * (j - 1) / n, To = to, Dx = ux, Dz = uz, Wide = BenchWide(s), Grade = IsTrail(s) ? TrailGrade : RoadGrade });
                        last = v;
                    }
                }
            }
            return pieces;
        }

        static bool Crosses(in BenchSquare q, float x, float z, float ux, float uz, float len, out float t0, out float t1)
        {
            t0 = 0f; t1 = len;
            for (int axis = 0; axis < 2; axis++)
            {
                float nx = axis == 0 ? q.Ux : -q.Uz, nz = axis == 0 ? q.Uz : q.Ux, p = (x - q.X) * nx + (z - q.Z) * nz, d = ux * nx + uz * nz;
                if (Math.Abs(d) < 1e-4f) { if (Math.Abs(p) >= q.R) return false; continue; }
                float a = (-q.R - p) / d, b = (q.R - p) / d;
                t0 = Math.Max(t0, Math.Min(a, b));
                t1 = Math.Min(t1, Math.Max(a, b));
            }
            return t0 < t1;
        }

        void BenchWants(RoadSegment[] segs, List<BenchPiece> pieces, List<BenchNode> nodes, List<BenchDoor> doors, List<BenchGap> gaps)
        {
            var most = new float[pieces.Count];
            var least = new float[pieces.Count];
            var walls = new List<(ObjectInstance o, float x, float z)>();
            foreach (var plan in TownPlans())
                foreach (var m in plan.Members) if (IsRingWall(m.Def)) walls.Add((m, m.X - plan.X, m.Z - plan.Z));
            Workers.For(0, pieces.Count, i =>
            {
                var p = pieces[i];
                var s = segs[p.Seg];
                int n = Math.Max(2, (int)Math.Ceiling(p.Len / BenchProbeM));
                float low = float.MaxValue;
                for (int q = 0; q <= n; q++)
                {
                    float t = p.From + p.Len * q / n, x = s.X0 + p.Dx * t, z = s.Z0 + p.Dz * t;
                    float l = GroundAt(x + p.Dz * s.HalfWidth, z - p.Dx * s.HalfWidth), r = GroundAt(x - p.Dz * s.HalfWidth, z + p.Dx * s.HalfWidth);
                    p.Want |= Math.Abs(l - r) > BenchWantShare * TiltMost(s) * 2f * s.HalfWidth;
                    low = Math.Min(low, Math.Min(GroundAt(x + p.Dz * p.Wide, z - p.Dx * p.Wide), GroundAt(x - p.Dz * p.Wide, z + p.Dx * p.Wide)));
                }
                float mx = s.X0 + p.Dx * 0.5f * (p.From + p.To), mz = s.Z0 + p.Dz * 0.5f * (p.From + p.To), reach = WallReachM + p.Wide + 0.5f * p.Len;
                bool walled = walls.Exists(q =>
                {
                    float dx = mx - q.o.X, dz = mz - q.o.Z, r = reach + 0.5f * Structures.WallSpan * q.o.Size;
                    return dx * dx + dz * dz < r * r && dx * q.x + dz * q.z > 0f;
                });
                most[i] = low + (walled ? WallMarginM : BenchFillM);
                least[i] = float.MinValue;
                float ax = s.X0 + p.Dx * p.From, az = s.Z0 + p.Dz * p.From, bx = s.X0 + p.Dx * p.To, bz = s.Z0 + p.Dz * p.To;
                foreach (int c in WetNear(Math.Min(ax, bx) - p.Wide, Math.Min(az, bz) - p.Wide, Math.Max(ax, bx) + p.Wide, Math.Max(az, bz) + p.Wide))
                    least[i] = Math.Max(least[i], w.Surface(c) + Features.RoadDryM + WaterRimM);
                float above = float.MinValue, below = float.MaxValue;
                foreach (var d in doors)
                {
                    float t = (d.X - s.X0) * p.Dx + (d.Z - s.Z0) * p.Dz;
                    if (t < p.From - DoorClearM || t > p.To + DoorClearM || Math.Abs((d.X - s.X0) * p.Dz - (d.Z - s.Z0) * p.Dx) > p.Wide + DoorMeetM) continue;
                    above = Math.Max(above, d.Above);
                    below = Math.Min(below, d.Below);
                }
                p.Squeezed = above > below + PlotGiveM;
                if (above > below) above = below = 0.5f * (above + below);
                (p.Above, p.Below) = (above, below);
                least[i] = Math.Max(least[i], above);
                most[i] = Math.Min(most[i], below);
            });
            var off = new float[nodes.Count];
            for (int v = 0; v < off.Length; v++) off[v] = nodes[v].Fixed || nodes[v].Arms.Exists(a => pieces[a.piece].Want) ? 0f : BenchJoinM;
            for (bool nearer = true; nearer;)
            {
                nearer = false;
                foreach (var p in pieces)
                {
                    float a = Math.Min(off[p.A], off[p.B] + p.Len), b = Math.Min(off[p.B], off[p.A] + p.Len);
                    nearer |= a < off[p.A] || b < off[p.B];
                    (off[p.A], off[p.B]) = (a, b);
                }
            }
            foreach (var p in pieces) p.Want |= off[p.A] + p.Len + off[p.B] < BenchJoinM;
            for (bool more = true; more;)
            {
                more = false;
                foreach (var p in pieces)
                {
                    if (!p.Want || !p.Squeezed && !Outside(p, nodes[p.A], pieces) && !Outside(p, nodes[p.B], pieces)) continue;
                    p.Want = false;
                    p.Squeezed = true;
                    more = true;
                    gaps.Add(new BenchGap { Seg = p.Seg, From = p.From, To = p.To, Why = "between two doors" });
                }
            }
            for (int i = 0; i < pieces.Count; i++)
                foreach (int v in new[] { pieces[i].A, pieces[i].B })
                {
                    nodes[v].Most = Math.Min(nodes[v].Most, Math.Max(most[i], nodes[v].Raw - BenchCap(segs[pieces[i].Seg]) * 0.5f));
                    nodes[v].Least = Math.Max(nodes[v].Least, least[i]);
                }
        }

        List<BenchDoor> BenchDoors(FeatureEdit[] plots)
        {
            var doors = new List<BenchDoor>();
            for (int front = 0; front < 2; front++)
                EachDoor(front == 0, (ox, oz, x, z) =>
                {
                    int q = Array.FindIndex(plots, e => e.Under(ox, oz) && e.PadGap(ox, oz, out _) <= 0f);
                    if (q < 0) return;
                    var s = PadSide.Of(plots[q], NearestSide(plots[q], x, z));
                    float off = s.Reach + FeatureEdit.PadSteepM + PadWallProbeM, t = (x - s.Cx) * s.Tx + (z - s.Cz) * s.Tz, px = s.X(off, t), pz = s.Z(off, t);
                    float top = s.Top(plots[q], px, pz), ground = GroundAt(px, pz);
                    doors.Add(new BenchDoor
                    {
                        X = px, Z = pz, Ground = ground,
                        Above = front == 0 ? Math.Min(top - PlotDropM, ground) : float.MinValue,
                        Below = front == 1 ? Math.Max(top + PlotDropM, ground) : float.MaxValue,
                    });
                });
            foreach (var p in builder.Plans())
                foreach (var o in p.Members) if (Plotted(o.Def) && !Unpadded(o)) Bare(o);
            foreach (var o in builder.Tolls()) Bare(o);
            return doors;

            void Bare(ObjectInstance o)
            {
                var seat = SeatOf(o.Def, o.Variant);
                if (seat == null || Array.Exists(plots, e => e.Under(o.X, o.Z) && e.PadGap(o.X, o.Z, out _) <= 0f)) return;
                SeatRange(GroundAt, seat, o, out float lo, out float hi);
                float mid = 0.5f * (lo + hi), give = 0.5f * Structures.SeatM - DoorGiveM;
                for (int k = 0; k < seat.Length; k += 2)
                {
                    Rotate(o, seat[k] * o.Size, 0, seat[k + 1] * o.Size, out float dx, out _, out float dz);
                    float x = o.X + dx, z = o.Z + dz, ground = GroundAt(x, z);
                    doors.Add(new BenchDoor { X = x, Z = z, Ground = ground, Above = Math.Min(ground, mid - give), Below = Math.Max(ground, mid + give) });
                }
            }
        }

        static bool Outside(BenchPiece p, BenchNode v, List<BenchPiece> pieces) =>
            v.Arms.Exists(a => pieces[a.piece].Squeezed && !pieces[a.piece].Want) && (v.Raw > p.Below + DoorGiveM || v.Raw < p.Above - DoorGiveM);

        bool RiverBy(float minX, float minZ, float maxX, float maxZ)
        {
            float x = 0.5f * (minX + maxX), z = 0.5f * (minZ + maxZ), dx = maxX - x, dz = maxZ - z, r = (float)Math.Sqrt(dx * dx + dz * dz) + RiverByM;
            foreach (int p in Rivers.Near(x, z, r)) if (Rivers.Distance(p, x, z) - Rivers.Half[p] <= r) return true;
            return false;
        }

        List<int> WetNear(float minX, float minZ, float maxX, float maxZ)
        {
            int n = w.Config.Size;
            var wet = new List<int>();
            bool rivers = RiverBy(minX, minZ, maxX, maxZ);
            for (int gz = Math.Max(0, (int)(minZ / cm) - 1); gz <= Math.Min(n - 1, (int)(maxZ / cm) + 1); gz++)
                for (int gx = Math.Max(0, (int)(minX / cm) - 1); gx <= Math.Min(n - 1, (int)(maxX / cm) + 1); gx++)
                    if (!Features.Dry(w, gz * n + gx, rivers)) wet.Add(gz * n + gx);
            return wet;
        }

        List<BenchLink> BenchLinks(List<BenchPiece> pieces, List<BenchNode> nodes)
        {
            var links = new List<BenchLink>();
            if (pieces.Count == 0) return links;
            MetreBins.Build(pieces.Count, i =>
            {
                BenchNode a = nodes[pieces[i].A], b = nodes[pieces[i].B];
                float r = pieces[i].Wide;
                return new MetreBox { X0 = Math.Min(a.X, b.X) - r, Z0 = Math.Min(a.Z, b.Z) - r, X1 = Math.Max(a.X, b.X) + r, Z1 = Math.Max(a.Z, b.Z) + r };
            }, EditGrid.CellsAcross(worldM), out var start, out var items);
            for (int v = 0; v < nodes.Count; v++)
            {
                var q = nodes[v];
                float wide = 0f;
                foreach (var a in q.Arms) wide = Math.Max(wide, pieces[a.piece].Wide);
                if (wide <= 0f) continue;
                foreach (int i in new BinIds(start, items, EditGrid.CellsAcross(worldM), q.X - wide, q.Z - wide, q.X + wide, q.Z + wide))
                {
                    var p = pieces[i];
                    if (p.A == v || p.B == v) continue;
                    float dx = q.X - nodes[p.A].X, dz = q.Z - nodes[p.A].Z, share = (dx * p.Dx + dz * p.Dz) / p.Len;
                    if (Beside(nodes[p.A], q, p) || Beside(nodes[p.B], q, p)) share = Math.Max(1e-3f, Math.Min(share, 0.999f));
                    if (share > 0f && share < 1f && Math.Abs(dx * p.Dz - dz * p.Dx) < wide + p.Wide) links.Add(new BenchLink { Node = v, Piece = i, Share = share });
                }
            }
            return links;
        }

        static bool Meet(List<BenchPiece> pieces, List<BenchNode> nodes, List<BenchLink> links, bool[] held)
        {
            bool moved = false;
            foreach (var l in links)
            {
                int a = pieces[l.Piece].A, b = pieces[l.Piece].B;
                float gap = Gap(l, pieces, nodes);
                float own = held[l.Node] ? 0f : 1f, sa = held[a] ? 0f : 1f - l.Share, sb = held[b] ? 0f : l.Share, weight = own + sa * sa + sb * sb;
                if (Math.Abs(gap) <= BenchMeetM || weight <= 0f) continue;
                float step = gap / Math.Max(BenchLeast, weight);
                moved |= Shift(nodes[l.Node], -own * step) | Shift(nodes[a], sa * step) | Shift(nodes[b], sb * step);
            }
            return moved;
        }

        static bool Beside(BenchNode joint, BenchNode v, BenchPiece p)
        {
            float dx = v.X - joint.X, dz = v.Z - joint.Z, d = dx * dx + dz * dz;
            return d < SameSpotM * SameSpotM || d < p.Wide * p.Wide && !joint.Arms.Exists(a => v.Arms.Exists(b => b.piece == a.piece));
        }

        static float Gap(in BenchLink l, List<BenchPiece> pieces, List<BenchNode> nodes)
        {
            float a = nodes[pieces[l.Piece].A].H, b = nodes[pieces[l.Piece].B].H, gap = nodes[l.Node].H - a - l.Share * (b - a) + l.Off;
            return l.Tries == 0 ? gap : gap - Math.Max(-StepRiseMin, Math.Min(gap, StepRiseMin));
        }

        bool Separate(List<BenchPiece> pieces, List<BenchNode> nodes, List<BenchLink> links, List<BenchGap> gaps)
        {
            var beds = new List<(FeatureEdit plot, int piece)>();
            for (int i = 0; i < pieces.Count; i++) if (pieces[i].Want) beds.Add((pieces[i].Pad.Plot, i));
            for (int v = 0; v < nodes.Count; v++) if (nodes[v].Landing) beds.Add((nodes[v].Pad.Plot, ~v));
            if (beds.Count == 0) return false;
            MetreBins.Build(beds.Count, i =>
            {
                var e = beds[i].plot;
                return new MetreBox { X0 = Math.Min(e.Ax, e.Bx) - e.W, Z0 = Math.Min(e.Az, e.Bz) - e.W, X1 = Math.Max(e.Ax, e.Bx) + e.W, Z1 = Math.Max(e.Az, e.Bz) + e.W };
            }, EditGrid.CellsAcross(worldM), out var start, out var items);
            var apart = new SortedSet<int>();
            if (TiePlates(beds, start, items, pieces, nodes, links, apart)) return true;
            foreach (var l in links)
            {
                var p = pieces[l.Piece];
                if (l.Tries > 0 || !p.Want || Math.Abs(Gap(l, pieces, nodes)) <= StepRiseMax) continue;
                float wide = 0f;
                foreach (var (i, _) in nodes[l.Node].Arms) if (pieces[i].Want) wide = Math.Max(wide, pieces[i].Wide);
                if (wide <= 0f) continue;
                if (p.Wide <= wide) apart.Add(l.Piece);
                if (wide <= p.Wide) foreach (var (i, _) in nodes[l.Node].Arms) apart.Add(i);
            }
            for (int i = 0; i < beds.Count; i++)
            {
                var (own, piece) = beds[i];
                if (piece < 0) continue;
                float dx = own.Bx - own.Ax, dz = own.Bz - own.Az, len = (float)Math.Sqrt(dx * dx + dz * dz);
                if (len <= 0f) continue;
                int n = Math.Max(2, (int)Math.Ceiling(len / BedProbeM));
                for (int q = 0; q <= n; q++)
                    for (int side = -2; side <= 2; side++)
                    {
                        float t = (float)q / n, off = 0.45f * side * own.W, x = own.Ax + t * dx + off * dz / len, z = own.Az + t * dz - off * dx / len;
                        if (own.PadGap(x, z, out float top) > 0f) continue;
                        foreach (int k in new BinIds(start, items, EditGrid.CellsAcross(worldM), x, z, x, z))
                            if (Beside(k) && beds[k].plot.PadGap(x, z, out float at) <= 0f && Math.Abs(at - top) > StepRiseMax) Part(k);
                    }
                float wx = Math.Abs(0.5f * dx) + own.W, wz = Math.Abs(0.5f * dz) + own.W, mx = own.Ax + 0.5f * dx, mz = own.Az + 0.5f * dz;
                foreach (int k in new BinIds(start, items, EditGrid.CellsAcross(worldM), mx - wx, mz - wz, mx + wx, mz + wz))
                    if (Beside(k) && Math.Abs(Apart(own, beds[k].plot, out _, out _)) > WorldChecks.StreetStepMost) Part(k);

                bool Beside(int k) => k != i && (beds[k].piece >= 0 || nodes[~beds[k].piece].Arms.Exists(a => a.piece == piece));

                void Part(int k)
                {
                    var (plot, other) = beds[k];
                    if (own.W < plot.W || own.W == plot.W && (other < 0 || Moved(piece, pieces, nodes).CompareTo(Moved(other, pieces, nodes)) > 0)) apart.Add(piece);
                    else if (other >= 0) apart.Add(other);
                }
            }
            foreach (int i in apart)
            {
                var p = pieces[i];
                if (!p.Want) continue;
                p.Want = false;
                p.Lost = true;
                gaps.Add(new BenchGap { Seg = p.Seg, From = p.From, To = p.To, Why = "beside a bed at another height" });
            }
            return apart.Count > 0;
        }

        bool TiePlates(List<(FeatureEdit plot, int piece)> beds, int[] start, int[] items, List<BenchPiece> pieces, List<BenchNode> nodes, List<BenchLink> links, SortedSet<int> apart)
        {
            bool tied = false;
            var met = new HashSet<(int, int)>();
            links.RemoveAll(l => l.Tries > 0 && (!nodes[l.Node].Landing || !pieces[l.Piece].Want));
            for (int i = 0; i < beds.Count; i++)
            {
                var (plate, own) = beds[i];
                if (own >= 0) continue;
                var v = nodes[~own];
                float r = PadReach(plate), cx = 0.5f * (plate.Ax + plate.Bx), cz = 0.5f * (plate.Az + plate.Bz);
                foreach (int k in new BinIds(start, items, EditGrid.CellsAcross(worldM), cx - r, cz - r, cx + r, cz + r))
                {
                    var (bed, other) = beds[k];
                    if (other < 0 ? k <= i : v.Arms.Exists(a => a.piece == other)) continue;
                    if (Math.Max(Math.Max(plate.Ay, plate.By) - Math.Min(bed.Ay, bed.By), Math.Max(bed.Ay, bed.By) - Math.Min(plate.Ay, plate.By)) <= StepRiseMax) continue;
                    float step = Apart(plate, bed, out float x, out float z);
                    if (Math.Abs(step) <= StepRiseMax || !met.Add((i, k))) continue;
                    var arm = other < 0 ? nodes[~other].Arms.Find(a => pieces[a.piece].Want) : (piece: other, far: false);
                    var p = pieces[arm.piece];
                    BenchNode a = nodes[p.A], b = nodes[p.B];
                    float share = other < 0 ? arm.far ? 1f : 0f : Math.Max(1e-3f, Math.Min(((x - a.X) * p.Dx + (z - a.Z) * p.Dz) / p.Len, 0.999f));
                    int at = links.FindIndex(l => l.Tries > 0 && l.Node == ~own && l.Piece == arm.piece && (l.Share <= 0f || l.Share >= 1f) == other < 0), tries = at < 0 ? 1 : links[at].Tries + 1;
                    if (tries > PlateTries)
                    {
                        var last = links[at];
                        Fallbacks.Add(Fallbacks.StreetPlatesApart, last.Tries == PlateTries);
                        last.Tries = tries;
                        links[at] = last;
                        if (other >= 0 && bed.W <= plate.W) apart.Add(other);
                        continue;
                    }
                    var tie = new BenchLink { Node = ~own, Piece = arm.piece, Tries = tries, Share = share, Off = step - (v.H - a.H - share * (b.H - a.H)) };
                    if (at < 0) links.Add(tie); else links[at] = tie;
                    tied = true;
                }
            }
            return tied;
        }

        static bool Closer(RoadSegment[] segs, List<BenchPiece> pieces, List<BenchNode> nodes, List<BenchLink> links)
        {
            var steep = new List<BenchPiece>();
            foreach (var l in links)
            {
                var p = pieces[l.Piece];
                float gap = Gap(l, pieces, nodes);
                if (Math.Abs(gap) <= BedsApartM || !p.Want || !nodes[l.Node].Arms.Exists(a => pieces[a.piece].Want)) continue;
                Strained(l.Node, gap > 0f, segs, pieces, nodes, steep);
                if (l.Share < 1f) Strained(p.A, gap < 0f, segs, pieces, nodes, steep);
                if (l.Share > 0f) Strained(p.B, gap < 0f, segs, pieces, nodes, steep);
            }
            foreach (var p in pieces)
            {
                float climb = nodes[p.B].H - nodes[p.A].H;
                if (!p.Want || p.Steep || segs[p.Seg].Kind != RoadSegment.Lane || Math.Abs(climb) <= (1f + BenchOver) * p.Rise) continue;
                Strained(p.A, climb > 0f, segs, pieces, nodes, steep);
                Strained(p.B, climb < 0f, segs, pieces, nodes, steep);
            }
            foreach (var p in steep)
            {
                Steepen(segs, p);
                p.Strain = false;
            }
            return steep.Count > 0;
        }

        static void Steepen(RoadSegment[] segs, BenchPiece p)
        {
            p.Grade = segs[p.Seg].Kind == RoadSegment.Lane ? Math.Min(SteepClimb, p.Grade + StreetClimbStep) : SteepClimb;
            p.Steep = p.Grade >= SteepClimb;
        }

        static void Strained(int v, bool up, RoadSegment[] segs, List<BenchPiece> pieces, List<BenchNode> nodes, List<BenchPiece> steep)
        {
            for (int next = v; next >= 0; v = next)
            {
                next = -1;
                foreach (var (i, far) in nodes[v].Arms)
                {
                    var p = pieces[i];
                    int o = far ? p.A : p.B;
                    float rise = up ? nodes[o].H - nodes[v].H : nodes[v].H - nodes[o].H;
                    if (!p.Want || rise <= BenchLeastGrade * p.Len || rise < StrainShare * p.Rise) continue;
                    if (!p.Steep && !p.Strain) steep.Add(p);
                    p.Strain = !p.Steep;
                    if (p.Steep || segs[p.Seg].Kind == RoadSegment.Lane) next = o;
                }
            }
        }

        static bool Shift(BenchNode v, float by)
        {
            float h = Math.Max(v.Least, Math.Min(v.H + by, Math.Max(v.H, v.Most)));
            if (by == 0f || Math.Abs(h - v.H) < 1e-3f) return false;
            v.H = h;
            return true;
        }

        static void BenchHeights(RoadSegment[] segs, List<BenchPiece> pieces, List<BenchNode> nodes, List<BenchLink> links)
        {
            var held = new bool[nodes.Count];
            var passes = new int[nodes.Count];
            for (int v = 0; v < nodes.Count; v++)
            {
                var q = nodes[v];
                q.H = q.Raw;
                held[v] = q.Pinned || q.Fixed || q.Kept || q.Arms.Exists(a => !pieces[a.piece].Want);
                foreach (var a in q.Arms) passes[v] = Math.Max(passes[v], IsTrail(segs[pieces[a.piece].Seg]) ? TrailBenchPasses : RoadBenchPasses);
            }
            Corners(pieces, nodes);
            foreach (var v in nodes) if (v.Landing) v.PitchMost = PitchMost(segs, pieces, v);
            foreach (var p in pieces)
            {
                float grade = p.Grade, a = Math.Max(0f, p.BackA), b = Math.Max(0f, p.BackB);
                p.Rise = grade * Math.Max(0f, p.Len - a - b) + Climb(nodes[p.A], p, a, grade) + Climb(nodes[p.B], p, b, grade);
            }
            var next = new float[nodes.Count];
            for (int pass = 0; pass < RoadBenchPasses; pass++)
            {
                for (int v = 0; v < nodes.Count; v++)
                {
                    var q = nodes[v];
                    next[v] = q.H;
                    if (held[v] || q.Arms.Count < 2 || pass >= passes[v]) continue;
                    float sum = 0f, weight = 0f;
                    foreach (var (i, far) in q.Arms)
                    {
                        float share = 1f / pieces[i].Len;
                        sum += share * nodes[far ? pieces[i].A : pieces[i].B].H;
                        weight += share;
                    }
                    next[v] = 0.5f * (q.H + sum / weight);
                }
                for (int v = 0; v < nodes.Count; v++) nodes[v].H = next[v];
                Meet(pieces, nodes, links, held);
            }
            for (int v = 0; v < nodes.Count; v++) if (!held[v]) nodes[v].H = Math.Max(nodes[v].Least, Math.Min(nodes[v].H, nodes[v].Most));
            for (int down = 1; down >= 0; down--)
                for (int sweep = 0; sweep < BenchSweeps; sweep++)
                {
                    bool moved = Meet(pieces, nodes, links, held);
                    foreach (var p in pieces)
                    {
                        if (!p.Want) continue;
                        int hi = nodes[p.A].H > nodes[p.B].H ? p.A : p.B, lo = hi == p.A ? p.B : p.A;
                        if (nodes[hi].H - nodes[lo].H <= p.Rise + 1e-3f) continue;
                        int turn = down == 1 ? hi : lo;
                        if (held[turn]) continue;
                        float h = down == 1 ? Math.Max(Math.Min(nodes[hi].H, nodes[hi].Least), nodes[lo].H + p.Rise) : nodes[hi].H - p.Rise;
                        if (Math.Abs(h - nodes[turn].H) < 1e-3f) continue;
                        nodes[turn].H = h;
                        moved = true;
                    }
                    if (!moved) break;
                }
            for (int sweep = 0; sweep < BenchSweeps; sweep++)
                if (!EaseClimb(pieces, nodes, held)) break;
        }

        static float Climb(BenchNode v, BenchPiece p, float back, float grade)
        {
            float along = Math.Abs(p.Dx * v.Ax + p.Dz * v.Az);
            return !v.Landing || along < PitchAlong ? 0f : back * Math.Min(grade, v.PitchMost * along);
        }

        static bool EaseClimb(List<BenchPiece> pieces, List<BenchNode> nodes, bool[] held)
        {
            bool moved = false;
            for (int v = 0; v < nodes.Count; v++)
            {
                var q = nodes[v];
                if (held[v]) continue;
                bool over = false;
                float sum = 0f, weight = 0f;
                foreach (var (i, far) in q.Arms)
                {
                    float h = nodes[far ? pieces[i].A : pieces[i].B].H, share = 1f / Math.Max(BenchLeastGrade * pieces[i].Len, pieces[i].Rise);
                    over |= Math.Abs(h - q.H) * share > 1f + BenchOver;
                    sum += share * h;
                    weight += share;
                }
                if (over) moved |= Shift(q, sum / weight - q.H);
            }
            return moved;
        }

        static float PitchMost(RoadSegment[] segs, List<BenchPiece> pieces, BenchNode v)
        {
            float skew = 0.05f, most = TrailTiltMost;
            foreach (var a in v.Arms)
            {
                var p = pieces[a.piece];
                if (!p.Want) continue;
                skew = Math.Max(skew, Math.Abs(p.Dz * v.Ax - p.Dx * v.Az));
                most = Math.Min(most, TiltMost(segs[p.Seg]));
            }
            return BenchPitchShare * most / skew;
        }

        static (float x, float z) Away(List<BenchPiece> pieces, (int piece, bool far) a)
        {
            var p = pieces[a.piece];
            return a.far ? (-p.Dx, -p.Dz) : (p.Dx, p.Dz);
        }

        static void Corners(List<BenchPiece> pieces, List<BenchNode> nodes)
        {
            foreach (var v in nodes)
            {
                var arms = v.Arms.FindAll(a => pieces[a.piece].Want);
                float widest = 0f;
                foreach (var a in arms) widest = Math.Max(widest, pieces[a.piece].Wide);
                bool straight = arms.Count == 2 && Dot(pieces, arms[0], arms[1]) < StraightCos;
                foreach (var a in arms)
                {
                    var p = pieces[a.piece];
                    float back = v.Fixed ? -p.Wide : arms.Count == 1 ? v.Arms.Count == 1 && !v.Pinned ? -p.Wide : 0f : 0f;
                    foreach (var b in arms)
                    {
                        if (b == a) continue;
                        float cos = Dot(pieces, a, b), sin = (float)Math.Sqrt(Math.Max(0f, 1f - cos * cos)), wide = pieces[b.piece].Wide;
                        if (straight) back = -p.Wide * sin / (1f - cos);
                        else if (cos >= StraightCos) back = Math.Max(back, cos > AcuteCos ? CornerMost * widest : Math.Min(CornerMost * widest, (wide + p.Wide * cos) / sin));
                    }
                    if (a.far) p.BackB = back; else p.BackA = back;
                }
                v.Landing = arms.Count > 1 && !straight && !v.Fixed;
            }
            var corners = pieces.ConvertAll(p => (p.BackA, p.BackB));
            Clip(pieces);
            foreach (var v in nodes)
            {
                if (!v.Landing) continue;
                var arms = v.Arms.FindAll(a => pieces[a.piece].Want);
                float widest = 0f;
                foreach (var a in arms) widest = Math.Max(widest, pieces[a.piece].Wide);
                var (dx, dz) = Away(pieces, arms[0]);
                if (arms.Count == 2)
                {
                    var (ex, ez) = Away(pieces, arms[1]);
                    float nx = dx - ex, nz = dz - ez, l = (float)Math.Sqrt(nx * nx + nz * nz);
                    if (l > 0.1f) { dx = nx / l; dz = nz / l; }
                }
                else
                    foreach (var a in arms)
                        if (pieces[a.piece].Wide >= widest) { (dx, dz) = Away(pieces, a); break; }
                (v.Ax, v.Az, v.L, v.Back, v.W) = (dx, dz, 0f, 0f, arms.Count == 2 ? widest : 0f);
                foreach (var a in arms)
                {
                    var p = pieces[a.piece];
                    var (ox, oz) = Away(pieces, a);
                    float back = Math.Max(0f, a.far ? p.BackB : p.BackA);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float x = ox * back - side * oz * p.Wide, z = oz * back + side * ox * p.Wide;
                        v.L = Math.Max(v.L, x * dx + z * dz);
                        v.Back = Math.Max(v.Back, -x * dx - z * dz);
                        if (arms.Count > 2) v.W = Math.Max(v.W, Math.Abs(z * dx - x * dz));
                    }
                }
            }
            foreach (var v in nodes)
            {
                if (!v.Landing) continue;
                foreach (var a in v.Arms)
                {
                    var p = pieces[a.piece];
                    var (ox, oz) = Away(pieces, a);
                    float along = ox * v.Ax + oz * v.Az;
                    if (!p.Want || Math.Abs(along) < AcuteCos) continue;
                    float reach = along > 0f ? v.L : v.Back;
                    float over = reach * Math.Abs(along) + v.W * (float)Math.Sqrt(Math.Max(0f, 1f - along * along)) - Math.Max(0f, a.far ? p.BackB : p.BackA);
                    if (v.Arms.Count < 3 && over * Math.Abs(nodes[a.far ? p.A : p.B].H - v.H) <= WorldChecks.StreetStepMost * p.Len) continue;
                    if (a.far) p.BackB = Math.Max(p.BackB, reach); else p.BackA = Math.Max(p.BackA, reach);
                }
            }
            Carry(pieces, nodes, corners);
            Clip(pieces);
        }

        static float PlateEnd(BenchNode v, float ox, float oz)
        {
            float along = ox * v.Ax + oz * v.Az, across = Math.Abs(ox * v.Az - oz * v.Ax);
            return Math.Min((along > 0f ? v.L : v.Back) / Math.Max(1e-3f, Math.Abs(along)), v.W / Math.Max(1e-3f, across));
        }

        static void Carry(List<BenchPiece> pieces, List<BenchNode> nodes, List<(float a, float b)> corners)
        {
            foreach (var v in nodes)
            {
                if (!v.Landing) continue;
                foreach (var a in v.Arms)
                {
                    var p = pieces[a.piece];
                    int o = a.far ? p.A : p.B;
                    if (!p.Want || nodes[o].Fixed || nodes[o].Landing && nodes[o].Arms.Count > 2) continue;
                    var (ox, oz) = Away(pieces, a);
                    float back = a.far ? p.BackB : p.BackA;
                    if (!nodes[o].Landing) back = Math.Max(back, Math.Min(a.far ? corners[a.piece].b : corners[a.piece].a, PlateEnd(v, ox, oz)));
                    float past = back - p.Len;
                    if (past <= 0f) continue;
                    foreach (var (i, far) in nodes[o].Arms)
                    {
                        var q = pieces[i];
                        if (q == p || !q.Want || past * Math.Abs(nodes[q.B].H - nodes[q.A].H) <= (nodes[o].Landing ? WorldChecks.StreetStepMost : BedsApartM) * q.Len) continue;
                        if (far) q.BackB = Math.Max(q.BackB, past); else q.BackA = Math.Max(q.BackA, past);
                    }
                }
            }
        }

        static void Clip(List<BenchPiece> pieces)
        {
            foreach (var p in pieces)
            {
                float most = CornerShare * p.Len, a = Math.Max(0f, p.BackA), b = Math.Max(0f, p.BackB);
                p.BackA = Math.Min(p.BackA, Math.Max(most, 2f * most - b));
                p.BackB = Math.Min(p.BackB, Math.Max(most, 2f * most - a));
            }
        }

        static float Dot(List<BenchPiece> pieces, (int piece, bool far) a, (int piece, bool far) b)
        {
            var (ax, az) = Away(pieces, a);
            var (bx, bz) = Away(pieces, b);
            return ax * bx + az * bz;
        }

        static void BenchJoints(RoadSegment[] segs, List<BenchPiece> pieces, List<BenchNode> nodes)
        {
            Corners(pieces, nodes);
            foreach (var v in nodes)
            {
                v.Pitch = 0f;
                if (!v.Landing) continue;
                float sum = 0f, weight = 0f;
                foreach (var a in v.Arms)
                {
                    var p = pieces[a.piece];
                    if (!p.Want) continue;
                    var (ox, oz) = Away(pieces, a);
                    float along = ox * v.Ax + oz * v.Az;
                    if (Math.Abs(along) < PitchAlong) continue;
                    sum += (nodes[a.far ? p.A : p.B].H - v.H) * along;
                    weight += p.Len * Math.Abs(along);
                }
                if (weight <= 0f) continue;
                float lim = PitchMost(segs, pieces, v);
                v.Pitch = Math.Max(-lim, Math.Min(lim, sum / weight));
            }
        }

        static FeatureEdit PiecePlot(BenchPiece p, List<BenchNode> nodes, RoadSegment[] segs)
        {
            var s = segs[p.Seg];
            float ya = Start(nodes[p.A], p.BackA, 1f), yb = Start(nodes[p.B], p.BackB, -1f);
            float ta = p.From + Math.Max(0f, p.BackA), tb = p.To - Math.Max(0f, p.BackB), grade = (yb - ya) / (tb - ta);
            if (p.BackA < 0f) { ta += p.BackA; if (!nodes[p.A].Fixed) ya += grade * p.BackA; }
            if (p.BackB < 0f) { tb -= p.BackB; if (!nodes[p.B].Fixed) yb -= grade * p.BackB; }
            return new FeatureEdit
            {
                Ax = s.X0 + p.Dx * ta, Az = s.Z0 + p.Dz * ta, Bx = s.X0 + p.Dx * tb, Bz = s.Z0 + p.Dz * tb,
                Ay = ya, By = yb, W = p.Wide, T = BenchStartT, P = p.Seg + 1, F = 3,
            };

            float Start(BenchNode v, float back, float sign) => v.Landing && back > 0f ? v.H + v.Pitch * back * sign * (p.Dx * v.Ax + p.Dz * v.Az) : v.H;
        }

        static FeatureEdit LandingPlot(BenchNode v, List<BenchPiece> pieces)
        {
            int seg = int.MaxValue;
            foreach (var a in v.Arms) if (pieces[a.piece].Want) seg = Math.Min(seg, pieces[a.piece].Seg);
            return new FeatureEdit
            {
                Ax = v.X - v.Ax * v.Back, Az = v.Z - v.Az * v.Back, Bx = v.X + v.Ax * v.L, Bz = v.Z + v.Az * v.L,
                Ay = v.H - v.Pitch * v.Back, By = v.H + v.Pitch * v.L, W = v.W, T = BenchStartT, P = seg + 1, F = 3,
            };
        }

        static FeatureEdit SquarePlot(in BenchSquare q) => new FeatureEdit
        {
            Ax = q.X - q.Ux * q.R, Az = q.Z - q.Uz * q.R, Bx = q.X + q.Ux * q.R, Bz = q.Z + q.Uz * q.R,
            Ay = q.H - q.Pitch * q.R, By = q.H + q.Pitch * q.R, W = q.R, T = BenchStartT, P = q.Seg + 1, F = 15,
        };

        void Fit(RoadSegment[] segs, FeatureEdit plot, ref BenchPad pad, FeatureEdit[] near, float first = BenchBank, int hold = 0)
        {
            if (pad != null && Same(pad.Plot, plot)) return;
            pad = new BenchPad { Plot = plot, Hold = hold };
            var s = segs[(int)plot.P - 1];
            float cap = BenchCap(s), pad0 = plot.W + (cap + FeatureEdit.PadSlackM) / Math.Min(first, BenchBank);
            float minX = Math.Min(plot.Ax, plot.Bx) - pad0, maxX = Math.Max(plot.Ax, plot.Bx) + pad0, minZ = Math.Min(plot.Az, plot.Bz) - pad0, maxZ = Math.Max(plot.Az, plot.Bz) + pad0;
            near = Array.FindAll(near, e => e.MinX < maxX && e.MaxX > minX && e.MinZ < maxZ && e.MaxZ > minZ);
            int sides = (int)plot.F, style = Math.Max(0, Math.Min(Structures.Styles - 1, StyleAt(0.5f * (s.X0 + s.X1), 0.5f * (s.Z0 + s.Z1))));
            plot.F = 0;
            int work = PadWork(plot, GroundAt, sides) | hold << 4;
            if ((sides & 3) != 0) foreach (int c in WetNear(minX, minZ, maxX, maxZ))
            {
                float x = (c % w.Config.Size + 0.5f) * cm, z = (c / w.Config.Size + 0.5f) * cm;
                if (plot.PadGap(x, z, out _) < WaterWallM) work |= (z - s.Z0) * (s.X1 - s.X0) < (x - s.X0) * (s.Z1 - s.Z0) ? 16 : 32;
            }
            if (work > 0) plot.F = work | style << 8;
            plot.D = EdgeSoil(plot);
            var into = new List<FeatureEdit>(2);
            int why = Features.PadFits, by = -1;
            bool rivers = RiverBy(minX, minZ, maxX, maxZ);
            foreach (float bank in new[] { first, (cap + FeatureEdit.PadSlackM) / FeatureEdit.PadSteepM })
                if (Features.Pad(w, detail, plot, cap, near, into, out why, out by, bank, BenchStepM, rivers)) { pad.Edits = into.ToArray(); return; }
            pad.Why = why == Features.PadEdge ? "map edge" : why == Features.PadWater ? TooWet : why == Features.PadDeep ? TooDeep : "ground edit: " + FeatureEdit.ShapeNames[near[by].Shape];
        }

        static bool Same(in FeatureEdit a, in FeatureEdit b) => a.Ax == b.Ax && a.Az == b.Az && a.Bx == b.Bx && a.Bz == b.Bz && a.Ay == b.Ay && a.By == b.By && a.W == b.W;

        void IndexBenches(FeatureEdit[] cuts)
        {
            if (cuts.Length > 0) MetreBins.Build(cuts.Length, q => new MetreBox { X0 = cuts[q].MinX, Z0 = cuts[q].MinZ, X1 = cuts[q].MaxX, Z1 = cuts[q].MaxZ }, EditGrid.CellsAcross(worldM), out benchStart, out benchItems);
            steepBeds = cuts.Where(e => e.PadClimb > RoadGrade + WorldChecks.StreetSlack).ToLookup(e => (int)e.P - 1);
            benches = cuts;
        }

        BinIds BenchesNear(float x, float z, float r) => new BinIds(benchStart, benchItems, EditGrid.CellsAcross(worldM), x - r, z - r, x + r, z + r);

        static int Bin(float m, int a) => Math.Max(0, Math.Min(a - 1, (int)(m / BenchBinM)));

        public bool OnBench(float x, float z, float r)
        {
            if (benches.Length == 0) return false;
            foreach (int q in BenchesNear(x, z, r))
                if (benches[q].PadGap(x, z, out _) < benches[q].T + r) return true;
            return false;
        }

        public float BenchGround(float x, float z) => BenchGround(x, z, GroundAt(x, z));

        public float BenchGround(float x, float z, float h)
        {
            if (benches.Length == 0) return h;
            foreach (int q in BenchesNear(x, z, 0f)) h = BenchTo(benches[q], x, z, h);
            return h;
        }
    }
}
