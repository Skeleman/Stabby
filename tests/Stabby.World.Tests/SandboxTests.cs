using Stabby.Content;

namespace Stabby.World.Tests;

[Trait("Area", "Tools")]
public class SandboxTests
{
    [Fact]
    public void PresetsBuildTheirGroundThroughTheRealStages()
    {
        var flat = Sandbox.Flat();
        Assert.Equal(Sandbox.SpanM, flat.Span, 0.01f);
        Assert.Equal(1, flat.W.Sea.Dense().Count(s => s));
        Assert.Equal("temperate-forest", flat.W.BiomeIds[flat.W.Biome[flat.Size * flat.Size / 2]]);
        Assert.InRange(flat.Detail.Cells.Height(flat.Size * flat.Size / 2 + flat.Size / 2), Sandbox.BaseM - 5, Sandbox.BaseM + 5);

        var slope = Sandbox.Slope(30);
        int n = slope.Size, mid = n / 2 * n;
        Assert.True(slope.W.Height[mid + n - 2] - slope.W.Height[mid + 1] > (n - 3) * Sandbox.CellMeters * 0.5f);

        var pond = Sandbox.Pond();
        Assert.True(pond.W.Water.Lake(pond.Size / 2 * pond.Size + pond.Size / 2) >= 0, "pond holds a lake");

        foreach (float cell in new[] { Sandbox.CellMeters, WorldConfig.ReferenceMeters })
        {
            var river = Sandbox.River(5e4f, cellMeters: cell);
            Assert.True(river.W.Sea.Dense().Take(river.Size).All(s => s), $"river preset at {cell} m has no sea along its lowest edge");
            Assert.NotEmpty(river.W.Water.Rivers);
            Assert.All(river.W.Water.Rivers, r => Assert.NotEqual(r.Id, r.Downstream));
        }
        Assert.Throws<ArgumentException>(() => Sandbox.Ground((x, z) => Sandbox.BaseM + z * 0.02f, null, (_, _) => false, terrainOnly: true));
        Assert.Single(Sandbox.Town().Place.Field.Towns);
    }
}
