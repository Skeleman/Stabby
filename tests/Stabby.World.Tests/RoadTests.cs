using Stabby.World;

namespace Stabby.World.Tests;

public class RoadTests
{
    [Fact]
    public void RoadsLinkTownsAndPassTheCheck()
    {
        var (w, _, edits, field) = TestWorlds.Get(TestWorlds.DefaultSeed);
        int links = field.Roads().Count(s => s.Kind != RoadSegment.Lane);
        var errors = new List<string>();
        WorldChecks.CheckRoads(w, new EditGrid(edits, w.Config.Size * w.Config.CellMeters), field, errors);
        WorldChecks.CheckTrails(w, field, errors);
        Assert.True(errors.Count == 0, string.Join("; ", errors));
        Assert.True(links > 0, "no road links");
    }

    [Fact]
    public void EveryRoadClassHasASurfaceAndBadProfilesFail()
    {
        var rd = TestWorlds.Objects.Roads;
        for (int c = 0; c < RoadDef.ClassNames.Length; c++)
        {
            var sd = rd.SurfaceOf(c);
            Assert.True(sd != null && sd.PatternIndex >= 0 && sd.GroundColor != 0, RoadDef.ClassNames[c]);
        }
        var lib = new ObjectLibrary();
        lib.Roads.Surfaces.Add(new RoadSurfaceDef { Id = "a", Pattern = "ruts" });
        lib.Roads.Surfaces.Add(new RoadSurfaceDef { Id = "a", Pattern = "gravel" });
        lib.Roads.Classes = new[] { "a", "a", "a", "b" };
        var errors = ObjectLibrary.Validate(lib);
        Assert.Contains(errors, e => e.Contains("ruts need"));
        Assert.Contains(errors, e => e.Contains("unknown pattern"));
        Assert.Contains(errors, e => e.Contains("duplicated"));
        Assert.Contains(errors, e => e.Contains("roads.classes.square"));
    }

    [Fact]
    public void RoadsAreDeterministicAndMatchThePlacedWorld()
    {
        var p = TestWorlds.Default;
        var again = new ObjectField(p.W, p.Detail, p.Edits, TestWorlds.Objects).Roads();
        Assert.Equal(p.Field.Roads(), again);
        Assert.Equal(p.Field.Roads(), p.Roads);
    }

    [Fact]
    public void RoadChunkFilterKeepsEveryObjectOnARoadAndOnlyRealObjects()
    {
        var full = TestWorlds.Default.Field;
        var near = full.Fresh(TestWorlds.Default.Edits, full.Discoveries());
        int all = 0, kept = 0, across = full.ChunksAcross;
        float span = full.ChunkMeters;
        var roadside = new bool[across * across];
        foreach (var s in full.Roads())
        {
            int steps = 1 + (int)(MathF.Sqrt((s.X1 - s.X0) * (s.X1 - s.X0) + (s.Z1 - s.Z0) * (s.Z1 - s.Z0)) / (span / 4f));
            for (int k = 0; k <= steps; k++)
            {
                int cx = (int)((s.X0 + (s.X1 - s.X0) * k / steps) / span), cz = (int)((s.Z0 + (s.Z1 - s.Z0) * k / steps) / span);
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (cx + dx >= 0 && cx + dx < across && cz + dz >= 0 && cz + dz < across) roadside[(cz + dz) * across + cx + dx] = true;
            }
        }
        var picked = Enumerable.Range(0, across * across).Where(c => roadside[c] || c % 7 == 0).ToArray();
        var wholes = new ObjectInstance[picked.Length][];
        var parts = new ObjectInstance[picked.Length][];
        System.Threading.Tasks.Parallel.For(0, picked.Length, k => { int c = picked[k]; wholes[k] = full.Chunk(c % across, c / across); parts[k] = near.ChunkNearRoads(c % across, c / across); });
        for (int k = 0; k < picked.Length; k++)
        {
            var whole = wholes[k];
            var part = parts[k];
            var keys = new HashSet<(int, float, float)>(whole.Select(o => (o.Def, o.X, o.Z)));
            foreach (var o in part) Assert.Contains((o.Def, o.X, o.Z), keys);
            var have = new HashSet<(int, float, float)>(part.Select(o => (o.Def, o.X, o.Z)));
            foreach (var o in whole)
                if (full.Library.Objects[o.Def].Placement.Cave <= 0 && full.OnRoad(o.X, o.Z, full.Footprint(o.Def) * o.Size)) { Assert.Contains((o.Def, o.X, o.Z), have); }
            all += whole.Length; kept += part.Length;
        }
        Assert.True(kept < all, "the road filter dropped nothing");
    }

