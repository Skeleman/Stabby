using Stabby.World;

namespace Stabby.World.Tests;

public class BuildingStylesTests
{
    static void Sound(int shape, string id, int v)
    {
        ulong k = ObjectMeshes.Key(id, 0, v);
        var l = Structures.Layout(shape, k);
        Assert.True(l.DoorZ > 0, $"{id} {v}: door at {l.DoorZ}");
        Assert.True(l.Pieces.Min(p => p.Y) <= Structures.GroundY, $"{id} {v}: lowest piece at {l.Pieces.Min(p => p.Y)}");
        int prev = int.MaxValue;
        for (int lod = 0; lod < Structures.Tiers; lod++)
        {
            var m = ObjectMeshes.Build(shape, k, lod);
            Assert.True(m.TriangleCount > 0 && m.TriangleCount < prev, $"{id} {v} lod {lod}: {m.TriangleCount} after {prev}");
            Assert.True(m.VertexCount < 65536, $"{id} {v} lod {lod}: {m.VertexCount} vertices");
            for (int p = 0; p < m.Positions.Length; p += 3)
            {
                float x = m.Positions[p], y = m.Positions[p + 1], z = m.Positions[p + 2];
                Assert.True(Math.Abs(x) <= 0.56f && Math.Abs(z) <= 0.56f && y <= 1.05f && y >= -0.05f - 0.5f * Structures.SkirtShare, $"{id} {v} lod {lod}: vertex at {x * 8:F2},{y * 8:F2},{z * 8:F2} m");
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
        for (int v = 16; v < Structures.HouseVariants; v++) Sound(ObjectPart.House, "house", v);
        for (int v = 0; v < Structures.TownBuildingVariants; v++) Sound(ObjectPart.TownBuilding, "town-building", v);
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
        Assert.Equal(Structures.StyleAlpine, Structures.StyleFor("boreal"));
        Assert.Equal(Structures.StyleAdobe, Structures.StyleFor("savanna"));
        Assert.Equal(Structures.StyleStilt, Structures.StyleFor("wetland"));
        Assert.Equal(Structures.StyleTropical, Structures.StyleFor("tropical-forest"));
        Assert.Equal(Structures.StyleTemperate, Structures.StyleFor("temperate-forest"));
        for (int s = 0; s < Structures.Styles; s++)
            for (int k = 0; k < 20; k++)
            {
                int v = Structures.HouseVariant(s, k);
                Assert.InRange(v, 0, Structures.HouseVariants - 1);
                Assert.Equal(s, Structures.StyleOfHouse(v));
            }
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
}
