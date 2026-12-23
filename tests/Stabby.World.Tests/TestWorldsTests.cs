using System.Reflection;
using System.Runtime.CompilerServices;
using Stabby.Content;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Tools")]
public class TestWorldsTests : IClassFixture<DefaultWorldFixture>
{
    [Fact]
    public void MiniWorldsHoldCavesRiversTownsInnsDungeonsAndMines()
    {
        int inn = TestWorlds.Objects.Objects.FindIndex(o => o.Id == "inn");
        var tally = new Dictionary<string, int>();
        foreach (var p in Mini.Main.All)
        {
            var (w, f) = (p.W, p.Field);
            WorldChecks.TallyFeatures(w, p.Detail, p.Edits, p.Graphs, p.Roads, f, tally);
            Assert.True(w.Water.Rivers.Count > 0, $"no river on mainland {p.Seed}");
            Assert.True(f.TownPlans().Length > 0, $"no town on mainland {p.Seed}");
            Assert.True(Enumerable.Range(0, f.ChunksAcross * f.ChunksAcross).AsParallel().Any(c => f.Sites(c % f.ChunksAcross, c / f.ChunksAcross).Any(o => o.Def == inn) && f.Chunk(c % f.ChunksAcross, c / f.ChunksAcross).Any(o => o.Def == inn)), $"no inn on mainland {p.Seed}");
            Assert.True(p.Sites.Any(o => ObjectField.IsDungeon(w.Objects, o)), $"no dungeon on mainland {p.Seed}");
        }
        Assert.True(Mini.Main.All.Any(p => p.Graphs.Any(Mines.IsMine)), "no mine on any mainland");
        Assert.True(Mini.Main.All.Any(p => p.Graphs.Any(DungeonLinks.IsLink)), "no dungeon link on any mainland");
        foreach (var p in Mini.HotCaves.All)
            Assert.True(p.Graphs.Any(g => !Mines.IsMine(g) && !DungeonLinks.IsLink(g)), $"no natural cave in the hot mounds {p.Seed}");
        Assert.Equal(FeatureEdit.Shapes, FeatureEdit.ShapeNames.Length);
        for (int s = 0; s < FeatureEdit.Shapes; s++)
            if (FeatureEdit.ShapeNames[s] != "") Assert.Equal(Mini.Main.All.Count(p => p.Edits.Any(e => e.Shape == s)), tally[WorldChecks.FoundKey + FeatureEdit.ShapeNames[s]]);
        Assert.Contains(0, tally.Values);
        Assert.Contains(tally.Values, v => v > 0 && v < Mini.Main.All.Length);
    }

