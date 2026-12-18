namespace Stabby.World.Tests;

[Trait("Area", "Tools")]
public class BuildLogTests
{
    [Fact]
    public void RepeatedBuildNamesItsReason()
    {
        Assert.Null(BuildLog.Built("probe", "rock-9001-64", null));
        Assert.Equal("new key", BuildLog.Built("probe", "rock-9001-64", null));
        Assert.Equal("load-failed header", BuildLog.Built("probe", "natural-9001-64", "header"));
        BuildLog.Loaded("probe", "placed-9001-64");
        BuildLog.Evicted((9001, 64));
        Assert.Equal("evicted", BuildLog.Built("probe", "placed-9001-64", null));
        Assert.Null(BuildLog.Built("probe", "placed-9002-64", null));
    }

    [Fact]
    public void ACacheFileSavedAfterAMissIsNotALoadFailureButACorruptOneIs()
    {
        var name = $"race-{Guid.NewGuid():N}";
        Assert.Null(WorldCache.Load(name, CacheStage.Ground));
        WorldCache.Save(name, [Enumerable.Range(1, 3).ToArray()], CacheStage.Ground);
        if (!WorldCache.Has(name, CacheStage.Ground)) return;
        var path = WorldCache.PathFor(name, WorldCache.Key(CacheStage.Ground));
        try
        {
            Assert.Null(WorldCache.Failure(name));
            Assert.Equal(6, ((int[])WorldCache.Load(name, CacheStage.Ground)![0]).Sum());
            File.WriteAllBytes(path, new byte[3]);
            Assert.Null(WorldCache.Load(name, CacheStage.Ground));
            Assert.Equal("EndOfStreamException", WorldCache.Failure(name));
            File.Delete(path);
            Assert.Null(WorldCache.Load(name, CacheStage.Ground));
            Assert.Null(WorldCache.Failure(name));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void NeededWorldsStayPinnedUntilTheirLastTest()
    {
        Needs.Declare("Probe.A", 2, [("rock", 9001, 64), ("placed", 9001, 64)]);
        Needs.Declare("Probe.B", 1, [("ground", 9001, 64), ("rock", 9002, 64)]);
        Needs.Done("Probe.A");
        Needs.Done("Probe.B");
        Assert.True(Needs.Pinned((9001, 64)));
        Assert.False(Needs.Pinned((9002, 64)));
        Needs.Done("Probe.A");
        Assert.False(Needs.Pinned((9001, 64)));
        Assert.False(Needs.Pinned((9003, 64)));
    }
}
