using Stabby.Content;
using Stabby.World;

namespace Stabby.World.Tests;

public class DuneTests
{
    [Fact]
    public void DesertGrowsDuneFieldsThatPassChecks()
    {
        var c = new WorldConfig { Seed = 11, Size = 256, CellMeters = WorldConfig.CellMetersFor(256) };
        var region = new RegionSketch { Biome = "desert", X = 88, Y = 191, Radius = 20 };
        var w = TestWorlds.Cached($"dune-{c.Seed}-{c.Size}-{region.Biome}-{region.X}-{region.Y}-{region.Radius}", () =>
        {
            var s = WorldSketch.Generate(c);
            s.Regions.Clear();
            s.Regions.Add(region);
            s.Build(c);
            return WorldGenerator.Generate(c, TestWorlds.Biomes, TestWorlds.Materials, s, null, TestWorlds.Objects, TestWorlds.Caves);
        });
        var d = new TerrainDetail(w);
        Assert.True(d.HasDunes);
        float top = 0;
        for (int i = 0; i < c.Size * c.Size; i++)
            if ((d.DunePack(i) & 255) >= 128)
                for (int k = 0; k < 81; k++)
                    top = Math.Max(top, d.DuneAt((i % c.Size + k % 9 / 9f) * c.CellMeters, (i / c.Size + k / 9 / 9f) * c.CellMeters));
        Assert.InRange(top, 1f, Dunes.HeightMax);
        Assert.Empty(WorldChecks.Run(w));
    }
}
