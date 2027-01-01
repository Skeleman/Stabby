using Stabby.Content;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Towns")]
public class PadWorkTests
{
    static FeatureEdit Plot(float t = 2f) => new FeatureEdit { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Pad, Ax = -4, Az = 0, Bx = 4, Bz = 0, W = 3, Ay = 10, By = 10, T = t };

    [Fact]
    public void GroundOffsetPicksCutOrFillSides()
    {
        var plot = Plot();
        Assert.Equal(0, ObjectField.PadWork(plot, (x, z) => 10f));
        Assert.Equal(0, ObjectField.PadWork(plot, (x, z) => 10.4f));
        Assert.Equal(0, ObjectField.PadWork(plot, (x, z) => 9.6f));
        Assert.Equal(15, ObjectField.PadWork(plot, (x, z) => 10.8f));
        Assert.Equal(240, ObjectField.PadWork(plot, (x, z) => 9.2f));
    }

    [Fact]
    public void ScarFollowsCoverAndTurnsToRockBelowTheSoil()
    {
        var plot = Plot();
        plot.F = 1 | (2 << 4);
        Assert.Equal(1, plot.PadCuts);
        Assert.Equal(2, plot.PadFills);
        plot.D = 1f;
        Assert.True(plot.PadGap(0, -3.5f, out _) > 0.02f);
        Assert.Equal(0f, plot.PadScar(0, -3.5f, EdgeRule.TinyM, out _));
        Assert.Equal(1f, plot.PadScar(0, -3.5f, FeatureEdit.PadScarFullM, out float soil), 4);
        Assert.Equal(0f, soil);
        Assert.InRange(plot.PadScar(0, -3.5f, 0.3f, out _), 0.01f, 0.99f);
        Assert.Equal(1f, plot.PadScar(0, -3.5f, 1.5f, out float rock), 4);
        Assert.Equal(1f, rock, 4);
        Assert.Equal(1f, plot.PadScar(0, 0, 1f, out _), 4);
        Assert.Equal(0f, plot.PadScar(0, 0, 0.1f, out _));
        Assert.True(plot.PadScar(0, -20f, 1f, out _) < 0f);
    }

    [Theory]
    [InlineData(0.1f, 1f, EdgeRule.None)]
    [InlineData(-0.1f, 1f, EdgeRule.None)]
    [InlineData(-0.4f, 1f, EdgeRule.SoilBank)]
    [InlineData(-0.6f, 1f, EdgeRule.Wall)]
    [InlineData(0.6f, 1f, EdgeRule.SoilScar)]
    [InlineData(1.4f, 1f, EdgeRule.RockFace)]
    [InlineData(0.4f, 0f, EdgeRule.RockFace)]
    public void HeightAndSoilPickTheTreatment(float cut, float soil, int kind) => Assert.Equal(kind, EdgeRule.Treat(cut, soil));

    [Fact]
    public void SpoilHeapIsALowMoundWithABuriedRim()
    {
        int[] most = { 592, 164, 100, 100, 100 };
        for (int lod = 0; lod < most.Length; lod++)
        {
            var m = ObjectMeshes.Build(ObjectPart.PadWork, ObjectMeshes.Key("pad-work", 0, ObjectField.PadSpoilVariant), lod);
            Assert.InRange(m.Indices.Length / 3, 1, most[lod]);
            float top = float.MinValue;
            for (int i = 0; i < m.VertexCount; i++)
            {
                float x = m.Positions[3 * i], y = m.Positions[3 * i + 1], z = m.Positions[3 * i + 2];
                top = Math.Max(top, y);
                Assert.True(x * x + z * z < 0.64f);
                if (x * x + z * z > 0.49f) Assert.True(y < 0f);
            }
            Assert.InRange(top, 0.1f, 0.2f);
        }
    }

