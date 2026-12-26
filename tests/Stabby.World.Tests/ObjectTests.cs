using System.Text.Json;
using Stabby.Content;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Objects")]
public class ObjectTests
{
    static readonly string Root = ContentLoader.FindContentRoot(AppContext.BaseDirectory);
    static readonly List<BiomeDef> Biomes = ContentLoader.LoadBiomes(Root);
    static readonly MaterialLibrary Materials = ContentLoader.LoadMaterials(Root);
    static readonly ObjectLibrary Objects = ContentLoader.LoadObjects(Root, Biomes.Select(b => b.Id).ToList());

    static readonly Lazy<Sandbox> Chunked = new(() => Sandbox.Flat(spanM: 512f, cellMeters: 4f));

    static readonly float[] RisingLods = { 10f, 50f };
    static readonly float[] ShortPath = { 0f, 0f, 0f, 1f, 0f, 0f };

    [Fact]
    public void DungeonRoomsLightFewTorchesThroughTheFireEmitter()
    {
        var torch = Objects.EmitterFor(ObjectPart.WallTorch);
        Assert.NotNull(torch);
        Assert.Equal("wall-torch", torch.Id);
        Assert.Equal("fire", torch.Light.Category);
        var lit = Enumerable.Range(0, 64).Select(v => Structures.Layout(ObjectPart.DungeonRoom, ObjectMeshes.Key("structure", 0, v))).ToList();
        Assert.All(lit, l => Assert.All(l.Lights, t => Assert.Equal(ObjectPart.WallTorch, t.Shape)));
        Assert.All(lit, l => Assert.InRange(l.Lights.Count, 0, 2));
        int dark = lit.Count(l => l.Lights.Count == 0);
        Assert.True(dark > lit.Count / 2 && dark < lit.Count, $"{dark} of {lit.Count} rooms dark");
        const float nearPlane = 0.2f, spread = 0.13f;
        int v0 = lit.FindIndex(l => l.Lights.Count > 0);
        var mesh = Structures.Build(ObjectPart.DungeonRoom, ObjectMeshes.Key("structure", 0, v0), 0);
        var flame = lit[v0].Lights[0];
        for (int i = 0; i < mesh.Positions.Length; i += 3)
        {
            float x = Structures.RoomM * (mesh.Positions[i] - flame.X), y = Structures.RoomM * (flame.Y - mesh.Positions[i + 1]), z = Structures.RoomM * (mesh.Positions[i + 2] - flame.Z), r = MathF.Sqrt(x * x + z * z);
            if (y > nearPlane && y < 0.6f && r < 0.15f) Assert.True(r < spread * y, $"torch holder {r:F3} m wide {y:F2} m below the flame shades the wall");
        }
    }

    [Fact]
    public void FirePitsCarryOneLightThatCampsAndHermitagesInherit()
    {
        var pit = Objects.Objects.First(o => o.Id == "fire-pit");
        Assert.NotNull(pit.Light);
        Assert.Equal("fire", pit.Light.Category);
        Assert.NotNull(Objects.LightNamed("fire"));
        Assert.True(Objects.LightNamed("fire").Flame && !Objects.LightNamed("cave-glow").Flame);
        Assert.True(pit.Light.Intensity > 0 && pit.Light.RangeM > 0 && pit.Light.Flicker is > 0 and <= 1 && pit.Light.FlickerHz > 0);
        Assert.Equal(Materials.Find("ember-core")!.Color, pit.Light.Color);
        Assert.Same(pit, Objects.EmitterFor(ObjectPart.FirePit));
        Assert.Null(Objects.EmitterFor(ObjectPart.Rock));
        foreach (int shape in new[] { ObjectPart.FirePit, ObjectPart.Campsite })
            for (int v = 0; v < 4; v++)
            {
                var l = Structures.Layout(shape, ObjectMeshes.Key("structure", 0, v));
                Assert.Single(l.Lights);
                Assert.Equal(ObjectPart.FirePit, l.Lights[0].Shape);
            }
        var hermit = Enumerable.Range(0, 12).Select(v => Structures.Layout(ObjectPart.Hermitage, ObjectMeshes.Key("structure", 0, v)).Lights.Count).ToList();
        Assert.All(hermit, n => Assert.InRange(n, 0, 1));
        Assert.Contains(1, hermit);
        var shapes = PartShapes.Of(Objects);
        int camp = Objects.Objects.FindIndex(o => o.Parts.Count > 0 && o.Parts[0].Shape == ObjectPart.Campsite);
        var inst = new ObjectInstance { Def = camp, X = 100, Y = 20, Z = 50, Qw = 1, Size = 1 };
        var found = new List<StructureLight>();
        ObjectField.AddLights(Objects, shapes, inst, found);
        Assert.Single(found);
        Assert.InRange(found[0].X, 90, 110);
        Assert.InRange(found[0].Y, 20, 22);
        int house = Objects.Objects.FindIndex(o => o.Parts.Any(p => p.Shape == ObjectPart.House));
        Assert.Equal(Objects.Objects.SelectMany(o => Enumerable.Range(0, Math.Max(1, o.Variants)).Select(v => Shelter.Template(o, v))), Shelter.Templates(Objects.Objects, shapes.Roofs, out int[] starts));
        Assert.Equal(starts[house + 1] - starts[house], Objects.Objects[house].Variants);
        Assert.Contains(shapes.Roofs[house], r => r != null && r[0].Valid);
        var bad = new ObjectLibrary();
        bad.Lights.Add(new LightKind { Id = "fire", Importance = 1 });
        bad.Kinds.Add(new ObjectKind { Id = "static", Lods = 3, LodPixels = RisingLods });
        bad.Objects.Add(new ObjectDef { Id = "pit", Kind = "static", Variants = 1, Parts = { new ObjectPart() }, Light = new ObjectLight { Category = "torch", Flicker = 2 } });
        var errors = ObjectLibrary.Validate(bad);
        Assert.Contains(errors, e => e == "pit: light category torch is not defined");
        Assert.Contains(errors, e => e == "pit: light needs intensity and radiusM above 0");
        Assert.Contains(errors, e => e.StartsWith("pit: light flicker", StringComparison.Ordinal));
        Assert.Contains(errors, e => e == "pit: lights belong only to structure and cave objects");
    }

    [Fact]
    public void RockTakesItsSurfaceFromItsHostOrNamesItsOwn()
    {
        foreach (var id in new[] { "stalactite", "stalagmite", "dripstone-column", "cave-rubble", "scree", "fallen-slab" })
        {
            var d = Objects.Objects.First(o => o.Id == id);
            Assert.Equal(ObjectDef.SurfaceHost, d.Surface);
            Assert.All(d.Parts, p => Assert.False(p.Own || p.KeepHue || p.Rust));
        }
        Assert.All(Objects.Objects.First(o => o.Id == "erratic").Parts, p => Assert.True(p.Own));
        var bad = new ObjectLibrary();
        bad.Kinds.Add(new ObjectKind { Id = "static", Lods = 3, LodPixels = RisingLods });
        bad.Objects.Add(new ObjectDef { Id = "loose", Kind = "static", Variants = 1, Parts = { new ObjectPart { Id = "body" } } });
        bad.Objects.Add(new ObjectDef { Id = "tinted", Kind = "static", Variants = 1, Surface = ObjectDef.SurfaceHost, Parts = { new ObjectPart { Id = "body", HasColor = true, Own = true } } });
        bad.Objects.Add(new ObjectDef { Id = "log", Kind = "static", Variants = 1, Surface = ObjectDef.SurfaceOwn, Parts = { new ObjectPart { Id = "body", Shape = ObjectPart.Log } } });
        var errors = ObjectLibrary.Validate(bad);
        Assert.Contains("loose: part body is rock and needs surface \"host\" or \"own\"", errors);
        Assert.Contains("tinted: part body takes its surface from its host, so its material has no effect", errors);
        Assert.Contains("log: surface belongs only to objects with rock parts", errors);
    }

    [Fact]
    public void EveryGroundPieceLeavesAContactStamp()
    {
        var shapes = PartShapes.Of(Objects);
        var scratch = new List<ObjectColumn>();
        var faults = new List<string>();
        int cuts = 0;
        float off = 0f;
        static float Sq(float v) => v * v;
        for (int d = 0; d < Objects.Objects.Count; d++)
        {
            var def = Objects.Objects[d];
            for (int p = 0; p < def.Parts.Count; p++)
            {
                var part = def.Parts[p];
                if (part.Shape != ObjectPart.Rock) continue;
                for (int v = 0; v < def.Variants; v++)
                    foreach (float slope in def.Placement.Cave != 0 ? new[] { 0f } : new[] { 0f, 0.3f, 0.6f, 0.9f })
                    {
                        var pl = def.Placement;
                        float r = def.FootprintRadius(), tilt = 0.5f * MathF.Atan(slope * pl.AlignToSlope);
                        var o = new ObjectInstance { Def = d, Variant = v, Y = -pl.Sink - slope * r * 0.5f * (1 - pl.AlignToSlope), Qz = MathF.Sin(tilt), Qw = MathF.Cos(tilt), Size = 1 };
                        scratch.Clear();
                        ObjectField.AddPart(Objects, shapes, o, p, scratch, true);
                        var b = scratch[0];
                        var c = ObjectField.RockOutline(pl, r, o, b);
                        var mesh = ObjectMeshes.Build(part, ObjectMeshes.Key(def.Id, p, v), 1);
                        float lo = float.MaxValue, hi = float.MinValue, near = float.MaxValue, far = float.MinValue;
                        (float X, float Up, float Z) At(int k)
                        {
                            k = mesh.Indices[k] * 3;
                            ObjectField.Rotate(o, part.OffsetX + mesh.Positions[k] * part.ScaleX, part.OffsetY + mesh.Positions[k + 1] * part.ScaleY, part.OffsetZ + mesh.Positions[k + 2] * part.ScaleZ, out float x, out float y, out float z);
                            return (x, y + o.Y - slope * x, z);
                        }
                        for (int t = 0; t < mesh.Indices.Length; t++)
                        {
                            var e = At(t);
                            var f = At(t % 3 == 2 ? t - 2 : t + 1);
                            if (e.Up * f.Up >= 0) continue;
                            float w = e.Up / (e.Up - f.Up), x = e.X + (f.X - e.X) * w, z = e.Z + (f.Z - e.Z) * w;
                            lo = Math.Min(lo, x); hi = Math.Max(hi, x); near = Math.Min(near, z); far = Math.Max(far, z);
                        }
                        if (hi <= lo) continue;
                        cuts++;
                        off += Sq((c.X - 0.5f * (lo + hi)) / b.R) + Sq((c.R - 0.25f * (hi - lo + far - near)) / b.R);
                    }
            }
            if (def.Kind != ObjectLibrary.Structure || def.Placement.Cave != 0 || (ObjectPart.IsFixture(def.Parts[0].Shape) && def.Parts[0].Shape != ObjectPart.PostLantern)) continue;
            for (int v = 0; v < def.Variants; v++)
            {
                string fault = ObjectField.ContactFault(Objects, shapes, new ObjectInstance { Def = d, Variant = v, X = 100, Y = 20, Z = 50, Qw = 1, Size = 1 }, scratch);
                if (fault != null) faults.Add($"{def.Id}/{v}:{fault}");
            }
        }
        Assert.True(faults.Count == 0, $"{faults.Count} faults " + string.Join(" | ", faults.GroupBy(f => f.Split('/')[0]).Select(g => g.First())));
        Assert.True(off < 0.0625f * cuts, $"rock contact discs lie {MathF.Sqrt(off / cuts):0.00} radii off the outline");
    }

