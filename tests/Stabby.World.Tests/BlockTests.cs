namespace Stabby.World.Tests;

[Trait("Area", "Rock")]
public class BlockTests
{
    [Fact]
    public void OctCodeKeepsNormalsWithinTwoDegrees()
    {
        var r = new Rng(Rng.Mix(711));
        for (int k = 0; k < 2000; k++)
        {
            float x = r.Range(-1f, 1f), y = r.Range(-1f, 1f), z = r.Range(-1f, 1f), l = MathF.Sqrt(x * x + y * y + z * z);
            if (l < 0.1f) continue;
            x /= l; y /= l; z /= l;
            FeatureEdit.OctNormal(FeatureEdit.OctCode(x, y, z), out float qx, out float qy, out float qz);
            Assert.True(x * qx + y * qy + z * qz > MathF.Cos(2f * MathF.PI / 180f), $"normal {x},{y},{z} came back {qx},{qy},{qz}");
        }
    }

    [Fact]
    public void BlockSdfBoundsTheQuantisedBox()
    {
        var e = new FeatureEdit { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Block, P = 10, T = 5, D = -3, S = 2f / 127f, N = 6, R = 0.5f };
        float[,] n = { { 1, 0, 0 }, { -1, 0, 0 }, { 0, 1, 0 }, { 0, -1, 0 }, { 0, 0, 1 }, { 0, 0, -1 } };
        for (int k = 0; k < 6; k++) e.SetBlockPlane(k, FeatureEdit.OctCode(n[k, 0], n[k, 1], n[k, 2]), 127);
        Assert.Equal(6, e.BlockPlanes);
        Assert.True(e.BlockOffset(0) > 1.99f && e.BlockOffset(0) < 2.01f);
        Assert.True(e.BlockSdf(10, 5, -3) < -1.9f);
        Assert.True(MathF.Abs(e.BlockSdf(13, 5, -3) - 1f) < 0.05f);
        Assert.True(e.BlockSdf(11.5f, 6.5f, -1.5f) < 0f);
        Assert.True(e.BlockSdf(12.5f, 7.5f, -0.5f) > 0.8f);
        var sheet = e;
        FeatureEdit.Along(-1f, 0f, out _, out float az);
        Assert.Equal(1f, Math.Abs(az));
        sheet.SetCurve(0.1f, -0.05f, 0.02f, 0.2f);
        Assert.True(sheet.Curved && !e.Curved);
        Assert.Equal(6, sheet.BlockPlanes);
        for (int k = 0; k < 6; k++) Assert.Equal((e.BlockCode(k), e.BlockOffset(k)), (sheet.BlockCode(k), sheet.BlockOffset(k)));
        Assert.True(Math.Abs(sheet.BlockSdf(11.9f, 5f, -3f) - e.BlockSdf(11.9f, 5f, -3f)) < 0.01f);
        Assert.True(Math.Abs(sheet.BlockSdf(11.9f, 5f, -2f) - e.BlockSdf(11.9f, 5f, -2f) - 0.1f) < 0.01f);
    }
}
