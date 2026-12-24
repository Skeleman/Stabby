using System.Globalization;

namespace Stabby.Cache;

public sealed record FootprintRow(ulong Seed, int Size, string Kind, string Name, long Value, double Held)
{
    public string World => $"{Seed}:{Size}";
    public string Key => $"{World}\t{Kind}\t{Name}";
    public string Line => FormattableString.Invariant($"{Key}\t{Value}\t{Held:F3}");

    public static FootprintRow? Parse(string[] p) =>
        p.Length == 5 && p[0].Split(':') is [var seed, var size] ? new(ulong.Parse(seed, CultureInfo.InvariantCulture), int.Parse(size, CultureInfo.InvariantCulture), p[1], p[2], long.Parse(p[3], CultureInfo.InvariantCulture), double.Parse(p[4], CultureInfo.InvariantCulture)) : null;
}

public static class FootprintLog
{
    public enum Growth { None, Features, Edges, Cells, Faster }

    public enum Because { Held, Answer, Freed, Capped }

    public const long Floor = 65536;
    public const int Records = 30;
    public const double Rise = 1.1, HeldShare = 0.5, EdgeFrom = 2.5, CellsFrom = 8, FasterFrom = 20, Drift = 1.25;
    static readonly string[] Sizes = ["disk", "managed"];
    static readonly string[] Words = ["not measured", "like features", "like edges", "like the cell count", "faster than the cell count"];

    public static readonly (string Name, Because Why, string Reason)[] Dense =
    [
        ("gen ", Because.Freed, "generation only, dropped before the world is saved"),
        ("bake ", Because.Freed, "bake only, what play keeps is judged in its load row"),
        ("load W.Height", Because.Held, "terrain height, read on every ground sample"),
        ("load Detail.arrays.Offsets", Because.Held, "strata offset, differs in every cell"),
        ("load Detail.arrays.Hard", Because.Held, "rock hardness, differs in every cell"),
        ("load W.Sea", Because.Answer, "land or sea, no default stands in for it"),
        ("load W.Ground", Because.Answer, "ground kind, no default stands in for it"),
        ("load W.Climate.PrecipitationMm", Because.Capped, "climate nodes, same size from 2048 up"),
        ("load W.Biome.Nodes", Because.Capped, "biome nodes, same size from 2048 up"),
        ("load W.Variant.Nodes", Because.Capped, "biome variant nodes, same size from 2048 up"),
        ("load Detail.arrays.RockBlocks", Because.Capped, "tone blocks, same size from 2048 up"),
        ("load Detail.arrays.Wall", Because.Capped, "wall blocks, same size from 2048 up"),
        ("load Ground.View.Cover", Because.Answer, "cover tiles that are not all one value, 0 is water"),
        ("load Ground.View.Field", Because.Capped, "heights with near detail, at most 2048 samples a side"),
    ];

    public static string Field(string stage, string path) => stage + " " + string.Join('.', path.Split('.').Take(3)).TrimEnd('[', ']');

    public static double Ratio(long small, int smallSize, long big, int bigSize) => Math.Pow((double)big / small, 2 / Math.Log2((double)bigSize / smallSize));

    public static Growth Of(double ratio) => ratio >= FasterFrom ? Growth.Faster : ratio >= CellsFrom ? Growth.Cells : ratio >= EdgeFrom ? Growth.Edges : Growth.Features;

    public static Dictionary<string, (Growth Class, double Ratio, FootprintRow Big)> Grown(IEnumerable<FootprintRow> rows)
    {
        var all = new Dictionary<string, (Growth, double, FootprintRow)>();
        foreach (var g in rows.Where(r => Sizes.Contains(r.Kind) && !r.Name.EndsWith(" raw", StringComparison.Ordinal)).GroupBy(r => (r.Seed, r.Name)))
        {
            var (small, big) = (g.MinBy(r => r.Size)!, g.MaxBy(r => r.Size)!);
            if (small.Size == big.Size || small.Value <= 0 || big.Value < Floor) continue;
            double ratio = Ratio(small.Value, small.Size, big.Value, big.Size);
            all[$"{g.Key.Seed} {g.Key.Name}"] = (Of(ratio), ratio, big);
        }
        return all;
    }

    static string? Breach(Growth c, FootprintRow r)
    {
        if (c < Growth.Cells) return null;
        if (r.Kind == "disk") return c == Growth.Faster ? "faster than the cell count" : null;
        var entry = Dense.FirstOrDefault(d => d.Name.EndsWith(' ') ? r.Name.StartsWith(d.Name, StringComparison.Ordinal) : r.Name == d.Name);
        if (entry.Why == Because.Freed && entry.Name != null) return null;
        if (c == Growth.Faster) return "faster than the cell count";
        if (entry.Name == null) return "not on the dense list";
        return entry.Why == Because.Held && r.Held < HeldShare ? "on the dense list but under half held" : null;
    }

    static string Text(FormattableString s) => FormattableString.Invariant(s);

    static string Size(FootprintRow r) => Sizes.Contains(r.Kind) ? Bytes(r.Value) : r.Value.ToString(CultureInfo.InvariantCulture);

    public static string Bytes(long b) => b >= 1_000_000 ? Text($"{b / 1e6:F1} MB") : Text($"{b / 1e3:F0} KB");

    static string Held(FootprintRow r) => Text($"{100 * r.Held:F0}% held");

