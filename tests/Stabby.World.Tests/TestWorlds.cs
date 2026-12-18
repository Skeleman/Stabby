using System.Collections.Concurrent;
using Stabby.Content;

namespace Stabby.World.Tests;

static class TestWorlds
{
    static readonly string Root = ContentLoader.FindContentRoot(AppContext.BaseDirectory);
    public static readonly List<BiomeDef> Biomes = ContentLoader.LoadBiomes(Root);
    public static readonly MaterialLibrary Materials = ContentLoader.LoadMaterials(Root);
    public static SurfaceDetail Surface => Materials.Surface;
    public static readonly ObjectLibrary Objects = ContentLoader.LoadObjects(Root, Biomes.Select(b => b.Id).ToList());
    public static readonly CaveLibrary Caves = ContentLoader.LoadCaves(Root);
    static readonly ConcurrentDictionary<(ulong, int), Lazy<GeneratedWorld>> Worlds = new();
    static readonly ConcurrentDictionary<(ulong, int), Lazy<Rocked>> Rocks = new();
    static readonly ConcurrentDictionary<(ulong, int), Lazy<Placed>> Full = new();

    public enum Stage { Ground, Rock, Placed }
    public const ulong DefaultSeed = 13;
    public const int DefaultSize = 256;
    static (ulong, int)[] Heavy => [(7, 2048), (2, 1024), (1, 1024), .. TestSeeds.Worlds()];

    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Start()
    {
        if (Environment.GetEnvironmentVariable("STABBY_SLOT") is not { Length: > 0 } && Environment.GetEnvironmentVariable("CI") is not { Length: > 0 })
        {
            Console.Error.WriteLine("Stabby.World.Tests: run through tools/scripts/slot.sh or check.sh (STABBY_SLOT is not set)");
            Environment.Exit(2);
        }
        WorldBudget.Log(Environment.GetEnvironmentVariable("STABBY_TEST_MEMLOG"));
        if (Environment.GetEnvironmentVariable("STABBY_TEST_PREFETCH") != "1") return;
        ThreadPool.GetMinThreads(out var workers, out var io);
        ThreadPool.SetMinThreads(Math.Max(workers, 4 * Environment.ProcessorCount), io);
        var queue = new ConcurrentQueue<(ulong, int)>(Heavy);
        for (int i = 0; i < 8; i++)
            new Thread(() => { while (queue.TryDequeue(out var k)) try { if (!WorldCache.Has($"placed-{k.Item1}-{k.Item2}", Stage.Placed)) Place(k.Item1, k.Item2); } catch (Exception) { } }) { IsBackground = true }.Start();
    }

    public sealed class Rocked
    {
        public required GeneratedWorld W;
        public required TerrainDetail Detail;
        public required Features.RockStage Stage;
        public required ulong Seed;
        public required int Size;
        public FeatureEdit[] Edits => Stage.Edits;
        public CaveGraph[] Graphs => Stage.Caves;
        internal object[] Parts => [W, Detail, Stage];
        internal Placed View() => new Placed { W = W, Detail = Detail, Edits = Edits, Graphs = Graphs, Sites = [], Roads = [], Field = null!, Seed = Seed, Size = Size };
    }

    public sealed class Placed
    {
        public required GeneratedWorld W;
        public required TerrainDetail Detail;
        public required FeatureEdit[] Edits;
        public required CaveGraph[] Graphs;
        public required ObjectInstance[] Sites;
        public required RoadSegment[] Roads;
        public required ObjectField Field;
        public required ulong Seed;
        public required int Size;
        internal ObjectField? pass;
        internal object[]? Rock;
        public ObjectField Pass => pass ??= PassFor(Seed, Size);
    }

    public static WorldConfig Config(ulong seed, int size) => new WorldConfig { Seed = seed, Size = size, CellMeters = WorldConfig.CellMetersFor(size) };

    public static GeneratedWorld Fresh(ulong seed, int size, WorldSketch? sketch = null) => WorldBudget.Fresh(size, "world", () => Grow(seed, size, sketch));

