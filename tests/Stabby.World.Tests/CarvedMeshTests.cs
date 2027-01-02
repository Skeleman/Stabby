using System.Diagnostics;
using System.Numerics;
using Stabby.World;
using Xunit.Abstractions;

namespace Stabby.World.Tests;

[Trait("Area", "Mesh")]
[Trait("Area", "Caves")]
[Trait("Area", "Rock")]
public class CarvedMeshTests
{
    static TestWorlds.Placed Maze => Mini.HotCaves.With("a labyrinth with a cave room", p => p.Graphs.Any(g => g.Class == "labyrinth") && p.Edits.Any(e => e.Shape == FeatureEdit.CaveRoom && e.Kind == FeatureEdit.Carve));

    readonly ITestOutputHelper output;

    public CarvedMeshTests(ITestOutputHelper output) => this.output = output;

    [Fact]
    public void SkipPathMatchesFullPathInLabyrinthChunks()
    {
        var p = Maze;
        var detail = p.Detail;
        var placed = p.Edits;
        var maze = Array.Find(p.Graphs, g => g.Class == "labyrinth")!;
        float sm = NearField.NodeStep(0), size = NearField.NodeSize(0);
        var cols = new DetailColumns { Detail = detail, StepM = sm };
        var seen = new HashSet<(float, float)>();
        double fast = 0, full = 0;
        foreach (var node in maze.Nodes)
        {
            float x0 = (float)Math.Floor(node.X / size) * size, z0 = (float)Math.Floor(node.Z / size) * size;
            if (!seen.Add((x0, z0)) || seen.Count > 2) continue;
            var list = new EditArray { Items = placed.Where(e => e.MeshedIn(sm, x0, z0, x0 + size, z0 + size)).Select(e => e.AtStep(sm)).ToArray() };
            Assert.Contains(list.Items, e => e.Kind == FeatureEdit.Carve);
            var c = new NetsChunk { X0 = (int)(x0 / sm), Z0 = (int)(z0 / sm), Cells = NearField.NodeQuads, StepM = sm };
            var warm = new NetsBuffers();
            SurfaceNets.Edited(cols, list, new NetsChunk { X0 = c.X0, Z0 = c.Z0, Cells = 2, StepM = sm }, ref warm);
            var clock = Stopwatch.StartNew();
            var a = new NetsBuffers();
            SurfaceNets.Edited(cols, list, c, ref a);
            fast += clock.Elapsed.TotalMilliseconds;
            clock.Restart();
            var b = new NetsBuffers();
            SurfaceNets.Edited(cols, list, c, ref b, false);
            full += clock.Elapsed.TotalMilliseconds;
            Assert.True(a.SameAs(b), $"chunk {x0},{z0} differs from the full path");
        }
        int n = Math.Min(seen.Count, 2);
        output.WriteLine($"{n} labyrinth chunks, skip path {fast / n:F0} ms, full path {full / n:F0} ms per chunk");
    }

    struct RowSink : INetsSink
    {
        public int[] Ints;
        public float[] Floats, Verts, Nodes;
        public List<int> Tris;
        public int Cursor;

        public void Begin(int ints, int floats)
        {
            Ints = new int[ints];
            Floats = new float[floats];
        }

        public int GetInt(int k) => Ints[k];
        public void SetInt(int k, int v) => Ints[k] = v;
        public float GetFloat(int k) => Floats[k];
        public void SetFloat(int k, float v) => Floats[k] = v;
        public void BeginNodes(int count) => Nodes = new float[count];
        public float GetNode(int k) => Nodes[k];
        public void SetNode(int k, float v) => Nodes[k] = v;

        public int AddVertex(float x, float y, float z, float nx, float ny, float nz)
        {
            int a = 6 * Cursor;
            Verts[a] = x; Verts[a + 1] = y; Verts[a + 2] = z; Verts[a + 3] = nx; Verts[a + 4] = ny; Verts[a + 5] = nz;
            return Cursor++;
        }

        public void AddTriangle(int a, int b, int c)
        {
            Tris.Add(a); Tris.Add(b); Tris.Add(c);
        }
    }

