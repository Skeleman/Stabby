using Stabby.Content;
using Stabby.World;
using Xunit.Abstractions;

namespace Stabby.World.Tests;

[Trait("Area", "Discoveries")]
public class DiscoveryTests
{
    static readonly string Root = ContentLoader.FindContentRoot(AppContext.BaseDirectory);
    static readonly List<BiomeDef> Biomes = ContentLoader.LoadBiomes(Root);
    static readonly ObjectLibrary Objects = ContentLoader.LoadObjects(Root, Biomes.Select(b => b.Id).ToList());
    readonly ITestOutputHelper output;

    public DiscoveryTests(ITestOutputHelper output) => this.output = output;

    static readonly Lazy<Sandbox[]> Woods = new(() =>
    {
        var boxes = new Sandbox[4];
        Parallel.For(0, 4, i => { boxes[i] = Sandbox.Flat(spanM: 1440f, seed: (ulong)i + 1); boxes[i].Place.Field.Discoveries(); });
        return boxes;
    });

    static (GeneratedWorld, TerrainDetail, FeatureEdit[], ObjectField) Wood(ulong seed)
    {
        var b = Woods.Value[(int)seed - 1];
        return (b.W, b.Detail, b.Place.Edits, b.Place.Field);
    }

    static (GeneratedWorld, TerrainDetail, FeatureEdit[], ObjectField) World(Mini mini, ulong seed)
    {
        var p = mini.All[seed - 1];
        return (p.W, p.Detail, p.Edits, p.Field);
    }

    [Fact]
    public void EveryLandmarkMeetsTheSharedBoundaryRules()
    {
        var rowed = new HashSet<int>();
        for (int k = 0; k < Landmarks.All.Length; k++)
        {
            var row = Landmarks.All[k];
            Assert.Equal(k, row.Id);
            Assert.Equal(k, Landmarks.IdOf(row.Name));
            Assert.Equal(1, Landmarks.All.Count(l => l.Stream == row.Stream));
        }
        foreach (var def in Objects.Objects)
        {
            int kind = def.Placement.Discovery;
            Assert.True(kind >= 0 && kind < Landmarks.All.Length, $"{def.Id} names a landmark with no row");
            if (kind == 0) continue;
            Assert.True(def.Parts.Exists(p => p.Shape == Landmarks.All[kind].Shape), $"{def.Id} lacks its landmark shape {Landmarks.All[kind].Name}");
            rowed.Add(kind);
        }
        for (int k = 1; k < Landmarks.All.Length; k++)
            if (Landmarks.All[k].Shape >= 0) Assert.True(rowed.Contains(k), $"landmark {Landmarks.All[k].Name} has no object");
        var (w, _, _, field) = World(Mini.Isle, 1);
        var scratch = new List<ObjectColumn>();
        var kinds = new HashSet<int>();
        foreach (var s in field.Discoveries())
        {
            kinds.Add(w.Objects.Objects[s.Def].Placement.Discovery);
            var fault = WorldChecks.LandmarkFault(w, field, s, scratch);
            Assert.True(fault == null, $"{w.Objects.Objects[s.Def].Id} at {s.X:F0},{s.Z:F0} {fault}");
        }
        output.WriteLine($"{kinds.Count} landmark kinds placed on the isle");
        Assert.True(kinds.Count > 1);
    }

    [Fact]
    public void FeaturePassDiscoveriesStayValidOnTheFinalEdits()
    {
        MergedChecks.Step("FeaturePassDiscoveriesStayValidOnTheFinalEdits", FeaturePassSitesStayValid);
        MergedChecks.Step("BuiltSitesMatchBetweenTheFeaturePassAndTheFinalField", BuiltSitesMatchBetweenTheFeaturePassAndTheFinalField);
    }

    void FeaturePassSitesStayValid()
    {
        int seen = 0;
        var kinds = new HashSet<int>();
        var places = Mini.Each(Mini.Isle, Mini.Vents, Mini.Main, Mini.Dry, Mini.DryHills).ToArray();
        var faults = new string?[places.Length];
        var sited = new ObjectInstance[places.Length][];
        int den = TestWorlds.Objects.Objects.FindIndex(o => o.Id == "wolf-den");
        Parallel.For(0, places.Length, s =>
        {
            var (name, place) = places[s];
            var scratch = new List<ObjectColumn>();
            var boulders = place.Edits.Where(e => e.Shape == FeatureEdit.Boulder).ToArray();
            sited[s] = place.Sites;
            foreach (var o in place.Sites)
            {
                string id = TestWorlds.Objects.Objects[o.Def].Id;
                float r = place.Field.Footprint(o.Def) * o.Size;
                if (boulders.Any(e => !(o.Def == den && place.Field.LeansOn(o, e)) && e.MaxX >= o.X - r && e.MinX <= o.X + r && e.MaxZ >= o.Z - r && e.MinZ <= o.Z + r)) { faults[s] = $"{name}: {id} at {o.X:0},{o.Z:0} sits under a boulder"; return; }
                var fault = WorldChecks.LandmarkFault(place.W, place.Field, o, scratch);
                if (fault != null) { faults[s] = $"{name}: {id} at {o.X:0},{o.Z:0} {fault} on the final edits"; return; }
            }
        });
        for (int k = 0; k < places.Length; k++)
        {
            Assert.NotNull(sited[k]);
            Assert.True(faults[k] == null, faults[k]);
            seen += sited[k].Length;
            kinds.UnionWith(sited[k].Select(o => o.Def));
        }
        Assert.True(seen > 0);
        var missing = Enumerable.Range(0, Objects.Objects.Count).Where(d => Objects.Objects[d].Placement.Discovery > 0 && Objects.Objects[d].Id != "sunken-temple" && Objects.Objects[d].Id != "fumarole-field" && !kinds.Contains(d)).Select(d => Objects.Objects[d].Id).ToList();
        Assert.True(missing.Count == 0, $"{string.Join(", ", places.Select(p => p.Name))} place no {string.Join(", ", missing)}");
    }

    void BuiltSitesMatchBetweenTheFeaturePassAndTheFinalField()
    {
        int wall = Objects.Objects.FindIndex(o => o.Id == "dry-stone-wall"), walls = 0;
        var p = Mini.Main.With("a built dry-stone wall", p => Enumerable.Range(0, p.Field.ChunksAcross * p.Field.ChunksAcross).Any(c => p.Field.Built(c % p.Field.ChunksAcross, c / p.Field.ChunksAcross).Any(o => o.Def == wall)));
        var pass = p.Pass!;
        int n = p.Field.ChunksAcross;
        var diff = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(0, n * n, c =>
        {
            var a = pass.Built(c % n, c / n);
            var b = p.Field.Built(c % n, c / n);
            Interlocked.Add(ref walls, a.Count(o => o.Def == wall));
            if (a.Length != b.Length || a.Zip(b).Any(t => t.First.Def != t.Second.Def || t.First.X != t.Second.X || t.First.Z != t.Second.Z || t.First.Size != t.Second.Size))
                diff.Add($"chunk {c % n},{c / n}: {a.Length} vs {b.Length}");
        });
        Assert.True(diff.IsEmpty, string.Join("; ", diff.Take(5)));
        Assert.True(walls > 0);
    }

    [Fact]
    public void MiniWorldsPlaceTheirDiscoveries()
    {
        MergedChecks.Step("StoneRingsAppearAndReachTheirChunks", StoneRingsAppearAndReachTheirChunks);
        MergedChecks.Step("CampsitesAppearByForestsAndRiversAwayFromRings", CampsitesAppearByForestsAndRiversAwayFromRings);
        MergedChecks.Step("ShrinesAppearBesideRoads", ShrinesAppearBesideRoads);
        MergedChecks.Step("WolfDensLeanOnBoulders", WolfDensLeanOnBoulders);
        MergedChecks.Step("HotSpringsSitInHotspots", HotSpringsSitInHotspots);
        MergedChecks.Step("GeysersAndMudPotsSitOnSteadyGround", GeysersAndMudPotsSitOnSteadyGround);
    }

