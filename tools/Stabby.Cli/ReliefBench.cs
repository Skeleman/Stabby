using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Stabby.World;

static partial class ReliefBench
{
    static readonly float[] RingM = { 87f, 173f, 346f };

    struct Cache : IColumnField
    {
        public DetailColumns Inner;
        public int I0, K0, W;
        public float[] H;

        public static Cache Over(DetailColumns inner, int i0, int k0, int w)
        {
            var c = new Cache { Inner = inner, I0 = i0, K0 = k0, W = w, H = new float[w * w] };
            for (int k = 0; k < w; k++)
                for (int i = 0; i < w; i++)
                    c.H[k * w + i] = inner.Height(i0 + i, k0 + k);
            return c;
        }

        public float At(float x, float z) => Inner.At(x, z);

        public float Height(int i, int k)
        {
            int a = i - I0, b = k - K0;
            return a >= 0 && b >= 0 && a < W && b < W ? H[b * W + a] : Inner.Height(i, k);
        }
    }

    sealed class Setup
    {
        public TerrainDetail Detail = null!;
        public EditGrid Grid = null!;
        public ReliefWorld Rw;
        public ushort[] Body = null!;
        public byte[] Formation = null!;
        public float[] Offsets = null!, Fractures = null!;
        public DetailArrays Arrays = null!;
        public RockData Rock => Arrays.Rock(Fractures);
        public float WorldM;
    }

    static Setup Make(GeneratedWorld w)
    {
        var d = w.Bake.Ground.Detail;
        int side = (int)Math.Round(Math.Sqrt(d.RockBody.Length));
        float worldM = w.Config.Size * w.Config.CellMeters;
        return new Setup
        {
            Detail = new TerrainDetail(w),
            Grid = new EditGrid(w.Bake.Ground.Edits, worldM),
            Rw = ReliefWorld.Of(w, side),
            Arrays = d,
            Body = d.RockBody,
            Formation = d.RockFormation,
            Offsets = d.Offsets,
            Fractures = RockDescriptor.Fractures(w.Materials?.Geology),
            WorldM = worldM,
        };
    }

    static FeatureEdit[] Relief(Setup u, Cache cols, float s, int x0, int z0, int cells)
    {
        var into = new FeatureEdit[4096];
        int n = RockRelief.Chunk(cols, s, x0, z0, cells, u.Rw, u.Rock, into);
        return into.Take(n).ToArray();
    }

    struct Timed
    {
        public int Level, Relief, Base, VertsBefore, VertsAfter;
        public double MsBefore, MsAfter, MsList;
        public float X0, Z0;
    }

    static Timed Chunk(Setup u, int level, float x0, float z0, List<int> ids, int reps)
    {
        float s = NearField.NodeStep(level), size = NearField.NodeSize(level);
        var c = new NetsChunk { X0 = (int)(x0 / s), Z0 = (int)(z0 / s), Cells = NearField.NodeQuads, StepM = s };
        var meshed = new List<FeatureEdit>();
        u.Grid.Near(x0 - FeatureEdit.NearSteps * s, z0 - FeatureEdit.NearSteps * s, x0 + size + FeatureEdit.NearSteps * s, z0 + size + FeatureEdit.NearSteps * s, ids);
        foreach (int q in ids) if (u.Grid.Edits[q].MeshedIn(s, x0, z0, x0 + size, z0 + size)) meshed.Add(u.Grid.Edits[q].AtStep(s));
        var cols = Cache.Over(new DetailColumns { Detail = u.Detail, StepM = s }, c.X0 - 3, c.Z0 - 3, c.Cells + 7);
        var relief = Relief(u, cols, s, c.X0 - 1, c.Z0 - 1, c.Cells + 2);
        var before = new EditArray { Items = meshed.ToArray() };
        var after = new EditArray { Items = relief.Concat(meshed).ToArray() };
        var t = new Timed { Level = level, Relief = relief.Length, Base = meshed.Count, X0 = x0, Z0 = z0 };
        var into = new FeatureEdit[4096];
        t.MsList = Best(reps, () => RockRelief.Chunk(cols, s, c.X0 - 1, c.Z0 - 1, c.Cells + 2, u.Rw, u.Rock, into), out _);
        t.MsBefore = Best(reps, () => { var f = new NetsBuffers(); if (before.Count > 0) SurfaceNets.Edited(cols, before, c, ref f); else SurfaceNets.Heightfield(cols, c, ref f); return f.Verts.Count / 6; }, out t.VertsBefore);
        t.MsAfter = Best(reps, () => { var f = new NetsBuffers(); if (after.Count > 0) SurfaceNets.Edited(cols, after, c, ref f); else SurfaceNets.Heightfield(cols, c, ref f); return f.Verts.Count / 6; }, out t.VertsAfter);
        return t;
    }