    static GeneratedWorld Grow(ulong seed, int size, WorldSketch? sketch = null) => OnPool(() =>
        WorldGenerator.Generate(Config(seed, size), Biomes, Materials, sketch, WorldBudget.Step, Objects, Caves));

    static T OnPool<T>(Func<T> f) => Thread.CurrentThread.IsThreadPoolThread ? f() : Task.Run(f).GetAwaiter().GetResult();

    public static GeneratedWorld Cached(string name, int size, Func<GeneratedWorld> make)
    {
        if (WorldBudget.Load(size, "ground", () => WorldCache.Load(name, Stage.Ground)) is [GeneratedWorld hit]) return WorldBudget.Count(hit, WorldBudget.Result(size));
        var w = OnPool(make);
        WorldCache.Save(name, [w], Stage.Ground);
        return w;
    }

    public static GeneratedWorld World(ulong seed, int size = 256) =>
        WorldBudget.Keep((seed, size), WorldBudget.Await(Worlds.GetOrAdd((seed, size), k => new Lazy<GeneratedWorld>(() => WorldBudget.Own(() => Cached(k.Item1, k.Item2))))));

    internal static void Forget((ulong, int) k)
    {
        Full.TryRemove(k, out _);
        Rocks.TryRemove(k, out _);
        Worlds.TryRemove(k, out _);
    }

    static GeneratedWorld Cached(ulong seed, int size)
    {
        var name = $"world-{seed}-{size}";
        var clock = System.Diagnostics.Stopwatch.StartNew();
        if (WorldBudget.Load(size, "ground", () => WorldCache.Load(name, Stage.Ground)) is [GeneratedWorld hit]) return Note("load", seed, size, clock, hit);
        if (WorldBudget.Load(size, "rock", () => WorldCache.Load($"rock-{seed}-{size}", Stage.Rock)) is [GeneratedWorld rock, ..]) return Note("load", seed, size, clock, rock);
        var w = WorldBudget.Build(size, "world", () => Grow(seed, size));
        WorldCache.Save(name, [w], Stage.Ground);
        return Note("generate", seed, size, clock, w);
    }

    public static Rocked RockDefault => Rock(DefaultSeed, DefaultSize);

    public static Rocked Rock(ulong seed, int size = 256) =>
        WorldBudget.Keep((seed, size), WorldBudget.Await(Rocks.GetOrAdd((seed, size), k => new Lazy<Rocked>(() => WorldBudget.Own(() => BuildRock(k))))));

    static Rocked RockFor((ulong, int) k) => WorldBudget.Await(Rocks.GetOrAdd(k, j => new Lazy<Rocked>(() => WorldBudget.Own(() => BuildRock(j)))));

    static Rocked BuildRock((ulong, int) k) => OnPool(() =>
    {
        var name = $"rock-{k.Item1}-{k.Item2}";
        var clock = System.Diagnostics.Stopwatch.StartNew();
        if (WorldBudget.Load(k.Item2, "rock", () => WorldCache.Load(name, Stage.Rock)) is [GeneratedWorld w, TerrainDetail detail, Features.RockStage stage])
        {
            Worlds.TryAdd(k, new Lazy<GeneratedWorld>(w));
            return Note("load-rock", k.Item1, k.Item2, clock, new Rocked { W = w, Detail = detail, Stage = stage, Seed = k.Item1, Size = k.Item2 });
        }
        var g = WorldBudget.Await(Worlds.GetOrAdd(k, j => new Lazy<GeneratedWorld>(() => WorldBudget.Own(() => Cached(j.Item1, j.Item2)))));
        return WorldBudget.Build(k.Item2, "rock", () =>
        {
            var at = System.Diagnostics.Stopwatch.StartNew();
            var d = new TerrainDetail(g);
            WorldBudget.Step("detail");
            var st = Features.Rock(g, d);
            WorldBudget.Step("rock");
            WorldCache.Save(name, [g, d, st], Stage.Rock);
            return Note("rock", k.Item1, k.Item2, at, new Rocked { W = g, Detail = d, Stage = st, Seed = k.Item1, Size = k.Item2 });
        });
    });