    void StoneRingsAppearAndReachTheirChunks()
    {
        int d = Objects.Objects.FindIndex(o => o.Id == "stone-ring"), total = 0, worlds = 0;
        for (ulong seed = 1; seed <= 4; seed++)
        {
            var (w, detail, _, field) = World(Mini.Isle, seed);
            var rings = field.Discoveries().Where(o => o.Def == d).ToArray();
            output.WriteLine($"seed {seed}: {rings.Length} rings " + string.Join(" ", rings.Select(r => $"{r.X:F0},{r.Z:F0}")));
            foreach (var r in rings)
            {
                Assert.Equal(d, r.Def);
                int cx = (int)(r.X / field.ChunkMeters), cz = (int)(r.Z / field.ChunkMeters);
                Assert.Contains(field.ChunkOf(cx, cz, d), o => o.Def == d && o.X == r.X && o.Z == r.Z);
            }
            total += rings.Length;
            if (rings.Length > 0) worlds++;
        }
        Assert.True(worlds >= 2, $"stone rings in only {worlds} of 4 worlds ({total} total)");
    }

    void CampsitesAppearByForestsAndRiversAwayFromRings()
    {
        int camp = Objects.Objects.FindIndex(o => o.Id == "campsite"), total = 0, worlds = 0;
        for (ulong seed = 1; seed <= 4; seed++)
        {
            var (w, detail, _, field) = World(Mini.Isle, seed);
            var all = field.Discoveries();
            var camps = all.Where(o => o.Def == camp).ToArray();
            output.WriteLine($"seed {seed}: {camps.Length} camps " + string.Join(" ", camps.Select(c => $"{c.X:F0},{c.Z:F0}:{field.CampDraw(c.X, c.Z):F2}")));
            foreach (var c in camps)
            {
                Assert.True(field.CampDraw(c.X, c.Z) > 0);
                foreach (var o in all.Where(o => o.Def != camp))
                    Assert.True(Math.Sqrt((o.X - c.X) * (o.X - c.X) + (o.Z - c.Z) * (o.Z - c.Z)) >= ObjectField.DiscoveryGapM);
                int cx = (int)(c.X / field.ChunkMeters), cz = (int)(c.Z / field.ChunkMeters);
                Assert.Contains(field.ChunkOf(cx, cz, camp), o => o.Def == camp && o.X == c.X && o.Z == c.Z);
            }
            total += camps.Length;
            if (camps.Length > 0) worlds++;
        }
        Assert.True(worlds >= 3, $"campsites in only {worlds} of 4 worlds ({total} total)");
    }

    [Fact]
    public void HermitagesAppearDeepInTheWoods()
    {
        int hermit = Objects.Objects.FindIndex(o => o.Id == "hermitage"), total = 0, worlds = 0;
        for (ulong seed = 1; seed <= 4; seed++)
        {
            var (w, detail, _, field) = Wood(seed);
            var all = field.Discoveries();
            var huts = all.Where(o => o.Def == hermit).ToArray();
            output.WriteLine($"seed {seed}: {huts.Length} hermitages " + string.Join(" ", huts.Select(c => $"{c.X:F0},{c.Z:F0}:{field.Woods(c.X, c.Z):F2}")));
            foreach (var c in huts)
            {
                Assert.True(field.Woods(c.X, c.Z) >= ObjectField.HermitWoods);
                foreach (var o in all.Where(o => o.Def != hermit))
                    Assert.True(Math.Sqrt((o.X - c.X) * (o.X - c.X) + (o.Z - c.Z) * (o.Z - c.Z)) >= ObjectField.DiscoveryGapM);
                int cx = (int)(c.X / field.ChunkMeters), cz = (int)(c.Z / field.ChunkMeters);
                Assert.Contains(field.ChunkOf(cx, cz, hermit), o => o.Def == hermit && o.X == c.X && o.Z == c.Z);
            }
            total += huts.Length;
            if (huts.Length > 0) worlds++;
        }
        Assert.True(worlds >= 3, $"hermitages in only {worlds} of 4 worlds ({total} total)");
    }

    void ShrinesAppearBesideRoads()
    {
        int shrine = Objects.Objects.FindIndex(o => o.Id == "wayside-shrine"), total = 0, worlds = 0;
        for (ulong seed = 1; seed <= 4; seed++)
        {
            var (w, detail, _, field) = World(Mini.Main, seed);
            var all = field.Discoveries();
            var shrines = all.Where(o => o.Def == shrine).ToArray();
            output.WriteLine($"seed {seed}: {field.Roads().Length} road segments, {shrines.Length} shrines " + string.Join(" ", shrines.Select(c => $"{c.X:F0},{c.Z:F0}:{field.RoadSide(c.X, c.Z, out _, out _):F1}")));
            foreach (var c in shrines)
            {
                float d = field.RoadSide(c.X, c.Z, out float rx, out float rz);
                Assert.InRange(d, ObjectField.ShrineRoadMinM, ObjectField.ShrineRoadM);
                float yx = 2 * c.Qw * c.Qy, yz = 1 - 2 * c.Qy * c.Qy;
                Assert.True(yx * (rx - c.X) + yz * (rz - c.Z) > 0.5f * d, $"shrine at {c.X:F0},{c.Z:F0} faces away from the road");
                foreach (var o in all.Where(o => o.Def != shrine))
                    Assert.True(Math.Sqrt((o.X - c.X) * (o.X - c.X) + (o.Z - c.Z) * (o.Z - c.Z)) >= ObjectField.DiscoveryGapM);
                int cx = (int)(c.X / field.ChunkMeters), cz = (int)(c.Z / field.ChunkMeters);
                Assert.Contains(field.ChunkOf(cx, cz, shrine), o => o.Def == shrine && o.X == c.X && o.Z == c.Z);
            }
            total += shrines.Length;
            if (shrines.Length > 0) worlds++;
        }
        Assert.True(worlds >= 2, $"shrines in only {worlds} of 4 worlds ({total} total)");
    }

    [Fact]
    public void RuinsAppearOnSteadyGround()
    {
        int ruin = Objects.Objects.FindIndex(o => o.Id == "ruin"), total = 0, worlds = 0;
        for (ulong seed = 1; seed <= 4; seed++)
        {
            var (w, detail, _, field) = Wood(seed);
            var all = field.Discoveries();
            var ruins = all.Where(o => o.Def == ruin).ToArray();
            output.WriteLine($"seed {seed}: {ruins.Length} ruins " + string.Join(" ", ruins.Select(c => $"{c.X:F0},{c.Z:F0}:v{c.Variant}")));
            foreach (var c in ruins)
            {
                Assert.True(field.Fitness(ObjectField.Ruin, c.X, c.Z) > float.MinValue);
                foreach (var o in all.Where(o => o.Def != ruin))
                    Assert.True(Math.Sqrt((o.X - c.X) * (o.X - c.X) + (o.Z - c.Z) * (o.Z - c.Z)) >= ObjectField.DiscoveryGapM);
                int cx = (int)(c.X / field.ChunkMeters), cz = (int)(c.Z / field.ChunkMeters);
                Assert.Contains(field.ChunkOf(cx, cz, ruin), o => o.Def == ruin && o.X == c.X && o.Z == c.Z);
            }
            total += ruins.Length;
            if (ruins.Length > 0) worlds++;
        }
        Assert.True(worlds >= 2, $"ruins in only {worlds} of 4 worlds ({total} total)");
    }

