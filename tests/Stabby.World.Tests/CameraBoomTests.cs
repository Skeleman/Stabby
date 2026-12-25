using System.Diagnostics;
using System.Numerics;
using Stabby.World;
using Xunit.Abstractions;

namespace Stabby.World.Tests;

[Trait("Area", "Mesh")]
public class CameraBoomTests(ITestOutputHelper output)
{
    struct Flat : IGroundHeight
    {
        public float HeightAt(float x, float z) => 10;
        public bool Relief(float x, float z, ref ReliefTile tile) => false;
        public bool Rock(float x, float z, ref ReliefTile tile) => false;
    }

    struct OneRock : IColumnTable
    {
        public float CellM => 100;
        public float RegionM => 100;
        public int Across => 1;
        public bool Grid(int region, out RegionGrid g) { g = new RegionGrid { X0 = 0, Z0 = 0, W = 1, H = 1, Max = 3 }; return true; }
        public int Start(int region, int cell) => cell <= 0 ? 0 : 1;
        public ObjectColumn Column(int region, int k) => new ObjectColumn { X = 50, Z = 56, R = 3, Bottom = 10, Top = 20 };
    }

    static readonly EditArray Edits = new EditArray
    {
        Items = new[] { new FeatureEdit { Kind = FeatureEdit.Add, Ax = 40, Ay = 16, Az = 40, Bx = 60, By = 16, Bz = 40, R = 3 } }
    };

    struct OneList : IEditCells<EditArray>
    {
        public EditArray E;
        public EditArray Cell(float x, float z) => E;
    }

    static float Clear<TO>(TO o, EditArray e, float x, float y, float z, float bx, float by, float bz) where TO : struct, IColumnTable
        => CameraBoom.Eye<Flat, OneList, EditArray, TO>(new Flat(), new OneList { E = e }, o, Features.LatticeStepM, x, y, z, bx, by, bz, 14f, 1.5f, 0.6f, 48);

    [Fact]
    public void OpenGroundGivesFullBoom()
        => Assert.Equal(14f, Clear(default(NoColumns), default, 50, 14, 40, 0, 0, 1));

    [Fact]
    public void PlacedObjectPullsBoomIn()
    {
        float b = Clear(new OneRock(), default, 50, 14, 40, 0, 0, 1);
        Assert.InRange(b, 10f, 13.1f);
    }

    [Fact]
    public void OverhangPullsBoomIn()
    {
        float b = Clear(default(NoColumns), Edits, 50, 12, 28, 0, 0.3f, 1);
        Assert.InRange(b, 1.5f, 11f);
        Assert.True(b < 14f);
        b = Clear(default(NoColumns), Edits, 50, 16, 36.2f, 0, 0, 1);
        Assert.True(Walk.Solid(new Flat(), Edits, Features.LatticeStepM, 50, 16, 36.2f + b) < 0, $"eye {b} m back is in the rock");
        Assert.Equal(1.5f, Clear(default(NoColumns), Edits, 50, 16, 36.5f, 0, 0, -1));
        var slab = new FeatureEdit { Kind = FeatureEdit.Add, Shape = FeatureEdit.Tor, R = 2, W = 4, H = 2, Ax = 46, Ay = 20, Az = 40, Bx = 54, By = 20, Bz = 40 };
        var tor = new EditArray { Items = new[] { slab } };
        b = Clear(default(NoColumns), tor, 50, 20, 24, 0, 0, 1);
        Assert.InRange(slab.TorGap(50, 20, 24 + b), 0.15f, 0.25f);
        b = Clear(default(NoColumns), tor, 50, 20, 33.7f, 0, 0, 1);
        Assert.InRange(slab.TorGap(50, 20, 33.7f + b), 0.15f, 0.2f);
        Assert.Equal(Clear(default(NoColumns), new EditArray { Items = [] }, 50, 20, 33.7f, 0, 0, -1), Clear(default(NoColumns), tor, 50, 20, 33.7f, 0, 0, -1));
        EyeStaysInFrontOfTheDrawnRock();
    }

    struct FlatLattice : IColumnField
    {
        public float Height(int i, int k) => 10;
        public float At(float x, float z) => 10;
    }

