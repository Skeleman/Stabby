using System.Diagnostics;
using System.Globalization;
using Stabby.World;

namespace Stabby.Cache;

public sealed class PartClock : Fallbacks.Parts
{
    sealed class Row
    {
        public string Name = "";
        public double WallMs, CpuMs, GcMs;
        public long Calls, Made, Waits;
        public long[]? Kinds;
    }

    sealed class Phase
    {
        public string Name = "";
        public readonly List<Row> Rows = [];
        public readonly Dictionary<string, Row> ByName = [];
        public readonly Row Other = new() { Name = "other" };
        public double WallMs => Other.WallMs + Rows.Sum(r => r.WallMs);
        public double CpuMs => Other.CpuMs + Rows.Sum(r => r.CpuMs);
        public double GcMs => Other.GcMs + Rows.Sum(r => r.GcMs);
        public long Waits => Other.Waits + Rows.Sum(r => r.Waits);
    }

    static readonly (string Label, int Checked, int Results)[] Ratios =
    [
        ("town spots scored per layout tried", Fallbacks.TownScored, Fallbacks.TownLaid),
        ("road cells opened per search", Fallbacks.RoadCells, Fallbacks.RoadSearches),
        ("mine trail searches per trail head", Fallbacks.MineSearches, Fallbacks.MineHeads),
        ("dungeon draws per room", Fallbacks.DungeonDraws, Fallbacks.DungeonRooms),
    ];

    static readonly (string Name, int Calls, int Scanned, int Kept, int Ticks)[] Emitters =
    [
        ("cave objects", Fallbacks.CaveEmits, Fallbacks.CaveScanned, Fallbacks.CaveKept, Fallbacks.CaveTicks),
        ("discoveries", Fallbacks.FindEmits, Fallbacks.FindScanned, Fallbacks.FindKept, Fallbacks.FindTicks),
        ("cenotes", Fallbacks.CenoteEmits, Fallbacks.CenoteScanned, Fallbacks.CenoteKept, Fallbacks.CenoteTicks),
    ];

    readonly Stopwatch wall = Stopwatch.StartNew();
    readonly CpuMeter cpu = new();
    readonly int owner = Environment.CurrentManagedThreadId;
    readonly List<Phase> phases = [];
    readonly List<(Row Row, long Level)> open = [];
    readonly long[] seen;
    readonly string[] defs;
    readonly Action<string>? live;
    readonly Dictionary<string, long> off = [];
    Phase pending = new();
    double lastWall, lastCpu, lastGc;
    long unbalanced, stray, lastWaits;
    string? check;

    public PartClock(IEnumerable<string> objectIds, Action<string>? live = null) : this(objectIds.ToArray(), live)
    {
    }

    PartClock(string[] ids, Action<string>? live) : base(ids.Length)
    {
        defs = ids;
        this.live = live;
        seen = new long[Counts.Length];
        CpuMeter.Current = cpu;
        Fallbacks.Watch(this);
    }

    public override void Enter(string part, long level)
    {
        if (Away(part)) return;
        Charge();
        if (!pending.ByName.TryGetValue(part, out var row))
        {
            row = new Row { Name = part };
            pending.ByName[part] = row;
            pending.Rows.Add(row);
        }
        row.Calls++;
        open.Add((row, level));
    }

    public override void Leave(string part, long level)
    {
        if (Away(part)) return;
        int at = open.FindLastIndex(o => o.Row.Name == part);
        if (at < 0)
        {
            stray++;
            return;
        }
        Charge();
        unbalanced += open.Count - 1 - at;
        open[at].Row.Made += level - open[at].Level;
        open.RemoveRange(at, open.Count - at);
    }

    public override void Stage(string name)
    {
        if (Away(name)) return;
        Charge();
        unbalanced += open.Count;
        open.Clear();
        pending.Name = name;
        phases.Add(pending);
        live?.Invoke(Text($"{name} {pending.WallMs:0} ms"));
        pending = new Phase();
    }

    public void Check(string? group)
    {
        if (check != null) Leave(check, 0);
        check = group == null ? null : "checks/" + group;
        if (check != null) Enter(check, 0);
    }

