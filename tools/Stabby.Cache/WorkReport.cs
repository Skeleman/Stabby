using System.Globalization;
using Stabby.World;

namespace Stabby.Cache;

using Counts = Dictionary<(ulong seed, string kind, int chunk, string name), long>;

public static class WorkReport
{
    public const double JumpShare = 0.25;
    const int Whole = -1;
    const string PerPoint = "edit-checks-per-point", PerThousand = "-per-1000-chunks";

    public static void Print(IEnumerable<KeyValuePair<string, int>> tallies, ulong[] swept, int size, string baselinePath, string outPath, string outSets)
    {
        var raw = Raw(tallies);
        if (raw.Count == 0) return;
        Medians(raw, swept, true);
        if (outPath != "")
        {
            var sets = outSets == "" ? new[] { swept } : outSets.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(Seeds).ToArray();
            var keys = sets.Select(Key).ToHashSet();
            var kept = File.Exists(outPath) ? File.ReadAllLines(outPath).Where(l => !Mine(l, size, keys)).ToList() : new List<string>();
            foreach (var set in sets) kept.AddRange(Baseline(tallies, set, size));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
            File.WriteAllText(outPath, string.Concat(kept.Select(l => l + "\n")));
        }
        if (baselinePath != "" && File.Exists(baselinePath)) foreach (var line in Compare(tallies, swept, size, File.ReadLines(baselinePath))) Console.WriteLine(line);
    }

    public static List<string> Baseline(IEnumerable<KeyValuePair<string, int>> tallies, ulong[] seeds, int size) =>
        Medians(Raw(tallies), seeds, false).OrderBy(kv => Array.IndexOf(WorldChecks.WorkKinds, kv.Key.kind)).ThenBy(kv => kv.Key.metric, StringComparer.Ordinal).Select(kv => $"{size} {Key(seeds)} {kv.Key.kind} {kv.Key.metric} {kv.Value.ToString("R", CultureInfo.InvariantCulture)}").ToList();

    public static List<string> Compare(IEnumerable<KeyValuePair<string, int>> tallies, ulong[] swept, int size, IEnumerable<string> baseline)
    {
        var lines = baseline.Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(f => f.Length == 5 && f[0] == size.ToString(CultureInfo.InvariantCulture)).ToArray();
        var match = lines.Select(f => f[1]).Distinct().Select(k => (key: k, seeds: Seeds(k))).Where(s => s.seeds.All(swept.Contains)).OrderByDescending(s => s.seeds.Length).FirstOrDefault();
        if (match.key == null) return [$"  work baseline: no baseline for seeds {Key(swept)} at {size}"];
        var now = Medians(Raw(tallies), match.seeds, false);
        var said = new List<string>();
        int compared = 0, rose = 0, fell = 0;
        foreach (var f in lines)
        {
            if (f[1] != match.key || !now.TryGetValue((f[2], f[3]), out double v)) continue;
            double b = double.Parse(f[4], CultureInfo.InvariantCulture), least = JumpShare * Math.Max(b, f[3] == PerPoint ? 0.001 : 1);
            compared++;
            if (Math.Abs(v - b) <= least) continue;
            if (v > b) rose++; else fell++;
            said.Add($"  {(v > b ? "WARN " : "")}work {f[2]} {f[3]}: {v:G4} against baseline {b:G4}");
        }
        said.Add($"  work baseline (seeds {match.key}): {compared} counts compared, {rose} rose and {fell} fell more than {JumpShare * 100:F0}%");
        return said;
    }

    static Counts Raw(IEnumerable<KeyValuePair<string, int>> tallies)
    {
        var raw = new Counts();
        foreach (var kv in tallies)
            if (kv.Key.Split(' ') is ["work", var seed, var kind, var chunk, var name] && (chunk == WorldChecks.WorkWhole ? Whole : int.TryParse(chunk, out int n) ? n : (int?)null) is int at) raw[(ulong.Parse(seed, CultureInfo.InvariantCulture), kind, at, name)] = kv.Value;
        return raw;
    }

    static Dictionary<(string kind, string metric), double> Medians(Counts raw, ulong[] seeds, bool print)
    {
        var now = new Dictionary<(string kind, string metric), double>();
        foreach (var kind in WorldChecks.WorkKinds)
        {
            var mine = raw.Where(c => c.Key.kind == kind && c.Key.chunk != Whole && c.Key.name == Fallbacks.Names[Fallbacks.MeshPoints] && seeds.Contains(c.Key.seed)).Select(c => (c.Key.seed, c.Key.chunk)).ToArray();
            if (mine.Length == 0) { if (print) Console.WriteLine($"  work {kind,-5}: no chunk"); continue; }
            long Get((ulong seed, int chunk) c, int k) => raw.GetValueOrDefault((c.seed, kind, c.chunk, Fallbacks.Names[k]));
            double chunks = 0, sum = 0;
            foreach (ulong seed in mine.Select(c => c.seed).Distinct())
            {
                long n = raw.GetValueOrDefault((seed, kind, Whole, "chunks"));
                chunks += n;
                sum += n * (double)Get((seed, Whole), Fallbacks.EditChecks) / Math.Max(1, Get((seed, Whole), Fallbacks.MeshPoints));
            }
            now[(kind, PerPoint)] = chunks == 0 ? 0 : sum / chunks;
            for (int k = 0; k < Fallbacks.MeshFallbackKinds; k++) now[(kind, Fallbacks.Names[k] + PerThousand)] = Median(mine.Select(c => 1000.0 * Get(c, k)));
            if (!print) continue;
            Console.WriteLine($"  work {kind,-5}: {mine.Length} of {chunks} chunks, {now[(kind, PerPoint)]:F3} edit checks per point over all, " + string.Join(", ", Enumerable.Range(0, Fallbacks.MeshFallbackKinds).Select(k => $"{Fallbacks.Names[k]} {mine.Sum(c => Get(c, k))}")));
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
