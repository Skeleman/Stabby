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
                if (shape != ObjectPart.Inn && shape != ObjectPart.House && shape != ObjectPart.TownBuilding) continue;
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
    public void EveryInnVariantHasAValidTemplate()
    {
        var e = new List<string>();
        WorldChecks.CheckInteriors(Objects, e);
        Assert.Empty(e);
        var all = Structures.Templates(Objects);
        Assert.NotEmpty(all);
        int bytes = 0;
        foreach (var t in all)
        {
            bytes += t.Bytes;
            Assert.Single(t.Rooms);
            Assert.InRange(t.Rooms[0].Openness, 1, 254);
            Assert.Equal(1, t.Portals.Count(p => p.Kind == Structures.PortalDoor));
            Assert.Contains(t.Portals, p => p.Kind == Structures.PortalWindow);
            foreach (int role in new[] { Structures.SlotHearth, Structures.SlotBar, Structures.SlotShelf, Structures.SlotBarrel, Structures.SlotTable, Structures.SlotBench, Structures.SlotCrate })
                Assert.Contains(t.Slots, s => s.Role == role);
        }
        Console.WriteLine($"{all.Length} inn templates, {bytes} bytes, {all.Average(t => t.Slots.Length):F0} slots and {all.Average(t => t.Portals.Length):F0} portals each");
    }

    [Fact]
    public void TheInvariantCatchesAMovedPortalOrSlot()
    {
        ulong key = ObjectMeshes.Key("inn", 0, 0);
        var l = Structures.Layout(ObjectPart.Inn, key);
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
