using Stabby.Content;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Water")]
public class LakeSiltTests
{
    const int N = 24, Mid = 12, Edge = 20;
    const float Level = 40f;

    static (int[] stack, int[] recv, bool[] sea, float[] pool, float[] h) Basin()
    {
        var recv = new int[N * N];
        var pool = new float[N * N];
        var h = new float[N * N];
        var stack = new List<int>();
        for (int i = 0; i < recv.Length; i++)
        {
            int x = i % N, y = i / N;
            bool wet = x >= 2 && x <= Edge && y >= 2 && y <= Edge;
            h[i] = wet ? 0 : Level;
            pool[i] = Level;
            recv[i] = !wet ? i : x < Edge ? i + 1 : y < Mid ? i + N : y > Mid ? i - N : i + 1;
            if (!wet) stack.Add(i);
        }
        for (int x = Edge; x >= 2; x--)
            for (int d = 0; d <= Mid; d++)
                foreach (int y in d == 0 ? new[] { Mid } : new[] { Mid - d, Mid + d })
                    if (y >= 2 && y <= Edge) stack.Add(y * N + x);
        return (stack.ToArray(), recv, new bool[N * N], pool, h);
    }

    [Theory]
    [InlineData(0.05)]
    [InlineData(0.6)]
    [InlineData(1.5)]
    public void SiltSpreadsOverThePoolBedAndKeepsItsLoad(double share)
    {
        var c = new WorldConfig { Size = N };
        var (stack, recv, sea, pool, h) = Basin();
        double area = c.CellMeters * c.CellMeters, room = (Edge - 1) * (Edge - 1) * Level * area, load = share * room;
        var flux = new float[N * N];
        flux[Mid * N + 2] = (float)load;
        var silt = new PoolSilt(N);
        silt.Mark(stack, recv, sea, pool, h);
        int end = Mid * N + Edge;
        Assert.Equal(end, silt.End[Mid * N + 2]);
        float over = silt.Settle(c, end, pool, h, flux, null);
        double held = 0;
        float step = 0;
        for (int y = 2; y <= Edge; y++)
            for (int x = 2; x <= Edge; x++)
            {
                int i = y * N + x;
                held += h[i] * area;
                Assert.InRange(h[i], 0, Level);
                if (x < Edge) step = Math.Max(step, Math.Abs(h[i] - h[i + 1]));
                if (y < Edge) step = Math.Max(step, Math.Abs(h[i] - h[i + N]));
            }
        Assert.Equal(1, (held + over) / load, 3);
        Assert.Equal(share > 1, over > 0.01 * load);
        Assert.True(step <= c.PoolFanSlope * c.CellMeters * 1.001f, $"bed steps {step:F2} m between cells");
    }

    [Fact]
    public void ADryWallStandingInDeepWaterIsCaught()
    {
        var w = new GeneratedWorld { Config = new WorldConfig { Size = N }, Sea = new CellBits(N * N), Height = new float[N * N], Water = Hydrology.Dry(N) };
        w.Water.Lakes.Add(new Lake { Level = Level });
        void Flood()
        {
            var cells = Enumerable.Range(0, N * N).Where(i => w.Height[i] < Level).ToList();
            w.Water.LakeCells = CellMap.Build(N, cells, cells.Select(_ => 0).ToList());
        }
        Flood();
        Assert.Empty(WorldChecks.LakeWalls(w));
        for (int x = 6; x < 14; x++) w.Height[Mid * N + x] = Level + 5;
        Flood();
        Assert.Equal(8, Assert.Single(WorldChecks.LakeWalls(w)).Count);
        for (int y = Mid; y < Mid + 6; y++)
            for (int x = 6; x < 14; x++) w.Height[y * N + x] = Level + 5;
        Flood();
        Assert.Empty(WorldChecks.LakeWalls(w));
    }

    const int Side = 256;
    const float ValleyGrade = 0.03f, WallGrade = 0.35f, FloorHalfM = 80f, BarAtM = 500f, BarHalfM = 30f, BarHighM = 24f, MudHard = 0.12f, BarHard = 0.6f;

    static (float AreaM2, float OutletM) BarredValley(float clear, params float[] young)
    {
        var c = new WorldConfig { Size = Side, CellMeters = WorldConfig.GameCellMeters, ErosionSteps = 0, YoungYears = young, ClearWater = clear };
        float at = BarAtM / c.CellMeters;
        var h = new float[Side * Side];
        for (int i = 0; i < h.Length; i++)
        {
            float off = Math.Abs(i % Side + 0.5f - Side / 2) * c.CellMeters, y = i / Side * c.CellMeters;
            float bar = 2 + BarAtM * ValleyGrade + BarHighM + 0.01f * off - 0.6f * Math.Max(0, Math.Abs(y - BarAtM) - BarHalfM);
            h[i] = i < Side ? -2 : Math.Max(bar, 2 + y * ValleyGrade + WallGrade * Math.Max(0, off - FloorHalfM));
        }
        var sea = Enumerable.Range(0, h.Length).Select(i => i < Side).ToArray();
        var bodies = new List<RockBody>
        {
            new() { Kind = RockBody.Basin, Rock = RockKind.Shale, X = Side / 2, Y = Side / 2, X2 = Side / 2, Y2 = Side / 2, R = 4 * Side, Hard = MudHard, Seed = 1 },
            new() { Kind = RockBody.Dike, Rock = RockKind.Sandstone, X = -Side, Y = at, X2 = 2 * Side, Y2 = at, R = (BarHalfM + BarHighM) / c.CellMeters, Hard = BarHard, Seed = 2 },
        };
        var s = new WorldSketch { Size = Side, Land = sea.Select(w => !w).ToArray(), Uplift = new float[h.Length], Landmark = new bool[h.Length] };
        if (young.Length > 0)
            Erosion.Run(c, s, TestWorlds.Materials, bodies, new RockMass(c, 1, bodies, TestWorlds.Materials, null), sea, h, (rc, rh, _) => ClimateField.Uniform(rc, rh, 800f), new Sediment(h.Length));
        var level = Drainage.Fill(h, sea, Side, 1e-3f);
        int wet = Enumerable.Range((int)at * Side, h.Length - (int)at * Side).Count(i => level[i] - h[i] > 0.1f);
        return (wet * c.CellMeters * c.CellMeters, Enumerable.Range((int)at - 12, 25).Max(y => h.Skip(y * Side).Take(Side).Min()));
    }

    [Fact]
    public void AYoungBarHoldsItsLakeAndClearWaterCutsTheOutletLess()
    {
        var start = BarredValley(0);
        var young = BarredValley(0, 500);
        Assert.True(young.AreaM2 > 0.9f * start.AreaM2, $"500 years took the lake from {start.AreaM2:F0} to {young.AreaM2:F0} m2");
        float muddy = start.OutletM - BarredValley(0, 4500, 500).OutletM, clear = start.OutletM - BarredValley(1, 4500, 500).OutletM;
        Assert.InRange(muddy, 0, BarHighM / 4);
        Assert.InRange(clear, 0, 0.9f * muddy);
    }
}
