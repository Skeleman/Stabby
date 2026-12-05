using Stabby.World;

namespace Stabby.World.Tests;

public class TownWorksTests
{
    [Fact]
    public void RiverTownsGetAMillAndCoastTownsAQuay()
    {
        var (w, _, _, field) = TestWorlds.Get(5);
        var defs = w.Objects.Objects;
        var plans = field.TownPlans();
        Assert.Contains(plans, p => p.Resource == TownPlan.River);
        Assert.Contains(plans, p => p.Resource == TownPlan.Coast);
        var contacts = new List<ObjectColumn>();
        foreach (var p in plans)
        {
            string at = $"{TownPlan.Resources[p.Resource]} town at {p.X:F0},{p.Z:F0}";
            if (p.Resource != TownPlan.River && p.Resource != TownPlan.Coast) { Assert.Empty(p.Works); continue; }
            var o = Assert.Single(p.Works);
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

    static int Cell(GeneratedWorld w, float m) => Math.Min(w.Config.Size - 1, (int)(m / w.Config.CellMeters + 0.5f));
}
