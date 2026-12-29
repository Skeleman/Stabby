using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Towns")]
public class TownWorksTests
{
    [Fact]
    public void RiverTownsGetAMillAndCoastTownsAQuay()
    {
        var pin = Mini.Main.With("a river town and a coast town", p => p.Field.TownPlans().Any(t => t.Resource == TownPlan.River) && p.Field.TownPlans().Any(t => t.Resource == TownPlan.Coast));
        var (w, field) = (pin.W, pin.Field);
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
            var o = Assert.Single(p.Works, m => m.Def != mark && !field.IsTownGate(m.Def));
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
            foreach (var m in p.Works) Assert.False(field.Unpadded(m), $"{at}: {defs[m.Def].Id} at {m.X:F0},{m.Z:F0} is planned but not placed");
        }
        Assert.Contains(plans, p => p.Works.Exists(m => m.Def == mark && Structures.LandmarkKindOf(m.Variant) == Structures.Lighthouse));
        foreach (var (id, shape) in new[] { ("water-mill", ObjectPart.WaterMill), ("quay", ObjectPart.Quay) })
            for (int v = 0; v < Structures.Styles; v++)
                Assert.NotEmpty(Structures.Layout(shape, ObjectMeshes.Key(id, 0, v)).Pieces);
    }

    [Fact]
    public void WorksFollowTheTownResourceAndStyle()
    {
        Assert.Equal("water-mill", ObjectField.WorkFor(TownPlan.River, true));
        Assert.Equal("quay", ObjectField.WorkFor(TownPlan.Coast, true));
        Assert.Equal("windmill", ObjectField.WorkFor(TownPlan.Farm, false));
        Assert.Equal("animal-gin", ObjectField.WorkFor(TownPlan.Farm, true));
        Assert.Equal("animal-gin", ObjectField.WorkFor(TownPlan.Mine, true));
        foreach (int r in new[] { TownPlan.Mine, TownPlan.Crossroads, TownPlan.Pass, TownPlan.Height }) Assert.Null(ObjectField.WorkFor(r, false));
        foreach (int r in new[] { TownPlan.Pass, TownPlan.Height }) Assert.Null(ObjectField.WorkFor(r, true));
    }

    [Fact]
    public void DryFarmTownsGetAWindmillAndAdobeTownsAGin()
    {
        int windmills = 0, gins = 0;
        foreach (var pin in new[] { Mini.Farm.At(1), Mini.DryFarm.At(1) })
        {
            var (w, detail, field) = (pin.W, pin.Detail, pin.Field);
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

    static int Cell(GeneratedWorld w, float m) => Math.Min(w.Config.Size - 1, (int)(m / w.Config.CellMeters + 0.5f));
}
