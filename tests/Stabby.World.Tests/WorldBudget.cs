[assembly: Stabby.World.Tests.WaitLog]

namespace Stabby.World.Tests;

static class WorldBudget
{
    static readonly object Gate = new();
    static readonly LinkedList<(ulong, int)> Recent = new();
    static readonly Dictionary<(ulong, int), LinkedListNode<(ulong, int)>> Nodes = new();
    static readonly AsyncLocal<bool> Inside = new();
    internal static readonly AsyncLocal<WaitClock?> Waited = new();
    static readonly long Limit = LimitBytes();
    static long cached, building, peak;
    static int builds, blocked;
    [ThreadStatic] static bool parked;
    static Timer? log;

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

    public static long Scratch(int size) => (1L << 30) + (1L << 30) * size / 1024;

    public static GeneratedWorld Generate(WorldConfig c, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, WorldSketch? sketch = null, Action<string>? stage = null, ObjectLibrary? objects = null, CaveLibrary? caves = null, ErosionLedger? ledger = null, [System.Runtime.CompilerServices.CallerFilePath] string file = "", [System.Runtime.CompilerServices.CallerMemberName] string member = "") =>
        Build(c.Size, $"{Path.GetFileNameWithoutExtension(file)}.{member}-{c.Seed}-{c.Size}", () => WorldGenerator.Generate(c, biomes, materials, sketch!, stage!, objects!, caves!, ledger!));

    public static T Build<T>(int size, string key, Func<T> make)
    {
        if (Inside.Value) return make();
        long need = BuildMemory.Reserve(key, Scratch(size) + Result(size));
        lock (Gate)
        {
            var clock = Waited.Value;
            clock?.Gate(1);
            while (true)
            {
                while (cached + building + need > Limit && EvictOne()) { }
                if (cached + building + need <= Limit || builds <= blocked) break;
                Monitor.Wait(Gate, 1000);
            }
            clock?.Gate(-1);
            building += need;
            builds++;
        }
        Inside.Value = true;
        var meter = BuildMemory.Begin(key);
        try { return make(); }
        finally
        {
            BuildMemory.End(meter);
            Inside.Value = false;
            lock (Gate) { building -= need; builds--; Monitor.PulseAll(Gate); }
        }
    }

    public static T Own<T>(Func<T> make)
    {
        if (parked)
        {
            parked = false;
            lock (Gate) blocked--;
        }
        var clock = Waited.Value;
        clock?.Building(1);
        try { return make(); }
        finally { clock?.Building(-1); }
    }

    public static T Await<T>(Lazy<T> l)
    {
        if (l.IsValueCreated) return l.Value;
        var clock = Waited.Value;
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
        }
    }

    public static T Keep<T>((ulong, int) k, T v)
    {
        lock (Gate)
        {
            if (Nodes.Remove(k, out var n)) Recent.Remove(n); else cached += Result(k.Item2);
            Nodes[k] = Recent.AddFirst(k);
            while (cached + building > Limit && Recent.Last != Recent.First && EvictOne()) { }
        }
        return v;
    }

    static bool EvictOne()
    {
        if (Recent.Last is not { } last) return false;
        Recent.RemoveLast();
        Nodes.Remove(last.Value);
        cached -= Result(last.Value.Item2);
        TestWorlds.Forget(last.Value);
        Monitor.PulseAll(Gate);
        return true;
    }

    public static void Log(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        log = new Timer(_ =>
        {
            long ws = Environment.WorkingSet;
            if (ws <= peak) return;
            peak = ws;
            var i = GC.GetGCMemoryInfo();
            string line;
            lock (Gate) line = $"ws {ws / 1e9:F1} GB, GC heap {i.HeapSizeBytes / 1e9:F1} GB, committed {i.TotalCommittedBytes / 1e9:F1} GB, cached {cached / 1e9:F1} GB in {Nodes.Count} worlds, building {builds} reserving {building / 1e9:F1} GB, limit {Limit / 1e9:F1} GB";
            try { File.WriteAllText(path, line + "\n"); } catch (IOException) { }
        }, null, 1000, 1000);
    }
}

sealed class WaitLog : Xunit.Sdk.BeforeAfterTestAttribute
{
    static readonly string? Path = Environment.GetEnvironmentVariable("STABBY_TEST_WAITLOG");

    public override void Before(System.Reflection.MethodInfo methodUnderTest) => WorldBudget.Waited.Value = new();

    public override void After(System.Reflection.MethodInfo methodUnderTest)
    {
        var s = WorldBudget.Waited.Value?.Seconds ?? 0;
        if (Path != null && s >= 0.5) lock (typeof(WaitLog)) File.AppendAllText(Path, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"WAIT {methodUnderTest.DeclaringType!.Name}.{methodUnderTest.Name} {s:F1}\n"));
    }
}

sealed class WaitClock
{
    int active, building, gate;
    long start, total;

    public double Seconds => total / (double)System.Diagnostics.Stopwatch.Frequency;

    public void Enter() => Step(() => active++);

    public void Exit() => Step(() => active--);

    public void Building(int d) => Step(() => building += d);

    public void Gate(int d) => Step(() => gate += d);

    void Step(Action change)
    {
        lock (this)
        {
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            if ((active > 0 && building == 0) || gate > 0) total += now - start;
            change();
            start = now;
        }
    }
}
