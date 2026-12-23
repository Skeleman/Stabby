using System.Collections.Concurrent;
using System.Diagnostics;
using Stabby.Content;
using Xunit.Abstractions;

namespace Stabby.World.Tests;

sealed record Want(string What, int Size, Func<TestWorlds.Placed, bool> Has)
{
    public ulong Seed => TestSeeds.SeedOf(this);
}

public sealed class PreconditionUnmet(string message) : Xunit.Sdk.XunitException("PRECONDITION UNMET: " + message);

static class TestSeeds
{
    public static bool Scanning => Environment.GetEnvironmentVariable("STABBY_SCAN") == "1" || Environment.GetEnvironmentVariable("STABBY_PINS") == "1";
    public static readonly Dictionary<int, ulong> Last = new() { [256] = 64, [512] = 64, [1024] = 16 };

    public static readonly Want RoadTunnel = new("a road tunnel", 1024, p => p.Roads.Any(s => s.Kind == RoadSegment.Tunnel));
    public static readonly Want Cenotes = new("two to four cenotes", 1024, p => p.Edits.Count(e => e.Shape == FeatureEdit.Cenote) is >= 2 and <= 4);

    public static IEnumerable<Want> All => Names.Value.Keys;
    static readonly Lazy<Dictionary<Want, string>> Names = new(() =>
    {
        var names = new Dictionary<Want, string>(ReferenceEqualityComparer.Instance);
        foreach (var f in typeof(TestSeeds).GetFields().Where(f => f.FieldType == typeof(Want))) names[(Want)f.GetValue(null)!] = f.Name;
        return names;
    });
    static readonly object Gate = new(), LogGate = new();
    static readonly IFormatProvider Inv = System.Globalization.CultureInfo.InvariantCulture;
    static Dictionary<string, (int Size, ulong Seed)>? pins, old;
    static (int Size, ulong Seed, ulong Hash)? output;
    static readonly HashSet<string> Same = new(), Older = new();
    static string fileGen = "none";
    static readonly ConcurrentDictionary<string, Lazy<bool>> Scans = new();
    static string Repo => Path.GetDirectoryName(ContentLoader.FindContentRoot(AppContext.BaseDirectory))!;
    public static string PinFile => Path.Combine(Repo, "tests", "Stabby.World.Tests", "seed-pins.txt");

    public static string NameOf(Want w) => Names.Value[w];

    public static ulong SeedOf(Want w)
    {
        if (Pinned(w) is ulong s) return s;
        if (!Scanning) throw new PreconditionUnmet($"pin {NameOf(w)} ({w.What} at {w.Size}) is stale for generator {WorldConfig.GeneratorVersion}; run tools/scripts/pins.sh (check.sh runs it when seed-pins.txt is stale)");
        var group = $"{w.Size}";
        _ = Scans.GetOrAdd(group, g => new Lazy<bool>(() => Scan(All.Where(x => x.Size == w.Size).ToList()))).Value;
        return Pinned(w) ?? throw new PreconditionUnmet($"no seed 1-{Last[w.Size]} at {w.Size} has {w.What}; the feature is lost");
    }

    public static TestWorlds.Placed Pin(Want w)
    {
        ulong seed = SeedOf(w);
        var p = TestWorlds.Place(seed, w.Size);
        if (Holds(w, p)) return p;
        var name = NameOf(w);
        if (!Scanning) throw new PreconditionUnmet($"pin {name}: seed {seed} at {w.Size} no longer has {w.What} under generator {WorldConfig.GeneratorVersion}; run tools/scripts/pins.sh {name}");
        _ = Scans.GetOrAdd("stale " + name, _ => new Lazy<bool>(() =>
        {
            lock (Gate) { pins!.Remove(name); old![name] = (w.Size, seed); Same.Add(name); }
            Log([$"WARN pin {name}: seed {seed} at {w.Size} no longer has {w.What} under generator {WorldConfig.GeneratorVersion}; rescanned"]);
            return Scan([w]);
        })).Value;
        p = TestWorlds.Place(SeedOf(w), w.Size);
        if (!w.Has(p)) throw new PreconditionUnmet($"rescanned seed {p.Seed} at {w.Size} has no {w.What}");
        return p;
    }

