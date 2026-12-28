using System.Diagnostics;
using System.Numerics;
using Stabby.Content;
using Stabby.World;
using Xunit.Abstractions;

namespace Stabby.World.Tests;

[Trait("Area", "Mesh")]
public class CameraBoomTests(ITestOutputHelper output)
{
    struct Flat : IGroundHeight
    {
        public float HeightAt(float x, float z) => 10;
    }

    struct OneRock : IColumnTable
    {
        public float CellM => 100;
        public float RegionM => 100;
        public int Across => 1;
        public bool Grid(int region, out RegionGrid g) { g = new RegionGrid { X0 = 0, Z0 = 0, W = 1, H = 1, Max = 3 }; return true; }
        public int Start(int region, int cell) => cell <= 0 ? 0 : 1;
        public ObjectColumn Column(int region, int k) => new ObjectColumn { X = 50, Z = 56, R = 3, Bottom = 10, Top = 20 };
    }

    static readonly EditArray Edits = new EditArray
    {
        Items = new[] { new FeatureEdit { Kind = FeatureEdit.Add, Ax = 40, Ay = 16, Az = 40, Bx = 60, By = 16, Bz = 40, R = 3 } }
    };

    struct OneList : IEditCells<EditArray>
    {
        public EditArray E;
        public EditArray Cell(float x, float z) => E;
    }

    static float Clear<TO>(TO o, EditArray e, float x, float y, float z, float bx, float by, float bz) where TO : struct, IColumnTable
        => CameraBoom.Eye<Flat, OneList, EditArray, TO>(new Flat(), new OneList { E = e }, o, Features.LatticeStepM, x, y, z, bx, by, bz, 14f, 1.5f, 0.6f, 48);

    [Fact]
    public void OpenGroundGivesFullBoom()
        => Assert.Equal(14f, Clear(default(NoColumns), default, 50, 14, 40, 0, 0, 1));

    [Fact]
    public void PlacedObjectPullsBoomIn()
    {
        float b = Clear(new OneRock(), default, 50, 14, 40, 0, 0, 1);
        Assert.InRange(b, 10f, 13.1f);
        var wall = new ObjectColumn { X = 52, Z = 47, R = ObjectColumn.Box(4, 0.3f, 0.8660254f, 0.5f), Bottom = 10, Top = 20 };
        float face = 7f - 2f * 0.57735f - 0.3f / 0.8660254f;
        Assert.InRange(Clear(ColumnRegions.Whole(new List<ObjectColumn> { wall }), default, 50, 14, 40, 0, 0, 1), face - 1.2f, face);
        wall.Sides(out float hx, out float hz, out float c, out float s);
        Assert.True(ObjectColumn.Ahead(5, 0, hx, hz, c, s, out float near));
        Assert.Equal(5 - 0.6f, near, 2);
        Assert.False(ObjectColumn.Ahead(-5, 0, hx, hz, c, s, out _));
        Assert.False(ObjectColumn.Ahead(5, 3, hx, hz, c, s, out _));
        EyeStaysInTheRoom();
        EyeStaysUnderEveryRoof();
        SmallThingsLeaveTheBoomAlone();
        DoorwaysCloseTheBoomOnce();
    }

    static readonly string Root = ContentLoader.FindContentRoot(AppContext.BaseDirectory);
    static readonly ObjectLibrary Objects = ContentLoader.LoadObjects(Root, ContentLoader.LoadBiomes(Root).Select(b => b.Id).ToList());

    struct Tally : IColumnTable
    {
        public ColumnRegions T;
        public int[] Reads;
        public float CellM => T.CellM;
        public float RegionM => T.RegionM;
        public int Across => T.Across;
        public bool Grid(int region, out RegionGrid g) => T.Grid(region, out g);
        public int Start(int region, int cell) => T.Start(region, cell);
        public ObjectColumn Column(int region, int k) { Reads[0]++; return T.Column(region, k); }
    }

    static readonly PartShapes Shapes = PartShapes.Of(Objects);

