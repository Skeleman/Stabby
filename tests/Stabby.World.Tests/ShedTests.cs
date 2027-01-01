using System.Reflection;
using Stabby.Content;

namespace Stabby.World.Tests;

[Trait("Area", "Towns")]
public class ShedTests
{
    internal static T Copy<T>(T o) => (T)typeof(object).GetMethod("MemberwiseClone", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(o, null)!;

    [Fact]
    public void ShedWorldKeepsItsObjectsAndGroundAndRefusesPacking()
    {
        var p = Mini.Fords.At(1);
        var w = Released(p, out var detail);
        MergedChecks.Step("ShedWorldPlacesTheSameObjects", () => ShedWorldPlacesTheSameObjects(p, w, detail));
        MergedChecks.Step("ReleasedWorldReadsTheSameGround", () => ReleasedWorldReadsTheSameGround(p, w, detail));
        MergedChecks.Step("PackRefusesAShedWorld", () => PackRefusesAShedWorld(w));
        MergedChecks.Step("ShedWithoutCoastCacheTransformsOnce", () => ShedWithoutCoastCacheTransformsOnce(p));
        MergedChecks.Step("SparseLakeLevelMatchesDenseMask", () => SparseLakeLevelMatchesDenseMask(Sandbox.FedPond()));
        MergedChecks.Step("RiverStartsMatchPerCellIndex", () => RiverStartsMatchPerCellIndex(p.Detail.Cells));
        MergedChecks.Step("FineRiverKeepsReferenceSpacing", () =>
        {
            TerrainDetail game = Sandbox.River(cellMeters: WorldConfig.ReferenceMeters).Detail, fine = Sandbox.River(cellMeters: WorldConfig.CellMetersFor(4096)).Detail;
            RiverStartsMatchPerCellIndex(fine.Cells);
            static float Mean(NearArrays c)
            {
                double sum = 0;
                for (int i = 0; i < c.PieceCount; i++) { var q = c.Piece(i); sum += Math.Sqrt((q.Bx - q.Ax) * (q.Bx - q.Ax) + (q.Bz - q.Az) * (q.Bz - q.Az)); }
                return (float)(sum / c.PieceCount);
            }
            Assert.InRange(Mean(fine.Cells) / Mean(game.Cells), 0.75f, 1.33f);
        });
    }

    static void RiverStartsMatchPerCellIndex(NearArrays cells)
    {
        int size = cells.N, stride = WorldConfig.ReferenceStrideFor(cells.CellMeters), n = NodeLayout.Across(size, stride), total = 0;
        float cm = cells.CellMeters * stride;
        var lists = new List<int>[n * n];
        for (int q = 0; q < cells.PieceCount; q++)
        {
            var r = cells.Piece(q);
            float reach = NearField.Reach(Math.Max(r.Wa, r.Wb), cm) + 0.75f * cm + (r.Fr > 0 ? NearField.PoolReach(r.Fc, r.Fr) + r.Fs + r.Fb : 0);
            int x0 = Math.Clamp((int)Math.Floor((Math.Min(r.Ax, r.Bx) - reach) / cm), 0, n - 1), x1 = Math.Clamp((int)Math.Ceiling((Math.Max(r.Ax, r.Bx) + reach) / cm), 0, n - 1);
            int z0 = Math.Clamp((int)Math.Floor((Math.Min(r.Az, r.Bz) - reach) / cm), 0, n - 1), z1 = Math.Clamp((int)Math.Ceiling((Math.Max(r.Az, r.Bz) + reach) / cm), 0, n - 1);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    NearField.Project(r, x * cm, z * cm, out float d, out _);
                    if (d <= reach) { (lists[z * n + x] ??= new List<int>()).Add(q); total++; }
                }
        }
        Assert.True(total > 0, "the test world has no river pieces");
        for (int i = 0; i < size * size; i++)
        {
            NearField.PieceRange(cells, i, out int s0, out int s1);
            var got = new List<int>();
            for (int k = s0; k < s1; k++) got.Add(cells.PieceAt(k));
            Assert.Equal(lists[NodeLayout.Nearest(size, stride, i)] ?? new List<int>(), got);
            Assert.Equal(got.Count > 0, cells.HasPiece(i));
            NearField.PieceRange(cells, i % size * cells.CellMeters, i / size * cells.CellMeters, out int p0, out int p1);
            Assert.Equal((s0, s1), (p0, p1));
        }
        var river = Enumerable.Range(0, n * n).Where(i => lists[i] != null).ToList();
        int side = CellMap.Side, across = (n + side - 1) / side;
        Assert.Equal(river.Count, cells.PieceCells);
        Assert.Equal(across * across, cells.PieceBins);
        Assert.Equal(CellMap.Words * (1 + river.Select(i => i / n / side * across + i % n / side).Distinct().Count()), cells.PieceWords);
    }