    public static (int Size, ulong Seed, ulong Hash)? PinnedOutput()
    {
        lock (Gate) { Load(); return output; }
    }

    public static void PinOutput()
    {
        if (PinnedOutput() != null) return;
        var hash = TestWorlds.Default.W.OutputFingerprint();
        lock (Gate)
        {
            output ??= (TestWorlds.DefaultSize, TestWorlds.DefaultSeed, hash);
            Save();
        }
    }

    public static void Forget()
    {
        lock (Gate)
        {
            Load();
            foreach (var (k, v) in pins!) { old![k] = v; Same.Add(k); }
            pins.Clear();
        }
        Scans.Clear();
    }

    public static void ScanGroupsTogether()
    {
        var firsts = All.GroupBy(w => w.Size).Select(g => g.First()).OrderByDescending(w => w.Size).ToList();
        Parallel.ForEach(firsts, new ParallelOptions { MaxDegreeOfParallelism = firsts.Count }, w =>
        {
            try { _ = SeedOf(w); }
            catch (PreconditionUnmet) { }
        });
    }

    static bool Holds(Want w, TestWorlds.Placed p)
    {
        try { return w.Has(p); }
        catch (Exception) { return false; }
    }

    static ulong? Pinned(Want w)
    {
        lock (Gate)
        {
            Load();
            return pins!.TryGetValue(NameOf(w), out var p) && p.Size == w.Size ? p.Seed : null;
        }
    }

    static ulong? Was(Want w)
    {
        lock (Gate)
        {
            Load();
            return old!.TryGetValue(NameOf(w), out var p) && p.Size == w.Size ? p.Seed : null;
        }
    }

    static void Load()
    {
        if (pins != null) return;
        pins = new(); old = new();
        if (!File.Exists(PinFile)) return;
        var lines = File.ReadAllLines(PinFile);
        if (lines.Length > 0 && lines[0].StartsWith("generator ", StringComparison.Ordinal)) fileGen = lines[0][10..];
        bool current = lines.Length > 0 && lines[0] == $"generator {WorldConfig.GeneratorVersion}";
        foreach (var line in lines.Skip(1))
        {
            var t = line.Split(' ');
            if (t.Length == 5 && t[0] == "output") { if (t[1] == $"{WorldConfig.GeneratorVersion}") output = (int.Parse(t[2], Inv), ulong.Parse(t[3], Inv), ulong.Parse(t[4], System.Globalization.NumberStyles.HexNumber, Inv)); }
            else if (t.Length == 4 && t[0] == "old") { old.TryAdd(t[1], (int.Parse(t[2], Inv), ulong.Parse(t[3], Inv))); Older.Add(t[1]); }
            else if (t.Length == 3) (current ? pins : old)[t[0]] = (int.Parse(t[1], Inv), ulong.Parse(t[2], Inv));
        }
    }

    static void Save()
    {
        var names = Names.Value.Values.ToHashSet();
        var (now, was) = (pins!, old!);
        var lines = now.Where(e => names.Contains(e.Key)).OrderBy(e => e.Key, StringComparer.Ordinal).Select(e => $"{e.Key} {e.Value.Size} {e.Value.Seed}")
            .Concat(output is var (os, oseed, oh) ? [$"output {WorldConfig.GeneratorVersion} {os} {oseed} {oh:x16}"] : Array.Empty<string>())
            .Concat(was.Where(e => names.Contains(e.Key) && !now.ContainsKey(e.Key)).OrderBy(e => e.Key, StringComparer.Ordinal).Select(e => $"old {e.Key} {e.Value.Size} {e.Value.Seed}"));
        var tmp = PinFile + $".{Environment.ProcessId}.tmp";
        File.WriteAllText(tmp, string.Join("\n", lines.Prepend($"generator {WorldConfig.GeneratorVersion}")) + "\n");
        File.Move(tmp, PinFile, true);
    }

