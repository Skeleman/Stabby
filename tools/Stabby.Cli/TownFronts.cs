using System.Globalization;
using Stabby.World;

namespace Stabby.Cli;

static class TownFronts
{
    const float SeenM = 12f;

    readonly record struct Stood(int Plot, float Lo, float Hi, float WallLo, float WallHi, float Setback, int Variant);

    public static void Report(TownStreetPlan p, TownPlotPlan plots, IReadOnlyList<ObjectInstance> built, ObjectField field, float[] rings, Action<string> say)
    {
        var lib = field.Library;
        int bands = rings.Length + 1;
        var names = bands == 1 ? new[] { "all" } : bands == 2 ? ["core", "edge"] : new[] { "core", "middle", "edge" };
        var rows = Enumerable.Range(0, bands).Select(_ => (Plot: new List<float>(), Wall: new List<float>(), Eaves: new List<float>(), Gap: new List<float>(), Open: new List<float>(), Back: new List<float>())).ToArray();
        int[] apart = new int[bands], twins = new int[bands], pairs = new int[bands], blind = new int[bands], seen = new int[bands];
        float[] street = new float[bands], covered = new float[bands];
        int Band(float x, float z)
        {
            float r = MathF.Sqrt((x - p.X) * (x - p.X) + (z - p.Z) * (z - p.Z));
            int k = 0;
            while (k < rings.Length && r > rings[k]) k++;
            return k;
        }
        foreach (var e in plots.Plots.GroupBy(q => (q.Edge, q.Side)))
        {
            var line = new List<Stood>();
            foreach (var q in e.OrderBy(q => q.At))
            {
                int band = Band(q.X, q.Z);
                street[band] += q.Frontage;
                if (q.Building < 0) continue;
                var o = built[q.Building];
                var def = lib.Objects[o.Def];
                var l = Structures.Layout(def.Parts[0].Shape, ObjectMeshes.Key(def.Id, 0, o.Variant));
                float lo = float.MaxValue, hi = float.MinValue, wlo = float.MaxValue, whi = float.MinValue, near = float.MaxValue;
                void Corner(float x, float z, bool wall)
                {
                    ObjectField.Rotate(o, x * o.Size, 0f, z * o.Size, out float rx, out _, out float rz);
                    float a = q.At + 0.5f * q.Frontage + q.Along(o.X + rx, o.Z + rz);
                    if (wall) { wlo = MathF.Min(wlo, a); whi = MathF.Max(whi, a); near = MathF.Min(near, q.Into(o.X + rx, o.Z + rz)); }
                    else { lo = MathF.Min(lo, a); hi = MathF.Max(hi, a); }
                }
                foreach (var c in l.Pieces)
                    for (int k = 0; k < 4; k++)
                    {
                        float hx = (k & 1) == 0 ? -0.5f * c.Sx : 0.5f * c.Sx, hz = k < 2 ? -0.5f * c.Sz : 0.5f * c.Sz;
                        Corner(c.X + c.C * hx - c.S * hz, c.Z + c.S * hx + c.C * hz, false);
                    }
                float inner = Structures.WallInner * l.RoomUnit;
                foreach (var m in l.Rooms)
                    for (int k = 0; k < 4; k++)
                    {
                        float x = (k & 1) == 0 ? m.X0 - inner : m.X1 + inner, z = k < 2 ? m.Z0 - inner : m.Z1 + inner;
                        Corner(l.RoomCos * x - l.RoomSin * z, l.RoomSin * x + l.RoomCos * z, true);
                    }
                if (l.Rooms.Count == 0)
                    foreach (var c in l.Pieces) Corner(c.X, c.Z, true);
                line.Add(new Stood(Array.IndexOf(plots.Plots, q), lo, hi, wlo, whi, near, o.Def * 1000 + o.Variant));
                rows[band].Plot.Add(q.Frontage);
                rows[band].Wall.Add(whi - wlo);
                rows[band].Eaves.Add(hi - lo);
                rows[band].Back.Add(near);
                covered[band] += whi - wlo;
                for (int side = 0; side < 4; side++)
                {
                    ObjectField.Rotate(o, side == 0 ? 1f : side == 1 ? -1f : 0f, 0f, side == 2 ? 1f : side == 3 ? -1f : 0f, out float dx, out _, out float dz);
                    if (!Faces(p, plots, built, o, dx, dz)) continue;
                    seen[band]++;
                    bool eye = l.Portals.Count == 0 && side == 2;
                    foreach (var h in l.Portals)
                    {
                        ObjectField.Rotate(o, MathF.Cos(h.Facing * MathF.PI / 8f), 0f, MathF.Sin(h.Facing * MathF.PI / 8f), out float fx, out _, out float fz);
                        eye |= h.Kind != Structures.PortalStair && fx * dx + fz * dz > 0.7f;
                    }
                    if (!eye) blind[band]++;
                }
            }
            for (int k = 1; k < line.Count; k++)
            {
                int band = Band(plots.Plots[line[k].Plot].X, plots.Plots[line[k].Plot].Z);
                rows[band].Gap.Add(line[k].Lo - line[k - 1].Hi);
                rows[band].Open.Add(line[k].WallLo - line[k - 1].WallHi);
                pairs[band]++;
                if (plots.Plots[line[k].Plot].At - plots.Plots[line[k - 1].Plot].At - plots.Plots[line[k - 1].Plot].Frontage > 1f) apart[band]++;
                if (line[k].Variant == line[k - 1].Variant) twins[band]++;
            }
        }
        string At(List<float> v, float s) => v.Count == 0 ? "-" : v.Order().ElementAt(Math.Min(v.Count - 1, (int)(s * v.Count))).ToString("0.0", CultureInfo.InvariantCulture);
        string Both(List<float> v) => $"{At(v, 0.5f)} / {At(v, 0.9f)}";
        say("fronts, median / 90th percentile in m");
        say($"{"",-8}{"houses",7}{"plot",14}{"wall",14}{"eaves",14}{"eaves gap",14}{"wall gap",14}{"setback",14}{"housed",8}{"empty",10}{"twins",10}{"blind",10}");
        for (int k = 0; k < bands; k++)
            say($"{names[k],-8}{rows[k].Plot.Count,7}{Both(rows[k].Plot),14}{Both(rows[k].Wall),14}{Both(rows[k].Eaves),14}{Both(rows[k].Gap),14}{Both(rows[k].Open),14}{Both(rows[k].Back),14}{(street[k] > 0f ? 100f * covered[k] / street[k] : 0f),6:0} %{$"{apart[k]}/{pairs[k]}",10}{$"{twins[k]}/{pairs[k]}",10}{$"{blind[k]}/{seen[k]}",10}");
        var homes = plots.Buildings.ConvertAll(o => Corners(field, o));
        Built(p, plots, homes, bands, Band, names, say);
        var yards = built.Where(o => field.IsYardWall(o.Def) && !field.Unpadded(o)).ToList();
        say($"with {yards.Count} yard wall pieces");
        Built(p, plots, [.. homes, .. yards.Select(o => Corners(field, o))], bands, Band, names, say);
        Rows(plots, field, bands, Band, names, say);
    }

