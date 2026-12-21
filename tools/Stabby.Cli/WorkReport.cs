using System.Collections.Concurrent;
using System.Globalization;
using Stabby.World;

namespace Stabby.Cli;

static class WorkReport
{
    public const double JumpShare = 0.25;
    const string PerPoint = "edit-checks-per-point", PerThousand = "-per-1000-chunks";

    public static void Print(ConcurrentDictionary<string, int> tallies, ulong[] swept, int size, string baselinePath, string outPath, string outSets)
    {
        var raw = new Dictionary<(ulong seed, string kind, string name), long>();
        foreach (var kv in tallies)
        {
            var p = kv.Key.Split(' ');
            if (p.Length == 4 && p[0] == "work") raw[(ulong.Parse(p[1], CultureInfo.InvariantCulture), p[2], p[3])] = kv.Value;
        }
        if (raw.Count == 0) return;
        var all = Key(swept);
        Medians(raw, swept, true);
        if (outPath != "")
        {
            var sets = outSets == "" ? new[] { swept } : outSets.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(Seeds).ToArray();
            var keys = sets.Select(Key).ToHashSet();
            var kept = File.Exists(outPath) ? File.ReadAllLines(outPath).Where(l => !Mine(l, size, keys)).ToList() : new List<string>();
            foreach (var set in sets)
                kept.AddRange(Medians(raw, set, false).OrderBy(kv => Array.IndexOf(WorldChecks.WorkKinds, kv.Key.kind)).ThenBy(kv => kv.Key.metric, StringComparer.Ordinal).Select(kv => $"{size} {Key(set)} {kv.Key.kind} {kv.Key.metric} {kv.Value.ToString("R", CultureInfo.InvariantCulture)}"));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
            File.WriteAllText(outPath, string.Concat(kept.Select(l => l + "\n")));
        }
        if (baselinePath == "" || !File.Exists(baselinePath)) return;
        var lines = File.ReadLines(baselinePath).Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(f => f.Length == 5 && f[0] == size.ToString(CultureInfo.InvariantCulture)).ToArray();
        var match = lines.Select(f => f[1]).Distinct().Select(k => (key: k, seeds: Seeds(k))).Where(s => s.seeds.All(swept.Contains)).OrderByDescending(s => s.seeds.Length).FirstOrDefault();
        if (match.key == null) { Console.WriteLine($"  work baseline: no baseline for seeds {all} at {size}"); return; }
        var then = Medians(raw, match.seeds, false);
        int compared = 0, warned = 0;
        foreach (var f in lines)
        {
            if (f[1] != match.key || !then.TryGetValue((f[2], f[3]), out double v)) continue;
            double b = double.Parse(f[4], CultureInfo.InvariantCulture);
            compared++;
            if (Math.Abs(v - b) <= JumpShare * Math.Max(b, f[3] == PerPoint ? 0.001 : 1)) continue;
            warned++;
            Console.WriteLine($"  WARN work {f[2]} {f[3]}: {v:G4} against baseline {b:G4}");
        }
        Console.WriteLine($"  work baseline (seeds {match.key}): {compared} counts compared, {warned} jumped more than {JumpShare * 100:F0}%");
    }

    static Dictionary<(string kind, string metric), double> Medians(Dictionary<(ulong seed, string kind, string name), long> raw, ulong[] seeds, bool print)
    {
        var now = new Dictionary<(string kind, string metric), double>();
        foreach (var kind in WorldChecks.WorkKinds)
        {
            var mine = seeds.Where(s => raw.GetValueOrDefault((s, kind, "chunks")) > 0).OrderBy(s => s).ToArray();
            if (mine.Length == 0) { if (print) Console.WriteLine($"  work {kind,-5}: no chunk"); continue; }
            long Get(ulong seed, int k) => raw.GetValueOrDefault((seed, kind, Fallbacks.Names[k]));
            now[(kind, PerPoint)] = Median(mine.Select(s => Get(s, Fallbacks.MeshPoints) == 0 ? 0 : (double)Get(s, Fallbacks.EditChecks) / Get(s, Fallbacks.MeshPoints)));
            for (int k = 0; k < Fallbacks.MeshFallbackKinds; k++) now[(kind, Fallbacks.Names[k] + PerThousand)] = Median(mine.Select(s => 1000.0 * Get(s, k)));
            if (!print) continue;
            long points = mine.Sum(s => Get(s, Fallbacks.MeshPoints)), checks = mine.Sum(s => Get(s, Fallbacks.EditChecks));
            Console.WriteLine($"  work {kind,-5}: {mine.Length} chunks, {points} mesh points, {checks} edit checks, median {now[(kind, PerPoint)]:F3} per point, " + string.Join(", ", Enumerable.Range(0, Fallbacks.MeshFallbackKinds).Select(k => $"{Fallbacks.Names[k]} {mine.Sum(s => Get(s, k))}")));
        }
        return now;
    }

    static bool Mine(string line, int size, HashSet<string> keys)
    {
        var f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return f.Length == 5 && f[0] == size.ToString(CultureInfo.InvariantCulture) && keys.Contains(f[1]);
    }

    static ulong[] Seeds(string key) => key.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => ulong.Parse(x, CultureInfo.InvariantCulture)).ToArray();

    static string Key(ulong[] seeds) => string.Join(",", seeds.OrderBy(s => s).Select(s => s.ToString(CultureInfo.InvariantCulture)));

    static double Median(IEnumerable<double> values)
    {
        var a = values.OrderBy(x => x).ToArray();
        return a.Length % 2 == 1 ? a[a.Length / 2] : 0.5 * (a[a.Length / 2 - 1] + a[a.Length / 2]);
    }
}
