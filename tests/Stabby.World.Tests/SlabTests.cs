namespace Stabby.World.Tests;

public class SlabTests
{
    static FeatureEdit Stack(float ax, float bx, float back)
    {
        var e = new FeatureEdit { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Slabs, R = RockSlabs.RadiusM, Ax = ax, Ay = 2, Az = 0, Bx = bx, By = 3, Bz = 0, S = 0, H = 60, T = 12, W = 24, N = 36, Bed = 4, Above = 4 };
        e.SetSlab(0, 12, back, 0.4f, 0.2f);
        e.SetSlab(1, 18, back + 9, -0.6f, 0);
        e.SetSlab(2, 44, back + 2, 0.1f, -0.5f);
        e.SetSlab(3, 60, back + 12, 0, 0.3f);
        return e;
    }

    [Fact]
    public void PackedStackKeepsItsHeightsAndSetbacks()
    {
        var e = Stack(0, 14, 3);
        Assert.Equal(4, e.SlabCount);
        Assert.Equal(18, e.SlabTop(1), 0.13f);
        Assert.Equal(60, e.SlabTop(3), 0.01f);
        Assert.Equal(12, e.SlabBack(1), 0.07f);
        Assert.Equal(5, e.SlabBack(2), 0.07f);
    }

    [Fact]
    public void SlabsLeaveLedgesAndOverhangs()
    {
        var edits = new EditArray { Items = [Stack(0, 14, 3)] };
        bool Solid(float y, float inward) => Features.Edit(edits, 200 - y, 7, y, inward) > 0;
        Assert.True(Solid(30, 12));
        Assert.False(Solid(15, 8));
        Assert.True(Solid(9, 8));
        Assert.False(Solid(54, 10));
    }

    [Fact]
    public void ColumnSamplesMatchPointSamples()
    {
        var edits = new EditArray { Items = [Stack(0, 14, 3), Stack(14, 25, 8)] };
        const int rows = 80;
        Span<float> d = stackalloc float[rows], hole = stackalloc float[rows], low = stackalloc float[rows], k = stackalloc float[rows], sink = stackalloc float[rows];
        for (float x = -3; x < 28; x += 1.7f)
            for (float z = -12; z < 26; z += 1.3f)
            {
                Features.EditColumn(edits, 58, 1, x, z, 1, -5, rows, d, hole, low, k, sink);
                for (int t = 0; t < rows; t++) Assert.Equal(Features.Edit(edits, 58 - (t - 5), x, t - 5, z) > 0, d[t] > 0);
            }
    }

    [Fact]
    public void PlacedSlabsPassTheirCheck()
    {
        var p = TestWorlds.Place(1, 512);
        var slabs = p.Edits.Where(e => e.Shape == FeatureEdit.Slabs).ToArray();
        Assert.NotEmpty(slabs);
        var errors = new List<string>();
        WorldChecks.CheckSlabs(p.Detail, p.Edits, errors);
        Assert.Empty(errors);
    }
}
