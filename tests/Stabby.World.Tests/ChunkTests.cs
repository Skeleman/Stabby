using Stabby.Content;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Mesh")]
public class ChunkTests
{
    static readonly List<BiomeDef> Biomes = ContentLoader.LoadBiomes(ContentLoader.FindContentRoot(AppContext.BaseDirectory));
    static readonly MaterialLibrary Materials = ContentLoader.LoadMaterials(ContentLoader.FindContentRoot(AppContext.BaseDirectory));

    static GeneratedWorld Gen(ulong seed) =>
        WorldBudget.Generate(new WorldConfig { Seed = seed, Size = 256, CellMeters = WorldConfig.CellMetersFor(256) }, Biomes, Materials);

    static GeneratedWorld Decoded(GeneratedWorld g)
    {
        var d = WorldFile.Read(WorldFile.Write(g), Materials);
        d.Sketch = g.Sketch;
        return d;
    }

    internal static void Stream(GeneratedWorld host, GeneratedWorld peer, int k)
    {
        int n = host.Config.Size, a = WorldChunks.Across(n);
        if (!WorldChunks.IsWater(n, k)) { WorldChunks.Unpack(peer, k % a, k / a, WorldChunks.Pack(host, k % a, k / a)); return; }
        var water = WorldChunks.PackWater(host, out _);
        WorldChunks.UnpackWater(peer, water, 0, water.Length);
    }

    static int[] Differing(ulong[] a, ulong[] b) => Enumerable.Range(0, a.Length).Where(k => a[k] != b[k]).ToArray();

    [Fact]
    public void SameSeedSameChecksums()
    {
        var sums = new ulong[2][];
        System.Threading.Tasks.Parallel.For(0, 2, k => sums[k] = WorldChunks.Checksums(Gen(42)));
        Assert.Equal(sums[0], sums[1]);
    }

    [Fact]
    public void OneEditedCellMarksOnlyItsChunk()
    {
        var host = Gen(42);
        var peer = Gen(42);
        int n = peer.Config.Size;
        peer.Height[(2 * WorldChunks.Size + 5) * n + WorldChunks.Size + 7] += 0.5f;
        Assert.Equal(new[] { 2 * WorldChunks.Across(n) + 1 }, Differing(WorldChunks.Checksums(host), WorldChunks.Checksums(peer)));
    }

    [Fact]
    public void StreamedChunksRebuildTheHostWorld()
    {
        var host = Decoded(Gen(42));
        var peer = Decoded(Gen(43));
        peer.Sketch = host.Sketch;
        peer.Erupted = host.Erupted;
        var hostSums = WorldChunks.Checksums(host);
        var stale = Differing(hostSums, WorldChunks.Checksums(peer));
        Assert.NotEmpty(stale);
        foreach (int k in stale) Stream(host, peer, k);
        WorldChunks.DeriveSea(peer);
        peer.Config.Seed = host.Config.Seed;

        Assert.Equal(hostSums, WorldChunks.Checksums(peer));
        Assert.Equal(host.Fingerprint(), peer.Fingerprint());
        Assert.Equal(host.Water.Lakes.Select(l => (l.Level, l.Outlet, l.Cells.Count)), peer.Water.Lakes.Select(l => (l.Level, l.Outlet, l.Cells.Count)));
        Assert.Empty(WorldChecks.Run(peer));
    }

    [Fact]
    public void GeneratedWorldEqualsItsRoundTrip()
    {
        var g = Gen(42);
        var d = Decoded(g);
        Assert.Equal(g.HeightScale, d.HeightScale);
        Assert.Equal(g.Height, d.Height);
        int cells = g.Config.Size * g.Config.Size;
        Assert.Equal(Enumerable.Range(0, cells).Select(g.Surface), Enumerable.Range(0, cells).Select(d.Surface));
        Assert.Equal(g.Climate.TemperatureC.Nodes, d.Climate.TemperatureC.Nodes);
        Assert.Equal(g.Climate.PrecipitationMm.Nodes, d.Climate.PrecipitationMm.Nodes);
        Assert.Equal(Enumerable.Range(0, cells).Select(g.Water.Lake), Enumerable.Range(0, cells).Select(d.Water.Lake));
        Assert.Equal(Enumerable.Range(0, cells).Select(g.Water.River), Enumerable.Range(0, cells).Select(d.Water.River));
        Assert.Equal(Enumerable.Range(0, cells).Select(g.Water.FlowEnd), Enumerable.Range(0, cells).Select(d.Water.FlowEnd));
        Assert.Equal(g.Biome.Nodes, d.Biome.Nodes);
        Assert.Equal(g.Variant.Nodes, d.Variant.Nodes);
        Assert.Equal(g.Sea, d.Sea);
        Assert.Equal(g.Water.Lakes.Select(l => (l.Level, l.Outlet, l.Cells.Count)), d.Water.Lakes.Select(l => (l.Level, l.Outlet, l.Cells.Count)));
        Assert.Equal(g.Water.Deltas.Select(x => (x.Apex, x.Main)), d.Water.Deltas.Select(x => (x.Apex, x.Main)));
        Assert.Equal(g.Water.Rivers.Count, d.Water.Rivers.Count);
        Assert.Equal(g.OutputFingerprint(), d.OutputFingerprint());
    }

    [Fact]
    public void CoarseClimateInterpolatesBetweenNodes()
    {
        var c = new WorldConfig { Seed = 1, Size = 100, CellMeters = 11.25f };
        int n = c.Size, f = c.ClimateStride, a = WorldChunks.Across(n);
        Assert.Equal(4, f);
        var w = WorldFile.Empty(c, null, Materials);
        int m = w.Climate.TemperatureC.Layout.M;
        for (int jy = 0; jy < m; jy++)
            for (int jx = 0; jx < m; jx++)
            {
                w.Climate.TemperatureC.Nodes[jy * m + jx] = -20 + 0.2f * jx * f + 0.3f * jy * f;
                w.Climate.PrecipitationMm.Nodes[jy * m + jx] = 400 + 10 * jx * f;
            }
        var d = WorldFile.Empty(c, null, Materials);
        for (int k = 0; k < a * a; k++) WorldChunks.Unpack(d, k % a, k / a, WorldChunks.Pack(w, k % a, k / a));
        for (int i = 0; i < n * n; i++)
        {
            int x = Math.Min(i % n, (m - 1) * f), y = Math.Min(i / n, (m - 1) * f);
            Assert.InRange(d.Climate.TemperatureC[i] - (-20 + 0.2f * x + 0.3f * y), -0.21f, 0.21f);
            float rain = 400 + 10 * x, half = 0.1f * MathF.Sqrt(10 * rain) + 0.1f;
            Assert.InRange(d.Climate.PrecipitationMm[i] - rain, -half, half);
        }
    }
}
