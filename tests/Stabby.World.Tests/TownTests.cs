using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Towns")]
public class TownTests
{
    static readonly ObjectLibrary Objects = TestWorlds.Objects;
    static readonly Lazy<Sandbox[]> Hamlets = new(() => Built(0f)), HillHamlets = new(() => Built(8f));

    static Sandbox[] Built(float degrees)
    {
        var boxes = new Sandbox[4];
        Parallel.For(0, boxes.Length, k => { boxes[k] = Sandbox.Town(degrees, seed: (ulong)k + 1); _ = boxes[k].Place; });
        return boxes;
    }

    static IEnumerable<(ObjectField field, TownPlan p)> Towns(params Mini[] worlds) => Mini.Each(worlds).SelectMany(w => w.Place.Field.TownPlans().Select(p => (w.Place.Field, p)));

    [Fact]
    public void TownsPlaceTheirSitesAndPassTheCheck()
    {
        var (w, _, edits, field) = Mini.Main.At(1);
        var plans = field.TownPlans();
        Assert.True(plans.Length <= field.Towns.Count, $"{plans.Length} towns from {field.Towns.Count} landmarks");
        var errors = new List<string>();
        WorldChecks.CheckTowns(w, new EditGrid(edits, w.Config.Size * w.Config.CellMeters), field, errors);
        Assert.True(errors.Count == 0, string.Join("; ", errors));
        foreach (var p in plans)
        {
            if (p.Tier >= 1) Assert.Contains(p.Members, m => Objects.Objects[m.Def].Id == "well");
            if (p.Tier >= 2) Assert.Contains(p.Members, m => field.IsYardWall(m.Def));
            Assert.True(p.Members.Count(m => Objects.Objects[m.Def].Id == "house") >= 2, $"town at {p.X:F0},{p.Z:F0} has {p.Members.Count} sites");
        }
        Assert.True(plans.Length >= 4, $"{plans.Length} towns");
        const float mid = 200f, shore = 55f, moat = 100f;
        static float Out(float x, float z) => MathF.Sqrt((x - mid) * (x - mid) + (z - mid) * (z - mid)) - shore;
        var isle = Sandbox.Ground((x, z) => Out(x, z) is > 0f and < moat ? 0f : Out(x, z) > 0f ? 5f : 7f, "temperate-forest", spanM: 2f * mid);
        isle.W.Sketch.Landmarks.Add(new LandmarkSketch { Kind = "town", X = isle.Size * 0.5f, Y = isle.Size * 0.5f });
        var hits = Fallbacks.Measure(() => _ = isle.Place);
        var small = Assert.Single(isle.Place.Field.TownPlans());
        Assert.True(small.Tier < 2 && hits[Fallbacks.TownShort] > 0, $"a {shore} m island holds a tier {small.Tier} town after {hits[Fallbacks.TownShort]} tiers found too little land");
        const float cone = 240f, foot = 80f;
        var flank = Sandbox.Ground((x, z) => MathF.Abs(x - mid) < 180f && MathF.Abs(z - mid + 65f) < 20f ? 0f : 7f, "temperate-forest", spanM: 2f * mid);
        foreach (float off in new[] { 30f, 120f }) flank.W.Sketch.Landmarks.Add(new LandmarkSketch { Kind = "town", X = (foot + off) / Sandbox.CellMeters, Y = flank.Size * 0.5f });
        flank.W.Sketch.Volcanoes.Add(new VolcanoSketch { X = foot - cone, Z = mid, Ro = cone });
        Assert.NotEmpty(flank.Place.Field.TownPlans());
        Assert.DoesNotContain(WorldChecks.VolcanoFaults(flank.W, flank.Place.Field), f => f.Contains("overlaps a town", StringComparison.Ordinal));
    }

    [Fact]
    public void OutlineFollowsShortenedRays()
    {
        var p = new TownPlan { X = 100, Z = 100, Ux = 1, Uz = 0, Radius = 50, WallM = 40, Edge = new float[TownPlan.Rays] };
        for (int k = 0; k < TownPlan.Rays; k++) p.Edge[k] = k >= 3 && k <= 5 ? 20 : 50;
        p.Edge[12] = 35;
        Assert.True(p.Inside(130, 100, 5));
        Assert.False(p.Inside(100, 130, 0));
        Assert.True(p.Inside(100, 115, 0));
        Assert.Equal(20, p.WallAt(4));
        Assert.Equal(50, p.WallAt(0));
        Assert.Equal(35, p.WallAt(12));

        Array.Fill(p.Edge, 4f);
        foreach (var (d, k) in new[] { (23f, 1), (25f, 3), (40f, 4) })
        {
            p.Ray(k, d, out float x, out float z);
            p.Take(x, z, 4f, 0.5f);
            Assert.True(p.Inside(x, z, 4f));
        }
        Assert.InRange(p.Edge.Max(), 44f, 45f);

        foreach (var (d, k) in new[] { (70f, 3), (58f, 8) })
        {
            float Grown(Action<float, float> take)
            {
                Array.Fill(p.Edge, 50f);
                p.Ray(k, d, out float x, out float z);
                take(x, z);
                Assert.True(p.Inside(x, z, 4f));
                Assert.All(p.Edge, e => Assert.True(e >= 50f));
                return p.Edge.Sum() - 50f * TownPlan.Rays;
            }
            float wide = Grown((x, z) => p.Take(x, z, 4f, 0.5f)), lean = Grown((x, z) => p.TakeLean(x, z, 4f, 0.5f));
            Assert.True(lean > 0f && lean < wide, $"the lean outline grows {lean} m at ray {k}, the plain one {wide} m");
        }

        Array.Fill(p.Edge, 100f);
        (p.Edge[3], p.Edge[4], p.Edge[5], p.Edge[9]) = (30f, 20f, 30f, 88f);
        p.Bridge();
        for (int k = 0; k < TownPlan.Rays; k++)
        {
            Assert.True(p.Edge[k] >= p.Straight(k) - WorldChecks.TownOutlineSlackM, $"ray {k} still folds");
            if (k is < 3 or > 5) Assert.Equal(k == 9 ? 88f : 100f, p.Edge[k]);
        }
        Assert.InRange(p.Edge[4], 45f, 70.7f);

        p.Arrivals = [0, 0];
        p.LaneClass = [StreetClass.Lane, StreetClass.Lane, StreetClass.Main, StreetClass.Lane];
        foreach (var (branch, road) in new[] { (20f, true), (10f, false) })
        {
            p.Lanes = [0, 0, 10, 0, 10, 0, 20, 0, 20, 0, 30, 0, branch, 0, branch, 9];
            Assert.Equal([road, road, true, false], Enumerable.Range(0, 4).Select(p.GateRoad));
        }

        Assert.False(ObjectField.LegsCross(0, 0, 10, 0, 5, 0.1f, 5, 10, out _, out _, -1e-3f));
        Assert.False(ObjectField.LegsCross(0, 0, 10, 0, 5, -0.02f, 5, 10, out _, out _));
        Assert.True(ObjectField.LegsCross(0, 0, 10, 0, 5, -0.02f, 5, 10, out _, out _, -1e-3f), "a leg that ends just past a lane is not joined to it");
    }

    [Fact]
    public void EachTownRaisesOneLandmarkOnHighCentralGround()
    {
        int mark = Objects.Objects.FindIndex(o => o.Id == "town-landmark"), high = 0, central = 0, plans = 0;
        foreach (var (w, detail, _, field) in Mini.Main.All.Concat(Mini.Fords.All).Concat(Mini.Seeded.All))
        {
            foreach (var p in field.TownPlans())
            {
                int i = p.Members.FindIndex(m => m.Def == mark);
                if (i < 0 && p.Works.Exists(m => m.Def == mark)) continue;
                Assert.True(i >= 0, $"town at {p.X:F0},{p.Z:F0} has no landmark");
                Assert.InRange(p.MemberDistricts[i], 0, ObjectIds.NoDistrict - 1);
                int kind = Structures.LandmarkKindFor(p.Resource, p.Tier);
                Assert.Equal(kind, Structures.LandmarkKindOf(p.Members[i].Variant));
                float cm = w.Config.CellMeters, g = ObjectField.GroundAt(detail, cm, p.Members[i].X, p.Members[i].Z);
                int below = p.Members.Count(m => m.Def != mark && ObjectField.GroundAt(detail, cm, m.X, m.Z) < g);
                if (2 * below >= p.Members.Count - 1) high++;
                float lx = p.Members[i].X - p.X, lz = p.Members[i].Z - p.Z;
                int farther = p.Members.Count(m => m.Def != mark && (m.X - p.X) * (m.X - p.X) + (m.Z - p.Z) * (m.Z - p.Z) > lx * lx + lz * lz);
                plans++;
                if (2 * farther >= p.Members.Count - 1) central++;
            }
        }
        Assert.True(2 * high >= plans, $"{high} of {plans} landmarks stand above most of their town");
        Assert.True(4 * central >= 3 * plans, $"{central} of {plans} plaza landmarks stand nearer the centre than most of their town");
    }

    [Fact]
    public void NeighbourHousesDrawDifferentKitsFromOneFamily()
    {
        int house = Objects.Objects.FindIndex(o => o.Id == "house"), pairs = 0;
        foreach (var p in Hamlets.Value.SelectMany(b => b.Place.Field.TownPlans()))
        {
            var homes = p.Members.Where(m => m.Def == house).ToList();
            var family = Objects.FamilyOf(Structures.StyleOfHouse(homes[0].Variant));
            foreach (var m in homes)
            {
                Assert.Equal(family, Objects.FamilyOf(Structures.StyleOfHouse(m.Variant)));
                var n = homes.Where(o => o.X != m.X || o.Z != m.Z).OrderBy(o => (o.X - m.X) * (o.X - m.X) + (o.Z - m.Z) * (o.Z - m.Z)).First();
                Assert.True(n.Variant != m.Variant, $"houses at {m.X:F0},{m.Z:F0} and {n.X:F0},{n.Z:F0} share kit {m.Variant}");
                pairs++;
            }
        }
        Assert.True(pairs >= 8, $"{pairs} neighbour pairs");
    }