    [Fact]
    public void RowSlabsMatchOneSequentialPassInLabyrinthChunks()
    {
        var world = Maze;
        var detail = world.Detail;
        var placed = world.Edits;
        var maze = Array.Find(world.Graphs, g => g.Class == "labyrinth")!;
        float sm = 0.5f * NearField.NodeStep(0), size = NearField.NodeSize(0);
        var cols = new DetailColumns { Detail = detail, StepM = sm };
        var node = maze.Nodes.First(n => !n.Entrance);
        float half = 0.5f * size, x0 = (float)Math.Floor(node.X / half) * half, z0 = (float)Math.Floor(node.Z / half) * half;
        var list = new EditArray { Items = placed.Where(e => e.MeshedIn(sm, x0, z0, x0 + half, z0 + half)).Select(e => e.AtStep(sm)).ToArray() };
        var c = new NetsChunk { X0 = (int)(x0 / sm), Z0 = (int)(z0 / sm), Cells = NearField.NodeQuads, StepM = sm };
        var one = new NetsBuffers();
        SurfaceNets.Edited(cols, list, c, ref one);
        var lay = new RowSink();
        int count = SurfaceNets.Layout(cols, list, c, ref lay);
        lay.Verts = new float[6 * count];
        int rows = c.Cells + 1, slab = 7;
        var parts = new List<int>[(rows + slab - 1) / slab];
        for (int p = parts.Length - 1; p >= 0; p--)
        {
            int k0 = p * slab, k1 = Math.Min(rows, k0 + slab);
            var rs = new RowSink { Ints = lay.Ints, Floats = lay.Floats, Nodes = lay.Nodes, Verts = lay.Verts, Tris = new List<int>(), Cursor = lay.Ints[3 * k0 * rows + 2] };
            SurfaceNets.Vertices(cols, list, c, ref rs, true, k0, k1);
            Assert.Equal(k1 < rows ? lay.Ints[3 * k1 * rows + 2] : count, rs.Cursor);
            SurfaceNets.Quads(list, c, ref rs, true, k0, k1);
            parts[p] = rs.Tris;
        }
        var tris = parts.SelectMany(t => t).ToList();
        Assert.Equal(one.Verts.Count, lay.Verts.Length);
        for (int q = 0; q < lay.Verts.Length; q++)
            Assert.True(BitConverter.SingleToInt32Bits(one.Verts[q]) == BitConverter.SingleToInt32Bits(lay.Verts[q]), $"vertex float {q} differs");
        Assert.Equal(one.Tris, tris);
        Assert.Contains(list.Items, e => e.Kind == FeatureEdit.Carve);
        output.WriteLine($"{count} vertices, {tris.Count / 3} triangles in {parts.Length} slabs match one pass");
    }

    struct FaceMesh : ISimplifyMesh
    {
        public List<float> V, Far;
        public List<int> T;
        public int[] I;
        public float[] F;

        public int VertexCount => V.Count / 6;
        public int Shapes => Far == null ? 1 : 2;
        public int CornerCount => T.Count;
        float At(int k) => k < V.Count ? V[k] : Far[k - V.Count];
        public float X(int v) => At(6 * v);
        public float Y(int v) => At(6 * v + 1);
        public float Z(int v) => At(6 * v + 2);
        public float NX(int v) => At(6 * v + 3);
        public float NY(int v) => At(6 * v + 4);
        public float NZ(int v) => At(6 * v + 5);
        public int Corner(int k) => T[k];
        public void SetCorner(int k, int v) => T[k] = v;
        public void Truncate(int corners) => T.RemoveRange(corners, T.Count - corners);
        public void Begin(int ints, int floats) { I = new int[ints]; F = new float[floats]; }
        public int GetInt(int k) => I[k];
        public void SetInt(int k, int v) => I[k] = v;
        public float GetFloat(int k) => F[k];
        public void SetFloat(int k, float v) => F[k] = v;
    }

    static Dictionary<(int, int), int> EdgeUses(List<int> tris)
    {
        var uses = new Dictionary<(int, int), int>();
        for (int t = 0; t < tris.Count; t += 3)
            for (int q = 0; q < 3; q++)
            {
                int a = tris[t + q], b = tris[t + (q + 1) % 3];
                var key = (Math.Min(a, b), Math.Max(a, b));
                uses[key] = uses.GetValueOrDefault(key) + 1;
            }
        return uses;
    }

