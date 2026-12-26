using Stabby.Content;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Caves")]
public class DungeonTests
{
    static readonly string Root = ContentLoader.FindContentRoot(AppContext.BaseDirectory);
    static readonly List<BiomeDef> Biomes = ContentLoader.LoadBiomes(Root);
    static readonly ObjectLibrary Objects = ContentLoader.LoadObjects(Root, Biomes.Select(b => b.Id).ToList());
    static readonly int[] Shapes = { ObjectPart.DungeonCorridor, ObjectPart.DungeonRoom, ObjectPart.DungeonStairs, ObjectPart.DungeonDoor, ObjectPart.DungeonPillar, ObjectPart.DungeonCollapse };

    static (float e, float y)[] Portals(int shape)
    {
        float c = 0.5f * Structures.DungeonSizeM(shape);
        if (shape == ObjectPart.DungeonPillar) return Array.Empty<(float, float)>();
        if (shape == ObjectPart.DungeonStairs) return new[] { (-c, 0f), (c, Structures.KitStoreyM) };
        return new[] { (-c, 0f), (c, 0f) };
    }

    static bool Solid(StructureLayout l, float s, float x, float y, float z)
    {
        const float pad = 0.02f;
        foreach (var p in l.Pieces)
        {
            if (p.Lo != 0 || p.L != 0) continue;
            float dx = x - p.X * s, dz = z - p.Z * s;
            float lx = p.C * dx + p.S * dz, lz = -p.S * dx + p.C * dz;
            if (Math.Abs(lx) <= 0.5f * p.Sx * s + pad && Math.Abs(lz) <= 0.5f * p.Sz * s + pad && y >= p.Y * s - pad && y <= (p.Y + p.Sy) * s + pad) return true;
        }
        return false;
    }

    [Fact]
    public void EveryPortalHasTheSameProfileSoModulesJoinSeamlessly()
    {
        float[] xs = { -1.9f, -1.6f, -1f, -0.5f, 0, 0.5f, 1f, 1.6f, 1.9f }, ys = { -0.3f, -0.1f, 0.2f, 1, 2, 2.6f, 3f, 3.1f };
        float h = 0.5f * Structures.PortalWidthM;
        foreach (int shape in Shapes)
            for (int v = 0; v < 2; v++)
            {
                var l = Structures.Layout(shape, ObjectMeshes.Key("crypt", 0, v), Structures.Iron);
                float s = Structures.DungeonSizeM(shape);
                foreach (var (e, y0) in Portals(shape))
                    foreach (float d in new[] { 0.05f, 0.25f })
                    {
                        float z = e - Math.Sign(e) * d;
                        foreach (float x in xs)
                            foreach (float y in ys)
                            {
                                bool want = Math.Abs(x) > h || y < 0 || y > Structures.PortalHeightM;
                                Assert.True(want == Solid(l, s, x, y0 + y, z), $"shape {shape} v{v} portal {e}: at x {x} y {y} z {z} solid should be {want}");
                            }
                    }
            }
    }

    static ColumnRegions Columns(params (string id, float x, float y, float z)[] at)
    {
        var shapes = PartShapes.Of(Objects);
        var list = new List<ObjectColumn>();
        foreach (var (id, x, y, z) in at)
        {
            int d = Objects.Objects.FindIndex(o => o.Id == id);
            Assert.True(d >= 0, id);
            ObjectField.AddColumns(Objects, shapes, new ObjectInstance { Def = d, Variant = 0, X = x, Y = y, Z = z, Qw = 1, Size = Objects.Objects[d].Placement.SizeMinM }, list);
        }
        return ColumnRegions.Whole(list);
    }

    static (float x, float y, float z) Walk(ColumnRegions cols, float x, float y, float z, float dx, float dz, int steps)
    {
        for (int k = 0; k < steps; k++) Stabby.World.Walk.Step(new Flat(), default(NoEdits), cols, 1, ref x, ref y, ref z, dx, dz, 1);
        return (x, y, z);
    }