    [Fact]
    public void FairyRingsAppearOnLevelGround()
    {
        int ring = Objects.Objects.FindIndex(o => o.Id == "fairy-ring"), total = 0, worlds = 0;
        for (ulong seed = 1; seed <= 4; seed++)
        {
            var (w, detail, _, field) = Wood(seed);
            var all = field.Discoveries();
            var rings = all.Where(o => o.Def == ring).ToArray();
            output.WriteLine($"seed {seed}: {rings.Length} rings " + string.Join(" ", rings.Select(c => $"{c.X:F0},{c.Z:F0}:v{c.Variant}")));
            foreach (var c in rings)
            {
                Assert.True(field.Fitness(ObjectField.FairyRing, c.X, c.Z) > float.MinValue);
                foreach (var o in all.Where(o => o.Def != ring))
                    Assert.True(Math.Sqrt((o.X - c.X) * (o.X - c.X) + (o.Z - c.Z) * (o.Z - c.Z)) >= ObjectField.DiscoveryGapM);
                int cx = (int)(c.X / field.ChunkMeters), cz = (int)(c.Z / field.ChunkMeters);
                Assert.Contains(field.ChunkOf(cx, cz, ring), o => o.Def == ring && o.X == c.X && o.Z == c.Z);
            }
            total += rings.Length;
            if (rings.Length > 0) worlds++;
        }
        Assert.True(worlds >= 2, $"rings in only {worlds} of 4 worlds ({total} total)");
    }

    void WolfDensLeanOnBoulders()
    {
        int den = Objects.Objects.FindIndex(o => o.Id == "wolf-den"), total = 0, worlds = 0, falls = 0;
        for (ulong seed = 1; seed <= 4; seed++)
        {
            var (w, detail, edits, field) = World(Mini.Isle, seed);
            var dens = field.Discoveries().Where(o => o.Def == den).ToArray();
            output.WriteLine($"seed {seed}: {dens.Length} dens " + string.Join(" ", dens.Select(c => $"{c.X:F0},{c.Z:F0}:v{c.Variant}")));
            foreach (var c in dens)
            {
                Assert.True(field.Fitness(ObjectField.WolfDen, c.X, c.Z) > float.MinValue);
                Assert.Null(field.DenFault(c));
                var rock = edits.Where(f => f.Kind == FeatureEdit.Add && f.R >= ObjectField.DenBoulderRM && field.LeansOn(c, f)).ToArray();
                Assert.NotEmpty(rock);
                if (rock.Any(f => f.Bed != 0)) falls++;
            }
            total += dens.Length;
            if (dens.Length > 0) worlds++;
        }
        output.WriteLine($"{falls} of {total} dens lean on fall boulders");
        Assert.True(worlds >= 2, $"dens in only {worlds} of 4 worlds ({total} total)");
    }

    [Fact]
    public void OverlooksAppearOnOpenRims()
    {
        int look = Objects.Objects.FindIndex(o => o.Id == "overlook"), seen = 0;
        foreach (var (name, place) in Mini.Each(Mini.DryHills, Mini.Fords))
        {
            var field = place.Field;
            var all = field.Discoveries();
            var looks = all.Where(o => o.Def == look).ToArray();
            output.WriteLine($"{name}: {looks.Length} overlooks " + string.Join(" ", looks.Select(c => $"{c.X:F0},{c.Z:F0}:v{c.Variant}")));
            seen += looks.Length;
            foreach (var c in looks)
            {
                Assert.True(field.Fitness(ObjectField.Overlook, c.X, c.Z) > float.MinValue);
                Assert.Null(field.OverlookFault(c));
                Assert.False(field.OnRoad(c.X, c.Z, field.SiteRadius(c)));
                foreach (var o in all.Where(o => o.Def != look))
                    Assert.True(Math.Sqrt((o.X - c.X) * (o.X - c.X) + (o.Z - c.Z) * (o.Z - c.Z)) >= ObjectField.DiscoveryGapM);
            }
        }
        Assert.True(seen > 0, "no overlook on the dry hills or the ford coasts");
    }

    [Fact]
    public void LoneInnsStandOnRoadShouldersFarFromTowns()
    {
        int inn = Objects.Objects.FindIndex(o => o.Id == "lone-inn");
        var at = Mini.Main.Find("lone-inn");
        var (w, field) = (at.W, at.Field);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var all = field.Discoveries();
        var inns = all.Where(o => o.Def == inn).ToArray();
        output.WriteLine($"budget: {inns.Length} lone inns, discoveries {sw.ElapsedMilliseconds} ms " + string.Join(" ", inns.Select(c => $"{c.X:F0},{c.Z:F0}:v{c.Variant}:road {field.RoadSide(c.X, c.Z, out _, out _):F1}")));
        Assert.NotEmpty(inns);
        foreach (var c in inns)
        {
            Assert.Null(field.LoneInnFault(c));
            Assert.False(field.OnRoad(c.X, c.Z, field.SiteRadius(c)));
            foreach (var t in field.Towns)
                Assert.True(Math.Sqrt((t.X * w.Config.CellMeters - c.X) * (t.X * w.Config.CellMeters - c.X) + (t.Y * w.Config.CellMeters - c.Z) * (t.Y * w.Config.CellMeters - c.Z)) >= ObjectField.TownClearM);
            foreach (var o in all.Where(o => o.Def != inn))
                Assert.True(Math.Sqrt((o.X - c.X) * (o.X - c.X) + (o.Z - c.Z) * (o.Z - c.Z)) >= ObjectField.DiscoveryGapM);
        }
    }

    [Fact]
    public void LandmarksStandOnTheirGround()
    {
        MergedChecks.Step("MonumentsStandLevelOnHighGround", MonumentsStandLevelOnHighGround);
        MergedChecks.Step("WatchtowersStandOnHighGround", WatchtowersStandOnHighGround);
        MergedChecks.Step("SaltTowersStandOnDryBasinFloors", SaltTowersStandOnDryBasinFloors);
    }

    void MonumentsStandLevelOnHighGround()
    {
        int mon = Objects.Objects.FindIndex(o => o.Id == "monument");
        var at = Mini.Main.Find("monument");
        var (w, field) = (at.W, at.Field);
        var all = field.Discoveries();
        var found = all.Where(o => o.Def == mon).ToArray();
        output.WriteLine($"{found.Length} monuments " + string.Join(" ", found.Select(c => $"{c.X:F0},{c.Z:F0}:v{c.Variant}:fit {field.MonumentFit(c.X, c.Z):F2}")));
        Assert.NotEmpty(found);
        foreach (var c in found)
        {
            Assert.True(field.Fitness(ObjectField.Monument, c.X, c.Z) > float.MinValue);
            Assert.Null(field.MonumentFault(c));
            Assert.False(field.OnRoad(c.X, c.Z, field.SiteRadius(c)));
            Assert.NotEmpty(Structures.Layout(ObjectPart.Monument, ObjectMeshes.Key("monument", 0, c.Variant)).Contacts);
            foreach (var t in field.Towns)
                Assert.True(Math.Sqrt((t.X * w.Config.CellMeters - c.X) * (t.X * w.Config.CellMeters - c.X) + (t.Y * w.Config.CellMeters - c.Z) * (t.Y * w.Config.CellMeters - c.Z)) >= ObjectField.TownClearM);
            foreach (var o in all.Where(o => o.Def != mon))
                Assert.True(Math.Sqrt((o.X - c.X) * (o.X - c.X) + (o.Z - c.Z) * (o.Z - c.Z)) >= ObjectField.DiscoveryGapM);
        }
    }

