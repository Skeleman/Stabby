using System;
using Stabby.World;
using Xunit;

namespace Stabby.World.Tests;

public class ApronTests
{
    [Fact]
    public void CliffFootGetsConcaveApronAtRepose()
    {
        const int n = 96;
        const float cm = 10f;
        var c = new WorldConfig { Size = n, CellMeters = cm };
        var s = new WorldSketch { Size = n };
        var h = new float[n * n];
        var sea = new bool[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int i = y * n + x;
                h[i] = x < 40 ? 200f : x <= 52 ? 200f - 15f * (x - 40) : 20f - 0.5f * (x - 52);
                sea[i] = x == n - 1;
            }
        var before = (float[])h.Clone();
        int raised = Aprons.Raise(c, s, sea, h);
        Assert.True(raised > 0, "no apron below the cliff");
        int row = n / 2 * n;
        for (int x = 0; x < 41; x++) Assert.Equal(before[row + x], h[row + x]);
        float foot = 20f, cap = Math.Min(Aprons.Share * (1f + Aprons.ShareSwing) * 180f, Aprons.MaxDropM) + 0.01f;
        float last = float.MaxValue;
        for (int x = 53; x < n - 2; x++)
        {
            float a = h[row + x] - before[row + x], b = h[row + x + 1] - before[row + x + 1];
            Assert.True(h[row + x] - foot <= cap, $"apron at x {x} rises {h[row + x] - foot} m over the foot");
            if (a <= 0f || b <= 0f) continue;
            float slope = (h[row + x] - h[row + x + 1]) / cm;
            Assert.True(slope <= Aprons.Repose + 0.05f, $"apron slope {slope} at x {x} is past repose");
            Assert.True(slope <= last + 0.05f, $"apron steepens outward at x {x}: {slope} after {last}");
            last = slope;
        }
    }
}