    static void SparseLakeLevelMatchesDenseMask(Sandbox p)
    {
        var hy = p.W.Water;
        int n = p.W.Config.Size;
        var dense = new float[n * n];
        Array.Fill(dense, NearField.NoLake);
        var cover = hy.CoverCells;
        for (int b = 0; b + 1 < cover.Start.Length; b++)
            for (int k = cover.Start[b]; k < cover.Start[b + 1]; k++) dense[cover.CellAt(b, k)] = hy.Lakes[cover.Value[k]].Level;
        foreach (var lake in hy.Lakes)
            foreach (int i in lake.Cells) dense[i] = lake.Level;
        Assert.Contains(dense, v => v > NearField.NoLake);
        Assert.True(cover.Count > 0, "the test world has no lake cover cells");
        var cells = p.Detail.Cells;
        for (int i = 0; i < n * n; i++) Assert.Equal(dense[i], NearField.LakeLevel(cells, i));
        Assert.True(cells.LakeCount * 4L + cells.LakeBins * 4L + cells.LakeWords * 12L < n * n * 4L / 8, $"sparse lake level holds {cells.LakeCount} cells");
    }

    static void ShedWorldPlacesTheSameObjects(TestWorlds.Placed p, GeneratedWorld w, TerrainDetail detail)
    {
        var lib = ContentLoader.LoadObjects(ContentLoader.FindContentRoot(AppContext.BaseDirectory), TestWorlds.Biomes.Select(b => b.Id).ToList());
        Assert.Contains(lib.Objects, d => d.Placement.RainMinMm > 0);
        float rain = p.W.Climate.PrecipitationMm.Nodes.Average();
        foreach (var d in lib.ScaleDensity(0.1f).Objects) if (d.Kind != ObjectLibrary.Structure) d.Placement.RainMinMm = rain;
        var full = new ObjectField(p.W, p.Detail, p.Edits, lib, p.Sites);
        var shed = new ObjectField(w, detail, p.Edits, lib, p.Sites);
        int across = full.ChunksAcross;
        var ids = Enumerable.Range(0, across * across).Where(i => i % 2 == 0).ToArray();
        Dictionary<int, ObjectInstance[]> before = [], after = [];
        Parallel.Invoke(() => before = TestWorlds.Chunks(full.Adopt(p.Field.CachesWithoutChunks()), ids), () => after = TestWorlds.Chunks(shed, ids));
        var bad = new List<string>();
        foreach (int id in ids)
        {
            var a = before[id];
            var b = after[id];
            if (a.Length != b.Length) { bad.Add($"chunk {id}: {a.Length} objects before shedding, {b.Length} after"); continue; }
            for (int k = 0; k < a.Length; k++)
                if (a[k].Def != b[k].Def || a[k].X != b[k].X || a[k].Z != b[k].Z || a[k].Y != b[k].Y) { bad.Add($"chunk {id} object {k} differs after shedding"); break; }
        }
        Assert.True(bad.Count == 0, string.Join("\n", bad.Take(10)));
        int most = ids.OrderByDescending(id => before[id].Length).First();
        float mid = 0.5f * full.ChunkMeters, ex = most % across * full.ChunkMeters + mid, ez = most / across * full.ChunkMeters + mid;
        List<ObjectInstance> fine = [], same = [];
        full.PlaceInto(most % across, most / across, fine, 0f, ex, ez, 0.5f * mid);
        Assert.True(fine.Count > before[most].Length, "no fine objects around the middle of the fullest chunk");
        shed.PlaceInto(most % across, most / across, same, 0f, ex, ez, 0.5f * mid);
        Assert.Equal(fine, same);
    }

