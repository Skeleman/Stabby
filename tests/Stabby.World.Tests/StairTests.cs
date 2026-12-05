using Stabby.World;
using Xunit.Abstractions;

namespace Stabby.World.Tests;

public class StairTests(ITestOutputHelper output)
{
    [Fact]
    public void EveryStairVariantBuilds()
    {
        for (int v = 0; v < Structures.StairVariants; v++)
            Assert.NotEmpty(ObjectMeshes.Build(ObjectPart.RoadStair, ObjectMeshes.Key("road-stair", 0, v), 0).Positions);
    }

    [Theory]
    [InlineData(6UL)]
    [InlineData(12UL)]
    public void SteppedSegmentsGetTreadsThatSitOnTheGround(ulong seed)
    {
        var (w, detail, _, field) = TestWorlds.Get(seed);
        int d = field.StairDef(), runs = 0;
        Assert.True(d >= 0);
        var cache = new Dictionary<(int, int), ObjectInstance[]>();
        foreach (var s in field.Roads())
        {
            if (!ObjectField.IsStepped(s)) continue;
            var run = field.StairOf(s);
            if (run.Tops == null) continue;
            runs++;
            Assert.Equal(run.Length, run.Going * run.Tops.Length, 2);
            for (int i = 0; i < run.Tops.Length; i++)
            {
                if (i > 0) Assert.True(run.Tops[i] >= run.Tops[i - 1]);
                float x = run.Ax + run.Ux * (i + 0.5f) * run.Going, z = run.Az + run.Uz * (i + 0.5f) * run.Going;
                Assert.True(run.Tops[i] >= ObjectField.GroundAt(detail, w.Config.CellMeters, x, z) - 1e-3f);
                float tx = run.Ax + run.Ux * i * run.Going, tz = run.Az + run.Uz * i * run.Going;
                var key = ((int)(tx / field.ChunkMeters), (int)(tz / field.ChunkMeters));
                if (!cache.TryGetValue(key, out var objs)) cache[key] = objs = field.ChunkOf(key.Item1, key.Item2, d);
                Assert.Contains(objs, o => Math.Abs(o.X - tx) < 1e-3f && Math.Abs(o.Z - tz) < 1e-3f && o.Y == run.Tops[i]);
            }
        }
        output.WriteLine($"seed {seed}: {runs} stepped runs");
        Assert.True(runs > 0);
    }

    [Fact]
    public void LaneCrossFaultCatchesCrossingsAndPlots()
    {
        var p = new TownPlan { Lanes = new[] { 0f, 0f, 10f, 0f, 10f, 0f, 10f, 10f } };
        Assert.Null(WorldChecks.LaneCrossFault(p));
        p.Lanes = new[] { 0f, 0f, 10f, 0f, 5f, -5f, 5f, 5f };
        Assert.Contains("crossing", WorldChecks.LaneCrossFault(p));
        p.Lanes = new[] { 0f, 0f, 10f, 0f };
        p.Plots = new[] { new FeatureEdit { Ax = 3f, Az = 0f, Bx = 7f, Bz = 0f, W = 2f } };
        Assert.Contains("plot", WorldChecks.LaneCrossFault(p));
        p.Plots = new[] { new FeatureEdit { Ax = 3f, Az = 3f, Bx = 7f, Bz = 3f, W = 2f } };
        Assert.Null(WorldChecks.LaneCrossFault(p));
    }
}
