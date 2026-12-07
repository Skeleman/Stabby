using Stabby.World;

namespace Stabby.World.Tests;

public class TownWorksTests
{
    [Fact]
    public void RiverTownsGetAMillAndCoastTownsAQuay()
    {
        var (w, _, _, field) = TestWorlds.Get(7);
        var defs = w.Objects.Objects;
        var plans = field.TownPlans();
        Assert.Contains(plans, p => p.Resource == TownPlan.River);
        Assert.Contains(plans, p => p.Resource == TownPlan.Coast);
        var contacts = new List<ObjectColumn>();
        int mark = defs.FindIndex(d => d.Id == "town-landmark");
        foreach (var p in plans)
        {
            string at = $"{TownPlan.Resources[p.Resource]} town at {p.X:F0},{p.Z:F0}";
            if (p.Resource != TownPlan.River && p.Resource != TownPlan.Coast) continue;
            var o = Assert.Single(p.Works, m => m.Def != mark);
            float fx = 2 * o.Qw * o.Qy, fz = 1 - 2 * o.Qy * o.Qy;
            if (p.Resource == TownPlan.River)
            {
                Assert.Equal(field.TownMill, o.Def);
                float wx = o.X + fx * Structures.MillWheelZ(2.45f), wz = o.Z + fz * Structures.MillWheelZ(2.45f);
                Assert.True(field.RiverSurface(wx, wz, out float surf), $"{at}: wheel at {wx:F0},{wz:F0} is off the river");
                Assert.True(o.Y + Structures.MillHubY - Structures.MillWheelR < surf, $"{at}: wheel bottom {o.Y + Structures.MillHubY - Structures.MillWheelR:F2} above water {surf:F2}");
                Assert.False(field.RiverSurface(o.X, o.Z, out _), $"{at}: mill house stands in the river");
            }
            else
            {
                Assert.Equal(field.TownQuay, o.Def);
                float tx = o.X + fx * Structures.QuayLengthM, tz = o.Z + fz * Structures.QuayLengthM;
                Assert.False(w.Sea[Cell(w, o.Z) * w.Config.Size + Cell(w, o.X)], $"{at}: quay root at {o.X:F0},{o.Z:F0} is in the sea");
                Assert.True(field.GroundAt(o.X, o.Z) >= 0.1f, $"{at}: quay root is below the waterline");
                Assert.True(field.SeaWater(tx, tz), $"{at}: quay tip at {tx:F0},{tz:F0} is not in the sea");
            }
            Assert.Equal(field.TownStyle(p), o.Variant);
            Assert.Null(field.ContactFault(o, contacts));
        }
        foreach (var (id, shape) in new[] { ("water-mill", ObjectPart.WaterMill), ("quay", ObjectPart.Quay) })
            for (int v = 0; v < Structures.Styles; v++)
                Assert.NotEmpty(Structures.Layout(shape, ObjectMeshes.Key(id, 0, v)).Pieces);
    }

    [Fact]
    public void DryFarmTownsGetAWindmillAndAdobeTownsAGin()
    {
        int windmills = 0, gins = 0;
        foreach (ulong seed in new ulong[] { 3, 4 })
        {
            var (w, detail, _, field) = TestWorlds.Get(seed);
            var contacts = new List<ObjectColumn>();
            foreach (var p in field.TownPlans())
            {
                if (p.Resource == TownPlan.River || p.Resource == TownPlan.Coast) continue;
                string at = $"{TownPlan.Resources[p.Resource]} town at {p.X:F0},{p.Z:F0}";
                bool adobe = field.TownStyle(p) == Structures.StyleAdobe;
                if (!adobe && p.Resource != TownPlan.Farm) { Assert.Empty(p.Works); continue; }
                Assert.True(p.Works.Count <= 1, at);
                foreach (var o in p.Works)
                {
                    Assert.Equal(adobe ? field.TownGin : field.TownWindmill, o.Def);
                    Assert.False(field.RiverSurface(o.X, o.Z, out _), $"{at}: mill stands in a river");
                    Assert.False(w.Sea[Cell(w, o.Z) * w.Config.Size + Cell(w, o.X)], $"{at}: mill stands in the sea");
                    Assert.Equal(field.TownStyle(p), o.Variant);
                    Assert.Null(field.ContactFault(o, contacts));
                    Assert.Null(WorldChecks.SeatFault(w, detail, field, o));
                    if (adobe) gins++; else windmills++;
                }
            }
        }
        Assert.True(windmills > 0 && gins > 0, $"{windmills} windmills, {gins} gins");
        foreach (var (id, shape) in new[] { ("windmill", ObjectPart.Windmill), ("animal-gin", ObjectPart.AnimalGin) })
            for (int v = 0; v < Structures.Styles; v++)
                Assert.NotEmpty(Structures.Layout(shape, ObjectMeshes.Key(id, 0, v)).Pieces);
    }

    [Fact]
    public void WindmillSailsTurnAboutTheHub()
    {
        string root = Stabby.Content.ContentLoader.FindContentRoot(AppContext.BaseDirectory);
        var lib = Stabby.Content.ContentLoader.LoadObjects(root, Stabby.Content.ContentLoader.LoadBiomes(root).Select(b => b.Id).ToList());
        var mill = lib.Objects.Find(o => o.Id == "windmill")!;
        var sails = mill.Parts.Find(p => p.Shape == ObjectPart.WindmillSails)!;
        Assert.Equal(Structures.WindmillAxleY / Structures.WindmillM, sails.OffsetY, 3);
        Assert.Equal(Structures.WindmillSailZ / Structures.WindmillM, sails.OffsetZ, 3);
        Assert.True(sails.Spins && sails.SpinX == 0 && sails.SpinY == 0 && sails.SpinZ > 0);
        Assert.Empty(ObjectLibrary.Validate(lib));
        for (int v = 0; v < Structures.Styles; v++)
            Assert.NotEmpty(Structures.Layout(ObjectPart.WindmillSails, ObjectMeshes.Key("windmill", 1, v)).Pieces);
        lib.Kinds.Find(k => k.Id == mill.Kind)!.SpinPixels = 0;
        Assert.Contains(ObjectLibrary.Validate(lib), e => e.Contains("spins"));
    }

    static int Cell(GeneratedWorld w, float m) => Math.Min(w.Config.Size - 1, (int)(m / w.Config.CellMeters + 0.5f));
}
