using Stabby.Content;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Towns")]
[Trait("Area", "Objects")]
public class StructureTests
{
    static readonly string Root = ContentLoader.FindContentRoot(AppContext.BaseDirectory);
    static readonly List<BiomeDef> Biomes = ContentLoader.LoadBiomes(Root);
    static readonly ObjectLibrary Objects = ContentLoader.LoadObjects(Root, Biomes.Select(b => b.Id).ToList());
    static readonly int[] Shapes = { ObjectPart.Wall, ObjectPart.Cairn, ObjectPart.WallHead };

    [Fact]
    public void StructureMeshesMergePiecesPerTierAndStayInBounds()
    {
        foreach (int shape in Shapes)
            for (int v = 0; v < 4; v++)
            {
                ulong k = ObjectMeshes.Key("structure", 0, v);
                int prev = int.MaxValue;
                for (int lod = 0; lod < Structures.Tiers; lod++)
                {
                    var m = ObjectMeshes.Build(shape, k, lod);
                    Assert.True(m.TriangleCount > 0 && m.TriangleCount < prev, $"shape {shape} lod {lod}: {m.TriangleCount} after {prev}");
                    Assert.Equal(m.Positions.Length, m.Normals.Length);
                    Assert.All(m.Indices, i => Assert.InRange(i, 0, m.VertexCount - 1));
                    for (int p = 0; p < m.Positions.Length; p += 3)
                    {
                        Assert.InRange(m.Positions[p], -0.56f, 0.56f);
                        Assert.InRange(m.Positions[p + 1], -0.05f, 0.75f);
                        Assert.InRange(m.Positions[p + 2], -0.56f, 0.56f);
                    }
                    prev = m.TriangleCount;
                }
                Assert.Equal(ObjectMeshes.Build(shape, k, 0).Positions, ObjectMeshes.Build(shape, k, 0).Positions);
                Assert.NotEqual(ObjectMeshes.Build(shape, k, 0).Positions, ObjectMeshes.Build(shape, ObjectMeshes.Key("structure", 0, v + 8), 0).Positions);
            }
    }

