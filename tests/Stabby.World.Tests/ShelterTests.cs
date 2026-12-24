using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Caves")]
public class ShelterTests
{
    struct Flat : IGroundHeight
    {
        public float HeightAt(float x, float z) => 10;
        public bool Relief(float x, float z, ref ReliefTile tile) => false;
        public bool Rock(float x, float z, ref ReliefTile tile) => false;
    }

    static readonly EditArray Edits = new EditArray
    {
        Items = new[]
        {
            new FeatureEdit { Kind = FeatureEdit.Add, Ax = 0, Ay = 16, Az = 0, Bx = 20, By = 16, Bz = 0, R = 2 },
            new FeatureEdit { Kind = FeatureEdit.Carve, Ax = 40, Ay = 4, Az = 0, Bx = 60, By = 4, Bz = 0, R = 3 },
        }
    };

    static bool Covered(float x, float y, float z) => Shelter.Covered(new Flat(), Edits, Features.LatticeStepM, x, y, z);

    [Fact]
    public void OverhangAndCaveAreShelteredOpenGroundIsNot()
    {
        Assert.True(Covered(10, 11, 0));
        Assert.True(Covered(50, 4, 0));
        Assert.False(Covered(10, 11, 20));
        Assert.False(Covered(-30, 11, 0));
        Assert.False(Covered(10, 20, 0));
    }

    [Fact]
    public void FloorIsTheTopmostSolidUnderTheReach()
    {
        float under = Shelter.Floor(new Flat(), Edits, Features.LatticeStepM, 10, 0, 40, -20);
        Assert.InRange(under, 17.5f, 18.5f);
        Assert.Equal(10f, Shelter.Floor(new Flat(), Edits, Features.LatticeStepM, 50, 0, 40, -20), 1);
        Assert.Equal(10f, Shelter.Floor(new Flat(), Edits, Features.LatticeStepM, 10, 20, 40, -20), 1);
    }
    static ObjectDef Def(int shape, float sx = 1) => new ObjectDef { Parts = { new ObjectPart { Shape = shape, ScaleX = sx, ScaleY = 1, ScaleZ = sx } } };

    static RoofArray Roofs(params Roof[] r) => new RoofArray { Items = r };

    static readonly string Root = Stabby.Content.ContentLoader.FindContentRoot(AppContext.BaseDirectory);
    static readonly ObjectLibrary Objects = Stabby.Content.ContentLoader.LoadObjects(Root, Stabby.Content.ContentLoader.LoadBiomes(Root).Select(b => b.Id).ToList());

    static ObjectDef Find(int shape) => Objects.Objects.First(d => d.Parts.Any(p => p.Shape == shape));

    [Fact]
    public void TreeCrownShelters()
    {
        var t = Shelter.Template(Def(ObjectPart.Broadleaf), 0);
        Assert.True(t.Valid);
        var roofs = Roofs(Shelter.Place(t, new ObjectInstance { X = 100, Y = 10, Z = 0, Qw = 1, Size = 12 }));
        Assert.True(Shelter.Covered(new Flat(), Edits, roofs, Features.LatticeStepM, 101, 11.6f, 1));
        Assert.False(Shelter.Covered(new Flat(), Edits, roofs, Features.LatticeStepM, 110, 11.6f, 0));
        Assert.False(Shelter.Covered(new Flat(), Edits, roofs, Features.LatticeStepM, 101, 18f, 1));
        Assert.Equal(10f + 0.45f * 12, Shelter.Floor(new Flat(), Edits, roofs, Features.LatticeStepM, 100, 0, 40, -20), 3);
    }

    [Fact]
    public void HouseRoofFollowsYawAndOpenGroundStaysOpen()
    {
        var t = Shelter.Template(Find(ObjectPart.House), 0);
        Assert.True(t.Valid);
        float h = 0.70710678f, size = 8;
        var o = new ObjectInstance { X = 200, Y = 10, Z = 0, Qy = h, Qw = h, Size = size };
        var roofs = Roofs(Shelter.Place(t, o));
        var r = roofs.Items[0];
        float under = 10 + 0.5f * t.Y * size;
        Assert.True(Shelter.Covered(new Flat(), Edits, roofs, Features.LatticeStepM, r.X, under, r.Z));
        float wx = r.X + r.Cos * (t.Hx * size + 1), wz = r.Z - r.Sin * (t.Hx * size + 1);
        Assert.False(Shelter.Covered(new Flat(), Edits, roofs, Features.LatticeStepM, wx, under, wz));
        Assert.False(Shelter.Covered(new Flat(), Edits, roofs, Features.LatticeStepM, 240, under, 0));
        Assert.False(Shelter.Template(Def(ObjectPart.Rock), 0).Valid);
    }

    static void Below(ref float lo, ref float hi, float k, float m)
    {
        if (Math.Abs(k) < 1e-9f) { if (m <= 0) hi = lo; }
        else if (k > 0) hi = Math.Min(hi, m / k);
        else lo = Math.Max(lo, m / k);
    }

    static bool Roofed(StructureLayout l, float px, float y0, float pz)
    {
        foreach (var p in l.Pieces)
        {
            float dx = px - p.X, dz = pz - p.Z, h = 0.5f * p.Sy;
            float lo = Math.Max(-h, y0 - p.Y - h), hi = h;
            float ax = p.C * dx + p.S * dz, az = p.C * dz - p.S * dx;
            Below(ref lo, ref hi, -p.L, 0.5f * p.Sx - ax);
            Below(ref lo, ref hi, p.L, 0.5f * p.Sx + ax);
            Below(ref lo, ref hi, p.T - p.B, 0.5f * p.Sz - az);
            Below(ref lo, ref hi, p.T + p.B, 0.5f * p.Sz + az);
            if (lo < hi) return true;
        }
        return false;
    }

    [Fact]
    public void ShelterVolumeLiesUnderRoofPiecesForEveryVariant()
    {
        var must = new HashSet<int> { ObjectPart.House, ObjectPart.Inn, ObjectPart.HermitHut, ObjectPart.Stall, ObjectPart.TownBuilding };
        var jobs = new List<(ObjectDef d, int i, int v)>();
        foreach (var d in Objects.Objects)
            for (int i = 0; i < d.Parts.Count; i++)
                if (ObjectPart.IsStructure(d.Parts[i].Shape))
                    for (int v = 0; v < Math.Max(1, d.Variants); v++) jobs.Add((d, i, v));
        var bad = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.ForEach(jobs, j =>
        {
            int shape = j.d.Parts[j.i].Shape;
            var l = Structures.Layout(shape, ObjectMeshes.Key(j.d.Id, j.i, j.v));
            var r = l.Roof;
            if (!r.Valid) { if (must.Contains(shape)) bad.Add(j.d.Id + " v" + j.v + ": no roof"); return; }
            for (int a = 0; a < 5; a++)
                for (int b = 0; b < 5; b++)
                {
                    float x = r.OffsetX + (0.4f * a - 0.85f) * r.Hx, z = r.OffsetZ + (0.4f * b - 0.8f) * r.Hz;
                    if (!Roofed(l, x, r.Y, z)) { bad.Add(j.d.Id + " v" + j.v + " at " + a + "," + b); return; }
                }
        });
        Assert.True(bad.IsEmpty, string.Join("; ", bad.Take(20)));
    }
}
