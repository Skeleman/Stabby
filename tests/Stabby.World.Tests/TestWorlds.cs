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
    static readonly HashSet<(ulong, int)> Pinned = [.. Heavy];
    static readonly int Cap = int.TryParse(Environment.GetEnvironmentVariable("STABBY_TEST_WORLDS"), out var c) ? c : 16;
    static readonly LinkedList<(ulong, int)> Recent = new();
    static readonly Dictionary<(ulong, int), LinkedListNode<(ulong, int)>> Nodes = new();
    static int held;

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
        if (Environment.GetEnvironmentVariable("STABBY_TEST_PREFETCH") != "1") return;
        foreach (var (seed, size) in Heavy) Task.Run(() => { if (!WorldCache.Has($"placed-{seed}-{size}")) Place(seed, size); });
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

    public static GeneratedWorld Fresh(ulong seed, int size) => OnPool(() =>
        WorldGenerator.Generate(new WorldConfig { Seed = seed, Size = size, CellMeters = WorldConfig.CellMetersFor(size) }, Biomes, Materials, null, null, Objects, Caves));

    static T OnPool<T>(Func<T> f) => Thread.CurrentThread.IsThreadPoolThread ? f() : Task.Run(f).GetAwaiter().GetResult();

    public static GeneratedWorld Cached(string name, Func<GeneratedWorld> make)
    {
        if (WorldCache.Load(name) is [GeneratedWorld hit]) return hit;
        var w = OnPool(make);
        WorldCache.Save(name, [w]);
        return w;
    }

    public static GeneratedWorld World(ulong seed, int size = 256) =>
        Keep((seed, size), Worlds.GetOrAdd((seed, size), k => new Lazy<GeneratedWorld>(() => Cached(k.Item1, k.Item2))).Value);

    static T Keep<T>((ulong, int) k, T v)
    {
        if (Pinned.Contains(k)) return v;
        lock (Recent)
        {
            if (Nodes.Remove(k, out var n)) Recent.Remove(n); else held += Weight(k);
            Nodes[k] = Recent.AddFirst(k);
            while (held > Cap && Recent.Last != Recent.First)
            {
                var old = Recent.Last!.Value;
                Recent.RemoveLast();
                Nodes.Remove(old);
                held -= Weight(old);
                Full.TryRemove(old, out _);
                Worlds.TryRemove(old, out _);
            }
        }
        return v;
    }

    static int Weight((ulong, int) k) => k.Item2 / 256 * (k.Item2 / 256);

    static GeneratedWorld Cached(ulong seed, int size, bool save = true)
    {
        var name = $"world-{seed}-{size}";
        if (WorldCache.Load(name) is [GeneratedWorld hit]) return hit;
        if (WorldCache.Load($"placed-{seed}-{size}") is [GeneratedWorld placed, ..]) return placed;
        var w = Fresh(seed, size);
        if (save) WorldCache.Save(name, [w]);
        return w;
    }

    public static Placed Default => Place(DefaultSeed, DefaultSize);

    public static Placed Place(ulong seed, int size = 256) =>
        Keep((seed, size), Full.GetOrAdd((seed, size), k => new Lazy<Placed>(() => Build(k, true))).Value);

    static Placed Build((ulong, int) k, bool keep) => OnPool(() =>
    {
        var name = $"placed-{k.Item1}-{k.Item2}";
        if (WorldCache.Load(name) is [GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, CaveGraph[] graphs, ObjectInstance[] sites, RoadSegment[] roads])
        {
            if (keep) Worlds.TryAdd(k, new Lazy<GeneratedWorld>(w));
            return new Placed { W = w, Detail = detail, Edits = edits, Graphs = graphs, Sites = sites, Roads = roads, Field = new ObjectField(w, detail, edits, Objects, sites), Seed = k.Item1, Size = k.Item2 };
        }
        w = keep ? Worlds.GetOrAdd(k, j => new Lazy<GeneratedWorld>(() => Cached(j.Item1, j.Item2, false))).Value
            : Worlds.TryGetValue(k, out var known) ? known.Value : Cached(k.Item1, k.Item2, false);
        detail = new TerrainDetail(w);
        edits = Features.Place(w, detail, out graphs, out sites, out roads, out var pass);
        WorldCache.Save(name, [w, detail, edits, graphs, sites, roads]);
        return new Placed { W = w, Detail = detail, Edits = edits, Graphs = graphs, Sites = sites, Roads = roads, Field = new ObjectField(w, detail, edits, Objects, sites), Seed = k.Item1, Size = k.Item2, pass = pass };
    });

    static ObjectField PassFor(ulong seed, int size)
    {
        var w = Fresh(seed, size);
        Features.Place(w, new TerrainDetail(w), out _, out _, out _, out var pass);
        return pass;
    }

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

    public static Placed Find(string what, Func<Placed, bool> has)
    {
        foreach (var (seed, _) in Seeds(1, 20, DefaultSize).Prepend((DefaultSeed, DefaultSize)))
        {
            var k = (seed, DefaultSize);
            var p = Full.TryGetValue(k, out var known) ? known.Value : Build(k, false);
            if (has(p)) return Keep(k, Full.GetOrAdd(k, new Lazy<Placed>(p)).Value);
        }
        throw new Xunit.Sdk.XunitException($"no {DefaultSize} test world in seeds 1..20 has {what}");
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
