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

    [Fact]
    public void CreepLeavesTheShoreAboveTheLeastLandHeight()
    {
        var c = new WorldConfig { Size = 16 };
        int n = c.Size;
        var sea = new bool[n * n];
        var h = new float[n * n];
        var rate = new float[n * n];
        var soil = new Sediment(n * n);
        for (int i = 0; i < n * n; i++)
        {
            sea[i] = i % n < 6;
            h[i] = sea[i] ? -1f : Erosion.MinLandHeight + 0.2f * (i % n - 6);
            rate[i] = 1f;
            if (!sea[i]) soil.Add(i, 5f, 0f);
        }
        float before = h.Sum();
        double gone = 0;
        for (int step = 0; step < 6; step++) gone += new Regolith(c, null, sea).Creep(h, soil, rate);
        Assert.True(h.Sum() < before && gone > 0, "nothing crept");
        Assert.True(h.Where((v, i) => !sea[i]).Min() >= Erosion.MinLandHeight - 1e-4f, $"land at {h.Where((v, i) => !sea[i]).Min()} m");
    }

    [Fact]
    public void LedgesFadeAcrossTheWholeCellBesideOneHugeSlip()
    {
        const int steps = 1000;
        float most = 0, last = NearField.LedgeKeep(0f, 765f, 0f, 8.7f, 0f, 0.3f), first = last;
        for (int k = 1; k <= steps; k++)
        {
            float keep = NearField.LedgeKeep(0f, 765f, 0f, 8.7f, k / (float)steps, 0.3f);
            most = Math.Max(most, Math.Abs(keep - last) * steps);
            last = keep;
        }
        Assert.True(first > 0.99f && last < 0.3f, $"ledge keeps {first} then {last}");
        Assert.True(most < 1.5f, $"the ledge fades at {most} per cell");
    }
}
