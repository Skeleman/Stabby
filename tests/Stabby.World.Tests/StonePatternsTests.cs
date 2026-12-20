using System;
using Stabby.Content;
using Stabby.World;
using Xunit;

namespace Stabby.World.Tests;

[Trait("Area", "Materials")]
public class StonePatternsTests
{
    static readonly MaterialLibrary Materials = ContentLoader.LoadMaterials(ContentLoader.FindContentRoot(AppContext.BaseDirectory));

    [Fact]
    public void StoneBedsBakeDeterministicVariedStonesMatchingTheirMaterialColour()
    {
        var table = Materials.GroundTable();
        var slots = StonePatterns.Slots(Materials);
        int beds = 0;
        const int n = 128;
        for (int gi = 0; gi < table.Count; gi++)
        {
            if (slots[gi] < 0) continue;
            beds++;
            var m = table[gi];
            var p = StonePatterns.Params(m.Ground.Stones, m.Id);
            var a = new uint[n * n];
            var r = new uint[n * n];
            StonePatterns.Bake(p, n, a, r);
            var a2 = new uint[n * n];
            var r2 = new uint[n * n];
            StonePatterns.Bake(p, n, a2, r2);
            Assert.Equal(a, a2);
            Assert.Equal(r, r2);
            double sr = 0, sg = 0, sb = 0, sl = 0, sl2 = 0, aoLo = 1;
            for (int i = 0; i < n * n; i++)
            {
                StonePatterns.Shade(a[i], r[i], out float cr, out float cg, out float cb);
                sr += cr; sg += cg; sb += cb;
                double l = 0.2126 * cr + 0.7152 * cg + 0.0722 * cb;
                sl += l; sl2 += l * l;
                aoLo = Math.Min(aoLo, (r[i] >> 24) / 255.0);
            }
            int N = n * n;
            double mean = sl / N, sd = Math.Sqrt(Math.Max(0, sl2 / N - mean * mean));
            Assert.True(sd > 0.25 * mean, $"{m.Id} stones too uniform: lum sd {sd:F3} of mean {mean:F3}");
            Assert.True(aoLo < 0.85, $"{m.Id} gaps never darken ({aoLo:F2})");
            double[] lin = { sr / N, sg / N, sb / N };
            for (int k = 0; k < 3; k++)
            {
                double x = (m.Color >> (16 - 8 * k) & 255) / 255.0;
                double want = x * (x * (x * 0.305306 + 0.682171) + 0.012523);
                Assert.True(Math.Abs(lin[k] - want) < 0.25 * want + 0.01, $"{m.Id} colour {m.Color:x6} channel {k}: bake mean {lin[k]:F3}, material {want:F3}");
            }
        }
        Assert.True(beds >= 2, "fewer than two ground materials carry a stone bed");
    }
}