    void EyeStaysInFrontOfTheDrawnRock()
    {
        const float boom = 5.5f, min = 1.2f, margin = 0.5f, near = 0.1f, up = 0.57735f, side = up * 16 / 9;
        const int samples = 48;
        var pillar = new EditArray { Items = new[] { new FeatureEdit { Kind = FeatureEdit.Add, Shape = FeatureEdit.Butte, R = 40, H = 4, W = 0.5f, D = 14, F = 24, P = 34, T = 46, N = 10, S = 0.3f, Ax = 64, Bx = 64, Az = 64, Bz = 64, Ay = 10, By = 70 } } };
        var mesh = new NetsBuffers();
        SurfaceNets.Edited(new FlatLattice(), new EditArray { Items = pillar.Items.Select(e => e.AtStep(1f)).ToArray() }, new NetsChunk { X0 = 32, Z0 = 32, Cells = 64, StepM = 1f }, ref mesh);
        Vector3 At(int k) => new(mesh.Verts[6 * k], mesh.Verts[6 * k + 1], mesh.Verts[6 * k + 2]);
        var tris = mesh.Tris.Chunk(3).Select(t => (A: At(t[0]), B: At(t[1]), C: At(t[2]))).ToArray();
        static bool Crosses((Vector3 A, Vector3 B, Vector3 C)[] tris, Vector3 o, Vector3 way)
        {
            foreach (var (a, b, c) in tris)
            {
                Vector3 e = b - a, f = c - a, p = Vector3.Cross(way, f), q = Vector3.Cross(o - a, e);
                float det = Vector3.Dot(e, p), u = Vector3.Dot(o - a, p) / det, v = Vector3.Dot(way, q) / det, t = Vector3.Dot(f, q) / det;
                if (u >= 0 && v >= 0 && u + v <= 1 && t >= 0 && t <= 1) return true;
            }
            return false;
        }
        int views = 0, sampler = 0, behind = 0, cut = 0;
        for (float y = 38; y < 62; y += 1.7f)
            for (int a = 0; a < 12; a++)
            {
                var outward = new Vector3(MathF.Cos(a * 0.5236f), 0, MathF.Sin(a * 0.5236f));
                var pivot = new Vector3(64, y, 64) + 30 * outward;
                while (Walk.Solid(new Flat(), pillar, Features.LatticeStepM, pivot.X - 0.45f * outward.X, y, pivot.Z - 0.45f * outward.Z) < 0) pivot -= 0.05f * outward;
                var close = tris.Where(t => Vector3.Distance(t.A, pivot) < 9).ToArray();
                if (Crosses(close, pivot, 9 * outward)) continue;
                foreach (float pitch in new[] { 0f, -0.7f, -1.05f, -1.4f })
                    for (int b = 0; b < 8; b++)
                    {
                        float yaw = b * MathF.PI / 4;
                        var back = new Vector3(-MathF.Cos(pitch) * MathF.Sin(yaw), MathF.Sin(pitch), -MathF.Cos(pitch) * MathF.Cos(yaw));
                        var cell = new OneList { E = pillar };
                        float was = CameraBoom.Clear<Flat, OneList, EditArray, NoColumns>(new Flat(), cell, default, Features.LatticeStepM, pivot.X, pivot.Y, pivot.Z, back.X, back.Y, back.Z, boom, min, margin, samples);
                        float now = CameraBoom.Eye<Flat, OneList, EditArray, NoColumns>(new Flat(), cell, default, Features.LatticeStepM, pivot.X, pivot.Y, pivot.Z, back.X, back.Y, back.Z, boom, min, margin, samples);
                        views++;
                        Vector3 right = Vector3.Normalize(new Vector3(-back.Z, 0, back.X)), rise = Vector3.Cross(-back, right);
                        if (Crosses(close, pivot, was * back)) sampler++;
                        if (Crosses(close, pivot, now * back)) behind++;
                        bool Cut(Vector3 eye)
                        {
                            for (int q = 0; q < 4; q++) if (Crosses(close, eye, near * (((q & 1) * 2 - 1) * side * right + ((q & 2) - 1) * up * rise - back))) return true;
                            return false;
                        }
                        if (!Cut(pivot) && Cut(pivot + now * back)) cut++;
                    }
            }
        output.WriteLine($"{views} views, eye behind the drawn rock {sampler} by the sampler alone, {behind} now, near clip cut {cut}");
        Assert.True(sampler > 0, "no view tells the drawn rock from the sampler");
        Assert.Equal(0, behind);
        Assert.Equal(0, cut);
    }

    [Fact]
    public void BodyHidesOnlyWhenEyeIsNear()
    {
        const float radius = 0.45f, height = 1.8f, near = 0.16f;
        bool Hides(bool hidden, float x, float y) => CameraBoom.HidesBody(hidden, x, y, 0, radius, height, near);
        Assert.True(Hides(false, 0.1f, 1f));
        Assert.True(Hides(false, 0, 1.9f));
        Assert.False(Hides(false, 0, 2f));
        Assert.False(Hides(false, 0.65f, 1f));
        Assert.True(Hides(true, 0.65f, 1f));
        Assert.False(Hides(true, 0.75f, 1f));
    }