    [Fact]
    public void BridgesRefuseDryAndOverlongSpans()
    {
        var (_, _, _, field) = TestWorlds.Get(TestWorlds.DefaultSeed);
        var dry = field.Roads().Where(s => s.Kind == RoadSegment.Dirt).OrderByDescending(s => (s.X1 - s.X0) * (s.X1 - s.X0) + (s.Z1 - s.Z0) * (s.Z1 - s.Z0)).First();
        Assert.NotNull(field.BridgeFault(dry.X0, dry.Z0, dry.X1, dry.Z1, out _, out _, out _));
        float far = TestWorlds.Objects.Roads.SpanM + 10f;
        Assert.Equal("spans too far", field.BridgeFault(dry.X0, dry.Z0, dry.X0 + far, dry.Z0, out _, out _, out _));
    }

    [Fact]
    public void BridgesStandAtLeastTheSpacingApartUnlessTheyShareACrossing()
    {
        var (_, _, _, field) = TestWorlds.Get(TestWorlds.DefaultSeed);
        var segs = field.Roads();
        Assert.Null(ObjectField.CrowdedBridges(segs, ObjectField.BridgeCheckM));
        var a = new RoadSegment { X0 = 1000f, Z0 = 1000f, X1 = 1040f, Z1 = 1000f, Kind = RoadSegment.Bridge };
        var twin = new RoadSegment { X0 = 1040f, Z0 = 1000f, X1 = 1000f, Z1 = 1000f, Kind = RoadSegment.Bridge };
        var near = new RoadSegment { X0 = 1000f, Z0 = 1080f, X1 = 1040f, Z1 = 1080f, Kind = RoadSegment.Bridge };
        var far = new RoadSegment { X0 = 1000f, Z0 = 1200f, X1 = 1040f, Z1 = 1200f, Kind = RoadSegment.Bridge };
        Assert.Null(ObjectField.CrowdedBridges(new[] { a, twin, far }, ObjectField.BridgeCheckM));
        Assert.NotNull(ObjectField.CrowdedBridges(new[] { a, near }, ObjectField.BridgeCheckM));
    }

    [Fact]
    public void StairSegmentsNeverExceedTheStairGrade()
    {
        var (_, _, _, field) = TestWorlds.Get(7);
        var stairs = field.Roads().Where(s => s.Kind == RoadSegment.Stairs).ToArray();
        Assert.NotEmpty(stairs);
        foreach (var s in stairs)
        {
            Assert.True(ObjectField.IsTrail(s));
            Assert.Null(field.RoadFault(s.X0, s.Z0, s.X1, s.Z1, out bool ford, ObjectField.StairGrade));
            Assert.False(ford);
            Assert.NotNull(field.RoadFault(s.X0, s.Z0, s.X1, s.Z1, out _, ObjectField.TrailGrade));
        }
    }

    [Fact]
    public void RoadTunnelsOnSeed1At1024AreWalkableAndMeetTheirRoads()
    {
        var p = TestWorlds.Place(1, 1024);
        var roads = p.Roads;
        var errors = new List<string>();
        WorldChecks.CheckRoadTunnels(p.W, p.Detail, p.Edits, p.Graphs, roads, errors);
        Assert.True(errors.Count == 0, string.Join("; ", errors));
        Assert.True(roads.Any(s => s.Kind == RoadSegment.Tunnel), "seed 1 at 1024 should bore a tunnel; the default world and most 2048 seeds have none");
    }
    [Fact]
    public void RoughGroundCostsRoadsAndShowsItsObstacles()
    {
        var p = TestWorlds.Default;
        var kinds = TestWorlds.Objects.Roads.Rough.Kinds;
        var sites = p.Field.RoughSiteList();
        Assert.NotEmpty(sites);
        var (x0, z0, r0, _) = sites[0];
        Assert.True(p.Field.RoughCost(x0 - r0, z0, x0 + r0, z0) > 0);
        Assert.Equal(0f, p.Field.RoughCost(x0 - r0, z0 + r0 + 1, x0 + r0, z0 + r0 + 1));
        float span = WorldChunks.Size * p.W.Config.CellMeters;
        int shown = 0;
        float reach = TestWorlds.Objects.Roads.Rough.ReachM;
        foreach (var (x, z, r, k) in sites)
        {
            if (!p.Field.OnRoad(x, z, r + reach)) continue;
            int cx = (int)(x / span), cz = (int)(z / span);
            bool any = false;
            for (int dz = -1; dz <= 1 && !any; dz++)
                for (int dx = -1; dx <= 1 && !any; dx++)
                {
                    if (cx + dx < 0 || cz + dz < 0 || cx + dx >= p.Field.ChunksAcross || cz + dz >= p.Field.ChunksAcross) continue;
                    foreach (var o in p.Field.Chunk(cx + dx, cz + dz))
                        if (kinds[k].Objects.Contains(TestWorlds.Objects.Objects[o.Def].Id) && (o.X - x) * (o.X - x) + (o.Z - z) * (o.Z - z) <= r * r) { any = true; break; }
                }
            if (any && ++shown >= 3) break;
        }
        Assert.True(shown >= 3, $"only {shown} rough sites show an obstacle of their kind");
    }
}