    static List<ObjectColumn> Columns(params (string id, int variant, float size, float x, float z)[] at)
    {
        var list = new List<ObjectColumn>();
        foreach (var (id, v, size, x, z) in at)
            ObjectField.AddColumns(Objects, Shapes, new ObjectInstance { Def = Objects.Objects.FindIndex(o => o.Id == id), Variant = v, X = x, Y = 10, Z = z, Qw = 1, Size = size }, list);
        return list;
    }

    static Vector3 Back(float yaw, float pitch) => new(-MathF.Cos(pitch) * MathF.Sin(yaw), MathF.Sin(pitch), -MathF.Cos(pitch) * MathF.Cos(yaw));

    static (float was, float now) Booms<TO>(TO cols, Vector3 pivot, Vector3 back) where TO : struct, IColumnTable
    {
        float was = CameraBoom.Eye<Flat, OneList, EditArray, TO>(new Flat(), default, cols, Features.LatticeStepM, pivot.X, pivot.Y, pivot.Z, back.X, back.Y, back.Z, 5.5f, 1.2f, 0.5f, 48);
        return (was, CameraBoom.Inside(cols, pivot.X, pivot.Y, pivot.Z, back.X, back.Y, back.Z, was, 0.5f));
    }

    void EyeStaysInTheRoom()
    {
        foreach (var (id, size, v) in new[] { ("house", 14f, 0), ("house", 14f, 14), ("house", 14f, 42), ("house", 14f, 49), ("house", 14f, 56), ("inn", 19f, 0), ("inn", 19f, 5), ("town-building", 14f, 9), ("town-building", 14f, 18), ("town-building", 14f, 15), ("crypt-dungeon", 16f, 0) })
        {
            var part = Objects.Objects[Objects.Objects.FindIndex(o => o.Id == id)].Parts[0];
            ulong key = ObjectMeshes.Key(id, 0, v);
            var cols = ColumnRegions.Whole(Columns((id, v, size, 0, 0)));
            var layout = Structures.Layout(part.Shape, key);
            var mesh = Structures.Build(part.Shape, key, 0);
            Vector3 World(float x, float y, float z) => new Vector3(0, 10, 0) + size * new Vector3(part.OffsetX + part.ScaleX * x, part.OffsetY + part.ScaleY * y, part.OffsetZ + part.ScaleZ * z);
            var tris = mesh.Indices.Chunk(3).Select(t => (P: t.Select(i => World(mesh.Positions[3 * i], mesh.Positions[3 * i + 1], mesh.Positions[3 * i + 2])).ToArray(), Shell: mesh.Tones[4 * t[0] + 3] < 0)).ToArray();
            Assert.Equal(layout.Inside.Count > 0, tris.Any(t => !t.Shell));
            var rooms = new List<(Vector3 lo, Vector3 hi, Func<Vector3, Vector3> toWorld, Func<Vector3, Vector3> toRoom)>();
            foreach (var r in layout.Rooms)
                rooms.Add((new(r.X0, r.Y0, r.Z0), new(r.X1, r.Y1, r.Z1), p => World(layout.RoomCos * p.X - layout.RoomSin * p.Z, p.Y, layout.RoomSin * p.X + layout.RoomCos * p.Z), p =>
                {
                    float x = ((p.X / size) - part.OffsetX) / part.ScaleX, y = ((p.Y - 10) / size - part.OffsetY) / part.ScaleY, z = ((p.Z / size) - part.OffsetZ) / part.ScaleZ;
                    return new(layout.RoomCos * x + layout.RoomSin * z, y, -layout.RoomSin * x + layout.RoomCos * z);
                }));
            if (id == "crypt-dungeon")
            {
                var vaults = new List<DungeonVault>();
                Structures.DungeonVaults(key, vaults);
                foreach (var d in vaults) rooms.Add((new(d.X0, d.Y0 + Structures.VaultFloor, d.Z0), new(d.X1, d.Y1, d.Z1), p => p + new Vector3(0, 10, 0), p => p - new Vector3(0, 10, 0)));
            }
            int views = 0, was = 0, now = 0, tight = 0, veiled = 0, holes = 0;
            foreach (var (lo, hi, toWorld, toRoom) in rooms)
                for (int g = 0; g < 25; g++)
                {
                    var foot = toWorld(new(lo.X + (hi.X - lo.X) * (g % 5 + 0.5f) / 5, lo.Y, lo.Z + (hi.Z - lo.Z) * (g / 5 + 0.5f) / 5));
                    if (Obstacles.Top(cols, foot.X, foot.Z, Walk.Radius, foot.Y + 0.5f, foot.Y + Walk.Height) > float.NegativeInfinity) continue;
                    var pivot = foot + new Vector3(0, 2, 0);
                    var close = tris.Where(t => Vector3.Distance((t.P[0] + t.P[1] + t.P[2]) / 3, pivot) < 5.5f + Vector3.Distance(t.P[0], (t.P[0] + t.P[1] + t.P[2]) / 3) + Vector3.Distance(t.P[1], t.P[2])).ToArray();
                    var fades = close.Where(t => !t.Shell).ToArray();
                    for (int a = 0; a < 24; a++)
                    {
                        var back = Back(a % 8 * MathF.PI / 4, new[] { -20, 20, 50 }[a / 8] * MathF.PI / 180);
                        var (old, b) = Booms(cols, pivot, back);
                        views++;
                        bool leaf = false;
                        bool stuck = Behind(close, pivot, b, out var why);
                        if (old == b ? stuck : Behind(close, pivot, old, out _)) was++;
                        else if (b < 0.3f && old > 0.9f) tight++;
                        if (stuck)
                        {
                            now++;
                            output.WriteLine($"  {id} {v} foot {foot} yaw {a % 8 * 45} pitch {a / 8} boom {b:F2} {why}");
                        }
                        if (leaf) veiled++;
                        var side = 0.87f * CameraBoom.TubeRadius * Vector3.Normalize(new Vector3(-back.Z, 0, back.X));
                        if (b >= 1 && (Behind(fades, pivot + side, b - 0.34f, out _) || Behind(fades, pivot - side, b - 0.34f, out _))) holes++;

                        bool Behind((Vector3[] P, bool Shell)[] set, Vector3 from, float boom, out string why)
                        {
                            why = "";
                            float at = float.PositiveInfinity;
                            var n = Vector3.Zero;
                            foreach (var (t, _) in set)
                            {
                                Vector3 way = boom * back, e = t[1] - t[0], f = t[2] - t[0], p = Vector3.Cross(way, f), q = Vector3.Cross(from - t[0], e);
                                float det = Vector3.Dot(e, p), u = Vector3.Dot(from - t[0], p) / det, w = Vector3.Dot(way, q) / det, s = Vector3.Dot(f, q) / det;
                                if (!(u >= 0 && w >= 0 && u + w <= 1 && s >= 0 && s <= 1)) continue;
                                var m = Vector3.Normalize(Vector3.Cross(e, f));
                                var h = toRoom(from + s * way);
                                float metre = id == "crypt-dungeon" ? 1 : 1 / size, inset = 0.05f * metre, up = from.Y + s * way.Y - foot.Y;
                                if (up > 0.05f && toWorld(hi).Y - foot.Y - up > 0.25f && h.X > lo.X + inset && h.X < hi.X - inset && h.Z > lo.Z + inset && h.Z < hi.Z - inset) { leaf = true; continue; }
                                if (s < at) { at = s; n = m; }
                            }
                            why = $"hit {from + at * boom * back} normal {n}";
                            return at <= 1;
                        }
                    }
                }
            output.WriteLine($"{id} {v}: {rooms.Count} rooms, {views} views, behind a wall or roof {was} before, {now} now, needlessly on the head {tight}, a leaf or furnishing before the player {veiled}, cleared tube through a wall {holes}");
            Assert.True(was > 0 && 1000 * now < views, $"{id} {v}: the eye is behind a wall or roof in {now} of {views} views");
            Assert.True(20 * tight < views, $"{id} {v}: the eye sits on the head in {tight} of {views} views that had room behind");
            Assert.True(holes == 0, $"{id} {v}: the cleared tube opens a wall in {holes} of {views} views");
        }
    }

