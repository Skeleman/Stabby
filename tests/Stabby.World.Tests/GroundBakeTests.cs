using System.Collections.Generic;
using Stabby.Lint;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Terrain")]
[Trait("Area", "Materials")]
public class GroundBakeTests : IClassFixture<GroundBakeTests.Bakes>
{
    public sealed class Bakes
    {
        public Bakes() => _ = Baked.Value;
    }

    static readonly Lazy<(TestWorlds.Placed Live, GroundBake Bake, TerrainDetail Detail, byte[] File)> Baked = new(() =>
    {
        var p = HillTownByBogs().Place;
        var g = GroundBake.Run(p.W, 77, true, out var detail, 1, SpawnX(p.W), SpawnX(p.W));
        g.View.Key = 78;
        return (p, g, detail, WorldFile.Write(p.W, 9, 5, g));
    });

    static TestWorlds.Placed Live => Baked.Value.Live;

    static Sandbox HillTownByBogs()
    {
        const float degrees = 8f, pond = 90f, radius = 80f, riseM = 530f;
        float grade = MathF.Tan(degrees * MathF.PI / 180f);
        var bogs = new RegionSketch { Biome = "wetland", X = 1080f / Sandbox.CellMeters, Y = 900f / Sandbox.CellMeters, Radius = 280f / Sandbox.CellMeters };
        var box = Sandbox.Ground((x, z) =>
        {
            float d = MathF.Sqrt((x - pond) * (x - pond) + (z - pond) * (z - pond)) / radius;
            return Sandbox.BaseM + Math.Clamp(x - pond - radius, 0f, riseM) * grade - 4f * MathF.Max(0f, 1f - d * d);
        }, "temperate-forest", spanM: 1440f, regions: [bogs]);
        box.W.Sketch.Landmarks.Add(new LandmarkSketch { Kind = "town", X = 400f / Sandbox.CellMeters, Y = 300f / Sandbox.CellMeters });
        return box;
    }

    [Fact]
    public void PlayLoadRunsNoGenerationStage()
    {
        var file = Baked.Value.File;
        var materials = Live.W.Materials;
        int steps = 0;
        var ran = GenerationOnly.Measure(() =>
        {
            var w = WorldFile.Read(file, TestWorlds.Biomes, materials);
            w.SketchOnDemand(true);
            var g = w.Bake.Ground;
            var detail = new TerrainDetail(w, g.Detail);
            var view = ViewBake.Held(g.View, 78);
            var water = new TileAtlas(w.Config.Size, w.Config.CellMeters, view.WaterTable);
            ViewBake.Beach(water, view.Water, out _);
            ViewBake.Bare(water, view.Water, w.Height, g.Detail.Bare, out _);
            SurfaceDetail.GroundTiles(w, g.Edits, 3);
            BiomeBorder.Codes(w);
            SurfaceDetail.RockTones(g.Detail.RockBlocks, w.Config.Size, materials, out _);
            w.Shed();
            var field = new ObjectField(w, detail, g.Edits, TestWorlds.Objects, g.Discoveries).Adopt(g.Field);
            CreaturePlan.Pools(g.Pools, g.Brooks);
            field.TownPlans();
            field.Roads();
            field.Discoveries();
            int a = field.ChunksAcross;
            for (int k = 0; k < a * a; k++)
                foreach (var o in field.Chunk(k % a, k / a))
                {
                    field.ContactField(o);
                    if (o.Def == field.GradeStepDef()) steps++;
                }
        }).Distinct().ToList();
        Assert.True(steps > 0, "no grade steps in the packed chunks");
        var allowed = Linter.ReadAllow(Linter.FindRepo(AppContext.BaseDirectory), new List<string>()).Keys
            .Where(k => k.StartsWith(Linter.LoadKey, StringComparison.Ordinal)).Select(k => k[Linter.LoadKey.Length..]).ToList();
        Assert.Empty(ran.Except(allowed));
        Assert.Empty(allowed.Except(ran));
    }