    static double Best(int reps, Func<int> run, out int verts)
    {
        double best = double.MaxValue;
        verts = 0;
        for (int r = 0; r < reps; r++)
        {
            var sw = Stopwatch.StartNew();
            verts = run();
            best = Math.Min(best, sw.Elapsed.TotalMilliseconds);
        }
        return best;
    }

    static List<(int level, float x0, float z0)> Ring(float cx, float cz, int most)
    {
        var o = new List<(int, float, float)>();
        for (int level = 0; level <= most; level++)
        {
            float size = NearField.NodeSize(level), r = RingM[level], inner = level == 0 ? -1f : RingM[level - 1];
            int a0 = (int)Math.Floor((cx - r) / size), a1 = (int)Math.Floor((cx + r) / size);
            int b0 = (int)Math.Floor((cz - r) / size), b1 = (int)Math.Floor((cz + r) / size);
            for (int b = b0; b <= b1; b++)
                for (int a = a0; a <= a1; a++)
                {
                    float x0 = a * size, z0 = b * size;
                    bool inside = x0 >= cx - inner && x0 + size <= cx + inner && z0 >= cz - inner && z0 + size <= cz + inner;
                    if (!inside) o.Add((level, x0, z0));
                }
        }
        return o;
    }

    static List<(float Stand, float Wide, float Deep)> FallSpans(GeneratedWorld w, float[] falls)
    {
        var spans = new List<(float, float, float)>();
        int n = w.Config.Size;
        float cm = w.Config.CellMeters;
        for (int k = 0; k < falls.Length; k += RockFalls.Floats)
        {
            float x = falls[k] / cm, z = falls[k + 1] / cm, top = falls[k + 2];
            for (int step = 0; step < 90; step++)
            {
                int i = (int)MathF.Round(z) * n + (int)MathF.Round(x);
                if (i < n || i >= n * n - n) break;
                float gx = (w.Height[i + 1] - w.Height[i - 1]) / (2f * cm), gz = (w.Height[i + n] - w.Height[i - n]) / (2f * cm), g = MathF.Sqrt(gx * gx + gz * gz);
                top = Math.Max(top, w.Height[i]);
                if (g < 0.9f) break;
                x += gx / g;
                z += gz / g;
            }
            spans.Add((top - falls[k + 2], falls[k + 7] + falls[k + 8], falls[k + 9]));
        }
        return spans;
    }

