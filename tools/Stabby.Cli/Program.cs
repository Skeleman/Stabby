using System.Globalization;
using System.Diagnostics;
using System.Text.Json;
using Stabby.Cache;
using Stabby.Cli;
using Stabby.Content;
using Stabby.World;

if (!CliArgs.TryParse(args, Console.WriteLine, out var opts, out int refused)) return refused;
var biomes = CacheContent.Biomes;
var materials = CacheContent.Materials;
var objects = CacheContent.Objects;
var caves = CacheContent.Caves;
var creatures = ContentLoader.LoadCreatures(ContentLoader.FindContentRoot(AppContext.BaseDirectory), biomes.Select(b => b.Id).ToList());
var json = new JsonSerializerOptions { WriteIndented = true, IncludeFields = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

switch (args.FirstOrDefault())
{
    case "gen": return Report(Gen());
    case "sweep": return Report(Sweep());
    case "bake": return Report(Bake());
    case "bake-costs": return Report(Bake());
    case "compose": return Compose();
    case "ledger": return LedgerRun();
    case "sections": return SectionsRun();
    case "footprint": return FootprintRun();
    case "geology": return GeologyRun();
    case "grid": return GridTrial.Run(opts, WorldFile.Read(File.ReadAllBytes(Opt("map", "")), biomes, materials).ReadyToPlace(objects, caves));
    case "headroom": return HeadRoom.Run(opts, objects);
    case "creatures": return CreaturesRun();
    case "town-map": return TownMapRun();
    case "town-ends": return TownEnds.Run(Opt("map", ""), biomes, materials, objects, caves, Console.WriteLine);
    case "road-tilt": return RoadTiltTable.Run(Opt("map", ""), ulong.Parse(Opt("seed", "3"), CultureInfo.InvariantCulture), int.Parse(Opt("count", "1"), CultureInfo.InvariantCulture), int.Parse(Opt("size", "512"), CultureInfo.InvariantCulture), int.Parse(Opt("worst", "0"), CultureInfo.InvariantCulture), Opt("place", "0") == "1", Opt("near", ""), biomes, materials, objects, caves, Console.WriteLine);
    case "known": return Known();
    case "thread-trace": return ThreadTraceRun();
    case "scenarios": return opts.ContainsKey("scan") ? ScanScenarios() : RunScenarios();
    default:
        return 2;
}

int Report(Checked? r)
{
    if (r == null) return 2;
    if (r.Found.Values.Any(f => f.Count > 0)) GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);
    var main = MainList.Here(Console.WriteLine);
    var job = MainList.Of(r.Command, r.Size, opts);
    bool record = Opt("record", "0") != "0";
    var v = Opt("known", "1") == "0" ? MainList.AllNew(r.Found, "") : record && r.AllGroups ? main.Record(job, r.Found) : main.Judge(job, r.Found);
    if (record && r.Cost != null && job.Options.Length == 0 && r.Found.Count == 1 && BakeCost.Path(v.Commit == "" ? null : v.Commit) is { } trendLog)
        r.Cost.Append(trendLog, v.Commit == "" ? "local" : v.Commit[..8], WorldConfig.GeneratorVersion, r.Found.Keys.Single(), r.Size, r.Found.Values.Single().Count);
    string At(ulong seed) => r.Command == "sweep" ? $"seed {seed} size {r.Size}: " : "";
    var known = v.Known.SelectMany(k => k.Value.Select(x => At(k.Key) + x)).Order().ToList();
    var fresh = v.Fresh.SelectMany(k => k.Value.Select(x => At(k.Key) + x)).OrderBy(x => r.Command == "sweep" ? x : "").ToList();
    if (v.Note != "") Console.WriteLine($"  {v.Note}{(fresh.Count > 0 ? "; every violation counts as new" : "")}");
    foreach (var x in known.Take(record ? int.MaxValue : r.Show)) Console.WriteLine($"  known on main {v.Commit[..8]}: {x}");
    Console.WriteLine(r.Summary.Replace("{violations}", $"{fresh.Count} violations{(known.Count > 0 ? $", {known.Count} known on main" : "")}"));
    foreach (var x in fresh.Take(r.Show)) Console.WriteLine("  " + x);
    return r.Sound && fresh.Count == 0 ? 0 : 1;
}

int Known()
{
    var all = MainList.Here(Console.WriteLine).Listed(Opt("refresh", "0") != "0");
    Console.WriteLine($"known on main: {all.Sum(e => e.Violations.Length)} violations in {all.Count} worlds");
    foreach (var e in all)
        foreach (var x in e.Violations) Console.WriteLine($"  {e.Job.Command} seed {e.Seed} size {e.Job.Size}{string.Concat(e.Job.Options.Select(o => " " + o))} at {e.Commit[..8]}: {x}");
    return 0;
}

