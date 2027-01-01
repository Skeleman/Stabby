using System.Collections.Concurrent;
using System.Diagnostics;

namespace Stabby.World.Tests;

sealed class Mini
{
    public const int Shared = 2, Tries = 4;

    public static readonly Mini Coast = new("coast", 96, DeltaCoast);
    public static readonly Mini Isle = new("isle", 96, CliffIsle);
    public static readonly Mini Vents = new("vents", 128, VentIsle);
    public static readonly Mini Dry = new("dry", 96, DryIsle);
    public static readonly Mini Main = new("main", 96, Mainland);
    public static readonly Mini Fords = new("fords", 96, FordCoast);
    public static readonly Mini Cold = new("cold", 96, ColdPlain);
    public static readonly Mini DryHills = new("dry-hills", 128, CaveHills, 45f);
    public static readonly Mini Seeded = new("seeded", 96, SeedSketch);
    public static readonly Mini Fine = new("fine", 128, FineIsle, WorldConfig.CellMetersFor(4096));
    public static readonly Mini Islet = new("islet", 64, SmallIsle, WorldConfig.ReferenceMeters);

    public static readonly Mini Basin = Box("basin", Sandbox.BasinSpanM, s => Sandbox.Basin(s));
    public static readonly Mini Halls = Box("halls", Sandbox.MoundSpanM, s => Sandbox.Mounds("hall", s));
    public static readonly Mini HotCaves = Box("hot-caves", Sandbox.MoundSpanM, s => Sandbox.Mounds(null, s, "steppe", 450f, 25f, 1f));
    public static readonly Mini ReferenceHalls = Box("reference-halls", Sandbox.MoundSpanM, s => Sandbox.Mounds("hall", s, cellMeters: WorldConfig.ReferenceMeters), WorldConfig.ReferenceMeters);
    public static readonly Mini ReferenceHotCaves = Box("reference-hot-caves", Sandbox.MoundSpanM, s => Sandbox.Mounds(null, s, "steppe", 450f, 25f, 1f, WorldConfig.ReferenceMeters), WorldConfig.ReferenceMeters);
    public static readonly Mini ColdCaves = Box("cold-caves", Sandbox.MoundSpanM, s => Sandbox.Mounds(null, s, "tundra", 1200f, -4f));
    public static readonly Mini Hotspot = Box("hotspot", Sandbox.VentSpanM, s => Sandbox.Vents(s));
    public static readonly Mini Crossing = Box("crossing", Sandbox.RidgeSpanM, s => Sandbox.Crossing(s));
    public static readonly Mini Ridge = Box("ridge", Sandbox.RidgeSpanM, s => Sandbox.Ridge(s));

    public static readonly Mini Hillside = Box("hillside", Sandbox.TownSpanM, s => Sandbox.Island(seed: s, land: Sandbox.Hillside));
    public static readonly Mini Steps = Box("steps", Sandbox.SpanM, s => Sandbox.Stairs(s));
    public static readonly Mini Farm = Box("farm", Sandbox.TownSpanM, s => Sandbox.Town(seed: s));
    public static readonly Mini DryFarm = Box("dry-farm", Sandbox.TownSpanM, s => Sandbox.Town(biome: "steppe", seed: s));
    public static readonly Mini SlopeFarm = Box("slope-farm", Sandbox.TownSpanM, s => Sandbox.Town(9f, seed: s));

    public readonly string Name;
    public readonly int Cells;
    public readonly float CellMeters;
    readonly Func<ulong, GeneratedWorld> make;
    readonly ConcurrentDictionary<ulong, Lazy<GeneratedWorld>> ground = new();
    readonly ConcurrentDictionary<ulong, Lazy<TestWorlds.Placed>> built = new();
    readonly ConcurrentDictionary<ulong, Lazy<TestWorlds.Natured>> natured = new();

    Mini(string name, int cells, Func<int, ulong, GeneratedWorld> recipe, float cellMeters = 90f) => (Name, Cells, CellMeters, make) = (name, cells, cellMeters, seed => recipe(cells, seed));

