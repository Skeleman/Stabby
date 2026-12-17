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
    static readonly ConcurrentDictionary<(ulong, int), Lazy<Placed>> Full = new();
    public const ulong DefaultSeed = 13;
    public const int DefaultSize = 256;
    static readonly (ulong, int)[] Heavy = [(7, 2048), (3, 2048), (2, 2048), (2, 1024), (1, 1024), .. Seeds(1, 16, 512), .. Seeds(1, 20, 256)];

    static IEnumerable<(ulong, int)> Seeds(ulong first, ulong last, int size)
    {
        for (var s = first; s <= last; s++) yield return (s, size);
    }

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
            new Thread(() => { while (queue.TryDequeue(out var k)) try { if (!WorldCache.Has($"placed-{k.Item1}-{k.Item2}")) Place(k.Item1, k.Item2); } catch (Exception) { } }) { IsBackground = true }.Start();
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
        public ObjectField Pass => pass ??= PassFor(Seed, Size);
    }

    public static GeneratedWorld Fresh(ulong seed, int size) => WorldBudget.Build(size, "world", () => OnPool(() =>
        WorldGenerator.Generate(new WorldConfig { Seed = seed, Size = size, CellMeters = WorldConfig.CellMetersFor(size) }, Biomes, Materials, null, null, Objects, Caves)));

    static T OnPool<T>(Func<T> f) => Thread.CurrentThread.IsThreadPoolThread ? f() : Task.Run(f).GetAwaiter().GetResult();

    public static GeneratedWorld Cached(string name, Func<GeneratedWorld> make)
    {
        if (WorldCache.Load(name) is [GeneratedWorld hit]) return hit;
        var w = OnPool(make);
        WorldCache.Save(name, [w]);
        return w;
    }

    public static GeneratedWorld World(ulong seed, int size = 256) =>
        WorldBudget.Keep((seed, size), WorldBudget.Await(Worlds.GetOrAdd((seed, size), k => new Lazy<GeneratedWorld>(() => WorldBudget.Own(() => Cached(k.Item1, k.Item2))))));

    internal static void Forget((ulong, int) k)
    {
        Full.TryRemove(k, out _);
        Worlds.TryRemove(k, out _);
    }

    static GeneratedWorld Cached(ulong seed, int size, bool save = true)
    {
        var name = $"world-{seed}-{size}";
        var clock = System.Diagnostics.Stopwatch.StartNew();
        if (WorldCache.Load(name) is [GeneratedWorld hit]) return Note("load", seed, size, clock, hit);
        if (WorldCache.Load($"placed-{seed}-{size}") is [GeneratedWorld placed, ..]) return Note("load", seed, size, clock, placed);
        var w = Fresh(seed, size);
        if (save) WorldCache.Save(name, [w]);
        return Note("generate", seed, size, clock, w);
    }

    public static Placed Default => Place(DefaultSeed, DefaultSize);

    public static Placed Place(ulong seed, int size = 256) =>
        WorldBudget.Keep((seed, size), WorldBudget.Await(Full.GetOrAdd((seed, size), k => new Lazy<Placed>(() => WorldBudget.Own(() => Build(k))))));

    static Placed Build((ulong, int) k) => OnPool(() =>
    {
        var name = $"placed-{k.Item1}-{k.Item2}";
        var clock = System.Diagnostics.Stopwatch.StartNew();
        if (WorldCache.Load(name) is [GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, CaveGraph[] graphs, ObjectInstance[] sites, RoadSegment[] roads])
        {
            Worlds.TryAdd(k, new Lazy<GeneratedWorld>(w));
            return Note("load", k.Item1, k.Item2, clock, new Placed { W = w, Detail = detail, Edits = edits, Graphs = graphs, Sites = sites, Roads = roads, Field = new ObjectField(w, detail, edits, Objects, sites), Seed = k.Item1, Size = k.Item2 });
        }
        return WorldBudget.Build(k.Item2, "placed", () => Make(k, name));
    });

    static Placed Make((ulong, int) k, string name)
    {
        var w = WorldBudget.Await(Worlds.GetOrAdd(k, j => new Lazy<GeneratedWorld>(() => WorldBudget.Own(() => Cached(j.Item1, j.Item2, false)))));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var detail = new TerrainDetail(w);
        var edits = Features.Place(w, detail, out var graphs, out var sites, out var roads, out var pass);
        WorldCache.Save(name, [w, detail, edits, graphs, sites, roads]);
        return Note("place", k.Item1, k.Item2, clock, new Placed { W = w, Detail = detail, Edits = edits, Graphs = graphs, Sites = sites, Roads = roads, Field = new ObjectField(w, detail, edits, Objects, sites), Seed = k.Item1, Size = k.Item2, pass = pass });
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