    [Fact]
    public void GreatMushroomsCrownDampForestMounds()
    {
        int gm = Objects.Objects.FindIndex(o => o.Id == "great-mushroom");
        var at = Mini.Isle.Find("great-mushroom");
        var (w, field) = (at.W, at.Field);
        var all = field.Discoveries();
        var found = all.Where(o => o.Def == gm).ToArray();
        output.WriteLine($"{found.Length} great mushrooms " + string.Join(" ", found.Select(c => $"{c.X:F0},{c.Z:F0}:v{c.Variant}:fit {field.GreatMushroomFit(c.X, c.Z):F2}")));
        Assert.NotEmpty(found);
        foreach (var c in found)
        {
            Assert.True(field.Woods(c.X, c.Z) >= ObjectField.GreatWoods);
            Assert.Null(field.GreatMushroomFault(c));
            Assert.False(field.OnRoad(c.X, c.Z, field.SiteRadius(c)));
            var l = Structures.Layout(ObjectPart.GreatMushroom, ObjectMeshes.Key("great-mushroom", 0, c.Variant));
            Assert.NotEmpty(l.Contacts);
            float top = l.Columns.Max(k => k.Top), cap = l.Columns.Max(k => 2 * k.R);
            Assert.InRange(cap * c.Size, 12f, 18f);
            Assert.True(top * c.Size >= 10f);
            foreach (var o in all.Where(o => o.Def != gm))
                Assert.True(Math.Sqrt((o.X - c.X) * (o.X - c.X) + (o.Z - c.Z) * (o.Z - c.Z)) >= ObjectField.DiscoveryGapM);
        }
    }

    [Fact]
    public void LodestonesCrownDryHighGround()
    {
        int ld = Objects.Objects.FindIndex(o => o.Id == "lodestone");
        var at = Mini.Isle.Find("lodestone");
        var (w, field) = (at.W, at.Field);
        var all = field.Discoveries();
        var found = all.Where(o => o.Def == ld).ToArray();
        output.WriteLine($"{found.Length} lodestones " + string.Join(" ", found.Select(c => $"{c.X:F0},{c.Z:F0}:v{c.Variant}:fit {field.LodestoneFit(c.X, c.Z):F2}")));
        Assert.NotEmpty(found);
        foreach (var c in found)
        {
            Assert.True(field.Woods(c.X, c.Z) <= ObjectField.LodeWoods);
            Assert.Null(field.LodestoneFault(c));
            Assert.False(field.OnRoad(c.X, c.Z, field.SiteRadius(c)));
            var l = Structures.Layout(ObjectPart.Lodestone, ObjectMeshes.Key("lodestone", 0, c.Variant));
            Assert.NotEmpty(l.Contacts);
            Assert.InRange(l.Columns.Max(k => k.Top) * c.Size, 2.5f, 6f);
            foreach (var o in all.Where(o => o.Def != ld))
                Assert.True(Math.Sqrt((o.X - c.X) * (o.X - c.X) + (o.Z - c.Z) * (o.Z - c.Z)) >= ObjectField.DiscoveryGapM);
        }
    }

    [Fact]
    public void BurntCampsSitDryOpenWoodsAwayFromRivers()
    {
        int bc = Objects.Objects.FindIndex(o => o.Id == "burnt-camp");
        var at = Mini.Isle.Find("burnt-camp");
        var (w, field) = (at.W, at.Field);
        var all = field.Discoveries();
        var found = all.Where(o => o.Def == bc).ToArray();
        output.WriteLine($"{found.Length} burnt camps " + string.Join(" ", found.Select(c => $"{c.X:F0},{c.Z:F0}:v{c.Variant}:woods {field.Woods(c.X, c.Z):F2}")));
        Assert.NotEmpty(found);
        foreach (var c in found)
        {
            Assert.Null(field.BurntCampFault(c));
            var l = Structures.Layout(ObjectPart.BurntCamp, ObjectMeshes.Key("burnt-camp", 0, c.Variant));
            Assert.NotEmpty(l.Contacts);
            Assert.Empty(l.Lights);
            foreach (var o in all.Where(o => o.Def != bc))
                Assert.True(Math.Sqrt((o.X - c.X) * (o.X - c.X) + (o.Z - c.Z) * (o.Z - c.Z)) >= ObjectField.DiscoveryGapM);
        }
    }

    [Fact]
    public void PetrifiedForestsLieOnDryOpenGround()
    {
        int pf = Objects.Objects.FindIndex(o => o.Id == "petrified-forest");
        var pin = Mini.Dry.Find("petrified-forest");
        var (w, field) = (pin.W, pin.Field);
        var all = field.Discoveries();
        var found = all.Where(o => o.Def == pf).ToArray();
        output.WriteLine($"{found.Length} petrified forests " + string.Join(" ", found.Select(c => $"{c.X:F0},{c.Z:F0}:v{c.Variant}:fit {field.PetrifiedFit(c.X, c.Z):F2}")));
        Assert.NotEmpty(found);
        foreach (var c in found)
        {
            Assert.True(field.Woods(c.X, c.Z) <= ObjectField.PetrifiedWoods);
            Assert.Null(field.PetrifiedFault(c));
            Assert.False(field.OnRoad(c.X, c.Z, field.SiteRadius(c)));
            var l = Structures.Layout(ObjectPart.PetrifiedForest, ObjectMeshes.Key("petrified-forest", 0, c.Variant));
            Assert.NotEmpty(l.Contacts);
            foreach (var o in all.Where(o => o.Def != pf))
                Assert.True(Math.Sqrt((o.X - c.X) * (o.X - c.X) + (o.Z - c.Z) * (o.Z - c.Z)) >= ObjectField.DiscoveryGapM);
        }
        for (int v = 0; v < Objects.Objects[pf].Variants; v++)
        {
            var l = Structures.Layout(ObjectPart.PetrifiedForest, ObjectMeshes.Key("petrified-forest", 0, v));
            Assert.InRange(l.Pieces.Count(p => p.R == 6 && p.Sx > 0.68f * Structures.PetrifiedU), 6, 24);
            Assert.InRange(l.Pieces.Count(p => p.R == 7), 2, 3);
        }
    }

    static GeneratedWorld YoungVent => Mini.Vents.Ground("fresh lava and ash", g => EruptedGround(g) is { Fresh: > 0, Ash: > 0 });
    static GeneratedWorld QuietVent => Mini.Isle.Ground("old lava ground and no fresh lava", TestSeeds.OldLavaOnly);

    static (int Fresh, int Own, int Ash, int AshOwn, int Shed, List<string> Odd) EruptedGround(GeneratedWorld w)
    {
        var s = w.Materials.Surface;
        var table = w.Materials.GroundTable();
        int n = w.Config.Size, fresh = 0, own = 0, ash = 0, ashOwn = 0, shed = 0;
        var odd = new List<string>();
        for (int i = 0; i < w.Ground.Length; i++)
        {
            byte rock = EruptionLayers.At(w.Erupted, i % n, i / n, w.HeightOf(i), out bool young);
            string id = w.Ground[i] < table.Count ? table[w.Ground[i]].Id : "";
            if (rock == EruptionLayers.None || w.Sea[i]) { Assert.NotEqual(s.FreshLava, id); continue; }
            if (!young || w.Biome[i] < 0 || id == s.ShoreMaterial) continue;
            if (EruptionLayers.Settled(w, i % n * w.Config.CellMeters, i / n * w.Config.CellMeters) > 0.3f) continue;
            if (rock == EruptionLayers.Lava) { fresh++; if (id == s.FreshLava) own++; else odd.Add($"{i % n},{i / n} {id}"); }
            else { ash++; if (id == s.AshGround || id == s.ScoriaGround) ashOwn++; else if (id == s.FreshLava) shed++; }
        }
        return (fresh, own, ash, ashOwn, shed, odd);
    }

