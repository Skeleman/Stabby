using System.Collections.Generic;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Creatures")]
[Trait("Area", "Objects")]
public class AreaGridTests
{
    [Fact]
    public void GridCoversTheMapAndDividesEveryChunk()
    {
        Assert.Equal(WorldConfig.MapMeters, AreaGrid.CellM * AreaGrid.Across);
        Assert.Equal(15f, AreaGrid.SubM);
        foreach (int chunkM in new[] { 720, 360, 180 })
            Assert.Equal(0, chunkM % (int)AreaGrid.CellM);
    }

    [Theory]
    [InlineData(0f, 0f, 0, 0)]
    [InlineData(89.99f, 90f, 0, 1)]
    [InlineData(11520f, 5000f, 128, 55)]
    [InlineData(23039.9f, 23039.9f, 255, 255)]
    public void KeyRoundTrips(float x, float z, int kx, int kz)
    {
        var k = AreaGrid.KeyOf(x, z);
        Assert.Equal(kx, k.X);
        Assert.Equal(kz, k.Z);
        Assert.Equal(k, new AreaKey(k.Value));
        Assert.True(AreaGrid.Contains(k, x, z));
        Assert.Equal(k, AreaGrid.KeyOf(AreaGrid.CentreX(k), AreaGrid.CentreZ(k)));
        Assert.True(AreaGrid.TryKeyOf(x, z, out var t) && t == k);
    }

    [Fact]
    public void OutsideClampsToTheEdgeAndReportsIt()
    {
        Assert.False(AreaGrid.TryKeyOf(-1f, 50f, out var a));
        Assert.Equal(new AreaKey(0, 0), a);
        Assert.False(AreaGrid.TryKeyOf(30000f, 23040f, out var b));
        Assert.Equal(new AreaKey(255, 255), b);
    }

    [Fact]
    public void NeighboursStopAtTheMapEdge()
    {
        var corner = new AreaKey(0, 255);
        Assert.False(AreaGrid.Neighbour(corner, -1, 0, out _));
        Assert.False(AreaGrid.Neighbour(corner, 0, 1, out _));
        Assert.True(AreaGrid.Neighbour(corner, 1, -1, out var n));
        Assert.Equal(new AreaKey(1, 254), n);
    }

    [Fact]
    public void SubCellsSplitACellSixBySix()
    {
        var seen = new HashSet<byte>();
        for (int i = 0; i < 6; i++)
            for (int j = 0; j < 6; j++)
            {
                float x = 900f + i * 15f + 7f, z = 1800f + j * 15f + 1f;
                byte s = AreaGrid.SubOf(x, z);
                Assert.Equal(i, AreaGrid.SubX(s));
                Assert.Equal(j, AreaGrid.SubZ(s));
                seen.Add(s);
            }
        Assert.Equal(36, seen.Count);
        Assert.Equal(AreaGrid.SubOf(0f, 0f), AreaGrid.SubOf(90f, 180f));
    }

    [Fact]
    public void DiscHoldsExactlyTheCellsWithinReachPlusMargin()
    {
        float x = 5000f, z = 7000f, reach = 300f;
        var got = Collect(AreaGrid.Disc(x, z, reach, 1));
        float r = reach + AreaGrid.CellM;
        int want = 0;
        for (int i = 0; i < AreaGrid.Across; i++)
            for (int j = 0; j < AreaGrid.Across; j++)
            {
                var k = new AreaKey(i, j);
                bool inside = AreaGrid.DistanceSqToCell(k, x, z) <= r * r;
                Assert.Equal(inside, got.Contains(k));
                if (inside) want++;
            }
        Assert.Equal(want, got.Count);
        Assert.Contains(AreaGrid.KeyOf(x, z), got);
    }

    [Fact]
    public void DiscClipsAtTheMapEdge()
    {
        var got = Collect(AreaGrid.Disc(10f, 10f, 100f, 0));
        Assert.Equal(new HashSet<AreaKey> { new(0, 0), new(1, 0), new(0, 1) }, got);
        Assert.Single(Collect(AreaGrid.Disc(45f, 45f, 0f, 0)));
    }

    static HashSet<AreaKey> Collect(AreaDisc d)
    {
        var s = new HashSet<AreaKey>();
        while (d.Next(out var k)) Assert.True(s.Add(k));
        return s;
    }
}