    static Mini Box(string name, float spanM, Func<ulong, Sandbox> box, float cellMeters = Sandbox.CellMeters) => new(name, (int)MathF.Round(spanM / cellMeters), (_, seed) => box(seed).W, cellMeters);

    public float Span => Cells * CellMeters;

    public GeneratedWorld Fresh(ulong seed = 1) => WorldBudget.Fresh(Cells, "mini", () => make(seed));

    public GeneratedWorld Ground(ulong seed) => Once(ground, seed, s => Note("generate", s, Stopwatch.StartNew(), WorldGuard.Record($"mini-{Name}-{s}", make(s))));

    public TestWorlds.Natured Natural(ulong seed) => Once(natured, seed, Nature);

    public TestWorlds.Placed At(ulong seed) => Once(built, seed, Place);

    T Once<T>(ConcurrentDictionary<ulong, Lazy<T>> all, ulong seed, Func<ulong, T> build) where T : class =>
        WorldBudget.Await(all.GetOrAdd(seed, s => new Lazy<T>(() => WorldBudget.Own(() => WorldBudget.Fresh(Cells, "mini", () => build(s))))));

    T Note<T>(string what, ulong seed, Stopwatch clock, T v) => TestWorlds.Note(what, $"{Name}-{seed}", Cells, clock, v);

    public TestWorlds.Placed[] All
    {
        get
        {
            var all = new TestWorlds.Placed[Shared];
            Parallel.For(0, Shared, i => all[i] = At((ulong)i + 1));
            return all;
        }
    }

    public static IEnumerable<(string Name, TestWorlds.Placed Place)> Each(params Mini[] worlds) => worlds.SelectMany(m => m.All.Select(p => ($"{m.Name} {p.Seed}", p)));

    public GeneratedWorld Ground(string what, Func<GeneratedWorld, bool> has) => First(Ground, what, has);

    public TestWorlds.Natured Natural(string what, Func<TestWorlds.Natured, bool> has) => First(Natural, what, has);

    public TestWorlds.Placed With(string what, Func<TestWorlds.Placed, bool> has) => First(At, what, has);

    public static (string Name, TestWorlds.Placed Place) Any(string what, Func<TestWorlds.Placed, bool> has, params Mini[] worlds)
    {
        for (ulong s = 1; s <= Tries; s++)
            foreach (var m in worlds)
                if (m.At(s) is var p && has(p)) return ($"{m.Name} {s}", p);
        throw new PreconditionUnmet($"none of the {Tries} authored worlds {string.Join(", ", worlds.Select(m => m.Name))} has {what}");
    }

    T First<T>(Func<ulong, T> at, string what, Func<T, bool> has)
    {
        for (ulong s = 1; s <= Tries; s++)
            if (at(s) is var p && has(p)) return p;
        throw new PreconditionUnmet($"none of the {Tries} authored {Name} worlds has {what}");
    }

    public TestWorlds.Placed Find(string id) => With("a " + id, p => p.Field.Discoveries().Any(o => p.W.Objects.Objects[o.Def].Id == id));

    TestWorlds.Natured Nature(ulong seed)
    {
        var w = Ground(seed);
        var clock = Stopwatch.StartNew();
        var detail = new TerrainDetail(w);
        return Note("natural", seed, clock, new TestWorlds.Natured { W = w, Detail = detail, Stage = Features.Natural(w, detail, Features.Rock(w, detail)), Seed = seed, Size = Cells });
    }

    TestWorlds.Placed Place(ulong seed)
    {
        var n = Natural(seed);
        var (w, detail, clock) = (n.W, n.Detail, Stopwatch.StartNew());
        var edits = Features.Place(w, detail, n.Stage, out var graphs, out var sites, out var roads, out var pass);
        return Note("place", seed, clock, new TestWorlds.Placed { W = w, Detail = detail, Edits = edits, Graphs = graphs, Sites = sites, Roads = roads, Field = pass?.Fresh(edits, sites) ?? new ObjectField(w, detail, edits, w.Objects, sites), Seed = seed, Size = Cells, pass = pass });
    }

