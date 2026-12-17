using Stabby.Content;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Tools")]
public class TestWorldsTests : IClassFixture<DefaultWorldFixture>
{
    [Fact]
    public void DefaultHasCavesRiversTownInnDungeonAndMine()
    {
        var p = TestWorlds.Place(4);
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
    public void CachedWorldsMatchFresh()
    {
        var p = TestWorlds.Default;
        var c = TestWorlds.Config(TestWorlds.DefaultSeed, TestWorlds.DefaultSize);
        var sketch = SketchFile.Read(SketchFile.Write(p.W.Sketch, c), TestWorlds.Config(1, 64));
        var w = TestWorlds.Fresh(TestWorlds.DefaultSeed, TestWorlds.DefaultSize, sketch);
        Assert.Equal(p.W.Fingerprint(), w.Fingerprint());
        var d = new TerrainDetail(w);
        var e = Features.Place(w, d, out var g, out var s, out var r, out _);
        var own = w.Sketch;
        w.Sketch = p.W.Sketch;
        var bytes = WorldCache.Serialize([w, d, e, g, s, r]);
        w.Sketch = own;
        Assert.Equal(bytes, WorldCache.Serialize([p.W, p.Detail, p.Edits, p.Graphs, p.Sites, p.Roads]));
        var loaded = WorldCache.Deserialize(bytes);
        Assert.Equal(bytes, WorldCache.Serialize(loaded));
        var back = (GeneratedWorld)loaded[0];
        Assert.Equal(w.Fingerprint(), back.Fingerprint());
        Assert.NotEqual(w.Fingerprint(), TestWorlds.Place(4).W.Fingerprint());
        ulong full = back.Fingerprint(), output = back.OutputFingerprint();
        back.Sketch.Regions.Add(new RegionSketch { Biome = "x", X = 1, Y = 1, Radius = 1 });
        Assert.NotEqual(full, back.Fingerprint());
        Assert.Equal(output, back.OutputFingerprint());
        back.BiomeIds[0] += "x";
        Assert.NotEqual(output, back.OutputFingerprint());
    }
}
