using Stabby.World;

namespace Stabby.World.Tests;

public class PadWorkTests
{
    static FeatureEdit Plot(float t = 2f) => new FeatureEdit { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Pad, Ax = -4, Az = 0, Bx = 4, Bz = 0, W = 3, Ay = 10, By = 10, T = t };

    [Fact]
    public void GroundOffsetPicksCutOrFillSides()
    {
        var plot = Plot();
        Assert.Equal(0, ObjectField.PadWork(plot, (x, z) => 10f));
        Assert.Equal(0, ObjectField.PadWork(plot, (x, z) => 10.4f));
        Assert.Equal(0, ObjectField.PadWork(plot, (x, z) => 9.6f));
        Assert.Equal(15, ObjectField.PadWork(plot, (x, z) => 10.8f));
        Assert.Equal(240, ObjectField.PadWork(plot, (x, z) => 9.2f));
    }

    [Fact]
    public void ScarFollowsCoverOnCutSidesOnly()
    {
        var plot = Plot();
        plot.F = 1 | (2 << 4);
        Assert.Equal(1, plot.PadCuts);
        Assert.Equal(2, plot.PadFills);
        Assert.True(plot.PadGap(0, -3.5f, out _) > 0.02f);
        Assert.Equal(0f, plot.PadScar(0, -3.5f, FeatureEdit.PadScarFromM));
        Assert.Equal(1f, plot.PadScar(0, -3.5f, FeatureEdit.PadScarToM), 4);
        float mid = plot.PadScar(0, -3.5f, 0.3f);
        Assert.InRange(mid, 0.01f, 0.99f);
        Assert.Equal(0f, plot.PadScar(0, 3.5f, 1f));
        Assert.Equal(0f, plot.PadScar(0, 0, 1f));
    }

    [Fact]
    public void EveryVariantBuilds()
    {
        for (int v = 0; v < 6; v++)
            Assert.NotEmpty(ObjectMeshes.Build(ObjectPart.PadWork, ObjectMeshes.Key("pad-work", 0, v), 0).Positions);
    }
}