    public static List<string> Table(IReadOnlyList<FootprintRow> rows, int top)
    {
        var sizes = rows.Select(r => r.Size).Distinct().Order().ToArray();
        var lines = new List<string> { $"| Kind | Row | {string.Join(" | ", sizes)} | Growth |", $"|---|---|{string.Concat(sizes.Select(_ => "---|"))}---|" };
        foreach (var kind in rows.GroupBy(r => r.Kind))
            foreach (var g in kind.GroupBy(r => r.Name).OrderByDescending(g => g.Max(r => r.Value)).Take(top))
            {
                var (small, big) = (g.MinBy(r => r.Size)!, g.MaxBy(r => r.Size)!);
                string growth = small.Size == big.Size || small.Value <= 0 || big.Value <= 0 ? "-" : Text($"x{Ratio(small.Value, small.Size, big.Value, big.Size):F1}");
                lines.Add($"| {kind.Key} | {g.Key} | {string.Join(" | ", sizes.Select(z => g.FirstOrDefault(r => r.Size == z) is { } r ? Bytes(r.Value) : "-"))} | {growth} |");
            }
        return lines;
    }

    public static List<string> Compare(IReadOnlyList<FootprintRow> old, IReadOnlyList<FootprintRow> now)
    {
        var said = new List<string>();
        void Warn(string s) => said.Add("FOOTPRINT WARN: " + s);
        var was = old.ToDictionary(r => r.Key);
        var worlds = old.Select(r => r.World).ToHashSet();
        var fresh = now.Select(r => r.World).Distinct().Where(w => !worlds.Contains(w)).ToList();
        if (fresh.Count > 0) said.Add($"FOOTPRINT: first record of {string.Join(", ", fresh)}");
        foreach (var r in now)
        {
            if (r.Kind is "time" or "process" or "other" || !worlds.Contains(r.World)) continue;
            bool sized = Sizes.Contains(r.Kind);
            if (!was.TryGetValue(r.Key, out var o))
            {
                if (sized ? r.Value >= Floor : r.Value > 0) Warn($"{r.Kind} {r.Name} at {r.World} is new, {Size(r)}");
            }
            else if (!sized && o.Value == 0 && r.Value > 0) Warn($"{r.Kind} {r.Name} at {r.World} went from 0 to {r.Value}");
            else if (!(sized && r.Value < Floor) && o.Value > 0 && r.Value > Rise * o.Value) Warn(Text($"{r.Kind} {r.Name} at {r.World} grew {100.0 * (r.Value - o.Value) / o.Value:F0}% ({Size(o)} -> {Size(r)})"));
        }
        var here = now.Select(r => r.Key).ToHashSet();
        var measured = now.Select(r => r.World).ToHashSet();
        var gone = old.Where(r => Sizes.Contains(r.Kind) && r.Value >= Floor && measured.Contains(r.World) && !here.Contains(r.Key)).OrderByDescending(r => r.Value).ToList();
        if (gone.Count > 0) said.Add($"FOOTPRINT: {gone.Count} rows gone, {Bytes(gone.Sum(r => r.Value))}: {string.Join(", ", gone.Take(5).Select(r => $"{r.Name} at {r.World}"))}{(gone.Count > 5 ? ", ..." : "")}");
        var before = Grown(old);
        var still = new List<string>();
        foreach (var (key, (kind, ratio, r)) in Grown(now).OrderByDescending(g => g.Value.Big.Value))
        {
            bool had = before.TryGetValue(key, out var b);
            if (had && b.Class != kind && Math.Max(ratio / b.Ratio, b.Ratio / ratio) >= Drift) Warn(Text($"{r.Name} on seed {r.Seed} now grows {Words[(int)kind]}, x{ratio:F1} per 4x side, was {Words[(int)b.Class]}, x{b.Ratio:F1}"));
            if (Breach(kind, r) is not { } why) continue;
            if (old.Count > 0 && !(had && Breach(b.Class, b.Big) != null)) Warn(Text($"{r.Name} on seed {r.Seed} grows x{ratio:F1} per 4x side, {why}: {Bytes(r.Value)} at {r.Size}, {Held(r)}"));
            else still.Add(Text($"{r.Name} x{ratio:F0} {Held(r)}"));
        }
        if (still.Count > 0) Warn($"{still.Count} rows still grow with the cells against rule 16: {string.Join(", ", still.Distinct())}");
        return said;
    }

    public static (string Stamp, List<FootprintRow> Rows) Last(string file)
    {
        if (!File.Exists(file)) return ("", []);
        var lines = File.ReadAllLines(file);
        string stamp = lines.Length == 0 ? "" : lines[^1].Split('\t')[0];
        return (stamp, [.. lines.Select(l => l.Split('\t')).Where(p => p[0] == stamp).Select(p => FootprintRow.Parse(p[1..])).OfType<FootprintRow>()]);
    }

    public static void Append(string file, string stamp, IEnumerable<FootprintRow> rows)
    {
        var lines = (File.Exists(file) ? File.ReadAllLines(file) : []).Where(l => !l.StartsWith(stamp + "\t", StringComparison.Ordinal)).Concat(rows.Select(r => stamp + "\t" + r.Line)).ToList();
        var keep = lines.Select(l => l.Split('\t')[0]).Distinct().TakeLast(Records).ToHashSet();
        File.WriteAllLines(file + ".tmp", lines.Where(l => keep.Contains(l.Split('\t')[0])));
        File.Move(file + ".tmp", file, true);
    }
}
