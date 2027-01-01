using Stabby.Content;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Objects")]
public class InteriorTests
{
    static readonly string Root = ContentLoader.FindContentRoot(AppContext.BaseDirectory);
    static readonly ObjectLibrary Objects = ContentLoader.LoadObjects(Root, ContentLoader.LoadBiomes(Root).Select(b => b.Id).ToList());

    [Fact]
    public void NoBuildingVariantGainsInteriorBoxes()
    {
        int rooms = 0;
        var faults = new List<string>();
        foreach (var d in Objects.Objects)
            for (int p = 0; p < d.Parts.Count; p++)
            {
                int shape = d.Parts[p].Shape;
                if (!Structures.HasTemplate(shape)) continue;
                for (int v = 0; v < d.Variants; v++)
                {
                    ulong key = ObjectMeshes.Key(d.Id, p, v);
                    rooms += Structures.Layout(shape, key).Rooms.Count;
                    string f = WorldChecks.InteriorFreezeFault(shape, key);
                    if (f != null) faults.Add($"{d.Id}/{v}: {f}");
                }
            }
        Assert.True(rooms > 0, "no building records a room");
        Assert.True(faults.Count == 0, string.Join("\n", faults.Take(20)) + $"\n{faults.Count} faults");
    }

    [Fact]
    public void TheCheckSeesTheInnFurnishingOnceItIsNoLongerAllowed()
    {
        var l = Structures.Layout(ObjectPart.Inn, ObjectMeshes.Key("inn", 0, 0));
        Assert.Null(WorldChecks.InteriorFreezeFault(ObjectPart.Inn, l));
        l.Inside.RemoveAll(a => a.Kind == Structures.InsideFurnish);
        Assert.NotNull(WorldChecks.InteriorFreezeFault(ObjectPart.Inn, l));
    }

    [Fact]
    public void EveryInteriorVariantHasAValidTemplate()
    {
        var all = Structures.Templates(Objects);
        var faults = new List<string>();
        var byShape = new Dictionary<int, List<InteriorTemplate>>();
        foreach (var d in Objects.Objects)
            for (int p = 0; p < d.Parts.Count; p++)
                for (int v = 0; v < d.Variants && Structures.HasTemplate(d.Parts[p].Shape); v++)
                {
                    var t = Structures.Template(d.Parts[p].Shape, ObjectMeshes.Key(d.Id, p, v));
                    if (t == null) continue;
                    Assert.Contains(t, all);
                    string f = WorldChecks.InteriorTemplateFault(Structures.Layout(d.Parts[p].Shape, t.Key), t);
                    if (f != null) faults.Add($"{d.Id}/{v}: {f}");
                    if (!byShape.TryGetValue(d.Parts[p].Shape, out var list)) byShape[d.Parts[p].Shape] = list = new List<InteriorTemplate>();
                    list.Add(t);
                    string? dim = DaylightFault(t);
                    if (dim != null) faults.Add($"{d.Id}/{v}: {dim}");
                }
        Assert.True(faults.Count == 0, string.Join("\n", faults.Take(30)) + $"\n{faults.Count} faults");
        var e = new List<string>();
        var shapes = PartShapes.Of(Objects);
        WorldChecks.CheckInteriors(Objects, shapes, e);
        WorldChecks.CheckHeadRoom(Objects, shapes, e);
        Assert.True(e.Count == 0, string.Join("\n", e));
        foreach (var d in Objects.Objects)
            for (int v = 0; d.Lined && v < d.Variants; v++)
            {
                ulong key = ObjectMeshes.Key(d.Id, 0, v);
                if (Structures.Template(d.Parts[0].Shape, key) == null) { Assert.Equal(0, Structures.Build(d.Parts[0].Shape, key, 0, 0, Structures.LiningRoom).VertexCount); continue; }
                for (int lod = 1; lod < MeshBake.Lods; lod++) Assert.Equal(0, Structures.Build(d.Parts[0].Shape, key, lod, 0, Structures.LiningRoom).VertexCount);
            }
        foreach (int shape in Structures.InteriorShapes) Assert.True(byShape.ContainsKey(shape), $"shape {shape} has no template");
        Assert.Contains(byShape[ObjectPart.Hermitage], t => t.S != 0);
        foreach (var t in all)
        {
            Assert.NotEmpty(t.Rooms);
            Assert.Contains(t.Rooms, m => m.Openness > 0);
            Assert.All(t.Rooms, m => Assert.InRange(m.Openness, 0, 254));
            Assert.Contains(t.Portals, p => p.Kind == Structures.PortalDoor);
            Assert.Contains(t.Slots, s => s.Role == Structures.SlotCrate);
        }
        foreach (var list in byShape.Values) Assert.Contains(list, t => t.Portals.Any(p => p.Kind == Structures.PortalWindow));
        foreach (var t in byShape[ObjectPart.Inn])
        {
            Assert.Single(t.Rooms);
            Assert.Contains(t.Portals, p => p.Kind == Structures.PortalWindow);
            Assert.Equal(1, t.Portals.Count(p => p.Kind == Structures.PortalDoor));
            foreach (int role in new[] { Structures.SlotHearth, Structures.SlotBar, Structures.SlotShelf, Structures.SlotBarrel, Structures.SlotTable, Structures.SlotBench })
                Assert.Contains(t.Slots, s => s.Role == role);
        }
        foreach (var kv in byShape)
            Console.WriteLine($"shape {kv.Key}: {kv.Value.Count} templates, {kv.Value.Sum(t => t.Bytes)} bytes, {kv.Value.Average(t => t.Rooms.Length):F1} rooms, {kv.Value.Average(t => t.Portals.Length):F0} portals, {kv.Value.Average(t => t.Slots.Length):F0} slots");
        Console.WriteLine($"{all.Length} templates, {all.Sum(t => t.Bytes)} bytes");
    }

