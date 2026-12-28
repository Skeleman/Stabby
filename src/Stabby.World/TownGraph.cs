using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public struct StreetNode
    {
        public const byte Gate = 1, Road = 2;
        public float X, Z;
        public ushort First;
        public byte Marks;
    }

    public struct StreetLink
    {
        public float LengthM;
        public ushort To;
        public StreetClass Class;
    }

    public struct TownDoor
    {
        public float AlongM;
        public ushort Member, Link;
    }

    public sealed class TownGraph
    {
        public float WidthM;
        public StreetNode[] Nodes = Array.Empty<StreetNode>();
        public StreetLink[] Links = Array.Empty<StreetLink>();
        public TownDoor[] Doors = Array.Empty<TownDoor>();

        public int End(int node) => node + 1 < Nodes.Length ? Nodes[node + 1].First : Links.Length;

        public int From(int link)
        {
            int lo = 0, hi = Nodes.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (Nodes[mid].First <= link) lo = mid; else hi = mid - 1;
            }
            return lo;
        }

        public int NodeAt(float x, float z)
        {
            int best = -1;
            float least = WorldChecks.LaneJoinM * WorldChecks.LaneJoinM;
            for (int k = 0; k < Nodes.Length; k++)
            {
                float dx = Nodes[k].X - x, dz = Nodes[k].Z - z, d = dx * dx + dz * dz;
                if (d <= least) { least = d; best = k; }
            }
            return best;
        }

        public void Spot(TownDoor door, out float x, out float z)
        {
            var link = Links[door.Link];
            var a = Nodes[From(door.Link)];
            var b = Nodes[link.To];
            float t = link.LengthM > 0f ? door.AlongM / link.LengthM : 0f;
            x = a.X + (b.X - a.X) * t;
            z = a.Z + (b.Z - a.Z) * t;
        }

        public static TownGraph Of(TownPlan p, IReadOnlyList<(float x, float z)> roadEnds, IReadOnlyList<(int member, float x, float z)> doors)
        {
            const float joinM2 = WorldChecks.LaneJoinM * WorldChecks.LaneJoinM;
            var l = p.Lanes;
            var nodes = new List<StreetNode>();
            int Node(float x, float z, byte marks)
            {
                for (int k = 0; k < nodes.Count; k++)
                {
                    var n = nodes[k];
                    if ((n.X - x) * (n.X - x) + (n.Z - z) * (n.Z - z) > joinM2) continue;
                    n.Marks |= marks;
                    nodes[k] = n;
                    return k;
                }
                nodes.Add(new StreetNode { X = x, Z = z, Marks = marks });
                return nodes.Count - 1;
            }
            void Join(float x, float z, byte marks)
            {
                if (p.StreetGap(x, z, out _, out _) <= WorldChecks.LaneJoinM) Node(x, z, marks);
            }
            for (int k = 0; k < l.Length; k += 2) Node(l[k], l[k + 1], 0);
            for (int k = 0; k < p.Gates; k++) Join(p.Arrivals[2 * k], p.Arrivals[2 * k + 1], StreetNode.Gate);
            foreach (var (x, z) in roadEnds) Join(x, z, StreetNode.Road);

            var rows = new List<(int from, StreetLink link)>();
            var seen = new HashSet<(int, int)>();
            var on = new List<(float t, int node)>();
            for (int k = 0; k + 3 < l.Length; k += 4)
            {
                float dx = l[k + 2] - l[k], dz = l[k + 3] - l[k + 1], l2 = dx * dx + dz * dz;
                on.Clear();
                for (int n = 0; n < nodes.Count; n++)
                    if (ObjectField.PointSegment2(nodes[n].X, nodes[n].Z, l[k], l[k + 1], l[k + 2], l[k + 3]) <= joinM2)
                        on.Add((l2 > 0f ? ((nodes[n].X - l[k]) * dx + (nodes[n].Z - l[k + 1]) * dz) / l2 : 0f, n));
                on.Sort();
                for (int i = 1; i < on.Count; i++)
                {
                    int a = on[i - 1].node, b = on[i].node;
                    if (!seen.Add((Math.Min(a, b), Math.Max(a, b)))) continue;
                    float ex = nodes[b].X - nodes[a].X, ez = nodes[b].Z - nodes[a].Z;
                    var link = new StreetLink { LengthM = (float)Math.Sqrt(ex * ex + ez * ez), To = checked((ushort)b), Class = p.LaneClass[k / 4] };
                    rows.Add((a, link));
                    link.To = checked((ushort)a);
                    rows.Add((b, link));
                }
            }
            rows.Sort((a, b) => a.from != b.from ? a.from.CompareTo(b.from) : a.link.To.CompareTo(b.link.To));
            var g = new TownGraph { WidthM = p.LaneWidthM, Nodes = nodes.ToArray(), Links = new StreetLink[rows.Count] };
            for (int k = 0, at = 0; k < g.Nodes.Length; k++)
            {
                g.Nodes[k].First = checked((ushort)at);
                for (; at < rows.Count && rows[at].from == k; at++) g.Links[at] = rows[at].link;
            }
            if (rows.Count > 0) g.Doors = new TownDoor[doors.Count];
            for (int d = 0; d < g.Doors.Length; d++)
            {
                var (member, x, z) = doors[d];
                float least = float.MaxValue;
                for (int k = 0; k < rows.Count; k++)
                {
                    var (from, link) = rows[k];
                    if (from > link.To) continue;
                    var a = g.Nodes[from];
                    float dx = g.Nodes[link.To].X - a.X, dz = g.Nodes[link.To].Z - a.Z, l2 = dx * dx + dz * dz;
                    float t = l2 > 0f ? Math.Max(0f, Math.Min(1f, ((x - a.X) * dx + (z - a.Z) * dz) / l2)) : 0f, ox = a.X + t * dx - x, oz = a.Z + t * dz - z;
                    if (ox * ox + oz * oz >= least) continue;
                    least = ox * ox + oz * oz;
                    g.Doors[d] = new TownDoor { Member = checked((ushort)member), Link = (ushort)k, AlongM = t * link.LengthM };
                }
            }
            return g;
        }
    }

    public sealed partial class ObjectField
    {
        readonly object graphLock = new object();
        TownGraph[] townGraphs;

        public TownGraph[] TownGraphs()
        {
            var found = townGraphs;
            if (found != null) return found;
            var plans = TownPlans();
            Roads();
            lock (graphLock)
            {
                if (townGraphs != null) return townGraphs;
                var all = new TownGraph[plans.Length];
                Workers.For(0, plans.Length, k => all[k] = GraphOf(plans[k]));
                return townGraphs = all;
            }
        }

        public TownGraph GraphOf(TownPlan p)
        {
            var ends = new List<(float x, float z)>();
            foreach (var r in RoadsInto(p))
            {
                ends.Add((r.X0, r.Z0));
                ends.Add((r.X1, r.Z1));
                for (int k = 0; k + 1 < p.Lanes.Length; k += 2)
                    if (r.Distance(p.Lanes[k], p.Lanes[k + 1]) <= WorldChecks.LaneJoinM) ends.Add((p.Lanes[k], p.Lanes[k + 1]));
            }
            var doors = new List<(int member, float x, float z)>();
            for (int k = 0; k < p.Members.Count; k++)
            {
                if (!Plotted(p.Members[k].Def)) continue;
                DoorSpot(p.Members[k], out float x, out float z);
                doors.Add((k, x, z));
            }
            return TownGraph.Of(p, ends, doors);
        }

        internal List<RoadSegment> RoadsInto(TownPlan p)
        {
            var into = new List<RoadSegment>();
            foreach (var r in Roads())
            {
                if (r.Kind == RoadSegment.Yard || r.Kind == RoadSegment.Path || r.Distance(p.X, p.Z) > p.Radius + RoadHalfM) continue;
                bool street = p.StreetGap(r.X0, r.Z0, out _, out _) <= WorldChecks.LaneJoinM && p.StreetGap(r.X1, r.Z1, out _, out _) <= WorldChecks.LaneJoinM;
                if (!street) into.Add(r);
            }
            return into;
        }
    }

    public static partial class WorldChecks
    {
        public static string GraphFault(ObjectField field, TownPlan p, TownGraph g)
        {
            if (g.Nodes.Length == 0 || g.Links.Length == 0) return "has no street graph";
            var group = new int[g.Nodes.Length];
            for (int k = 0; k < group.Length; k++) group[k] = k;
            for (int k = 0; k < group.Length; k++)
                for (int i = g.Nodes[k].First; i < g.End(k); i++) group[TownStreetChecks.Root(group, k)] = TownStreetChecks.Root(group, g.Links[i].To);
            int all = TownStreetChecks.Root(group, 0);
            for (int k = 1; k < group.Length; k++)
                if (TownStreetChecks.Root(group, k) != all) return $"has a street graph in pieces, one at {g.Nodes[k].X:F0},{g.Nodes[k].Z:F0}";
            for (int k = 0; k < p.Gates; k++)
            {
                int at = g.NodeAt(p.Arrivals[2 * k], p.Arrivals[2 * k + 1]);
                if (at < 0 || (g.Nodes[at].Marks & StreetNode.Gate) == 0) return $"has a gate at {p.Arrivals[2 * k]:F0},{p.Arrivals[2 * k + 1]:F0} off its street graph";
            }
            string door = DoorFault(field, p, g);
            return door ?? RoadLinkFault(field, p, g);
        }

        static string DoorFault(ObjectField field, TownPlan p, TownGraph g)
        {
            float back = FrontReachM(field, p);
            var defs = field.Library.Objects;
            int d = 0;
            for (int k = 0; k < p.Members.Count; k++)
            {
                var m = p.Members[k];
                if (!field.Plotted(m.Def)) continue;
                string at = $"has {defs[m.Def].Id} at {m.X:F0},{m.Z:F0}";
                if (d >= g.Doors.Length || g.Doors[d].Member != k || g.Doors[d].Link >= g.Links.Length) return at + " whose door has no place on a street";
                g.Spot(g.Doors[d++], out float x, out float z);
                field.DoorSpot(m, out float dx, out float dz);
                float far = (float)Math.Sqrt((x - dx) * (x - dx) + (z - dz) * (z - dz));
                if (!(far <= back + defs[m.Def].FootprintRadius() * m.Size)) return $"{at} whose door is {far:F1} m from its street";
            }
            return null;
        }

        static string RoadLinkFault(ObjectField field, TownPlan p, TownGraph g)
        {
            var into = field.RoadsInto(p);
            int n = into.Count;
            var group = new int[n + 1];
            for (int k = 0; k <= n; k++) group[k] = k;
            void Tie(int a, int b) => group[TownStreetChecks.Root(group, a)] = TownStreetChecks.Root(group, b);
            bool Meets(RoadSegment a, RoadSegment b) => a.Distance(b.X0, b.Z0) <= LaneJoinM || a.Distance(b.X1, b.Z1) <= LaneJoinM;
            for (int a = 0; a < n; a++)
            {
                foreach (var node in g.Nodes)
                    if ((node.Marks & StreetNode.Road) != 0 && into[a].Distance(node.X, node.Z) <= LaneJoinM) { Tie(a, n); break; }
                for (int b = a + 1; b < n; b++)
                    if (Meets(into[a], into[b]) || Meets(into[b], into[a])) Tie(a, b);
            }
            int town = TownStreetChecks.Root(group, n);
            bool Reaches(float x, float z) => p.InsideGap(x, z) > LaneJoinM || p.StreetGap(x, z, out _, out _) <= p.LaneWidthM;
            for (int a = 0; a < n; a++)
            {
                if (TownStreetChecks.Root(group, a) == town) continue;
                var r = into[a];
                if (Reaches(r.X0, r.Z0)) return $"has a road at {r.X0:F0},{r.Z0:F0} that no street links to";
                if (Reaches(r.X1, r.Z1)) return $"has a road at {r.X1:F0},{r.Z1:F0} that no street links to";
            }
            return null;
        }

        static float FrontReachM(ObjectField field, TownPlan p)
        {
            var t = field.Library.Towns[p.Town];
            float back = t.Waterfront != null ? t.Waterfront.Front.SetbackHiM : 0f;
            foreach (var f in t.Fronts) back = Math.Max(back, f.SetbackHiM);
            return back + 0.5f * p.LaneWidthM + TownPlots.FrontGapM + TownPlots.StreetClearM + ObjectField.SeatBackM;
        }
    }
}
