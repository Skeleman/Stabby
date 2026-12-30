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

    [Fact]
    public void EveryLandmarkMeetsTheSharedBoundaryRules()
    {
        var rowed = new HashSet<int>();
        var materials = ContentLoader.LoadMaterials(Root);
        Assert.True(materials.Liquid("peat") > 0 && materials.Liquid("quicksand") > 0);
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
            if (def.Placement.Liquid != null) Assert.True(materials.Liquid(def.Placement.Liquid) >= 0, def.Id + " names an unknown liquid");
            if (kind == 0) continue;
            int shape = Landmarks.All[kind].Shape, part = def.Parts.FindIndex(p => p.Shape == shape);
            Assert.True(part >= 0, $"{def.Id} lacks its landmark shape {Landmarks.All[kind].Name}");
            rowed.Add(kind);
            for (int v = 0; v < def.Variants; v++)
            {
                var l = Structures.Layout(shape, ObjectMeshes.Key(def.Id, part, v));
                if (shape == ObjectPart.BurntCamp) Assert.Empty(l.Lights);
                if (shape != ObjectPart.PetrifiedForest) continue;
                Assert.InRange(l.Pieces.Count(p => p.R == 6 && p.Sx > 0.68f * Structures.PetrifiedU), 6, 24);
                Assert.InRange(l.Pieces.Count(p => p.R == 7), 2, 3);
            }
        }
        for (int k = 1; k < Landmarks.All.Length; k++)
            if (Landmarks.All[k].Shape >= 0) Assert.True(rowed.Contains(k), $"landmark {Landmarks.All[k].Name} has no object");
    }

    [Fact]
    public void FeaturePassDiscoveriesStayValidOnTheFinalEdits()
    {
        MergedChecks.Step("FeaturePassDiscoveriesStayValidOnTheFinalEdits", FeaturePassSitesStayValid);
        MergedChecks.Step("BuiltSitesMatchBetweenTheFeaturePassAndTheFinalField", BuiltSitesMatchBetweenTheFeaturePassAndTheFinalField);
    }

    static bool Has(TestWorlds.Placed p, string id) => p.Sites.Any(s => Objects.Objects[s.Def].Id == id);

    void FeaturePassSitesStayValid()
    {
        var places = Mini.Each(Mini.Isle, Mini.Vents, Mini.Main, Mini.Dry, Mini.DryHills).ToList();
        foreach (var o in Objects.Objects)
            if (o.Placement.Discovery > 0 && !places.Exists(p => Has(p.Place, o.Id))) places.Add(Mini.Any("a " + o.Id, p => Has(p, o.Id), Mini.Isle, Mini.Vents, Mini.Main, Mini.Dry, Mini.DryHills, Mini.Basin));
        var faults = new List<string>[places.Count];
        int den = Objects.Objects.FindIndex(o => o.Id == "wolf-den");
        Parallel.For(0, places.Count, k =>
        {
            var p = places[k].Place;
            var boulders = p.Edits.Where(e => e.Shape == FeatureEdit.Boulder).ToArray();
            faults[k] = WorldChecks.Discoveries(p.W, p.Field);
            foreach (var o in p.Sites)
            {
                float r = p.Field.Footprint(o.Def) * o.Size;
                if (boulders.Any(e => !(o.Def == den && p.Field.LeansOn(o, e)) && e.MaxX >= o.X - r && e.MinX <= o.X + r && e.MaxZ >= o.Z - r && e.MinZ <= o.Z + r)) faults[k].Add($"{Objects.Objects[o.Def].Id} at {o.X:0},{o.Z:0} sits under a boulder");
            }
        });
        for (int k = 0; k < places.Count; k++) Assert.True(faults[k].Count == 0, $"{places[k].Name}: {string.Join("; ", faults[k])}");
        foreach (var kind in places.SelectMany(p => p.Place.Sites.Select(s => (p.Place.Field, Site: s))).GroupBy(t => t.Site.Def))
        {
            string id = Objects.Objects[kind.Key].Id;
            var (field, first) = kind.First();
            output.WriteLine($"{kind.Count()} of {id}");
            Assert.Contains(field.ChunkOf((int)(first.X / field.ChunkMeters), (int)(first.Z / field.ChunkMeters), kind.Key), o => o.X == first.X && o.Z == first.Z);
            foreach (var (f, s) in kind) HoldsItsShape(id, f, s);
        }
        var main = Mini.Main.At(1).Field;
        Assert.True(main.BogPools().Length > 0, "no bog pools on the mainland");
        Assert.True(main.LiquidPools().Count(q => q.Kind != ObjectField.CenotePool && WorldChecks.ShoreSpread(q, out float mean) >= 0 && mean >= WorldChecks.ShoreMinRadiusM) >= WorldChecks.ShoreMinPools, "too few pools on the mainland to judge their shores");
        Assert.Contains(places, p => p.Place.Field.OasisPools().Length > 0);
        Assert.Contains(places, p => p.Place.Field.QuicksandPools().Length > 0);
        var hot = Mini.Hotspot.Find("mud-pot");
        Assert.Contains(hot.Field.LiquidPools(), k => k.Kind >= 0);
        Assert.Empty(WorldChecks.Sites(hot.W, hot.Edits, hot.Sites));
    }

    static void HoldsItsShape(string id, ObjectField field, ObjectInstance s)
    {
        float Most(int shape, Func<ObjectColumn, float> of) => Structures.Layout(shape, ObjectMeshes.Key(id, 0, s.Variant)).Columns.Max(of) * s.Size;
        var at = new List<float>();
        if (id == "great-mushroom")
        {
            Assert.InRange(Most(ObjectPart.GreatMushroom, k => 2 * k.R), 12f, 18f);
            Assert.True(Most(ObjectPart.GreatMushroom, k => k.Top) >= 10f);
        }
        else if (id == "lodestone") Assert.InRange(Most(ObjectPart.Lodestone, k => k.Top), 2.5f, 6f);
        else if (id == "fumarole-field")
        {
            field.FumaroleVentsAt(s, at);
            Assert.True(at.Count >= 4 * Structures.FumaroleVentStride);
        }
        else if (id is "hot-spring" or "geyser" or "mud-pot")
        {
            field.SpringPoolsAt(s, at);
            var (least, most) = id == "hot-spring" ? (3, 4) : id == "geyser" ? (1, 1) : (1, 3);
            Assert.InRange(at.Count / ObjectField.SpringStride, least, most);
            if (id == "geyser") Assert.True(at[5] > at[4]);
            if (id == "mud-pot") Assert.True(at[5] - at[4] < at[4] - at[6]);
        }
    }

    void BuiltSitesMatchBetweenTheFeaturePassAndTheFinalField()
    {
        int wall = Objects.Objects.FindIndex(o => o.Id == "dry-stone-wall"), walls = 0;
        var p = Mini.Main.With("a built dry-stone wall", p => Enumerable.Range(0, p.Field.ChunksAcross * p.Field.ChunksAcross).Any(c => p.Field.Built(c % p.Field.ChunksAcross, c / p.Field.ChunksAcross).Any(o => o.Def == wall)));
        ObjectField pass = p.Pass, rebuilt = new(p.W, p.Detail, p.Edits, p.W.Objects, p.Sites);
        int n = p.Field.ChunksAcross;
        var diff = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(0, n * n, c =>
        {
            var a = pass.Built(c % n, c / n);
            var b = rebuilt.Built(c % n, c / n);
            Interlocked.Add(ref walls, a.Count(o => o.Def == wall));
            if (a.Length != b.Length || a.Zip(b).Any(t => t.First.Def != t.Second.Def || t.First.X != t.Second.X || t.First.Z != t.Second.Z || t.First.Size != t.Second.Size))
                diff.Add($"chunk {c % n},{c / n}: {a.Length} vs {b.Length}");
        });
        Assert.True(diff.IsEmpty, string.Join("; ", diff.Take(5)));
        Assert.True(walls > 0);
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
        Assert.Contains(old.Ground.Dense(), g => g < table.Count && table[g].Id == s.OldLava);
        Assert.DoesNotContain(old.Ground.Dense(), g => g < table.Count && table[g].Id == s.FreshLava);
        var back = WorldFile.Read(WorldFile.Write(w), TestWorlds.Biomes, w.Materials);
        Assert.Equal(w.Erupted.Select(e => e.Fresh), back.Erupted.Select(e => e.Fresh));

        const float cell = Eruptions.FlowCellM, half = 0.5f * cell;
        var (laid, _) = Flows(cell);
        var (fine, bumps) = Flows(half);
        output.WriteLine($"lava {laid / 1e6:F2} Mm3 on {cell} m cells, {fine / 1e6:F2} on {half} m, bumps left {bumps:F2} m");
        Assert.True(laid > 1e6 && Math.Abs(fine / laid - 1) < 0.05, $"{fine:F0} m3 of lava on {half} m cells, {laid:F0} on {cell} m");
        Assert.True(bumps < 0.2, $"bumps of 1 m under the lava leave {bumps:F2} m in its top");

        (double M3, double Bumps) Flows(float cm)
        {
            const float mid = 1080f;
            int n = (int)(2 * mid / cm), deep = 0;
            var c = new WorldConfig { Seed = 1, Size = n, CellMeters = cm };
            var v = new VolcanoSketch { X = mid, Z = mid, Ro = Volcanoes.MaxRoM + 10f, Rc = 75f, H = 90f, Lx = 1f, Active = true };
            var vents = new Eruptions(c, 1, new List<VolcanoSketch> { v }, new RockMass(c, 1, new List<RockBody>(), w.Materials, null), new bool[n * n]);
            var h = new float[n * n];
            for (int i = 0; i < h.Length; i++)
            {
                float x = i % n * cm, z = i / n * cm;
                h[i] = 300f + v.H * Math.Max(0f, 1f - (float)Math.Sqrt((x - mid) * (x - mid) + (z - mid) * (z - mid)) / v.Ro) + ((int)(x / half) + (int)(z / half)) % 2;
            }
            for (int k = 0; k < c.ErosionSteps; k++) vents.Erupt(k, h);
            double lava = 0, rough = 0;
            foreach (var e in vents.Pack(h))
                for (int j = 0; j < e.W * e.H; j++)
                {
                    int i = (e.Y0 + j / e.W) * n + e.X0 + j % e.W, last = e.Start[j + 1] - 1;
                    for (int k = e.Start[j] + 1; k <= last; k++) if (e.Kinds[k] == EruptionLayers.Lava) lava += (e.Tops[k] - e.Tops[k - 1]) * EruptionLayers.StepM * cm * cm;
                    if (last <= e.Start[j] || e.Kinds[last] != EruptionLayers.Lava || (e.Tops[last] - e.Tops[last - 1]) * EruptionLayers.StepM < 3f) continue;
                    rough += Math.Abs(h[i] - 0.25 * (h[i - 1] + h[i + 1] + h[i - n] + h[i + n]));
                    deep++;
                }
            return (lava, rough / deep);
        }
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
            var craters = w.Sketch.Volcanoes.Where(v => Volcanoes.HasPool(w, v)).Select(v => Volcanoes.Crater(detail, v)).ToArray();
            return new ObjectField(w, detail, craters, Objects).VolcanoPools().Select(q => q.Level).ToArray();
        }
        var saved = Reload(p.W);
        var levels = Levels(saved);
        Assert.Equal(p.Field.VolcanoPools().Length, levels.Length);
        Assert.Equal(levels, Levels(Reload(saved)));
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
        var temples = field.Discoveries().Where(o => o.Def == temple).ToArray();
        output.WriteLine($"{temples.Length} temples " + string.Join(" ", temples.Select(c => $"{c.X:F0},{c.Z:F0}:v{c.Variant}")));
        Assert.NotEmpty(temples);
        foreach (var c in temples)
        {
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
    public void ObjectsKeepOutOfSoftPoolMargins()
    {
        var bogs = Sandbox.Flat("wetland", spanM: Sandbox.TownSpanM).Place.Field;
        KeepsClear("bog", bogs, bogs.BogPools(), 3);
        var sands = Mini.Dry.With("quicksand", p => p.Field.QuicksandPools().Length > 0).Field;
        KeepsClear("quicksand", sands, sands.QuicksandPools(), 2);
    }

    void KeepsClear(string pool, ObjectField field, float[] pools, int most)
    {
        int near = 0, across = field.ChunksAcross;
        float span = field.ChunkMeters;
        var seen = new HashSet<int>();
        Assert.True(pools.Length > 0, "no " + pool);
        for (int k = 0; k < pools.Length && k < most * ObjectField.BogStride; k += ObjectField.BogStride)
        {
            float edge = ObjectField.BogMargin(pools[k + 2]) + 4f;
            for (int cz = (int)((pools[k + 1] - edge) / span); cz <= (int)((pools[k + 1] + edge) / span); cz++)
                for (int cx = (int)((pools[k] - edge) / span); cx <= (int)((pools[k] + edge) / span); cx++)
                {
                    if (cx < 0 || cz < 0 || cx >= across || cz >= across || !seen.Add(cz * across + cx)) continue;
                    foreach (var o in field.Chunk(cx, cz))
                    {
                        float r = 0.5f * field.Footprint(o.Def) * o.Size;
                        for (int j = 0; j < pools.Length; j += ObjectField.BogStride)
                        {
                            float dx = o.X - pools[j], dz = o.Z - pools[j + 1], reach = ObjectField.BogMargin(pools[j + 2]) + r;
                            if (dx * dx + dz * dz < (reach + 4f) * (reach + 4f)) near++;
                            Assert.False(dx * dx + dz * dz < reach * reach, $"{Objects.Objects[o.Def].Id} at {o.X:F1},{o.Z:F1} stands in the {pool} margin at {pools[j]:F0},{pools[j + 1]:F0}");
                        }
                    }
                }
        }
        output.WriteLine($"{near} objects within 4 m of a {pool} margin");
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
    public void LoadedWorldPlacesTheSameEditsAndDiscoveries()
    {
        var p = Mini.Seeded.With("a town and a discovery", p => p.Field.TownPlans().Length > 0 && p.Field.Discoveries().Length > 0);
        var loaded = WorldFile.Read(WorldFile.Write(p.W), TestWorlds.Biomes, p.W.Materials).ReadyToPlace(p.W.Objects, p.W.Caves);
        Assert.Same(p.W.Objects, loaded.Objects);
        Assert.Same(p.W.Caves, loaded.Caves);
        Assert.Equal(p.W.Fingerprint(), loaded.Fingerprint());
        var edits = Features.Place(loaded, new TerrainDetail(loaded), out _, out var sites, out _, out var field);
        Assert.Equal(p.Edits, edits);
        Assert.Equal(p.Sites, sites);
        ObjectInstance[] members = p.Field.TownPlans().SelectMany(t => t.Members).ToArray();
        Assert.Contains(members, o => field.IsRingWall(o.Def));
        Assert.Equal(members, field.TownPlans().SelectMany(t => t.Members));
    }
}
