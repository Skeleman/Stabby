using Stabby.Content;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Mesh")]
public class WorldFileTests
{
    static readonly List<BiomeDef> Biomes = ContentLoader.LoadBiomes(ContentLoader.FindContentRoot(AppContext.BaseDirectory));
    static readonly MaterialLibrary Materials = ContentLoader.LoadMaterials(ContentLoader.FindContentRoot(AppContext.BaseDirectory));

    [Fact]
    public void BakedWorldLoadsBackStable()
    {
        var host = Mini.Cold.Ground("moraines with kettles", g => g.Sketch.Moraines.Count > 0 && g.Sketch.Moraines.All(m => m.Kettles.Count > 0));
        var bytes = WorldFile.Write(host, 0x0123456789ABCDEFUL);
        var loaded = WorldFile.Read(bytes, TestWorlds.Biomes, Materials);

        Assert.Equal(WorldConfig.GeneratorVersion, WorldFile.GeneratorVersionOf(bytes));
        Assert.Equal(0x0123456789ABCDEFUL, WorldFile.ContentHashOf(bytes));
        Assert.Equal(host.BiomeIds, loaded.BiomeIds);
        Assert.Equal(WorldChunks.Checksums(host), WorldChunks.Checksums(loaded));
        Assert.Equal(host.HeightScale, loaded.HeightScale);
        Assert.Equal(host.Height, loaded.Height);
        int cells = host.Config.Size * host.Config.Size;
        Assert.Equal(Enumerable.Range(0, cells).Select(host.Surface), Enumerable.Range(0, cells).Select(loaded.Surface));
        Assert.Equal(host.Climate.TemperatureC.Nodes, loaded.Climate.TemperatureC.Nodes);
        Assert.Equal(host.Climate.PrecipitationMm.Nodes, loaded.Climate.PrecipitationMm.Nodes);
        Assert.Equal(Enumerable.Range(0, cells).Select(host.Water.Lake), Enumerable.Range(0, cells).Select(loaded.Water.Lake));
        Assert.Equal(Enumerable.Range(0, cells).Select(host.Water.River), Enumerable.Range(0, cells).Select(loaded.Water.River));
        Assert.Equal(Enumerable.Range(0, cells).Select(host.Water.FlowEnd), Enumerable.Range(0, cells).Select(loaded.Water.FlowEnd));
        Assert.Equal(host.Biome.Nodes, loaded.Biome.Nodes);
        Assert.Equal(host.Variant.Nodes, loaded.Variant.Nodes);
        Assert.Equal(host.Sea, loaded.Sea);
        Assert.Equal(host.Water.Lakes.Select(l => (l.Level, l.Outlet, l.Cells.Count)), loaded.Water.Lakes.Select(l => (l.Level, l.Outlet, l.Cells.Count)));
        Assert.Equal(host.Water.Deltas.Select(x => (x.Apex, x.Main)), loaded.Water.Deltas.Select(x => (x.Apex, x.Main)));
        Assert.Equal(host.Water.Rivers.Count, loaded.Water.Rivers.Count);
        Assert.Equal(host.OutputFingerprint(), loaded.OutputFingerprint());
        Assert.Empty(WorldChecks.Run(loaded));
        Assert.Equal(loaded.OutputFingerprint(), WorldFile.Read(WorldFile.Write(loaded), TestWorlds.Biomes, Materials).OutputFingerprint());
        loaded.SketchInBackground();
        Assert.NotEmpty(host.Sketch.Moraines);
        Assert.Empty(WorldChecks.LoadedMoraines(host, loaded));
    }

    [Fact]
    public void OverhangsSurviveTheFile()
    {
        var p = Mini.DryHills.With("an overhang", p => p.Edits.Any(e => e.Shape == FeatureEdit.Overhang));
        GeneratedWorld Back(GeneratedWorld w)
        {
            var r = WorldFile.Read(WorldFile.Write(w), TestWorlds.Biomes, Materials);
            (r.Objects, r.Caves) = (p.W.Objects, p.W.Caves);
            return r;
        }
        var baked = Back(p.W);
        static (float, float, float, float)[] Overhangs(FeatureEdit[] e) => e.Where(x => x.Shape == FeatureEdit.Overhang).Select(x => (x.Ax, x.Ay, x.Az, x.R)).ToArray();
        Assert.Equal(p.W.UndercutCells, baked.UndercutCells);
        Assert.Equal(p.W.UndercutM, baked.UndercutM);
        var want = Overhangs(Features.Rock(baked, new TerrainDetail(baked)).Edits);
        Assert.NotEmpty(want);
        var again = Back(baked);
        Assert.Equal(want, Overhangs(Features.Rock(again, new TerrainDetail(again)).Edits));
    }

    [Fact]
    public void BadFilesAreRejectedWithTheirCause()
    {
        var good = WorldFile.Write(ChunkTests.Isle(3));
        MergedChecks.Step("OldFormatNamesTheBakeCommand", () =>
        {
            var bytes = (byte[])good.Clone();
            BitConverter.GetBytes(WorldFile.Version - 1).CopyTo(bytes, 4);
            Assert.Equal(WorldFile.Version - 1, WorldFile.VersionOf(bytes));
            Assert.Contains("stabby bake --seed 3 --size 128", Assert.Throws<FormatException>(() => WorldFile.Read(bytes, TestWorlds.Biomes, Materials)).Message);
        });
        MergedChecks.Step("StaleOrTruncatedFilesAreRejected", () =>
        {
            var bytes = (byte[])good.Clone();
            Assert.Throws<FormatException>(() => WorldFile.Read(bytes[..^1], TestWorlds.Biomes, Materials));
            bytes[8] ^= 1;
            Assert.Throws<FormatException>(() => WorldFile.Read(bytes, TestWorlds.Biomes, Materials));
        });
        foreach (var (offset, value) in new[] { (32, int.MaxValue), (32, -5), (36, 0), (40, int.MaxValue), (44, int.MaxValue), (32, 129) })
            MergedChecks.Step($"MalformedHeadersAreRejectedBeforeAllocating at {offset} value {value}", () =>
            {
                var bytes = (byte[])good.Clone();
                BitConverter.GetBytes(value).CopyTo(bytes, offset);
                Assert.Throws<FormatException>(() => WorldFile.Read(bytes, TestWorlds.Biomes, Materials));
            });
    }

    [Fact]
    public void ContentHashIgnoresLineEndingsAndSeparatesFiles()
    {
        byte[] B(string t) => System.Text.Encoding.UTF8.GetBytes(t);
        Assert.Equal(WorldFile.ContentHash(B("a\nb"), B("c")), WorldFile.ContentHash(B("a\r\nb"), B("c")));
        Assert.NotEqual(WorldFile.ContentHash(B("ab"), B("c")), WorldFile.ContentHash(B("a"), B("bc")));
    }

    [Theory]
    [InlineData(128)]
    [InlineData(100)]
    public void EmptyChecksumsMatchAnEmptyWorld(int size)
    {
        var ids = Biomes.Select(b => b.Id).ToArray();
        var empty = WorldFile.Empty(new WorldConfig { Seed = 7, Size = size, CellMeters = WorldConfig.CellMetersFor(size) }, ids, TestWorlds.Biomes, Materials);
        Assert.Equal(WorldChunks.Checksums(empty), WorldChunks.EmptyChecksums(size, WorldConfig.CellMetersFor(size), true));
    }
}
