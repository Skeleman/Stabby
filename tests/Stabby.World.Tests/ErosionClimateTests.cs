using Stabby.World;
using Xunit;

namespace Stabby.World.Tests;

[Trait("Area", "Terrain")]
[Trait("Area", "Water")]
public class ErosionClimateTests
{
    [Fact]
    public void AridCellsErodeLessAndHoldSteeperSlopes()
    {
        var c = new WorldConfig();
        Erosion.ClimateFactors(c, 250f, 8f, out float ae, out float ad, out float aslope, out float aq);
        Erosion.ClimateFactors(c, 3000f, 4f, out float he, out float hd, out float hslope, out float hq);
        Assert.True(ae < he && ad < hd, $"erodibility {ae} vs {he}, diffusion {ad} vs {hd}");
        Assert.True(aslope > hslope && aq > hq, $"slope {aslope} vs {hslope}, threshold {aq} vs {hq}");
    }

    [Fact]
    public void CrackedRockErodesTheSameTwice()
    {
        var c = new WorldConfig { Seed = TestWorlds.DefaultSeed, Size = 256, CellMeters = WorldConfig.CellMetersFor(4096), UniformRainMm = 1200f, ErosionSteps = 60 };
        var a = WorldBudget.Generate(c, TestWorlds.Biomes, TestWorlds.Materials);
        int land = 0, cracked = 0;
        for (int i = 0; i < a.Height.Length; i++)
        {
            if (a.Sea[i]) continue;
            land++;
            if (a.Rock.Fracture(i, a.Height[i]).Density > 0.1f) cracked++;
        }
        Assert.True(cracked > land / 20 && cracked > 500, $"{cracked} of {land} land cells lie in a fracture zone");
        for (int again = 0; again < 2; again++)
        {
            var b = WorldBudget.Generate(c, TestWorlds.Biomes, TestWorlds.Materials);
            int moved = 0;
            for (int i = 0; i < a.Height.Length; i++) if (a.Height[i] != b.Height[i]) moved++;
            Assert.True(moved == 0, $"{moved} cells differ between two builds of one seed");
        }
    }
}
