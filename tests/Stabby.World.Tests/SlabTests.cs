namespace Stabby.World.Tests;

public class SlabTests
{
    static FeatureEdit Stack(float ax, float bx, float back)
    {
        var e = new FeatureEdit { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Slabs, R = RockSlabs.RadiusM, Ax = ax, Ay = 2, Az = 0, Bx = bx, By = 3, Bz = 0, S = 0, H = 60, T = 12, W = 24, N = 36, Bed = 4, Above = 4 };
        e.SetSlab(0, 12, back, 0.4f, 0.2f);
        e.SetSlab(1, 18, back + 9, -0.6f, 0);
        e.SetSlab(2, 44, back + 2, 0.1f, -0.5f);
        e.SetSlab(3, 60, back + 12, 0, 0.3f);
        return e;
    }

    [Fact]
    public void PackedStackKeepsItsHeightsAndSetbacks()
    {
        var e = Stack(0, 14, 3);
        Assert.Equal(4, e.SlabCount);
        Assert.Equal(18, e.SlabTop(1), 0.13f);
        Assert.Equal(60, e.SlabTop(3), 0.01f);
        Assert.Equal(12, e.SlabBack(1), 0.07f);
        Assert.Equal(5, e.SlabBack(2), 0.07f);
    }

    [Fact]
    public void SlabsLeaveLedgesAndOverhangs()
    {
        var edits = new EditArray { Items = [Stack(0, 14, 3)] };
        bool Solid(float y, float inward) => Features.Edit(edits, 200 - y, 7, y, inward) > 0;
        Assert.True(Solid(30, 12));
        Assert.False(Solid(15, 8));
        Assert.True(Solid(9, 8));
        Assert.False(Solid(54, 10));
    }

    [Fact]
    public void ColumnSamplesMatchPointSamples()
    {
        var edits = new EditArray { Items = [Stack(0, 14, 3), Stack(14, 25, 8)] };
        const int rows = 80;
        Span<float> d = stackalloc float[rows], hole = stackalloc float[rows], low = stackalloc float[rows], k = stackalloc float[rows], sink = stackalloc float[rows];
        for (float x = -3; x < 28; x += 1.7f)
            for (float z = -12; z < 26; z += 1.3f)
            {
                Features.EditColumn(edits, 58, 1, x, z, 1, -5, rows, d, hole, low, k, sink);
                for (int t = 0; t < rows; t++) Assert.Equal(Features.Edit(edits, 58 - (t - 5), x, t - 5, z) > 0, d[t] > 0);
            }
    }

    [Fact]
    public void PlacedSlabsPassTheirCheck()
    {
        var p = TestWorlds.Place(1, 512);
        var slabs = p.Edits.Where(e => e.Shape == FeatureEdit.Slabs).ToArray();
        Assert.NotEmpty(slabs);
        var errors = new List<string>();
        WorldChecks.CheckSlabs(p.Detail, p.Edits, errors);
        Assert.Empty(errors);
    }

    static bool Carved(FeatureEdit e, float x, float y, float inward) => Features.Edit(new EditArray { Items = [e] }, 200 - y, x, y, inward) <= 0;

    [Fact]
    public void BedThatNeverFailedStaysWhole()
    {
        var e = Stack(0, 14, 3);
        e.LeaveSlab(2, 44);
        Assert.True(Carved(e, 7, 54, 10));
        for (float y = 24; y < 39; y += 1.5f) Assert.False(Carved(e, 7, y, -1));
    }

    [Fact]
    public void OldBreaksWearBackAndFreshOnesStayCrisp()
    {
        var fresh = Stack(0, 14, 3);
        fresh.SetSlab(2, 44, 5, 0, 0);
        fresh.SetSlab(3, 60, 15, 0, 0);
        var old = fresh;
        old.SetSlabEnds(2, FeatureEdit.SlabWorn, false, false);
        int more = 0;
        for (float y = 36; y < 46; y += 0.5f)
            for (float q = 0; q < 12; q += 0.5f)
            {
                Assert.False(Carved(fresh, 7, y, q) && !Carved(old, 7, y, q));
                if (Carved(old, 7, y, q) && !Carved(fresh, 7, y, q)) more++;
            }
        Assert.True(more > 4, $"wear removed {more} samples");
    }

