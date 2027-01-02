using System.Reflection;
using Stabby.Content;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Terrain")]
[Trait("Area", "Water")]
[Trait("Area", "Rock")]
[Trait("Area", "Materials")]
public class WorldTests
{
    static readonly List<BiomeDef> Biomes = ContentLoader.LoadBiomes(ContentLoader.FindContentRoot(AppContext.BaseDirectory));
    static readonly MaterialLibrary Materials = ContentLoader.LoadMaterials(ContentLoader.FindContentRoot(AppContext.BaseDirectory));
    static readonly ObjectLibrary Objects = ContentLoader.LoadObjects(ContentLoader.FindContentRoot(AppContext.BaseDirectory), Biomes.Select(b => b.Id).ToList());

    static WorldConfig Cfg(ulong seed, int size = 256) =>
        new WorldConfig { Seed = seed, Size = size, CellMeters = WorldConfig.CellMetersFor(size) };

    [Fact]
    public void DryHillsGrowRimLipsOverhangsAndCaves()
    {
        foreach (var (what, has) in new (string, Func<FeatureEdit, bool>)[]
        {
            ("added rock", e => e.Kind == FeatureEdit.Add), ("a rim lip", e => e.Shape == FeatureEdit.Lip), ("an overhang", e => e.Shape == FeatureEdit.Overhang),
            ("a cave", e => e.Shape == FeatureEdit.Cave), ("a cave room", e => e.Shape == FeatureEdit.CaveRoom),
        })
            Mini.DryHills.Natural(what, p => p.Edits.Any(has));
    }

    static (int Windward, int Lee, double WindMm, double LeeMm) RainShadow(GeneratedWorld w)
    {
        int n = w.Config.Size, nw = 0, nl = 0;
        double wind = 0, lee = 0;
        for (int y = 1; y < n - 1; y++)
            for (int x = 1; x < n - 1; x++)
            {
                int i = y * n + x;
                if (w.Sea[i] || w.Height[i] < 200) continue;
                float rise = w.Height[i + 1] - w.Height[i - 1];
                if (rise > 20) { wind += w.Climate.PrecipitationMm[i]; nw++; }
                else if (rise < -20) { lee += w.Climate.PrecipitationMm[i]; nl++; }
            }
        return (nw, nl, wind / Math.Max(1, nw), lee / Math.Max(1, nl));
    }

    static (float DeepM, float AreaM2) BarredValley(float seaTempC)
    {
        const int n = 48, mid = n / 2, shore = 4, bar = 20;
        var c = new WorldConfig { Size = n, CellMeters = Mini.Cold.CellMeters, SeaLevelTempC = seaTempC, ErosionSteps = 1, TimeStepYears = 1f };
        var sea = new bool[n * n];
        var h = new float[n * n];
        for (int i = 0; i < h.Length; i++)
        {
            int x = i % n, side = Math.Max(0, Math.Abs(i / n - mid) - 2);
            sea[i] = x < shore;
            h[i] = sea[i] ? -2f : 2f + 20f * Math.Min(x - shore, 10) + 0.01f * c.CellMeters * (x - shore) + 0.3f * c.CellMeters * side;
        }
        var bodies = new List<RockBody>
        {
            new() { Kind = RockBody.Basin, Rock = RockKind.Shale, X = bar + 5, Y = mid, X2 = bar + 5, Y2 = mid, R = 5, Hard = RockMass.BasinHardness },
            new() { Kind = RockBody.Dike, Rock = RockKind.Basalt, X = bar - 1, Y = mid - 8, X2 = bar - 1, Y2 = mid + 8, R = 1.5f, Hard = RockMass.DikeHardness },
        };
        var s = new WorldSketch { Size = n, Land = sea.Select(w => !w).ToArray(), Uplift = new float[n * n], Landmark = new bool[n * n], Plateau = Enumerable.Repeat(1f, n * n).ToArray() };
        var rock = new RockMass(c, 1, bodies, Materials, Enumerable.Repeat(1f, n * n).ToArray());
        Erosion.Run(c, s, Materials, bodies, rock, sea, h, (rc, rh, _) => ClimateField.Uniform(rc, rh, 800f), new Sediment(n * n));
        var level = Drainage.Fill(h, sea, n, 0);
        var wet = Enumerable.Range(0, n * n).Where(i => !sea[i] && i % n > bar && i % n < bar + 12 && level[i] - h[i] > 1e-4f).ToList();
        return (wet.Select(i => level[i] - h[i]).DefaultIfEmpty().Max(), wet.Count * c.CellMeters * c.CellMeters);
    }

    static (MoraineSketch Moraine, List<string> Errors) KettlesAfterErosion()
    {
        const int n = 40, mid = n / 2;
        var c = new WorldConfig { Size = n, CellMeters = 45f };
        var sea = Enumerable.Range(0, n * n).Select(i => i / n < 2).ToArray();
        var h = sea.Select((w, i) => w ? -2f : 20f + 0.1f * (i / n)).ToArray();
        var soil = new Sediment(n * n);
        var till = new float[n * n];
        var m = new MoraineSketch { X = mid * c.CellMeters, Z = 34 * c.CellMeters, Fz = 1f, R = 20f, L = 20f, H = 5f, W = 45f };
        foreach (var (x, silt, drain) in new[] { (8, 0f, true), (20, 5f, false), (32, 0f, false) })
        {
            m.Kettles.AddRange(new[] { x * c.CellMeters, mid * c.CellMeters, 3f * c.CellMeters, 5f });
            for (int i = 0; i < h.Length; i++)
            {
                int dx = i % n - x, dy = i / n - mid;
                if (dx * dx + dy * dy < 9) { h[i] += silt - 5f; soil.Depth[i] += silt; }
                else if (drain && dx == 0 && dy < 0 && !sea[i]) h[i] = 10f + 0.1f * (i / n);
            }
        }
        var s = new WorldSketch { Size = n, Landmark = new bool[n * n] };
        s.Moraines.Add(m);
        Assert.Equal(1, Fallbacks.Measure(() => Glacial.Silt(c, s, sea, h, soil, till))[Fallbacks.KettlesSilted]);
        var e = new List<string>();
        WorldChecks.CheckGlacial(new GeneratedWorld { Config = c, Sketch = s, Sea = CellBits.Of(sea), Height = h, Water = Hydrology.Dry(n) }, e);
        return (m, e);
    }

