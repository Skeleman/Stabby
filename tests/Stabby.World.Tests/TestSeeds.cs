using Stabby.Content;
using Xunit.Abstractions;

namespace Stabby.World.Tests;

sealed record Want(string What, ulong Seed, int Size, Func<TestWorlds.Placed, bool> Has, Func<ulong, int, TestWorlds.Placed>? Make = null);

static class TestSeeds
{
    public const string Rescan = "STABBY_SCAN=1 dotnet test -c Release --no-build --filter Category=Scan";

    public static readonly Want Labyrinth = new("a labyrinth", 2, 256, p => p.Graphs.Any(g => g.Class == "labyrinth"));
    public static readonly Want MineTown = new("a mine town", 4, 256, p => p.Field.MineMouths().Count > 0 && p.Field.TownPlans().Any(t => t.Resource == TownPlan.Mine));
    public static readonly Want HarbourAndDryTown = new("a harbour town and a dry town", 1, 256, p => p.Field.TownPlans().Any(t => t.HarbourArc != 0) && p.Field.TownPlans().Any(t => TownTests.Dry(p.Field, t)));
    public static readonly Want SteppedLane = new("a stepped lane", 2, 256, p => p.Field.Roads().Any(s => s.Steps != 0));
    public static readonly Want SlopingBeds = new("level fields, stepped strips and crops", 4, 256, p => TownTests.Beds(p.Field) is var b && b.fields > 0 && b.strips > 1 && b.stepped > 0 && b.crops > 0);
    public static readonly Want Windmill = new("a windmill", 8, 256, p => p.Field.TownPlans().Any(t => t.Works.Any(o => o.Def == p.Field.TownWindmill)));
    public static readonly Want HillsideRows = new("linked rows beside towns without rows", 14, 256, p => p.Field.TownPlans() is var t && t.Any(q => q.Rows) && !t.All(q => q.Rows) && t.Where(q => q.Rows).All(q => Enumerable.Range(0, q.Lanes.Length / 4).Any(g => ObjectField.RowLink(q, 4 * g))));
    public static readonly Want Shipwreck = new("a shipwreck", 1, 256, p => p.Field.Discoveries().Any(o => p.W.Objects.Objects[o.Def].Id == "shipwreck"));
    public static readonly Want SlotCanyon = new("one to three slot canyons", 3, 256, p => p.Edits.Where(e => e.Shape == FeatureEdit.SlotCanyon).Select(e => e.S).Distinct().Count() is >= 1 and <= 3);
    public static readonly Want RoadTunnel = new("a road tunnel", 6, 1024, p => p.Roads.Any(s => s.Kind == RoadSegment.Tunnel));
    public static readonly Want Gin = new("an animal gin", 10, 256, p => p.Field.TownPlans().Any(t => t.Works.Any(o => o.Def == p.Field.TownGin)));
    public static readonly Want TollHouse = new("a river town toll house", 2, 256, p => p.Field.TollHouses().Length > 0);
    public static readonly Want Lodestone = new("a lodestone", 1, 256, p => p.Field.Discoveries().Any(o => p.W.Objects.Objects[o.Def].Id == "lodestone"));
    public static readonly Want StairWalls = new("a stair with walls along deep treads", 3, 256, p => StairTests.DeepTreads(p).Count > 0);
    public static readonly Want Overlook = new("an overlook", 2, 256, p => p.Field.Discoveries().Any(o => p.W.Objects.Objects[o.Def].Id == "overlook"));
    public static readonly Want EveryKind = new("every scattered object kind", 1, 256, ObjectTests.EveryKind);

