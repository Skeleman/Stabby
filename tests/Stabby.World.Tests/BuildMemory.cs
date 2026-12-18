using System.Diagnostics;
using System.Globalization;

namespace Stabby.World.Tests;

static class BuildMemory
{
    internal sealed class Meter
    {
        public required string Key;
        public long Low = long.MaxValue, Peak, Start = Stopwatch.GetTimestamp();
        public int Overlap;
    }

    internal readonly record struct Entry(long Clean, long Probe);

    internal static readonly bool Probing = Environment.GetEnvironmentVariable("STABBY_BUILD_PROBE") == "1";
    static readonly object Lock = new();
    static readonly List<Meter> Active = new();
    static readonly string? Store = WorldCache.CommonGitDir() is { } d ? Path.Combine(d, "stabby-build-memory.csv") : null;
    static readonly string? RunLog = Environment.GetEnvironmentVariable("STABBY_TEST_BUILDLOG");
    static readonly Dictionary<string, Entry> History = Load(Store);
    static readonly HashSet<string> Mine = new();
    static readonly Timer Sampler = new(_ => Sample(), null, 100, 100);

    public static long Reserve(string key, long formula)
    {
        lock (Lock) return Pick(History.TryGetValue(key, out var e) ? e : null, formula);
    }

    internal static long Pick(Entry? e, long formula) => e is { } x && Math.Max(x.Clean, x.Probe) > 0 ? Need(Math.Max(x.Clean, x.Probe)) : formula;

    internal static long Need(long peak) => Math.Max(peak + peak / 5, 256L << 20);

    internal static bool Grew(long old, long now) => old > 0 && now > old + old / 5;

    internal static Entry? Update(Entry? old, long peak, int overlap, bool probe) =>
        overlap > 0 ? old : new(peak, probe ? peak : old?.Probe ?? 0);

    public static Meter Begin(string key)
    {
        var m = new Meter { Key = key };
        lock (Lock)
        {
            foreach (var a in Active) a.Overlap++;
            m.Overlap = Active.Count;
            Active.Add(m);
        }
        Sample();
        return m;
    }

    public static void End(Meter m, bool record = true)
    {
        Sample();
        lock (Lock)
        {
            Active.Remove(m);
            if (!record) return;
            bool had = History.TryGetValue(m.Key, out var e);
            if (Update(had ? e : null, m.Peak, m.Overlap, Probing) is not { } now) return;
            bool changed = !had || now != e;
            History[m.Key] = now;
            if (changed) Mine.Add(m.Key);
            try
            {
                if (changed && Store != null) Save(Store);
                if (Probing && RunLog != null)
                    File.AppendAllText(RunLog, string.Create(CultureInfo.InvariantCulture, $"{m.Key} {m.Peak / 1e9:F2} GB {Stopwatch.GetElapsedTime(m.Start).TotalSeconds:F0} s{(Grew(e.Probe, m.Peak) ? $", GREW from {e.Probe / 1e9:F2} GB" : "")}\n"));
            }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
        }
    }

    static void Save(string store)
    {
        var all = Load(store);
        foreach (var k in Mine) all[k] = History[k];
        var tmp = $"{store}.{Environment.ProcessId}.tmp";
        File.WriteAllLines(tmp, all.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Key},{p.Value.Clean},{p.Value.Probe}")));
        File.Move(tmp, store, true);
    }

    static void Sample()
    {
        lock (Lock)
        {
            if (Active.Count == 0) return;
            long h = GC.GetTotalMemory(false);
            foreach (var a in Active)
            {
                a.Low = Math.Min(a.Low, h);
                a.Peak = Math.Max(a.Peak, h - a.Low);
            }
        }
    }

    static Dictionary<string, Entry> Load(string? path)
    {
        var all = new Dictionary<string, Entry>();
        try
        {
            if (path == null || !File.Exists(path)) return all;
            foreach (var line in File.ReadAllLines(path))
                if (line.Split(',') is [var k, var c, var p] && long.TryParse(c, CultureInfo.InvariantCulture, out var clean) && long.TryParse(p, CultureInfo.InvariantCulture, out var probe))
                    all[k] = new Entry(clean, probe);
        }
        catch (IOException) { }
        return all;
    }
}
