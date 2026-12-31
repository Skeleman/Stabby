using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float WalkHalfM = 0.75f, WalkClearM = 0.04f, WalkDeckGrade = 0.25f, WalkMostM = 30f, WalkLadderMostM = 3.5f, WalkLadderLean = 2f, WalkRestM = 1f, WalkBeamInM = 2.4f, WalkPropM = 3.8f, WalkHoldM = 0.25f, WalkBeamDownM = 0.2f, WalkHeadM = 2.4f, WalkLiftM = 0.05f, WalkEndM = 1.25f;
        const float WalkStepM = 0.5f, WalkSideM = 0.25f, WalkRiseM = WalkDeckGrade * WalkStepM, WalkAsideM = 2.5f, WalkLookM = 4f, WalkBandM = 4f, WalkSideCost = 0.02f, WalkTurnCost = 0.05f, WalkGapCost = 0.01f, WalkClimbCost = 0.02f, WalkLadderCost = 2f, WalkEndCost = 0.2f, WalkLeanWide = 0.85f;
        const int WalkSides = (int)(WalkAsideM / WalkSideM), WalkLooks = (int)(WalkLookM / WalkSideM), WalkEnds = (int)(WalkEndM / WalkSideM), WalkRest = (int)(WalkRestM / WalkStepM);
        const string WalkNoBed = "no bed at its end", WalkLong = "too long", WalkSteep = "too steep for its ladders", WalkBlocked = "rock in the way", WalkLoose = "no rock for its beams";

        public struct WalkPoint
        {
            public float X, Y, Z, Off;
            public int Hold;
            public bool Ladder;
        }

        public sealed class WalkRun
        {
            public int From, To;
            public int[] Pieces;
            public float[] X, Z;
            public float Ya, Yb, Len;
            public string Why, Dbg;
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
            foreach (var r in runs) if (r.Path != null) nodes[r.From].Carried = nodes[r.To].Carried = true;
            return runs;
        }

        static bool Meets(WalkPoint[] a, WalkPoint[] b)
        {
            foreach (var p in a)
                foreach (var q in b)
                    if ((p.X - q.X) * (p.X - q.X) + (p.Z - q.Z) * (p.Z - q.Z) < 4f * WalkLeanWide * WalkLeanWide && Math.Abs(p.Y - q.Y) < WalkHeadM + WalkLiftM) return true;
            return false;
        }

        void PlanWalk(RoadSegment[] segs, WalkRun run, List<BenchPiece> pieces, List<BenchNode> nodes, FeatureEdit[] near)
        {
            int n = Math.Max(1, (int)Math.Round(run.Len / WalkStepM)), wide = 2 * WalkSides + 1, looks = 2 * WalkLooks + 1;
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue, lead = WalkLookM + 1f;
            for (int i = 0; i < run.X.Length; i++) (x0, z0, x1, z1) = (Math.Min(x0, run.X[i] - lead), Math.Min(z0, run.Z[i] - lead), Math.Max(x1, run.X[i] + lead), Math.Max(z1, run.Z[i] + lead));
            var laid = new List<FeatureEdit>();
            void Add(FeatureEdit[] from) { foreach (var e in from) if (e.MinX < x1 && e.MaxX > x0 && e.MinZ < z1 && e.MaxZ > z0) laid.Add(e); }
            Add(near);
            foreach (var p in pieces) if (p.Want && p.Pad?.Edits != null) Add(p.Pad.Edits);
            var edits = new EditArray { Items = laid.ToArray() };
            var ground = new DetailGround { Detail = detail };
            var own = new HashSet<int>();
            foreach (int i in run.Pieces) own.Add(pieces[i].Seg);
            foreach (int v in new[] { run.From, run.To }) foreach (var a in nodes[v].Arms) own.Add(pieces[a.piece].Seg);
            var line = new (float x, float z, float px, float pz)[n + 1];
            var rock = new float[n + 1, looks];
            var under = new bool[n + 1, wide];
            for (int k = 0; k <= n; k++)
            {
                float t = run.Len * k / n;
                var (x, z) = Along(run, t);
                var (ax, az) = Along(run, t - 1f);
                var (bx, bz) = Along(run, t + 1f);
                float dx = bx - ax, dz = bz - az, l = (float)Math.Sqrt(dx * dx + dz * dz);
                line[k] = (x, z, dz / l, -dx / l);
                for (int j = 0; j < looks; j++)
                {
                    float o = (j - WalkLooks) * WalkSideM;
                    rock[k, j] = WorldChecks.SurfaceAt(this, ground, edits, x + line[k].px * o, z + line[k].pz * o);
                }
                for (int j = 0; j < wide; j++)
                {
                    float o = (j - WalkSides) * WalkSideM;
                    under[k, j] = OtherTread(segs, own, x + line[k].px * o, z + line[k].pz * o);
                }
            }
            float low = Math.Min(run.Ya, run.Yb) - WalkBandM;
            int tall = (int)((Math.Abs(run.Ya - run.Yb) + 2f * WalkBandM) / WalkRiseM) + 1;
            int start = (int)Math.Round((run.Ya - low) / WalkRiseM), end = (int)Math.Round((run.Yb - low) / WalkRiseM);
            var sb = new System.Text.StringBuilder();
            for (int k = 0; k <= n; k++) { sb.Append("\n     " + k + ": "); for (int j = 0; j < wide; j += 2) sb.Append((Highest(rock, k, j) - run.Ya).ToString("F1", System.Globalization.CultureInfo.InvariantCulture).PadLeft(6)); sb.Append(under[k, WalkSides] ? " U" : ""); }
            run.Dbg = sb.ToString();
            for (int loose = 0; loose < 3; loose++)
            {
                var path = WalkPath(n, wide, tall, start, end, rock, under, low, loose);
                if (path == null) continue;
                if (loose > 0) { run.Why = loose == 1 ? WalkLoose : WalkBlocked; return; }
                float off0 = run.Ya - (low + start * WalkRiseM), off1 = run.Yb - (low + end * WalkRiseM);
                run.Path = new WalkPoint[path.Count];
                for (int i = 0; i < path.Count; i++)
                {
                    var (k, j, h, ladder) = path[i];
                    float o = (j - WalkSides) * WalkSideM, y = low + h * WalkRiseM;
                    run.Path[i] = new WalkPoint { X = line[k].x + line[k].px * o, Z = line[k].z + line[k].pz * o, Y = y + off0 + (off1 - off0) * k / n + WalkLiftM, Off = o, Hold = Holds(rock, k, j, y), Ladder = ladder };
                }
                return;
            }
            run.Why = WalkSteep;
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

        static float Highest(float[,] rock, int k, int j)
        {
            float most = float.MinValue;
            int at = j - WalkSides + WalkLooks, half = (int)Math.Ceiling(WalkHalfM / WalkSideM);
            for (int q = at - half; q <= at + half; q++) most = Math.Max(most, rock[k, q]);
            return most;
        }

        static int Holds(float[,] rock, int k, int j, float y)
        {
            int at = j - WalkSides + WalkLooks, half = (int)Math.Ceiling(WalkHalfM / WalkSideM), reach = (int)(WalkBeamInM / WalkSideM);
            float beam = y - WalkBeamDownM + WalkHoldM;
            for (int q = half; q <= reach; q++)
                for (int side = -1; side <= 1; side += 2)
                {
                    int i = at + side * q;
                    if (i >= 0 && i < rock.GetLength(1) && rock[k, i] >= beam) return side;
                }
            return rock[k, at - half] >= y - WalkPropM + WalkHoldM && rock[k, at + half] >= y - WalkPropM + WalkHoldM ? 2 : 0;
        }

        static List<(int k, int j, int h, bool ladder)> WalkPath(int n, int wide, int tall, int start, int end, float[,] rock, bool[,] under, float low, int loose)
        {
            int layer = wide * tall, ladders = (int)(WalkLadderMostM / (WalkLadderLean * WalkStepM));
            var cost = new float[(n + 1) * layer];
            var back = new int[(n + 1) * layer];
            for (int i = 0; i < cost.Length; i++) cost[i] = float.MaxValue;
            var highest = new float[n + 1, wide];
            for (int k = 0; k <= n; k++) for (int j = 0; j < wide; j++) highest[k, j] = Highest(rock, k, j);
            bool Open(int k, int j, float y)
            {
                if (loose > 1) return true;
                float top = highest[k, j];
                return top <= y + WalkLiftM - WalkClearM && !(under[k, j] && y - top < WalkHeadM);
            }
            bool Free(int k, int j, float y) => Open(k, j, y) && (loose > 0 || k == 0 || k == n || Holds(rock, k, j, y) != 0);
            for (int j = WalkSides - WalkEnds; j <= WalkSides + WalkEnds; j++) for (int h = start; h <= start + 1; h++) if (Open(0, j, low + h * WalkRiseM)) cost[j * tall + h] = WalkEndCost * (h - start);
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
                                if (a < 0 || a >= wide || b < 0 || b >= tall || !Free(k + 1, a, low + b * WalkRiseM)) continue;
                                float side = (a - WalkSides) * WalkSideM;
                                Reach(from, (k + 1) * layer + a * tall + b, c + WalkSideCost * side * side + WalkTurnCost * Math.Abs(dj) + WalkClimbCost * Math.Abs(dh) + WalkGapCost * Math.Max(0f, low + b * WalkRiseM - highest[k + 1, a]));
                            }
                        for (int r = 1; r <= ladders && k + r <= n; r++)
                            for (int up = -1; up <= 1; up += 2)
                            {
                                float rise = up * r * WalkLadderLean * WalkStepM;
                                int b = h + (int)Math.Round(rise / WalkRiseM), rest = Math.Min(n, k + r + WalkRest);
                                if (b < 0 || b >= tall || rest < n && rest - k - r < WalkRest) continue;
                                bool ok = Free(k + r, j, y + rise);
                                for (int q = 1; q < r && ok; q++) ok = Open(k + q, j, y + rise * q / r);
                                for (int q = k + r + 1; q <= rest && ok; q++) ok = Free(q, j, y + rise);
                                if (!ok) continue;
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
            int goal = n * layer + WalkSides * tall + end;
            for (int j = WalkSides - WalkEnds; j <= WalkSides + WalkEnds; j++) for (int h = end; h <= end + 1; h++) if (cost[n * layer + j * tall + h] + WalkEndCost * (h - end) < cost[goal]) goal = n * layer + j * tall + h;
            if (cost[goal] == float.MaxValue) return null;
            var path = new List<(int, int, int, bool)>();
            for (int at = goal; ;)
            {
                int k = at / layer, j = at % layer / tall, h = at % tall;
                if (k == 0) { path.Add((k, j, h, false)); break; }
                int from = back[at], fk = from / layer, fh = from % tall, dh = Math.Abs(h - fh);
                if (dh > 1 || k - fk > 1)
                {
                    int foot = fk + (int)Math.Round(dh * WalkRiseM / (WalkLadderLean * WalkStepM));
                    for (int q = k; q > foot; q--) path.Add((q, j, h, false));
                    path.Add((foot, j, h, true));
                }
                else path.Add((k, j, h, false));
                at = from;
            }
            path.Reverse();
            return path;
        }
    }
}
