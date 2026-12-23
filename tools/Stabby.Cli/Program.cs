using System.Globalization;
using System.Diagnostics;
using System.Text.Json;
using Stabby.Cache;
using Stabby.Cli;
using Stabby.Content;
using Stabby.World;

var opts = ParseArgs(args.Skip(1).ToArray());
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
    case "compose": return Compose();
    case "ledger": return LedgerRun();
    case "sections": return SectionsRun();
    case "footprint": return FootprintRun();
    case "geology": return GeologyRun();
    case "known": return Known();
    case "scenarios": return opts.ContainsKey("scan") ? ScanScenarios() : RunScenarios();
    default:
        Console.WriteLine("usage: stabby gen --seed N [--size 512] [--out dir] [--scale 3/2/1 by size] [--sketch file] [--rain mm]\n       stabby sweep [--from 1] [--count 100] [--seeds a,b,c] [--size 256] [--rain mm] [--jobs N] [--checks 0] [--groups a,b] [--low-while file] [--decoded 1] [--cache 0] [--known 0] [--holds file]\n       stabby known [--refresh 1]\n       stabby compose [--from 1] [--count 1] [--size 256] [--jobs 2]\n       stabby footprint [--seed 3] [--sizes 512,2048] [--worlds seed:size,...] [--jobs N] [--top 40] [--out file] [--rows file] [--log history --label x] [--table rows,rows]\n       stabby ledger [--seed 3] [--size 512] [--rates 1,2,4] [--maps 1] [--out dir]\n--rain stops after terrain and hydrology with uniform rainfall (no climate or biomes)");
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

