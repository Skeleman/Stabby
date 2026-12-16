using System.Globalization;

namespace Stabby.World.Tests;

static class BuildMemory
{
    internal sealed class Meter
    {
        public required string Key;
        public long Low = long.MaxValue, Peak;
        public int Overlap;
    }

    internal readonly record struct Mark(long Peak, int Overlap);

    static readonly object Lock = new();
    static readonly List<Meter> Active = new();
    static readonly string? Store = WorldCache.CommonGitDir() is { } d ? Path.Combine(d, "stabby-build-memory.csv") : null;
    static readonly string? RunLog = Environment.GetEnvironmentVariable("STABBY_TEST_BUILDLOG");
    static readonly Dictionary<string, Mark> History = Load(Store);
    static readonly Timer Sampler = new(_ => Sample(), null, 100, 100);

    public static long Reserve(string key, long formula)
    {
        lock (Lock) return History.TryGetValue(key, out var m) ? Need(m, formula) : formula;
    }

    internal static long Need(Mark m, long formula)
    {
        long r = Math.Max(m.Peak + m.Peak / 5, 256L << 20);
        return m.Overlap == 0 ? r : Math.Min(r, formula);
    }

    internal static bool Grew(Mark old, Mark now) => now.Overlap <= old.Overlap && now.Peak > old.Peak + old.Peak / 5;

    internal static bool Better(Mark old, Mark now) => now.Overlap <= old.Overlap || now.Peak < old.Peak;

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

    public static void End(Meter m)
    {
        Sample();
        lock (Lock)
        {
            Active.Remove(m);
            var now = new Mark(m.Peak, m.Overlap);
            bool had = History.TryGetValue(m.Key, out var old), grew = had && Grew(old, now);
            if (!had || Better(old, now)) History[m.Key] = now;
            try
            {
                if (Store != null) File.WriteAllLines(Store, History.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Key},{p.Value.Peak},{p.Value.Overlap}")));
                if (RunLog != null) File.AppendAllText(RunLog, string.Create(CultureInfo.InvariantCulture, $"{m.Key} {m.Peak / 1e9:F2} GB, {m.Overlap} overlapping{(grew ? $", GREW from {old.Peak / 1e9:F2} GB" : "")}\n"));
            }
            catch (IOException) { }
        }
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

    static Dictionary<string, Mark> Load(string? path)
    {
        var all = new Dictionary<string, Mark>();
        try
        {
            if (path == null || !File.Exists(path)) return all;
            foreach (var line in File.ReadAllLines(path))
                if (line.Split(',') is [var k, var p, var o] && long.TryParse(p, CultureInfo.InvariantCulture, out var peak) && int.TryParse(o, CultureInfo.InvariantCulture, out var overlap))
                    all[k] = new Mark(peak, overlap);
        }
        catch (IOException) { }
        return all;
    }
}
