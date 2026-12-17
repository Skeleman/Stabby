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

    public static Sandbox Ground(Func<float, float, float> height, string? biome, Func<float, float, bool>? sea = null, float rainMm = DryRainMm, int cells = Cells, float cellMeters = CellMeters, ulong seed = 1, float seaTempC = 9f)
    {
        var c = new WorldConfig { Seed = seed, Size = cells, CellMeters = cellMeters, SeaLevelTempC = seaTempC };
        var h = new float[cells * cells];
        var s = new bool[cells * cells];
        for (int z = 0; z < cells; z++)
            for (int x = 0; x < cells; x++)
            {
                float px = (x + 0.5f) * cellMeters, pz = (z + 0.5f) * cellMeters;
                h[z * cells + x] = height(px, pz);
                s[z * cells + x] = sea != null ? sea(px, pz) : x == 0 && z == 0;
            }
        return new Sandbox(WorldGenerator.Authored(c, h, s, rainMm, TestWorlds.Biomes, TestWorlds.Materials, biome, TestWorlds.Objects, TestWorlds.Caves));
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

    public static Sandbox Island(string? biome = "temperate-forest", float rainMm = DryRainMm, int cells = TownCells, float cellMeters = CellMeters, int rim = 4, ulong seed = 1, float seaTempC = 9f, Func<float, float, float>? land = null)
    {
        float span = cells * cellMeters;
        float Edge(float x, float z) => Math.Min(Math.Min(x, z), Math.Min(span - x, span - z)) / cellMeters;
        return Ground((x, z) =>
        {
            float e = Edge(x, z), top = land?.Invoke(x, z) ?? BaseM;
            return e < 1f ? -10f : rim <= 1 ? top : Math.Min(top, -10f + (e - 1f) / (rim - 1) * (top + 10f));
        }, biome, (x, z) => Edge(x, z) < 1f, rainMm, cells, cellMeters, seed, seaTempC);
    }

    public static Sandbox River(float rainMm = 4e6f, string biome = "temperate-forest", int cells = Cells, ulong seed = 1)
    {
        float mid = cells * CellMeters * 0.5f;
        return Ground((x, z) => BaseM * 0.25f + z * 0.02f + Math.Abs(x - mid) * 0.15f, biome, (_, z) => z < CellMeters, rainMm, cells, seed: seed);
    }
}