    internal static bool PoorSite(TestWorlds.Placed p, out int poor)
    {
        poor = 0;
        var mouths = p.Field.MineMouths();
        if (mouths.Count == 0) return false;
        int mine = p.Field.SiteQuality(mouths[0].x, mouths[0].z, 0, out int at, out _, out _);
        if (at != TownPlan.Mine) return false;
        float worldM = p.W.Config.Size * p.W.Config.CellMeters;
        for (float x = 250; x < worldM; x += 500)
            for (float z = 250; z < worldM; z += 500)
            {
                poor = p.Field.SiteQuality(x, z, 0, out int r, out _, out _);
                if (r != TownPlan.Mine && poor == mine - ObjectField.TownMineQ) return true;
            }
        return false;
    }

    [Fact]
    public void MinesRaiseSiteQualityAndTownsRecordTheirResource()
    {
        var at = Mini.Main.With("a mine town and a poor site of the same quality", p => p.Field.TownPlans().Any(t => t.Resource == TownPlan.Mine) && PoorSite(p, out _));
        var (w, field) = (at.W, at.Field);
        var mouths = field.MineMouths();
        Assert.NotEmpty(mouths);
        var (mx, mz, _, _) = mouths[0];
        int mine = field.SiteQuality(mx, mz, 0, out int res, out float ax, out float az);
        Assert.Equal(TownPlan.Mine, res);
        Assert.True(ax == mx && az == mz, $"mine site recorded adit {ax:F0},{az:F0}, not {mx:F0},{mz:F0}");
        Assert.True(PoorSite(at, out int poor), "no resource-poor site of otherwise equal quality");
        Assert.True(mine > poor, $"mine site {mine} vs poor site {poor}");
        var plans = field.TownPlans();
        Assert.All(plans, p => Assert.InRange(p.Resource, 0, TownPlan.Resources.Length - 1));
        Assert.Contains(plans, p => p.Resource == TownPlan.Mine);
        foreach (var p in plans)
        {
            bool near = mouths.Exists(a => (a.x - p.X) * (a.x - p.X) + (a.z - p.Z) * (a.z - p.Z) < ObjectField.TownMineM * ObjectField.TownMineM);
            Assert.True(near == (p.Resource == TownPlan.Mine), $"town at {p.X:F0},{p.Z:F0} records {TownPlan.Resources[p.Resource]} with mine nearby {near}");
            if (p.Resource == TownPlan.Mine) Assert.Contains(mouths, a => a.x == p.MineX && a.z == p.MineZ);
        }
    }

    internal static int[] Reasons(TestWorlds.Placed p)
    {
        var (w, field) = (p.W, p.Field);
        float worldM = w.Config.Size * w.Config.CellMeters;
        var seen = new int[TownPlan.Resources.Length];
        for (float x = 125; x < worldM; x += 250)
            for (float z = 125; z < worldM; z += 250)
            {
                field.SiteQuality(x, z, 0, out int r, out _, out _);
                seen[r]++;
            }
        return seen;
    }

    internal static HashSet<int> CivicRoles(TownPlan p) => p.Members.Where(m => Objects.Objects[m.Def].Parts[0].Shape == ObjectPart.TownBuilding).Select(m => m.Variant / Structures.Styles).ToHashSet();

    [Fact]
    public void HighGroundAndFertileSoilBecomeTownReasons()
    {
        var seen = Reasons(Mini.Main.With("high-ground and farmland town sites", p => Reasons(p) is var r && r[TownPlan.Pass] + r[TownPlan.Height] > 0 && r[TownPlan.Farm] > 0));
        Assert.True(seen[TownPlan.Pass] + seen[TownPlan.Height] > 0, "no pass or high-ground site");
        Assert.True(seen[TownPlan.Farm] > 0, "no farmland site");
        Assert.Equal(Structures.LandmarkKind(1), Structures.LandmarkKindFor(TownPlan.Height, 1));
        Assert.Equal(Structures.MarketHall, Structures.LandmarkKindFor(TownPlan.Farm, 1));
    }

    [Fact]
    public void HouseDoorsFaceTheLane()
    {
        const float CornerM = 6f;
        int house = Objects.Objects.FindIndex(o => o.Id == "house"), seen = 0;
        var plans = Hamlets.Value.Concat(HillHamlets.Value).SelectMany(b => b.Place.Field.TownPlans().Select(p => (b.Place.Field, p))).ToList();
        foreach (var (field, p) in plans)
            foreach (var m in p.Members)
            {
                if (m.Def != house) continue;
                seen++;
                field.DoorSpot(m, out float x, out float z);
                float fx = 2 * (m.Qx * m.Qz + m.Qw * m.Qy), fz = 1 - 2 * (m.Qx * m.Qx + m.Qy * m.Qy);
                float reach = p.LaneGap(x, z, out float qx, out float qz) + CornerM, met = 0f;
                while (met < reach && p.LaneGap(x + fx * met, z + fz * met, out _, out _) > 0.5f) met += 0.5f;
                Assert.True(met < reach, $"house at {m.X:F0},{m.Z:F0} with its door at {x:F0},{z:F0} faces {fx:F2},{fz:F2} and meets no lane in {reach:F1} m, nearest lane point {qx:F0},{qz:F0}");
            }
        Assert.True(seen > 0, "no house placed");
        foreach (var (field, p) in plans)
            for (int k = 0; k < p.Lanes.Length; k += 4)
            {
                float x = 0.5f * (p.Lanes[k] + p.Lanes[k + 2]), z = 0.5f * (p.Lanes[k + 1] + p.Lanes[k + 3]);
                Assert.True(field.Roads().Any(r => ObjectField.PointSegment2(x, z, r.X0, r.Z0, r.X1, r.Z1) < 0.01f), $"the plan of the town at {p.X:F0},{p.Z:F0} keeps a lane at {x:F0},{z:F0} that no road was laid for");
            }
    }

    [Fact]
    public void TownsAreDeterministicAcrossFields()
    {
        int towns = 0;
        foreach (var box in Hamlets.Value.Concat(HillHamlets.Value))
        {
            Assert.Null(WorldChecks.PlanFault(box.Place.Field, new ObjectField(box.W, box.Detail, box.Place.Edits, Objects)));
            towns += box.Place.Field.TownPlans().Length;
        }
        Assert.True(towns > 0, "no town in any of the boxes");
    }

    [Fact]
    public void SlopingTownsLevelTheirFieldsAndGardens()
    {
        int sown = 0, fields = 0, strips = 0, stepped = 0;
        foreach (var box in HillHamlets.Value)
        {
            var (w, field) = (box.W, box.Place.Field);
            var beds = Beds(field);
            fields += beds.fields; strips += beds.strips; stepped += beds.stepped;
            foreach (var o in Enumerable.Range(0, field.ChunksAcross * field.ChunksAcross).SelectMany(c => field.Chunk(c % field.ChunksAcross, c / field.ChunksAcross)))
            {
                if (!field.IsSown(o)) continue;
                sown++;
                Assert.True(field.OnPlot(o.X, o.Z, out float top), $"crop at {o.X:F0},{o.Z:F0} stands off its plot");
                Assert.Equal(top - w.Objects.Objects[o.Def].Placement.Sink * o.Size, o.Y, 3);
            }
        }
        Assert.True(sown > 0 && fields > 0 && strips > 1 && stepped > 0, $"hillside hamlets hold {sown} crops, {fields} fields, {strips} strips, {stepped} stepped");
        NoCropGrowsInABrook(Sandbox.Town(8f));
        GateStandsOnABedWhereTheRoadCrossesAHillside(Sandbox.Town(24f));
        StreetsBanksAndLanternsMeetOnASlope();
        ATownUnderASteepBrowGetsTheWallItAsksFor();
        var beach = Sandbox.Town(seed: 4, shoreM: 40f, sandM: 1.9f);
        var shore = beach.Place.Field;
        int bush = Objects.Objects.FindIndex(o => o.Id == "bush");
        Assert.Contains(shore.TownPlans().SelectMany(p => p.Plots), q => q.Tilled && !shore.Rooted(bush, 0.5f * (q.Ax + q.Bx), 0.5f * (q.Az + q.Bz), shore.GroundAt(0.5f * (q.Ax + q.Bx), 0.5f * (q.Az + q.Bz))));
        var errors = new List<string>();
        WorldChecks.CheckTowns(beach.W, new EditGrid(beach.Place.Edits, beach.Span), shore, errors);
        Assert.Empty(errors);
        var wide = shore.TownPlans().First();
        for (int k = 0; k < TownPlan.Rays; k++) wide.Edge[k] *= 3f;
        WorldChecks.CheckTowns(beach.W, new EditGrid(beach.Place.Edits, beach.Span), shore, errors);
        Assert.Contains(errors, f => f.Contains("outline area is", StringComparison.Ordinal));
    }

    static void GateStandsOnABedWhereTheRoadCrossesAHillside(Sandbox box)
    {
        const float reach = 40f, probe = 5f;
        var stage = Features.Natural(box.W, box.Detail, Features.Rock(box.W, box.Detail));
        stage.Towns = [];
        var field = ObjectField.ManMade(box.W, box.Detail, stage);
        int town = Objects.Towns.FindIndex(t => t.Tier == ObjectField.TownWallTier);
        float mid = 0.5f * box.Span, gx = field.GroundAt(mid + probe, mid) - field.GroundAt(mid - probe, mid), gz = field.GroundAt(mid, mid + probe) - field.GroundAt(mid, mid - probe), l = MathF.Sqrt(gx * gx + gz * gz);
        float ux = -gz / l, uz = gx / l, ax = mid + reach * ux, az = mid + reach * uz;
        var p = new TownPlan
        {
            Town = town, Tier = ObjectField.TownWallTier, X = mid, Z = mid, Ux = ux, Uz = uz, Radius = reach, WallM = reach, LaneWidthM = Objects.Towns[town].LaneWidthM,
            Edge = Enumerable.Repeat(reach, TownPlan.Rays).ToArray(), Lanes = [mid, mid, ax, az], LaneClass = [StreetClass.Main], Arrivals = [ax, az],
        };
        int post = Objects.Objects.FindIndex(o => o.Id == "post-lantern");
        for (int k = 0; k < 4; k++)
        {
            float along = 0.6f * reach * (k < 2 ? 1f : -1f), across = 0.6f * reach * (k % 2 == 0 ? 1f : -1f), x = mid + along * ux - across * uz, z = mid + along * uz + across * ux;
            p.Members.Add(new ObjectInstance { Def = post, X = x, Y = field.GroundAt(x, z), Z = z, Size = 1f });
        }
        field.Finish(p, 1, []);
        var gates = field.GatesOf(p);
        Assert.True(p.GateM > 0f && gates.Count == 1, $"{gates.Count} gates on a {l / (2f * probe):P0} slope");
        Assert.Null(field.WallFault(p) ?? field.WallGap(p) ?? field.GateFault(p));
        Assert.Equal(field.GroundAt(gates[0].X, gates[0].Z), gates[0].Y, 3);
        Assert.Contains(p.Plots, q => q.Footing);
        p.Plots = p.Plots.Where(q => !q.Footing).ToArray();
        Assert.Contains("whose pier fails: too steep", field.GateFault(p), StringComparison.Ordinal);
    }