    static int KettlesPlaced(float fed)
    {
        const int n = 80;
        var c = new WorldConfig { Size = n, CellMeters = 45f };
        var m = new MoraineSketch { X = 1800f, Z = 1800f, Fz = 1f, R = 900f, L = 900f, H = 8f, W = 60f };
        Glacial.Kettles(c, new bool[n * n], Enumerable.Repeat(20f, n * n).ToArray(), Enumerable.Repeat(fed, n * n).ToArray(), m, Enumerable.Range(0, 200).Select(i => i * 0.37f % 1f).ToArray(), 0);
        return m.Kettles.Count / 4;
    }

    [Fact]
    public void MiniTerrainRaisesMorainesDeltasAndRainShadows()
    {
        int moraines = 0, kettles = 0, wet = 0, deltas = 0, channels = 0;
        long silted = 0;
        var errors = new List<string>();
        var cold = Mini.Cold.Ground("a moraine", g => g.Sketch.Moraines.Count > 0);
        var coast = Mini.Coast.Ground("a delta with an islet", g => g.Water.Deltas.Any(d => d.Heads.Count > 0));
        var peaks = Mini.Isle.Ground("windward and lee slopes", g => RainShadow(g) is { Windward: > 100, Lee: > 100 });
        foreach (var (mini, w) in new[] { (Mini.Cold, cold), (Mini.Coast, coast), (Mini.Isle, peaks) })
        {
            if (w.Sketch.Moraines.Any(m => m.Kettles.Count == 0)) silted += Fallbacks.Measure(() => mini.Fresh(w.Config.Seed))[Fallbacks.KettlesSilted];
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            foreach (var m in w.Sketch.Moraines)
            {
                moraines++;
                for (int k = 0; k < m.Kettles.Count; k += 4)
                {
                    kettles++;
                    if (w.Water.Lake((int)Math.Round(m.Kettles[k + 1] / cm) * n + (int)Math.Round(m.Kettles[k] / cm)) >= 0) wet++;
                }
            }
            var e = new List<string>();
            WorldChecks.CheckDeltas(w, e);
            foreach (var v in e) errors.Add($"{mini.Name}: {v}");
            foreach (var d in w.Water.Deltas) { deltas++; channels += d.Heads.Count + 1; }
        }
        Assert.True(moraines >= 1 && kettles >= 1 && kettles + silted >= moraines && wet == kettles, $"{moraines} moraines, {kettles} kettles, {wet} holding water, {silted} silted");
        Assert.True(KettlesPlaced(45f * 45f) >= 1);
        Assert.Equal(0, KettlesPlaced(30f * Glacial.MaxKettleM * Glacial.MaxKettleM));
        var (listed, dry) = KettlesAfterErosion();
        Assert.Equal(new[] { 8 * 45f, 32 * 45f }, listed.Kettles.Where((_, k) => k % 4 == 0));
        Assert.Contains("kettle at 360,900 ", Assert.Single(dry));
        var (iced, warm) = (BarredValley(Mini.Cold.Ground(1).Config.SeaLevelTempC), BarredValley(25f));
        Assert.True(iced.DeepM > new WorldConfig().LakeMinDepth && iced.AreaM2 > new WorldConfig().LakeMinAreaM2 && warm.DeepM < 0.1f, $"behind the bar the iced valley holds {iced}, the warm one {warm}");
        Assert.Empty(errors);
        Assert.True(deltas >= 1 && channels >= 2 * deltas, $"{deltas} deltas with {channels} distributaries");
        var rain = RainShadow(peaks);
        Assert.True(rain.WindMm > 1.1 * rain.LeeMm, $"windward {rain.WindMm:F0} mm vs leeward {rain.LeeMm:F0} mm");

        var broken = Mini.Coast.Fresh(coast.Config.Seed);
        var hy = broken.Water;
        string before = string.Join(";", hy.Deltas.ConvertAll(d => d.Apex + ":" + string.Join(",", d.Heads) + "/" + string.Join(",", d.Branches)));
        WorldChunks.Relink(broken);
        Assert.Equal(before, string.Join(";", hy.Deltas.ConvertAll(d => d.Apex + ":" + string.Join(",", d.Heads) + "/" + string.Join(",", d.Branches))));
        int cell = hy.Deltas.First(d => d.Heads.Count > 0).Heads[0];
        broken.Height[cell] = broken.Surface(cell) + 2;
        var found = new List<string>();
        WorldChecks.CheckDeltas(broken, found);
        Assert.Contains(found, v => v.Contains("islet crosses"));
        Assert.DoesNotContain(found, v => v.Contains("above the plain"));
        for (int i = 0; i < broken.Height.Length; i++)
            if (!hy.River(i) && !broken.Sea[i]) broken.Height[i] -= 12;
        found.Clear();
        WorldChecks.CheckDeltas(broken, found);
        Assert.Contains(found, v => v.Contains("above the plain"));
    }

    [Fact]
    public void SplitFallsKeepOrderedLipRunsInsideTheirSheet()
    {
        var w = Mini.Isle.Ground("a fall with four or more lip runs", g => g.Water.Rivers.Any(s => s.Falls.Any(f => Hydrology.LipRuns(f).Count >= 4)));
        var e = new List<string>();
        int split = 0;
        RiverFall bent = default;
        RiverSegment bentRiver = null!;
        foreach (var s in w.Water.Rivers)
            foreach (var f in s.Falls)
            {
                WorldChecks.CheckFallRuns(s, f, e);
                if (Hydrology.LipRuns(f).Count < 4) continue;
                split++;
                bent = f;
                bentRiver = s;
            }
        Assert.True(split > 0, "the pinned world has no split falls");
        Assert.Empty(e);
        var p = (float[])bent.LipPts!.Clone();
        for (int k = 0; k < p.Length / 2; k += 2)
        {
            int j = p.Length - 2 - k;
            (p[k], p[j]) = (p[j], p[k]);
            (p[k + 1], p[j + 1]) = (p[j + 1], p[k + 1]);
        }
        bent.LipPts = p;
        Assert.True(WorldChecks.CheckFallRuns(bentRiver, bent, e), "reversed lip passed the run check");
    }

