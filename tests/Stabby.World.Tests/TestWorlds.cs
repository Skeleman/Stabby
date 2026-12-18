using System.Collections.Concurrent;
using Stabby.Content;

namespace Stabby.World.Tests;

static class TestWorlds
{
    static readonly string Root = CacheContent.Root;
    public static readonly List<BiomeDef> Biomes = CacheContent.Biomes;
    public static readonly MaterialLibrary Materials = CacheContent.Materials;
    public static SurfaceDetail Surface => Materials.Surface;
    public static readonly ObjectLibrary Objects = CacheContent.Objects;
    public static readonly CaveLibrary Caves = CacheContent.Caves;
    static readonly ConcurrentDictionary<(ulong, int), Lazy<GeneratedWorld>> Worlds = new();
    static readonly ConcurrentDictionary<(ulong, int), Lazy<Rocked>> Rocks = new();
    static readonly ConcurrentDictionary<(ulong, int), Lazy<Natured>> Naturals = new();
    static readonly ConcurrentDictionary<(ulong, int), Lazy<Placed>> Full = new();

    public const ulong DefaultSeed = 13;
    public const int DefaultSize = 256;

    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Start()
    {
        if (Environment.GetEnvironmentVariable("STABBY_SLOT") is not { Length: > 0 } && Environment.GetEnvironmentVariable("CI") is not { Length: > 0 })
        {
            Console.Error.WriteLine("Stabby.World.Tests: run through tools/scripts/slot.sh or check.sh (STABBY_SLOT is not set)");
            Environment.Exit(2);
        }
        WorldBudget.Log(Environment.GetEnvironmentVariable("STABBY_TEST_MEMLOG"));
        Needs.Load();
        if (Environment.GetEnvironmentVariable("STABBY_TEST_PREFETCH") != "1") return;
        ThreadPool.GetMinThreads(out var workers, out var io);
        ThreadPool.SetMinThreads(Math.Max(workers, 4 * Environment.ProcessorCount), io);
        var queue = new ConcurrentQueue<(string Stage, ulong Seed, int Size)>(Needs.Cold());
        for (int i = 0; i < 8; i++)
            new Thread(() => { while (queue.TryDequeue(out var k)) try { Prefetch(k.Stage, k.Seed, k.Size); } catch (Exception) { } }) { IsBackground = true }.Start();
    }

