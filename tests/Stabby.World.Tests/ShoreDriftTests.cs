using Stabby.Content;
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

    [Fact]
    public void TurfOnAWashedShoreIsCaught()
    {
        var w = TestWorlds.World(TestWorlds.DefaultSeed, TestWorlds.DefaultSize);
        var table = w.Materials.GroundTable();
        int n = w.Config.Size, turf = table.IndexOf(w.Materials.Find("herb-floor"));
        var e = new List<string>();
        WorldChecks.CheckShoreGround(w, w.Ground, e);
        Assert.Empty(e);
        var ground = (byte[])w.Ground.Clone();
        for (int i = 0; i < ground.Length; i++) if (!w.Sea[i] && WaterQuery.Wash(w, i % n, i / n, w.Height[i]) > 0.5f) ground[i] = (byte)turf;
        WorldChecks.CheckShoreGround(w, ground, e);
        Assert.Single(e);
    }

    [Fact]
    public void AWallBehindABeachIsASeaCliffAndASlopeIsNot()
    {
        const int n = 64, shore = 8;
        List<string> Short(int beach, Func<int, int, float> behind)
        {
            var w = new GeneratedWorld { Config = new WorldConfig { Size = n, CellMeters = 11.25f }, Sketch = new WorldSketch(), Sea = new bool[n * n], Height = new float[n * n] };
            w.Sketch.Landmasses.Add(new LandmassSketch { X = n / 2, Y = n / 2 });
            var island = new int[n * n];
            for (int i = 0; i < n * n; i++)
            {
                int x = i % n - shore;
                w.Sea[i] = x < 0;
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

    [Fact]
    public void WavesWearASeaFloorWithoutRipples()
    {
        const int n = 96;
        var c = new WorldConfig { Seed = 5, Size = n, CellMeters = 11.25f };
        var rock = new RockMass(c, 1, new List<RockBody>(), ContentLoader.LoadMaterials(ContentLoader.FindContentRoot(AppContext.BaseDirectory)), null);
        var sea = new bool[n * n]; var h = new float[n * n];
        for (int i = 0; i < n * n; i++) { sea[i] = i % n >= 16; h[i] = sea[i] ? -1f : 3f; }
        new BlockFailure(c, rock, sea, new float[n * n], new bool[n * n]).Waves(h, null, 0);
        int cells = 0, bent = 0;
        for (int y = 2; y < n - 2; y++)
            for (int x = 24; x < n - 2; x++)
            {
                int i = y * n + x;
                cells++;
                if (Bend(h, i, 1) || Bend(h, i, n)) bent++;
            }
        Assert.True(bent <= 0.04f * cells, $"the worn floor ripples at {bent} of {cells} cells");
    }

    static bool Bend(float[] h, int i, int step)
    {
        float a = h[i - 2 * step] + h[i] - 2 * h[i - step], b = h[i - step] + h[i + step] - 2 * h[i], c = h[i] + h[i + 2 * step] - 2 * h[i + step];
        return a * b < 0 && b * c < 0 && Math.Min(Math.Abs(b), Math.Min(Math.Abs(a), Math.Abs(c))) > 0.05f;
    }
}
