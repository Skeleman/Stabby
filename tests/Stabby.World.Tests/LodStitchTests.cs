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
        public float StepM, From;
        public bool Turn;
        public float Height(int i, int k) => At(i * StepM, k * StepM);

        public float At(float x, float z)
        {
            (x, z) = Turn ? (z - From, x - From) : (x - From, z - From);
            float rough = 1f + 0.24f * (Noise.Hash(7u, (int)MathF.Floor(x), (int)MathF.Floor(z)) / (float)uint.MaxValue - 0.5f);
            return 100f + Math.Clamp((z - 24f - 6f * MathF.Sin(x * 0.09f)) * Grade * rough, 0f, 44f * Grade);
        }
    }

    const int Cells = 32;

    static readonly ReliefWorld Rocks = new() { Size = 4, Side = 32, CellM = 64f, TexelM = 8f, TileM = 8f, DirX = 0.8f, DirZ = 0.6f, BodySeed = 77u };
    static readonly ushort[] Body = [.. Enumerable.Range(0, 32 * 32).Select(q => (ushort)((q % 32 + 4) / 8))];
    static readonly float[] Fractures = [3f, 0.4f, 0.3f, 12f, 20f, 85f, 0.5f, 16f, 110f, 80f, 0.5f, 14f, 0f, 5f, 0.5f];

    [Theory]
    [InlineData(1f, false)]
    [InlineData(2f, false)]
    [InlineData(1f, true)]
    [InlineData(1f, false, true)]
    public void ChunksOfUnequalStepMeetWithoutOpenEdges(float step, bool rocks, bool relief = false)
    {
        for (int side = 0; side < 4; side++)
        {
            Assert.Equal(0, OpenEdges(step, side, rocks, relief, true, false));
            Assert.True(OpenEdges(step, side, rocks, relief, false, false) > 0, $"the wall on side {side} never misses its coarse column");
            Assert.Equal(0, OpenEdges(step, side, rocks, relief, false, true));
        }
    }

    struct Seam : ISeam
    {
        public NetsBuffers Mesh;
        public Wall Coarse;
        public EditArray Near;
        public List<Vector3> At;
        public List<int> Tris;
        public int[] Seen;
        public int GetInt(int k) => Mesh.GetInt(k);
        public float GetNode(int k) => Mesh.GetNode(k);
        public void AddTriangle(int a, int b, int c) => Tris.AddRange([a, b, c]);

        public int Corner(int ci, int cj, int ck)
        {
            int cell = LodStitch.Cell(Coarse, Near, Coarse.StepM, ci, cj, ck, out var p);
            LodStitch.Nearest(Coarse, Near, Seen ??= new int[LodStitch.SeenInts], Coarse.StepM, ci, cj, ck, cell, ref p);
            At.Add(new Vector3(p.X, p.Y, p.Z));
            return At.Count - 1;
        }
    }

    static int OpenEdges(float step, int side, bool rocks, bool relief, bool equal, bool close)
    {
        var edges = new Dictionary<(Vector3, Vector3), int>();
        bool alongX = side >= 2;
        int o = relief ? 1 : 0;
        float line = side % 2 == 0 ? 0f : 2f * step * Cells, end = 2f * step * Cells, from = o * end;
        var all = new List<FeatureEdit>();
        for (float a = 5.3f * step, r = 1.1f; rocks && a < end; a += 4.7f * step, r = 1.55f - r)
        {
            float x = alongX ? a : line, z = alongX ? line : a, y = new Wall { Turn = alongX }.At(x, z);
            all.Add(new FeatureEdit { Kind = FeatureEdit.Add, Shape = FeatureEdit.Boulder, R = r * step, S = 0.37f, Ax = x - 0.4f * step, Ay = y, Az = z, Bx = x + 0.4f * step, By = y, Bz = z });
        }
        EditArray fine = Meshed(step), coarse = Meshed(2f * step);
        int n = equal ? 1 : 2, away = n * o + (side % 2 == 0 ? -1 : n), closing = 0;
        for (int q = 0; q <= 2 * o; q++) Add(2f * step, alongX ? q : o, alongX ? o : q);
        for (int q = n * o - o; q < n * o + n + o; q++) Add(equal ? 2f * step : step, alongX ? q : away, alongX ? away : q);
        Assert.Equal((rocks || relief) && close, closing > 0);
        return edges.Count(e => e.Value != 0 && Near(e.Key.Item1) && Near(e.Key.Item2));

        bool Near(Vector3 p)
        {
            float along = (alongX ? p.X : p.Z) - from, off = (alongX ? p.Z : p.X) - from;
            return along > 4f * step && along < end - 4f * step && MathF.Abs(off - line) < 8f * step;
        }

        EditArray Meshed(float s) => new() { Items = all.Where(e => e.MeshedIn(s, -end, -end, 2f * end, 2f * end)).Select(e => e.AtStep(s)).ToArray() };

        void Add(float s, int cx, int cz)
        {
            float s2 = 2f * step;
            var c = new NetsChunk { X0 = cx * Cells, Z0 = cz * Cells, Cells = Cells, StepM = s };
            var b = new NetsBuffers();
            Wall ground = new() { StepM = s, From = from, Turn = alongX }, far = ground with { StepM = s2 };
            EditArray own = s == step ? fine : coarse, near = coarse;
            if (relief)
            {
                var into = new FeatureEdit[512];
                own = new() { Items = into[..RockRelief.Chunk(ground, s, c.X0 - 1, c.Z0 - 1, Cells + 2, Rocks, Body, new byte[32 * 32], new float[16], Fractures, into)] };
                near = new() { Items = into[..RockRelief.Coarser(far, c, Rocks, Body, new byte[32 * 32], new float[16], Fractures, into)] };
            }
            if (rocks || relief) SurfaceNets.Edited(ground, own, c, ref b);
            else SurfaceNets.Heightfield(ground, c, ref b);
            var seam = new Seam { Mesh = b, Coarse = far, Near = near, At = [], Tris = [] };
            var at = new Vector3[b.Verts.Count / 6];
            for (int col = 0; col < (Cells + 1) * (Cells + 1); col++)
                for (int j = b.ColumnStart(col), v = b.ColumnBase(col); j < b.ColumnEnd(col); j++, v++)
                {
                    int i = col % (Cells + 1), k = col / (Cells + 1);
                    at[v] = new Vector3(b.Verts[6 * v], b.Verts[6 * v + 1], b.Verts[6 * v + 2]);
                    if (s != step || (alongX ? k : i) != (side % 2 == 0 ? Cells : 0)) continue;
                    int ci = LodStitch.CellOf(c.X0 + i), ck = LodStitch.CellOf(c.Z0 + k);
                    if (!close)
                    {
                        if (LodStitch.Target(seam.Coarse, seam.Near, s2, c.X0, c.Z0, i, j, k, at[v].Y, out var p)) at[v] = new Vector3(p.X, p.Y, p.Z);
                        continue;
                    }
                    Vector3 to = seam.At[seam.Corner(ci, j >> 1, ck)], middle = s2 * new Vector3(ci + 0.5f, (j >> 1) + 0.5f, ck + 0.5f);
                    Assert.True(relief || to != middle && Vector3.Distance(at[v], to) < 3f * s2, $"border vertex {at[v]} goes to {to}");
                    at[v] = to;
                }
            Put(b.Tris, at);
            if (!close || s != step) return;
            LodStitch.Close(ref seam, c, side ^ 1, 0, c.Cells / 2, seam.Coarse, seam.Near);
            closing += seam.Tris.Count;
            Put(seam.Tris, seam.At);
        }

        void Put(List<int> tris, IReadOnlyList<Vector3> at)
        {
            for (int t = 0; t < tris.Count; t += 3)
            {
                Vector3 p = at[tris[t]], q = at[tris[t + 1]], r = at[tris[t + 2]];
                if (p == q || q == r || r == p) continue;
                Edge(p, q);
                Edge(q, r);
                Edge(r, p);
            }
        }

        void Edge(Vector3 a, Vector3 b)
        {
            bool back = (a.X, a.Y, a.Z).CompareTo((b.X, b.Y, b.Z)) > 0;
            var e = back ? (b, a) : (a, b);
            edges[e] = edges.GetValueOrDefault(e) + (back ? -1 : 1);
        }
    }
}
