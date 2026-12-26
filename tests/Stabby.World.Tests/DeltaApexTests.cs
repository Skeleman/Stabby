using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Water")]
public class DeltaApexTests
{
    [Theory]
    [InlineData(1, 1440f, 1600f)]
    [InlineData(1, 1440f, 4000f)]
    public void ConeIslandInHeavyRainBuildsDeltaSegments(ulong seed, float spanM, float peak)
    {
        float mid = spanM * 0.5f;
        var hy = Sandbox.Island(spanM: spanM, cellMeters: 30f, rimM: 0f, rainMm: 4e6f, seed: seed, terrainOnly: true, land: (x, z) =>
        {
            float d = (float)Math.Sqrt((x - mid) * (x - mid) + (z - mid) * (z - mid)) / mid;
            return Sandbox.BaseM + peak * Math.Max(0f, 1f - d);
        }).W.Water;
        foreach (var d in hy.Deltas) Assert.True(d.Main >= 0 && d.Main < hy.Rivers.Count);
    }
}
