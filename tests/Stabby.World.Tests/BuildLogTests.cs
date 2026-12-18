namespace Stabby.World.Tests;

[Trait("Area", "Tools")]
public class BuildLogTests
{
    [Fact]
    public void RepeatedBuildNamesItsReason()
    {
        Assert.Null(BuildLog.Built("probe", "rock-9001-64", false));
        Assert.Equal("new key", BuildLog.Built("probe", "rock-9001-64", false));
        Assert.Equal("load-failed", BuildLog.Built("probe", "natural-9001-64", true));
        BuildLog.Loaded("probe", "placed-9001-64");
        BuildLog.Evicted((9001, 64));
        Assert.Equal("evicted", BuildLog.Built("probe", "placed-9001-64", false));
        Assert.Null(BuildLog.Built("probe", "placed-9002-64", false));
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