    [Fact]
    public void EruptedRockAtTheSurfaceWearsItsOwnGround()
    {
        var w = YoungVent;
        var s = w.Materials.Surface;
        var table = w.Materials.GroundTable();
        var (fresh, own, ash, ashOwn, shed, odd) = EruptedGround(w);
        Assert.True(fresh > 0 && own == fresh, $"{own}/{fresh} {string.Join("; ", odd.Take(8))}");
        Assert.True(ashOwn > 0 && ashOwn + shed == ash, $"{ashOwn}+{shed}/{ash}");
        var old = QuietVent;
        Assert.Contains(old.Ground, g => g < table.Count && table[g].Id == s.OldLava);
        Assert.DoesNotContain(old.Ground, g => g < table.Count && table[g].Id == s.FreshLava);
        var back = WorldFile.Read(WorldFile.Write(w), TestWorlds.Biomes, w.Materials);
        Assert.Equal(w.Erupted.Select(e => e.Fresh), back.Erupted.Select(e => e.Fresh));
    }

    [Fact]
    public void PlantsWaitForEruptedGroundToSettle()
    {
        var spruce = Objects.Objects.First(o => o.Id == "spruce");
        var bush = Objects.Objects.First(o => o.Id == "bush");
        (double Tree, double Shrub, double Stand) Share(string name, GeneratedWorld w)
        {
            int n = w.Config.Size, cells = 0;
            double tree = 0, shrub = 0, stand = 0;
            for (int i = 0; i < w.Ground.Length; i++)
            {
                if (w.Sea[i] || EruptionLayers.At(w.Erupted, i % n, i / n, w.HeightOf(i), out _) == EruptionLayers.None) continue;
                float settled = EruptionLayers.Settled(w, i % n * w.Config.CellMeters, i / n * w.Config.CellMeters);
                cells++;
                tree += spruce.Placement.RootsIn(settled);
                shrub += bush.Placement.RootsIn(settled);
                if (spruce.Placement.RootsIn(settled) > 0.5f) stand++;
            }
            output.WriteLine($"{name}: {cells} erupted cells, tree {tree / cells:F3}, shrub {shrub / cells:F3}, stands {stand / cells:F3}");
            return (tree / cells, shrub / cells, stand / cells);
        }
        Assert.Equal(1f, spruce.Placement.RootsIn(1f));
        var young = Share("young vent", YoungVent);
        var old = Share("quiet vent", QuietVent);
        Assert.True(young.Tree < 0.4 && young.Tree <= young.Shrub && young.Stand > 0, $"young flank trees {young.Tree:F2}, shrubs {young.Shrub:F2}, stands {young.Stand:F2}");
        Assert.True(old.Tree > 0.6 && old.Tree > 1.5 * young.Tree, $"old flank trees {old.Tree:F2}, young {young.Tree:F2}");
    }

    [Fact]
    public void VolcanoHoldsACraterPoolBelowItsRim()
    {
        var p = Mini.Vents.With("a crater pool", p => p.Field.VolcanoPools().Length > 0);
        Assert.NotEmpty(p.W.Sketch.Volcanoes);
        Assert.Equal(p.W.Sketch.Volcanoes.Count(v => Volcanoes.HasPool(p.W, v)), p.Field.VolcanoPools().Length);
        Assert.Empty(WorldChecks.VolcanoFaults(p.W, p.Field));
        static GeneratedWorld Reload(GeneratedWorld w)
        {
            var back = WorldFile.Read(WorldFile.Write(w), TestWorlds.Biomes, w.Materials);
            back.Objects = Objects;
            back.SketchInBackground();
            return back;
        }
        static float[] Levels(GeneratedWorld w)
        {
            var detail = new TerrainDetail(w);
            return new ObjectField(w, detail, Features.Place(w, detail), Objects).VolcanoPools().Select(q => q.Level).ToArray();
        }
        var saved = Reload(p.W);
        var levels = Levels(saved);
        Assert.Equal(p.Field.VolcanoPools().Length, levels.Length);
        Assert.Equal(levels, Levels(Reload(saved)));
    }

    [Fact]
    public void ShipwrecksLieOnSeaShores()
    {
        int wreck = Objects.Objects.FindIndex(o => o.Id == "shipwreck"), seen = 0;
        foreach (var (name, place) in Mini.Each(Mini.Main, Mini.Vents))
        {
            var (w, field) = (place.W, place.Field);
            var all = field.Discoveries();
            var found = all.Where(o => o.Def == wreck).ToArray();
            output.WriteLine($"{name}: {found.Length} shipwrecks " + string.Join(" ", found.Select(c => $"{c.X:F0},{c.Z:F0}:v{c.Variant}:fit {field.ShipwreckFit(c.X, c.Z):F2}")));
            seen += found.Length;
            foreach (var c in found)
            {
                Assert.True(field.Fitness(ObjectField.Shipwreck, c.X, c.Z) > float.MinValue);
                Assert.Null(field.ShipwreckFault(c));
                Assert.False(field.OnRoad(c.X, c.Z, field.SiteRadius(c)));
                Assert.NotEmpty(Structures.Layout(ObjectPart.Shipwreck, ObjectMeshes.Key("shipwreck", 0, c.Variant)).Contacts);
                foreach (var t in field.Towns)
                    Assert.True(Math.Sqrt((t.X * w.Config.CellMeters - c.X) * (t.X * w.Config.CellMeters - c.X) + (t.Y * w.Config.CellMeters - c.Z) * (t.Y * w.Config.CellMeters - c.Z)) >= ObjectField.TownClearM);
                foreach (var o in all.Where(o => o.Def != wreck))
                    Assert.True(Math.Sqrt((o.X - c.X) * (o.X - c.X) + (o.Z - c.Z) * (o.Z - c.Z)) >= ObjectField.DiscoveryGapM);
            }
        }
        Assert.True(seen > 0, "no shipwreck on the mainlands or the volcano isles");
    }

    void WatchtowersStandOnHighGround()
    {
        int tower = Objects.Objects.FindIndex(o => o.Id == "watchtower");
        var at = Mini.Isle.Find("watchtower");
        var (w, field) = (at.W, at.Field);
        var all = field.Discoveries();
        var found = all.Where(o => o.Def == tower).ToArray();
        output.WriteLine($"{found.Length} watchtowers " + string.Join(" ", found.Select(c => $"{c.X:F0},{c.Z:F0}:v{c.Variant}:fit {field.WatchFit(c.X, c.Z):F2}")));
        Assert.NotEmpty(found);
        foreach (var c in found)
        {
            Assert.True(field.Fitness(ObjectField.Watchtower, c.X, c.Z) > float.MinValue);
            Assert.Null(field.WatchFault(c));
            Assert.False(field.OnRoad(c.X, c.Z, field.SiteRadius(c)));
            Assert.NotEmpty(Structures.Layout(ObjectPart.Watchtower, ObjectMeshes.Key("watchtower", 0, c.Variant)).Contacts);
            foreach (var t in field.Towns)
                Assert.True(Math.Sqrt((t.X * w.Config.CellMeters - c.X) * (t.X * w.Config.CellMeters - c.X) + (t.Y * w.Config.CellMeters - c.Z) * (t.Y * w.Config.CellMeters - c.Z)) >= ObjectField.TownClearM);
            foreach (var o in all.Where(o => o.Def != tower))
                Assert.True(Math.Sqrt((o.X - c.X) * (o.X - c.X) + (o.Z - c.Z) * (o.Z - c.Z)) >= ObjectField.DiscoveryGapM);
        }
    }