    void EyeStaysUnderEveryRoof()
    {
        const int across = 7;
        int rooms = 0, views = 0, raised = 0, bad = 0, onHead = 0, storeys = 0, astray = 0, flights = 0;
        foreach (var def in Objects.Objects)
            for (int v = 0; v < def.Variants; v++)
                for (int k = 0; k < def.Parts.Count; k++)
                {
                    var part = def.Parts[k];
                    if (!ObjectPart.IsStructure(part.Shape)) continue;
                    var layout = Structures.Layout(part.Shape, ObjectMeshes.Key(def.Id, k, v));
                    if (layout.Rooms.Count == 0) continue;
                    float size = 0.5f * (def.Placement.SizeMinM + def.Placement.SizeMaxM), c = layout.RoomCos, s = layout.RoomSin, m = 1 / (size * part.ScaleX), up = 1 / (size * part.ScaleY), edge = Walk.Radius * m;
                    var cols = ColumnRegions.Whole(Columns((def.Id, v, size, 0, 0)));
                    foreach (var r in layout.Rooms)
                    {
                        rooms++;
                        int before = bad;
                        for (int g = 0; g < across * across; g++)
                        {
                            float u = r.X0 + edge + (r.X1 - r.X0 - 2 * edge) * (g % across) / (across - 1), w = r.Z0 + edge + (r.Z1 - r.Z0 - 2 * edge) * (g / across) / (across - 1);
                            var foot = new Vector3(0, 10, 0) + size * new Vector3(part.OffsetX + part.ScaleX * (c * u - s * w), part.OffsetY + part.ScaleY * r.Y0, part.OffsetZ + part.ScaleZ * (s * u + c * w));
                            float floor = foot.Y;
                            Walk.Step(new Flat(), default(EditArray), cols, Features.LatticeStepM, ref foot.X, ref foot.Y, ref foot.Z, 0, 0, Walk.Reach);
                            if (foot.Y < floor - 0.5f) continue;
                            if (foot.Y > floor + 0.3f) raised++;
                            if (foot.Y + Walk.Height > floor + (r.Y1 - r.Y0) / up || Obstacles.Top(cols, foot.X, foot.Z, Walk.Radius, foot.Y + Walk.ObjectStep, foot.Y + Walk.Height) > float.NegativeInfinity) { flights++; continue; }
                            for (int a = 0; a < 16; a++)
                            {
                                var back = Back(a * MathF.PI / 8, new[] { 20, -20, 50 }[(a + g) % 3] * MathF.PI / 180);
                                var pivot = foot + new Vector3(0, CameraBoom.Lift(cols, foot.X, foot.Y, foot.Z, 2, back.Y, 1.2f), 0);
                                float boom = Booms(cols, pivot, back).now;
                                if (boom < 0.6f) onHead++;
                                var eye = pivot + boom * back;
                                float x = (eye.X / size - part.OffsetX) / part.ScaleX, y = ((eye.Y - 10) / size - part.OffsetY) / part.ScaleY, z = (eye.Z / size - part.OffsetZ) / part.ScaleZ;
                                (x, z) = (c * x + s * z, c * z - s * x);
                                views++;
                                if (!layout.Rooms.Any(q => x > q.X0 - 1.5f * edge && x < q.X1 + 1.5f * edge && z > q.Z0 - 1.5f * edge && z < q.Z1 + 1.5f * edge && y > q.Y0 - 0.1f * up && y < q.Y1 + 0.1f * up)) bad++;
                                if (layout.Rooms.Exists(q => q.Floor != r.Floor))
                                {
                                    storeys++;
                                    if (!layout.Rooms.Any(q => q.Floor == r.Floor && y > q.Y0 - 0.1f * up && y < q.Y1 + 0.1f * up)) astray++;
                                }
                            }
                        }
                        if (bad > before) output.WriteLine($"  {def.Id} {v} room at floor {r.Floor}: {bad - before} views from outside the room");
                    }
                }
        output.WriteLine($"{rooms} rooms, {raised} stands on furniture, {views} views, eye above the roof or outside in {bad}, on the head in {onHead}, {flights} stands with the head through a stair opening, on another storey {astray} of {storeys}");
        Assert.True(raised > 100 && 1000 * bad < views, $"the eye leaves the building in {bad} of {views} views from its rooms");
        Assert.True(storeys > 1000 && 1000 * astray < storeys, $"the eye stands on another storey in {astray} of {storeys} views");
    }