    public static readonly Want CaveLabyrinth = new("a labyrinth cave", 2, 512, p => p.Graphs.Any(g => g.Class == "labyrinth"));
    public static readonly Want CaveHall = new("a hall cave", 10, 512, p => p.Graphs.Any(g => g.Class == "hall"));
    public static readonly Want BridgedHall = new("a hall cave with three mouths and a bridge", 70, 512, p => p.Graphs.FirstOrDefault(g => g.Class == "hall") is { } h && h.Nodes.Count(n => n.Entrance) >= 3 && p.Edits.Any(x => x.Shape == FeatureEdit.Bridge && Features.TileOf(x, p.W.Config.CellMeters) == h.Tile));
    public static readonly Want FullSizeHall = new("a hall cave at full size", 6, 2048, p => p.Graphs.Any(g => g.Class == "hall"));
    public static readonly Want CaveFall = new("a cave brook fall", 5, 512, p => CaveBrooks.Build(p.W, p.Detail, p.Edits, p.Graphs).Any(b => b.End == CaveBrook.Plunge));
    public static readonly Want CaveTunnels = new("a natural cave of two or more tunnels", 2, 512, p => p.Graphs.Any(NaturalTunnels));
    public static readonly Want CaveBranch = new("a branching cave with an inner tunnel", 1, 512, p => p.Graphs.Any(InnerBranch));
    public static readonly Want CaveDripstone = new("stalactites, stalagmites and columns", 1, 512, p => CaveKinds(p).IsSupersetOf([ObjectField.CaveStalactite, ObjectField.CaveStalagmite, ObjectField.CaveColumn]));
    public static readonly Want Quicksand = new("quicksand", 2, 256, p => p.Field.QuicksandPools().Length > 0);
    public static readonly Want Trundler = new("a trundler", 4, 256, p => CreaturePlan.Build(p.W, p.Detail.Cells, CreatureTests.Lib, null).Any(s => CreatureTests.Lib.Bodies[s.Body].Id == "trundler"));
    public static readonly Want PoolAndBrook = new("a liquid pool and a drawn cave brook", 1, 256, p => p.Field.LiquidPools().Length > 0 && CaveBrooks.Build(p.W, p.Detail, p.Edits, p.Graphs).Any(x => WaterQuery.Drawn(x) >= 3));
    public static readonly Want SunkenTemple = new("a sunken temple", 3, 2048, p => p.Field.Discoveries().Any(o => p.W.Objects.Objects[o.Def].Id == "sunken-temple"));
    public static readonly Want CaveSink = new("a cave brook into a sink", 2, 512, p => CaveBrooks.Build(p.W, p.Detail, p.Edits, p.Graphs).Any(b => b.End == CaveBrook.Sink));
    public static readonly Want LitCave = new("a placed cave light", 2, 512, p => Enumerable.Range(0, p.Field.CaveLightCount).Any(i => p.Field.CaveLightAt(i, out _)));
    public static readonly Want WideCavePool = new("a wide cave pool", 2, 512, p => p.Field.CavePools().Any(Wide));
    public static readonly Want IceCave = new("an ice cave with icicles and ice stalagmites", 2, 512, p => p.Graphs.Any(g => g.Ice) && IceKinds(p).Count == 2);
    public static readonly Want LavaCave = new("an obsidian cave with a lava pool", 61, 512, p => p.Graphs.Any(g => g.Obsidian) && p.Field.CavePools().Any(p.Field.LavaPool));
    public static readonly Want CrystalCave = new("a crystal cell when every cave may crystallise", 1, 512, p => p.Edits.Any(x => x.Shape == FeatureEdit.CrystalCell), (s, n) => Build(s, n, GemCaves()));

    public static IEnumerable<Want> All => typeof(TestSeeds).GetFields().Select(f => f.GetValue(null)).OfType<Want>();

    public static TestWorlds.Placed Pin(Want w)
    {
        var p = w.Make?.Invoke(w.Seed, w.Size) ?? TestWorlds.Place(w.Seed, w.Size);
        if (!w.Has(p)) throw new Xunit.Sdk.XunitException($"pinned seed {w.Seed} at {w.Size} no longer has {w.What}; repin from `{Rescan}`");
        return p;
    }

    public static bool NaturalTunnels(CaveGraph g) => g.Edges.Count >= 2 && !Mines.IsMine(g) && !DungeonLinks.IsLink(g) && !ObjectField.IsTunnel(g);

    public static bool InnerBranch(CaveGraph g) => g.Class == "branching" && NaturalTunnels(g) && !g.Nodes.TrueForAll(n => n.Entrance);

    public static bool Wide(LiquidPool p) => p.Reach >= 4f && p.Wet.Count(q => q) >= 150;

    public static CaveLibrary GemCaves()
    {
        var lib = ContentLoader.LoadCaves(ContentLoader.FindContentRoot(AppContext.BaseDirectory));
        lib.CrystalChance = 1f;
        return lib;
    }

