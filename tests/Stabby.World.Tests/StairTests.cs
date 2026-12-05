using System.Linq;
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
        int d = field.StairDef(), runs = 0, landings = 0;
        Assert.True(d >= 0);
        var cache = new Dictionary<(int, int), ObjectInstance[]>();
        foreach (var s in field.Roads())
        {
            if (!ObjectField.IsStepped(s)) continue;
            var run = field.StairOf(s);
            if (run.Tops == null) continue;
            runs++;
            Assert.Equal(run.Length, run.Starts[run.Tops.Length], 3);
            float px = -run.Uz, pz = run.Ux;
            for (int i = 0; i < run.Tops.Length; i++)
            {
                if (i > 0) Assert.True(run.Tops[i] >= run.Tops[i - 1]);
                float g = run.Starts[i + 1] - run.Starts[i];
                Assert.True(g > 0 && g <= Structures.StairDepth[Structures.StairDepths - 1] * run.Sizes[i]);
                Assert.True(Math.Abs(run.Offsets[i]) <= 0.5f * (run.Width - run.Sizes[i]) + 1e-4f);
                float x = run.Ax + run.Ux * (run.Starts[i] + 0.5f * g), z = run.Az + run.Uz * (run.Starts[i] + 0.5f * g);
                Assert.True(run.Tops[i] >= ObjectField.GroundAt(detail, w.Config.CellMeters, x, z) - 1e-3f);
                float tx = run.Ax + run.Ux * run.Starts[i] + px * run.Offsets[i], tz = run.Az + run.Uz * run.Starts[i] + pz * run.Offsets[i];
                var key = ((int)(tx / field.ChunkMeters), (int)(tz / field.ChunkMeters));
                if (!cache.TryGetValue(key, out var objs)) cache[key] = objs = field.ChunkOf(key.Item1, key.Item2, d);
                var stack = objs.Where(o => Math.Abs(o.X - tx) < 1e-3f && Math.Abs(o.Z - tz) < 1e-3f && o.Y <= run.Tops[i]).ToArray();
                Assert.Contains(stack, o => o.Y == run.Tops[i]);
                int courses = ObjectField.StairCourses(run, i, field.StairFloor(run, i));
                if (courses < ObjectField.StairStackMax)
                {
                    float bottom = stack.Min(o => o.Y) - Structures.StairBury * run.Sizes[i];
                    Assert.True(bottom <= field.StairFloor(run, i) + ObjectField.StairEdgeM + 1e-3f, $"seed {seed}: tread {i} support bottom {bottom:F2} above floor {field.StairFloor(run, i):F2}");
                }
                if (run.Starts[i + 1] - run.Starts[i] > 1.4f * run.Going) landings++;
            }
        }
        output.WriteLine($"seed {seed}: {runs} stepped runs, {landings} landings");
        Assert.True(runs > 0);
    }

    [Theory]
    [InlineData(6UL)]
    [InlineData(12UL)]
    public void StairWallsRunUnbrokenAlongDeepSidesAndNeverFloat(ulong seed)
    {
        var (w, detail, _, field) = TestWorlds.Get(seed);
        float cm = w.Config.CellMeters, margin = 0.15f, tol = 0.05f;
        var segs = field.Roads();
        int checkedTreads = 0, pieces = 0;
        for (int k = 0; k < segs.Length; k++)
        {
            var s = segs[k];
            if (!ObjectField.IsStepped(s)) continue;
            var run = field.StairOf(s);
            if (run.Tops == null) continue;
            var walls = field.StairWallsOf(k);
            float px = -run.Uz, pz = run.Ux, probe = s.HalfWidth + ObjectField.PadWallProbeM;
            float mx = run.Ax + run.Ux * 0.5f * run.Length, mz = run.Az + run.Uz * 0.5f * run.Length, reach = 0.5f * run.Length + 6f;
            var near = segs.Where((o, j) => j != k && Dist(mx, mz, o) < reach + o.HalfWidth).ToArray();
            foreach (var o in walls)
            {
                pieces++;
                for (int e = -1; e <= 1; e++)
                {
                    ObjectField.Rotate(o, e * 0.75f * o.Size, -o.Size, 0, out float bx, out float by, out float bz);
                    float x = o.X + bx, z = o.Z + bz, ground = ObjectField.GroundAt(detail, cm, x, z);
                    Assert.True(o.Y + by <= ground + tol, $"seed {seed} seg {k}: wall bottom {o.Y + by:F2} above ground {ground:F2} at {x:F1},{z:F1}");
                }
            }
            for (int side = -1; side <= 1; side += 2)
            {
                float ox = side * px, oz = side * pz;
                var spans = walls.Where(o => (o.X - run.Ax) * ox + (o.Z - run.Az) * oz > 0).Select(o =>
                {
                    ObjectField.Rotate(o, 1, 0, 0, out float ax, out _, out float az);
                    float c = (o.X - run.Ax) * run.Ux + (o.Z - run.Az) * run.Uz, h = 0.75f * o.Size * MathF.Sqrt(ax * ax + az * az);
                    return (c - h, c + h);
                }).ToArray();
                for (int i = 0; i < run.Tops.Length; i++)
                {
                    float t0 = run.Starts[i], g = run.Starts[i + 1] - t0, t = t0 + 0.5f * g, x = run.Ax + run.Ux * t + ox * probe, z = run.Az + run.Uz * t + oz * probe;
                    float bank = ObjectField.GroundAt(detail, cm, x, z);
                    if (Math.Abs(bank - run.Tops[i]) <= FeatureEdit.PadSteepM + margin) continue;
                    if (near.Any(o => Dist(x, z, o) < o.HalfWidth + 1f)) continue;
                    checkedTreads++;
                    foreach (float f in new[] { 0.1f, 0.5f, 0.9f })
                    {
                        float at = t0 + f * g;
                        Assert.True(spans.Any(p => p.Item1 - tol <= at && at <= p.Item2 + tol), $"seed {seed} seg {k} side {side}: no wall at tread {i} ({at:F2} m), depth {bank - run.Tops[i]:F2}");
                    }
                }
            }
        }
        output.WriteLine($"seed {seed}: {pieces} wall pieces, {checkedTreads} deep treads covered");
        Assert.True(checkedTreads > 0);
    }

    static float Dist(float x, float z, in RoadSegment s)
    {
        float dx = s.X1 - s.X0, dz = s.Z1 - s.Z0, l2 = dx * dx + dz * dz;
        float f = l2 > 0 ? Math.Clamp(((x - s.X0) * dx + (z - s.Z0) * dz) / l2, 0f, 1f) : 0f;
        float ex = s.X0 + dx * f - x, ez = s.Z0 + dz * f - z;
        return MathF.Sqrt(ex * ex + ez * ez);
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
