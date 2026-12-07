using System.Reflection;
using Stabby.Content;
using Stabby.World;

namespace Stabby.World.Tests;

public class WorldTests
{
    static readonly List<BiomeDef> Biomes = ContentLoader.LoadBiomes(ContentLoader.FindContentRoot(AppContext.BaseDirectory));
    static readonly MaterialLibrary Materials = ContentLoader.LoadMaterials(ContentLoader.FindContentRoot(AppContext.BaseDirectory));
    static readonly ObjectLibrary Objects = ContentLoader.LoadObjects(ContentLoader.FindContentRoot(AppContext.BaseDirectory), Biomes.Select(b => b.Id).ToList());

    static WorldConfig Cfg(ulong seed, int size = 256) =>
        new WorldConfig { Seed = seed, Size = size, CellMeters = WorldConfig.CellMetersFor(size) };

    static GeneratedWorld Gen(ulong seed, int size = 256) => TestWorlds.World(seed, size);

    [Fact]
    [Trait("Category", "Sweep")]
    public void TwentySeedsPassEveryCheck()
    {
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(101, 121, s =>
        {
            var p = TestWorlds.Place((ulong)s);
            foreach (var v in WorldChecks.Run(p.W, p.Edits, p.Graphs, p.Sites, p.Roads)) failures.Add($"seed {s}: {v}");
        });
        Assert.True(failures.IsEmpty, string.Join("\n", failures.OrderBy(f => f).Take(20)));
    }

    [Fact]
    public void GameScaleWorldPlacesFeaturesAndPassesChecks()
    {
        var p = TestWorlds.Place(3, 512);
        Assert.Empty(WorldChecks.Run(p.W, p.Edits, p.Graphs, p.Sites, p.Roads));
        var edits = p.Edits;
        Assert.Contains(edits, e => e.Kind == FeatureEdit.Add);
        Assert.Contains(edits, e => e.Shape == FeatureEdit.Overhang);
        Assert.Contains(edits, e => e.Shape == FeatureEdit.Cave);
        Assert.Contains(edits, e => e.Shape == FeatureEdit.CaveRoom);
    }

    [Fact]
    public void ColdSeedsRaiseMorainesWithKettlePonds()
    {
        int moraines = 0, kettles = 0, wet = 0;
        Parallel.For(1, 21, s =>
        {
            var w = Gen((ulong)s);
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            foreach (var m in w.Sketch.Moraines)
            {
                Interlocked.Increment(ref moraines);
                for (int k = 0; k < m.Kettles.Count; k += 4)
                {
                    Interlocked.Increment(ref kettles);
                    if (w.Water.LakeId[(int)Math.Round(m.Kettles[k + 1] / cm) * n + (int)Math.Round(m.Kettles[k] / cm)] >= 0) Interlocked.Increment(ref wet);
                }
            }
        });
        Assert.True(moraines >= 4 && kettles >= moraines && wet == kettles, $"{moraines} moraines, {kettles} kettles, {wet} holding water in 20 seeds");
    }

    [Fact]
    public void SomeLargeRiversSplitIntoDeltas()
    {
        int deltas = 0, channels = 0, first = int.MaxValue;
        var errors = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(1, 21, s =>
        {
            var w = Gen((ulong)s);
            var e = new List<string>();
            WorldChecks.CheckDeltas(w, e);
            foreach (var v in e) errors.Add($"seed {s}: {v}");
            foreach (var d in w.Water.Deltas) { Interlocked.Increment(ref deltas); Interlocked.Add(ref channels, d.Heads.Count + 1); }
            if (w.Water.Deltas.Count > 0) lock (errors) first = Math.Min(first, s);
        });
        Assert.Empty(errors);
        Assert.True(deltas >= 2 && channels >= 2 * deltas, $"{deltas} deltas with {channels} distributaries in 20 seeds");

        var broken = TestWorlds.Fresh((ulong)first, 256);
        var hy = broken.Water;
        string before = string.Join(";", hy.Deltas.ConvertAll(d => d.Apex + ":" + string.Join(",", d.Heads) + "/" + string.Join(",", d.Branches)));
        WorldChunks.Relink(broken);
        Assert.Equal(before, string.Join(";", hy.Deltas.ConvertAll(d => d.Apex + ":" + string.Join(",", d.Heads) + "/" + string.Join(",", d.Branches))));
        int cell = hy.Deltas[0].Heads[0];
        broken.Height[cell] = hy.WaterSurface[cell] + 2;
        var found = new List<string>();
        WorldChecks.CheckDeltas(broken, found);
        Assert.Contains(found, v => v.Contains("islet crosses"));
    }

