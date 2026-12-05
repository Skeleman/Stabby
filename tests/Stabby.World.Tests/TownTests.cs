using Stabby.World;

namespace Stabby.World.Tests;

public class TownTests
{
    static readonly ObjectLibrary Objects = TestWorlds.Objects;

    [Fact]
    public void TownsPlaceTheirSitesAndPassTheCheck()
    {
        var (w, _, edits, field) = TestWorlds.Get(TestWorlds.DefaultSeed);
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
    public void HouseDoorsFaceTheLane()
    {
        var (_, _, _, field) = TestWorlds.Get(TestWorlds.DefaultSeed);
        int house = Objects.Objects.FindIndex(o => o.Id == "house"), seen = 0;
        foreach (var p in field.TownPlans())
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
        Assert.Contains(field.TownPlans(), p => !p.StraightLanes());
    }

    [Fact]
    public void TownsAreDeterministicAcrossFields()
    {
        var (w, detail, edits, field) = TestWorlds.Get(TestWorlds.DefaultSeed);
        var again = new ObjectField(w, detail, edits, Objects).TownPlans();
        var plans = field.TownPlans();
        Assert.Equal(plans.Length, again.Length);
        for (int k = 0; k < plans.Length; k++)
            Assert.Equal(plans[k].Members.Select(m => (m.Def, m.X, m.Z, m.Size, m.Variant)), again[k].Members.Select(m => (m.Def, m.X, m.Z, m.Size, m.Variant)));
    }
    [Fact]
    public void DistrictsFollowTheLand()
    {
        var (_, _, _, field) = TestWorlds.Get(TestWorlds.DefaultSeed);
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
            var ground = new List<float>();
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
                if (def.Parts[0].Shape == ObjectPart.House || def.Parts[0].Shape == ObjectPart.TownBuilding) ground.Add(h);
            }
            if (civic.Count < 2) continue;
            ground.Sort();
            float median = ground[ground.Count / 2];
            foreach (var c in civic)
                if (c.role == Structures.Shrine) { shrines++; Assert.True(c.h >= median, $"shrine at {c.h:F1} m below town median {median:F1}"); }
                else if (c.role == Structures.Market) { markets++; Assert.True(civic.All(o => o.role == Structures.Shrine || o.r >= c.r), $"market {c.r:F0} m from the crossroads"); }
        }
        Assert.True(shrines > 0 && markets > 0, $"{shrines} shrines, {markets} markets on the default seed");
    }
}