    [Fact]
    public void FaceSimplifyKeepsOutlineAndClosure()
    {
        var p = Maze;
        var maze = Array.Find(p.Graphs, g => g.Class == "labyrinth")!;
        float sm = NearField.NodeStep(0), size = NearField.NodeSize(0);
        var node = maze.Nodes[0];
        float x0 = (float)Math.Floor(node.X / size) * size, z0 = (float)Math.Floor(node.Z / size) * size;
        var list = new EditArray { Items = p.Edits.Where(e => e.MeshedIn(sm, x0, z0, x0 + size, z0 + size)).Select(e => e.AtStep(sm)).ToArray() };
        var c = new NetsChunk { X0 = (int)(x0 / sm), Z0 = (int)(z0 / sm), Cells = NearField.NodeQuads, StepM = sm };
        var a = new NetsBuffers();
        SurfaceNets.Edited(new DetailColumns { Detail = p.Detail, StepM = sm }, list, c, ref a);
        var uses = EdgeUses(a.Tris); var open = uses.Where(u => u.Value == 1).Select(u => u.Key).ToHashSet(); int bad = uses.Count(u => u.Value > 2);
        int before = a.Tris.Count / 3;
        var mesh = new FaceMesh { V = a.Verts, T = a.Tris };
        Simplify.Faces(ref mesh, Simplify.FaceToleranceM * sm, x0 + 2 * sm, z0 + 2 * sm, x0 + size - sm, z0 + size - sm);
        var after = EdgeUses(a.Tris);
        Assert.True(a.Tris.Count / 3 < before, "no triangles removed");
        Assert.True(after.Count(u => u.Value > 2) <= bad, $"non-manifold edges {after.Count(u => u.Value > 2)} > {bad}");
        Assert.Equal(open, after.Where(u => u.Value == 1).Select(u => u.Key).ToHashSet());
        output.WriteLine($"{before} -> {a.Tris.Count / 3} triangles, {open.Count} open edges kept, {bad} non-manifold before");
    }

    static float TurnedArea(List<float> v, List<int> t, float dot)
    {
        float area = 0f;
        for (int k = 0; k < t.Count; k += 3)
        {
            Vector3 P(int c) => new(v[6 * c], v[6 * c + 1], v[6 * c + 2]);
            Vector3 N(int c) => new(v[6 * c + 3], v[6 * c + 4], v[6 * c + 5]);
            var face = Vector3.Cross(P(t[k + 1]) - P(t[k]), P(t[k + 2]) - P(t[k]));
            var rock = N(t[k]) + N(t[k + 1]) + N(t[k + 2]);
            if (Vector3.Dot(face, rock) < dot * face.Length() * rock.Length()) area += 0.5f * face.Length();
        }
        return area;
    }