    void SmallThingsLeaveTheBoomAlone()
    {
        var street = Columns(("town-building", 9, 14f, 0, 10.5f), ("town-building", 18, 14f, 13, 10.5f), ("town-building", 9, 14f, 0, -10.5f), ("town-building", 18, 14f, 13, -10.5f));
        var trunk = new[] { new ObjectColumn { Z = -0.8f, R = 0.3f, Bottom = 9, Top = 22 } };
        var post = new[] { new ObjectColumn { Z = -0.6f, R = 0.1f, Bottom = 9, Top = 12.6f } };
        var fence = Enumerable.Range(-20, 41).Select(k => new ObjectColumn { X = 0.4f * k, Z = -0.7f, R = 0.25f, Bottom = 9, Top = 12.4f }).ToArray();
        foreach (var (name, things) in new[] { ("open ground", []), ("trunk", trunk), ("post", post), ("fence", fence), ("street", street), ("street and trunk", street.Concat(trunk)), ("street and post", street.Concat(post)), ("room", (IEnumerable<ObjectColumn>)Columns(("house", 14, 14f, 0, 0))) })
        {
            var cols = new Tally { T = ColumnRegions.Whole(things.ToList()), Reads = new int[1] };
            float floor = name == "room" ? 10.55f : 10f;
            int before = 0, added = 0, moved = 0;
            for (int a = 0; a < 24; a++)
            {
                var pivot = new Vector3(0, floor + 2, 0);
                var back = Back(a % 8 * MathF.PI / 4, new[] { -10, 20, 50 }[a / 8] * MathF.PI / 180);
                cols.Reads[0] = 0;
                float was = CameraBoom.Eye<Flat, OneList, EditArray, Tally>(new Flat(), default, cols, Features.LatticeStepM, pivot.X, pivot.Y, pivot.Z, back.X, back.Y, back.Z, 5.5f, 1.2f, 0.5f, 48);
                before += cols.Reads[0];
                cols.Reads[0] = 0;
                CameraBoom.Lift(cols, 0, floor, 0, 2, back.Y, 1.2f);
                float now = CameraBoom.Inside(cols, pivot.X, pivot.Y, pivot.Z, back.X, back.Y, back.Z, was, 0.5f);
                added += cols.Reads[0];
                if (now != was && Math.Abs(was * back.Z) < 4.3f) moved++;
            }
            output.WriteLine($"{name}: column reads a frame {before / 24f:F0}, {added / 24f:F0} more for the room, boom moved in {moved} of 24 views");
            if (name == "open ground") Assert.Equal(0, added);
            if (name != "room") Assert.Equal(0, moved);
        }
    }

