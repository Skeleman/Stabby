using Stabby.Content;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Roads")]
public class RoadTests
{
    [Fact]
    public void RoadsLinkTownsAndPassTheCheck()
    {
        foreach (var ((w, _, edits, field), least) in new[] { (Mini.Main.At(1), WorldChecks.BenchShare), (Mini.Main.At(19), 0.98f), (Mini.Fords.At(1), WorldChecks.BenchShare) })
        {
            StairsStartLowEnoughToStepOnto(field, edits);
            int links = field.Roads().Count(s => s.Kind != RoadSegment.Lane);
            var errors = new List<string>();
            WorldChecks.CheckRoadsButBenchShare(w, new EditGrid(edits, w.Config.Size * w.Config.CellMeters), field, errors, out int hill, out int level);
            WorldChecks.CheckTrails(w, field, errors);
            Assert.True(errors.Count == 0, string.Join("; ", errors));
            Assert.Empty(field.CutOffTowns());
            Assert.True(links > 0, "no road links");
            Assert.True(level >= least * hill, $"seed {w.Config.Seed}: {level} of {hill} spots on a slope lie level across");
        }
        var p = Mini.Fords.At(1);
        var unbedded = new List<string>();
        WorldChecks.CheckRoads(p.W, new EditGrid(p.Edits.Where(e => !e.PadRoad).ToArray(), p.W.Config.Size * p.W.Config.CellMeters), p.Field, unbedded);
        Assert.Contains("lie level across", Assert.Single(unbedded));
        StreetsCarryStepsWhereSteepAndMeetWithoutOne(p.Field, p.Edits, p.W.Config.Size * p.W.Config.CellMeters);
    }

    static void StreetsCarryStepsWhereSteepAndMeetWithoutOne(ObjectField field, FeatureEdit[] edits, float worldM)
    {
        var segs = field.Roads();
        bool Street(FeatureEdit e) => e.PadRoad && !e.Tread && e.Kind == FeatureEdit.Carve && segs[(int)e.P - 1].Kind == RoadSegment.Lane;
        List<StreetFault> With(Func<FeatureEdit, FeatureEdit> change) => WorldChecks.StreetFaults(new EditGrid(edits.Where(e => !e.Tread).Select(change).ToArray(), worldM), field);
        var sound = With(e => e);
        Assert.DoesNotContain(sound, f => f.Climbs || f.Step > WorldChecks.StreetStepMost);
        int at = Array.FindIndex(edits, e => Street(e) && MathF.Abs(e.Bx - e.Ax) + MathF.Abs(e.Bz - e.Az) > 4f);
        Assert.True(at >= 0, "no street bed");
        var bed = edits[at];
        float len = MathF.Sqrt((bed.Bx - bed.Ax) * (bed.Bx - bed.Ax) + (bed.Bz - bed.Az) * (bed.Bz - bed.Az));
        bool Same(FeatureEdit e) => Street(e) && e.P == bed.P && e.Ax == bed.Ax && e.Az == bed.Az && e.Bx == bed.Bx && e.Bz == bed.Bz;
        Assert.Contains(With(e => { if (Same(e)) e.By = e.Ay + 0.5f * len; return e; }), f => f.Climbs);
        Assert.Contains(With(e => { if (Same(e)) { e.Ay += 0.6f; e.By += 0.6f; } return e; }), f => f.Step > WorldChecks.StreetStepMost);
    }