    static readonly string[] Causes = ["corner", "bend", "short end", "slope", "lane or square", "other"];

    static void Built(TownStreetPlan p, TownPlotPlan plots, List<float[]> walls, int bands, Func<float, float, int> band, string[] names, Action<string> say)
    {
        const float StepM = 0.5f, GapM = 3f;
        const int Listed = 8;
        float half = 0.5f * plots.LaneWidthM;
        var gaps = Enumerable.Range(0, bands).Select(_ => new List<float>()).ToArray();
        int[] all = new int[bands], hit = new int[bands];
        var lost = new float[bands, Causes.Length];
        var longest = new List<(float M, string Text)>();
        for (int ei = 0; ei < p.Edges.Length; ei++)
        {
            var e = p.Edges[ei];
            if (e.Class == StreetClass.Bridge) continue;
            for (int side = -1; side <= 1; side += 2)
            {
                var front = new List<(float X, float Z, float Nx, float Nz, float At, bool Stands)>();
                void End()
                {
                    for (int from = 0; from < front.Count;)
                    {
                        int to = from;
                        while (to < front.Count && front[to].Stands == front[from].Stands) to++;
                        var mid = front[(from + to) / 2];
                        float open = (to - from) * StepM;
                        int k = band(mid.X, mid.Z);
                        if (!front[from].Stands)
                        {
                            if (from > 0 && to < front.Count) gaps[k].Add(open);
                            if (open > GapM)
                            {
                                int cause = Cause(p, plots, ei, side, front.GetRange(from, to - from), front.Count * StepM, from == 0 || to == front.Count);
                                lost[k, cause] += open;
                                longest.Add((open, string.Create(CultureInfo.InvariantCulture, $"{open:F1} m {Causes[cause]} at {mid.X:F0},{mid.Z:F0} on edge {ei} side {side}, {(from == 0 || to == front.Count ? "open end" : "between houses")}, front {front.Count * StepM:F0} m")));
                            }
                        }
                        from = to;
                    }
                    front.Clear();
                }
                float along = 0f;
                for (int i = e.First; i < e.First + e.Count - 1; i++)
                {
                    float l = p.SegmentM(i), ax = p.Points[2 * i], az = p.Points[2 * i + 1];
                    if (l < 1e-3f) continue;
                    float ux = (p.Points[2 * i + 2] - ax) / l, uz = (p.Points[2 * i + 3] - az) / l, nx = -uz * side, nz = ux * side;
                    for (float s = 0.5f * StepM; s < l; s += StepM)
                    {
                        float x = ax + ux * s + nx * half, z = az + uz * s + nz * half;
                        if (Crossed(p, e, x + nx, z + nz, half)) { End(); continue; }
                        int k = band(x, z);
                        bool stands = walls.Exists(c => Hits(c, x, z, nx, nz));
                        all[k]++;
                        if (stands) hit[k]++;
                        front.Add((x, z, nx, nz, along + s, stands));
                    }
                    along += l;
                }
                End();
            }
        }
        say($"{"",-8}{"street front",14}{"built on",10}{"gaps",7}{"over 3 m",10}{"longest",10}");
        for (int k = 0; k < bands; k++)
            say(string.Create(CultureInfo.InvariantCulture, $"{names[k],-8}{all[k] * StepM,12:F0} m{(all[k] > 0 ? 100f * hit[k] / all[k] : 0f),8:F0} %{gaps[k].Count,7}{gaps[k].Count(g => g > GapM),10}{gaps[k].DefaultIfEmpty(0f).Max(),8:F1} m"));
        say($"{"open m",-8}{string.Concat(Causes.Select(c => $"{c,16}"))}{"total",10}");
        for (int k = 0; k < bands; k++)
            say(string.Create(CultureInfo.InvariantCulture, $"{names[k],-8}{string.Concat(Enumerable.Range(0, Causes.Length).Select(c => $"{lost[k, c],16:F0}"))}{Enumerable.Range(0, Causes.Length).Sum(c => lost[k, c]),10:F0}"));
        foreach (var (_, text) in longest.OrderByDescending(g => g.M).Take(Listed)) say("open: " + text);
    }