    [Fact]
    public void FaceSimplifyLeavesNoBladesOnOverhangs()
    {
        var p = Mini.DryHills.With("an overhang", q => q.Edits.Any(e => e.Shape == FeatureEdit.Overhang && e.Kind == FeatureEdit.Carve));
        float s = NearField.NodeStep(0), size = NearField.NodeSize(0);
        int tiles = 0;
        float blind = 0f;
        foreach (var (tx, tz) in p.Edits.Where(e => e.Kind == FeatureEdit.Carve && e.Shape == FeatureEdit.Overhang).Select(e => ((int)(e.Ax / size), (int)(e.Az / size))).Distinct().Take(6))
        {
            float x0 = tx * size, z0 = tz * size;
            EditArray Near(float step) => new() { Items = p.Edits.Where(e => e.MeshedIn(step, x0, z0, x0 + size, z0 + size)).Select(e => e.AtStep(step)).ToArray() };
            var a = new NetsBuffers();
            var c = new NetsChunk { X0 = (int)(x0 / s), Z0 = (int)(z0 / s), Cells = NearField.NodeQuads, StepM = s };
            SurfaceNets.Edited(new DetailColumns { Detail = p.Detail, StepM = s }, Near(s), c, ref a);
            List<int> whole = a.Tris, own = Thinned(null);
            float before = TurnedArea(a.Verts, whole, 0.5f), after = TurnedArea(a.Verts, own, 0.5f);
            output.WriteLine($"tile {tx},{tz}: {whole.Count / 3} -> {own.Count / 3} triangles, edge-on area {before:F1} -> {after:F1} m2");
            Assert.True(own.Count < whole.Count, $"tile {tx},{tz}: no triangles removed");
            Assert.True(after <= before, $"tile {tx},{tz}: simplifying grew edge-on area {before:F1} -> {after:F1} m2");
            if (tiles < 2)
            {
                var far = CoarserShape(a, c, new DetailColumns { Detail = p.Detail, StepM = 2 * s }, Near(2 * s));
                var both = Thinned(far);
                float bothAfter = TurnedArea(a.Verts, both, 0.5f), farOwn = TurnedArea(far, own, 0.9f), farBefore = TurnedArea(far, whole, 0.9f), farAfter = TurnedArea(far, both, 0.9f);
                output.WriteLine($"  with the coarser shape {both.Count / 3} triangles, edge-on area {bothAfter:F1} m2, turned in the coarser shape {farBefore:F1} -> {farAfter:F1} m2 ({farOwn:F1} when it is ignored)");
                Assert.True(both.Count < whole.Count, $"tile {tx},{tz}: no triangles removed with the coarser shape");
                Assert.True(bothAfter <= before, $"tile {tx},{tz}: simplifying with the coarser shape grew edge-on area {before:F1} -> {bothAfter:F1} m2");
                Assert.True(farAfter <= farBefore + 0.01f, $"tile {tx},{tz}: simplifying turned faces of the coarser shape {farBefore:F1} -> {farAfter:F1} m2");
                blind += farOwn - farAfter;
            }
            tiles++;

            List<int> Thinned(List<float>? shape)
            {
                var mesh = new FaceMesh { V = a.Verts, Far = shape!, T = [.. whole] };
                Simplify.Faces(ref mesh, Simplify.FaceToleranceM * s, x0 + 2 * s, z0 + 2 * s, x0 + size - s, z0 + size - s);
                return mesh.T;
            }
        }
        Assert.True(tiles > 0, "no overhang tiles");
        Assert.True(blind > 0f, "the coarser shape survives without being asked for");
    }

    static List<float> CoarserShape(NetsBuffers a, NetsChunk c, DetailColumns coarse, EditArray near)
    {
        var far = new List<float>(a.Verts);
        var steep = new HashSet<int>();
        for (int k = 0; k < a.Tris.Count; k += 3)
            if (Enumerable.Range(k, 3).Any(q => a.Verts[6 * a.Tris[q] + 4] <= Simplify.GroundNy)) steep.UnionWith(a.Tris.GetRange(k, 3));
        int w = c.Cells + 1;
        for (int col = 0; col < w * w; col++)
            for (int j = a.ColumnStart(col), v = a.ColumnBase(col); j < a.ColumnEnd(col); j++, v++)
                if (steep.Contains(v) && LodStitch.Target(coarse, near, 2 * c.StepM, c.X0, c.Z0, col % w, j, col / w, a.Verts[6 * v + 1], out var t))
                    (far[6 * v], far[6 * v + 1], far[6 * v + 2], far[6 * v + 3], far[6 * v + 4], far[6 * v + 5]) = (t.X, t.Y, t.Z, t.NX, t.NY, t.NZ);
        return far;
    }

