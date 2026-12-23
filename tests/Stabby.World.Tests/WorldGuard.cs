using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace Stabby.World.Tests;

static class WorldGuard
{
    sealed record Entry(WeakReference<GeneratedWorld> World, ulong Hash);

    static readonly ConcurrentDictionary<string, Entry> Entries = new();
    static readonly ConcurrentBag<string> Violations = [];
    static long ticks;

    public static TimeSpan Spent => TimeSpan.FromTicks(Interlocked.Read(ref ticks));

    static readonly bool Off = Environment.GetEnvironmentVariable("STABBY_WORLD_GUARD") == "0";

    static WorldGuard()
    {
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            Check();
            foreach (var v in Violations) Console.Error.WriteLine("WorldGuard: " + v);
            if (!Violations.IsEmpty) Environment.ExitCode = 1;
        };
    }

    public static GeneratedWorld Record(string name, GeneratedWorld w)
    {
        if (Off) return w;
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        Entries[name] = new Entry(new WeakReference<GeneratedWorld>(w), Hash(w));
        Add(start);
        return w;
    }

    public static void Release(string name)
    {
        if (!Entries.TryRemove(name, out var e) || !e.World.TryGetTarget(out var w)) return;
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        if (Hash(w) != e.Hash) Violations.Add(name);
        Add(start);
    }

    public static string[] Check()
    {
        var bad = new List<string>();
        foreach (var (name, e) in Entries)
            if (e.World.TryGetTarget(out var w) && Compare(name, w, e.Hash) is { } v) bad.Add(v);
        return [.. bad, .. Violations];
    }

    public static string? Compare(string name, GeneratedWorld w, ulong expected)
    {
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        var ok = Hash(w) == expected;
        Add(start);
        return ok ? null : name;
    }

    public static ulong Hash(GeneratedWorld w)
    {
        var h = Mix(14695981039346656037UL, MemoryMarshal.AsBytes(w.Height.AsSpan()));
        if (w.Rest is { } r) h = Mix(h, r.Dense());
        if (w.Loose is { } lo) h = Mix(h, lo.Dense());
        if (w.Ground is { } g) h = Mix(h, g.Dense());
        return h;
    }

    static ulong Mix(ulong h, ReadOnlySpan<byte> bytes)
    {
        var words = MemoryMarshal.Cast<byte, ulong>(bytes);
        foreach (var x in words) h = (h ^ x) * 1099511628211UL;
        foreach (var b in bytes[(words.Length * 8)..]) h = (h ^ b) * 1099511628211UL;
        return h;
    }

    static void Add(long start) => Interlocked.Add(ref ticks, (System.Diagnostics.Stopwatch.GetTimestamp() - start) * TimeSpan.TicksPerSecond / System.Diagnostics.Stopwatch.Frequency);
}