    [Fact]
    public void StoredGroundMatchesTheLiveStage()
    {
        var (p, g, detail, file) = Baked.Value;
        var loaded = WorldFile.Read(file, TestWorlds.Biomes, p.W.Materials);
        var back = loaded.Bake.Ground;
        Assert.Equal(5, loaded.Bake.Mound);
        Assert.Equal(WorldChunks.Checksums(p.W), loaded.Bake.Sums);
        Assert.Equal(77UL, back.Key);
        Assert.NotEqual(0, loaded.Shore.Count);
        var beach = WaterQuery.BeachGrid(loaded);
        var shore = loaded.Shore;
        loaded.Shore = null;
        Assert.Equal(WaterQuery.BeachGrid(loaded), beach);
        loaded.Shore = shore;
        Assert.Equal(g.Write(), back.Write());
        (back.Field.Tolls, back.Field.Barriers) = (new[] { new ObjectInstance { Id = 1, Def = 2, X = 3 } }, new[] { new ObjectInstance { Id = 4, Def = 5, X = 6 } });
        back.Field.OasisPools = [1, 2, 3, 4, 5, 6];
        var bytes = back.Write();
        var tolled = GroundBake.Read(bytes, 0, bytes.Length).Field;
        Assert.Equal(back.Field.Tolls, tolled.Tolls);
        Assert.Equal(back.Field.Barriers, tolled.Barriers);
        Assert.Equal(back.Field.OasisPools, tolled.OasisPools);
        Assert.NotEmpty(g.Pools);
        Assert.Equal(g.Pools, back.Pools);
        Assert.Equal(p.Edits.Length, back.Edits.Length);
        Assert.Equal(p.Roads, back.Roads);
        Assert.Equal(g.Field.Plans.Length, back.Field.Plans.Length);
        Assert.Contains(g.Field.Plans, t => t.Plots.Length > 0);
        for (int t = 0; t < g.Field.Plans.Length; t++)
        {
            Assert.Equal(g.Field.Plans[t].Plots, back.Field.Plans[t].Plots);
            Assert.Equal(g.Field.Plans[t].MemberDistricts, back.Field.Plans[t].MemberDistricts);
            Assert.Equal(g.Field.Plans[t].PlotDistricts, back.Field.Plans[t].PlotDistricts);
        }
        var stored = new TerrainDetail(loaded, back.Detail);
        Assert.Equal(detail.Cells.AmpCount, stored.Cells.AmpCount);
        for (int i = 0; i < detail.Cells.AmpCount; i++) Assert.Equal(detail.Cells.Amp(i), stored.Cells.Amp(i));
        for (int i = 0; i < p.W.Height.Length; i++) Assert.Equal(detail.Cells.Offset(i), stored.Cells.Offset(i));
        Assert.Equal(detail.Cells.PieceCount, stored.Cells.PieceCount);
        (loaded.Objects, loaded.Sea) = (p.W.Objects, p.W.Sea);
        Assert.Same(back.View, ViewBake.Held(back.View, 78));
        Assert.Same(back.View, ViewBake.Held(back.View, null));
        Assert.Null(ViewBake.Held(back.View, 79));
        var again = back.View;
        var counts = Fallbacks.Measure(() => again = ViewBake.Rebuilt(loaded, stored, back.Edits));
        Assert.Equal(1, counts[Fallbacks.ViewRebuilt]);
        Assert.Null(again.Field);
        foreach (var f in typeof(ViewBake).GetFields().Where(f => f.FieldType.IsArray))
        {
            Assert.True(f.GetValue(back.View) is Array { Length: > 0 }, $"{f.Name} is not stored");
            if (f.GetValue(again) is { } rebuilt) Assert.Equal(rebuilt, f.GetValue(back.View));
        }
        int n = loaded.Config.Size;
        var level = WaterQuery.LevelGrid(loaded);
        var water = new TileAtlas(n, loaded.Config.CellMeters, back.View.WaterTable);
        foreach (var bare in new[] { back.Detail.Bare, null, Enumerable.Range(0, n * n).Select(i => (byte)(i / n < n / 2 ? 255 : i % n < n / 2 ? 128 : i)).ToArray() })
        {
            byte Shown(int i) => level[i] > loaded.Height[i] ? (byte)0 : bare?[i] ?? 255;
            Assert.Contains(Enumerable.Range(0, n * n), i => Shown(i) != (bare?[i] ?? 255));
            var cover = new TileAtlas(n, loaded.Config.CellMeters, i => Shown(i) switch { 255 => 0, 0 => -1, _ => 1 });
            var shown = new byte[cover.Side * cover.Side];
            cover.Fill((at, i) => shown[at] = Shown(i));
            Assert.Equal(cover.Table, ViewBake.Bare(water, back.View.Water, loaded.Height, bare, out var held).Table);
            Assert.Equal(shown, held);
        }
        int res = ViewBake.FieldRes(loaded.Config.Size);
        float tc = ViewBake.FieldCells(loaded.Config.Size);
        var (field, want) = (new float[res * res], new float[res * res]);
        Workers.For(0, res * res, i => (field[i], want[i]) = (ViewBake.FieldHeight(stored.Cells, i % res, i / res, tc, false), ViewBake.FieldHeight(stored.Cells, i % res, i / res, tc, true)));
        Assert.False(want.AsSpan().SequenceEqual(field));
        ViewBake.FieldTiles(loaded.Config, back.View.FieldTable).Fill((at, i) => field[i] = back.View.Field[at]);
        Assert.True(want.AsSpan().SequenceEqual(field), "field heights read from the bake differ from the sampled ones");
    }