    [Fact]
    public void FillEdgesAreWalledAndTheCheckFailsWithoutWalls()
    {
        var p = Mini.Main.At(1);
        var field = p.Field.Fresh(p.Edits, p.Field.Discoveries());
        var grid = new EditGrid(p.Edits, p.W.Config.Size * p.W.Config.CellMeters);
        bool Fill(ObjectField.EdgeWall w) => w.Piece.Variant != ObjectField.PadSpoilVariant;
        Assert.Null(WorldChecks.EdgeFault(grid, field));
        var heaps = field.EdgeWalls.Where(w => !Fill(w)).Select(w => w.Piece).ToList();
        Assert.NotEmpty(heaps);
        var drawn = new DetailGround { Detail = field.GroundDetail };
        Assert.All(heaps, o => Assert.InRange(o.Y - Walk.Surface(drawn, grid.Cell(o.X, o.Z), Features.LatticeStepM, o.X, o.Z, o.Y + 3f, o.Y - 8f), -0.2f, 0.2f));
        int at = field.EdgeWalls.FindIndex(Fill);
        var held = field.EdgeWalls[at];
        var askew = held;
        askew.Piece.Qx = 0.2f * held.Piece.Qy;
        askew.Piece.Qz = 0.2f * held.Piece.Qw;
        int tall = field.EdgeWalls.FindIndex(w => Fill(w) && field.EdgePads[w.Pad].H > 1f);
        var kept = field.EdgeWalls[tall];
        var clear = kept;
        var side = PadSide.Of(field.EdgePads[kept.Pad], kept.Side);
        clear.Piece.X += ObjectField.EdgeSetM * side.Ox;
        clear.Piece.Z += ObjectField.EdgeSetM * side.Oz;
        field.EdgeWalls[tall] = clear;
        Assert.Contains("stands clear of its bed", WorldChecks.EdgeFault(grid, field));
        clear = kept;
        clear.Piece.X -= ObjectField.EdgeSetM * side.Ox;
        clear.Piece.Z -= ObjectField.EdgeSetM * side.Oz;
        field.EdgeWalls[tall] = clear;
        Assert.Contains("stands behind the bank", WorldChecks.EdgeFault(grid, field));
        field.EdgeWalls[tall] = kept;
        Assert.True(field.EdgePads[kept.Pad].Fine);
        field.EdgePads[kept.Pad].Fine = false;
        Assert.Contains(WorldChecks.EdgeFaults(grid, field), f => f.Contains("meshed too coarsely"));
        field.EdgePads[kept.Pad].Fine = true;
        field.EdgeWalls[at] = askew;
        Assert.Contains("leaves the line of its bed", WorldChecks.EdgeFault(grid, field));
        field.EdgeWalls[at] = held;
        int inner = field.EdgeWalls.FindIndex(w => Fill(w) && Structures.PadCoped(w.Piece.Variant) && Enumerable.Range(0, 2).All(end => field.EdgeWalls.Any(o => o.Pad == w.Pad && o.Side == w.Side && Structures.PadCoped(o.Piece.Variant) && EndGap(w.Piece, 2 * end - 1, o.Piece) < 0.05f)));
        var piece = field.EdgeWalls[inner];
        field.EdgeWalls.RemoveAt(inner);
        Assert.Contains(WorldChecks.EdgeFaults(grid, field), f => f.Contains("breaks off without an end"));
        field.EdgeWalls.Insert(inner, piece);
        var every = field.EdgeWalls.ToArray();
        field.EdgeWalls.RemoveAll(w => w.Pad == kept.Pad && w.Side == kept.Side && Math.Abs((w.Piece.X - kept.Piece.X) * side.Tx + (w.Piece.Z - kept.Piece.Z) * side.Tz) < 0.1f);
        Assert.Contains(WorldChecks.EdgeFaults(grid, field), f => f.Contains("stops while its bank goes on"));
        field.EdgeWalls.Clear();
        field.EdgeWalls.AddRange(every);
        var level = field.EdgePads[kept.Pad];
        field.EdgePads[kept.Pad].Ay += 1f;
        field.EdgePads[kept.Pad].By += 1f;
        clear = kept;
        clear.Piece.Y += 1f;
        field.EdgeWalls[tall] = clear;
        Assert.Contains(WorldChecks.EdgeFaults(grid, field), f => f.Contains("below the top of the retaining wall"));
        field.EdgePads[kept.Pad] = level;
        field.EdgeWalls[tall] = kept;
        var set = field.EdgeWalls.ToArray();
        for (int i = 0; i < set.Length; i++)
        {
            var up = set[i];
            up.Piece.Y += field.EdgePads[up.Pad].H;
            field.EdgeWalls[i] = up;
        }
        Assert.Contains(WorldChecks.EdgeFaults(grid, field), f => f.Contains("without a retaining wall"));
        field.EdgeWalls.Clear();
        Assert.Contains("without a retaining wall", WorldChecks.EdgeFault(grid, field));
    }

    static float EndGap(in ObjectInstance a, int end, in ObjectInstance b)
    {
        ObjectField.Rotate(a, 0.5f * end * ObjectField.WallWidth(a), 0, 0, out float ax, out _, out float az);
        ObjectField.Rotate(b, -0.5f * end * ObjectField.WallWidth(b), 0, 0, out float bx, out _, out float bz);
        return Math.Abs(a.X + ax - b.X - bx) + Math.Abs(a.Z + az - b.Z - bz);
    }

