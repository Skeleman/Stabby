using System.Globalization;
using Stabby.Cache;
using Stabby.World;

namespace Stabby.Cli;

static class TownBake
{
    const float EyeM = 1.7f, RoofM = 12f, OverM = 60f, RoofShare = 0.45f, OverShare = 1.3f, AheadM = 30f, SeenM = 60f, BesideM = 14f, ClearM = 4f, BackM = 16f, ViewX = 0.8f, ViewZ = -0.6f, SunX = -0.64f, SunZ = 0.77f, SunShare = 0.3f, StraightShare = 0.7f;

    public static int Tier(string name)
    {
        int tier = Array.FindIndex(TownGround.Tiers, t => t.Name == name);
        return tier >= 0 ? tier : throw new ArgumentException($"--town {name}: one of {string.Join(", ", TownGround.Tiers.Select(t => t.Name))}");
    }

    public static int Spawn(WorldConfig c, int tier)
    {
        float mid = c.Size * 0.5f, away = OverShare * TownStreets.BandM(TownGround.Tiers[tier].Buildings) / c.CellMeters;
        return (int)(mid + ViewZ * away) * c.Size + (int)(mid + ViewX * away);
    }

    public static TownPlan[] Today(GeneratedWorld w, TerrainDetail detail, Features.NaturalStage stage, int tier)
    {
        var all = w.Objects.Towns.ToList();
        int town = all.FindIndex(t => t.Tier == tier);
        TownPlan[] plans;
        try
        {
            w.Objects.Towns.RemoveAll(t => t != all[town]);
            plans = ObjectField.ManMade(w, detail, stage).TownPlans();
        }
        finally
        {
            w.Objects.Towns.Clear();
            w.Objects.Towns.AddRange(all);
        }
        if (plans.Length == 0) return ObjectField.ManMade(w, detail, stage).TownPlans();
        foreach (var p in plans) p.Town = town;
        return plans;
    }

    public static TownPlan[] Streets(GeneratedWorld w, TerrainDetail detail, Features.NaturalStage stage, int tier, Action<string> say)
    {
        var row = TownGround.Tiers[tier];
        int town = w.Objects.Towns.FindIndex(t => t.Tier == tier);
        var t = w.Objects.Towns[town];
        float mid = w.Config.Size * w.Config.CellMeters * 0.5f;
        ulong key = TownStreets.Key(w, 0);
        stage.Towns = [];
        var wild = ObjectField.ManMade(w, detail, stage);
        var p = TownStreets.Plan(w, detail, wild.Rivers, key, mid, mid, row.Buildings, row.Rings, TownGround.Arrivals(key, tier, 0f), keeps: wild.StreetKeeps(t));
        var plan = ObjectField.StreetTown(p, w.Objects, town, 0);
        stage.Towns = [plan];
        var field = ObjectField.ManMade(w, detail, stage);
        var plots = TownPlots.Cut(p, TownPlots.Key(w, key), field.StreetKit(p, t), row.Rings, row.Buildings);
        field.SeatPlots(p, plots, t);
        field.Settle(plan, plots);
        say($"new layout: {plots.Buildings.Count} of {row.Buildings} buildings, {plots.Padded} pads, {plots.Levelled} levelled, {plots.Walled} walled, {p.Streets} streets");
        TownFronts.Report(p, plots, plan.Members, w.Objects, row.Rings, say);
        return stage.Towns;
    }

    public static void Report(GeneratedWorld w, TerrainDetail detail, ObjectField field, Action<string> say)
    {
        if (field.TownPlans().FirstOrDefault() is not { } p)
        {
            say("no town plan");
            return;
        }
        var lost = p.Members.Where(o => field.Unpadded(o)).ToList();
        say($"town: {p.Members.Count} buildings and sites, {lost.Count} without a pad left out, {p.Plots.Length} plots, {p.Works.Count} works, {p.Lanes.Length / 4} lane pieces, radius {p.Radius:F0} m");
        foreach (var g in p.Members.GroupBy(o => w.Objects.Objects[o.Def].Id).OrderBy(g => g.Key, StringComparer.Ordinal)) say($"  {g.Key} {g.Count()}");
        say("poses " + string.Join(";", Poses(w, detail, p)));
    }

    static IEnumerable<string> Poses(GeneratedWorld w, TerrainDetail detail, TownPlan p)
    {
        float Y(float x, float z) => ObjectField.GroundAt(detail, w.Config.CellMeters, x, z);
        string Pose(string name, float x, float z, float up, float ax, float az, float aim) =>
            string.Create(CultureInfo.InvariantCulture, $"{name},{x:F1},{Y(x, z) + up:F1},{z:F1},{ax:F1},{Y(ax, az) + aim:F1},{az:F1}");
        foreach (var (name, radial, near, far) in new[] { ("main", true, 0.1f, 0.6f), ("side", false, 0.1f, 0.4f) })
        {
            int most = -1;
            float ex = 0f, ez = 0f, ux = 0f, uz = 0f;
            for (int k = 0; k + 3 < p.Lanes.Length; k += 4)
                for (int end = 0; end < 4; end += 2)
                {
                    float x = p.Lanes[k + end], z = p.Lanes[k + end + 1], dx = p.Lanes[k + 2 - end] - x, dz = p.Lanes[k + 3 - end] - z, l = MathF.Sqrt(dx * dx + dz * dz), rx = p.X - x, rz = p.Z - z, r = MathF.Sqrt(rx * rx + rz * rz);
                    if (l < 1f || r < near * p.Radius || r > far * p.Radius) continue;
                    dx /= l;
                    dz /= l;
                    float along = MathF.Abs(dx * rx + dz * rz) / r;
                    if (radial ? along < StraightShare : along > 1f - StraightShare) continue;
                    if (dx * SunX + dz * SunZ > -SunShare) continue;
                    int seen = 0;
                    foreach (var o in p.Members)
                    {
                        float ox = o.X - x, oz = o.Z - z, ahead = ox * dx + oz * dz, side = MathF.Abs(ox * dz - oz * dx);
                        if (ahead > 0f && ahead < SeenM && side < BesideM) seen += side < ClearM ? -1 : 1;
                    }
                    if (seen > most) (most, ex, ez, ux, uz) = (seen, x, z, dx, dz);
                }
            if (most >= 0) yield return Pose(name, ex, ez, EyeM, ex + ux * AheadM, ez + uz * AheadM, EyeM);
        }
        var walled = p.Plots.Where(q => q.PadCuts != 0 || q.PadFills != 0).ToList();
        if (walled.Count > 0)
        {
            float High(FeatureEdit q) => MathF.Abs(Y(0.5f * (q.Ax + q.Bx), 0.5f * (q.Az + q.Bz)) - q.Ay);
            var q = walled.OrderByDescending(High).First();
            float cx = 0.5f * (q.Ax + q.Bx), cz = 0.5f * (q.Az + q.Bz);
            p.LaneGap(cx, cz, out float qx, out float qz);
            float dx = cx - qx, dz = cz - qz, l = MathF.Max(1e-3f, MathF.Sqrt(dx * dx + dz * dz));
            yield return Pose("hill", qx - dz / l * BackM, qz + dx / l * BackM, EyeM, cx, cz, EyeM);
        }
        yield return Pose("roof", p.X + SunX * RoofShare * p.Radius, p.Z + SunZ * RoofShare * p.Radius, RoofM, p.X, p.Z, 2f);
        yield return Pose("over", p.X + SunX * OverShare * p.Radius, p.Z + SunZ * OverShare * p.Radius, OverM, p.X, p.Z, 0f);
    }
}
