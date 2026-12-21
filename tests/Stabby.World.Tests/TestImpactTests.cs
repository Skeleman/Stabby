using System.Reflection;
using Stabby.Content;

namespace Stabby.World.Tests;

[Trait("Area", "Tools")]
public class TestImpactTests
{
    static readonly string Root = Path.GetDirectoryName(ContentLoader.FindContentRoot(AppContext.BaseDirectory))!;

    static List<(string[] Globs, string[] Terms)> Map()
    {
        var lines = File.ReadAllLines(Path.Combine(Root, "tools", "scripts", "test-impact.txt")).Where(l => l.Trim().Length > 0).ToList();
        foreach (var l in lines) Assert.True(l.Contains(" -> "), $"test-impact line without ' -> ': {l}");
        return lines.Select(l =>
        {
            var i = l.IndexOf(" -> ", StringComparison.Ordinal);
            return (l[..i].Split(' ', StringSplitOptions.RemoveEmptyEntries), l[(i + 4)..].Split('|', StringSplitOptions.RemoveEmptyEntries));
        }).ToList();
    }

    static readonly string[] Areas = { "Terrain", "Water", "Caves", "Rock", "Towns", "Roads", "Discoveries", "Objects", "Creatures", "Sky", "Mesh", "Content", "Materials", "Tools" };

    static List<Type> TestClasses() => typeof(TestImpactTests).Assembly.GetTypes()
        .Where(t => t.GetMethods().Any(m => m.GetCustomAttribute<FactAttribute>() != null)).ToList();

    static List<string> AreasOf(Type t) => t.GetCustomAttributesData().Where(d => d.AttributeType == typeof(TraitAttribute) && (string)d.ConstructorArguments[0].Value! == "Area")
        .Select(d => (string)d.ConstructorArguments[1].Value!).ToList();

    [Fact]
    public void EveryTestClassHasKnownAreaTags()
    {
        var bad = TestClasses().Where(t => AreasOf(t).Count == 0 || AreasOf(t).Any(a => !Areas.Contains(a))).Select(t => t.Name).OrderBy(n => n).ToList();
        Assert.True(bad.Count == 0, "add [Trait(\"Area\", ...)] with one of " + string.Join(", ", Areas) + " to: " + string.Join(", ", bad));
    }

    [Fact]
    public void MapAreasAreKnownAndCoverEveryTaggedArea()
    {
        var terms = Map().SelectMany(e => e.Terms).ToList();
        var unknown = terms.Where(x => x != "ALL" && !Areas.Contains(x) && !x.EndsWith("Tests", StringComparison.Ordinal)).Distinct().ToList();
        Assert.True(unknown.Count == 0, "test-impact names unknown areas: " + string.Join(", ", unknown));
        var unreached = Areas.Where(a => !terms.Contains(a)).ToList();
        Assert.True(unreached.Count == 0, "no test-impact line reaches areas: " + string.Join(", ", unreached));
    }

    [Fact]
    public void MapNamesRealFilesAndHasAFallback()
    {
        var map = Map();
        Assert.Contains(map, e => e.Globs.Length == 1 && e.Globs[0] == "fallback");
        var gone = map.SelectMany(e => e.Globs).Where(g => g != "fallback" && !Matches(g)).ToList();
        Assert.True(gone.Count == 0, "test-impact names missing files: " + string.Join(", ", gone));
    }

    [Fact]
    public void TimeBudgetNamesRealTestsWithReasons()
    {
        var tests = typeof(TestImpactTests).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods().Where(m => m.GetCustomAttribute<FactAttribute>() != null).Select(m => $"{t.Name}.{m.Name}")).ToHashSet();
        var bad = new List<string>();
        foreach (var l in File.ReadAllLines(Path.Combine(Root, "tools", "scripts", "time-budget.txt")).Where(l => l.Trim().Length > 0))
        {
            var f = l.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            bool ok = f[0] switch
            {
                "test" => f.Length > 3 && tests.Contains(f[1]) && double.TryParse(f[2], out _),
                "sweep" => f.Length > 5 && (f[1] == "256" || f[1] == "512") && double.TryParse(f[3], out _) && double.TryParse(f[4], out _),
                "daily" => f.Length > 3 && f[1] == "footprint" && double.TryParse(f[2], out _),
                _ => false,
            };
            if (!ok) bad.Add(l);
        }
        Assert.True(bad.Count == 0, "bad time-budget lines: " + string.Join(" | ", bad));
    }

    static bool Matches(string glob)
    {
        var dir = Path.Combine(Root, Path.GetDirectoryName(glob) ?? "");
        return Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir, Path.GetFileName(glob)).Any();
    }
}