    [Fact]
    public void AncientTreesStandInOldWoods()
    {
        int tree = Objects.Objects.FindIndex(o => o.Id == "ancient-tree");
        var (w, _, _, field) = Wood(1);
        var all = field.Discoveries();
        var found = all.Where(o => o.Def == tree).ToArray();
        output.WriteLine($"{found.Length} ancient trees " + string.Join(" ", found.Select(c => $"{c.X:F0},{c.Z:F0}:v{c.Variant}:woods {field.Woods(c.X, c.Z):F2}")));
        Assert.NotEmpty(found);
        foreach (var c in found)
        {
            Assert.True(field.Fitness(ObjectField.AncientTree, c.X, c.Z) > float.MinValue);
            Assert.True(field.Woods(c.X, c.Z) >= ObjectField.AncientWoods);
            Assert.Null(field.AncientFault(c));
            Assert.False(field.OnRoad(c.X, c.Z, field.SiteRadius(c)));
            Assert.NotEmpty(Structures.Layout(ObjectPart.AncientTree, ObjectMeshes.Key("ancient-tree", 0, c.Variant)).Contacts);
            foreach (var t in field.Towns)
                Assert.True(Math.Sqrt((t.X * w.Config.CellMeters - c.X) * (t.X * w.Config.CellMeters - c.X) + (t.Y * w.Config.CellMeters - c.Z) * (t.Y * w.Config.CellMeters - c.Z)) >= ObjectField.TownClearM);
            foreach (var o in all.Where(o => o.Def != tree))
                Assert.True(Math.Sqrt((o.X - c.X) * (o.X - c.X) + (o.Z - c.Z) * (o.Z - c.Z)) >= ObjectField.DiscoveryGapM);
        }
    }

    [Fact]
    public void WatchtowerDoorsFaceDownhill()
    {
        int tower = Objects.Objects.FindIndex(o => o.Id == "watchtower");
        var field = Sandbox.Hills(80f, 400f, spanM: 1080f).Place.Field;
        var found = field.Discoveries().Where(o => o.Def == tower).ToArray();
        Assert.NotEmpty(found);
        foreach (var c in found)
        {
            var l = Structures.Layout(ObjectPart.Watchtower, ObjectMeshes.Key("watchtower", 0, c.Variant));
            float u = Structures.WatchtowerU, r = Structures.WatchR * u, y = 1.2f * u;
            var open = new List<int>();
            for (int k = 0; k < 16; k++)
            {
                float a = k * MathF.PI / 8, px = MathF.Cos(a) * r, pz = MathF.Sin(a) * r;
                if (!l.Pieces.Any(p => p.Lo == 0 && y >= p.Y && y <= p.Y + p.Sy && Math.Abs((px - p.X) * p.C + (pz - p.Z) * p.S) <= 0.5f * p.Sx && Math.Abs(-(px - p.X) * p.S + (pz - p.Z) * p.C) <= 0.5f * p.Sz)) open.Add(k);
            }
            ObjectField.Rotate(c, 0, 0, 1, out float fx, out _, out float fz);
            float g = ObjectField.WatchRiseProbeM, h = field.GroundAt(c.X, c.Z), gx = 0, gz = 0;
            for (int k = 0; k < 8; k++)
            {
                float ux = k == 0 ? 1 : k == 4 ? -1 : k == 2 || k == 6 ? 0 : k < 2 || k > 6 ? 0.70710678f : -0.70710678f;
                float uz = k == 2 ? 1 : k == 6 ? -1 : k == 0 || k == 4 ? 0 : k < 4 ? 0.70710678f : -0.70710678f;
                float rise = field.GroundAt(c.X + ux * g, c.Z + uz * g) - h;
                gx += ux * rise;
                gz += uz * rise;
            }
            output.WriteLine($"{c.X:F0},{c.Z:F0} v{c.Variant} open bins {string.Join(",", open)} front {fx:F2},{fz:F2} downhill {-gx:F2},{-gz:F2}");
            Assert.Equal("4", string.Join(",", open));
            Assert.True(-(fx * gx + fz * gz) > 0.7f * MathF.Sqrt(gx * gx + gz * gz), "door faces uphill");
        }
    }

    [Fact]
    public void SunkenTemplesStepDownIntoLakes()
    {
        int temple = Objects.Objects.FindIndex(o => o.Id == "sunken-temple");
        var pin = Mini.Basin.Find("sunken-temple");
        var (w, field) = (pin.W, pin.Field);
        var all = field.Discoveries();
        var temples = all.Where(o => o.Def == temple).ToArray();
        output.WriteLine($"{temples.Length} temples " + string.Join(" ", temples.Select(c => $"{c.X:F0},{c.Z:F0}:v{c.Variant}")));
        Assert.NotEmpty(temples);
        foreach (var c in temples)
        {
            Assert.True(field.Fitness(ObjectField.SunkenTemple, c.X, c.Z) > float.MinValue);
            Assert.Null(field.TempleFault(c));
            Assert.False(field.OnRoad(c.X, c.Z, field.SiteRadius(c)));
            Assert.NotEmpty(Structures.Layout(ObjectPart.SunkenTemple, ObjectMeshes.Key("sunken-temple", 0, c.Variant)).Contacts);
            foreach (var o in all.Where(o => o.Def != temple))
                Assert.True(Math.Sqrt((o.X - c.X) * (o.X - c.X) + (o.Z - c.Z) * (o.Z - c.Z)) >= ObjectField.DiscoveryGapM);
            float u = Structures.TempleU * c.Size, level = float.MinValue;
            var treads = new (float Top, float Ground)[Structures.TempleSteps];
            for (int k = 0; k < treads.Length; k++)
            {
                ObjectField.Rotate(c, 0, 0, (Structures.TempleStepZ + (k + 0.5f) * Structures.TempleStepRun) * u, out float rx, out _, out float rz);
                int lake = w.Water.Lake((int)((c.Z + rz) / w.Config.CellMeters + 0.5f) * w.Config.Size + (int)((c.X + rx) / w.Config.CellMeters + 0.5f));
                if (lake >= 0) level = Math.Max(level, w.Water.Lakes[lake].Level);
                treads[k] = (c.Y + (Structures.TempleTop - Structures.TempleStepRise * (k + 1)) * u, field.GroundAt(c.X + rx, c.Z + rz));
            }
            output.WriteLine($"{c.X:F0},{c.Z:F0} lake {level:F2} treads " + string.Join(" ", treads.Select(t => $"{t.Top:F2}/{t.Ground:F2}")));
            Assert.Contains(treads, t => t.Top < level);
            for (int k = 0; k < treads.Length; k++)
                Assert.True(treads[k].Top < level || treads[k].Top >= treads[k].Ground, $"step {k} of the temple at {c.X:F0},{c.Z:F0} is buried: tread {treads[k].Top:F2} under ground {treads[k].Ground:F2}");
        }
    }

