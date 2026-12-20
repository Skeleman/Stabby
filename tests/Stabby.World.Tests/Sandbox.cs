using Stabby.Content;

namespace Stabby.World.Tests;

sealed class Sandbox
{
    public const int Cells = 24, TownCells = 48;
    public const float CellMeters = 11.25f, BaseM = 40f, DryRainMm = 800f;

    public readonly GeneratedWorld W;
    TerrainDetail? detail;
    Placed? placed;

    Sandbox(GeneratedWorld w) => W = w;

    public int Size => W.Config.Size;
    public float Span => W.Config.Size * W.Config.CellMeters;
    public TerrainDetail Detail => detail ??= new TerrainDetail(W);
    public NearArrays Near => Detail.Cells;
    public Placed Place => placed ??= Run();

    public sealed class Placed
    {
        public required FeatureEdit[] Edits;
        public required CaveGraph[] Graphs;
        public required ObjectInstance[] Sites;
        public required RoadSegment[] Roads;
        public required ObjectField Field;
    }

    Placed Run()
    {
        var edits = Features.Place(W, Detail, out var graphs, out var sites, out var roads, out _);
        return new Placed { Edits = edits, Graphs = graphs, Sites = sites, Roads = roads, Field = new ObjectField(W, Detail, edits, TestWorlds.Objects, sites) };
    }

    public static Sandbox Ground(Func<float, float, float> height, string? biome, Func<float, float, bool>? sea = null, float rainMm = DryRainMm, int cells = Cells, float cellMeters = CellMeters, ulong seed = 1, float seaTempC = 9f, IEnumerable<RegionSketch>? regions = null, bool terrainOnly = false, CaveLibrary? caves = null)
    {
        var c = new WorldConfig { Seed = seed, Size = cells, CellMeters = cellMeters, SeaLevelTempC = seaTempC, UniformRainMm = terrainOnly ? rainMm : 0f };
        var h = new float[cells * cells];
        var s = new bool[cells * cells];
        for (int z = 0; z < cells; z++)
            for (int x = 0; x < cells; x++)
            {
                float px = (x + 0.5f) * cellMeters, pz = (z + 0.5f) * cellMeters;
                h[z * cells + x] = height(px, pz);
                s[z * cells + x] = sea != null ? sea(px, pz) : x == 0 && z == 0;
            }
        return new Sandbox(WorldGenerator.Authored(c, h, s, rainMm, TestWorlds.Biomes, TestWorlds.Materials, biome, TestWorlds.Objects, caves ?? TestWorlds.Caves, regions));
    }

    public static Sandbox Flat(string biome = "temperate-forest", int cells = Cells, ulong seed = 1, float cellMeters = CellMeters) =>
        Ground((_, _) => BaseM, biome, cells: cells, cellMeters: cellMeters, seed: seed);

    public static Sandbox Slope(float degrees, string biome = "temperate-forest", int cells = Cells, ulong seed = 1)
    {
        float grade = (float)Math.Tan(degrees * Math.PI / 180);
        return Ground((x, _) => BaseM + x * grade, biome, cells: cells, seed: seed);
    }

    public static Sandbox Hills(float amplitudeM = 12f, float wavelengthM = 90f, string biome = "temperate-forest", int cells = Cells, ulong seed = 1)
    {
        float k = (float)(2 * Math.PI) / wavelengthM;
        return Ground((x, z) => BaseM + amplitudeM * (float)(Math.Sin(x * k) * Math.Cos(z * k * 0.7f)), biome, cells: cells, seed: seed);
    }

    public static Sandbox Pond(float radiusM = 80f, float depthM = 4f, string biome = "temperate-forest", int cells = Cells, ulong seed = 1)
    {
        float mid = cells * CellMeters * 0.5f;
        return Ground((x, z) =>
        {
            float d = (float)Math.Sqrt((x - mid) * (x - mid) + (z - mid) * (z - mid)) / radiusM;
            return BaseM - depthM * Math.Max(0f, 1f - d * d);
        }, biome, cells: cells, seed: seed);
    }

    public static Sandbox Town(float degrees = 0f, string biome = "temperate-forest", int cells = TownCells, ulong seed = 1)
    {
        float grade = (float)Math.Tan(degrees * Math.PI / 180), pond = 90f, radius = 80f;
        var box = Ground((x, z) =>
        {
            float d = (float)Math.Sqrt((x - pond) * (x - pond) + (z - pond) * (z - pond)) / radius;
            return BaseM + Math.Max(0f, x - pond - radius) * grade - 4f * Math.Max(0f, 1f - d * d);
        }, biome, cells: cells, seed: seed);
        box.W.Sketch.Landmarks.Add(new LandmarkSketch { Kind = "town", X = cells * 0.5f, Y = cells * 0.5f });
        return box;
    }

