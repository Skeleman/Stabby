using Stabby.Content;
using Stabby.World;

namespace Stabby.Cli;

static class TownEnds
{
    const float SteepGrade = ObjectField.LaneStairGrade, TouchM = 0.05f, StepM = 1f, NearM = 60f;

    public static int Run(string map, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, ObjectLibrary objects, CaveLibrary caves, Action<string> say)
    {
        var w = WorldFile.Read(File.ReadAllBytes(map), biomes, materials).ReadyToPlace(objects, caves);
        var g = w.Bake?.Ground ?? throw new InvalidOperationException(map + " holds no baked ground");
        var detail = new TerrainDetail(w, g.Detail);
        var field = new ObjectField(w, detail, g.Edits, objects, g.Discoveries).Adopt(g.Field);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var graphs = field.TownGraphs();
        say($"street graphs derived in {clock.ElapsedMilliseconds} ms");
        var roads = g.Field.Roads.Where(r => r.Kind != RoadSegment.Yard && r.Kind != RoadSegment.Path).ToArray();
        var sum = new int[10];
        var water = new WaterQuery(w, detail, NearField.Lines(w), g.Brooks, field.LiquidPools());
        float Slope(float x, float z) => MathF.Sqrt(MathF.Pow(field.GroundAt(x + 2, z) - field.GroundAt(x - 2, z), 2) + MathF.Pow(field.GroundAt(x, z + 2) - field.GroundAt(x, z - 2), 2)) / 4f;
        say($"seed {w.Config.Seed} size {w.Config.Size}: towns {g.Field.Plans.Length}, roads {roads.Length}, bridges {roads.Count(r => r.Kind == RoadSegment.Bridge)}, lanes {g.Field.Plans.Sum(p => p.Lanes.Length / 4)}, doors {g.Field.Plans.Sum(p => p.Members.Count(m => field.Plotted(m.Def)))}, plot step treads {g.Edits.Count(e => e.Tread)}");
        foreach (var p in g.Field.Plans)
        {
            var t = objects.Towns[p.Town];
            var near = roads.Where(r => r.Distance(p.X, p.Z) < p.Radius + NearM).ToArray();
            bool Street(RoadSegment r) => p.LaneGap(r.X0, r.Z0, out _, out _) < TouchM && p.LaneGap(r.X1, r.Z1, out _, out _) < TouchM;
            bool Gate(float x, float z)
            {
                for (int k = 0; k < p.Gates; k++) if (p.Arrivals[2 * k] == x && p.Arrivals[2 * k + 1] == z) return true;
                return false;
            }
            string Door(float x, float z)
            {
                for (float r = 1; r <= 32; r *= 2) if (field.DoorsAt(p, x, z, r)) return $"door<{r:F0}";
                return "no door<32";
            }
            var lines = new List<string>();
            int live = 0, dead = 0, open = 0, hang = 0, stray = 0, cut = 0, wet = 0, steep = 0;
            for (int k = 0; k < p.Gates; k++)
            {
                float x = p.Arrivals[2 * k], z = p.Arrivals[2 * k + 1];
                int away = near.Count(r => (r.X0 == x && r.Z0 == z || r.X1 == x && r.Z1 == z) && !Street(r));
                if (away > 0) live++;
                else { dead++; lines.Add($"  gate {x:F0},{z:F0} no road; touching {near.Count(r => r.Distance(x, z) < TouchM)}; {Door(x, z)}"); }
            }
            for (int i = 0; i < near.Length; i++)
                for (int e = 0; e < 2; e++)
                {
                    float x = e == 0 ? near[i].X0 : near[i].X1, z = e == 0 ? near[i].Z0 : near[i].Z1;
                    if ((x - p.X) * (x - p.X) + (z - p.Z) * (z - p.Z) > (p.Radius + NearM) * (p.Radius + NearM)) continue;
                    if (roads.Where((r, j) => r.Distance(x, z) < TouchM).Count() != 1) continue;
                    bool street = Street(near[i]);
                    string door = Door(x, z);
                    if (street) { open++; if (door != "door<1" && door != "door<2" && door != "door<4") lines.Add($"  street end {x:F0},{z:F0} {(Gate(x, z) ? "gate " : "")}{door} inside {p.InsideGap(x, z):F0}"); }
                    else { hang++; lines.Add($"  {(ObjectField.IsTrail(near[i]) ? "trail" : "road")} end {x:F0},{z:F0} {(field.SiteBeside(x, z) ? "at a site" : "no site")} lane gap {p.LaneGap(x, z, out _, out _):F0} inside {p.InsideGap(x, z):F0}"); }
                }
            var cuts = new List<(float x, float z, float gap, bool street)>();
            foreach (var r in near)
            {
                float len = MathF.Sqrt((r.X1 - r.X0) * (r.X1 - r.X0) + (r.Z1 - r.Z0) * (r.Z1 - r.Z0));
                int n = Math.Max(1, (int)MathF.Ceiling(len / StepM));
                bool street = Street(r), was = false;
                for (int k = 0; k <= n; k++)
                {
                    float x = r.X0 + (r.X1 - r.X0) * k / n, z = r.Z0 + (r.Z1 - r.Z0) * k / n;
                    bool inside = p.InsideGap(x, z) > 0;
                    if (inside && !street && p.LaneGap(x, z, out _, out _) > p.LaneWidthM && p.GateGap(x, z) > p.LaneWidthM) stray++;
                    if (k > 0 && inside != was) cuts.Add((x, z, p.GateWay(x, z), street));
                    was = inside;
                }
            }
            foreach (var c in cuts) if (c.gap > StepM + Math.Max(p.GateM, p.LaneWidthM) / 2) { cut++; if (p.GateM > 0) lines.Add($"  {(c.street ? "street" : "road")} crosses the line at {c.x:F0},{c.z:F0}, gate {c.gap:F0} m off"); }
            float cm = w.Config.CellMeters;
            int side = 0, wall = 0;
            for (int k = 0; k < TownPlan.Rays; k++)
            {
                p.Ray(k, p.WallAt(k), out float x, out float z);
                bool sea = !field.DryAt(x, z);
                if (sea) wet++;
                if (Slope(x, z) > 0.4f) steep++;
                side++;
            }
            foreach (var m in p.Members)
                if (field.IsRingWall(m.Def) && p.GateM > 0 && Math.Abs(p.InsideGap(m.X, m.Z)) < 1f)
                {
                    wall++;
                    if (!field.DryAt(m.X, m.Z)) lines.Add($"  wall in water {m.X:F0},{m.Z:F0}");
                    if (Slope(m.X, m.Z) > 0.4f) lines.Add($"  wall on slope {Slope(m.X, m.Z):F2} {m.X:F0},{m.Z:F0}");
                }
            say($"{t.Id} {p.X:F0},{p.Z:F0} tier {p.Tier} {TownPlan.Resources[p.Resource]} r {p.Radius:F0}: gates {p.Gates} with road {live} without {dead}; loose street ends {open}, road ends {hang}; off-street m {stray}; line cuts {cuts.Count} off gate {cut}; wall {(p.GateM > 0 ? wall + " pieces" : p.WallAsked ? "WANTED, dropped" : "none")}, line corners wet {wet} steep {steep}");
            if (p.GateM > 0) say(WallLine(field, objects, water, p));
            if (p.Edge != null) say("  outline m: " + string.Join(" ", p.Edge.Select(m => m.ToString("F1", System.Globalization.CultureInfo.InvariantCulture))));
            for (int k = 0; p.GateM > 0 && k < TownPlan.Rays; k++) if (p.Straight(k) > p.WallAt(k) + WorldChecks.TownWallSlackM) say(Fold(field, objects, p, k));
            if (p.GateM > 0) say(Survey(field, p));
            if (p.GateM > 0) WaterEnds(field, objects, water, p, say);
            if (p.GateM > 0) Gateways(field, objects, p, say);
            foreach (var l in lines.Distinct()) say(l);
            say("  check: " + (WorldChecks.DeadGateFault(field, p) ?? WorldChecks.RoadEndFault(field, p) ?? WorldChecks.GraphFault(field, p, graphs[Array.IndexOf(g.Field.Plans, p)]) ?? field.WallFold(p) ?? field.WallGap(p) ?? field.GateFault(p) ?? "ok"));
            int[] add = [p.Gates, live, dead, open, hang, stray, cut, p.GateM > 0 ? 1 : 0, p.WallAsked ? 1 : 0, lines.Count];
            for (int k = 0; k < add.Length; k++) sum[k] += add[k];
        }
        say($"all: gates {sum[0]}, with road {sum[1]}, without {sum[2]}, loose street ends {sum[3]}, road ends {sum[4]}, off-street m {sum[5]}, off-gate cuts {sum[6]}, walled {sum[7]} of {sum[8]} wanted");
        return 0;
    }

