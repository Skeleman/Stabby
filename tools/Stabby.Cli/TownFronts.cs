using System.Globalization;
using Stabby.World;

namespace Stabby.Cli;

static class TownFronts
{
    const float SeenM = 12f;

    readonly record struct Stood(int Plot, float Lo, float Hi, float WallLo, float WallHi, float Setback, int Variant);

    public static void Report(TownStreetPlan p, TownPlotPlan plots, IReadOnlyList<ObjectInstance> built, ObjectLibrary lib, float[] rings, Action<string> say)
    {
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
