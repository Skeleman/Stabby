using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class TownStreets
    {
        static void Tie(TownStreetPlan p, List<int> spare, int[] up, bool[] keep, Func<int, bool> counted)
        {
            spare.Sort((x, y) => p.Edges[x].Length != p.Edges[y].Length ? p.Edges[x].Length.CompareTo(p.Edges[y].Length) : x.CompareTo(y));
            var added = new List<int>();
            foreach (int k in spare)
            {
                int ra = TownStreetChecks.Root(up, p.Edges[k].A), rb = TownStreetChecks.Root(up, p.Edges[k].B);
                if (ra == rb) continue;
                up[ra] = rb;
                keep[k] = true;
                added.Add(k);
            }
            var deg = new int[p.Nodes.Length / 2];
            for (int k = 0; k < p.Edges.Length; k++)
                if (keep[k] && counted(k)) { deg[p.Edges[k].A]++; deg[p.Edges[k].B]++; }
            for (bool again = true; again;)
            {
                again = false;
                foreach (int k in added)
                {
                    if (!keep[k] || deg[p.Edges[k].A] > 1 && deg[p.Edges[k].B] > 1) continue;
                    keep[k] = false;
                    deg[p.Edges[k].A]--; deg[p.Edges[k].B]--;
                    again = true;
                }
            }
        }

        static int[] Keep(TownStreetPlan p, bool[] keep)
        {
            var moved = new int[p.Points.Length / 2];
            var pts = new List<float>();
            var cls = new List<StreetClass>();
            var role = new List<StreetClass>();
            var own = new List<short>();
            var from = new List<int>();
            for (int i = 0; i < moved.Length; i++) moved[i] = -1;
            for (int k = 0, s = 0; k < p.Edges.Length; k++)
            {
                var e = p.Edges[k];
                while (e.First >= p.StreetStart[s + 1]) s++;
                if (!keep[k]) continue;
                bool joined = k > 0 && keep[k - 1] && p.Edges[k - 1].First >= p.StreetStart[s] && p.Edges[k - 1].First + p.Edges[k - 1].Count - 1 == e.First;
                if (joined) { cls[cls.Count - 1] = p.SegClass[e.First]; moved[e.First] = cls.Count - 1; }
                else
                {
                    from.Add(pts.Count / 2);
                    own.Add(p.StreetQuarter[s]);
                    if (p.Role != null) role.Add(p.Role[s]);
                }
                for (int i = joined ? e.First + 1 : e.First; i < e.First + e.Count; i++)
                {
                    moved[i] = pts.Count / 2;
                    pts.Add(p.Points[2 * i]); pts.Add(p.Points[2 * i + 1]);
                    cls.Add(p.SegClass[i < e.First + e.Count - 1 ? i : i - 1]);
                }
            }
            from.Add(pts.Count / 2);
            p.Points = pts.ToArray(); p.SegClass = cls.ToArray(); p.StreetQuarter = own.ToArray(); p.StreetStart = from.ToArray();
            if (p.Role != null) p.Role = role.ToArray();
            return moved;
        }

        internal static int PointAt(TownStreetPlan p, in StreetEdge e, float at, out float rest)
        {
            int i = e.First;
            for (rest = at; i < e.First + e.Count - 2 && rest >= p.SegmentM(i); i++) rest -= p.SegmentM(i);
            return i;
        }

        static bool[] Used(TownStreetPlan p, TownPlotPlan plots)
        {
            var used = new bool[p.Edges.Length];
            var met = new List<int>[p.Nodes.Length / 2];
            var front = new bool[met.Length];
            foreach (var q in plots.Plots)
                if (q.Building >= 0 && q.Edge >= 0) used[q.Edge] = true;
            for (int i = 0; i < met.Length; i++) met[i] = new List<int>();
            for (int k = 0, s = 0; k < used.Length; k++)
            {
                while (p.Edges[k].First >= p.StreetStart[s + 1]) s++;
                used[k] |= p.Role[s] == StreetClass.Main || p.Role[s] == StreetClass.Spine || p.Role[s] == StreetClass.Waterside;
                if (used[k]) front[p.Edges[k].A] = front[p.Edges[k].B] = true;
                else { met[p.Edges[k].A].Add(k); met[p.Edges[k].B].Add(k); }
            }
            var way = new float[met.Length];
            for (int i = 0; i < way.Length; i++) way[i] = float.PositiveInfinity;
            var seen = new List<int>();
            float Way(int node, int without, float left)
            {
                foreach (int n in seen) way[n] = float.PositiveInfinity;
                seen.Clear();
                seen.Add(node);
                way[node] = 0f;
                for (int done = 0; done < seen.Count; done++)
                {
                    int next = done;
                    for (int i = done + 1; i < seen.Count; i++) if (way[seen[i]] < way[seen[next]]) next = i;
                    int at = seen[next];
                    seen[next] = seen[done];
                    seen[done] = at;
                    if (front[at]) return way[at];
                    foreach (int k in met[at])
                    {
                        var e = p.Edges[k];
                        int to = e.A == at ? e.B : e.A;
                        float far = way[at] + e.Length;
                        if (k == without || far > left || far >= way[to]) continue;
                        if (float.IsPositiveInfinity(way[to])) seen.Add(to);
                        way[to] = far;
                    }
                }
                return float.PositiveInfinity;
            }
            for (int k = 0; k < used.Length; k++)
            {
                var e = p.Edges[k];
                if (!used[k] && e.Length <= TownPlots.DepthHiM) used[k] = e.Length + Way(e.A, k, TownPlots.DepthHiM - e.Length) + Way(e.B, k, TownPlots.DepthHiM - e.Length) <= TownPlots.DepthHiM;
            }
            return used;
        }

        public static List<string> IdleStreets(TownStreetPlan p, TownPlotPlan plots)
        {
            var faults = new List<string>();
            var used = Used(p, plots);
            var up = new int[p.Nodes.Length / 2];
            for (int k = 0; k < p.Edges.Length; k++)
            {
                var e = p.Edges[k];
                float loose = LooseM(p, plots, k, false) + LooseM(p, plots, k, true);
                if (loose > 0f) faults.Add(FormattableString.Invariant($"{loose:0} m of {e.Class} at {p.Points[2 * e.First]:0}, {p.Points[2 * e.First + 1]:0} runs on past its last plot"));
                if (used[k]) continue;
                for (int i = 0; i < up.Length; i++) up[i] = i;
                for (int o = 0; o < p.Edges.Length; o++)
                    if (o != k) up[TownStreetChecks.Root(up, p.Edges[o].A)] = TownStreetChecks.Root(up, p.Edges[o].B);
                bool Needs(int side)
                {
                    for (int o = 0; o < used.Length; o++) if (used[o] && TownStreetChecks.Root(up, p.Edges[o].A) == side) return true;
                    return false;
                }
                int a = TownStreetChecks.Root(up, e.A), b = TownStreetChecks.Root(up, e.B);
                if (a != b && Needs(a) && Needs(b)) continue;
                faults.Add(FormattableString.Invariant($"{e.Length:0} m of {e.Class} at {p.Points[2 * e.First]:0}, {p.Points[2 * e.First + 1]:0} serves no plot, arrival or connection"));
            }
            return faults;
        }

        public static void DropIdle(TownStreetPlan p, TownPlotPlan plots)
        {
            var at = new (int point, float rest)[plots.Plots.Length];
            for (int i = 0; i < at.Length; i++) at[i].point = PointAt(p, p.Edges[plots.Plots[i].Edge], plots.Plots[i].At, out at[i].rest);
            var used = Used(p, plots);
            var up = new int[p.Nodes.Length / 2];
            for (int i = 0; i < up.Length; i++) up[i] = i;
            var keep = (bool[])used.Clone();
            var spare = new List<int>();
            for (int k = 0; k < keep.Length; k++)
            {
                var e = p.Edges[k];
                if (!used[k]) { spare.Add(k); continue; }
                up[TownStreetChecks.Root(up, e.A)] = TownStreetChecks.Root(up, e.B);
            }
            Tie(p, spare, up, keep, k => true);
            var held = new bool[p.Points.Length / 2];
            for (int k = 0; k < keep.Length; k++)
                for (int i = p.Edges[k].First; i < p.Edges[k].First + p.Edges[k].Count - 1; i++) held[i] = keep[k];
            var moved = Keep(p, keep);
            Graph(p, null);
            for (int i = 0; i < at.Length; i++)
            {
                ref var q = ref plots.Plots[i];
                int point = held[at[i].point] ? moved[at[i].point] : -1;
                q.Edge = point < 0 ? -1 : Array.FindIndex(p.Edges, e => e.First <= point && point < e.First + e.Count - 1);
                if (q.Edge < 0) continue;
                q.At = at[i].rest;
                for (int k = p.Edges[q.Edge].First; k < point; k++) q.At += p.SegmentM(k);
            }
            for (int k = 0; k < p.Edges.Length; k++)
                foreach (bool tail in new[] { false, true })
                    while (EndAtPlot(p, plots, k, tail)) { }
            Graph(p, null);
        }

        static float LooseM(TownStreetPlan p, TownPlotPlan plots, int k, bool tail)
        {
            var e = p.Edges[k];
            int s = StreetOf(p, e.First), node = tail ? e.B : e.A, end = tail ? e.First + e.Count - 1 : e.First;
            if (p.Role[s] == StreetClass.Main || p.Role[s] == StreetClass.Spine || Array.FindAll(p.Edges, o => o.A == node || o.B == node).Length > 1) return 0f;
            float x = p.Points[2 * end], z = p.Points[2 * end + 1], past = float.MaxValue;
            foreach (var q in plots.Plots) if (q.Edge == k && q.Building >= 0) past = Math.Min(past, Math.Abs(q.Along(x, z)) - 0.5f * q.Frontage);
            return past <= TownPlots.FrontHiM || past >= e.Length ? 0f : past;
        }

        static int StreetOf(TownStreetPlan p, int point)
        {
            int s = Array.BinarySearch(p.StreetStart, point);
            return s < 0 ? ~s - 1 : s;
        }

        static bool EndAtPlot(TownStreetPlan p, TownPlotPlan plots, int k, bool tail)
        {
            var e = p.Edges[k];
            float past = LooseM(p, plots, k, tail);
            if (past <= 0f) return false;
            int s = StreetOf(p, e.First);
            int way = tail ? -1 : 1, i = tail ? e.First + e.Count - 1 : e.First, gone = 0;
            float left = past;
            for (; left >= p.SegmentM(tail ? i - 1 : i); i += way, gone++) left -= p.SegmentM(tail ? i - 1 : i);
            float f = left / p.SegmentM(tail ? i - 1 : i);
            p.Points[2 * i] += (p.Points[2 * (i + way)] - p.Points[2 * i]) * f;
            p.Points[2 * i + 1] += (p.Points[2 * (i + way) + 1] - p.Points[2 * i + 1]) * f;
            int from = tail ? i + 1 : e.First;
            var pts = new List<float>(p.Points);
            var cls = new List<StreetClass>(p.SegClass);
            pts.RemoveRange(2 * from, 2 * gone);
            cls.RemoveRange(from, gone);
            p.Points = pts.ToArray(); p.SegClass = cls.ToArray();
            for (int o = s + 1; o < p.StreetStart.Length; o++) p.StreetStart[o] -= gone;
            for (int o = 0; o < p.Edges.Length; o++) if (o > k) p.Edges[o].First -= gone;
            p.Edges[k].Count -= gone;
            p.Edges[k].Length -= past;
            for (int o = 0; o < plots.Plots.Length && !tail; o++) if (plots.Plots[o].Edge == k) plots.Plots[o].At -= past;
            return true;
        }
    }
}