    void DoorwaysCloseTheBoomOnce()
    {
        foreach (var (id, size, v) in new[] { ("house", 14f, 0), ("house", 14f, 14), ("inn", 19f, 0) })
        {
            var part = Objects.Objects[Objects.Objects.FindIndex(o => o.Id == id)].Parts[0];
            var layout = Structures.Layout(part.Shape, ObjectMeshes.Key(id, 0, v));
            var cols = ColumnRegions.Whole(Columns((id, v, size, 0, 0)));
            foreach (var lane in layout.Lanes)
            {
                Vector3 At(float x, float z) => new Vector3(0, 12, 0) + size * new Vector3(part.OffsetX + part.ScaleX * x, part.OffsetY + part.ScaleY * lane.Y, part.OffsetZ + part.ScaleZ * z);
                Vector3 a = At(lane.X0, lane.Z0), b = At(lane.X1, lane.Z1);
                var way = Vector3.Normalize(b - a);
                float yaw = MathF.Atan2(way.X, way.Z);
                foreach (float turn in new[] { 0f, 0.5f, 1f })
                {
                    var back = Back(yaw + turn * MathF.PI, 20 * MathF.PI / 180);
                    var line = new List<float>();
                    for (var at = a - 2 * way; Vector3.Dot(b + 1.5f * way - at, way) > 0; at += 0.05f * way) line.Add(Booms(cols, at, back).now);
                    var jumps = line.Zip(line.Skip(1), (p, q) => q - p).Where(d => Math.Abs(d) > 0.5f).ToList();
                    output.WriteLine($"{id} {v} door {lane.X0:F2},{lane.Z0:F2} turn {turn}: jumps " + string.Join(" ", jumps.Select(d => $"{d:F1}")));
                    Assert.DoesNotContain(jumps.SkipWhile(d => d < 0), d => d < 0);
                }
            }
        }
    }

