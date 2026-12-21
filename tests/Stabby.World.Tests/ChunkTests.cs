using Stabby.Content;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Mesh")]
public class ChunkTests
{
    static readonly MaterialLibrary Materials = ContentLoader.LoadMaterials(ContentLoader.FindContentRoot(AppContext.BaseDirectory));

    internal static GeneratedWorld Isle(ulong seed, float tiltM = 0f)
    {
        float mid = 64 * Sandbox.CellMeters;
        return Sandbox.Island(cells: 128, seed: seed, land: (x, z) =>
        {
            float d = (float)Math.Sqrt((x - mid) * (x - mid) + (z - mid) * (z - mid)) / 120f;
            return Sandbox.BaseM + tiltM * (x - mid) / mid - 6f * Math.Max(0f, 1f - d * d);
        }).W;
    }

    static GeneratedWorld Decoded(GeneratedWorld g)
    {
        var d = WorldFile.Read(WorldFile.Write(g), TestWorlds.Biomes, Materials);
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
    public void OneEditedCellMarksOnlyItsChunk()
    {
        var w = Isle(1);
        int n = w.Config.Size;
        var before = WorldChunks.Checksums(w);
        w.Height[(WorldChunks.Size + 5) * n + WorldChunks.Size + 7] += 0.5f;
        Assert.Equal(new[] { WorldChunks.Across(n) + 1 }, Differing(before, WorldChunks.Checksums(w)));
    }

    [Fact]
    public void StreamedChunksRebuildTheHostWorld()
    {
        var host = Decoded(Isle(1));
        Assert.NotEmpty(host.Water.Lakes);
        var peer = Decoded(Isle(2, 20f));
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

        var empty = WorldFile.Empty(new WorldConfig { Seed = host.Config.Seed, Size = host.Config.Size, CellMeters = host.Config.CellMeters }, host.BiomeIds, TestWorlds.Biomes, Materials);
        empty.ZoneIds = host.Zones;
        for (int k = 0; k < WorldChunks.Count(host.Config.Size); k++) Stream(host, empty, k);
        WorldChunks.DeriveSea(empty);
        Assert.Equal(hostSums, WorldChunks.Checksums(empty));
        Assert.Empty(WorldChecks.Run(empty));
    }

    [Fact]
    public void CoarseClimateInterpolatesBetweenNodes()
    {
        var c = new WorldConfig { Seed = 1, Size = 100, CellMeters = 11.25f };
        int n = c.Size, f = c.ClimateStride, a = WorldChunks.Across(n);
        Assert.Equal(4, f);
        var w = WorldFile.Empty(c, null, TestWorlds.Biomes, Materials);
        int m = w.Climate.TemperatureC.Layout.M;
        for (int jy = 0; jy < m; jy++)
            for (int jx = 0; jx < m; jx++)
            {
                w.Climate.TemperatureC.Nodes[jy * m + jx] = -20 + 0.2f * jx * f + 0.3f * jy * f;
                w.Climate.PrecipitationMm.Nodes[jy * m + jx] = 400 + 10 * jx * f;
            }
        var d = WorldFile.Empty(c, null, TestWorlds.Biomes, Materials);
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
