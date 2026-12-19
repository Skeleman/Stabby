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
}
