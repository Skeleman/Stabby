using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Tools")]
public class TestWorldsTests : IClassFixture<DefaultWorldFixture>
{
    [Fact]
    public void PinnedWorldHasCavesRiversTownInnDungeonAndMine()
    {
        var p = TestSeeds.Pin(TestSeeds.Settled);
        Assert.True(Settled(p), $"seed {p.Seed} lost a cave, river, town, inn, dungeon, mine or dungeon link");
    }

    internal static bool Settled(TestWorlds.Placed p)
    {
        var w = p.W;
        var f = p.Field;
        int inn = TestWorlds.Objects.Objects.FindIndex(o => o.Id == "inn");
        return p.Graphs.Any(g => !Mines.IsMine(g) && !DungeonLinks.IsLink(g)) && w.Water.Rivers.Count > 0 && f.TownPlans().Length > 0
            && p.Sites.Any(o => ObjectField.IsDungeon(w.Objects, o)) && p.Graphs.Any(Mines.IsMine) && p.Graphs.Any(DungeonLinks.IsLink)
            && Enumerable.Range(0, f.ChunksAcross * f.ChunksAcross).AsParallel().Any(c => f.Sites(c % f.ChunksAcross, c / f.ChunksAcross).Any(o => o.Def == inn) && f.Chunk(c % f.ChunksAcross, c / f.ChunksAcross).Any(o => o.Def == inn));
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
