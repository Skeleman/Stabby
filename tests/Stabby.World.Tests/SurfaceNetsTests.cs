using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Mesh")]
public class SurfaceNetsTests
{
    struct HashColumns : IColumnField
    {
        public uint Seed;
        public float Scale;

        public float Height(int i, int k)
        {
            uint h = (uint)i * 0x9E3779B1u ^ (uint)k * 0x85EBCA77u ^ Seed;
            h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; h *= 0x297A2D39u; h ^= h >> 15;
            return (h & 0xFFFF) / 65535f * Scale - Scale * 0.3f;
        }

        public float At(float x, float z) => Height((int)(x * 7), (int)(z * 7));
    }

    struct FlatColumns : IColumnField
    {
        public float Height(int i, int k) => 0.5f;
        public float At(float x, float z) => 0.5f;
    }

    static (NetsBuffers general, NetsBuffers fast) Both<T>(T cols, NetsChunk c) where T : struct, IColumnField
    {
        SurfaceNets.HeightRange(cols, c, out int jMin, out int jMax);
        var g = new NetsBuffers();
        SurfaceNets.General(new HeightSolid<T> { Columns = cols, StepM = c.StepM }, c, jMin, jMax, ref g);
        var f = new NetsBuffers();
        SurfaceNets.Heightfield(cols, c, ref f);
        return (g, f);
    }

    static void AssertSame(NetsBuffers g, NetsBuffers f)
    {
        Assert.NotEmpty(f.Tris);
        Assert.True(f.SameAs(g));
    }

    [Theory]
    [InlineData(1u, 3f, 0, 0)]
    [InlineData(2u, 40f, -7, 13)]
    [InlineData(3u, 400f, 101, -55)]
    public void HeightfieldPathMatchesGeneralOnRoughFields(uint seed, float scale, int x0, int z0)
    {
        var (g, f) = Both(new HashColumns { Seed = seed, Scale = scale }, new NetsChunk { X0 = x0, Z0 = z0, Cells = 12, StepM = 2.5f });
        AssertSame(g, f);
    }

    [Fact]
    public void EditedPathMatchesGeneralWithCarveAndAdd()
    {
        var cols = new HashColumns { Seed = 9, Scale = 6f };
        var edits = new EditArray
        {
            Items = new[]
            {
                new FeatureEdit { Kind = FeatureEdit.Carve, Ax = 8, Ay = 2, Az = 10, Bx = 22, By = 3, Bz = 14, R = 5 },
                new FeatureEdit { Kind = FeatureEdit.Add, Ax = 6, Ay = 4, Az = 6, Bx = 18, By = 16, Bz = 20, R = 4 },
            },
        };
        var c = new NetsChunk { X0 = 0, Z0 = 0, Cells = 14, StepM = 2f };
        var g = new NetsBuffers();
        SurfaceNets.General(new EditedSolid<HashColumns, EditArray> { Columns = cols, Edits = edits, StepM = c.StepM }, c, -6, 16, ref g);
        var f = new NetsBuffers();
        SurfaceNets.Edited(cols, edits, c, ref f);
        var h = new NetsBuffers();
        SurfaceNets.Heightfield(cols, c, ref h);
        Assert.True(f.SameSurfaceAs(g));
        Assert.False(f.SameSurfaceAs(h));
    }

    [Fact]
    public void EditedPathMatchesGeneralUnderDeepGround()
    {
        var cols = new HashColumns { Seed = 4, Scale = 8f };
        var deep = new DeepColumns { Inner = cols };
        var edits = new EditArray
        {
            Items = new[]
            {
                new FeatureEdit { Kind = FeatureEdit.Carve, Ax = 2, Ay = 4, Az = 4, Bx = 20, By = 8, Bz = 18, R = 4, P = 0.3f, N = 0.5f, S = 0.3f },
                new FeatureEdit { Kind = FeatureEdit.Carve, Ax = 10, Ay = 20, Az = 0, Bx = 12, By = 52, Bz = 22, R = 3 },
                new FeatureEdit { Kind = FeatureEdit.Add, Ax = 6, Ay = 6, Az = 6, Bx = 8, By = 7, Bz = 9, R = 2 },
            },
        };
        var c = new NetsChunk { X0 = -2, Z0 = 1, Cells = 14, StepM = 1f };
        SurfaceNets.HeightRange(deep, c, out _, out int jMax);
        var g = new NetsBuffers();
        SurfaceNets.General(new EditedSolid<DeepColumns, EditArray> { Columns = deep, Edits = edits, StepM = c.StepM }, c, -4, jMax, ref g);
        var f = new NetsBuffers();
        SurfaceNets.Edited(deep, edits, c, ref f);
        Assert.True(f.SameSurfaceAs(g));
    }

    struct DeepColumns : IColumnField
    {
        public HashColumns Inner;
        public float Height(int i, int k) => 60f + Inner.Height(i, k);
        public float At(float x, float z) => 60f + Inner.At(x, z);
    }

