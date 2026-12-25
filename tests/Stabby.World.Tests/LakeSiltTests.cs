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
    [InlineData(0.05, 1)]
    [InlineData(0.6, 1)]
    [InlineData(1.5, 1)]
    [InlineData(1.5, 0.25)]
    [InlineData(6, 0.25)]
    public void SiltSpreadsOverThePoolBedAndKeepsItsLoad(double share, double settles)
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
        float over = silt.Settle(c, end, (float)settles, pool, h, flux, null);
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
        Assert.Equal(Math.Min(room, settles * load) / load, held / load, 3);
        Assert.True(step <= c.PoolFanSlope * c.CellMeters * 1.001f, $"bed steps {step:F2} m between cells");
    }

    [Fact]
    public void AFilmBesideALakeIsLandAndAShallowMarginIsLake()
    {
        const int size = 64;
        var c = new WorldConfig { Size = size };
        var h = new float[size * size];
        var sea = new bool[size * size];
        var rain = new float[size * size];
        int At(int x, int y) => y * size + x;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int i = At(x, y);
                sea[i] = x < 2;
                rain[i] = 500;
                float bowl = Math.Max(0, 14 - (float)Math.Sqrt((x - 28) * (x - 28) + (y - 32) * (y - 32)));
                h[i] = sea[i] ? -5 : Level + 3 - 0.35f * bowl;
                if (!sea[i] && y == 32 && x < 28) h[i] = Math.Min(h[i], Level - 0.05f * Math.Max(0, 22 - x));
                if (y == 32 && x > 28 && x < 58) h[i] = Math.Min(h[i], Level - 0.08f);
            }
        var water = Hydrology.Build(c, h, sea, rain, new bool[size * size]);
        var lake = Assert.Single(water.Lakes);
        Assert.All(Enumerable.Range(46, 11), x => Assert.True(water.LakeId[At(x, 32)] < 0 && h[At(x, 32)] >= lake.Level - 1e-3f, $"the film at {x} is lake {water.LakeId[At(x, 32)]} or lies {lake.Level - h[At(x, 32)]} m below it"));
        Assert.Contains(lake.Cells, i => lake.Level - h[i] < 0.5f * c.LakeMinDepth);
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
}