    [Fact]
    public void SplitFallsKeepOrderedLipRunsInsideTheirSheet()
    {
        var w = Gen(12);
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
        Assert.True(split > 0, "seed 12 has no split falls");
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
    public void StackedFallPoolsReachingTheLipAboveCount()
    {
        var up = new RiverFall { LipX = 0, LipZ = 0, DirX = 0, DirZ = 1, PoolRadius = 15, PoolCentre = 12 };
        var near = up;
        near.LipZ = 9;
        var far = up;
        far.LipZ = 80;
        Assert.True(Hydrology.Overlaps(near, up));
        Assert.False(Hydrology.Overlaps(far, up));
    }

    [Fact]
    public void DrySeedsRaiseMesasAndButtes()
    {
        int mesas = 0, buttes = 0, lips = 0;
        Parallel.For(1, 21, s =>
        {
            var p = TestWorlds.Place((ulong)s);
            foreach (var m in p.W.Sketch.Mesas)
                if (m.Butte) Interlocked.Increment(ref buttes); else Interlocked.Increment(ref mesas);
            foreach (var e in p.Edits)
                if (e.Shape == FeatureEdit.Lip) Interlocked.Increment(ref lips);
        });
        Assert.True(mesas >= 10 && buttes >= 4 && lips >= 6, $"{mesas} mesas, {buttes} buttes, {lips} lips in 20 seeds");
    }

    [Fact]
    public void SameSeedSameWorld()
    {
        Assert.Equal(TestWorlds.Fresh(42, 256).Fingerprint(), TestWorlds.Fresh(42, 256).Fingerprint());
        Assert.NotEqual(TestWorlds.Fresh(42, 256).Fingerprint(), TestWorlds.Fresh(43, 256).Fingerprint());
    }

    [Fact]
    public void FingerprintCoversSketchAndBiomeIds()
    {
        var w = TestWorlds.Fresh(42, 256);
        ulong full = w.Fingerprint(), output = w.OutputFingerprint();
        w.Sketch.Regions.Add(new RegionSketch { Biome = "x", X = 1, Y = 1, Radius = 1 });
        Assert.NotEqual(full, w.Fingerprint());
        Assert.Equal(output, w.OutputFingerprint());
        w.BiomeIds[0] += "x";
        Assert.NotEqual(output, w.OutputFingerprint());
    }

    [Fact]
    public void EditedSketchRoundTripsToSameWorld()
    {
        var c = Cfg(9);
        var a = WorldGenerator.Generate(c, Biomes, Materials);
        var again = SketchFile.Read(SketchFile.Write(a.Sketch, c), Cfg(1, 64));
        Assert.Equal(a.Fingerprint(), WorldGenerator.Generate(c, Biomes, Materials, again).Fingerprint());
    }

    [Fact]
    public void SketchMatchesItsSchema()
    {
        var c = Cfg(9);
        var json = System.Text.Json.Nodes.JsonNode.Parse(SketchFile.Write(WorldGenerator.Generate(c, Biomes, Materials).Sketch, c))!.AsObject();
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
        var c = Cfg(11);
        var s = WorldGenerator.Generate(c, Biomes, Materials).Sketch;
        var big = s.Landmasses[0];
        s.Regions.Clear();
        s.Regions.Add(new RegionSketch { Biome = "desert", X = big.X, Y = big.Y, Radius = big.Radius * 0.5f });
        s.Landmarks.Add(new LandmarkSketch { Kind = "town", X = big.X + big.Radius * 0.3f, Y = big.Y });
        s.Build(c);
        var w = WorldGenerator.Generate(c, Biomes, Materials, s);
        Assert.Empty(WorldChecks.Run(w));
        int n = c.Size, centre = (int)big.Y * n + (int)big.X;
        if (!w.Sea[centre] && w.Water.LakeId[centre] < 0) Assert.Equal("desert", w.BiomeIds[w.Biome[centre]]);
    }

    [Fact]
    public void TerrainStageSkipsClimateAndBiomes()
    {
        var c = Cfg(5);
        c.UniformRainMm = 1200;
        var w = WorldGenerator.Generate(c, Biomes, Materials);
        Assert.Null(w.Biome);
        Assert.Empty(WorldChecks.Run(w));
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
    public void MountainsCastRainShadows()
    {
        double wind = 0, lee = 0; int nw = 0, nl = 0;
        Parallel.For(1, 21, s => Gen((ulong)s));
        for (ulong s = 1; s <= 20; s++)
        {
            var w = Gen(s);
            int n = w.Config.Size;
            for (int y = 1; y < n - 1; y++)
                for (int x = 1; x < n - 1; x++)
                {
                    int i = y * n + x;
                    if (w.Sea[i] || w.Height[i] < 200) continue;
                    float rise = w.Height[i + 1] - w.Height[i - 1];
                    if (rise > 20) { wind += w.Climate.PrecipitationMm[i]; nw++; }
                    else if (rise < -20) { lee += w.Climate.PrecipitationMm[i]; nl++; }
                }
        }
        Assert.True(nw > 100 && nl > 100, $"too few slope cells: {nw} windward, {nl} leeward");
        Assert.True(wind / nw > 1.1 * lee / nl, $"windward {wind / nw:F0} mm vs leeward {lee / nl:F0} mm");
    }

    [Fact]
    public void WorldsHaveRiversLakesAndMountains()
    {
        var w = TestWorlds.Default.W;
        Assert.True(w.Water.Rivers.Count > 10, $"{w.Water.Rivers.Count} river reaches");
        Assert.True(w.Height.Max() > 300, $"peak {w.Height.Max()} m");
    }

    [Fact]
    public void ConditionalBiomesFollowTheirConditions()
    {
        var c = Cfg(3); c.SeaLevelTempC = 26;
        var w = WorldGenerator.Generate(c, Biomes, Materials);
        int n = c.Size, mangrove = World.Biomes.IndexOf(Biomes, "mangrove"), alpine = World.Biomes.IndexOf(Biomes, "alpine");
        var coast = World.Biomes.Distance(n, w.Sea, c.CellMeters);
        int m = 0;
        for (int i = 0; i < n * n; i++)
        {
            if (w.Biome[i] == mangrove) { m++; Assert.True(w.Height[i] <= 8 && coast[i] <= 135); }
            if (w.Biome[i] == alpine) Assert.True(w.Height[i] >= 600);
        }
        Assert.True(m > 0, "no mangrove on a warm coast");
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
        lib.Surface.Coats[1].GrainAmp = 2;
        lib.Surface.Coats[3].Biomes.Add(lib.Surface.Coats[0].Biomes[0]);
        lib.Liquids[lib.TintSlots()[1]].Biomes.Add(lib.Liquids[lib.TintSlots()[0]].Biomes[0]);
        lib.Liquids[0].Biomes.Add("tundra");
        var errors = MaterialLibrary.Validate(lib);
        Assert.Contains(errors, e => e.Contains("coats.soil.grainAmp"));
        Assert.Contains(errors, e => e.Contains("already has a coat"));
        Assert.Contains(errors, e => e.Contains("water is the default"));
        Assert.Contains(errors, e => e.Contains("tinted twice"));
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
    public void StrataBandsFollowThickness()
    {
        var lib = ContentLoader.LoadMaterials(ContentLoader.FindContentRoot(AppContext.BaseDirectory));
        var bands = lib.Bands(0.5f);
        Assert.Equal((int)Math.Round(lib.PeriodM / 0.5f), bands.Length);
        for (int s = 0; s < lib.Strata.Count; s++)
            Assert.Equal((int)Math.Round(lib.Strata[s].ThicknessM / 0.5f), bands.Count(b => b == s));
        var w = TestWorlds.Default.W;
        var a = lib.Offsets(w);
        Assert.Equal(a, lib.Offsets(w));
        Assert.Contains(a, v => Math.Abs(v) > 1f);
        var flat = new MaterialLibrary { Strata = lib.Strata, OffsetAmplitudeM = lib.OffsetAmplitudeM, OffsetWavelengthM = lib.OffsetWavelengthM, TiltPerKm = lib.TiltPerKm, FoldWavelengthM = lib.FoldWavelengthM, FoldRegionM = lib.FoldRegionM };
        var b = flat.Offsets(w);
        Assert.True(Enumerable.Range(0, a.Length).Max(i => Math.Abs(a[i] - b[i])) > lib.FoldAmplitudeM * 0.5f);
        var xd = lib.Exposure;
        var ex = StrataField.Exposure(w, xd);
        Assert.All(ex, e => Assert.InRange(e, 0f, 1f));
        int n = w.Config.Size;
        float cell = WorldConfig.CellMetersFor(n);
        int reach = Math.Max(1, (int)Math.Round(xd.ReachM / cell));
        int steep = 0, gentle = 0;
        for (int y = 1; y < n - 1; y++)
            for (int x = 1; x < n - 1; x++)
            {
                int i = y * n + x;
                float gx = (w.Height[i + 1] - w.Height[i - 1]) / (2 * cell), gy = (w.Height[i + n] - w.Height[i - n]) / (2 * cell);
                float sl = MathF.Sqrt(gx * gx + gy * gy);
                if (sl >= xd.CliffSlopeHi) { steep++; Assert.Equal(1f, ex[i], 3); continue; }
                if (sl <= xd.IncisedSlopeLo) { gentle++; Assert.Equal(0f, ex[i]); continue; }
                if (sl > xd.CliffSlopeLo || y < reach || x < reach || y >= n - reach || x >= n - reach) continue;
                float sum = 0;
                for (int dy = -reach; dy <= reach; dy++)
                    for (int dx = -reach; dx <= reach; dx++) sum += w.Height[i + dy * n + dx];
                if (w.Height[i] - sum / ((2 * reach + 1) * (2 * reach + 1)) < xd.ConvexHiM) continue;
                Assert.Equal(0f, ex[i]);
            }
        Assert.True(gentle > steep);
        Assert.InRange(ex.Count(e => e > 0.5f), 0, ex.Length / 4);
        var coat = lib.Surface.CoatWeights(w);
        Assert.Equal(w.Height.Length * 4, coat.Length);
        for (int i = 0; i < w.Height.Length; i++)
        {
            Assert.Equal(255, coat[i * 4] + coat[i * 4 + 1] + coat[i * 4 + 2] + coat[i * 4 + 3]);
            if (w.Sea[i]) Assert.Equal(255, coat[i * 4 + SurfaceDetail.Sand]);
        }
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
