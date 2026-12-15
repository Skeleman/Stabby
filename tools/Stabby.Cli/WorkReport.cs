using System.Collections.Concurrent;
using System.Globalization;
using Stabby.World;

namespace Stabby.Cli;

static class WorkReport
{
    public const double JumpShare = 0.25;

    public static void Print(ConcurrentDictionary<string, int> tallies, int size, string baselinePath, string outPath)
    {
        var now = new SortedDictionary<(int seed, string kind, string name), long>(Comparer<(int seed, string kind, string name)>.Create((a, b) =>
            a.seed != b.seed ? a.seed.CompareTo(b.seed) : a.kind != b.kind ? Array.IndexOf(WorldChecks.WorkKinds, a.kind).CompareTo(Array.IndexOf(WorldChecks.WorkKinds, b.kind)) : string.CompareOrdinal(a.name, b.name)));
        foreach (var kv in tallies)
        {
            var p = kv.Key.Split(' ');
            if (p.Length != 4 || p[0] != "work") continue;
            now[(int.Parse(p[1], CultureInfo.InvariantCulture), p[2], p[3])] = kv.Value;
        }
        if (now.Count == 0) return;
        foreach (var kind in WorldChecks.WorkKinds)
        {
            long Sum(string name) => now.Where(kv => kv.Key.kind == kind && kv.Key.name == name).Sum(kv => kv.Value);
            long chunks = Sum("chunks"), points = Sum(Fallbacks.Names[Fallbacks.MeshPoints]), checks = Sum(Fallbacks.Names[Fallbacks.EditChecks]);
            if (chunks == 0) { Console.WriteLine($"  work {kind,-5}: no chunk"); continue; }
            var falls = string.Join(", ", Enumerable.Range(0, Fallbacks.FallbackKinds).Select(k => $"{Fallbacks.Names[k]} {Sum(Fallbacks.Names[k])}"));
            Console.WriteLine($"  work {kind,-5}: {chunks} chunks, {points} mesh points, {checks} edit checks ({(points == 0 ? 0 : (double)checks / points):F2} per point), {falls}");
        }
        if (outPath != "") { Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!); File.WriteAllText(outPath, string.Concat(now.Select(kv => $"{size} {kv.Key.seed} {kv.Key.kind} {kv.Key.name} {kv.Value}\n"))); }
        if (baselinePath == "" || !File.Exists(baselinePath)) return;
        int compared = 0, warned = 0;
        foreach (var line in File.ReadLines(baselinePath))
        {
            var f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (f.Length != 5 || f[0] != size.ToString(CultureInfo.InvariantCulture)) continue;
            if (!now.TryGetValue((int.Parse(f[1], CultureInfo.InvariantCulture), f[2], f[3]), out long v)) continue;
            long b = long.Parse(f[4], CultureInfo.InvariantCulture);
            compared++;
            if (Math.Abs(v - b) <= JumpShare * Math.Max(b, 1)) continue;
            warned++;
            Console.WriteLine($"  WARN work seed {f[1]} {f[2]} {f[3]}: {v} against baseline {b} ({(b == 0 ? "from none" : $"{(v - b) * 100.0 / b:+0;-0}%")})");
        }
        Console.WriteLine($"  work baseline: {compared} counts compared, {warned} jumped more than {JumpShare * 100:F0}%");
    }
}
