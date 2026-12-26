using System.Collections.Generic;

namespace Stabby.World
{
    public struct AnchorPath
    {
        public int Town, District, Plot, Key, Item, Slot;

        public bool Fits => Town < ObjectIds.LoneTown && ObjectIds.AnchorFits(Town, District, Plot, Key, Item, Slot);
        public ulong Id => ObjectIds.Anchor(Town, District, Plot, Key, Item, Slot);
        public override string ToString() => $"{Town}/{District}/{Plot}/{Key}/{Item}/{Slot}";
    }

    public static class TownAnchors
    {
        public static int PlotUnder(TownPlan p, float x, float z)
        {
            for (int i = 0; i < p.Plots.Length; i++)
            {
                var q = p.Plots[i];
                if (!q.Tread && q.Under(x, z) && q.PadGap(x, z, out _) <= 0f) return i;
            }
            return -1;
        }

        static int At(int[] from, int i) => i < from.Length && from[i] >= 0 ? from[i] : -1;

        public static AnchorPath[] PlotPaths(TownPlan p)
        {
            var paths = new AnchorPath[p.Plots.Length];
            for (int i = 0, free = 0; i < paths.Length; i++)
            {
                int d = At(p.PlotDistricts, i);
                paths[i] = new AnchorPath { Town = p.Landmark, District = d, Plot = d >= 0 ? p.PlotOrdinals[i] : free++ };
            }
            return paths;
        }

        public static AnchorPath[] Paths(TownPlan p, ObjectLibrary lib)
        {
            var paths = new AnchorPath[p.Members.Count + p.Works.Count];
            var next = new Dictionary<(int, int, int), int>();
            for (int i = 0; i < paths.Length; i++)
            {
                bool member = i < p.Members.Count;
                var o = member ? p.Members[i] : p.Works[i - p.Members.Count];
                int district = member ? At(p.MemberDistricts, i) : -1, plot = district >= 0 ? At(p.MemberPlots, i) : -1, key = lib.Objects[o.Def].Key;
                next.TryGetValue((district, plot, key), out int item);
                next[(district, plot, key)] = item + 1;
                paths[i] = new AnchorPath { Town = p.Landmark, District = district, Plot = plot, Key = key, Item = item };
            }
            return paths;
        }

        public static void Assign(TownPlan p, ObjectLibrary lib)
        {
            var paths = Paths(p, lib);
            for (int i = 0; i < paths.Length; i++)
            {
                bool member = i < p.Members.Count;
                var o = member ? p.Members[i] : p.Works[i - p.Members.Count];
                o.Id = paths[i].Fits ? paths[i].Id : 0;
                if (member) p.Members[i] = o;
                else p.Works[i - p.Members.Count] = o;
            }
        }

        public static string Fault(TownPlan[] plans, ObjectLibrary lib, Dictionary<ulong, string> seen = null)
        {
            seen ??= new Dictionary<ulong, string>();
            foreach (var p in plans)
            {
                string Check(AnchorPath a, ulong stored, string what)
                {
                    if (!a.Fits) return $"{what} path {a} overflows its id fields";
                    ulong id = a.Id;
                    if (stored != id) return $"{what} path {a} holds id {stored:x}, not {id:x}";
                    if (seen.TryGetValue(id, out var had)) return $"{what} and {had} share anchor {id:x}";
                    seen[id] = what;
                    return null;
                }
                var plots = PlotPaths(p);
                for (int i = 0; i < plots.Length; i++)
                {
                    string f = Check(plots[i], plots[i].Fits ? plots[i].Id : 0, $"town {p.Landmark} plot {i}");
                    if (f != null) return f;
                }
                var paths = Paths(p, lib);
                for (int i = 0; i < paths.Length; i++)
                {
                    bool member = i < p.Members.Count;
                    var o = member ? p.Members[i] : p.Works[i - p.Members.Count];
                    string f = Check(paths[i], o.Id, $"town {p.Landmark} {(member ? "member" : "work")} {i} ({lib.Objects[o.Def].Id})");
                    if (f != null) return f;
                }
            }
            return null;
        }
    }
}