    static void Matches(JsonElement schema, JsonElement data)
    {
        var names = data.EnumerateObject().Select(p => p.Name).ToList();
        if (schema.TryGetProperty("required", out var req)) Assert.Empty(req.EnumerateArray().Select(e => e.GetString()!).Except(names));
        Assert.Empty(names.Except(schema.GetProperty("properties").EnumerateObject().Select(p => p.Name)));
    }

    [Fact]
    public void ObjectContentMatchesSchema()
    {
        using var schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "schemas", "objects.schema.json")));
        using var data = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "objects.json")));
        var top = schema.RootElement;
        Assert.Equal(ContentLoader.ObjectSchemaVersion, top.GetProperty("properties").GetProperty("schemaVersion").GetProperty("const").GetInt32());
        Matches(top, data.RootElement);
        var kind = top.GetProperty("properties").GetProperty("kinds").GetProperty("items");
        foreach (var k in data.RootElement.GetProperty("kinds").EnumerateArray()) Matches(kind, k);
        var light = top.GetProperty("properties").GetProperty("lights").GetProperty("items");
        foreach (var l in data.RootElement.GetProperty("lights").EnumerateArray()) Matches(light, l);
        var budget = data.RootElement.GetProperty("lightBudget");
        Matches(top.GetProperty("properties").GetProperty("lightBudget"), budget);
        Assert.Equal(budget.GetProperty("shadowed").GetInt32(), Objects.LightCaps.Shadowed);
        Assert.Equal(budget.GetProperty("unshadowed").GetInt32(), Objects.LightCaps.Unshadowed);
        Assert.Equal(budget.GetProperty("glow").GetInt32(), Objects.LightCaps.Glow);
        Assert.Equal(data.RootElement.GetProperty("lights").GetArrayLength(), Objects.Lights.Count);
        Assert.All(Objects.Lights, l => Assert.True(l.Importance > 0));
        var obj = top.GetProperty("properties").GetProperty("objects").GetProperty("items");
        var part = obj.GetProperty("properties").GetProperty("parts").GetProperty("items");
        var place = obj.GetProperty("properties").GetProperty("placement");
        foreach (var o in data.RootElement.GetProperty("objects").EnumerateArray())
        {
            Matches(obj, o);
            Matches(place, o.GetProperty("placement"));
            if (o.TryGetProperty("interact", out var ia)) Matches(obj.GetProperty("properties").GetProperty("interact"), ia);
            foreach (var p in o.GetProperty("parts").EnumerateArray()) Matches(part, p);
        }
        var foliage = top.GetProperty("properties").GetProperty("foliage");
        var fd = data.RootElement.GetProperty("foliage");
        Matches(foliage, fd);
        Matches(foliage.GetProperty("properties").GetProperty("wind"), fd.GetProperty("wind"));
        Matches(foliage.GetProperty("properties").GetProperty("grass"), fd.GetProperty("grass"));
        Assert.Equal(fd.GetProperty("wind").GetProperty("gustScaleM").GetSingle(), Objects.Foliage.Wind.GustScaleM);
        Assert.Equal(fd.GetProperty("grass").GetProperty("reachPixels").GetSingle(), Objects.Foliage.Grass.ReachPixels);
        Assert.Equal(fd.GetProperty("grass").GetProperty("tuft").EnumerateArray().Select(v => v.GetSingle()), Objects.Foliage.Grass.Tuft);
        Assert.Equal(fd.GetProperty("grass").GetProperty("spreadM").GetSingle(), Objects.Foliage.Grass.SpreadM);
        Assert.Equal(100.2f, Objects.Foliage.Grass.ReachAt(Objects.Foliage.Grass.ReachPixels, Detail.ReferencePixelsPerMetre), 1);
        Assert.Equal(data.RootElement.GetProperty("terrain").GetProperty("quadPixels").GetSingle(), Objects.Terrain.QuadPixels);
        Assert.True(Objects.Foliage.Grass.NearPixels > Objects.Foliage.Grass.ReachPixels);
        var bad = new FoliageDef();
        bad.Grass.NearPixels = 5;
        bad.Grass.Tuft = new[] { 3f, 4f, 4f };
        bad.Grass.SpreadM = 0.6f;
        bad.Wind.GustScaleM = 0;
        var errors = new List<string>();
        bad.Validate(errors);
        Assert.Equal(4, errors.Count);
    }

    [Fact]
    public void MalformedTownBlueprintsAreRejected()
    {
        var path = Path.Combine(Root, "objects.json");
        var json = File.ReadAllText(path);
        var ids = Biomes.Select(b => b.Id).ToList();
        string Fault(string from, string to)
        {
            Assert.Contains(from, json);
            return Assert.Throws<InvalidDataException>(() => ContentLoader.ParseObjects(json.Replace(from, to), ids, path, Materials)).Message;
        }
        Assert.Contains("town hamlet: needs exactly one market district", Fault("{ \"role\": \"market\" },", ""));
        Assert.Contains("town hamlet: unknown district role", Fault("\"role\": \"farm\"", "\"role\": \"dock\""));
        Assert.Contains("town village: needs buildings above 0, rings in rising order and one front more than rings", Fault("\"buildings\": 16, \"rings\": []", "\"buildings\": 16, \"rings\": [40]"));
        Assert.Contains("town hamlet: fence and fields belong to the farm district, not residential", Fault("\"role\": \"farm\"", "\"role\": \"residential\""));
        Assert.Contains("town village: a residential district cannot place town-building at market", Fault("\"place\": \"lane\", \"count\": [2, 3]", "\"place\": \"market\", \"count\": [2, 3]"));
        Assert.Contains("town city: wall needs gateM above 0", Fault("\"gateM\": 5,", "\"gateM\": 0,"));
        Assert.Contains("yardsM", Fault("\"goodsM\"", "\"yardsM\""));
    }

    [Fact]
    public void ObjectKeysAreRequiredUniqueAndNeverReused()
    {
        var path = Path.Combine(Root, "objects.json");
        var json = File.ReadAllText(path);
        var ids = Biomes.Select(b => b.Id).ToList();
        string Fault(string from, string to)
        {
            Assert.Contains(from, json);
            return Assert.Throws<InvalidDataException>(() => ContentLoader.ParseObjects(json.Replace(from, to), ids, path, Materials)).Message;
        }
        var oak = Objects.Objects.First(o => o.Id == "oak");
        var other = Objects.Objects.First(o => o.Id != "oak");
        string key = $"\"id\": \"oak\", \"key\": {oak.Key},";
        Assert.Contains("oak: key 0 must be 1-" + ObjectIds.MaxKey + "", Fault(key, "\"id\": \"oak\","));
        Assert.Contains($"oak: key {other.Key} is also {other.Id}", Fault(key, $"\"id\": \"oak\", \"key\": {other.Key},"));
        Assert.Contains($"oak: key {oak.Key} is retired", Fault("\"retiredKeys\": [],", $"\"retiredKeys\": [{oak.Key}],"));
        Assert.Equal(Objects.Objects.Count, Objects.Objects.Select(o => o.Key).Distinct().Count());
        for (int d = 0; d < Objects.Objects.Count; d++) Assert.Equal(d, Objects.IndexOfKey(Objects.Objects[d].Key));
        Assert.Equal(-1, Objects.IndexOfKey(ObjectIds.MaxKey));
    }

    [Fact]
    public void ObjectColorsComeFromTheMaterialLibrary()
    {
        var path = Path.Combine(Root, "objects.json");
        var json = File.ReadAllText(path);
        var ids = Biomes.Select(b => b.Id).ToList();
        Assert.DoesNotContain("\"color\"", json);
        Assert.DoesNotContain("leafColor", json);
        var oak = Objects.Objects.First(o => o.Id == "oak");
        Assert.Equal(Materials.Find("oak-bark")!.Color, oak.Color);
        Assert.Equal(Materials.Find("oak-leaf")!.Color, oak.Parts[0].LeafColor);
        var inline = Assert.Throws<InvalidDataException>(() => ContentLoader.ParseObjects(json.Replace("\"material\": \"oak-bark\"", "\"color\": \"#5f5446\""), ids, path, Materials));
        Assert.Contains("oak: inline \"color\"", inline.Message);
        var unknown = Assert.Throws<InvalidDataException>(() => ContentLoader.ParseObjects(json.Replace("\"leafMaterial\": \"oak-leaf\"", "\"leafMaterial\": \"no-such\""), ids, path, Materials));
        Assert.Contains("unknown material \"no-such\"", unknown.Message);
    }

    [Fact]
    public void ObjectContentLoadsWithKindPolicyAndPartOverrides()
    {
        Assert.Equal(5, Objects.Kinds.Count);
        var cluster = Objects.Objects.First(o => o.Id == "boulder-cluster");
        Assert.Equal("static", cluster.Kind);
        Assert.True(Objects.PartSolid(cluster, cluster.Parts[0]) && Objects.PartShadows(cluster, cluster.Parts[0]));
        Assert.False(Objects.PartSolid(cluster, cluster.Parts[2]) || Objects.PartShadows(cluster, cluster.Parts[2]));
        Assert.Equal(0.75f, cluster.Parts[1].OffsetX);
        var log = Objects.Objects.First(o => o.Id == "fallen-log");
        Assert.Equal(ObjectPart.Log, log.Parts[0].Shape);
        Assert.Contains("wetland", log.Placement.Biomes);
        Assert.Empty(ObjectLibrary.Validate(Objects, Biomes.Select(b => b.Id).ToList()));
        Assert.All(Objects.Kinds, k => Assert.True(Objects.LightNamed(k.Light).Thresholds().Near == 432f && k.Rule().Light.Near == Detail.Never, k.Id));
        var stone = Objects.Objects.First(o => o.Id == "loose-stone");
        Assert.Equal("take", stone.Verb);
        Assert.True(Objects.IsInteractive(Objects.Objects.IndexOf(stone)) && stone.ReachM > 0);
        Assert.Contains(Objects.Objects, o => o.Kind == "interactive" && o.Verb == "cut");
        Assert.All(Objects.Objects.Where(o => o.Kind != "interactive"), o => Assert.Null(o.Verb));
        var moon = ContentLoader.LoadObjects(Root, Biomes.Select(b => b.Id).ToList());
        moon.Objects.First(o => o.Id == "fallen-log").Placement.Biomes.Add("moon");
        Assert.Contains(ObjectLibrary.Validate(moon, Biomes.Select(b => b.Id).ToList()), e => e.Contains("unknown biome moon"));
        var bad = new ObjectLibrary();
        bad.Lights.Add(new LightKind { Id = "point" });
        bad.Kinds.Add(new ObjectKind { Id = "static", Lods = 3, LodPixels = RisingLods });
        bad.Objects.Add(new ObjectDef { Id = "x", Key = 1, Kind = "animated", Variants = 0 });
        Assert.Equal(4, ObjectLibrary.Validate(bad).Count);
        bad.Kinds[0].Light = "torch";
        bad.Lights.Add(new LightKind { Id = "point", GlowPixels = 200f });
        var lights = ObjectLibrary.Validate(bad);
        Assert.Contains(lights, e => e == "static: light torch is not defined");
        Assert.Contains(lights, e => e == "duplicate light point");
        Assert.Contains(lights, e => e.StartsWith("light point: shadowedPixels", StringComparison.Ordinal));
        bad.Kinds[0].Light = "point";
        bad.Lights.RemoveAt(1);
        bad.Lights[0].Importance = 0;
        bad.LightCaps.Glow = -1;
        var budget = ObjectLibrary.Validate(bad);
        Assert.Contains(budget, e => e == "light point: importance > 0");
        Assert.Contains(budget, e => e == "lightBudget: caps >= 0");
        bad.Lights[0].Importance = 1;
        bad.LightCaps.Glow = 4;
        bad.Kinds.Add(new ObjectKind { Id = "interactive", Lods = 3, LodPixels = RisingLods });
        bad.Objects.Clear();
        bad.Objects.Add(new ObjectDef { Id = "y", Kind = "interactive", Verb = "eat", ReachM = 2, Parts = { new ObjectPart() } });
        bad.Objects.Add(new ObjectDef { Id = "z", Kind = "static", Verb = "take", ReachM = 2, Parts = { new ObjectPart() } });
        var verbs = ObjectLibrary.Validate(bad);
        Assert.Contains(verbs, e => e.StartsWith("y: interactive objects need", StringComparison.Ordinal));
        Assert.Contains(verbs, e => e.StartsWith("z: only interactive", StringComparison.Ordinal));
    }

    [Fact]
    public void PlaceIntoMatchesCachedAndFreshPlacement()
    {
        var d = Chunked.Value.Place;
        ObjectField cached = d.Field.Fresh(d.Edits, d.Field.Discoveries()), fresh = d.Field.Fresh(d.Edits, d.Field.Discoveries());
        int n = fresh.ChunksAcross;
        var spots = new[] { (0, 0), (n / 2, n / 2), (n / 3, 2 * n / 3), (n - 1, n - 1), (n / 2, n / 2) };
        var expects = new ObjectInstance[spots.Length][];
        var viaList = new ObjectInstance[spots.Length][];
        var viaPlace = new ObjectInstance[spots.Length][];
        var viaCachedList = new ObjectInstance[spots.Length][];
        var groups = new[] { new[] { 0 }, new[] { 1, 4 }, new[] { 2 }, new[] { 3 } };
        System.Threading.Tasks.Parallel.For(0, 2 * groups.Length + spots.Length, i =>
        {
            if (i >= 2 * groups.Length)
            {
                int j = i - 2 * groups.Length;
                viaPlace[j] = fresh.Place(spots[j].Item1, spots[j].Item2);
                return;
            }
            var own = new List<ObjectInstance>();
            foreach (int k in groups[i % groups.Length])
            {
                var (cx, cz) = spots[k];
                if (i < groups.Length)
                {
                    fresh.PlaceInto(cx, cz, own);
                    viaList[k] = own.ToArray();
                }
                else
                {
                    expects[k] = cached.Chunk(cx, cz);
                    cached.PlaceInto(cx, cz, own);
                    viaCachedList[k] = own.ToArray();
                }
            }
        });
        for (int k = 0; k < spots.Length; k++)
        {
            Assert.Equal(expects[k], viaList[k]);
            Assert.Equal(expects[k], viaPlace[k]);
            Assert.Equal(expects[k], viaCachedList[k]);
        }
        var (tx, tz) = spots[1];
        float eyeX = (tx + 0.5f) * cached.ChunkMeters, eyeZ = (tz + 0.5f) * cached.ChunkMeters, fine = cached.FineReach;
        var before = new List<ObjectInstance>();
        cached.PlaceInto(tx, tz, before, 0, eyeX, eyeZ, fine);
        Assert.True(cached.Trim(-1e6f, -1e6f, 0, 0) > 0);
        cached.CacheBytes(out int chunksLeft, out int fineLeft);
        Assert.Equal(0, chunksLeft + fineLeft);
        var after = new List<ObjectInstance>();
        cached.PlaceInto(tx, tz, after, 0, eyeX, eyeZ, fine);
        Assert.Equal(before, after);
        var again = new ObjectInstance[spots.Length][];
        System.Threading.Tasks.Parallel.For(0, spots.Length, k => again[k] = cached.Chunk(spots[k].Item1, spots[k].Item2));
        for (int k = 0; k < spots.Length; k++) Assert.Equal(expects[k], again[k]);
    }

    [Fact]
    public void ConcurrentChunksComputeOnceAndAgree()
    {
        var serial = Chunked.Value.Place.Field;
        int n = serial.ChunksAcross, c = Enumerable.Range(0, n * n).First(i => serial.Chunk(i % n, i / n).Length > 0);
        var expect = serial.Chunk(c % n, c / n);
        var hammered = serial.Fresh(Chunked.Value.Place.Edits, serial.Discoveries());
        const int threads = 8;
        var results = new ObjectInstance[threads][];
        using var start = new Barrier(threads);
        var workers = Enumerable.Range(0, threads).Select(t => new Thread(() => { start.SignalAndWait(); results[t] = hammered.Chunk(c % n, c / n); })).ToList();
        workers.ForEach(t => t.Start());
        workers.ForEach(t => t.Join());
        Assert.Equal(1, hammered.ChunkComputes);
        Assert.All(results, r => Assert.Equal(results[0], r));
        Assert.Equal(expect, results[0]);
    }

    [Fact]
    public void ConcurrentSitesComputeOnceAndAgree()
    {
        var serial = Chunked.Value.Place.Field;
        int n = serial.ChunksAcross, c = Enumerable.Range(0, n * n).First(i => serial.Sites(i % n, i / n).Length > 0);
        var expect = serial.Sites(c % n, c / n);
        var hammered = serial.Fresh(Chunked.Value.Place.Edits, serial.Discoveries());
        const int threads = 8;
        var results = new ObjectInstance[threads][];
        using var start = new Barrier(threads);
        var workers = Enumerable.Range(0, threads).Select(t => new Thread(() => { start.SignalAndWait(); results[t] = hammered.Sites(c % n, c / n); })).ToList();
        workers.ForEach(t => t.Start());
        workers.ForEach(t => t.Join());
        Assert.Equal(1, hammered.SiteComputes);
        Assert.All(results, r => Assert.Same(results[0], r));
        Assert.Equal(expect, results[0]);
    }

    internal static List<string> Missing(GeneratedWorld w, ObjectField a, HashSet<int> kinds)
    {
        var present = new HashSet<string>(w.Biome.Nodes.Where(bb => bb >= 0).Select(bb => w.BiomeIds[bb]));
        return Objects.Objects.Where((d, i) => !kinds.Contains(i) && !a.Fine(i) && d.Placement.PerHectare > 0 && !(d.Placement.EditMinSizeM > 0 && d.Placement.SizeMinM >= d.Placement.EditMinSizeM) && (d.Placement.Biomes.Count == 0 || d.Placement.Biomes.Any(present.Contains))).Select(d => d.Id).ToList();
    }

    internal static bool EveryKind(TestWorlds.Placed p)
    {
        int n = p.Field.ChunksAcross;
        var kinds = new HashSet<int>();
        for (int c = 0; c < n * n; c++) foreach (var o in p.Field.Chunk(c % n, c / n)) kinds.Add(o.Def);
        return Missing(p.W, p.Field, kinds).Count == 0;
    }

    [Fact]
    public void ObjectPlacementIsDeterministicAndVaried()
    {
        var placed = Mini.Dry.With("every scattered object kind", EveryKind);
        var (w, b) = (placed.W, placed.Field);
        var a = new ObjectField(w, placed.Detail, placed.Edits, Objects, placed.Sites);
        int n = a.ChunksAcross;
        Parallel.For(0, n * n * 2, i => (i % 2 == 0 ? a : b).Chunk(i / 2 % n, i / 2 / n));
        var kinds = new HashSet<int>();
        int total = 0;
        for (int cz = 0; cz < n; cz++)
            for (int cx = 0; cx < n; cx++)
            {
                var p = a.Chunk(cx, cz);
                Assert.Equal(p.Length, b.Chunk(cx, cz).Length);
                Assert.Equal(p, b.Chunk(cx, cz));
                total += p.Length;
                foreach (var o in p) kinds.Add(o.Def);
            }
        var missing = Missing(w, a, kinds);
        Assert.True(missing.Count == 0, "missing: " + string.Join(", ", missing));
        Assert.True(total > 10000, $"{total} objects");
    }

    [Fact]
    public void ObjectMeshesHaveFallingLodsAndAreSeeded()
    {
        for (int shape = 0; shape < ObjectPart.Shapes; shape++)
        {
            ulong k = ObjectMeshes.Key("boulder", 0, 1);
            int prev = int.MaxValue;
            for (int lod = 0; lod < 3; lod++)
            {
                var m = ObjectMeshes.Build(shape, k, lod);
                Assert.True(m.TriangleCount < prev && m.TriangleCount > 0);
                Assert.Equal(m.Positions.Length, m.Normals.Length);
                Assert.All(m.Indices, i => Assert.InRange(i, 0, m.VertexCount - 1));
                prev = m.TriangleCount;
            }
            Assert.Equal(ObjectMeshes.Build(shape, k, 0).Positions, ObjectMeshes.Build(shape, k, 0).Positions);
        }
        Assert.NotEqual(ObjectMeshes.Build(0, ObjectMeshes.Key("boulder", 0, 1), 0).Positions, ObjectMeshes.Build(0, ObjectMeshes.Key("boulder", 0, 2), 0).Positions);
    }

    [Theory]
    [InlineData(ObjectPart.Log, ObjectPart.EndsAuto, 0.11f)]
    [InlineData(ObjectPart.Log, ObjectPart.EndsTorn, 0.3f)]
    [InlineData(ObjectPart.Log, ObjectPart.EndsSawn, 0.11f)]
    [InlineData(ObjectPart.Log, ObjectPart.EndsRooted, 0.12f)]
    [InlineData(ObjectPart.Log, ObjectPart.EndsWorn, 0.09f)]
    [InlineData(ObjectPart.Stump, ObjectPart.EndsAuto, 1.11f)]
    [InlineData(ObjectPart.Stump, ObjectPart.EndsSawn, 1.11f)]
    [InlineData(ObjectPart.Stump, ObjectPart.EndsSnapped, 0.5f)]
    public void WoodMeshesFallByLodFaceOutwardAndCarryTones(int shape, int ends, float aspect)
    {
        for (int v = 0; v < 6; v++)
        {
            ulong k = ObjectMeshes.Key("fallen-log", 0, v);
            int prev = int.MaxValue;
            for (int lod = 0; lod < 3; lod++)
            {
                var m = ObjectMeshes.Build(shape, k, lod, aspect, ends);
                Assert.True(m.TriangleCount < prev && m.TriangleCount > 0);
                Assert.Equal(4 * m.VertexCount, m.Tones.Length);
                Assert.All(m.Indices, i => Assert.InRange(i, 0, m.VertexCount - 1));
                double mx = 0, my = 0, mz = 0, outward = 0;
                for (int i = 0; i < m.VertexCount; i++) { mx += m.Positions[3 * i]; my += m.Positions[3 * i + 1]; mz += m.Positions[3 * i + 2]; }
                mx /= m.VertexCount; my /= m.VertexCount; mz /= m.VertexCount;
                for (int i = 0; i < m.VertexCount; i++)
                    outward += m.Normals[3 * i] * (m.Positions[3 * i] - mx) + m.Normals[3 * i + 1] * (m.Positions[3 * i + 1] - my) + m.Normals[3 * i + 2] * (m.Positions[3 * i + 2] - mz);
                Assert.True(outward > 0, $"lod {lod} variant {v} faces inward");
                for (int i = 0; i < m.VertexCount; i++) Assert.InRange(m.Tones[4 * i], 0f, 5f);
                prev = m.TriangleCount;
            }
            Assert.Equal(ObjectMeshes.Build(shape, k, 0, aspect, ends).Positions, ObjectMeshes.Build(shape, k, 0, aspect, ends).Positions);
        }
    }

    [Fact]
    public void KitSweptAndLensShapesMeshClosedWithSaneBounds()
    {
        var paths = new[]
        {
            new[] { 0f, 0f, 0f, 0.2f, 1.5f, 0.1f, 0.1f, 3f, -0.3f },
            new[] { 0f, 0f, 0f, 1f, -0.2f, 0f, 2f, -0.5f, 0.4f, 3f, -0.6f, 1f, 3.6f, -0.9f, 1.8f, 4f, -1.2f, 2.6f },
        };
        for (int v = 0; v < 4; v++)
        {
            ulong k = ObjectMeshes.Key("kit-swept", 0, v);
            foreach (var path in paths)
            {
                int prev = int.MaxValue;
                for (int lod = 0; lod < ObjectMeshes.MaxLods; lod++)
                {
                    var m = ObjectMeshes.Swept(k, path, 0.25f, 0.04f, lod, 0.15f, 0.3f);
                    Assert.True(m.TriangleCount < prev);
                    prev = m.TriangleCount;
                    AssertClosed(m, $"swept v{v} lod{lod}");
                    Assert.Equal(4 * m.VertexCount, m.Tones.Length);
                    Bounds(m, out var lo, out var hi);
                    for (int a = 0; a < 3; a++)
                    {
                        float pmin = float.MaxValue, pmax = float.MinValue;
                        for (int i = a; i < path.Length; i += 3) { pmin = Math.Min(pmin, path[i]); pmax = Math.Max(pmax, path[i]); }
                        Assert.InRange(lo[a], pmin - 1.2f, pmin + 0.05f);
                        Assert.InRange(hi[a], pmax - 0.05f, pmax + 1.2f);
                    }
                }
                Assert.Equal(ObjectMeshes.Swept(k, path, 0.25f, 0.04f, 0, 0.15f, 0.3f).Positions, ObjectMeshes.Swept(k, path, 0.25f, 0.04f, 0, 0.15f, 0.3f).Positions);
                Assert.NotEqual(ObjectMeshes.Swept(k, path, 0.25f, 0.04f, 0).Positions, ObjectMeshes.Swept(k, path, 0.25f, 0.04f, 0, 0.15f).Positions);
            }
            int lensPrev = int.MaxValue;
            for (int lod = 0; lod < ObjectMeshes.MaxLods; lod++)
            {
                var m = ObjectMeshes.Lens(k, 1.2f, 0.35f, 0.8f, lod);
                Assert.True(m.TriangleCount < lensPrev);
                lensPrev = m.TriangleCount;
                AssertClosed(m, $"lens v{v} lod{lod}");
                Bounds(m, out var lo, out var hi);
                var half = new[] { 1.2f, 0.35f, 0.8f };
                for (int a = 0; a < 3; a++)
                {
                    Assert.InRange(hi[a], 0.75f * half[a], 1.2f * half[a]);
                    Assert.InRange(-lo[a], 0.75f * half[a], 1.2f * half[a]);
                }
            }
        }
        Assert.Throws<ArgumentException>(() => ObjectMeshes.Swept(1, ShortPath, 0.2f, 0.1f, 0));
    }

    static void Bounds(ObjectMesh m, out float[] lo, out float[] hi)
    {
        lo = new[] { float.MaxValue, float.MaxValue, float.MaxValue };
        hi = new[] { float.MinValue, float.MinValue, float.MinValue };
        for (int i = 0; i < m.Positions.Length; i++)
        {
            Assert.True(float.IsFinite(m.Positions[i]) && float.IsFinite(m.Normals[i]));
            lo[i % 3] = Math.Min(lo[i % 3], m.Positions[i]);
            hi[i % 3] = Math.Max(hi[i % 3], m.Positions[i]);
        }
    }

    static void AssertClosed(ObjectMesh m, string what)
    {
        var edges = new HashSet<long>();
        double volume = 0;
        for (int t = 0; t < m.Indices.Length; t += 3)
        {
            int a = m.Indices[t], b = m.Indices[t + 1], c = m.Indices[t + 2];
            Assert.True(a != b && b != c && a != c, what + " has a degenerate triangle");
            Assert.True(edges.Add((long)a << 32 | (uint)b) && edges.Add((long)b << 32 | (uint)c) && edges.Add((long)c << 32 | (uint)a), what + " repeats a directed edge");
            float ax = m.Positions[3 * a], ay = m.Positions[3 * a + 1], az = m.Positions[3 * a + 2];
            float bx = m.Positions[3 * b], by = m.Positions[3 * b + 1], bz = m.Positions[3 * b + 2];
            float cx = m.Positions[3 * c], cy = m.Positions[3 * c + 1], cz = m.Positions[3 * c + 2];
            volume += ax * (by * cz - bz * cy) - ay * (bx * cz - bz * cx) + az * (bx * cy - by * cx);
        }
        foreach (var e in edges) Assert.True(edges.Contains((e & 0xFFFFFFFFL) << 32 | (uint)(e >> 32)), what + " has an open edge");
        Assert.True(volume > 0, what + " faces inward");
    }

    [Fact]
    public void RootedLogsCarryPlateAndPitAndSawnEndsStayFlat()
    {
        ulong k = ObjectMeshes.Key("windthrow", 0, 2);
        var rooted = ObjectMeshes.Build(ObjectPart.Log, k, 0, 0.12f, ObjectPart.EndsRooted);
        var torn = ObjectMeshes.Build(ObjectPart.Log, k, 0, 0.12f, ObjectPart.EndsTorn);
        Assert.Contains(Enumerable.Range(0, rooted.VertexCount), i => rooted.Tones[4 * i] == 3f);
        Assert.Contains(Enumerable.Range(0, rooted.VertexCount), i => rooted.Tones[4 * i] == 4f);
        Assert.DoesNotContain(Enumerable.Range(0, torn.VertexCount), i => torn.Tones[4 * i] >= 3f);
        ObjectMeshes.RootPlate(k, out float rp, out float yc, out float thick);
        float top = 0;
        for (int i = 0; i < rooted.VertexCount; i++) top = Math.Max(top, rooted.Positions[3 * i + 1]);
        Assert.InRange(top, 0.5f + 0.5f * (yc + 0.6f * rp), 0.5f + 0.5f * (yc + 1.3f * rp));
        Assert.InRange(thick, 0.8f, 1.4f);
        var sawn = ObjectMeshes.Build(ObjectPart.Stump, k, 0, 1.11f, ObjectPart.EndsSawn);
        Assert.All(Enumerable.Range(0, sawn.VertexCount).Where(i => sawn.Tones[4 * i] == 2f), i => Assert.Equal(0f, sawn.Tones[4 * i + 2]));
    }

    [Fact]
    public void PartEndsAreValidatedPerShape()
    {
        var lib = new ObjectLibrary();
        lib.Kinds.Add(new ObjectKind { Id = "static", Lods = 3, LodPixels = RisingLods });
        lib.Objects.Add(new ObjectDef { Id = "a", Key = 1, Kind = "static", Parts = { new ObjectPart { Id = "p", Shape = ObjectPart.Rock, Ends = ObjectPart.EndsTorn } } });
        lib.Objects.Add(new ObjectDef { Id = "b", Key = 2, Kind = "static", Parts = { new ObjectPart { Id = "p", Shape = ObjectPart.Stump, Ends = ObjectPart.EndsRooted } } });
        lib.Objects.Add(new ObjectDef { Id = "c", Key = 3, Kind = "static", Parts = { new ObjectPart { Id = "p", Shape = ObjectPart.Log, Ends = ObjectPart.EndsSnapped } } });
        lib.Objects.Add(new ObjectDef { Id = "d", Key = 4, Kind = "static", Parts = { new ObjectPart { Id = "p", Shape = ObjectPart.Log, Ends = 9 } } });
        lib.Objects.Add(new ObjectDef { Id = "e", Key = 5, Kind = "static", Parts = { new ObjectPart { Id = "p", Shape = ObjectPart.Log, Ends = ObjectPart.EndsRooted } } });
        var errors = ObjectLibrary.Validate(lib);
        Assert.Contains(errors, e => e.StartsWith("a: part p ends belong only", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("b: part p rooted", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("c: part p snapped", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("d: part p has unknown ends", StringComparison.Ordinal));
        Assert.DoesNotContain(errors, e => e.StartsWith("e:", StringComparison.Ordinal));
        var wind = Objects.Objects.First(o => o.Id == "windthrow");
        Assert.Equal(ObjectPart.EndsRooted, wind.Parts[0].Ends);
        var snapped = Objects.Objects.First(o => o.Id == "snapped-tree");
        Assert.Equal(ObjectPart.EndsSnapped, snapped.Parts[0].Ends);
        Assert.Equal(ObjectPart.EndsAuto, snapped.Parts[1].Ends);
    }

    [Fact]
    public void FoliageMeshesFitUnitBoundsAndCarryLeafAndWindData()
    {
        string F(float v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains($"return {F(ObjectFoliage.CutBase)} + {F(ObjectFoliage.CutRise)} * saturate((ao - {F(ObjectFoliage.CutFrom)}) * {F(ObjectFoliage.CutSlope)}) * ({F(ObjectFoliage.CutFlat)} + {F(ObjectFoliage.CutVary)} * j);",
            File.ReadAllText(Path.Combine(Root, "..", "unity", "Assets", "Game", "Resources", "Foliage.shader")));
        for (int shape = ObjectPart.Shrub; shape <= ObjectPart.Conifer; shape++)
            for (int lod = 0; lod < 3; lod++)
            {
                var m = ObjectMeshes.Build(shape, ObjectMeshes.Key("bush", 0, 3), lod);
                float cover = ObjectFoliage.Cover(m) / ObjectFoliage.Cover(ObjectMeshes.Build(shape, ObjectMeshes.Key("bush", 0, 3), 0));
                Assert.True(cover > 0.9f && cover < 1.1f, $"shape {shape} level {lod} shows {cover:F2} of the full plant's cover");
                Assert.Equal(4 * m.VertexCount, m.Uvs.Length);
                Assert.Equal(4 * m.VertexCount, m.Winds.Length);
                float maxY = 0, maxR = 0;
                int leaves = 0;
                for (int v = 0; v < m.VertexCount; v++)
                {
                    float x = m.Positions[3 * v], y = m.Positions[3 * v + 1], z = m.Positions[3 * v + 2];
                    maxY = Math.Max(maxY, y);
                    maxR = Math.Max(maxR, (float)Math.Sqrt(x * x + z * z));
                    if (m.Uvs[4 * v + 3] > 0.5f) leaves++;
                    Assert.InRange(m.Winds[4 * v], 0f, 1.5f);
                }
                Assert.InRange(maxY, 0.45f, lod == 0 ? 1.05f : 1.3f);
                Assert.InRange(maxR, 0.1f, lod == 0 ? 0.55f : 0.8f);
                Assert.True(leaves > 0);
            }
        Assert.Null(ObjectMeshes.Build(ObjectPart.Rock, ObjectMeshes.Key("boulder", 0, 1), 0).Uvs);
    }

    [Fact]
    public void FullyThinnedLeafCardsLandOnTheNextLodCards()
    {
        for (int shape = ObjectPart.Shrub; shape <= ObjectPart.Conifer; shape++)
            for (int lod = 0; lod < 2; lod++)
            {
                var key = ObjectMeshes.Key("tree", 0, 5);
                var m = ObjectMeshes.Build(shape, key, lod);
                var n = ObjectMeshes.Build(shape, key, lod + 1);
                var next = new List<int>();
                for (int v = 0; v < n.VertexCount; v++) if (n.Uvs[4 * v + 3] > 0.5f) next.Add(v);
                int kept = 0, dropped = 0;
                for (int v = 0; v < m.VertexCount; v++)
                {
                    float s = m.Pivots[4 * v + 3];
                    if (m.Uvs[4 * v + 3] < 0.5f) { Assert.Equal(1f, s); continue; }
                    if (s < 1) { Assert.InRange(s, 0f, 1f); dropped++; continue; }
                    int w = next[kept++];
                    for (int c = 0; c < 3; c++)
                    {
                        float at = m.Pivots[4 * v + c];
                        Assert.Equal(n.Positions[3 * w + c], at + s * (m.Positions[3 * v + c] - at), 3);
                    }
                }
                Assert.Equal(next.Count, kept);
                Assert.True(dropped > kept);
            }
    }

    [Fact]
    public void InteractiveRemovalIsValidatedRecordedPerChunkAndClearsColumns()
    {
        var host = Chunked.Value.Place.Field;
        int stoneDef = Objects.Objects.FindIndex(d => d.Id == "loose-stone"), woodDef = Objects.Objects.FindIndex(d => d.Id == "brushwood");
        ObjectInstance stone = default, wood = default, plain = default;
        bool hasStone = false, hasWood = false, hasPlain = false;
        for (int cz = 0; cz < host.ChunksAcross && !(hasStone && hasWood && hasPlain); cz++)
            for (int cx = 0; cx < host.ChunksAcross; cx++)
                foreach (var o in host.Chunk(cx, cz))
                {
                    if (!hasStone && o.Def == stoneDef) { stone = o; hasStone = true; }
                    if (!hasWood && o.Def == woodDef) { wood = o; hasWood = true; }
                    if (!hasPlain && !Objects.IsInteractive(o.Def)) { plain = o; hasPlain = true; }
                }
        Assert.True(hasStone && hasWood && hasPlain);

        var deltas = new ObjectDeltas();
        Assert.Equal(RemoveResult.OutOfReach, deltas.TryRemove(host, stone.Id, stone.X + 20, stone.Y, stone.Z, out _));
        Assert.Equal(RemoveResult.NotInteractive, deltas.TryRemove(host, plain.Id, plain.X, plain.Y, plain.Z, out _));
        int across = host.ChunksAcross;
        Assert.Equal(RemoveResult.NoChunk, deltas.TryRemove(host, ObjectIds.Make(across * across, Objects.Objects[stoneDef].Key, 0), 0, 0, 0, out _));
        Assert.Equal(RemoveResult.NoObject, deltas.TryRemove(host, ObjectIds.Make(ObjectIds.Chunk(stone.Id), Objects.Objects[stoneDef].Key, 1 << 20), stone.X, stone.Y, stone.Z, out _));
        Assert.Equal(RemoveResult.NoObject, deltas.TryRemove(host, ObjectIds.Make(0, ObjectIds.MaxKey, 0), 0, 0, 0, out _));
        Assert.Equal(0, deltas.Count);

        Assert.True(deltas.Nearest(host, stone.X + 0.5f, stone.Y, stone.Z, out ulong near));
        Assert.True(Objects.IsInteractive(Objects.DefOf(near)));
        Assert.Equal(RemoveResult.Ok, deltas.TryRemove(host, stone.Id, stone.X + 1, stone.Y, stone.Z, out var got));
        Assert.Equal(stone, got);
        Assert.Equal(RemoveResult.AlreadyRemoved, deltas.TryRemove(host, stone.Id, stone.X, stone.Y, stone.Z, out _));
        Assert.False(deltas.Nearest(host, stone.X, stone.Y, stone.Z, out ulong again) && again == stone.Id);

        var other = host.Fresh();
        var table = ColumnRegions.For(other);
        table.Put(ColumnRegion.Build(other, ObjectIds.Chunk(wood.Id)));
        var cols = new List<ObjectColumn>();
        host.ColumnsOf(wood, cols);
        Assert.NotEmpty(cols);
        Assert.Equal(cols.Count, table.Slots[ObjectIds.Chunk(wood.Id)].Alive(wood.Id));
        float before = Obstacles.Top(table, cols[0].X, cols[0].Z, 0.05f, cols[0].Bottom, cols[0].Top);
        Assert.True(before >= cols[0].Top);
        Assert.Equal(RemoveResult.Ok, deltas.TryRemove(host, wood.Id, wood.X, wood.Y, wood.Z, out var woodGot));
        Assert.Equal(cols.Count, table.Kill(woodGot.Id));
        Assert.Equal(0, table.Slots[ObjectIds.Chunk(wood.Id)].Alive(wood.Id));
        Assert.Equal(0, table.Kill(woodGot.Id));

        var client = new ObjectDeltas();
        foreach (int chunk in deltas.Chunks)
            foreach (ulong id in deltas.InChunk(chunk))
            {
                Assert.Equal(chunk, ObjectIds.Chunk(id));
                Assert.True(client.Apply(id));
                Assert.True(ObjectDeltas.TryFind(other, id, out var mirror));
                Assert.True(id == stone.Id ? mirror.Equals(stone) : mirror.Equals(wood));
            }
        Assert.False(client.Apply(stone.Id));
        Assert.Equal(2, client.Count);
        Assert.True(client.Removed(stone.Id) && client.Removed(wood.Id));
    }

    [Fact]
    public void WalkingStepsOntoLowRocksAndStopsAtTallOnes()
    {
        var flat = new FlatGround();
        var none = default(NoEdits);
        var cols = ColumnRegions.Whole(new List<ObjectColumn>
        {
            new ObjectColumn { X = 5, Z = 0, R = 0.6f, Bottom = 0, Top = 0.5f },
            new ObjectColumn { X = 5, Z = 10, R = 0.8f, Bottom = 0, Top = 2.5f },
        });
        float x = 3, y = 0, z = 0;
        for (int k = 0; k < 20; k++) Walk.Step(flat, none, cols, 1, ref x, ref y, ref z, 0.1f, 0, 1);
        Assert.Equal(0.5f, y, 3);
        x = 3; y = 0; z = 10;
        for (int k = 0; k < 40; k++) Walk.Step(flat, none, cols, 1, ref x, ref y, ref z, 0.1f, 0, 1);
        Assert.True(x < 5 - 0.8f - Walk.Radius + 0.15f && y == 0, $"walked to {x:F2},{y:F2}");
        foreach (float yaw in new[] { 0f, 0.4f, 1.2f, 2.3f, 4f, 5.5f })
            foreach (float off in new[] { -0.99f, -0.6f, -0.15f, 0.15f, 0.6f, 0.99f })
            {
                float ux = MathF.Sin(yaw), uz = MathF.Cos(yaw), reach = 0.8f + Walk.Radius, stride = 0.18f;
                x = 5 - 3 * ux + off * reach * uz; y = 0; z = 10 - 3 * uz - off * reach * ux;
                for (int k = 0; k < 60; k++)
                {
                    Walk.Step(flat, none, cols, 1, ref x, ref y, ref z, stride * ux, stride * uz, 1);
                    Assert.True((x - 5) * (x - 5) + (z - 10) * (z - 10) >= reach * reach - 1e-3f && y == 0, $"yaw {yaw} offset {off}: inside the rock at {x:F2},{y:F2},{z:F2}");
                }
                float on = (x - 5) * ux + (z - 10) * uz;
                Assert.True(on > 5.5f, $"yaw {yaw} offset {off}: got only {on:F2} m past the rock");
            }
        x = 3; y = 0; z = 10;
        for (int k = 0; k < 40; k++) Walk.Step(flat, none, 1, ref x, ref y, ref z, 0.1f, 0, 1);
        Assert.True(x > 6.5f);

        const float gap = 1.5f, half = 0.3f;
        foreach (float under in new[] { Walk.Height - 0.05f, gap, Walk.Height + 0.05f })
        {
            cols = ColumnRegions.Whole(new List<ObjectColumn> { new ObjectColumn { X = 5, Z = 0, R = half, Bottom = under, Top = under + 1 } });
            x = 3; y = 0; z = 0;
            for (int k = 0; k < 40; k++) Walk.Step(flat, none, cols, 1, ref x, ref y, ref z, 0.1f, 0, 1);
            Assert.True(y == 0 && (under < Walk.Height ? x < 5 - half - Walk.Radius + 0.01f : x > 6.5f), $"a part {under:F2} m up: walked to {x:F2},{y:F2}");
            Assert.Equal(under, Walk.Overhead(cols, 5, 0, 0));
            Assert.Equal(float.PositiveInfinity, Walk.Overhead(cols, 5, 0, half + Walk.Radius));
        }
        cols = ColumnRegions.Whole(new List<ObjectColumn>
        {
            new ObjectColumn { X = 5, Z = 0, R = half, Bottom = gap, Top = 3 },
            new ObjectColumn { X = 6.2f, Z = 0, R = half, Bottom = 0, Top = 3 },
        });
        foreach (var (ux, uz) in new[] { (1f, 0f), (-1f, 0f), (0f, 1f), (0.6f, 0.8f) })
        {
            x = 5; y = 0; z = 0;
            for (int k = 0; k < 40; k++) Walk.Step(flat, none, cols, 1, ref x, ref y, ref z, 0.1f * ux, 0.1f * uz, 1);
            float wall = (x - 6.2f) * (x - 6.2f) + z * z, reach = half + Walk.Radius;
            Assert.True(y == 0 && wall >= reach * reach - 1e-3f, $"heading {ux},{uz}: walked into the wall at {x:F2},{y:F2},{z:F2}");
            Assert.True(ux == 1 || (x - 5) * (x - 5) + z * z > 4, $"heading {ux},{uz}: held under the part at {x:F2},{y:F2},{z:F2}");
        }

        const float long_ = 1f, wide = 0.5f, c30 = 0.8660254f, s30 = 0.5f;
        ColumnRegions Box(float bottom, float top) => ColumnRegions.Whole(new List<ObjectColumn> { new ObjectColumn { X = 5, Z = 0, R = ObjectColumn.Box(long_, wide, c30, s30), Bottom = bottom, Top = top } });
        (float Along, float Across) In(float px, float pz) => ((px - 5) * c30 + pz * s30, pz * c30 - (px - 5) * s30);
        float Off(float px, float pz)
        {
            var (a, b) = In(px, pz);
            float ox = Math.Max(0, Math.Abs(a) - long_), oz = Math.Max(0, Math.Abs(b) - wide);
            return MathF.Sqrt(ox * ox + oz * oz);
        }
        cols = Box(0, 2.5f);
        for (int turn = 0; turn < 16; turn++)
            foreach (float off in new[] { -0.9f, -0.4f, 0.07f, 0.5f, 0.95f })
            {
                float ux = MathF.Cos(turn * MathF.PI / 8), uz = MathF.Sin(turn * MathF.PI / 8);
                x = 5 - 3 * ux - off * uz; y = 0; z = -3 * uz + off * ux;
                for (int k = 0; k < 60; k++)
                {
                    Walk.Step(flat, none, cols, 1, ref x, ref y, ref z, 0.12f * ux, 0.12f * uz, 1);
                    Assert.True(Off(x, z) >= Walk.Radius - 0.005f && y == 0, $"turn {turn} offset {off}: inside the box at {x:F2},{y:F2},{z:F2}");
                }
            }
        float side = wide + Walk.Radius + 0.01f;
        x = 5 - 2 * c30 - side * s30; y = 0; z = -2 * s30 + side * c30;
        for (int k = 0; k < 40; k++) Assert.True(Walk.Step(flat, none, cols, 1, ref x, ref y, ref z, 0.1f * c30, 0.1f * s30, 1));
        Assert.Equal(2f, In(x, z).Along, 2);
        x = 5 - 2 * c30 - side * s30; z = -2 * s30 + side * c30;
        for (int k = 0; k < 60; k++) Walk.Step(flat, none, cols, 1, ref x, ref y, ref z, 0.1f * (c30 + 0.3f * s30), 0.1f * (s30 - 0.3f * c30), 1);
        Assert.True(In(x, z).Along > 2, $"held at the long side at {x:F2},{z:F2}");
        foreach (float under in new[] { Walk.Height - 0.05f, Walk.Height + 0.05f })
        {
            cols = Box(under, under + 1);
            x = 3; y = 0; z = 0;
            for (int k = 0; k < 40; k++) Walk.Step(flat, none, cols, 1, ref x, ref y, ref z, 0.1f, 0, 1);
            Assert.True(y == 0 && (under < Walk.Height ? Off(x, z) >= Walk.Radius - 0.005f : x > 6.5f && z == 0), $"a box {under:F2} m up: walked to {x:F2},{y:F2},{z:F2}");
            Assert.Equal(under, Walk.Overhead(cols, 5 + 0.95f * c30 - 0.45f * s30, 0, 0.95f * s30 + 0.45f * c30));
        }
        cols = Box(0, 0.5f);
        x = 3; y = 0; z = 0;
        for (int k = 0; k < 20; k++) Walk.Step(flat, none, cols, 1, ref x, ref y, ref z, 0.1f, 0, 1);
        Assert.Equal(0.5f, y, 3);
        foreach (var (a, b) in new[] { (0.95f, 0.45f), (-0.95f, 0.45f), (0.95f, -0.45f), (0f, 0f) })
            Assert.Equal(0.5f, Obstacles.Top(cols, 5 + a * c30 - b * s30, a * s30 + b * c30, 0.01f, -1, 1));
        foreach (var (a, b) in new[] { (1.05f, 0f), (0f, 0.55f), (-1.05f, 0f), (0f, -0.55f) })
            Assert.Equal(float.NegativeInfinity, Obstacles.Top(cols, 5 + a * c30 - b * s30, a * s30 + b * c30, 0.01f, -1, 1));
        for (int turn = 0; turn < 64; turn++)
        {
            float c = MathF.Cos(turn * MathF.PI / 32), s = MathF.Sin(turn * MathF.PI / 32);
            var box = new ObjectColumn { R = ObjectColumn.Box(4, 1.5f, c, s) };
            Assert.True(box.IsBox);
            Assert.Equal(MathF.Sqrt(16 + 2.25f), box.Reach, 3);
            foreach (var (a, b) in new[] { (4f, 0f), (-4f, 0f), (0f, 1.5f), (0f, -1.5f), (4f, 1.5f), (-4f, 1.5f) })
                foreach (float at in new[] { 0.99f, 1.01f })
                    Assert.True(box.Touches(at * (a * c - b * s), at * (a * s + b * c), 0.005f) == at < 1, $"turn {turn}: {at} of the way to {a},{b}");
        }
    }

    struct FlatGround : IGroundHeight
    {
        public float HeightAt(float x, float z) => 0;
    }

    [Fact]
    public void RemnantsStandAtTheRockEdgeTheyWereCutFromAndAMovedOneFails()
    {
        var p = Mini.Scarps.With("every kind of remnant", p => new[] { FeatureEdit.Tor, FeatureEdit.Hoodoo, FeatureEdit.Butte }.All(s => p.Edits.Any(e => e.Shape == s)));
        List<string> Faults(TestWorlds.Placed at, params FeatureEdit[] edits)
        {
            var e = new List<string>();
            WorldChecks.CheckRemnants(at.W, at.Detail, edits, at.Field, e);
            return e;
        }
        var clean = Faults(p, p.Edits);
        WorldChecks.CheckBoulders(p.W, p.Detail, new EditGrid(p.Edits, p.W.Config.Size * p.W.Config.CellMeters), clean);
        Assert.True(clean.Count == 0, string.Join("; ", clean));
        Assert.All(p.Edits.Where(x => RockRemnants.Is(x.Shape)), x => Assert.Equal(FeatureEdit.Add, x.Kind));
        var foot = p.Edits.First(x => x.Shape == FeatureEdit.Hoodoo);
        FeatureEdit Moved(FeatureEdit e, float x, float y, float z)
        {
            e.Ax += x; e.Bx += x; e.Ay += y; e.By += y; e.Az += z; e.Bz += z;
            return e;
        }
        float cm = p.W.Config.CellMeters, half = 0.5f * p.W.Config.Size * cm;
        Assert.Contains(Faults(p, Moved(foot, 0f, 40f, 0f)), x => x.Contains("rises above the edge"));
        Assert.Contains(Faults(p, Moved(foot, 100f - foot.Ax, 0f, half - foot.Az)), x => x.Contains("stands at no rock edge"));
        Assert.Contains(Faults(p, Moved(foot, 0.5f * cm - foot.Ax, 0f, 0f)), x => x.Contains("stands in water"));
        var plain = foot;
        plain.W = plain.Coarse = plain.Bed = plain.Above = 0f;
        Assert.Contains(Faults(p, plain), x => x.Contains("is not cut by the beds behind it"));
        var thin = foot;
        thin.D = 4f;
        Assert.Contains(Faults(p, thin), x => x.Contains("is too slender to stand"));
        Assert.Contains(Faults(p, foot, Moved(foot, 0.5f * foot.D, 0f, 0f)), x => x.Contains("shares its foot with another piece"));
        var farm = Mini.DryFarm.With("a town", q => q.Field.TownPlans().Length > 0);
        var town = farm.Field.TownPlans()[0];
        Assert.Contains(Faults(farm, Moved(foot, town.X - foot.Ax, 0f, town.Z - foot.Az)), x => x.Contains("stands in a town, field or road"));
        var stamps = new List<ObjectColumn>();
        foreach (var x in p.Edits.Where(x => RockRemnants.Is(x.Shape)).ToArray())
        {
            stamps.Clear();
            RockRemnants.Outline(x, p.Detail, cm, stamps);
            Assert.True(stamps.Count > 1, $"no ground contact under the {FeatureEdit.ShapeNames[x.Shape]} at {x.Ax:F0},{x.Az:F0}");
        }
        Assert.Contains(p.Edits, b => b.Shape == FeatureEdit.Boulder && p.Edits.Any(x => RockRemnants.Is(x.Shape) && Math.Abs(b.Ax - x.Ax) < x.R + 40f && Math.Abs(b.Az - x.Az) < x.R + 40f));
    }

    [Fact]
    public void TorBasesSitWholeOnGroundAndAPieceOverASlopeFails()
    {
        var p = Mini.Scarps.With("a tor", p => p.Edits.Any(e => e.Shape == FeatureEdit.Tor));
        float cm = p.W.Config.CellMeters;
        Assert.Contains(p.Edits, x => x.Shape == FeatureEdit.Tor);
        var e = new List<string>();
        WorldChecks.CheckLandforms(p.W, p.Detail, p.Edits, e);
        Assert.True(e.Count == 0, string.Join("; ", e));
        int n = p.W.Config.Size, steep = -1;
        float most = 0f;
        for (int y = 2; y < n - 2; y++)
            for (int x = 2; x < n - 2; x++)
            {
                float d = Math.Abs(p.Detail.HeightAt(x + 1, y) - p.Detail.HeightAt(x - 1, y));
                if (d > most) { most = d; steep = y * n + x; }
            }
        float cx = steep % n, cz = steep / n, ground = p.Detail.HeightAt(cx, cz);
        var over = p.Edits.First(x => x.Shape == FeatureEdit.Tor);
        over.Ax = over.Bx = cx * cm;
        over.Az = over.Bz = cz * cm;
        over.By += ground - over.Ay;
        over.Ay = ground;
        Assert.True(RockRemnants.Hangs(p.Detail, over, cm, out var why), $"a tor across a {most:F0} m step over {2 * cm:F0} m stays legal");
        Assert.False(string.IsNullOrEmpty(why));
    }

    [Fact]
    [Trait("Tier", "T3")]
    public void ButtesStandAsFlatToppedSolidOnDryGround()
    {
        var at = Mini.Scarps.With("a butte", p => p.Edits.Any(e => e.Shape == FeatureEdit.Butte));
        var (w, edits) = (at.W, at.Edits);
        int n = w.Config.Size, buttes = 0;
        float cm = w.Config.CellMeters;
        foreach (var e in edits)
        {
            if (e.Shape != FeatureEdit.Butte) continue;
            buttes++;
            Assert.Equal(FeatureEdit.Add, e.Kind);
            int i = (int)(e.Az / cm) * n + (int)(e.Ax / cm);
            Assert.False(w.Sea[i] || w.Water.River(i) || w.Water.Lake(i) >= 0);
            float rise = e.By - e.Ay;
            Assert.InRange(rise, RockRemnants.WideRise * e.D, RockRemnants.MaxRiseM);
            Assert.True(e.Reach(e.Ax, 0.5f * (e.Ay + e.By), e.Az, out var mid) && mid < e.R, "butte core is solid");
            Assert.False(e.Reach(e.Ax, RockRemnants.TopOf(e) + 1f, e.Az, out var top) && top < e.R, "butte cap stays below its top");
            float rim = 1.5f * e.D;
            Assert.False(e.Reach(e.Ax + rim, e.Ay + 0.9f * rise, e.Az, out var side) && side < e.R, "butte walls stand steep above the talus");
        }
        Assert.True(buttes > 0, "no butte");
    }

    [Fact]
    public void SeaStacksStandInSeaAcrossSeaLevelWithAnOpenArch()
    {
        var (w, _, edits, _) = Mini.Isle.With("an arched stack", p => p.Edits.Any(e => e.Shape == FeatureEdit.SeaStack && e.P > 0f));
        int n = w.Config.Size, tall = 0, arches = 0;
        float cm = w.Config.CellMeters;
        var ground = SurfaceDetail.GroundIds(w, edits, 0)[0].Select(SurfaceDetail.GroundKind).ToArray();
        byte coatSand = w.Materials.Surface.CoatGround(w.Materials)[SurfaceDetail.Sand];
        foreach (var e in edits)
        {
            if (e.Shape != FeatureEdit.SeaStack) continue;
            Assert.Equal(FeatureEdit.Add, e.Kind);
            Assert.True(e.Ay < 0f && e.By > 0f, $"stack base {e.Ay} below and top {e.By} above sea level");
            float mx = 0.5f * (e.Ax + e.Bx), mz = 0.5f * (e.Az + e.Bz);
            Assert.True(w.Sea[(int)(mz / cm) * n + (int)(mx / cm)], "stack stands in the sea");
            if (e.By >= SeaStacks.MinRise) tall++;
            if (e.D >= 4f && e.P <= 0f) Assert.False(e.StackOpen(mx, 0.5f * e.By, mz), "stack core is solid");
            Assert.True(e.StackOpen(mx, e.By + e.F + FeatureEdit.StackBand + 1f, mz), "nothing stands above the stack top");
            Assert.NotEqual(coatSand, ground[(int)(mz / cm) * n + (int)(mx / cm)]);
            if (e.P <= 0f) continue;
            arches++;
            Assert.True(SeaStacks.Offshore(w, mx, mz, SeaStacks.ArchReach(e)), "arch stands clear of the cliff");
            Assert.True(e.T + 1.25f * e.P >= 10f, $"arch hole rises {e.T + 1.25f * e.P} m above the sea");
            Assert.True(e.StackOpen(mx, e.T, mz), "arch hole is open at the waterline");
            Assert.False(e.StackOpen(mx, e.T + e.P + 3f, mz), "arch span is solid above the hole");
        }
        Assert.True(tall >= SeaStacks.MinStacks, $"{tall} tall stacks off the cliff");
        Assert.True(arches > 0, "no stack holds an arch");
        var loaded = WorldFile.Read(WorldFile.Write(w), TestWorlds.Biomes, Materials);
        string Stacks(FeatureEdit[] list) => string.Join(" ", list.Where(e => e.Shape == FeatureEdit.SeaStack).Select(e => $"{e.Ax},{e.Az},{e.By}"));
        Assert.Equal(Stacks(edits), Stacks(Features.Rock(loaded, new TerrainDetail(loaded)).Edits));
    }

    [Fact]
    public void CenotesDropToWalkablePools()
    {
        int found = 0;
        var faults = new List<string>();
        foreach (var (name, p) in Mini.Each(Mini.Main, Mini.Vents))
        {
            var cenotes = p.Edits.Where(e => e.Shape == FeatureEdit.Cenote).ToList();
            foreach (var e in cenotes)
            {
                Assert.Equal(FeatureEdit.Carve, e.Kind);
                Assert.InRange(2f * e.D, 2f * Cenotes.MinD, 2f * Cenotes.MaxD);
                Assert.InRange(e.F - e.P, Cenotes.MinDrop, Cenotes.MaxDrop);
            }
            WorldChecks.CheckCenotes(p.W, p.Detail, p.Edits, p.Field, faults);
            Assert.True(faults.Count == 0, $"{name}: {string.Join("; ", faults)}");
            Assert.InRange(cenotes.Count, 0, 1);
            Assert.Equal(cenotes.Count, p.Field.CenotePools().Length);
            found += cenotes.Count;
        }
        Assert.True(found > 1, $"{found} cenotes on the small mainlands and vent islands");
        foreach (ulong seed in new ulong[] { 1, 2 })
        {
            var box = Sandbox.Flat(spanM: 1024 * Sandbox.CellMeters, seed: seed);
            var many = new List<FeatureEdit>();
            Cenotes.Place(box.W, box.Detail, many);
            Assert.InRange(many.Count, 2, 4);
        }
    }

    [Fact]
    public void SlotCanyonsWalkFromMouthToHead()
    {
        var pin = Mini.Dry.With("one to three slot canyons", p => p.Edits.Where(e => e.Shape == FeatureEdit.SlotCanyon).Select(e => e.S).Distinct().Count() is >= 1 and <= 3);
        var (w, detail, edits, field) = (pin.W, pin.Detail, pin.Edits, pin.Field);
        var canyons = edits.Where(e => e.Shape == FeatureEdit.SlotCanyon).GroupBy(e => e.S).ToList();
        Assert.InRange(canyons.Count, 1, 3);
        foreach (var g in canyons)
        {
            float len = 0f, deep = 0f;
            foreach (var e in g)
            {
                Assert.Equal(FeatureEdit.Carve, e.Kind);
                Assert.InRange(2f * e.W, 2f * SlotCanyons.MinW, 2f * SlotCanyons.MaxW);
                len += MathF.Sqrt((e.Bx - e.Ax) * (e.Bx - e.Ax) + (e.Bz - e.Az) * (e.Bz - e.Az));
                deep = MathF.Max(deep, e.P - e.Ay);
            }
            Assert.InRange(len, SlotCanyons.MinLen, SlotCanyons.MaxLen);
            Assert.InRange(deep, SlotCanyons.MinDepth, SlotCanyons.MaxDepth + 1f);
        }
        var faults = new List<string>();
        WorldChecks.CheckSlotCanyons(w, detail, edits, field, faults);
        Assert.Empty(faults);
    }

    [Fact]
    public void BouldersLeaveNoFootGap()
    {
        var box = Sandbox.Island(spanM: 1080f, land: (x, z) => Sandbox.BaseM + 8f * (float)(Math.Sin(x / 70f) * Math.Cos(z / 50f)));
        var edits = box.Place.Edits;
        Assert.Contains(edits, x => x.Shape == FeatureEdit.Boulder);
        var e = new List<string>();
        WorldChecks.CheckBoulders(box.W, box.Detail, new EditGrid(edits, box.Span), e);
        Assert.Empty(e);
        var field = box.Place.Field;
        var (stamps, own, ids) = (new List<ObjectColumn>(), new List<ObjectColumn>(), new List<int>());
        for (int c = 0; c < field.ChunksAcross * field.ChunksAcross; c++) field.EditContacts(c % field.ChunksAcross, c / field.ChunksAcross, ids, stamps);
        foreach (var b in edits.Where(x => x.Shape == FeatureEdit.Boulder)) ObjectField.BoulderOutline(b, box.Detail, box.W.Config.CellMeters, own);
        Assert.Equal(own.Select(c => (c.X, c.Z, c.R)).Order(), stamps.Select(c => (c.X, c.Z, c.R)).Order());
        own.Clear();
        var deep = edits.First(x => x.Shape == FeatureEdit.Boulder);
        deep.Ay = deep.By = -1e3f;
        ObjectField.BoulderOutline(deep, box.Detail, box.W.Config.CellMeters, own);
        Assert.Empty(own);
        var steep = Sandbox.Slope(52f);
        float cm = steep.W.Config.CellMeters, x = 0.5f * steep.Span, z = 0.5f * steep.Span, ground = ObjectField.GroundAt(steep.Detail, cm, x, z);
        foreach (float r in new[] { 2f, 3f, 4f })
        {
            float y = ground - 0.9f * r;
            Assert.Null(WorldChecks.BoulderStampFault(steep.Detail, cm, new FeatureEdit { Kind = FeatureEdit.Add, Shape = FeatureEdit.Boulder, R = r, N = ObjectField.BoulderRelief * r, Ax = x, Ay = y, Az = z, Bx = x, By = y, Bz = z }));
        }
    }

    static bool Sparse(string biome) => biome is "desert" or "wetland" or "mangrove";

    [Fact]
    public void TalusGathersAtCliffFeetAndDryOrWetLandStaysSparse()
    {
        var pin = Mini.DryHills.With("cliffs that dropped slabs, and both dry or wet land and other land", p => p.Edits.Any(e => e.Shape == FeatureEdit.Slabs) && Enumerable.Range(0, p.W.Height.Length).Where(i => p.W.Biome[i] >= 0).Select(i => Sparse(p.W.BiomeIds[p.W.Biome[i]])).Distinct().Count() == 2);
        var (w, _, _, field) = pin;
        int n = w.Config.Size, talus = Objects.Objects.FindIndex(o => o.Id == "talus"), rock = Objects.Objects.FindIndex(o => o.Id == "small-rock");
        var pl = Objects.Objects[talus].Placement;
        var perDef = new int[Objects.Objects.Count];
        int talusFoot = 0, rockFoot = 0, rockSparse = 0, rockDense = 0, a = field.ChunksAcross;
        var found = new ObjectInstance[a * a][];
        Parallel.For(0, a * a, c => found[c] = field.ChunkOf(c % a, c / a, talus).Concat(field.ChunkOf(c % a, c / a, rock)).ToArray());
        foreach (var o in found.SelectMany(f => f))
        {
            perDef[o.Def]++;
            if (o.Def == talus && field.Foot(pl, o.X, o.Z)) talusFoot++;
            if (o.Def != rock) continue;
            if (field.Foot(pl, o.X, o.Z)) rockFoot++;
            int gx = Math.Min(n - 1, (int)(o.X / w.Config.CellMeters + 0.5f)), gz = Math.Min(n - 1, (int)(o.Z / w.Config.CellMeters + 0.5f));
            string b = w.BiomeIds[w.Biome[gz * n + gx]];
            if (Sparse(b)) rockSparse++; else rockDense++;
        }
        int sparseCells = 0, denseCells = 0;
        for (int i = 0; i < n * n; i++)
        {
            if (w.Biome[i] < 0) continue;
            string b = w.BiomeIds[w.Biome[i]];
            if (Sparse(b)) sparseCells++; else denseCells++;
        }
        var report = $"talus {perDef[talus]}, small-rock {perDef[rock]}; world {pin.Seed}; talus at feet {talusFoot}, small rocks at feet {rockFoot}, sparse {rockSparse}/{sparseCells} dense {rockDense}/{denseCells}";
        Assert.True(perDef[talus] > 1000, report);
        Assert.True(talusFoot * 2 > perDef[talus] * 0.35f * 2 && talusFoot * (double)perDef[rock] > 5.0 * rockFoot * perDef[talus], report);
        Assert.True(rockSparse / (double)sparseCells < 0.4 * rockDense / denseCells, report);
    }

    [Fact]
    public void RiverBanksGrowReedsBarsDriftAndWetStones()
    {
        var field = Mini.Main.At(1).Field;
        var ids = new[] { "reeds", "driftwood", "drift-root", "river-gravel", "river-cobble", "wet-stone" };
        int a = field.ChunksAcross;
        var seen = ids.Select(id => Objects.Objects.FindIndex(o => o.Id == id)).ToDictionary(d => d, d => Enumerable.Range(0, a * a).AsParallel().Any(c => field.ChunkOf(c % a, c / a, d).Length > 0));
        foreach (var id in ids) Assert.True(seen[Objects.Objects.FindIndex(o => o.Id == id)], id + " never placed");
    }

    [Fact]
    public void ChunkOfMatchesChunkFilteredByDef()
    {
        var box = Chunked.Value;
        var p = box.Place;
        var part = new ObjectField(box.W, box.Detail, p.Edits, Objects) { Spread = p.Field.Spread };
        int a = part.ChunksAcross, defs = Objects.Objects.Count;
        var bad = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(0, (a * a + 6) / 7, k =>
        {
            int c = k * 7, cx = c % a, cz = c / a;
            var all = p.Field.Chunk(cx, cz);
            for (int d = 0; d < defs; d++)
                if (!all.Where(o => o.Def == d).SequenceEqual(part.ChunkOf(cx, cz, d))) bad.Add($"{cx},{cz} {Objects.Objects[d].Id}");
        });
        Assert.Empty(bad.Take(20));
    }

    [Fact]
    public void MeshBakeReadsBackWhatWasBuiltAndRejectsOtherCode()
    {
        static byte[] Woven(ObjectMesh m)
        {
            var s = new MemoryStream();
            using var w = new BinaryWriter(s);
            for (int v = 0; v < m.VertexCount; v++)
            {
                foreach (var a in new[] { m.Positions, m.Normals }) for (int c = 0; c < 3; c++) w.Write(a[3 * v + c]);
                foreach (var a in new[] { m.Tones, m.Uvs, m.Uvs == null ? null : m.Winds }) for (int c = 0; a != null && c < 4; c++) w.Write(a[4 * v + c]);
                for (int c = 0; m.Uvs != null && c < 4; c++) w.Write(NoiseTextures.ToHalf(m.Pivots[4 * v + c]));
            }
            foreach (int i in m.Indices) if (m.VertexCount > 65535) w.Write(i); else w.Write((ushort)i);
            return s.ToArray();
        }
        static byte[] Slice(MeshBake? bake, PackedPart p, int l)
        {
            var bytes = new byte[p.Lods[l].Bytes];
            Assert.True(MeshBake.Read(bake, p, l, bytes.AsSpan(0, (int)p.Lods[l].VertexBytes), bytes.AsSpan((int)p.Lods[l].VertexBytes)));
            return bytes;
        }
        static byte[] Stored(IEnumerable<PackedPart> rows, MeshBake? old)
        {
            var s = new MemoryStream();
            MeshBake.Write(s, 7, rows, old);
            return s.ToArray();
        }
        static (PackedPart[] held, long rebuilt) Held(MeshBake? bake, List<(ObjectPart, ulong)> parts)
        {
            PackedPart[] held = [];
            long rebuilt = Fallbacks.Measure(() => held = MeshBake.Held(bake, parts, int.MaxValue))[Fallbacks.MeshRebuilt];
            return (held, rebuilt);
        }
        var few = new ObjectLibrary { Objects = Objects.Objects.Where(o => o.Id is "small-rock" or "fallen-slab" or "wildflowers-yellow" or "market-stall" or "crate" or "great-mushroom").ToList() };
        void SameShapes(MeshBake? file, long missing)
        {
            var got = new PartShapes();
            Assert.Equal(missing, Fallbacks.Measure(() => got = MeshBake.Shapes(file, few))[Fallbacks.ShapeRebuilt]);
            Assert.All(typeof(PartShapes).GetFields(), f => Assert.Equal(f.GetValue(PartShapes.Of(few)), f.GetValue(got)));
        }
        var parts = MeshBake.Parts(few);
        var (built, rebuilt) = Held(null, parts);
        Assert.Equal(parts.Count, rebuilt);
        Assert.Equal([0, 1, 2], built.Select(p => p.Lods[0].Uvs).Distinct().Order());
        var bytes = Stored(built, null);
        Assert.Null(MeshBake.Open(new MemoryStream(bytes), 8));
        Assert.Null(MeshBake.Open(new MemoryStream(bytes[..^1]), 7));
        using var bake = MeshBake.Open(new MemoryStream(bytes), 7)!;
        var (read, missed) = Held(bake, parts);
        Assert.Equal(0, missed);
        for (int k = 0; k < parts.Count; k++)
            for (int l = 0; l < MeshBake.Lods; l++)
            {
                var woven = Woven(ObjectMeshes.Build(parts[k].part, parts[k].key, l));
                Assert.Equal(woven, Slice(null, built[k], l));
                Assert.Equal(woven, Slice(bake, read[k], l));
            }
        Assert.Equal(bytes, Stored(read, bake));
        Assert.All(typeof(PartShape).GetFields().Where(f => f.FieldType.IsArray), f => Assert.Contains(parts, p => f.GetValue(new PartShape(p.part.Shape, p.key)) is Array { Length: > 0 }));
        Assert.Contains(parts, p => new PartShape(p.part.Shape, p.key).Roof.Valid);
        SameShapes(bake, 0);
        SameShapes(null, parts.Count);

        using var less = MeshBake.Open(new MemoryStream(Stored(built.Skip(1), null)), 7)!;
        var (mended, one) = Held(less, parts);
        Assert.Equal(1, one);
        Assert.Equal(bytes, Stored(mended, less));
        SameShapes(less, 1);
        var moved = new ObjectPart { Shape = parts[0].part.Shape, ScaleX = parts[0].part.ScaleX + 1, ScaleY = parts[0].part.ScaleY, ScaleZ = parts[0].part.ScaleZ };
        Assert.Equal(1, Held(bake, [(moved, parts[0].key)]).rebuilt);

        var torn = new MemoryStream();
        torn.Write(bytes);
        torn.Position = 0;
        using var cut = MeshBake.Open(torn, 7)!;
        torn.SetLength(bytes.Length - 1);
        var last = Held(cut, parts).held[^1];
        Assert.False(MeshBake.Read(cut, last, MeshBake.Lods - 1, new byte[last.Lods[^1].VertexBytes], new byte[last.Lods[^1].IndexBytes]));
        torn.SetLength(BakeFile.Head);
        SameShapes(cut, parts.Count);
    }

    [Fact]
    public void IdSpacesNeverOverlapAndAnchorsRoundTrip()
    {
        ulong a = ObjectIds.Anchor(3, -1, 7, 25, 2, 0);
        Assert.True(ObjectIds.IsAnchor(a));
        Assert.False(ObjectIds.IsScatter(a));
        Assert.Equal((3, -1, 7, 25, 2, 0), (ObjectIds.Town(a), ObjectIds.District(a), ObjectIds.Plot(a), ObjectIds.Key(a), ObjectIds.Item(a), ObjectIds.Slot(a)));
        Assert.Equal(-1, ObjectIds.Chunk(a));
        Assert.Equal(0u, ObjectIds.Ordinal(a));
        Assert.NotEqual(a, ObjectIds.Anchor(3, ObjectIds.NoDistrict - 1, 7, 25, 2, 0));
        ulong s = ObjectIds.Make((1 << ObjectIds.ChunkBits) - 1, ObjectIds.MaxKey, -1);
        Assert.True(ObjectIds.IsScatter(s));
        Assert.Equal((ObjectIds.MaxKey, uint.MaxValue, (1 << ObjectIds.ChunkBits) - 1), (ObjectIds.Key(s), ObjectIds.Ordinal(s), ObjectIds.Chunk(s)));
        Assert.Equal(4095u << 20 | 7, ObjectIds.Ordinal(ObjectIds.Make(9, 1, 4095 << 20 | 7)));
        Assert.False(ObjectIds.AnchorFits(0, ObjectIds.NoDistrict, 0, 1, 0, 0));
        Assert.False(ObjectIds.AnchorFits(0, 0, ObjectIds.NoPlot, 1, 0, 0));
        Assert.False(ObjectIds.AnchorFits(1 << ObjectIds.TownBits, 0, 0, 1, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ObjectIds.Anchor(0, 0, 0, 1, 1 << ObjectIds.ItemBits, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ObjectIds.Make(1 << ObjectIds.ChunkBits, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ObjectIds.Make(0, ObjectIds.MaxKey + 1, 0));
        Assert.Throws<ArgumentException>(() => new ObjectDeltas().Apply(a));
        var deltas = new ObjectDeltas();
        Assert.True(deltas.Apply(a, 5));
        Assert.Equal(new[] { a }, deltas.InChunk(5));
    }

    [Fact]
    public void RuntimeIdsComeFromTheirOwnSpace()
    {
        var ids = new RuntimeIds();
        ulong a = ids.Allocate(), b = ids.Allocate();
        Assert.Equal(ObjectIds.RuntimeBit | 1, a);
        Assert.Equal(ObjectIds.RuntimeBit | 2, b);
        Assert.Equal(3UL, ids.Next);
        Assert.Equal(ObjectIds.RuntimeBit | 3, new RuntimeIds(ids.Next).Allocate());
        Assert.True(ObjectIds.IsRuntime(a));
        Assert.False(ObjectIds.IsAnchor(a) || ObjectIds.IsScatter(a));
        Assert.Equal(-1, ObjectIds.Chunk(a));
        Assert.Equal(-1, Objects.DefOf(a));
        Assert.Throws<ArgumentOutOfRangeException>(() => ObjectIds.Runtime(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ObjectIds.Runtime(ObjectIds.RuntimeBit));
    }
}