    [Fact]
    public void OverhangPullsBoomIn()
    {
        float b = Clear(default(NoColumns), Edits, 50, 12, 28, 0, 0.3f, 1);
        Assert.InRange(b, 1.5f, 11f);
        Assert.True(b < 14f);
        b = Clear(default(NoColumns), Edits, 50, 16, 36.2f, 0, 0, 1);
        Assert.True(Walk.Solid(new Flat(), Edits, Features.LatticeStepM, 50, 16, 36.2f + b) < 0, $"eye {b} m back is in the rock");
        Assert.Equal(1.5f, Clear(default(NoColumns), Edits, 50, 16, 36.5f, 0, 0, -1));
        var slab = new FeatureEdit { Kind = FeatureEdit.Add, Shape = FeatureEdit.Vault, R = 2, W = 4, H = 2, Ax = 46, Ay = 20, Az = 40, Bx = 54, By = 20, Bz = 40 };
        var block = new EditArray { Items = new[] { slab } };
        b = Clear(default(NoColumns), block, 50, 20, 24, 0, 0, 1);
        Assert.InRange(slab.SlabGap(50, 20, 24 + b) - slab.R, 0.15f, 0.25f);
        b = Clear(default(NoColumns), block, 50, 20, 33.7f, 0, 0, 1);
        Assert.InRange(slab.SlabGap(50, 20, 33.7f + b) - slab.R, 0.15f, 0.2f);
        Assert.Equal(Clear(default(NoColumns), new EditArray { Items = [] }, 50, 20, 33.7f, 0, 0, -1), Clear(default(NoColumns), block, 50, 20, 33.7f, 0, 0, -1));
        EyeStaysInFrontOfTheDrawnRock();
    }

    struct FlatLattice : IColumnField
    {
        public float Height(int i, int k) => 10;
        public float At(float x, float z) => 10;
    }