    static int Cause(TownStreetPlan p, TownPlotPlan plots, int edge, int side, List<(float X, float Z, float Nx, float Nz, float At, bool Stands)> open, float frontM, bool end)
    {
        const float HomesM = 12f, WindowM = 10f, BendM = 0.6f, BlockM = 6f;
        if (frontM < HomesM) return 2;
        float from = open[0].At, to = open[^1].At;
        foreach (var q in plots.Plots)
            if (q.Edge == edge && q.Side == side && q.At < to && q.At + q.Frontage > from && q.Reason is TownPlot.Slope or TownPlot.NoPad or TownPlot.Water) return 3;
        int free = open.Count(o =>
        {
            for (float t = 1f; t <= BlockM; t += 1f)
            {
                int c = p.CellAt(o.X + o.Nx * t, o.Z + o.Nz * t);
                if (c >= 0 && p.Block[c] >= 0 && p.Quarter[c] >= 0) return false;
            }
            return true;
        });
        if (2 * free > open.Count) return 4;
        if (end && to - from < HomesM) return 0;
        for (int i = 0; i < open.Count; i++)
        {
            int j = i;
            while (j + 1 < open.Count && open[j + 1].At - open[i].At <= WindowM) j++;
            float ux = open[j].X - open[i].X, uz = open[j].Z - open[i].Z, l = MathF.Sqrt(ux * ux + uz * uz);
            for (int k = i + 1; k < j; k++)
                if (MathF.Abs((open[k].X - open[i].X) * uz - (open[k].Z - open[i].Z) * ux) > BendM * l) return 1;
        }
        return end ? 0 : 5;
    }

