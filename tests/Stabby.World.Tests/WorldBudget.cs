[assembly: Stabby.World.Tests.WaitLog]

namespace Stabby.World.Tests;

static class WorldBudget
{
    static readonly object Gate = new();
    static readonly LinkedList<(ulong, int)> Recent = new();
    static readonly Dictionary<(ulong, int), LinkedListNode<(ulong, int)>> Nodes = new();
    static readonly Dictionary<(ulong, int), long> Charged = new();
    static readonly System.Collections.Concurrent.ConcurrentDictionary<(string, int), long> Measured = new();
    static readonly AsyncLocal<bool> Inside = new();
    internal static readonly AsyncLocal<WaitClock?> Waited = new();
    static readonly long Limit = LimitBytes();
    static readonly TimeSpan? Deadline = double.TryParse(Environment.GetEnvironmentVariable("STABBY_TEST_BUILD_TIMEOUT") ?? "600", System.Globalization.CultureInfo.InvariantCulture, out var s) && s > 0 ? TimeSpan.FromSeconds(s) : null;
    static readonly AsyncLocal<CancellationToken> Cancel = new();
    static readonly Dictionary<string, int> Holders = new();
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, Release> Alive = new();
    static long cached, building, held, peak, top;
    static int builds, blocked, stageBuilds;
    static long collected, logged, heap;
    [ThreadStatic] static bool parked;
    static Timer? log;

    sealed class Release(long n)
    {
        ~Release() => Interlocked.Add(ref held, -n);
    }

    public static CancellationToken Token => Cancel.Value;

    public static void Step(string _) => Cancel.Value.ThrowIfCancellationRequested();

    internal static long Held => Interlocked.Read(ref held);

    internal static int Holding(string key)
    {
        lock (Gate) return Holders.GetValueOrDefault(key);
    }

    static long LimitBytes()
    {
        if (double.TryParse(Environment.GetEnvironmentVariable("STABBY_TEST_WORLDS"), System.Globalization.CultureInfo.InvariantCulture, out var gb)) return (long)(gb * (1L << 30));
        var hard = Environment.GetEnvironmentVariable("DOTNET_GCHeapHardLimit");
        if (hard is { Length: > 0 } && long.TryParse(hard.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? hard[2..] : hard, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var cap))
            return Math.Clamp(cap / 5 * 4, 4L << 30, 20L << 30);
        GC.Collect(0);
        var i = GC.GetGCMemoryInfo();
        return Math.Clamp(i.TotalAvailableMemoryBytes - i.MemoryLoadBytes - (8L << 30), 4L << 30, 20L << 30);
    }

    public static long Result(int size) => (long)size * size * 160 + (32L << 20);

    public static long Result(string kind, int size) => Measured.TryGetValue((Kind(kind), size), out long m) && m > 0 ? m : Result(size);

    static string Kind(string kind) => kind == "world" ? "ground" : kind;

    static string KindOf(object v) => v switch { TestWorlds.Placed => "placed", TestWorlds.Natured => "natural", TestWorlds.Rocked => "rock", _ => "ground" };

    internal static long Measure(object v, int size)
    {
        var key = (KindOf(v), size);
        if (!Measured.TryAdd(key, 0)) return Result(key.Item1, size);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        long bytes = Footprint.Of(v, TestWorlds.Objects, TestWorlds.Caves, TestWorlds.Biomes, TestWorlds.Materials);
        Measured[key] = bytes;
        BuildLog.Footprint(key.Item1, size, bytes, Result(size), clock.Elapsed.TotalMilliseconds);
        return bytes;
    }

    public static long Scratch(int size) => (1L << 30) + (1L << 30) * size / 1024;

    public static GeneratedWorld Generate(WorldConfig c, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, WorldSketch? sketch = null, Action<string>? stage = null, ObjectLibrary? objects = null, CaveLibrary? caves = null, ErosionLedger? ledger = null) =>
        Fresh(c.Size, "world", () => WorldGenerator.Generate(c, biomes, materials, sketch!, stage ?? Step, objects!, caves!, ledger!));

    public static T Fresh<T>(int size, string kind, Func<T> make, CancellationToken cancel = default) where T : class
    {
        bool outer = Inside.Value;
        var v = Build(size, kind, make, cancel);
        return outer ? v : Count(v, Measure(v, size));
    }

    public static T Count<T>(T v, long n) where T : class
    {
        Interlocked.Add(ref held, n);
        Alive.AddOrUpdate(v, new Release(n));
        lock (Gate) Top();
        return v;
    }

