namespace Stabby.World.Tests;

[Trait("Area", "Tools")]
public class BuildLogTests
{
    [Fact]
    public void RepeatedBuildNamesItsReason()
    {
        Assert.Null(BuildLog.Built("rock", "rock-9001-64", false));
        Assert.Equal("new key", BuildLog.Built("rock", "rock-9001-64", false));
        Assert.Equal("load-failed", BuildLog.Built("natural", "natural-9001-64", true));
        BuildLog.Loaded("placed", "placed-9001-64");
        BuildLog.Evicted((9001, 64));
        Assert.Equal("evicted", BuildLog.Built("placed", "placed-9001-64", false));
        Assert.Null(BuildLog.Built("placed", "placed-9002-64", false));
    }
}
