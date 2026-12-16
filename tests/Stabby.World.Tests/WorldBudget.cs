namespace Stabby.World.Tests;

static class WorldBudget
{
    static readonly object Gate = new();
    static readonly LinkedList<(ulong, int)> Recent = new();
    static readonly Dictionary<(ulong, int), LinkedListNode<(ulong, int)>> Nodes = new();
    static readonly AsyncLocal<bool> Inside = new();
    static readonly long Limit = LimitBytes();
    static long cached, building, peak;
    static int builds;
    static Timer? log;

    static long LimitBytes()
    {
        if (double.TryParse(Environment.GetEnvironmentVariable("STABBY_TEST_WORLDS"), System.Globalization.CultureInfo.InvariantCulture, out var gb)) return (long)(gb * (1L << 30));
        GC.Collect(0);
        var i = GC.GetGCMemoryInfo();
        return Math.Clamp(i.TotalAvailableMemoryBytes - i.MemoryLoadBytes - (8L << 30), 4L << 30, 20L << 30);
    }

    public static long Result(int size) => (long)size * size * 160 + (32L << 20);

    public static long Scratch(int size) => size <= 128 ? 3L << 29 : size <= 256 ? 3L << 30 : size <= 1024 ? 8L << 30 : (long)((10.5 * (1L << 30)) * ((double)size * size / (2048.0 * 2048)));

    public static GeneratedWorld Generate(WorldConfig c, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, WorldSketch? sketch = null, Action<string>? stage = null, ObjectLibrary? objects = null, CaveLibrary? caves = null, ErosionLedger? ledger = null) =>
        Build(c.Size, () => WorldGenerator.Generate(c, biomes, materials, sketch!, stage!, objects!, caves!, ledger!));

    public static T Build<T>(int size, Func<T> make)
    {
        if (Inside.Value) return make();
        long need = Scratch(size) + Result(size);
        lock (Gate)
        {
            var waited = System.Diagnostics.Stopwatch.StartNew();
            while (true)
            {
                while (cached + building + need > Limit && EvictOne()) { }
                if (cached + building + need <= Limit || builds == 0 || waited.Elapsed.TotalSeconds > 60) break;
                Monitor.Wait(Gate, 1000);
            }
            building += need;
            builds++;
        }
        Inside.Value = true;
        try { return make(); }
        finally
        {
            Inside.Value = false;
            lock (Gate) { building -= need; builds--; Monitor.PulseAll(Gate); }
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