int GeologyRun()
{
    if (opts.TryGetValue("fall-bench", out var fallDir))
    {
        ReliefBench.Falls(biomes, ContentLoader.FindContentRoot(AppContext.BaseDirectory), objects, caves, fallDir, Opt("rock", "red-beds"), opts.TryGetValue("sets", out var trialSets) ? trialSets : null, float.Parse(Opt("sheet", "0"), CultureInfo.InvariantCulture), float.Parse(Opt("base", "60"), CultureInfo.InvariantCulture), float.Parse(Opt("high", "70"), CultureInfo.InvariantCulture), ulong.Parse(Opt("seed", "3"), CultureInfo.InvariantCulture), float.Parse(Opt("step", "0.5"), CultureInfo.InvariantCulture), Opt("relief", "0") != "0", Opt("draw", "1") != "0", Console.WriteLine);
        return 0;
    }
    if (opts.TryGetValue("map", out var mapPath))
    {
        var back = WorldFile.Read(File.ReadAllBytes(mapPath), biomes, materials);
        if (opts.ContainsKey("fall-cost"))
        {
            ReliefBench.FallCost(File.ReadAllBytes(mapPath), biomes, materials, Console.WriteLine);
            return 0;
        }
        if (opts.TryGetValue("wall", out var wallPose))
        {
            WallRelief.Print(back, wallPose, Console.WriteLine);
            return 0;
        }
        if (opts.TryGetValue("mesh-view", out var viewPose))
        {
            float stepM = float.Parse(Opt("step", "1"), CultureInfo.InvariantCulture);
            ReliefBench.View(back, viewPose, Opt("png", Path.Combine("out", "mesh-view.png")), stepM, float.Parse(Opt("relief-step", Opt("step", "1")), CultureInfo.InvariantCulture), Opt("relief", "1") != "0", Opt("edits", "1") != "0",
                float.Parse(Opt("radius", "120"), CultureInfo.InvariantCulture), float.Parse(Opt("fov", "60"), CultureInfo.InvariantCulture), float.Parse(Opt("aim", "0"), CultureInfo.InvariantCulture), Console.WriteLine);
            return 0;
        }
        if (opts.TryGetValue("relief-bench", out var benchPose))
        {
            ReliefBench.Run(back, benchPose, opts.TryGetValue("flat", out var flatAt) ? flatAt : null, float.Parse(Opt("tile", "0"), CultureInfo.InvariantCulture), Console.WriteLine);
            return 0;
        }
        if (opts.TryGetValue("edits-near", out var nearArg))
        {
            var p = nearArg.Split(',').Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            foreach (var e in back.Bake.Ground.Edits)
                if (e.MaxX > p[0] - p[2] && e.MinX < p[0] + p[2] && e.MaxZ > p[1] - p[2] && e.MinZ < p[1] + p[2])
                    Console.WriteLine(FormattableString.Invariant($"shape {e.Shape} kind {e.Kind} x {e.MinX:F0}-{e.MaxX:F0} y {e.MinY:F0}-{e.MaxY:F0} z {e.MinZ:F0}-{e.MaxZ:F0}"));
            return 0;
        }
        if (opts.ContainsKey("scar-sizes"))
        {
            var sides = back.Bake.Ground.Edits.Where(e => e.Shape == FeatureEdit.Block && e.Kind == FeatureEdit.Carve).Select(e => (side: Math.Max(e.MaxX - e.MinX, Math.Max(e.MaxY - e.MinY, e.MaxZ - e.MinZ)), bound: WorldChecks.ScarBound(e))).OrderBy(v => v.side).ToArray();
            float At(double q) => sides.Length == 0 ? 0f : sides[Math.Min(sides.Length - 1, (int)(q * sides.Length))].side;
            Console.WriteLine(FormattableString.Invariant($"scars {sides.Length}: over 30 m {sides.Count(v => v.side > 30f)}, over 50 m {sides.Count(v => v.side > 50f)}; p50/p90/p99/p99.9 {At(0.5):F0}/{At(0.9):F0}/{At(0.99):F0}/{At(0.999):F0} m; over bound {sides.Count(v => v.side > v.bound)}"));
            if (opts.TryGetValue("scar-near", out var near))
            {
                var xz = near.Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                foreach (var e in back.Bake.Ground.Edits.Where(e => e.Shape == FeatureEdit.Block && e.Kind == FeatureEdit.Carve && Math.Abs(0.5f * (e.MinX + e.MaxX) - xz[0]) < xz[2] && Math.Abs(0.5f * (e.MinZ + e.MaxZ) - xz[1]) < xz[2]).OrderByDescending(e => Math.Max(e.MaxX - e.MinX, Math.Max(e.MaxY - e.MinY, e.MaxZ - e.MinZ))).Take(6))
                    Console.WriteLine(FormattableString.Invariant($"  scar at {0.5f * (e.MinX + e.MaxX):F0},{0.5f * (e.MinY + e.MaxY):F0},{0.5f * (e.MinZ + e.MaxZ):F0} box {e.MaxX - e.MinX:F0}x{e.MaxY - e.MinY:F0}x{e.MaxZ - e.MinZ:F0} size {e.Coarse:F1} thin {e.W:F1}"));
            }
            return 0;
        }
        if (opts.TryGetValue("steep-chunks", out var steepArg))
        {
            WallRelief.Steep(back, steepArg, Console.WriteLine);
            return 0;
        }
        if (opts.TryGetValue("find-walls", out var avoid))
        {
            WallRelief.Find(back, avoid, Console.WriteLine);
            return 0;
        }
        if (opts.TryGetValue("clusters", out var clusterAt))
        {
            WallRelief.Clusters(back, clusterAt, Console.WriteLine);
            return 0;
        }
        if (opts.ContainsKey("ripple"))
        {
            float ripple = WorldChecks.WallRipple(back, new TerrainDetail(back), out float plain, out int steep);
            Console.WriteLine(FormattableString.Invariant($"ripple {ripple:F4} cell drops against {plain:F4} for bilinear, median of {steep} steep cells"));
            return 0;
        }
        if (opts.TryGetValue("line", out var line))
        {
            var p = line.Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
            float cm = back.Config.CellMeters, len = (float)Math.Sqrt((p[2] - p[0]) * (p[2] - p[0]) + (p[3] - p[1]) * (p[3] - p[1]));
            int steps = (int)(len / cm);
            var hs = new List<string>();
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)Math.Max(1, steps);
                int cx = (int)Math.Round((p[0] + t * (p[2] - p[0])) / cm), cz = (int)Math.Round((p[1] + t * (p[3] - p[1])) / cm);
                hs.Add(back.Height[cz * back.Config.Size + cx].ToString("F1", CultureInfo.InvariantCulture));
            }
            Console.WriteLine($"cell {cm} m: " + string.Join(" ", hs));
            return 0;
        }
        if (opts.ContainsKey("boulders"))
        {
            var detail = new TerrainDetail(back);
            var edits = back.Bake.Ground.Edits;
            var scars = edits.Where(e => e.Shape == FeatureEdit.Block && e.Kind == FeatureEdit.Carve).ToArray();
            const float bin = 64f;
            var grid = new Dictionary<(int, int), List<int>>();
            for (int i = 0; i < scars.Length; i++)
            {
                var key = ((int)(scars[i].P / bin), (int)(scars[i].D / bin));
                if (!grid.TryGetValue(key, out var l)) grid[key] = l = new List<int>();
                l.Add(i);
            }
            var thins = new List<float>();
            var spans = new List<float>();
            var above = new List<float>();
            var rises = new List<float>();
            var riseShare = new List<float>();
            var dist = new List<float>();
            var beyond = new List<float>();
            var past = new List<float>();
            float repose = back.Config.ReposeSlope;
            var per = new Dictionary<int, int>();
            foreach (var b in edits)
            {
                if (b.Shape != FeatureEdit.Block || b.Kind != FeatureEdit.Add) continue;
                RockSlabs.Shape(b, detail, out float thin, out float span, out float low, out float high, out float rise);
                rises.Add(rise);
                riseShare.Add(Math.Clamp(rise / Math.Max(1e-3f, thin), 0f, 2f));
                float g = detail.Sample(b.P, b.D);
                thins.Add(thin);
                spans.Add(span);
                above.Add(Math.Clamp((high - g) / Math.Max(1e-3f, high - low), 0f, 1f));
                int best = -1;
                float bd = float.MaxValue;
                for (int ring = 0; ring <= 8 && best < 0; ring++)
                    for (int gx = -ring; gx <= ring; gx++)
                        for (int gz = -ring; gz <= ring; gz++)
                        {
                            if (Math.Max(Math.Abs(gx), Math.Abs(gz)) != ring) continue;
                            if (!grid.TryGetValue(((int)(b.P / bin) + gx, (int)(b.D / bin) + gz), out var l)) continue;
                            foreach (int i in l)
                            {
                                float dx = scars[i].P - b.P, dz = scars[i].D - b.D, d2 = dx * dx + dz * dz;
                                if (d2 < bd) { bd = d2; best = i; }
                            }
                        }
                dist.Add(best < 0 ? float.PositiveInfinity : (float)Math.Sqrt(bd));
                if (best >= 0)
                {
                    float len = (float)Math.Sqrt(bd), ux = len > 0f ? (b.P - scars[best].P) / len : 0f, uz = len > 0f ? (b.D - scars[best].D) / len : 0f, foot = len, last = 0f;
                    for (float t = 0f; t < len; t += 1f)
                    {
                        float x = scars[best].P + t * ux, z = scars[best].D + t * uz;
                        float sx = (detail.Sample(x + 2f, z) - detail.Sample(x - 2f, z)) / 4f, sz = (detail.Sample(x, z + 2f) - detail.Sample(x, z - 2f)) / 4f;
                        bool steep = sx * sx + sz * sz > repose * repose;
                        if (!steep && foot >= len) foot = t;
                        if (steep) last = t;
                    }
                    beyond.Add(len - Math.Min(foot, len));
                    past.Add(len - last);
                }
                if (best >= 0) per[best] = per.GetValueOrDefault(best) + 1;
            }
            string Q(List<float> v)
            {
                var o = v.OrderBy(x => x).ToList();
                return string.Join(" ", Enumerable.Range(0, 6).Select(k => (Name: "p10 p25 p50 p75 p90 p99".Split(' ')[k], At: (k < 5 ? (k == 0 ? 10 : k * 25 - (k == 4 ? 10 : 0)) : 99) / 100.0)).Select(p => $"{p.Name} {o[(int)(p.At * (o.Count - 1))]:F1}"));
            }
            Console.WriteLine($"boulders {thins.Count}, scars {scars.Length}, scars with pieces {per.Count}");
            Console.WriteLine($"  shortest side m: {Q(thins)}");
            Console.WriteLine($"  longest span m: {Q(spans)}");
            Console.WriteLine($"  share of height above ground: {Q(above)}");
            Console.WriteLine($"  top above local ground m: {Q(rises)}");
            Console.WriteLine($"  top above local ground over shortest side: {Q(riseShare)}");
            Console.WriteLine($"  distance to nearest scar m: {Q(dist)}");
            Console.WriteLine($"  beyond first gentle ground m: {Q(beyond)}");
            Console.WriteLine($"  beyond last steep ground m: {Q(past)}");
            Console.WriteLine($"  pieces per scar with pieces: {Q(per.Values.Select(v => (float)v).ToList())}");
            Console.WriteLine($"  longest span over 4 m: {spans.Count(v => v > 4f)}, over 8 m: {spans.Count(v => v > 8f)}");
            if (opts.TryGetValue("focus", out var scarAt))
            {
                var sp = scarAt.Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
                foreach (var sc in scars.Where(e => (e.P - sp[0]) * (e.P - sp[0]) + (e.D - sp[1]) * (e.D - sp[1]) < 150f * 150f).OrderByDescending(e => e.W).Take(3))
                {
                    float gx = detail.Sample(sc.P + 4f, sc.D) - detail.Sample(sc.P - 4f, sc.D), gz = detail.Sample(sc.P, sc.D + 4f) - detail.Sample(sc.P, sc.D - 4f), gl = MathF.Sqrt(gx * gx + gz * gz);
                    if (!(gl > 0f)) continue;
                    float cx = sc.P - 40f * gx / gl, cz = sc.D - 40f * gz / gl, cy = Math.Max(sc.T, detail.Sample(cx, cz) + 2.5f);
                    float dx = sc.P - cx, dy = sc.T - cy, dz = sc.D - cz, dl = MathF.Sqrt(dx * dx + dy * dy + dz * dz), yaw = MathF.Atan2(dx, dz), pitch = -MathF.Asin(dy / dl);
                    Console.WriteLine($"  scar thin {sc.W:F1} R {sc.R:F2} F {sc.F:F2} at {sc.P:F0},{sc.T:F0},{sc.D:F0}: {cx:F0} {cy:F0} {cz:F0} {MathF.Cos(yaw / 2) * MathF.Sin(pitch / 2):F5} {MathF.Sin(yaw / 2) * MathF.Cos(pitch / 2):F5} {-MathF.Sin(yaw / 2) * MathF.Sin(pitch / 2):F5} {MathF.Cos(yaw / 2) * MathF.Cos(pitch / 2):F5}");
                }
            }
            var fields = edits.Where(e => e.Shape == FeatureEdit.Block && e.Kind == FeatureEdit.Add).GroupBy(e => ((int)(e.P / 40f), (int)(e.D / 40f))).OrderByDescending(g => g.Count()).ToList();
            var shown = new List<(float X, float Z)>();
            foreach (var f in fields)
            {
                if (shown.Count >= 8) break;
                float fx = f.Average(e => e.P), fz = f.Average(e => e.D);
                if (opts.TryGetValue("focus", out var focus) && focus.Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray() is var fp && (fp[0] - fx) * (fp[0] - fx) + (fp[1] - fz) * (fp[1] - fz) > 150f * 150f) continue;
                if (shown.Any(p => (p.X - fx) * (p.X - fx) + (p.Z - fz) * (p.Z - fz) < 300f * 300f)) continue;
                float gx = detail.Sample(fx + 2f, fz) - detail.Sample(fx - 2f, fz), gz = detail.Sample(fx, fz + 2f) - detail.Sample(fx, fz - 2f), gl = MathF.Sqrt(gx * gx + gz * gz);
                if (!(gl > 0f)) continue;
                float Slope(float x, float z) => MathF.Sqrt(MathF.Pow(detail.Sample(x + 2f, z) - detail.Sample(x - 2f, z), 2) + MathF.Pow(detail.Sample(x, z + 2f) - detail.Sample(x, z - 2f), 2)) / 4f;
                float cx = 0f, cz = 0f, slope = float.MaxValue;
                for (float far = 20f; far <= 60f; far += 5f)
                    for (int turn = -2; turn <= 2; turn++)
                    {
                        float ux = gx / gl + 0.3f * turn * gz / gl, uz = gz / gl - 0.3f * turn * gx / gl, ul = MathF.Sqrt(ux * ux + uz * uz), x = fx - far * ux / ul, z = fz - far * uz / ul, sl = Slope(x, z);
                        if (sl < slope) { slope = sl; cx = x; cz = z; }
                    }
                float cy = detail.Sample(cx, cz) + 2.5f, ty = detail.Sample(fx, fz) + 1f;
                if (opts.TryGetValue("sun", out var sun) && sun.Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray() is var sv && ((cx - fx) * sv[0] + (cz - fz) * sv[1]) / MathF.Sqrt((cx - fx) * (cx - fx) + (cz - fz) * (cz - fz)) < 0.5f) continue;
                if (opts.TryGetValue("below", out var below) && ty > float.Parse(below, CultureInfo.InvariantCulture)) continue;
                float dx = fx - cx, dy = ty - cy, dz = fz - cz, dl = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
                float yaw = MathF.Atan2(dx, dz), pitch = -MathF.Asin(dy / dl);
                float qx = MathF.Cos(yaw / 2) * MathF.Sin(pitch / 2), qy = MathF.Sin(yaw / 2) * MathF.Cos(pitch / 2), qz = -MathF.Sin(yaw / 2) * MathF.Sin(pitch / 2), qw = MathF.Cos(yaw / 2) * MathF.Cos(pitch / 2);
                Console.WriteLine($"  field {f.Count()} pieces at {fx:F0},{fz:F0}; camera slope {slope:F2}: {cx:F0} {cy:F0} {cz:F0} {qx:F5} {qy:F5} {qz:F5} {qw:F5}");
                shown.Add((fx, fz));
            }
            return 0;
        }
        if (opts.TryGetValue("walls", out var wallArg))
        {
            float minStep = float.Parse(wallArg, CultureInfo.InvariantCulture), cm = back.Config.CellMeters, bin = 400;
            int n = back.Config.Size;
            var bins = new Dictionary<(int, int), (int Count, float Top)>();
            for (int z = 1; z < n - 1; z++)
                for (int x = 1; x < n - 1; x++)
                {
                    float hc = back.Height[z * n + x], step = Math.Max(Math.Abs(hc - back.Height[z * n + x + 1]), Math.Abs(hc - back.Height[(z + 1) * n + x]));
                    if (step < minStep) continue;
                    var key = ((int)(x * cm / bin), (int)(z * cm / bin));
                    bins.TryGetValue(key, out var v);
                    bins[key] = (v.Count + 1, Math.Max(v.Top, hc));
                }
            foreach (var kv in bins.OrderByDescending(b => b.Value.Count).Take(12))
                Console.WriteLine($"wall bin x {kv.Key.Item1 * bin + bin / 2} z {kv.Key.Item2 * bin + bin / 2}: {kv.Value.Count} cells, top {kv.Value.Top:F0} m");
            return 0;
        }
        float r = float.Parse(Opt("r", "400"), CultureInfo.InvariantCulture);
        foreach (var pt in Opt("at", "0,0").Split(';'))
        {
            var xz = pt.Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
            var near = back.Bake.Ground.Edits.Where(e => Math.Max(Math.Abs((e.Ax + e.Bx) / 2 - xz[0]), Math.Abs((e.Az + e.Bz) / 2 - xz[1])) <= r).ToList();
            Console.WriteLine($"edits within {r:F0} m of {pt}: {near.Count}");
            foreach (var g in near.GroupBy(e => (e.Kind, e.Shape)).OrderBy(g => g.Key.Shape))
                Console.WriteLine($"  kind {g.Key.Kind} shape {g.Key.Shape}: {g.Count()}, y {g.Min(e => Math.Min(e.Ay, e.By)):F0}..{g.Max(e => Math.Max(e.Ay, e.By)):F0}, extent {g.Max(e => Math.Max(Math.Abs(e.Bx - e.Ax), Math.Abs(e.Bz - e.Az))):F0} m");
            if (opts.ContainsKey("falls"))
                foreach (var f in near.Where(e => e.Shape == FeatureEdit.Fall).Take(8))
                    Console.WriteLine($"  fall at {f.Ax:F0},{f.Ay:F0},{f.Az:F0}");
        }
        return 0;
    }
    var c = Config(ulong.Parse(Opt("seed", "3"), CultureInfo.InvariantCulture), int.Parse(Opt("size", "256"), CultureInfo.InvariantCulture));
    var sw = Stopwatch.StartNew();
    var w = WorldGenerator.Generate(c, biomes, materials, null, null, objects, caves);
    Console.WriteLine($"generated in {sw.ElapsedMilliseconds} ms");
    GeologyReport.Print(w, Console.WriteLine, opts.GetValueOrDefault("at"));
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