    static GeneratedWorld Grow(int n, ulong seed, Func<float, float, bool> land, Func<float, float, float> lift, Action<WorldSketch>? author = null, float rainMm = 750f, float seaTempC = float.NaN, float cellMeters = 90f, CaveLibrary? caves = null, bool dug = false)
    {
        var c = new WorldConfig { Seed = seed, Size = n, CellMeters = cellMeters, BaseRainMm = rainMm, ClimateBelts = false, DugLakes = dug };
        if (!float.IsNaN(seaTempC)) c.SeaLevelTempC = seaTempC;
        var s = new WorldSketch { Size = n };
        author?.Invoke(s);
        const int rim = 3;
        var mask = new bool[n * n];
        for (int y = rim; y < n - rim; y++)
            for (int x = rim; x < n - rim; x++) mask[y * n + x] = land((x + 0.5f) / n, (y + 0.5f) / n);
        s.Build(c, mask);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int i = y * n + x;
                s.Uplift[i] = Math.Max(0f, lift((x + 0.5f) / n, (y + 0.5f) / n)) * (mask[i] ? Grid.Smoothstep(0f, c.CoastRampCells, s.Coast[i]) : 1f);
            }
        return WorldGenerator.Generate(c, TestWorlds.Biomes, TestWorlds.Materials, s, WorldBudget.Step, TestWorlds.Objects, caves ?? TestWorlds.Caves);
    }

    static float Radius(float x, float z, float half) => MathF.Sqrt((x - 0.5f) * (x - 0.5f) + (z - 0.5f) * (z - 0.5f)) / half;

    static float Dome(float r) => 1f - Grid.Smoothstep(0.2f, 0.95f, r);

    static GeneratedWorld DeltaCoast(int n, ulong seed) => Valleys(n, seed, null);

    static GeneratedWorld FordCoast(int n, ulong seed) => Valleys(n, seed, s =>
    {
        foreach (float x in stackalloc[] { 0.2f, 0.3f, 0.7f, 0.8f }) s.Landmarks.Add(new LandmarkSketch { Kind = "town", X = x * n, Y = 0.5f * n });
    });

    static GeneratedWorld Valleys(int n, ulong seed, Action<WorldSketch>? author) => Grow(n, seed, (_, z) => z > 0.2f, (x, z) =>
    {
        float up = (z - 0.2f) / 0.8f, v = 2f * x, side = 2f * MathF.Abs(v - MathF.Floor(v) - 0.5f);
        return 0.01f + 0.7f * Grid.Smoothstep(0.5f, 1f, up) + 0.6f * side * side * Grid.Smoothstep(0.2f, 0.5f, up);
    }, author, rainMm: 1500f);

    static GeneratedWorld CliffIsle(int n, ulong seed) => Grow(n, seed, (x, z) => Radius(x, z, 0.44f) < 1f, (x, z) => 0.1f + 0.6f * Dome(Radius(x, z, 0.44f)), s =>
    {
        s.Hotspots.Add(new HotspotSketch { Kind = 2, X = 0.5f * n, Y = 0.5f * n, Radius = 0.08f * n });
        s.Shores.Add(new ShoreSketch { Cliff = true, X = 0.06f * n, Y = 0.5f * n, Radius = 0.3f * n });
    });

    static GeneratedWorld VentIsle(int n, ulong seed) => Grow(n, seed, (x, z) => Radius(x, z, 0.46f) < 1f, (x, z) => 0.05f + 0.1f * Dome(Radius(x, z, 0.46f)), s =>
    {
        foreach (var (x, y) in new[] { (0.29f, 0.29f), (0.71f, 0.29f), (0.29f, 0.71f), (0.71f, 0.71f) })
            s.Hotspots.Add(new HotspotSketch { Kind = 2, X = x * n, Y = y * n, Radius = 0.05f * n });
        s.Regions.Add(new RegionSketch { Biome = "steppe", X = 0.5f * n, Y = 0.5f * n, Radius = 0.5f * n });
    });

    static GeneratedWorld DryIsle(int n, ulong seed) => Grow(n, seed, (x, z) => Radius(x, z, 0.46f) < 1f, (x, z) => 0.05f + 0.25f * Dome(Radius(x, z, 0.46f)), s =>
    {
        s.Regions.Add(new RegionSketch { Biome = "desert", X = 0.5f * n, Y = 0.5f * n, Radius = 0.5f * n });
    }, rainMm: 200f);

    static GeneratedWorld ColdPlain(int n, ulong seed) => Grow(n, seed, (x, z) => Radius(x, z, 0.46f) < 1f, (x, z) => 0.04f + 0.15f * Dome(Radius(x, z, 0.46f)), seaTempC: 3f);

    static GeneratedWorld Mainland(int n, ulong seed)
    {
        static float R(float x, float z) => MathF.Sqrt((x - 0.5f) * (x - 0.5f) / (0.46f * 0.46f) + (z - 0.5f) * (z - 0.5f) / (0.42f * 0.42f)) + 0.08f * MathF.Sin(5f * MathF.Atan2(z - 0.5f, x - 0.5f));
        return Grow(n, seed, (x, z) => R(x, z) < 1f, (x, z) =>
        {
            float ridge = (x - 0.62f - 0.08f * MathF.Sin(9f * z)) / 0.2f;
            return 0.05f + (1f - Grid.Smoothstep(0.3f, 0.95f, R(x, z))) * (0.1f + 0.9f * MathF.Max(0f, 1f - ridge * ridge));
        }, s =>
        {
            s.Lakes.Add(new LandmassSketch { X = 0.33f * n, Y = 0.5f * n, Radius = 0.05f * n });
            s.Shores.Add(new ShoreSketch { Cliff = true, X = 0.9f * n, Y = 0.5f * n, Radius = 0.15f * n });
            s.Shores.Add(new ShoreSketch { Cliff = false, X = 0.1f * n, Y = 0.5f * n, Radius = 0.15f * n });
            s.Regions.Add(new RegionSketch { Biome = "steppe", X = 0.75f * n, Y = 0.7f * n, Radius = 0.2f * n });
            foreach (var (x, y) in new[] { (0.2f, 0.5f), (0.4f, 0.35f), (0.4f, 0.65f), (0.55f, 0.5f), (0.7f, 0.3f), (0.75f, 0.7f), (0.8f, 0.5f), (0.5f, 0.2f) })
                s.Landmarks.Add(new LandmarkSketch { Kind = "town", X = x * n, Y = y * n });
        }, dug: true);
    }

    static GeneratedWorld SeedSketch(int n, ulong seed) => WorldGenerator.Generate(new WorldConfig { Seed = seed, Size = n, CellMeters = 90f }, TestWorlds.Biomes, TestWorlds.Materials, null, WorldBudget.Step, TestWorlds.Objects, TestWorlds.Caves);

    static GeneratedWorld FineIsle(int n, ulong seed) =>
        Grow(n, seed, (x, z) => Radius(x, z, 0.37f) < 1f, (x, z) => 0.2f + 0.5f * Dome(Radius(x, z, 0.37f)), rainMm: 1500f, cellMeters: WorldConfig.CellMetersFor(4096));

    static GeneratedWorld SmallIsle(int n, ulong seed) =>
        Grow(n, seed, (x, z) => Radius(x, z, 0.42f) < 1f, (_, _) => 0.3f, cellMeters: WorldConfig.ReferenceMeters);

    static GeneratedWorld CaveHills(int n, ulong seed) =>
        Grow(n, seed, (x, z) => Radius(x, z, 0.47f) < 1f, (x, z) => 0.2f + 0.5f * Dome(Radius(x, z, 0.47f)), rainMm: 450f, seaTempC: 25f, cellMeters: 45f, caves: Sandbox.EveryCave());
}
