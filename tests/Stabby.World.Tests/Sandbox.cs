using Stabby.Content;

namespace Stabby.World.Tests;

sealed class Sandbox
{
    public const float CellMeters = WorldConfig.GameCellMeters, SpanM = 270f, TownSpanM = 540f, BaseM = 40f, DryRainMm = 800f;
    public const int TownCells = (int)(TownSpanM / CellMeters);

    public readonly GeneratedWorld W;
    TerrainDetail? detail;
    TestWorlds.Placed? placed;

    Sandbox(GeneratedWorld w) => W = w;

    public int Size => W.Config.Size;
    public float Span => W.Config.Size * W.Config.CellMeters;
    public TerrainDetail Detail => detail ??= new TerrainDetail(W);
    public NearArrays Near => Detail.Cells;
    public TestWorlds.Placed Place => placed ??= Run();

    TestWorlds.Placed Run()
    {
        var edits = Features.Place(W, Detail, out var graphs, out var sites, out var roads, out var pass);
        return new TestWorlds.Placed { W = W, Detail = Detail, Edits = edits, Graphs = graphs, Sites = sites, Roads = roads, Field = new ObjectField(W, Detail, edits, W.Objects, sites), Seed = W.Config.Seed, Size = Size, pass = pass };
    }

    public static Sandbox Ground(Func<float, float, float> height, string? biome, Func<float, float, bool>? sea = null, float rainMm = DryRainMm, float spanM = SpanM, float cellMeters = CellMeters, ulong seed = 1, float seaTempC = 9f, IEnumerable<RegionSketch>? regions = null, bool terrainOnly = false, CaveLibrary? caves = null, ObjectLibrary? objects = null, (RockKind Kind, float X, float Z, float R)? rock = null)
    {
        int cells = (int)Math.Round(spanM / cellMeters);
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
        RockBody[]? bodies = rock is var (kind, bx, bz, br) ? [new RockBody { Kind = RockBody.Intrusion, Rock = kind, X = bx / cellMeters, Y = bz / cellMeters, X2 = bx / cellMeters, Y2 = bz / cellMeters, R = br / cellMeters, Hard = kind == RockKind.Granite ? RockMass.StockHardness : RockMass.LimestoneHardness }] : null;
        return new Sandbox(WorldGenerator.Authored(c, h, s, rainMm, TestWorlds.Biomes, TestWorlds.Materials, biome, objects ?? TestWorlds.Objects, caves ?? TestWorlds.Caves, regions, bodies));
    }

    public static Sandbox Flat(string biome = "temperate-forest", float spanM = SpanM, ulong seed = 1, float cellMeters = CellMeters) =>
        Ground((_, _) => BaseM, biome, spanM: spanM, cellMeters: cellMeters, seed: seed);

    public static Sandbox Slope(float degrees, string biome = "temperate-forest", float spanM = SpanM, ulong seed = 1)
    {
        float grade = (float)Math.Tan(degrees * Math.PI / 180);
        return Ground((x, _) => BaseM + x * grade, biome, spanM: spanM, seed: seed);
    }

    public static Sandbox Hills(float amplitudeM = 12f, float wavelengthM = 90f, string biome = "temperate-forest", float spanM = SpanM, ulong seed = 1)
    {
        float k = (float)(2 * Math.PI) / wavelengthM;
        return Ground((x, z) => BaseM + amplitudeM * (float)(Math.Sin(x * k) * Math.Cos(z * k * 0.7f)), biome, spanM: spanM, seed: seed);
    }

    public static Sandbox Pond(float radiusM = 80f, float depthM = 4f, string biome = "temperate-forest", float spanM = SpanM, ulong seed = 1, float cellMeters = CellMeters)
    {
        float mid = spanM * 0.5f;
        return Ground((x, z) =>
        {
            float d = (float)Math.Sqrt((x - mid) * (x - mid) + (z - mid) * (z - mid)) / radiusM;
            return BaseM - depthM * Math.Max(0f, 1f - d * d);
        }, biome, spanM: spanM, cellMeters: cellMeters, seed: seed);
    }

    public static Sandbox FedPond(float rainMm = 2e4f, string biome = "temperate-forest", ulong seed = 1)
    {
        const float mid = MoundSpanM * 0.5f, at = 200f, radius = 120f, depth = 10f;
        return Ground((x, z) =>
        {
            float d = MathF.Sqrt((x - mid) * (x - mid) + (z - at) * (z - at)) / radius;
            return BaseM + z * 0.002f + MathF.Abs(x - mid) * 0.15f - depth * MathF.Max(0f, 1f - d * d);
        }, biome, (_, z) => z < CellMeters, rainMm, MoundSpanM, seed: seed);
    }

