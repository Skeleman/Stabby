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
    public void ScarFollowsCoverAndTurnsToRockBelowTheSoil()
    {
        var plot = Plot();
        plot.F = 1 | (2 << 4);
        Assert.Equal(1, plot.PadCuts);
        Assert.Equal(2, plot.PadFills);
        plot.D = 1f;
        Assert.True(plot.PadGap(0, -3.5f, out _) > 0.02f);
        Assert.Equal(0f, plot.PadScar(0, -3.5f, EdgeRule.TinyM, out _));
        Assert.Equal(1f, plot.PadScar(0, -3.5f, FeatureEdit.PadScarFullM, out float soil), 4);
        Assert.Equal(0f, soil);
        Assert.InRange(plot.PadScar(0, -3.5f, 0.3f, out _), 0.01f, 0.99f);
        Assert.Equal(1f, plot.PadScar(0, -3.5f, 1.5f, out float rock), 4);
        Assert.Equal(1f, rock, 4);
        Assert.Equal(1f, plot.PadScar(0, 0, 1f, out _), 4);
        Assert.Equal(0f, plot.PadScar(0, 0, 0.1f, out _));
        Assert.True(plot.PadScar(0, -20f, 1f, out _) < 0f);
    }

    [Theory]
    [InlineData(0.1f, 1f, EdgeRule.None)]
    [InlineData(-0.1f, 1f, EdgeRule.None)]
    [InlineData(-0.4f, 1f, EdgeRule.SoilBank)]
    [InlineData(-0.6f, 1f, EdgeRule.Wall)]
    [InlineData(0.6f, 1f, EdgeRule.SoilScar)]
    [InlineData(1.4f, 1f, EdgeRule.RockFace)]
    [InlineData(0.4f, 0f, EdgeRule.RockFace)]
    public void HeightAndSoilPickTheTreatment(float cut, float soil, int kind) => Assert.Equal(kind, EdgeRule.Treat(cut, soil));

    [Fact]
    public void FillEdgesAreWalledAndTheCheckFailsWithoutWalls()
    {
        var p = TestWorlds.Default;
        var field = p.Field.Fresh(p.Edits, p.Field.Discoveries());
        var grid = new EditGrid(p.Edits, p.W.Config.Size * p.W.Config.CellMeters);
        Assert.Contains(field.EdgeWalls, w => w.Piece.Variant != ObjectField.PadSpoilVariant);
        Assert.Null(WorldChecks.EdgeFault(grid, field));
        field.EdgeWalls.Clear();
        Assert.Contains("without a retaining wall", WorldChecks.EdgeFault(grid, field));
    }

    [Fact]
    public void EveryVariantBuilds()
    {
        for (int v = 0; v < 6; v++)
            Assert.NotEmpty(ObjectMeshes.Build(ObjectPart.PadWork, ObjectMeshes.Key("pad-work", 0, v), 0).Positions);
    }
}
