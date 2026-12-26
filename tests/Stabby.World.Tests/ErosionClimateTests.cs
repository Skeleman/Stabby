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
                var c = new WorldConfig { Size = n, CellMeters = cell, YoungYears = [4500f, 500f] };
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
                Assert.All(fail.Falls, f => Assert.True(sed.Depth[f.Cell] >= 0.5f && f.Age == c.YoungYears.Length, at));
            }
    }

    [Fact]
    public void AStepOfATenthOfTheYearsGivesATenthOfTheUpliftAndSoil()
    {
        const int n = 32;
        (WorldConfig C, bool[] Sea, float[] H, RockMass Rock) Slope(float grade, int steps, params float[] young)
        {
            var c = new WorldConfig { Size = n, CellMeters = WorldConfig.GameCellMeters, ErosionSteps = steps, YoungYears = young, Erodibility = 0, Diffusion = 0, ExposureRate = 0 };
            var one = Enumerable.Repeat(1f, n * n).ToArray();
            return (c, Enumerable.Range(0, n * n).Select(i => i < n).ToArray(), Enumerable.Range(0, n * n).Select(i => i < n ? -2f : 40f + i / n * c.CellMeters * grade).ToArray(), new RockMass(c, 1, new List<RockBody>(), TestWorlds.Materials, one));
        }
        (float Rise, float Soil) Run(int steps, float land, params float[] young)
        {
            var (c, sea, h, rock) = Slope(0.2f, steps, young);
            var s = new WorldSketch { Size = n, LandShare = Enumerable.Repeat(land, n * n).ToArray(), Land = sea.Select(w => !w).ToArray(), Uplift = Enumerable.Repeat(1f, n * n).ToArray(), Landmark = new bool[n * n] };
            var soil = new Sediment(n * n);
            int at = n / 2 * n + n / 2;
            float from = h[at];
            Erosion.Run(c, s, TestWorlds.Materials, new List<RockBody>(), rock, sea, h, (rc, rh, _) => ClimateField.Uniform(rc, rh, 800f), soil);
            return (h[at] - from, soil.Depth[at]);
        }
        float Failed(float years)
        {
            var (c, sea, h, rock) = Slope(2f, 1);
            var soil = new Sediment(n * n);
            new Regolith(c, rock, sea).Produce(h, soil, Enumerable.Repeat(1f, n * n).ToArray(), years);
            return soil.Depth[n / 2 * n + n / 2];
        }
        var (rise, laid) = Run(1, 1f);
        var (youngRise, youngLaid) = Run(0, 1f, 5e3f);
        Assert.InRange(rise, 1f, 100f);
        Assert.InRange(youngRise / rise, 0.0999f, 0.1001f);
        Assert.InRange(laid, 0.1f, 10f);
        Assert.InRange(youngLaid / laid, 0.0999f, 0.1001f);
        Assert.InRange(Failed(5e3f) / Failed(5e4f), 0.0999f, 0.1001f);
        Assert.InRange(Run(1, 0.25f).Rise / rise, 0.2499f, 0.2501f);
        Assert.InRange(Run(0, 0.25f, 5e3f).Rise / rise, 0.02497f, 0.02503f);
        RainOnABareSlopeIsSharedOnItsOwnSide();
    }

    static void RainOnABareSlopeIsSharedOnItsOwnSide()
    {
        const int n = 64, Crest = 32, Brook = 48;
        var c = new WorldConfig { Size = n, CellMeters = WorldConfig.CellMetersFor(4096) };
        float[] h = new float[n * n], flow = new float[n * n], power = new float[n * n];
        for (int i = 0; i < n * n; i++)
        {
            int x = i % n;
            h[i] = 100f - Math.Abs(x - Crest);
            flow[i] = x == Brook ? 10f : 0f;
            power[i] = x == Brook ? 50f : x < Crest ? 0f : i / n % 2 * 2f;
        }
        var was = (float[])power.Clone();
        Erosion.Wash(c, new bool[n * n], h, flow, 1f, power, new float[n * n]);
        Assert.InRange(power.Sum() / was.Sum(), 0.9999f, 1.0001f);
        for (int y = 16; y < n - 16; y++)
            for (int x = 16; x < n - 16; x++)
            {
                int i = y * n + x;
                if (x <= Crest || x == Brook) Assert.Equal(was[i], power[i]);
                else Assert.True(Math.Abs(power[i] - 1f) < 0.6f, $"power {power[i]} at {x},{y}");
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
}
