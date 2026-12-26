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
        var p = Sandbox.Inlet(1, cm).Place;
        Assert.Equal(WorldConfig.ObjectTileMeters, p.Field.ChunkMeters);
        var near = p.Detail.Cells;
        int across = NodeLayout.Across(near.N, WorldConfig.ReferenceStrideFor(cm));
        Assert.Equal(across * across, near.AmpCount);
        Assert.Equal(near.AmpCount, p.Detail.Offsets.Length);
        var w = Mini.Fine.Ground(1);
        var rock = RockMass.Of(w);
        var stored = new NodeField(w.Config.ReferenceLayout);
        Assert.Equal(2, stored.Layout.Stride);
        rock.BandOffsets().CopyTo(stored.Nodes, 0);
        int n = w.Config.Size;
        for (int i = 0; i < n * n; i++)
        {
            float o = rock.Offset(i);
            Assert.InRange(Math.Abs(stored[i] - o), 0, 0.01f);
            if (i % n % 2 == 1 && i % n < n - 1) Assert.InRange(Math.Abs(2 * o - rock.Offset(i - 1) - rock.Offset(i + 1)), 0, 0.01f);
        }
        var at = Rng.Stream(1, "fine-range");
        for (int k = 0; k < 200; k++)
        {
            float span = near.N * cm, size = at.Range(4f, 24f), x0 = at.Range(0f, span - size), z0 = at.Range(0f, span - size);
            NearField.Range(near, x0, z0, x0 + size, z0 + size, out float lo, out float hi);
            for (int j = 0; j < 8; j++) Assert.InRange(NearField.Sample(near, x0 + size * at.NextFloat(), z0 + size * at.NextFloat()), lo, hi);
        }
        static TerrainDetail Tilt(float cell) => Sandbox.Ground((x, z) => Sandbox.BaseM + 0.3f * x, "temperate-forest", cellMeters: cell).Detail;
        TerrainDetail coarse = Tilt(Sandbox.CellMeters), tilted = Tilt(cm);
        Assert.Equal(coarse.Amplitude(coarse.Size * coarse.Size / 2 + coarse.Size / 2), tilted.Amplitude(tilted.Size * tilted.Size / 2 + tilted.Size / 2), 2);
        var pond = Sandbox.Pond(cellMeters: cm);
        var still = pond.W.Water.Lakes.SelectMany(l => l.Cells).Where(i => !pond.Detail.Cells.HasPiece(i)).ToList();
        Assert.NotEmpty(still);
        Assert.All(still, i => Assert.Equal(pond.W.Height[i], pond.Detail.HeightAt(i % pond.Detail.Size, i / pond.Detail.Size)));
        static int Reeds(ObjectField f)
        {
            int a = f.ChunksAcross, d = TestWorlds.Objects.Objects.FindIndex(o => o.Id == "reeds");
            return Enumerable.Range(0, a * a).Sum(c => f.ChunkOf(c % a, c / a, d).Length);
        }
        int reeds = Reeds(Sandbox.Pond().Place.Field);
        Assert.InRange(Reeds(pond.Place.Field), reeds * 2 / 3, reeds * 3 / 2);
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