    public static Sandbox Town(float degrees = 0f, string biome = "temperate-forest", float spanM = TownSpanM, ulong seed = 1, float pondAtM = TownGround.PondAtM, float pondM = TownGround.PondM, float shoreM = 0f, float turn = 0f, float cliffM = 0f, float sandM = 0f)
    {
        float grade = (float)Math.Tan(degrees * Math.PI / 180);
        Func<float, float, bool>? sea = shoreM > 0f ? (x, z) => TownGround.Sea(x, z, spanM, shoreM, turn) : null;
        var box = Ground((x, z) => sandM > 0f ? Math.Min(sandM - BaseM + TownGround.Height(x, z, spanM, grade, pondAtM, pondM, 0f, turn, cliffM), (spanM * 0.5f + shoreM - z) * TownGround.BeachGrade) : TownGround.Height(x, z, spanM, grade, pondAtM, pondM, shoreM, turn, cliffM), biome, sea, spanM: spanM, seed: seed);
        if (sandM > 0f) box.W.Rest = new SparseBytes(box.Size, CellMeters, (byte)(255f * Sediment.SandGrade));
        box.W.Sketch.Landmarks.Add(new LandmarkSketch { Kind = "town", X = box.Size * 0.5f, Y = box.Size * 0.5f });
        return box;
    }

    public static Sandbox TownSite(int tier, float degrees = 0f, float turn = 0f, ulong seed = 1, float cliffM = 0f, TownWater water = TownWater.Corner)
    {
        var t = TownGround.Tiers[tier];
        if (water != TownWater.Corner)
        {
            float grade = (float)Math.Tan(degrees * Math.PI / 180);
            var box = Ground((x, z) => TownGround.WaterHeight(water, tier, x, z, grade), "temperate-forest", (x, z) => TownGround.WaterSea(water, tier, x, z), TownGround.WaterRain(water, tier), t.SpanM, seed: seed);
            box.W.Sketch.Landmarks.Add(new LandmarkSketch { Kind = "town", X = box.Size * 0.5f, Y = box.Size * 0.5f });
            return box;
        }
        return Town(degrees, spanM: t.SpanM, seed: seed, pondAtM: t.PondAtM, pondM: t.PondM, shoreM: t.ShoreM, turn: turn, cliffM: cliffM);
    }

    public static Sandbox Stairs(ulong seed = 1)
    {
        const float midX = 180f, midZ = 135f, top = 20f, across = 0.12f, along = 0.3f, crest = 11.25f, foot = 45f, dam = 3f, half = 0.5f * CellMeters;
        var objects = ContentLoader.LoadObjects(ContentLoader.FindContentRoot(AppContext.BaseDirectory), TestWorlds.Biomes.Select(b => b.Id).ToList());
        var box = Ground((x, z) => BaseM + (x + z < foot ? dam : Math.Max(0f, top + across * (x - half - midX) - along * Math.Clamp(Math.Abs(z - half - midZ) - crest, 0f, foot - crest))),
            "temperate-forest", spanM: SpanM, seed: seed, objects: objects);
        box.W.Sketch.Landmarks.Add(new LandmarkSketch { Kind = "town", X = midX / CellMeters, Y = midZ / CellMeters });
        return box;
    }

    public static Sandbox Ridge(ulong seed = 1, float cellMeters = CellMeters)
    {
        const float mid = RidgeSpanM * 0.5f, rise = 50f, top = 10f, foot = 60f, side = 500f, pond = 90f, radius = 80f, depth = 4f, off = 240f;
        var caves = ContentLoader.LoadCaves(ContentLoader.FindContentRoot(AppContext.BaseDirectory));
        caves.Chance = 0f;
        var box = Ground((x, z) =>
        {
            float px = MathF.Min(x, RidgeSpanM - x) - pond, pz = z - (mid - off), d = (px * px + pz * pz) / (radius * radius);
            return BaseM + rise * (1f - Grid.Smoothstep(top, foot, MathF.Abs(x - mid))) - depth * MathF.Max(0f, 1f - d);
        }, "temperate-forest", (x, z) => z < Math.Max(CellMeters, cellMeters) && MathF.Min(x, RidgeSpanM - x) < Math.Max(CellMeters, cellMeters), spanM: RidgeSpanM, cellMeters: cellMeters, seed: seed, caves: caves);
        foreach (float x in new[] { side, RidgeSpanM - side }) box.W.Sketch.Landmarks.Add(new LandmarkSketch { Kind = "town", X = x / cellMeters, Y = mid / cellMeters });
        return box;
    }

