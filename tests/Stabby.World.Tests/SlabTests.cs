namespace Stabby.World.Tests;

[Trait("Area", "Rock")]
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
        var tread = new FeatureEdit { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Pad, F = FeatureEdit.PadTread << 8, R = 0.5f, T = 0.7f, W = 1.65f, H = 0.7f, Ax = 4, Ay = 58, Az = 8, Bx = 20, By = 58, Bz = 8 };
        var fill = tread;
        fill.Kind = FeatureEdit.Add;
        var worn = new EditArray { Items = [FeatureEdit.TrailPiece(0, 8, 25, 8, 1.2f, 0.3f, 57, 59, 0.4f), tread, fill] };
        FeatureEdit[] Pair(FeatureEdit e)
        {
            var add = e;
            add.Kind = FeatureEdit.Add;
            return [e, add];
        }
        var road = new FeatureEdit { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Pad, R = 0.5f, W = 2.5f, D = 2, Bx = 8, By = 57.29f, Bz = 8 };
        var (down, up) = (road, road);
        (down.H, down.P, down.T, down.F, down.Ax, down.Ay, down.Az) = (1.72f, 80, 1.15f, 530, 13.62f, 55.74f, 13.62f);
        (up.H, up.P, up.T, up.F, up.Ax, up.Ay, up.Az, up.Bx, up.By) = (1.88f, 81, 1.25f, 545, 8, 57.29f, 8, 19.25f, 58.53f);
        var treads = new[] { (10.8f, 57.54f, 2.21f, 1.59f), (11.18f, 57.69f, 2.33f, 1.73f), (11.56f, 57.9f, 2.64f, 1.91f), (11.94f, 58.15f, 2.95f, 2.14f), (12.32f, 58.4f, 3.25f, 2.36f) }.Select(s =>
            new FeatureEdit { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Pad, F = FeatureEdit.PadTread << 8, R = 0.5f, W = 2.45f, H = s.Item3, T = s.Item4, Ax = s.Item1, Ay = s.Item2, Az = 8, Bx = s.Item1 + 0.2f, By = s.Item2, Bz = 8 }).ToArray();
        var crossed = new EditArray { Items = [.. Pair(down), .. Pair(up), .. treads.SelectMany(Pair)] };
        const int rows = 80;
        Span<float> d = stackalloc float[rows], hole = stackalloc float[rows], low = stackalloc float[rows], k = stackalloc float[rows], sink = stackalloc float[rows];
        for (float x = -3; x < 28; x += 1.7f)
            for (float z = -12; z < 26; z += 1.3f)
            {
                Features.EditColumn(edits, 58, 1, x, z, 1, -5, rows, d, hole, low, k, sink);
                for (int t = 0; t < rows; t++) Assert.Equal(Features.Edit(edits, 58 - (t - 5), x, t - 5, z) > 0, d[t] > 0);
                Features.EditColumn(worn, 58, 1, x, z, 1, -5, rows, d, hole, low, k, sink);
                for (int t = 0; t < rows; t++) Assert.Equal(Features.Edit(worn, 58 - (t - 5), x, t - 5, z), d[t]);
                Features.EditColumn(crossed, 57.36f, 1, x, z, 1, -5, rows, d, hole, low, k, sink);
                for (int t = 0; t < rows; t++) Assert.Equal(Features.Edit(crossed, 57.36f - (t - 5), x, t - 5, z), d[t]);
            }
        Assert.True(Features.Edit(worn, 0.1f, 12, 57.9f, 8) > 0, "the groove wears a tread that lies on worn ground");
        foreach (var t in treads)
        {
            float x = t.Ax + 0.1f, at = t.Ay;
            Assert.True(Features.Edit(crossed, 57.36f - (at - 0.01f), x, at - 0.01f, 8) > 0, $"the tread at {x} lies below its level {at}");
            Assert.True(Features.Edit(crossed, 57.36f - (at + 0.01f), x, at + 0.01f, 8) <= 0, $"the tread at {x} lies above its level {at}");
        }
    }

    [Fact]
    public void PlacedSlabsPassMeshAndRestAtTheFoot()
    {
        MergedChecks.Step("PlacedSlabsPassTheirCheck", PlacedSlabsPassTheirCheck);
        MergedChecks.Step("PlacedSlabsMeshTheSameOnEveryPath", PlacedSlabsMeshTheSameOnEveryPath);
        MergedChecks.Step("FallenBlocksRestAtTheFoot", FallenBlocksRestAtTheFoot);
        MergedChecks.Step("NoRockHangsLooseBetweenTheCuts", NoRockHangsLooseBetweenTheCuts);
    }

    void PlacedSlabsPassTheirCheck()
    {
        var p = Walls;
        var slabs = p.Edits.Where(e => e.Shape == FeatureEdit.Slabs).ToArray();
        Assert.NotEmpty(slabs);
        var errors = new List<string>();
        WorldChecks.CheckSlabs(p.Detail, p.Edits, errors);
        Assert.Empty(errors);
    }

    static TestWorlds.Placed Walls => Mini.HotCaves.With("rock slabs with fallen blocks", p => FallenBlocks(p).Count > 0);

    static List<(ObjectInstance Block, FeatureEdit[] Slabs)> FallenBlocks(TestWorlds.Placed p)
    {
        var slabs = p.Edits.Where(e => e.Shape == FeatureEdit.Slabs).ToArray();
        float span = p.Field.ChunkMeters;
        var fallen = new List<(ObjectInstance, FeatureEdit[])>();
        foreach (var (cx, cz) in slabs.Select(e => ((int)(e.Ax / span), (int)(e.Az / span))).Distinct())
            foreach (var o in p.Field.Chunk(cx, cz))
                if (p.Field.IsEdgeScree(o) && slabs.Any(s => Math.Abs(s.Ax - o.X) < 40 && Math.Abs(s.Az - o.Z) < 40)) fallen.Add((o, slabs));
        return fallen;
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

    void PlacedSlabsMeshTheSameOnEveryPath()
    {
        var p = Walls;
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

    void FallenBlocksRestAtTheFoot()
    {
        var p = Walls;
        var fallen = FallenBlocks(p);
        foreach (var (o, slabs) in fallen)
            Assert.True(new[] { 0, 0.2f, 0.4f }.Max(up => Features.Edit(new EditArray { Items = slabs }, p.Detail.Sample(o.X, o.Z) - o.Y - up * o.Size, o.X, o.Y + up * o.Size, o.Z)) > -2, $"block at {o.X:F1},{o.Z:F1} hangs in the air at {o.Y:F1}");
        Assert.True(fallen.Count > 0, "no fallen blocks at the foot");
    }

    void NoRockHangsLooseBetweenTheCuts()
    {
        var p = Walls;
        var slabs = p.Edits.Where(e => e.Shape == FeatureEdit.Slabs).ToArray();
        var falls = p.Edits.Where(e => e.Shape == FeatureEdit.Fall).ToArray();
        foreach (var wall in RockSlabs.Clusters(slabs))
            foreach (var cell in RockSlabs.Fragments(p.Detail, wall.Select(i => slabs[i]).ToArray(), falls))
                Assert.Fail($"{cell.Count} m3 of rock hangs loose at {cell[0].X},{cell[0].Y},{cell[0].Z}");
    }

    [Fact]
    public void ConvergingCracksLeaveNoThinSliver()
    {
        var e = Stack(0, 4, 12);
        e.SetSlabLimits(6, 6, FeatureEdit.SlabStrike, -FeatureEdit.SlabStrike);
        for (int k = 0; k < 4; k++) e.SetSlabJoint(k, 0, 0, 0, 0);
        float thinnest = float.MaxValue;
        for (float y = 13; y < 60; y += 3)
            for (float q = 0.25f; q < 12; q += 0.25f)
            {
                float run = 0;
                for (float x = -8; x < 12; x += 0.0625f)
                {
                    if (Carved(e, x, y, q)) run += 0.0625f;
                    else if (run > 0) { thinnest = Math.Min(thinnest, run); run = 0; }
                }
            }
        Assert.True(thinnest >= 0.5f, $"a {thinnest} m sliver of air between two cracks");
    }

    [Fact]
    [Trait("Area", "Caves")]
    public void SlabsKeepTheOverhangsACaveWasCheckedWith()
    {
        var p = Walls;
        var bare = p.Edits.Where(e => e.Shape != FeatureEdit.Slabs).ToList();
        var first = new List<FeatureEdit>(bare);
        RockSlabs.Place(p.W, p.Detail, RockMass.Of(p.W), first);
        static bool Meet(FeatureEdit a, FeatureEdit b) => a.MinX < b.MaxX && a.MaxX > b.MinX && a.MinY < b.MaxY && a.MaxY > b.MinY && a.MinZ < b.MaxZ && a.MaxZ > b.MinZ;
        var slabs = first.Where(e => e.Shape == FeatureEdit.Slabs).ToList();
        FeatureEdit Hang(FeatureEdit s) => new() { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Overhang, R = 4, Ax = s.MaxX + 2, Ay = 0.5f * (s.MinY + s.MaxY), Az = 0.5f * (s.MinZ + s.MaxZ), Bx = s.MaxX + 2, By = s.MinY - 40, Bz = 0.5f * (s.MinZ + s.MaxZ) };
        FeatureEdit Cave(FeatureEdit h) => new() { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Cave, R = 3, Ax = h.Bx, Ay = h.By, Az = h.Bz, Bx = h.Bx + 10, By = h.By, Bz = h.Bz };
        var s = slabs.First(s => !slabs.Exists(o => Meet(Cave(Hang(s)), o)));
        var hang = Hang(s);
        var cave = Cave(hang);
        Assert.True(Meet(hang, s) && Meet(hang, cave));
        var open = new List<FeatureEdit>(bare) { hang };
        RockSlabs.Place(p.W, p.Detail, RockMass.Of(p.W), open);
        Assert.Contains(open, e => e.Shape == FeatureEdit.Slabs && e.Ax == s.Ax && e.Az == s.Az);
        Assert.DoesNotContain(open, e => e.Shape == FeatureEdit.Overhang && e.Ax == hang.Ax && e.Az == hang.Az);
        var held = new List<FeatureEdit>(bare) { hang, cave };
        RockSlabs.Place(p.W, p.Detail, RockMass.Of(p.W), held);
        Assert.Contains(held, e => e.Shape == FeatureEdit.Overhang && e.Ax == hang.Ax && e.Az == hang.Az);
    }
}