    void EyeStaysInFrontOfTheDrawnRock()
    {
        const float boom = 5.5f, min = 1.2f, margin = 0.5f, near = 0.1f, up = 0.57735f, side = up * 16 / 9;
        const int samples = 48;
        static FeatureEdit Block(float y, float half, float high) => new() { Kind = FeatureEdit.Add, Shape = FeatureEdit.Vault, R = 2, W = half, H = high, Ax = 64 - half, Bx = 64 + half, Az = 64, Bz = 64, Ay = y, By = y };
        var pillar = new EditArray { Items = Enumerable.Range(0, 15).Select(k => Block(12 + 4 * k, k % 2 == 0 ? 14 : 12.6f, 2.2f)).ToArray() };
        var mesh = new NetsBuffers();
        SurfaceNets.Edited(new FlatLattice(), new EditArray { Items = pillar.Items.Select(e => e.AtStep(1f)).ToArray() }, new NetsChunk { X0 = 32, Z0 = 32, Cells = 64, StepM = 1f }, ref mesh);
        Vector3 At(int k) => new(mesh.Verts[6 * k], mesh.Verts[6 * k + 1], mesh.Verts[6 * k + 2]);
        var tris = mesh.Tris.Chunk(3).Select(t => (A: At(t[0]), B: At(t[1]), C: At(t[2]))).ToArray();
        static bool Crosses((Vector3 A, Vector3 B, Vector3 C)[] tris, Vector3 o, Vector3 way)
        {
            foreach (var (a, b, c) in tris)
            {
                Vector3 e = b - a, f = c - a, p = Vector3.Cross(way, f), q = Vector3.Cross(o - a, e);
                float det = Vector3.Dot(e, p), u = Vector3.Dot(o - a, p) / det, v = Vector3.Dot(way, q) / det, t = Vector3.Dot(f, q) / det;
                if (u >= 0 && v >= 0 && u + v <= 1 && t >= 0 && t <= 1) return true;
            }
            return false;
        }
        int views = 0, sampler = 0, behind = 0, cut = 0;
        for (float y = 38; y < 62; y += 1.7f)
            for (int a = 0; a < 12; a++)
            {
                var outward = new Vector3(MathF.Cos(a * 0.5236f), 0, MathF.Sin(a * 0.5236f));
                var pivot = new Vector3(64, y, 64) + 30 * outward;
                while (Walk.Solid(new Flat(), pillar, Features.LatticeStepM, pivot.X - 0.45f * outward.X, y, pivot.Z - 0.45f * outward.Z) < 0) pivot -= 0.05f * outward;
                var close = tris.Where(t => Vector3.Distance(t.A, pivot) < 9).ToArray();
                if (Crosses(close, pivot, 9 * outward)) continue;
                foreach (float pitch in new[] { 0f, -0.7f, -1.05f, -1.4f })
                    for (int b = 0; b < 8; b++)
                    {
                        float yaw = b * MathF.PI / 4;
                        var back = new Vector3(-MathF.Cos(pitch) * MathF.Sin(yaw), MathF.Sin(pitch), -MathF.Cos(pitch) * MathF.Cos(yaw));
                        var cell = new OneList { E = pillar };
                        float now = CameraBoom.Eye<Flat, OneList, EditArray, NoColumns>(new Flat(), cell, default, Features.LatticeStepM, pivot.X, pivot.Y, pivot.Z, back.X, back.Y, back.Z, boom, min, margin, samples);
                        views++;
                        Vector3 right = Vector3.Normalize(new Vector3(-back.Z, 0, back.X)), rise = Vector3.Cross(-back, right);
                        if (sampler == 0 && Crosses(close, pivot, CameraBoom.Clear<Flat, OneList, EditArray, NoColumns>(new Flat(), cell, default, Features.LatticeStepM, pivot.X, pivot.Y, pivot.Z, back.X, back.Y, back.Z, boom, min, margin, samples) * back)) sampler++;
                        if (Crosses(close, pivot, now * back)) behind++;
                        bool Cut(Vector3 eye)
                        {
                            for (int q = 0; q < 4; q++) if (Crosses(close, eye, near * (((q & 1) * 2 - 1) * side * right + ((q & 2) - 1) * up * rise - back))) return true;
                            return false;
                        }
                        if (!Cut(pivot) && Cut(pivot + now * back)) cut++;
                    }
            }
        output.WriteLine($"{views} views, eye behind the drawn rock {behind}, near clip cut {cut}");
        Assert.True(sampler > 0, "no view tells the drawn rock from the sampler");
        Assert.Equal(0, behind);
        Assert.Equal(0, cut);
    }

    [Fact]
    public void BodyHidesOnlyWhenEyeIsNear()
    {
        const float radius = 0.45f, height = 1.8f, near = 0.16f;
        bool Hides(bool hidden, float x, float y) => CameraBoom.HidesBody(hidden, x, y, 0, radius, height, near);
        Assert.True(Hides(false, 0.1f, 1f));
        Assert.True(Hides(false, 0, 1.9f));
        Assert.False(Hides(false, 0, 2f));
        Assert.False(Hides(false, 0.65f, 1f));
        Assert.True(Hides(true, 0.65f, 1f));
        Assert.False(Hides(true, 0.75f, 1f));
    }

    struct Counted : IGroundHeight
    {
        public DetailGround G;
        public int[] Calls;
        public float HeightAt(float x, float z) { Calls[0]++; return G.HeightAt(x, z); }
    }

