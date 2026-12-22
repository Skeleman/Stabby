using System.Collections.Concurrent;
using System.Diagnostics;
using Stabby.Content;
using Xunit.Abstractions;

namespace Stabby.World.Tests;

sealed record Want(string What, int Size, Func<TestWorlds.Placed, bool> Has, Func<ulong, int, TestWorlds.Placed>? Make = null)
{
    public ulong Seed => TestSeeds.SeedOf(this);
}

public sealed class PreconditionUnmet(string message) : Xunit.Sdk.XunitException("PRECONDITION UNMET: " + message);

static class TestSeeds
{
    public static bool Scanning => Environment.GetEnvironmentVariable("STABBY_SCAN") == "1" || Environment.GetEnvironmentVariable("STABBY_PINS") == "1";
    public static readonly Dictionary<int, ulong> Last = new() { [256] = 64, [512] = 64, [1024] = 16, [2048] = 24, [Sandbox.TownCells] = 32 };

    public static readonly Want Labyrinth = new("a labyrinth with a cave room", 256, p => p.Graphs.Any(g => g.Class == "labyrinth") && p.Edits.Any(e => e.Shape == FeatureEdit.CaveRoom && e.Kind == FeatureEdit.Carve));
    public static readonly Want CaveRocks = new("natural caves in more than three rocks", 256, p => p.Edits.Where(e => e.Natural).Select(e => e.P).Distinct().Count() > 3);
    public static readonly Want MineTown = new("a mine town", 256, p => p.Field.MineMouths().Count > 0 && p.Field.TownPlans().Any(t => t.Resource == TownPlan.Mine));
    public static readonly Want HarbourAndDryTown = new("a harbour town and a dry town", 256, p => p.Field.TownPlans().Any(t => t.HarbourArc != 0) && p.Field.TownPlans().Any(t => TownTests.Dry(p.Field, t)));
    public static readonly Want Windmill = new("a windmill", 256, p => p.Field.TownPlans().Any(t => t.Works.Any(o => o.Def == p.Field.TownWindmill)));
    public static readonly Want HillsideRows = new("linked rows beside towns without rows", 256, p => p.Field.TownPlans() is var t && t.Any(q => q.Rows) && !t.All(q => q.Rows) && t.Where(q => q.Rows).All(q => Enumerable.Range(0, q.Lanes.Length / 4).Any(g => ObjectField.RowLink(q, 4 * g))));
    public static readonly Want Shipwreck = new("a shipwreck", 256, p => p.Field.Discoveries().Any(o => p.W.Objects.Objects[o.Def].Id == "shipwreck"));
    public static readonly Want PetrifiedForest = new("a petrified forest", 256, p => p.Field.Discoveries().Any(o => p.W.Objects.Objects[o.Def].Id == "petrified-forest"));
    public static readonly Want SlotCanyon = new("one to three slot canyons", 256, p => p.Edits.Where(e => e.Shape == FeatureEdit.SlotCanyon).Select(e => e.S).Distinct().Count() is >= 1 and <= 3);
    public static readonly Want RoadTunnel = new("a road tunnel", 1024, p => p.Roads.Any(s => s.Kind == RoadSegment.Tunnel));
    public static readonly Want RiverAndCoastTown = new("a river town and a coast town", 256, p => p.Field.TownPlans().Any(t => t.Resource == TownPlan.River) && p.Field.TownPlans().Any(t => t.Resource == TownPlan.Coast));
    public static readonly Want ShrineAndMarket = new("a town with a shrine and a market", 256, p => p.Field.TownPlans().Any(t => t.Members.Where(m => p.W.Objects.Objects[m.Def].Parts[0].Shape == ObjectPart.TownBuilding).Select(m => m.Variant / Structures.Styles).ToHashSet() is var r && r.Contains(Structures.Shrine) && r.Contains(Structures.Market)));
    public static readonly Want SteppedTown = new("a 15 degree sandbox town with road steps and stair runs", Sandbox.TownCells, p => p.Field.Roads().Any(s => ObjectField.IsStepped(s) && p.Field.StairOf(s).Tops != null) && p.Edits.Where(e => e.Shape == FeatureEdit.Pad && e.Kind == FeatureEdit.Carve && !e.PadRoad).ToList() is var plots && plots.Any(e => e.Tread && e.PadGap(0.5f * (e.Ax + e.Bx), 0.5f * (e.Az + e.Bz), out _) <= 0f && !plots.Any(o => !o.Tread && o.PadGap(0.5f * (e.Ax + e.Bx), 0.5f * (e.Az + e.Bz), out _) <= 0f)), (s, _) => Sandbox.Town(15f, seed: s) is var b && b.Place is var q ? new TestWorlds.Placed { W = b.W, Detail = b.Detail, Edits = q.Edits, Graphs = q.Graphs, Sites = q.Sites, Roads = q.Roads, Field = q.Field, Seed = s, Size = b.Size } : null!);
    public static readonly Want FumaroleField = new("a fumarole field", 256, p => p.Field.Discoveries().Any(o => p.W.Objects.Objects[o.Def].Id == "fumarole-field"));
    public static readonly Want SplitFalls = new("a fall with four or more lip runs", 256, p => p.W.Water.Rivers.Any(s => s.Falls.Any(f => Hydrology.LipRuns(f).Count >= 4)));
    public static readonly Want RimLip = new("a rim lip", 256, p => p.Edits.Any(e => e.Shape == FeatureEdit.Lip));
    public static readonly Want Gin = new("an animal gin", 256, p => p.Field.TownPlans().Any(t => t.Works.Any(o => o.Def == p.Field.TownGin)));
    public static readonly Want TollHouse = new("a river town toll house", 256, p => p.Field.TollHouses().Length > 0);
    public static readonly Want Lodestone = new("a lodestone", 256, p => p.Field.Discoveries().Any(o => p.W.Objects.Objects[o.Def].Id == "lodestone"));
    public static readonly Want SaltTower = new("a salt tower", 256, p => p.Field.Discoveries().Any(o => p.W.Objects.Objects[o.Def].Id == "salt-tower"));
    public static readonly Want CastawayWreck = new("a castaway wreck", 256, p => p.Field.Discoveries().Any(o => p.W.Objects.Objects[o.Def].Id == "castaway-wreck"));
    public static readonly Want StairWalls = new("a stair with walls along deep treads", 256, p => StairTests.DeepTreads(p).Count > 0);
    public static readonly Want Overlook = new("an overlook", 256, p => p.Field.Discoveries().Any(o => p.W.Objects.Objects[o.Def].Id == "overlook"));
    public static readonly Want EveryKind = new("every scattered object kind", 256, ObjectTests.EveryKind);