    [Fact]
    public void JointsMoveBetweenBeds()
    {
        var e = Stack(0, 30, 6);
        e.SetSlab(2, 44, 8, 0, 0);
        e.SetSlabLimits(6, 6);
        e.SetSlabJoint(0, -7, -7, 0, 0);
        e.SetSlabJoint(1, -7, -7, 0, 0);
        e.SetSlabJoint(2, 7, 7, 0, 0);
        e.SetSlabJoint(3, 7, 7, 0, 0);
        float Edge(float y)
        {
            for (float x = -12; x < 20; x += 0.25f)
                if (Carved(e, x, y, 1)) return x;
            return 99;
        }
        Assert.InRange(Math.Abs(Edge(13) - Edge(33)), 8, 16);
    }

    [Fact]
    public void BrokenCornersOnlyMoveTheirOwnCorner()
    {
        var whole = Stack(0, 30, 6);
        whole.SetSlab(2, 44, 8, 0, 0);
        var broken = whole;
        broken.SetSlabChip(2, 3, false, 0, 7);
        var held = whole;
        held.SetSlabChip(2, 3, true, 0, 7);
        int Count(FeatureEdit e, float x0, float x1)
        {
            int n = 0;
            for (float x = x0; x < x1; x += 0.5f)
                for (float y = 25; y < 44; y += 0.5f)
                    for (float z = 0.25f; z < 24; z += 0.5f)
                        if (Carved(e, x, y, z)) n++;
            return n;
        }
        Assert.Equal(Count(whole, 0, 8), Count(broken, 0, 8));
        Assert.True(Count(broken, 8, 30) > Count(whole, 8, 30), "a broken corner takes no rock");
        Assert.True(Count(held, 8, 30) < Count(whole, 8, 30), "a held corner leaves no rock");
    }

    [Fact]
    public void PlacedSlabsMeshTheSameOnEveryPath()
    {
        var p = TestWorlds.Place(1, 512);
        var at = p.Edits.Where(e => e.Shape == FeatureEdit.Slabs).OrderByDescending(e => e.W).First();
        for (int level = 0; level < 3; level++)
        {
            float s = NearField.NodeStep(level), size = NearField.NodeSize(level), x0 = (float)Math.Floor(at.Ax / size) * size, z0 = (float)Math.Floor(at.Az / size) * size;
            var list = new EditArray { Items = p.Edits.Where(e => e.MeshedIn(s, x0 - 2 * s, z0 - 2 * s, x0 + size + 2 * s, z0 + size + 2 * s)).Select(e => e.AtStep(s)).ToArray() };
            Assert.Contains(list.Items, e => e.Shape == FeatureEdit.Slabs);
            var cols = new DetailColumns { Detail = p.Detail, StepM = s };
            var c = new NetsChunk { X0 = (int)(x0 / s), Z0 = (int)(z0 / s), Cells = NearField.NodeQuads, StepM = s };
            var fast = new NetsBuffers();
            var full = new NetsBuffers();
            SurfaceNets.Edited(cols, list, c, ref fast);
            SurfaceNets.Edited(cols, list, c, ref full, false);
            Assert.True(fast.SameAs(full), $"level {level} differs from the full path");
            for (int k = 1; k <= c.Cells; k += 7)
                for (int i = 1; i <= c.Cells; i += 7)
                {
                    int col = k * (c.Cells + 1) + i;
                    for (int j = fast.ColumnStart(col); j < fast.ColumnEnd(col); j++)
                    {
                        int want = SurfaceNets.CoarseVertex(cols, list, s, c.X0 - 1 + i, j, c.Z0 - 1 + k, out float x, out float y, out float z);
                        int got = LodStitch.Cell(cols, list, s, c.X0 - 1 + i, j, c.Z0 - 1 + k, out var point);
                        if (Math.Abs(want - j) > LodStitch.StitchReachCells) continue;
                        Assert.Equal((want, x, y, z), (got, point.X, point.Y, point.Z));
                    }
                }
        }
    }