    [Fact]
    public void WallsBlockWalkersAndPortalsLetThemThrough()
    {
        float h = 0.5f * Structures.PortalWidthM;
        foreach (var id in new[] { "crypt-corridor", "crypt-door", "crypt-collapse" })
        {
            var cols = Columns((id, 0, 0, 0));
            for (int sg = -1; sg <= 1; sg += 2)
            {
                var side = Walk(cols, 0, 0, sg * 1.5f, sg * 0.1f, 0, 40);
                Assert.True(Math.Abs(side.x) < h, $"{id}: walked through the wall to {side.x:F2}");
            }
            var through = Walk(cols, 0, 0, -1.9f, 0, 0.1f, 80);
            Assert.True(through.z > 3, $"{id}: stopped at {through.z:F2}");
        }
        var room = Columns(("crypt-room", 0, 0, 0));
        foreach (var (dx, dz) in new[] { (1f, 0f), (-1f, 0f), (0.7f, 0.7f), (0.3f, 1f) })
        {
            var p = Walk(room, 0, 0, 0, 0.1f * dx, 0.1f * dz, 120);
            Assert.True(Math.Abs(p.x) < 5.2f && Math.Abs(p.z) < 5.2f, $"room: walked out to {p.x:F2},{p.z:F2}");
        }
        var exit = Walk(room, 0, 0, 0, 0, 0.1f, 120);
        Assert.True(exit.z > 7, $"room: portal stopped the walker at {exit.z:F2}");
    }

    [Fact]
    public void StairsClimbOneStoreyBetweenPortals()
    {
        float c = 0.5f * Structures.StairsM;
        var cols = Columns(("crypt-stairs", 0, 0, 0), ("crypt-corridor", 0, Structures.KitStoreyM, c + 0.5f * Structures.KitCellM));
        float x = 0, y = 0, z = -c + 0.1f;
        for (int k = 0; k < 140; k++) Stabby.World.Walk.Step(new Landing { Z = c, Y = Structures.KitStoreyM }, default(NoEdits), cols, 1, ref x, ref y, ref z, 0, 0.1f, 1);
        var top = (x, y, z);
        Assert.True(top.z > c + 1 && Math.Abs(top.y - Structures.KitStoreyM) < 0.05f, $"stairs: ended at z {top.z:F2} y {top.y:F2}");
        var side = Walk(cols, 0, 0.5f * Structures.KitStoreyM, 0, 0.1f, 0, 40);
        Assert.True(side.x < 0.5f * Structures.PortalWidthM, $"stairs: walked through the wall to {side.x:F2}");
    }

    [Fact]
    public void ModulesAreDeterministicFallPerTierAndStayInTheirCell()
    {
        foreach (int shape in Shapes)
            for (int v = 0; v < 2; v++)
            {
                ulong k = ObjectMeshes.Key("crypt", 0, v);
                var a = Structures.Layout(shape, k, Structures.Iron);
                Assert.Equal(a.Pieces.Count, Structures.Layout(shape, k, Structures.Iron).Pieces.Count);
                Assert.Equal(ObjectMeshes.Build(shape, k, 0, 0, 0, Structures.Iron).Positions, ObjectMeshes.Build(shape, k, 0, 0, 0, Structures.Iron).Positions);
                int t0 = a.Pieces.Count(p => p.Lo == 0), t2 = a.Pieces.Count(p => p.Hi == 2);
                Assert.True(t2 < t0, $"shape {shape}: {t2} far pieces vs {t0} near");
                foreach (var p in a.Pieces)
                    Assert.True(Math.Abs(p.X) <= 0.5f + 1e-3f && Math.Abs(p.Z) <= 0.5f + 1e-3f, $"shape {shape}: piece at {p.X:F3},{p.Z:F3}");
                if (shape == ObjectPart.DungeonRoom || shape == ObjectPart.DungeonDoor || shape == ObjectPart.DungeonPillar) Assert.Contains(a.Pieces, p => p.M == Structures.Iron);
            }
    }

    [Fact]
    public void CryptStyleResolvesStoneAndTrimFromTheLibrary()
    {
        var style = Assert.Single(Objects.Styles, s => s.Id == "crypt");
        var materials = ContentLoader.LoadMaterials(Root);
        Assert.Equal(materials.Find(style.Stone).Color, style.StoneColor);
        foreach (int shape in Shapes)
        {
            var d = Assert.Single(Objects.Objects, o => o.Parts.Count == 1 && o.Parts[0].Shape == shape);
            Assert.Equal("crypt", d.Style);
            Assert.Equal(style.StoneColor, d.Color);
            Assert.Equal(Structures.Iron, d.Parts[0].Trim);
        }
    }

    struct Flat : IGroundHeight
    {
        public float HeightAt(float x, float z) => 0;
    }

    struct Landing : IGroundHeight
    {
        public float Z, Y;
        public float HeightAt(float x, float z) => z > Z ? Y : 0;
    }