    [Fact]
    public void GroundPartsExtendABuriedSkirtAndMiddleStepsDropSmallPieces()
    {
        var jobs = new List<(ObjectDef Def, int Part, int Variant)>();
        foreach (var def in Objects.Objects)
            for (int pi = 0; pi < def.Parts.Count; pi++)
                for (int v = 0; v < def.Variants; v++) jobs.Add((def, pi, v));
        var faults = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(0, jobs.Count, j =>
        {
            var (def, pi, v) = jobs[j];
            var part = def.Parts[pi];
            ulong k = ObjectMeshes.Key(def.Id, pi, v);
            var m = ObjectMeshes.Build(part, k, 0, false);
            if (ObjectPart.IsStructure(part.Shape))
            {
                var low = new int[m.Positions.Length / 3];
                var ys = new float[low.Length];
                for (int i = 0; i < low.Length; i++) { low[i] = 3 * i; ys[i] = m.Positions[3 * i + 1]; }
                Array.Sort(ys, low);
                foreach (var p in Structures.Layout(part.Shape, k).Pieces)
                {
                    float skirt = Structures.Skirt(p);
                    if (p.Lo > 0 || skirt <= 0) continue;
                    float reach = 0.5f * (p.Sx + p.Sz) + (Math.Abs(p.L) + Math.Abs(p.B) + Math.Abs(p.T)) * p.Sy + 0.02f, floor = p.Y - 0.75f * skirt;
                    bool deep = false;
                    for (int i = 0; i < low.Length && ys[i] <= floor && !deep; i++)
                    {
                        float dx = m.Positions[low[i]] - p.X, dz = m.Positions[low[i] + 2] - p.Z;
                        deep = dx * dx + dz * dz <= reach * reach;
                    }
                    if (!deep) faults.Add($"{def.Id} part {part.Id} variant {v}: ground piece at {p.X:F2},{p.Y:F2},{p.Z:F2} has no skirt");
                }
                var mid = ObjectMeshes.Build(part, k, 1, false);
                if (mid.Indices.Length > Math.Max(0.35f * m.Indices.Length, 3 * 1200)) faults.Add($"{def.Id} part {part.Id} variant {v}: {mid.Indices.Length / 3} middle triangles of {m.Indices.Length / 3} near");
                var (pieces, small) = PiecesUnder(mid, Structures.LeastSize(part.StepPixels));
                if (small > 0) faults.Add($"{def.Id} part {part.Id} variant {v}: {small} of {pieces} middle pieces are under {Structures.LeastPixels} px");
                return;
            }
            float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 1; i < m.Positions.Length; i += 3) { lo = Math.Min(lo, m.Positions[i]); hi = Math.Max(hi, m.Positions[i]); }
            float size = def.Placement.SizeMinM, bottom = (part.OffsetY + lo * part.ScaleY) * size, tall = (hi - lo) * part.ScaleY * size;
            float buried = def.Placement.Sink * size - bottom;
            if (buried >= -0.02f && buried < Math.Min(0.02f, 0.15f * tall) - 1e-4f) faults.Add($"{def.Id} part {part.Id} variant {v} is buried {buried:F3} m of {tall:F3} m");
        });
        Assert.True(faults.IsEmpty, $"{faults.Count} faults " + string.Join(" | ", faults.OrderBy(f => f, StringComparer.Ordinal).Take(40)));
    }

    static (int Pieces, int Small) PiecesUnder(ObjectMesh m, float least)
    {
        var at = new Dictionary<(int, int, int), int>();
        var box = new List<float[]>();
        var root = new List<int>();
        int Root(int i) { while (root[i] != i) i = root[i] = root[root[i]]; return i; }
        for (int t = 0; t < m.Indices.Length; t += 3)
        {
            int first = -1;
            for (int c = 0; c < 3; c++)
            {
                int i = 3 * m.Indices[t + c];
                float x = m.Positions[i], y = m.Positions[i + 1], z = m.Positions[i + 2];
                var cell = ((int)MathF.Round(x * 2e4f), (int)MathF.Round(y * 2e4f), (int)MathF.Round(z * 2e4f));
                if (!at.TryGetValue(cell, out int n)) { at[cell] = n = root.Count; root.Add(n); box.Add(new[] { x, y, z, x, y, z }); }
                n = Root(n);
                if (first < 0) { first = n; continue; }
                if (n == first) continue;
                root[n] = first;
                for (int a = 0; a < 3; a++) { box[first][a] = Math.Min(box[first][a], box[n][a]); box[first][a + 3] = Math.Max(box[first][a + 3], box[n][a + 3]); }
            }
        }
        int pieces = 0, small = 0;
        for (int i = 0; i < root.Count; i++)
        {
            if (root[i] != i) continue;
            var b = box[i];
            pieces++;
            if (MathF.Sqrt((b[3] - b[0]) * (b[3] - b[0]) + (b[4] - b[1]) * (b[4] - b[1]) + (b[5] - b[2]) * (b[5] - b[2])) < least) small++;
        }
        return (pieces, small);
    }

    [Fact]
    public void StructureColumnsCoverThePiecesInsideTheFootprint()
    {
        foreach (int shape in Shapes)
            for (int v = 0; v < 6; v++)
            {
                var l = Structures.Layout(shape, ObjectMeshes.Key("structure", 0, v));
                Assert.NotEmpty(l.Columns);
                Assert.All(l.Columns, c =>
                {
                    Assert.True(Math.Abs(c.X) + c.R <= 0.56f && Math.Abs(c.Z) + c.R <= 0.56f, $"column at {c.X:F2},{c.Z:F2} r {c.R:F2}");
                    Assert.True(c.Top > c.Bottom);
                });
                int at = 0;
                foreach (var b in l.Boxes)
                {
                    float wide = Math.Abs(b.C * b.Hx) + Math.Abs(b.S * b.Hz), deep = Math.Abs(b.S * b.Hx) + Math.Abs(b.C * b.Hz);
                    Assert.True(Math.Abs(b.X) + wide <= 0.56f && Math.Abs(b.Z) + deep <= 0.56f && b.Top > b.Bottom, $"box at {b.X:F2},{b.Z:F2} half {wide:F2},{deep:F2}");
                    Assert.True(b.From >= at && b.To >= b.From && b.To <= l.Columns.Count, $"box stands for {b.From}..{b.To} after {at}");
                    at = b.To;
                }
                Assert.Contains(l.Pieces, p => p.Hi < Structures.Tiers - 1);
                Assert.Contains(l.Pieces, p => p.Lo == 2);
            }
    }

    [Fact]
    public void WallsBlockWalkersThroughSharedColumns()
    {
        int d = Objects.Objects.FindIndex(o => o.Id == "dry-stone-wall");
        var shapes = PartShapes.Of(Objects);
        var o = new ObjectInstance { Def = d, Variant = 0, X = 10, Y = 0, Z = 0, Qy = 0.70710678f, Qw = 0.70710678f, Size = 12 };
        var list = new List<ObjectColumn>();
        ObjectField.AddColumns(Objects, shapes, o, list);
        Assert.True(list.Count > 10);
        Assert.All(list, c => Assert.True(Math.Abs(c.X - 10) < 0.6f * 12 * Structures.WallBase && Math.Abs(c.Z) <= 6.1f, $"{c.X:F2},{c.Z:F2}"));
        Assert.True(list.Max(c => c.Top) > Walk.StepUp);
        var cols = ColumnRegions.Whole(list);
        float x = 6, y = 0, z = 1;
        for (int k = 0; k < 80; k++) Walk.Step(new Flat(), default(NoEdits), cols, 1, ref x, ref y, ref z, 0.1f, 0, 1);
        Assert.True(x < 10 && y < Walk.StepUp, $"walked to {x:F2},{y:F2}");

        List<ObjectColumn> Solids(string id, int variant, float size)
        {
            var parts = new List<ObjectColumn>();
            ObjectField.AddColumns(Objects, shapes, new ObjectInstance { Def = Objects.Objects.FindIndex(q => q.Id == id), Variant = variant, Qw = 1, Size = size }, parts);
            return parts;
        }
        var bad = new List<string>();
        void Stops(string id, int variant, float size, float most, bool platform = false)
        {
            var parts = Solids(id, variant, size);
            var table = ColumnRegions.Whole(parts);
            WorldChecks.FloodBox(parts, out int x0, out int x1, out int z0, out int z1);
            float per = WorldChecks.FloodPerM, high = 0, deck = platform ? Structures.Layout(Objects.Objects.First(q => q.Id == id).Parts[0].Shape, ObjectMeshes.Key(id, 0, variant)).Boxes[0].Top * size : 0;
            int climbs = 0;
            for (int side = 0; side < 4; side++)
            {
                bool alongX = side < 2;
                int from = alongX ? z0 : x0, to = alongX ? z1 : x1, sign = 1 - 2 * (side & 1);
                float start = (alongX ? side == 0 ? x0 : x1 : side == 2 ? z0 : z1) / per, span = (alongX ? x1 - x0 : z1 - z0) / per;
                for (int k = from; k <= to; k++)
                {
                    float wx = alongX ? start : k / per, wy = 0, wz = alongX ? k / per : start;
                    bool up = false;
                    for (float gone = 0; gone < span; gone += 0.15f)
                    {
                        float was = wy;
                        Walk.Step(new Flat(), default(NoEdits), table, 1, ref wx, ref wy, ref wz, alongX ? 0.15f * sign : 0, alongX ? 0 : 0.15f * sign, 1);
                        high = Math.Max(high, wy - was);
                        up |= platform && wy > deck - 0.05f;
                    }
                    if (up) climbs++;
                }
            }
            if (platform && climbs > (Structures.PorchWide + 2 * Walk.Radius + 2 * 0.3f) * per + 0.01f) bad.Add($"{id} {variant}: bodies climb the deck {deck:F2} m up from {climbs} lines {1 / per:F2} m apart, more than the steps are wide");
            if (high > most) bad.Add($"{id} {variant} at size {size:F1} lifts a body {high:F2} m in one step");
        }
        for (int v = 0; v < 3; v++) Stops("market-stall", v, 3, 0.1f);
        for (int v = 0; v < Structures.TownBuildingVariants; v++) Stops("town-building", v, 14, Walk.ObjectStep, v / Structures.Styles == Structures.Granary);
        for (int v = 0; v < Structures.HouseVariants; v++) Stops("house", v, 14, Walk.ObjectStep, Structures.StyleOfHouse(v) is Structures.StyleStilt or Structures.StyleTropical);

        for (int style = 0; style < Structures.Styles; style++)
        {
            var table = ColumnRegions.Whole(Solids("town-landmark", Structures.LandmarkVariant(Structures.MarketHall, style), 14));
            float hx = 0, hy = 0, hz = -12;
            for (int k = 0; k < 300 && hz < 0; k++) Walk.Step(new Flat(), default(NoEdits), table, 1, ref hx, ref hy, ref hz, 0, 0.1f, 1);
            if (!(hz >= 0 && hy > 0.05f)) bad.Add($"hall {style}: a body stands at {hx:F2},{hy:F2},{hz:F2}, not on the plinth");
        }

        var platform = new List<ObjectColumn>();
        for (float px = -2; px <= 2; px += 0.25f)
            for (float pz = 0.05f; pz <= 4; pz += 0.25f) platform.Add(new ObjectColumn { X = px, Z = pz, R = 0.2f, Bottom = 0, Top = 1.5f });
        float bx = 0, by = 0, bz = -1;
        for (int k = 0; k < 20; k++) Walk.Step(new Bank(), default(NoEdits), ColumnRegions.Whole(platform), 1, ref bx, ref by, ref bz, 0, 0.1f, 1);
        if (by > 1.2f) bad.Add($"a bank inside one step lifts a body {by:F2} m onto a deck");

        int railed = 0;
        for (int v = Structures.HouseVariant(Structures.StyleStilt, 0); v < Structures.HouseVariant(Structures.StyleTropical, 0); v++)
        {
            var deck = Structures.Layout(ObjectPart.House, ObjectMeshes.Key("house", 0, v)).Boxes[0];
            var table = ColumnRegions.Whole(Solids("house", v, 14));
            float front = 14 * (deck.Z + deck.Hz), half = 14 * deck.Hx, top = 14 * deck.Top;
            int off = 0, tried = 0;
            for (float from = 0.5f - half; from <= half - 0.5f; from += 0.1f)
            {
                float wx = from, wy = top, wz = front - 0.75f;
                Walk.Step(new Flat(), default(NoEdits), table, 1, ref wx, ref wy, ref wz, 0, 0, 1);
                if (Math.Abs(wy - top) > 0.05f) continue;
                tried++;
                for (int k = 0; k < 6; k++) Walk.Step(new Flat(), default(NoEdits), table, 1, ref wx, ref wy, ref wz, 0, 0.2f, 1);
                if (wz > front) off++;
            }
            railed += tried;
            if (off > 14) bad.Add($"house {v}: {off} of {tried} bodies walk through the railing");
            if (off == 0) bad.Add($"house {v}: the railing leaves no way down");
        }
        Assert.True(railed > 0, "no railed veranda was walked");
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }

    [Fact]
    public void StructureRulesAreValidated()
    {
        var bad = new ObjectLibrary();
        float[] lods = { 10f, 50f };
        bad.Kinds.Add(new ObjectKind { Id = "static", Lods = 3, LodPixels = lods });
        bad.Kinds.Add(new ObjectKind { Id = "structure", Lods = 3, LodPixels = lods });
        bad.Objects.Add(new ObjectDef { Id = "a", Kind = "static", Parts = { new ObjectPart { Shape = ObjectPart.Wall } } });
        bad.Objects.Add(new ObjectDef { Id = "b", Kind = "structure", Parts = { new ObjectPart { Shape = ObjectPart.Rock } } });
        var tilted = new ObjectDef { Id = "c", Kind = "structure", Parts = { new ObjectPart { Shape = ObjectPart.Cairn } } };
        tilted.Placement.AlignToSlope = 0.5f;
        bad.Objects.Add(tilted);
        var chainedCairn = new ObjectDef { Id = "d", Kind = "structure", Parts = { new ObjectPart { Shape = ObjectPart.Cairn } } };
        chainedCairn.Placement.ChainMax = 4;
        bad.Objects.Add(chainedCairn);
        var backwards = new ObjectDef { Id = "e", Kind = "structure", Parts = { new ObjectPart { Shape = ObjectPart.Wall } } };
        backwards.Placement.ChainMin = 6;
        backwards.Placement.ChainMax = 3;
        backwards.Placement.ChainGate = 1.5f;
        bad.Objects.Add(backwards);
        var errors = ObjectLibrary.Validate(bad);
        Assert.Contains(errors, e => e.StartsWith("d: chains belong only", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("e: chainMin/chainMax", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("e: chainCorner and chainGate", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("a: structure shapes", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("b: structure shapes", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("c: structures stand level", StringComparison.Ordinal));
        Assert.True(ObjectPart.IsStone(ObjectPart.Cairn) && !ObjectPart.IsFoliage(ObjectPart.Wall));
    }

    [Fact]
    public void PlacedStructuresSitLevelOnTheirSeats()
    {
        var (w, detail, _, field) = Mini.Main.At(1);
        int seen = 0;
        var walls = new List<ObjectInstance>();
        var heads = new List<ObjectInstance>();
        int across = field.ChunksAcross;
        var chunks = new ObjectInstance[across * across][];
        Parallel.For(0, chunks.Length, c =>
        {
            var list = new List<ObjectInstance>();
            field.SolidInto(c % across, c / across, list);
            chunks[c] = list.ToArray();
        });
        Assert.All(Objects.Objects.Where(d => ObjectField.Seats(d) != null), d => Assert.Contains(d.Parts, p => Objects.PartSolid(d, p)));
        foreach (var chunk in chunks)
            foreach (var o in chunk)
            {
                var seat = field.SeatOf(o.Def, o.Variant);
                if (seat == null) continue;
                seen++;
                if (Objects.Objects[o.Def].Parts[0].Shape == ObjectPart.Wall) walls.Add(o);
                if (Objects.Objects[o.Def].Parts[0].Shape == ObjectPart.WallHead) heads.Add(o);
                Assert.Equal(0f, o.Qx);
                Assert.Equal(0f, o.Qz);
                if (field.IsRingWall(o.Def))
                {
                    Assert.True(field.WallLoose(o) <= 0f, $"town wall at {o.X:F0},{o.Z:F0} has its foot {field.WallLoose(o):F2} m above the ground");
                    continue;
                }
                if (field.IsYardWall(o.Def))
                {
                    Assert.Null(field.YardWallFault(o));
                    continue;
                }
                ObjectField.SeatRange(field.BenchGround, seat, o, out float lo, out float hi);
                if ((field.OnPad(o.Def) || field.IsTownWall(o.Def)) && field.OnPlot(o.X, o.Z, out float top)) lo = hi = top;
                Assert.True(hi - lo <= Structures.SeatM && o.Y <= lo, $"{Objects.Objects[o.Def].Id} at {o.X:F0},{o.Z:F0}: seats {lo:F2}..{hi:F2}, y {o.Y:F2}");
            }
        Assert.True(seen > 20, $"{seen} structures");
        int linked = walls.Count(a => walls.Count(b => a.Id != b.Id && ObjectIds.Chunk(a.Id) == ObjectIds.Chunk(b.Id)
            && (a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z) <= Math.Pow(Structures.WallSpan * Math.Max(a.Size, b.Size), 2)) >= 2);
        Assert.True(linked > 5, $"{linked} of {walls.Count} wall sections sit inside a run of three");
        int ends = 0, capped = 0;
        foreach (var a in walls)
            for (int side = -1; side <= 1; side += 2)
            {
                float ux = 1 - 2 * a.Qy * a.Qy, uz = -2 * a.Qw * a.Qy, reach = 0.5f * Structures.WallSpan * a.Size;
                float ex = a.X + side * ux * reach, ez = a.Z + side * uz * reach, near = 0.15f * a.Size;
                ends++;
                if (heads.Exists(h => (h.X - ex) * (h.X - ex) + (h.Z - ez) * (h.Z - ez) <= near * near)) capped++;
            }
        Assert.True(capped >= 0.9f * ends, $"{capped} of {ends} wall ends carry a wall head");
    }

    struct Flat : IGroundHeight
    {
        public float HeightAt(float x, float z) => 0;
    }

    struct Bank : IGroundHeight
    {
        public float HeightAt(float x, float z) => z < -0.52f ? 0 : 1f;
    }
}