    [Fact]
    [Trait("Area", "Objects")]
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
        lib.Roads.Classes = new[] { "a", "a", "a", "b", "a" };
        var errors = ObjectLibrary.Validate(lib);
        Assert.Contains(errors, e => e.Contains("ruts need"));
        Assert.Contains(errors, e => e.Contains("unknown pattern"));
        Assert.Contains(errors, e => e.Contains("duplicated"));
        Assert.Contains(errors, e => e.Contains("roads.classes.square"));
        var materials = ContentLoader.LoadMaterials(ContentLoader.FindContentRoot(AppContext.BaseDirectory));
        var ground = new List<string>();
        materials.TownGroundContrast(rd, TestWorlds.Objects.Towns, ground);
        Assert.Empty(ground);
        materials.Find("dry-grass")!.Color = 0xd3b976;
        materials.TownGroundContrast(rd, TestWorlds.Objects.Towns, ground);
        Assert.Contains(ground, e => e.Contains("surface.ground.steppe: ") && e.Contains("and dry-grass (L* 76.0) meet on town ground") && e.Contains("groundLightnessCap"));
    }

    [Fact]
    public void RoadsAreDeterministicAndMatchThePlacedWorld()
    {
        var p = Mini.Fords.At(1);
        var planned = new ObjectField(p.W, p.Detail, p.Edits, TestWorlds.Objects);
        Assert.Contains(p.Field.TownPlans(), t => t.Members.Exists(m => p.Field.IsRingWall(m.Def)) && t.Works.Count > 0);
        Assert.Null(WorldChecks.PlanFault(p.Field, planned));
        planned.WallsOnBeds();
        Assert.Null(WorldChecks.PlanFault(p.Field, planned));
        var again = planned.Roads();
        Assert.Equal(p.Field.DrawnRoads(), p.Roads);
        var open = again.Where(s => s.Kind != RoadSegment.Tunnel).ToArray();
        int on = 0, off = 0, toned = 0, across = EditGrid.CellsAcross(p.W.Config.Size * p.W.Config.CellMeters);
        ObjectField.RoadCells(again, across, out int[] cells, out int[] ids);
        for (int k = 0; k < open.Length; k += 5)
            foreach (float d in new[] { 0f, 3f, 30f, 110f, 200f })
            {
                float x = open[k].X0 + d, z = open[k].Z0 - 0.5f * d;
                float side = float.MaxValue;
                bool hit = false;
                var edge = new[] { float.MaxValue, float.MaxValue, float.MaxValue, float.MaxValue };
                foreach (var s in open)
                {
                    float dx = s.X1 - s.X0, dz = s.Z1 - s.Z0;
                    float t = Math.Clamp(((x - s.X0) * dx + (z - s.Z0) * dz) / Math.Max(1e-9f, dx * dx + dz * dz), 0f, 1f);
                    float at = MathF.Sqrt(MathF.Pow(s.X0 + t * dx - x, 2) + MathF.Pow(s.Z0 + t * dz - z, 2));
                    side = Math.Min(side, at);
                    hit |= at < s.HalfWidth + 2f + ObjectField.RoadClearM - 0.01f;
                    if (s.Kind != RoadSegment.Bridge) edge[ObjectField.RoadClass(s)] = Math.Min(edge[ObjectField.RoadClass(s)], at - s.HalfWidth);
                }
                int c = EditGrid.CellOf(z, across) * across + EditGrid.CellOf(x, across);
                var tone = new RoadTone(0);
                foreach (int id in ids[cells[c]..cells[c + 1]]) tone.Add(id, again[id], x, z);
                Assert.Equal(p.Field.RoadCode(x, z, 0f), tone.Code);
                int code = p.Field.RoadCode(x, z, 2f), cls = Array.IndexOf(edge, edge.Min());
                float share = ObjectField.RoadShares * (1f - Grid.Smoothstep(0f, 4f, edge[cls]));
                Assert.InRange(code % ObjectField.RoadCodeStep - share, -0.51f, 0.51f);
                Assert.Equal(code == 0, code % ObjectField.RoadCodeStep == 0);
                if (code != 0)
                {
                    Assert.True(p.Field.RoadsIn(x - 4f, z - 4f, x + 4f, z + 4f));
                    if (edge.Count(e => e < edge[cls] + 0.01f) == 1) Assert.Equal(cls, code / ObjectField.RoadCodeStep);
                    toned++;
                }
                float got = p.Field.RoadSide(x, z, out _, out _);
                if (side < ObjectField.RoadSideReachM - 0.1f) Assert.Equal(side, got, 0.01f);
                else if (side > ObjectField.RoadSideReachM + 0.1f) Assert.Equal(float.MaxValue, got);
                if (hit) { Assert.True(p.Field.OnRoad(x, z, 2f)); on++; } else off++;
            }
        Assert.True(on > 0 && off > 0 && toned > 0 && toned < on + off, $"{on} points on a road, {off} off it, {toned} with a road tone");
        Assert.Equal(0, p.Field.RoadCode(-850f, -850f, 2f));
    }

    [Fact]
    public void RoadChunkFilterKeepsEveryObjectOnARoadAndOnlyRealObjects()
    {
        var full = Mini.Main.At(1).Field;
        var near = full.Fresh(Mini.Main.At(1).Edits, full.Discoveries());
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
    public void BridgesRefuseBadSpansAndStandApart()
    {
        MergedChecks.Step("BridgesRefuseDryAndOverlongSpans", BridgesRefuseDryAndOverlongSpans);
        MergedChecks.Step("BridgesStandAtLeastTheSpacingApartUnlessTheyShareACrossing", BridgesStandAtLeastTheSpacingApartUnlessTheyShareACrossing);
        MergedChecks.Step("OnlyWaterWiderThanAnyCrossingPartsTheLand", OnlyWaterWiderThanAnyCrossingPartsTheLand);
        MergedChecks.Step("OnlyBridgesThatAreLaidCrowdLaterOnes", OnlyBridgesThatAreLaidCrowdLaterOnes);
        MergedChecks.Step("PathsShareNoMoreThanAJoinWithAnEarlierPath", PathsShareNoMoreThanAJoinWithAnEarlierPath);
        MergedChecks.Step("PulledRoutesNeverFoldBackOnThemselves", PulledRoutesNeverFoldBackOnThemselves);
        MergedChecks.Step("RoutesGoRoundAWallNoBedCanCross", RoutesGoRoundAWallNoBedCanCross);
    }

    static void RoutesGoRoundAWallNoBedCanCross()
    {
        const float step = WorldConfig.ReferenceMeters, z = 12f * step, from = 9.5f * step, to = 14.5f * step, cell = 0.125f * step, tall = 14f, wide = ObjectField.RoadHalfM + 0.5f;
        var box = Sandbox.Ground((x, at) =>
        {
            float d = at - z, rise = d > cell && d < 3f * cell ? tall : 0f;
            return 40f + rise * Math.Clamp(MathF.Min(x - from, to - x) / step, 0f, 1f);
        }, "temperate-forest", (_, at) => at < cell, spanM: 24f * step, cellMeters: cell);
        var field = new ObjectField(box.W, box.Detail, [], TestWorlds.Objects);
        float Across(float x, float at, float ux, float uz) => MathF.Abs(field.GroundAt(x - uz * wide, at + ux * wide) - field.GroundAt(x + uz * wide, at - ux * wide));
        Assert.InRange(Across(z, z, 1f, 0f), 2f * ObjectField.RoadBenchCapM, float.MaxValue);
        var (px, pz) = field.Track(3f * step, z, 21f * step, z);
        Assert.Equal((3f * step, z, 21f * step, z), (px[0], pz[0], px[^1], pz[^1]));
        for (int k = 1; k < px.Count; k++)
        {
            float dx = px[k] - px[k - 1], dz = pz[k] - pz[k - 1], len = MathF.Sqrt(dx * dx + dz * dz);
            for (float t = 0f; t <= len; t += 1f)
                Assert.InRange(Across(px[k - 1] + dx * t / len, pz[k - 1] + dz * t / len, dx / len, dz / len), 0f, 2f * ObjectField.RoadBenchCapM);
        }
    }

    static void PathsShareNoMoreThanAJoinWithAnEarlierPath()
    {
        const float z = 130f;
        var box = Sandbox.Flat();
        var field = new ObjectField(box.W, box.Detail, [], TestWorlds.Objects);
        foreach (float first in new[] { ObjectField.RoadHalfM, ObjectField.TrailHalfM })
            foreach (float half in new[] { ObjectField.RoadHalfM, ObjectField.TrailHalfM })
                foreach (var (through, fromX, leans) in new[] { (false, 50f, true), (true, 50f, true), (false, 105f, false), (true, 105f, false) })
                {
                    RoadSegment Run(float x0, float z0, float x1, float z1, float h) => new() { X0 = x0, Z0 = z0, X1 = x1, Z1 = z1, HalfWidth = h };
                    var list = new List<RoadSegment> { Run(40f, z, 230f, z, first), Run(fromX, z - 20f, 110f, z, half), Run(110f, z, 170f, z, half), Run(170f, z, 210f, z + 30f, half) };
                    Assert.NotNull(WorldChecks.PathOverlapFault(list.ToArray()));
                    Assert.True(field.KeepPath(list, 1, through));
                    Assert.Null(WorldChecks.PathOverlapFault(list.ToArray()));
                    var laid = list.Skip(1).ToArray();
                    Assert.Equal((fromX, z - 20f), (laid[0].X0, laid[0].Z0));
                    Assert.Equal(z - first, laid[1].Z1, 0.01f);
                    Assert.Equal(through ? 4 : 2, laid.Length);
                    Assert.InRange(laid[1].X1 - laid[1].X0, leans ? 0.7f * half : -0.01f, leans ? half : 0.01f);
                    if (!through) continue;
                    Assert.Equal((z + first, 210f, z + 30f), (MathF.Round(laid[2].Z0, 3), laid[3].X1, laid[3].Z1));
                    Assert.InRange(laid[2].X1 - laid[2].X0, 0.7f * half, half);
                    var back = new List<RoadSegment> { list[0], Run(50f, z, 60f, z, half), Run(60f, z, 110f, z + 20f, half), Run(110f, z + 20f, 170f, z, half), Run(170f, z, 180f, z, half) };
                    Assert.True(field.KeepPath(back, 1, true));
                    Assert.Equal(5, back.Count);
                    Assert.Null(WorldChecks.PathOverlapFault(back.ToArray()));
                }
    }

    static void PulledRoutesNeverFoldBackOnThemselves()
    {
        const float step = WorldConfig.ReferenceMeters, at = 4f * step;
        var box = Sandbox.Ground((x, z) => 40f + 0.33f * step * Math.Clamp((x + z - 2f * at) / step - 1f, 0f, 1f), "temperate-forest", spanM: 24f * step, cellMeters: 0.25f * step);
        var field = new ObjectField(box.W, box.Detail, [], TestWorlds.Objects);
        Assert.NotNull(field.RoadFault(at, at, at + step, at + step, out _));
        Assert.Null(field.RoadFault(at, at, at + 2f * step, at + 2f * step, out _));
        foreach (var route in new[] { new[] { (0, 0), (1, 0), (2, 1), (2, 2), (1, 1) }, new[] { (1, 1), (2, 2), (1, 0), (0, 0) } })
        {
            var px = route.Select(p => at + p.Item1 * step).ToList(); var pz = route.Select(p => at + p.Item2 * step).ToList();
            var ends = (px[0], pz[0], px[^1], pz[^1]);
            field.Pull(px, pz);
            Assert.Equal(ends, (px[0], pz[0], px[^1], pz[^1]));
            var laid = Enumerable.Range(1, px.Count - 1).Select(k => new RoadSegment { X0 = px[k - 1], Z0 = pz[k - 1], X1 = px[k], Z1 = pz[k] }).ToArray();
            for (int a = 0; a < laid.Length; a++)
                for (int b = 0; b < laid.Length; b++)
                    if (a != b) Assert.InRange(WorldChecks.Alongside(laid[a], laid[b]), float.MinValue, WorldChecks.TrailAlongMaxM);
        }
    }

    static void OnlyBridgesThatAreLaidCrowdLaterOnes()
    {
        const float slopeX = 200f, z = 300f;
        var box = Sandbox.Ground((x, _) => 20f + 2f * MathF.Max(0f, x - slopeX), "temperate-forest", spanM: 600f);
        var field = new ObjectField(box.W, box.Detail, [], TestWorlds.Objects);
        RoadSegment Run(float x0, float z0, float x1, float z1, int kind = RoadSegment.Dirt) => new() { X0 = x0, Z0 = z0, X1 = x1, Z1 = z1, HalfWidth = ObjectField.TrailHalfM, Kind = kind };
        foreach (var (meetX, kept, segments) in new[] { (slopeX + 40f, false, 1), (120f, true, 3), (slopeX - 10f, true, 5) })
        {
            var list = new List<RoadSegment> { Run(meetX, z - 100f, meetX, z + 100f), Run(100f, z, 140f, z), Run(140f, z, 170f, z, RoadSegment.Bridge), Run(170f, z, slopeX + 80f, z) };
            Assert.Equal(kept, field.KeepPath(list, 1));
            Assert.Equal(segments, list.Count);
            Assert.Equal(list.Exists(s => s.Kind == RoadSegment.Bridge), field.Crowded(140f, z + 50f, 170f, z + 50f));
        }
    }

    static void OnlyWaterWiderThanAnyCrossingPartsTheLand()
    {
        const float span = 1200f, mid = 0.5f * span;
        float reach = MathF.Max(ObjectField.TunnelMostM, TestWorlds.Objects.Roads.SpanM);
        foreach (float wide in new[] { 0.5f * reach, 1.5f * reach })
        {
            bool Wet(float x) => MathF.Abs(x - mid) < 0.5f * wide;
            var box = Sandbox.Ground((x, _) => Wet(x) ? -10f : 20f, "temperate-forest", (x, _) => Wet(x), spanM: span);
            var field = new ObjectField(box.W, box.Detail, [], TestWorlds.Objects);
            Assert.True(field.LandJoins(200f, 300f, 350f, 900f));
            Assert.Equal(wide < reach, field.LandJoins(200f, 300f, span - 200f, 300f));
            Assert.Equal(wide < reach, field.LandJoins(span - 200f, 900f, 200f, 300f));
        }
    }

    void BridgesRefuseDryAndOverlongSpans()
    {
        var (_, _, _, field) = Mini.Main.At(1);
        var dry = field.Roads().Where(s => s.Kind == RoadSegment.Dirt).OrderByDescending(s => (s.X1 - s.X0) * (s.X1 - s.X0) + (s.Z1 - s.Z0) * (s.Z1 - s.Z0)).First();
        Assert.NotNull(field.BridgeFault(dry.X0, dry.Z0, dry.X1, dry.Z1, out _, out _, out _));
        float far = TestWorlds.Objects.Roads.SpanM + 10f;
        Assert.Equal("spans too far", field.BridgeFault(dry.X0, dry.Z0, dry.X0 + far, dry.Z0, out _, out _, out _));
        var (fw, _, _, fine) = Mini.Fine.At(1);
        float mid = fw.Config.Size * fw.Config.CellMeters * 0.5f, between = 1.5f * fw.Config.CellMeters;
        Assert.Equal("is too short", fine.BridgeFault(mid, mid, mid + between, mid, out _, out _, out _));
    }

    void BridgesStandAtLeastTheSpacingApartUnlessTheyShareACrossing()
    {
        var (_, _, _, field) = Mini.Main.At(1);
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
    public void SteepPathsGetGradeStepsWithinRiseAndSpacingLimits()
    {
        var (_, _, _, field) = Mini.Main.At(1);
        var segs = field.Roads();
        int steps = 0;
        var chunks = new HashSet<(int X, int Z)>();
        for (int k = 0; k < segs.Length; k++)
            foreach (var g in field.GradeStepsOf(k))
            {
                steps++;
                chunks.Add(((int)(g.X / field.ChunkMeters), (int)(g.Z / field.ChunkMeters)));
                Assert.InRange(g.Rise, ObjectField.StepRiseMin - 1e-4f, ObjectField.StepRiseMax + 1e-4f);
                if (g.Spacing > 0) Assert.True(g.Spacing >= Structures.StepDepth[0] + ObjectField.StepGapM - 1e-4f);
            }
        Assert.True(steps > 0);
        var scree = chunks.Take(12).SelectMany(c => field.ChunkNearRoads(c.X, c.Z)).Where(o => field.IsEdgeScree(o)).ToList();
        Assert.NotEmpty(scree);
        Assert.DoesNotContain(scree, o => field.OnStep(o.X, o.Z, field.Footprint(o.Def) * o.Size - 0.02f));
        Assert.DoesNotContain(scree, o => field.OnCutFace(o));
        TreadBanksCanBeWalkedUpAndSpareBeds(field, Mini.Main.At(1).Edits);
        WalkwaysCarryTheTrailWhereNoBedCouldBeCut(field);
    }

    static void WalkwaysCarryTheTrailWhereNoBedCouldBeCut(ObjectField field)
    {
        var rails = new HashSet<string>();
        int laid = 0, crooked = 0, ledges = 0, proud = 0, lapped = 0, def = field.WalkwayDef();
        for (int i = 0; i < field.WalkRunsLaid.Count; i++)
        {
            var (run, pieces) = (field.WalkRunsLaid[i], field.WalkwayPieces(i));
            Assert.Null(WorldChecks.WalkwayFault(field, run, pieces));
            Assert.Equal(run.Path == null, run.Why != null);
            if (run.Path == null) continue;
            laid++;
            Assert.NotNull(WorldChecks.WalkwayFault(field, run, pieces[1..]));
            Assert.NotNull(WorldChecks.WalkwayFault(field, run, pieces.Select(o => o with { Y = o.Y + 1f }).ToArray()));
            Assert.All(run.Path, p => Assert.True(field.OnWalkway(p.X, p.Z, 0f)));
            int bent = Array.FindIndex(pieces, o => o.Variant >= Structures.WalkShortAt && Structures.WalkHoldOf(o.Variant) >= 0);
            if (bent >= 0 && WorldChecks.WalkwayFault(field, run, pieces.Select((o, k) => k == bent ? o with { Variant = Structures.WalkVariant(false, 0, Structures.WalkBendOf(o.Variant) > 0 ? -Structures.WalkBendMost : Structures.WalkBendMost, 0f, Structures.WalkHoldOf(o.Variant)) } : o).ToArray())?.Contains("turns") == true) crooked++;
            int toe = Enumerable.Range(0, pieces.Length).Where(k => Structures.WalkHoldOf(pieces[k].Variant) >= 0).MinBy(k => (pieces[k].X - run.Path[0].X) * (pieces[k].X - run.Path[0].X) + (pieces[k].Z - run.Path[0].Z) * (pieces[k].Z - run.Path[0].Z));
            ObjectInstance[] Moved(Func<ObjectInstance, ObjectInstance> to) => pieces.Select((o, k) => k == toe ? to(o) : o).ToArray();
            if (WorldChecks.WalkwayFault(field, run, Moved(o => o with { Y = o.Y + 0.3f }))?.Contains("ledge") == true) ledges++;
            WorldChecks.WalkPlanks(Moved(o => o with { Y = o.Y + 0.1f }), out _, out float rise, out _, out _, out _, out _);
            if (rise > WorldChecks.WalkPlankRiseM) proud++;
            WorldChecks.WalkPlanks(Moved(o => o with { Size = 1.1f * o.Size }), out float lap, out _, out _, out _, out _, out _);
            if (lap > WorldChecks.WalkPlankLapM) lapped++;
            int rail = Array.FindIndex(pieces, o => o.Variant >= Structures.WalkRailAt && o.Variant < Structures.WalkPostAt);
            if (rail >= 0)
            {
                var (o, h) = (pieces[rail], MathF.Sqrt(0.5f));
                void Seen(string word, IEnumerable<ObjectInstance> with) { if (WorldChecks.WalkwayFault(field, run, with.ToArray())?.Contains(word) == true) rails.Add(word); }
                Seen("cross", pieces.Append(o with { Qx = h * (o.Qx - o.Qz), Qy = h * (o.Qy + o.Qw), Qz = h * (o.Qz + o.Qx), Qw = h * (o.Qw - o.Qy) }));
                Seen("past its deck", pieces.Select((q, k) => k == rail ? q with { X = q.X + 2f } : q));
                Seen("m high", pieces.Select(q => q.Variant >= Structures.WalkRailAt ? q with { Y = q.Y - 0.2f } : q));
                foreach (var end in new[] { run.Path[0], run.Path[^1] })
                {
                    var near = pieces.Where(q => Structures.WalkHoldOf(q.Variant) >= 0).MinBy(q => (q.X - end.X) * (q.X - end.X) + (q.Z - end.Z) * (q.Z - end.Z));
                    Seen("in the way", pieces.Append(near with { X = 0.6f * end.X + 0.4f * near.X, Y = end.Y + Structures.WalkRailTopM, Z = 0.6f * end.Z + 0.4f * near.Z, Size = Structures.WalkKitM, Variant = Structures.WalkRailAt }));
                }
                foreach (var cut in pieces.Where(q => q.Variant >= Structures.WalkRailAt && q.Variant < Structures.WalkPostAt)) Seen("loose railing", pieces.Where(q => q.Variant < Structures.WalkRailAt || q.Variant >= Structures.WalkPostAt || (q.X - cut.X) * (q.X - cut.X) + (q.Z - cut.Z) * (q.Z - cut.Z) > 0.04f));
            }
            foreach (var (cx, cz) in run.Path.Select(p => ((int)(p.X / field.ChunkMeters), (int)(p.Z / field.ChunkMeters))).Distinct())
                foreach (var o in field.Chunk(cx, cz))
                    if (o.Def != def && field.Footprint(o.Def) > 0f) Assert.False(run.Path.Any(p => MathF.Abs(p.Y - o.Y) < Walk.Height && MathF.Sqrt((p.X - o.X) * (p.X - o.X) + (p.Z - o.Z) * (p.Z - o.Z)) < 0.5f * ObjectField.WalkHalfM), $"object {o.Def} stands in the walkway at {o.X:F0},{o.Z:F0}");
        }
        Assert.True(laid > 0, "no trail walkway on this world");
        Assert.True(crooked > 0, "a piece turned out of line went unseen");
        Assert.True(ledges > 0 && proud > 0 && lapped > 0, $"raised ends seen {ledges}, proud planks {proud}, lapped planks {lapped}");
        Assert.True(rails.Count == 5, $"railing faults seen: {string.Join(", ", rails)}");
    }

    static void StairsStartLowEnoughToStepOnto(ObjectField field, FeatureEdit[] edits)
    {
        var treads = field.TreadEdits();
        var worn = edits.Where(e => e.Shape == FeatureEdit.Trail).ToArray();
        for (int k = 0; k < field.Roads().Length; k++)
        {
            var rows = field.GradeStepsOf(k);
            for (int i = 0; i < rows.Count; i++)
            {
                var (a, b, g) = (rows[Math.Max(0, i - 1)], rows[Math.Max(1, i)], rows[i]);
                float dx = b.X - a.X, dz = b.Z - a.Z, gap = MathF.Sqrt(dx * dx + dz * dz), x = g.X - Walk.Radius * dx / gap, z = g.Z - Walk.Radius * dz / gap;
                float from = field.BenchGround(x, z) - worn.Where(e => x >= e.MinX && x <= e.MaxX && z >= e.MinZ && z <= e.MaxZ).Select(e => e.Groove(x, z)).DefaultIfEmpty().Max();
                foreach (var e in treads) from = e.Lay(x, z, from);
                if (i > 0 && gap < a.Depth + Walk.Radius) from = Math.Max(from, a.Top);
                Assert.True(g.Top - from <= Walk.ObjectStep + 0.05f, $"step at {g.X:F0},{g.Z:F0} stands {g.Top - from:F2} m over the ground before it");
                if (i > 0 && gap < ObjectField.StepTreadMax) Assert.True(g.Top - a.Top <= Walk.ObjectStep, $"steps at {g.X:F0},{g.Z:F0} rise {g.Top - a.Top:F2} m within {gap:F2} m");
            }
        }
    }

    static void TreadBanksCanBeWalkedUpAndSpareBeds(ObjectField field, FeatureEdit[] edits)
    {
        var treads = field.TreadEdits().Where(e => e.Kind == FeatureEdit.Carve).ToArray();
        var beds = edits.Where(e => e.PadRoad && !e.Tread && e.Kind == FeatureEdit.Carve).ToArray();
        int heads = 0;
        foreach (var e in treads)
        {
            float dx = e.Bx - e.Ax, dz = e.Bz - e.Az, len = MathF.Sqrt(dx * dx + dz * dz), stride = WorldChecks.WalkStride;
            dx /= len; dz /= len;
            float mx = 0.5f * (e.Ax + e.Bx), mz = 0.5f * (e.Az + e.Bz);
            foreach (var bed in beds.Where(b => b.MinX < e.MaxX && b.MaxX > e.MinX && b.MinZ < e.MaxZ && b.MaxZ > e.MinZ && b.PadGap(mx, mz, out _) >= b.T))
                for (float t = 0; t <= 1f; t += 0.05f)
                {
                    float x = bed.Ax + (bed.Bx - bed.Ax) * t, z = bed.Az + (bed.Bz - bed.Az) * t;
                    bed.PadGap(x, z, out float top);
                    Assert.True(top - e.Lay(x, z, top) <= ObjectField.BedStepMost, $"tread bank at {mx:F0},{mz:F0} cuts {top - e.Lay(x, z, top):F2} m into the bed at {x:F0},{z:F0}");
                }
            if (treads.Any(o => o.Ay > e.Ay && o.PadGap(e.Bx + 0.3f * dx, e.Bz + 0.3f * dz, out _) <= 0f)) continue;
            heads++;
            for (float t = 0; t < e.T; t += 0.1f)
            {
                float x = e.Bx + dx * t, z = e.Bz + dz * t, h = field.BenchGround(x, z), up = field.BenchGround(x + dx * stride, z + dz * stride);
                float step = e.Lay(x + dx * stride, z + dz * stride, up) - e.Lay(x, z, h);
                Assert.True(step <= ObjectField.BedStepMost || up - h > ObjectField.BedStepMost, $"stairs at {mx:F0},{mz:F0} end under a bank of {step:F2} m a stride");
            }
        }
        Assert.True(heads > 0);
    }

    [Fact]
    public void RoadTunnelsAreWalkableAndMeetTheirRoads()
    {
        var p = Mini.Ridge.With("a road tunnel", p => p.Roads.Any(s => s.Kind == RoadSegment.Tunnel));
        var errors = new List<string>();
        WorldChecks.CheckRoadTunnels(p.W, p.Detail, p.Edits, p.Graphs, p.Roads, errors);
        var fine = Sandbox.Ridge(1, 0.5f * Sandbox.CellMeters).Place;
        WorldChecks.CheckRoadsButBenchShare(fine.W, new EditGrid(fine.Edits, Sandbox.RidgeSpanM), fine.Field, errors, out _, out _);
        WorldChecks.CheckTrails(fine.W, fine.Field, errors);
        WorldChecks.CheckRoadTunnels(fine.W, fine.Detail, fine.Edits, fine.Graphs, fine.Roads, errors);
        Assert.True(errors.Count == 0, string.Join("; ", errors));
        WorldChecks.CheckRoadsButBenchShare(fine.W, new EditGrid(fine.Edits.Where(e => !e.PadRoad || e.Tread || !ObjectField.AcrossRoad(e, fine.Roads[(int)e.P - 1])).ToArray(), Sandbox.RidgeSpanM), fine.Field, errors, out _, out _);
        Assert.Contains("ends in a step", Assert.Single(errors));
        var row = Array.FindAll(fine.Edits, e => e.PadRoad && !e.Tread && ObjectField.AcrossRoad(e, fine.Roads[(int)e.P - 1]));
        for (int i = 0; i < row.Length; i++) (row[i].Ay, row[i].By) = (row[i].Ay - i / 2, row[i].By - i / 2);
        Assert.Equal(row, fine.Field.InOrder(row, 0));
        Assert.Contains(fine.Roads, s => s.Kind == RoadSegment.Tunnel);
        foreach (var t in fine.Field.TownPlans())
        {
            float reach = t.Radius + ObjectField.RoadHalfM + (ObjectField.RoadOutCells + 1) * fine.W.Config.ReferenceCellMeters;
            Assert.Contains(fine.Roads, s => s.Kind != RoadSegment.Lane && (s.X0 - t.X) * (s.X0 - t.X) + (s.Z0 - t.Z) * (s.Z0 - t.Z) < reach * reach);
        }
    }
}