    [Fact]
    public void AdoptedCachesPlaceTheSameObjects()
    {
        var (p, g, detail, _) = Baked.Value;
        var w = p.W;
        var fresh = new ObjectField(w, detail, g.Edits, w.Objects, g.Discoveries);
        var adopted = new ObjectField(w, detail, new EditGrid(g.Edits, w.Config.Size * w.Config.CellMeters), w.Objects, g.Discoveries, PartShapes.Of(w.Objects)).Adopt(g.Field);
        int a = fresh.ChunksAcross;
        for (int k = 0; k < a * a; k++)
        {
            var (want, got) = (fresh.Chunk(k % a, k / a), adopted.Chunk(k % a, k / a));
            Near(want, got, fresh.ChunkMeters);
            for (int i = 0; i < got.Length; i++)
                if (got[i].Def == fresh.GradeStepDef()) Assert.InRange(MathF.Abs(fresh.ContactField(want[i]) - adopted.ContactField(got[i])), 0, 0.02f);
        }
        var flights = new List<FeatureEdit>();
        var steps = new List<(ObjectInstance Step, float Foot)>();
        foreach (var (turn, tread, rise) in new[] { (0f, 0.5f, 0.25f), (0.1f, 0.48f, 0.24f) })
            for (int i = 0; i < 12; i++)
            {
                float ux = MathF.Cos(turn), uz = MathF.Sin(turn), from = i * tread + ObjectField.StepPadInM, to = (i + 1) * tread, y = 50 + i * rise;
                flights.Add(new FeatureEdit { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Pad, F = FeatureEdit.PadTread << 8, T = ObjectField.StepBatterM, W = 1.65f, Ax = 1000 + ux * from, Az = 1000 + uz * from, Bx = 1000 + ux * to, Bz = 1000 + uz * to, Ay = y, By = y });
                steps.Add((new ObjectInstance { Def = fresh.GradeStepDef(), X = 1000 + ux * to, Y = y + rise, Z = 1000 + uz * to }, y));
            }
        int house = Enumerable.Range(0, w.Objects.Objects.Count).First(fresh.Plotted);
        float plot = fresh.GroundAt(1200, 1200) + 0.6f;
        flights.Add(new FeatureEdit { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Pad, T = 1, W = 6, Ax = 1195, Az = 1200, Bx = 1205, Bz = 1200, Ay = plot, By = plot });
        flights.Add(flights[^1] with { F = FeatureEdit.PadTilled, Ax = 1295, Bx = 1305 });
        float bed = fresh.GroundAt(1400, 1200) - 0.6f;
        flights.Add(new FeatureEdit { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Pad, P = 1, T = 1, W = 6, Ax = 1395, Az = 1200, Bx = 1405, Bz = 1200, Ay = bed, By = bed });
        var parted = new ObjectField(w, detail, flights.ToArray(), w.Objects, g.Discoveries);
        int stair = fresh.StairDef();
        foreach (var (def, x, on) in new[] { (house, 1200f, true), (house, 1240f, false), (stair, 1200f, true), (stair, 1240f, false), (stair, 1300f, true) })
        {
            var stood = new ObjectInstance { Def = def, X = x, Y = plot, Z = 1200, Size = 1 };
            Assert.Equal(on, parted.OnPad(stood));
            Assert.Equal(on ? plot : parted.GroundAt(x, 1200), parted.ContactField(stood), 3);
        }
        var stone = new ObjectInstance { Def = house, X = 1400, Y = bed, Z = 1200, Size = 1 };
        Assert.False(parted.OnPad(stone));
        Assert.Equal(bed, parted.ContactField(stone), 3);
        Assert.All(steps, s => Assert.InRange(MathF.Abs(parted.ContactField(s.Step) - s.Foot), 0, 0.001f));
        Assert.Equal(0, adopted.ChunkComputes);
        Assert.NotEmpty(g.Field.PlacedFine);
        Assert.Equal(a * a + g.Field.PlacedFine.Length, g.Field.PlacedRaw.Length);
        var wantFine = new List<ObjectInstance>();
        var gotFine = new List<ObjectInstance>();
        for (int k = 0; k < a * a; k++)
        {
            float x = (k % a + 0.5f) * fresh.ChunkMeters, z = (k / a + 0.5f) * fresh.ChunkMeters;
            fresh.PlaceInto(k % a, k / a, wantFine, 0, x, z, 1e6f);
            adopted.PlaceInto(k % a, k / a, gotFine, 0, x, z, 1e6f);
            Near(wantFine.ToArray(), gotFine.ToArray(), fresh.ChunkMeters);
        }
        Assert.Equal(fresh.Roads(), adopted.Roads());
        Assert.NotEmpty(fresh.BogPools());
        Assert.Equal(fresh.BogPools(), adopted.BogPools());
        Assert.Equal(fresh.TownPlans().Length, adopted.TownPlans().Length);
        Assert.Equal(fresh.TownPlans().Select(p => (p.X, p.Tier)), adopted.TownPlans().Select(p => (p.X, p.Tier)));
        foreach (var (live, back) in fresh.TownPlans().Zip(adopted.TownPlans()))
        {
            Assert.Equal(live.QuarterRoles, back.QuarterRoles);
            Assert.Equal(live.MemberPlots, back.MemberPlots);
            Assert.Equal(live.PlotOrdinals, back.PlotOrdinals);
            Assert.Equal(live.Arrivals, back.Arrivals);
        }
        foreach (var (live, back) in fresh.TownGraphs().Zip(adopted.TownGraphs()))
        {
            Assert.Equal(live.Nodes, back.Nodes);
            Assert.Equal(live.Links, back.Links);
            Assert.Equal(live.Doors, back.Doors);
            Assert.NotEmpty(live.Doors);
        }
        int met = Array.FindIndex(fresh.TownGraphs(), t => t.Nodes.Any(n => (n.Marks & StreetNode.Road) != 0));
        Assert.True(met >= 0, "no town has a street that meets a road");
        var (town, streets) = (fresh.TownPlans()[met], fresh.TownGraphs()[met]);
        Assert.Null(WorldChecks.GraphFault(fresh, town, streets));
        for (int n = 0; n < streets.Nodes.Length; n++) streets.Nodes[n].Marks &= StreetNode.Gate;
        Assert.Contains("no street links to", WorldChecks.GraphFault(fresh, town, streets), StringComparison.Ordinal);
    }