    public static TestWorlds.Placed Build(ulong seed, int size, CaveLibrary? caves = null) => WorldBudget.Build(size, "placed", () =>
    {
        var w = WorldGenerator.Generate(new WorldConfig { Seed = seed, Size = size, CellMeters = WorldConfig.CellMetersFor(size) }, TestWorlds.Biomes, TestWorlds.Materials, null, null, TestWorlds.Objects, caves ?? TestWorlds.Caves);
        var detail = new TerrainDetail(w);
        var edits = Features.Place(w, detail, out var graphs, out var sites, out var roads);
        return new TestWorlds.Placed { W = w, Detail = detail, Edits = edits, Graphs = graphs, Sites = sites, Roads = roads, Field = new ObjectField(w, detail, edits, TestWorlds.Objects, sites), Seed = seed, Size = size };
    });

    public static List<int> CaveChunks(FeatureEdit[] edits, ObjectField field, Func<FeatureEdit, bool> want)
    {
        float span = field.ChunkMeters;
        int across = field.ChunksAcross;
        var seen = new HashSet<int>();
        var order = new List<int>();
        foreach (var x in edits)
        {
            if (!x.CaveCarve || !want(x)) continue;
            for (float t = 0f; t <= 1f; t += 0.25f)
            {
                float px = x.Ax + (x.Bx - x.Ax) * t, pz = x.Az + (x.Bz - x.Az) * t;
                int c = Math.Min(across - 1, Math.Max(0, (int)(pz / span))) * across + Math.Min(across - 1, Math.Max(0, (int)(px / span)));
                if (seen.Add(c)) order.Add(c);
            }
        }
        return order;
    }

    public static List<ObjectInstance> CaveObjects(FeatureEdit[] edits, ObjectField field)
    {
        int across = field.ChunksAcross;
        var order = CaveChunks(edits, field, x => true);
        var chunks = new ObjectInstance[order.Count][];
        Parallel.For(0, order.Count, k => chunks[k] = field.CaveChunk(order[k] % across, order[k] / across));
        var found = new List<ObjectInstance>();
        foreach (var chunk in chunks) found.AddRange(chunk);
        return found;
    }

    static HashSet<int> CaveKinds(TestWorlds.Placed p) => CaveObjects(p.Edits, p.Field).Select(o => p.W.Objects.Objects[o.Def].Placement.Cave).ToHashSet();

    static HashSet<int> IceKinds(TestWorlds.Placed p) => CaveObjects(p.Edits, p.Field).Select(o => p.W.Objects.Objects[o.Def].Placement).Where(pl => pl.CaveIce && (pl.Cave == ObjectField.CaveStalactite || pl.Cave == ObjectField.CaveStalagmite)).Select(pl => pl.Cave).ToHashSet();
}

public sealed class ScanFactAttribute : FactAttribute
{
    public ScanFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("STABBY_SCAN") != "1") Skip = $"rescans pinned seeds; run `{TestSeeds.Rescan}`";
    }
}

[Trait("Area", "Tools")]
public class SeedScan(ITestOutputHelper output)
{
    [ScanFact]
    [Trait("Category", "Scan")]
    public void PinnedSeedsStillShowTheirFeature()
    {
        var max = new Dictionary<int, ulong> { [256] = 30, [512] = 16, [1024] = 8, [2048] = 8 };
        var drift = new List<string>();
        foreach (var group in TestSeeds.All.GroupBy(w => (w.Size, custom: w.Make != null)))
        {
            var wants = group.ToList();
            var hits = wants.ToDictionary(w => w, _ => new List<ulong>());
            for (ulong s = 1; s <= max[group.Key.Size] && hits.Values.Any(h => h.Count < 3); s++)
            {
                var world = group.Key.custom ? null : TestWorlds.Place(s, group.Key.Size);
                foreach (var w in wants)
                    if (hits[w].Count < 3 && w.Has(world ?? w.Make!(s, w.Size))) hits[w].Add(s);
            }
            foreach (var w in wants)
            {
                string line = $"{w.Size} {w.What}: pinned {w.Seed}, found in {string.Join(",", hits[w])}";
                output.WriteLine(line);
                if (!hits[w].Contains(w.Seed) && !w.Has(w.Make?.Invoke(w.Seed, w.Size) ?? TestWorlds.Place(w.Seed, w.Size))) drift.Add(line);
            }
        }
        Assert.True(drift.Count == 0, string.Join("\n", drift));
    }
}