    static string? DaylightFault(InteriorTemplate t)
    {
        Daylight.Of(t, out var rooms, out var openings);
        if (rooms.Length != t.Rooms.Length) return "a room has no daylight record";
        foreach (var part in rooms)
        {
            var r = Daylight.Place(part, new ObjectInstance { X = 40, Y = 5, Z = 70, Qy = 0.6f, Qw = 0.8f, Size = 3 });
            float corner = float.MaxValue, near = 0;
            for (int k = 0; k < 4; k++) corner = Math.Min(corner, At(r, (k & 1) == 0 ? -r.Hx : r.Hx, -r.Hy, (k & 2) == 0 ? -r.Hz : r.Hz));
            for (int q = r.First; q < r.First + r.Count; q++)
            {
                var o = openings[q];
                if (Math.Abs(o.X * o.Nx + o.Z * o.Nz) > 1.5f * Math.Max(r.Hx, r.Hz)) return "an opening lies off its room";
                near = Math.Max(near, At(r, Math.Clamp(o.X, -r.Hx, r.Hx), Math.Clamp(o.Y, -r.Hy, r.Hy), Math.Clamp(o.Z, -r.Hz, r.Hz)));
            }
            if (r.Count > 0 && near <= corner) return $"a room is no brighter at its openings ({near:F2}) than in its corners ({corner:F2})";
            if (r.Count == 0 && near + r.Level > 0) return "a closed room holds daylight";
        }
        return rooms.Any(r => r.Level > 0) ? null : "no room gets daylight";

        float At(in RoomLight r, float x, float y, float z)
        {
            float day = Daylight.Base(r);
            for (int q = r.First; q < r.First + r.Count; q++) day += Daylight.From(openings[q], x, y, z);
            return day;
        }
    }