    public static Sandbox Crossing(ulong seed = 1)
    {
        const float mid = RidgeSpanM * 0.5f, fall = 0.02f, bank = 0.04f, side = 450f, rain = 1.2e4f;
        var box = Ground((x, z) => BaseM * 0.25f + z * fall + MathF.Abs(x - mid) * bank, "temperate-forest", (_, z) => z < CellMeters, rain, RidgeSpanM, seed: seed);
        foreach (float x in new[] { side, RidgeSpanM - side }) box.W.Sketch.Landmarks.Add(new LandmarkSketch { Kind = "town", X = x / CellMeters, Y = mid / CellMeters });
        return box;
    }

    public const float RidgeSpanM = 1800f, BasinSpanM = 720f, MoundSpanM = 1440f, VentSpanM = 2880f;

    public static Sandbox Basin(ulong seed = 1, string biome = "temperate-forest")
    {
        const float mid = BasinSpanM * 0.5f, half = 200f, depth = 4f, bank = 0.15f, shelf = 1f, outlet = 17f;
        return Ground((x, z) =>
        {
            float h = BaseM + Math.Clamp((Math.Max(Math.Abs(x - mid), Math.Abs(z - mid)) - half) * bank, -depth, shelf);
            return x < mid && Math.Abs(z - mid) < outlet ? Math.Min(h, BaseM) : h;
        }, biome, (x, z) => x < CellMeters && z > mid && z < mid + CellMeters, spanM: BasinSpanM, seed: seed);
    }

    public static CaveLibrary EveryCave(string? caveClass = null)
    {
        var lib = ContentLoader.LoadCaves(ContentLoader.FindContentRoot(AppContext.BaseDirectory));
        lib.Chance = 1f;
        foreach (var c in lib.Classes) c.Weight = caveClass == null || c.Id == caveClass ? 1f : 0f;
        return lib;
    }

    const float PitchM = 360f;

    static float Off(float v, float pitch = PitchM) => v - pitch * (MathF.Floor(v / pitch) + 0.5f);

    static float Mound(float x, float z) => 160f * (1f - Grid.Smoothstep(60f, 175f, MathF.Sqrt(x * x + z * z)));

    public static Sandbox Mounds(string? caveClass = null, ulong seed = 1, string biome = "temperate-forest", float rainMm = 2500f, float seaTempC = 9f, float obsidianChance = 0f, float cellMeters = CellMeters)
    {
        var lib = EveryCave(caveClass);
        if (obsidianChance > 0f) lib.ObsidianChance = obsidianChance;
        return Ground((x, z) => BaseM + Mound(Off(x), Off(z)), biome, rainMm: rainMm, spanM: MoundSpanM, cellMeters: cellMeters, seed: seed, seaTempC: seaTempC, caves: lib);
    }

    public static Sandbox Inlet(ulong seed, float cellMeters)
    {
        const float sea = 200f, valley = 180f, ridge = 300f, mound = 540f;
        return Island("shrubland", 3500f, BasinSpanM, cellMeters, 17f, seed, land: (x, z) =>
            BaseM + 0.02f * MathF.Max(0f, x - sea) + 0.1f * MathF.Min(MathF.Abs(z - valley), valley) + Mound(x - mound, z - mound)
            + 60f * (1f - Grid.Smoothstep(10f, 60f, MathF.Abs(x - ridge))) * Grid.Smoothstep(380f, 430f, z), caves: EveryCave(), seaM: sea);
    }

    public static Sandbox Uplands(ulong seed, float cellMeters)
    {
        const float row = 3f * PitchM, mid = 0.5f * PitchM;
        return Island("shrubland", 3500f, MoundSpanM, cellMeters, 17f, seed, land: (x, z) =>
        {
            float across = Off(x, 2f * PitchM);
            return BaseM + 0.02f * x + 0.1f * MathF.Abs(Off(z)) + (z < row ? 0f : Mound(across + mid, Off(z)) + 50f * (1f - Grid.Smoothstep(60f, 110f, MathF.Abs(across - mid))));
        }, caves: EveryCave());
    }

