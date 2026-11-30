using System.Globalization;
using Stabby.World;

namespace Stabby.World.Tests;

public class CliffSlabTests
{
    const int MinSlabs = 200, MaxPerChunk = 400;
    const float ProbeShare = ObjectField.CliffWallShare / 2, MinFacing = 0.9f, MinSpan = 0.5f * ObjectField.CliffReliefM;

    [Fact]
    public void FacesCoverRealWallsFlushBuriedAndBare()
    {
        var p = TestWorlds.Place(14, 256);
        var lib = p.W.Objects;
        int def = lib.Objects.FindIndex(d => d.Id == "cliff-slab");
        Assert.True(def >= 0);
        var part = lib.Objects[def].Parts[0];
        var pl = lib.Objects[def].Placement;
        float cm = p.W.Config.CellMeters, tan = p.Field.CliffTan(def);
        Assert.True(tan >= 1.43f);
        foreach (var d in lib.Objects)
            if (d.Kind != ObjectLibrary.Structure && d.Parts.Exists(q => ObjectPart.IsFoliage(q.Shape)))
                Assert.True(d.Placement.SlopeMax <= tan, d.Id + " may grow on cliff walls");
        Assert.True(lib.Foliage.Grass.SlopeMax <= tan);
        int across = p.Field.ChunksAcross, most = 0, total = 0;
        var faced = new HashSet<int>();
        var all = new List<ObjectInstance>();
        for (int c = 0; c < across * across; c++)
        {
            var here = p.Field.CliffChunk(c % across, c / across);
            most = System.Math.Max(most, here.Length);
            if (here.Length > 0) faced.Add(c);
            foreach (var o in here)
            {
                total++;
                all.Add(o);
                Assert.Equal(def, o.Def);
                string at = string.Create(CultureInfo.InvariantCulture, $"face at {o.X:F0},{o.Z:F0} size {o.Size:F0}");
                Assert.InRange(o.Size, pl.SizeMinM, pl.SizeMaxM);
                Assert.Null(ObjectField.CliffFault(p.Detail, cm, lib, o));
                float w = part.ScaleX * o.Size, h = part.ScaleZ * o.Size, thick = part.ScaleY * o.Size;
                ObjectField.Rotate(o, 1, 0, 0, out float ax, out _, out float az);
                ObjectField.Rotate(o, 0, 0, 1, out float bx, out float by, out float bz);
                ObjectField.Rotate(o, 0, 1, 0, out float nx, out float ny, out float nz);
                Assert.True(System.MathF.Abs(by) * h >= MinSpan, at + " spans too little of the wall height");
                for (int i = -2; i <= 2; i++)
                    for (int j = -2; j <= 2; j++)
                    {
                        float px = o.X + (ax * i * w + bx * j * h) * ProbeShare / 2, pz = o.Z + (az * i * w + bz * j * h) * ProbeShare / 2;
                        Assert.True(ObjectField.Slope(p.Detail, cm, px, pz, out _, out _) >= tan * 0.9f, at + " covers ground gentle enough for plants");
                    }
                float allow = ObjectField.CliffGapShare * ObjectMeshes.CliffBury * thick;
                for (int i = -1; i <= 1; i++)
                    for (int j = -1; j <= 1; j++)
                    {
                        ObjectField.Rotate(o, 0.5f * i * w, 0, 0.5f * j * h, out float rx, out float ry, out float rz);
                        float gap = (o.Y + ry - ObjectField.GroundAt(p.Detail, cm, o.X + rx, o.Z + rz)) * ny;
                        Assert.InRange(gap, -ObjectField.CliffSinkMax * thick - 1f, allow);
                    }
                float s = 0.25f * o.Size;
                float gx = (ObjectField.GroundAt(p.Detail, cm, o.X + s, o.Z) - ObjectField.GroundAt(p.Detail, cm, o.X - s, o.Z)) / (2 * s);
                float gz = (ObjectField.GroundAt(p.Detail, cm, o.X, o.Z + s) - ObjectField.GroundAt(p.Detail, cm, o.X, o.Z - s)) / (2 * s);
                Assert.True((-gx * nx + ny - gz * nz) / System.MathF.Sqrt(gx * gx + 1 + gz * gz) > MinFacing, at + " does not lie flat on the wall");
            }
        }
        Assert.True(most <= MaxPerChunk, $"{most} cliff faces in one chunk");
        var plants = new List<ObjectInstance>();
        var near = new HashSet<int>();
        foreach (int c in faced)
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = c % across + dx, z = c / across + dz;
                    if (x >= 0 && z >= 0 && x < across && z < across) near.Add(z * across + x);
                }
        foreach (int c in near)
            foreach (var o in p.Field.Chunk(c % across, c / across))
                if (lib.Objects[o.Def].Kind != ObjectLibrary.Structure && lib.Objects[o.Def].Parts.Exists(q => ObjectPart.IsFoliage(q.Shape))) plants.Add(o);
        foreach (var f in all)
        {
            float w = part.ScaleX * f.Size, h = part.ScaleZ * f.Size;
            ObjectField.Rotate(f, 1, 0, 0, out float ax, out float ay, out float az);
            ObjectField.Rotate(f, 0, 0, 1, out float bx, out float by, out float bz);
            ObjectField.Rotate(f, 0, 1, 0, out float nx, out float ny, out float nz);
            foreach (var o in plants)
            {
                float ex = o.X - f.X, ey = o.Y - f.Y, ez = o.Z - f.Z;
                if (ex * ex + ez * ez > f.Size * f.Size) continue;
                float u = ex * ax + ey * ay + ez * az, v = ex * bx + ey * by + ez * bz, n = ex * nx + ey * ny + ez * nz;
                if (System.MathF.Abs(u) < 0.4f * w && System.MathF.Abs(v) < 0.4f * h && System.MathF.Abs(n) < part.ScaleY * f.Size)
                    Assert.Fail(string.Create(CultureInfo.InvariantCulture, $"{lib.Objects[o.Def].Id} at {o.X:F0},{o.Z:F0} grows under a cliff face"));
            }
        }
        System.Console.WriteLine($"cliff faces {total}, most {most} per chunk, {plants.Count} plants checked");
    }

    [Fact]
    public void SlabVariantsAreBuriedAndDistinct()
    {
        var tops = new HashSet<float>();
        for (int v = 0; v < 12; v++)
        {
            var m = ObjectMeshes.Build(ObjectPart.CliffSlab, ObjectMeshes.Key("cliff-slab", 0, v), 0);
            float lo = float.MaxValue, hi = float.MinValue, wx = 0, wz = 0;
            for (int k = 0; k < m.Positions.Length; k += 3)
            {
                lo = System.Math.Min(lo, m.Positions[k + 1]); hi = System.Math.Max(hi, m.Positions[k + 1]);
                wx = System.Math.Max(wx, System.Math.Abs(m.Positions[k])); wz = System.Math.Max(wz, System.Math.Abs(m.Positions[k + 2]));
            }
            Assert.InRange(lo, -ObjectMeshes.CliffBury - 1e-3f, -0.5f * ObjectMeshes.CliffBury);
            Assert.InRange(hi, 0.4f, 1.001f);
            Assert.InRange(wx, 0.499f, 0.501f);
            Assert.InRange(wz, 0.499f, 0.501f);
            tops.Add(hi);
        }
        Assert.True(tops.Count >= 10);
    }
}