    public static Placed Default => Place(DefaultSeed, DefaultSize);

    public static Placed Place(ulong seed, int size = 256) =>
        WorldBudget.Keep((seed, size), WorldBudget.Await(Full.GetOrAdd((seed, size), k => new Lazy<Placed>(() => WorldBudget.Own(() => Build(k))))));

    static Placed Build((ulong, int) k) => OnPool(() =>
    {
        var name = $"placed-{k.Item1}-{k.Item2}";
        var r = RockFor(k);
        if (WorldCache.Has(name, Stage.Placed))
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            if (WorldBudget.Load(k.Item2, "placed", () => WorldCache.Load(name, Stage.Placed, r.Parts)) is [FeatureEdit[] edits, CaveGraph[] graphs, ObjectInstance[] sites, RoadSegment[] roads])
                return Note("load", k.Item1, k.Item2, clock, new Placed { W = r.W, Detail = r.Detail, Edits = edits, Graphs = graphs, Sites = sites, Roads = roads, Field = new ObjectField(r.W, r.Detail, edits, Objects, sites), Seed = k.Item1, Size = k.Item2, Rock = r.Parts });
        }
        return WorldBudget.Build(k.Item2, "placed", () => Make(k, name, r));
    });

    static Placed Make((ulong, int) k, string name, Rocked r)
    {
        var (w, detail) = (r.W, r.Detail);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var edits = Features.Place(w, detail, r.Stage, out var graphs, out var sites, out var roads, out var pass);
        WorldBudget.Step("place");
        WorldCache.Save(name, [edits, graphs, sites, roads], Stage.Placed, r.Parts);
        return Note("place", k.Item1, k.Item2, clock, new Placed { W = w, Detail = detail, Edits = edits, Graphs = graphs, Sites = sites, Roads = roads, Field = new ObjectField(w, detail, edits, Objects, sites), Seed = k.Item1, Size = k.Item2, pass = pass, Rock = r.Parts });
    }

    static readonly string? WorldLog = Environment.GetEnvironmentVariable("STABBY_TEST_WAITLOG") is { Length: > 0 } p ? Path.Combine(Path.GetDirectoryName(p)!, "worlds.log") : null;

    static T Note<T>(string what, ulong seed, int size, System.Diagnostics.Stopwatch clock, T v)
    {
        if (WorldLog != null) lock (WorldLog) File.AppendAllText(WorldLog, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{what} {seed} {size} {clock.Elapsed.TotalSeconds:F1}\n"));
        return v;
    }

    internal static ObjectField PassFor(ulong seed, int size) => WorldBudget.Build(size, "placed", () =>
    {
        var w = Fresh(seed, size);
        Features.Place(w, new TerrainDetail(w), out _, out _, out _, out var pass);
        return pass;
    });

    public static Dictionary<int, ObjectInstance[]> Chunks(ObjectField field, IEnumerable<int> chunks)
    {
        var ids = chunks.Distinct().ToArray();
        var got = new ObjectInstance[ids.Length][];
        int across = field.ChunksAcross;
        Parallel.For(0, ids.Length, i => got[i] = field.Chunk(ids[i] % across, ids[i] / across));
        var map = new Dictionary<int, ObjectInstance[]>(ids.Length);
        for (int i = 0; i < ids.Length; i++) map[ids[i]] = got[i];
        return map;
    }

    public static (GeneratedWorld, TerrainDetail, FeatureEdit[], ObjectField) Get(ulong seed, int size = 256)
    {
        var p = Place(seed, size);
        return (p.W, p.Detail, p.Edits, p.Field);
    }
}

public sealed class DefaultWorldFixture
{
    public DefaultWorldFixture() { _ = TestWorlds.Default; }
}
