using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Mesh")]
[Trait("Area", "Caves")]
[Trait("Area", "Rock")]
public class FineGridTests
{
    [Fact]
    [Trait("Tier", "T3")]
    public void FourKCellsPlaceFeaturesOnTheGrid()
    {
        float cm = Mini.Fine.CellMeters;
        for (ulong seed = 1; seed <= Mini.Shared; seed++)
        {
            var fine = Mini.Fine.Ground(seed);
            Assert.False(fine.Authored || Blocks.Clusters(fine.Config.CellMeters), "the wall check compares nothing on a world erosion did not make at fine cells");
            Assert.Empty(WorldChecks.Run(fine, WorldChecks.Unplaced, null));
        }
        foreach (var m in new[] { Mini.Cliffs, Mini.FineCliffs }) Assert.Empty(WorldChecks.Run(m.Ground(1), WorldChecks.Unplaced, null));
        const int knots = 81;
        const float width = 2.5f, cx = 40.3f, cz = 40.1f, alongLimit = 0.005f;
        foreach (float wallCm in new[] { 11.25f, 5.625f })
            foreach (float deg in new[] { 45f, 26.565f })
            {
                float ux = MathF.Cos(deg * MathF.PI / 180f), uz = MathF.Sin(deg * MathF.PI / 180f), drop = 2f * width * wallCm;
                var h = new float[knots * knots];
                for (int k = 0; k < h.Length; k++) h[k] = 200f + drop * Math.Clamp(0.5f + (uz * (k % knots - cx) - ux * (k / knots - cz)) / width, 0f, 1f);
                var cells = new NearArrays(knots, wallCm, 0, 0, 0, 0, 0, 0, new float[1], 1, 0, 0, 1, h, null, null, null, null, Array.Empty<RiverPiece>(), null, Array.Empty<int>(), null, null, null, null, null);
                foreach (float s in new[] { width / 6f, -width / 6f })
                {
                    float lo = float.MaxValue, hi = float.MinValue;
                    for (float t = -12f; t <= 12f; t += 0.02f)
                    {
                        float v = NearField.Base(cells, cx - uz * s + ux * t, cz + ux * s + uz * t);
                        lo = MathF.Min(lo, v);
                        hi = MathF.Max(hi, v);
                    }
                    Assert.True(hi - lo <= alongLimit * wallCm, $"a straight {deg} degree cliff at {wallCm} m cells varies {hi - lo:F3} m along its contour");
                }
            }
        var p = Sandbox.Inlet(1, cm).Place;
        var failures = new List<string>();
        WorldChecks.CheckTiles(p.Edits, cm, failures);
        var missing = new HashSet<int> { FeatureEdit.Arch, FeatureEdit.Cave, FeatureEdit.Tor, FeatureEdit.Mine, FeatureEdit.Butte, FeatureEdit.Cenote, FeatureEdit.SeaStack };
        missing.ExceptWith(p.Edits.Select(e => e.Shape));
        for (ulong seed = 1; seed <= Mini.Tries && missing.Count > 0; seed++)
            foreach (var make in new Func<Sandbox>[] { () => Sandbox.Uplands(seed, cm), () => Sandbox.Inlet(seed + 1, cm) })
            {
                if (missing.Count == 0) break;
                var box = make();
                var edits = Features.Rock(box.W, box.Detail).Edits;
                missing.ExceptWith(edits.Select(e => e.Shape));
                WorldChecks.CheckTiles(edits, cm, failures);
            }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
        Assert.True(missing.Count == 0, $"no box holds {string.Join(", ", missing.Select(s => FeatureEdit.ShapeNames[s]))}");
    }

    [Theory]
    [InlineData(2048)]
    [InlineData(4096)]
    public void TheWidestButteFitsAFeatureTile(int size)
    {
        float cm = WorldConfig.CellMetersFor(size), apron = Landforms.ButteApron * Landforms.ButteMaxSlope * Landforms.ButteMaxRise;
        var w = Sandbox.Flat(spanM: 720f, cellMeters: cm).W;
        var anywhere = Enumerable.Repeat(true, w.BiomeIds.Length).ToArray();
        int site = Landforms.ButteSite(w, RockMass.Of(w), anywhere, 0, 0, Landforms.ButteReach(Landforms.ButteMaxCap, apron), Landforms.ButteFoot(Landforms.ButteMaxCap, apron), Landforms.ButteMaxRise);
        Assert.True(site >= 0, $"no room for the widest butte on flat dry ground at {cm} m cells");
    }
}
