using System;
using System.Collections.Generic;
using System.Linq;
using Stabby.Content;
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

    static readonly ReliefWorld World = new ReliefWorld { Size = 4, Side = 32, CellM = 64f, TexelM = 8f, TileM = 8f, DirX = 0.8f, DirZ = 0.6f, BodySeed = 77u };
    static readonly ushort[] Body = Enumerable.Range(0, 32 * 32).Select(q => (ushort)(q % 32 / 8)).ToArray();
    static readonly float[] Fractures = { 3f, 0.4f, 0.3f, 12f, 20f, 85f, 0.5f, 16f, 110f, 80f, 0.5f, 14f, 0f, 5f, 0.5f };

    static NetsBuffers Mesh(float grade, float s, int cx, int cz) => Mesh(grade, s, cx, cz, World, Fractures);

    static NetsBuffers Mesh(float grade, float s, int cx, int cz, in ReliefWorld world, float[] rock)
    {
        var columns = new Wall { Grade = grade, StepM = s };
        var c = new NetsChunk { X0 = cx * Cells, Z0 = cz * Cells, Cells = Cells, StepM = s };
        var into = new FeatureEdit[1024];
        int n = RockRelief.Chunk(columns, s, c.X0 - 1, c.Z0 - 1, Cells + 2, world, Body, new byte[32 * 32], new float[16], rock, into);
        var b = new NetsBuffers();
        if (n == 0) SurfaceNets.Heightfield(columns, c, ref b);
        else SurfaceNets.Edited(columns, new EditArray { Items = into.Take(n).ToArray() }, c, ref b);
        return b;
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(0.9f)]
    public void AFaultStepDoesNotSqueezeTheBlocksIntoRibs(float layering)
    {
        var rock = (float[])Fractures.Clone();
        rock[1] = layering;
        var offsets = new float[16];
        for (int i = 0; i < 16; i++) offsets[i] = i % 4 >= 1 ? 220f : 0f;
        var world = new ReliefWorld { Size = 4, Side = 32, CellM = 11f, TexelM = 11f, TileM = 11f, DirX = 0.8f, DirZ = 0.6f, BodySeed = 77u };
        var lie = Lie.Of(14f, 0f, 14f, 0f, 1f);
        float most = 0f, bump = 0f;
        for (int body = 0; body < 40; body++)
        {
            var e = RockRelief.Edit(world, body, rock, offsets, 0f, 0f, 11f, 11f, 0.5f);
            for (float y = 0f; y < 60f; y += 5f)
                for (float x = 1f; x < 10f; x += 0.25f)
                {
                    float a = RockRelief.At(e, x, y, 5f, lie, 0f), b = RockRelief.At(e, x + 0.25f, y, 5f, lie, 0f);
                    most = Math.Max(most, Math.Abs(b - a));
                    bump = Math.Max(bump, Math.Abs(a));
                }
        }
        Assert.True(most < 1f, $"the relief jumps {most:F2} m within 0.25 m of wall");
        if (layering == 0f) Assert.True(bump > 1f, $"massive rock lost its blocks, at most {bump:F2} m");
        if (layering == 0f) foreach (var id in new[] { "granite-pluton", "flood-basalt" }) KeepsItsDepth(id, lie);
    }

    static void KeepsItsDepth(string id, in Lie lie)
    {
        var lib = ContentLoader.LoadMaterials(ContentLoader.FindContentRoot(AppContext.BaseDirectory)).Geology;
        int f = lib.Formations.FindIndex(q => q.Id == id) * RockRelief.FormationFloats;
        var rock = RockDescriptor.Fractures(lib).AsSpan(f, RockRelief.FormationFloats).ToArray();
        double sum = 0, authored = 0;
        for (int body = 0; body < 40; body++)
            for (int t = 0; t < 12; t++)
            {
                var e = RockRelief.Edit(World, body, rock, new float[16], 0f, 8f * t, 8f, 8f * t + 8f, 0.5f);
                for (float y = 0.5f; y < 90f; y += 1.7f)
                {
                    float at = RockRelief.At(e, 4f, y, 8f * t + 4f, lie, 0f);
                    sum += at * at;
                    authored += e.Above * e.Above;
                }
            }
        double kept = Math.Sqrt(sum / authored);
        Assert.True(kept > 1f / 3f, $"{id} walls stand {kept:F2} of their authored block depth out or in");
    }

    [Fact]
    public void ACrackIsAsDeepOnBothSidesOfItsPlane()
    {
        var lie = Lie.Of(8f, 0f, 3f, 0f, 1f);
        float most = 0f, deep = 0f;
        for (int body = 0; body < 40; body++)
        {
            var e = RockRelief.Edit(World, body, Fractures, new float[16], 0f, 0f, 8f, 8f, 0.5f);
            for (float x = 1f; x < 8f; x += 1.7f)
                for (float y = 0f, last = RockRelief.At(e, x, 0f, 5f, lie, 0f); y < 60f; y += 0.02f)
                {
                    float at = RockRelief.At(e, x, y, 5f, lie, 0f);
                    most = Math.Max(most, Math.Abs(at - last));
                    deep = Math.Max(deep, -at);
                    last = at;
                }
        }
        Assert.True(deep > 0.5f, $"no crack was crossed, deepest {deep:F2} m");
        Assert.True(most < 0.15f, $"the relief jumps {most:F2} m within 0.02 m of wall");
    }

    static float[] Banded(out ReliefWorld world)
    {
        var t = new float[RockRelief.FormationFloats + 6 * RockRelief.BedFloats];
        t[0] = 3f; t[1] = 1f;
        var sets = new[] { 200f, 20f, 85f, 0.5f, 210f, 110f, 80f, 0.5f, 220f, 0f, 0f, 0f };
        for (int i = 0; i < sets.Length; i++) t[3 + i] = sets[i];
        float at = 0f;
        for (int k = 0; k < 6; k++)
        {
            int p = RockRelief.FormationFloats + k * RockRelief.BedFloats;
            float thick = k % 2 == 0 ? 24f : 6f;
            at += thick;
            t[p] = at; t[p + 1] = k % 2 == 0 ? at + 4f : at; t[p + 2] = k % 2 == 0 ? 0.9f : 0.1f; t[p + 3] = k / 2 * 2;
        }
        world = new ReliefWorld { Size = 4, Side = 32, CellM = 8f, TexelM = 8f, TileM = 8f, DirX = 0.8f, DirZ = 0.6f, BodySeed = 77u, BedsAt = RockRelief.FormationFloats, FaciesSeed = 9u };
        return t;
    }

    static FeatureEdit Tile(in ReliefWorld world, float[] rock, int body, float x0)
    {
        var e = RockRelief.Edit(world, body, rock.AsSpan(0, RockRelief.FormationFloats), new float[16], x0, 0f, x0 + 8f, 8f, 1f);
        RockRelief.Contacts(ref e, world, rock.AsSpan(world.BedsAt), 0f, 90f);
        return e;
    }

    [Fact]
    public void AStrongBedStandsOutOverTheWeakOneUnderIt()
    {
        var rock = Banded(out var world);
        var plain = world;
        plain.BedsAt = 0;
        var lie = Lie.Of(0f, 0f, 14f, 0f, 1f);
        float strong = 0f, weak = 0f, seam = 0f, gap = 0f;
        int kept = 0, broken = 0;
        FeatureEdit Plain(int body, float x0) => RockRelief.Edit(plain, body, rock.AsSpan(0, RockRelief.FormationFloats), new float[16], x0, 0f, x0 + 8f, 8f, 1f);
        float Ledge(int body, in FeatureEdit with, float x, float y) => RockRelief.At(with, x, y, 4f, lie, 0f) - RockRelief.At(Plain(body, with.Ax), x, y, 4f, lie, 0f);
        for (int t = 0; t < 400; t++)
        {
            int body = t / 10;
            var e = Tile(world, rock, body, 8f * t);
            float at = 8f * t + 4f, run = Geology.Run(world.FaciesSeed, 1, at, 4f), over = Ledge(body, e, at, 32f), under = Ledge(body, e, at, 27f);
            if (run > 0.95f) { kept++; strong += over; weak += under; }
            if (run <= 0f) { broken++; gap = Math.Max(gap, Math.Max(Math.Abs(over), Math.Abs(under))); }
        }
        for (int body = 0; body < 40; body++)
            for (int t = 1; t < 3; t++)
            {
                FeatureEdit before = Tile(world, rock, body, 8f * t - 8f), e = Tile(world, rock, body, 8f * t);
                for (float y = 5f; y < 85f; y += 0.5f)
                    seam = Math.Max(seam, Math.Abs(Ledge(body, before, 8f * t - 0.002f, y) - Ledge(body, e, 8f * t, y)));
            }
        Assert.True(kept > 40 && broken > 40, $"{kept} places keep the contact and {broken} break it");
        Assert.True(strong > kept * 0.5f && weak < -kept * 0.2f, $"the strong bed stands out {strong / kept:F2} m and the weak one {weak / kept:F2} m");
        Assert.True(gap < 0.01f, $"a broken contact still steps {gap:F2} m");
        Assert.True(seam < 0.1f, $"the ledges jump {seam:F2} m at a tile border");
    }

    [Fact]
    public void AFlatJointStopsAgainstTheUprightOnes()
    {
        var rock = new[] { 3f, 1f, 0f, 20f, 20f, 85f, 0.5f, 21f, 110f, 80f, 0.5f, 22f, 0f, 0f, 0.5f };
        foreach (bool turn in new[] { false, true })
            for (int body = 0; body < 3; body++)
                for (float y = 0f; y < 120f; y += 0.1f)
                {
                    var lie = turn ? Lie.Of(14f, 0f, 0f, 0f, 1f) : Lie.Of(0f, 0f, 14f, 0f, 1f);
                    int low = 0;
                    for (int t = 0; t < 150; t++)
                    {
                        float x = turn ? 0f : 8f * t, z = turn ? 8f * t : 0f;
                        var e = RockRelief.Edit(World, body, rock, new float[16], x, z, x + 8f, z + 8f, 1f);
                        if (RockRelief.At(e, x + 4f, y, z + 4f, lie, 0f) < 0.1f) low++;
                    }
                    Assert.True(low < 135, $"body {body} has a joint across {low} of 150 places at {y:F1} m, turned {turn}");
                }
    }

    [Theory]
    [InlineData(3f, 1f)]
    [InlineData(9f, 1f)]
    [InlineData(9f, 0.5f)]
    public void ReliefOnASteepWallMeshesClosed(float grade, float s)
    {
        Closed(grade, s, World, Fractures);
        var rock = Banded(out var world);
        for (int k = 0; k < 6; k++)
            for (int side = 0; side < 2; side++) rock[world.BedsAt + k * RockRelief.BedFloats + side] += 100f;
        world.CellM = world.TexelM = world.TileM = 11.25f;
        var kept = new ReliefTiles();
        for (uint seed = 77u; seed < 81u; seed++)
        {
            world.BodySeed = seed;
            world.Id = (int)seed;
            Closed(grade, s, world, rock);
            if (s == 1f) WalksLikeItLooks(grade, world, rock, ref kept);
        }
    }

    struct WallGround : IGroundHeight
    {
        public Wall Columns;
        public ReliefWorld World;
        public float[] Fractures;

        public float HeightAt(float x, float z) => Columns.At(x, z);
        public bool Relief(float x, float z, ref ReliefTile tile) => RockRelief.Under(Columns, 1f, x, z, World, Body, new byte[32 * 32], new float[16], Fractures, ref tile);
        public bool Rock(float x, float z, ref ReliefTile tile) => RockRelief.Read(Columns, 1f, x, z, World, Body, new byte[32 * 32], new float[16], Fractures, ref tile);
    }

    struct Unedited : IEditCells<NoEdits>
    {
        public NoEdits Cell(float x, float z) => default;
    }

    static void WalksLikeItLooks(float grade, in ReliefWorld world, float[] rock, ref ReliefTiles kept)
    {
        var ground = new WallGround { Columns = new Wall { Grade = grade, StepM = 1f }, World = world, Fractures = rock };
        var other = ground;
        other.World.Id++;
        other.World.BodySeed++;
        var b = Mesh(grade, 1f, 1, 1, world, rock);
        int moved = 0, apart = 0, stale = 0, cut = 0, buried = 0;
        foreach (int corner in b.Tris.Distinct())
        {
            int v = 6 * corner;
            float x = b.Verts[v], y = b.Verts[v + 1], z = b.Verts[v + 2];
            int i = (int)Math.Floor(x), j = (int)Math.Floor(y), k = (int)Math.Floor(z), solid = 0;
            var tile = new ReliefTile();
            if (!ground.Relief(x, z, ref tile)) continue;
            for (int q = 0; q < 8; q++)
            {
                float d = Walk.Solid(ground, default(NoEdits), Features.LatticeStepM, i + (q & 1), j + (q >> 1 & 1), k + (q >> 2));
                Walk.Solid(other, default(NoEdits), ref kept, Features.LatticeStepM, i + (q & 1), j + (q >> 1 & 1), k + (q >> 2));
                if (d != Walk.Solid(ground, default(NoEdits), ref kept, Features.LatticeStepM, i + (q & 1), j + (q >> 1 & 1), k + (q >> 2))) stale++;
                if (d >= 0f) solid++;
            }
            if (solid == 0 || solid == 8) apart++;
            float ray = CameraBoom.Clear<WallGround, Unedited, NoEdits, NoColumns>(ground, default, default, ref kept, Features.LatticeStepM, x - 3f, y, z, 0.96f, 0f, 0.28f, 5.5f, 1.2f, 0.5f, 48);
            if (ray > 1.2f && ray < 5.5f)
            {
                cut++;
                if (Walk.Solid(ground, default(NoEdits), Features.LatticeStepM, x - 3f + 0.96f * ray, y, z + 0.28f * ray) >= 0f) buried++;
            }
            if (Math.Abs(y - ground.HeightAt(x, z)) > 2f * grade) moved++;
        }
        Assert.True(stale == 0, $"{stale} corners differ with tiles kept from another place or world");
        Assert.True(cut > 20 && buried == 0, $"{buried} of {cut} camera rays cut short by the wall end inside it");
        Assert.True(moved > 20 && apart == 0, $"{apart} vertices are drawn where walking finds no surface, {moved} stand off the plain wall");
    }

    static void Closed(float grade, float s, in ReliefWorld world, float[] rock)
    {
        var uses = new Dictionary<((float, float, float), (float, float, float)), int>();
        int bad = 0;
        for (int cz = 0; cz < Side; cz++)
            for (int cx = 0; cx < Side; cx++)
            {
                var b = Mesh(grade, s, cx, cz, world, rock);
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
        Assert.True(bad == 0 && open.Count == 0, $"tile {world.TileM} m, seed {world.BodySeed}: {bad} triangles name a missing vertex, {open.Count} open edges, first at {(open.Count > 0 ? open[0].ToString() : "-")}");
    }

    [Theory]
    [InlineData(0.5f)]
    [InlineData(1f)]
    [InlineData(2f)]
    [InlineData(4f)]
    public void TheVertexCountCoversEveryTriangleOnTheSteepestRelief(float s)
    {
        var rock = Banded(out var world);
        for (int set = 0; set < 3; set++) rock[RockRelief.HeadFloats + 4 * set] = 17f + 3f * set;
        int bad = 0, relieved = 0;
        foreach (float grade in new[] { 3f, 9f, 30f, 90f })
            for (int cz = 0; cz < 2; cz++)
                for (int cx = 0; cx < 2; cx++)
                {
                    var b = Mesh(grade, s, cx, cz, world, rock);
                    int count = b.Verts.Count / 6;
                    if (count > (Cells + 1) * (Cells + 1)) relieved++;
                    bad += b.Tris.Count(v => (uint)v >= count);
                }
        Assert.True(relieved > 3 && bad == 0, $"{bad} corners name a missing vertex, {relieved} chunks carry relief");
    }

    [Theory]
    [InlineData(3f)]
    [InlineData(9f)]
    public void FineChunksStitchToTheReliefTheCoarseNeighbourDraws(float grade)
    {
        var drawn = Mesh(grade, 2f, 0, 0);
        var at = new HashSet<(float, float, float)>();
        for (int v = 0; v < drawn.Verts.Count; v += 6) at.Add((drawn.Verts[v], drawn.Verts[v + 1], drawn.Verts[v + 2]));
        var columns = new Wall { Grade = grade, StepM = 2f };
        int hits = 0, off = 0;
        for (int cz = 0; cz < 2; cz++)
            for (int cx = 0; cx < 2; cx++)
            {
                var c = new NetsChunk { X0 = cx * Cells, Z0 = cz * Cells, Cells = Cells, StepM = 1f };
                var into = new FeatureEdit[1024];
                int n = RockRelief.Coarser(columns, c, World, Body, new byte[32 * 32], new float[16], Fractures, into);
                var near = new EditArray { Items = into.Take(n).ToArray() };
                var fine = Mesh(grade, 1f, cx, cz);
                for (int v = 0; v < fine.Verts.Count; v += 6)
                {
                    float x = fine.Verts[v], y = fine.Verts[v + 1], z = fine.Verts[v + 2];
                    if (x < 2f || z < 2f || x > 62f || z > 62f) continue;
                    if (!LodStitch.Target(columns, near, 2f, 0, 0, (int)Math.Floor(x) + 1, (int)Math.Floor(y), (int)Math.Floor(z) + 1, y, out var p)) continue;
                    hits++;
                    if (!at.Contains((p.X, p.Y, p.Z))) off++;
                }
            }
        Assert.True(hits > 3000 && off == 0, $"{off} of {hits} stitch targets are not on the coarse mesh");
    }
}
