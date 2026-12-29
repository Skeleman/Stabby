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

    [Theory]
    [InlineData(0.002f, 1)]
    [InlineData(0.007f, 0)]
    public void ARiverSplitsOnlyWhereItsFloodsReachTheSea(float slope, int deltas)
    {
        const float span = 3240f, mid = span * 0.5f;
        var w = Sandbox.Island(spanM: span, cellMeters: 45f, rimM: 0f, rainMm: 5000f, terrainOnly: true,
            land: (x, z) => 1f + slope * z + 0.01f * MathF.Abs(x - mid + 0.3f * (z - mid))).W;
        Assert.Equal(deltas, w.Water.Deltas.Count);
        var e = new List<string>();
        WorldChecks.CheckDeltas(w, e);
        WorldChecks.CheckStart(w, e);
        Assert.Empty(e);

        w.Shed();
        WorldChecks.CheckDeltas(w, e);
        Assert.Empty(e);
        foreach (var r in w.Water.Rivers)
            for (int k = 0; k < r.Discharge.Count; k++) r.Discharge[k] *= 1e-4f;
        WorldChecks.CheckDeltas(w, e);
        Assert.Equal(deltas, e.Count(v => v.Contains("above the")));

        e.Clear();
        Array.Clear(w.Height);
        WorldChecks.CheckStart(w, e);
        Assert.Equal(["world has no start"], e);
    }
}
