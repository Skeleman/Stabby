using System;
using System.Collections.Generic;
using System.Linq;
using Stabby.World;
using Xunit;

namespace Stabby.World.Tests;

[Trait("Area", "Mesh")]
[Trait("Area", "Rock")]
public class ReliefMeshTests
{
    const int Cells = 32, Side = 3;

    struct Wall : IColumnField
    {
        public float Grade, StepM;

        public float At(float x, float z)
        {
            float rough = 1f + 0.12f * (Noise.Hash(5u, (int)Math.Floor(x), (int)Math.Floor(z)) * (2f / uint.MaxValue) - 1f);
            float run = x - 24f - 6f * (float)Math.Sin(z * 0.09f);
            return 100f + Math.Max(0f, Math.Min(44f * Grade, run * Grade * rough));
        }

        public float Height(int i, int k) => At(i * StepM, k * StepM);
    }

    static NetsBuffers Mesh(float grade, float s, int cx, int cz)
    {
        var columns = new Wall { Grade = grade, StepM = s };
        var c = new NetsChunk { X0 = cx * Cells, Z0 = cz * Cells, Cells = Cells, StepM = s };
        var rw = new ReliefWorld { Size = 4, Side = 32, CellM = 64f, TexelM = 8f, TileM = 8f, DirX = 0.8f, DirZ = 0.6f, BodySeed = 77u };
        var body = Enumerable.Range(0, 32 * 32).Select(q => (ushort)(q % 32 / 8)).ToArray();
        float[] fractures = { 3f, 0.4f, 0.3f, 12f, 20f, 85f, 0.5f, 16f, 110f, 80f, 0.5f, 14f, 0f, 5f, 0.5f };
        var into = new FeatureEdit[1024];
        int n = RockRelief.Chunk(columns, s, c.X0 - 1, c.Z0 - 1, Cells + 2, rw, body, new byte[32 * 32], new float[16], fractures, into);
        var b = new NetsBuffers();
        if (n == 0) SurfaceNets.Heightfield(columns, c, ref b);
        else SurfaceNets.Edited(columns, new EditArray { Items = into.Take(n).ToArray() }, c, ref b);
        return b;
    }

    [Theory]
    [InlineData(3f, 1f)]
    [InlineData(9f, 1f)]
    [InlineData(9f, 0.5f)]
    public void ReliefOnASteepWallMeshesClosed(float grade, float s)
    {
        var uses = new Dictionary<((float, float, float), (float, float, float)), int>();
        int bad = 0;
        for (int cz = 0; cz < Side; cz++)
            for (int cx = 0; cx < Side; cx++)
            {
                var b = Mesh(grade, s, cx, cz);
                int count = b.Verts.Count / 6;
                (float, float, float) P(int v) => (b.Verts[6 * v], b.Verts[6 * v + 1], b.Verts[6 * v + 2]);
                for (int t = 0; t < b.Tris.Count; t += 3)
                {
                    int i = b.Tris[t], j = b.Tris[t + 1], k = b.Tris[t + 2];
                    if ((uint)i >= count || (uint)j >= count || (uint)k >= count) { bad++; continue; }
                    foreach (var (m, n) in new[] { (P(i), P(j)), (P(j), P(k)), (P(k), P(i)) })
                    {
                        var e = Comparer<(float, float, float)>.Default.Compare(m, n) < 0 ? (m, n) : (n, m);
                        uses[e] = uses.GetValueOrDefault(e) + 1;
                    }
                }
            }
        float lo = 2f * s, hi = Side * Cells * s - 2f * s;
        bool In((float X, float Y, float Z) p) => p.X > lo && p.X < hi && p.Z > lo && p.Z < hi;
        var open = uses.Where(e => e.Value == 1 && In(e.Key.Item1) && In(e.Key.Item2)).Select(e => e.Key.Item1).ToList();
        Assert.True(bad == 0 && open.Count == 0, $"{bad} triangles name a missing vertex, {open.Count} open edges, first at {(open.Count > 0 ? open[0].ToString() : "-")}");
    }
}
