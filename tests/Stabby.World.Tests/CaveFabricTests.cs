using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Caves")]
public class CaveFabricTests
{
    struct HighGround : IColumnField
    {
        public readonly float Height(int i, int k) => 200f;
        public readonly float At(float x, float z) => 200f;
    }

    static readonly CaveFabric[] Kinds =
    {
        new() { Massive = 1f },
        new() { Soluble = 1f },
        new() { Lava = 1f },
        new() { Broken = 1f },
        new()
    };

    static FeatureEdit Room(CaveFabric f, float dipX, float dipZ, float grain)
    {
        float pack = f.Pack();
        return new FeatureEdit
        {
            Kind = FeatureEdit.Carve, Shape = FeatureEdit.CaveRoom, R = 14f, Ax = 28f, Ay = 60f, Az = 32f, Bx = 36f, By = 60f, Bz = 32f,
            N = 0.8f, S = 0.3f, F = grain, P = pack, T = pack, D = pack, Above = pack, Bed = CaveFabric.PackDip(dipX, dipZ)
        };
    }

    [Fact]
    public void PackedFabricAndDipKeepTheirValues()
    {
        var f = CaveFabric.Unpack(new CaveFabric { Massive = 0.4f, Soluble = 0.3f, Lava = 0.1f, Broken = 0.9f }.Pack());
        Assert.Equal(0.4f, f.Massive, 0.02f);
        Assert.Equal(0.3f, f.Soluble, 0.02f);
        Assert.Equal(0.1f, f.Lava, 0.02f);
        Assert.Equal(0.9f, f.Broken, 0.02f);
        foreach (float x in new[] { -CaveRock.DipMax, -0.01f, 0f, CaveRock.DipMax })
        {
            float packed = CaveFabric.PackDip(x, -x);
            CaveFabric.UnpackDip(packed, out float gx, out float gz);
            Assert.NotEqual(0f, packed);
            Assert.Equal(x, gx, 0.001f);
            Assert.Equal(-x, gz, 0.001f);
        }
    }

    [Theory]
    [InlineData(0.5f, 1.5e-4)]
    [InlineData(1f, 4e-4)]
    public void EveryRockDrawsWithoutFoldedFaces(float s, double most)
    {
        int faces = 0;
        double folded = 0, area = 0;
        for (int kind = 0; kind < Kinds.Length; kind++)
        {
            var b = new NetsBuffers();
            var list = new EditArray { Items = new[] { Room(Kinds[kind], 0.3f, -0.1f, 0.13f + 0.17f * kind) } };
            SurfaceNets.Edited(new HighGround(), list, new NetsChunk { X0 = 0, Z0 = 0, Cells = (int)(64f / s), StepM = s }, ref b);
            for (int t = 0; t < b.Tris.Count; t += 3)
            {
                int a = 6 * b.Tris[t], c = 6 * b.Tris[t + 1], d = 6 * b.Tris[t + 2];
                if (b.Verts[a + 1] > 190f) continue;
                var p = At(b, a);
                var n = System.Numerics.Vector3.Cross(At(b, c) - p, At(b, d) - p);
                var g = At(b, a + 3) + At(b, c + 3) + At(b, d + 3);
                faces++;
                area += n.Length();
                if (System.Numerics.Vector3.Dot(n, g) < WorldChecks.FoldedCos * n.Length() * g.Length()) folded += n.Length();
            }
        }
        Assert.InRange(faces, 1000, int.MaxValue);
        Assert.True(folded <= most * area, $"{0.5 * folded:F2} of {0.5 * area:F0} m2 of cave faces fold at {s} m");
    }

    static System.Numerics.Vector3 At(NetsBuffers b, int i) => new(b.Verts[i], b.Verts[i + 1], b.Verts[i + 2]);

    [Fact]
    public void WallsDifferByRockAndDip()
    {
        var rooms = Kinds.Select(k => Room(k, 0f, 0f, 0.4f)).Append(Room(Kinds[4], 0.5f, 0f, 0.4f)).ToArray();
        for (int a = 0; a < rooms.Length; a++)
            for (int b = a + 1; b < rooms.Length; b++)
            {
                double gap = 0;
                int seen = 0;
                for (int i = 0; i < 400; i++)
                {
                    float x = 22f + i % 20, y = 54f + i / 20;
                    for (float z = 32f; z < 46f; z += 0.5f)
                    {
                        if (!rooms[a].Reach(x, y, z, out float da) || !rooms[b].Reach(x, y, z, out float db) || Math.Abs(rooms[a].Hole(da)) > 1f) continue;
                        gap += Math.Abs(da - db);
                        seen++;
                    }
                }
                Assert.True(gap > 0.1 * seen, $"rocks {a} and {b} give the same wall: {gap / seen:F2} m apart");
            }
    }

    [Fact]
    public void PlacedCavesTakeTheirRock()
    {
        var edits = Mini.HotCaves.With("natural caves in more than three rocks", p => p.Edits.Where(e => e.Natural).Select(e => e.P).Distinct().Count() > 3).Edits.Where(e => e.Natural).ToArray();
        Assert.All(edits, e => Assert.NotEqual(0f, e.Bed));
        Assert.True(edits.Select(e => e.P).Distinct().Count() > 3);
        var into = new int[GeoFields.KindCount];
        foreach (var p in Mini.Halls.All.Concat(Mini.HotCaves.All))
            foreach (var g in p.Graphs)
            {
                if (Mines.IsMine(g) || DungeonLinks.IsLink(g)) continue;
                var m = g.Nodes.Find(v => v.Entrance) ?? g.Nodes[0];
                into[(int)RockMass.Of(p.W).RockAt(NearField.CellOf(m.X + Underground.SiteM * m.Hx, m.Z + Underground.SiteM * m.Hz, p.W.Config.CellMeters, p.W.Config.Size), m.Y + CaveRock.FootM)]++;
            }
        Assert.True(2 * into[(int)RockKind.Limestone] > into.Sum(), $"caves lead into {string.Join(", ", into.Select((c, k) => $"{(RockKind)k} {c}"))}, in mounds that all hold limestone");
    }
}