    static void ATownUnderASteepBrowGetsTheWallItAsksFor()
    {
        const int homes = 16, tier = ObjectField.TownWallTier - 1, market = 1;
        const float brow = 50f, riseM = 80f;
        float span = TownGround.Tiers[tier].SpanM, mid = 0.5f * span;
        float tilt = MathF.Tan(float.DegreesToRadians(3f));
        var box = Sandbox.Ground((x, z) => Sandbox.BaseM + tilt * x + Math.Clamp(z - mid - brow, 0f, riseM), "temperate-forest", spanM: span, seed: 13);
        box.W.Sketch.Landmarks.Add(new LandmarkSketch { Kind = "town", X = box.Size * 0.5f, Y = box.Size * 0.5f });
        ulong key = TownStreets.Key(box.W, 0);
        var stage = Features.Natural(box.W, box.Detail, Features.Rock(box.W, box.Detail));
        stage.Towns = [];
        var field = ObjectField.ManMade(box.W, box.Detail, stage);
        TownPlan p = null!;
        var hits = Fallbacks.Measure(() => field.LayTown(Objects.Towns.FindIndex(t => t.Tier == tier), 0, key, mid, mid, homes, TownGround.Tiers[tier].Rings, TownGround.Arrivals(key, tier, 0f), market, [], out _, out p));
        Assert.True(p.WallAsked && p.GateM > 0f && hits[Fallbacks.WallsRelaid] > 0, $"a town of {homes} homes {brow} m below a steep slope asks for a wall: {p.WallAsked}, gate {p.GateM} m, laid again {hits[Fallbacks.WallsRelaid]} times");
        Assert.Null(field.WallGap(p) ?? field.WallFault(p) ?? field.GateFault(p));
    }

    static void StreetsBanksAndLanternsMeetOnASlope()
    {
        const float span = 135f, mid = 0.5f * span, reach = 50f, bankHalf = 4.5f;
        int town = Objects.Towns.FindIndex(t => t.Tier == ObjectField.TownWallTier), post = Objects.Objects.FindIndex(o => o.Id == "post-lantern");
        float wide = Objects.Towns[town].LaneWidthM;
        foreach (var (degrees, lanes) in new (float, float[])[] { (10f, [0, 0, -6, -10.5f, 0, 0, 10.5f, -6, 0, 0, -1, 4, -1, 4, 2, 15.5f]), (12f, [0, 0, -11.5f, 3, 0, 0, -6, -10.5f, 0, 0, 3, 3, 3, 3, 15, 3]) })
        {
            var (_, edits, field, _) = Laid(degrees, 0f, StreetClass.Lane, lanes, (_, _) => { });
            Assert.DoesNotContain(WorldChecks.StreetFaults(new EditGrid(edits, span), field), f => f.Step > WorldChecks.StreetStepMost);
        }
        const float armX = 0.5f, armZ = 0.866f;
        var (_, tee, _, _) = Laid(6f, 0f, StreetClass.Lane, [-14, 0, 0, 0, 0, 0, 14, 0, 0, 0, 2f * armX, 2f * armZ, 2f * armX, 2f * armZ, 16f * armX, 16f * armZ], (_, _) => { });
        Assert.All(Enumerable.Range(0, 60), i => Assert.Contains(tee, e => e.PadRoad && !e.Tread && e.Kind == FeatureEdit.Carve && e.PadGap(mid + 0.2f * i * armX, mid + 0.2f * i * armZ, out _) <= 0f));
        const float strip = 0.4f, climb = 0.3f;
        var (_, bare, climbing, _) = Laid(8f, 90f, StreetClass.Lane, [-15, 0, 15, 0], (_, _) => { });
        int steep = Array.FindIndex(climbing.Roads(), r => r.Kind == RoadSegment.Lane);
        var lane = climbing.Roads()[steep];
        float inside = lane.HalfWidth + ObjectField.LaneBenchEdgeM;
        FeatureEdit[] beds = [.. bare, Bed(0f, inside), Bed(inside + strip, strip)];
        var steps = climbing.Fresh(beds, []).TreadEdits();
        Assert.False(Climbs(steps));
        Assert.True(Climbs(steps.Where(e => MathF.Abs(e.Az - mid) < inside)));
        var (shore, banked, beside, chain) = Laid(4f, 105f, StreetClass.Waterside, [-12, 0, -6, 0, -6, 0, -2, -3], (box, p) => p.Plots = [Bank(box, -12f, 0f, -1.8f, 0f), Bank(box, -9.4f, 2.5f, -2f, -3f)]);
        var errors = new List<string>();
        WorldChecks.CheckTowns(shore.W, new EditGrid(banked, span), beside, errors);
        errors.AddRange(WorldChecks.BankFaults(new EditGrid(banked, span), beside, chain));
        Assert.Equal(2, banked.Count(e => e.Bank && e.Kind == FeatureEdit.Carve));
        Assert.DoesNotContain(errors, f => f.Contains("off level", StringComparison.Ordinal) || f.Contains("water edge", StringComparison.Ordinal));
        List<string> found = [];
        var (_, _, lit, _) = Laid(20f, 0f, StreetClass.Lane, [-15, 0, 15, 0], (box, p) =>
        {
            var lamp = new ObjectInstance { Def = post, X = mid - 12f, Z = mid + 0.5f * wide - 0.2f, Size = 1f };
            ObjectField.SeatRange(box.Detail, box.W.Config.CellMeters, ObjectField.Seats(Objects.Objects[post]), lamp, out lamp.Y, out _);
            p.Members.Add(lamp);
        }, found);
        Assert.Contains(lit.Chunk(0, 0), o => o.Def == post);
        Assert.DoesNotContain(found, f => f.Contains("is not grounded", StringComparison.Ordinal));

        bool Climbs(IEnumerable<FeatureEdit> treads) => WorldChecks.StreetFaults(new EditGrid([.. beds, .. treads], span), climbing).Exists(f => f.Climbs);

        FeatureEdit Bed(float off, float half)
        {
            float x0 = 0.8f * lane.X0 + 0.2f * lane.X1, x1 = 0.2f * lane.X0 + 0.8f * lane.X1, level = climbing.GroundAt(mid, mid);
            return new FeatureEdit
            {
                Kind = FeatureEdit.Carve, Shape = FeatureEdit.Pad, R = 0.5f, T = ObjectField.PadBatterM, W = half, P = steep + 1,
                Ax = x0, Az = mid + off, Ay = level + climb * (x0 - mid), Bx = x1, Bz = mid + off, By = level + climb * (x1 - mid),
            };
        }

        FeatureEdit Bank(Sandbox box, float x0, float z0, float x1, float z1)
        {
            float dx = x1 - x0, dz = z1 - z0, off = (0.5f * wide + ObjectField.PadRoadM + ObjectField.PadWallM + 0.15f + bankHalf) / MathF.Sqrt(dx * dx + dz * dz);
            float Level(float x, float z) => ObjectField.GroundAt(box.Detail, box.W.Config.CellMeters, mid + x, mid + z);
            return new FeatureEdit
            {
                Kind = FeatureEdit.Carve, Shape = FeatureEdit.Pad, R = 0.5f, T = ObjectField.PadBatterM, W = bankHalf, F = FeatureEdit.PadBank,
                Ax = mid + x0 - dz * off, Az = mid + z0 + dx * off, Ay = Level(x0, z0), Bx = mid + x1 - dz * off, Bz = mid + z1 + dx * off, By = Level(x1, z1),
            };
        }

        (Sandbox, FeatureEdit[], ObjectField, TownPlan) Laid(float degrees, float turn, StreetClass kind, float[] lanes, Action<Sandbox, TownPlan> fill, List<string>? faults = null)
        {
            float grade = MathF.Tan(float.DegreesToRadians(degrees)), c = MathF.Cos(float.DegreesToRadians(turn)), s = MathF.Sin(float.DegreesToRadians(turn));
            var box = Sandbox.Ground((x, z) => Sandbox.BaseM + grade * ((z - mid) * c + (x - mid) * s), "temperate-forest", spanM: span);
            var plan = new TownPlan
            {
                Town = town, Tier = ObjectField.TownWallTier, X = mid, Z = mid, Ux = 1f, Radius = reach, WallM = reach, LaneWidthM = wide, Edge = Enumerable.Repeat(reach, TownPlan.Rays).ToArray(),
                Lanes = lanes.Select(v => mid + v).ToArray(), LaneClass = Enumerable.Repeat(kind, lanes.Length / 4).ToArray(), Arrivals = [],
            };
            fill(box, plan);
            var stage = Features.Natural(box.W, box.Detail, Features.Rock(box.W, box.Detail));
            stage.Towns = [plan];
            var edits = Features.Place(box.W, box.Detail, stage, out var caves, out var sites, out var roads, out var live);
            var field = live.Fresh(edits, sites);
            faults?.AddRange(WorldChecks.Run(box.W, null, edits, caves, sites, roads, box.Detail, field));
            return (box, edits, field, plan);
        }
    }

    static void NoCropGrowsInABrook(Sandbox box)
    {
        const float reach = 6f, half = 0.6f;
        var (w, was) = (box.W, box.Place.Field);
        float cm = w.Config.CellMeters;
        List<ObjectInstance> Sown(ObjectField f) => Enumerable.Range(0, f.ChunksAcross * f.ChunksAcross).SelectMany(c => f.Chunk(c % f.ChunksAcross, c / f.ChunksAcross)).Where(o => f.IsSown(o)).ToList();
        var crop = Sown(was)[0];
        var brook = new RiverSegment { X = [(crop.X - reach) / cm, (crop.X + reach) / cm], Y = [crop.Z / cm, crop.Z / cm], Width = [2f * half, 2f * half], Surface = [crop.Y, crop.Y] };
        var stage = Features.Natural(w, box.Detail, Features.Rock(w, box.Detail));
        (stage.Edits, stage.Towns) = ([.. box.Place.Edits], new ObjectField(w, box.Detail, box.Place.Edits, Objects).TownPlans());
        w.Water.Rivers.Add(brook);
        var wet = Sown(ObjectField.ManMade(w, box.Detail, stage));
        w.Water.Rivers.Remove(brook);
        Assert.True(wet.Count > 0, "no crop is left beside the brook");
        Assert.DoesNotContain(wet, o => MathF.Abs(o.X - crop.X) < reach && MathF.Abs(o.Z - crop.Z) < half);
    }

