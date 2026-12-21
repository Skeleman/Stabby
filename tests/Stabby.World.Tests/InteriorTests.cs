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
}