    [Fact]
    public void FumaroleFieldsSitOnHotspotGround()
    {
        int fum = Objects.Objects.FindIndex(o => o.Id == "fumarole-field"), seen = 0;
        var vents = new List<float>();
        foreach (var (name, place) in Mini.Each(Mini.Vents, Mini.Hotspot))
        {
            var field = place.Field;
            var all = field.Discoveries();
            var found = all.Where(o => o.Def == fum).ToArray();
            output.WriteLine($"{name}: {found.Length} fumarole fields " + string.Join(" ", found.Select(c => $"{c.X:F0},{c.Z:F0}:v{c.Variant}")));
            seen += found.Length;
            foreach (var c in found)
            {
                Assert.True(field.Hotspots.Heat(c.X, c.Z) > 0);
                Assert.Null(field.FumaroleFault(c));
                Assert.False(field.OnRoad(c.X, c.Z, field.SiteRadius(c)));
                Assert.NotEmpty(Structures.Layout(ObjectPart.FumaroleField, ObjectMeshes.Key("fumarole-field", 0, c.Variant)).Contacts);
                field.FumaroleVentsAt(c, vents);
                Assert.True(vents.Count >= 4 * Structures.FumaroleVentStride);
                foreach (var o in all.Where(o => o.Def != fum))
                    Assert.True(Math.Sqrt((o.X - c.X) * (o.X - c.X) + (o.Z - c.Z) * (o.Z - c.Z)) >= ObjectField.DiscoveryGapM);
            }
        }
        Assert.True(seen > 0, "no fumarole field on the volcano isles or the hotspot boxes");
    }

    void SaltTowersStandOnDryBasinFloors()
    {
        int tower = Objects.Objects.FindIndex(o => o.Id == "salt-tower");
        var field = Mini.Dry.Find("salt-tower").Field;
        var all = field.Discoveries();
        var towers = all.Where(o => o.Def == tower).ToArray();
        output.WriteLine($"{towers.Length} salt towers " + string.Join(" ", towers.Select(c => $"{c.X:F0},{c.Z:F0}:v{c.Variant}")));
        Assert.NotEmpty(towers);
        foreach (var c in towers)
        {
            Assert.True(field.Fitness(ObjectField.SaltTower, c.X, c.Z) > float.MinValue);
            Assert.Null(field.SaltFault(c));
            Assert.False(field.OnRoad(c.X, c.Z, field.SiteRadius(c)));
            foreach (var o in all.Where(o => o.Def != tower))
                Assert.True(Math.Sqrt((o.X - c.X) * (o.X - c.X) + (o.Z - c.Z) * (o.Z - c.Z)) >= ObjectField.DiscoveryGapM);
        }
    }

    [Fact]
    public void BonesLieOnSteadyDryGround()
    {
        int bones = Objects.Objects.FindIndex(o => o.Id == "bones");
        var at = Mini.Dry.Find("bones");
        var field = at.Field;
        var all = field.Discoveries();
        var found = all.Where(o => o.Def == bones).ToArray();
        output.WriteLine($"seed {at.Seed}: {found.Length} bones " + string.Join(" ", found.Select(c => $"{c.X:F0},{c.Z:F0}:v{c.Variant}")));
        Assert.True(found.Length > 0, $"seed {at.Seed} placed no bones");
        foreach (var c in found)
        {
            Assert.True(field.Fitness(ObjectField.Bones, c.X, c.Z) > float.MinValue);
            Assert.Null(field.BonesFault(c));
            Assert.False(field.OnRoad(c.X, c.Z, field.SiteRadius(c)));
            foreach (var o in all.Where(o => o.Def != bones))
                Assert.True(Math.Sqrt((o.X - c.X) * (o.X - c.X) + (o.Z - c.Z) * (o.Z - c.Z)) >= ObjectField.DiscoveryGapM);
        }
    }

    [Fact]
    public void FallenTreesLieInTheWoods()
    {
        int tree = Objects.Objects.FindIndex(o => o.Id == "fallen-tree");
        var (_, _, _, field) = Wood(1);
        var trees = field.Discoveries().Where(o => o.Def == tree).ToArray();
        output.WriteLine($"{trees.Length} fallen trees " + string.Join(" ", trees.Select(c => $"{c.X:F0},{c.Z:F0}:v{c.Variant}")));
        Assert.NotEmpty(trees);
        foreach (var c in trees)
        {
            Assert.True(field.Woods(c.X, c.Z) >= ObjectField.TreeWoods);
            Assert.Null(field.TreeFault(c));
        }
    }

    void HotSpringsSitInHotspots()
    {
        int spring = Objects.Objects.FindIndex(o => o.Id == "hot-spring"), total = 0, worlds = 0;
        var pools = new System.Collections.Generic.List<float>();
        for (ulong seed = 1; seed <= 4; seed++)
        {
            var (w, detail, _, field) = World(Mini.Vents, seed);
            var springs = field.Discoveries().Where(o => o.Def == spring).ToArray();
            output.WriteLine($"seed {seed}: {springs.Length} springs " + string.Join(" ", springs.Select(c => $"{c.X:F0},{c.Z:F0}:{field.Hotspots.Heat(c.X, c.Z):F2}")));
            foreach (var c in springs)
            {
                Assert.True(field.Hotspots.Heat(c.X, c.Z) > 0);
                Assert.True(field.RiverGap(c.X, c.Z, ObjectField.SpringRiverM) >= ObjectField.SpringRiverM);
                Assert.Null(field.PoolFault(c));
                field.SpringPoolsAt(c, pools);
                Assert.InRange(pools.Count / ObjectField.SpringStride, 3, 4);
            }
            total += springs.Length;
            if (springs.Length > 0) worlds++;
        }
        Assert.True(worlds >= 2, $"hot springs in only {worlds} of 4 worlds ({total} total)");
    }

    void GeysersAndMudPotsSitOnSteadyGround()
    {
        int geyser = Objects.Objects.FindIndex(o => o.Id == "geyser"), mud = Objects.Objects.FindIndex(o => o.Id == "mud-pot"), geysers = 0, muds = 0;
        var pools = new System.Collections.Generic.List<float>();
        for (ulong seed = 1; seed <= 4; seed++)
        {
            var (w, detail, _, field) = World(Mini.Vents, seed);
            foreach (var c in field.Discoveries().Where(o => o.Def == geyser || o.Def == mud))
            {
                Assert.Null(field.VentFault(c));
                field.SpringPoolsAt(c, pools);
                if (c.Def == geyser) { geysers++; Assert.Equal(1, pools.Count / ObjectField.SpringStride); Assert.True(pools[5] > pools[4]); }
                else { muds++; Assert.InRange(pools.Count / ObjectField.SpringStride, 1, 3); Assert.True(pools[5] - pools[4] < pools[4] - pools[6]); }
            }
        }
        output.WriteLine($"{geysers} geysers, {muds} mud pots");
        Assert.True(geysers > 0 && muds > 0, $"{geysers} geysers, {muds} mud pots");
    }

    [Fact]
    public void BogPoolsSitShallowInWetland()
    {
        int total = 0;
        var materials = ContentLoader.LoadMaterials(Root);
        Assert.True(materials.Liquid("peat") > 0);
        foreach (var o in Objects.Objects)
            if (o.Placement.Liquid != null) Assert.True(materials.Liquid(o.Placement.Liquid) >= 0, o.Id + " names an unknown liquid");
        for (ulong seed = 1; seed <= 4; seed++)
        {
            var (w, _, _, field) = World(Mini.Main, seed);
            var bogs = field.BogPools();
            int wet = Array.IndexOf(w.BiomeIds, "wetland"), n = w.Config.Size;
            for (int k = 0; k < bogs.Length; k += ObjectField.BogStride)
            {
                total++;
                int c = Math.Min(n - 1, (int)(bogs[k + 1] / w.Config.CellMeters + 0.5f)) * n + Math.Min(n - 1, (int)(bogs[k] / w.Config.CellMeters + 0.5f));
                Assert.Equal(wet, w.Biome[c]);
                Assert.InRange(bogs[k + 3] - bogs[k + 4], ObjectField.BogMinDepthM, ObjectField.BogMaxDepthM);
            }
        }
        output.WriteLine($"{total} bog pools");
        Assert.True(total > 0, "no bog pools");
    }