int FootprintRun()
{
    if (opts.TryGetValue("table", out var files))
    {
        var held = files.Split(',').SelectMany(File.ReadLines).Select(l => FootprintRow.Parse(l.Split('\t'))).OfType<FootprintRow>().ToList();
        foreach (var l in FootprintLog.Table(held, int.Parse(Opt("top", "40"), CultureInfo.InvariantCulture))) Console.WriteLine(l);
        return 0;
    }
    var worlds = Opt("worlds", string.Join(',', Opt("sizes", Opt("size", "512")).Split(',').Select(z => $"{Opt("seed", "3")}:{z}"))).Split(',').Select(x => x.Split(':')).ToList();
    bool logged = opts.TryGetValue("log", out var log);
    if (opts.TryGetValue("map", out var map))
    {
        Footprint.Print([Footprint.OfMap(map, biomes, materials)], Console.WriteLine, int.Parse(Opt("top", "20"), CultureInfo.InvariantCulture));
        return 0;
    }
    Footprint.Report Of(string[] x) => Footprint.Measure(Config(ulong.Parse(x[0], CultureInfo.InvariantCulture), int.Parse(x[1], CultureInfo.InvariantCulture)), biomes, materials, objects, caves, !logged);
    int jobs = int.Parse(Opt("jobs", "1"), CultureInfo.InvariantCulture);
    var reps = new Footprint.Report[worlds.Count];
    Parallel.For(0, worlds.Count, new ParallelOptions { MaxDegreeOfParallelism = jobs }, k => reps[k] = Of(worlds[k]));
    var lines = new List<string>();
    Footprint.Print(reps, s => { Console.WriteLine(s); lines.Add(s); }, int.Parse(Opt("top", logged ? "0" : "40"), CultureInfo.InvariantCulture));
    if (opts.TryGetValue("out", out var outPath)) File.WriteAllLines(outPath, lines);
    var rows = reps.SelectMany(Footprint.Rows).ToList();
    if (opts.TryGetValue("rows", out var rowsPath)) File.WriteAllLines(rowsPath, rows.Select(r => r.Line));
    if (!logged) return 0;
    var (last, old) = FootprintLog.Last(log!);
    foreach (var s in FootprintLog.Compare(old, rows)) Console.WriteLine(s);
    var none = reps.SelectMany(r => r.Kinds.Keys).Distinct().Where(k => reps.All(r => r.Kinds.GetValueOrDefault(k) == 0)).Order(StringComparer.Ordinal).ToList();
    Console.WriteLine($"FOOTPRINT: kinds in none of these worlds: {(none.Count == 0 ? "none" : string.Join(", ", none).Replace("found ", ""))}");
    string stamp = $"{DateTime.Now:yyyy-MM-dd}-{Opt("label", "now")}";
    FootprintLog.Append(log!, stamp, rows);
    Console.WriteLine($"FOOTPRINT: {rows.Count} rows of {string.Join(", ", worlds.Select(x => string.Join(':', x)))} recorded as {stamp}, compared with {(last == "" ? "nothing" : last)}");
    return 0;
}

int Compose()
{
    int size = int.Parse(Opt("size", "256"), CultureInfo.InvariantCulture), count = int.Parse(Opt("count", "1"), CultureInfo.InvariantCulture);
    ulong from = ulong.Parse(Opt("from", "1"), CultureInfo.InvariantCulture);
    var par = new ParallelOptions { MaxDegreeOfParallelism = int.Parse(Opt("jobs", "2"), CultureInfo.InvariantCulture) };
    var rows = new CompositionRow[count];
    Parallel.For(0, count, par, i =>
    {
        var w = WorldGenerator.Generate(Config(from + (ulong)i, size), biomes, materials, null, null, objects, caves);
        rows[i] = Composition.Measure(w);
    });
    Composition.Print(rows, Console.WriteLine);
    return 0;
}

int LedgerRun()
{
    var c0 = Config(ulong.Parse(Opt("seed", "3"), CultureInfo.InvariantCulture), int.Parse(Opt("size", "512"), CultureInfo.InvariantCulture));
    var dir = Opt("out", Path.Combine("out", "ledger", $"seed{c0.Seed}-{c0.Size}"));
    Directory.CreateDirectory(dir);
    var lines = new List<string>();
    void Say(string s) { Console.WriteLine(s); lines.Add(s); }
    foreach (var part in Opt("rates", "1,2,4").Split(','))
    {
        int k = int.Parse(part, CultureInfo.InvariantCulture);
        var c = c0.Clone();
        c.TimeStepYears /= k; c.ErosionSteps *= k; c.FineSteps *= k;
        var sw = Stopwatch.StartNew();
        var w = WorldGenerator.Generate(c, biomes, materials, null, null, objects, caves, new ErosionLedger());
        Say($"seed {c.Seed} at {c.Size}, time step 1/{k} ({c.ErosionSteps} steps of {c.TimeStepYears:F0} y), {sw.ElapsedMilliseconds} ms");
        Ledger.Print(w, Say);
        var slope = Ledger.Slopes(w);
        Say("  landforms: " + Ledger.Landforms(w, slope));
        Say("  slope by rock kind:");
        foreach (var l in Ledger.SlopeByRock(w, slope)) Say(l);
        if (k == 1 && Opt("maps", "1") != "0") Ledger.Maps(w, dir, int.Parse(Opt("scale", c.Size <= 256 ? "3" : c.Size <= 512 ? "2" : "1"), CultureInfo.InvariantCulture), Save);
    }
    File.WriteAllLines(Path.Combine(dir, "ledger.txt"), lines);
    Console.WriteLine($"-> {dir}");
    return 0;
}

int CreaturesRun()
{
    int bad = 0;
    foreach (string map in Opt("map", $"out/maps/seed{Opt("seed", "3")}-{Opt("size", WorldConfig.GameSize.ToString(CultureInfo.InvariantCulture))}.stabbymap").Split(','))
        bad += CreatureCost.Run(map, biomes, materials, objects, caves, creatures, Console.WriteLine);
    return bad;
}

int TownMapRun() => opts.ContainsKey("water") ? TownMap.Shores(Opt("out", Path.Combine("out", "shots", "town-water")), Opt("water", "all"), float.Parse(Opt("degrees", "0"), CultureInfo.InvariantCulture), biomes, materials, caves, Console.WriteLine) :
    TownMap.Run(Opt("map", $"out/maps/seed{Opt("seed", "3")}-{Opt("size", WorldConfig.GameSize.ToString(CultureInfo.InvariantCulture))}.stabbymap"), Opt("out", Path.Combine("out", "shots", "town-streets")), float.Parse(Opt("degrees", "12"), CultureInfo.InvariantCulture), biomes, materials, objects, caves, Console.WriteLine);

int GeologyRun()
{
    var c = Config(ulong.Parse(Opt("seed", "3"), CultureInfo.InvariantCulture), int.Parse(Opt("size", "256"), CultureInfo.InvariantCulture));
    var sw = Stopwatch.StartNew();
    var w = WorldGenerator.Generate(c, biomes, materials, null, null, objects, caves);
    Console.WriteLine($"generated in {sw.ElapsedMilliseconds} ms");
    GeologyReport.Print(w, Console.WriteLine);
    return 0;
}

