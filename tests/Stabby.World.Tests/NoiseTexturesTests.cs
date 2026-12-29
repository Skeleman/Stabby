using System;
using System.Runtime.InteropServices;
using Stabby.World;
using Xunit;

namespace Stabby.World.Tests;

[Trait("Area", "Materials")]
public class NoiseTexturesTests
{
    [Fact]
    public void StoredGradientsMatchTheValueAndTheTileWraps()
    {
        foreach (var f in new[] { NoiseTextures.Gradient(), NoiseTextures.Value() })
        {
            int n = NoiseTextures.Side;
            double err = 0, mag = 0;
            for (int y = 0; y < n; y += 3)
                for (int x = 0; x < n; x += 3)
                {
                    int i = (y * n + x) * 4, xe = (y * n + (x + 1) % n) * 4, xw = (y * n + (x + n - 1) % n) * 4;
                    int yn = (((y + 1) % n) * n + x) * 4, ys = (((y + n - 1) % n) * n + x) * 4;
                    float dx = (f[xe] - f[xw]) * NoiseTextures.TexelsPerCell / 2, dy = (f[yn] - f[ys]) * NoiseTextures.TexelsPerCell / 2;
                    err += Math.Abs(dx - f[i + 1]) + Math.Abs(dy - f[i + 2]);
                    mag += Math.Abs(f[i + 1]) + Math.Abs(f[i + 2]);
                }
            Assert.True(err < 0.08 * mag, $"gradient error {err / mag:F3}");
        }
    }

    [Fact]
    public void HalfChainHoldsEveryMip()
    {
        var h = MemoryMarshal.Cast<uint, ushort>(SurfaceTextures.Compute(SurfaceTextures.Noise()[0]));
        Assert.Equal(NoiseTextures.MipOffset(NoiseTextures.Mips), h.Length);
        var f = NoiseTextures.Gradient();
        for (int i = 0; i < 4096; i += 7) Assert.True(Math.Abs(NoiseTextures.FromHalf(h[i]) - f[i]) < 2e-3f * Math.Max(1, Math.Abs(f[i])));
        float most = 0;
        for (int i = 0; i < f.Length; i += 4) most = Math.Max(most, Math.Abs(f[i]));
        Assert.True(most < 1.39f, $"noise reaches {most}, over the 1.4 the water edge exit relies on");
        Assert.Equal(1f, NoiseTextures.FromHalf(NoiseTextures.ToHalf(1f)));
        Assert.Equal(-0.5f, NoiseTextures.FromHalf(NoiseTextures.ToHalf(-0.5f)));
    }
}