    static void ShedWithoutCoastCacheTransformsOnce(TestWorlds.Placed p)
    {
        var w = Copy(p.W);
        w.Water = Copy(p.W.Water);
        typeof(GeneratedWorld).GetField("seaCells", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(w, null);
        w.Shore = null;
        int n = w.Config.Size;
        var shed = Fallbacks.Measure(() =>
        {
            w.Shed();
            for (int i = 0; i < n * n; i++) w.ShoreM(i);
        });
        Assert.Equal(1, shed[Fallbacks.CoastTransforms]);
        var coast = WorldSketch.CoastDistance(n, w.Sea.Dense().Select(s => !s).ToArray());
        for (int i = 0; i < n * n; i++) Assert.Equal(Math.Min(coast[i] * w.Config.CellMeters, WaterQuery.BeachFarM), w.ShoreM(i));
        var derived = Fallbacks.Measure(() =>
        {
            WorldChunks.DeriveSea(w);
            for (int i = 0; i < n * n; i++) w.ShoreM(i);
        });
        Assert.Equal(1, derived[Fallbacks.CoastTransforms]);
    }

    static GeneratedWorld Released(TestWorlds.Placed p, out TerrainDetail detail)
    {
        var w = Copy(p.W);
        w.Water = Copy(p.W.Water);
        w.Shed();
        detail = new TerrainDetail(w, p.Detail.Arrays);
        detail.Release(w, p.Detail.Cells);
        Assert.Null(w.Height);
        Assert.Null(detail.Arrays);
        return w;
    }

    static void ReleasedWorldReadsTheSameGround(TestWorlds.Placed p, GeneratedWorld w, TerrainDetail detail)
    {
        var lib = ContentLoader.LoadCreatures(ContentLoader.FindContentRoot(AppContext.BaseDirectory), TestWorlds.Biomes.Select(b => b.Id).ToList());
        var a = CreaturePlan.Build(p.W, p.Detail.Cells, lib, null);
        var b = CreaturePlan.Build(w, detail, lib, null, out _);
        Assert.NotEmpty(a);
        Assert.Equal(a.Select(s => (s.Body, s.X, s.Z, s.Needs.DrinkX)), b.Select(s => (s.Body, s.X, s.Z, s.Needs.DrinkX)));
        GeoFields ga = new(p.W), gb = new(w);
        int n = w.Config.Size;
        var coast = WorldSketch.CoastDistance(n, p.W.Sea.Dense().Select(s => !s).ToArray());
        float[] beachA = WaterQuery.BeachGrid(p.W), beachB = WaterQuery.BeachGrid(w);
        for (int i = 0; i < n * n; i++)
        {
            Assert.Equal(WaterQuery.Beach(coast[i] * w.Config.CellMeters) * WaterQuery.Sand(p.W, i), beachA[i]);
            Assert.Equal(beachA[i], beachB[i]);
        }
        for (int y = 0; y < n; y += 3)
            for (int x = 0; x < n; x += 3)
            {
                Assert.Equal(WaterQuery.LakeHeight(p.W, x, y), WaterQuery.LakeHeight(w, x, y));
                Assert.Equal(p.W.Height[y * n + x], w.HeightOf(y * n + x));
                float warm = p.W.TemperatureAt(x * w.Config.CellMeters, y * w.Config.CellMeters, p.W.Height[y * n + x]);
                Assert.Equal(warm, w.TemperatureAt(x * w.Config.CellMeters, y * w.Config.CellMeters, w.HeightOf(y * n + x)));
                int stride = w.Config.ClimateStride;
                if (x % stride == 0 && y % stride == 0) Assert.Equal(p.W.Climate.TemperatureC[y * n + x], warm, 3);
                Assert.Equal(ga.Flood(y * n + x), gb.Flood(y * n + x));
                Assert.Equal(ga.SeaDistanceM(y * n + x), gb.SeaDistanceM(y * n + x));
                Assert.Equal(p.Detail.HardAt(x + 0.3f, y + 0.6f), detail.HardAt(x + 0.3f, y + 0.6f));
            }
        Assert.Throws<InvalidOperationException>(() => detail.Cells);
        Assert.Throws<InvalidOperationException>(() => WorldChunks.Checksums(w));
    }

    static void PackRefusesAShedWorld(GeneratedWorld w)
    {
        Assert.Throws<InvalidOperationException>(() => WorldChunks.Pack(w, 0, 0));
        Assert.Throws<InvalidOperationException>(() => WorldChunks.Checksums(w));
    }
}
