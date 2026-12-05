using Stabby.World;

namespace Stabby.World.Tests;

public class TollHouseTests
{
    [Fact]
    public void RiverTownBridgesGetATollHouseBesideTheRoad()
    {
        var (w, _, _, field) = TestWorlds.Get(5);
        var plans = field.TownPlans();
        var tolls = field.TollHouses();
        Assert.NotEmpty(tolls);
        int d = field.TollDef();
        float span = WorldChunks.Size * w.Config.CellMeters, r = field.Footprint(d) * w.Objects.Objects[d].Placement.SizeMinM;
        float off = ObjectField.RoadHalfM + ObjectField.RoadClearM + r + ObjectField.TollVergeM;
        var contacts = new List<ObjectColumn>();
        foreach (var t in tolls)
        {
            string at = $"toll at {t.X:F0},{t.Z:F0}";
            Assert.Contains(plans, p => p.Resource == TownPlan.River && field.TownStyle(p) == t.Variant && MathF.Sqrt((t.X - p.X) * (t.X - p.X) + (t.Z - p.Z) * (t.Z - p.Z)) - p.Radius <= ObjectField.TollReachM + ObjectField.TollToM + off);
            Assert.False(field.OnRoad(t.X, t.Z, r), $"{at}: stands on the road");
            Assert.True(field.RoadSide(t.X, t.Z, out _, out _) <= off + ObjectField.TollSlackM, $"{at}: too far from the road");
            int cx = Math.Min(field.ChunksAcross - 1, (int)(t.X / span)), cz = Math.Min(field.ChunksAcross - 1, (int)(t.Z / span));
            var o = Assert.Single(field.Place(cx, cz), q => q.Def == d && q.X == t.X && q.Z == t.Z);
            Assert.True(field.OnPlot(o.X, o.Z, out _), $"{at}: has no pad");
            Assert.Null(field.ContactFault(o, contacts));
        }
        foreach (var (id, shape) in new[] { ("toll-house", ObjectPart.TollHouse), ("barrier-pole", ObjectPart.BarrierPole) })
            for (int v = 0; v < Structures.Styles; v++)
                Assert.NotEmpty(Structures.Layout(shape, ObjectMeshes.Key(id, 0, v)).Pieces);
    }
}