Checked Bake()
{
    var c = Config(ulong.Parse(Opt("seed", "1"), CultureInfo.InvariantCulture), int.Parse(Opt("size", "512"), CultureInfo.InvariantCulture));
    float density = float.Parse(Opt("density", "1"), CultureInfo.InvariantCulture);
    objects.ScaleDensity(density);
    var path = Opt("out", Path.Combine("out", "maps", $"seed{c.Seed}-{c.Size}{(density == 1f ? "" : "-d" + density.ToString("0.###", CultureInfo.InvariantCulture))}.stabbymap"));
    var sw = Stopwatch.StartNew();
    var sketch = opts.TryGetValue("sketch", out var sketchPath) ? SketchFile.Read(File.ReadAllText(sketchPath), c) : null;
    var stages = new List<string>();
    long last = 0;
    var w = WorldGenerator.Generate(c, biomes, materials, sketch, s => { long t = sw.ElapsedMilliseconds; stages.Add($"{s} {t - last}"); last = t; }, objects, caves);
    long genMs = sw.ElapsedMilliseconds;
    Console.WriteLine("stage ms: " + string.Join(", ", stages));
    var violations = WorldChecks.Run(w, WorldChecks.Unplaced, null);
    sw.Restart();
    var files = ContentBytes();
    ulong hash = WorldFile.ContentHash(files[0], files[1], files[5]);
    var raised = WorldFile.Read(WorldFile.Write(w), biomes, materials);
    long decodeMs = sw.ElapsedMilliseconds;
    if (opts.ContainsKey("errors")) Errors(w, raised);
    raised.ReadyToPlace(objects, caves);
    sw.Restart();
    int mound = Mound.Raise(raised);
    var played = WorldFile.Read(WorldFile.Write(raised, hash, mound, null), biomes, materials).ReadyToPlace(objects, caves);
    float cm = played.Config.CellMeters, spawnX = mound >= 0 ? mound % played.Config.Size * cm : float.NaN, spawnZ = mound >= 0 ? mound / played.Config.Size * cm : float.NaN;
    var ground = GroundBake.Run(played, GroundBake.KeyOf(files, density), true, out _, spawnX: spawnX, spawnZ: spawnZ);
    long groundMs = sw.ElapsedMilliseconds + decodeMs;
    sw.Restart();
    var bytes = WorldFile.Write(played, hash, mound, ground);
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
    File.WriteAllBytes(path, bytes);
    long saveMs = sw.ElapsedMilliseconds;
    sw.Restart();
    violations.AddRange(WorldChecks.Run(played, ground.Edits, ground.Caves, ground.Discoveries, ground.Roads).Select(v => "baked: " + v));
    long checkMs = sw.ElapsedMilliseconds;
    sw.Restart();
    var srcDir = Path.Combine(ContentLoader.FindContentRoot(AppContext.BaseDirectory), "..", "src", "Stabby.World");
    var meshPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, MeshBake.FileName);
    var meshBytes = MeshBake.Build(objects, MeshBake.CodeKey(Directory.GetFiles(srcDir, "*.cs").Select(f => (Path.GetFileName(f), File.ReadAllBytes(f)))));
    File.WriteAllBytes(meshPath, meshBytes);
    long meshMs = sw.ElapsedMilliseconds;
    sw.Restart();
    var back = WorldFile.Read(File.ReadAllBytes(path), biomes, materials);
    long readMs = sw.ElapsedMilliseconds;
    bool same = back.Bake.Sums.SequenceEqual(WorldChunks.Checksums(played)) && back.Bake.Mound == mound && back.Bake.Ground != null
        && back.Bake.Ground.Edits.Length == ground.Edits.Length && back.Bake.Ground.Field != null;
    return new("bake", c.Size, same, true, 10, new() { [c.Seed] = violations }, $"seed {c.Seed} size {c.Size}: generated in {genMs} ms, mound and ground in {groundMs} ms, {bytes.Length / 1024} KB saved in {saveMs} ms, reads back in {readMs} ms{(same ? "" : " WITH DIFFERENCES")}, object meshes {meshBytes.Length / 1024} KB in {meshMs} ms, baked world checked in {checkMs} ms, {{violations}} -> {path}");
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
    var stages = new System.Collections.Concurrent.ConcurrentBag<(string, double, long)>();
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
    var groupTimes = new System.Collections.Concurrent.ConcurrentBag<(string, double, ulong)>();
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
        double last = 0;
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        void Mark(string name)
        {
            double now = sw.Elapsed.TotalMilliseconds;
            long b = GC.GetAllocatedBytesForCurrentThread();
            stages.Add((name, now - last, b - bytes));
            (last, bytes) = (now, b);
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
        var spent = new Dictionary<string, double>();
        var counts = new Dictionary<string, int>();
        var found = WorldChecks.Run(w, groups, spent, creatures, counts, detail, rock);
        if (opts.ContainsKey("holds") && (detail ?? new TerrainDetail(w)).HasDunes) counts[WorldChecks.FoundKey + "dunes"] = 1;
        if (opts.ContainsKey("holds")) holds.Add($"{c.Seed}:{size}\t{string.Join(", ", counts.Where(f => f.Value > 0 && f.Key.StartsWith(WorldChecks.FoundKey, StringComparison.Ordinal)).Select(f => f.Key[WorldChecks.FoundKey.Length..]).Order())}");
        foreach (var kv in counts) tallies.AddOrUpdate(kv.Key, kv.Value, (_, v) => v + kv.Value);
        if (counts.TryGetValue("mines", out int mn) && mn > counts["mines linked"] + counts["mines cut off"]) unlinked.Add(c.Seed);
        foreach (var kv in spent) groupTimes.Add((kv.Key, kv.Value, c.Seed));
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
        Console.WriteLine($"  {g.Key,-10} median {ms[ms.Length / 2],7:F1} ms, max {ms[^1],7:F1} ms, {g.Average(s => s.Item3) / 1048576,7:F1} MB allocated");
    }
    if (checks) Console.WriteLine($"  check groups: {(groups == null ? "all" : string.Join(",", WorldChecks.Groups.Where(groups.Contains)))}");
    foreach (var g in groupTimes.GroupBy(s => s.Item1).OrderBy(g => g.Key == "features" ? -1 : Array.IndexOf(WorldChecks.Groups, g.Key)))
    {
        var ms = g.OrderBy(s => s.Item2).ToArray();
        Console.WriteLine($"    {g.Key,-10} median {ms[ms.Length / 2].Item2,8:F1} ms, max {ms[^1].Item2,8:F1} ms (seed {ms[^1].Item3})");
    }
    if (tallies.TryGetValue("mines", out int mines)) Console.WriteLine($"  mines: {tallies["mines linked"]}/{mines} linked to the road net, {tallies["mines cut off"]} cut off by water{(unlinked.IsEmpty ? "" : $", unlinked on dry land in seeds {string.Join(",", unlinked.OrderBy(x => x))}")}");
    if (tallies.TryGetValue("towns", out int townCount)) Console.WriteLine($"  outlines: {tallies["towns shaped by terrain"]}/{townCount} towns shaped by terrain, {tallies.GetValueOrDefault("towns irregular")} irregular, outline/hull area {tallies.GetValueOrDefault("towns outline/hull area x100") / 100.0 / townCount:F2}; walls {tallies.GetValueOrDefault("towns ring walled")} ring, {tallies.GetValueOrDefault("towns part walled")} partial, {tallies.GetValueOrDefault("towns unwalled")} none");
    if (tallies.TryGetValue("lighthouse towns", out int lightTowns)) Console.WriteLine($"  landmarks: {tallies["lighthouses"]}/{lightTowns} lighthouse towns lit on the shore");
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
    int n = w.Config.Size, land = w.Sea.Count(s => !s);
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
    Exact("sea", g.Sea, d.Sea);
    Exact("river", Enumerable.Range(0, cells).Select(g.Water.River).ToArray(), Enumerable.Range(0, cells).Select(d.Water.River).ToArray());
}

string Opt(string key, string fallback) => opts.TryGetValue(key, out var v) ? v : fallback;

static Dictionary<string, string> ParseArgs(string[] a)
{
    var d = new Dictionary<string, string>();
    for (int i = 0; i + 1 < a.Length; i += 2) d[a[i].TrimStart('-')] = a[i + 1];
    return d;
}

static void Save(string path, (int w, int h, uint[] px) img) => Png.Write(path, img.w, img.h, img.px);

sealed record Checked(string Command, int Size, bool Sound, bool AllGroups, int Show, Dictionary<ulong, List<string>> Found, string Summary);
