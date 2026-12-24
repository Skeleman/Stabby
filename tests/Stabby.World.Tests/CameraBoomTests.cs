using System.Diagnostics;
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
        => CameraBoom.Clear<Flat, OneList, EditArray, TO>(new Flat(), new OneList { E = e }, o, Features.LatticeStepM, x, y, z, bx, by, bz, 14f, 1.5f, 0.6f, 48);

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