    public static Sandbox Island(string? biome = "temperate-forest", float rainMm = DryRainMm, int cells = TownCells, float cellMeters = CellMeters, int rim = 4, ulong seed = 1, float seaTempC = 9f, Func<float, float, float>? land = null, IEnumerable<RegionSketch>? regions = null, bool terrainOnly = false, CaveLibrary? caves = null)
    {
        float span = cells * cellMeters;
        float Edge(float x, float z) => Math.Min(Math.Min(x, z), Math.Min(span - x, span - z)) / cellMeters;
        return Ground((x, z) =>
        {
            float e = Edge(x, z), top = land?.Invoke(x, z) ?? BaseM;
            return e < 1f ? -10f : rim <= 1 ? top : Math.Min(top, -10f + (e - 1f) / (rim - 1) * (top + 10f));
        }, biome, (x, z) => Edge(x, z) < 1f, rainMm, cells, cellMeters, seed, seaTempC, regions, terrainOnly, caves);
    }

    public static Sandbox River(float rainMm = 4e6f, string biome = "temperate-forest", int cells = Cells, ulong seed = 1, bool terrainOnly = false)
    {
        float mid = cells * CellMeters * 0.5f;
        return Ground((x, z) => BaseM * 0.25f + z * 0.02f + Math.Abs(x - mid) * 0.15f, biome, (_, z) => z < CellMeters, rainMm, cells, seed: seed, terrainOnly: terrainOnly);
    }

    public const float CliffX = 60f, FootM = 20f, PlateauM = 220f;

    public static float Hillside(float x, float z) => FootM + Math.Clamp((x - CliffX) * 2f, 0f, PlateauM - FootM);

    public static Sandbox Cave(Func<Sandbox, CaveSketch> layout, float rainMm = DryRainMm, float seaTempC = 9f, ulong seed = 1)
    {
        var lib = ContentLoader.LoadCaves(ContentLoader.FindContentRoot(AppContext.BaseDirectory));
        lib.Chance = 0f;
        var box = Island(rainMm: rainMm, seed: seed, seaTempC: seaTempC, land: Hillside, caves: lib);
        box.W.Sketch.Caves.Add(layout(box));
        return box;
    }

    public CaveNode Mouth(float z, float x = CliffX) => new() { X = x, Y = Detail.HeightAt(x / W.Config.CellMeters, z / W.Config.CellMeters) - 0.5f, Z = z, Hx = 1f, Entrance = true };

    public static CaveNode Node(CaveNode from, float x, float z, float rise, bool hall = false) => new() { X = x, Y = from.Y + rise, Z = z, Hx = 1f, Hall = hall };

    public static CaveSketch Layout(string cls, CaveNode[] nodes, int[] edges, int[]? chambers = null, bool crystal = false, bool ice = false, bool obsidian = false)
    {
        var s = new CaveSketch { Class = cls, Crystal = crystal, Ice = ice, Obsidian = obsidian };
        s.Nodes.AddRange(nodes);
        s.Edges.AddRange(edges);
        if (chambers != null) s.Chambers.AddRange(chambers);
        return s;
    }

    public static Sandbox Tunnels(bool chambers = false, bool crystal = false, bool obsidian = false, float rainMm = DryRainMm, float seaTempC = 9f) => Cave(b =>
    {
        var m = b.Mouth(180f);
        var a = Node(m, 140f, 180f, -6f);
        return Layout("branching", [m, a, Node(a, 230f, 120f, -8f), Node(a, 235f, 240f, -5f)], [0, 1, 1, 2, 1, 3], chambers ? [1, 2, 3] : null, crystal, obsidian: obsidian);
    }, rainMm, seaTempC);

    public static Sandbox Hall() => Cave(b =>
    {
        var m = b.Mouth(180f);
        var porch = Node(m, 140f, 180f, 0f);
        return Layout("hall", [m, porch, Node(porch, 190f, 180f, 0f, true)], [0, 1, 1, 2]);
    });

    public static Sandbox Sink(ulong seed) => Cave(b =>
    {
        var m = b.Mouth(180f);
        var a = Node(m, 140f, 180f, -8f);
        return Layout("branching", [m, a, Node(a, 230f, 150f, -10f)], [0, 1, 1, 2]);
    }, seed: seed);

    public static Sandbox Spring(ulong seed) => Cave(b =>
    {
        var m = b.Mouth(180f);
        var a = Node(m, 140f, 180f, 8f);
        return Layout("branching", [m, a, Node(a, 230f, 150f, 10f)], [0, 1, 1, 2]);
    }, seed: seed);
}