    struct Counted : IGroundHeight
    {
        public DetailGround G;
        public int[] Calls;
        public float HeightAt(float x, float z) { Calls[0]++; return G.HeightAt(x, z); }
        public bool Relief(float x, float z, ref ReliefTile tile) => G.Relief(x, z, ref tile);
        public bool Rock(float x, float z, ref ReliefTile tile) => G.Rock(x, z, ref tile);
    }

    static float PerSampleSlope<TG>(TG g, EditGrid grid, float px, float py, float pz, float bx, float by, float bz, float boom, float min, float margin, int samples) where TG : struct, IGroundHeight
    {
        float Clearance(float x, float y, float z)
        {
            var e = grid.Cell(x, z);
            for (int q = 0; q < e.Count; q++)
            {
                var f = e.At(q);
                if (x >= f.MinX && x <= f.MaxX && z >= f.MinZ && z <= f.MaxZ) return -Walk.Solid(g, e, Features.LatticeStepM, x, y, z) - margin;
            }
            return y - g.HeightAt(x, z) - margin;
        }
        float prevT = 0, prevC = Clearance(px, py, pz);
        float held = prevC <= 0 ? 0f : -1f;
        for (int k = 1; k <= samples; k++)
        {
            float t = boom * k / samples, c = Clearance(px + bx * t, py + by * t, pz + bz * t);
            if (held < 0 && c <= 0) held = prevT + (t - prevT) * prevC / (prevC - c);
            if (held >= min || held >= 0 && c + margin <= CameraBoom.RockNear) return held;
            if (held >= 0 && t >= min) return min;
            prevT = t;
            prevC = c;
        }
        return boom;
    }

    [Fact]
    public void EditedGroundReadsHeightOncePerSample()
    {
        const float boom = 5.5f, min = 1.2f, margin = 0.5f, pitch = 20f * MathF.PI / 180f;
        const int samples = 48;
        static bool Has(TestWorlds.Placed p, int shape) => p.Edits.Any(e => e.Shape == shape);
        var rock = Mini.HotCaves.With("a cave edit", p => Has(p, FeatureEdit.Cave));
        var town = Mini.Steps.With("a pad edit", p => Has(p, FeatureEdit.Pad));
        foreach (var (shape, p) in new[] { (FeatureEdit.Cave, rock), (FeatureEdit.Pad, town) })
        {
            var grid = new EditGrid(p.Edits, p.W.Config.Size * p.W.Config.CellMeters);
            var g = new Counted { G = new DetailGround { Detail = p.Detail }, Calls = new int[1] };
            var spots = p.Edits.Where(e => e.Shape == shape).ToArray();
            Assert.NotEmpty(spots);
            int calls = 0, refCalls = 0, n = 0;
            float worst = 0;
            var moved = new List<float>();
            var clock = new Stopwatch();
            var refClock = new Stopwatch();
            for (int i = 0; i < spots.Length; i += Math.Max(1, spots.Length / 24))
            {
                var e = spots[i];
                float x = 0.5f * (e.MinX + e.MaxX), z = 0.5f * (e.MinZ + e.MaxZ), y = g.G.HeightAt(x, z) + 2f;
                for (int a = 0; a < 8; a++)
                {
                    float yaw = a * MathF.PI / 4, bx = -MathF.Cos(pitch) * MathF.Sin(yaw), by = MathF.Sin(pitch), bz = -MathF.Cos(pitch) * MathF.Cos(yaw);
                    g.Calls[0] = 0;
                    refClock.Start();
                    float want = PerSampleSlope(g, grid, x, y, z, bx, by, bz, boom, min, margin, samples);
                    refClock.Stop();
                    refCalls += g.Calls[0];
                    g.Calls[0] = 0;
                    clock.Start();
                    float got = CameraBoom.Clear<Counted, EditGrid, EditIds, NoColumns>(g, grid, default, Features.LatticeStepM, x, y, z, bx, by, bz, boom, min, margin, samples);
                    clock.Stop();
                    Assert.InRange(g.Calls[0], 1, 2 * samples);
                    calls += g.Calls[0];
                    worst = Math.Max(worst, Math.Abs(got - want));
                    moved.Add(Math.Abs(got - want));
                    n++;
                }
            }
            output.WriteLine($"shape {shape}: {n} booms, height reads {refCalls / (float)n:F1} -> {calls / (float)n:F1}, ms {refClock.Elapsed.TotalMilliseconds / n:F3} -> {clock.Elapsed.TotalMilliseconds / n:F3}, worst boom change {worst:F4} m, p95 {moved.Order().ElementAt(moved.Count * 95 / 100):F4} m");
            Assert.True(worst < 2.5f * boom / samples, $"shape {shape} boom moved {worst} m");
            Assert.True(moved.Order().ElementAt(moved.Count * 95 / 100) < 0.01f, $"shape {shape} p95 boom change too large");
        }
    }
}
