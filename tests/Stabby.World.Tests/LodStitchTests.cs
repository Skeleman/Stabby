using System.Globalization;
using System.Numerics;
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

    struct Wall : IColumnField
    {
        public const float Grade = 9f;
        public float StepM;
        public bool Turn;
        public float Height(int i, int k) => At(i * StepM, k * StepM);

        public float At(float x, float z)
        {
            if (Turn) (x, z) = (z, x);
            float rough = 1f + 0.24f * (Noise.Hash(7u, (int)MathF.Floor(x), (int)MathF.Floor(z)) / (float)uint.MaxValue - 0.5f);
            return 100f + Math.Clamp((z - 24f - 6f * MathF.Sin(x * 0.09f)) * Grade * rough, 0f, 44f * Grade);
        }
    }

    const int Cells = 32;

    [Theory]
    [InlineData(1f)]
    [InlineData(2f)]
    public void ChunksOfUnequalStepMeetWithoutOpenEdges(float step)
    {
        for (int side = 0; side < 4; side++)
        {
            Assert.Equal(0, OpenEdges(step, side, true, false));
            Assert.True(OpenEdges(step, side, false, false) > 0, $"the wall on side {side} never misses its coarse column");
            Assert.Equal(0, OpenEdges(step, side, false, true));
        }
    }

    static int OpenEdges(float step, int side, bool equal, bool follow)
    {
        var odd = new HashSet<(Vector3, Vector3)>();
        var none = new EditArray { Items = [] };
        bool alongX = side >= 2;
        float line = side % 2 == 0 ? 0f : 2f * step * Cells, end = 2f * step * Cells;
        Add(2f * step, 0, 0);
        int away = side % 2 == 0 ? -1 : equal ? 1 : 2;
        for (int q = 0; q < (equal ? 1 : 2); q++) Add(equal ? 2f * step : step, alongX ? q : away, alongX ? away : q);
        return odd.Count(e => Near(e.Item1) && Near(e.Item2));

        bool Near(Vector3 p)
        {
            float along = alongX ? p.X : p.Z, off = alongX ? p.Z : p.X;
            return along > 4f * step && along < end - 4f * step && MathF.Abs(off - line) < 8f * step;
        }

        void Add(float s, int cx, int cz)
        {
            var c = new NetsChunk { X0 = cx * Cells, Z0 = cz * Cells, Cells = Cells, StepM = s };
            var b = new NetsBuffers();
            SurfaceNets.Heightfield(new Wall { StepM = s, Turn = alongX }, c, ref b);
            var coarse = new Wall { StepM = 2f * step, Turn = alongX };
            int n = b.Verts.Count / 6;
            var at = new Vector3[n];
            var nodes = new int[3 * n];
            var from = new int[n];
            for (int col = 0; col < (Cells + 1) * (Cells + 1); col++)
                for (int j = b.ColumnStart(col), v = b.ColumnBase(col); j < b.ColumnEnd(col); j++, v++)
                {
                    int i = col % (Cells + 1), k = col / (Cells + 1);
                    (nodes[3 * v], nodes[3 * v + 1], nodes[3 * v + 2], from[v]) = (i, j, k, v);
                    at[v] = new Vector3(b.Verts[6 * v], b.Verts[6 * v + 1], b.Verts[6 * v + 2]);
                    if (s != step || (alongX ? k : i) != (side % 2 == 0 ? Cells : 0)) continue;
                    if (LodStitch.Target(coarse, none, 2f * step, c.X0, c.Z0, i, j, k, at[v].Y, out var p)) at[v] = new Vector3(p.X, p.Y, p.Z);
                    else if (follow) from[v] = -1;
                }
            if (follow) LodStitch.Follow(b.Tris.ToArray(), nodes, Cells, from, new int[4 * n], new int[n]);
            for (int t = 0; t < b.Tris.Count; t += 3)
            {
                Vector3 p = at[from[b.Tris[t]]], q = at[from[b.Tris[t + 1]]], r = at[from[b.Tris[t + 2]]];
                if (p == q || q == r || r == p) continue;
                Edge(p, q);
                Edge(q, r);
                Edge(r, p);
            }
        }

        void Edge(Vector3 a, Vector3 b)
        {
            var e = (a.X, a.Y, a.Z).CompareTo((b.X, b.Y, b.Z)) < 0 ? (a, b) : (b, a);
            if (!odd.Remove(e)) odd.Add(e);
        }
    }
}