int SectionsRun()
{
    ulong seed = ulong.Parse(Opt("seed", "16"), CultureInfo.InvariantCulture);
    var sizes = Opt("sizes", "512,1024,2048").Split(',').Select(v => int.Parse(v, CultureInfo.InvariantCulture)).ToArray();
    var dir = Opt("out", Path.Combine("out", "sections", $"seed{seed}"));
    Directory.CreateDirectory(dir);
    var worlds = new GeneratedWorld[sizes.Length];
    var lines = new List<string>();
    for (int k = 0; k < sizes.Length; k++)
    {
        var sw = Stopwatch.StartNew();
        worlds[k] = WorldGenerator.Generate(Config(seed, sizes[k]), biomes, materials, null, null, objects, caves, new ErosionLedger());
        lines.Add($"{Sections.Stats(worlds[k])}; {sw.ElapsedMilliseconds} ms");
        Console.WriteLine(lines[^1]);
    }
    var at = opts.TryGetValue("at", out var fixedAt) ? fixedAt.Split(';').Select(p => p.Split(',')).Select(p => (X: float.Parse(p[0], CultureInfo.InvariantCulture), Y: float.Parse(p[1], CultureInfo.InvariantCulture))).ToList() : Sections.Pick(worlds[0], int.Parse(Opt("lines", "3"), CultureInfo.InvariantCulture));
    for (int l = 0; l < at.Count; l++)
    {
        Save(Path.Combine(dir, $"section{l}.png"), Sections.Draw(worlds, at[l]));
        lines.Add($"section{l}: --at {at[l].X:F0},{at[l].Y:F0}, row y {at[l].Y:F0} m, x {at[l].X - 0.5f * Sections.SpanM:F0}..{at[l].X + 0.5f * Sections.SpanM:F0} m, panels {string.Join("/", sizes)} top to bottom");
    }
    File.WriteAllLines(Path.Combine(dir, "sections.txt"), lines);
    Console.WriteLine($"-> {dir}");
    return 0;
}

Checked Gen()
{
    var c = Config(ulong.Parse(Opt("seed", "1"), CultureInfo.InvariantCulture), int.Parse(Opt("size", "512"), CultureInfo.InvariantCulture));
    WorldSketch? sketch = null;
    if (opts.TryGetValue("sketch", out var sketchPath))
        sketch = SketchFile.Read(File.ReadAllText(sketchPath), c);
    var dir = Opt("out", Path.Combine("out", "seed" + c.Seed));
    int scale = int.Parse(Opt("scale", c.Size <= 256 ? "3" : c.Size <= 512 ? "2" : "1"), CultureInfo.InvariantCulture);
    Directory.CreateDirectory(dir);

    var sw = Stopwatch.StartNew();
    var w = WorldGenerator.Generate(c, biomes, materials, sketch, null, objects, caves);
    long ms = sw.ElapsedMilliseconds;
    var violations = WorldChecks.Run(w);

    var map = Render.Map(w, scale);
    var sk = Render.SketchMap(w, biomes, scale);
    Save(Path.Combine(dir, "map.png"), map);
    Save(Path.Combine(dir, "sketch.png"), sk);
    Save(Path.Combine(dir, "rockmass.png"), Render.RockMassMap(w, scale));
    Save(Path.Combine(dir, "rest.png"), Render.RestMap(w, scale));
    Save(Path.Combine(dir, "ground.png"), Render.GroundMap(w, scale));
    if (w.Biome != null)
    {
        var bio = Render.BiomeMap(w, biomes, scale);
        var rain = Render.Precipitation(w, scale);
        Save(Path.Combine(dir, "biomes.png"), bio);
        Save(Path.Combine(dir, "precipitation.png"), rain);
        Save(Path.Combine(dir, "rock.png"), Render.RockMap(w, scale));
        Save(Path.Combine(dir, "fertility.png"), Render.FertilityMap(w, scale));
        if (opts.ContainsKey("poi")) Poi(w, Path.Combine(dir, "poi.png"), scale);
        Save(Path.Combine(dir, "sheet.png"), Render.Sheet(sk, map, rain, bio));
    }
    else Save(Path.Combine(dir, "sheet.png"), Render.Sheet(sk, map));

    File.WriteAllText(Path.Combine(dir, "sketch.json"), SketchFile.Write(w.Sketch, c));
    WriteFloats(Path.Combine(dir, "height.f32"), w.Height);
    WriteFloats(Path.Combine(dir, "cliff.f32"), w.Sketch.Cliff);
    WriteFloats(Path.Combine(dir, "plateau.f32"), w.Sketch.Plateau);
    WriteFloats(Path.Combine(dir, "uplift.f32"), w.Sketch.Uplift);
    var m = Metrics(w, biomes, ms, violations);
    File.WriteAllText(Path.Combine(dir, "metrics.json"), JsonSerializer.Serialize(m, json));
    return new("gen", c.Size, true, true, 10, new() { [c.Seed] = violations }, $"seed {c.Seed}: {ms} ms, {m["lakes"]} lakes, {m["riverSegments"]} river reaches, {m["deltas"]} deltas ({m["distributaries"]} distributaries), {m["riverKm"]} km of river, peak {m["peakM"]} m, {{violations}} -> {dir}");
}

int ThreadTraceRun()
{
    if (!OperatingSystem.IsWindows() || !opts.TryGetValue("log", out var log))
    {
        CliArgs.TryParse(["thread-trace", "--help"], Console.WriteLine, out _, out _);
        return 2;
    }
    return ThreadTrace.Run(log, Opt("name", "Stabby"), int.Parse(Opt("id", "0"), CultureInfo.InvariantCulture), double.Parse(Opt("minutes", "5"), CultureInfo.InvariantCulture));
}