    internal static (int fields, int strips, int stepped, int crops) Beds(ObjectField field)
    {
        int fields = 0, strips = 0, stepped = 0;
        foreach (var p in field.TownPlans())
        {
            var beds = Array.FindAll(p.Plots, q => q.Tilled);
            foreach (var a in beds)
            {
                if (field.IsField(p, a)) { fields++; continue; }
                strips++;
                if (beds.Any(b => b.Ay < a.Ay - 0.4f && b.Ay > a.Ay - 2f * ObjectField.PadCapM && ObjectField.RectGap(a, b) < 2f)) stepped++;
            }
        }
        int crops = Enumerable.Range(0, field.ChunksAcross * field.ChunksAcross).AsParallel().Sum(c => field.Chunk(c % field.ChunksAcross, c / field.ChunksAcross).Count(o => field.IsSown(o)));
        return (fields, strips, stepped, crops);
    }

    [Fact]
    public void RoadStepsAreNotLevelPlots()
    {
        var p = Mini.Main.At(1);
        var plots = p.Edits.Where(e => e.Shape == FeatureEdit.Pad && e.Kind == FeatureEdit.Carve && !e.PadRoad).ToList();
        int steps = 0;
        foreach (var e in plots.Where(e => e.Tread))
        {
            float x = 0.5f * (e.Ax + e.Bx), z = 0.5f * (e.Az + e.Bz);
            if (e.PadGap(x, z, out _) > 0f || plots.Any(o => !o.Tread && o.PadGap(x, z, out _) <= 0f)) continue;
            steps++;
            Assert.False(p.Field.OnPlot(x, z, out _), $"steps at {x:F0},{z:F0} count as a level plot");
        }
        Assert.True(steps > 0, "the mainland roads should keep steps off every plot");
    }

    [Fact]
    public void TownObjectsHoldAnchorsThatResolveToTheirChunk()
    {
        var (_, _, _, field) = Mini.Main.At(1);
        var plans = field.TownPlans();
        Assert.Null(TownAnchors.Fault(plans, Objects));
        var ids = new HashSet<ulong>();
        foreach (var p in plans)
            foreach (var o in p.Members.Concat(p.Works))
            {
                Assert.True(ObjectIds.IsAnchor(o.Id), $"{Objects.Objects[o.Def].Id} keeps scatter id {o.Id:x}");
                Assert.Equal(p.Landmark, ObjectIds.Town(o.Id));
                Assert.Equal(o.Def, Objects.DefOf(o.Id));
                Assert.True(ids.Add(o.Id));
                Assert.True(field.ChunkOf(o.Id) >= 0);
            }
        Assert.NotEmpty(ids);
        int shared = 0;
        foreach (int c in ids.Select(field.ChunkOf).Distinct())
        {
            foreach (var kind in field.Chunk(c % field.ChunksAcross, c / field.ChunksAcross).Where(o => ids.Contains(o.Id)).GroupBy(o => o.Def, o => ObjectIds.Town(o.Id)))
            {
                Assert.Equal(kind.Order(), kind);
                if (kind.Distinct().Count() > 1) shared++;
            }
        }
        Assert.True(shared > 0, "no chunk holds one kind of object from two towns");
        var lone = field.LoneAnchors().ToLookup(a => a.Chunk);
        var member = plans.SelectMany(p => p.Members).First(m => lone.Contains(field.ChunkOf(m.Id)) && ObjectDeltas.TryFind(field, m.Id, out _));
        Assert.True(ObjectDeltas.TryFind(field, member.Id, out var found));
        Assert.Equal((member.X, member.Z), (found.X, found.Z));
        int chunk = field.ChunkOf(member.Id), across = field.ChunksAcross;
        var emitted = field.Chunk(chunk % across, chunk / across).Where(o => field.IsLoneKind(o.Def)).ToArray();
        Assert.NotEmpty(emitted);
        foreach (var o in emitted)
        {
            Assert.True(ObjectIds.IsLone(o.Id), $"{Objects.Objects[o.Def].Id} holds {o.Id:x}");
            Assert.Equal(o.Def, Objects.DefOf(o.Id));
            Assert.Contains(lone[chunk], a => a.Id == o.Id);
            Assert.True(ObjectDeltas.TryFind(field, o.Id, out found));
            Assert.Equal((o.X, o.Z), (found.X, found.Z));
        }
    }

    static TownStreetPlan Streets(Sandbox box, int tier, float turn = 0f, int reroll = -1, float[]? keeps = null, StreetGround? ground = null, TownWater water = TownWater.Corner, TownWaterfront? front = null)
    {
        var row = TownGround.Tiers[tier];
        ulong key = TownStreets.Key(box.W, 0);
        float mid = box.Span * 0.5f;
        return TownStreets.Plan(box.W, box.Detail, new RiverGrid(box.W.Water, box.W.Config.CellMeters, box.Span), key, mid, mid, row.Buildings, row.Rings, TownGround.Arrivals(key, tier, turn, water), reroll, keeps, ground, front);
    }

    static float SteppedMain(TownStreetPlan p) => Enumerable.Range(0, p.Streets).Where(s => p.Role[s] == StreetClass.Spine || p.Role[s] == StreetClass.Main)
        .Sum(s => Enumerable.Range(p.StreetStart[s], p.StreetStart[s + 1] - p.StreetStart[s] - 1).Where(i => p.SegClass[i] == StreetClass.Lane || p.SegClass[i] == StreetClass.Stair).Sum(p.SegmentM));

