using System;
using System.Runtime.InteropServices;
using Stabby.Content;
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

    [Fact]
    public void BorderShapesWrapAndLoseTheirFinestPiecesFirst()
    {
        var lib = ContentLoader.LoadMaterials(ContentLoader.FindContentRoot(AppContext.BaseDirectory));
        Assert.Equal(0, 1024 / BorderShapes.TuftM % 1);
        Assert.Equal(0, 1024 / BorderShapes.CrumbM % 1);
        foreach (var tile in SurfaceTextures.Tiles(lib).TakeLast(2))
        {
            var p = SurfaceTextures.Compute(tile);
            Assert.Equal(128u | 128u << 8 | 128u << 16 | 128u << 24, p[^1]);
            double before = double.MaxValue;
            for (int s = tile.Size, at = 0; s >= 4; at += s * s, s /= 2)
            {
                double power = 0, seam = 0, step = 0;
                int clipped = 0;
                for (int y = 0; y < s; y++)
                    for (int x = 0; x < s; x++)
                    {
                        float v = BorderShapes.Unpack(p[at + y * s + x], 0), next = BorderShapes.Unpack(p[at + y * s + (x + 1) % s], 0);
                        power += v * v;
                        if (Math.Abs(v) >= BorderShapes.Range) clipped++;
                        if (x == s - 1) seam += Math.Abs(next - v);
                        else step += Math.Abs(next - v);
                    }
                power = Math.Sqrt(power / (s * s));
                Assert.True(power <= 1.1 * before, $"{tile.Name} gains strength at {s}: {power:F3} after {before:F3}");
                Assert.True(s < 64 || seam / s < 1.5 * step / (s * (s - 1)) + 0.01, $"{tile.Name} does not wrap at {s}");
                Assert.True(clipped < 0.001 * s * s, $"{tile.Name} clips {clipped} of {s * s} texels");
                before = power;
            }
        }
    }
}
