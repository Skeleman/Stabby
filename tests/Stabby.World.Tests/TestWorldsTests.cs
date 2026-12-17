using Stabby.Content;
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
    public void CachedWorldsMatchFresh()
    {
        var p = TestWorlds.Default;
        var c = TestWorlds.Config(TestWorlds.DefaultSeed, TestWorlds.DefaultSize);
        var sketch = SketchFile.Read(SketchFile.Write(p.W.Sketch, c), TestWorlds.Config(1, 64));
        var w = TestWorlds.Fresh(TestWorlds.DefaultSeed, TestWorlds.DefaultSize, sketch);
        Assert.Equal(p.W.Fingerprint(), w.Fingerprint());
        var staged = WorldCache.Deserialize(WorldCache.Serialize([w]));
        var sw = (GeneratedWorld)staged[0];
        var sd = new TerrainDetail(sw);
        var rock = WorldCache.Deserialize(WorldCache.Serialize([sw, sd, Features.Rock(sw, sd)]));
        var (rw, rd) = ((GeneratedWorld)rock[0], (TerrainDetail)rock[1]);
        var before = WorldCache.Serialize([rock[2]]);
        var re = Features.Place(rw, rd, (Features.RockStage)rock[2], out var rg, out var rs, out var rr, out _);
        Assert.Equal(before, WorldCache.Serialize([rock[2]]));
        var d = new TerrainDetail(w);
        var e = Features.Place(w, d, out var g, out var s, out var r, out _);
        var own = w.Sketch;
        w.Sketch = p.W.Sketch;
        var bytes = WorldCache.Serialize([w, d, e, g, s, r]);
        w.Sketch = own;
        Assert.Equal(bytes, WorldCache.Serialize([p.W, p.Detail, p.Edits, p.Graphs, p.Sites, p.Roads]));
        rw.Sketch = p.W.Sketch;
        Assert.Equal(bytes, WorldCache.Serialize([rw, rd, re, rg, rs, rr]));
        var loaded = WorldCache.Deserialize(bytes);
        Assert.Equal(bytes, WorldCache.Serialize(loaded));
        var back = (GeneratedWorld)loaded[0];
        Assert.Equal(w.Fingerprint(), back.Fingerprint());
        Assert.NotEqual(w.Fingerprint(), TestWorlds.World(4).Fingerprint());
        ulong full = back.Fingerprint(), output = back.OutputFingerprint();
        back.Sketch.Regions.Add(new RegionSketch { Biome = "x", X = 1, Y = 1, Radius = 1 });
        Assert.NotEqual(full, back.Fingerprint());
        Assert.Equal(output, back.OutputFingerprint());
        back.BiomeIds[0] += "x";
        Assert.NotEqual(output, back.OutputFingerprint());
    }
    [Fact]
    public void StageKeysLeaveLaterStagesOut()
    {
        var reach = Enum.GetValues<TestWorlds.Stage>().Select(s => CodeReach.Of(WorldCache.Roots(s))).ToArray();
        var log = Environment.GetEnvironmentVariable("STABBY_REACH_LOG");
        if (log is { Length: > 0 }) File.WriteAllLines(log, reach.SelectMany((r, i) => r.Methods.Select(m => $"{(TestWorlds.Stage)i} {m}")));
        Assert.True(reach[0].Methods.Count < reach[1].Methods.Count && reach[1].Methods.Count < reach[2].Methods.Count);
        Assert.DoesNotContain(reach[1].Methods, m => m.Contains("::Stabby.World.TownPlan[] TownPlans(", StringComparison.Ordinal));
        Assert.DoesNotContain(reach[0].Methods, m => m.StartsWith("Stabby.World.Features::", StringComparison.Ordinal) && m.Contains(" Rock(", StringComparison.Ordinal));
        Assert.Contains(reach[2].Methods, m => m.Contains("::Stabby.World.TownPlan[] TownPlans(", StringComparison.Ordinal));
        Assert.Equal(3, Enum.GetValues<TestWorlds.Stage>().Select(WorldCache.Key).Distinct().Count());
    }
}
