using System.Globalization;
using Stabby.World;

namespace Stabby.World.Tests;

public class CliffSlabTests
{
    const int MinSlabs = 200, MaxPerChunk = 16000;
    const float MinLinked = 0.6f, Linked = 1.4f, RunGap = 1.4f, RunAcross = 0.4f;
    const int MinRun = 3;

    [Fact]
    public void SlabsLineTrueWallsBuriedAndAlongTheContour()
    {
        var p = TestWorlds.Place(14, 256);
        var lib = p.W.Objects;
        int def = lib.Objects.FindIndex(d => d.Id == "cliff-slab");
        Assert.True(def >= 0);
        float cm = p.W.Config.CellMeters;
        int across = p.Field.ChunksAcross, most = 0;
        var all = new List<ObjectInstance>();
        for (int c = 0; c < across * across; c++)
        {
            var here = p.Field.CliffChunk(c % across, c / across);
            most = System.Math.Max(most, here.Length);
            foreach (var o in here)
            {
                Assert.Equal(def, o.Def);
                all.Add(o);
                string at = string.Create(CultureInfo.InvariantCulture, $"slab at {o.X:F0},{o.Z:F0}");
                Assert.True(ObjectField.CliffWall(p.Detail, cm, o.X, o.Z, out float gx, out float gz), at + " is not on a tall steep wall");
                Assert.Null(ObjectField.CliffFault(p.Detail, cm, lib, o));
                ObjectField.Rotate(o, 0, 1, 0, out float ux, out float uy, out float uz);
                float nl = System.MathF.Sqrt(gx * gx + 1 + gz * gz);
                Assert.True((-gx * ux + uy - gz * uz) / nl > 0.95f, at + " does not face out of the wall");
                ObjectField.Rotate(o, 0, 0, 1, out _, out float fy, out _);
                Assert.True(System.MathF.Abs(fy) < 0.15f || System.MathF.Abs(fy) > 0.6f, at + " long face neither follows the contour nor stands as a pillar");
            }
        }
        Assert.True(all.Count > MinSlabs, $"only {all.Count} cliff slabs on seed 14");
        Assert.True(most <= MaxPerChunk, $"{most} cliff slabs in one chunk");
        var grid = new Dictionary<(int, int), List<int>>();
        for (int k = 0; k < all.Count; k++)
        {
            var key = ((int)(all[k].X / 40), (int)(all[k].Z / 40));
            if (!grid.TryGetValue(key, out var l)) grid[key] = l = new List<int>();
            l.Add(k);
        }
        int linked = 0;
        var root = new int[all.Count];
        for (int k = 0; k < all.Count; k++) root[k] = k;
        int Find(int k) { while (root[k] != k) k = root[k] = root[root[k]]; return k; }
        for (int k = 0; k < all.Count; k++)
        {
            var a = all[k];
            bool found = false;
            ObjectField.Rotate(a, 0, 0, 1, out float tx, out _, out float tz);
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    if (grid.TryGetValue(((int)(a.X / 40) + dx, (int)(a.Z / 40) + dz), out var l))
                        foreach (int j in l)
                        {
                            if (j == k) continue;
                            float ex = all[j].X - a.X, ez = all[j].Z - a.Z, r = Linked * System.Math.Max(a.Size, all[j].Size);
                            if (ex * ex + ez * ez <= r * r) found = true;
                            float along = System.MathF.Abs(ex * tx + ez * tz), side = System.MathF.Abs(ex * tz - ez * tx);
                            if (along <= RunGap * System.Math.Max(a.Size, all[j].Size) && side < RunAcross * a.Size && System.MathF.Abs(all[j].Y - a.Y) < ObjectField.CliffTierM)
                                root[Find(j)] = Find(k);
                        }
            if (found) linked++;
        }
        Assert.True(linked >= MinLinked * all.Count, $"only {linked} of {all.Count} cliff slabs continue a wall");
        var runs = new Dictionary<int, int>();
        for (int k = 0; k < all.Count; k++) runs[Find(k)] = runs.GetValueOrDefault(Find(k)) + 1;
        var lengths = runs.Values.OrderBy(v => v).ToList();
        Assert.True(lengths[lengths.Count / 2] >= MinRun, $"{all.Count} total {most} most median cliff run is {lengths[lengths.Count / 2]} slabs over {lengths.Count} runs");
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
