using System.Text.Json;
using Stabby.Content;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Creatures")]
public class CreatureTests
{
    static readonly string Root = ContentLoader.FindContentRoot(AppContext.BaseDirectory);
    static readonly List<string> BiomeIds = ContentLoader.LoadBiomes(Root).Select(b => b.Id).ToList();
    internal static readonly CreatureLibrary Lib = ContentLoader.LoadCreatures(Root, BiomeIds);

    static void Matches(JsonElement schema, JsonElement data)
    {
        var names = data.EnumerateObject().Select(p => p.Name).ToList();
        if (schema.TryGetProperty("required", out var req)) Assert.Empty(req.EnumerateArray().Select(e => e.GetString()!).Except(names));
        Assert.Empty(names.Except(schema.GetProperty("properties").EnumerateObject().Select(p => p.Name)));
    }

    [Fact]
    public void CreatureContentMatchesSchema()
    {
        using var schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "schemas", "creatures.schema.json")));
        using var data = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "creatures.json")));
        var top = schema.RootElement.GetProperty("properties");
        Assert.Equal(ContentLoader.CreatureSchemaVersion, top.GetProperty("schemaVersion").GetProperty("const").GetInt32());
        Matches(schema.RootElement, data.RootElement);
        var part = top.GetProperty("parts").GetProperty("items");
        var seg = part.GetProperty("properties").GetProperty("segments").GetProperty("items");
        foreach (var p in data.RootElement.GetProperty("parts").EnumerateArray())
        {
            Matches(part, p);
            foreach (var s in p.GetProperty("segments").EnumerateArray()) Matches(seg, s);
        }
        var body = top.GetProperty("bodies").GetProperty("items");
        var bp = body.GetProperty("properties");
        foreach (var b in data.RootElement.GetProperty("bodies").EnumerateArray())
        {
            Matches(body, b);
            Matches(bp.GetProperty("materials"), b.GetProperty("materials"));
            Matches(bp.GetProperty("detail"), b.GetProperty("detail"));
            Matches(bp.GetProperty("wary"), b.GetProperty("wary"));
            foreach (var s in b.GetProperty("slots").EnumerateArray()) Matches(bp.GetProperty("slots").GetProperty("items"), s);
            if (b.TryGetProperty("torso", out var torso))
                foreach (var t in torso.EnumerateArray()) Matches(bp.GetProperty("torso").GetProperty("items"), t);
        }
    }

    [Fact]
    public void RigsFitAnimationScratchCaps()
    {
        foreach (var def in Lib.Bodies)
        {
            var body = CreatureBody.Assemble(def, Lib, 1);
            Assert.True(body.Segments.Count <= CreatureBody.SegmentCap && body.Parts.Count <= CreatureBody.PartCap, $"{def.Id}: {body.Segments.Count} segments, {body.Parts.Count} parts");
        }
        var big = ContentLoader.LoadCreatures(Root, BiomeIds);
        var deer = big.Body("deer")!;
        var roots = deer.Slots.Where(s => s.Parent == null).ToList();
        while (CreatureBody.Assemble(deer, big, 1).Parts.Count <= CreatureBody.PartCap) deer.Slots.AddRange(roots);
        Assert.Contains(CreatureLibrary.Validate(big, BiomeIds), e => e.StartsWith("deer: rig has", StringComparison.Ordinal));
    }

    [Fact]
    public void DeerLoadsFromSharedParts()
    {
        var deer = Lib.Body("deer");
        Assert.NotNull(deer);
        Assert.Contains("temperate-forest", deer!.Biomes);
        Assert.Equal(0x8c5e38u, deer.Base);
        Assert.Equal(ContentLoader.LoadMaterials(Root).Find("fawn-hide")!.Color, deer.Base);
        Assert.Equal(2, deer.HerdMin);
        Assert.Equal(5, deer.HerdMax);
        Assert.Equal(CreaturePartDef.Leg, Lib.Part("hoof-hindleg")!.Role);
        Assert.Equal(CreatureSegmentDef.ToneDark, Lib.Part("eye")!.Segments[0].Tone);
        Assert.Empty(CreatureLibrary.Validate(Lib, BiomeIds));
        Assert.True(deer.FadePixels < deer.AnimPixels && deer.AnimPixels < deer.IkPixels);
        Assert.True(deer.LowPixels >= 2 * deer.FadePixels);
        Assert.True(deer.SkinPixels > deer.LowPixels);
        Assert.All(Lib.Bodies, b => Assert.Equal(b.AnimPixels, b.ThinkPixels));
        Assert.Equal(Detail.SimulationReach(deer.Length, deer.AnimPixels), CreaturePlan.ThinkReach(deer));
        var trunk = CreatureBody.Shapes(deer, Lib)[0];
        Assert.True(trunk.Haunch > 0 && trunk.Waist > 0 && trunk.Hump > 0);
    }

    [Fact]
    public void ValidateRejectsBrokenDefinitions()
    {
        const string json = """
        { "schemaVersion": 2,
          "parts": [ { "id": "leg", "role": "leg", "segments": [ { "length": 0.3, "radius": [0.05, 0.04] } ] } ],
          "bodies": [ { "id": "x", "name": "X", "biomes": ["nowhere"], "length": 0.1, "radius": 0.2, "hump": 0.7,
            "materials": { "base": "fawn-hide", "accent": "pale-fur", "dark": "no-such-fur" },
            "size": [1, 0.5], "walkSpeed": 1, "herd": [1, 20], "herdChance": 1.5,
            "detail": { "spawnPixels": 12, "fadePixels": 10, "shadowPixels": 20, "animPixels": 5, "ikPixels": 30, "lowPixels": 15, "skinPixels": 10 },
            "wary": { "alertPixels": 20, "fleePixels": 15, "calmPixels": 10, "runSpeed": 0.5, "runStride": 1, "dart": 90 },
            "slots": [ { "part": "tail", "socket": [0, 0, 0] }, { "part": "leg", "parent": "head", "socket": [0, 0] } ] } ] }
        """;
        var materials = ContentLoader.LoadMaterials(Root);
        var ex = Assert.Throws<InvalidDataException>(() => ContentLoader.ParseCreatures(json, BiomeIds, "test", materials));
        foreach (var bit in new[] { "knee", "unknown biome", "shorter than its ends", "size range", "detail pixels", "unknown part", "not an earlier slot", "3 numbers", "hang from the body", "lowPixels must be", "skinPixels must be", "haunch, waist and hump", "herd above", "herdChance out of", "spawnPixels must be", "thinkPixels must stay above", "fleePixels must be above", "calmPixels must stay above", "runSpeed must be above", "maxSlope out of", "unknown material \"no-such-fur\"", "dart out of" })
            Assert.Contains(bit, ex.Message);
        Assert.Throws<InvalidDataException>(() => ContentLoader.ParseCreatures(json.Replace("\"name\"", "\"nmae\""), BiomeIds, "test", materials));
    }

    [Fact]
    public void AssemblyIsDeterministicAndVariesBySeed()
    {
        var deer = Lib.Body("deer")!;
        var a = CreatureBody.Assemble(deer, Lib, 42);
        var b = CreatureBody.Assemble(deer, Lib, 42);
        var c = CreatureBody.Assemble(deer, Lib, 43);
        Assert.Equal(a.Size, b.Size);
        Assert.Equal(a.Base, b.Base);
        Assert.Equal(a.Segments.Select(s => s.Length), b.Segments.Select(s => s.Length));
        Assert.NotEqual(a.Size, c.Size);
        Assert.NotEqual(a.Base, c.Base);
        Assert.InRange(a.Size, deer.SizeMin, deer.SizeMax);
        Assert.Equal(CreatureBody.Shapes(deer, Lib).Count - 1, a.Segments.Max(s => s.Shape));
    }

    [Fact]
    public void MirroredPartsFlipAndChildrenFollowTheirParent()
    {
        var body = CreatureBody.Assemble(Lib.Body("deer")!, Lib, 7);
        Assert.Equal(11, body.Parts.Count);
        var legs = body.Parts.Where(p => p.Role == CreaturePartDef.Leg).ToList();
        Assert.Equal(4, legs.Count);
        Assert.Equal(legs[0].SocketX, -legs[1].SocketX, 5);
        Assert.Equal(0.5f, Math.Abs(legs[0].Phase - legs[1].Phase), 5);
        Assert.True(legs[0].SocketZ < 0 && legs[2].SocketZ > 0);
        int head = body.Parts.FindIndex(p => p.Role == CreaturePartDef.Head);
        var ears = body.Parts.Where(p => p.Role == CreaturePartDef.Ear).ToList();
        Assert.Equal(2, ears.Count);
        Assert.All(ears, e => Assert.Equal(head, e.Parent));
        Assert.Equal(ears[0].SocketX, -ears[1].SocketX, 5);
        Assert.Equal(ears[0].RestY, -ears[1].RestY, 5);
        Assert.All(body.Parts.Where(p => p.Role == CreaturePartDef.Eye), e => Assert.Equal(head, e.Parent));
        var first = body.Segments[legs[0].FirstSegment];
        var mirror = body.Segments[legs[1].FirstSegment];
        Assert.Equal(first.Shape, mirror.Shape);
        Assert.Equal(first.Idle[0], mirror.Idle[0]);
    }

    [Fact]
    public void SlotBodiesBuildFromDataAndNeverSpawn()
    {
        Assert.Empty(CreatureLibrary.Validate(Lib, BiomeIds));
        foreach (var id in new[] { "sixleg", "centaur", "biped" })
        {
            var def = Lib.Body(id)!;
            Assert.Equal(0, def.HerdChance);
            Assert.Empty(def.Biomes);
        }
        var six = CreatureBody.Assemble(Lib.Body("sixleg")!, Lib, 5);
        var legs = six.Parts.Where(p => p.Role == CreaturePartDef.Leg).ToList();
        Assert.Equal(6, legs.Count);
        Assert.Equal(3, legs.Select(l => l.SocketZ).Distinct().Count());
        Assert.Equal(6, legs.Select(l => l.Phase).Distinct().Count());
        var centaur = CreatureBody.Assemble(Lib.Body("centaur")!, Lib, 5);
        int torso = centaur.Parts.FindIndex(p => p.Role == CreaturePartDef.Torso);
        Assert.Equal(-1, centaur.Parts[torso].Parent);
        Assert.True(CreatureBody.Shapes(Lib.Body("centaur")!, Lib)[centaur.Segments[centaur.Parts[torso].FirstSegment].Shape].Trunk);
        var onTorso = centaur.Parts.Where(p => p.Parent == torso).ToList();
        Assert.Equal(3, onTorso.Count);
        Assert.Equal(onTorso[0].SocketX, -onTorso[1].SocketX, 5);
        Assert.Equal(onTorso[0].RestZ, -onTorso[1].RestZ, 5);
        int neck = centaur.Parts.FindIndex(p => p.Role == CreaturePartDef.Neck);
        Assert.Equal(torso, centaur.Parts[neck].Parent);
        Assert.Equal(neck, centaur.Parts[centaur.Parts.FindIndex(p => p.Role == CreaturePartDef.Head)].Parent);
        Assert.Equal(4, centaur.Parts.Count(p => p.Role == CreaturePartDef.Leg));
        foreach (var def in Lib.Bodies.Where(b => b.Torso.Count == 0))
            Assert.DoesNotContain(CreatureBody.Assemble(def, Lib, 5).Parts, p => p.Role == CreaturePartDef.Torso);
        Assert.Contains(Lib.Body("ibex")!.Slots, s => s.Part == "ibex-horn");
        Assert.Contains(Lib.Body("gazelle")!.Slots, s => s.Part == "sweep-horn");
    }

    [Fact]
    public void YoungShareTheBodyWithAgeProportions()
    {
        var deer = Lib.Body("deer")!;
        var adult = CreatureBody.Assemble(deer, Lib, 7);
        var young = CreatureBody.Assemble(deer, Lib, 7, 0.3f);
        Assert.Equal(adult.Parts.Count, young.Parts.Count);
        Assert.Equal(adult.Segments.Select(s => s.Shape), young.Segments.Select(s => s.Shape));
        Assert.Equal(adult.WalkSpeed, young.WalkSpeed);
        Assert.InRange(young.Size / adult.Size, deer.YoungSize - 0.01f, deer.YoungSize + 0.01f);
        float Ratio(int role, Func<CreatureSegmentInstance, float> of)
        {
            int part = adult.Parts.FindIndex(p => p.Role == role);
            int seg = adult.Parts[part].FirstSegment;
            return of(young.Segments[seg]) / young.Size / (of(adult.Segments[seg]) / adult.Size);
        }
        Assert.True(Ratio(CreaturePartDef.Head, s => s.Radius) > 1.2f);
        Assert.True(Ratio(CreaturePartDef.Ear, s => s.Radius) > 1.2f);
        Assert.True(Ratio(CreaturePartDef.Leg, s => s.Length) > 1.2f);
        Assert.True(Ratio(CreaturePartDef.Neck, s => s.Length) < 0.8f);
        var boar = Lib.Body("boar")!;
        var tusks = boar.Slots.FindIndex(s => s.Adult);
        Assert.True(tusks >= 0);
        var piglet = CreatureBody.Assemble(boar, Lib, 7, 0.3f);
        var sow = CreatureBody.Assemble(boar, Lib, 7);
        Assert.Contains(piglet.Segments.Zip(sow.Segments), p => p.First.Radius < p.Second.Radius * 0.1f);
    }

    static readonly Lazy<Sandbox> HillSandbox = new(() => Sandbox.Hills());
    static readonly Lazy<List<CreatureSpawn>> HillPlan = new(() => CreaturePlan.Build(HillSandbox.Value.W, HillSandbox.Value.Near, Lib, null));

    static (Sandbox Box, List<CreatureSpawn> Plan) Spawning(Func<ulong, Sandbox> make, Func<List<CreatureSpawn>, bool> want, float[]? pools = null)
    {
        for (ulong seed = 1; seed <= 32; seed++)
        {
            var box = make(seed);
            var plan = CreaturePlan.Build(box.W, box.Near, Lib, pools);
            if (want(plan)) return (box, plan);
        }
        throw new Xunit.Sdk.XunitException("no sandbox seed up to 32 spawned what the test needs");
    }

    static int BodyOf(string id) => Lib.Bodies.FindIndex(b => b.Id == id);

    static float[] PoolAt(Sandbox box, float x, float z, float radius) => new[] { x, z, radius, NearField.Sample(box.Near, x, z) };

    [Fact]
    public void HerdsCarryYoungLedByAnAdult()
    {
        int deerBody = BodyOf("deer");
        var plan = Spawning(s => Sandbox.Flat(seed: s), p => p.Any(c => c.Lead >= 0 && c.Body == deerBody)).Plan;
        var young = plan.Where(s => s.Lead >= 0).ToList();
        Assert.Contains(young, s => Lib.Bodies[s.Body].Id == "deer");
        Assert.DoesNotContain(young, s => Lib.Bodies[s.Body].YoungShare <= 0);
        var e = new List<string>();
        WorldChecks.YoungHaveAdults(Lib, plan, e);
        Assert.Empty(e);
        var orphan = young[0];
        var broken = plan.Where(s => s.Id != orphan.Lead).ToList();
        WorldChecks.YoungHaveAdults(Lib, broken, e);
        Assert.Contains(e, m => m.Contains("young creature " + orphan.Id + " has no adult"));
    }

    [Fact]
    public void SpringAndMudPoolsGetSparseDrinkSpots()
    {
        var box = Sandbox.Flat();
        float mid = box.Span * 0.5f;
        var pools = PoolAt(box, mid, mid, 3f).Concat(PoolAt(box, mid - 60, mid + 40, 2f)).ToArray();
        CreaturePlan.Build(box.W, box.Near, Lib, pools, out var drinks);
        var bare = CreaturePlan.Drinks(box.W, box.Near, Lib, null);
        int pooled = drinks.Count - bare.Count, count = pools.Length / CreaturePlan.PoolStride;
        Assert.Equal(0, bare.Count);
        Assert.InRange(pooled, 1, count);
        for (int k = 0; k < drinks.Count; k++)
        {
            var s = drinks.Spots[k];
            Assert.True(CreaturePlan.AtPool(box.W, box.Near, pools, s.X, s.Z, s.WaterX, s.WaterZ), "pool drink spot at " + (int)s.X + "," + (int)s.Z + " is not at a pool edge");
            Assert.InRange(s.WaterX * s.WaterX + s.WaterZ * s.WaterZ, 0.99f, 1.01f);
        }
    }

    static Sandbox Quarters(ulong seed, float cellMeters) => Sandbox.Ground((x, z) =>
    {
        float d = MathF.Sqrt((x - 360f) * (x - 360f) + (z - 360f) * (z - 360f)) / 80f;
        float land = x > 540f ? -10f : Math.Min(Sandbox.BaseM, -10f + (540f - x) / 45f * (Sandbox.BaseM + 10f));
        return land - 4f * Math.Max(0f, 1f - d * d);
    }, "temperate-forest", (x, _) => x > 540f, spanM: 720f, cellMeters: cellMeters, seed: seed);

    static (Sandbox Box, float[] Pools, float[] Discs) HardSites(float cellMeters)
    {
        var lacks = new List<string>();
        for (ulong seed = 1; seed <= 32; seed++)
        {
            var box = Quarters(seed, cellMeters);
            var w = box.W;
            var brooks = new[] { new CaveBrook { End = CaveBrook.Spring, Points = new[] { 178f, NearField.Sample(box.Near, 178f, 60f), 60f, 3f, 0f, 0f } } };
            float[] pools = CreaturePlan.Pools(null, brooks), discs = CreaturePlan.PoolDiscs(null, null, brooks);
            var plan = CreaturePlan.Build(w, box.Near, Lib, pools);
            var gated = new CreatureSites(w, Lib);
            gated.Hold(discs);
            var drinkers = plan.Where(s => s.Needs.Can(Drives.Drink)).ToList();
            var lack = new List<string>();
            if (!plan.Any(s => Enumerable.Range(0, HerdRoute.Points).Any(i => CreaturePlan.SiteAt(w, s.Route.X(i), s.Route.Z(i)) != CreaturePlan.SiteOf(s.Id)))) lack.Add("a route across a site border");
            if (!drinkers.GroupBy(s => (s.Needs.DrinkX, s.Needs.DrinkZ)).Any(g => g.Select(s => CreaturePlan.SiteOf(s.Id)).Distinct().Count() > 1)) lack.Add("two sites sharing a drink spot");
            if (!drinkers.Any(s => CreaturePlan.AtPool(w, box.Near, pools, s.Needs.DrinkX, s.Needs.DrinkZ, s.Needs.WaterX, s.Needs.WaterZ))) lack.Add("a herd drinking at the cave pool");
            if (Enumerable.Range(0, gated.Across * gated.Across).All(site => plan.Any(s => CreaturePlan.SiteOf(s.Id) == site))) lack.Add("a site without herds");
            if (plan.All(s => gated.Waits(CreaturePlan.SiteOf(s.Id)))) lack.Add("a herd in a site that needs no pool list");
            if (lack.Count == 0) return (box, pools, discs);
            lacks.Add("seed " + seed + " lacks " + string.Join(", ", lack));
        }
        throw new Xunit.Sdk.XunitException("no sandbox seed up to 32 with cells of " + cellMeters + " m holds every hard case of the site planner: " + string.Join("; ", lacks));
    }

    static List<CreatureSpawn> RowsOf(List<CreatureSpawn> plan, int site) => plan.Where(s => CreaturePlan.SiteOf(s.Id) == site).ToList();

    static void SameRows(IReadOnlyList<CreatureSpawn> want, IReadOnlyList<CreatureSpawn> got, string what)
    {
        Assert.True(want.Count == got.Count, what + ": " + got.Count + " rows, not " + want.Count);
        for (int k = 0; k < want.Count; k++) Assert.True(WorldChecks.Same(want[k], got[k]), what + ": row " + k + " differs");
    }

    static void SameSpots(DrinkSpotList want, int site, IReadOnlyList<DrinkSpot> got, string what)
    {
        Assert.True(want.Held(site) == got.Count, what + ": " + got.Count + " drink spots, not " + want.Held(site));
        for (int k = 0; k < got.Count; k++) Assert.True(WorldChecks.Same(want.Spot(site, k), got[k]), what + ": drink spot " + k + " differs");
    }

    static void SameHeld(CreatureHeld want, CreatureHeld got, string what)
    {
        Assert.True(want.Sites.SequenceEqual(got.Sites), what + ": other sites are held");
        Assert.True(want.State.SequenceEqual(got.State), what + ": site states differ");
        Assert.True(want.RowStart.SequenceEqual(got.RowStart) && want.DrinkStart.SequenceEqual(got.DrinkStart), what + ": site filing differs");
        Assert.True(want.Wet.SequenceEqual(got.Wet), what + ": wet cells differ");
        SameRows(want.Rows, got.Rows, what);
        Assert.True(want.Drinks.Length == got.Drinks.Length, what + ": " + got.Drinks.Length + " drink spots, not " + want.Drinks.Length);
        for (int k = 0; k < want.Drinks.Length; k++) Assert.True(WorldChecks.Same(want.Drinks[k], got.Drinks[k]), what + ": drink spot " + k + " differs");
    }

    static void HeldMatches(GeneratedWorld w, CreatureHeld held, List<CreatureSpawn> plan, DrinkSpotList drinks, ICollection<int> inner, byte state, string what)
    {
        int n = w.Config.Size, count = held.Across * held.Across;
        float cm = w.Config.CellMeters;
        var none = new List<CreatureSpawn>();
        for (int slot = 0; slot < held.Count; slot++)
        {
            int site = held.Sites[slot];
            bool wanted = inner.Contains(site);
            Assert.True(slot == 0 || held.Sites[slot - 1] < site, what + ": held sites are not in rising order");
            Assert.True(held.State[slot] == (wanted ? state : HeldSites.Ring), what + ": site " + site + " has state " + held.State[slot]);
            SameRows(wanted && state == HeldSites.Planned ? RowsOf(plan, site) : none, new ArraySegment<CreatureSpawn>(held.Rows, held.RowStart[slot], held.RowStart[slot + 1] - held.RowStart[slot]), what + ", site " + site);
            SameSpots(drinks, site, new ArraySegment<DrinkSpot>(held.Drinks, held.DrinkStart[slot], held.DrinkStart[slot + 1] - held.DrinkStart[slot]), what + ", site " + site);
        }
        for (int cell = 0; cell < n * n; cell++)
        {
            bool known = Array.BinarySearch(held.Sites, cell / n / held.Span * held.Across + cell % n / held.Span) >= 0;
            Assert.True(held.WetCell(cell) == (!known || CreaturePlan.Wet(w, cell)), what + ": cell " + cell + (known ? " is not as wet as the world's" : " outside the held sites is open ground"));
        }
        for (int site = 0; site < count; site++) Assert.True(Array.BinarySearch(held.Sites, site) >= 0 || held.Held(site) == 0, what + ": site " + site + " is not held but has drink spots");
        foreach (var s in held.Rows)
        {
            bool found = DrinkSpotList.Nearest(ref held, ref held, n, cm, s.Route.X0, s.Route.Z0, Footing.Grade(Lib.Bodies[s.Body].MaxSlope), CreaturePlan.DrinkReach(cm), out var spot);
            Assert.True(found == s.Needs.Can(Drives.Drink) && (!found || spot.X == s.Needs.DrinkX && spot.Z == s.Needs.DrinkZ), what + ": creature " + s.Id + " finds another drink spot in the held sites than in its plan");
        }
    }

    static void SitesPlanAloneInAnyOrder(float cellMeters)
    {
        var (box, pools, discs) = HardSites(cellMeters);
        var w = box.W;
        var cells = box.Near;
        var plan = CreaturePlan.Build(w, cells, Lib, pools, out var drinks);
        int across = CreaturePlan.SitesAcross(w.Config.Size, w.Config.CellMeters), count = across * across;

        SameRows(plan, CreaturePlan.Build(w, cells, Lib, pools, out var again), "built again");
        Assert.Equal(drinks.Start, again.Start);
        Assert.Equal(count + 1, drinks.Start.Length);
        Assert.Equal(0, drinks.Start[0]);
        Assert.Equal(drinks.Count, drinks.Start[count]);
        var serial = new List<CreatureSpawn>();
        for (int site = 0; site < count; site++)
        {
            SameSpots(again, site, new ArraySegment<DrinkSpot>(drinks.Spots, drinks.Start[site], drinks.Held(site)), "built again, site " + site);
            for (int k = 0; k < drinks.Held(site); k++) Assert.True(CreaturePlan.SiteAt(w, drinks.Spot(site, k).X, drinks.Spot(site, k).Z) == site, "drink spot " + k + " of site " + site + " lies in another site");
            CreaturePlan.Site(w, cells, Lib, CreaturePlan.Root(w), site, ref drinks, serial);
        }
        SameRows(plan, serial, "sites one after another on one thread");

        var alone = new CreatureSites(w, Lib);
        alone.Pools(cells, pools);
        foreach (int site in Enumerable.Range(0, count).OrderBy(s => Rng.Mix((ulong)s + w.Config.Seed)))
        {
            var rows = new List<CreatureSpawn>();
            var spots = new List<DrinkSpot>();
            alone.Plan(cells, site, rows);
            alone.Spots(cells, site, spots);
            SameRows(RowsOf(plan, site), rows, "site " + site + " planned alone");
            SameSpots(drinks, site, spots, "site " + site + " read alone");
        }

        var bare = CreaturePlan.Build(w, cells, Lib, null, out var banks);
        var gated = new CreatureSites(w, Lib);
        Assert.True(gated.Waits(0));
        gated.Hold(discs);
        var free = new List<int>();
        int changed = 0;
        for (int site = 0; site < count; site++)
        {
            var with = RowsOf(plan, site);
            var without = RowsOf(bare, site);
            bool same = with.Count == without.Count && with.Zip(without).All(p => WorldChecks.Same(p.First, p.Second));
            if (!same) changed++;
            var rows = new List<CreatureSpawn>();
            if (gated.Waits(site))
            {
                Assert.Throws<InvalidOperationException>(() => gated.Plan(cells, site, rows));
                continue;
            }
            Assert.True(same, "site " + site + " does not wait for the pool list that changes its plan");
            gated.Plan(cells, site, rows);
            SameRows(with, rows, "site " + site + " planned before the pool list");
            if (rows.Count > 0) free.Add(site);
        }
        Assert.True(changed > 0, "the pool list changes no site");
        gated.Pools(cells, pools);
        Assert.Equal(0, gated.Strays);
        for (int site = 0; site < count; site++)
        {
            var rows = new List<CreatureSpawn>();
            Assert.False(gated.Waits(site));
            gated.Plan(cells, site, rows);
            SameRows(RowsOf(plan, site), rows, "site " + site + " planned after the pool list");
        }

        float[] elsewhere = { 630f, 630f, 1f };
        var off = new CreatureSites(w, Lib);
        off.Hold(elsewhere);
        off.Pools(cells, pools);
        Assert.Equal(1, off.Strays);
        Assert.Equal("1 pool drink spots lie outside the sites their pools hold", Assert.Single(WorldChecks.Creatures(w, Lib, box.Detail, pools, null, elsewhere)));
        Assert.Empty(WorldChecks.Creatures(w, Lib, box.Detail, pools, null, discs));

        CreatureSites Ready(bool pooled)
        {
            var sites = new CreatureSites(w, Lib);
            sites.Hold(discs);
            if (pooled) sites.Pools(cells, pools);
            return sites;
        }
        CreatureHeld Run(CreatureNear near, float[] players, float pad)
        {
            near.Want(players, pad);
            while (near.Next(cells)) { }
            Assert.Equal(0, near.Left);
            return near.Take(cells);
        }
        var lone = plan.First(s => CreaturePlan.SiteOf(s.Id) == free[0]);
        float[] edge = { lone.X, lone.Z }, middle = { 270f, 270f };
        var nine = Enumerable.Range(0, count).Where(site => site % across < 3 && site / across < 3).ToList();
        var whole = new CreatureNear(w, Ready(true));
        var small = Run(whole, edge, 0f);
        HeldMatches(w, small, plan, drinks, new[] { free[0] }, HeldSites.Planned, "one site");
        Assert.InRange(small.Count, 9, count - across);
        var wide = Run(whole, middle, 200f);
        HeldMatches(w, wide, plan, drinks, nine, HeldSites.Planned, "nine sites");
        Assert.Equal(count, wide.Count);
        SameHeld(small, Run(whole, edge, 0f), "one site after nine");

        var late = Ready(false);
        var cut = new CreatureNear(w, late);
        cut.Want(middle, 200f);
        for (int k = 0; k < 5; k++) Assert.True(cut.Next(cells));
        SameHeld(small, Run(cut, edge, 0f), "one site before the pool list, after a cut run");
        HeldMatches(w, Run(cut, middle, 200f), bare, banks, nine, HeldSites.Waits, "nine sites before the pool list");
        late.Pools(cells, pools);
        SameHeld(wide, Run(cut, middle, 200f), "nine sites once the pool list arrives");

        var pieces = new CreatureNear(w, Ready(true));
        CreatureHeld last;
        for (int guard = 0; !pieces.Piece(cells, middle, 200f, out last); guard++) Assert.True(guard < 1000, "pieces never finish");
        SameHeld(wide, last, "nine sites in pieces");

        static int[] Sample(int size, ulong seed) => WorldChecks.CreatureSample(new GeneratedWorld { Config = new WorldConfig { Seed = seed, Size = size, CellMeters = WorldConfig.MapMeters / size } });
        Assert.Equal(count, WorldChecks.CreatureSample(w).Length);
        foreach (var (size, sites) in new[] { (2048, 16384), (1024, 16384), (512, 4096), (256, 1024) }) Assert.Equal(sites, Sample(size, 3).Length);
        var share = Sample(256, 3);
        Assert.Equal(share, Sample(256, 3));
        Assert.NotEqual(share, Sample(256, 4));
        Assert.True(share.Zip(share.Skip(1)).All(p => p.First < p.Second), "sampled sites repeat or are out of order");
    }

    [Fact]
    public void SpawnPlanPassesWorldChecks()
    {
        var box = HillSandbox.Value;
        float mid = box.Span * 0.5f;
        var pools = PoolAt(box, mid, mid, 3f);
        Assert.Empty(WorldChecks.Creatures(box.W, Lib, box.Detail, pools));
        var plan = CreaturePlan.Build(box.W, box.Near, Lib, pools);
        Assert.NotEmpty(plan);
        var deer = Lib.Body("deer")!;
        foreach (var s in plan) Assert.Equal(CreatureBody.Assemble(Lib.Bodies[s.Body], Lib, s.BodySeed).WalkSpeed, s.WalkSpeed);
        Assert.True(CreaturePlan.DespawnReach(deer) > CreaturePlan.SpawnReach(deer));
        Assert.InRange(CreaturePlan.SpawnReach(deer), 150f, 400f);
        foreach (float cellMeters in new[] { Sandbox.CellMeters, Sandbox.CellMeters / 2, Sandbox.CellMeters * 4 }) SitesPlanAloneInAnyOrder(cellMeters);
    }

    [Fact]
    public void HerdsFindWaterGrassAndBeds()
    {
        int deerBody = BodyOf("deer");
        var plan = Spawning(s => Sandbox.Pond(seed: s), p => p.Any(c => c.Body == deerBody)).Plan;
        var herds = plan.GroupBy(s => CreaturePlan.HerdOf(s.Id)).Select(g => g.First()).ToList();
        Assert.All(herds, h => Assert.True(h.Needs.Can(Drives.Drink), Lib.Bodies[h.Body].Id + " beside a pond finds no water"));
        Assert.All(herds, h => Assert.True(h.Needs.Can(Drives.Bed), Lib.Bodies[h.Body].Id + " on flat ground finds no bed"));
        Assert.Contains(herds, h => h.Needs.Can(Drives.Graze));
        var dry = Spawning(s => Sandbox.Flat(seed: s), p => p.Any(c => c.Body == deerBody)).Plan;
        Assert.DoesNotContain(dry, h => h.Needs.Can(Drives.Drink));
    }

    [Theory]
    [InlineData("deer")]
    [InlineData("hare")]
    [InlineData("boar")]
    [InlineData("wolf")]
    [InlineData("fox")]
    [InlineData("ibex")]
    [InlineData("gazelle")]
    [InlineData("trundler")]
    [InlineData("highneck")]
    [InlineData("jackalope")]
    public void DrivesRiseSateAndChooseByPriority(string id)
    {
        var drives = Lib.Body(id)!.Drives;
        var all = new HerdNeeds { Has = HerdNeeds.HasGraze | HerdNeeds.HasDrink | HerdNeeds.HasBed };
        var levels = new DriveLevels();
        Assert.Equal(Drives.None, Drives.Choose(levels, drives, all, Drives.None));
        levels.Hunger = 1; levels.Thirst = 1; levels.Rest = 1;
        Assert.Equal(Drives.Drink, Drives.Choose(levels, drives, all, Drives.None));
        Assert.Equal(Drives.Graze, Drives.Choose(levels, drives, new HerdNeeds { Has = HerdNeeds.HasGraze | HerdNeeds.HasBed }, Drives.None));
        Assert.Equal(Drives.Bed, Drives.Choose(levels, drives, all, Drives.Bed));
        Drives.Advance(ref levels, drives, Drives.Drink, drives.Thirst.Sate * 2);
        Assert.Equal(0f, levels.Thirst);
        Assert.Equal(1f, levels.Hunger);
        Assert.Equal(Drives.Graze, Drives.Choose(levels, drives, all, Drives.None));
        levels.Thirst = 0;
        Assert.Equal(Drives.Graze, Drives.Choose(levels, drives, all, Drives.Drink));
        for (double t = 0; t < 20000; t += 37)
        {
            float v = Drives.At(drives.Hunger, t, 0.3f, out bool acting);
            Assert.InRange(v, Drives.Done - 1e-3f, drives.Hunger.Threshold + 1e-3f);
            Drives.Wake(drives, all, t, 0x1234_5678_9ABC_DEF0UL, 0xA5A5A5A5u, out var w);
            for (int i = 0; i < Drives.Count; i++) Assert.InRange(w[i], 0f, 1f);
        }
        float a = Drives.At(drives.Thirst, 1000, 0.5f, out _), b = Drives.At(drives.Thirst, 1001, 0.5f, out _);
        Assert.True(Math.Abs(b - a) <= Math.Max(drives.Thirst.Rise, drives.Thirst.Drop) * 1.01f);
    }

    [Theory]
    [InlineData("deer")]
    [InlineData("hare")]
    [InlineData("boar")]
    public void EachSpeciesLivesInItsBiomesBelowItsMaxSlope(string id)
    {
        int body = BodyOf(id);
        var (box, plan) = Spawning(s => Sandbox.Hills(seed: s), p => p.Any(c => c.Body == body));
        var cells = box.Near;
        var def = Lib.Bodies[body];
        var mine = plan.Where(s => s.Body == body).ToList();
        float cm = box.W.Config.CellMeters, grade = Footing.Grade(def.MaxSlope);
        foreach (var s in mine)
        {
            Assert.False(Footing.SteepAt(cells, s.X, s.Z, grade), id + " " + s.Id + " wakes on a slope");
            Assert.True(CreaturePlan.Habitable(box.W, cells, def, (int)(s.Route.X0 / cm), (int)(s.Route.Z0 / cm)), id + " " + s.Id + " home");
        }
        var herds = mine.GroupBy(s => CreaturePlan.HerdOf(s.Id)).Select(h => h.Count()).ToList();
        Assert.All(herds, c => Assert.InRange(c, def.HerdMin, def.HerdMax));
        for (ulong seed = 1; seed <= 8; seed++)
        {
            var desert = Sandbox.Flat("cold-desert", seed: seed);
            Assert.DoesNotContain(CreaturePlan.Build(desert.W, desert.Near, Lib, null), s => s.Body == body);
        }
        Assert.Empty(CreatureLibrary.Validate(Lib, BiomeIds));
    }

    static readonly string[] SharedPartSpecies = { "wolf", "fox", "ibex", "gazelle", "trundler", "highneck", "jackalope", "pheasant", "flying-squirrel" };

    [Fact]
    public void SharedPartSpeciesBuildAndVaryInsideTheirRanges()
    {
        Assert.Empty(CreatureLibrary.Validate(Lib, BiomeIds));
        foreach (var id in SharedPartSpecies)
        {
            var def = Lib.Body(id)!;
            float minSize = float.MaxValue, maxSize = 0, minG = float.MaxValue, maxG = 0;
            for (ulong seed = 1; seed <= 64; seed++)
            {
                var body = CreatureBody.Assemble(def, Lib, seed);
                Assert.NotEmpty(body.Segments);
                Assert.NotEmpty(body.Parts);
                Assert.InRange(body.Size, def.SizeMin, def.SizeMax);
                Assert.InRange(body.FrontRadius / (def.Radius * body.Size), 1 - def.Jitter - 1e-4f, 1 + def.Jitter + 1e-4f);
                Assert.InRange(body.WalkSpeed / def.WalkSpeed, 1 - def.Jitter - 1e-4f, 1 + def.Jitter + 1e-4f);
                float g = body.Base[1] / (((def.Base >> 8) & 255) / 255f);
                Assert.InRange(g, 1 - def.CoatShade - 1e-3f, 1 + def.CoatShade + 1e-3f);
                minSize = Math.Min(minSize, body.Size); maxSize = Math.Max(maxSize, body.Size);
                minG = Math.Min(minG, g); maxG = Math.Max(maxG, g);
            }
            Assert.True(maxSize - minSize > (def.SizeMax - def.SizeMin) * 0.5f, id + " size spread");
            Assert.True(maxG - minG > def.CoatShade, id + " coat spread");
        }
    }

    [Fact]
    public void FenWaderIsABipedWithTaperedCurlingTentacles()
    {
        Assert.Equal(2, CreatureBody.Assemble(Lib.Body("biped")!, Lib, 5).Parts.Count(p => p.Role == CreaturePartDef.Leg));
        var def = Lib.Body("fenwader")!;
        Assert.Contains("wetland", def.Biomes);
        var body = CreatureBody.Assemble(def, Lib, 5);
        var shapes = CreatureBody.Shapes(def, Lib);
        Assert.Equal(2, body.Parts.Count(p => p.Role == CreaturePartDef.Leg));
        var arms = body.Parts.Where(p => p.Role == CreaturePartDef.Tentacle && p.SegmentCount == 6).ToList();
        Assert.Equal(2, arms.Count);
        foreach (var arm in arms)
        {
            Assert.True(arm.CurlSwing > 0 && arm.CurlBias != 0);
            for (int j = 1; j < arm.SegmentCount; j++)
                Assert.True(shapes[body.Segments[arm.FirstSegment + j].Shape].RadiusStart < shapes[body.Segments[arm.FirstSegment + j - 1].Shape].RadiusStart);
        }
    }

    [Fact]
    public void WingPartFoldsAtRestSpreadsWhenAlertAndFlapsOnTheRun()
    {
        var shapes = new Dictionary<string, List<CreatureShape>>();
        foreach (var (id, covering) in new[] { ("pheasant", CreaturePartDef.Feather), ("flying-squirrel", CreaturePartDef.Membrane) })
        {
            var def = Lib.Body(id)!;
            var body = CreatureBody.Assemble(def, Lib, 3);
            var wings = body.Parts.Where(p => p.Role == CreaturePartDef.Wing).ToList();
            Assert.Equal(2, wings.Count);
            Assert.All(wings, w => Assert.True(w.CurlRun > 0, id + " flaps"));
            var part = Lib.Parts.First(p => p.Role == CreaturePartDef.Wing && def.Slots.Any(s => s.Part == p.Id));
            Assert.InRange(part.Segments.Count, 2, CreaturePartDef.WingMax);
            foreach (var seg in part.Segments)
            {
                Assert.NotEqual(seg.Idle, seg.RunReach);
                Assert.NotEqual(seg.Idle, seg.Alert);
                Assert.Equal(seg.Reach, seg.Idle);
            }
            var tip = part.Segments[^1];
            float taper = tip.RadiusEnd / part.Segments[0].RadiusStart;
            if (covering == CreaturePartDef.Feather) Assert.True(taper < 0.5f && tip.Tip > 0, id + " primaries taper to a point");
            else Assert.True(taper > 0.75f && tip.Tip == 0, id + " membrane stays broad");
        }
        var bad = new CreaturePartDef { Id = "stub-wing", Role = CreaturePartDef.Wing };
        bad.AddWing(1, 0.2f, 0.1f, 0.05f, CreaturePartDef.Feather, 0.2f, 0, 1, 0, 0.5f);
        var lib = ContentLoader.LoadCreatures(Root, BiomeIds);
        lib.Parts.Add(bad);
        Assert.Contains(CreatureLibrary.Validate(lib, BiomeIds), e => e.StartsWith("stub-wing", StringComparison.Ordinal));
    }

    [Fact]
    public void SharedPartSpeciesSpawnInTheirBiomesOnSomeSeed()
    {
        var missing = new HashSet<string>(SharedPartSpecies) { "fenwader" };
        foreach (var mini in new[] { Mini.Main, Mini.Dry, Mini.Cold, Mini.Vents })
        {
            var (w, detail, _, _) = mini.At(1);
            foreach (var s in CreaturePlan.Build(w, detail.Cells, Lib, null))
            {
                var def = Lib.Bodies[s.Body];
                if (!missing.Contains(def.Id)) continue;
                float cm = w.Config.CellMeters;
                Assert.Contains(w.BiomeIds[w.Biome[(int)(s.Route.Z0 / cm) * w.Config.Size + (int)(s.Route.X0 / cm)]], def.Biomes);
                missing.Remove(def.Id);
            }
            if (missing.Count == 0) return;
        }
        Assert.Fail("never spawned: " + string.Join(", ", missing));
    }

    [Fact]
    public void HareDartsAndFleesEarlyBoarStandsLonger()
    {
        var deer = CreaturePlan.Wary(Lib.Body("deer")!);
        var hare = CreaturePlan.Wary(Lib.Body("hare")!);
        var boar = CreaturePlan.Wary(Lib.Body("boar")!);
        Assert.True(hare.Flee > deer.Flee && boar.Flee < deer.Flee);
        Assert.True(hare.Dart > 0 && deer.Dart == 0 && boar.Dart == 0);
        Assert.True(Lib.Body("hare")!.RunSpeed > Lib.Body("deer")!.RunSpeed);
        Assert.True(Lib.Body("boar")!.HerdMax > Lib.Body("deer")!.HerdMax && Lib.Body("hare")!.HerdMax <= 2);
        foreach (var b in Lib.Bodies.Where(b => b.HerdChance > 0)) Assert.True(CreatureBody.Assemble(b, Lib, 3).Segments.Count <= CreatureBody.Assemble(Lib.Body("deer")!, Lib, 3).Segments.Count + 6, b.Id);
    }

    [Fact]
    public void HerdsWakeAndGrazeBelowTheirMaxSlope()
    {
        var box = HillSandbox.Value;
        var cells = box.Near;
        var strict = ContentLoader.LoadCreatures(Root, BiomeIds);
        var deer = strict.Body("deer")!;
        deer.MaxSlope = 8;
        var loose = HillPlan.Value;
        var tight = CreaturePlan.Build(box.W, cells, strict, null);
        int deerIndex = strict.Bodies.IndexOf(deer);
        Assert.Contains(loose, s => s.Body == deerIndex);
        Assert.True(tight.Count < loose.Count, tight.Count + " herd members at 8 degrees, " + loose.Count + " at the content limit");
        float grade = Footing.Grade(deer.MaxSlope), cm = box.W.Config.CellMeters;
        foreach (var s in tight.Where(s => s.Body == deerIndex))
        {
            Assert.False(Footing.SteepAt(cells, s.X, s.Z, grade), "creature " + s.Id + " wakes on a slope");
            for (int i = 0; i < HerdRoute.Points; i++)
                Assert.True(CreaturePlan.Habitable(box.W, cells, deer, (int)(s.Route.X(i) / cm), (int)(s.Route.Z(i) / cm)), "creature " + s.Id + " route point " + i);
        }
        var steep = Sandbox.Slope(20);
        Assert.DoesNotContain(CreaturePlan.Build(steep.W, steep.Near, strict, null), s => s.Body == deerIndex);
        Assert.Equal(1f, Footing.Grade(45), 4);
    }

    [Fact]
    public void SpawnPlanVariesBySeed()
    {
        var other = Sandbox.Hills(seed: 2);
        var a = HillPlan.Value;
        var b = CreaturePlan.Build(other.W, other.Near, Lib, null);
        Assert.False(a.Count == b.Count && a.Zip(b).All(p => p.First.X == p.Second.X && p.First.BodySeed == p.Second.BodySeed));
    }

    [Fact]
    public void HerdsShareOneSeedFromTheirOwnStream()
    {
        var (box, plan) = Spawning(s => Sandbox.Flat(seed: s), p => p.GroupBy(c => CreaturePlan.HerdOf(c.Id)).Count(h => h.Count() > 1) > 1);
        var herds = plan.GroupBy(s => CreaturePlan.HerdOf(s.Id)).ToList();
        foreach (var h in herds) Assert.Single(h.Select(s => s.HerdSeed).Distinct());
        Assert.Equal(herds.Count, herds.Select(h => h.First().HerdSeed).Distinct().Count());
        ulong root = CreaturePlan.Root(box.W);
        Assert.All(herds, h => Assert.Equal(CreaturePlan.HerdSeed(root, h.Key), h.First().HerdSeed));
    }

    [Fact]
    public void WaryRadiiComeFromReachPixels()
    {
        var deer = Lib.Body("deer")!;
        var w = CreaturePlan.Wary(deer);
        Assert.True(w.Flee < w.Alert && w.Alert < w.Calm && w.Calm < CreaturePlan.SpawnReach(deer));
        Assert.Equal(Detail.SimulationReach(deer.Length, deer.AlertPixels), w.Alert);
        Assert.InRange(w.Alert, 30f, 60f);
        Assert.True(w.RunRatio > 3);
        var leg = CreatureBody.Assemble(deer, Lib, 7).Parts.Where(p => p.Role == CreaturePartDef.Leg).ToList();
        Assert.Equal(0.1f, Math.Abs(leg[0].RunPhase - leg[1].RunPhase), 5);
    }

    [Fact]
    public void HerdNoticesFreezesBoltsAndSettles()
    {
        var w = CreaturePlan.Wary(Lib.Body("deer")!);
        var mind = HerdMind.Start(CreaturePlan.HerdSeed(1, 2));
        var twin = mind;
        const float dt = 0.05f;
        float player = -90, herd = 0;
        var seen = new List<HerdMode>();
        bool rehomed = false;
        for (int i = 0; i < 2400 && !rehomed; i++)
        {
            if (mind.Mode != HerdMode.Flee) player += 4 * dt;
            if (mind.Mode == HerdMode.Flee) herd += 6.5f * dt * (float)Math.Cos(mind.Heading - Math.PI / 2);
            float threat = herd - player;
            rehomed = mind.Step(w, threat, threat, 0, dt);
            twin.Step(w, threat, threat, 0, dt);
            if (seen.Count == 0 || seen[^1] != mind.Mode) seen.Add(mind.Mode);
            if (mind.Mode == HerdMode.Alert && seen.Count == 2) Assert.InRange(threat, w.Flee, w.Alert);
        }
        Assert.True(rehomed);
        Assert.Equal(new[] { HerdMode.Calm, HerdMode.Alert, HerdMode.Flee, HerdMode.Alert }, seen);
        Assert.InRange(mind.Heading, Math.PI / 2 - HerdMind.Spread, Math.PI / 2 + HerdMind.Spread);
        Assert.Equal(mind.Heading, twin.Heading);
        Assert.True(herd - player > w.Calm);
        for (int i = 0; i < 200; i++) mind.Step(w, w.Calm * 2, 1, 0, dt);
        Assert.Equal(HerdMode.Calm, mind.Mode);
    }
    struct Shore : IHerdGround
    {
        public bool Blocked(float x, float z) => z > 30 || x < -200 || x > 200;
        public bool Crosses(float x0, float z0, float x1, float z1) => Blocked(x0, z0) || Blocked(x1, z1);
    }

    [Fact]
    public void FleeingHerdTurnsAlongTheShore()
    {
        var w = CreaturePlan.Wary(Lib.Body("deer")!);
        var ground = new Shore();
        const float dt = 0.05f;
        float x = 0, z = 0, maxZ = 0, run = 0;
        var mind = HerdMind.Start(CreaturePlan.HerdSeed(1, 3));
        for (int i = 0; i < 1200; i++)
        {
            float ax = x, az = z + w.Flee * 0.5f;
            mind.Step(w, (float)Math.Sqrt(ax * ax + az * az), ax, az, x, z, ref ground, dt);
            if (mind.Mode != HerdMode.Flee) continue;
            x += (float)Math.Sin(mind.Heading) * 6.5f * dt;
            z += (float)Math.Cos(mind.Heading) * 6.5f * dt;
            run += 6.5f * dt;
            maxZ = Math.Max(maxZ, z);
            Assert.False(ground.Blocked(x, z));
        }
        Assert.True(run > 40);
        Assert.True(maxZ > 5);
        Assert.True(Math.Abs(x) > 20);
    }

    [Fact]
    public void DeerFleesAStalkingWolfOnFlatGround()
    {
        int deerBody = BodyOf("deer");
        var (box, plan) = Spawning(s => Sandbox.Flat(seed: s), p => p.Any(c => c.Body == deerBody));
        var deer = plan.First(s => s.Body == deerBody && s.Lead < 0);
        var def = Lib.Bodies[deerBody];
        var wary = CreaturePlan.Wary(def);
        var ground = CreaturePlan.Ground(box.W);
        var mind = HerdMind.Start(deer.HerdSeed);
        float mid = box.Span * 0.5f, x = deer.X, z = deer.Z, ox = x - mid, oz = z - mid, olen = (float)Math.Sqrt(ox * ox + oz * oz);
        if (olen < 1) { ox = 1; oz = 0; olen = 1; }
        float start = Math.Min(wary.Flee * 1.2f, wary.Alert * 0.9f), wx = x + ox / olen * start, wz = z + oz / olen * start;
        float stalk = Lib.Body("wolf")!.WalkSpeed;
        const float dt = 0.05f;
        const int ticks = 400;
        int fled = -1;
        for (int i = 0; i < ticks; i++)
        {
            float dx = x - wx, dz = z - wz, d = (float)Math.Sqrt(dx * dx + dz * dz);
            wx += dx / d * stalk * dt; wz += dz / d * stalk * dt;
            mind.Step(wary, d, dx, dz, x, z, ref ground, dt);
            if (mind.Mode != HerdMode.Flee) continue;
            if (fled < 0) fled = i;
            x += (float)Math.Sin(mind.Heading) * def.RunSpeed * dt;
            z += (float)Math.Cos(mind.Heading) * def.RunSpeed * dt;
            Assert.False(ground.Blocked(x, z), "deer ran off the sandbox at tick " + i);
        }
        Assert.InRange(fled, 0, ticks / 2);
        float ex = x - wx, ez = z - wz;
        Assert.True(ex * ex + ez * ez > start * start, "deer ends " + Math.Sqrt(ex * ex + ez * ez) + " m from the wolf, started " + start);
        Assert.True((x - deer.X) * -ox + (z - deer.Z) * -oz > 0, "deer did not move away from the wolf");
    }

    [Fact]
    public void ClearHeadingsNeverCutAWetCorner()
    {
        const int n = 16;
        const float cm = 11.25f, look = 26f;
        var ground = new WaterGround { Wet = new byte[n * n], Size = n, CellMeters = cm };
        for (int z = 8; z < n; z++)
            for (int x = 8; x < n; x++) ground.Wet[z * n + x] = 1;
        float hx = 7.9f * cm, hz = 8.2f * cm;
        for (int k = 0; k < 720; k++)
        {
            float h = k * (float)Math.PI / 360f;
            int clear = HerdMind.ClearRun(h, hx, hz, look, ref ground);
            float reach = clear * look / HerdMind.Probes;
            for (float d = 0.05f; d <= reach; d += 0.05f)
                Assert.False(ground.Blocked(hx + (float)Math.Sin(h) * d, hz + (float)Math.Cos(h) * d), "heading " + h + " clear " + clear + " but wet at " + d + " m");
        }
    }
}
