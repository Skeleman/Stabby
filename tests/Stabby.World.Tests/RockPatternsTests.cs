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
            if (p != RockPatterns.Laminae && p != RockPatterns.Bands) continue;
            float off = 0;
            int count = 0;
            for (int y = 0; y < n; y += 11)
                for (int x = 0; x < n; x += 13, count++)
                {
                    float fine = 0;
                    for (int i = 0; i < 16; i++) fine += (RockPatterns.Pixel(p, 4 * x + i % 4, 4 * y + i / 4, 4 * n) & 255) / 16f;
                    off += MathF.Pow((RockPatterns.Pixel(p, x, y, n) & 255) - fine, 2);
                }
            Assert.True(MathF.Sqrt(off / count) < (p == RockPatterns.Bands ? 1.2f : 4f), $"{RockPatterns.Globals[p]} reads a thin line on one row only ({MathF.Sqrt(off / count):F2})");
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
        static float Kept(int waves)
        {
            const int size = 64;
            uint[] stripes = new uint[size * size], half = new uint[size * size / 4];
            for (int i = 0; i < stripes.Length; i++) stripes[i] = (uint)MathF.Round(128 + 100 * MathF.Cos(2 * MathF.PI * waves * (i / size + 0.5f) / size)) * 0x01010101u;
            RockPatterns.Downsample(stripes, size, half);
            return MathF.Sqrt(2 * half.Average(v => ((v & 255) - 128f) * ((v & 255) - 128f))) / 100;
        }
        Assert.True(Kept(21) < 0.2f && Kept(8) > 0.9f, $"lines too fine for the half size keep {Kept(21):F2}, lines it can hold keep {Kept(8):F2}");
    }
}
