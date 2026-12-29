using Stabby.Content;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Towns")]
public class BuildingStylesTests
{
    static readonly string Root = ContentLoader.FindContentRoot(AppContext.BaseDirectory);
    static readonly ObjectLibrary Objects = ContentLoader.LoadObjects(Root, ContentLoader.LoadBiomes(Root).Select(b => b.Id).ToList());

    static void Sound(int shape, string id, int v)
    {
        ulong k = ObjectMeshes.Key(id, 0, v);
        var l = Structures.Layout(shape, k);
        Assert.True(l.DoorZ > 0, $"{id} {v}: door at {l.DoorZ}");
        Assert.True(l.Pieces.Min(p => p.Y) <= Structures.GroundY, $"{id} {v}: lowest piece at {l.Pieces.Min(p => p.Y)}");
        foreach (var q in l.Slots.Where(q => q.Role == Structures.SlotHearth))
            Assert.True(l.Lights.Any(f => f.Indoor != 0 && f.Shape == ObjectPart.FirePit && Math.Abs(f.X - NoiseTextures.FromHalf(q.X)) + Math.Abs(f.Z - NoiseTextures.FromHalf(q.Z)) < 0.1f && l.Rooms.Any(r => r.Floor == 0 && f.Y >= r.Y0 && f.Y <= r.Y1)), $"{id} {v}: the hearth has no fire");
        Assert.True(!l.Slots.Any(q => q.Role == Structures.SlotBed || q.Role == Structures.SlotTable) || l.Lights.Any(f => f.Indoor != 0), $"{id} {v}: a home with no light inside");
        foreach (var r in l.Rooms.Where(r => r.Floor > 0))
        {
            bool In(float x, float y, float z)
            {
                Structures.ToRoom(l.RoomCos, l.RoomSin, x, z, out float rx, out float rz);
                return rx > r.X0 && rx < r.X1 && rz > r.Z0 && rz < r.Z1 && y > r.Y0 - 0.1f * (r.Y1 - r.Y0) && y < r.Y1;
            }
            bool lived = l.Slots.Any(q => q.Role is Structures.SlotBed or Structures.SlotTable or Structures.SlotBench or Structures.SlotStool && In(NoiseTextures.FromHalf(q.X), NoiseTextures.FromHalf(q.Y), NoiseTextures.FromHalf(q.Z)));
            int lit = l.Lights.Count(f => f.Indoor != 0 && In(f.X, f.Y, f.Z));
            Assert.True(lived ? lit == 1 : lit <= 1, $"{id} {v}: {lit} lights in a {(lived ? "lived-in" : "spare")} room on floor {r.Floor}");
        }
        foreach (var q in l.Pieces.Where(q => q.M == Structures.Glass))
            Assert.True(q.Mossy == l.Lights.Any(f => f.Indoor != 0 && l.Rooms.Any(r => f.Y >= r.Y0 && f.Y <= r.Y1 && q.Y + 0.5f * q.Sy >= r.Y0 && q.Y + 0.5f * q.Sy <= r.Y1)), $"{id} {v}: a pane at {q.Y} does not match the light behind it");
        int prev = int.MaxValue;
        for (int lod = 0; lod < Structures.Tiers; lod++)
        {
            var m = ObjectMeshes.Build(shape, k, lod);
            Assert.True(m.TriangleCount > 0 && m.TriangleCount < prev, $"{id} {v} lod {lod}: {m.TriangleCount} after {prev}");
            Assert.True(m.VertexCount < 65536, $"{id} {v} lod {lod}: {m.VertexCount} vertices");
            for (int p = 0; p < m.Positions.Length; p += 3)
            {
                float x = m.Positions[p], y = m.Positions[p + 1], z = m.Positions[p + 2];
                if (!(Math.Abs(x) <= 0.56f && Math.Abs(z) <= 0.56f && y <= 1.05f && y >= -0.05f - 0.5f * Structures.SkirtShare)) Assert.Fail($"{id} {v} lod {lod}: vertex at {x * 14:F2},{y * 14:F2},{z * 14:F2} m");
            }
            prev = m.TriangleCount;
        }
    }