    [Theory]
    [InlineData(0, 0f, 12f)]
    [InlineData(1, 0f, 12f, TownWater.Corner, 13)]
    [InlineData(2, 0f, 12f)]
    [InlineData(2, 20f, 12f, TownWater.Corner, 13)]
    [InlineData(3, 0f, 15f)]
    [InlineData(2, 0f, 0f, TownWater.Sea)]
    [InlineData(1, 0f, 0f, TownWater.Lake)]
    [InlineData(1, 0f, 0f, TownWater.River)]
    [InlineData(0, 0f, 0f, TownWater.Lake)]
    public void StreetPlansPassTheirCheckRepeatAndRerollOneQuarterAlone(int tier, float cliffM, float degrees, TownWater water = TownWater.Corner, ulong seed = 1)
    {
        var box = Sandbox.TownSite(tier, degrees, seed: seed, cliffM: cliffM, water: water);
        box.Detail.Memoize = true;
        var def = box.W.Objects.Towns.First(t => t.Tier == tier);
        var stage = Features.Natural(box.W, box.Detail, Features.Rock(box.W, box.Detail));
        stage.Towns = [];
        var keeps = ObjectField.ManMade(box.W, box.Detail, stage).StreetKeeps(def, box.Span * 0.5f, box.Span * 0.5f, TownStreets.HalfM(TownGround.Tiers[tier].Buildings));
        var ground = new StreetGround();
        var front = water == TownWater.Corner ? null : def.Waterfront;
        var p = Streets(box, tier, keeps: keeps, ground: ground, water: water, front: front);
        var faults = TownStreetChecks.Faults(p, box.Detail);
        Assert.True(faults.Count == 0, $"{faults.Count} faults: " + string.Join("; ", faults.Take(6)));
        Assert.True(p.Quarters > 1 && p.Edges.Length > 0 && (cliffM > 0f || p.BuiltM2 >= p.WantedM2), $"{p.Quarters} quarters, {p.Edges.Length} edges, {p.BuiltM2} of {p.WantedM2} m2");
        int cliffs = 0, walled = 0, plots = 0, off = 0;
        for (int c = 0; c < p.RasterCells; c++)
        {
            if (p.Kind[c] == TownStreetPlan.Cliff) cliffs++;
            if (!p.Extent[c]) continue;
            if (p.Kind[c] == TownStreetPlan.Cliff || p.Kind[c] == TownStreetPlan.Wet || p.Kind[c] == TownStreetPlan.Out) off++;
            if (p.Plot[c] != TownStreetPlan.NoPlot) plots++;
            if (p.Plot[c] == TownStreetPlan.WalledPlot) walled++;
        }
        float steep = 0f, stepped = SteppedMain(p), mains = 0f;
        int flips = 0;
        for (int s = 0; s < p.Streets; s++)
        {
            int changes = 0;
            bool main = p.Role[s] == StreetClass.Spine || p.Role[s] == StreetClass.Main;
            for (int i = p.StreetStart[s]; i + 1 < p.StreetStart[s + 1]; i++)
            {
                bool rough = p.SegClass[i] == StreetClass.Lane || p.SegClass[i] == StreetClass.Stair;
                if (rough) steep += p.SegmentM(i);
                if (main) mains += p.SegmentM(i);
                if (i > p.StreetStart[s] && rough != (p.SegClass[i - 1] == StreetClass.Lane || p.SegClass[i - 1] == StreetClass.Stair)) changes++;
            }
            if (main) flips = Math.Max(flips, changes);
        }
        string terrain = $"cliff {cliffM}: built {p.BuiltM2} of reached {p.ReachedM2} m2, {plots} plot cells and {off} cliff or water cells in the town, {cliffs} cliff cells, {walled} walled plot cells, {steep:0} m of lane or stair, {stepped:0} of {mains:0} m of main street, {flips} changes between road and lane or stair on one main street";
        Assert.True(off == 0 && p.BuiltM2 > 0f && p.BuiltM2 <= p.ReachedM2 && plots * p.CellM * p.CellM == p.BuiltM2, terrain);
        bool hillside = Math.Tan(degrees * Math.PI / 180) > ObjectField.RoadGrade;
        Assert.True(cliffM > 0f ? cliffs > 0 && walled > 0 && flips <= 2 : (cliffs == 0 || water == TownWater.River) && stepped == 0f && (hillside || steep == 0f), terrain);
        var open = new List<float>();
        float far = 0f;
        double[] ha = new double[2], run = new double[2];
        var hill = new bool[p.RasterCells];
        for (int c = 0; c < p.RasterCells; c++)
        {
            if (p.Plot[c] == TownStreetPlan.NoPlot && !p.Extent[c]) continue;
            float dx = p.OriginX + (c % p.Side + 0.5f) * p.CellM - p.X, dz = p.OriginZ + (c / p.Side + 0.5f) * p.CellM - p.Z, r2 = dx * dx + dz * dz;
            float sx = (p.Height[c + 1] - p.Height[c - 1]) / (2f * p.CellM), sz = (p.Height[c + p.Side] - p.Height[c - p.Side]) / (2f * p.CellM);
            hill[c] = sx * sx + sz * sz > ObjectField.RoadGrade * ObjectField.RoadGrade;
            if (p.Plot[c] != TownStreetPlan.NoPlot) open.Add(r2);
            if (!p.Extent[c]) continue;
            ha[hill[c] ? 1 : 0] += p.CellM * p.CellM / 10000.0;
            if (p.Plot[c] != TownStreetPlan.NoPlot) far = Math.Max(far, r2);
        }
        open.Sort();
        int need = (int)Math.Ceiling(p.WantedM2 / (p.CellM * p.CellM));
        float compact = need <= open.Count ? MathF.Sqrt(open[need - 1]) : float.PositiveInfinity;
        for (int s = 0; s < p.Streets; s++)
            for (int i = p.StreetStart[s]; i + 1 < p.StreetStart[s + 1]; i++)
            {
                int at = p.CellAt((p.Points[2 * i] + p.Points[2 * i + 2]) * 0.5f, (p.Points[2 * i + 1] + p.Points[2 * i + 3]) * 0.5f);
                if (at >= 0 && p.Extent[at]) run[hill[at] ? 1 : 0] += p.SegmentM(i);
            }
        string size = $"tier {tier} at {degrees} degrees, cliff {cliffM}: built {p.BuiltM2} of {p.WantedM2} m2, farthest plot {MathF.Sqrt(far):0} m, the nearest ground holds it within {compact:0} m; streets per hectare {run[0] / Math.Max(ha[0], 1e-9):0} on {ha[0]:0.0} ha to a road bed's grade, {run[1] / Math.Max(ha[1], 1e-9):0} on {ha[1]:0.0} ha steeper";
        Assert.True(Math.Abs(p.BuiltM2 - p.WantedM2) <= 0.1f * p.WantedM2 && MathF.Sqrt(far) <= compact + 2f * TownStreets.SideCapM, size);
        Assert.True(!hillside || ha[1] > 0 && run[1] * ha[0] <= run[0] * ha[1], size);
        bool redraw = tier < 3;
        if (redraw)
        {
            Assert.Equal(p.Bytes(), Streets(box, tier, keeps: keeps, water: water, front: front).Bytes());
            int q = p.Quarters / 2;
            var other = Streets(box, tier, reroll: q, keeps: keeps, ground: ground, water: water, front: front);
            Assert.Equal(p.Quarters, other.Quarters);
            Assert.NotEqual(p.QuarterBytes(q), other.QuarterBytes(q));
            for (int k = 0; k < p.Quarters; k++)
                if (k != q) Assert.True(p.QuarterBytes(k).AsSpan().SequenceEqual(other.QuarterBytes(k)), $"a new draw in quarter {q} changed quarter {k}");
        }
        var built = ObjectField.StreetTown(p, box.Detail, box.W.Objects, box.W.Objects.Towns.IndexOf(def), 0);
        stage.Towns = [built];
        var field = ObjectField.ManMade(box.W, box.Detail, stage);
        int wanted = TownGround.Tiers[tier].Buildings;
        var kit = field.StreetKit(p, def);
        var claimed = kit.QuarterRoles.Where(k => k >= 0 && k != TownDistrict.Residential).ToArray();
        Assert.True(claimed.Distinct().Count() == claimed.Length && (tier == 0 || claimed.Contains(TownDistrict.Market)) && (!claimed.Contains(TownDistrict.Harbour) || p.SegClass.Contains(StreetClass.Waterside)), $"quarter roles {string.Join(",", kit.QuarterRoles)}");
        var stands = field.Stands(p, def);
        TownPlotPlan Cut(int quarter = -1, int block = -1) => TownPlots.Cut(p, TownPlots.Key(box.W, 0), kit, TownGround.Tiers[tier].Rings, wanted, stands, quarter, block);
        long[][] Records(TownPlotPlan cut) => Enumerable.Range(0, cut.Blocks.Length).Select(cut.Record).ToArray();
        var town = Cut();
        var cuts = redraw ? Records(town) : [];
        field.SeatPlots(p, town, def);
        var same = redraw ? Records(town) : [];
        int[] why = town.Reasons();
        string seats = $"{town.Plots.Length} plots, {town.Buildings.Count} buildings of {wanted}: " + string.Join(", ", TownPlot.ReasonNames.Select((name, k) => $"{name} {why[k]}"));
        var lost = TownStreetChecks.PlotFaults(p, town, field, TownPlots.Least(wanted), TownPlots.Most(wanted));
        Assert.True(lost.Count == 0, $"{lost.Count} plot faults ({seats}): " + string.Join("; ", lost.Take(6)));
        var homes = town.Plots.Where(u => u.Building >= 0 && Array.IndexOf(kit.Houses, u.House) >= 0).Select(u => u.House).ToArray();
        Assert.True(homes.Length < 2 || homes.Distinct().Count() >= TownPlots.Kinds(homes.Length), $"{homes.Length} homes show {homes.Distinct().Count()} builds: {seats}");
        if (tier == 2 && redraw && degrees == 0f && front == null)
        {
            var broken = new TownPlotPlan { Kit = town.Kit, LaneWidthM = town.LaneWidthM, Pads = town.Pads, Kinds = town.Kinds, Plots = town.Plots.Where(u => u.Row % 2 == 0).ToArray() };
            broken.Buildings.AddRange(town.Buildings);
            broken.Blocks = town.Blocks.Select(u => { u.First = Array.FindIndex(broken.Plots, o => o.Quarter == u.Quarter && o.Block == u.Block); u.Count = broken.Plots.Count(o => o.Quarter == u.Quarter && o.Block == u.Block); return u; }).ToArray();
            Assert.Contains(TownStreetChecks.PlotFaults(p, broken, field, 0, wanted), f => f.StartsWith("a row in the centre breaks", StringComparison.Ordinal));
        }
        Assert.True(why[TownPlot.Shallow] == 0 && town.Plots.All(u => u.House != null && u.Frontage >= u.House.WidthM(0f) - TownPlots.OverlapSlackM && u.Depth >= kit.DepthM(u.House, 0f) - TownPlots.OverlapSlackM), $"a plot is smaller than the house drawn for it: {seats}");
        Assert.True(town.Landmark >= 0 && town.Plots[town.Landmark].Building >= 0 && town.Capped == 0 && town.ClaimMisses == 0, $"{seats}; landmark {town.Landmark}, {town.Capped} capped, {town.ClaimMisses} claims missed");
        if (redraw)
        {
            int b = Array.FindIndex(town.Blocks, u => u.Count == town.Blocks.Max(o => o.Count));
            var redrawn = Cut(town.Blocks[b].Quarter, town.Blocks[b].Block);
            Assert.Equal(same.Length, redrawn.Blocks.Length);
            Assert.NotEqual(cuts[b], redrawn.Record(b));
            for (int k = 0; k < same.Length; k++)
                if (k != b) Assert.True(cuts[k].AsSpan().SequenceEqual(redrawn.Record(k)), $"a new draw in block {b} changed the plots of block {k}");
            field.SeatPlots(p, redrawn, def);
            for (int k = 0; k < b; k++) Assert.True(same[k].AsSpan().SequenceEqual(redrawn.Record(k)), $"a new draw in block {b} changed block {k} before it");
            var roles = kit.QuarterRoles;
            kit.QuarterRoles = roles.Skip(1).Append(roles[0]).ToArray();
            var moved = Cut();
            string Public(TownPlotPlan cut, int k) => string.Join(" ", cut.Plots.Skip(cut.Blocks[k].First).Take(cut.Blocks[k].Count).Where(u => u.House.Civic).Select(u => $"{u.House.Def}/{u.House.Variant}@{u.Edge}/{u.Side}/{u.At}"));
            for (int k = 0; k < same.Length; k++)
                if (Public(town, k) == Public(moved, k)) Assert.True(cuts[k].AsSpan().SequenceEqual(moved.Record(k)), $"a new role in another quarter changed block {k}");
            kit.QuarterRoles = roles;
        }
        if (front != null)
        {
            var dry = Streets(box, tier, keeps: keeps, ground: ground, water: water);
            var inland = ObjectField.StreetTown(dry, box.Detail, box.W.Objects, box.W.Objects.Towns.IndexOf(def), 0);
            stage.Towns = [inland];
            Assert.Contains(TownStreetChecks.WaterFaults(dry, town, inland, ObjectField.ManMade(box.W, box.Detail, stage), box.W.Config, def.Waterfront.EdgeM > 0f, water == TownWater.Sea), f => f.StartsWith("the water street", StringComparison.Ordinal));
        }
        Assert.True(tier < 2 || TownStreets.IdleStreets(p, town).Count > 0, $"every street of {p.Edges.Length} already serves");
        TownStreets.DropIdle(p, town);
        var idle = TownStreets.IdleStreets(p, town);
        Assert.True(idle.Count == 0, $"{idle.Count} idle streets of {p.Edges.Length}: " + string.Join("; ", idle.Take(6)));
        built = ObjectField.StreetTown(p, box.Detail, box.W.Objects, box.W.Objects.Towns.IndexOf(def), 0);
        stage.Towns = [built];
        field = ObjectField.ManMade(box.W, box.Detail, stage);
        field.Settle(p, built, town);
        if (tier == 0)
        {
            var aside = ObjectField.StreetTown(p, box.Detail, box.W.Objects, box.W.Objects.Towns.IndexOf(def), 0);
            aside.X += 60f;
            field.Settle(p, aside, town);
            Assert.True(field.AmongHomes(aside, aside.X, aside.Z) && WorldChecks.TownAreaRatio(field, aside) <= WorldChecks.TownAreaRatioMax, $"{size}: a hamlet sited 60 m aside keeps its centre {aside.X - p.X:F0},{aside.Z - p.Z:F0} from there, {WorldChecks.TownAreaRatio(field, aside):F2}x its houses");
        }
        if (front != null)
        {
            var wet = TownStreetChecks.WaterFaults(p, town, built, field, box.W.Config, def.Waterfront.EdgeM > 0f, water == TownWater.Sea);
            Assert.True(wet.Count == 0, $"{wet.Count} water faults: " + string.Join("; ", wet.Take(6)));
        }
        int banks = built.Plots.Count(q => q.Bank), beds = built.Plots.Count(q => q.Tilled), walls = built.Members.Count(o => field.IsTownWall(o.Def)), goods = built.Members.Count(o => field.IsGoods(o.Def));
        Assert.Equal((town.Buildings.Count(o => !field.IsGoods(o.Def)), town.Padded), (built.Members.Count - walls - goods, built.Plots.Length - beds - banks));
        foreach (var o in built.Members)
        {
            if (field.DeckBox(o.Def, o.Variant) is not { } deck || !built.Plots.Any(q => q.PadGap(o.X, o.Z, out _) <= 0f)) continue;
            const float gap = ObjectField.DeckGapM - 0.05f;
            for (int k = 0; k < 40; k++)
            {
                float t = k % 10 / 9f, x0 = deck[0] * o.Size - gap, x1 = deck[1] * o.Size + gap, z0 = deck[2] * o.Size - gap, z1 = deck[3] * o.Size + gap;
                ObjectField.Rotate(o, k < 20 ? x0 + t * (x1 - x0) : k < 30 ? x0 : x1, 0, k >= 20 ? z0 + t * (z1 - z0) : k < 10 ? z0 : z1, out float dx, out _, out float dz);
                Assert.True(built.Plots.Any(q => q.PadGap(o.X + dx, o.Z + dz, out _) <= 0f), $"{size}: the bank at {o.X + dx:F1},{o.Z + dz:F1} stands a step from the raised deck of {Objects.Objects[o.Def].Id} {o.Variant}");
            }
        }
        if (built.Members.Exists(Gated))
        {
            var paved = field.Fresh([.. stage.Edits, .. built.Plots], []);
            var inns = Enumerable.Range(0, paved.EdgePads.Length).Where(q => built.Members.Exists(o => Gated(o) && paved.EdgePads[q].PadGap(o.X, o.Z, out _) <= 0f)).ToHashSet();
            var gates = paved.PadDoors(false).Where(d => inns.Contains(d.pad)).ToHashSet();
            Assert.True(gates.Count > 0 && gates.SetEquals(paved.PadDoors(true).Where(d => inns.Contains(d.pad))), $"{size}: steps climb to an inn's fence, its yard has {gates.Count} gates");
        }
        static bool Gated(ObjectInstance o) => Objects.Objects[o.Def].Parts.Exists(q => q.Shape == ObjectPart.InnYard);
        int rows = built.Members.Count(o => field.IsRowHouse(o.Def)), shared = town.Plots.Where(u => u.Row > 0 && u.Building >= 0).GroupBy(u => (u.Quarter, u.Block, u.Row)).Count(g => g.Count() > 1);
        Assert.True(tier < 2 || rows > 0 && shared > 0, $"{rows} row houses in {shared} rows: {seats}");
        int lanterns = built.Members.Count(o => field.IsRowHouse(o.Def) && Structures.RowLantern(o.Variant));
        double lit = built.Members.Where(o => field.IsRowHouse(o.Def)).Sum(o => Enumerable.Range(0, Structures.RowLooks).Select(k => o.Variant - Structures.RowLook(o.Variant) + k).Where(v => Structures.RowOpenSides(v) == Structures.RowOpenSides(o.Variant)).Average(v => Structures.RowLantern(v) ? 1.0 : 0.0));
        Assert.True(rows < 50 || Math.Abs(lanterns - lit) <= 0.1f * rows, $"{lanterns} of {rows} row houses have a door lantern, their looks give {lit:F1}");
        Assert.True(built.Plots.All(q => !q.Tilled || field.IsField(built, q)) && beds > 0 == walls > 0, $"{beds} beds and {walls} wall pieces");
        var drawn = field.DrawnRoads();
        int unpaved = town.Plots.Count(q => q.Building >= 0 && !built.Grounds.Any(g => g.Distance(q.Bx, q.Bz) <= g.HalfWidth + TownPlots.FrontGapM)), kept = field.Roads().Length;
        Assert.True(unpaved == 0 && drawn.Length == kept + built.Grounds.Length && Array.FindIndex(drawn, g => g.Kind > RoadSegment.Bridge) == kept, $"{size}; {steep:0} m of lane or stair; {unpaved} houses without a yard or a path, {built.Grounds.Length} ground strips");
        Assert.Null(WorldChecks.LaneFault(built) ?? WorldChecks.LaneCrossFault(built) ?? WorldChecks.RoadEndFault(field, built));
        var graph = field.GraphOf(built);
        Assert.Null(WorldChecks.GraphFault(field, built, graph));
        int graphTip = Enumerable.Range(0, graph.Nodes.Length).First(k => graph.End(k) - graph.Nodes[k].First == 1), tipRow = graph.Nodes[graphTip].First, tipNext = graph.Links[tipRow].To;
        int tipTwin = Enumerable.Range(graph.Nodes[tipNext].First, graph.End(tipNext) - graph.Nodes[tipNext].First).Single(k => graph.Links[k].To == graphTip);
        (graph.Links[tipRow].To, graph.Links[tipTwin].To) = ((ushort)graphTip, (ushort)tipNext);
        Assert.Contains("in pieces", WorldChecks.GraphFault(field, built, graph), StringComparison.Ordinal);
        (graph.Links[tipRow].To, graph.Links[tipTwin].To) = ((ushort)tipNext, (ushort)graphTip);
        int gate = Array.FindIndex(graph.Nodes, n => (n.Marks & StreetNode.Gate) != 0);
        graph.Nodes[gate].Marks = 0;
        Assert.Contains("off its street graph", WorldChecks.GraphFault(field, built, graph), StringComparison.Ordinal);
        graph.Nodes[gate].Marks = StreetNode.Gate;
        graph.Doors[^1].Link = ushort.MaxValue;
        Assert.Contains("no place on a street", WorldChecks.GraphFault(field, built, graph), StringComparison.Ordinal);
        string climbs = WorldChecks.LaneStepFault(field, built) ?? "no fault";
        Assert.True(climbs == "no fault", $"{size}: {climbs}");
        int ramp = -1, stair = -1;
        for (int k = 0; k < built.LaneClass.Length; k++)
        {
            bool steps = field.LaneStepped(built, 4 * k, 0, 1, out float climb), may = TownStreets.MayStep(built.LaneClass[k]);
            if (!may && climb > ObjectField.StepGrade + 0.02f && climb < ObjectField.RoadGrade && Swapped(k, StreetClass.Cross) != "no fault") ramp = k;
            if (steps && climb < ObjectField.RoadGrade - 0.02f) stair = k;
        }
        string Swapped(int k, StreetClass to)
        {
            var was = built.LaneClass[k];
            built.LaneClass[k] = to;
            var fault = WorldChecks.LaneStepFault(field, built);
            built.LaneClass[k] = was;
            return fault ?? "no fault";
        }
        if (ramp >= 0) Assert.Contains("without steps", Swapped(ramp, StreetClass.Cross), StringComparison.Ordinal);
        if (stair >= 0) Assert.Contains("on steps", Swapped(stair, StreetClass.Main), StringComparison.Ordinal);
        Assert.True(tier < 3 || ramp >= 0 && stair >= 0, $"{size}; ramp {ramp}, stair {stair}");
        int beyond = built.Members.Count(o => MathF.Sqrt((o.X - built.X) * (o.X - built.X) + (o.Z - built.Z) * (o.Z - built.Z)) >= built.Radius), bare = town.Plots.Count(u => u.Pad >= 0 && built.Plots[u.Pad / 2].PadGap(u.Bx, u.Bz, out _) > 0f);
        Assert.True(beyond == 0 && bare == 0, $"the town plan leaves {beyond} buildings outside its {built.Radius:0} m and {bare} without their pad");
        if (tier == 0 && water == TownWater.Corner) CityWallStandsWithAGateByItsCorner(box, field, p, town);
        if (tier == 2 && cliffM == 0f) WallHoldsAndItsGatesOpen(box, field, built, water == TownWater.Sea);
    }