    [Fact]
    public void CorruptPackedChunkFallsBackToLivePlacement()
    {
        var (p, g, detail, _) = Baked.Value;
        var w = p.W;
        int k = Array.FindIndex(g.Field.PlacedRaw, r => r > 0);
        var bad = (byte[])g.Field.PlacedPack.Clone();
        bad[(g.Field.PlacedAt[k] + g.Field.PlacedAt[k + 1]) / 2] ^= 0x5a;
        var f = g.Field;
        var corrupt = new FieldCaches
        {
            BogPools = f.BogPools, QuicksandPools = f.QuicksandPools, OasisPools = f.OasisPools, Roads = f.Roads, Sites = f.Sites, SiteChunks = f.SiteChunks,
            Plans = f.Plans, Towns = f.Towns, HotX = f.HotX, HotZ = f.HotZ, HotR = f.HotR, Tolls = f.Tolls, Barriers = f.Barriers,
            PlacedPack = bad, PlacedAt = f.PlacedAt, PlacedRaw = f.PlacedRaw, PlacedSum = f.PlacedSum,
        };
        var adopted = new ObjectField(w, detail, g.Edits, w.Objects, g.Discoveries).Adopt(corrupt);
        var packed = new ObjectField(w, detail, g.Edits, w.Objects, g.Discoveries).Adopt(g.Field);
        int a = packed.ChunksAcross;
        Near(packed.Chunk(k % a, k / a), adopted.Chunk(k % a, k / a), adopted.ChunkMeters);
        Assert.Equal(0, packed.ChunkComputes);
        Assert.Equal(1, adopted.ChunkComputes);
    }

