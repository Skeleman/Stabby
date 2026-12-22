using Stabby.World;
using Xunit;

namespace Stabby.World.Tests;

[Trait("Area", "Terrain")]
public class ShoreDriftTests
{
    [Fact]
    public void LowShoresHoldSandAndCliffsDoNot()
    {
        var w = TestWorlds.World(TestWorlds.DefaultSeed, TestWorlds.DefaultSize);
        var beach = WaterQuery.BeachGrid(w);
        int n = w.Config.Size, low = 0, sand = 0;
        for (int i = n; i < n * n - n; i++)
        {
            if (w.Sea[i] || !Enumerable.Range(0, 8).Any(d => w.Sea[i + Grid.DY[d] * n + Grid.DX[d]])) continue;
            if (w.Height[i] <= Erosion.MinLandHeight + 2) { low++; if (beach[i] > 0.5f) sand++; }
            if (w.Height[i] >= 30) Assert.True(beach[i] <= 0.5f, $"cliff cell {i % n},{i / n} holds sand");
        }
        Assert.True(2 * sand >= low, $"{sand} of {low} low shore cells hold sand");
    }

    [Theory]
    [InlineData(0f, false)]
    [InlineData(Sediment.GravelGrade, false)]
    [InlineData(Sediment.SandGrade, false)]
    [InlineData(1f, true)]
    public void PlantsKeepOffWashedShoresAndGrowOnSilt(float grade, bool grows)
    {
        Assert.Equal(grows, WaterQuery.Wash(1.2f, WaterQuery.BeachNearM, grade) <= 0.5f);
        Assert.True(WaterQuery.Wash(3.2f, WaterQuery.BeachNearM, grade) <= 0.5f);
        Assert.Equal(0, WaterQuery.Wash(1.2f, WaterQuery.BeachFarM, grade));
    }
}