    static float PerSampleSlope<TG>(TG g, EditGrid grid, float px, float py, float pz, float bx, float by, float bz, float boom, float min, float margin, int samples) where TG : struct, IGroundHeight
    {
        float Clearance(float x, float y, float z)
        {
            var e = grid.Cell(x, z);
            for (int q = 0; q < e.Count; q++)
            {
                var f = e.At(q);
                if (x >= f.MinX && x <= f.MaxX && z >= f.MinZ && z <= f.MaxZ) return -Walk.Solid(g, e, Features.LatticeStepM, x, y, z) - margin;
            }
            return y - g.HeightAt(x, z) - margin;
        }
        float prevT = 0, prevC = Clearance(px, py, pz);
        float held = prevC <= 0 ? 0f : -1f;
        for (int k = 1; k <= samples; k++)
        {
            float t = boom * k / samples, c = Clearance(px + bx * t, py + by * t, pz + bz * t);
            if (held < 0 && c <= 0) held = prevT + (t - prevT) * prevC / (prevC - c);
            if (held >= min || held >= 0 && c + margin <= CameraBoom.RockNear) return held;
            if (held >= 0 && t >= min) return min;
            prevT = t;
            prevC = c;
        }
        return boom;
    }

    [Fact]
    public void EditedGroundReadsHeightOncePerSample()
    {
        const float boom = 5.5f, min = 1.2f, margin = 0.5f, pitch = 20f * MathF.PI / 180f;
        const int samples = 48;
        static bool Has(TestWorlds.Placed p, int shape) => p.Edits.Any(e => e.Shape == shape);
        var rock = Mini.HotCaves.With("fall and slab edits", p => Has(p, FeatureEdit.Fall) && Has(p, FeatureEdit.Slabs));
        var town = Mini.Steps.With("a pad edit", p => Has(p, FeatureEdit.Pad));
        foreach (var (shape, p) in new[] { (FeatureEdit.Fall, rock), (FeatureEdit.Slabs, rock), (FeatureEdit.Pad, town) })
        {
            var grid = new EditGrid(p.Edits, p.W.Config.Size * p.W.Config.CellMeters);
            var g = new Counted { G = new DetailGround { Detail = p.Detail }, Calls = new int[1] };
            var spots = p.Edits.Where(e => e.Shape == shape).ToArray();
            Assert.NotEmpty(spots);
            int calls = 0, refCalls = 0, n = 0;
            float worst = 0;
            var moved = new List<float>();
            var clock = new Stopwatch();
            var refClock = new Stopwatch();
            for (int i = 0; i < spots.Length; i += Math.Max(1, spots.Length / 24))
            {
                var e = spots[i];
                float x = 0.5f * (e.MinX + e.MaxX), z = 0.5f * (e.MinZ + e.MaxZ), y = g.G.HeightAt(x, z) + 2f;
                for (int a = 0; a < 8; a++)
                {
                    float yaw = a * MathF.PI / 4, bx = -MathF.Cos(pitch) * MathF.Sin(yaw), by = MathF.Sin(pitch), bz = -MathF.Cos(pitch) * MathF.Cos(yaw);
                    g.Calls[0] = 0;
                    refClock.Start();
                    float want = PerSampleSlope(g, grid, x, y, z, bx, by, bz, boom, min, margin, samples);
                    refClock.Stop();
                    refCalls += g.Calls[0];
                    g.Calls[0] = 0;
                    clock.Start();
                    float got = CameraBoom.Clear<Counted, EditGrid, EditIds, NoColumns>(g, grid, default, Features.LatticeStepM, x, y, z, bx, by, bz, boom, min, margin, samples);
                    clock.Stop();
                    Assert.InRange(g.Calls[0], 1, 2 * samples);
                    calls += g.Calls[0];
                    worst = Math.Max(worst, Math.Abs(got - want));
                    moved.Add(Math.Abs(got - want));
                    n++;
                }
            }
            output.WriteLine($"shape {shape}: {n} booms, height reads {refCalls / (float)n:F1} -> {calls / (float)n:F1}, ms {refClock.Elapsed.TotalMilliseconds / n:F3} -> {clock.Elapsed.TotalMilliseconds / n:F3}, worst boom change {worst:F4} m, p95 {moved.Order().ElementAt(moved.Count * 95 / 100):F4} m");
            Assert.True(worst < 2.5f * boom / samples, $"shape {shape} boom moved {worst} m");
            Assert.True(moved.Order().ElementAt(moved.Count * 95 / 100) < 0.01f, $"shape {shape} p95 boom change too large");
        }
    }
}
