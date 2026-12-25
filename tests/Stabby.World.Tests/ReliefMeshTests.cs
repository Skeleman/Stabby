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
        public float Grade, StepM, Swell;

        public float At(float x, float z)
        {
            if (Swell > 0f) return 100f + Grade * x + Swell * (float)(Math.Sin(x * 0.37f + z * 0.11f) * Math.Sin(z * 0.43f));
            float rough = 1f + 0.12f * (Noise.Hash(5u, (int)Math.Floor(x), (int)Math.Floor(z)) * (2f / uint.MaxValue) - 1f);
            float run = x - 24f - 6f * (float)Math.Sin(z * 0.09f);
            return 100f + Math.Max(0f, Math.Min(44f * Grade, run * Grade * rough));
        }

        public float Height(int i, int k) => At(i * StepM, k * StepM);
    }

    static readonly ReliefWorld World = new ReliefWorld { Size = 4, Side = 32, CellM = 64f, TexelM = 8f, TileM = 8f, DirX = 0.8f, DirZ = 0.6f, BodySeed = 77u };
    static readonly ushort[] Body = Enumerable.Range(0, 32 * 32).Select(q => (ushort)(q % 32 / 8)).ToArray();
    static readonly float[] Fractures = { 3f, 0.4f, 12f, 20f, 85f, 0.5f, 16f, 110f, 80f, 0.5f, 14f, 0f, 5f, 0.5f };

    static readonly float[] Fall = { 24f, 40f, 125f, 0.2f, 0.1f, 0.1f, 0.995f, 13f, 19f, 2.8f, 0.6f, -1f, -1f };
    static readonly int[] FallTiles = Enumerable.Range(2, 6).SelectMany(u => new[] { u * 32, 20 }).ToArray();

    static NetsBuffers Mesh(float grade, float s, int cx, int cz) => Mesh(grade, s, cx, cz, World, Fractures, new float[16]);

    static NetsBuffers Mesh(float grade, float s, int cx, int cz, in ReliefWorld world, float[] rock, float[] offsets, float swell = 0f)
    {
        var columns = new Wall { Grade = grade, StepM = s, Swell = swell };
        var c = new NetsChunk { X0 = cx * Cells, Z0 = cz * Cells, Cells = Cells, StepM = s };
        var into = new FeatureEdit[1024];
        int n = RockRelief.Chunk(columns, s, c.X0 - 1, c.Z0 - 1, Cells + 2, world, new RockData(Body, new byte[32 * 32], offsets, rock, Fall, swell > 0f ? FallTiles[..8] : FallTiles), into);
        var b = new NetsBuffers();
        if (n == 0) SurfaceNets.Heightfield(columns, c, ref b);
        else SurfaceNets.Edited(columns, new EditArray { Items = into.Take(n).ToArray() }, c, ref b);
        return b;
    }

    internal static float[] Banded(out ReliefWorld world, int beds = 6)
    {
        var t = new float[RockRelief.FormationFloats + beds * RockRelief.BedFloats];
        t[0] = 3f; t[1] = 1f;
        var sets = new[] { 200f, 20f, 85f, 0.5f, 210f, 110f, 80f, 0.5f, 220f, 0f, 0f, 0f };
        for (int i = 0; i < sets.Length; i++) t[RockRelief.HeadFloats + i] = sets[i];
        float at = 0f;
        for (int k = 0; k < beds; k++)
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
        var e = RockRelief.Edit(world, body, rock.AsSpan(0, RockRelief.FormationFloats), new float[16], x0, 0f, x0 + 8f, 8f);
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
        FeatureEdit Plain(int body, float x0) => RockRelief.Edit(plain, body, rock.AsSpan(0, RockRelief.FormationFloats), new float[16], x0, 0f, x0 + 8f, 8f);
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

    [Theory]
    [InlineData(3f, 1f)]
    [InlineData(9f, 1f)]
    [InlineData(9f, 0.5f)]
    public void ReliefOnASteepWallMeshesClosed(float grade, float s)
    {
        Closed(grade, s, World, Fractures, new float[16]);
        var rock = Banded(out var world);
        for (int k = 0; k < 6; k++)
            for (int side = 0; side < 2; side++) rock[world.BedsAt + k * RockRelief.BedFloats + side] += 100f;
        world.CellM = world.TexelM = world.TileM = 11.25f;
        var kept = new ReliefTiles();
        var faulted = Enumerable.Range(0, 16).Select(q => q / 4 >= 2 ? 9f : 0f).ToArray();
        var basalt = (float[])rock.Clone();
        new[] { 7f, 0f, 88f, 0.8f, 7f, 60f, 88f, 0.8f, 20f, 0f, 3f, 0.3f }.CopyTo(basalt, RockRelief.HeadFloats);
        foreach (var (sets, offsets) in new[] { (rock, new float[16]), (basalt, faulted) })
        {
            Closed(grade, s, world, sets, offsets);
            var patchy = world;
            patchy.CellM = patchy.TexelM = patchy.TileM = 10.5f;
            Closed(0.75f, s, patchy, sets, offsets, grade / 9f);
            if (s == 1f) WalksLikeItLooks(grade, world, sets, offsets, ref kept);
            if (s == 1f) NothingHangsWithoutABridge(new WallGround { Columns = new Wall { Grade = grade, StepM = 1f }, World = world, Fractures = sets, Offsets = offsets });
            world.BodySeed++;
            world.Id++;
        }
    }

    struct WallGround : IGroundHeight
    {
        public Wall Columns;
        public ReliefWorld World;
        public float[] Fractures, Offsets;

        public float HeightAt(float x, float z) => Columns.At(x, z);
        public bool Relief(float x, float z, ref ReliefTile tile) => RockRelief.Under(Columns, 1f, x, z, World, new RockData(Body, new byte[32 * 32], Offsets, Fractures, Fall, FallTiles), ref tile);
        public bool Rock(float x, float z, ref ReliefTile tile) => RockRelief.Read(Columns, 1f, x, z, World, new RockData(Body, new byte[32 * 32], Offsets, Fractures, Fall, FallTiles), ref tile);
    }

    struct Unedited : IEditCells<NoEdits>
    {
        public NoEdits Cell(float x, float z) => default;
    }

    static void WalksLikeItLooks(float grade, in ReliefWorld world, float[] rock, float[] offsets, ref ReliefTiles kept)
    {
        var ground = new WallGround { Columns = new Wall { Grade = grade, StepM = 1f }, World = world, Fractures = rock, Offsets = offsets };
        var other = ground;
        other.World.Id++;
        other.World.BodySeed++;
        var b = Mesh(grade, 1f, 1, 1, world, rock, offsets);
        int moved = 0, apart = 0, stale = 0, cut = 0, buried = 0;
        foreach (int corner in b.Tris.Distinct().Where(v => v % 2 == 0))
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

    static void NothingHangsWithoutABridge(in WallGround ground)
    {
        int bridged = 0, caught = 0, tried = 0, open = 0, reported = 0;
        for (float z = 36f; z < 60f; z += 0.9f)
            for (float x = 20f; x < 76f; x += 0.9f)
            {
                float y = ground.HeightAt(x, z);
                var tile = new ReliefTile();
                if (!ground.Relief(x, z, ref tile)) continue;
                string pocket = WorldChecks.Pocket(ground, default(NoEdits), x, z, out int beds);
                Assert.True(pocket == null, pocket);
                bridged += beds;
                if (beds > 0) Bored(ground, tile, x, y, z, ref open, ref reported);
                if (y < 110f || y > 130f || beds > 0 || Walk.Solid(ground, default(NoEdits), 1f, x, y - 3f, z) < 0f) continue;
                tried++;
                var bore = new FeatureEdit { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Cave, Ax = x, Ay = y - 10f, Az = z, Bx = x, By = y - 10f, Bz = z, R = 3f };
                if (WorldChecks.Pocket(ground, new EditArray { Items = new[] { bore } }, x, z, out _) != null) caught++;
            }
        Assert.True(bridged > 5 && tried > 5 && caught > tried / 2, $"{bridged} bridging beds seen, {caught} of {tried} bored pockets caught");
        Assert.True(open > 5 && reported > 0.9f * open, $"{reported} of {open} bores deeper than the bed over them carries are reported");
    }

    static void Bored(in WallGround ground, in ReliefTile tile, float x, float y, float z, ref int open, ref int reported)
    {
        var lie = tile.Lie;
        float grade = MathF.Sqrt(lie.L * lie.L - 1f), reach = RockRelief.Reach(tile.Edit, lie.L), ix = lie.X / grade, iz = lie.Z / grade;
        bool Rock<T>(T edits, float px, float at, float pz, in WallGround on) where T : struct, IEditList => Walk.Solid(on, edits, 1f, px, at, pz) >= 0f;
        float top = y - reach;
        while (top <= y + reach && Rock(default(NoEdits), x, top, z, ground)) top += 0.25f;
        while (top <= y + reach && !Rock(default(NoEdits), x, top, z, ground)) top += 0.25f;
        if (top > y + reach) return;
        float carry = RockRelief.Carry(tile.Edit, x, top, z, lie.L), deep = carry * lie.L / grade + 1.5f;
        var bore = new EditArray { Items = new[] { new FeatureEdit { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Cave, Ax = x - 2f * ix, Ay = top - 0.75f, Az = z - 2f * iz, Bx = x + (deep + 3.5f) * ix, By = top - 0.75f, Bz = z + (deep + 3.5f) * iz, R = 1f } } };
        for (float d = 0f; d <= deep; d += 0.25f)
            if (Rock(bore, x + d * ix, top - 0.5f, z + d * iz, ground) || !Rock(bore, x + d * ix, top + 0.5f, z + d * iz, ground)) return;
        open++;
        if (WorldChecks.Pocket(ground, bore, x, z, out _) != null) reported++;
    }

    static void Closed(float grade, float s, in ReliefWorld world, float[] rock, float[] offsets, float swell = 0f)
    {
        var uses = new Dictionary<(int, int), int>();
        var ids = new Dictionary<(float X, float Y, float Z), int>();
        var at = new List<(float X, float Y, float Z)>();
        int bad = 0;
        var body = world;
        foreach (var b in Enumerable.Range(0, Side * Side).AsParallel().AsOrdered().WithDegreeOfParallelism(4).Select(c => Mesh(grade, s, c % Side, c / Side, body, rock, offsets, swell)))
        {
            int count = b.Verts.Count / 6;
            var id = new int[count];
            for (int v = 0; v < count; v++)
            {
                var p = (b.Verts[6 * v], b.Verts[6 * v + 1], b.Verts[6 * v + 2]);
                if (ids.TryAdd(p, at.Count)) at.Add(p);
                id[v] = ids[p];
            }
            for (int t = 0; t < b.Tris.Count; t += 3)
            {
                int i = b.Tris[t], j = b.Tris[t + 1], k = b.Tris[t + 2];
                if ((uint)i >= count || (uint)j >= count || (uint)k >= count) { bad++; continue; }
                foreach (var (m, n) in new[] { (id[i], id[j]), (id[j], id[k]), (id[k], id[i]) })
                {
                    var e = m < n ? (m, n) : (n, m);
                    uses[e] = uses.GetValueOrDefault(e) + 1;
                }
            }
        }
        float lo = 2f * s, hi = Side * Cells * s - 2f * s;
        bool In((float X, float Y, float Z) p) => p.X > lo && p.X < hi && p.Z > lo && p.Z < hi;
        var open = uses.Where(e => e.Value == 1 && In(at[e.Key.Item1]) && In(at[e.Key.Item2])).Select(e => at[e.Key.Item1]).ToList();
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
                    var b = Mesh(grade, s, cx, cz, world, rock, new float[16]);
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
                int n = RockRelief.Coarser(columns, c, World, new RockData(Body, new byte[32 * 32], new float[16], Fractures, Fall, FallTiles), into);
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
