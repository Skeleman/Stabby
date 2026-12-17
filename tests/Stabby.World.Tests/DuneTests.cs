using Stabby.Content;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Terrain")]
[Trait("Area", "Objects")]
public class DuneTests
{
    const float Low = 0.25f;

    [Fact]
    public void DesertGrowsDuneFieldsThatPassChecks()
    {
        var c = new WorldConfig { Seed = 1, Size = 256, CellMeters = WorldConfig.CellMetersFor(256) };
        c.MaxUplift *= Low; c.InitialRelief *= Low; c.PlateUpliftRate *= Low; c.PlateStartRelief *= Low;
        var region = new RegionSketch { Biome = "desert", X = 128, Y = 64, Radius = 30 };
        var w = TestWorlds.Cached($"dune-low-{c.Seed}-{c.Size}-{region.Biome}-{region.X}-{region.Y}-{region.Radius}", () =>
        {
            var s = WorldSketch.Generate(c);
            s.Regions.Clear();
            s.Regions.Add(region);
            s.Build(c);
            return WorldBudget.Generate(c, TestWorlds.Biomes, TestWorlds.Materials, s, null, TestWorlds.Objects, TestWorlds.Caves);
        });
        var d = new TerrainDetail(w);
        Assert.True(d.HasDunes);
        float top = 0;
        for (int i = 0; i < c.Size * c.Size; i++)
            if ((d.DunePack(i) & 255) >= 128)
                for (int k = 0; k < 81; k++)
                    top = Math.Max(top, d.DuneAt((i % c.Size + k % 9 / 9f) * c.CellMeters, (i / c.Size + k / 9 / 9f) * c.CellMeters));
        Assert.InRange(top, 1f, Dunes.HeightMax);
        Assert.Equal("", string.Join("; ", WorldChecks.Run(w)));
    }
}
