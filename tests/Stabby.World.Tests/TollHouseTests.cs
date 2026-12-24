using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Towns")]
[Trait("Area", "Roads")]
public class TollHouseTests
{
    [Fact]
    public void RiverTownBridgesGetATollHouseBesideTheRoad()
    {
        var pin = Mini.Fords.With("a river town toll house", p => p.Field.TollHouses().Length > 0);
        var (w, field) = (pin.W, pin.Field);
        var plans = field.TownPlans();
        var tolls = field.TollHouses();
        Assert.NotEmpty(tolls);
        int d = field.TollDef();
        float span = field.ChunkMeters, r = field.Footprint(d) * w.Objects.Objects[d].Placement.SizeMinM;
        float off = field.TollOffset(), front = field.TollFront();
        var contacts = new List<ObjectColumn>();
        foreach (var t in tolls)
        {
            string at = $"toll at {t.X:F0},{t.Z:F0}";
            Assert.Contains(plans, p => p.Resource == TownPlan.River && field.TownStyle(p) == t.Variant && MathF.Sqrt((t.X - p.X) * (t.X - p.X) + (t.Z - p.Z) * (t.Z - p.Z)) - p.Radius <= ObjectField.TollReachM + ObjectField.TollToM + off);
            Assert.False(field.OnRoad(t.X, t.Z, front), $"{at}: stands on the road");
            Assert.True(field.RoadSide(t.X, t.Z, out _, out _) <= off + ObjectField.TollSlackM, $"{at}: too far from the road");
            int cx = Math.Min(field.ChunksAcross - 1, (int)(t.X / span)), cz = Math.Min(field.ChunksAcross - 1, (int)(t.Z / span));
            var o = Assert.Single(field.ChunkOf(cx, cz, d), q => q.X == t.X && q.Z == t.Z);
            Assert.True(field.OnPlot(o.X, o.Z, out _), $"{at}: has no pad");
            Assert.Null(field.ContactFault(o, contacts));
        }
        var gates = field.TollBarriers();
        Assert.Equal(tolls.Length, gates.Length);
        int b = field.BarrierDef();
        foreach (var g in gates)
        {
            string at = $"barrier at {g.X:F0},{g.Z:F0}";
            Assert.True(field.RoadSide(g.X, g.Z, out _, out _) < 0.5f, $"{at}: not on the carriageway");
            float post = Structures.BarrierPostM * g.Size / Structures.BarrierM, ax = 1 - 2 * g.Qy * g.Qy, az = -2 * g.Qw * g.Qy;
            float sa = field.RoadSide(g.X - ax * post, g.Z - az * post, out _, out _), sb = field.RoadSide(g.X + ax * post, g.Z + az * post, out _, out _);
            var widths = field.Roads().Where(s => s.Kind != RoadSegment.Tunnel && Volcanoes.SegmentGap(g.X, g.Z, s.X0, s.Z0, s.X1, s.Z1) < 0.5f).Select(s => s.HalfWidth).ToArray();
            Assert.True(widths.Any(hw => Math.Min(sa, sb) >= hw && Math.Max(sa, sb) <= hw + 1), $"{at}: posts are {sa:F2} and {sb:F2} m from the centreline, road half widths {string.Join(", ", widths.Select(hw => hw.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)))}");
            int cx = Math.Min(field.ChunksAcross - 1, (int)(g.X / span)), cz = Math.Min(field.ChunksAcross - 1, (int)(g.Z / span));
            var o = Assert.Single(field.ChunkOf(cx, cz, b), q => q.X == g.X && q.Z == g.Z);
            Assert.Null(field.ContactFault(o, contacts));
        }
        foreach (var (id, shape) in new[] { ("toll-house", ObjectPart.TollHouse), ("barrier-pole", ObjectPart.BarrierPole) })
            for (int v = 0; v < Structures.Styles; v++)
                Assert.NotEmpty(Structures.Layout(shape, ObjectMeshes.Key(id, 0, v)).Pieces);
        PlayReadsTheStoredLists(pin);
    }

    static void PlayReadsTheStoredLists(TestWorlds.Placed pin)
    {
        var w = WorldFile.Read(WorldFile.Write(pin.W), TestWorlds.Biomes, pin.W.Materials);
        (w.Objects, w.Caves) = (pin.W.Objects, pin.W.Caves);
        w.SketchOnDemand(true);
        var detail = new TerrainDetail(w, pin.Detail.Arrays);
        w.Shed();
        var stored = pin.Field.CachesWithoutChunks();
        Assert.Equal(pin.Field.TollHouses(), stored.Tolls);
        Assert.Equal(pin.Field.TollBarriers(), stored.Barriers);
        var play = new ObjectField(w, detail, pin.Edits, w.Objects, pin.Sites).Adopt(stored);
        Assert.Same(stored.Tolls, play.TollHouses());
        Assert.Same(stored.Barriers, play.TollBarriers());
        Assert.Same(stored.OasisPools, play.OasisPools());
        var g = stored.Barriers[0];
        int cx = Math.Min(play.ChunksAcross - 1, (int)(g.X / play.ChunkMeters)), cz = Math.Min(play.ChunksAcross - 1, (int)(g.Z / play.ChunkMeters));
        Assert.Contains(g.Id, play.ChunkOf(cx, cz, g.Def).Select(o => o.Id));
        stored.Tolls = null;
        var derived = new ObjectField(w, detail, pin.Edits, w.Objects, pin.Sites).Adopt(stored);
        Assert.Empty(GenerationOnly.Measure(() => derived.TollBarriers()));
        Assert.Equal(pin.Field.TollHouses(), derived.TollHouses());
    }
}
