using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float WalkHalfM = 0.75f, WalkClearM = 0.04f, WalkDeckGrade = 0.25f, WalkMostM = 30f, WalkLadderMostM = 3.5f, WalkRestM = 1f, WalkHoldM = 0.25f, WalkBeamDownM = 0.2f, WalkHeadM = 2.4f, WalkLiftM = 0.05f, WalkEndM = 1.25f, WalkLapM = 2f;
        const float WalkStepM = 0.5f, WalkSideM = 0.25f, WalkRiseM = WalkDeckGrade * WalkStepM, WalkAsideM = 2.5f, WalkLookM = 4f, WalkBandM = 4f, WalkLandM = StepRiseMax - 0.03f, WalkSideCost = 0.02f, WalkTurnCost = 0.05f, WalkGapCost = 0.01f, WalkClimbCost = 0.02f, WalkLadderCost = 2f, WalkLapCost = 0.1f, WalkCrossFlatM = 0.25f, WalkCrossCost = 10f, WalkCrossMost = 1f, WalkEvenM = 0.15f, WalkFaceCos = 0.8f, WalkPropFit = 0.9f, WalkLeastFit = 0.75f, WalkOnM = 0.2f, WalkTightM = 0.8f, WalkBendCos = 0.966f, WalkLeanWide = 0.85f, WalkUnderM = 0.3f, WalkAsideStepM = 0.1f, WalkSteepest = 0.6f;
        const int WalkAsides = 5, WalkSides = (int)(WalkAsideM / WalkSideM), WalkLooks = (int)(WalkLookM / WalkSideM), WalkEnds = (int)(WalkEndM / WalkSideM), WalkRest = (int)(WalkRestM / WalkStepM), WalkLap = (int)(WalkLapM / WalkStepM);
        const string WalkNoBed = "no bed at its end", WalkLong = "too long", WalkSteep = "too steep for its ladders", WalkBlocked = "rock in the way", WalkLoose = "no rock for its beams", WalkHigh = "no level bed at its end";

        public struct WalkPoint
        {
            public float X, Y, Z;
            public bool Ladder;
        }

        public sealed class WalkRun
        {
            public int From, To;
            public int[] Pieces;
            public float[] X, Z;
            public float Ya, Yb, Len;
            public string Why;
            public WalkPoint[] Path;
        }

        List<WalkRun> walkRuns;

        public List<WalkRun> WalkRunsLaid => walkRuns;

        static List<WalkRun> WalkRuns(RoadSegment[] segs, List<BenchPiece> pieces, List<BenchNode> nodes)
        {
            var runs = new List<WalkRun>();
            var done = new bool[pieces.Count];
            bool Sheer(int i) => !pieces[i].Want && pieces[i].Sheer && IsTrail(segs[pieces[i].Seg]);
            int Next(int i, int v)
            {
                var arms = nodes[v].Arms;
                if (arms.Count != 2) return -1;
                int o = arms[0].piece == i ? arms[1].piece : arms[0].piece;
                return Sheer(o) ? o : -1;
            }
            for (int i = 0; i < pieces.Count; i++)
            {
                if (done[i] || !Sheer(i)) continue;
                int at = i, v = pieces[i].A;
                for (int o = Next(at, v); o >= 0 && o != i; o = Next(at, v)) { at = o; v = pieces[o].A == v ? pieces[o].B : pieces[o].A; }
                var path = new List<int> { v };
                var own = new List<int>();
                float len = 0f;
                for (int o = at; o >= 0 && !done[o]; o = Next(at, v))
                {
                    at = o;
                    done[o] = true;
                    own.Add(o);
                    len += pieces[o].Len;
                    v = pieces[o].A == v ? pieces[o].B : pieces[o].A;
                    path.Add(v);
                }
                var run = new WalkRun { From = path[0], To = v, Pieces = own.ToArray(), X = new float[path.Count], Z = new float[path.Count], Len = len };
                for (int k = 0; k < path.Count; k++) (run.X[k], run.Z[k]) = (nodes[path[k]].X, nodes[path[k]].Z);
                (run.Ya, run.Yb) = (nodes[path[0]].H, nodes[v].H);
                if (!Joins(path[0], pieces, nodes) || !Joins(v, pieces, nodes)) run.Why = WalkNoBed;
                else if (len > WalkMostM) run.Why = WalkLong;
                runs.Add(run);
            }
            return runs;
        }

        static bool Joins(int v, List<BenchPiece> pieces, List<BenchNode> nodes) => nodes[v].Fixed || nodes[v].Pinned || nodes[v].Arms.Exists(a => pieces[a.piece].Want || !pieces[a.piece].Lost);

        List<WalkRun> PlanWalks(RoadSegment[] segs, List<BenchPiece> pieces, List<BenchNode> nodes, FeatureEdit[] near)
        {
            var runs = WalkRuns(segs, pieces, nodes);
            Workers.For(0, runs.Count, i => { if (runs[i].Why == null) PlanWalk(segs, runs[i], pieces, nodes, near); });
            for (int i = 0; i < runs.Count; i++)
                for (int j = 0; j < i && runs[i].Path != null; j++)
                    if (runs[j].Path != null && Meets(runs[i].Path, runs[j].Path)) (runs[i].Path, runs[i].Why) = (null, WalkBlocked);
            foreach (var v in nodes) v.Carried = false;
            foreach (var r in runs)
            {
                Fallbacks.Add(WalkCounter(r), (int)Math.Round(r.Len));
                if (r.Path == null) continue;
                Fallbacks.Add(Fallbacks.WalksLaid);
                nodes[r.From].Carried = nodes[r.To].Carried = true;
            }
            return runs;
        }

        static int WalkCounter(WalkRun r) => r.Path != null ? Fallbacks.WalkClosedM : r.Why == WalkNoBed || r.Why == WalkHigh ? Fallbacks.WalkNoBedM : r.Why == WalkLong ? Fallbacks.WalkLongM : r.Why == WalkSteep ? Fallbacks.WalkSteepM : r.Why == WalkLoose ? Fallbacks.WalkUnheldM : Fallbacks.WalkBlockedM;

        static bool Meets(WalkPoint[] a, WalkPoint[] b)
        {
            foreach (var p in a)
                foreach (var q in b)
                    if ((p.X - q.X) * (p.X - q.X) + (p.Z - q.Z) * (p.Z - q.Z) < 4f * WalkLeanWide * WalkLeanWide && Math.Abs(p.Y - q.Y) < WalkHeadM + WalkLiftM) return true;
            return false;
        }

        void PlanWalk(RoadSegment[] segs, WalkRun run, List<BenchPiece> pieces, List<BenchNode> nodes, FeatureEdit[] near)
        {
            var way = Lapped(run, pieces, nodes);
            int n = Math.Max(1, (int)Math.Round(way.Len / WalkStepM)), wide = 2 * WalkSides + 1, looks = 2 * WalkLooks + 1;
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue, lead = WalkLookM + 1f;
            for (int i = 0; i < way.X.Length; i++) (x0, z0, x1, z1) = (Math.Min(x0, way.X[i] - lead), Math.Min(z0, way.Z[i] - lead), Math.Max(x1, way.X[i] + lead), Math.Max(z1, way.Z[i] + lead));
            var laid = new List<FeatureEdit>();
            void Add(FeatureEdit[] from) { foreach (var e in from) if (e.MinX < x1 && e.MaxX > x0 && e.MinZ < z1 && e.MaxZ > z0) laid.Add(e); }
            Add(near);
            foreach (var v in nodes) if (v.Landing && v.Pad?.Edits != null) Add(v.Pad.Edits);
            foreach (var p in pieces) if (p.Want && p.Pad?.Edits != null) Add(p.Pad.Edits);
            foreach (int k in RoadsNear(0.5f * (x0 + x1), 0.5f * (z0 + z1), 0.5f * Math.Max(x1 - x0, z1 - z0))) Add(TrailPiecesOf(segs, k) ?? Array.Empty<FeatureEdit>());
            var edits = new EditArray { Items = laid.ToArray() };
            var ground = new DetailGround { Detail = detail };
            float Rock(float x, float z) => WorldChecks.SurfaceAt(this, ground, edits, x, z);
            var own = new HashSet<int>();
            foreach (int i in run.Pieces) own.Add(pieces[i].Seg);
            foreach (int v in new[] { run.From, run.To }) foreach (var a in nodes[v].Arms) own.Add(pieces[a.piece].Seg);
            var line = new (float x, float z, float px, float pz)[n + 1];
            var rock = new float[n + 1, looks];
            var under = new bool[n + 1, wide];
            for (int k = 0; k <= n; k++)
            {
                float t = way.Len * k / n;
                var (x, z) = Along(way, t);
                var (ax, az) = Along(way, t - 1f);
                var (bx, bz) = Along(way, t + 1f);
                float dx = bx - ax, dz = bz - az, l = (float)Math.Sqrt(dx * dx + dz * dz);
                line[k] = (x, z, dz / l, -dx / l);
                for (int j = 0; j < looks; j++)
                {
                    float o = (j - WalkLooks) * WalkSideM;
                    rock[k, j] = Rock(x + line[k].px * o, z + line[k].pz * o);
                }
                for (int j = 0; j < wide; j++)
                {
                    float o = (j - WalkSides) * WalkSideM;
                    under[k, j] = OtherTread(segs, own, x + line[k].px * o, z + line[k].pz * o);
                }
            }
            var seats = new Dictionary<(int, int), float>();
            float Seated(int k, int j)
            {
                if (seats.TryGetValue((k, j), out float top)) return top;
                float o = (j - WalkSides) * WalkSideM, x = line[k].x + line[k].px * o, z = line[k].z + line[k].pz * o, on = 2 * k < n ? WalkToeStepM : -WalkToeStepM, dx = -line[k].pz * on, dz = line[k].px * on;
                var at = Seat(Rock, x, z, dx / WalkToeStepM, dz / WalkToeStepM, WalkCellM, true);
                float ledge = at.jump, last = Rock(x - dx, z - dz);
                for (int t = 2; t * WalkToeStepM <= WalkStepM && ledge <= WalkToeJumpM; t++)
                {
                    float next = Rock(x - t * dx, z - t * dz);
                    (ledge, last) = (Math.Max(ledge, Math.Abs(next - last)), next);
                }
                return seats[(k, j)] = ledge <= WalkToeJumpM ? at.top : float.NaN;
            }
            float low = Math.Min(run.Ya, run.Yb) - WalkBandM;
            int tall = (int)((Math.Abs(run.Ya - run.Yb) + 2f * WalkBandM) / WalkRiseM) + 1;
            for (int loose = 0; loose < 4; loose++)
            {
                var path = WalkPath(n, wide, tall, line, rock, under, Seated, low, loose, 1f);
                if (path == null) continue;
                if (loose > 0) { run.Why = loose == 1 ? WalkLoose : loose == 2 ? WalkHigh : WalkBlocked; return; }
                run.Path = new WalkPoint[path.Count];
                for (int i = 0; i < path.Count; i++)
                {
                    var (k, j, h, ladder) = path[i];
                    float o = (j - WalkSides) * WalkSideM, y = i == 0 || i == path.Count - 1 ? rock[k, j - WalkSides + WalkLooks] : low + h * WalkRiseM;
                    run.Path[i] = new WalkPoint { X = line[k].x + line[k].px * o, Z = line[k].z + line[k].pz * o, Y = y + WalkLiftM, Ladder = ladder };
                }
                return;
            }
            run.Why = WalkSteep;
        }

        static WalkRun Lapped(WalkRun run, List<BenchPiece> pieces, List<BenchNode> nodes)
        {
            int n = run.X.Length;
            var way = new WalkRun { X = new float[n + 2], Z = new float[n + 2], Len = run.Len + 2f * WalkLapM };
            Array.Copy(run.X, 0, way.X, 1, n);
            Array.Copy(run.Z, 0, way.Z, 1, n);
            (way.X[0], way.Z[0]) = Lap(run.From, run.X[0] - run.X[1], run.Z[0] - run.Z[1]);
            (way.X[n + 1], way.Z[n + 1]) = Lap(run.To, run.X[n - 1] - run.X[n - 2], run.Z[n - 1] - run.Z[n - 2]);
            return way;

            (float, float) Lap(int v, float dx, float dz)
            {
                float best = float.MinValue, l = (float)Math.Sqrt(dx * dx + dz * dz), ox = dx / l, oz = dz / l;
                (dx, dz) = (ox, oz);
                foreach (var a in nodes[v].Arms)
                {
                    var p = pieces[a.piece];
                    if (!p.Want) continue;
                    var to = nodes[p.A == v ? p.B : p.A];
                    float ax = to.X - nodes[v].X, az = to.Z - nodes[v].Z, al = (float)Math.Sqrt(ax * ax + az * az), on = (ax * dx + az * dz) / al;
                    if (al > 1e-3f && on > best) (best, ox, oz) = (on, ax / al, az / al);
                }
                return (nodes[v].X + ox * WalkLapM, nodes[v].Z + oz * WalkLapM);
            }
        }

        bool OtherTread(RoadSegment[] segs, HashSet<int> own, float x, float z)
        {
            foreach (int k in RoadsNear(x, z, WalkHalfM)) if (!own.Contains(k) && Trodden(segs[k]) && PointSegment2(x, z, segs[k].X0, segs[k].Z0, segs[k].X1, segs[k].Z1) < Sq(segs[k].HalfWidth + WalkHalfM)) return true;
            return false;
        }

        static (float x, float z) Along(WalkRun run, float t)
        {
            for (int i = 1; ; i++)
            {
                float dx = run.X[i] - run.X[i - 1], dz = run.Z[i] - run.Z[i - 1], l = (float)Math.Sqrt(dx * dx + dz * dz);
                if (t > l && i + 1 < run.X.Length) { t -= l; continue; }
                return (run.X[i - 1] + dx * t / l, run.Z[i - 1] + dz * t / l);
            }
        }

        static int Bend((float x, float z, float px, float pz)[] line, int k)
        {
            var (a, b) = (line[Math.Max(0, k - 1)], line[Math.Min(line.Length - 1, k + 1)]);
            return a.px * b.px + a.pz * b.pz >= WalkBendCos ? 0 : a.px * b.pz < a.pz * b.px ? 1 : -1;
        }

        static float Highest(float[,] rock, (float x, float z, float px, float pz)[] line, int k, int j)
        {
            float most = float.MinValue;
            int at = j - WalkSides + WalkLooks, half = (int)Math.Ceiling(WalkHalfM / WalkSideM) + Math.Abs(Bend(line, k));
            for (int q = at - half; q <= at + half; q++) most = Math.Max(most, rock[k, q]);
            return most;
        }

        static int Holds(float[,] rock, int k, int j, float y, float fit)
        {
            int at = j - WalkSides + WalkLooks, half = (int)Math.Ceiling(WalkHalfM / WalkSideM), reach = (int)(fit * Structures.WalkBeamInM / WalkSideM);
            float Rock(int i) => 0.5f * (rock[k, i] + Math.Min(rock[Math.Max(0, k - 1), i], rock[Math.Min(rock.GetLength(0) - 1, k + 1), i]));
            int held = 0;
            float beam = y - WalkBeamDownM + WalkHoldM;
            for (int q = half; q <= reach; q++)
                for (int side = -1; side <= 1; side += 2)
                {
                    int i = at + side * q;
                    if (i >= 0 && i < rock.GetLength(1) && Rock(i) >= beam) held |= side < 0 ? 1 : 2;
                }
            float leg = y - Math.Min(fit, WalkPropFit) * Structures.WalkPropM + WalkHoldM;
            return Rock(at - half) >= leg && Rock(at + half) >= leg ? held | 4 : held;
        }

        static List<(int k, int j, int h, bool ladder)> WalkPath(int n, int wide, int tall, (float x, float z, float px, float pz)[] line, float[,] rock, bool[,] under, Func<int, int, float> seated, float low, int loose, float fit)
        {
            int layer = wide * tall, ladders = (int)(WalkLadderMostM / (Structures.WalkLadderLean * WalkStepM));
            var cost = new float[(n + 1) * layer];
            var back = new int[(n + 1) * layer];
            for (int i = 0; i < cost.Length; i++) cost[i] = float.MaxValue;
            var highest = new float[n + 1, wide];
            for (int k = 0; k <= n; k++) for (int j = 0; j < wide; j++) highest[k, j] = Highest(rock, line, k, j);
            bool Open(int k, int j, float y)
            {
                if (loose > 2) return true;
                float top = highest[k, j];
                return top <= y + WalkLiftM - WalkClearM && !(under[k, j] && y - top < WalkHeadM);
            }
            bool Even(int k, int to, int j)
            {
                var (dx, dz, l) = Chord(k, to, j);
                return Math.Abs(l - (to - k) * WalkStepM) <= WalkEvenM && Faces(k - 1, k) && Faces(k - 2, k - 1) && Faces(k - 3, k - 2) && Faces(to, to + 1) && Faces(to + 1, to + 2) && Faces(to + 2, to + 3);
                bool Faces(int a, int b)
                {
                    if (a < 0 || b > n) return true;
                    var (ex, ez, m) = Chord(a, b, j);
                    return dx * ex + dz * ez >= WalkFaceCos * l * m;
                }
            }
            (float x, float z, float l) Chord(int a, int b, int j)
            {
                float o = (j - WalkSides) * WalkSideM, dx = line[b].x - line[a].x + o * (line[b].px - line[a].px), dz = line[b].z - line[a].z + o * (line[b].pz - line[a].pz);
                return (dx, dz, (float)Math.Sqrt(dx * dx + dz * dz));
            }
            bool Onward(int k, int j, int a)
            {
                float o = (j - WalkSides) * WalkSideM, q = (a - WalkSides) * WalkSideM, dx = line[k + 1].x - line[k].x + q * line[k + 1].px - o * line[k].px, dz = line[k + 1].z - line[k].z + q * line[k + 1].pz - o * line[k].pz, on = Math.Max(WalkOnM, WalkTightM * Math.Abs(line[k].px * line[k + 1].pz - line[k].pz * line[k + 1].px));
                return dz * line[k].px - dx * line[k].pz >= on && dz * line[k + 1].px - dx * line[k + 1].pz >= on;
            }
            bool Free(int k, int j, float y) => Open(k, j, y) && (loose > 0 || Held(k, j, y) != 0);
            int Held(int k, int j, float y) => Holds(rock, k, j, y, fit) & (under[k, j] ? 3 : 7);
            bool Shared(int k, int j, float y, int a, float up) => loose > 0 || (Held(k, j, y) & Held(k + 1, a, up)) != 0;
            bool Lands(int k, int j, float y)
            {
                if (Math.Abs(j - WalkSides) > WalkEnds || !Open(k, j, y)) return false;
                if (loose > 1) return y + WalkLiftM - rock[k, j - WalkSides + WalkLooks] <= WalkBandM;
                return Open(Out(k), j, y) && Math.Abs(y + WalkLiftM - seated(k, j)) <= WalkLandM;
            }
            float EndCost(int k, int j)
            {
                int at = j - WalkSides + WalkLooks, half = (int)Math.Ceiling(WalkHalfM / WalkSideM);
                float least = float.MaxValue, most = float.MinValue;
                for (int q = at - half; q <= at + half; q++) (least, most) = (Math.Min(least, rock[k, q]), Math.Max(most, rock[k, q]));
                return WalkTurnCost * Math.Abs(j - WalkSides) + Math.Min(WalkCrossMost, WalkCrossCost * Math.Max(0f, most - least - WalkCrossFlatM));
            }
            int Out(int k) => Math.Max(0, Math.Min(n, k + (2 * k < n ? -1 : 1)));
            float Drop(int k, int j, float y) => y + WalkLiftM - Math.Min(rock[k, j - WalkSides + WalkLooks], rock[Out(k), j - WalkSides + WalkLooks]);
            bool Stands(int k, int j, float y, float rise) => loose > 1 || rise + Drop(k, j, y) <= WalkLadderMostM;
            for (int k = 0; k <= WalkLap; k++)
                for (int j = 0; j < wide; j++)
                    for (int h = 0; h < tall; h++)
                        if (Lands(k, j, low + h * WalkRiseM)) (cost[k * layer + j * tall + h], back[k * layer + j * tall + h]) = (WalkLapCost * Math.Max(0, WalkLap - k) + EndCost(k, j), -1);
            for (int k = 0; k < n; k++)
                for (int j = 0; j < wide; j++)
                    for (int h = 0; h < tall; h++)
                    {
                        int from = k * layer + j * tall + h;
                        float c = cost[from], y = low + h * WalkRiseM;
                        if (c == float.MaxValue) continue;
                        for (int dj = -1; dj <= 1; dj++)
                            for (int dh = -1; dh <= 1; dh++)
                            {
                                int a = j + dj, b = h + dh;
                                if (a < 0 || a >= wide || b < 0 || b >= tall || !Onward(k, j, a) || !Free(k + 1, a, low + b * WalkRiseM) || !Shared(k, j, y, a, low + b * WalkRiseM)) continue;
                                float side = (a - WalkSides) * WalkSideM;
                                Reach(from, (k + 1) * layer + a * tall + b, c + WalkSideCost * side * side + WalkTurnCost * (Math.Abs(dj) + Math.Max(0, dj * Bend(line, k))) + WalkClimbCost * Math.Abs(dh) + WalkGapCost * Math.Max(0f, low + b * WalkRiseM - highest[k + 1, a]));
                            }
                        for (int r = 1; r <= ladders && k + r <= n && Even(k, k + r, j); r++)
                            for (int up = -1; up <= 1; up += 2)
                            {
                                float rise = up * r * Structures.WalkLadderLean * WalkStepM;
                                int b = h + (int)Math.Round(rise / WalkRiseM), rest = Math.Min(n, k + r + WalkRest);
                                if (b < 0 || b >= tall || rest < n && rest - k - r < WalkRest) continue;
                                if (up > 0 && back[from] < 0 && !Stands(k, j, y, rise)) continue;
                                bool ok = Free(k + r, j, y + rise);
                                for (int q = 1; q < r && ok; q++) ok = Open(k + q, j, y + rise * q / r);
                                for (int q = k + r + 1; q <= rest && ok; q++) ok = Free(q, j, y + rise) && Shared(q - 1, j, y + rise, j, y + rise);
                                if (!ok) continue;
                                if (k + r >= n - WalkLap && Lands(k + r, j, y + rise) && (up > 0 || Stands(k + r, j, y + rise, -rise))) Reach(from, (k + r) * layer + j * tall + b, c + WalkLadderCost);
                                float side = (j - WalkSides) * WalkSideM;
                                Reach(from, rest * layer + j * tall + b, c + WalkLadderCost + (rest - k) * WalkSideCost * side * side);
                            }
                    }
            void Reach(int from, int to, float c)
            {
                if (c >= cost[to]) return;
                cost[to] = c;
                back[to] = from;
            }
            int goal = -1;
            float least = float.MaxValue;
            for (int k = n - WalkLap; k <= n; k++)
                for (int j = 0; j < wide; j++)
                    for (int h = 0; h < tall; h++)
                    {
                        float c = cost[k * layer + j * tall + h] + WalkLapCost * (k - n + WalkLap) + EndCost(k, j);
                        if (c < least && Lands(k, j, low + h * WalkRiseM)) (least, goal) = (c, k * layer + j * tall + h);
                    }
            if (goal < 0) return null;
            var path = new List<(int k, int j, int h, bool ladder)>();
            for (int at = goal; ;)
            {
                int k = at / layer, j = at % layer / tall, h = at % tall;
                if (back[at] < 0) { path.Add((k, j, h, false)); break; }
                int from = back[at], fk = from / layer, fh = from % tall, dh = Math.Abs(h - fh);
                if (dh > 1 || k - fk > 1)
                {
                    int foot = fk + (int)Math.Round(dh * WalkRiseM / (Structures.WalkLadderLean * WalkStepM));
                    for (int q = k; q > foot; q--) path.Add((q, j, h, false));
                    path.Add((foot, j, h, true));
                }
                else path.Add((k, j, h, false));
                at = from;
            }
            path.Reverse();
            return loose > 0 || fit < 1f || Firm() ? path : WalkPath(n, wide, tall, line, rock, under, seated, low, loose, WalkLeastFit);

            bool Firm()
            {
                for (int a = 0, b; a < path.Count; a = b + 1)
                {
                    float len = 0f;
                    for (b = a; b + 1 < path.Count && !path[b + 1].ladder; b++) len += Apart(path[b].k, path[b].j, path[b + 1].k, path[b + 1].j);
                    fit = Math.Min(1f, len / (WalkCells(len) * WalkCellM));
                    for (int i = a; i < b; i++) if (!Shared(path[i].k, path[i].j, low + path[i].h * WalkRiseM, path[i + 1].j, low + path[i + 1].h * WalkRiseM)) return false;
                }
                return true;
            }
            float Apart(int k, int j, int b, int a)
            {
                float o = (j - WalkSides) * WalkSideM, q = (a - WalkSides) * WalkSideM;
                return (float)Math.Sqrt(Sq(line[b].x - line[k].x + q * line[b].px - o * line[k].px) + Sq(line[b].z - line[k].z + q * line[b].pz - o * line[k].pz));
            }
        }
    }
}