    public static T Build<T>(int size, string kind, Func<T> make, CancellationToken cancel = default)
    {
        if (Inside.Value) return make();
        var key = $"{kind}-{size}";
        return Hold(key, BuildMemory.Reserve(key, Scratch(size) + Result(kind, size)), () =>
        {
            var meter = BuildMemory.Begin(key);
            bool done = false;
            try
            {
                var v = make();
                done = true;
                return v;
            }
            finally { BuildMemory.End(meter, done); }
        }, cancel);
    }

    public static T Load<T>(int size, string kind, Func<T> load) => Inside.Value ? load() : Hold($"load-{kind}-{size}", Result(kind, size), load);

    internal static T Hold<T>(string key, long need, Func<T> make, CancellationToken cancel = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        lock (Gate)
        {
            var clock = Waited.Value;
            clock?.Gate(1);
            try
            {
                while (true)
                {
                    cts.Token.ThrowIfCancellationRequested();
                    while (cached + building + Held + need > Limit && EvictOne()) { }
                    if (cached + building + Held + need <= Limit) break;
                    if (builds <= blocked)
                    {
                        if (EvictOne(needed: true)) continue;
                        break;
                    }
                    if (Held > 0 && Environment.TickCount64 - collected > 5000)
                    {
                        collected = Environment.TickCount64;
                        GC.Collect();
                    }
                    Monitor.Wait(Gate, 1000);
                }
            }
            finally { clock?.Gate(-1); }
            building += need;
            builds++;
            if (!key.StartsWith("load-", StringComparison.Ordinal)) BuildLog.Max(++stageBuilds);
            Holders[key] = Holders.GetValueOrDefault(key) + 1;
            Top();
        }
        if (Deadline is { } d) cts.CancelAfter(d);
        var token = Cancel.Value;
        Inside.Value = true;
        Cancel.Value = cts.Token;
        try { return make(); }
        finally
        {
            Inside.Value = false;
            Cancel.Value = token;
            lock (Gate)
            {
                building -= need;
                builds--;
                if (!key.StartsWith("load-", StringComparison.Ordinal)) stageBuilds--;
                if (--Holders[key] == 0) Holders.Remove(key);
                Monitor.PulseAll(Gate);
            }
        }
    }

    static void Top() => top = Math.Max(top, cached + building + Held);

    public static T Own<T>(Func<T> make)
    {
        if (parked)
        {
            parked = false;
            lock (Gate) blocked--;
        }
        return make();
    }

    public static T Await<T>(Lazy<T> l)
    {
        if (l.IsValueCreated) return l.Value;
        var clock = Waited.Value;
        var meter = CpuMeter.Current;
        CpuMeter.Current = null;
        clock?.Enter();
        bool held = Inside.Value, was = parked;
        if (held)
        {
            lock (Gate) { blocked++; Monitor.PulseAll(Gate); }
            parked = true;
        }
        try { return l.Value; }
        finally
        {
            if (held && parked) lock (Gate) { blocked--; }
            parked = was;
            clock?.Exit();
            CpuMeter.Current = meter;
        }
    }

    public static T Keep<T>((ulong, int) k, T v)
    {
        long need = Measure(v!, k.Item2);
        lock (Gate)
        {
            if (Nodes.Remove(k, out var n)) Recent.Remove(n);
            long was = Charged.GetValueOrDefault(k);
            if (need > was) { cached += need - was; Charged[k] = need; }
            Nodes[k] = Recent.AddFirst(k);
            Top();
            while (cached + building + Held > Limit && EvictOne(Nodes[k])) { }
        }
        return v;
    }

    internal static void Drop((ulong, int) k)
    {
        lock (Gate)
        {
            if (Needs.Pinned(k) || !Nodes.Remove(k, out var n)) return;
            Recent.Remove(n);
            Charged.Remove(k, out long b);
            cached -= b;
            TestWorlds.Forget(k);
            Monitor.PulseAll(Gate);
        }
    }

    static bool EvictOne(LinkedListNode<(ulong, int)>? spare = null, bool needed = false)
    {
        var last = Recent.Last;
        while (last != null && (last == spare || Needs.Pinned(last.Value))) last = last.Previous;
        if (last == null)
        {
            if (!needed || Recent.Last is not { } lru) return false;
            last = lru;
            BuildLog.EvictedNeeded(last.Value);
        }
        Recent.Remove(last);
        Nodes.Remove(last.Value);
        Charged.Remove(last.Value, out long b);
        cached -= b;
        TestWorlds.Forget(last.Value);
        BuildLog.Evicted(last.Value);
        Monitor.PulseAll(Gate);
        return true;
    }

