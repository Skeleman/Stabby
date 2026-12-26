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
            Assert.True(p.Members.Count(m => Objects.Objects[m.Def].Id == "house") >= 2, $"town at {p.X:F0},{p.Z:F0} has {p.Members.Count} sites");
        }
        Assert.True(plans.Length >= 4, $"{plans.Length} towns");
    }

    [Fact]
    public void OutlineFollowsShortenedRaysAndWallsSkipClosedSides()
    {
        var p = new TownPlan { X = 100, Z = 100, Ux = 1, Uz = 0, Radius = 50, WallM = 40, Edge = new float[TownPlan.Rays] };
        for (int k = 0; k < TownPlan.Rays; k++) p.Edge[k] = k >= 3 && k <= 5 ? 20 : 50;
        p.Stops = 0b111000;
        p.Edge[12] = 35;
        Assert.True(p.Inside(130, 100, 5));
        Assert.False(p.Inside(100, 130, 0));
        Assert.True(p.Inside(100, 115, 0));
        Assert.True(p.Closed(4) && !p.Closed(0));
        Assert.Equal(20, p.WallAt(4));
        Assert.Equal(50, p.WallAt(0));
        Assert.True(!p.Natural(12) && !p.Closed(12));
        Assert.Equal(35, p.WallAt(12));
        Assert.Equal(4, p.Sector(100 - 3, 100 + 15));
    }

    [Fact]
    public void EachTownRaisesOneLandmarkOnHighCentralCivicGround()
    {
        int mark = Objects.Objects.FindIndex(o => o.Id == "town-landmark"), high = 0, central = 0, plans = 0;
        foreach (var (w, detail, _, field) in Mini.Main.All.Concat(Mini.Fords.All))
        {
            foreach (var p in field.TownPlans())
            {
                int i = p.Members.FindIndex(m => m.Def == mark);
                if (i < 0 && p.Works.Exists(m => m.Def == mark)) continue;
                Assert.True(i >= 0, $"town at {p.X:F0},{p.Z:F0} has no landmark");
                var t = Objects.Towns[p.Town];
                Assert.Equal(TownDistrict.Civic, t.Districts[p.MemberDistricts[i]].Role);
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
        int house = Objects.Objects.FindIndex(o => o.Id == "house"), seen = 0;
        var plans = Hamlets.Value.Concat(HillHamlets.Value).SelectMany(b => b.Place.Field.TownPlans()).ToList();
        foreach (var p in plans)
            foreach (var m in p.Members)
            {
                if (m.Def != house) continue;
                seen++;
                float fx = 2 * (m.Qx * m.Qz + m.Qw * m.Qy), fz = 1 - 2 * (m.Qx * m.Qx + m.Qy * m.Qy);
                float gap = p.LaneGap(m.X, m.Z, out float qx, out float qz);
                float toward = (fx * (qx - m.X) + fz * (qz - m.Z)) / Math.Max(gap, 1e-3f);
                Assert.True(toward > 0.9f, $"house at {m.X:F0},{m.Z:F0} faces {fx:F2},{fz:F2}, lane point {qx:F0},{qz:F0}");
            }
        Assert.True(seen > 0, "no house placed");
        Assert.Contains(plans, p => !p.StraightLanes());
    }

    [Fact]
    public void TownsAreDeterministicAcrossFields()
    {
        int towns = 0;
        foreach (var box in Hamlets.Value.Concat(HillHamlets.Value))
        {
            var again = new ObjectField(box.W, box.Detail, box.Place.Edits, Objects).TownPlans();
            var plans = box.Place.Field.TownPlans();
            towns += plans.Length;
            Assert.Equal(plans.Length, again.Length);
            for (int k = 0; k < plans.Length; k++)
                Assert.Equal(plans[k].Members.Select(m => (m.Def, m.X, m.Z, m.Size, m.Variant)), again[k].Members.Select(m => (m.Def, m.X, m.Z, m.Size, m.Variant)));
        }
        Assert.True(towns > 0, "no town in any of the boxes");
    }

    static bool ShrineAndMarket(TestWorlds.Placed p)
    {
        var roles = p.Field.TownPlans().Where(t => t.Members.Count(m => Objects.Objects[m.Def].Parts[0].Shape == ObjectPart.TownBuilding) >= 2).SelectMany(CivicRoles).ToHashSet();
        return roles.Contains(Structures.Shrine) && roles.Contains(Structures.Market);
    }

    [Fact]
    public void DistrictsFollowTheLand()
    {
        var at = Mini.Fords.With("towns of two or more civic buildings that hold a shrine and a market", ShrineAndMarket);
        var field = at.Field;
        int shrines = 0, markets = 0;
        foreach (var p in field.TownPlans())
        {
            var t = Objects.Towns[p.Town];
            Assert.Equal(p.Members.Count, p.MemberDistricts.Length);
            Assert.Equal(p.Plots.Length, p.PlotDistricts.Length);
            foreach (int d in p.PlotDistricts) Assert.InRange(d, 0, t.Districts.Count - 1);
            int ends = 0;
            for (int k = 0; k + 3 < p.Lanes.Length; k += 4)
                if (Math.Abs(p.Lanes[k] - p.X) + Math.Abs(p.Lanes[k + 1] - p.Z) < 1f) ends++;
            Assert.True(ends >= 2, $"town at {p.X:F0},{p.Z:F0} centre joins {ends} lanes");
            var civic = new List<(float r, float h, int role)>();
            for (int i = 0; i < p.Members.Count; i++)
            {
                var m = p.Members[i];
                var def = Objects.Objects[m.Def];
                int d = p.MemberDistricts[i];
                if (def.Id == t.Wall) { Assert.Equal(-1, d); continue; }
                Assert.InRange(d, 0, t.Districts.Count - 1);
                var site = t.Sites.FirstOrDefault(s => s.ObjectId == def.Id);
                if (site != null) Assert.True(t.Districts[d].Fits(site.Place), $"{def.Id} in {TownDistrict.RoleNames[t.Districts[d].Role]}");
                float r = MathF.Sqrt((m.X - p.X) * (m.X - p.X) + (m.Z - p.Z) * (m.Z - p.Z)), h = field.GroundAt(m.X, m.Z);
                if (t.Districts[d].Role == TownDistrict.Market) Assert.True(r < p.Radius, $"market {def.Id} {r:F0} m out, radius {p.Radius:F0}");
                if (def.Parts[0].Shape == ObjectPart.TownBuilding) civic.Add((r, h, m.Variant / Structures.Styles));
            }
            if (civic.Count < 2) continue;
            foreach (var c in civic)
                if (c.role == Structures.Shrine) { shrines++; Assert.True(civic.All(o => (p.CraftArc > 0 && o.role is Structures.Smithy or Structures.Workshop) || c.h >= o.h), $"shrine at {c.h:F1} m, below another civic building"); }
                else if (c.role == Structures.Market) { markets++; Assert.True(civic.All(o => o.role == Structures.Shrine || (p.CraftArc > 0 && o.role is Structures.Smithy or Structures.Workshop) || o.r >= c.r), $"market {c.r:F0} m from the crossroads"); }
        }
        Assert.True(shrines > 0 && markets > 0, $"{shrines} shrines, {markets} markets on seed {at.Seed}");
    }

    [Fact]
    public void CraftQuarterTakesTheSmithyAndAWedgeOfPlots()
    {
        var at = Mini.Main.With("a craft quarter", p => p.Field.TownPlans().Any(t => t.CraftArc != 0));
        var field = at.Field;
        int quarters = 0;
        foreach (var p in field.TownPlans())
        {
            if (p.CraftArc == 0) continue;
            quarters++;
            var t = Objects.Towns[p.Town];
            int craft = t.Districts.FindIndex(d => d.Role == TownDistrict.Craft);
            Assert.Contains(craft, p.MemberDistricts);
            int smithy = p.Members.FindIndex(m => Objects.Objects[m.Def].Parts[0].Shape == ObjectPart.TownBuilding && m.Variant / Structures.Styles == Structures.Smithy);
            Assert.Equal(craft, p.MemberDistricts[smithy]);
            for (int i = 0; i < p.Plots.Length; i++)
                if (p.PlotDistricts[i] == craft) Assert.True(p.InCraft(p.Sector(0.5f * (p.Plots[i].Ax + p.Plots[i].Bx), 0.5f * (p.Plots[i].Az + p.Plots[i].Bz))));
        }
        Assert.True(quarters > 0, $"no craft quarter on seed {at.Seed}");
    }

    internal static bool Dry(ObjectField field, TownPlan p)
    {
        float r = ObjectField.TownRadius(Objects.Towns[p.Town]), gap = float.MaxValue;
        for (int k = 0; k < TownPlan.Rays; k++)
        {
            p.Ray(k, r, out float ax, out float az);
            p.Ray(k + 1, r, out float bx, out float bz);
            gap = MathF.Min(gap, field.HarbourGap(0.5f * (ax + bx), 0.5f * (az + bz), ObjectField.HarbourShoreM));
        }
        return gap > ObjectField.HarbourShoreM;
    }

    [Fact]
    public void HarbourQuarterTakesTheWaterSide()
    {
        int harbours = 0, dry = 0;
        foreach (var (field, p) in Towns(Mini.Main))
        {
            var t = Objects.Towns[p.Town];
            if (Dry(field, p)) { Assert.Equal(0, p.HarbourArc); dry++; continue; }
            if (p.HarbourArc == 0) continue;
            harbours++;
            int harbour = t.Districts.FindIndex(d => d.Role == TownDistrict.Harbour);
            Assert.Contains(harbour, p.MemberDistricts);
            for (int k = 0; k < TownPlan.Rays; k++) Assert.False(p.InHarbour(k) && p.InCraft(k));
            for (int i = 0; i < p.Plots.Length; i++)
                if (p.PlotDistricts[i] == harbour) Assert.True(p.InHarbour(p.Sector(0.5f * (p.Plots[i].Ax + p.Plots[i].Bx), 0.5f * (p.Plots[i].Az + p.Plots[i].Bz))));
        }
        Assert.True(harbours > 0 && dry > 0, $"{harbours} harbour towns and {dry} dry towns on the mainlands");
    }
    [Fact]
    public void HillsideLanesWindAcrossTheSlope()
    {
        static bool Winds(ObjectField f, float[] l)
        {
            for (int from = 0; from + 3 < l.Length; from += 4)
            {
                float climbs = 0;
                for (int k = from; k + 3 < l.Length && (k == from || (l[k] == l[k - 2] && l[k + 1] == l[k - 1])); k += 4)
                {
                    climbs += f.LaneSteepM(l[k], l[k + 1], l[k + 2], l[k + 3]);
                    if (climbs < f.LaneSteepM(l[from], l[from + 1], l[k + 2], l[k + 3]) - 0.5f) return true;
                }
            }
            return false;
        }
        var box = Enumerable.Range(1, 32).Select(s => Sandbox.Town(12f, seed: (ulong)s))
            .FirstOrDefault(b => b.Place.Field.Roads().Any(r => r.Steps != 0) && b.Place.Field.TownPlans().Any(p => Winds(b.Place.Field, p.Lanes)));
        Assert.True(box != null, "no 12 degree hamlet sandbox of 32 keeps a stepped lane and one that goes round a climb");
        var (w, edits, field) = (box.W, box.Place.Edits, box.Place.Field);
        var errors = new List<string>();
        WorldChecks.CheckTowns(w, new EditGrid(edits, box.Span), field, errors);
        Assert.True(errors.Count == 0, string.Join("; ", errors));
        float worst = 0, len = 0, steep = 0, all = 0;
        foreach (var p in field.TownPlans())
        {
            var l = p.Lanes; float tl = 0, ts = 0;
            for (int k = 0; k + 3 < l.Length; k += 4)
            {
                ts += field.LaneSteepM(l[k], l[k + 1], l[k + 2], l[k + 3]);
                tl += MathF.Sqrt((l[k + 2] - l[k]) * (l[k + 2] - l[k]) + (l[k + 3] - l[k + 1]) * (l[k + 3] - l[k + 1]));
            }
            all += ts;
            if (!p.Rows && ts / tl > worst) { worst = ts / tl; len = tl; steep = ts; }
        }
        Assert.True(all > 0, "the stepped hamlet sandbox has no climbing lane");
        Assert.True(worst < 0.2f, $"{steep:F0} of {len:F0} m of lane climbs past the lane grade");
    }

    [Fact]
    public void HillsideHousesStandInRows()
    {
        var towns = Towns(Mini.Main, Mini.Fords).ToList();
        var rows = towns.Where(t => t.p.Rows && Enumerable.Range(0, t.p.Lanes.Length / 4).Any(g => ObjectField.RowLink(t.p, 4 * g))).ToList();
        Assert.True(rows.Count > 0 && towns.Any(t => !t.p.Rows), $"{rows.Count} linked rows towns and {towns.Count(t => !t.p.Rows)} towns without rows on the mainlands and ford coasts");
        foreach (var (field, p) in rows)
        {
            Assert.Null(WorldChecks.RowFault(field, p));
            Assert.True(field.Neighbours(p) >= 2, $"{field.Neighbours(p)} houses share a level at {p.X:F0},{p.Z:F0}");
            var across = new TownPlan { X = p.X, Z = p.Z, Ux = -p.Uz, Uz = p.Ux, Lanes = p.Lanes };
            float along = field.RowClimb(p), up = field.RowClimb(across);
            Assert.True(along == 0 || up > along, $"rows town at {p.X:F0},{p.Z:F0}: the links climb {up}, the rows {along}");
        }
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
        var beach = Sandbox.Town(seed: 6, shoreM: 60f, sandM: 1.9f);
        var shore = beach.Place.Field;
        int bush = Objects.Objects.FindIndex(o => o.Id == "bush");
        Assert.Contains(shore.TownPlans().SelectMany(p => p.Plots), q => q.Tilled && !shore.Rooted(bush, 0.5f * (q.Ax + q.Bx), 0.5f * (q.Az + q.Bz), shore.GroundAt(0.5f * (q.Ax + q.Bx), 0.5f * (q.Az + q.Bz))));
        var errors = new List<string>();
        WorldChecks.CheckTowns(beach.W, new EditGrid(beach.Place.Edits, beach.Span), shore, errors);
        Assert.Empty(errors);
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
    [InlineData(1, 0f, 12f)]
    [InlineData(2, 0f, 12f)]
    [InlineData(3, 0f, 12f)]
    [InlineData(2, 20f, 12f)]
    [InlineData(3, 0f, 16f)]
    [InlineData(2, 0f, 0f, TownWater.Sea)]
    [InlineData(1, 0f, 0f, TownWater.Lake)]
    [InlineData(1, 0f, 0f, TownWater.River)]
    [InlineData(0, 0f, 0f, TownWater.Lake)]
    public void StreetPlansPassTheirCheckRepeatAndRerollOneQuarterAlone(int tier, float cliffM, float degrees, TownWater water = TownWater.Corner)
    {
        var box = Sandbox.TownSite(tier, degrees, cliffM: cliffM, water: water);
        box.Detail.Memoize = true;
        var def = box.W.Objects.Towns.First(t => t.Tier == tier);
        var stage = Features.Natural(box.W, box.Detail, Features.Rock(box.W, box.Detail));
        stage.Towns = [];
        var keeps = ObjectField.ManMade(box.W, box.Detail, stage).StreetKeeps(def);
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
        if (tier == 0 && degrees > 0f)
            Assert.Equal("", string.Join("; ", new[] { (1ul, 13f), (1ul, 14f), (1ul, 15f), (10ul, 16.2f), (2ul, 17f) }.Select(k =>
            {
                var other = Sandbox.TownSite(3, k.Item2, seed: k.Item1);
                other.Detail.Memoize = true;
                var natural = Features.Natural(other.W, other.Detail, Features.Rock(other.W, other.Detail));
                natural.Towns = [];
                float m = SteppedMain(Streets(other, 3, keeps: ObjectField.ManMade(other.W, other.Detail, natural).StreetKeeps(other.W.Objects.Towns.First(t => t.Tier == 3))));
                return m == 0f ? "" : $"seed {k.Item1} at {k.Item2} degrees: {m:0.0} m";
            }).Where(m => m != "")));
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
        TownPlotPlan Cut(int quarter = -1, int block = -1) => TownPlots.Cut(p, TownPlots.Key(box.W, 0), kit, TownGround.Tiers[tier].Rings, wanted, quarter, block);
        long[][] Records(TownPlotPlan cut) => Enumerable.Range(0, cut.Blocks.Length).Select(cut.Record).ToArray();
        var town = Cut();
        field.SeatPlots(p, town, def);
        var same = redraw ? Records(town) : [];
        int[] why = town.Reasons();
        string seats = $"{town.Plots.Length} plots, {town.Buildings.Count} buildings of {wanted}: " + string.Join(", ", TownPlot.ReasonNames.Select((name, k) => $"{name} {why[k]}"));
        var lost = TownStreetChecks.PlotFaults(p, town, field, TownPlots.Least(wanted), TownPlots.Most(wanted));
        Assert.True(lost.Count == 0, $"{lost.Count} plot faults ({seats}): " + string.Join("; ", lost.Take(6)));
        Assert.True(why[TownPlot.Shallow] == 0 && town.Plots.All(u => u.House != null && u.Frontage >= u.House.WidthM(0f) - TownPlots.OverlapSlackM && u.Depth >= kit.DepthM(u.House, 0f) - TownPlots.OverlapSlackM), $"a plot is smaller than the house drawn for it: {seats}");
        Assert.True(town.Landmark >= 0 && town.Plots[town.Landmark].Building >= 0 && town.Capped == 0 && town.LandmarkMisses == 0, seats);
        if (redraw)
        {
            int b = Array.FindIndex(town.Blocks, town.Blocks.Length / 2, u => u.Count > 1);
            var redrawn = Cut(town.Blocks[b].Quarter, town.Blocks[b].Block);
            field.SeatPlots(p, redrawn, def);
            Assert.Equal(same.Length, redrawn.Blocks.Length);
            Assert.NotEqual(same[b], redrawn.Record(b));
            for (int k = 0; k < same.Length; k++)
                if (k != b) Assert.True(same[k].AsSpan().SequenceEqual(redrawn.Record(k)), $"a new draw in block {b} changed block {k}");
        }
        field.Settle(p, built, town);
        if (front != null)
        {
            var wet = TownStreetChecks.WaterFaults(p, town, built, field, box.W.Config, def.Waterfront.EdgeM > 0f, water == TownWater.Sea);
            Assert.True(wet.Count == 0, $"{wet.Count} water faults: " + string.Join("; ", wet.Take(6)));
            var dry = Streets(box, tier, keeps: keeps, ground: ground, water: water);
            var inland = ObjectField.StreetTown(dry, box.Detail, box.W.Objects, box.W.Objects.Towns.IndexOf(def), 0);
            stage.Towns = [inland];
            Assert.Contains(TownStreetChecks.WaterFaults(dry, town, inland, ObjectField.ManMade(box.W, box.Detail, stage), box.W.Config, def.Waterfront.EdgeM > 0f, water == TownWater.Sea), f => f.StartsWith("the water street", StringComparison.Ordinal));
        }
        int banks = built.Plots.Count(q => q.Bank), beds = built.Plots.Count(q => q.Tilled), walls = built.Members.Count(o => field.IsTownWall(o.Def)), goods = built.Members.Count(o => field.IsGoods(o.Def));
        Assert.Equal((town.Buildings.Count, town.Padded), (built.Members.Count - walls - goods, built.Plots.Length - beds - banks));
        int rows = built.Members.Count(o => field.IsRowHouse(o.Def)), shared = town.Plots.Where(u => u.Row > 0 && u.Building >= 0).GroupBy(u => (u.Quarter, u.Block, u.Row)).Count(g => g.Count() > 1);
        Assert.True(tier < 2 || rows > 0 && shared > 0, $"{rows} row houses in {shared} rows: {seats}");
        int lanterns = built.Members.Count(o => field.IsRowHouse(o.Def) && Structures.RowLantern(o.Variant));
        Assert.True(rows < 50 || Math.Abs(lanterns - Structures.LanternShare * rows) <= 0.1f * rows, $"{lanterns} of {rows} row houses have a door lantern");
        Assert.True(built.Plots.All(q => !q.Tilled || field.IsField(built, q)) && beds > 0 == walls > 0, $"{beds} beds and {walls} wall pieces");
        var drawn = field.DrawnRoads();
        int unpaved = town.Plots.Count(q => q.Building >= 0 && !built.Grounds.Any(g => g.Kind != RoadSegment.Turf && g.Distance(q.Bx, q.Bz) <= g.HalfWidth + TownPlots.FrontGapM)), kept = field.Roads().Length;
        Assert.True(unpaved == 0 && drawn.Length == kept + built.Grounds.Length && drawn[^1].Kind == RoadSegment.Turf && Array.FindIndex(drawn, g => g.Kind > RoadSegment.Bridge) == kept, $"{size}; {steep:0} m of lane or stair; {unpaved} houses without a yard or a path, {built.Grounds.Length} ground strips");
        Assert.Null(WorldChecks.LaneFault(built) ?? WorldChecks.LaneCrossFault(built));
        string climbs = WorldChecks.LaneStepFault(field, built) ?? "no fault";
        Assert.True(climbs == "no fault", $"{size}: {climbs}");
        int ramp = -1, stair = -1;
        for (int k = 0; k < built.LaneClass.Length; k++)
        {
            bool steps = field.LaneStepped(built, 4 * k, 0, 1, out float climb), may = TownStreets.MayStep(built.LaneClass[k]);
            if (!may && climb > ObjectField.LaneGrade + 0.02f && climb < ObjectField.RoadGrade) ramp = k;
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
