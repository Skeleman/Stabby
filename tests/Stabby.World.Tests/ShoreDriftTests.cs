using Stabby.Content;
using Stabby.World;
using Xunit;

namespace Stabby.World.Tests;

[Trait("Area", "Terrain")]
public class ShoreDriftTests
{
    [Fact]
    public void AWallBehindABeachIsASeaCliffAndASlopeIsNot()
    {
        const int n = 64, shore = 8;
        List<string> Short(int beach, Func<int, int, float> behind)
        {
            var w = new GeneratedWorld { Config = new WorldConfig { Size = n, CellMeters = 11.25f }, Sketch = new WorldSketch(), Sea = CellBits.Of(n * n, i => i % n < shore), Height = new float[n * n] };
            w.Sketch.Landmasses.Add(new LandmassSketch { X = n / 2, Y = n / 2 });
            var island = new int[n * n];
            for (int i = 0; i < n * n; i++)
            {
                int x = i % n - shore;
                island[i] = x < 0 ? -1 : 0;
                w.Height[i] = x < 0 ? -1 : x < beach ? 2 : behind(x - beach, i / n);
            }
            var e = new List<string>();
            WorldChecks.CheckShores(w, island, e);
            return e.FindAll(m => m.Contains("cliff cells"));
        }
        Func<int, int, float> Wall(int rows) => (x, y) => y >= 20 && y < 20 + rows ? 40 : 20;
        Assert.Empty(Short(0, Wall(3)));
        Assert.Empty(Short(8, Wall(3)));
        Assert.Equal("landmass 0 has 2 cliff cells", Assert.Single(Short(8, Wall(2))));
        Assert.Equal("landmass 0 has 0 cliff cells", Assert.Single(Short(9, Wall(n))));
        Assert.Equal("landmass 0 has 0 cliff cells", Assert.Single(Short(4, (x, y) => 2 + 3.6f * (x + 1))));
        Assert.Equal("landmass 0 has 0 cliff cells", Assert.Single(Short(4, (x, y) => 2)));
    }

    [Fact]
    public void CreepAndWavesLeaveDryLandAndASmoothSeaFloor()
    {
        const int n = 96, shore = 16;
        var c = new WorldConfig { Seed = 5, Size = n, CellMeters = 11.25f };
        var sea = new bool[n * n]; var h = new float[n * n];
        for (int i = 0; i < n * n; i++) { sea[i] = i % n >= shore; h[i] = sea[i] ? -1f : Erosion.MinLandHeight + 0.2f * (shore - 1 - i % n); }
        MergedChecks.Step("CreepLeavesTheShoreAboveTheLeastLandHeight", () => CreepLeavesTheShoreAboveTheLeastLandHeight(c, sea, (float[])h.Clone()));
        MergedChecks.Step("AShelfAtRestIsNoTerraceAndAFlatOneIs", () => AShelfAtRestIsNoTerraceAndAFlatOneIs(c, sea, h));
        MergedChecks.Step("WavesWearASeaFloorWithoutRipples", () => WavesWearASeaFloorWithoutRipples(c, sea, h));
        MergedChecks.Step("SandOnASlopingSeaFloorLeavesNoRipples", SandOnASlopingSeaFloorLeavesNoRipples);
        MergedChecks.Step("SandAtTheGridEdgeStaysAndSpreadsAlikeOnEverySide", SandAtTheGridEdgeStaysAndSpreadsAlikeOnEverySide);
        MergedChecks.Step("ASmallIslandGrowsWithSandAtItsEdge", () => Assert.All(new ulong[] { 1, 2 }, seed => Assert.DoesNotContain(Mini.Islet.Ground(seed).Height, float.IsNaN)));
    }

    static void SandAtTheGridEdgeStaysAndSpreadsAlikeOnEverySide()
    {
        const int n = 64, shore = 16;
        const float little = 3e4f, much = 3e5f;
        var c = new WorldConfig { Seed = 5, Size = n, CellMeters = 11.25f };
        var rock = new RockMass(c, 1, new List<RockBody>(), ContentLoader.LoadMaterials(ContentLoader.FindContentRoot(AppContext.BaseDirectory)), null);
        double Laid(int side, int along, float m3)
        {
            int edge = side % 2 * (n - 1);
            var sea = new bool[n * n]; var h = new float[n * n];
            for (int i = 0; i < n * n; i++) { sea[i] = Math.Abs((side < 2 ? i % n : i / n) - edge) < shore; h[i] = sea[i] ? -2f : 6f; }
            var drift = new ShoreDrift(c, new BlockFailure(c, rock, sea, new float[n * n], new bool[n * n]), sea, null);
            drift.Supply(side < 2 ? along * n + edge : edge * n + along, m3, Sediment.SandGrade);
            return drift.Lay(h, new Sediment(n * n), new float[n * n]);
        }
        foreach (int along in new[] { 0, 28 })
        {
            double few = Laid(0, along, little), more = Laid(0, along, much);
            Assert.InRange(few, 1, little);
            Assert.InRange(more, 2 * few, much);
            for (int side = 1; side < 4; side++) Assert.Equal(few, Laid(side, along, little), 1e-3 * few);
        }
    }

    static void CreepLeavesTheShoreAboveTheLeastLandHeight(WorldConfig c, bool[] sea, float[] h)
    {
        var rate = new float[h.Length];
        var soil = new Sediment(h.Length);
        for (int i = 0; i < h.Length; i++)
        {
            rate[i] = 1f;
            if (!sea[i]) soil.Add(i, 5f, 0f);
        }
        float before = h.Sum();
        double gone = 0;
        for (int step = 0; step < 6; step++) gone += new Regolith(c, null, sea).Creep(h, soil, rate, c.TimeStepYears);
        Assert.True(h.Sum() < before && gone > 0, "nothing crept");
        Assert.True(h.Where((v, i) => !sea[i]).Min() >= Erosion.MinLandHeight - 1e-4f, $"land at {h.Where((v, i) => !sea[i]).Min()} m");
    }