    [Fact]
    public void DungeonLayoutsAreConnectedOverlapFreeAndDeterministic()
    {
        for (ulong k = 1; k <= 3000; k++)
        {
            ulong key = Rng.Mix(k * 0x9E3779B97F4A7C15UL);
            Assert.Null(Structures.DungeonLayoutFault(key));
            var a = Structures.DungeonLayout(key);
            var b = Structures.DungeonLayout(key);
            Assert.Equal(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++) Assert.True(a[i].Shape == b[i].Shape && a[i].X == b[i].X && a[i].Z == b[i].Z && a[i].Open == b[i].Open);
            int n = a.Count(p => p.Shape == ObjectPart.DungeonRoom);
            int target = Rng.Stream(key, "dungeon-layout").Range(Structures.DungeonRoomsMin, Structures.DungeonRoomsMax);
            Assert.True(n == target, $"layout {k} drew {target} rooms and has {n}");
        }
    }

    [Fact]
    public void CryptDungeonVariantsHaveSoundLayouts()
    {
        var def = Objects.Objects.First(o => o.Id == "crypt-dungeon");
        Assert.Equal(ObjectField.Dungeon, def.Placement.Discovery);
        for (int v = 0; v < def.Variants; v++)
        {
            Assert.Null(Structures.DungeonLayoutFault(ObjectMeshes.Key(def.Id, 0, v)));
            RockStaysOutOfTheRooms(def.Id, v);
            foreach (int shape in new[] { ObjectPart.DungeonRoom, ObjectPart.DungeonCorridor, ObjectPart.DungeonDoor, ObjectPart.DungeonStairs, ObjectPart.DungeonCollapse })
                foreach (bool ceiling in new[] { true, false }) Assert.True(OpenJoints(shape, v, ceiling, out float worst) == 0, $"kit shape {shape} v{v}: {(ceiling ? "ceiling" : "wall")} joint open {worst:F2} m deep");
        }
    }

    struct Deep : IColumnField
    {
        public readonly float Height(int i, int k) => 60f;
        public readonly float At(float x, float z) => 60f;
    }

    static void RockStaysOutOfTheRooms(string id, int v)
    {
        const float step = 0.5f;
        var o = new ObjectInstance { Variant = v, X = 100.13f, Y = 30.17f + 0.13f * v, Z = 100.37f, Qy = MathF.Sin(0.4f), Qw = MathF.Cos(0.4f), Size = Structures.DungeonM };
        var edits = new List<FeatureEdit>();
        ObjectField.DungeonEditsOf(id, o, edits);
        int x0 = (int)(edits.Min(e => e.MinX) / step) - 3, z0 = (int)(edits.Min(e => e.MinZ) / step) - 3;
        int cells = 4 + (int)Math.Max(edits.Max(e => e.MaxX) / step - x0, edits.Max(e => e.MaxZ) / step - z0);
        var rock = new NetsBuffers();
        SurfaceNets.Edited(new Deep(), new EditArray { Items = edits.ToArray() }, new NetsChunk { X0 = x0, Z0 = z0, Cells = cells, StepM = step }, ref rock);
        var inverse = new ObjectInstance { Qy = -o.Qy, Qw = o.Qw };
        var pieces = Structures.DungeonLayout(ObjectMeshes.Key(id, 0, v)).Where(p => p.Shape != ObjectPart.DungeonPillar && p.Y < -2).ToList();
        for (int t = 0; t < rock.Tris.Count; t += 3)
            for (int k = 0; k < 4; k++)
            {
                float wx = 0, wy = 0, wz = 0;
                for (int c = 0; c < 3; c++)
                {
                    int at = 6 * rock.Tris[t + c];
                    float share = k == 3 ? 1 / 3f : c == k ? 0 : 0.5f;
                    wx += share * rock.Verts[at]; wy += share * rock.Verts[at + 1]; wz += share * rock.Verts[at + 2];
                }
                ObjectField.Rotate(inverse, wx - o.X, wy - o.Y, wz - o.Z, out float x, out float y, out float z);
                foreach (var p in pieces)
                {
                    bool room = p.Shape == ObjectPart.DungeonRoom, stairs = p.Shape == ObjectPart.DungeonStairs;
                    float dx = x - p.X, dz = z - p.Z, lx = p.C * dx + p.S * dz, lz = -p.S * dx + p.C * dz;
                    float half = room ? 5.2f : 1.2f, end = p.Shape == ObjectPart.DungeonCollapse ? -0.9f : room ? 5.2f : 0.5f * Structures.DungeonSizeM(p.Shape);
                    float floor = p.Y + (stairs ? Structures.StairTop(lz) : 0), top = floor + (room ? Structures.KitRoomHeightM : Structures.PortalHeightM);
                    bool inside = Math.Abs(lx) < half && lz > (room ? -end : -0.5f * Structures.DungeonSizeM(p.Shape)) && lz < end && y > floor && y < top;
                    Assert.False(inside, $"{id} v{v}: cave rock at {lx:F2},{y - p.Y:F2},{lz:F2} inside kit shape {p.Shape}");
                }
            }
    }

