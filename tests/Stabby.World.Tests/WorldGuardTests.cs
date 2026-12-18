namespace Stabby.World.Tests;

[Trait("Area", "Tools")]
public class WorldGuardTests
{
    [Fact]
    public void SharedWorldsAreUnchanged()
    {
        TestWorlds.World(TestWorlds.DefaultSeed, TestWorlds.DefaultSize);
        Assert.Empty(WorldGuard.Check());
    }

    [Fact]
    public void PlantedWriteIsCaught()
    {
        var w = TestWorlds.Fresh(TestWorlds.DefaultSeed, 64);
        var before = WorldGuard.Hash(w);
        Assert.Null(WorldGuard.Compare("planted", w, before));
        w.Height[w.Height.Length / 2] += 1f;
        Assert.Equal("planted", WorldGuard.Compare("planted", w, before));
    }
}