    [Theory]
    [InlineData(ObjectPart.Inn, "inn")]
    [InlineData(ObjectPart.Hermitage, "hermitage")]
    public void TheInvariantCatchesAMovedPortalOrSlot(int shape, string id)
    {
        ulong key = ObjectMeshes.Key(id, 0, 0);
        var l = Structures.Layout(shape, key);
        Assert.Null(WorldChecks.InteriorTemplateFault(l, Structures.Template(l, key)));
        var t = Structures.Template(l, key);
        t.Portals[0].X *= 0.5f;
        t.Portals[0].Z *= 0.5f;
        Assert.NotNull(WorldChecks.InteriorTemplateFault(l, t));
        t = Structures.Template(l, key);
        t.Slots[0].Y = NoiseTextures.ToHalf(1f);
        Assert.NotNull(WorldChecks.InteriorTemplateFault(l, t));
        t = Structures.Template(l, key);
        for (int i = 0; i < t.Portals.Length; i++) t.Portals[i].Kind = (byte)Structures.PortalWindow;
        Assert.NotNull(WorldChecks.InteriorTemplateFault(l, t));
        t = Structures.Template(l, key);
        var parts = new ObjectMesh[2];
        float[] inside = WorldChecks.Triangles(Structures.Build(shape, key, 0, 0, Structures.LiningRoom, false, parts)), whole = WorldChecks.Triangles(parts[0]), outside = WorldChecks.Triangles(parts[1]);
        Assert.Equal(WorldChecks.Triangles(Structures.Build(shape, key, 0, 0, 0, false)), whole);
        Assert.Equal(WorldChecks.Triangles(Structures.Build(shape, key, 0, 0, Structures.LiningShell, false)), outside);
        Assert.Null(WorldChecks.ShellFault(new Structures.SurfaceGrid(whole), l, true));
        Assert.Null(WorldChecks.LiningFault(outside, inside, l, t));
        var panes = Structures.Build(shape, key, 0, 0, Structures.LiningShell).Tones.Chunk(4).Where(q => q[0] >= 30).ToLookup(q => Math.Abs(q[3]) >= Structures.IndoorTone);
        Assert.NotEmpty(panes[true]);
        Assert.NotEmpty(panes[false]);
        float mid = 0.5f * (l.Rooms[0].Y0 + l.Rooms[0].Y1);
        Assert.Contains("through its floor", WorldChecks.ShellFault(new Structures.SurfaceGrid(Kept(whole, y => y > mid)), l, true));
        Assert.Contains("through its roof", WorldChecks.ShellFault(new Structures.SurfaceGrid(Kept(whole, y => y < mid)), l, true));
        Assert.StartsWith("with its lining, ", WorldChecks.LiningFault(outside, Kept(inside, y => y > mid), l, t));
        Assert.StartsWith("the outside alone", WorldChecks.LiningFault(Kept(outside, y => y < mid), whole, l, t));
        Assert.Contains("through its walls", WorldChecks.LiningFault(outside.Chunk(9).Where(q => !MidWall(q, l)).SelectMany(q => q).ToArray(), whole, l, t));
        Assert.StartsWith("the outside keeps", WorldChecks.LiningFault(outside, Kept(inside, y => y < l.Rooms[0].Y0 + 0.01f * (l.Rooms[0].Y1 - l.Rooms[0].Y0) || y > l.Rooms[0].Y1), l, t));
    }

    static bool MidWall(float[] q, StructureLayout l)
    {
        var r = l.Rooms[0];
        Structures.ToRoom(l.RoomCos, l.RoomSin, (q[0] + q[3] + q[6]) / 3, (q[2] + q[5] + q[8]) / 3, out float x, out float z);
        float y = (q[1] + q[4] + q[7]) / 3;
        return Math.Abs(2 * y - r.Y0 - r.Y1) < 0.6f * (r.Y1 - r.Y0) && (Math.Abs(2 * x - r.X0 - r.X1) < 0.3f * (r.X1 - r.X0) || Math.Abs(2 * z - r.Z0 - r.Z1) < 0.3f * (r.Z1 - r.Z0));
    }

    static float[] Kept(float[] tris, Func<float, bool> keep) => tris.Chunk(9).Where(t => keep((t[1] + t[4] + t[7]) / 3)).SelectMany(t => t).ToArray();
}