    bool Away(string name)
    {
        if (Environment.CurrentManagedThreadId == owner) return false;
        lock (off) off[name] = off.GetValueOrDefault(name) + 1;
        return true;
    }

    void Charge()
    {
        double w = wall.Elapsed.TotalMilliseconds, c = cpu.Seconds * 1000, g = GC.GetTotalPauseDuration().TotalMilliseconds;
        long waits = Monitor.LockContentionCount;
        var to = open.Count > 0 ? open[^1].Row : pending.Other;
        to.WallMs += w - lastWall;
        to.CpuMs += c - lastCpu;
        to.GcMs += g - lastGc;
        to.Waits += waits - lastWaits;
        (lastWall, lastCpu, lastGc, lastWaits) = (w, c, g, waits);
        for (int k = 0; k < seen.Length; k++)
        {
            long now = Interlocked.Read(ref Counts[k]);
            if (now == seen[k]) continue;
            (to.Kinds ??= new long[seen.Length])[k] += now - seen[k];
            seen[k] = now;
        }
    }

    string Kind(int k) => k < Fallbacks.Kinds ? Fallbacks.Names[k] : k < Fallbacks.BakeKinds ? Fallbacks.BakeNames[k - Fallbacks.Kinds] : defs[k - Fallbacks.BakeKinds];

    static string Group(string name)
    {
        int cut = name.IndexOf('/');
        return cut < 0 ? name : name[..cut];
    }