    static bool Hit(GeneratedWorld w, Setup u, string pose, out float hx, out float hy, out float hz, out float tx, out float tz, out float nx, out float nz)
    {
        var p = pose.Replace(',', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        float qx = p[3], qy = p[4], qz = p[5], qw = p[6];
        float fx = 2f * (qx * qz + qw * qy), fy = 2f * (qy * qz - qw * qx), fz = 1f - 2f * (qx * qx + qy * qy);
        var full = new DetailGround { Detail = u.Detail };
        hx = hy = hz = 0f;
        float hl = (float)Math.Sqrt(fx * fx + fz * fz);
        nx = -fx / hl; nz = -fz / hl; tx = -nz; tz = nx;
        for (float d = 1f; d < 3000f; d += 0.5f)
        {
            float x = p[0] + fx * d, y = p[1] + fy * d, z = p[2] + fz * d;
            if (Walk.Solid(full, u.Grid.Cell(x, z), Features.LatticeStepM, x, y, z) > 0f) { hx = x; hy = y; hz = z; return true; }
        }
        return false;
    }

    public static void Run(GeneratedWorld w, string pose, string? flat, float tileM, Action<string> say)
    {
        var u = Make(w);
        if (tileM > 0f) u.Rw.TileM = tileM;
        say($"edit tile {u.Rw.TileM:F2} m");
        int side = u.Rw.Side;
        long occupied = 0, rock = 0;
        var steepT = new bool[side * side];
        int n = w.Config.Size, f = n / side;
        for (int t = 0; t < side * side; t++)
        {
            if (u.Formation[t] == 255) continue;
            rock++;
            int tx0 = t % side * f, tz0 = t / side * f;
            bool steep = false;
            for (int k = Math.Max(1, tz0); k < Math.Min(n - 1, tz0 + f) && !steep; k++)
                for (int i = Math.Max(1, tx0); i < Math.Min(n - 1, tx0 + f) && !steep; i++)
                    steep = Features.Slope(w.Height[k * n + i + 1], w.Height[k * n + i - 1], w.Height[(k + 1) * n + i], w.Height[(k - 1) * n + i], w.Config.CellMeters) >= RockRelief.GateLo;
            if (steep) { occupied++; steepT[t] = true; }
        }
        long bytes = (long)u.Body.Length * 2 + u.Formation.Length + u.Fractures.Length * 4 + u.Arrays.RockFalls.Length * 4L + u.Arrays.RockFallTiles.Length * 4L;
        say($"descriptor {side}x{side} texel {u.Rw.TexelM:F1} m: body u16 {u.Body.Length * 2} B, formation u8 {u.Formation.Length} B, fracture table {u.Fractures.Length * 4} B, {u.Arrays.RockFalls.Length / RockFalls.Floats} falls {u.Arrays.RockFalls.Length * 4} B, fall tiles {u.Arrays.RockFallTiles.Length * 4} B, total {bytes} B; rock texels {100.0 * rock / (side * side):F1}%, steep rock texels {100.0 * occupied / (side * side):F1}%; max body id {u.Body.Max()}");
        var joints = RockRelief.JointTable(u.Rw, u.Body, u.Formation, u.Fractures, out var jointAt);
        say($"GPU joint map {side}x{side} R16 {jointAt.Length * 2} B, joint table 256x{joints.Length / 1024} RGBAFloat {joints.Length * 4} B, {jointAt.Max() + 1} slots");
        var spans = FallSpans(w, u.Arrays.RockFalls);
        foreach (var (lo, hi) in new[] { (9f, 20f), (20f, 40f), (40f, 80f), (80f, 160f), (160f, 1000f) })
        {
            var at = spans.Where(q => q.Stand >= lo && q.Stand < hi).ToArray();
            if (at.Length == 0) continue;
            float Of(Func<(float Stand, float Wide, float Deep), float> f, float p) => at.Select(f).OrderBy(v => v).ElementAt((int)(p * (at.Length - 1)));
            say($"falls {lo:F0}-{hi:F0} m high: {at.Length}, width p10 {Of(q => q.Wide, 0.1f):F0} p50 {Of(q => q.Wide, 0.5f):F0} p90 {Of(q => q.Wide, 0.9f):F0} m, width/height p10 {Of(q => q.Wide / q.Stand, 0.1f):F2} p50 {Of(q => q.Wide / q.Stand, 0.5f):F2} p90 {Of(q => q.Wide / q.Stand, 0.9f):F2}, depth p10 {Of(q => q.Deep, 0.1f):F1} p50 {Of(q => q.Deep, 0.5f):F1} p90 {Of(q => q.Deep, 0.9f):F1} m, within 5% of the cap {100.0 * at.Count(q => q.Deep > 0.95f * (RockRelief.Most - RockRelief.ProudM)) / at.Length:F0}%");
        }

        if (!Hit(w, u, pose, out float hx, out float hy, out float hz, out float ttx, out float ttz, out float nx, out float nz)) { say("pose ray hits nothing"); return; }
        say($"wall base {hx:F0},{hy:F0},{hz:F0}");

        var probeCols = Cache.Over(new DetailColumns { Detail = u.Detail, StepM = 1f }, (int)hx - 70, (int)hz - 70, 140);
        var probe = Relief(u, probeCols, 1f, (int)hx - 64, (int)hz - 64, 128);
        if (probe.Length > 0)
        {
            var e = probe[0];
            float acc = 0f;
            int calls = 4_000_000;
            var sw = Stopwatch.StartNew();
            for (int k = 0; k < calls; k++)
            {
                float x = e.Ax + (k % 997) * (e.Bx - e.Ax) / 997f, z = e.Az + (k / 997 % 991) * (e.Bz - e.Az) / 991f;
                acc += RockRelief.At(e, x, hy + (k & 63), z, new Lie(2.5f, 2.29f, 0f), 0f);
            }
            say($"At: {sw.Elapsed.TotalMilliseconds * 1e6 / calls:F1} ns per sample ({acc:F0})");
        }

        var ids = new List<int>();
        foreach (var (name, most) in new[] { ("full (rings 0-2)", 2), ("cheap (rings 0-1)", 1) })
        {
            var all = Ring(hx, hz, most).Select(c => Chunk(u, c.level, c.x0, c.z0, ids, 3)).ToList();
            say($"{name}: {all.Count} chunks, {all.Count(t => t.Relief > 0)} take relief");
            for (int level = 0; level <= most; level++)
            {
                var lv = all.Where(t => t.Level == level).ToList();
                var steep = lv.Where(t => t.Relief > 0).ToList();
                var flatc = lv.Where(t => t.Relief == 0).ToList();
                string Ms(IEnumerable<Timed> q, Func<Timed, double> m) => q.Any() ? $"{q.Average(m):F2}" : "-";
                say($"  level {level}: {lv.Count} chunks, relief {steep.Count} (fast path before {steep.Count(t => t.Base == 0)}); steep ms before/after {Ms(steep, t => t.MsBefore)}/{Ms(steep, t => t.MsAfter)}, verts {Ms(steep, t => t.VertsBefore)}/{Ms(steep, t => t.VertsAfter)}; other ms {Ms(flatc, t => t.MsBefore)}/{Ms(flatc, t => t.MsAfter)}, mesh changed {flatc.Count(t => t.VertsBefore != t.VertsAfter)}; tile list ms steep/other {(steep.Count > 0 ? steep.Average(t => t.MsList) : 0):F3}/{(flatc.Count > 0 ? flatc.Average(t => t.MsList) : 0):F3}");
            }
            var seen = new HashSet<(int, float, float)>();
            foreach (var c in Ring(hx, hz, most)) seen.Add(c);
            var times = all.ToDictionary(t => (t.Level, t.X0, t.Z0));
            int entered = 0, enteredRelief = 0;
            double before = 0, after = 0;
            const float walkM = 300f, speed = 5f;
            for (float d = 1f; d <= walkM; d += 1f)
                foreach (var c in Ring(hx + ttx * d, hz + ttz * d, most))
                {
                    if (!seen.Add(c)) continue;
                    if (!times.TryGetValue(c, out var t)) times[c] = t = Chunk(u, c.level, c.x0, c.z0, ids, 1);
                    entered++;
                    if (t.Relief > 0) enteredRelief++;
                    before += t.MsBefore;
                    after += t.MsAfter;
                }
            float secs = walkM / speed;
            say($"  walk {walkM:F0} m at {speed:F0} m/s: {entered / secs:F2} chunks/s enter ({enteredRelief / secs:F2} with relief); mesh work {before / secs:F1} -> {after / secs:F1} ms per second; one core meshes {1000.0 * entered / before:F0} -> {1000.0 * entered / after:F0} chunks/s");
        }

        if (flat == null)
        {
            int best = -1;
            for (int t = 0; t < side * side && best < 0; t += 37)
            {
                int a = t % side, b = t / side;
                if (a < 8 || b < 8 || a >= side - 8 || b >= side - 8 || w.Height[(b * f) * n + a * f] < 20f) continue;
                bool clear = true;
                for (int db = -8; db <= 8 && clear; db++)
                    for (int da = -8; da <= 8 && clear; da++) clear = !steepT[(b + db) * side + a + da];
                if (clear) best = t;
            }
            if (best >= 0) flat = FormattableString.Invariant($"{(best % side + 0.5f) * u.Rw.TexelM:F0},{(best / side + 0.5f) * u.Rw.TexelM:F0}");
        }
        if (flat != null)
        {
            var q = flat.Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            var fl = Ring(q[0], q[1], 2).Select(c => Chunk(u, c.level, c.x0, c.z0, ids, 3)).ToList();
            say($"flat {q[0]:F0},{q[1]:F0}: {fl.Count} chunks, relief {fl.Count(t => t.Relief > 0)}, ms before/after {fl.Average(t => t.MsBefore):F2}/{fl.Average(t => t.MsAfter):F2}, mesh changed {fl.Count(t => t.VertsBefore != t.VertsAfter)}");
        }

        Window(w, u, hx, hy, hz, nx, nz, ttx, ttz, say);
    }

    static float Repeat(float[] d, int n, int dx, int dy)
    {
        double mean = d.Average(), v = d.Sum(x => (x - mean) * (x - mean)) / d.Length;
        if (v <= 1e-9) return 0f;
        var r = new float[41];
        for (int lag = 1; lag <= 40; lag++)
        {
            double c = 0;
            int m = 0;
            for (int j = 0; j + lag * dy < n; j++)
                for (int i = 0; i + lag * dx < n; i++)
                {
                    c += (d[j * n + i] - mean) * (d[(j + lag * dy) * n + i + lag * dx] - mean);
                    m++;
                }
            r[lag] = (float)(c / Math.Max(1, m) / v);
        }
        int z = 1;
        while (z <= 40 && r[z] > 0f) z++;
        float best = 0f;
        for (int lag = z; lag <= 40; lag++) best = Math.Max(best, r[lag]);
        return best;
    }

    static void Window(GeneratedWorld w, Setup u, float hx, float hy, float hz, float nx, float nz, float tx, float tz, Action<string> say)
    {
        float half = WallRelief.HalfM + 90f;
        int i0 = (int)Math.Floor(hx - half), k0 = (int)Math.Floor(hz - half), cells = (int)(2 * half);
        var cols = Cache.Over(new DetailColumns { Detail = u.Detail, StepM = 1f }, i0 - 3, k0 - 3, cells + 7);
        var into = new FeatureEdit[65536];
        int count = RockRelief.Chunk(cols, 1f, i0, k0, cells, u.Rw, u.Rock, into);
        var relief = into.Take(count).ToArray();
        var grid = new EditGrid(relief.Concat(w.Bake.Ground.Edits).ToArray(), u.WorldM);
        var full = new DetailGround { Detail = u.Detail };
        float step = Features.LatticeStepM;
        int n = 2 * (int)WallRelief.HalfM + 1;
        var dMain = new float[n * n];
        var dRelief = new float[n * n];
        System.Threading.Tasks.Parallel.For(0, n, j =>
        {
            for (int i = 0; i < n; i++)
            {
                float a = i - WallRelief.HalfM, y = hy + j - WallRelief.HalfM, bx = hx + a * tx, bz = hz + a * tz;
                dMain[j * n + i] = WallRelief.Depth(bx, y, bz, nx, nz, (x, yy, z) => Walk.Solid(full, u.Grid.Cell(x, z), step, x, yy, z));
                dRelief[j * n + i] = WallRelief.Depth(bx, y, bz, nx, nz, (x, yy, z) => Walk.Solid(full, grid.Cell(x, z), step, x, yy, z));
            }
        });
        say($"close window: {count} relief edits");
        WallRelief.Report("without relief", dMain, n, say);
        WallRelief.Report("with relief", dRelief, n, say);
        var diff = new float[n * n];
        for (int q = 0; q < diff.Length; q++) diff[q] = dRelief[q] - dMain[q];
        var dump = Environment.GetEnvironmentVariable("STABBY_WINDOW_DUMP");
        if (!string.IsNullOrEmpty(dump)) { System.IO.File.WriteAllLines(dump, new[] { n.ToString(System.Globalization.CultureInfo.InvariantCulture) }.Concat(dRelief.Select(v => v.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)))); System.IO.File.WriteAllLines(dump + ".main", new[] { n.ToString(System.Globalization.CultureInfo.InvariantCulture) }.Concat(dMain.Select(v => v.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)))); }
        var ex = new float[n * n];
        var ey = new float[n * n];
        for (int j = 0; j < n - 1; j++)
            for (int i = 0; i < n - 1; i++)
            {
                ex[j * n + i] = Math.Abs(diff[j * n + i + 1] - diff[j * n + i]);
                ey[j * n + i] = Math.Abs(diff[(j + 1) * n + i] - diff[j * n + i]);
            }
        say($"repeat score (second autocorrelation peak of edge strength, 1 = perfect repeat): across {Repeat(ex, n, 1, 0):F2}, up {Repeat(ey, n, 0, 1):F2}; offset {Repeat(diff, n, 1, 0):F2}/{Repeat(diff, n, 0, 1):F2}");
        foreach (var g in relief.GroupBy(e => (e.T, e.S, e.Coarse, e.Bed)).OrderByDescending(g => g.Count()).Take(3))
            say($"  sets {g.Key.T:F0}/{g.Key.S:F0} m, bed {g.Key.Coarse:F0} m, layering {g.Key.Bed:F2}: {g.Count()} tiles");
        double sq = 0;
        int m = 0;
        int size = w.Config.Size;
        float cm = w.Config.CellMeters;
        foreach (var e in relief)
            for (float z = e.Az + 0.5f; z < e.Bz; z += 3f)
                for (float x = e.Ax + 0.5f; x < e.Bx; x += 3f)
                {
                    float gx = x / cm, gz = z / cm;
                    int a = Math.Max(0, Math.Min(size - 2, (int)gx)), b = Math.Max(0, Math.Min(size - 2, (int)gz));
                    float fx = gx - a, fz = gz - b;
                    float o = (u.Offsets[b * size + a] * (1 - fx) + u.Offsets[b * size + a + 1] * fx) * (1 - fz) + (u.Offsets[(b + 1) * size + a] * (1 - fx) + u.Offsets[(b + 1) * size + a + 1] * fx) * fz;
                    float r = RockRelief.Rock(e, x, 0f, z) - o;
                    sq += r * r;
                    m++;
                }
        say($"rock offset texel-bilinear vs full-res: rms {Math.Sqrt(sq / Math.Max(1, m)):F2} m over {m} points");
    }
}