    [Theory]
    [InlineData(1ul, 13f)]
    [InlineData(1ul, 14f)]
    [InlineData(1ul, 15f)]
    [InlineData(10ul, 16.2f)]
    [InlineData(2ul, 17f)]
    public void CityMainStreetsOnAHillHaveNoSteps(ulong seed, float degrees)
    {
        var box = Sandbox.TownSite(3, degrees, seed: seed);
        box.Detail.Memoize = true;
        var natural = Features.Natural(box.W, box.Detail, Features.Rock(box.W, box.Detail));
        natural.Towns = [];
        var keeps = ObjectField.ManMade(box.W, box.Detail, natural).StreetKeeps(box.W.Objects.Towns.First(t => t.Tier == 3), box.Span * 0.5f, box.Span * 0.5f, TownStreets.HalfM(TownGround.Tiers[3].Buildings));
        Assert.Equal(0f, SteppedMain(Streets(box, 3, keeps: keeps)));
    }

    static float Feet(Sandbox box, ObjectField field, float x, float z) => field.OnPlot(x, z, out float top) ? MathF.Max(top, box.Detail.Sample(x, z)) : box.Detail.Sample(x, z);

    static WallSurvey SurveyBeside(ObjectField field, TownPlan p, ObjectInstance at)
    {
        const float reach = 40f;
        var all = p.Members.ToArray();
        p.Members.RemoveAll(o => MathF.Abs(o.X - at.X) > reach || MathF.Abs(o.Z - at.Z) > reach);
        var got = field.SurveyWall(p);
        p.Members.Clear();
        p.Members.AddRange(all);
        return got;
    }

