using System.Globalization;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Mesh")]
public class LodStitchTests
{
    struct StepColumns : IColumnField
    {
        public float Height(int i, int k) => At(i * 2f, k * 2f);
        public float At(float x, float z) => x < 20f ? 4f : x > 24f ? 34f : 4f + 7.5f * (x - 20f);
    }

    [Fact]
    public void CellTargetMatchesTheWholeEditList()
    {
        const float s = 2f;
        var rng = Rng.Stream(TestWorlds.DefaultSeed, "lod-stitch-test");
        var items = new FeatureEdit[24];
        for (int q = 0; q < items.Length; q++)
        {
            float r = rng.Range(1f, 2.2f), x = rng.Range(16f, 28f), z = rng.Range(0f, 48f), y = new StepColumns().At(x, z) + rng.Range(-1f, 1f);
            items[q] = q % 6 == 5
                ? new FeatureEdit { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Cave, R = r, Ax = x - 3f, Ay = y, Az = z, Bx = x + 3f, By = y, Bz = z }
                : new FeatureEdit { Kind = FeatureEdit.Add, Shape = FeatureEdit.Boulder, R = r, N = 0.1f * r, S = 0.37f, Ax = x - 0.5f, Ay = y, Az = z, Bx = x + 0.5f, By = y, Bz = z };
        }
        int shared = 0;
        foreach (int count in new[] { 3, 8, 24 })
        {
            var edits = new EditArray { Items = items[..count] };
            for (int ci = 7; ci < 15; ci++)
                for (int ck = 1; ck < 22; ck += 2)
                {
                    var few = new CellEdits<EditArray>(edits, (ci - 1) * s, (ck - 1) * s, (ci + 2) * s, (ck + 2) * s);
                    for (int n = 0; n < 8; n++)
                    {
                        float px = (ci + rng.Range(0f, 1f)) * s, py = rng.Range(0f, 36f), pz = (ck + rng.Range(0f, 1f)) * s, d = rng.Range(-12f, 2f);
                        Assert.Equal(Features.Edit(edits, d, px, py, pz, true), Features.Edit(few, d, px, py, pz, true));
                    }
                    for (int cj = 0; cj < 18; cj += 2)
                    {
                        int whole = SurfaceNets.CoarseVertex(new StepColumns(), edits, s, ci, cj, ck, out float x, out float y, out float z, out float nx, out float ny, out float nz);
                        int cell = LodStitch.Cell(new StepColumns(), edits, s, ci, cj, ck, out var p);
                        bool near = System.Math.Abs(whole - cj) <= LodStitch.StitchReachCells;
                        string at = string.Create(CultureInfo.InvariantCulture, $"{count} edits, cell {ci},{cj},{ck}");
                        Assert.True(near == (System.Math.Abs(cell - cj) <= LodStitch.StitchReachCells), at);
                        if (!near) continue;
                        shared++;
                        Assert.True((whole, x, y, z, nx, ny, nz) == (cell, p.X, p.Y, p.Z, p.NX, p.NY, p.NZ), at);
                    }
                }
        }
        Assert.True(shared > 500, $"only {shared} targets");
    }
}