    static float SpawnX(GeneratedWorld w) => 0.5f * w.Config.ObjectTile * w.Config.CellMeters;

    static void Near(ObjectInstance[] want, ObjectInstance[] got, float span)
    {
        Assert.Equal(want.Length, got.Length);
        for (int i = 0; i < want.Length; i++)
        {
            var (a, b) = (want[i], got[i]);
            Assert.Equal((a.Def, a.Variant, a.Id), (b.Def, b.Variant, b.Id));
            Assert.InRange(MathF.Abs(a.X - b.X), 0, span / 30000);
            Assert.InRange(MathF.Abs(a.Z - b.Z), 0, span / 30000);
            Assert.InRange(MathF.Abs(a.Y - b.Y), 0, 0.02f);
            Assert.InRange(MathF.Abs(a.Size - b.Size), 0, 0.01f + a.Size / 1000);
            float dot = a.Qx * b.Qx + a.Qy * b.Qy + a.Qz * b.Qz + a.Qw * b.Qw;
            float norm = a.Qx * a.Qx + a.Qy * a.Qy + a.Qz * a.Qz + a.Qw * a.Qw;
            Assert.InRange(MathF.Abs(dot), norm * 0.99999f - 1e-6f, 1.0001f);
        }
    }

    [Fact]
    public void CorruptChunksOrGroundAreRejected()
    {
        var file = Baked.Value.File;
        var materials = Live.W.Materials;
        var table = WorldFile.Read(file, TestWorlds.Biomes, materials).Bake;
        var chunk = (byte[])file.Clone();
        chunk[table.At[0] + table.Len[0] / 2] ^= 0x5a;
        Assert.Throws<FormatException>(() => WorldFile.Read(chunk, TestWorlds.Biomes, materials));
        var ground = (byte[])file.Clone();
        ground[^9] ^= 0x5a;
        Assert.Throws<FormatException>(() => WorldFile.Read(ground, TestWorlds.Biomes, materials));
        Assert.Throws<FormatException>(() => WorldFile.Read(file[..^1], TestWorlds.Biomes, materials));
    }

    [Fact]
    public void RawStoredStructsHaveNoPadding()
    {
        var padded = new List<string>();
        var seen = new HashSet<Type>();
        static int Bytes(Type t) => (int)typeof(System.Runtime.CompilerServices.Unsafe).GetMethod("SizeOf")!.MakeGenericMethod(t).Invoke(null, null)!;
        static System.Reflection.FieldInfo[] Fields(Type t) => t.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        static bool Unmanaged(Type t) => t.IsPrimitive || t.IsEnum || t.IsValueType && Fields(t).All(f => Unmanaged(f.FieldType));
        static int FieldBytes(Type t) => t.IsPrimitive || t.IsEnum ? Bytes(t) : Fields(t).Sum(f => FieldBytes(f.FieldType));
        void Walk(Type t)
        {
            if (t.IsArray) { Walk(t.GetElementType()!); return; }
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)) { Walk(t.GetGenericArguments()[0]); return; }
            if (t.Assembly != typeof(GroundBake).Assembly || !seen.Add(t) || t.IsEnum) return;
            if (t.IsValueType && Unmanaged(t) && FieldBytes(t) != Bytes(t)) padded.Add($"{t.Name} {Bytes(t)} bytes, {FieldBytes(t)} in fields");
            foreach (var f in Fields(t)) Walk(f.FieldType);
        }
        Walk(typeof(GroundBake));
        Walk(typeof(PartShape));
        Assert.Empty(padded);
    }
}
