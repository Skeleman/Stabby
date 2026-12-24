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
        for (ulong seed = 1; seed <= Mini.Shared; seed++) Assert.Empty(WorldChecks.Run(Mini.Fine.Ground(seed), WorldChecks.Unplaced, null));
        foreach (var m in new[] { Mini.Cliffs, Mini.FineCliffs }) Assert.Empty(WorldChecks.Run(m.Ground(1), WorldChecks.Unplaced, null));
        var fine = Mini.FineCliffs.Ground(1);
        Assert.Null(WorldChecks.RippleFault(WorldChecks.WallRipple(fine, new TerrainDetail(fine), out float plainM, out int steep), plainM, steep));
        const int knots = 81;
        string WallFault(Func<float, float, float> surface, float x, float z, float ux, float uz)
        {
            var h = new float[knots * knots];
            for (int k = 0; k < h.Length; k++) h[k] = surface(k % knots, k / knots);
            float lin = WorldChecks.CellRipple((px, pz) => WorldChecks.Bilinear(h, knots, px, pz), x, z, ux, uz);
            return WorldChecks.RippleFault(WorldChecks.CellRipple(surface, x, z, ux, uz), lin, WorldChecks.WallRippleMinCells);
        }
        foreach (float wallCm in new[] { 11.25f, 5.625f })
        {
            float ux = 0.866f, uz = 0.5f, drop = 1.5f * wallCm, rad = 90f / wallCm;
            Func<float, float, float> face = (px, pz) => drop * (uz * px - ux * pz);
            Func<float, float, float> teeth = (px, pz) => face(px, pz) + 0.025f * MathF.Cos(2f * MathF.PI * px);
            Func<float, float, float> corner = (px, pz) => -drop * MathF.Sqrt((px - 40f) * (px - 40f) + (pz - 40f) * (pz - 40f));
            Assert.Null(WallFault(face, 40f, 40f, ux, uz));
            Assert.Null(WallFault(corner, 40f + rad * ux, 40f + rad * uz, -uz, ux));
            Assert.NotNull(WallFault(teeth, 40f, 40f, ux, uz));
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