    [Fact]
    public void FallPoolsReachTheLipAboveAndEndWithTheirStep()
    {
        var up = new RiverFall { LipX = 0, LipZ = 0, DirX = 0, DirZ = 1, PoolRadius = 15, PoolCentre = 12 };
        var near = up;
        near.LipZ = 9;
        var far = up;
        far.LipZ = 80;
        var small = up;
        small.LipZ = 30;
        small.PoolRadius = 2;
        small.PoolCentre = 1;
        Assert.True(Hydrology.Overlaps(near, up));
        Assert.False(Hydrology.Overlaps(far, up));
        Assert.True(Hydrology.Overlaps(small, up));
        Assert.True(Hydrology.Overlaps(up, small));

        const int knots = 14, last = 6;
        float[] Of(Func<int, float> v) => Enumerable.Range(0, knots).Select(v).ToArray();
        var level = Of(_ => 30f);
        for (int k = 1; k < knots; k++) level[k] = level[k - 1] - 22f * (NearField.StepGradient + 0.001f * (last + 0.7f - k));
        var line = new RiverLine { X = Of(_ => 0f), Z = Of(k => 22f * k), S = level, W = Of(k => k <= last ? 2f : 9f), D = Of(_ => 1f), Falls = [], Lip = [] };
        var rng = Rng.Stream(1, "river-steps");
        NearField.Steps(line, 90f, Enumerable.Range(0, knots).Select(k => k < last).ToArray(), ref rng);
        Assert.Equal([last], Enumerable.Range(1, knots - 1).Where(k => NearField.StepFall(line, k, out _, out _, out _, out _, out _)));
    }