    static int OpenJoints(int shape, int v, bool ceiling, out float worst)
    {
        const float grid = 0.02f, joint = Structures.DressedM + 0.02f;
        float allowed = ceiling ? 0.01f : joint;
        bool room = shape == ObjectPart.DungeonRoom, stairs = shape == ObjectPart.DungeonStairs;
        var mesh = Structures.Build(shape, ObjectMeshes.Key("crypt", 0, v), 0, Structures.Iron);
        float s = Structures.DungeonSizeM(shape), half = room ? 5.2f : 1.2f, side = room ? half : 0.5f * s, high = room ? Structures.KitRoomHeightM : Structures.PortalHeightM;
        float u0 = ceiling ? -half : 0, u1 = ceiling ? half : high + (stairs ? Structures.KitStoreyM : 0);
        int nu = (int)((u1 - u0) / grid), nz = (int)(2 * side / grid), open = 0;
        worst = 0;
        for (int sign = ceiling ? 1 : -1; sign <= 1; sign += 2)
        {
            var near = new float[nu * nz];
            Array.Fill(near, 9f);
            (float u, float z, float d) P(int i)
            {
                float x = s * mesh.Positions[3 * mesh.Indices[i]], y = s * mesh.Positions[3 * mesh.Indices[i] + 1], z = s * mesh.Positions[3 * mesh.Indices[i] + 2];
                return ceiling ? (x, z, y) : (y, z, sign * x);
            }
            for (int t = 0; t < mesh.Indices.Length; t += 3)
            {
                var (a, b, c) = (P(t), P(t + 1), P(t + 2));
                float det = (b.u - a.u) * (c.z - a.z) - (c.u - a.u) * (b.z - a.z);
                if (Math.Abs(det) < 1e-9f) continue;
                int i0 = Math.Max(0, (int)((Math.Min(a.u, Math.Min(b.u, c.u)) - u0) / grid) - 1), i1 = Math.Min(nu - 1, (int)((Math.Max(a.u, Math.Max(b.u, c.u)) - u0) / grid) + 1);
                int k0 = Math.Max(0, (int)((Math.Min(a.z, Math.Min(b.z, c.z)) + side) / grid) - 1), k1 = Math.Min(nz - 1, (int)((Math.Max(a.z, Math.Max(b.z, c.z)) + side) / grid) + 1);
                for (int k = k0; k <= k1; k++)
                    for (int i = i0; i <= i1; i++)
                    {
                        float u = (i + 0.5f) * grid + u0, z = (k + 0.5f) * grid - side;
                        float q = ((u - a.u) * (c.z - a.z) - (c.u - a.u) * (z - a.z)) / det, r = ((b.u - a.u) * (z - a.z) - (u - a.u) * (b.z - a.z)) / det;
                        if (q < 0 || r < 0 || q + r > 1) continue;
                        float d = a.d + q * (b.d - a.d) + r * (c.d - a.d);
                        if (d > (ceiling ? high - 0.7f : half - 0.4f) && d < near[k * nu + i]) near[k * nu + i] = d;
                    }
            }
            for (int k = 0; k < nz; k++)
                for (int i = 0; i < nu; i++)
                {
                    float u = (i + 0.5f) * grid, z = (k + 0.5f) * grid - side, face = ceiling ? high : half;
                    if (shape == ObjectPart.DungeonCollapse && ceiling && Math.Abs(z) < 0.9f + joint) continue;
                    if (stairs && ceiling) face += Structures.StairTop((float)Math.Floor(z + side + joint) - side + 0.999f);
                    if (stairs && !ceiling && (u < Structures.StairTop(z) || u > Structures.StairTop(z) + high)) continue;
                    float deep = near[k * nu + i] - face;
                    if (deep <= allowed) continue;
                    open++;
                    worst = Math.Max(worst, deep);
                }
        }
        return open;
    }
}
