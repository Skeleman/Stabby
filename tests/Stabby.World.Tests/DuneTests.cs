using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Terrain")]
[Trait("Area", "Objects")]
public class DuneTests
{
    [Fact]
    public void DesertGrowsDuneFieldsThatPassChecks()
    {
        var box = Sandbox.Island("desert", rainMm: 100f, spanM: 1440f, cellMeters: 30f, rimM: 120f);
        var w = box.W;
        var d = box.Detail;
        int n = box.Size;
        Assert.True(d.HasDunes);
        float top = 0;
        for (int i = 0; i < n * n; i++)
            if ((d.DunePack(i) & 255) >= 128)
                for (int k = 0; k < 81; k++)
                    top = Math.Max(top, d.DuneAt((i % n + k % 9 / 9f) * w.Config.CellMeters, (i / n + k / 9 / 9f) * w.Config.CellMeters));
        Assert.InRange(top, 1f, Dunes.HeightMax);
        Assert.Equal("", string.Join("; ", WorldChecks.Run(w)));

        var a = d.Arrays;
        int stride = d.Cells.DuneStride, across = d.Cells.DuneAcross, area = stride * stride, found = 0;
        Assert.Equal((3, (n + 2) / 3), (stride, across));
        for (int i = 0; i < n * n; i++)
        {
            int p = d.DunePack(i);
            if (p == 0) continue;
            found++;
            var key = AreaGrid.KeyOf((i % n + 0.5f) * w.Config.CellMeters, (i / n + 0.5f) * w.Config.CellMeters);
            int t = a.DuneTiles[key.Z * across + key.X];
            Assert.True(t > 0, $"cell {i} holds dunes, its area cell has no tile");
            Assert.Equal(p, a.Dunes[(t - 1) * area + i / n % stride * stride + i % n % stride]);
        }
        Assert.Equal(a.Dunes.Count(p => p != 0), found);
        Assert.Equal(a.Dunes.Length / area, a.DuneTiles.Count(t => t != 0));
        Assert.All(a.Dunes.Chunk(area), t => Assert.Contains(t, p => p != 0));
        Assert.InRange(a.Dunes.Length, area, n * n - 1);

        Assert.True(Dunes.Fits(n, w.Config.CellMeters, a.DuneTiles, a.Dunes));
        Assert.False(Dunes.Fits(n, w.Config.CellMeters, a.DuneTiles, a.Dunes[area..]));
        Assert.False(Dunes.Fits(n, w.Config.CellMeters, a.DuneTiles[1..], a.Dunes));
        Assert.False(Dunes.Fits(n, w.Config.CellMeters, [], a.Dunes));

        var bare = Sandbox.Flat("steppe", spanM: 270f, cellMeters: 30f).Detail;
        Assert.Empty(bare.Arrays.DuneTiles);
        Assert.Empty(bare.Arrays.Dunes);
        Assert.False(bare.HasDunes);
    }
}
