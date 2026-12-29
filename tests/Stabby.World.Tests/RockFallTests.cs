namespace Stabby.World.Tests;

[Trait("Area", "Rock")]
public class RockFallTests
{
    static FeatureEdit Scar(float ax, float bx, float seed) => new() { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Scar, R = RockFalls.RadiusM, S = seed, Ax = ax, Ay = 12, Az = 0, Bx = bx, By = 14, Bz = 0, W = 6, H = 0.3f, T = 0.1f, Coarse = 0.6f, N = 30, Step = 40, Above = 4, Bed = 3, D = 62, P = 4 };

    static bool Carved(FeatureEdit e, float x, float y, float inward) => Features.Edit(new EditArray { Items = [e] }, 200 - y, x, y, inward) <= 0;

    [Fact]
    public void NothingStandsOverAFall()
    {
        for (int k = 0; k < 24; k++)
        {
            var e = Scar(0, 20, k / 24f);
            int open = 0;
            for (float x = -12; x < 32; x += 1.7f)
                for (float z = -6; z < 30; z += 1.3f)
                {
                    var c = e.ScarAt(x, z);
                    float foot = float.MaxValue;
                    for (float y = 5; c.Ok && y < 61; y += 0.5f)
                    {
                        if (foot < y) Assert.True(Carved(e, x, y, z), $"rock at {x},{y},{z} stands over the fall's foot at {foot}");
                        else if (Carved(e, x, y, z) && c.At(y, y - e.ScarRise, y - e.ScarTurn, y - e.ScarTurn) < -e.ScarNoise - 1) { foot = y; open++; }
                    }
                }
            Assert.True(open > 20, $"fall {k} opens {open} columns");
        }
    }

    [Fact]
    public void FallsShareNoOutline()
    {
        float Foot(FeatureEdit e, float x)
        {
            for (float y = 5; y < 61; y += 0.25f) if (Carved(e, x, y, 4)) return y;
            return 61;
        }
        float apart = 0, bend = 0;
        const int pairs = 12;
        for (int k = 0; k < pairs; k++)
        {
            var a = Scar(0, 20, k / 24f);
            var b = Scar(0, 20, k / 24f + 0.5f);
            for (float x = 2; x < 18; x += 1)
            {
                apart += Math.Abs(Foot(a, x) - Foot(b, x)) / (16 * pairs);
                bend += Math.Abs(Foot(a, x + 1) - 2 * Foot(a, x) + Foot(a, x - 1)) / (16 * pairs);
            }
        }
        Assert.True(apart > 1, $"two falls differ by {apart} m a metre");
        Assert.True(bend > 0.25f, $"the foot of a fall runs straight ({bend})");
    }

