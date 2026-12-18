using System.Collections.Concurrent;
using Stabby.Content;

namespace Stabby.World.Tests;

static class Needs
{
    public static readonly string[] Stages = ["ground", "rock", "natural", "placed"];
    static readonly IFormatProvider Inv = System.Globalization.CultureInfo.InvariantCulture;
    static readonly AsyncLocal<string?> Current = new();
    static readonly ConcurrentDictionary<string, ConcurrentDictionary<(ulong, int), int>> Seen = new();
    static readonly ConcurrentDictionary<string, int> Runs = new();
    static readonly Dictionary<string, ((ulong, int)[] Keys, int Runs)> ByTest = new();
    static readonly Dictionary<(ulong, int), int> Left = new();
    static readonly Dictionary<(ulong, int), int> Deepest = new();
    static readonly string? Observed = Environment.GetEnvironmentVariable("STABBY_TEST_WAITLOG") is { Length: > 0 } p ? Path.Combine(Path.GetDirectoryName(p)!, "needs.txt") : null;

    public static string File => Path.Combine(Path.GetDirectoryName(ContentLoader.FindContentRoot(AppContext.BaseDirectory))!, "tests", "Stabby.World.Tests", "needs.txt");

    public static void Load()
    {
        if (Observed != null) AppDomain.CurrentDomain.ProcessExit += (_, _) => Write(Observed);
        if (!System.IO.File.Exists(File)) return;
        foreach (var line in System.IO.File.ReadAllLines(File))
        {
            var t = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (t.Length < 2) continue;
            var name = t[0].Split('*');
            Declare(name[0], name.Length > 1 ? int.Parse(name[1], Inv) : 1, t.Skip(1).Select(e => (e.Split(':')[0], e.Split(':')[1].Split('@'))).Select(e => (e.Item1, ulong.Parse(e.Item2[0], Inv), int.Parse(e.Item2[1], Inv))));
        }
    }

    internal static void Declare(string test, int runs, IEnumerable<(string Stage, ulong Seed, int Size)> needs)
    {
        lock (Left)
        {
            var keys = new HashSet<(ulong, int)>();
            foreach (var (stage, seed, size) in needs)
            {
                var k = (seed, size);
                if (keys.Add(k)) Left[k] = Left.GetValueOrDefault(k) + 1;
                Deepest[k] = Math.Max(Deepest.GetValueOrDefault(k, -1), Array.IndexOf(Stages, stage));
            }
            ByTest[test] = ([.. keys], runs);
        }
    }

    public static IEnumerable<(string Stage, ulong Seed, int Size)> Cold()
    {
        foreach (var (k, s) in Deepest.OrderByDescending(e => e.Key.Item2))
            if (!WorldCache.Has(Name(Stages[s], k), Stage(Stages[s]))) yield return (Stages[s], k.Item1, k.Item2);
    }

    static string Name(string stage, (ulong, int) k) => $"{(stage == "ground" ? "world" : stage)}-{k.Item1}-{k.Item2}";

    static CacheStage Stage(string stage) => stage switch { "ground" => CacheStage.Ground, "rock" => CacheStage.Rock, "natural" => CacheStage.Natural, _ => CacheStage.Placed };

    public static void Begin(System.Reflection.MethodInfo m)
    {
        Current.Value = $"{m.DeclaringType!.Name}.{m.Name}";
        Runs.AddOrUpdate(Current.Value, 1, (_, n) => n + 1);
    }

    public static void End(System.Reflection.MethodInfo m)
    {
        Current.Value = null;
        Done($"{m.DeclaringType!.Name}.{m.Name}");
    }

    internal static void Done(string test)
    {
        lock (Left)
        {
            if (!ByTest.TryGetValue(test, out var e)) return;
            if (e.Runs > 1) { ByTest[test] = (e.Keys, e.Runs - 1); return; }
            ByTest.Remove(test);
            foreach (var k in e.Keys) Left[k]--;
        }
    }

    public static void Use(string stage, (ulong, int) k)
    {
        if (Current.Value is not { } test) return;
        var s = Array.IndexOf(Stages, stage);
        Seen.GetOrAdd(test, _ => new()).AddOrUpdate(k, s, (_, was) => Math.Max(was, s));
    }

    public static bool Pinned((ulong, int) k)
    {
        lock (Left) return Left.GetValueOrDefault(k) > 0;
    }

    static void Write(string path)
    {
        var lines = Seen.OrderBy(e => e.Key, StringComparer.Ordinal)
            .Select(e => e.Key + (Runs.GetValueOrDefault(e.Key) is > 1 and var n ? $"*{n}" : "") + " " + string.Join(' ', e.Value.OrderBy(k => k.Key).Select(k => $"{Stages[k.Value]}:{k.Key.Item1}@{k.Key.Item2}")));
        try { System.IO.File.WriteAllText(path, string.Concat(lines.Select(l => l + "\n"))); } catch (IOException) { }
    }
}