    public static readonly Want CaveLabyrinth = new("a labyrinth cave", 512, p => p.Graphs.Any(g => g.Class == "labyrinth"));
    public static readonly Want BridgedHall = new("a hall cave with three mouths and a bridge", 1024, p => p.Graphs.FirstOrDefault(g => g.Class == "hall") is { } h && h.Nodes.Count(n => n.Entrance) >= 3 && p.Edits.Any(x => x.Shape == FeatureEdit.Bridge && Features.TileOf(x, p.W.Config.CellMeters) == h.Tile));
    public static readonly Want FullSizeHall = new("a hall cave at full size", 2048, p => p.Graphs.Any(g => g.Class == "hall"));
    public static readonly Want CaveFall = new("a cave brook fall", 512, p => CaveBrooks.Build(p.W, p.Detail, p.Edits, p.Graphs).Any(b => b.End == CaveBrook.Plunge));
    public static readonly Want CaveTunnels = new("a natural cave of two or more tunnels", 512, p => p.Graphs.Any(NaturalTunnels));
    public static readonly Want CaveBranch = new("a branching cave with an inner tunnel", 512, p => p.Graphs.Any(InnerBranch));
    public static readonly Want CaveDripstone = new("stalactites, stalagmites and columns", 512, p => CaveKinds(p).IsSupersetOf([ObjectField.CaveStalactite, ObjectField.CaveStalagmite, ObjectField.CaveColumn]));
    public static readonly Want Quicksand = new("quicksand", 256, p => p.Field.QuicksandPools().Length > 0);
    public static readonly Want Trundler = new("a trundler", 256, p => CreaturePlan.Build(p.W, p.Detail.Cells, CreatureTests.Lib, null).Any(s => CreatureTests.Lib.Bodies[s.Body].Id == "trundler"));
    public static readonly Want PoolAndBrook = new("deep sea, an inner lake, a liquid pool and a drawn cave brook", 256, p => WaterQueryTests.DeepSea(p) >= 0 && WaterQueryTests.InnerLake(p) >= 0 && p.Field.LiquidPools().Length > 0 && CaveBrooks.Build(p.W, p.Detail, p.Edits, p.Graphs).Any(x => WaterQuery.Drawn(x) >= 3));
    public static readonly Want SunkenTemple = new("a sunken temple", 2048, p => p.Field.Discoveries().Any(o => p.W.Objects.Objects[o.Def].Id == "sunken-temple"));
    public static readonly Want CaveSink = new("a cave brook into a sink", 512, p => CaveBrooks.Build(p.W, p.Detail, p.Edits, p.Graphs).Any(b => b.End == CaveBrook.Sink));
    public static readonly Want LitCave = new("a placed cave light", 512, p => Enumerable.Range(0, p.Field.CaveLightCount).Any(i => p.Field.CaveLightAt(i, out _)));
    public static readonly Want WideCavePool = new("a wide cave pool", 512, p => p.Field.CavePools().Any(Wide));
    public static readonly Want IceCave = new("an ice cave with icicles and ice stalagmites", 512, p => p.Graphs.Any(g => g.Ice) && IceKinds(p).Count == 2);
    public static readonly Want LavaCave = new("an obsidian cave with a lava pool", 512, p => p.Graphs.Any(g => g.Obsidian) && p.Field.CavePools().Any(p.Field.LavaPool));

