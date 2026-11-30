using System.Globalization;
using Stabby.World;

namespace Stabby.World.Tests;

public class CliffSlabTests
{
    const int First = 1, Stride = 5, MinSampled = 200, MaxPerChunk = 16000;

    [Fact]
    public void SlabsSitOnSteepGroundBuriedAndAligned()
    {
        var p = TestWorlds.Place(14, 256);
        var lib = p.W.Objects;
        int def = lib.Objects.FindIndex(d => d.Id == "cliff-slab");
        Assert.True(def >= 0);
        float cm = p.W.Config.CellMeters, min = lib.Objects[def].Placement.SlopeMin, s = ObjectField.SlopeStepM;
        int across = p.Field.ChunksAcross, count = 0, most = 0;
        for (int c = First; c < across * across; c += Stride)
        {
            int here = 0;
            foreach (var o in p.Field.Chunk(c % across, c / across))
            {
                if (o.Def != def) continue;
                count++;
                here++;
                string at = string.Create(CultureInfo.InvariantCulture, $"slab at {o.X:F0},{o.Z:F0}");
                float gx = (ObjectField.GroundAt(p.Detail, cm, o.X + s, o.Z) - ObjectField.GroundAt(p.Detail, cm, o.X - s, o.Z)) / (2 * s);
                float gz = (ObjectField.GroundAt(p.Detail, cm, o.X, o.Z + s) - ObjectField.GroundAt(p.Detail, cm, o.X, o.Z - s)) / (2 * s);
                Assert.True(System.MathF.Sqrt(gx * gx + gz * gz) >= min - 1e-3f, at + " stands on gentle ground");
                Assert.Null(ObjectField.CliffFault(p.Detail, cm, lib, o));
                ObjectField.Rotate(o, 0, 1, 0, out float ux, out float uy, out float uz);
                float nl = System.MathF.Sqrt(gx * gx + 1 + gz * gz);
                Assert.True((-gx * ux + uy - gz * uz) / nl > 0.98f, at + " is not aligned to the wall");
                ObjectField.Rotate(o, 0, 0, 1, out float fx, out float fy, out float fz);
                Assert.True(fy > 0.5f, at + " long axis does not run up the wall");
            }
            most = System.Math.Max(most, here);
        }
        Assert.True(count > MinSampled, $"only {count} cliff slabs in sampled chunks of seed 14");
        Assert.True(most <= MaxPerChunk, $"{most} cliff slabs in one chunk");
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
