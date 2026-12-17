using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Hydrology")]
public class DeltaApexTests
{
    [Theory]
    [InlineData(1, 48, 1600f)]
    [InlineData(1, 48, 4000f)]
    public void ConeIslandInHeavyRainBuildsDeltaSegments(ulong seed, int cells, float peak)
    {
        float cm = peak > 1000f ? 30f : Sandbox.CellMeters, mid = cells / 2 * cm;
        var hy = Sandbox.Island(cells: cells, cellMeters: peak > 1000f ? 30f : Sandbox.CellMeters, rim: peak > 1000f ? 1 : 4, rainMm: 4e6f, seed: seed, land: (x, z) =>
        {
            float d = (float)Math.Sqrt((x - mid) * (x - mid) + (z - mid) * (z - mid)) / mid;
            return Sandbox.BaseM + peak * Math.Max(0f, 1f - d);
        }).W.Water;
        foreach (var d in hy.Deltas) Assert.True(d.Main >= 0 && d.Main < hy.Rivers.Count);
    }
}