    [Fact]
    public void FallenBlocksRestAtTheFoot()
    {
        var p = TestWorlds.Place(1, 512);
        var slabs = p.Edits.Where(e => e.Shape == FeatureEdit.Slabs).ToArray();
        float span = WorldChunks.Size * p.W.Config.CellMeters;
        var seen = new HashSet<(int, int)>();
        int fallen = 0;
        foreach (var e in slabs)
        {
            int cx = (int)(e.Ax / span), cz = (int)(e.Az / span);
            if (!seen.Add((cx, cz))) continue;
            foreach (var o in p.Field.Chunk(cx, cz))
            {
                if (!p.Field.IsEdgeScree(o) || !slabs.Any(s => Math.Abs(s.Ax - o.X) < 40 && Math.Abs(s.Az - o.Z) < 40)) continue;
                fallen++;
                Assert.True(new[] { 0, 0.2f, 0.4f }.Max(up => Features.Edit(new EditArray { Items = slabs }, p.Detail.Sample(o.X, o.Z) - o.Y - up * o.Size, o.X, o.Y + up * o.Size, o.Z)) > -2, $"block at {o.X:F1},{o.Z:F1} hangs in the air at {o.Y:F1}");
            }
        }
        Assert.True(fallen > 0, "no fallen blocks at the foot");
    }

    [Fact]
    public void NoRockHangsLooseBetweenTheCuts()
    {
        var p = TestWorlds.Place(1, 512);
        var slabs = p.Edits.Where(e => e.Shape == FeatureEdit.Slabs).ToArray();
        foreach (var wall in slabs.GroupBy(e => (e.H, e.P, e.Coarse)))
        {
            var list = wall.ToArray();
            int x0 = (int)list.Min(e => e.MinX) - 3, y0 = (int)list.Min(e => e.MinY) - 3, z0 = (int)list.Min(e => e.MinZ) - 3;
            int nx = (int)list.Max(e => e.MaxX) + 4 - x0, ny = (int)list.Max(e => e.MaxY) + 4 - y0, nz = (int)list.Max(e => e.MaxZ) + 4 - z0;
            var solid = new bool[nx * ny * nz];
            Parallel.For(0, nz, k =>
            {
                for (int i = 0; i < nx; i++)
                {
                    float h = p.Detail.Sample(x0 + i, z0 + k);
                    var near = new EditArray { Items = list.Where(e => e.SlabAt(x0 + i, z0 + k).Ok).ToArray() };
                    for (int j = 0; j < ny; j++) solid[(k * ny + j) * nx + i] = h > y0 + j && (near.Count == 0 || Features.Edit(near, h - y0 - j, x0 + i, y0 + j, z0 + k) > 0);
                }
            });
            var next = new Stack<int>();
            void Take(int i, int j, int k)
            {
                if (i < 0 || j < 0 || k < 0 || i >= nx || j >= ny || k >= nz || !solid[(k * ny + j) * nx + i]) return;
                solid[(k * ny + j) * nx + i] = false;
                next.Push((k * ny + j) * nx + i);
            }
            int Fall()
            {
                int size = 0;
                for (; next.Count > 0; size++)
                {
                    int v = next.Pop(), i = v % nx, j = v / nx % ny, k = v / nx / ny;
                    for (int a = -1; a <= 1; a++) for (int b = -1; b <= 1; b++) for (int c = -1; c <= 1; c++) if (Math.Abs(a) + Math.Abs(b) + Math.Abs(c) < 3) Take(i + a, j + b, k + c);
                }
                return size;
            }
            for (int k = 0; k < nz; k++) for (int i = 0; i < nx; i++) Take(i, 0, k);
            Assert.True(Fall() > 0);
            for (int v = 0; v < solid.Length; v++)
            {
                if (!solid[v]) continue;
                Take(v % nx, v / nx % ny, v / nx / ny);
                int size = Fall();
                Assert.True(size <= 4, $"{size} m3 of rock hangs loose at {x0 + v % nx},{y0 + v / nx % ny},{z0 + v / nx / ny}");
            }
        }
    }
}