    static void PropsBesideRaiseTheWall(Sandbox site, ObjectField field, TownPlan p, int wall)
    {
        const float reach = 20f, crate = 1.6f, tall = 2.9f;
        var laid = p.Members.ToArray();
        float Off(ObjectInstance a, ObjectInstance b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z)) - 0.5f * a.Size;
        var bare = laid.Where(o => o.Def == wall).MaxBy(o => laid.Where(m => m.Def != wall).Concat(p.Works).Min(m => Off(m, o)));
        ObjectField.Rotate(bare, 0f, 0f, 1f, out float nx, out _, out float nz);
        float l = MathF.Sqrt(nx * nx + nz * nz) * (nx * (p.X - bare.X) + nz * (p.Z - bare.Z) < 0f ? -1f : 1f);
        ObjectInstance Crate(float off, float size)
        {
            var o = new ObjectInstance { Def = Objects.Objects.FindIndex(o => o.Id == "crate"), X = bare.X + off * nx / l, Z = bare.Z + off * nz / l, Size = size, Qw = 1f };
            o.Y = Feet(site, field, o.X, o.Z);
            return o;
        }
        foreach (var crates in new[] { new[] { Crate(2.5f + 0.5f * crate, crate) }, [Crate(1.5f + 0.5f * tall, tall), Crate(1.5f + tall + 0.5f * crate, crate)] })
        {
            p.Members.AddRange(crates);
            var low = SurveyBeside(field, p, bare);
            Assert.True(low.FromInside > 0 && low.FromOutside == 0, $"{crates.Length} crates beside the wall at {bare.X:F0},{bare.Z:F0} let {low.FromInside} jumps out and {low.FromOutside} in");
            field.WallTops(p);
            Assert.Null(SurveyBeside(field, p, bare).Fault);
            var moved = p.Members.Take(laid.Length).Where((o, i) => o.Def == wall && (o.Variant != laid[i].Variant || MathF.Abs(o.Y - laid[i].Y) > 2e-3f)).ToList();
            Assert.True(p.Members.Take(laid.Length).Where((o, i) => o.Def == wall && o.Y > laid[i].Y + 0.1f).Any() && moved.All(o => Off(o, crates[0]) < reach), $"{moved.Count} pieces changed, up to {moved.Select(o => Off(o, crates[0])).DefaultIfEmpty().Max():F1} m from the crates");
            p.Members.Clear();
            p.Members.AddRange(laid);
        }
    }

    static void CityWallStandsWithAGateByItsCorner(Sandbox box, ObjectField field, TownStreetPlan p, TownPlotPlan town)
    {
        const float asideM = 6f;
        TownPlan Walled()
        {
            var laid = ObjectField.StreetTown(p, box.Detail, box.W.Objects, Objects.Towns.FindIndex(t => t.Tier == ObjectField.TownWallTier), 0);
            field.Settle(p, laid, town);
            float reach = laid.Edge.Max(), turn = MathF.Atan2(laid.Arrivals[1] - laid.Z, laid.Arrivals[0] - laid.X) - asideM / reach;
            (laid.Ux, laid.Uz) = (MathF.Cos(turn), MathF.Sin(turn));
            Array.Fill(laid.Edge, reach);
            field.Finish(laid, 0, []);
            return laid;
        }
        var plan = Walled();
        Assert.True(plan.GateM > 0f, "no wall stands");
        Assert.Null(field.WallFault(plan) ?? field.WallGap(plan) ?? field.GateFault(plan));
        Assert.DoesNotContain(plan.Members, m => field.IsRingWall(m.Def) && plan.InsideGap(m.X, m.Z) < -WorldChecks.TownWallSlackM);
        WallStandsWhereTheMapNamesNoBiome(box, field, plan, Walled);
        DeadGateIsWalledUp(field, plan);
        PropsBesideRaiseTheWall(box, field, plan, plan.Members.Find(m => field.IsRingWall(m.Def)).Def);
    }

    static void WallStandsWhereTheMapNamesNoBiome(Sandbox box, ObjectField field, TownPlan p, Func<TownPlan> walled)
    {
        const float reach = 60f;
        var side = p.Members.Find(m => field.IsRingWall(m.Def));
        var (nodes, layout) = (box.W.Biome.Nodes, box.W.Biome.Layout);
        var was = (int[])nodes.Clone();
        float step = box.W.Config.CellMeters * layout.Stride;
        for (int i = 0; i < nodes.Length; i++) if (Far(i % layout.M * step, i / layout.M * step, side.X, side.Z) < reach) nodes[i] = -1;
        Assert.True(BiomeBorder.Zone(box.W, side.X, side.Z) < 0, "the wall still stands in a biome");
        var bare = walled();
        was.CopyTo(nodes, 0);
        Assert.True(bare.GateM > 0f, "no wall stands on dry ground the biome map leaves out");
        Assert.Null(field.WallFault(bare) ?? field.WallGap(bare) ?? field.GateFault(bare));
    }

    static void DeadGateIsWalledUp(ObjectField field, TownPlan p)
    {
        var gates = field.GatesOf(p);
        int members = p.Members.Count, walls = p.Members.Count(m => field.IsRingWall(m.Def)), work = p.Works.IndexOf(gates[0]);
        Assert.True(p.Gates > 1 && gates.Count == p.WallRoads().Count, $"{gates.Count} gates stand in {p.WallRoads().Count} openings of {p.Gates} ways");
        p.Works.RemoveAt(work);
        Assert.Contains("with no gate", field.GateFault(p), StringComparison.Ordinal);
        p.Works.Insert(work, gates[0]);
        Assert.Contains("where no road goes through", WorldChecks.DeadGateFault(field, p), StringComparison.Ordinal);
        Assert.True(field.Rewall(p, p.Arrivals[..2]), "the wall does not close");
        Assert.Null(WorldChecks.DeadGateFault(field, p) ?? field.WallFault(p) ?? field.WallGap(p) ?? field.GateFault(p));
        int now = p.Members.Count(m => field.IsRingWall(m.Def));
        Assert.True(field.GatesOf(p).Count < gates.Count && now > walls && p.Members.Count == members + now - walls, $"{field.GatesOf(p).Count} gates left, {walls} then {now} wall pieces");
        Assert.True(p.MemberDistricts.Length == p.Members.Count && p.MemberPlots.Length == p.Members.Count);
        StreetEndIsNoGate(field, p);
    }

    static float Far(float x, float z, float tx, float tz) => MathF.Sqrt((tx - x) * (tx - x) + (tz - z) * (tz - z));

    static void StreetEndIsNoGate(ObjectField field, TownPlan p)
    {
        var gate = field.GatesOf(p)[0];
        var far = p.Members.FindAll(m => field.IsRingWall(m.Def)).MaxBy(m => Far(m.X, m.Z, gate.X, gate.Z));
        var (members, lanes) = (p.Members.ToArray(), p.Lanes);
        int main = Enumerable.Range(0, p.LaneClass.Length).Where(k => p.LaneClass[k] <= StreetClass.Main).MaxBy(k => Far(lanes[4 * k], lanes[4 * k + 1], gate.X, gate.Z));
        float reach = Far(far.X, far.Z, p.X, p.Z);
        float In(float at, float mid, float off) => at + (mid - at) * off / reach;
        p.Members.RemoveAll(m => field.IsRingWall(m.Def) && Far(m.X, m.Z, far.X, far.Z) < 3f);
        p.Lanes = [.. lanes[..(4 * main)], In(far.X, p.X, 12f), In(far.Z, p.Z, 12f), In(far.X, p.X, 1f), In(far.Z, p.Z, 1f), .. lanes[(4 * main + 4)..]];
        Assert.Contains("where no road goes through", field.WallGap(p), StringComparison.Ordinal);
        p.Lanes = lanes;
        p.Members.Clear();
        p.Members.AddRange(members);
    }

    static void WallHoldsAndItsGatesOpen(Sandbox box, ObjectField field, TownPlan p, bool shore)
    {
        field.Finish(p, 1, []);
        int d = Objects.Objects.FindIndex(o => o.Id == Objects.Towns[p.Town].Wall);
        var walls = p.Members.Where(o => o.Def == d).ToList();
        Assert.True(p.GateM > 0f && p.Gates > 0 && walls.Count > 0, $"{walls.Count} wall pieces, {p.Gates} gates");
        Assert.Null(field.WallGap(p));
        var gates = field.GatesOf(p);
        Assert.True(gates.Count > 0, $"no gate stands in {p.WallRoads().Count} openings: " + string.Join(", ", p.WallRoads().Select(c => ObjectField.GateWhys[field.GateWhy(p, c)])));
        Assert.Null(field.GateFault(p));
        Assert.Null(field.WallFault(p));
        Assert.DoesNotContain(walls, o => o.Y > Feet(box, field, o.X, o.Z) + ObjectField.WallStepM);
        var shapes = PartShapes.Of(Objects);
        float Left(List<ObjectInstance> standing, float x, float z, float tx, float tz)
        {
            var list = new List<ObjectColumn>();
            foreach (var o in standing) ObjectField.AddColumns(Objects, shapes, o, list);
            var cols = ColumnRegions.Whole(list);
            float y = box.Detail.Sample(x, z), l = Far(x, z, tx, tz);
            for (int k = (int)(20f * l); k > 0 && l > 0.2f; k--, l = Far(x, z, tx, tz))
                Walk.Step(new DetailGround { Detail = box.Detail }, default(NoEdits), cols, 1f, ref x, ref y, ref z, 0.1f * (tx - x) / l, 0.1f * (tz - z) / l, 1f);
            return l;
        }
        for (int k = 0; k < p.Gates; k++)
        {
            p.GateOut(k, p.Radius, out float x, out float z);
            float left = Left([.. walls, .. gates], x, z, p.Arrivals[2 * k], p.Arrivals[2 * k + 1]);
            Assert.True(left <= 0.2f, $"the wall stops a walker {left:F1} m before gate {k} at {p.Arrivals[2 * k]:F0},{p.Arrivals[2 * k + 1]:F0}");
        }
        foreach (var g in gates) GateOpensAndMeetsTheWall(field, p, g, walls, Left);
        bool Between(ObjectInstance o) => walls.Count(a => (a.X, a.Z) != (o.X, o.Z) && Far(a.X, a.Z, o.X, o.Z) < 0.55f * Structures.WallSpan * (a.Size + o.Size)) >= 2;
        var gone = walls.Where(Between).MaxBy(o => o.Size);
        var rest = walls.Where(o => !o.Equals(gone)).ToList();
        ObjectField.Rotate(gone, 0f, 0f, 2f, out float ox, out _, out float oz);
        Assert.True(Left(walls, gone.X + ox, gone.Z + oz, gone.X - ox, gone.Z - oz) > 1f && Left(rest, gone.X + ox, gone.Z + oz, gone.X - ox, gone.Z - oz) <= 0.2f, $"the piece at {gone.X:F0},{gone.Z:F0} stops no walker");
        p.Members.Remove(gone);
        Assert.Contains("walkable gap", field.WallGap(p), StringComparison.Ordinal);
        var low = gone;
        var part = new List<ObjectColumn>();
        ObjectField.AddColumns(Objects, shapes, gone, part);
        low.Y -= part.Min(c => c.Top) - Feet(box, field, gone.X, gone.Z) - Walk.JumpRise;
        p.Members.Add(low);
        var bad = SurveyBeside(field, p, gone);
        Assert.True(bad.FromOutside > 0 && bad.FromInside > 0 && bad.Steps == 2 && bad.Lowest < Objects.Towns[p.Town].WallHeightM, $"a piece lowered to {bad.Lowest:F2} m is jumped {bad.FromOutside} and {bad.FromInside} times and has {bad.Steps} steps");
        p.Members.Remove(low);
        if (!shore) return;
        p.Members.Add(gone);
        Assert.Null(field.WallGap(p));
        int ends = 0;
        foreach (var o in walls)
            for (int way = -1; way <= 1; way += 2)
            {
                ObjectField.Rotate(o, way, 0f, 0f, out float ux, out _, out float uz);
                float half = 0.5f * Structures.WallSpan * o.Size, back = 2f * Walk.Radius + 2f * ObjectField.WallSampleM;
                float ex = o.X + half * ux, ez = o.Z + half * uz;
                if (!field.InWater(ex, ez) || walls.Exists(m => !m.Equals(o) && field.WallCovers(m, ex, ez))) continue;
                float sx = ex, sz = ez;
                while (field.InWater(sx, sz)) { sx -= 0.1f * ux; sz -= 0.1f * uz; }
                sx -= back * ux;
                sz -= back * uz;
                if (field.InWater(sx, sz) || walls.Exists(m => !m.Equals(o) && field.WallCovers(m, sx, sz))) continue;
                ends++;
                var pulled = o;
                while (field.WallCovers(pulled, sx, sz)) { pulled.X -= 0.1f * ux; pulled.Z -= 0.1f * uz; }
                p.Members[p.Members.IndexOf(o)] = pulled;
                Assert.Contains("walkable gap", field.WallGap(p), StringComparison.Ordinal);
                p.Members[p.Members.IndexOf(pulled)] = o;
            }
        Assert.True(ends >= 2, $"{ends} wall ends stand in the water");

    }

    static void GateOpensAndMeetsTheWall(ObjectField field, TownPlan p, ObjectInstance g, List<ObjectInstance> walls, Func<List<ObjectInstance>, float, float, float, float, float> left)
    {
        float u = g.Size * Structures.TownGateU, pier = Structures.GateHalfM + 0.5f * Structures.GatePierM;
        (float X, float Z) At(float x, float z)
        {
            ObjectField.Rotate(g, x * u, 0f, z * u, out float ox, out _, out float oz);
            return (g.X + ox, g.Z + oz);
        }
        float Through(List<ObjectInstance> standing, float across, float way)
        {
            var (ax, az) = At(across, 5f * way);
            var (bx, bz) = At(across, -5f * way);
            return left(standing, ax, az, bx, bz);
        }
        Assert.False(field.Unpadded(g), $"the gate at {g.X:F0},{g.Z:F0} is planned but not placed");
        ObjectInstance high = g, deep = g;
        high.Y += Structures.GateFootM * u;
        deep.Y -= Structures.SeatM + 1f;
        Assert.Null(field.GateSeatFault(g));
        Assert.Contains("short of its ground", field.GateSeatFault(high), StringComparison.Ordinal);
        Assert.Contains("is buried", field.GateSeatFault(deep), StringComparison.Ordinal);
        List<ObjectInstance> all = [.. walls, g];
        foreach (float across in new[] { -2.4f, 0f, 2.4f })
            foreach (float way in new[] { 1f, -1f })
                Assert.True(Through(all, across, way) <= 0.2f, $"the gate at {g.X:F0},{g.Z:F0} stops a walker {across} m off its middle going {way}");
        Assert.True(Through(all, pier, 1f) > 1f && Through(all, -pier, 1f) > 1f, $"a pier of the gate at {g.X:F0},{g.Z:F0} stops no walker");
        var moved = g;
        (moved.X, moved.Z) = At(pier, 0f);
        int at = p.Works.IndexOf(g);
        p.Works[at] = moved;
        Assert.Contains("a road runs into a pier", field.GateFault(p), StringComparison.Ordinal);
        Assert.True(Through([.. walls, moved], 0f, 1f) > 1f, $"a pier moved into the road at {g.X:F0},{g.Z:F0} stops no walker");
        FootingCarriesThePier(field, p, g, at);
        p.Works[at] = g;
        foreach (float side in new[] { -1f, 1f })
        {
            var (px, pz) = At(side * (pier + 0.5f * Structures.GatePierM - 0.5f), 0f);
            var beside = walls.MinBy(o =>
            {
                ObjectField.Rotate(o, 0.5f * Structures.WallSpan * o.Size, 0f, 0f, out float hx, out _, out float hz);
                return ObjectField.PointSegment2(px, pz, o.X - hx, o.Z - hz, o.X + hx, o.Z + hz);
            });
            int k = p.Members.IndexOf(beside);
            p.Members.RemoveAt(k);
            Assert.Contains("walkable gap", field.WallGap(p), StringComparison.Ordinal);
            p.Members.Insert(k, beside);
            ObjectField.Rotate(beside, 0f, 0f, 2f, out float ox, out _, out float oz);
            float X(float s) => beside.X + s * ox;
            float Z(float s) => beside.Z + s * oz;
            ObjectField.Rotate(beside, Walk.Radius, 0f, 0f, out float bx, out _, out float bz);
            bool Body(ObjectInstance o) => field.WallCovers(o, beside.X, beside.Z) || field.WallCovers(o, beside.X + bx, beside.Z + bz) || field.WallCovers(o, beside.X - bx, beside.Z - bz);
            Assert.True(left(all, X(1f), Z(1f), X(-1f), Z(-1f)) > 1f && left(all.Where(o => o.Equals(g) || !Body(o)).ToList(), X(1f), Z(1f), X(-1f), Z(-1f)) <= 0.2f, $"the wall beside the gate at {g.X:F0},{g.Z:F0} stops no walker");
        }
        Assert.Null(field.WallGap(p));
        Assert.Null(field.GateFault(p));
    }

    static void FootingCarriesThePier(ObjectField field, TownPlan p, ObjectInstance g, int at)
    {
        const float over = 0.3f, rim = 0.2f;
        float u = g.Size * Structures.TownGateU;
        var (raised, plots) = (g, p.Plots);
        raised.Y += (Structures.GateFootM + over) * u;
        p.Works[at] = raised;
        Assert.Contains("whose pier fails: too steep", field.GateFault(p), StringComparison.Ordinal);
        foreach (float side in new[] { -1f, 1f })
        {
            FeatureEdit Foot(int marks)
            {
                ObjectField.Rotate(g, side * (Structures.GateHalfM * u - rim), 0f, 0f, out float ax, out _, out float az);
                ObjectField.Rotate(g, side * ((Structures.GateHalfM + Structures.GatePierM) * u + rim), 0f, 0f, out float bx, out _, out float bz);
                return new FeatureEdit
                {
                    Kind = FeatureEdit.Carve, Shape = FeatureEdit.Pad, W = 0.5f * Structures.GateDeepM * u + rim, T = 0.6f, F = marks,
                    Ax = g.X + ax, Az = g.Z + az, Bx = g.X + bx, Bz = g.Z + bz, Ay = raised.Y, By = raised.Y,
                };
            }
            p.Plots = [.. p.Plots, Foot(side < 0f ? FeatureEdit.PadFooting : 0)];
            Assert.Contains("whose pier fails: too steep", field.GateFault(p), StringComparison.Ordinal);
            if (side > 0f) p.Plots = [.. p.Plots[..^1], Foot(FeatureEdit.PadFooting)];
        }
        Assert.DoesNotContain("pier fails", field.GateFault(p) ?? "", StringComparison.Ordinal);
        p.Plots = plots;
    }

    static readonly int[] HeadingSeeds = { 16, 8, 4, 1 };

    [Theory]
    [InlineData(0f)]
    [InlineData(22.5f)]
    public void StreetHeadingsFollowTheSiteNotTheRaster(float turn)
    {
        const double even = 10.0 / 45.0, tolerance = 0.04;
        double steep = 0;
        var tiers = new (double[] Near, double Total)[HeadingSeeds.Length];
        for (int tier = 0; tier < tiers.Length; tier++)
        {
            var near = new double[4];
            double total = 0;
            for (ulong seed = 1; seed <= (ulong)HeadingSeeds[tier]; seed++)
            {
                var p = Streets(Sandbox.TownSite(tier, 0f, turn, seed), tier, turn);
                for (int s = 0; s < p.Streets; s++)
                    for (int i = p.StreetStart[s]; i + 1 < p.StreetStart[s + 1]; i++)
                    {
                        double m = p.SegmentM(i);
                        if (m <= 0) continue;
                        if (p.SegClass[i] == StreetClass.Lane || p.SegClass[i] == StreetClass.Stair) steep += m;
                        double deg = Math.Atan2(p.Points[2 * i + 3] - p.Points[2 * i + 1], p.Points[2 * i + 2] - p.Points[2 * i]) * 180 / Math.PI;
                        total += m;
                        for (int f = 0; f < near.Length; f++)
                        {
                            double a = ((deg - f * 11.25) % 45 + 45) % 45;
                            if (Math.Min(a, 45 - a) <= 5) near[f] += m;
                        }
                    }
            }
            tiers[tier] = (near, total);
        }
        double all = tiers.Sum(t => t.Total);
        var share = Enumerable.Range(0, 4).Select(f => tiers.Sum(t => t.Near[f]) / all).ToArray();
        string report = $"turn {turn}: {all / 1000:0.0} km, raster {share[0]:P1}, shifted 11.25 {share[1]:P1}, 22.5 {share[2]:P1}, 33.75 {share[3]:P1}; "
            + string.Join("; ", tiers.Select((t, k) => $"{TownGround.Tiers[k].Name} {t.Total / 1000:0.0} km " + string.Join(" ", t.Near.Select(n => $"{n / t.Total:P1}"))));
        Assert.True(Math.Abs(share[0] - even) <= tolerance, report);
        Assert.True(steep == 0, $"{steep:0} m of lane or stair on flat ground");
    }
}
