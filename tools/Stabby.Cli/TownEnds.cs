using Stabby.Content;
using Stabby.World;

namespace Stabby.Cli;

static class TownEnds
{
    const float TouchM = 0.05f, StepM = 1f, NearM = 60f;

    public static int Run(string map, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, ObjectLibrary objects, CaveLibrary caves, Action<string> say)
    {
        var w = WorldFile.Read(File.ReadAllBytes(map), biomes, materials).ReadyToPlace(objects, caves);
        var g = w.Bake?.Ground ?? throw new InvalidOperationException(map + " holds no baked ground");
        var detail = new TerrainDetail(w, g.Detail);
        var field = new ObjectField(w, detail, g.Edits, objects, g.Discoveries).Adopt(g.Field);
        var roads = g.Field.Roads.Where(r => r.Kind != RoadSegment.Yard && r.Kind != RoadSegment.Path).ToArray();
        var sum = new int[10];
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
                if (field.IsTownWall(m.Def) && p.GateM > 0 && Math.Abs(p.InsideGap(m.X, m.Z)) < 1f)
                {
                    wall++;
                    if (!field.DryAt(m.X, m.Z)) lines.Add($"  wall in water {m.X:F0},{m.Z:F0}");
                    if (Slope(m.X, m.Z) > 0.4f) lines.Add($"  wall on slope {Slope(m.X, m.Z):F2} {m.X:F0},{m.Z:F0}");
                }
            bool wants = t.GateM > 0 && (p.Tier >= ObjectField.TownWallTier || TownPlan.Defended(p.Resource));
            say($"{t.Id} {p.X:F0},{p.Z:F0} tier {p.Tier} {TownPlan.Resources[p.Resource]} r {p.Radius:F0}: gates {p.Gates} with road {live} without {dead}; loose street ends {open}, road ends {hang}; off-street m {stray}; line cuts {cuts.Count} off gate {cut}; wall {(p.GateM > 0 ? wall + " pieces" : wants ? "WANTED, dropped" : "none")}, line corners wet {wet} steep {steep}");
            foreach (var l in lines.Distinct()) say(l);
            say("  check: " + (WorldChecks.DeadGateFault(field, p) ?? WorldChecks.RoadEndFault(field, p) ?? "ok"));
            int[] add = [p.Gates, live, dead, open, hang, stray, cut, p.GateM > 0 ? 1 : 0, wants ? 1 : 0, lines.Count];
            for (int k = 0; k < add.Length; k++) sum[k] += add[k];
        }
        say($"all: gates {sum[0]}, with road {sum[1]}, without {sum[2]}, loose street ends {sum[3]}, road ends {sum[4]}, off-street m {sum[5]}, off-gate cuts {sum[6]}, walled {sum[7]} of {sum[8]} wanted");
        return 0;
    }
}