Checked Bake()
{
    int town = opts.TryGetValue("town", out var tierName) ? TownBake.Tier(tierName) : -1;
    var c = Config(ulong.Parse(Opt("seed", "1"), CultureInfo.InvariantCulture), town >= 0 ? TownGround.Cells(town) : int.Parse(Opt("size", "512"), CultureInfo.InvariantCulture));
    float density = float.Parse(Opt("density", "1"), CultureInfo.InvariantCulture);
    objects.ScaleDensity(density);
    var path = Opt("out", Path.Combine("out", "maps", $"seed{c.Seed}-{c.Size}{(density == 1f ? "" : "-d" + density.ToString("0.###", CultureInfo.InvariantCulture))}.stabbymap"));
    var sw = Stopwatch.StartNew();
    var clock = args[0] == "bake-costs" ? new PartClock(objects.Objects.Select(o => o.Id), Console.Error.WriteLine) : null;
    var sketch = opts.TryGetValue("sketch", out var sketchPath) ? SketchFile.Read(File.ReadAllText(sketchPath), c) : null;
    var stages = new List<string>();
    var parts = new List<(string, double)>();
    long last = 0;
    var w = town >= 0 ? TownGround.World(town, float.Parse(Opt("degrees", "0"), CultureInfo.InvariantCulture), 0f, c.Seed, biomes, materials, objects, caves, TownBake.Water(Opt("water", "corner")))
        : WorldGenerator.Generate(c, biomes, materials, sketch, s => { long t = sw.ElapsedMilliseconds; stages.Add($"{s} {t - last}"); parts.Add((s, t - last)); last = t; }, objects, caves);
    var authored = town >= 0 ? w.Sketch : null;
    long genMs = sw.ElapsedMilliseconds;
    Console.WriteLine("stage ms: " + string.Join(", ", stages));
    var violations = WorldChecks.Run(w, WorldChecks.Unplaced, null);
    clock?.Stage("unplaced checks");
    sw.Restart();
    var files = ContentBytes();
    ulong hash = WorldFile.ContentHash(files[0], files[1], files[5]);
    var raised = WorldFile.Read(WorldFile.Write(w), biomes, materials);
    long decodeMs = sw.ElapsedMilliseconds;
    clock?.Stage("write and decode");
    if (opts.ContainsKey("errors")) Errors(w, raised);
    raised.ReadyToPlace(objects, caves);
    if (authored != null) raised.Sketch = authored;
    clock?.Stage("ready to place");
    sw.Restart();
    int mound = town >= 0 ? TownBake.Spawn(raised.Config, town) : Mound.Raise(raised);
    clock?.Stage("mound");
    var played = WorldFile.Read(WorldFile.Write(raised, hash, mound, null), biomes, materials).ReadyToPlace(objects, caves);
    if (authored != null) played.Sketch = authored;
    clock?.Stage("mound write, decode, ready to place");
    float cm = played.Config.CellMeters, spawnX = mound >= 0 ? mound % played.Config.Size * cm : float.NaN, spawnZ = mound >= 0 ? mound / played.Config.Size * cm : float.NaN;
    var ground = GroundBake.Run(played, GroundBake.KeyOf(files, density), true, out var detail, out _, out var baked, spawnX: spawnX, spawnZ: spawnZ,
        towns: town < 0 ? null : (d, s) => TownBake.Streets(played, d, s, town, Console.WriteLine, TownBake.Water(Opt("water", "corner"))));
    if (town >= 0) TownBake.Report(played, detail, baked, Console.WriteLine);
    TownBake.Table(played, baked, Console.WriteLine);
    clock?.Stage("ground bake");
    long groundMs = sw.ElapsedMilliseconds + decodeMs;
    sw.Restart();
    string srcDir = Path.Combine(ContentLoader.FindContentRoot(AppContext.BaseDirectory), "..", "src"), outDir = Path.GetDirectoryName(Path.GetFullPath(path))!;
    var sources = Directory.GetFiles(Path.Combine(srcDir, "Stabby.World"), "*.cs").Select(f => (Path.GetFileName(f), File.ReadAllBytes(f))).ToList();
    ground.View.Key = ViewBake.KeyOf(ground.Key, sources);
    var bytes = WorldFile.Write(played, hash, mound, ground);
    Directory.CreateDirectory(outDir);
    File.WriteAllBytes(path, bytes);
    long saveMs = sw.ElapsedMilliseconds;
    clock?.Stage("save");
    sw.Restart();
    violations.AddRange(WorldChecks.Run(played, clock == null ? null : clock.Check, ground.Edits, ground.Caves, ground.Discoveries, ground.Roads, detail, baked).Select(v => "baked: " + v));
    long checkMs = sw.ElapsedMilliseconds;
    clock?.Stage("baked checks");
    sw.Restart();
    var meshPath = Path.Combine(outDir, MeshBake.FileName);
    using (var s = File.Create(meshPath)) MeshBake.Write(s, MeshBake.CodeKey(sources), MeshBake.Build(MeshBake.Parts(objects), int.MaxValue), null);
    long meshMs = sw.ElapsedMilliseconds;
    clock?.Stage("object meshes");
    sw.Restart();
    var textures = SurfaceTextures.All(materials);
    var pixels = textures.Select(SurfaceTextures.Compute).ToList();
    long fillMs = sw.ElapsedMilliseconds;
    clock?.Stage("surface textures");
    var texturePath = Path.Combine(outDir, SurfaceTextures.FileName);
    ulong textureCode = SurfaceTextures.CodeKey(f => File.ReadAllBytes(Path.Combine(srcDir, f))), textureContent = WorldFile.ContentHash(files[1]);
    using (var s = File.Create(texturePath)) SurfaceTextures.Write(s, textureCode, textureContent, textures, i => () => pixels[i]);
    var stored = textures.Select(t => new uint[t.Length]).ToList();
    sw.Restart();
    bool same;
    using (var s = File.OpenRead(texturePath)) same = SurfaceTextures.Read(s, textureCode, textureContent, textures, i => () => stored[i]);
    long textureMs = sw.ElapsedMilliseconds;
    clock?.Stage("texture file");
    same &= pixels.Zip(stored).All(p => p.First.AsSpan().SequenceEqual(p.Second));
    sw.Restart();
    var back = WorldFile.Read(File.ReadAllBytes(path), biomes, materials);
    long readMs = sw.ElapsedMilliseconds;
    clock?.Stage("read back");
    same &= back.Bake.Sums.SequenceEqual(WorldChunks.Checksums(played)) && back.Bake.Mound == mound && back.Bake.Ground != null
        && back.Bake.Ground.Edits.Length == ground.Edits.Length && back.Bake.Ground.Field != null;
    clock?.Stage("compare");
    clock?.Print(Console.WriteLine);
    parts.AddRange([("write and decode", decodeMs), ("mound and ground", groundMs - decodeMs), ("save", saveMs), ("baked checks", checkMs), ("object meshes", meshMs), ("surface textures", fillMs), ("read back", readMs)]);
    return new("bake", c.Size, same, true, 10, new() { [c.Seed] = violations }, $"seed {c.Seed} size {c.Size}: generated in {genMs} ms, mound and ground in {groundMs} ms, {bytes.Length / 1024} KB saved in {saveMs} ms, reads back in {readMs} ms{(same ? "" : " WITH DIFFERENCES")}, object meshes {new FileInfo(meshPath).Length / 1024} KB in {meshMs} ms, ground textures {new FileInfo(texturePath).Length / 1024} KB computed in {fillMs} ms and read in {textureMs} ms, baked world checked in {checkMs} ms, {{violations}} -> {path}", BakeCost.Measure(parts));
}

void Poi(GeneratedWorld w, string path, int scale)
{
    var sw = Stopwatch.StartNew();
    var detail = new TerrainDetail(w);
    var edits = Features.Place(w, detail, out _, out var sites, out _);
    var field = new ObjectField(w, detail, edits, w.Objects, sites);
    var found = field.Discoveries();
    Console.WriteLine($"discoveries: {found.Length} in {sw.ElapsedMilliseconds} ms");
    foreach (var g in found.GroupBy(o => o.Def).OrderBy(g => g.Key))
        Console.WriteLine($"  {w.Objects.Objects[g.Key].Id} {g.Count()} #{Render.PoiColor(w.Objects.Objects[g.Key].Placement.Discovery):X6}");
    var dens = found.Where(o => w.Objects.Objects[o.Def].Placement.Discovery == ObjectField.WolfDen).ToArray();
    Console.WriteLine($"  wolf dens on fall boulders: {dens.Count(o => field.DenBoulder(o, out var rock) && rock.Bed != 0)} of {dens.Length}");
    Save(path, Render.PoiMap(w, field, found, scale));
}

List<byte[]> ContentBytes()
{
    var root = ContentLoader.FindContentRoot(AppContext.BaseDirectory);
    return GroundBake.KeyFiles.Select(f => File.ReadAllBytes(Path.Combine(root, f))).ToList();
}

int RunScenarios()
{
    var root = ContentLoader.FindContentRoot(AppContext.BaseDirectory);
    var dir = Opt("out", Path.Combine("out", "scenarios"));
    int failed = 0;
    foreach (var s in Scenarios.All)
    {
        var c = Config(s.Seed, Scenarios.Size);
        var sketch = s.Sketch == null ? null : ContentLoader.LoadSketch(root, s.Sketch, c);
        var w = WorldGenerator.Generate(c, biomes, materials, sketch, null, objects, caves);
        var violations = WorldChecks.Run(w);
        int at = s.Find(w), n = c.Size;
        bool ok = at >= 0 && violations.Count == 0;
        if (!ok) failed++;
        var map = Render.Map(w, 3);
        if (at >= 0) Mark(map, at % n * 3 + 1, (n - 1 - at / n) * 3 + 1);
        Directory.CreateDirectory(dir);
        Save(Path.Combine(dir, s.Name + ".png"), Render.Sheet(Render.SketchMap(w, biomes, 3), map, Render.BiomeMap(w, biomes, 3)));
        Console.WriteLine($"{(ok ? "pass" : "FAIL")} {s.Name}: seed {s.Seed}{(s.Sketch == null ? "" : " + " + s.Sketch)}, witness {(at < 0 ? "none" : $"{at % n},{at / n}")}, {violations.Count} violations");
        foreach (var v in violations.Take(3)) Console.WriteLine("  " + v);
    }
    Console.WriteLine($"sheets -> {dir}");
    return failed == 0 ? 0 : 1;
}

int ScanScenarios()
{
    int count = int.Parse(Opt("scan", "100"), CultureInfo.InvariantCulture);
    var root = ContentLoader.FindContentRoot(AppContext.BaseDirectory);
    foreach (var s in Scenarios.All.Where(s => !opts.TryGetValue("only", out var only) || only == s.Name))
    {
        var hits = new System.Collections.Concurrent.ConcurrentBag<ulong>();
        Parallel.For(1, count + 1, k =>
        {
            var c = Config((ulong)k, Scenarios.Size);
            var w = WorldGenerator.Generate(c, biomes, materials, s.Sketch == null ? null : ContentLoader.LoadSketch(root, s.Sketch, c), null, objects, caves);
            if (s.Find(w) >= 0 && WorldChecks.Run(w).Count == 0) hits.Add((ulong)k);
        });
        var h = hits.OrderBy(x => x).ToArray();
        Console.WriteLine($"{s.Name}: {h.Length}/{count} seeds pass, first {string.Join(" ", h.Take(8))}");
    }
    return 0;
}

static void Mark((int w, int h, uint[] px) img, int x, int y)
{
    for (int d = -12; d <= 12; d++)
        foreach (var (u, v) in new[] { (x + d, y), (x, y + d), (x + d, y + 1), (x + 1, y + d) })
            if (u >= 0 && v >= 0 && u < img.w && v < img.h && Math.Abs(d) > 3) img.px[v * img.w + u] = 0xFF00FFu;
}

static void WriteFloats(string path, float[] v)
{
    var b = new byte[v.Length * 4];
    Buffer.BlockCopy(v, 0, b, 0, b.Length);
    File.WriteAllBytes(path, b);
}

Checked? Sweep()
{
    string[] order = { "sketch", "erosion", "climate", "hydrology", "biomes", "checks" };
    ulong from = ulong.Parse(Opt("from", "1"), CultureInfo.InvariantCulture);
    int count = int.Parse(Opt("count", "100"), CultureInfo.InvariantCulture), size = int.Parse(Opt("size", "256"), CultureInfo.InvariantCulture);
    var seedList = Opt("seeds", "") is { Length: > 0 } sl ? sl.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => ulong.Parse(x, CultureInfo.InvariantCulture)).ToArray() : Enumerable.Range(0, count).Select(k => from + (ulong)k).ToArray();
    count = seedList.Length;
    var times = new System.Collections.Concurrent.ConcurrentBag<(long, ulong, string)>();
    var stages = new System.Collections.Concurrent.ConcurrentBag<(string, double, long, double)>();
    var checkTimes = new System.Collections.Concurrent.ConcurrentBag<long>();
    var perSeed = new System.Collections.Concurrent.ConcurrentDictionary<ulong, List<string>>();
    var par = new ParallelOptions { MaxDegreeOfParallelism = int.Parse(Opt("jobs", Environment.ProcessorCount.ToString(CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture) };
    bool checks = Opt("checks", "1") != "0", decoded = Opt("decoded", "0") != "0";
    var groupOpt = Opt("groups", "all");
    HashSet<string>? groups = groupOpt == "all" ? null : new HashSet<string>(groupOpt.Split(',', StringSplitOptions.RemoveEmptyEntries));
    if (groups != null)
    {
        var unknown = groups.Where(g => !WorldChecks.Groups.Contains(g)).ToArray();
        if (unknown.Length > 0) { Console.WriteLine($"unknown check groups: {string.Join(",", unknown)} (known: {string.Join(",", WorldChecks.Groups)})"); return null; }
        groups.Add("core");
    }
    var groupTimes = new System.Collections.Concurrent.ConcurrentBag<(string, double, ulong, double)>();
    var tallies = new System.Collections.Concurrent.ConcurrentDictionary<string, int>();
    var unlinked = new System.Collections.Concurrent.ConcurrentBag<ulong>();
    var holds = new System.Collections.Concurrent.ConcurrentBag<string>();
    bool cacheable = checks && !decoded && Opt("rain", "0") == "0" && Opt("plates", "1") != "0" && Opt("cache", "1") != "0";
    bool ledgered = checks && (groups == null || groups.Contains("erosion")), places = WorldChecks.Places(groups, creatures != null);
    int rockHits = 0, groundHits = 0;
    var lowWhile = Opt("low-while", "");
    if (lowWhile != "" && File.Exists(lowWhile))
    {
        Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal;
        _ = Task.Run(async () =>
        {
            while (File.Exists(lowWhile)) await Task.Delay(2000);
            Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.Normal;
        });
    }
    static string Processor(IEnumerable<double> each)
    {
        var ms = each.Order().ToArray();
        return $"processor median {ms[ms.Length / 2],8:F1} ms, max {ms[^1],8:F1} ms";
    }
    static void Store(GeneratedWorld w, string name, CacheStage stage, params object[] rest)
    {
        var ledger = w.Ledger;
        w.Ledger = null;
        try { WorldCache.Save(name, [w, .. rest], stage); }
        finally { w.Ledger = ledger; }
    }
    Task.Run(() => Parallel.For(0, count, par, k =>
    {
        var c = Config(seedList[k], size);
        var sw = Stopwatch.StartNew();
        var meter = CpuMeter.Current = new();
        double last = 0, spun = 0;
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        void Mark(string name)
        {
            double now = sw.Elapsed.TotalMilliseconds, cpu = 1000 * meter.Seconds;
            long b = GC.GetAllocatedBytesForCurrentThread();
            stages.Add((name, now - last, b - bytes, cpu - spun));
            (last, bytes, spun) = (now, b, cpu);
        }
        var mine = new List<(string, double)>();
        void Note(string name) { double before = last; Mark(name); mine.Add((name, last - before)); }
        GeneratedWorld? w = null;
        TerrainDetail? detail = null;
        Features.RockStage? rock = null;
        if (cacheable && places && WorldCache.Load($"rock-{c.Seed}-{size}", CacheStage.Rock) is [GeneratedWorld rw, TerrainDetail rd, Features.RockStage rs]) { (w, detail, rock) = (rw, rd, rs); Interlocked.Increment(ref rockHits); }
        else if (cacheable && !ledgered && WorldCache.Load($"world-{c.Seed}-{size}", CacheStage.Ground) is [GeneratedWorld gw]) { w = gw; Interlocked.Increment(ref groundHits); }
        if (w != null) Note("load");
        if (w == null || ledgered)
        {
            var g = WorldGenerator.Generate(c, biomes, materials, null, Note, objects, caves, ledgered ? new ErosionLedger() : null);
            if (w == null) { w = g; if (cacheable) Store(w, $"world-{c.Seed}-{size}", CacheStage.Ground); }
            else w.Ledger = g.Ledger;
        }
        if (cacheable && places && rock == null)
        {
            detail = new TerrainDetail(w);
            rock = Features.Rock(w, detail);
            Store(w, $"rock-{c.Seed}-{size}", CacheStage.Rock, detail, rock);
            Note("rock");
        }
        long genMs = sw.ElapsedMilliseconds;
        times.Add((genMs, c.Seed, string.Join(" ", mine.Select(m => $"{m.Item1} {m.Item2:F0}"))));
        if (decoded)
        {
            w = WorldFile.Read(WorldFile.Write(w), biomes, materials);
            w.Objects = objects;
            w.Caves = caves;
            w.Biomes = biomes;
            w.SketchInBackground();
            genMs = sw.ElapsedMilliseconds;
        }
        if (!checks) return;
        var spent = new Dictionary<string, (double Wall, double Cpu)>();
        (string? Group, double Wall, double Cpu) at = default;
        void Enter(string? g)
        {
            double wall = sw.Elapsed.TotalMilliseconds, cpu = 1000 * meter.Seconds;
            if (at.Group != null)
            {
                var was = spent.GetValueOrDefault(at.Group);
                spent[at.Group] = (was.Wall + wall - at.Wall, was.Cpu + cpu - at.Cpu);
            }
            at = (g, wall, cpu);
        }
        var counts = new Dictionary<string, int>();
        var found = WorldChecks.Run(w, groups, Enter, creatures, counts, detail, rock);
        if (opts.ContainsKey("holds") && (detail ?? new TerrainDetail(w)).HasDunes) counts[WorldChecks.FoundKey + "dunes"] = 1;
        if (opts.ContainsKey("holds")) holds.Add($"{c.Seed}:{size}\t{string.Join(", ", counts.Where(f => f.Value > 0 && f.Key.StartsWith(WorldChecks.FoundKey, StringComparison.Ordinal)).Select(f => f.Key[WorldChecks.FoundKey.Length..]).Order())}");
        foreach (var kv in counts) tallies.AddOrUpdate(kv.Key, kv.Value, (_, v) => v + kv.Value);
        if (counts.TryGetValue("mines", out int mn) && mn > counts["mines linked"] + counts["mines cut off"]) unlinked.Add(c.Seed);
        foreach (var kv in spent) groupTimes.Add((kv.Key, kv.Value.Wall, c.Seed, kv.Value.Cpu));
        perSeed[c.Seed] = found;
        Mark("checks");
        checkTimes.Add(sw.ElapsedMilliseconds - genMs);
    })).Wait();
    if (opts.TryGetValue("holds", out var holdsPath)) File.WriteAllLines(holdsPath, holds.Order(StringComparer.Ordinal));
    var t = times.OrderBy(x => x.Item1).ToArray();
    var ct = checkTimes.OrderBy(x => x).ToArray();
    string checkPart = ct.Length > 0 ? $", checks median {ct[ct.Length / 2]} ms, max {ct[^1]} ms" : "";
    string summary = $"{count} seeds at {size}x{size}: median {t[t.Length / 2].Item1} ms, max {t[^1].Item1} ms (seed {t[^1].Item2}: {t[^1].Item3}){checkPart}, {{violations}}{(cacheable ? $", world cache: {rockHits} rock and {groundHits} ground loads" : "")}";
    foreach (var g in stages.GroupBy(s => s.Item1).OrderBy(g => Array.IndexOf(order, g.Key)))
    {
        var ms = g.Select(s => s.Item2).OrderBy(x => x).ToArray();
        Console.WriteLine($"  {g.Key,-10} median {ms[ms.Length / 2],7:F1} ms, max {ms[^1],7:F1} ms, {g.Average(s => s.Item3) / 1048576,7:F1} MB allocated, {Processor(g.Select(s => s.Item4))}");
    }
    if (checks) Console.WriteLine($"  check groups: {(groups == null ? "all" : string.Join(",", WorldChecks.Groups.Where(groups.Contains)))}");
    foreach (var g in groupTimes.GroupBy(s => s.Item1).OrderBy(g => g.Key == "features" ? -1 : Array.IndexOf(WorldChecks.Groups, g.Key)))
    {
        var ms = g.OrderBy(s => s.Item2).ToArray();
        Console.WriteLine($"    {g.Key,-10} median {ms[ms.Length / 2].Item2,8:F1} ms, max {ms[^1].Item2,8:F1} ms (seed {ms[^1].Item3}), {Processor(g.Select(s => s.Item4))}");
    }
    if (tallies.TryGetValue("mines", out int mines)) Console.WriteLine($"  mines: {tallies["mines linked"]}/{mines} linked to the road net, {tallies["mines cut off"]} cut off by water{(unlinked.IsEmpty ? "" : $", unlinked on dry land in seeds {string.Join(",", unlinked.OrderBy(x => x))}")}");
    if (tallies.TryGetValue("towns", out int townCount)) Console.WriteLine($"  outlines: {townCount} towns, {tallies.GetValueOrDefault("towns irregular")} irregular, outline/hull area {tallies.GetValueOrDefault("towns outline/hull area x100") / 100.0 / townCount:F2}; walls {tallies.GetValueOrDefault("towns ring walled")} ring, {tallies.GetValueOrDefault("towns unwalled")} none, {tallies.GetValueOrDefault("towns missing a wall")} of {tallies.GetValueOrDefault("towns asking a wall")} asked for missing");
    if (tallies.TryGetValue("lighthouse towns", out int lightTowns)) Console.WriteLine($"  landmarks: {tallies["lighthouses"]}/{lightTowns} lighthouse towns lit on the shore");
    var works = tallies.Where(f => f.Key.StartsWith(WorldChecks.WorkKey, StringComparison.Ordinal)).Select(f => (Name: f.Key[WorldChecks.WorkKey.Length..], Planned: f.Value)).OrderBy(f => f.Name, StringComparer.Ordinal).ToArray();
    if (works.Length > 0) Console.WriteLine($"  town works placed of planned: {string.Join(", ", works.Select(f => $"{f.Name} {tallies.GetValueOrDefault(WorldChecks.WorkPlacedKey + f.Name)}/{f.Planned}"))}");
    var features = tallies.Where(f => f.Key.StartsWith(WorldChecks.FoundKey, StringComparison.Ordinal)).Select(f => (Name: f.Key[WorldChecks.FoundKey.Length..], Seeds: f.Value)).OrderBy(f => f.Name, StringComparer.Ordinal).ToArray();
    if (features.Length > 0)
    {
        Console.WriteLine($"  features found in N of {count} seeds: {string.Join(", ", features.Where(f => f.Seeds > 0).Select(f => $"{f.Name} {f.Seeds}"))}");
        if (features.Any(f => f.Seeds == 0)) Console.WriteLine($"  WARN features found in none of {count} seeds: {string.Join(", ", features.Where(f => f.Seeds == 0).Select(f => f.Name))}");
    }
    Console.WriteLine($"  fallbacks: {string.Join(", ", Enumerable.Range(0, Fallbacks.FallbackKinds).Select(k => $"{Fallbacks.Names[k]} {Fallbacks.Get(k)}"))}");
    WorkReport.Print(tallies, seedList, size, Opt("work-baseline", ""), Opt("work-out", ""), Opt("work-sets", ""));
    var list = Opt("violations", "");
    if (list != "") File.WriteAllLines(list, perSeed.OrderBy(p => p.Key).SelectMany(p => p.Value.Select(v => $"seed {p.Key}: {v}")));
    return new("sweep", size, true, groups == null, 30, new(perSeed), summary);
}

Dictionary<string, object> Metrics(GeneratedWorld w, List<BiomeDef> defs, long ms, List<string> violations)
{
    int n = w.Config.Size, land = w.Sea.Dense().Count(s => !s);
    float riverKm = w.Water.Rivers.Sum(r => (r.Cells.Count - 1) * w.Config.CellMeters) / 1000f;
    var shares = new Dictionary<string, float>();
    foreach (var d in defs) shares[d.Id] = 0;
    if (w.Biome != null) for (int i = 0; i < n * n; i++) if (w.Biome[i] >= 0) shares[defs[w.Biome[i]].Id] += 100f / land;
    return new()
    {
        ["seed"] = w.Config.Seed, ["generatorVersion"] = WorldConfig.GeneratorVersion, ["size"] = n,
        ["kmAcross"] = n * w.Config.CellMeters / 1000f, ["ms"] = ms, ["fingerprint"] = w.Fingerprint().ToString("x16", CultureInfo.InvariantCulture),
        ["landPercent"] = MathF.Round(100f * land / (n * n), 1), ["islands"] = w.Sketch.Landmasses.Count,
        ["ranges"] = w.Sketch.Ranges.Count, ["corridors"] = w.Sketch.Corridors.Count, ["landmarks"] = w.Sketch.Landmarks.Count,
        ["sketchLakes"] = w.Sketch.Lakes.Count, ["volcanoes"] = w.Sketch.Volcanoes.Select(v => string.Create(CultureInfo.InvariantCulture, $"{v.X:F0},{v.Z:F0}")).ToArray(),
        ["peakM"] = MathF.Round(w.Height.Max()), ["lakes"] = w.Water.Lakes.Count,
        ["largestLakeKm2"] = MathF.Round(w.Water.Lakes.Select(l => l.Cells.Count).DefaultIfEmpty(0).Max() * w.Config.CellMeters * w.Config.CellMeters / 1e6f, 2),
        ["riverSegments"] = w.Water.Rivers.Count, ["deltas"] = w.Water.Deltas.Count, ["distributaries"] = w.Water.Deltas.Sum(d => d.Heads.Count + 1), ["riverKm"] = MathF.Round(riverKm, 1),
        ["maxDischargeM3s"] = w.Water.DischargeM3s == null ? 0 : MathF.Round(w.Water.DischargeM3s.Where((q, i) => !w.Sea[i]).Max(), 1),
        ["biomePercent"] = shares.ToDictionary(kv => kv.Key, kv => MathF.Round(kv.Value, 1)),
        ["chunkSize"] = WorldChunks.Size, ["chunkChecksums"] = WorldChunks.Checksums(w).Select(s => s.ToString("x16", CultureInfo.InvariantCulture)).ToArray(),
        ["violations"] = violations,
    };
}

WorldConfig Config(ulong seed, int size) => new WorldConfig
{
    Seed = seed, Size = size, CellMeters = WorldConfig.CellMetersFor(size),
    UniformRainMm = float.Parse(Opt("rain", "0"), CultureInfo.InvariantCulture),
    PlateUplift = Opt("plates", "1") != "0",
};

void Errors(GeneratedWorld g, GeneratedWorld d)
{
    void Field(string name, float[] a, float[] b, bool relative)
    {
        double max = 0, sum = 0;
        for (int i = 0; i < a.Length; i++)
        {
            double e = Math.Abs(a[i] - b[i]);
            if (relative) e /= Math.Max(Math.Abs(a[i]), 1e-4);
            max = Math.Max(max, e);
            sum += e;
        }
        Console.WriteLine($"  {name,-14} max {max:G4}{(relative ? " (relative)" : "")}, mean {sum / a.Length:G4}");
    }
    void Exact<T>(string name, T[] a, T[] b) where T : IEquatable<T>
    {
        int bad = 0;
        for (int i = 0; i < a.Length; i++) if (!a[i].Equals(b[i])) bad++;
        Console.WriteLine($"  {name,-14} {bad} of {a.Length} cells differ");
    }
    Console.WriteLine($"decoded vs generated, scale {d.HeightScale} ({ChunkCodes.Step(d.HeightScale):G3} m height step):");
    Field("height m", g.Height, d.Height, false);
    int cells = g.Config.Size * g.Config.Size;
    Field("water m", Enumerable.Range(0, cells).Select(g.Surface).ToArray(), Enumerable.Range(0, cells).Select(d.Surface).ToArray(), false);
    Field("temperature C", g.Climate.TemperatureC.Nodes, d.Climate.TemperatureC.Nodes, false);
    Field("rain mm", g.Climate.PrecipitationMm.Nodes, d.Climate.PrecipitationMm.Nodes, false);
    Exact("biome", g.Biome.Nodes, d.Biome.Nodes);
    Exact("lake id", Enumerable.Range(0, cells).Select(g.Water.Lake).ToArray(), Enumerable.Range(0, cells).Select(d.Water.Lake).ToArray());
    Exact("sea", g.Sea.Dense(), d.Sea.Dense());
    Exact("river", Enumerable.Range(0, cells).Select(g.Water.River).ToArray(), Enumerable.Range(0, cells).Select(d.Water.River).ToArray());
}

string Opt(string key, string fallback) => opts.TryGetValue(key, out var v) ? v : fallback;

static void Save(string path, (int w, int h, uint[] px) img) => Png.Write(path, img.w, img.h, img.px);

sealed record Checked(string Command, int Size, bool Sound, bool AllGroups, int Show, Dictionary<ulong, List<string>> Found, string Summary, BakeCost? Cost = null);