    static void Rows(TownPlotPlan plots, ObjectField field, int bands, Func<float, float, int> band, string[] names, Action<string> say)
    {
        var homes = plots.Buildings.FindAll(o => field.IsRowHouse(o.Def));
        var root = Enumerable.Range(0, homes.Count).ToArray();
        int Root(int i) => root[i] == i ? i : root[i] = Root(root[i]);
        var steps = new List<float>();
        for (int a = 0; a < homes.Count; a++)
            for (int b = a + 1; b < homes.Count; b++)
                if (field.Joined(homes[a], homes[b])) { root[Root(a)] = Root(b); steps.Add(MathF.Abs(homes[a].Y - homes[b].Y)); }
        say($"{"",-8}{"rows",6}{"row homes",11}{"homes / row",13}{"longest",9}{"row m",12}{"others",8}");
        for (int k = 0; k < bands; k++)
        {
            var rows = Enumerable.Range(0, homes.Count).GroupBy(Root).Where(g => band(homes[g.Key].X, homes[g.Key].Z) == k).ToList();
            var long_ = rows.Select(g => g.Sum(i => Width(Corners(field, homes[i])))).Order().ToList();
            int others = plots.Buildings.Count(o => !field.IsRowHouse(o.Def) && band(o.X, o.Z) == k);
            say(string.Create(CultureInfo.InvariantCulture, $"{names[k],-8}{rows.Count,6}{rows.Sum(g => g.Count()),11}{(rows.Count > 0 ? rows.Average(g => g.Count()) : 0),13:F1}{(rows.Count > 0 ? rows.Max(g => g.Count()) : 0),9}{(long_.Count > 0 ? $"{long_[long_.Count / 2]:F0} / {long_[^1]:F0}" : "-"),12}{others,8}"));
        }
        foreach (var (name, rank) in new (string, Func<IGrouping<int, int>, float>)[] { ("longest", g => g.Count()), ("steepest", g => g.Max(i => homes[i].Y) - g.Min(i => homes[i].Y)) })
            foreach (var g in Enumerable.Range(0, homes.Count).GroupBy(Root).OrderByDescending(rank).Take(3))
            {
                var o = homes[g.OrderBy(i => (homes[i].X, homes[i].Z)).ElementAt(g.Count() / 2)];
                ObjectField.Rotate(o, 0f, 0f, 1f, out float fx, out _, out float fz);
                say(string.Create(CultureInfo.InvariantCulture, $"{name} row: {g.Count()} homes at {o.X:F1},{o.Y:F1},{o.Z:F1} facing {fx:F2},{fz:F2}, {g.Max(i => homes[i].Y) - g.Min(i => homes[i].Y):F2} m from first floor to last"));
            }
        say(string.Create(CultureInfo.InvariantCulture, $"party walls: {steps.Count}, {steps.Count(d => d > 0.05f)} with a step, highest {steps.DefaultIfEmpty(0f).Max():F2} m"));
    }