    static bool Scan(List<Want> wants)
    {
        wants = wants.Where(w => Pinned(w) == null).ToList();
        if (wants.Count == 0) return true;
        int size = wants[0].Size, batch = size switch { 256 => 8, 512 => 4, _ => 2 };
        ulong last = Last[size];
        var group = All.Where(x => x.Size == size).OrderBy(NameOf, StringComparer.Ordinal).ToList();
        var kept = group.Select(Pinned).Concat(group.Select(Was)).OfType<ulong>().Distinct().ToList();
        var free = kept.Concat(Shared.GetValueOrDefault(size, [])).Distinct().ToList();
        var order = free.Concat(Enumerable.Range(1, (int)last).Select(i => (ulong)i)).Distinct().ToList();
        var clock = Stopwatch.StartNew();
        long start = GC.GetTotalMemory(false), peak = start;
        var hits = new Dictionary<ulong, HashSet<Want>>();
        var open = new HashSet<Want>(wants, ReferenceEqualityComparer.Instance);
        var held = new HashSet<Want>(ReferenceEqualityComparer.Instance);
        int next = 0;
        using (new Timer(_ => Max(ref peak, GC.GetTotalMemory(false)), null, 0, 250))
            while ((open.Count > 0 || next < kept.Count) && next < order.Count)
            {
                var seeds = order.Skip(next).Take(next < kept.Count ? Math.Min(batch, kept.Count - next) : batch).ToArray();
                var hit = new ConcurrentDictionary<(Want, ulong), bool>();
                Parallel.ForEach(seeds, new ParallelOptions { MaxDegreeOfParallelism = batch }, s =>
                {
                    var placed = TestWorlds.Place(s, size);
                    foreach (var w in wants.Where(w => !held.Contains(w) || Was(w) == s))
                        if (Holds(w, placed)) hit[(w, s)] = true;
                    if (!free.Contains(s)) WorldBudget.Drop((s, size));
                });
                foreach (var s in seeds)
                {
                    hits[s] = new HashSet<Want>(wants.Where(w => hit.ContainsKey((w, s))), ReferenceEqualityComparer.Instance);
                    open.ExceptWith(hits[s]);
                    if (order.IndexOf(s) < free.Count) held.UnionWith(hits[s]);
                }
                next += seeds.Length;
                Log([$"pins: scan at {size}: {next} worlds, {clock.Elapsed.TotalSeconds:F0} s, {open.Count} open"], "pins.progress");
            }
        var found = Cover(order.Take(next).ToList(), free.Count, hits, wants);
        foreach (var w in wants)
            if (Was(w) is ulong o && hits.TryGetValue(o, out var h) && h.Contains(w)) found[w] = o;
        int fresh = found.Values.Distinct().Count(x => !free.Contains(x));
        var report = new List<string> { $"pins: generator {WorldConfig.GeneratorVersion} scan at {size} for {string.Join(",", wants.Select(NameOf))}: {next} worlds, {clock.Elapsed.TotalSeconds:F0} s, heap {start / 1e9:F1} -> peak {peak / 1e9:F1} GB; seeds {string.Join(",", found.Values.Distinct().Order())}, {fresh} beyond the shared worlds" };
        lock (Gate)
        {
            foreach (var (w, s) in found)
            {
                var name = NameOf(w);
                if (old!.TryGetValue(name, out var was) && was.Size == w.Size && s > 2 * was.Seed && s - was.Seed >= 8) report.Add($"WARN pin {name} ({w.What}) moved {was.Seed} -> {s} at {w.Size}");
                pins![name] = (w.Size, s);
            }
            Save();
        }
        report.AddRange(Moves(wants, found, size, last));
        report.AddRange(Fragile(found, hits, held, order.Take(next).ToHashSet(), size, last));
        foreach (var w in open) report.Add($"pins: no seed 1-{last} at {size} has {w.What} ({NameOf(w)})");
        Log(report);
        return true;
    }