    static void AShelfAtRestIsNoTerraceAndAFlatOneIs(WorldConfig c, bool[] sea, float[] flat)
    {
        int n = c.Size;
        var off = Erosion.Offshore(n, sea);
        List<string> Faults(Func<int, float> height, float cell = 0)
        {
            var w = new GeneratedWorld { Config = cell > 0 ? new WorldConfig { Seed = c.Seed, Size = n, CellMeters = cell } : c, Sketch = new WorldSketch { Beach = Enumerable.Repeat(1f, n * n).ToArray() }, Sea = CellBits.Of(n * n, i => sea[i]), Height = Enumerable.Range(0, n * n).Select(height).ToArray() };
            var e = new List<string>();
            if (cell > 0) WorldChecks.CheckBeachShelf(w, e);
            else WorldChecks.CheckBeachTerrace(w, off, e);
            return e;
        }
        Assert.Empty(Faults(i => sea[i] ? Erosion.WaveBase(c, off[i] * c.CellMeters) : flat[i]));
        Assert.Matches(@"^beach seabed sits on the -1 m terrace at (\d+) of \1 near-shore cells$", Assert.Single(Faults(i => flat[i])));
        foreach (float cell in new[] { 11.25f, 5.625f })
        {
            Assert.Empty(Faults(i => sea[i] ? -1 - 0.0155f * off[i] * cell : flat[i], cell));
            Assert.Matches(@"^beach seabed is flat beside the shore at (\d+) of \1 cells$", Assert.Single(Faults(i => flat[i], cell)));
            Assert.Single(Faults(i => sea[i] ? -1 - 0.0075f * off[i] * cell : flat[i], cell));
        }
    }

    static void WavesWearASeaFloorWithoutRipples(WorldConfig c, bool[] sea, float[] h)
    {
        int n = c.Size, cells = 0, bent = 0, over = 0;
        var rock = new RockMass(c, 1, new List<RockBody>(), ContentLoader.LoadMaterials(ContentLoader.FindContentRoot(AppContext.BaseDirectory)), null);
        var holed = (float[])h.Clone();
        for (int y = 4; y < n - 4; y += 8)
            for (int x = 28; x < 52; x += 8) holed[y * n + x] = -8f;
        var sand = new Sediment(n * n);
        new BlockFailure(c, rock, sea, new float[n * n], new bool[n * n]).Waves(holed, sand, 0);
        float[] off = Erosion.Offshore(n, sea);
        for (int i = 0; i < n * n; i++)
            if (sand.Depth[i] > 0 && holed[i] > Erosion.WaveBase(c, off[i] * c.CellMeters) + 1e-3f) over++;
        Assert.True(sand.Depth.Sum() > 0.1f && over == 0, $"{sand.Depth.Sum()} m of sand settled, at {over} cells above the level the waves leave it");
        new BlockFailure(c, rock, sea, new float[n * n], new bool[n * n]).Waves(h, null, 0);
        for (int y = 2; y < n - 2; y++)
            for (int x = 24; x < n - 2; x++)
            {
                int i = y * n + x;
                cells++;
                if (Bend(h, i, 1) || Bend(h, i, n)) bent++;
            }
        Assert.True(bent <= 0.04f * cells, $"the worn floor ripples at {bent} of {cells} cells");
    }

    static void SandOnASlopingSeaFloorLeavesNoRipples()
    {
        const int n = 64;
        var c = new WorldConfig { Seed = 5, Size = n, CellMeters = WorldConfig.CellMetersFor(256) };
        var rock = new RockMass(c, 1, new List<RockBody>(), ContentLoader.LoadMaterials(ContentLoader.FindContentRoot(AppContext.BaseDirectory)), null);
        foreach (var coast in new Func<int, int, bool>[] { (x, y) => 2 * x + y >= n, (x, y) => x >= 12 + Math.Abs(y % 16 - 8) })
        {
            var sea = Enumerable.Range(0, n * n).Select(i => coast(i % n, i / n)).ToArray();
            float[] off = Erosion.Offshore(n, sea), h = off.Select((d, i) => sea[i] ? -1f - 40f * Grid.Smoothstep(3, 11, d) : 5f).ToArray();
            var sand = new Sediment(n * n);
            new BlockFailure(c, rock, sea, new float[n * n], new bool[n * n]).Waves(h, sand, 0);
            int bent = Enumerable.Range(0, n * n).Count(i => sea[i] && off[i] >= 4 && i % n < n - 4 && i / n >= 4 && i / n < n - 4 && (Bend(h, i, 1) || Bend(h, i, n)));
            Assert.True(sand.Depth.Sum() > 1 && bent == 0, $"{sand.Depth.Sum()} m of sand settled and left ripples at {bent} cells");
        }
    }

    static bool Bend(float[] h, int i, int step)
    {
        float a = h[i - 2 * step] + h[i] - 2 * h[i - step], b = h[i - step] + h[i + step] - 2 * h[i], c = h[i] + h[i + 2 * step] - 2 * h[i + step];
        return a * b < 0 && b * c < 0 && Math.Min(Math.Abs(b), Math.Min(Math.Abs(a), Math.Abs(c))) > 0.05f;
    }
}
