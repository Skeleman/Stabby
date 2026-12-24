using System.Linq;
using Stabby.World;
using Xunit.Abstractions;

namespace Stabby.World.Tests;

[Trait("Area", "Towns")]
[Trait("Area", "Roads")]
public class StairTests(ITestOutputHelper output)
{
    [Fact]
    public void EveryStairVariantBuilds()
    {
        for (int v = 0; v < Structures.StairVariants; v++)
            Assert.NotEmpty(ObjectMeshes.Build(ObjectPart.RoadStair, ObjectMeshes.Key("road-stair", 0, v), 0).Positions);
    }

    [Fact]
    public void EveryGradeStepVariantBuilds()
    {
        for (int v = 0; v < Structures.StepVariants; v++)
            Assert.NotEmpty(ObjectMeshes.Build(ObjectPart.GradeStep, ObjectMeshes.Key("grade-step", 0, v), 0).Positions);
    }

    [Fact]
    public void SteppedSegmentsGetTreadsThatSitOnTheGround()
    {
        var box = Mini.Steps.With("a stair run", p => p.Field.Roads().Any(s => ObjectField.IsStepped(s) && p.Field.StairOf(s).Tops != null));
        var (w, detail, field) = (box.W, box.Detail, box.Field);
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
        output.WriteLine($"{runs} stepped runs");
        Assert.True(runs > 0);
    }

    [Fact]
    public void StairWallsRunUnbrokenAlongDeepSidesAndNeverFloat()
    {
        const float tol = 0.05f;
        int pieces = 0, covered = 0;
        foreach (var (seed, pin) in Mini.Each(Mini.Steps))
        {
            var (w, detail, field) = (pin.W, pin.Detail, pin.Field);
            float cm = w.Config.CellMeters;
            var segs = field.Roads();
            for (int k = 0; k < segs.Length; k++)
            {
                if (!ObjectField.IsStepped(segs[k]) || field.StairOf(segs[k]).Tops == null) continue;
                foreach (var o in field.StairWallsOf(k))
                {
                    pieces++;
                    for (int e = -1; e <= 1; e++)
                    {
                        ObjectField.Rotate(o, e * 0.75f * o.Size, -o.Size, 0, out float bx, out float by, out float bz);
                        float x = o.X + bx, z = o.Z + bz, ground = ObjectField.GroundAt(detail, cm, x, z);
                        Assert.True(o.Y + by <= ground + tol, $"seed {seed} seg {k}: wall bottom {o.Y + by:F2} above ground {ground:F2} at {x:F1},{z:F1}");
                    }
                }
            }
            var treads = DeepTreads(pin);
            foreach (var (k, side, i, depth) in treads)
            {
                var run = field.StairOf(segs[k]);
                float g = run.Going, ox = -side * run.Uz, oz = side * run.Ux;
                var spans = field.StairWallsOf(k).Where(o => (o.X - run.Ax) * ox + (o.Z - run.Az) * oz > 0).Select(o =>
                {
                    ObjectField.Rotate(o, 1, 0, 0, out float ax, out _, out float az);
                    float c = (o.X - run.Ax) * run.Ux + (o.Z - run.Az) * run.Uz, h = 0.75f * o.Size * MathF.Sqrt(ax * ax + az * az);
                    return (c - h, c + h);
                }).ToArray();
                foreach (float f in new[] { 0.1f, 0.5f, 0.9f })
                {
                    float at = (i + f) * g;
                    Assert.True(spans.Any(p => p.Item1 - tol <= at && at <= p.Item2 + tol), $"seed {seed} seg {k} side {side}: no wall at tread {i} ({at:F2} m), depth {depth:F2}");
                }
            }
            covered += treads.Count;
            output.WriteLine($"{seed}: {treads.Count} deep treads");
        }
        output.WriteLine($"{pieces} wall pieces, {covered} deep treads covered");
        Assert.True(covered > 0, "no stepped lane on the stair box runs beside a deep side");
    }

    internal static List<(int K, int Side, int I, float Depth)> DeepTreads(TestWorlds.Placed p)
    {
        var (detail, field) = (p.Detail, p.Field);
        float cm = p.W.Config.CellMeters, margin = 0.15f;
        var segs = field.Roads();
        var found = new List<(int, int, int, float)>();
        for (int k = 0; k < segs.Length; k++)
        {
            var s = segs[k];
            if (!ObjectField.IsStepped(s)) continue;
            var run = field.StairOf(s);
            if (run.Tops == null) continue;
            float g = run.Going, px = -run.Uz, pz = run.Ux, probe = s.HalfWidth + ObjectField.PadWallProbeM;
            float mx = run.Ax + run.Ux * 0.5f * run.Length, mz = run.Az + run.Uz * 0.5f * run.Length, reach = 0.5f * run.Length + 6f;
            var near = segs.Where((o, j) => j != k && Dist(mx, mz, o) < reach + o.HalfWidth).ToArray();
            for (int side = -1; side <= 1; side += 2)
                for (int i = 0; i < run.Tops.Length; i++)
                {
                    float t = (i + 0.5f) * g, x = run.Ax + run.Ux * t + side * px * probe, z = run.Az + run.Uz * t + side * pz * probe;
                    float bank = ObjectField.GroundAt(detail, cm, x, z);
                    if (Math.Abs(bank - run.Tops[i]) <= FeatureEdit.PadSteepM + margin) continue;
                    if (near.Any(o => Dist(x, z, o) < o.HalfWidth + 1f)) continue;
                    found.Add((k, side, i, bank - run.Tops[i]));
                }
        }
        return found;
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
