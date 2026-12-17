using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Tools")]
public class TestWorldsTests : IClassFixture<DefaultWorldFixture>
{
    [Fact]
    public void DefaultHasCavesRiversTownInnDungeonAndMine()
    {
        var p = TestWorlds.Place(5);
        var w = p.W;
        var f = p.Field;
        int inn = TestWorlds.Objects.Objects.FindIndex(o => o.Id == "inn");
        int inns = Enumerable.Range(0, f.ChunksAcross * f.ChunksAcross).AsParallel().Where(c => f.Sites(c % f.ChunksAcross, c / f.ChunksAcross).Any(o => o.Def == inn)).Sum(c => f.Chunk(c % f.ChunksAcross, c / f.ChunksAcross).Count(o => o.Def == inn));
        Assert.True(p.Graphs.Any(g => !Mines.IsMine(g) && !DungeonLinks.IsLink(g)), "no natural cave");
        Assert.True(TestWorlds.Place(CarvedMeshTests.MazeSeed).Graphs.Any(g => g.Class == "labyrinth"), "no labyrinth for CarvedMeshTests");
        Assert.True(w.Water.Rivers.Count > 0, "no river");
        Assert.True(f.TownPlans().Length > 0, "no town");
        Assert.True(inns > 0, "no inn");
        Assert.True(p.Sites.Any(o => ObjectField.IsDungeon(w.Objects, o)), "no dungeon");
        Assert.True(p.Graphs.Any(Mines.IsMine), "no mine");
        Assert.True(p.Graphs.Any(DungeonLinks.IsLink), "no dungeon link");
    }

    [Fact]
    public void CachedWorldsMatchFreshGenerationBitForBit()
    {
        var w = TestWorlds.Fresh(TestWorlds.DefaultSeed, TestWorlds.DefaultSize);
        var d = new TerrainDetail(w);
        var e = Features.Place(w, d, out var g, out var s, out var r, out _);
        var bytes = WorldCache.Serialize([w, d, e, g, s, r]);
        var p = TestWorlds.Default;
        Assert.Equal(bytes, WorldCache.Serialize([p.W, p.Detail, p.Edits, p.Graphs, p.Sites, p.Roads]));
        var loaded = WorldCache.Deserialize(bytes);
        Assert.Equal(bytes, WorldCache.Serialize(loaded));
        Assert.Equal(w.Fingerprint(), ((GeneratedWorld)loaded[0]).Fingerprint());
    }
}