    [Fact]
    public void CachedWorldsMatchFresh()
    {
        var (list, tail, grid) = (new List<float>(), new float[] { 1, 2 }, new float[0, 3]);
        object[] early = [list, new List<int>()], late = [list, new List<float>(), new List<int>(), grid, grid, tail, tail];
        var early2 = WorldCache.Deserialize(WorldCache.Serialize(early));
        var stored = WorldCache.Serialize(late, early);
        Assert.Equal(stored, WorldCache.Serialize(late, early2));
        var late2 = WorldCache.Deserialize(stored, early2);
        Assert.Equal(3, Assert.IsType<float[,]>(late2[4]).GetLength(1));
        Assert.Equal(tail, Assert.IsType<float[]>(late2[5]));
        Assert.Same(late2[5], late2[6]);
        var p = TestWorlds.Default;
        var (cached, w, rock) = FreshRock(p);
        var outputs = WorldCache.Serialize([p.Edits, p.Graphs, p.Sites, p.Roads], cached);
        Assert.Equal(outputs, WorldCache.Serialize(WorldCache.Deserialize(outputs, rock), rock));
        var n = TestWorlds.Natural(p.Seed, p.Size);
        var natural = WorldCache.Serialize([n.Stage], n.Rock, CacheStage.Natural);
        var fresh = Features.Natural((GeneratedWorld)rock[0], (TerrainDetail)rock[1], (Features.RockStage)rock[2]);
        Assert.Equal(natural, WorldCache.Serialize([fresh], rock, CacheStage.Natural));
        Assert.Equal(natural, WorldCache.Serialize(WorldCache.Deserialize(natural, rock), rock, CacheStage.Natural));
        var bytes = WorldCache.Serialize(rock, stage: CacheStage.Rock);
        var loaded = WorldCache.Deserialize(bytes);
        Assert.Equal(bytes, WorldCache.Serialize(loaded, stage: CacheStage.Rock));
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
    public async Task RockStageOnFreshWorldMatchesGroundCacheLoad()
    {
        var w = await Task.Run(() => TestWorlds.Fresh(TestWorlds.DefaultSeed, 128));
        var sw = (GeneratedWorld)WorldCache.Deserialize(WorldCache.Serialize([w], stage: CacheStage.Ground))[0];
        var (fd, sd) = (new TerrainDetail(w), new TerrainDetail(sw));
        var fr = Features.Rock(w, fd);
        Assert.NotEmpty(fr.Edits);
        Assert.Equal(WorldCache.Serialize([sw, sd, Features.Rock(sw, sd)], stage: CacheStage.Rock), WorldCache.Serialize([w, fd, fr], stage: CacheStage.Rock));
    }

    [Fact]
    [Trait("Category", "Daily")]
    public void PlacedWorldsMatchFresh()
    {
        var p = TestWorlds.Default;
        var (cached, _, rock) = FreshRock(p);
        var before = WorldCache.Serialize(rock, stage: CacheStage.Rock);
        var (rw, rd) = ((GeneratedWorld)rock[0], (TerrainDetail)rock[1]);
        var natural = Features.Natural(rw, rd, (Features.RockStage)rock[2]);
        var kept = WorldCache.Serialize([natural], rock, CacheStage.Natural);
        var edits = Features.Place(rw, rd, natural, out var graphs, out var sites, out var roads, out _);
        Assert.Equal(before, WorldCache.Serialize(rock, stage: CacheStage.Rock));
        Assert.Equal(kept, WorldCache.Serialize([natural], rock, CacheStage.Natural));
        Assert.Equal(WorldCache.Serialize([p.Edits, p.Graphs, p.Sites, p.Roads], cached), WorldCache.Serialize([edits, graphs, sites, roads], rock));
    }

    static (object[] Cached, GeneratedWorld Fresh, object[] Rock) FreshRock(TestWorlds.Placed p)
    {
        var cached = p.Rock!;
        var sketch = SketchFile.Read(SketchFile.Write(p.W.Sketch, TestWorlds.Config(p.Seed, p.Size)), TestWorlds.Config(1, 64));
        var w = TestWorlds.Fresh(p.Seed, p.Size, sketch);
        Assert.Equal(p.W.Fingerprint(), w.Fingerprint());
        var sw = (GeneratedWorld)WorldCache.Deserialize(WorldCache.Serialize([w], stage: CacheStage.Ground))[0];
        var sd = new TerrainDetail(sw);
        var rock = WorldCache.Deserialize(WorldCache.Serialize([sw, sd, Features.Rock(sw, sd)], stage: CacheStage.Rock));
        ((GeneratedWorld)rock[0]).Sketch = p.W.Sketch;
        Assert.Equal(WorldCache.Serialize(cached, stage: CacheStage.Rock), WorldCache.Serialize(rock, stage: CacheStage.Rock));
        return (cached, w, rock);
    }
    [Fact]
    public void StageKeysLeaveLaterStagesOut()
    {
        var reach = Enum.GetValues<CacheStage>().Select(s => CodeReach.Of(WorldCache.Roots(s))).ToArray();
        var log = Environment.GetEnvironmentVariable("STABBY_REACH_LOG");
        if (log is { Length: > 0 }) File.WriteAllLines(log, reach.SelectMany((r, i) => r.Methods.Select(m => $"{(CacheStage)i} {m}")));
        Assert.True(reach[0].Methods.Count < reach[1].Methods.Count && reach[1].Methods.Count < reach[2].Methods.Count && reach[2].Methods.Count < reach[3].Methods.Count);
        Assert.DoesNotContain(reach[1].Methods, m => m.Contains("::Stabby.World.TownPlan[] TownPlans(", StringComparison.Ordinal));
        foreach (var man in new[] { "::Stabby.World.TownPlan[] TownPlans(", "::Stabby.World.RoadSegment[] Roads()", "::Stabby.World.ObjectInstance[] Discoveries()" })
            Assert.DoesNotContain(reach[2].Methods, m => m.StartsWith("Stabby.World.ObjectField" + man, StringComparison.Ordinal));
        Assert.DoesNotContain(reach[2].Methods, m => m.StartsWith("Stabby.World.ObjectField+Settler::", StringComparison.Ordinal));
        Assert.DoesNotContain(reach[0].Methods, m => m.StartsWith("Stabby.World.Features::", StringComparison.Ordinal) && m.Contains(" Rock(", StringComparison.Ordinal));
        Assert.Contains(reach[3].Methods, m => m.Contains("::Stabby.World.TownPlan[] TownPlans(", StringComparison.Ordinal));
        Assert.Equal(4, Enum.GetValues<CacheStage>().Select(WorldCache.Key).Distinct().Count());
    }

    [Fact]
    public void ContentHidesNoStateFromTheCacheKey()
    {
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var types = Enumerable.Range(0, WorldCache.Declared(CacheStage.Placed)).SelectMany(WorldCache.ContentTypes).ToHashSet();
        foreach (var t in types.ToArray())
            for (var b = t.BaseType; b != null; b = b.BaseType) types.Add(b);
        var fields = types.Where(t => t.Namespace?.StartsWith("Stabby", StringComparison.Ordinal) == true).SelectMany(t => t.GetFields(hidden))
            .Where(f => !f.IsInitOnly && !f.IsDefined(typeof(NonSerializedAttribute)) && !f.IsDefined(typeof(CompilerGeneratedAttribute)))
            .Select(f => $"{f.DeclaringType!.Name}.{f.Name}").Order(StringComparer.Ordinal).ToArray();
        Assert.True(fields.Length == 0, $"filling these during a run changes the world cache key, mark them NonSerialized: {string.Join(", ", fields)}");
    }

    [Fact]
    public void StageContentIsDeclared()
    {
        var repo = Path.GetDirectoryName(ContentLoader.FindContentRoot(AppContext.BaseDirectory))!;
        var claimed = StageKeys.Own.SelectMany(s => s.Content).Concat(StageKeys.Unread).ToArray();
        foreach (var f in Directory.EnumerateFiles(Path.Combine(repo, "content"), "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(repo, f).Replace('\\', '/')))
            Assert.True(claimed.Any(c => f == c || f.StartsWith(c + "/", StringComparison.Ordinal)), $"{f} is in no stage of StageKeys and not listed as unread");
        int all = WorldCache.Declared(CacheStage.Placed);
        foreach (var stage in Enum.GetValues<CacheStage>())
        {
            int declared = WorldCache.Declared(stage);
            var mine = Enumerable.Range(0, declared).SelectMany(WorldCache.ContentTypes).ToHashSet();
            var later = Enumerable.Range(declared, all - declared).SelectMany(WorldCache.ContentTypes).Where(t => !mine.Contains(t)).ToHashSet();
            var reads = CodeReach.Of(WorldCache.Roots(stage)).Reads.Where(f => later.Contains(f.DeclaringType!)).Select(f => $"{f.DeclaringType!.Name}.{f.Name}").Order(StringComparer.Ordinal).ToArray();
            Assert.True(reads.Length == 0, $"{stage} stage reads content it does not declare in StageKeys: {string.Join(", ", reads)}");
        }
    }
}
