using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Stabby.World;

sealed class WallTrial
{
    const int Margin = 32, Tile = 16;
    const float CoarseWall = 1.2f, ChangeM = 1f;

    readonly WorldConfig c;
    readonly RockMass rock;
    readonly string dir;
    readonly int x0, z0, across, inner;
    readonly float[] h0, q0, power0, slope0;
    readonly bool[] sea0;

    public static void Capture(ErosionLedger ledger, WorldConfig c, string dir)
    {
        Directory.CreateDirectory(dir);
        ledger.BeforeFalls = (step, h, sea, q, power, slope) =>
        {
            if (step != c.StepCount - 1 || h.Length != c.Size * c.Size) return;
            Write(dir, "before", h); Write(dir, "flow", q); Write(dir, "power", power); Write(dir, "slope", slope);
            File.WriteAllBytes(Path.Combine(dir, "sea.u8"), MemoryMarshal.AsBytes<bool>(sea).ToArray());
        };
    }

    public static void Finish(GeneratedWorld w, string dir)
    {
        var h = new float[w.Config.Size * w.Config.Size];
        for (int i = 0; i < h.Length; i++) h[i] = w.HeightOf(i);
        Write(dir, "today", h);
        File.WriteAllBytes(Path.Combine(dir, "world.stabbymap"), WorldFile.Write(w));
    }

    static void Write(string dir, string name, float[] a) => File.WriteAllBytes(Path.Combine(dir, name + ".f32"), MemoryMarshal.AsBytes<float>(a).ToArray());

    static float[] Read(string path) => MemoryMarshal.Cast<byte, float>(File.ReadAllBytes(path)).ToArray();

    WallTrial(GeneratedWorld w, string dir, float xm, float zm, float sizeM)
    {
        c = w.Config; rock = RockMass.Of(w); this.dir = dir;
        inner = (int)(sizeM / c.CellMeters / Tile + 0.5f) * Tile;
        across = inner + 2 * Margin;
        x0 = (int)(xm / c.CellMeters) - across / 2; z0 = (int)(zm / c.CellMeters) - across / 2;
        h0 = Crop(Read(Path.Combine(dir, "before.f32"))); q0 = Crop(Read(Path.Combine(dir, "flow.f32")));
        power0 = Crop(Read(Path.Combine(dir, "power.f32"))); slope0 = Crop(Read(Path.Combine(dir, "slope.f32")));
        sea0 = Crop(MemoryMarshal.Cast<byte, bool>(File.ReadAllBytes(Path.Combine(dir, "sea.u8"))).ToArray());
    }

    T[] Crop<T>(T[] a)
    {
        var o = new T[across * across];
        for (int y = 0; y < across; y++) Array.Copy(a, (y + z0) * c.Size + x0, o, y * across, across);
        return o;
    }