    static string Look(int shape, string id, int v)
    {
        var l = Structures.Layout(shape, ObjectMeshes.Key(id, 0, v));
        return string.Join(",", l.Pieces.Select(p => p.M).Distinct().OrderBy(m => m)) + "|" + Math.Round(l.Pieces.Max(p => p.Y + p.Sy), 2);
    }

    [Fact]
    public void EveryStyledHouseAndTownBuildingBuildsGroundedWithADoor()
    {
        for (int v = 0; v < Structures.HouseVariants; v++) Sound(ObjectPart.House, "house", v);
        for (int v = 0; v < Structures.TownBuildingVariants; v++) Sound(ObjectPart.TownBuilding, "town-building", v);
        for (int v = 0; v < Structures.Styles * Structures.TownGateLooks; v++) Sound(ObjectPart.TownGate, "town-gate", v);
        var rows = new string[Structures.RowHouseVariants];
        System.Threading.Tasks.Parallel.For(0, rows.Length, v =>
        {
            Sound(ObjectPart.RowHouse, "row-house", v);
            PartyWalls(v);
            rows[v] = Structures.HouseSignature(Structures.Layout(ObjectPart.RowHouse, ObjectMeshes.Key("row-house", 0, v)));
        });
        for (int s = 0; s < Structures.Styles; s++) Assert.Equal(Structures.RowLooks, rows.Skip(s * Structures.RowLooks).Take(Structures.RowLooks).Distinct().Count());
        for (int s = 0; s < Structures.Styles; s++)
            foreach (var looks in Enumerable.Range(0, Structures.RowLooks).GroupBy(k => (k >= Structures.RowNarrow, Structures.RowOpenSides(k))))
            {
                int lit = looks.Count(k => Structures.Layout(ObjectPart.RowHouse, ObjectMeshes.Key("row-house", 0, Structures.RowHouseVariant(s, k))).Lights.Any(q => q.Shape == ObjectPart.HangingLantern && q.Indoor == 0));
                Assert.True(Math.Abs(lit - Structures.LanternShare * looks.Count()) < 1f, $"style {s}: {lit} of row looks {string.Join(" ", looks)} have a door lantern");
            }
    }

    static void PartyWalls(int v)
    {
        var l = Structures.Layout(ObjectPart.RowHouse, ObjectMeshes.Key("row-house", 0, v));
        float front = l.Pieces.Max(p => p.Z + 0.5f * (Math.Abs(p.S) * p.Sx + Math.Abs(p.C) * p.Sz)) * 14;
        float deep = Structures.RowLook(v) >= Structures.RowNarrow ? 3f : 4f;
        Assert.True(front <= 7.28f, $"row house {v}: front at {front:F2} m");
        for (int s = -1; s <= 1; s += 2)
        {
            int side = s > 0 ? Structures.RowOpenEast : Structures.RowOpenWest;
            var windows = l.Portals.Where(q => q.Kind == Structures.PortalWindow && q.Facing == (s > 0 ? 0 : 8)).ToList();
            if ((Structures.RowOpenSides(v) & side) != 0) { Assert.True(windows.Count >= 3, $"row house {v}: {windows.Count} windows to the side street"); continue; }
            Assert.Empty(windows);
            float face = l.Pieces.Max(p => s * p.X + 0.5f * (Math.Abs(p.C) * p.Sx + Math.Abs(p.S) * p.Sz));
            for (float y = -0.2f; y < 3.3f; y += 0.25f)
                for (float z = -deep; z <= deep + 0.01f; z += 0.5f)
                    Assert.True(l.Pieces.Any(p => p.Hi == Structures.Tiers - 1 && p.Lo == 0 && p.S == 0 && p.Y <= y / 14 && p.Y + p.Sy >= y / 14 && Math.Abs(p.Z - z / 14) <= 0.5f * p.Sz && Math.Abs(s * p.X + 0.5f * p.Sx - face) < 1e-4f), $"row house {v}: party wall open at y {y:F2} z {z:F2}");
        }
    }

