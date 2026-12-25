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
        const float SpanM = 1080f, ScarpM = 700f, BenchM = 200f, FootM = 1300f, FinM = 90f;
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
                    if (Fin(i, n) == 1) h[i] -= FinM;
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
                int fins = 0, stand = 0;
                for (int i = 0; i < n * n; i++)
                {
                    if (Fin(i, n) != 0) continue;
                    fins++;
                    if (h[i] - Math.Max(h[i - 1], h[i + 1]) > 0.6f * FinM) { stand++; at += $" [{i % n},{i / n} was {before[i]:F0} is {h[i]:F0} l {h[i - 1]:F0} r {h[i + 1]:F0} u {h[i - n]:F0} d {h[i + n]:F0}]"; }
                }
                Assert.True(fins > 0 && stand == 0, $"{stand} of {fins} cells of a one-cell fin {FinM} m high still stand, {at}");
                Assert.All(fail.Falls, f => Assert.True(sed.Depth[f.Cell] >= 0.5f, at));
            }
    }

    static int Fin(int i, int n) => i / n > n / 4 && i / n < n / 2 ? Math.Abs(i % n - 4 * n / 5) : -1;

    [Fact]
    public void AridCellsErodeLessAndHoldSteeperSlopes()
    {
        var c = new WorldConfig();
        Erosion.ClimateFactors(c, 250f, 8f, out float ae, out float ad, out float aslope, out float aq);
        Erosion.ClimateFactors(c, 3000f, 4f, out float he, out float hd, out float hslope, out float hq);
        Assert.True(ae < he && ad < hd, $"erodibility {ae} vs {he}, diffusion {ad} vs {hd}");
        Assert.True(aslope > hslope && aq > hq, $"slope {aslope} vs {hslope}, threshold {aq} vs {hq}");
    }
}
