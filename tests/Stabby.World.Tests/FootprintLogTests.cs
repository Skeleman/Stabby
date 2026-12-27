namespace Stabby.World.Tests;

[Trait("Area", "Tools")]
public sealed class FootprintLogTests
{
    static FootprintRow Row(int size, string name, long value, double held = 1, string kind = "managed") => new(3, size, kind, name, value, held);

    static Dictionary<string, int> Work(int perPoint, int chunks = 1000) => Enumerable.Range(0, 4).Select(i => ($"work 3 cave {i} mesh-points", 100)).Append(("work 3 cave whole chunks", chunks)).Append(("work 3 cave whole mesh-points", 200)).Append(("work 3 cave whole edit-checks", 200 * perPoint)).ToDictionary(c => c.Item1, c => c.Item2);

    static Dictionary<string, int> Towns(params FeatureEdit[] more)
    {
        var p = Mini.Main.At(1);
        var tally = new Dictionary<string, int>();
        WorldChecks.TallyWork(p.W, p.Detail, new EditGrid([.. p.Edits, .. more], p.W.Config.Size * p.W.Config.CellMeters), tally);
        return tally;
    }

    static List<FootprintRow> Base() =>
    [
        Row(256, "load W.Height", 262_144), Row(512, "load W.Height", 1_048_576),
        Row(256, "load Detail.arrays.Amp", 262_144, 0.2), Row(512, "load Detail.arrays.Amp", 1_048_576, 0.2),
        Row(256, "load Ground.Edits", 900_000), Row(512, "load Ground.Edits", 1_000_000),
        Row(512, "load Ground.Caves", 200_000), Row(512, "work.hold-full", 0, kind: "work"),
    ];

    static void Says(string expected, List<FootprintRow> now, List<FootprintRow>? old = null) =>
        Assert.Contains(FootprintLog.Compare(old ?? Base(), now), s => s.Contains(expected, StringComparison.Ordinal));

    [Fact]
    public void CompareWarnsOnNewGrownAndCellBoundRows()
    {
        var quiet = FootprintLog.Compare(Base(), Base());
        Assert.StartsWith("FOOTPRINT WARN: 1 rows still grow with the cells", Assert.Single(quiet));
        Assert.Contains("load Detail.arrays.Amp x16 20% held", quiet[0]);
        Says("first record of 3:256, 3:512", Base(), []);
        Says("managed load W.New at 3:512 is new, 70 KB", [.. Base(), Row(512, "load W.New", 70_000)]);
        Assert.Single(FootprintLog.Compare(Base(), [.. Base(), Row(512, "load W.Tiny", 60_000)]));
        Says("1 rows gone, 200 KB: load Ground.Caves at 3:512", [.. Base().Where(r => r.Name != "load Ground.Caves")]);
        Says("work.hold-full at 3:512 went from 0 to 4", [.. Base().Select(r => r.Kind == "work" ? r with { Value = 4 } : r)]);
        Says("load Ground.Edits at 3:512 grew 300% (1.0 MB -> 4.0 MB)", [.. Base().Select(r => r.Name == "load Ground.Edits" && r.Size == 512 ? r with { Value = 4_000_000 } : r)]);
        Says("load Ground.Edits on seed 3 now grows like the cell count, x16.0 per 4x side, was like features, x1.2", [.. Base().Select(r => r.Name == "load Ground.Edits" ? r with { Value = r.Size == 512 ? 1_000_000 : 250_000 } : r)]);
        Says("load W.Height on seed 3 grows x16.0 per 4x side, on the dense list but under half held: 1.0 MB at 512, 40% held", [.. Base().Select(r => r.Name == "load W.Height" ? r with { Held = 0.4 } : r)]);
        Says("load W.Ticks on seed 3 grows x16.0 per 4x side, not on the dense list", [.. Base(), Row(256, "load W.Ticks", 25_000), Row(512, "load W.Ticks", 100_000)]);
        Assert.Equal(["| Kind | Row | 256 | 512 | Growth |", "|---|---|---|---|---|", "| managed | load Detail.arrays.Amp | 262 KB | 1.0 MB | x16.0 |"], FootprintLog.Table([.. Base().Where(r => r.Name.EndsWith("Amp", StringComparison.Ordinal))], 5));
        Assert.All(Base(), r => Assert.Equal(r, FootprintRow.Parse(r.Line.Split('\t'))));
        var work = WorkReport.Baseline(Work(5), [3], 512);
        Assert.Equal("  work baseline (seeds 3): 6 counts compared, 0 rose and 0 fell more than 25%", Assert.Single(WorkReport.Compare(Work(6, 9), [3], 512, work)));
        Assert.Equal("  WARN work cave edit-checks-per-point: 10 against baseline 5", WorkReport.Compare(Work(10), [3], 512, work)[0]);
        Assert.Equal("  work cave edit-checks-per-point: 2 against baseline 5", WorkReport.Compare(Work(2), [3], 512, work)[0]);
        var small = Mini.Main.At(1).W.Config;
        var town = WorkReport.Baseline(Towns(), [small.Seed], small.Size);
        float step = NearField.NodeStep(WorldChecks.WorkLevel), side = NearField.NodeSize(WorldChecks.WorkLevel);
        var edits = Mini.Main.At(1).Edits;
        var held = edits.Where(e => e.HousePlot).Select(e => (X: side * MathF.Floor(e.Ax / side), Z: side * MathF.Floor(e.Az / side))).Distinct().Select(c => edits.Where(e => e.MeshedIn(step, c.X, c.Z, c.X + side, c.Z + side)).ToArray()).ToArray();
        var busiest = held.MaxBy(l => l.Length)!;
        int copies = 2 * (held.Sum(l => l.Length) / busiest.Length + 1);
        var said = WorkReport.Compare(Towns([.. Enumerable.Repeat(busiest, copies).SelectMany(l => l)]), [small.Seed], small.Size, town);
        Assert.Contains(said, l => l.StartsWith("  WARN work town edit-checks-per-point: ", StringComparison.Ordinal));
    }
}
