using Stabby.Content;
using Stabby.World;
using Xunit;

namespace Stabby.World.Tests;

[Trait("Area", "Objects")]
public class LoneAnchorTests
{
    static readonly ObjectLibrary Objects = ContentLoader.LoadObjects(ContentLoader.FindContentRoot(AppContext.BaseDirectory), TestWorlds.Biomes.Select(b => b.Id).ToList()).ScaleDensity(0.02f);

    public static TheoryData<string> Worlds => new() { "lone-inn", "toll-house" };

    static ObjectField FieldOf(string world)
    {
        var p = world == "lone-inn" ? Mini.Main.Find("lone-inn") : Mini.Fords.With("a toll house", p => p.Field.TollHouses().Length > 0);
        var built = p.Field.Caches(int.MaxValue);
        built.PlacedPack = null;
        return new ObjectField(p.W, p.Detail, p.Edits, Objects, p.Sites).Adopt(built);
    }

    [Theory]
    [MemberData(nameof(Worlds))]
    public void LoneKindsHoldUniqueAnchorsThatDecodeToTheirDefinition(string world)
    {
        var field = FieldOf(world);
        Assert.Null(field.AnchorFault());
        var lone = field.LoneAnchors();
        Assert.NotEmpty(lone);
        var known = lone.ToDictionary(a => a.Id, a => a.Chunk);
        int across = field.ChunksAcross, emitted = 0;
        foreach (var chunk in lone.GroupBy(a => a.Def).SelectMany(g => g.Select(a => a.Chunk).Distinct().Take(3)).Distinct())
            foreach (var o in field.Chunk(chunk % across, chunk / across))
            {
                if (!field.IsLoneKind(o.Def)) continue;
                emitted++;
                Assert.True(ObjectIds.IsLone(o.Id), $"{Objects.Objects[o.Def].Id} holds {o.Id:x}");
                Assert.Equal(o.Def, Objects.DefOf(o.Id));
                Assert.True(known.TryGetValue(o.Id, out int c) && c == chunk, $"{Objects.Objects[o.Def].Id} {o.Id:x} is not listed in chunk {chunk}");
                Assert.Equal(chunk, field.ChunkOf(o.Id));
                Assert.True(ObjectDeltas.TryFind(field, o.Id, out var found));
                Assert.Equal((o.X, o.Z), (found.X, found.Z));
            }
        Assert.True(emitted > 0);
    }

    [Fact]
    public void LoneAnchorsStayOutOfTownSpace()
    {
        ulong id = ObjectIds.Lone(2046, 104, 4095);
        Assert.True(ObjectIds.IsLone(id));
        Assert.Equal((ObjectIds.LoneTown, -1, 2046, 104, 4095, 0), (ObjectIds.Town(id), ObjectIds.District(id), ObjectIds.Plot(id), ObjectIds.Key(id), ObjectIds.Item(id), ObjectIds.Slot(id)));
        Assert.Equal(0UL, ObjectIds.Lone(2047, 104, 0));
        Assert.Equal(0UL, ObjectIds.Lone(0, 104, 4096));
        Assert.False(new AnchorPath { Town = ObjectIds.LoneTown, District = -1, Plot = -1, Key = 104 }.Fits);
    }
}