    static List<string> Moves(List<Want> wants, Dictionary<Want, ulong> found, int size, ulong last)
    {
        var lines = new List<string>();
        int kept = 0;
        lock (Gate)
            foreach (var w in wants.OrderBy(NameOf, StringComparer.Ordinal))
            {
                var name = NameOf(w);
                ulong? was = Was(w);
                bool has = found.TryGetValue(w, out var now);
                if (was == now && has) { kept++; continue; }
                bool same = Same.Contains(name);
                var gens = same || was == null ? $"generator {WorldConfig.GeneratorVersion}" : $"generator {(Older.Contains(name) ? "before " : "")}{fileGen} -> {WorldConfig.GeneratorVersion}";
                var why = was == null ? (old!.TryGetValue(name, out var o) && o.Size != w.Size ? $"size changed from {o.Size}" : "new Want")
                    : !has ? (same ? "feature lost under the same generator (the Want, a test helper or content changed)" : "feature lost (old seed fails Has, no seed in range has it)")
                    : same ? "Want or its inputs changed (old seed fails Has under the same generator)" : "generator change (old seed fails Has, another seed has it)";
                lines.Add($"MOVE pin {name} ({w.What}) at {size}: {(was is ulong a ? a.ToString(Inv) : "none")} -> {(has ? now.ToString(Inv) : $"none in 1-{last}")}, {gens}: {why}");
            }
        if (kept > 0) lines.Insert(0, $"pins: {kept} rechecked pins at {size} hold their old seed under generator {WorldConfig.GeneratorVersion}");
        return lines;
    }

    internal static IEnumerable<string> Fragile(Dictionary<Want, ulong> found, Dictionary<ulong, HashSet<Want>> hits, HashSet<Want> held, HashSet<ulong> scanned, int size, ulong last)
    {
        bool whole = Enumerable.Range(1, (int)last).All(i => scanned.Contains((ulong)i));
        foreach (var (w, s) in found.OrderBy(e => NameOf(e.Key), StringComparer.Ordinal))
        {
            if (s > last - last / 4) yield return $"FRAGILE pin {NameOf(w)}: seed {s} is in the last quarter of 1-{last} at {size}";
            else if (whole && !held.Contains(w) && hits.Count(h => h.Key <= last && h.Value.Contains(w)) == 1) yield return $"FRAGILE pin {NameOf(w)}: seed {s} is the only one of 1-{last} at {size} with {w.What}";
        }
    }

    static Dictionary<Want, ulong> Cover(List<ulong> order, int free, Dictionary<ulong, HashSet<Want>> hits, List<Want> wants)
    {
        var found = new Dictionary<Want, ulong>(ReferenceEqualityComparer.Instance);
        foreach (var s in order.Take(free))
            foreach (var w in hits[s]) found.TryAdd(w, s);
        var left = order.Skip(free).ToList();
        while (true)
        {
            var best = left.Select(s => (s, n: hits[s].Count(w => !found.ContainsKey(w)))).Where(x => x.n > 0).OrderByDescending(x => x.n).ThenBy(x => left.IndexOf(x.s)).FirstOrDefault();
            if (best.n == 0) return found;
            foreach (var w in hits[best.s]) found.TryAdd(w, best.s);
        }
    }

    static readonly Dictionary<int, ulong[]> Shared = new() { [256] = [TestWorlds.DefaultSeed] };

    static void Max(ref long a, long v)
    {
        long c;
        while (v > (c = Interlocked.Read(ref a)) && Interlocked.CompareExchange(ref a, v, c) != c) { }
    }

    static void Log(IEnumerable<string> lines, string file = "pins.log")
    {
        var dir = Environment.GetEnvironmentVariable("STABBY_TEST_WAITLOG") is { Length: > 0 } wl ? Path.GetDirectoryName(wl)! : Path.Combine(Repo, "out");
        lock (LogGate)
        {
            Directory.CreateDirectory(dir);
            File.AppendAllLines(Path.Combine(dir, file), lines);
        }
    }

    public static bool OldLavaOnly(GeneratedWorld w)
    {
        var s = w.Materials.Surface;
        var t = w.Materials.GroundTable();
        return w.Ground.Any(g => g < t.Count && t[g].Id == s.OldLava) && !w.Ground.Any(g => g < t.Count && t[g].Id == s.FreshLava);
    }