    static float Width(float[] c) => MathF.Sqrt((c[2] - c[0]) * (c[2] - c[0]) + (c[3] - c[1]) * (c[3] - c[1]));

    static float[] Corners(ObjectField field, ObjectInstance o)
    {
        var def = field.Library.Objects[o.Def];
        var l = Structures.Layout(def.Parts[0].Shape, ObjectMeshes.Key(def.Id, 0, o.Variant));
        float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue, inner = Structures.WallInner * l.RoomUnit;
        void Take(float x, float z) { x0 = MathF.Min(x0, x); x1 = MathF.Max(x1, x); z0 = MathF.Min(z0, z); z1 = MathF.Max(z1, z); }
        foreach (var m in l.Rooms)
            for (int k = 0; k < 4; k++)
            {
                float x = (k & 1) == 0 ? m.X0 - inner : m.X1 + inner, z = k < 2 ? m.Z0 - inner : m.Z1 + inner;
                Take(l.RoomCos * x - l.RoomSin * z, l.RoomSin * x + l.RoomCos * z);
            }
        if (l.Rooms.Count == 0) foreach (var c in l.Pieces) Take(c.X, c.Z);
        var r = new float[8];
        for (int k = 0; k < 4; k++)
        {
            ObjectField.Rotate(o, (k is 0 or 3 ? x0 : x1) * o.Size, 0f, (k < 2 ? z0 : z1) * o.Size, out float rx, out _, out float rz);
            r[2 * k] = o.X + rx; r[2 * k + 1] = o.Z + rz;
        }
        return r;
    }

    static bool Hits(float[] c, float x, float z, float nx, float nz)
    {
        if ((c[0] - x) * (c[0] - x) + (c[1] - z) * (c[1] - z) > 1600f) return false;
        for (int k = 0; k < 4; k++)
        {
            int m = (k + 1) & 3;
            float ax = c[2 * k] - x, az = c[2 * k + 1] - z, bx = c[2 * m] - x, bz = c[2 * m + 1] - z, sa = ax * -nz + az * nx, sb = bx * -nz + bz * nx;
            if (sa > 0f == sb > 0f) continue;
            float t = sa / (sa - sb), d = (ax + (bx - ax) * t) * nx + (az + (bz - az) * t) * nz;
            if (d >= 0f && d <= SeenM) return true;
        }
        return false;
    }

    static bool Crossed(TownStreetPlan p, in StreetEdge e, float x, float z, float half)
    {
        for (int s = 0; s < p.Streets; s++)
            for (int i = p.StreetStart[s]; i + 1 < p.StreetStart[s + 1]; i++)
                if ((i < e.First || i > e.First + e.Count - 2) && ObjectField.PointSegment2(x, z, p.Points[2 * i], p.Points[2 * i + 1], p.Points[2 * i + 2], p.Points[2 * i + 3]) < half * half) return true;
        return false;
    }

    static bool Faces(TownStreetPlan p, TownPlotPlan plots, IReadOnlyList<ObjectInstance> built, in ObjectInstance o, float dx, float dz)
    {
        for (float d = 0.5f * o.Size; d <= SeenM; d += 0.5f)
        {
            float x = o.X + dx * d, z = o.Z + dz * d;
            foreach (var m in built)
                if ((m.X != o.X || m.Z != o.Z) && (m.X - x) * (m.X - x) + (m.Z - z) * (m.Z - z) < 0.16f * m.Size * m.Size) return false;
            for (int s = 0; s < p.Streets; s++)
                for (int i = p.StreetStart[s]; i + 1 < p.StreetStart[s + 1]; i++)
                    if (ObjectField.PointSegment2(x, z, p.Points[2 * i], p.Points[2 * i + 1], p.Points[2 * i + 2], p.Points[2 * i + 3]) < 0.25f * plots.LaneWidthM * plots.LaneWidthM) return true;
        }
        return false;
    }
}
