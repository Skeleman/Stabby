namespace Stabby.World.Tests;

[Trait("Area", "Materials")]
public class CoatContrastTests
{
    [Fact]
    public void NeighbouringFamiliesContrast()
    {
        var e = new List<string>();
        WorldChecks.CheckCoatContrast(Mini.Main.At(1).W, TestWorlds.Biomes, e);
        Assert.Empty(e);
    }

    [Fact]
    public void FlagsLookalikeNeighbours()
    {
        var w = Mini.Main.At(1).W;
        var same = TestWorlds.Biomes.Select(b => new BiomeDef { Id = b.Id, Color = 0x808080 }).ToList();
        var e = new List<string>();
        WorldChecks.CheckCoatContrast(w, same, e);
        Assert.NotEmpty(e);
    }
}