    static void Prefetch(string stage, ulong seed, int size)
    {
        if (stage == "placed") Place(seed, size);
        else if (stage == "natural") Natural(seed, size);
        else if (stage == "rock") Rock(seed, size);
        else World(seed, size);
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

    public sealed class Natured
    {
        public required GeneratedWorld W;
        public required TerrainDetail Detail;
        public required Features.NaturalStage Stage;
        public required ulong Seed;
        public required int Size;
        internal object[]? Rock;
        ObjectField? view;
        public FeatureEdit[] Edits => Stage.Edits;
        public CaveGraph[] Graphs => Stage.Caves;
        public ObjectField Field => LazyInitializer.EnsureInitialized(ref view, () => ObjectField.ManMade(W, Detail, Stage));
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

    public static WorldConfig Config(ulong seed, int size) => CacheContent.Config(seed, size);

    public static GeneratedWorld Fresh(ulong seed, int size, WorldSketch? sketch = null) => WorldBudget.Fresh(size, "world", () => Grow(seed, size, sketch));

    static GeneratedWorld Grow(ulong seed, int size, WorldSketch? sketch = null) => OnPool(() =>
        WorldGenerator.Generate(Config(seed, size), Biomes, Materials, sketch, WorldBudget.Step, Objects, Caves));

    static T OnPool<T>(Func<T> f) => Thread.CurrentThread.IsThreadPoolThread ? f() : Task.Run(f).GetAwaiter().GetResult();

    public static GeneratedWorld Cached(string name, int size, Func<GeneratedWorld> make)
    {
        if (WorldBudget.Load(size, "ground", () => WorldCache.Load(name, CacheStage.Ground)) is [GeneratedWorld hit]) { BuildLog.Loaded("ground", name); return WorldBudget.Count(hit, WorldBudget.Result(size)); }
        BuildLog.Built("ground", name, WorldCache.Has(name, CacheStage.Ground));
        var w = OnPool(make);
        WorldCache.Save(name, [w], CacheStage.Ground);
        return w;
    }

    static (ulong, int) Probe<T>(ConcurrentDictionary<(ulong, int), Lazy<T>> d, (ulong, int) k, string stage)
    {
        if (d.TryGetValue(k, out var l) && l.IsValueCreated) BuildLog.Hit(stage);
        Needs.Use(stage, k);
        return k;
    }

    public static GeneratedWorld World(ulong seed, int size = 256) =>
        WorldBudget.Keep(Probe(Worlds, (seed, size), "ground"), WorldBudget.Await(Worlds.GetOrAdd((seed, size), k => new Lazy<GeneratedWorld>(() => WorldBudget.Own(() => Cached(k.Item1, k.Item2))))));

    internal static void Forget((ulong, int) k)
    {
        Drop(Full, k);
        Drop(Naturals, k);
        Drop(Rocks, k);
        if (Drop(Worlds, k)) WorldGuard.Release($"world-{k.Item1}-{k.Item2}");
    }

    static bool Drop<T>(ConcurrentDictionary<(ulong, int), Lazy<T>> d, (ulong, int) k) =>
        d.TryGetValue(k, out var l) && l.IsValueCreated && d.TryRemove(KeyValuePair.Create(k, l));

    static GeneratedWorld Cached(ulong seed, int size) => WorldGuard.Record($"world-{seed}-{size}", Load(seed, size));

    static GeneratedWorld Load(ulong seed, int size)
    {
        var name = $"world-{seed}-{size}";
        var clock = System.Diagnostics.Stopwatch.StartNew();
        if (WorldBudget.Load(size, "ground", () => WorldCache.Load(name, CacheStage.Ground)) is [GeneratedWorld hit]) { BuildLog.Loaded("ground", name); return Note("load", seed, size, clock, hit); }
        if (WorldBudget.Load(size, "rock", () => WorldCache.Load($"rock-{seed}-{size}", CacheStage.Rock)) is [GeneratedWorld rock, ..]) { BuildLog.Loaded("ground", name); return Note("load", seed, size, clock, rock); }
        BuildLog.Built("ground", name, WorldCache.Has(name, CacheStage.Ground));
        var w = WorldBudget.Build(size, "world", () => Grow(seed, size));
        WorldCache.Save(name, [w], CacheStage.Ground);
        return Note("generate", seed, size, clock, w);
    }

    public static Rocked RockDefault => Rock(DefaultSeed, DefaultSize);

    public static Rocked Rock(ulong seed, int size = 256) =>
        WorldBudget.Keep(Probe(Rocks, (seed, size), "rock"), WorldBudget.Await(Rocks.GetOrAdd((seed, size), k => new Lazy<Rocked>(() => WorldBudget.Own(() => BuildRock(k))))));

    static Rocked RockFor((ulong, int) k) => WorldBudget.Await(Rocks.GetOrAdd(k, j => new Lazy<Rocked>(() => WorldBudget.Own(() => BuildRock(j)))));

    static Rocked BuildRock((ulong, int) k) => OnPool(() =>
    {
        var name = $"rock-{k.Item1}-{k.Item2}";
        var clock = System.Diagnostics.Stopwatch.StartNew();
        if (WorldBudget.Load(k.Item2, "rock", () => WorldCache.Load(name, CacheStage.Rock)) is [GeneratedWorld w, TerrainDetail detail, Features.RockStage stage])
        {
            BuildLog.Loaded("rock", name);
            Worlds.TryAdd(k, new Lazy<GeneratedWorld>(WorldGuard.Record($"world-{k.Item1}-{k.Item2}", w)));
            return Note("load-rock", k.Item1, k.Item2, clock, new Rocked { W = w, Detail = detail, Stage = stage, Seed = k.Item1, Size = k.Item2 });
        }
        var g = WorldBudget.Await(Worlds.GetOrAdd(k, j => new Lazy<GeneratedWorld>(() => WorldBudget.Own(() => Cached(j.Item1, j.Item2)))));
        BuildLog.Built("rock", name, WorldCache.Has(name, CacheStage.Rock));
        return WorldBudget.Build(k.Item2, "rock", () =>
        {
            var at = System.Diagnostics.Stopwatch.StartNew();
            var d = new TerrainDetail(g);
            WorldBudget.Step("detail");
            var st = Features.Rock(g, d);
            WorldBudget.Step("rock");
            WorldCache.Save(name, [g, d, st], CacheStage.Rock);
            return Note("rock", k.Item1, k.Item2, at, new Rocked { W = g, Detail = d, Stage = st, Seed = k.Item1, Size = k.Item2 });
        });
    });

    public static Natured NaturalDefault => Natural(DefaultSeed, DefaultSize);

    public static Natured Natural(ulong seed, int size = 256) =>
        WorldBudget.Keep(Probe(Naturals, (seed, size), "natural"), NaturalFor((seed, size)));

    static Natured NaturalFor((ulong, int) k) => WorldBudget.Await(Naturals.GetOrAdd(k, j => new Lazy<Natured>(() => WorldBudget.Own(() => BuildNatural(j)))));

    static Natured BuildNatural((ulong, int) k) => OnPool(() =>
    {
        var name = $"natural-{k.Item1}-{k.Item2}";
        var r = RockFor(k);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        if (WorldCache.Has(name, CacheStage.Natural) && WorldBudget.Load(k.Item2, "natural", () => WorldCache.Load(name, CacheStage.Natural, r.Parts)) is [Features.NaturalStage loaded])
        {
            BuildLog.Loaded("natural", name);
            return Note("load-natural", k.Item1, k.Item2, clock, new Natured { W = r.W, Detail = r.Detail, Stage = loaded, Seed = k.Item1, Size = k.Item2, Rock = r.Parts });
        }
        BuildLog.Built("natural", name, WorldCache.Has(name, CacheStage.Natural));
        return WorldBudget.Build(k.Item2, "natural", () =>
        {
            var at = System.Diagnostics.Stopwatch.StartNew();
            var st = Features.Natural(r.W, r.Detail, r.Stage);
            WorldBudget.Step("natural");
            WorldCache.Save(name, [st], CacheStage.Natural, r.Parts);
            return Note("natural", k.Item1, k.Item2, at, new Natured { W = r.W, Detail = r.Detail, Stage = st, Seed = k.Item1, Size = k.Item2, Rock = r.Parts });
        });
    });

    public static Placed Default => Place(DefaultSeed, DefaultSize);

    public static Placed Place(ulong seed, int size = 256) =>
        WorldBudget.Keep(Probe(Full, (seed, size), "placed"), WorldBudget.Await(Full.GetOrAdd((seed, size), k => new Lazy<Placed>(() => WorldBudget.Own(() => Build(k))))));

    static Placed Build((ulong, int) k) => OnPool(() =>
    {
        var name = $"placed-{k.Item1}-{k.Item2}";
        var r = RockFor(k);
        if (WorldCache.Has(name, CacheStage.Placed))
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            if (WorldBudget.Load(k.Item2, "placed", () => WorldCache.Load(name, CacheStage.Placed, r.Parts)) is [FeatureEdit[] edits, CaveGraph[] graphs, ObjectInstance[] sites, RoadSegment[] roads])
            {
                BuildLog.Loaded("placed", name);
                return Note("load", k.Item1, k.Item2, clock, new Placed { W = r.W, Detail = r.Detail, Edits = edits, Graphs = graphs, Sites = sites, Roads = roads, Field = new ObjectField(r.W, r.Detail, edits, Objects, sites), Seed = k.Item1, Size = k.Item2, Rock = r.Parts });
            }
        }
        var n = NaturalFor(k);
        BuildLog.Built("placed", name, WorldCache.Has(name, CacheStage.Placed));
        return WorldBudget.Build(k.Item2, "placed", () => Make(k, name, r, n));
    });

    static Placed Make((ulong, int) k, string name, Rocked r, Natured n)
    {
        var (w, detail) = (r.W, r.Detail);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var edits = Features.Place(w, detail, n.Stage, out var graphs, out var sites, out var roads, out var pass);
        WorldBudget.Step("place");
        WorldCache.Save(name, [edits, graphs, sites, roads], CacheStage.Placed, r.Parts);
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
