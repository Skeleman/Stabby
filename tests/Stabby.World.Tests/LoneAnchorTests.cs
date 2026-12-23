using Stabby.World;
using Xunit;

namespace Stabby.World.Tests;

[Trait("Area", "Objects")]
public class LoneAnchorTests
{
    [Fact]
    public void LoneAnchorsStayOutOfTownSpace()
    {
        ulong id = ObjectIds.Lone(2046, 104, 4095);
        Assert.True(ObjectIds.IsLone(id));
        Assert.Equal((ObjectIds.LoneTown, -1, 2046, 104, 4095, 0), (ObjectIds.Town(id), ObjectIds.District(id), ObjectIds.Plot(id), ObjectIds.Key(id), ObjectIds.Item(id), ObjectIds.Slot(id)));
        Assert.Equal(0UL, ObjectIds.Lone(2047, 104, 0));
        Assert.Equal(0UL, ObjectIds.Lone(0, 104, 4096));
        Assert.False(new AnchorPath { Town = ObjectIds.LoneTown, District = -1, Plot = -1, Key = 104 }.Fits);
    }
}
