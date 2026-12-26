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
                }
        Assert.True(faults.Count == 0, string.Join("\n", faults.Take(30)) + $"\n{faults.Count} faults");
        var e = new List<string>();
        WorldChecks.CheckInteriors(Objects, PartShapes.Of(Objects), e);
        WorldChecks.CheckHeadRoom(Objects, PartShapes.Of(Objects), e);
        Assert.True(e.Count == 0, string.Join("\n", e));
        foreach (var d in Objects.Objects)
            for (int v = 0; d.Lined && v < d.Variants; v++)
            {
                ulong key = ObjectMeshes.Key(d.Id, 0, v);
                if (Structures.Template(d.Parts[0].Shape, key) == null) { Assert.Equal(0, Structures.Build(d.Parts[0].Shape, key, 0, 0, Structures.LiningRoom).VertexCount); continue; }
                int plain = WorldChecks.Triangles(d.Parts[0].Shape, key, 0).Length, shell = WorldChecks.Triangles(d.Parts[0].Shape, key, Structures.LiningShell).Length, lining = WorldChecks.Triangles(d.Parts[0].Shape, key, Structures.LiningRoom).Length;
                Assert.True(shell < plain && lining > 0 && shell + lining <= plain, $"{d.Id}/{v}: {plain / 9} triangles become {shell / 9} outside and {lining / 9} inside");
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
    }
}
