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
                var c = new WorldConfig { Size = n, CellMeters = cell, YoungYears = [4500f, 500f] };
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
                    if (h[i] - Math.Max(h[i - 1], h[i + 1]) > 0.6f * FinM) stand++;
                }
                Assert.True(fins > 0 && stand == 0, $"{stand} of {fins} cells of a one-cell fin {FinM} m high still stand, {at}");
                Assert.All(fail.Falls, f => Assert.True(sed.Depth[f.Cell] >= 0.5f && f.Age == c.YoungYears.Length, at));
            }
    }

    static int Fin(int i, int n) => i / n > n / 4 && i / n < n / 2 ? Math.Abs(i % n - 4 * n / 5) : -1;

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
        (float Rise, float Soil) Run(int steps, params float[] young)
        {
            var (c, sea, h, rock) = Slope(0.2f, steps, young);
            var s = new WorldSketch { Size = n, Land = sea.Select(w => !w).ToArray(), Uplift = Enumerable.Repeat(1f, n * n).ToArray(), Landmark = new bool[n * n] };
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
        var (rise, laid) = Run(1);
        var (youngRise, youngLaid) = Run(0, 5e3f);
        Assert.InRange(rise, 1f, 100f);
        Assert.InRange(youngRise / rise, 0.0999f, 0.1001f);
        Assert.InRange(laid, 0.1f, 10f);
        Assert.InRange(youngLaid / laid, 0.0999f, 0.1001f);
        Assert.InRange(Failed(5e3f) / Failed(5e4f), 0.0999f, 0.1001f);
        const float Step = 1f / 4096;
        for (ulong seed = 1; seed <= 13; seed++)
        {
            var plates = Plates.Generate(new WorldConfig { Seed = seed });
            float worst = 0;
            for (int row = 0; row < 8; row++)
            {
                float v = (row + 0.5f) / 8;
                plates.Sample(0, v, out float up, out float squeeze, out _);
                for (float u = Step; u < 1; u += Step)
                {
                    plates.Sample(u, v, out float nextUp, out float nextSqueeze, out _);
                    worst = Math.Max(worst, Math.Max(Math.Abs(nextUp - up), Math.Abs(nextSqueeze - squeeze)));
                    (up, squeeze) = (nextUp, nextSqueeze);
                }
            }
            Assert.True(worst < 0.02f, $"seed {seed}: plate uplift jumps by {worst:F3} between neighbouring cells");
            var broken = TestWorlds.Materials.Faults;
            broken.PerKm2 = 1;
            var faults = new FaultLines(new WorldConfig { Seed = seed, Size = 1024 }, broken);
            float span = 1024 * new WorldConfig().CellMeters, loose = 0, crossed = 0;
            for (int row = 0; row < 2; row++)
            {
                float y = (row + 0.5f) / 2 * span;
                var near = faults.Row(y);
                for (float x = 1; x < span; x++)
                {
                    float throws = 0;
                    foreach (int k in near)
                        if (faults.Beside(faults.Lines[k], x - 1, y, out float along, out float before) && faults.Beside(faults.Lines[k], x, y, out _, out float after) && before > 0 != after > 0)
                            throws += FaultLines.ThrowAt(faults.Lines[k], along);
                    loose = Math.Max(loose, Math.Abs(faults.Slip(near, x, y) - faults.Slip(near, x - 1, y)) - throws);
                    crossed = Math.Max(crossed, throws);
                }
            }
            Assert.True(crossed > 5f && loose < 2f, $"seed {seed}: the land jumps by {loose:F2} m beyond the throw of the faults crossed, the largest {crossed:F1} m");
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
