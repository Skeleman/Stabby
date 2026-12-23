using System.Text.RegularExpressions;
using Stabby.Lint;

namespace Stabby.World.Tests;

[Trait("Area", "Tools")]
public sealed class CliArgsTests
{
    [Theory]
    [InlineData("bake --seed 3 --size 2048 --out x", true, 0)]
    [InlineData("sweep --seeds 8,9 --size 256 --groups caves --low-while busy --work-baseline b --record 1", true, 0)]
    [InlineData("bake --help", false, 0)]
    [InlineData("bake --seed 3 -h", false, 0)]
    [InlineData("gen --seed 3 --bogus 1", false, 2)]
    [InlineData("known --seed 3", false, 2)]
    [InlineData("footprint --worlds 3:512 --jobs", false, 2)]
    [InlineData("sections stray word", false, 2)]
    [InlineData("frobnicate", false, 2)]
    [InlineData("", false, 2)]
    public void EveryCommandPrintsUsageForHelpOrUnknownOptions(string line, bool runs, int code)
    {
        var printed = new List<string>();
        bool ok = CliArgs.TryParse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries), printed.Add, out var opts, out int got);
        Assert.Equal(runs, ok);
        Assert.Equal(runs, printed.Count == 0);
        if (runs) Assert.NotEmpty(opts);
        else
        {
            Assert.Equal(code, got);
            Assert.Empty(opts);
            Assert.StartsWith("usage: stabby", printed[0]);
        }
    }

    [Fact]
    public void EveryCommandAndOptionTheCliReadsIsInTheTable()
    {
        var cli = Path.Combine(Linter.FindRepo(AppContext.BaseDirectory), "tools", "Stabby.Cli");
        var code = string.Concat(Directory.EnumerateFiles(cli, "*.cs", SearchOption.AllDirectories).Select(File.ReadAllText));
        var commands = Regex.Matches(File.ReadAllText(Path.Combine(cli, "Program.cs")), @"case ""([a-z-]+)"":").Select(m => m.Groups[1].Value).ToHashSet();
        var keys = Regex.Matches(code, @"(?:(?:\bOpt|opts\.ContainsKey|opts\.TryGetValue|opts\.GetValueOrDefault)\(|opts\[)""([a-z-]+)""").Select(m => m.Groups[1].Value).ToHashSet();
        var table = CliArgs.Table.ToList();
        var listed = table.SelectMany(c => c.Keys).ToHashSet();
        var bad = commands.Except(table.Select(c => c.Command)).Select(c => $"command {c} has no row in CliArgs")
            .Concat(table.Select(c => c.Command).Except(commands).Select(c => $"CliArgs row {c} has no case in Program.cs"))
            .Concat(keys.Except(listed).Select(k => $"option --{k} is read by the CLI but no CliArgs row lists it"))
            .Concat(listed.Except(keys).Select(k => $"CliArgs lists --{k} but no CLI code reads it")).ToList();
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }
}