    [Fact]
    public void PlotWithoutABuildingGetsTheSameEdges()
    {
        var p = Mini.SlopeFarm.At(1);
        float cm = p.W.Config.CellMeters, span = p.W.Config.Size * cm;
        var detail = new TerrainDetail(p.W);
        float Ground(float x, float z) => ObjectField.GroundAt(detail, cm, x, z);
        for (float z = 0.1f * span; z < 0.9f * span; z += 21f)
            for (float x = 0.1f * span; x < 0.9f * span; x += 19f)
            {
                float a = Ground(x - 8, z), b = Ground(x + 8, z), level = 0.5f * (a + b);
                if (level < 5f || Math.Abs(a - b) is < 2.2f or > 3f || p.W.Water.River((int)(z / cm) * p.W.Config.Size + (int)(x / cm))) continue;
                var plot = new FeatureEdit { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Pad, R = 0.5f, T = ObjectField.PadBatterM, Ax = x - 6, Az = z, Bx = x + 6, Bz = z, W = 4, Ay = level, By = level };
                var pads = new List<FeatureEdit>();
                if (!p.Field.LevelPlot(plot, 4f, 0, Array.Empty<FeatureEdit>(), pads)) continue;
                var edits = pads.Concat(p.Edits).ToArray();
                var field = p.Field.Fresh(edits, p.Field.Discoveries());
                var others = p.Field.EdgeWalls.Select(e => e.Piece).Where(o => Math.Abs(o.X - x) + Math.Abs(o.Z - z) > 40f).ToArray();
                Assert.NotEmpty(others);
                Assert.Empty(others.Except(field.EdgeWalls.Select(e => e.Piece)));
                int own = Array.FindIndex(field.EdgePads, e => e.Ax == plot.Ax && e.Az == plot.Az);
                Assert.True(own >= 0);
                Assert.NotEqual(0, field.EdgePads[own].PadFills);
                Assert.NotEqual(0, field.EdgePads[own].PadCuts);
                var grid = new EditGrid(edits, span);
                Assert.Null(WorldChecks.EdgeFault(grid, field));
                int fill = field.EdgeWalls.FindIndex(e => e.Pad == own && e.Piece.Variant != ObjectField.PadSpoilVariant);
                var hill = Enumerable.Range(0, 4).Select(k => PadSide.Of(field.EdgePads[own], k)).First(k => k.Cut && !k.Fill);
                Assert.DoesNotContain(field.EdgeWalls, e => e.Pad == own && e.Side == hill.Side && e.Piece.Variant != ObjectField.PadSpoilVariant);
                var front = field.EdgeWalls[fill];
                front.Side = hill.Side;
                (front.Piece.X, front.Piece.Y, front.Piece.Z) = (hill.X(hill.Reach, 0f), level + 1f, hill.Z(hill.Reach, 0f));
                field.EdgeWalls.Add(front);
                Assert.Contains("stands in front of a cut", WorldChecks.EdgeFault(grid, field));
                field.EdgeWalls.Remove(front);
                var town = field.TownPlans()[0];
                var grounds = town.Grounds;
                for (float by = 0f; by < 1f; by += 0.15f)
                {
                    town.Grounds = [new RoadSegment { X0 = hill.X(hill.Reach + by - 4f, by), Z0 = hill.Z(hill.Reach + by - 4f, by), X1 = hill.X(hill.Reach + by + 6f, by), Z1 = hill.Z(hill.Reach + by + 6f, by), HalfWidth = 2.5f + RoadSegment.GroundLapM, Kind = RoadSegment.Yard }];
                    Assert.Contains("climbs a cut face", WorldChecks.EdgeFault(grid, field));
                    Assert.True(field.GroundsOffCuts(edits));
                    Assert.Null(WorldChecks.EdgeFault(grid, field));
                    Assert.Contains(town.Grounds, g => g.Distance(x, z) < 5f);
                }
                town.Grounds = grounds;
                var plain = Array.ConvertAll(edits, e => { if (e.Ax == plot.Ax && e.Az == plot.Az) e.F = (int)e.F | FeatureEdit.PadTread << 8; return e; });
                Assert.Contains(WorldChecks.EdgeFaults(new EditGrid(plain, span), field), e => e.StartsWith("cut edge", StringComparison.Ordinal) && e.EndsWith("with an untreated face", StringComparison.Ordinal));
                return;
            }
        Assert.Fail("no open slope takes a plot");
    }

    [Fact]
    public void EveryVariantBuilds()
    {
        for (int v = 0; v < Structures.PadWorkVariants; v++)
            Assert.NotEmpty(ObjectMeshes.Build(ObjectPart.PadWork, ObjectMeshes.Key("pad-work", 0, v), 0).Positions);
    }

    [Fact]
    public void EachUseNamesExactlyOneValidVariant()
    {
        string root = ContentLoader.FindContentRoot(AppContext.BaseDirectory), json = File.ReadAllText(Path.Combine(root, "materials.json"));
        var geology = ContentLoader.LoadGeology(root);
        var cut = ContentLoader.ParseMaterials(json, "test", geology).Variant(SurfaceVariant.Cut);
        Assert.True(cut.PatternIndex > 0);
        foreach (var (from, to) in new[] { ("\"id\": \"cut\"", "\"id\": \"carved\""), ("\"pattern\": \"hewn\"", "\"pattern\": \"brick\""), ("\"relief\": 0.35", "\"relief\": 2") })
        {
            Assert.Contains(from, json);
            Assert.Throws<InvalidDataException>(() => ContentLoader.ParseMaterials(json.Replace(from, to), "test", geology));
        }
    }
}