    [Fact]
    public void SketchMatchesItsSchema()
    {
        var c = Cfg(9);
        var json = System.Text.Json.Nodes.JsonNode.Parse(SketchFile.Write(WorldSketch.Generate(c), c))!.AsObject();
        var root = ContentLoader.FindContentRoot(AppContext.BaseDirectory);
        var schema = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(root, "schemas", "sketch.schema.json")))!.AsObject();
        Assert.Equal(SketchFile.SchemaVersion, (int)schema["properties"]!["schemaVersion"]!["const"]!);
        var props = schema["properties"]!.AsObject().Select(p => p.Key).OrderBy(k => k).ToList();
        var required = schema["required"]!.AsArray().Select(r => (string)r!).OrderBy(k => k).ToList();
        Assert.Equal(props, json.Select(p => p.Key).OrderBy(k => k).ToList());
        Assert.Equal(props, required);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("not json")]
    [InlineData("{\"schemaVersion\":1,\"size\":64,\"cellMeters\":90}")]
    [InlineData("{\"schemaVersion\":5,\"size\":64,\"cellMeters\":90,\"bogus\":1}")]
    [InlineData("{\"schemaVersion\":5,\"size\":64,\"cellMeters\":90,\"ranges\":[{\"x\":[1],\"y\":[1],\"width\":2,\"strength\":1}]}")]
    [InlineData("{\"schemaVersion\":5,\"size\":64,\"cellMeters\":90,\"shores\":[{\"kind\":\"lava\",\"x\":1,\"y\":1,\"radius\":2}]}")]
    public void MalformedSketchIsRejected(string json)
    {
        var e = Record.Exception(() => SketchFile.Read(json, Cfg(1, 64)));
        Assert.True(e is InvalidDataException || e is System.Text.Json.JsonException, e?.GetType().Name ?? "accepted");
    }

    [Fact]
    public void AuthoredEditsAreHonoured()
    {
        int mid = Sandbox.TownCells / 2;
        var box = Sandbox.Island(regions: [new RegionSketch { Biome = "desert", X = mid, Y = mid, Radius = mid * 0.5f }]);
        box.W.Sketch.Landmarks.Add(new LandmarkSketch { Kind = "town", X = mid * 1.3f, Y = mid });
        Assert.Equal("", string.Join("; ", WorldChecks.Run(box.W)));
        int centre = mid * box.Size + mid;
        if (!box.W.Sea[centre] && box.W.Water.Lake(centre) < 0) Assert.Equal("desert", box.W.BiomeIds[box.W.Biome[centre]]);
        Assert.Single(box.Place.Field.Towns);
    }

    [Fact]
    public void TerrainStageSkipsClimateAndBiomes()
    {
        const float span = Sandbox.SpanM; float mid = span * 0.45f;
        static float Edge(float x, float z, float span) => Math.Min(Math.Min(x, z), Math.Min(span - x, span - z));
        var w = Sandbox.Ground((x, z) => Edge(x, z, span) < Sandbox.CellMeters ? -10f : Sandbox.BaseM * 0.25f + z * 0.02f + Math.Abs(x - mid) * 0.15f, null, (x, z) => Edge(x, z, span) < Sandbox.CellMeters, 2e4f, terrainOnly: true).W;
        Assert.Null(w.Biome);
        Assert.Equal("", string.Join("; ", WorldChecks.Run(w)));
        Assert.True(w.Water.Rivers.Count > 0);
    }

    [Fact]
    public void BiomeContentMatchesSchema()
    {
        var root = ContentLoader.FindContentRoot(AppContext.BaseDirectory);
        using var schema = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "schemas", "biomes.schema.json")));
        using var data = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "biomes.json")));
        var item = schema.RootElement.GetProperty("properties").GetProperty("biomes").GetProperty("items");
        var required = item.GetProperty("required").EnumerateArray().Select(e => e.GetString()!).ToList();
        var allowed = item.GetProperty("properties").EnumerateObject().Select(p => p.Name).ToHashSet();
        foreach (var b in data.RootElement.GetProperty("biomes").EnumerateArray())
        {
            var names = b.EnumerateObject().Select(p => p.Name).ToList();
            Assert.Empty(required.Except(names));
            Assert.Empty(names.Except(allowed));
        }
    }

    [Fact]
    public void WorldsHaveRiversLakesAndMountains()
    {
        var w = Mini.Main.Ground(1);
        Assert.True(w.Water.Rivers.Count > 10, $"{w.Water.Rivers.Count} river reaches");
        Assert.True(w.Height.Max() > 300, $"peak {w.Height.Max()} m");
        MergedChecks.Step("LowShoresHoldSandAndCliffsDoNot", () => LowShoresHoldSandAndCliffsDoNot(w));
        MergedChecks.Step("TurfOnAWashedShoreIsCaught", () => TurfOnAWashedShoreIsCaught(w));
        MergedChecks.Step("WaterTilesHoldEveryLevelAndBeach", () => WaterTilesHoldEveryLevelAndBeach(w));
        MergedChecks.Step("ABankTakesTheLevelOfTheNearestRiverPoint", () => ABankTakesTheLevelOfTheNearestRiverPoint(w));
        foreach (var (grade, grows) in new[] { (0f, false), (Sediment.GravelGrade, false), (Sediment.SandGrade, false), (1f, true) })
            MergedChecks.Step($"PlantsKeepOffWashedShoresAndGrowOnSilt at grade {grade}", () => PlantsKeepOffWashedShoresAndGrowOnSilt(grade, grows));
    }

    static void LowShoresHoldSandAndCliffsDoNot(GeneratedWorld w)
    {
        var beach = WaterQuery.BeachGrid(w);
        int n = w.Config.Size, low = 0, sand = 0;
        for (int i = n; i < n * n - n; i++)
        {
            if (w.Sea[i] || !Enumerable.Range(0, 8).Any(d => w.Sea[i + Grid.DY[d] * n + Grid.DX[d]])) continue;
            if (w.Height[i] <= Erosion.MinLandHeight + 2) { low++; if (beach[i] > 0.5f) sand++; }
            if (w.Height[i] >= 30) Assert.True(beach[i] <= 0.5f, $"cliff cell {i % n},{i / n} holds sand");
        }
        Assert.True(2 * sand >= low, $"{sand} of {low} low shore cells hold sand");
    }

    static void ABankTakesTheLevelOfTheNearestRiverPoint(GeneratedWorld w)
    {
        int n = w.Config.Size, steep = 0;
        var level = WaterQuery.LevelGrid(w);
        var points = w.Water.Rivers.SelectMany(r => Enumerable.Range(0, r.Cells.Count).Select(k => (X: r.X[k], Y: r.Y[k], Stage: Hydrology.Stage(w.Config, r, k) + WaterQuery.RiverLift))).ToArray();
        for (int p = 0; p < points.Length; p += 8)
        {
            int x = Math.Clamp((int)Math.Round(points[p].X), 0, n - 1), y = Math.Clamp((int)Math.Round(points[p].Y), 0, n - 1);
            float Away((float X, float Y, float Stage) q) => (x - q.X) * (x - q.X) + (y - q.Y) * (y - q.Y);
            float near = points.Min(Away), still = Math.Max(0, WaterQuery.LakeHeight(w, x, y));
            var at = points.Where(q => Away(q) == near).Select(q => Math.Max(still, q.Stage)).ToArray();
            Assert.True(at.Contains(level[y * n + x]), $"cell {x},{y} has level {level[y * n + x]} beside water at {string.Join(" ", at)}");
            if (points.Any(q => Away(q) <= 2 && q.Stage > at.Max() + 0.3f)) steep++;
        }
        Assert.True(steep > 0, "no river falls 0.3 m within a cell");
    }

    static void WaterTilesHoldEveryLevelAndBeach(GeneratedWorld w)
    {
        int n = w.Config.Size;
        float[] level = WaterQuery.LevelGrid(w), beach = WaterQuery.BeachGrid(w);
        var (water, levels) = TilesHold(w, level, beach);
        var (shore, sand) = TilesHold(w, new float[level.Length], beach);
        var stored = new TileAtlas(n, w.Config.CellMeters, water.Table);
        Assert.Equal((water.Per, water.Side, water.Held), (stored.Per, stored.Side, stored.Held));
        var from = ViewBake.Beach(stored, levels.SelectMany(l => new[] { l.Level, l.Beach }).ToArray(), out var held);
        Assert.Equal(shore.Table, from.Table);
        Assert.Equal(sand.Select(l => l.Beach), held);
        Assert.Throws<FormatException>(() => new TileAtlas(n, w.Config.CellMeters, new float[water.Table.Length + 1]));
    }

    static (TileAtlas Tiles, (float Level, float Beach)[] Atlas) TilesHold(GeneratedWorld w, float[] level, float[] beach)
    {
        int n = w.Config.Size;
        var tiles = new TileAtlas(n, w.Config.CellMeters, i => WaterQuery.ShoreTile(level[i], beach[i]));
        var atlas = new (float Level, float Beach)[tiles.Side * tiles.Side];
        tiles.Fill((at, i) => atlas[at] = (level[i], beach[i]));
        int t = tiles.Tile, constant = 0;
        for (int q = 0; q < tiles.Table.Length; q++)
        {
            float k = tiles.Table[q];
            if (k < 0.5f) constant++;
            for (int j = 0; j <= t; j++)
                for (int i = 0; i <= t; i++)
                {
                    int cell = Math.Min(q / tiles.Across * t + j, n - 1) * n + Math.Min(q % tiles.Across * t + i, n - 1), s = (int)k - 1;
                    var held = k < 0.5f ? (0, -k) : atlas[(s / tiles.Per * (t + 1) + j) * tiles.Side + s % tiles.Per * (t + 1) + i];
                    Assert.True(held == (level[cell], beach[cell]), $"cell {cell % n},{cell / n} holds {held}, not {(level[cell], beach[cell])}");
                }
        }
        Assert.True(constant > 0 && tiles.Held > 0, $"{constant} constant tiles, {tiles.Held} held");
        return (tiles, atlas);
    }

    static void TurfOnAWashedShoreIsCaught(GeneratedWorld w)
    {
        var table = w.Materials.GroundTable();
        int n = w.Config.Size, turf = table.IndexOf(w.Materials.Find("herb-floor"));
        var e = new List<string>();
        WorldChecks.CheckShoreGround(w, w.Ground, e);
        Assert.Empty(e);
        var ground = w.Ground.Dense();
        for (int i = 0; i < ground.Length; i++) if (!w.Sea[i] && WaterQuery.Wash(w, i % n, i / n, w.Height[i]) > 0.5f) ground[i] = (byte)turf;
        WorldChecks.CheckShoreGround(w, SparseBytes.Of(ground, n, w.Config.CellMeters), e);
        Assert.Single(e);
        e.Clear();
        WorldChecks.CheckBedGround(w, w.Ground, e);
        Assert.Empty(e);
        var level = WaterQuery.LevelGrid(w);
        for (int i = 0; i < ground.Length; i++) if (level[i] > 0) ground[i] = (byte)turf;
        WorldChecks.CheckBedGround(w, SparseBytes.Of(ground, n, w.Config.CellMeters), e);
        Assert.Single(e);
    }

    static void PlantsKeepOffWashedShoresAndGrowOnSilt(float grade, bool grows)
    {
        Assert.Equal(grows, WaterQuery.Wash(1.2f, WaterQuery.BeachNearM, grade) <= 0.5f);
        Assert.True(WaterQuery.Wash(3.2f, WaterQuery.BeachNearM, grade) <= 0.5f);
        Assert.Equal(0, WaterQuery.Wash(1.2f, WaterQuery.BeachFarM, grade));
    }

    [Fact]
    public void ConditionalBiomesFollowTheirConditions()
    {
        float mid = 24 * 30f;
        var w = Sandbox.Island(null, 2000f, spanM: 1440f, cellMeters: 30f, rimM: 0f, seaTempC: 26f, land: (x, z) => 3f + Math.Max(0f, 1600f - 4f * (float)Math.Sqrt((x - mid) * (x - mid) + (z - mid) * (z - mid)))).W;
        var c = w.Config;
        int n = c.Size, mangrove = World.Biomes.IndexOf(Biomes, "mangrove"), alpine = World.Biomes.IndexOf(Biomes, "alpine");
        var coast = World.Biomes.Distance(n, w.Sea.Dense(), c.CellMeters);
        int m = 0;
        for (int i = 0; i < n * n; i++)
        {
            if (w.Biome[i] == mangrove) { m++; Assert.True(w.Height[i] <= 8 && coast[i] <= 135); }
            if (w.Biome[i] == alpine) Assert.True(w.Height[i] >= 600);
        }
        Assert.True(m > 0, "no mangrove on a warm coast");
        Assert.Contains(w.Biome.Nodes, b => b == alpine);
    }

    [Fact]
    public void BiomeContentLoads()
    {
        Assert.Equal(13, Biomes.Count);
        var alpine = Biomes[World.Biomes.IndexOf(Biomes, "alpine")];
        Assert.True(alpine.Conditional && alpine.HeightMinM == 600 && float.IsNaN(alpine.HeightMaxM));
        Assert.False(Biomes[0].Conditional);
        var bad = new BiomeDef { Id = "x", TempMinC = 0, TempMaxC = 1, PrecipMaxMm = 1, HeightMinM = 5, HeightMaxM = 2, WaterWithinM = 0 };
        Assert.Equal(2, World.Biomes.Validate(new[] { bad }).Count);
    }

    [Fact]
    public void MaterialContentMatchesSchema()
    {
        var root = ContentLoader.FindContentRoot(AppContext.BaseDirectory);
        using var schema = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "schemas", "materials.schema.json")));
        using var data = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "materials.json")));
        var top = schema.RootElement;
        var topNames = data.RootElement.EnumerateObject().Select(p => p.Name).ToList();
        Assert.Empty(top.GetProperty("required").EnumerateArray().Select(e => e.GetString()!).Except(topNames));
        Assert.Empty(topNames.Except(top.GetProperty("properties").EnumerateObject().Select(p => p.Name)));
        var surface = top.GetProperty("properties").GetProperty("surface");
        var surfaceNames = data.RootElement.GetProperty("surface").EnumerateObject().Select(p => p.Name).ToList();
        Assert.Empty(surface.GetProperty("required").EnumerateArray().Select(e => e.GetString()!).Except(surfaceNames));
        Assert.Empty(surfaceNames.Except(surface.GetProperty("properties").EnumerateObject().Select(p => p.Name)));
        var defs = top.GetProperty("$defs");
        var rock = surface.GetProperty("properties").GetProperty("rock");
        var coat = defs.GetProperty("coat");
        void Same(System.Text.Json.JsonElement s, System.Text.Json.JsonElement d)
        {
            var names = d.EnumerateObject().Select(p => p.Name).ToList();
            Assert.Empty(s.GetProperty("required").EnumerateArray().Select(e => e.GetString()!).Except(names));
            Assert.Empty(names.Except(s.GetProperty("properties").EnumerateObject().Select(p => p.Name)));
        }
        var surfaceData = data.RootElement.GetProperty("surface");
        Same(rock, surfaceData.GetProperty("rock"));
        Same(surface.GetProperty("properties").GetProperty("coats"), surfaceData.GetProperty("coats"));
        foreach (var c in surfaceData.GetProperty("coats").EnumerateObject()) Same(coat, c.Value);
        var liquid = top.GetProperty("properties").GetProperty("liquids").GetProperty("items");
        foreach (var l in data.RootElement.GetProperty("liquids").EnumerateArray())
        {
            Same(liquid, l);
            Same(liquid.GetProperty("properties").GetProperty("fall"), l.GetProperty("fall"));
        }
        Same(top.GetProperty("properties").GetProperty("wakes"), data.RootElement.GetProperty("wakes"));
        var material = top.GetProperty("properties").GetProperty("materials").GetProperty("items").GetProperty("properties");
        foreach (var m in data.RootElement.GetProperty("materials").EnumerateArray())
            foreach (string key in new[] { "daub", "masonry", "wood" })
                if (m.TryGetProperty(key, out var coatData))
                    foreach (var p in coatData.EnumerateObject())
                    {
                        Assert.True(material.GetProperty(key).GetProperty("properties").TryGetProperty(p.Name, out var part), $"{m.GetProperty("id")}: {key}.{p.Name} is not in the schema");
                        if (p.Value.ValueKind == System.Text.Json.JsonValueKind.Object) Assert.Empty(p.Value.EnumerateObject().Select(q => q.Name).Except(part.GetProperty("properties").EnumerateObject().Select(q => q.Name)));
                    }
        var lib = ContentLoader.LoadMaterials(root);
        Assert.True(lib.Wakes.FullPixels > lib.Wakes.FadePixels && lib.Wakes.MaxGain >= 1);
        Assert.Contains(MaterialLibrary.Validate(new MaterialLibrary { Surface = lib.Surface, Strata = lib.Strata, OffsetWavelengthM = 1, Wakes = new WakeDef { FullPixels = 1 }, Liquids = { lib.Water } }), e => e.Contains("wakes: fullPixels"));
        Assert.True(lib.Surface.StrataWobbleM > 0 && lib.Surface.Rock.BedSpacingM > 0);
        Assert.True(lib.Water.DeepColor != 0 && lib.Water.ShoreM > 0 && lib.Water.FoamWidthM > 0);
        Assert.Contains(MaterialLibrary.Validate(new MaterialLibrary { Surface = lib.Surface, Strata = lib.Strata, OffsetWavelengthM = 1, Liquids = { new LiquidDef { Id = "water" } } }), e => e.Contains("water.shoreM"));
        foreach (var b in ContentLoader.LoadBiomes(root)) Assert.True(lib.Surface.CoatOf(b.Id) >= 0, b.Id + " has no coat");
        var biomeIds = ContentLoader.LoadBiomes(root).Select(b => b.Id).ToHashSet();
        Assert.NotEmpty(lib.TintSlots());
        foreach (int t in lib.TintSlots())
            foreach (var b in lib.Liquids[t].Biomes) Assert.True(biomeIds.Contains(b), lib.Liquids[t].Id + " tints unknown biome " + b);
        Assert.DoesNotContain(MaterialLibrary.Validate(lib), e => e.Contains("kitLightnessCap"));
        lib.Find("lime-plaster").Color = 0xffffff;
        lib.Find("lime-plaster").Daub = null;
        lib.Find("pale-stone").Masonry = null;
        lib.Find("fieldstone-grey").Masonry.TileM = 1.5f;
        lib.Find("fieldstone-grey").Masonry.Step = 0.6f;
        lib.Find("hewn-timber").Wood.Charred = null;
        lib.Find("sawn-plank").Wood.BoardM = 1.5f;
        lib.Find("sun-mud").Daub.Straw.LengthMin = 1;
        lib.Find("sun-mud").Daub.Straw.Shares = new float[1];
        lib.Surface.Coats[1].GrainAmp = 2;
        lib.Surface.Coats[3].Biomes.Add(lib.Surface.Coats[0].Biomes[0]);
        lib.Liquids[lib.TintSlots()[1]].Biomes.Add(lib.Liquids[lib.TintSlots()[0]].Biomes[0]);
        lib.Liquids[0].Biomes.Add("tundra");
        var errors = MaterialLibrary.Validate(lib);
        Assert.Contains(errors, e => e.Contains("lime-plaster: daub required"));
        Assert.Contains(errors, e => e.Contains("masonry of kind 'dressed'"));
        Assert.Contains(errors, e => e.Contains("fieldstone-grey: masonry.tileM"));
        Assert.Contains(errors, e => e.Contains("fieldstone-grey: masonry.stepCm"));
        Assert.Contains(errors, e => e.Contains("hewn-timber: wood.char"));
        Assert.Contains(errors, e => e.Contains("sawn-plank: wood.boardCm"));
        Assert.Contains(errors, e => e.Contains("sun-mud: daub.straw.lengthCm[1]"));
        Assert.Contains(errors, e => e.Contains("sun-mud: daub.straw.palette"));
        Assert.Contains(errors, e => e.Contains("coats.soil.grainAmp"));
        Assert.Contains(errors, e => e.Contains("already has a coat"));
        Assert.Contains(errors, e => e.Contains("water is the default"));
        Assert.Contains(errors, e => e.Contains("tinted twice"));
        Assert.Contains(errors, e => e.Contains("kit style temperate: hewn-timber (L* ") && e.Contains(") and lime-plaster (L* 100.0) meet on one building") && e.Contains("kitLightnessCap " + lib.KitLightnessCap.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)));
        var item = top.GetProperty("properties").GetProperty("strata").GetProperty("items");
        var required = item.GetProperty("required").EnumerateArray().Select(e => e.GetString()!).ToList();
        var allowed = item.GetProperty("properties").EnumerateObject().Select(p => p.Name).ToHashSet();
        foreach (var b in data.RootElement.GetProperty("strata").EnumerateArray())
        {
            var names = b.EnumerateObject().Select(p => p.Name).ToList();
            Assert.Empty(required.Except(names));
            Assert.Empty(names.Except(allowed));
        }
    }

    [Fact]
    public void GeologyContentMatchesSchema()
    {
        var root = ContentLoader.FindContentRoot(AppContext.BaseDirectory);
        using var schema = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "schemas", "geology.schema.json")));
        using var data = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "geology.json")));
        void Same(System.Text.Json.JsonElement s, System.Text.Json.JsonElement d)
        {
            var names = d.EnumerateObject().Select(p => p.Name).ToList();
            Assert.Empty(s.GetProperty("required").EnumerateArray().Select(e => e.GetString()!).Except(names));
            Assert.Empty(names.Except(s.GetProperty("properties").EnumerateObject().Select(p => p.Name)));
        }
        var top = schema.RootElement;
        Same(top, data.RootElement);
        var formation = top.GetProperty("properties").GetProperty("formations").GetProperty("items");
        var member = formation.GetProperty("properties").GetProperty("members").GetProperty("items");
        foreach (var f in data.RootElement.GetProperty("formations").EnumerateArray())
        {
            Same(formation, f);
            foreach (var m in f.GetProperty("members").EnumerateArray()) Same(member, m);
        }
        foreach (var c in data.RootElement.GetProperty("columns").EnumerateArray()) Same(top.GetProperty("properties").GetProperty("columns").GetProperty("items"), c);
        var json = File.ReadAllText(Path.Combine(root, "geology.json"));
        Assert.Throws<InvalidDataException>(() => ContentLoader.ParseGeology(json.Replace("\"cycles\": 16", "\"cycles\": 99"), "test"));
        Assert.Throws<InvalidDataException>(() => ContentLoader.ParseGeology(json.Replace("\"strength\": 0.85", "\"strength\": 1.5"), "test"));
        var w = Mini.Main.Ground(1);
        var lib = ContentLoader.LoadMaterials(root);
        var geo = new Geology(w.Config, lib);
        var g = new GeoSample();
        for (int i = 0; i < w.Height.Length; i += 97)
        {
            geo.At(i, w.Height[i], ref g);
            Assert.True(g.BedBelowM + g.BedAboveM <= lib.Geology.Beds.Max(b => b.TopM - b.BottomM) + 0.5f && g.Strength >= 0);
        }
    }

    [Fact]
    public void StrataBandsFollowThickness()
    {
        var lib = ContentLoader.LoadMaterials(ContentLoader.FindContentRoot(AppContext.BaseDirectory));
        var geo = lib.Geology;
        var bands = geo.BedBands(0.5f);
        Assert.Equal((int)Math.Ceiling(geo.SpanM / 0.5f), bands.Length);
        for (int s = 0; s < lib.Strata.Count; s++)
            Assert.Equal(lib.Strata[s].ThicknessM / 0.5f, bands.Count(b => geo.Beds[b].Stratum == s), 2f * geo.Beds.Count);
        foreach (var f in geo.Formations)
            Assert.Equal(Math.Max(1, f.Cycles) * f.Members.Count, geo.Beds.Count(b => geo.Formations[b.Formation] == f));
        var w = Mini.Main.Ground(1);
        var a = lib.Offsets(w);
        Assert.Equal(a, lib.Offsets(w));
        Assert.Contains(a, v => Math.Abs(v) > 1f);
        var coatSand = w.Materials.Surface.CoatGround(w.Materials)[SurfaceDetail.Sand];
        for (int i = 0; i < w.Height.Length; i++)
            if (w.Sea[i]) Assert.Equal(coatSand, w.Ground[i]);
        var forest = SurfaceDetail.ForestWeights(w, Objects, Biomes);
        Assert.Equal(w.Height.Length * 4, forest.Length);
        int boreal = Array.IndexOf(w.BiomeIds, "boreal"), desert = Array.IndexOf(w.BiomeIds, "desert");
        for (int i = 0; i < w.Height.Length; i++)
        {
            Assert.True(forest[i * 4] + forest[i * 4 + 1] <= 256);
            if (w.Biome[i] == desert && desert >= 0) Assert.True(forest[i * 4] + forest[i * 4 + 1] < 64 && forest[i * 4 + 2] < 32);
        }
        Assert.Contains(Enumerable.Range(0, w.Height.Length), i => w.Biome[i] == boreal && forest[i * 4 + 1] > 128);
        Assert.Contains(Enumerable.Range(0, w.Height.Length), i => w.Biome[i] == Array.IndexOf(w.BiomeIds, "temperate-rain") && forest[i * 4 + 2] > 200);
        int n = w.Config.Size;
        var tiles = new TileAtlas(n, w.Config.CellMeters, i => SurfaceDetail.CanopyTile(forest, i));
        Assert.InRange(tiles.Held, 1, tiles.Table.Length - 1);
        var held = new int[tiles.Side * tiles.Side];
        tiles.Fill((at, i) => held[at] = SurfaceDetail.CanopyTile(forest, i));
        var ids = SurfaceDetail.GroundIds(w, null, 3);
        Assert.Equal(new[] { n * n, n * n / 4, n * n / 16, n * n / 64 }, ids.Select(l => l.Length));
        LevelAtlas packed = SurfaceDetail.GroundTiles(w, null, 3), borders = BiomeBorder.Codes(w);
        for (int l = 0, m = n; l < ids.Length; l++, m /= 2)
            for (int i = 0; i < m * m; i++) Assert.Equal(ids[l][i], packed.CodeAt(l, i % m, i / m));
        for (int i = 0; i < n * n; i++) Assert.Equal(BiomeBorder.CellCode(w, i), borders.CodeAt(0, i % n, i / n));
        var coarse = SurfaceDetail.ForestWeights(w, Objects, Biomes, 2);
        Assert.Equal(forest.Length, 4 * coarse.Length);
        for (int i = 0; i < coarse.Length; i++) Assert.Equal(forest[(i / 4 / (n / 2) * 2 * n + i / 4 % (n / 2) * 2) * 4 + i % 4], coarse[i]);
        for (int i = 0; i < forest.Length / 4; i++)
        {
            int x = i % n, y = i / n;
            float k = tiles.Table[y / tiles.Tile * tiles.Across + x / tiles.Tile];
            int s = (int)k - 1;
            Assert.Equal(SurfaceDetail.CanopyTile(forest, i), k < 0.5f ? (int)k : held[(s / tiles.Per * (tiles.Tile + 1) + y % tiles.Tile) * tiles.Side + s % tiles.Per * (tiles.Tile + 1) + x % tiles.Tile]);
            Assert.Equal(w.Ground[i], SurfaceDetail.GroundKind(ids[0][i]));
            if (x % 2 > 0 || y % 2 > 0) continue;
            var four = new[] { ids[0][i], ids[0][i + 1], ids[0][i + n], ids[0][i + n + 1] }.Select(SurfaceDetail.GroundKind).ToArray();
            Assert.Equal(four.MaxBy(a => four.Count(b => a == b)), SurfaceDetail.GroundKind(ids[1][y / 2 * (n / 2) + x / 2]));
        }
        var table = w.Materials.GroundTable();
        var shoreKinds = SurfaceDetail.ShoreKinds(w.Materials);
        Assert.Equal(w.Materials.Surface.Bed.Select(b => b.Material).Append(w.Materials.Surface.ShoreGravel).Append(w.Materials.Surface.ShoreMaterial).Distinct().OrderBy(k => k), shoreKinds.Where(k => k != SurfaceDetail.NoGround).Select(k => table[k].Id).OrderBy(k => k));
        for (int l = 0, m = n; l < 2; l++, m /= 2)
        {
            int mixed = 0, hard = 0;
            for (int y = 2; y < m - 3; y++)
                for (int x = 2; x < m - 3; x++)
                {
                    int i = y * m + x, one = -1;
                    bool shore = false, many = false;
                    if (((ids[l][i] | ids[l][i + 1] | ids[l][i + m] | ids[l][i + m + 1]) & SurfaceDetail.ShoreMixFlag) != 0) { mixed++; continue; }
                    for (int v = 1 - SurfaceDetail.ShoreMixCells; v <= SurfaceDetail.ShoreMixCells; v++)
                        for (int u = 1 - SurfaceDetail.ShoreMixCells; u <= SurfaceDetail.ShoreMixCells; u++)
                        {
                            byte k = SurfaceDetail.GroundKind(ids[l][i + v * m + u]);
                            if (k == SurfaceDetail.NoGround) continue;
                            shore |= Array.IndexOf(shoreKinds, k) >= 0;
                            many |= one >= 0 && one != k;
                            one = k;
                        }
                    if (shore && many) hard++;
                }
            Assert.True(mixed > 0 && hard == 0, $"level {l}: {mixed} shore lookups mix, {hard} meet a shore ground and another without mixing");
        }
        foreach (float cell in new[] { w.Config.CellMeters, WorldConfig.CellMetersFor(2048), WorldConfig.CellMetersFor(4096) })
            for (int l = 0, m = n; l < ids.Length; l++, m /= 2)
            {
                var codes = ids[l].Select(SurfaceDetail.GroundKind).ToArray();
                SurfaceDetail.FlagGround(codes, m, cell * (1 << l), table, shoreKinds);
                if (cell == w.Config.CellMeters) Assert.Equal(ids[l], codes);
                byte At(int x, int y) => codes[Math.Clamp(y, 0, m - 1) * m + Math.Clamp(x, 0, m - 1)];
                float far = SurfaceDetail.GroundWarpM / (cell * (1 << l));
                var taps = new[] { -far, 0.999f - far, 0f, far, 0.999f + far }.SelectMany(p => new[] { (int)MathF.Floor(p), (int)MathF.Floor(p) + 1 }).Distinct().ToArray();
                int flagged = 0, plain = 0;
                for (int y = -1; y < m; y++)
                    for (int x = -1; x < m; x++)
                    {
                        if (((At(x, y) | At(x + 1, y) | At(x, y + 1) | At(x + 1, y + 1)) & SurfaceDetail.GroundWarpFlag) != 0) { flagged++; continue; }
                        plain++;
                        foreach (int v in taps)
                            foreach (int u in taps)
                            {
                                byte k = SurfaceDetail.GroundKind(At(x + u, y + v));
                                Assert.False(k != SurfaceDetail.NoGround && table[k].Ground.Warp > 0, $"level {l}, {cell} m cells: the lookup at {x},{y} has no flag but reads {k} at {u},{v}");
                            }
                    }
                Assert.True(flagged > 0 && plain > 0, $"level {l}, {cell} m cells: {flagged} lookups with the flag, {plain} without");
            }
        while (lib.GroundTable().Count < SurfaceDetail.MaxGround - 1) lib.Materials.Add(lib.Find("sand"));
        Assert.DoesNotContain(MaterialLibrary.Validate(lib), e => e.Contains("ground profiles"));
        lib.Materials.Add(lib.Find("sand"));
        Assert.Contains(MaterialLibrary.Validate(lib), e => e.Contains("ground profiles"));
    }

    [Fact]
    public void WorldLibraryHasNoEngineOrFileDependencies()
    {
        var asm = typeof(WorldGenerator).Assembly;
        var refs = asm.GetReferencedAssemblies().Select(r => r.Name ?? "").ToList();
        Assert.DoesNotContain(refs, r => r.StartsWith("UnityEngine", StringComparison.Ordinal) || r.StartsWith("System.Text.Json", StringComparison.Ordinal));
        var banned = new[] { "System.IO.File", "System.IO.Directory", "System.IO.FileStream", "System.Console" };
        foreach (var t in asm.GetTypes())
            foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                var body = m.GetMethodBody();
                if (body == null) continue;
                var il = body.GetILAsByteArray() ?? Array.Empty<byte>();
                for (int k = 0; k + 4 < il.Length; k++)
                {
                    if (il[k] != 0x28 && il[k] != 0x6F && il[k] != 0x73) continue;
                    MethodBase callee;
                    try { callee = m.Module.ResolveMethod(BitConverter.ToInt32(il, k + 1))!; } catch { continue; }
                    var owner = callee.DeclaringType?.FullName ?? "";
                    Assert.False(banned.Contains(owner), $"{t.Name}.{m.Name} calls {owner}.{callee.Name}");
                }
            }
    }
}