    [Fact]
    public void StylesAndRolesLookDifferent()
    {
        for (int role = 0; role < Structures.Roles; role++)
        {
            var looks = new HashSet<string>();
            for (int s = 0; s < Structures.Styles; s++) looks.Add(Look(ObjectPart.TownBuilding, "town-building", Structures.TownBuildingVariant(role, s)));
            Assert.True(looks.Count >= 4, $"role {role}: {looks.Count} distinct looks over {Structures.Styles} styles");
        }
        for (int s = 0; s < Structures.Styles; s++)
        {
            var looks = new HashSet<string>();
            for (int role = 0; role < Structures.Roles; role++) looks.Add(Look(ObjectPart.TownBuilding, "town-building", Structures.TownBuildingVariant(role, s)));
            Assert.Equal(Structures.Roles, looks.Count);
        }
        var styles = new HashSet<string>();
        for (int s = 0; s < Structures.Styles; s++) styles.Add(Look(ObjectPart.House, "house", Structures.HouseVariant(s, 0)));
        Assert.Equal(Structures.Styles, styles.Count);
    }

    [Fact]
    public void BiomesPickStylesAndVariantsRoundTrip()
    {
        Assert.Equal(Structures.StyleAlpine, Objects.StyleFor("boreal"));
        Assert.Equal(Structures.StyleAdobe, Objects.StyleFor("savanna"));
        Assert.Equal(Structures.StyleStilt, Objects.StyleFor("wetland"));
        Assert.Equal(Structures.StyleTropical, Objects.StyleFor("tropical-forest"));
        Assert.Equal(Structures.StyleTemperate, Objects.StyleFor("temperate-forest"));
        Assert.Equal("adobe", Objects.FamilyOf(Structures.StyleAdobe));
        Assert.Equal("timber", Objects.FamilyOf(Structures.StyleAlpine));
        for (int s = 0; s < Structures.Styles; s++)
            for (int k = 0; k < 20; k++)
            {
                int v = Structures.HouseVariant(s, k);
                Assert.InRange(v, 0, Structures.HouseVariants - 1);
                Assert.Equal(s, Structures.StyleOfHouse(v));
            }
    }

    [Fact]
    public void InnsTakeTheirStyle()
    {
        for (int s = 0; s < Structures.Styles; s++)
            for (int k = 0; k < Structures.InnLooks; k++)
            {
                int v = Structures.InnVariant(s, k);
                Assert.InRange(v, 0, Structures.InnVariants - 1);
                Assert.Equal(s, Structures.StyleOf(ObjectPart.Inn, v));
                if (s != Structures.StyleTemperate) Assert.NotEqual(Look(ObjectPart.Inn, "inn", k), Look(ObjectPart.Inn, "inn", v));
            }
    }

    [Fact]
    public void StyleDataRejectsSharedBiomesAndMissingKits()
    {
        Assert.Empty(ObjectLibrary.Validate(Objects));
        var lib = ContentLoader.LoadObjects(Root, ContentLoader.LoadBiomes(Root).Select(b => b.Id).ToList());
        lib.Styles.Find(s => s.Id == "alpine")!.Biomes.Add("savanna");
        lib.Styles.RemoveAll(s => s.Id == "tropical");
        var errors = ObjectLibrary.Validate(lib);
        Assert.Contains(errors, e => e.Contains("savanna"));
        Assert.Contains(errors, e => e.Contains("tropical"));
    }