    public static Sandbox Vents(ulong seed = 1, string biome = "steppe")
    {
        var box = Hills(10f, 700f, biome, VentSpanM, seed);
        box.W.Sketch.Hotspots.Add(new HotspotSketch { Kind = 2, X = box.Size * 0.5f, Y = box.Size * 0.5f, Radius = 100f / CellMeters });
        return box;
    }

    public static Sandbox Island(string? biome = "temperate-forest", float rainMm = DryRainMm, float spanM = TownSpanM, float cellMeters = CellMeters, float rimM = 45f, ulong seed = 1, float seaTempC = 9f, Func<float, float, float>? land = null, IEnumerable<RegionSketch>? regions = null, bool terrainOnly = false, CaveLibrary? caves = null, float seaM = 0f, (RockKind Kind, float X, float Z, float R)? rock = null)
    {
        float Edge(float x, float z) => Math.Min(Math.Min(x - seaM, z), Math.Min(spanM - x, spanM - z));
        return Ground((x, z) =>
        {
            float e = Edge(x, z), top = land?.Invoke(x, z) ?? BaseM;
            return e < cellMeters ? -10f : rimM <= cellMeters ? top : Math.Min(top, -10f + (e - cellMeters) / (rimM - cellMeters) * (top + 10f));
        }, biome, (x, z) => Edge(x, z) < cellMeters, rainMm, spanM, cellMeters, seed, seaTempC, regions, terrainOnly, caves, rock: rock);
    }

    public static Sandbox River(float rainMm = 4e6f, string biome = "temperate-forest", float spanM = SpanM, ulong seed = 1, bool terrainOnly = true, float cellMeters = CellMeters)
    {
        float mid = spanM * 0.5f;
        return Ground((x, z) => BaseM * 0.25f + z * 0.02f + Math.Abs(x - mid) * 0.15f, biome, (_, z) => z < Math.Max(CellMeters, cellMeters), rainMm, spanM, cellMeters, seed, terrainOnly: terrainOnly);
    }

    public const float ScarpSpanM = 1440f;

    public static Sandbox Scarps(ulong seed = 1, float cellMeters = CellMeters)
    {
        float Bench(float x, float z)
        {
            float y = 24f;
            for (int k = 0; k < 4; k++)
            {
                float rim = 240f + 280f * k + 40f * (float)Math.Sin(z / (55f + 17f * k) + k) + 16f * (float)Math.Sin(z / 23f + 2f * k);
                y += (20f + 14f * k) * Math.Clamp((x - rim) / 18f, 0f, 1f);
            }
            return y;
        }
        return Island(rainMm: DryRainMm, spanM: ScarpSpanM, cellMeters: cellMeters, seed: seed, land: Bench, biome: "steppe", rock: (RockKind.Granite, 0.25f * ScarpSpanM, 0.2f * ScarpSpanM, 0.22f * ScarpSpanM));
    }

    public const float CliffX = 60f, FootM = 20f, PlateauM = 220f;

    public static float Hillside(float x, float z) => FootM + Math.Clamp((x - CliffX) * 2f, 0f, PlateauM - FootM);

    public static Sandbox Cave(Func<Sandbox, CaveSketch> layout, float rainMm = DryRainMm, float seaTempC = 9f, ulong seed = 1, (RockKind Kind, float X, float Z, float R)? rock = null)
    {
        var lib = ContentLoader.LoadCaves(ContentLoader.FindContentRoot(AppContext.BaseDirectory));
        lib.Chance = 0f;
        var box = Island(rainMm: rainMm, seed: seed, seaTempC: seaTempC, land: Hillside, caves: lib, rock: rock);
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

    public static Sandbox Tunnels(bool chambers = false, bool crystal = false, bool obsidian = false, float rainMm = DryRainMm, float seaTempC = 9f, (RockKind Kind, float X, float Z, float R)? rock = null) => Cave(b =>
    {
        var m = b.Mouth(180f);
        var a = Node(m, 140f, 180f, -6f);
        return Layout("branching", [m, a, Node(a, 230f, 120f, -8f), Node(a, 235f, 240f, -5f)], [0, 1, 1, 2, 1, 3], chambers ? [1, 2, 3] : null, crystal, obsidian: obsidian);
    }, rainMm, seaTempC, rock: rock);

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
