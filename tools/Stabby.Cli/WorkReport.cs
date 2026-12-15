using System.Collections.Concurrent;
using System.Globalization;
using Stabby.World;

namespace Stabby.Cli;

static class WorkReport
{
    public const double JumpShare = 0.25;
    const string PerPoint = "edit-checks-per-point", PerThousand = "-per-1000-chunks";

    public static void Print(ConcurrentDictionary<string, int> tallies, int size, string baselinePath, string outPath)
    {
        var seeds = new Dictionary<(string kind, string name), List<double>>();
        var chunkSeeds = new Dictionary<string, int>();
        var raw = new Dictionary<(int seed, string kind, string name), long>();
        foreach (var kv in tallies)
        {
            var p = kv.Key.Split(' ');
            if (p.Length == 4 && p[0] == "work") raw[(int.Parse(p[1], CultureInfo.InvariantCulture), p[2], p[3])] = kv.Value;
        }
        if (raw.Count == 0) return;
        var now = new Dictionary<(string kind, string metric), double>();
        foreach (var kind in WorldChecks.WorkKinds)
        {
            var mine = raw.Where(kv => kv.Key.kind == kind && kv.Key.name == "chunks" && kv.Value > 0).Select(kv => kv.Key.seed).OrderBy(s => s).ToArray();
            if (mine.Length == 0) { Console.WriteLine($"  work {kind,-5}: no chunk"); continue; }
            long Get(int seed, int k) => raw.GetValueOrDefault((seed, kind, Fallbacks.Names[k]));
            now[(kind, PerPoint)] = Median(mine.Select(s => Get(s, Fallbacks.MeshPoints) == 0 ? 0 : (double)Get(s, Fallbacks.EditChecks) / Get(s, Fallbacks.MeshPoints)));
            for (int k = 0; k < Fallbacks.FallbackKinds; k++) now[(kind, Fallbacks.Names[k] + PerThousand)] = Median(mine.Select(s => 1000.0 * Get(s, k)));
            long points = mine.Sum(s => Get(s, Fallbacks.MeshPoints)), checks = mine.Sum(s => Get(s, Fallbacks.EditChecks));
            Console.WriteLine($"  work {kind,-5}: {mine.Length} chunks, {points} mesh points, {checks} edit checks, median {now[(kind, PerPoint)]:F3} per point, " + string.Join(", ", Enumerable.Range(0, Fallbacks.FallbackKinds).Select(k => $"{Fallbacks.Names[k]} {mine.Sum(s => Get(s, k))}")));
        }
        if (outPath != "")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
            File.WriteAllText(outPath, string.Concat(now.OrderBy(kv => Array.IndexOf(WorldChecks.WorkKinds, kv.Key.kind)).ThenBy(kv => kv.Key.metric, StringComparer.Ordinal).Select(kv => $"{size} {kv.Key.kind} {kv.Key.metric} {kv.Value.ToString("R", CultureInfo.InvariantCulture)}\n")));
        }
        if (baselinePath == "" || !File.Exists(baselinePath)) return;
        int compared = 0, warned = 0;
        foreach (var line in File.ReadLines(baselinePath))
        {
            var f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (f.Length != 4 || f[0] != size.ToString(CultureInfo.InvariantCulture)) continue;
            if (!now.TryGetValue((f[1], f[2]), out double v)) continue;
            double b = double.Parse(f[3], CultureInfo.InvariantCulture);
            compared++;
            if (Math.Abs(v - b) <= JumpShare * Math.Max(b, f[2] == PerPoint ? 0.001 : 1)) continue;
            warned++;
            Console.WriteLine($"  WARN work {f[1]} {f[2]}: {v:G4} against baseline {b:G4}");
        }
        Console.WriteLine($"  work baseline: {compared} counts compared, {warned} jumped more than {JumpShare * 100:F0}%");
    }

    static double Median(IEnumerable<double> values)
    {
        var a = values.OrderBy(x => x).ToArray();
        return a.Length % 2 == 1 ? a[a.Length / 2] : 0.5 * (a[a.Length / 2 - 1] + a[a.Length / 2]);
    }
}
