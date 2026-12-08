using System.Linq;
using Stabby.World;
using Xunit;

namespace Stabby.World.Tests;

public class GeoFieldsTests
{
    [Fact]
    public void GeoFieldsAreDeterministicAndHoldEveryRockKind()
    {
        var w = TestWorlds.World(TestWorlds.DefaultSeed, TestWorlds.DefaultSize);
        var a = new GeoFields(w);
        var b = new GeoFields(w);
        Assert.Equal(a.Rock, b.Rock);
        Assert.Equal(a.Fertility, b.Fertility);
        Assert.Equal(a.SoilM, b.SoilM);
        var land = Enumerable.Range(0, a.Rock.Length).Where(i => !w.Sea[i]).ToArray();
        var counts = new int[GeoFields.KindCount];
        foreach (int i in land) counts[a.Rock[i]]++;
        bool volcanic = w.Sketch.Volcanoes.Count + w.Sketch.Hotspots.Count > 0;
        for (int k = 0; k < GeoFields.KindCount; k++)
            Assert.True(k == (int)RockKind.Basalt ? counts[k] > 0 == volcanic : counts[k] > 0, $"kinds {string.Join(",", counts)}, volcanic {volcanic}");
        Assert.All(a.Fertility, f => Assert.InRange(f, 0f, 1f));
        Assert.Contains(land, i => a.Fertility[i] > 0.5f);
    }
}