    public static int Run(Dictionary<string, string> opts, GeneratedWorld w)
    {
        string Opt(string k, string d) => opts.TryGetValue(k, out var v) ? v : d;
        float[] F(string s) => s.Replace(',', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
        var at = F(Opt("at", "12700,11300,1600"));
        var t = new WallTrial(w, Opt("dir", "out/r68"), at[0], at[1], at[2]);
        var fields = new List<(string Name, Field F)>();
        foreach (var part in Opt("base", "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = part.Split('=');
            fields.Add((p[0], t.Of(t.Crop(Read(p[1])), 1)));
        }
        foreach (var part in Opt("run", "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            int split = part[1] - '0';
            fields.Add((part, part[0] == 'a' ? t.Slabs(split) : t.Pieces(split)));
        }
        foreach (var (name, f) in fields) t.Report(name, f);
        if (Opt("whole", "0") != "0") t.Whole(w);
        foreach (var pose in Opt("poses", "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = pose.Split('=');
            foreach (var (name, f) in fields) WallView.Draw(f, F(p[1]), Path.Combine(t.dir, $"{p[0]}-{name}.png"));
        }
        return 0;
    }

    public sealed class Field
    {
        public int N;
        public float Cell, X0, Z0;
        public float[] H = [];
        public bool[] Fine = [];

        public float At(float x, float z)
        {
            float gx = Math.Clamp((x - X0) / Cell - 0.5f, 0, N - 1.001f), gz = Math.Clamp((z - Z0) / Cell - 0.5f, 0, N - 1.001f);
            int ix = (int)gx, iz = (int)gz, i = iz * N + ix;
            float tx = gx - ix, tz = gz - iz;
            return (H[i] * (1 - tx) + H[i + 1] * tx) * (1 - tz) + (H[i + N] * (1 - tx) + H[i + N + 1] * tx) * tz;
        }
    }

    Field Of(float[] h, int split) => new Field { N = across * split, Cell = c.CellMeters / split, X0 = x0 * c.CellMeters, Z0 = z0 * c.CellMeters, H = h };

    float[] Finer(float[] a, int split)
    {
        var f = Of(a, 1);
        int n = across * split;
        var o = new float[n * n];
        float cell = c.CellMeters / split;
        for (int i = 0; i < n * n; i++) o[i] = f.At(f.X0 + (i % n + 0.5f) * cell, f.Z0 + (i / n + 0.5f) * cell);
        return o;
    }

    T[] Nearest<T>(T[] a, int split)
    {
        int n = across * split;
        var o = new T[n * n];
        for (int i = 0; i < n * n; i++) o[i] = a[i / n / split * across + i % n / split];
        return o;
    }

    WorldConfig Grid1(int split)
    {
        var g = c.Clone();
        g.Size = across * split; g.CellMeters = c.CellMeters / split;
        return g;
    }

    Field Slabs(int split)
    {
        var sw = Stopwatch.StartNew();
        var g = Grid1(split);
        int cells = g.Size * g.Size;
        var h = Finer(h0, split); var sea = Nearest(sea0, split); var q = Nearest(q0, split); var power = Nearest(power0, split);
        var blocks = new BlockFailure(g, rock.Window(x0, z0, across, split), sea, Nearest(slope0, split), null);
        var src = new float[cells]; var flux = new float[cells];
        double lost = 0;
        for (int step = c.StepCount - c.FineSteps - c.YoungYears.Length; step < c.StepCount; step++)
            for (int pass = 0; pass < c.BlockPasses; pass++) lost += blocks.Pass(h, src, q, power, step, pass == 0, flux, null);
        blocks.Edges(h, new WorldSketch(), new Sediment(cells), null);
        return Tiles($"a{split}", h, split, sw);
    }

    Field Pieces(int split)
    {
        var sw = Stopwatch.StartNew();
        var g = Grid1(split);
        var h = Finer(h0, split);
        var walls = new WallPieces(g, rock.Window(x0, z0, across, split), Nearest(sea0, split), Nearest(slope0, split), h);
        var power = Nearest(power0, split);
        for (int step = c.StepCount - c.FineSteps - c.YoungYears.Length; step < c.StepCount; step++)
            for (int pass = 0; pass < c.BlockPasses; pass++) walls.Pass(power, step, pass == 0);
        Console.WriteLine($"  b{split}: {walls.Count} pieces, {walls.Fell} fell, {walls.FellM3:E3} m3 fell, {walls.LaidM3:E3} m3 lies as talus, {walls.LeftM3:E3} m3 left with the water, balance {walls.Balance():E3} m3");
        walls.Edges();
        return Tiles($"b{split}", h, split, sw);
    }

    Field Tiles(string name, float[] h, int split, Stopwatch sw)
    {
        double ms = sw.Elapsed.TotalMilliseconds;
        int n = across * split, side = across / Tile, span = Tile * split;
        var low = new float[across * across];
        for (int i = 0; i < n * n; i++) low[i / n / split * across + i % n / split] += h[i] / (split * split);
        var rough = Finer(low, split);
        var fine = new bool[side * side];
        for (int y = 1; y < n - 1; y++)
            for (int x = 1; x < n - 1; x++)
            {
                int i = y * n + x;
                float gx = h[i + 1] - h[i - 1], gz = h[i + n] - h[i - n], cell = c.CellMeters / split;
                if (gx * gx + gz * gz > 4 * cell * cell * CoarseWall * CoarseWall && Math.Abs(h[i] - rough[i]) > ChangeM) fine[y / span * side + x / span] = true;
            }
        bool Has(int x, int y) => x >= 0 && y >= 0 && x < n && y < n && fine[y / span * side + x / span];
        var o = (float[])rough.Clone();
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                if (Has(x, y) && Has(x - 1, y) && Has(x + 1, y) && Has(x, y - 1) && Has(x, y + 1) && Has(x - 1, y - 1) && Has(x + 1, y + 1) && Has(x + 1, y - 1) && Has(x - 1, y + 1)) o[y * n + x] = h[y * n + x];
        int a = Margin / Tile, b = side - a, used = 0;
        for (int y = a; y < b; y++) for (int x = a; x < b; x++) if (fine[y * side + x]) used++;
        Console.WriteLine($"  {name}: {used} of {(b - a) * (b - a)} tiles fine ({100.0 * used / ((b - a) * (b - a)):F1}%), {used * span * span * 2 / 1024.0:F0} KB at 2 bytes, {ms:F0} ms for {n}x{n} cells with the margin");
        var f = Of(o, split);
        f.Fine = new bool[n * n];
        for (int i = 0; i < n * n; i++) f.Fine[i] = Has(i % n, i / n);
        return f;
    }

    void Report(string name, Field f)
    {
        int m = Margin * f.N / across;
        double[] over = new double[5];
        long all = 0, land = 0, rockCells = 0;
        float cell = f.Cell;
        for (int y = m; y < f.N - m; y++)
            for (int x = m; x < f.N - m; x++)
            {
                int i = y * f.N + x;
                float gx = f.H[i + 1] - f.H[i], gz = f.H[i + f.N] - f.H[i], s = MathF.Sqrt(gx * gx + gz * gz) / cell;
                all++;
                if (f.H[i] <= 0 && s < 1) continue;
                land++;
                for (int k = 0; k < 4; k++) if (s > MathF.Tan((50 + 10 * k) * MathF.PI / 180)) over[k]++;
                rockCells += s > 1.19f ? 1 : 0;
            }
        double relief = 0; long count = 0;
        for (float z = f.Z0 + m * cell; z < f.Z0 + (f.N - m) * cell; z += c.CellMeters)
            for (float x = f.X0 + m * cell; x < f.X0 + (f.N - m) * cell; x += c.CellMeters)
            {
                float near = 0, far = 0;
                for (int k = 0; k < 8; k++)
                {
                    float dx = MathF.Cos(k * MathF.PI / 4), dz = MathF.Sin(k * MathF.PI / 4);
                    near += f.At(x + 5 * dx, z + 5 * dz) / 8; far += f.At(x + 15 * dx, z + 15 * dz) / 8;
                }
                float gx = (f.At(x + 15, z) - f.At(x - 15, z)) / 30, gz = (f.At(x, z + 15) - f.At(x, z - 15)) / 30, s = MathF.Sqrt(gx * gx + gz * gz);
                if (s < 1.19f) continue;
                float d = (near - far) / MathF.Sqrt(1 + s * s);
                relief += d * d; count++;
            }
        Console.WriteLine($"{name}: over 50/60/70/80 deg {string.Join(" / ", over.Take(4).Select(v => (100 * v / land).ToString("F2", CultureInfo.InvariantCulture)))} % of land cells; relief 10-30 m on faces {Math.Sqrt(relief / Math.Max(1, count)):F2} m rms over {count} points");
    }

    void Whole(GeneratedWorld w)
    {
        var h = Read(Path.Combine(dir, "today.f32"));
        int n = c.Size, side = n / Tile, fine = 0;
        long steep = 0, land = 0;
        for (int ty = 0; ty < side; ty++)
            for (int tx = 0; tx < side; tx++)
            {
                bool any = false;
                for (int y = Math.Max(1, ty * Tile); y < Math.Min(n - 1, (ty + 1) * Tile); y++)
                    for (int x = Math.Max(1, tx * Tile); x < Math.Min(n - 1, (tx + 1) * Tile); x++)
                    {
                        int i = y * n + x;
                        if (h[i] > 0) land++;
                        float gx = h[i + 1] - h[i], gz = h[i + n] - h[i], s = (gx * gx + gz * gz) / (c.CellMeters * c.CellMeters);
                        if (s > 3f) { steep++; any = true; }
                    }
                if (any) fine++;
            }
        Console.WriteLine($"whole map {n}: {fine} of {side * side} tiles hold a cell over 60 deg ({100.0 * fine / (side * side):F1}%), {steep} such cells, {land} land cells");
    }
}