    [Fact]
    public void ColumnSamplesMatchPointSamples()
    {
        var edits = new EditArray { Items = [Scar(0, 14, 0.3f), Scar(14, 25, 0.8f)] };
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
    public void PlacedFallsPassMeshAndRestAtTheFoot()
    {
        MergedChecks.Step("PlacedFallsPassTheirCheck", PlacedFallsPassTheirCheck);
        MergedChecks.Step("PlacedFallsMeshTheSameOnEveryPath", PlacedFallsMeshTheSameOnEveryPath);
        MergedChecks.Step("FallenBlocksRestAtTheFoot", FallenBlocksRestAtTheFoot);
        MergedChecks.Step("NoPlacedFallClosesAPocket", NoPlacedFallClosesAPocket);
    }

    void PlacedFallsPassTheirCheck()
    {
        var p = Walls;
        var falls = p.Edits.Where(e => e.Shape == FeatureEdit.Scar).ToArray();
        Assert.NotEmpty(falls);
        var errors = new List<string>();
        WorldChecks.CheckScars(p.Detail, p.Edits, errors);
        Assert.Empty(errors);
    }

    static TestWorlds.Placed Walls => Mini.Hillside.With("rock falls with fallen blocks", p => FallenBlocks(p).Count > 0);

    static List<(ObjectInstance Block, FeatureEdit[] Falls)> FallenBlocks(TestWorlds.Placed p)
    {
        var falls = p.Edits.Where(e => e.Shape == FeatureEdit.Scar).ToArray();
        float span = p.Field.ChunkMeters;
        var fallen = new List<(ObjectInstance, FeatureEdit[])>();
        foreach (var (cx, cz) in falls.Select(e => ((int)(e.Ax / span), (int)(e.Az / span))).Distinct())
            foreach (var o in p.Field.Chunk(cx, cz))
                if (p.Field.IsEdgeScree(o) && falls.Any(s => Math.Abs(s.Ax - o.X) < 40 && Math.Abs(s.Az - o.Z) < 40)) fallen.Add((o, falls));
        return fallen;
    }

    void PlacedFallsMeshTheSameOnEveryPath()
    {
        var p = Walls;
        var at = p.Edits.Where(e => e.Shape == FeatureEdit.Scar).OrderByDescending(e => e.W).First();
        for (int level = 0; level < 3; level++)
        {
            float s = NearField.NodeStep(level), size = NearField.NodeSize(level), x0 = (float)Math.Floor(at.Ax / size) * size, z0 = (float)Math.Floor(at.Az / size) * size;
            var list = new EditArray { Items = p.Edits.Where(e => e.MeshedIn(s, x0 - 2 * s, z0 - 2 * s, x0 + size + 2 * s, z0 + size + 2 * s)).Select(e => e.AtStep(s)).ToArray() };
            Assert.Contains(list.Items, e => e.Shape == FeatureEdit.Scar);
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
        foreach (var (o, falls) in fallen)
            Assert.True(new[] { 0, 0.2f, 0.4f }.Max(up => Features.Edit(new EditArray { Items = falls }, p.Detail.Sample(o.X, o.Z) - o.Y - up * o.Size, o.X, o.Y + up * o.Size, o.Z)) > -2, $"block at {o.X:F1},{o.Z:F1} hangs in the air at {o.Y:F1}");
        foreach (var (o, _) in fallen)
        {
            var lifted = o;
            lifted.Y += o.Size;
            Assert.Null(p.Field.RestFault(o));
            Assert.NotNull(p.Field.RestFault(lifted));
        }
        Assert.True(fallen.Count > 0, "no fallen blocks at the foot");
    }

    void NoPlacedFallClosesAPocket()
    {
        var p = Walls;
        var errors = new List<string>();
        WorldChecks.CheckPockets(p.W, p.Detail, new EditGrid(p.Edits, p.W.Config.Size * p.W.Config.CellMeters), errors);
        Assert.Empty(errors);
    }

    [Fact]
    [Trait("Area", "Caves")]
    public void FallsKeepTheOverhangsACaveWasCheckedWith()
    {
        var p = Walls;
        var bare = p.Edits.Where(e => e.Shape != FeatureEdit.Scar).ToList();
        var first = new List<FeatureEdit>(bare);
        RockFalls.Place(p.W, p.Detail, RockMass.Of(p.W), first);
        static bool Meet(FeatureEdit a, FeatureEdit b) => a.MinX < b.MaxX && a.MaxX > b.MinX && a.MinY < b.MaxY && a.MaxY > b.MinY && a.MinZ < b.MaxZ && a.MaxZ > b.MinZ;
        var falls = first.Where(e => e.Shape == FeatureEdit.Scar).ToList();
        FeatureEdit Hang(FeatureEdit s) => new() { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Overhang, R = 4, Ax = 0.5f * (s.Ax + s.Bx), Ay = 0.5f * (s.MinY + s.MaxY), Az = 0.5f * (s.Az + s.Bz), Bx = 0.5f * (s.Ax + s.Bx), By = s.MinY - 40, Bz = 0.5f * (s.Az + s.Bz) };
        FeatureEdit Cave(FeatureEdit h) => new() { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Cave, R = 3, Ax = h.Bx, Ay = h.By, Az = h.Bz, Bx = h.Bx + 10, By = h.By, Bz = h.Bz };
        var s = falls.First(s => !falls.Exists(o => Meet(Cave(Hang(s)), o)));
        var hang = Hang(s);
        var cave = Cave(hang);
        Assert.True(Meet(hang, s) && Meet(hang, cave));
        var open = new List<FeatureEdit>(bare) { hang };
        RockFalls.Place(p.W, p.Detail, RockMass.Of(p.W), open);
        Assert.Contains(open, e => e.Shape == FeatureEdit.Scar && e.Ax == s.Ax && e.Az == s.Az);
        Assert.DoesNotContain(open, e => e.Shape == FeatureEdit.Overhang && e.Ax == hang.Ax && e.Az == hang.Az);
        var held = new List<FeatureEdit>(bare) { hang, cave };
        RockFalls.Place(p.W, p.Detail, RockMass.Of(p.W), held);
        Assert.Contains(held, e => e.Shape == FeatureEdit.Overhang && e.Ax == hang.Ax && e.Az == hang.Az);
    }
}
