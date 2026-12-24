using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Stabby.Cache;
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

    static NetsBuffers Mesh(float grade, float s, int cx, int cz) => Mesh(grade, s, cx, cz, World, Fractures, new float[16]);

    static NetsBuffers Mesh(float grade, float s, int cx, int cz, in ReliefWorld world, float[] rock, float[] offsets)
    {
        var columns = new Wall { Grade = grade, StepM = s };
        var c = new NetsChunk { X0 = cx * Cells, Z0 = cz * Cells, Cells = Cells, StepM = s };
        var into = new FeatureEdit[1024];
        int n = RockRelief.Chunk(columns, s, c.X0 - 1, c.Z0 - 1, Cells + 2, world, Body, new byte[32 * 32], offsets, rock, into);
        var b = new NetsBuffers();
        if (n == 0) SurfaceNets.Heightfield(columns, c, ref b);
        else SurfaceNets.Edited(columns, new EditArray { Items = into.Take(n).ToArray() }, c, ref b);
        return b;
    }

    static List<(string Id, FeatureEdit Edit, float[] Rock, ReliefWorld World, float X0, float Z0)> CliffEdits(float cellM)
    {
        var w = (cellM < 8f ? Mini.FineCliffs : Mini.Cliffs).Ground(1);
        var d = RockDescriptor.Build(w);
        var rw = ReliefWorld.Of(w, d.Side);
        var all = RockDescriptor.Fractures(w.Materials.Geology);
        var offsets = RockMass.Of(w).BandOffsets();
        var list = new List<(string, FeatureEdit, float[], ReliefWorld, float, float)>();
        foreach (var id in new[] { "granite-pluton", "upland-siltstone" })
        {
            int k = Enumerable.Range(0, CliffWorld.Count).First(q => CliffWorld.Name(q) == id);
            float x = CliffWorld.Mid(k), z = CliffWorld.WallZM + CliffWorld.HalfZM + 0.5f * CliffWorld.RampM;
            int at = (int)(z / d.TexelM) * d.Side + (int)(x / d.TexelM), fi = d.Formation[at];
            Assert.True(fi != 255, $"no formation under the {id} wall");
            var rock = all.AsSpan(fi * RockRelief.FormationFloats, RockRelief.FormationFloats).ToArray();
            list.Add((id, RockRelief.Edit(rw, d.Body[at], rock, offsets, x - 4f, z - 4f, x + 4f, z + 4f, 0.5f), rock, rw, x - 4f, z - 4f));
        }
        return list;
    }

    static readonly Lie Face = Lie.Of(0f, 0f, 0f, 14f, 1f);

    static IEnumerable<(float X, float Y, float Z)> Points(float x0, float z0)
    {
        for (float y = 30f; y < 270f; y += 1.3f)
            for (float t = 0.2f; t < 8f; t += 2.6f) yield return (x0 + t, y, z0 + 8f - t);
    }

    [Theory]
    [InlineData(11.25f)]
    [InlineData(5.625f)]
    public void TheNearestEightCellsFindEveryCut(float cellM)
    {
        int cut = 0, differ = 0;
        foreach (var (id, e, _, _, x0, z0) in CliffEdits(cellM))
            for (int o = 0; o < RockRelief.Octaves; o++)
                foreach (var (x, y, z) in Points(x0, z0))
                {
                    float near = RockRelief.Depth(e, x, y, z, Face, o, 2), all = RockRelief.Depth(e, x, y, z, Face, o, 3);
                    if (all > 0f) cut++;
                    if (near != all) differ++;
                }
        Assert.True(cut > 100 && differ == 0, $"{differ} of {cut} cut points differ between the 8 nearest cells and all 27");
        var shares = new List<float>();
        foreach (var (id, e, _, _, x0, z0) in CliffEdits(cellM))
        {
            var (deep, flat, rise) = Scars(e, x0, z0);
            shares.Add(Seen(e, x0, z0));
            Assert.True(deep > 100 && 4 * flat < deep, $"{id}: {flat} of {deep} cut points lie a whole step under the wall");
            float edge = RockRelief.EdgeM * 255f / Math.Max(1UL, e.BackHi & 255UL), most = 0.01f;
            for (int o = 0; o < RockRelief.Octaves; o++) most += SteepestEdge * ApartM * Math.Max(e.Above / (1 << o) / edge, 2f * RockRelief.CrackGrade / RockRelief.WidthLo);
            Assert.True(rise < most, $"{id}: the cut wall jumps {rise:F3} m over {ApartM} m, at most {most:F3} m");
        }
        Assert.True(shares.Min() > 0.05f && shares.Max() < 2f * shares.Min(), $"cuts deeper than {SeenM} m cover {100f * shares[0]:F1} % and {100f * shares[1]:F1} % of the granite and siltstone walls");
    }

    const float SeenM = 0.01f, ApartM = 0.02f, SteepestEdge = 2.54f;

    static (int Deep, int Flat, float Rise) Scars(FeatureEdit e, float x0, float z0)
    {
        e.Step = 0.25f;
        var whole = e;
        whole.Above = 0f;
        int deep = 0, flat = 0;
        float rise = 0f;
        void Line(float x1, float y1, float dx, float dy, int count)
        {
            float last = 0f;
            for (int k = 0; k < count; k++)
            {
                float x = x1 + k * dx, y = y1 + k * dy, z = z0 + 4f + (y - 150f) / Face.L, d = RockRelief.At(whole, x, y, z, Face, 0f) - RockRelief.At(e, x, y, z, Face, 0f), steps = 4f * d / e.Above;
                if (k > 0) rise = Math.Max(rise, Math.Abs(d - last));
                last = d;
                if (d < 0.01f) continue;
                deep++;
                if (steps > 0.5f && Math.Abs(steps - (float)Math.Round(steps)) < 0.01f) flat++;
            }
        }
        for (float t = 0.5f; t < 8f; t += 2.3f) Line(x0 + t, 110f, 0f, ApartM, 4000);
        for (float y = 110f; y < 190f; y += 2.7f) Line(x0, y, ApartM, 0f, 400);
        return (deep, flat, rise);
    }

    static float Seen(FeatureEdit e, float x0, float z0)
    {
        e.Step = 0.25f;
        e.TopLo = e.TopHi = e.RiseNear = e.RiseFar = e.ChipLo = e.ChipHi = 0UL;
        ulong seed = e.JointNear;
        int seen = 0;
        for (int k = 0; k < 6000; k++)
        {
            if (k % 100 == 0) e.JointNear = Rng.Mix(seed + (ulong)k);
            float x = x0 + k % 10 * 0.8f, y = 110f + k / 10 % 10 * 8f + k % 7;
            var whole = e;
            whole.Above = 0f;
            if (RockRelief.At(whole, x, y, z0 + 4f + (y - 150f) / Face.L, Face, 0f) - RockRelief.At(e, x, y, z0 + 4f + (y - 150f) / Face.L, Face, 0f) >= SeenM) seen++;
        }
        return seen / 6000f;
    }

    [Theory]
    [InlineData(11.25f)]
    [InlineData(5.625f)]
    public void EachCutPlaneLeansOnItsOwn(float cellM)
    {
        var into = new float[64 * RockRelief.BlockFloats];
        int shared = 0, normals = 0, square = 0, skew = 0;
        var apart = new List<double>();
        foreach (var (id, e, rock, world, x0, z0) in CliffEdits(cellM))
        {
            var still = (float[])rock.Clone();
            for (int k = 0; k < RockRelief.MostSets; k++) still[RockRelief.HeadFloats + 4 * k + 3] = 0f;
            var plain = RockRelief.Edit(world, 0, still, new float[16], x0, z0, x0 + 8f, z0 + 8f, 0.5f);
            for (int o = 0; o < RockRelief.Octaves; o++)
                foreach (var (x, y, z) in Points(x0, z0))
                {
                    var seen = new List<(float, float, float)>();
                    int n = RockRelief.Found(e, x, y, z, Face, o, into);
                    for (int b = 0; b < n; b++)
                        for (int p = 0; p < 6; p++)
                        {
                            int w = b * RockRelief.BlockFloats + 3 + 4 * p;
                            var u = (into[w], into[w + 1], into[w + 2]);
                            if (seen.Any(s => s == u || s == (-u.Item1, -u.Item2, -u.Item3))) shared++;
                            seen.Add(u);
                            normals++;
                        }
                    n = RockRelief.Found(plain, x, y, z, Face, o, into);
                    for (int b = 0; b < n; b++)
                        for (int p = 0; p < 6; p += 2)
                        {
                            int w = b * RockRelief.BlockFloats + 3 + 4 * p;
                            square++;
                            if (into[w] != -into[w + 4] || into[w + 1] != -into[w + 5] || into[w + 2] != -into[w + 6]) skew++;
                            if (b > 0 && p < 4) apart.Add(Degrees(plain, into, w, w - RockRelief.BlockFloats));
                        }
                }
        }
        Assert.True(normals > 1000 && shared == 0, $"{shared} of {normals} cut planes share a normal with another plane near the same point");
        Assert.True(square > 1000 && skew == 0, $"{skew} of {square} opposite faces are not parallel although no fracture set spreads");
        apart.Sort();
        Assert.True(apart[0] > 0.0 && apart[apart.Count / 2] > 8.0, $"joint faces of neighbouring cuts turn {apart[0]:F2} degrees apart at least and {apart[apart.Count / 2]:F1} at the median");
    }

    static double Degrees(in FeatureEdit e, float[] t, int p, int q)
    {
        Vector3 size = new(e.T, e.S, e.Coarse), a = new Vector3(t[p], t[p + 1], t[p + 2]) / size, b = new Vector3(t[q], t[q + 1], t[q + 2]) / size;
        return Math.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)), -1f, 1f)) * 180.0 / Math.PI;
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

    [Theory]
    [InlineData(11.25f)]
    [InlineData(5.625f)]
    public void NoCutIsLongerThanItsCell(float cellM)
    {
        var into = new float[64 * RockRelief.BlockFloats];
        int blocks = 0, longer = 0, open = 0;
        float most = 0f;
        foreach (var (id, e, _, _, x0, z0) in CliffEdits(cellM))
            for (int o = 0; o < RockRelief.Octaves; o++)
                foreach (var (x, y, z) in Points(x0, z0))
                {
                    int n = RockRelief.Found(e, x, y, z, Face, o, into);
                    for (int b = 0; b < n; b++)
                    {
                        blocks++;
                        var lo = new[] { float.MaxValue, float.MaxValue, float.MaxValue };
                        var hi = new[] { float.MinValue, float.MinValue, float.MinValue };
                        int corners = 0;
                        for (int p = 0; p < 6; p++)
                            for (int q = p + 1; q < 6; q++)
                                for (int r = q + 1; r < 6; r++)
                                {
                                    if (!Corner(into, b * RockRelief.BlockFloats + 3, p, q, r, out var v)) continue;
                                    corners++;
                                    for (int k = 0; k < 3; k++)
                                    {
                                        lo[k] = MathF.Min(lo[k], v[k]);
                                        hi[k] = MathF.Max(hi[k], v[k]);
                                        most = MathF.Max(most, MathF.Abs(v[k]));
                                    }
                                }
                        if (corners < 4) open++;
                        for (int k = 0; k < 3; k++)
                            if (hi[k] - lo[k] > 1f || MathF.Abs(hi[k]) > 0.5f || MathF.Abs(lo[k]) > 0.5f) { longer++; break; }
                    }
                }
        Assert.True(blocks > 500 && open == 0, $"{open} of {blocks} cuts are not closed solids");
        Assert.True(longer == 0, $"{longer} of {blocks} cuts reach past half a cell from their centre, at most {most:F3} cells");
    }

    static bool Corner(float[] t, int at, int p, int q, int r, out float[] v)
    {
        v = new float[3];
        float[] a = { t[at + 4 * p], t[at + 4 * p + 1], t[at + 4 * p + 2] }, b = { t[at + 4 * q], t[at + 4 * q + 1], t[at + 4 * q + 2] }, c = { t[at + 4 * r], t[at + 4 * r + 1], t[at + 4 * r + 2] };
        float ha = t[at + 4 * p + 3], hb = t[at + 4 * q + 3], hc = t[at + 4 * r + 3];
        float det = a[0] * (b[1] * c[2] - b[2] * c[1]) - a[1] * (b[0] * c[2] - b[2] * c[0]) + a[2] * (b[0] * c[1] - b[1] * c[0]);
        if (MathF.Abs(det) < 1e-6f) return false;
        v[0] = (ha * (b[1] * c[2] - b[2] * c[1]) - a[1] * (hb * c[2] - b[2] * hc) + a[2] * (hb * c[1] - b[1] * hc)) / det;
        v[1] = (a[0] * (hb * c[2] - b[2] * hc) - ha * (b[0] * c[2] - b[2] * c[0]) + a[2] * (b[0] * hc - hb * c[0])) / det;
        v[2] = (a[0] * (b[1] * hc - hb * c[1]) - a[1] * (b[0] * hc - hb * c[0]) + ha * (b[0] * c[1] - b[1] * c[0])) / det;
        for (int s = 0; s < 6; s++)
            if (t[at + 4 * s] * v[0] + t[at + 4 * s + 1] * v[1] + t[at + 4 * s + 2] * v[2] > t[at + 4 * s + 3] + 1e-4f) return false;
        return true;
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
            if (s == 1f) WalksLikeItLooks(grade, world, sets, offsets, ref kept);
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
        public bool Relief(float x, float z, ref ReliefTile tile) => RockRelief.Under(Columns, 1f, x, z, World, Body, new byte[32 * 32], Offsets, Fractures, ref tile);
        public bool Rock(float x, float z, ref ReliefTile tile) => RockRelief.Read(Columns, 1f, x, z, World, Body, new byte[32 * 32], Offsets, Fractures, ref tile);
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

    static void Closed(float grade, float s, in ReliefWorld world, float[] rock, float[] offsets)
    {
        var uses = new Dictionary<(int, int), int>();
        var ids = new Dictionary<(float X, float Y, float Z), int>();
        var at = new List<(float X, float Y, float Z)>();
        int bad = 0;
        var body = world;
        foreach (var b in Enumerable.Range(0, Side * Side).AsParallel().AsOrdered().WithDegreeOfParallelism(4).Select(c => Mesh(grade, s, c % Side, c / Side, body, rock, offsets)))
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
