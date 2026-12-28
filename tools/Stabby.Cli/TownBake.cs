using System.Globalization;
using System.Runtime.CompilerServices;
using Stabby.Cache;
using Stabby.World;

namespace Stabby.Cli;

static class TownBake
{
    const float EyeM = 1.7f, RoofM = 12f, OverM = 60f, RoofShare = 0.45f, OverShare = 1.3f, AheadM = 30f, SeenM = 60f, BesideM = 14f, ClearM = 4f, BackM = 16f, ViewX = 0.8f, ViewZ = -0.6f, SunX = -0.64f, SunZ = 0.77f, SunShare = 0.3f, StraightShare = 0.7f, RampBackM = 8f, WaterBackM = 24f, ShoreM = 30f, ShoreOverM = 45f;
    const int RampHouses = 3;

    public static int Tier(string name)
    {
        int tier = Array.FindIndex(TownGround.Tiers, t => t.Name == name);
        return tier >= 0 ? tier : throw new ArgumentException($"--town {name}: one of {string.Join(", ", TownGround.Tiers.Select(t => t.Name))}");
    }

    public static TownWater Water(string name) => Enum.TryParse<TownWater>(name, true, out var w) ? w : throw new ArgumentException($"--water {name}: one of {string.Join(", ", Enum.GetNames<TownWater>()).ToLowerInvariant()}");

    public static int Spawn(WorldConfig c, int tier)
    {
        float mid = c.Size * 0.5f, away = OverShare * TownStreets.BandM(TownGround.Tiers[tier].Buildings) / c.CellMeters;
        return (int)(mid + ViewZ * away) * c.Size + (int)(mid + ViewX * away);
    }

    public static TownPlan[] Streets(GeneratedWorld w, TerrainDetail detail, Features.NaturalStage stage, int tier, Action<string> say, TownWater water = TownWater.Corner)
    {
        var row = TownGround.Tiers[tier];
        int town = w.Objects.Towns.FindIndex(t => t.Tier == tier);
        float mid = w.Config.Size * w.Config.CellMeters * 0.5f;
        ulong key = TownStreets.Key(w, 0);
        stage.Towns = [];
        stage.Finds = Array.FindAll(stage.Finds, o => !ObjectField.NaturalFind(w.Objects.Objects[o.Def].Placement.Discovery));
        var wild = ObjectField.ManMade(w, detail, stage);
        var plots = wild.LayStreets(town, 0, key, mid, mid, row.Buildings, row.Rings, TownGround.Arrivals(key, tier, 0f, water), out var p, out var plan);
        wild.Finish(plan, 0, []);
        wild.RankPeoples([plan]);
        stage.Towns = [plan];
        var field = ObjectField.ManMade(w, detail, stage);
        say($"new layout: {plots.Buildings.Count} of {row.Buildings} buildings, {plots.Padded} pads, {plots.Levelled} levelled, {plots.Walled} walled, {p.Streets} streets");
        say(Ramps(field, plan));
        var lots = plan.Grounds.GroupBy(g => g.Kind).ToDictionary(g => g.Key, g => g.Count());
        int beds = plan.Plots.Count(q => q.Tilled), walls = plan.Members.Count(o => field.IsTownWall(o.Def));
        say($"ground: {lots.GetValueOrDefault(RoadSegment.Yard)} yard and {lots.GetValueOrDefault(RoadSegment.Path)} path strips in {plan.Grounds.Length * Unsafe.SizeOf<RoadSegment>()} bytes, {beds} fenced beds with {walls} wall pieces in {walls * Unsafe.SizeOf<ObjectInstance>() + 2 * beds * Unsafe.SizeOf<FeatureEdit>()} bytes");
        say(RampPose(w, detail, field, plan));
        TownFronts.Report(p, plots, plan.Members, w.Objects, row.Rings, say);
        return stage.Towns;
    }

