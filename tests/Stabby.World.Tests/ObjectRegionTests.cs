using Stabby.Content;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Objects")]
public class ObjectRegionTests
{
    static readonly string Root = ContentLoader.FindContentRoot(AppContext.BaseDirectory);
    static readonly List<BiomeDef> Biomes = ContentLoader.LoadBiomes(Root);
    static readonly ObjectLibrary Objects = ContentLoader.LoadObjects(Root, Biomes.Select(b => b.Id).ToList());

    [Fact]
    public void RegionsHoldTheirChunkColumnsAndCollideOnlyWhileResident()
    {
        var (_, _, _, field) = Mini.Main.At(1);
        int across = field.ChunksAcross;
        var regions = ColumnRegions.For(field);
        int at = Enumerable.Range(0, across * across).First(c => field.Sites(c % across, c / across).Length > 0);
        var best = ColumnRegion.Build(field, at);
        Assert.All(best.Owners, id => Assert.Equal(at, field.ChunkOf(id)));
        Assert.Equal(best.Count, best.Starts[best.Grid.Cells]);
        Assert.True(best.Count > 0);

        int tall = Math.Max(0, Array.FindIndex(best.Items, c => c.Top - c.Bottom > Walk.StepUp));
        var col = best.Items[tall];
        ulong owner = best.Owners[tall];
        Assert.Equal(float.NegativeInfinity, Obstacles.Top(regions, col.X, col.Z, 0.05f, col.Bottom, col.Top));
        regions.Put(best);
        Assert.True(regions.Resident(best.Index));
        Assert.True(Obstacles.Top(regions, col.X, col.Z, 0.05f, col.Bottom, col.Top) >= col.Top);
        var g = best.Grid;
        float gx0 = g.X0 * ColumnRegion.CellM, gz0 = g.Z0 * ColumnRegion.CellM, gx1 = (g.X0 + g.W) * ColumnRegion.CellM, gz1 = (g.Z0 + g.H) * ColumnRegion.CellM;
        float off = g.Max + 3 * ColumnRegion.CellM;
        foreach (float ox in new[] { gx0 - off, gx0 + 1, gx1 - 1, gx1 + off })
            foreach (float oz in new[] { gz0 - off, gz0 + 1, gz1 - 1, gz1 + off })
                if (ox < gx0 || ox > gx1 || oz < gz0 || oz > gz1)
                    Assert.Equal(float.NegativeInfinity, Obstacles.Top(regions, ox, oz, 0.05f, float.NegativeInfinity, float.PositiveInfinity));
        int alive = best.Alive(owner);
        Assert.True(alive > 0);
        Assert.Equal(alive, regions.Kill(owner));
        Assert.Equal(0, regions.Kill(owner));
        regions.Free(best.Index);
        Assert.False(regions.Resident(best.Index));
        Assert.Equal(float.NegativeInfinity, Obstacles.Top(regions, col.X, col.Z, 0.05f, col.Bottom, col.Top));
    }

    [Fact]
    public void RegionReachComesFromScreenSizeAndFreesWithHysteresis()
    {
        float reach = ObjectRegions.Reach(Objects);
        Assert.True(reach > Walk.Reach && reach < 5000, $"reach {reach:F0} m");
        float pixels = Objects.Objects.Where(d => d.Parts.Any(p => Objects.PartSolid(d, p))).Min(d => Objects.KindOf(d).FadePixels);
        Assert.Equal(Detail.SimulationReach(Walk.Height, pixels), reach, 3);
        float free = ObjectRegions.FreeReach(reach);
        Assert.True(free > reach);

        const int across = 8;
        const float size = 720;
        float x = 3 * size + 10, z = 3 * size + 300;
        var near = Near(across, size, x, z, reach);
        Assert.Contains(3 * across + 3, near);
        for (int r = 0; r < across * across; r++)
            Assert.Equal(near.Contains(r), ObjectRegions.Distance(across, size, r, x, z) <= reach);
        float px = 2 * size - 0.5f * (reach + free), pz = 2 * size + 10;
        Assert.DoesNotContain(2 * across + 2, Near(across, size, px, pz, reach));
        Assert.Contains(2 * across + 2, Near(across, size, px, pz, free));
    }

    [Fact]
    public void RegionsMatchAStableCellSortWhateverWasBuiltBefore()
    {
        var rng = Rng.Stream(7, "region scratch");
        foreach (int n in new[] { 400, 3, 0, 57, 1000, 1 })
        {
            var columns = new List<ObjectColumn>();
            var owners = new List<ulong>();
            for (int k = 0; k < n; k++)
            {
                columns.Add(new ObjectColumn { X = rng.NextU32() % 200 - 40f, Z = rng.NextU32() % 120 + 5f, R = k % 5 == 4 ? ObjectColumn.Box(rng.NextU32() % 6 + 0.5f, 0.3f, 0.8f, 0.6f) : rng.NextU32() % 4 + 0.5f, Bottom = 0, Top = 2 });
                owners.Add((ulong)k);
            }
            var r = ColumnRegion.Of(n, columns, owners);
            Assert.Equal(n, r.Count);
            Assert.Equal(n, r.Owners.Length);
            if (n == 0) { Assert.Single(r.Starts); continue; }
            Assert.Equal(r.Grid.Cells + 1, r.Starts.Length);
            Assert.Equal(columns.Max(c => c.Reach), r.Grid.Max);
            int Cell(ObjectColumn c) => (ColumnRegion.CellOf(c.Z) - r.Grid.Z0) * r.Grid.W + ColumnRegion.CellOf(c.X) - r.Grid.X0;
            var order = Enumerable.Range(0, n).OrderBy(k => Cell(columns[k])).ToList();
            Assert.Equal(order.Select(k => (ulong)k), r.Owners);
            Assert.Equal(order.Select(k => columns[k]), r.Items);
            for (int c = 0; c < r.Grid.Cells; c++)
                Assert.Equal(order.Count(k => Cell(columns[k]) < c), r.Starts[c]);
            Assert.Equal(n, r.Starts[r.Grid.Cells]);
        }
    }

    static List<int> Near(int across, float size, float x, float z, float reach)
    {
        var list = new List<int>();
        ObjectRegions.Near(across, size, x, z, reach, list);
        return list;
    }
}