    static string Text(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    static string Cells(string name, double wallMs, double cpuMs, double gcMs, long waits) => Text($"{name,-46}{wallMs,11:0.0}{cpuMs,12:0.0}{gcMs,10:0.0}{waits,11}");

    static string Cells(string name, Row r) => Cells(name, r.WallMs, r.CpuMs, r.GcMs, r.Waits);

    static string Share(double part, double whole) => whole > 0 ? Text($"{100 * part / whole,8:0.0} %") : "";

    static double ThreadMs(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

    static string Per(long a, long b) => b > 0 ? Text($"{(double)a / b:0.#}") : "-";

    static double PlacedMs(long[] kinds) => ThreadMs(kinds.Skip(Fallbacks.BakeKinds).Sum());

    void Placed(Action<string> line, string name, long[] kinds, int top, double all)
    {
        double ms = PlacedMs(kinds);
        line(Text($"  {name,-44}{ms,11:0.0}") + Share(ms, all));
        foreach (int k in Enumerable.Range(Fallbacks.BakeKinds, defs.Length).Where(k => kinds[k] > 0).OrderByDescending(k => kinds[k]).Take(top))
            line(Text($"    {Kind(k),-42}{ThreadMs(kinds[k]),11:0.0}") + Share(ThreadMs(kinds[k]), ms));
    }

    public void Print(Action<string> line)
    {
        double allWall = phases.Sum(p => p.WallMs), allCpu = phases.Sum(p => p.CpuMs);
        var leaves = new List<(string Name, Row Row)>();
        var groups = new List<string>();
        line(Text($"{"bake parts, self time",-46}{"wall ms",11}{"cpu ms",12}{"gc ms",10}{"lock waits",11}{"calls",9}{"made",11}"));
        foreach (var p in phases)
        {
            line(Cells(p.Name, p.WallMs, p.CpuMs, p.GcMs, p.Waits) + Share(p.WallMs, allWall));
            if (p.Rows.Count == 0)
            {
                leaves.Add((p.Name, p.Other));
                continue;
            }
            var order = new Dictionary<string, int>();
            foreach (var r in p.Rows) order.TryAdd(Group(r.Name), order.Count);
            foreach (var r in p.Rows.OrderBy(r => order[Group(r.Name)]).ThenBy(r => r.Name.Contains('/')))
            {
                bool rest = p.Rows.Any(o => o.Name.StartsWith(r.Name + "/", StringComparison.Ordinal));
                string name = rest ? r.Name + " (rest)" : r.Name;
                line(Cells("  " + name, r) + Text($"{r.Calls,9}{r.Made,11}"));
                leaves.Add((p.Name + ": " + name, r));
            }
            line(Cells("  other", p.Other) + Share(p.Other.WallMs, p.WallMs));
            leaves.Add((p.Name + ": other", p.Other));
            foreach (var g in order.Keys)
            {
                var of = p.Rows.Where(r => Group(r.Name) == g).ToList();
                if (of.Count > 1) groups.Add(Cells("  " + p.Name + ": " + g, of.Sum(r => r.WallMs), of.Sum(r => r.CpuMs), of.Sum(r => r.GcMs), of.Sum(r => r.Waits)) + Share(of.Sum(r => r.WallMs), p.WallMs));
            }
        }
        line(Cells("total", allWall, allCpu, phases.Sum(p => p.GcMs), phases.Sum(p => p.Waits)));
        line("groups, share of their stage");
        foreach (var g in groups) line(g);
        line("largest parts, share of the bake");
        foreach (var (name, r) in leaves.OrderByDescending(l => l.Row.WallMs).Take(24)) line(Cells("  " + name, r) + Share(r.WallMs, allWall));
        line("limits hit");
        for (int k = Fallbacks.Kinds; k < Fallbacks.Kinds + Fallbacks.LimitKinds; k++) line(Text($"  {Kind(k),-22}{Interlocked.Read(ref Counts[k]),12}"));
        line("checked per result");
        foreach (var (label, check, results) in Ratios)
        {
            long a = Interlocked.Read(ref Counts[check]), b = Interlocked.Read(ref Counts[results]);
            line(Text($"  {label,-38}{a,14} / {b,-10} = {Per(a, b)}"));
        }
        line(Text($"{"emitters by part",-46}{"calls",11}{"scanned",14}{"kept",11}{"per kept",12}{"thread ms",12}"));
        var every = phases.SelectMany(p => p.Rows.Append(p.Other).Select(r => (Name: p.Name + ": " + r.Name, Row: r))).Where(e => e.Row.Kinds != null).ToList();
        foreach (var (emitter, calls, scanned, kept, ticks) in Emitters)
        {
            foreach (var (name, r) in every.Where(e => e.Row.Kinds![calls] != 0))
                line(Text($"  {emitter + " in " + name,-44}{r.Kinds![calls],11}{r.Kinds[scanned],14}{r.Kinds[kept],11}{Per(r.Kinds[scanned], r.Kinds[kept]),12}{ThreadMs(r.Kinds[ticks]),12:0.0}"));
            line(Text($"  {emitter + " in all",-44}{Interlocked.Read(ref Counts[calls]),11}{Interlocked.Read(ref Counts[scanned]),14}{Interlocked.Read(ref Counts[kept]),11}{Per(Interlocked.Read(ref Counts[scanned]), Interlocked.Read(ref Counts[kept])),12}{ThreadMs(Interlocked.Read(ref Counts[ticks])),12:0.0}"));
        }
        line("counters by part");
        var shown = Emitters.SelectMany(e => new[] { e.Calls, e.Scanned, e.Kept, e.Ticks }).ToHashSet();
        foreach (var (name, r) in every)
        {
            var cells = Enumerable.Range(0, Fallbacks.BakeKinds).Where(k => r.Kinds![k] != 0 && !shown.Contains(k))
                .Select(k => Kind(k).EndsWith("-ticks", StringComparison.Ordinal) ? Text($"{Kind(k)[..^6]} thread ms {ThreadMs(r.Kinds![k]):0.0}") : Text($"{Kind(k)} {r.Kinds![k]}")).ToList();
            if (cells.Count > 0) line("  " + name + ": " + string.Join(", ", cells));
        }
        line("object kinds by part, placement thread ms");
        double allPlaced = PlacedMs(Counts);
        foreach (var (name, r) in every.Where(e => allPlaced > 0 && PlacedMs(e.Row.Kinds!) >= allPlaced / 50)) Placed(line, name, r.Kinds!, 8, allPlaced);
        Placed(line, "all", Counts, 16, allPlaced);
        string away;
        lock (off) away = string.Join(", ", off.OrderBy(o => o.Key, StringComparer.Ordinal).Select(o => Text($"{o.Key} x{o.Value}")));
        line(Text($"events ignored: left open {unbalanced}, exit without enter {stray}, off the bake thread {(away.Length > 0 ? away : "0")}"));
    }
}