    [Fact]
    public void FlatGroundFacesUp()
    {
        var f = new NetsBuffers();
        SurfaceNets.Heightfield(new FlatColumns(), new NetsChunk { X0 = 0, Z0 = 0, Cells = 4, StepM = 1f }, ref f);
        Assert.Equal(4 * 4 * 2 * 3, f.Tris.Count);
        for (int t = 0; t < f.Tris.Count; t += 3)
        {
            var (a, b, c) = (f.Tris[t] * 6, f.Tris[t + 1] * 6, f.Tris[t + 2] * 6);
            float ux = f.Verts[b] - f.Verts[a], uz = f.Verts[b + 2] - f.Verts[a + 2];
            float vx = f.Verts[c] - f.Verts[a], vz = f.Verts[c + 2] - f.Verts[a + 2];
            Assert.True(uz * vx - ux * vz > 0, $"triangle {t / 3} faces down");
            Assert.True(f.Verts[a + 4] > 0.99f);
        }
        const float midX = 24.3f, midZ = 24.1f, dirX = 0.8f, dirZ = 0.6f, floor = -0.1f;
        var step = new FeatureEdit
        {
            Kind = FeatureEdit.Carve, Shape = FeatureEdit.Pad, R = 0.5f, T = 0.25f, W = 3.2f, H = 1f, F = FeatureEdit.PadTread << 8,
            Ax = midX - 14 * dirX, Ay = floor, Az = midZ - 14 * dirZ, Bx = midX + 14 * dirX, By = floor, Bz = midZ + 14 * dirZ,
        };
        float lip = step.W + step.T * MathF.Sqrt((0.5f - floor) / step.H), lean = step.T / (2 * MathF.Sqrt((0.5f - floor) * step.H));
        float flankIn = 1 / MathF.Sqrt(1 + lean * lean), flankUp = lean * flankIn, half = MathF.Sqrt(2 + 2 * flankUp);
        foreach (float s in new[] { 0.5f, 1f, 2f })
        {
            f = new NetsBuffers();
            SurfaceNets.Edited(new FlatColumns(), new EditArray { Items = new[] { step } }, new NetsChunk { X0 = 0, Z0 = 0, Cells = (int)(48 / s), StepM = s }, ref f);
            int onLip = 0;
            foreach (int v in f.Tris.Distinct())
            {
                float x = f.Verts[6 * v] - midX, z = f.Verts[6 * v + 2] - midZ, along = x * dirX + z * dirZ, across = z * dirX - x * dirZ;
                if (MathF.Abs(along) > 13 || MathF.Abs(f.Verts[6 * v + 1] - 0.5f) > 0.1f * s || MathF.Abs(MathF.Abs(across) - lip) > 0.1f * s) continue;
                float up = f.Verts[6 * v + 4], inward = MathF.Sign(across) * (f.Verts[6 * v + 3] * dirZ - f.Verts[6 * v + 5] * dirX);
                Assert.True((up * (1 + flankUp) + inward * flankIn) / half > 0.95f, $"the step edge at {along:F1} m, step {s}, is not lit half way between its two faces: up {up:F2}, inward {inward:F2}");
                onLip++;
            }
            Assert.True(onLip > 20, $"{onLip} vertices on the step edge at step {s}");
        }
        var tread = new FeatureEdit { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Pad, F = FeatureEdit.PadTread << 8, R = 0.5f, T = 0.7f, W = 1.65f, H = 0.7f, Ax = 4, Ay = 58, Az = 8, Bx = 20, By = 58, Bz = 8 };
        var fill = tread;
        fill.Kind = FeatureEdit.Add;
        var worn = new EditArray { Items = [FeatureEdit.TrailPiece(0, 8, 25, 8, 1.2f, 0.3f, 57, 59, 0.4f), tread, fill] };
        FeatureEdit[] Pair(FeatureEdit e)
        {
            var add = e;
            add.Kind = FeatureEdit.Add;
            return [e, add];
        }
        var road = new FeatureEdit { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Pad, R = 0.5f, W = 2.5f, D = 2, Bx = 8, By = 57.29f, Bz = 8 };
        var (down, rise) = (road, road);
        (down.H, down.P, down.T, down.F, down.Ax, down.Ay, down.Az) = (1.72f, 80, 1.15f, 530, 13.62f, 55.74f, 13.62f);
        (rise.H, rise.P, rise.T, rise.F, rise.Ax, rise.Ay, rise.Az, rise.Bx, rise.By) = (1.88f, 81, 1.25f, 545, 8, 57.29f, 8, 19.25f, 58.53f);
        var treads = new[] { (10.8f, 57.54f, 2.21f, 1.59f), (11.18f, 57.69f, 2.33f, 1.73f), (11.56f, 57.9f, 2.64f, 1.91f), (11.94f, 58.15f, 2.95f, 2.14f), (12.32f, 58.4f, 3.25f, 2.36f) }.Select(s =>
            new FeatureEdit { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Pad, F = FeatureEdit.PadTread << 8, R = 0.5f, W = 2.45f, H = s.Item3, T = s.Item4, Ax = s.Item1, Ay = s.Item2, Az = 8, Bx = s.Item1 + 0.2f, By = s.Item2, Bz = 8 }).ToArray();
        var crossed = new EditArray { Items = [.. Pair(down), .. Pair(rise), .. treads.SelectMany(Pair)] };
        const int rows = 80;
        var flat = new Lie(1, 0, 0);
        Span<float> d = stackalloc float[rows], hole = stackalloc float[rows], low = stackalloc float[rows], k = stackalloc float[rows], sink = stackalloc float[rows];
        for (float x = -3; x < 28; x += 1.7f)
            for (float z = -12; z < 26; z += 1.3f)
            {
                Features.EditColumn(worn, 58, flat, x, z, 1, -5, rows, d, hole, low, k, sink);
                for (int t = 0; t < rows; t++) Assert.Equal(Features.Edit(worn, 58 - (t - 5), x, t - 5, z, lie: flat), d[t]);
                Features.EditColumn(crossed, 57.36f, flat, x, z, 1, -5, rows, d, hole, low, k, sink);
                for (int t = 0; t < rows; t++) Assert.Equal(Features.Edit(crossed, 57.36f - (t - 5), x, t - 5, z, lie: flat), d[t]);
            }
        Assert.True(Features.Edit(worn, 0.1f, 12, 57.9f, 8) > 0, "the groove wears a tread that lies on worn ground");
        foreach (var t in treads)
        {
            float x = t.Ax + 0.1f, at = t.Ay;
            Assert.True(Features.Edit(crossed, 57.36f - (at - 0.01f), x, at - 0.01f, 8) > 0, $"the tread at {x} lies below its level {at}");
            Assert.True(Features.Edit(crossed, 57.36f - (at + 0.01f), x, at + 0.01f, 8) <= 0, $"the tread at {x} lies above its level {at}");
        }
    }