    public static readonly Want LoneInn = new("a lone inn", 256, Finds("lone-inn"));
    public static readonly Want Bones = new("bones", 256, Finds("bones"));
    public static readonly Want Monument = new("a monument", 256, Finds("monument"));
    public static readonly Want GreatMushroom = new("a great mushroom", 256, Finds("great-mushroom"));
    public static readonly Want BurntCamp = new("a burnt camp", 256, Finds("burnt-camp"));
    public static readonly Want Watchtower = new("a watchtower", 256, Finds("watchtower"));
    public static readonly Want GeyserAndMudPot = new("a geyser and a mud pot", 256, p => Finds("geyser")(p) && Finds("mud-pot")(p));
    public static readonly Want BogPool = new("a bog pool", 256, p => p.Field.BogPools().Length > 0);
    public static readonly Want DryStoneWall = new("a built dry-stone wall", 256, p => Enumerable.Range(0, p.Field.ChunksAcross * p.Field.ChunksAcross).Any(c => p.Field.Built(c % p.Field.ChunksAcross, c / p.Field.ChunksAcross).Any(o => p.W.Objects.Objects[o.Def].Id == "dry-stone-wall")));
    public static readonly Want Volcano = new("a volcano with fresh erupted rock", 256, p => p.W.Sketch.Volcanoes.Count > 0 && p.W.Erupted.Any(e => e.Fresh));
    public static readonly Want OldLava = new("old lava ground and no fresh lava", 256, p => OldLavaOnly(p.W));
    public static readonly Want Oasis = new("an oasis", 256, p => p.Field.OasisPools().Length > 0);
    public static readonly Want TownReasons = new("high-ground and farmland town sites", 256, p => TownTests.Reasons(p) is var r && r[TownPlan.Pass] + r[TownPlan.Height] > 0 && r[TownPlan.Farm] > 0);
    public static readonly Want CraftQuarter = new("a craft quarter", 256, p => p.Field.TownPlans().Any(t => t.CraftArc != 0));
    public static readonly Want Settled = new("caves, rivers, a town, an inn, a dungeon, a mine and a dungeon link", 256, TestWorldsTests.Settled);
    public static readonly Want ColdMoraines = new("moraines with kettles", 256, p => p.W.Sketch.Moraines.Count > 0 && p.W.Sketch.Moraines.All(m => m.Kettles.Count > 0));
    public static readonly Want RiverDeltas = new("a river delta", 256, p => p.W.Water.Deltas.Count > 0);
    public static readonly Want HighPeaks = new("peaks above 600 m", 256, p => p.W.Height.Max() > 600);
    public static readonly Want Blocks = new("rock blocks", 512, p => p.Edits.Any(e => e.Shape == FeatureEdit.Block));
    public static readonly Want Overhangs = new("overhangs, caves and cave rooms", 512, p => p.Edits.Any(e => e.Kind == FeatureEdit.Add) && p.Edits.Any(e => e.Shape == FeatureEdit.Overhang && e.Kind == FeatureEdit.Carve) && p.Edits.Any(e => e.Shape == FeatureEdit.Cave) && p.Edits.Any(e => e.Shape == FeatureEdit.CaveRoom));
    public static readonly Want HallPool = new("a cave pool in a hall", 1024, p => p.Field.CavePools().Any(q => p.Graphs.Any(g => g.Nodes.Any(n => n.Hall && (n.X - q.X) * (n.X - q.X) + (n.Z - q.Z) * (n.Z - q.Z) < 60f * 60f))));
    public static readonly Want Butte = new("a butte", 1024, p => p.Edits.Any(e => e.Shape == FeatureEdit.Butte));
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
        var group = Group(w);
        _ = Scans.GetOrAdd(group, g => new Lazy<bool>(() => Scan(All.Where(x => Group(x) == g).ToList()))).Value;
        return Pinned(w) ?? throw new PreconditionUnmet($"no seed 1-{Last[w.Size]} at {w.Size} has {w.What}; the feature is lost");
    }

    public static TestWorlds.Placed Pin(Want w)
    {
        ulong seed = SeedOf(w);
        var p = Build(w, seed);
        if (Holds(w, p)) return p;
        var name = NameOf(w);
        if (!Scanning) throw new PreconditionUnmet($"pin {name}: seed {seed} at {w.Size} no longer has {w.What} under generator {WorldConfig.GeneratorVersion}; run tools/scripts/pins.sh {name}");
        _ = Scans.GetOrAdd("stale " + name, _ => new Lazy<bool>(() =>
        {
            lock (Gate) { pins!.Remove(name); old![name] = (w.Size, seed); Same.Add(name); }
            Log([$"WARN pin {name}: seed {seed} at {w.Size} no longer has {w.What} under generator {WorldConfig.GeneratorVersion}; rescanned"]);
            return Scan([w]);
        })).Value;
        p = Build(w, SeedOf(w));
        if (!w.Has(p)) throw new PreconditionUnmet($"rescanned seed {p.Seed} at {w.Size} has no {w.What}");
        return p;
    }

    public static TestWorlds.Rocked Rock(Want w)
    {
        if (w.Make != null) throw new InvalidOperationException($"{NameOf(w)} builds its own world");
        var r = TestWorlds.Rock(SeedOf(w), w.Size);
        return Holds(w, r.View()) ? r : TestWorlds.Rock(Pin(w).Seed, w.Size);
    }

    public static GeneratedWorld World(Want w)
    {
        if (w.Make != null) throw new InvalidOperationException($"{NameOf(w)} builds its own world");
        var g = TestWorlds.World(SeedOf(w), w.Size);
        var view = new TestWorlds.Placed { W = g, Detail = null!, Edits = [], Graphs = [], Sites = [], Roads = [], Field = null!, Seed = SeedOf(w), Size = w.Size };
        return Holds(w, view) ? g : TestWorlds.World(Pin(w).Seed, w.Size);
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
        var firsts = All.GroupBy(Group).Select(g => g.First()).OrderByDescending(w => w.Size).ToList();
        Parallel.ForEach(firsts, new ParallelOptions { MaxDegreeOfParallelism = firsts.Count }, w =>
        {
            try { _ = SeedOf(w); }
            catch (PreconditionUnmet) { }
        });
    }

    static TestWorlds.Placed Build(Want w, ulong seed) => w.Make?.Invoke(seed, w.Size) ?? TestWorlds.Place(seed, w.Size);

    static string Group(Want w) => w.Make == null ? $"{w.Size}" : NameOf(w);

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
        int size = wants[0].Size, batch = wants[0].Make != null ? 1 : size switch { 256 => 8, 512 => 4, _ => 2 };
        ulong last = Last[size];
        var group = wants[0].Make != null ? wants : All.Where(x => x.Make == null && x.Size == size).OrderBy(NameOf, StringComparer.Ordinal).ToList();
        var kept = group.Select(Pinned).Concat(group.Select(Was)).OfType<ulong>().Distinct().ToList();
        var free = kept.Concat(wants[0].Make != null ? [] : Shared.GetValueOrDefault(size, [])).Distinct().ToList();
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
                    var shared = wants[0].Make == null ? TestWorlds.Place(s, size) : null;
                    foreach (var w in wants.Where(w => !held.Contains(w) || Was(w) == s))
                        if (Holds(w, shared ?? Build(w, s))) hit[(w, s)] = true;
                    if (shared != null && !free.Contains(s)) WorldBudget.Drop((s, size));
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


    static readonly Dictionary<int, ulong[]> Shared = new() { [256] = [TestWorlds.DefaultSeed, 1, 3, 14], [512] = [1, 3, 5], [2048] = [2] };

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

    static Func<TestWorlds.Placed, bool> Finds(string id) => p => p.Field.Discoveries().Any(o => p.W.Objects.Objects[o.Def].Id == id);

    static bool OldLavaOnly(GeneratedWorld w)
    {
        var s = w.Materials.Surface;
        var t = w.Materials.GroundTable();
        return w.Ground.Any(g => g < t.Count && t[g].Id == s.OldLava) && !w.Ground.Any(g => g < t.Count && t[g].Id == s.FreshLava);
    }

    public static bool NaturalTunnels(CaveGraph g) => g.Edges.Count >= 2 && !Mines.IsMine(g) && !DungeonLinks.IsLink(g) && !ObjectField.IsTunnel(g);

    public static bool InnerBranch(CaveGraph g) => g.Class == "branching" && NaturalTunnels(g) && !g.Nodes.TrueForAll(n => n.Entrance);

    public static bool Wide(LiquidPool p) => p.Reach >= 4f && p.Wet.Count(q => q) >= 150;

    public static CaveLibrary GemCaves()
    {
        var lib = ContentLoader.LoadCaves(ContentLoader.FindContentRoot(AppContext.BaseDirectory));
        lib.CrystalChance = 1f;
        return lib;
    }

    public static TestWorlds.Placed Build(ulong seed, int size, CaveLibrary? caves = null) => WorldBudget.Fresh(size, "placed", () =>
    {
        var w = WorldGenerator.Generate(new WorldConfig { Seed = seed, Size = size, CellMeters = WorldConfig.CellMetersFor(size) }, TestWorlds.Biomes, TestWorlds.Materials, null, WorldBudget.Step, TestWorlds.Objects, caves ?? TestWorlds.Caves);
        WorldBudget.Step("place");
        var detail = new TerrainDetail(w);
        var edits = Features.Place(w, detail, out var graphs, out var sites, out var roads);
        return new TestWorlds.Placed { W = w, Detail = detail, Edits = edits, Graphs = graphs, Sites = sites, Roads = roads, Field = new ObjectField(w, detail, edits, TestWorlds.Objects, sites), Seed = seed, Size = size };
    });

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

    static HashSet<int> CaveKinds(TestWorlds.Placed p) => CaveObjects(p.Edits, p.Field).Select(o => p.W.Objects.Objects[o.Def].Placement.Cave).ToHashSet();

    static HashSet<int> IceKinds(TestWorlds.Placed p) => CaveObjects(p.Edits, p.Field).Select(o => p.W.Objects.Objects[o.Def].Placement).Where(pl => pl.CaveIce && (pl.Cave == ObjectField.CaveStalactite || pl.Cave == ObjectField.CaveStalagmite)).Select(pl => pl.Cave).ToHashSet();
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