    [Fact]
    public void ObjectsKeepOutOfBogMargins()
    {
        int pools = 0, near = 0;
        var field = Sandbox.Flat("wetland", spanM: Sandbox.TownSpanM).Place.Field;
        var bogs = field.BogPools();
        float span = field.ChunkMeters;
        var seen = new HashSet<int>();
        for (int k = 0; k < bogs.Length && k < 3 * ObjectField.BogStride; k += ObjectField.BogStride)
        {
            pools++;
            float edge = ObjectField.BogMargin(bogs[k + 2]) + 4f;
            for (int cz = (int)((bogs[k + 1] - edge) / span); cz <= (int)((bogs[k + 1] + edge) / span); cz++)
                for (int cx = (int)((bogs[k] - edge) / span); cx <= (int)((bogs[k] + edge) / span); cx++)
                {
                    if (cx < 0 || cz < 0 || cx >= field.ChunksAcross || cz >= field.ChunksAcross || !seen.Add(cz * field.ChunksAcross + cx)) continue;
                    foreach (var o in field.Chunk(cx, cz))
                    {
                        float r = 0.5f * field.Footprint(o.Def) * o.Size;
                        for (int j = 0; j < bogs.Length; j += ObjectField.BogStride)
                        {
                            float dx = o.X - bogs[j], dz = o.Z - bogs[j + 1], reach = ObjectField.BogMargin(bogs[j + 2]) + r;
                            if (dx * dx + dz * dz < (reach + 4f) * (reach + 4f)) near++;
                            Assert.False(dx * dx + dz * dz < reach * reach, $"{Objects.Objects[o.Def].Id} at {o.X:F1},{o.Z:F1} stands in the bog margin at {bogs[j]:F0},{bogs[j + 1]:F0}");
                        }
                    }
                }
        }
        output.WriteLine($"{pools} bog pools, {near} objects within 4 m of a margin");
        Assert.True(pools > 0);
    }

    [Fact]
    public void OasesHoldWaterAmongPalms()
    {
        var p = Mini.Dry.With("an oasis", p => p.Field.OasisPools().Length >= ObjectField.OasisStride);
        int oases = p.Field.OasisPools().Length / ObjectField.OasisStride;
        output.WriteLine($"{oases} oases");
        Assert.True(oases > 0, "no oasis");
        Assert.Null(WorldChecks.OasisFault(p.W, p.Field));
    }

    [Fact]
    public void PoolShoresWanderAndHoldTheirWater()
    {
        var p = Mini.Main.At(1);
        var spreads = new List<float>();
        foreach (var q in p.Field.LiquidPools())
        {
            Assert.True(q.Level <= q.Rim, $"pool at {q.X:F0},{q.Z:F0} stands above its rim");
            Assert.False(q.Leaks, $"pool at {q.X:F0},{q.Z:F0} leaks");
            if (q.Kind == ObjectField.CenotePool) continue;
            float v = WorldChecks.ShoreSpread(q, out float mean);
            if (mean >= WorldChecks.ShoreMinRadiusM) spreads.Add(v);
        }
        spreads.Sort();
        output.WriteLine($"{spreads.Count} pools, shore spread {spreads[0]:F2} to {spreads[^1]:F2}, median {spreads[spreads.Count / 2]:F2}");
        Assert.True(spreads.Count >= WorldChecks.ShoreMinPools, "too few pools in the default world");
        Assert.True(spreads[spreads.Count / 2] >= WorldChecks.ShoreSpreadMin, "pool shores are near circles");
    }

    [Fact]
    public void VentPoolsHoldWaterAtTheGameCell()
    {
        var p = Mini.Hotspot.Find("mud-pot");
        Assert.Contains(p.Field.LiquidPools(), k => k.Kind >= 0);
        Assert.Empty(WorldChecks.Sites(p.W, p.Edits, p.Sites));
    }

    [Fact]
    public void QuicksandPatchesSitOnWetSand()
    {
        var placed = Mini.Dry.With("quicksand", p => p.Field.QuicksandPools().Length > 0);
        var w = placed.W;
        var field = placed.Field;
        var sands = field.QuicksandPools();
        int liquid = w.Materials.Liquid("quicksand"), pooled = 0, near = 0;
        Assert.True(liquid > 0);
        foreach (var p in field.LiquidPools())
            if (p.Kind == ObjectField.QuicksandPool) { pooled++; Assert.Equal(liquid, p.Liquid); Assert.False(p.Leaks); }
        Assert.Equal(sands.Length / ObjectField.BogStride, pooled);
        float span = field.ChunkMeters;
        var seen = new HashSet<int>();
        for (int k = 0; k < sands.Length; k += ObjectField.BogStride)
        {
            float x = sands[k], z = sands[k + 1], r = sands[k + 2];
            Assert.True(field.SandAt(x, z) && field.DampAt(x, z), $"quicksand at {x:F0},{z:F0} is not on wet sand");
            Assert.InRange(sands[k + 3] - sands[k + 4], ObjectField.QuicksandMinDepthM, ObjectField.QuicksandMaxDepthM);
            Assert.InRange(r, ObjectField.QuicksandMinR, ObjectField.QuicksandMaxR);
            Assert.InRange(field.RimSpan(x, z, r), 0f, ObjectField.QuicksandSteadyM);
            if (k >= 2 * ObjectField.BogStride) continue;
            float edge = ObjectField.BogMargin(r) + 4f;
            for (int cz = (int)((z - edge) / span); cz <= (int)((z + edge) / span); cz++)
                for (int cx = (int)((x - edge) / span); cx <= (int)((x + edge) / span); cx++)
                {
                    if (cx < 0 || cz < 0 || cx >= field.ChunksAcross || cz >= field.ChunksAcross || !seen.Add(cz * field.ChunksAcross + cx)) continue;
                    foreach (var o in field.Chunk(cx, cz))
                    {
                        float dx = o.X - x, dz = o.Z - z, reach = ObjectField.BogMargin(r) + 0.5f * field.Footprint(o.Def) * o.Size;
                        if (dx * dx + dz * dz < (reach + 4f) * (reach + 4f)) near++;
                        Assert.False(dx * dx + dz * dz < reach * reach, $"{Objects.Objects[o.Def].Id} at {o.X:F1},{o.Z:F1} stands in the quicksand margin at {x:F0},{z:F0}");
                    }
                }
        }
        output.WriteLine($"{pooled} quicksand patches, {near} objects within 4 m of a margin");
        Assert.True(pooled > 0, $"no quicksand on seed {placed.Seed}");
    }

    [Fact]
    public void GeyserCyclesDifferPerSite()
    {
        Structures.GeyserCycle(1, out float i1, out float d1, out float o1);
        Structures.GeyserCycle(2, out float i2, out float d2, out _);
        Assert.InRange(d1, 1, i1);
        Assert.InRange(o1, 0, i1);
        Assert.False(i1 == i2 && d1 == d2);
    }

    [Fact]
    public void LoadedWorldPlacesTheSameDiscoveries()
    {
        var materials = ContentLoader.LoadMaterials(Root);
        var (w, _, _, field) = TestWorlds.Get(TestWorlds.DefaultSeed);
        var loaded = WorldFile.Read(WorldFile.Write(w), TestWorlds.Biomes, materials);
        loaded.Objects = Objects;
        loaded.Caves = TestWorlds.Caves;
        loaded.SketchInBackground();
        static string Rings(ObjectInstance[] sites) => string.Join(" ", sites.Select(r => $"{r.X},{r.Z},{r.Size}"));
        Features.Place(loaded, new TerrainDetail(loaded), out _, out var sites);
        string expected = Rings(field.Discoveries());
        Assert.NotEmpty(expected);
        Assert.Equal(expected, Rings(sites));
    }
}