    public static void Table(GeneratedWorld w, ObjectField field, Action<string> say)
    {
        var defs = w.Objects.Objects;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var graphs = field.TownGraphs();
        double ms = clock.Elapsed.TotalMilliseconds;
        foreach (var (p, g) in field.TownPlans().Zip(graphs))
        {
            var t = w.Objects.Towns[p.Town];
            var houses = p.Members.Where(o => defs[o.Def].Parts[0].Shape is ObjectPart.House or ObjectPart.RowHouse).GroupBy(o => (o.Def, o.Variant)).Select(g => g.Count()).ToList();
            var roles = Enumerable.Range(0, p.QuarterRoles.Length).GroupBy(p.RoleOf).OrderBy(g => g.Key).Select(g => $"{g.Count()} {g.Key}");
            say($"town {t.Id} at {p.X:F0},{p.Z:F0}: {p.Members.Count(o => field.Plotted(o.Def))} of {t.Buildings} buildings, {p.Members.Count} members, {houses.Sum()} houses in {houses.Count} looks, most common {(houses.Count == 0 ? 0 : 100 * houses.Max() / houses.Sum())} %, {p.Lanes.Length / 4} lanes, {p.Gates} gates, {(p.GateM > 0f ? "walled" : "open")}, radius {p.Radius:F0} m, {(p.Square.HalfWidth > 0f ? "round" : "no round")} square, quarters {string.Join(", ", roles)}; street graph {g.Nodes.Length} nodes, {g.Links.Length / 2} edges, {g.Doors.Length} doors: {WorldChecks.GraphFault(field, p, g) ?? "ok"}");
        }
        say(string.Create(CultureInfo.InvariantCulture, $"street graphs: {graphs.Sum(g => g.Nodes.Length)} nodes, {graphs.Sum(g => g.Links.Length / 2)} edges, {graphs.Sum(g => g.Doors.Length)} doors, {graphs.Sum(g => g.Nodes.Length * Unsafe.SizeOf<StreetNode>() + g.Links.Length * Unsafe.SizeOf<StreetLink>() + g.Doors.Length * Unsafe.SizeOf<TownDoor>())} bytes, derived in {ms:F1} ms"));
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

    static string PoseAt(GeneratedWorld w, TerrainDetail detail, string name, float x, float z, float up, float ax, float az, float aim)
    {
        float Y(float px, float pz) => ObjectField.GroundAt(detail, w.Config.CellMeters, px, pz);
        return string.Create(CultureInfo.InvariantCulture, $"{name},{x:F1},{Y(x, z) + up:F1},{z:F1},{ax:F1},{Y(ax, az) + aim:F1},{az:F1}");
    }

    static string RampPose(GeneratedWorld w, TerrainDetail detail, ObjectField field, TownPlan p)
    {
        string pose = "none";
        float steepest = 0f;
        for (int k = 0; k + 3 < p.Lanes.Length; k += 4)
        {
            field.LaneStepped(p, k, 0, 1, out float climb);
            if (TownStreets.MayStep(p.LaneClass[k / 4]) || climb <= steepest) continue;
            float dx = p.Lanes[k + 2] - p.Lanes[k], dz = p.Lanes[k + 3] - p.Lanes[k + 1], l = MathF.Sqrt(dx * dx + dz * dz);
            dx /= l;
            dz /= l;
            float x = p.Lanes[k] - dx * RampBackM, z = p.Lanes[k + 1] - dz * RampBackM;
            if (Seen(p, x, z, dx, dz) < RampHouses || p.LaneGap(x, z, out _, out _) > 0.25f * p.LaneWidthM) continue;
            steepest = climb;
            pose = string.Create(CultureInfo.InvariantCulture, $"{PoseAt(w, detail, "ramp", x, z, EyeM, x + dx * AheadM, z + dz * AheadM, EyeM)} at {climb:F3}");
        }
        return pose;
    }

    static int Seen(TownPlan p, float x, float z, float dx, float dz)
    {
        int seen = 0;
        foreach (var o in p.Members)
        {
            float ox = o.X - x, oz = o.Z - z, ahead = ox * dx + oz * dz, side = MathF.Abs(ox * dz - oz * dx);
            if (ahead > 0f && ahead < SeenM && side < BesideM) seen += side < ClearM ? -1 : 1;
        }
        return seen;
    }

    static string Ramps(ObjectField field, TownPlan p)
    {
        int ramps = 0, main = 0, side = 0, stepped = 0, runs = 0, past = 0;
        float most = 0f, highest = 0f;
        bool was = false;
        for (int k = 0; k + 3 < p.Lanes.Length; k += 4)
        {
            int pieces = ObjectField.LanePieces(p.Lanes[k], p.Lanes[k + 1], p.Lanes[k + 2], p.Lanes[k + 3]);
            for (int i = 0; i < pieces; i++)
            {
                bool steps = field.LaneStepped(p, k, i, pieces, out float climb);
                if (steps && !was) runs++;
                was = steps;
                if (TownStreets.MayStep(p.LaneClass[k / 4]))
                {
                    side++;
                    if (steps) stepped++;
                    highest = MathF.Max(highest, climb);
                    continue;
                }
                main++;
                if (climb > ObjectField.LaneGrade) ramps++;
                if (climb > TownStreets.GradeCap(p.LaneClass[k / 4])) past++;
                most = MathF.Max(most, climb);
            }
        }
        return string.Create(CultureInfo.InvariantCulture, $"streets: {ramps} of {main} main street pieces are ramps, {past} past the street grade, steepest {most:F3}; {stepped} of {side} side street pieces have steps in {runs} runs, steepest {highest:F3}");
    }

    static IEnumerable<string> Poses(GeneratedWorld w, TerrainDetail detail, TownPlan p)
    {
        string Pose(string name, float x, float z, float up, float ax, float az, float aim) => PoseAt(w, detail, name, x, z, up, ax, az, aim);
        float Y(float x, float z) => ObjectField.GroundAt(detail, w.Config.CellMeters, x, z);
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
                    int seen = Seen(p, x, z, dx, dz);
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
        int shore = -1;
        float nearest = float.PositiveInfinity;
        for (int k = 0; k + 3 < p.Lanes.Length; k += 4)
        {
            float dx = 0.5f * (p.Lanes[k] + p.Lanes[k + 2]) - p.X, dz = 0.5f * (p.Lanes[k + 1] + p.Lanes[k + 3]) - p.Z, d = dx * dx + dz * dz;
            if (p.LaneClass[k / 4] == StreetClass.Waterside && d < nearest) (shore, nearest) = (k, d);
        }
        if (shore >= 0)
        {
            float mx = 0.5f * (p.Lanes[shore] + p.Lanes[shore + 2]), mz = 0.5f * (p.Lanes[shore + 1] + p.Lanes[shore + 3]), sx = p.Lanes[shore + 2] - p.Lanes[shore], sz = p.Lanes[shore + 3] - p.Lanes[shore + 1], l = MathF.Max(1e-3f, MathF.Sqrt(sx * sx + sz * sz));
            sx /= l;
            sz /= l;
            float side = Y(mx - sz * WaterBackM, mz + sx * WaterBackM) < Y(mx + sz * WaterBackM, mz - sx * WaterBackM) ? 1f : -1f, nx = -sz * side, nz = sx * side;
            yield return Pose("quayside", mx - sx * WaterBackM + nx, mz - sz * WaterBackM + nz, EyeM, mx + sx * WaterBackM + 2f * nx, mz + sz * WaterBackM + 2f * nz, EyeM);
            foreach (var (name, along, off, up) in new[] { ("shore", 1f, ShoreM, EyeM), ("front", -1f, ShoreOverM, ShoreOverM) })
            {
                float px = mx + sx * WaterBackM * along + nx * off, pz = mz + sz * WaterBackM * along + nz * off;
                yield return Pose(name, px, pz, Y(mx, mz) - Y(px, pz) + up, mx, mz, 0f);
            }
        }
        yield return Pose("roof", p.X + SunX * RoofShare * p.Radius, p.Z + SunZ * RoofShare * p.Radius, RoofM, p.X, p.Z, 2f);
        yield return Pose("over", p.X + SunX * OverShare * p.Radius, p.Z + SunZ * OverShare * p.Radius, OverM, p.X, p.Z, 0f);
    }
}
