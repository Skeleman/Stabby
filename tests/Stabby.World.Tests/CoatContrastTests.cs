namespace Stabby.World.Tests;

[Trait("Area", "Materials")]
public class CoatContrastTests
{
    [Fact]
    public void NeighbouringFamiliesContrast()
    {
        var e = new List<string>();
        WorldChecks.CheckCoatContrast(TestWorlds.World(TestWorlds.DefaultSeed), TestWorlds.Biomes, e);
        Assert.Empty(e);
    }

    [Fact]
    public void FlagsLookalikeNeighbours()
    {
        var w = TestWorlds.World(TestWorlds.DefaultSeed);
        var same = TestWorlds.Biomes.Select(b => new BiomeDef { Id = b.Id, Color = 0x808080 }).ToList();
        var e = new List<string>();
        WorldChecks.CheckCoatContrast(w, same, e);
        Assert.NotEmpty(e);
    }
}
