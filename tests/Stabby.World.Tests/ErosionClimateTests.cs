using Stabby.World;
using Xunit;

namespace Stabby.World.Tests;

[Trait("Area", "Terrain")]
[Trait("Area", "Water")]
public class ErosionClimateTests
{
    [Fact]
    public void BlockFallsPileUpOnlyTheRockThatFell()
    {
        const float SpanM = 1080f, ScarpM = 700f, BenchM = 200f, FootM = 1300f;
        foreach (float cell in new[] { 11.25f, 5.625f })
            foreach (var (near, far) in new[] { (0.3f, 0.3f), (1.2f, 1.2f), (1.2f, 0.1f), (0.1f, 1.2f) })
            {
                int n = (int)(SpanM / cell);
                var c = new WorldConfig { Size = n, CellMeters = cell };
                var rock = new RockMass(c, 1, new List<RockBody>(), TestWorlds.Materials, null);
                float[] h = new float[n * n], slope = new float[n * n], flux = new float[n * n], still = new float[n * n];
                for (int i = 0; i < n * n; i++)
                {
                    float below = 0.6f * SpanM - i % n * cell;
                    h[i] = below < 0 ? FootM + ScarpM : FootM - near * Math.Min(below, BenchM) - far * Math.Max(0, below - BenchM);
                    slope[i] = near;
                }
                var before = (float[])h.Clone();
                var sed = new Sediment(n * n);
                var fail = new BlockFailure(c, rock, new bool[n * n], slope, new bool[n * n]);
                double lost = fail.Pass(h, new float[n * n], still, still, c.ErosionSteps - 1, true, flux, sed);
                double area = cell * cell, fell = 0, laid = 0, loose = 0;
                float steepest = 0;
                for (int i = 0; i < n * n; i++)
                {
                    loose += flux[i];
                    laid += sed.Depth[i] * area;
                    fell += (before[i] - h[i] + sed.Depth[i]) * area;
                    for (int d = 0; d < 8 && sed.Depth[i] > 0.01f; d++)
                    {
                        int x = i % n + Grid.DX[d], y = i / n + Grid.DY[d];
                        if (x >= 0 && y >= 0 && x < n && y < n) steepest = Math.Max(steepest, (h[i] - h[y * n + x]) / (Grid.Dist[d] * cell));
                    }
                }
                string at = $"{cell} m cells, grade {near} then {far}: {fell / 1e6:F2} Mm3 fell, {laid / 1e6:F2} piled, {loose / 1e6:F2} loose, steepest pile {steepest:F2}";
                Assert.True(fell > 1e6 && lost == 0, at);
                Assert.True(Math.Abs(fell - laid - loose - fail.HeldM3) <= 1e-5 * fell, at);
                Assert.True(steepest <= c.ReposeSlope + 0.01f, at);
                Assert.All(fail.Falls, f => Assert.True(sed.Depth[f.Cell] >= 0.5f, at));
            }
    }

    [Fact]
    public void AridCellsErodeLessAndHoldSteeperSlopes()
    {
        var c = new WorldConfig();
        Erosion.ClimateFactors(c, 250f, 8f, out float ae, out float ad, out float aslope, out float aq);
        Erosion.ClimateFactors(c, 3000f, 4f, out float he, out float hd, out float hslope, out float hq);
        Assert.True(ae < he && ad < hd, $"erodibility {ae} vs {he}, diffusion {ad} vs {hd}");
        Assert.True(aslope > hslope && aq > hq, $"slope {aslope} vs {hslope}, threshold {aq} vs {hq}");
    }

    [Theory]
    [InlineData(5f, 14f, 8f, 6f)]
    [InlineData(9f, 12f, 9f, 3f)]
    [InlineData(5f, 8f, 8f, 0f)]
    [InlineData(9f, 7f, 7f, 0f)]
    public void StreamClearingStopsAtTheRockThatStoodBeforeTheStep(float up, float dam, float left, float cut)
    {
        var c = new WorldConfig { Size = 4, CellMeters = 10f };
        int[] stack = { 2, 1, 0 }, recv = { 1, 2, 2 };
        float[] stood = { 10f, 8f, 2f }, h = { up, dam, 2f }, flux = new float[3];
        double cleared = Erosion.Breach(c, stack, recv, new bool[3], stood, h, flux, null, new float[3], 0);
        Assert.Equal(new[] { up, left, 2f }, h);
        Assert.Equal(cut * 100, cleared, 3);
        Assert.Equal(cut * 100, flux[1], 3);
    }
}