    public static void Log(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        log = new Timer(_ =>
        {
            long ws = Environment.WorkingSet, t, h = GC.GetGCMemoryInfo().HeapSizeBytes;
            lock (Gate) t = top;
            if (ws <= peak && t <= logged && h <= heap) return;
            peak = Math.Max(peak, ws);
            heap = Math.Max(heap, h);
            logged = t;
            var i = GC.GetGCMemoryInfo();
            string line;
            lock (Gate) line = $"ws {peak / 1e9:F1} GB, GC heap peak {heap / 1e9:F1} GB, committed {i.TotalCommittedBytes / 1e9:F1} GB, cached {cached / 1e9:F1} GB in {Nodes.Count} worlds, fresh {Held / 1e9:F1} GB, building {builds} reserving {building / 1e9:F1} GB, accounted peak {top / 1e9:F2} GB, limit {Limit / 1e9:F1} GB, limit plus result {(Limit + Result(2048)) / 1e9:F2} GB";
            try { File.WriteAllText(path, line + "\n"); } catch (IOException) { }
        }, null, 1000, 1000);
    }
}

sealed class WaitLog : Xunit.Sdk.BeforeAfterTestAttribute
{
    static readonly string? Path = Environment.GetEnvironmentVariable("STABBY_TEST_WAITLOG");

    public override void Before(System.Reflection.MethodInfo methodUnderTest)
    {
        WorldBudget.Waited.Value = new();
        CpuMeter.Current = new();
        Needs.Begin(methodUnderTest);
    }

    public override void After(System.Reflection.MethodInfo methodUnderTest)
    {
        double cpu = CpuMeter.Current?.Seconds ?? 0;
        CpuMeter.Current = null;
        Needs.End(methodUnderTest);
        Write("WAIT", methodUnderTest, WorldBudget.Waited.Value?.Seconds ?? 0);
        Write("CPU", methodUnderTest, cpu);
    }

    static void Write(string kind, System.Reflection.MethodInfo test, double s)
    {
        if (Path != null && s >= 0.5) lock (typeof(WaitLog)) File.AppendAllText(Path, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{kind} {test.DeclaringType!.Name}.{test.Name} {s:F1}\n"));
    }
}

sealed class WaitClock
{
    int active, gate;
    long start, total;

    public double Seconds => total / (double)System.Diagnostics.Stopwatch.Frequency;

    public void Enter() => Step(() => active++);

    public void Exit() => Step(() => active--);

    public void Gate(int d) => Step(() => gate += d);

    void Step(Action change)
    {
        lock (this)
        {
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            if (active > 0 || gate > 0) total += now - start;
            change();
            start = now;
        }
    }
}

static class BuildLog
{
    static readonly string? Path = Environment.GetEnvironmentVariable("STABBY_TEST_WAITLOG") is { Length: > 0 } p ? System.IO.Path.Combine(System.IO.Path.GetDirectoryName(p)!, "builds.log") : null;
    static readonly string[] Stages = ["world", "rock", "natural", "placed"];
    static readonly HashSet<string> Seen = new();
    static readonly HashSet<string> Gone = new();
    static int max;

    static readonly string[] Logged = ["ground", "rock", "natural", "placed"];

    public static void Hit(string stage) { if (Array.IndexOf(Logged, stage) >= 0) Write($"hit {stage}"); }

    public static void Evicted((ulong, int) k)
    {
        lock (Seen) foreach (var s in Stages) { var n = $"{s}-{k.Item1}-{k.Item2}"; if (Seen.Contains(n)) Gone.Add(n); }
    }

    public static void EvictedNeeded((ulong, int) k) => Write($"evict-needed {k.Item1}@{k.Item2}");

    public static void Footprint(string kind, int size, long measured, long estimate, double ms) =>
        Write(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"footprint {kind} {size} {measured / 1e6:F0} {estimate / 1e6:F0} {ms:F0}"));

    public static void Loaded(string stage, string name)
    {
        lock (Seen) Seen.Add(name);
        Hit(stage);
    }

    public static string? Built(string stage, string name, string? loadFailure)
    {
        string? why;
        lock (Seen)
        {
            why = Gone.Remove(name) ? "evicted" : loadFailure != null ? $"load-failed {loadFailure}" : Seen.Contains(name) ? "new key" : null;
            Seen.Add(name);
        }
        if (Array.IndexOf(Logged, stage) >= 0) Write(why == null ? $"build {stage}" : $"build {stage}\nrebuild {stage} {name} {why}");
        return why;
    }

    public static void Max(int n)
    {
        lock (Seen) { if (n <= max) return; max = n; }
        Write($"max {n}");
    }

    static void Write(string line)
    {
        if (Path != null) lock (typeof(BuildLog)) File.AppendAllText(Path, line + "\n");
    }
}
