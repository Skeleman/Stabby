using System.Diagnostics;
using System.Globalization;

namespace Stabby.Cache;

public sealed record BakeCost(double WallSeconds, double CpuSeconds, double PeakGb, (string Name, double Seconds)[] Parts)
{
    public const string Header = "date,sha,generator,seed,size,wall_s,cpu_s,peak_gb,violations,part1,part1_s,part2,part2_s,part3,part3_s,part4,part4_s,part5,part5_s";

    public static BakeCost Measure(IEnumerable<(string Name, double Ms)> parts)
    {
        var me = Process.GetCurrentProcess();
        return new((DateTime.Now - me.StartTime).TotalSeconds, me.TotalProcessorTime.TotalSeconds, me.PeakWorkingSet64 / 1073741824.0,
            [.. parts.OrderByDescending(p => p.Ms).Take(5).Select(p => (p.Name.Replace(',', ' '), p.Ms / 1000))]);
    }

    public static string? Path(string? recordedAt) => Environment.GetEnvironmentVariable("STABBY_BAKE_TREND") is { Length: > 0 } p ? p : recordedAt == null || WorldCache.CommonGitDir() is not { } dir ? null : System.IO.Path.Combine(dir, "stabby-bake.csv");

    public void Append(string path, string sha, int generator, ulong seed, int size, int violations)
    {
        string key = $",{sha},{generator},{seed},{size},";
        static string f(double d, string fmt) => d.ToString(fmt, CultureInfo.InvariantCulture);
        if (File.Exists(path) && File.ReadLines(path).Any(l => l.Contains(key))) return;
        var row = string.Join(',', [DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), sha, generator.ToString(CultureInfo.InvariantCulture), seed.ToString(CultureInfo.InvariantCulture), size.ToString(CultureInfo.InvariantCulture),
            f(WallSeconds, "0"), f(CpuSeconds, "0"), f(PeakGb, "0.0"), violations.ToString(CultureInfo.InvariantCulture),
            .. Enumerable.Range(0, 5).SelectMany(i => i < Parts.Length ? new[] { Parts[i].Name, f(Parts[i].Seconds, "0.0") } : ["", ""])]);
        File.AppendAllText(path, (File.Exists(path) ? "" : Header + "\n") + row + "\n");
    }
}