    [Fact]
    public void RolesWidenWithTier()
    {
        int last = 0;
        for (int tier = 0; tier <= 3; tier++)
        {
            int n = 0;
            for (int r = 0; r < Structures.Roles; r++) if (Structures.RoleInTier(r, tier)) n++;
            Assert.True(n >= last && n > 0, $"tier {tier} allows {n} roles after {last}");
            last = n;
        }
        Assert.False(Structures.RoleInTier(Structures.Smithy, 0));
        Assert.True(Structures.RoleInTier(Structures.Smithy, 1));
        Assert.False(Structures.RoleInTier(Structures.Market, 1));
        Assert.Equal(Structures.Roles, last);
    }

    [Fact]
    public void RoofTimbersStayUnderTheRoof()
    {
        int[] shapes = { ObjectPart.House, ObjectPart.RowHouse, ObjectPart.TownBuilding, ObjectPart.Inn, ObjectPart.InnRoadside, ObjectPart.TownLandmark };
        var bad = new List<string>();
        int hips = 0, gables = 0, slopes = 0;
        foreach (var d in Objects.Objects)
            for (int i = 0; i < d.Parts.Count; i++)
            {
                if (!shapes.Contains(d.Parts[i].Shape)) continue;
                for (int v = 0; v < d.Variants; v++)
                {
                    var lay = Structures.Layout(d.Parts[i].Shape, ObjectMeshes.Key(d.Id, i, v));
                    var ps = lay.Pieces;
                    var wall = lay.Roof;
                    var roofs = ps.Where(p => (p.L != 0 || p.B != 0) && p.Lo == 1 && p.M != Structures.Timber && p.M != Structures.Cloth).ToList();
                    if (roofs.Count == 0) continue;
                    bool hip = roofs.Any(p => p.T != 0);
                    if (hip) hips++; else gables++;
                    float worst = 0, wx = 0, wy = 0, wz = 0;
                    foreach (var b in ps.Where(p => p.M == Structures.Timber && p.Lo == 0))
                    {
                        if (!hip && (b.L != 0 || b.B != 0)) slopes++;
                        float t = 0.5f * b.Sy;
                        for (int c = 0; c < 4; c++)
                        {
                            float a = ((c & 1) - 0.5f) * b.Sx + b.L * t, e = ((c >> 1) - 0.5f) * (b.Sz - 2 * b.T * t) + b.B * t;
                            float x = b.X + b.C * a - b.S * e, y = b.Y + b.Sy, z = b.Z + b.S * a + b.C * e;
                            if (Math.Abs(x - wall.OffsetX) > wall.Hx + Reach || Math.Abs(z - wall.OffsetZ) > wall.Hz + Reach) continue;
                            foreach (var r in roofs)
                            {
                                float h = Above(r, x, y, z);
                                if (h > worst) (worst, wx, wy, wz) = (h, x, y, z);
                            }
                        }
                    }
                    if (worst > Eps) bad.Add($"{d.Id} {v}: timber top {wx:F3},{wy:F3},{wz:F3} {worst:F3} out of the roof");
                }
            }
        Assert.True(hips > 0 && gables > 0 && slopes > 0, $"{hips} hip and {gables} gable roofs, {slopes} gable slope timbers");
        Assert.True(bad.Count == 0, $"{bad.Count} of {hips + gables} roofs: " + string.Join("; ", bad));
    }

    const float Eps = 0.0017f, Reach = 0.0286f;

    static float Above(in StructurePiece r, float px, float py, float pz)
    {
        float y = py - r.Y;
        if (y <= 0 || y >= r.Sy) return 0;
        float dx = px - r.X, dz = pz - r.Z, dy = y - 0.5f * r.Sy;
        float lx = r.C * dx + r.S * dz, lz = r.C * dz - r.S * dx;
        bool alongX = r.L != 0;
        float k = alongX ? r.L : r.B, sn = alongX ? r.Sx : r.Sz, sw = alongX ? r.Sz - 2 * r.T * dy : r.Sx;
        float u = -Math.Sign(k) * ((alongX ? lx : lz) - k * dy), w = alongX ? lz : lx;
        if (Math.Abs(w) >= 0.5f * sw) return 0;
        return (u - 0.5f * sn) / Math.Abs(k);
    }
}