    public static bool NaturalTunnels(CaveGraph g) => g.Edges.Count >= 2 && !Mines.IsMine(g) && !DungeonLinks.IsLink(g) && !ObjectField.IsTunnel(g);

    public static bool InnerBranch(CaveGraph g) => g.Class == "branching" && NaturalTunnels(g) && !g.Nodes.TrueForAll(n => n.Entrance);

    public static bool Wide(LiquidPool p) => p.Reach >= 4f && p.Wet.Count(q => q) >= 150;

    public static List<int> CaveChunks(FeatureEdit[] edits, ObjectField field, Func<FeatureEdit, bool> want)
    {
        float span = field.ChunkMeters;
        int across = field.ChunksAcross;
        var seen = new HashSet<int>();
        var order = new List<int>();
        foreach (var x in edits)
        {
            if (!x.CaveCarve || !want(x)) continue;
            for (float t = 0f; t <= 1f; t += 0.25f)
            {
                float px = x.Ax + (x.Bx - x.Ax) * t, pz = x.Az + (x.Bz - x.Az) * t;
                int c = Math.Min(across - 1, Math.Max(0, (int)(pz / span))) * across + Math.Min(across - 1, Math.Max(0, (int)(px / span)));
                if (seen.Add(c)) order.Add(c);
            }
        }
        return order;
    }

    public static List<ObjectInstance> CaveObjects(FeatureEdit[] edits, ObjectField field)
    {
        int across = field.ChunksAcross;
        var order = CaveChunks(edits, field, x => true);
        var chunks = new ObjectInstance[order.Count][];
        Parallel.For(0, order.Count, k => chunks[k] = field.CaveChunk(order[k] % across, order[k] / across));
        var found = new List<ObjectInstance>();
        foreach (var chunk in chunks) found.AddRange(chunk);
        return found;
    }

    public static HashSet<int> CaveKinds(TestWorlds.Placed p) => CaveObjects(p.Edits, p.Field).Select(o => p.W.Objects.Objects[o.Def].Placement.Cave).ToHashSet();

    public static HashSet<int> IceKinds(TestWorlds.Placed p) => CaveObjects(p.Edits, p.Field).Select(o => p.W.Objects.Objects[o.Def].Placement).Where(pl => pl.CaveIce && (pl.Cave == ObjectField.CaveStalactite || pl.Cave == ObjectField.CaveStalagmite)).Select(pl => pl.Cave).ToHashSet();
}

public sealed class ScanFactAttribute : FactAttribute
{
    public ScanFactAttribute(string flag)
    {
        if (Environment.GetEnvironmentVariable(flag) != "1") Skip = $"scans seeds; run `tools/scripts/pins.sh{(flag == "STABBY_SCAN" ? " --all" : "")}`";
    }
}

[Trait("Area", "Tools")]
public class SeedScan(ITestOutputHelper output)
{
    [ScanFact("STABBY_SCAN")]
    [Trait("Category", "Scan")]
    [Trait("Tier", "T3")]
    public void RescanEveryWant()
    {
        TestSeeds.Forget();
        foreach (var w in TestSeeds.All.OrderBy(w => w.Size)) output.WriteLine($"{w.Size} {TestSeeds.NameOf(w)}: {w.Seed}");
    }

    [ScanFact("STABBY_PINS")]
    [Trait("Category", "Pins")]
    public void RefreshStalePins()
    {
        TestSeeds.ScanGroupsTogether();
        TestSeeds.PinOutput();
        foreach (var w in TestSeeds.All.OrderBy(w => w.Size)) output.WriteLine($"{w.Size} {TestSeeds.NameOf(w)}: {w.Seed}");
        var check = (Environment.GetEnvironmentVariable("STABBY_PINS_CHECK") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        foreach (var w in TestSeeds.All.Where(w => check.Contains(TestSeeds.NameOf(w)))) output.WriteLine($"{TestSeeds.NameOf(w)} holds at seed {TestSeeds.Pin(w).Seed}");
    }
}
