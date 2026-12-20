using System;
using Stabby.World;
using Xunit;

namespace Stabby.World.Tests;

[Trait("Area", "Materials")]
public class RockPatternsTests
{
    [Fact]
    public void PatternsTileAndCarrySlopesAndMasks()
    {
        int n = RockPatterns.Size;
        for (int p = 0; p < RockPatterns.Globals.Length; p++)
        {
            int worst = 0;
            for (int k = 0; k < 160; k++)
            {
                int x = (k * 97) % n, y = (k * 61 + 7) % n;
                uint a = RockPatterns.Pixel(p, x, y, n), b = RockPatterns.Pixel(p, x + n, y, n), c = RockPatterns.Pixel(p, x, y + n, n);
                for (int s = 0; s < 32; s += 8)
                {
                    int va = (int)(a >> s & 255);
                    worst = Math.Max(worst, Math.Max(Math.Abs(va - (int)(b >> s & 255)), Math.Abs(va - (int)(c >> s & 255))));
                }
            }
            Assert.True(worst <= 2, $"{RockPatterns.Globals[p]} does not wrap ({worst})");
            Assert.Equal(RockPatterns.Pixel(p, 13, 41, n), RockPatterns.Pixel(p, 13, 41, n));
        }
    }

    [Fact]
    public void CompositeKeepsGrainWithoutPatternsAndMipsAverage()
    {
        int n = RockPatterns.Size;
        var src = new uint[(RockPatterns.Globals.Length - 1) * n * n];
        for (int p = 1; p < RockPatterns.Globals.Length; p++)
            for (int y = 0; y < n; y += 37)
                for (int x = 0; x < n; x += 41) src[(p - 1) * n * n + y * n + x] = RockPatterns.Pixel(p, x, y, n);
        uint flat = RockPatterns.Composite(src, new float[LibraryMaterial.PatternNames.Length], true, 5, 9, RockPatterns.CompositeSize);
        Assert.NotEqual(128u | 128u << 8 | 128u << 16, flat);
        Assert.Equal(flat, RockPatterns.Composite(src, new float[LibraryMaterial.PatternNames.Length], true, 5, 9, RockPatterns.CompositeSize));
        var w = new float[] { 1, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f };
        Assert.Equal(RockPatterns.Composite(src, w, true, 0, 0, RockPatterns.CompositeSize), RockPatterns.Composite(src, w, true, 0, 0, RockPatterns.CompositeSize));
        var chain = new uint[RockPatterns.ChainLength(2)];
        chain[0] = 0x04040404; chain[1] = 0x08080808; chain[2] = 0; chain[3] = 0x04040404;
        RockPatterns.Downsample(chain, 2, chain.AsSpan(4));
        Assert.Equal(0x04040404u, chain[4]);
        Assert.Equal(5, RockPatterns.ChainLength(2));
    }
}