    [Fact]
    public void NearMeshFollowsJointedRock()
    {
        var box = Sandbox.Ground((x, _) => Sandbox.BaseM + x * 0.445f, "alpine", spanM: 2160f, cellMeters: 90f, seed: 10);
        int n = box.Size, mid = n / 2 * n + n / 2, at = (int)(box.Span / 2) - 2 * WorldChecks.NearCells;
        Assert.True(box.Near.Hard(mid) > 0.5f && box.Near.Bare(mid) > 0.9f, "the slope is not hard bare rock");
        var cols = new DetailColumns { Detail = box.Detail, StepM = 1f };
        var off = new List<string>();
        for (int k = 0; k < 16; k++)
        {
            var f = new NetsBuffers();
            SurfaceNets.Heightfield(cols, new NetsChunk { X0 = at + k % 4 * WorldChecks.NearCells, Z0 = at + k / 4 * WorldChecks.NearCells, Cells = WorldChecks.NearCells, StepM = 1f }, ref f);
            for (int v = 0; v < f.Verts.Count; v += 6)
                if (WorldChecks.MeshOff(box.Detail, f.Verts[v], f.Verts[v + 1], f.Verts[v + 2], out float h)) off.Add($"mesh {f.Verts[v + 1]:F2}, ground {h:F2} at {f.Verts[v]:F1},{f.Verts[v + 2]:F1}");
        }
        Assert.Empty(off);
    }

    [Fact]
    public void AdjacentChunksCloseEveryEdge()
    {
        var cols = new HashColumns { Seed = 5, Scale = 30f };
        var edges = new Dictionary<(long, long), int>();
        var pos = new Dictionary<long, (float x, float z)>();
        for (int cz = 0; cz < 2; cz++)
            for (int cx = 0; cx < 2; cx++)
            {
                var f = new NetsBuffers();
                SurfaceNets.Heightfield(cols, new NetsChunk { X0 = cx * 8, Z0 = cz * 8, Cells = 8, StepM = 2f }, ref f);
                long Key(int v) => ((long)BitConverter.SingleToInt32Bits(f.Verts[v * 6]) << 32 ^ (uint)BitConverter.SingleToInt32Bits(f.Verts[v * 6 + 2])) * 31 + BitConverter.SingleToInt32Bits(f.Verts[v * 6 + 1]);
                for (int v = 0; v < f.Verts.Count / 6; v++) pos[Key(v)] = (f.Verts[v * 6], f.Verts[v * 6 + 2]);
                for (int t = 0; t < f.Tris.Count; t += 3)
                    for (int e = 0; e < 3; e++)
                    {
                        long a = Key(f.Tris[t + e]), b = Key(f.Tris[t + (e + 1) % 3]);
                        var k = (a, b);
                        edges[k] = edges.GetValueOrDefault(k) + 1;
                    }
            }
        bool Outer(long v) => pos[v].x < 0 || pos[v].x > 30 || pos[v].z < 0 || pos[v].z > 30;
        int open = 0;
        foreach (var (a, b) in edges.Keys)
            if (!edges.ContainsKey((b, a)))
            {
                open++;
                Assert.True(Outer(a) && Outer(b), $"open edge inside the block at {pos[a]}");
            }
        Assert.True(open > 0);
    }
}