    static string Survey(ObjectField field, TownPlan p)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var s = field.SurveyWall(p);
        return $"  wall survey: pieces {s.Pieces}, jumped from outside at {s.FromOutside} and inside at {s.FromInside} of {s.Tries} spots, joints {s.Joints}, top steps {s.Steps} (worst {s.WorstStep:F2} m), slits {s.Slits}, leaning {s.Leaning}, below least size {s.Small}, loose feet {s.Loose}, height {s.Lowest:F1}-{s.Highest:F1} m, gates {field.GatesOf(p).Count}, plots {p.Plots.Length}, buildings {field.Housed(p)}, {clock.ElapsedMilliseconds} ms; first: {s.Fault ?? "none"}";
    }

    static void Gateways(ObjectField field, ObjectLibrary objects, TownPlan p, Action<string> say)
    {
        int d = objects.Objects.FindIndex(o => o.Id == objects.Towns[p.Town].Wall);
        var walls = p.Members.Where(m => m.Def == d).ToArray();
        foreach (var c in p.WallRoads())
        {
            p.Ray(c.Side, p.WallAt(c.Side), out float ax, out float az);
            p.Ray((c.Side + 1) & (TownPlan.Rays - 1), p.WallAt(c.Side + 1), out float bx, out float bz);
            float ex = bx - ax, ez = bz - az, len = MathF.Sqrt(ex * ex + ez * ez), y = field.GroundAt(c.X, c.Z), left = 99f, right = 99f;
            foreach (var m in walls)
                for (int s = -20; s <= 20; s++)
                {
                    ObjectField.Rotate(m, s / 40f * Structures.WallSpan * m.Size, 0f, 0f, out float ox, out _, out float oz);
                    float vx = m.X + ox - c.X, vz = m.Z + oz - c.Z, far = MathF.Sqrt(vx * vx + vz * vz);
                    if (vz * c.Ux < vx * c.Uz) left = MathF.Min(left, far); else right = MathF.Min(right, far);
                }
            string Rise(float across, float along) => (field.GroundAt(c.X - c.Uz * across + c.Ux * along, c.Z + c.Ux * across + c.Uz * along) - y).ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            var gate = field.GatesOf(p).Where(g => (g.X - c.X) * (g.X - c.X) + (g.Z - c.Z) * (g.Z - c.Z) < 25f).ToArray();
            string stands = gate.Length > 0 ? $"gate {objects.Objects[gate[0].Def].Id} v{gate[0].Variant} size {gate[0].Size:F1} y {gate[0].Y - y:F2} clear {2f * (Structures.GateHalfM - 0.2f) * gate[0].Size * Structures.TownGateU:F1} m, id {gate[0].Id:x}" : "plain opening, " + ObjectField.GateWhys[field.GateWhy(p, c)];
            say($"  gateway {c.X:F0},{c.Z:F0}: opening {left:F1}+{right:F1} m, road turned {MathF.Asin(MathF.Min(1f, MathF.Abs(c.Ux * ex + c.Uz * ez) / len)) * 57.2958f:F0} degrees from square, corner {MathF.Min(c.T, 1f - c.T) * len:F1} m off; ground 4 m left {Rise(-4f, 0f)}, right {Rise(4f, 0f)}, 2 m out {Rise(0f, 2f)}, in {Rise(0f, -2f)}; {stands}");
        }
    }

    static void WaterEnds(ObjectField field, ObjectLibrary objects, WaterQuery water, TownPlan p, Action<string> say)
    {
        int d = objects.Objects.FindIndex(o => o.Id == objects.Towns[p.Town].Wall);
        var walls = p.Members.Where(m => m.Def == d).ToArray();
        var line = new List<(float x, float z, byte ask, bool wall, bool wet, bool walks, float m)>();
        for (int k = 0; k < TownPlan.Rays; k++)
        {
            p.Ray(k, p.WallAt(k), out float ax, out float az);
            p.Ray((k + 1) % TownPlan.Rays, p.WallAt((k + 1) % TownPlan.Rays), out float bx, out float bz);
            float dx = bx - ax, dz = bz - az, len = MathF.Sqrt(dx * dx + dz * dz);
            int most = Math.Max(1, (int)MathF.Ceiling(len / ObjectField.WallSampleM));
            for (int s = 0; s < most && len > 1e-3f; s++)
            {
                float x = ax + dx * s / most, z = az + dz * s / most;
                line.Add((x, z, field.WallAsk(p, d, x, z, dx / len, dz / len), walls.Any(m => field.WallCovers(m, x, z)), water.Sample(x, z, 0).Depth > 0, field.WalksIn(p, x, z, dx / len, dz / len), len / most));
            }
        }
        for (int i = 0; i < line.Count; i++)
            foreach (int way in new[] { 1, line.Count - 1 })
            {
                if (!line[i].wall || line[(i + way) % line.Count].wall) continue;
                float gap = 0, walk = 0;
                int at = (i + way) % line.Count, left = line.Count;
                bool drawn = false, cell = false;
                for (; left > 0 && !line[at].wall && line[at].ask != ObjectField.WallGate; left--, at = (at + way) % line.Count)
                {
                    cell |= line[at].ask == ObjectField.WallWater;
                    if (drawn = line[at].wet) break;
                    gap += line[at].m;
                    if (line[at].walks) walk += line[at].m;
                }
                if (cell || drawn) say($"  water end {line[i].x:F1},{line[i].z:F1}: {gap:F2} m to the {(drawn ? "waterline" : "next wall or gate, no water")} at {line[at].x:F1},{line[at].z:F1}, {walk:F2} m of it walkable");
            }
    }

    static float Slope(ObjectField field, float x, float z) => MathF.Sqrt(MathF.Pow(field.GroundAt(x + 1, z) - field.GroundAt(x - 1, z), 2) + MathF.Pow(field.GroundAt(x, z + 1) - field.GroundAt(x, z - 1), 2)) / 2f;

    static string Fold(ObjectField field, ObjectLibrary objects, TownPlan p, int k)
    {
        var t = objects.Towns[p.Town];
        int d = objects.Objects.FindIndex(o => o.Id == t.Wall), wet = 0, steep = 0, road = 0, open = 0;
        float most = objects.Objects[d].Placement.SlopeMax, line = p.Straight(k), worst = 0;
        p.Ray(k, line, out float x, out float z);
        foreach (int side in new[] { k - 1, k + 1 })
        {
            p.Ray((side + TownPlan.Rays) % TownPlan.Rays, p.WallAt(side + TownPlan.Rays), out float bx, out float bz);
            p.Ray(k, p.WallAt(k), out float ax, out float az);
            int u = (int)MathF.Ceiling(MathF.Sqrt((x - ax) * (x - ax) + (z - az) * (z - az))), v = (int)MathF.Ceiling(MathF.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az)));
            for (int i = 0; i <= u; i++)
                for (int j = 0; j <= v; j++)
                {
                    float f = (float)i / u, g = (float)j / v;
                    if (f + g > 1f) continue;
                    float px = ax + f * (x - ax) + g * (bx - ax), pz = az + f * (z - az) + g * (bz - az), slope = Slope(field, px, pz);
                    worst = MathF.Max(worst, slope);
                    if (field.InWater(px, pz)) wet++;
                    else if (p.GateWay(px, pz) < p.LaneWidthM) road++;
                    else if (slope > most) steep++;
                    else open++;
                }
        }
        return $"  fold on ray {k}: edge {p.WallAt(k):F1} m, line {line:F1} m at {x:F0},{z:F0}; spots between: open {open}, steep over {most} {steep}, water {wet}, road {road}; steepest {worst:F2}";
    }

    static string WallLine(ObjectField field, ObjectLibrary objects, WaterQuery water, TownPlan p)
    {
        int d = objects.Objects.FindIndex(o => o.Id == objects.Towns[p.Town].Wall), ends = 0, waded = 0;
        var metres = new float[4];
        float steep = 0, shallow = 0, deepest = 0, h = ObjectField.WallSampleM, last = -1;
        byte before = ObjectField.WallStands;
        for (int k = 0; k < TownPlan.Rays; k++)
        {
            p.Ray(k, p.WallAt(k), out float ax, out float az);
            p.Ray((k + 1) % TownPlan.Rays, p.WallAt((k + 1) % TownPlan.Rays), out float bx, out float bz);
            float dx = bx - ax, dz = bz - az, len = MathF.Sqrt(dx * dx + dz * dz);
            for (float u = 0; u < len; u += h)
            {
                float x = ax + dx * u / len, z = az + dz * u / len;
                byte ask = field.WallAsk(p, d, x, z, dx / len, dz / len);
                metres[ask] += h;
                if (ask == ObjectField.WallStands && Slope(field, x, z) > SteepGrade) steep += h;
                float depth = ask == ObjectField.WallWater ? water.Sample(x, z, 0).Depth : 0;
                bool over = ask == ObjectField.WallWater && field.WalksIn(p, x, z, dx / len, dz / len);
                if (over && depth < Walk.Height) shallow += h;
                deepest = MathF.Max(deepest, depth);
                if (last >= 0 && (ask == ObjectField.WallWater) != (before == ObjectField.WallWater) && (ask == ObjectField.WallStands || before == ObjectField.WallStands)) { ends++; if (over || ask != ObjectField.WallWater && last > 0) waded++; }
                last = over && depth < Walk.Height ? 1 : 0;
                before = ask;
            }
        }
        var leans = p.Members.Where(m => m.Def == d).Select(m => (lean: MathF.Tan(2 * MathF.Asin(MathF.Min(1, MathF.Sqrt(m.Qx * m.Qx + m.Qz * m.Qz)))), m)).OrderByDescending(m => m.lean).ToArray();
        return $"  wall line m: stands {metres[0]:F0} (on slope over {SteepGrade} {steep:F1}), gate {metres[1]:F0}, water {metres[2]:F0} (walkable under {Walk.Height} m deep {shallow:F0}, deepest {deepest:F1}), cliff {metres[3]:F1}; wall ends at water {ends}, walk round {waded}; "
            + $"pieces {leans.Length}, lean over 0.4 {leans.Count(m => m.lean > 0.4f)}, 0.6 {leans.Count(m => m.lean > 0.6f)}, 0.8 {leans.Count(m => m.lean > 0.8f)}; steepest {string.Join(" ", leans.Take(3).Select(m => $"{m.lean:F2}@{m.m.X:F0},{m.m.Z:F0}"))}; area ratio {WorldChecks.TownAreaRatio(field, p):F2}; {field.WallGap(p) ?? "no gap"}";
    }
}
