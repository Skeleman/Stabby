using System.Collections.Generic;
using Stabby.World;
using Xunit;

namespace Stabby.World.Tests;

[Trait("Area", "Mesh")]
public class CapCountTests
{
    [Fact]
    public void FullLandformTileCountsItsRefusal()
    {
        var list = new List<FeatureEdit>();
        for (int k = 0; k < Landforms.TileBudget; k++) list.Add(new FeatureEdit { Shape = FeatureEdit.Cenote });
        bool full = false;
        var counts = Fallbacks.Measure(() => full = Landforms.TileFull(list, new FeatureEdit { Shape = FeatureEdit.Cenote }, 4f));
        Assert.True(full);
        Assert.Equal(1, counts[Fallbacks.TileBudgetFull]);
    }
}