    static List<int> SimplifiedFace(float ox, float oz)
    {
        const int n = 32;
        var mesh = new FaceMesh { V = new List<float>(), T = new List<int>() };
        for (int j = 0; j <= n; j++)
            for (int i = 0; i <= n; i++)
            {
                float lean = 0.25f * j + (float)Math.Round(16 * Math.Sin(0.7 * i + 0.4 * j)) / 64f;
                mesh.V.AddRange(new[] { ox + 0.5f * i, 0.5f * j, oz + lean, 0f, 0.3f, -0.95f });
            }
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int a = j * (n + 1) + i, b = a + 1, c = a + n + 1, d = c + 1;
                mesh.T.AddRange(new[] { a, c, b, b, c, d });
            }
        Simplify.Faces(ref mesh, Simplify.FaceToleranceM * 0.5f, ox - 4, oz - 4, ox + 32, oz + 32);
        return mesh.T;
    }

    [Fact]
    public void FaceSimplifyIsTheSameFarFromTheOrigin()
    {
        var near = SimplifiedFace(0, 0);
        Assert.InRange(near.Count / 3, 1, 2 * 32 * 32 - 1);
        Assert.Equal(near, SimplifiedFace(8192, 12288));
    }

    [Fact]
    public void TileBordersMeetOnTheSurfaceWhereAFaceMissesTheBorderPlane()
    {
        var world = Maze;
        var maze = Array.Find(world.Graphs, g => g.Class == "labyrinth")!;
        float tile = NearField.FineTileSize, s = 0.5f * NearField.NodeStep(0);
        int m = (int)(tile / s), shared = 0, kept = 0, off = 0;
        float worst = 0f;
        var cols = new DetailColumns { Detail = world.Detail, StepM = s };
        foreach (var (tx, tz) in maze.Nodes.Select(n => ((int)Math.Floor(n.X / tile), (int)Math.Floor(n.Z / tile))).Distinct().Take(12))
        {
            var (a, la) = Tile(tx, tz);
            var (b, _) = Tile(tx + 1, tz);
            float x1 = (tx + 1) * tile;
            for (int k = 1; k < m; k++)
            {
                int ca = k * (m + 1) + m, cb = k * (m + 1);
                for (int j = Math.Max(a.ColumnStart(ca), b.ColumnStart(cb)); j < Math.Min(a.ColumnEnd(ca), b.ColumnEnd(cb)); j++)
                {
                    int ck = tz * m - 1 + k;
                    if (!SurfaceNets.CrossingVertex(cols, la, s, (tx + 1) * m - 1, j, ck, out _, out _, out _, out _, out _, out _)) continue;
                    var p = At(a, a.ColumnBase(ca) + j - a.ColumnStart(ca));
                    var q = At(b, b.ColumnBase(cb) + j - b.ColumnStart(cb));
                    Assert.Equal(p, q);
                    shared++;
                    if (p.X == x1) continue;
                    kept++;
                    Assert.InRange(p.X, x1 - s, x1);
                    float gap = Math.Abs(SurfaceNets.FieldAt(cols, la, s, p.X, p.Y, p.Z));
                    worst = Math.Max(worst, gap);
                    if (gap > WorldChecks.BorderGapSteps * s) off++;
                }
            }
        }
        output.WriteLine($"{shared} shared border vertices, {kept} kept inside the border cell, {off} off the surface, worst {worst:F2} m");
        Assert.True(kept > 0);
        Assert.True(off <= WorldChecks.BorderGapShare * kept, $"{off} of {kept} border vertices off the surface, worst {worst:F2} m");

        (NetsBuffers, EditArray) Tile(int tx, int tz)
        {
            float x0 = tx * tile, z0 = tz * tile;
            var list = new EditArray { Items = world.Edits.Where(e => e.MeshedIn(s, x0, z0, x0 + tile, z0 + tile)).Select(e => e.AtStep(s)).ToArray() };
            var f = new NetsBuffers();
            SurfaceNets.Edited(cols, list, new NetsChunk { X0 = tx * m, Z0 = tz * m, Cells = m, StepM = s }, ref f);
            return (f, list);
        }

        (float X, float Y, float Z) At(NetsBuffers f, int v) => (f.Verts[6 * v], f.Verts[6 * v + 1], f.Verts[6 * v + 2]);
    }

    [Fact]
    public void SteepTileBordersStaySmoothWhateverTheEditCount()
    {
        var world = Maze;
        float worldM = world.W.Config.Size * world.W.Config.CellMeters;
        var grid = new EditGrid(world.Edits, worldM);
        var picks = WorldChecks.SteepBorders(world.Detail, grid, WorldChecks.BorderTiles);
        Assert.Equal(WorldChecks.BorderTiles, picks.Count);
        var boulder = Array.Find(world.Edits, e => e.Shape == FeatureEdit.Boulder && !e.Fine);
        var more = world.Edits.Concat(Enumerable.Repeat(boulder, 1000)).ToArray();
        Assert.Equal(picks, WorldChecks.SteepBorders(world.Detail, new EditGrid(more, worldM), WorldChecks.BorderTiles));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(12)]
    [InlineData(40)]
    public void EditsPickedPerCellMatchTheWholeList(int copies)
    {
        var edits = Maze.Edits;
        var picks = new List<FeatureEdit>();
        foreach (var kind in edits.GroupBy(e => (e.Kind, e.Shape)))
        {
            var at = kind.First();
            picks.AddRange(edits.Where(e => e.MaxX >= at.MinX && e.MinX <= at.MaxX && e.MaxZ >= at.MinZ && e.MinZ <= at.MaxZ).Take(6));
        }
        var rng = new Rng(Rng.Mix(Maze.Seed));
        int culled = 0, changed = 0;
        Span<int> pick = stackalloc int[EditRow.Most];
        Span<float> minX = stackalloc float[EditRow.Most], maxX = stackalloc float[EditRow.Most];
        var row = new EditRow { Pick = pick, MinX = minX, MaxX = maxX };
        Span<NearEdit> held = stackalloc NearEdit[Features.NearMost];
        Span<EditAt> reach = stackalloc EditAt[Features.NearMost];
        int pads = 0, picked = 0, kept = 0, asked = 0;
        foreach (var at in picks)
        {
            var all = new EditArray { Items = picks.Concat(Enumerable.Repeat(at, copies)).Concat(PadsOver(at)).ToArray() };
            for (int n = 0; n < 40; n++)
            {
                float x = at.MinX - 2 + rng.NextFloat() * (at.MaxX - at.MinX + 4), z = at.MinZ - 2 + rng.NextFloat() * (at.MaxZ - at.MinZ + 4);
                float y = at.Ay + (2 * rng.NextFloat() - 1) * 2 * at.R, d = (2 * rng.NextFloat() - 1) * 3;
                row.Fill(all, z - 1, z + 1, true);
                var near = new CellEdits<EditArray>(all, row, x - 1, x + 1);
                var box = new CellEdits<EditArray>(all, x - 1, z - 1, x + 1, z + 1);
                Assert.Equal(box.Count, near.Count);
                foreach (bool smooth in new[] { false, true })
                {
                    float want = Features.Edit(all, d, x, y, z, smooth);
                    Assert.Equal(want, Features.Edit(near, d, x, y, z, smooth));
                    if (want != d) changed++;
                }
                int count = Features.Gather(all, x - 0.5f, x + 0.5f, y - 1, y + 1, z - 0.5f, z + 0.5f, held), column = Features.Reach(all, held, count, x, z, y - 1, y + 1, reach);
                if (count >= 0) picked++;
                for (int q = 0; q < count; q++) if (held[q].Sort == NearEdit.Twin) pads++;
                for (float up = -1; up <= 1; up += 0.25f)
                {
                    float want = Features.Edit(all, d, x, y + up, z, true);
                    Assert.Equal(want, Features.Edit(all, held, count, d, x, y + up, z));
                    Assert.Equal(want, Features.Edit(all, held, reach, column, d, x, y + up, z));
                    var ask = new EditEffect { X = float.NaN };
                    var stand = ask;
                    Features.Edit(all, held, count, d, x, y + up, z, ref ask);
                    Features.Edit(all, held, reach, column, d, x, y + up, z, ref stand);
                    Assert.False(ask.Knows(d, x, y + up + 0.01f, z));
                    foreach (float other in new[] { d, d + 0.001f, d + 2, d - 1 })
                    {
                        asked++;
                        if (ask.Knows(other, x, y + up, z)) { kept++; Assert.Equal(Features.Edit(all, other, x, y + up, z, true), ask.On(other)); }
                        if (stand.Knows(other, x, y + up, z)) Assert.Equal(Features.Edit(all, other, x, y + up, z, true), stand.On(other));
                    }
                }
                foreach (var e in picks)
                {
                    if (!e.Beyond(x, z, d)) continue;
                    culled++;
                    Assert.True(e.R - e.BoulderDistance(x, y, z) <= d);
                    if (e.Reach(x, y, z, out float dist, out _)) Assert.True(e.R - dist <= d);
                }
            }
        }
        output.WriteLine($"{picks.Count} edits, {culled} bounds skipped, {changed} values changed by an edit, {picked} lists picked, {pads} pads checked once for both halves, {kept} of {asked} answers kept for another height of the ground");
        Assert.True(culled > 100 && changed > 100 && picked > 100 && pads > 100 && kept > 1000);
    }

    static IEnumerable<FeatureEdit> PadsOver(FeatureEdit at)
    {
        float x = 0.5f * (at.MinX + at.MaxX), z = 0.5f * (at.MinZ + at.MaxZ), half = 0.2f * (at.MaxX - at.MinX), wide = 0.2f * (at.MaxZ - at.MinZ);
        for (int n = 0; n < 4; n++)
        {
            float mx = x + (n - 1.5f) * half, tilt = n % 2;
            var pad = new FeatureEdit
            {
                Kind = FeatureEdit.Carve, Shape = FeatureEdit.Pad, R = 0.5f, T = 2.5f, H = 3f, W = wide, F = n < 2 ? 15 << 4 * n : n == 2 ? 5 : 0,
                Ax = mx - half, Az = z - tilt, Bx = mx + half, Bz = z + tilt, Ay = at.Ay - 0.3f * n, By = at.Ay - 0.3f * n + tilt,
            };
            yield return pad;
            pad.Kind = FeatureEdit.Add;
            yield return pad;
        }
    }

    [Fact]
    public void CaveRockHasNoJumpBetweenItsBeds()
    {
        MergedChecks.Step("LedgesFadeAcrossTheWholeCellBesideOneHugeSlip", LedgesFadeAcrossTheWholeCellBesideOneHugeSlip);
        MergedChecks.Step("LedgeLayeringBlendsAcrossAContact", LedgeLayeringBlendsAcrossAContact);
        MergedChecks.Step("SteepOutcropsFlattenWithoutAKink", SteepOutcropsFlattenWithoutAKink);
        var room = Maze.Edits.First(e => e.Shape == FeatureEdit.CaveRoom && e.Kind == FeatureEdit.Carve);
        const float step = 0.01f;
        float worst = 0f;
        for (int a = 0; a < 16; a++)
        {
            float angle = a * MathF.PI / 8, x = room.Ax + room.HoleR * MathF.Cos(angle), z = room.Az + room.HoleR * MathF.Sin(angle), was = float.NaN;
            for (float y = -0.4f * room.HoleR; y < 0.6f * room.HoleR; y += step)
            {
                float now = room.Reach(x, room.Ay + y, z, out float d) ? d : float.NaN;
                if (Math.Abs(now - was) > worst) worst = Math.Abs(now - was);
                was = now;
            }
        }
        output.WriteLine($"room radius {room.HoleR:F1} m, largest change over {step} m is {worst:F3} m");
        Assert.InRange(worst, 0.001f, 8 * step);
    }

    static void LedgesFadeAcrossTheWholeCellBesideOneHugeSlip()
    {
        const int steps = 1000;
        float most = 0, last = NearField.LedgeKeep(0f, 765f, 0f, 8.7f, 0f, 0.3f), first = last;
        for (int k = 1; k <= steps; k++)
        {
            float keep = NearField.LedgeKeep(0f, 765f, 0f, 8.7f, k / (float)steps, 0.3f);
            most = Math.Max(most, Math.Abs(keep - last) * steps);
            last = keep;
        }
        Assert.True(first > 0.99f && last < 0.3f, $"ledge keeps {first} then {last}");
        Assert.True(most < 1.5f, $"the ledge fades at {most} per cell");
    }

    static void SteepOutcropsFlattenWithoutAKink()
    {
        const float step = 0.01f;
        float bend = 0, last = 0;
        for (float g = 2f; g < 8f; g += step)
        {
            float keep = NearField.OutcropKeep(g), slope = (NearField.OutcropKeep(g + step) - keep) / step;
            Assert.True(keep * g <= NearField.OutcropGradMax * 1.0001f, $"an outcrop of grade {g} keeps {keep * g}");
            bend = Math.Max(bend, Math.Abs(slope - last));
            last = slope;
        }
        Assert.Equal(1f, NearField.OutcropKeep(0.8f * NearField.OutcropGradMax));
        Assert.True(bend < 0.03f, $"the limit bends the outcrop by {bend}");
    }

    static void LedgeLayeringBlendsAcrossAContact()
    {
        float[] bands = { 0.2f, 0.2f, 0.9f, 0.9f };
        var cells = new NearArrays(2, 1f, 0, 0, 0, 0, 0, 0, bands, 0f, 0f, 0f, 0f, new float[4], new float[4], new float[4], null, null, null, null, null, null, null, null, null, null, null);
        float most = 0, last = NearField.Layering(cells, 1f);
        for (int k = 1; k <= 2000; k++)
        {
            float now = NearField.Layering(cells, 1f + k * 0.001f);
            most = Math.Max(most, Math.Abs(now - last));
            last = now;
        }
        Assert.True(most < 0.001f, $"layering jumps {most} across a contact");
        Assert.Equal(0.2f, NearField.Layering(cells, 0.7f));
        Assert.Equal(0.9f, NearField.Layering(cells, 3.2f));
    }
}
