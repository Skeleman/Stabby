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
    }
}
