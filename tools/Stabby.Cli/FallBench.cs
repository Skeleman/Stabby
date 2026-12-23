using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Stabby.Content;
using Stabby.World;

static partial class ReliefBench
{
    const float FallCellM = 11.25f;

    static GeneratedWorld FallWorld(IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, ObjectLibrary objects, CaveLibrary caves, float baseM, float highM, ulong seed)
    {
        const int n = 64;
        var c = new WorldConfig { Seed = seed, Size = n, CellMeters = FallCellM, SeaLevelTempC = 9f };
        var h = new float[n * n];
        var sea = new bool[n * n];
        sea[0] = true;
        float mid = 0.5f * n * FallCellM;
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                float px = (x + 0.5f) * FallCellM, pz = (z + 0.5f) * FallCellM;
                float line = mid + 22f * (float)Math.Sin(px / 41f) * (float)Math.Cos(px / 97f) + 0.8f * Math.Max(0f, px - mid - 60f);
                float t = Math.Clamp((pz - line) / 22f + 0.5f, 0f, 1f);
                h[z * n + x] = baseM + highM * t * (1f + 0.08f * (float)Math.Sin(px / 37f + 1f)) + 0.06f * Math.Max(0f, pz - line) - 0.05f * Math.Max(0f, line - pz);
            }
        return WorldGenerator.Authored(c, h, sea, 800f, biomes, materials, "temperate-forest", objects, caves);
    }

    static string Look(float x, float y, float z, float tx, float ty, float tz)
    {
        double dx = tx - x, dy = ty - y, dz = tz - z, yaw = Math.Atan2(dx, dz), pitch = -Math.Atan2(dy, Math.Sqrt(dx * dx + dz * dz));
        double sy = Math.Sin(yaw / 2), cy = Math.Cos(yaw / 2), sp = Math.Sin(pitch / 2), cp = Math.Cos(pitch / 2);
        return FormattableString.Invariant($"{x} {y} {z} {cy * sp:F6} {sy * cp:F6} {-sy * sp:F6} {cy * cp:F6}");
    }

    public static void Falls(IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, ObjectLibrary objects, CaveLibrary caves, string dir, float baseM, float highM, ulong seed, float step, bool relief, Action<string> say)
    {
        Directory.CreateDirectory(dir);
        var w = FallWorld(biomes, materials, objects, caves, baseM, highM, seed);
        var ground = GroundBake.Run(w, default, false, out var detail);
        w.Bake = new WorldBake { Ground = ground };
        var old = ground.Edits.Where(e => e.Shape == FeatureEdit.Block).ToArray();
        var rest = ground.Edits.Where(e => e.Shape != FeatureEdit.Block).ToList();
        say($"edits {ground.Edits.Length}, old blocks {old.Length}");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var made = RockSlabs.FallsOf(w, detail, rest, say).SelectMany(g => g).ToArray();
        say($"new falls {sw.ElapsedMilliseconds} ms, blocks {made.Length}");
        float mid = 0.5f * w.Config.Size * w.Config.CellMeters, g = detail.Sample(mid, mid - 70f);
        var poses = new[]
        {
            ("wide", Look(mid - 50f, g + 45f, mid - 150f, mid, g + 0.45f * highM, mid), 230f),
            ("side", Look(mid - 105f, g + 25f, mid - 60f, mid - 10f, g + 0.4f * highM, mid + 5f), 160f),
        };
        foreach (var (what, blocks) in new[] { ("before", old), ("after", made) })
        {
            ground.Edits = rest.Concat(blocks).ToArray();
            var falls = Measure(w, detail, blocks, what, say);
            foreach (var (name, pose, radius) in poses)
                View(w, pose, Path.Combine(dir, $"{name}-{what}.png"), step, step, relief, true, radius, 60f, 60f, _ => { });
            for (int k = 0; k < Math.Min(3, falls.Count); k++)
            {
                var f = falls[k];
                float x = 0.5f * (f.X0 + f.X1), y = 0.5f * (f.Y0 + f.Y1), z = 0.5f * (f.Z0 + f.Z1), off = Math.Max(26f, 1.3f * Math.Max(f.Y1 - f.Y0, Math.Max(f.X1 - f.X0, f.Z1 - f.Z0)));
                float gx = detail.Sample(x + 12, z) - detail.Sample(x - 12, z), gz = detail.Sample(x, z + 12) - detail.Sample(x, z - 12), gl = Math.Max(1e-3f, (float)Math.Sqrt(gx * gx + gz * gz)), hx = -gx / gl, hz = -gz / gl;
                float cx = x + off * (hx - 0.45f * hz), cz = z + off * (hz + 0.45f * hx);
                View(w, Look(cx, Math.Max(y + 0.1f * off, detail.Sample(cx, cz) + 9f), cz, x, y, z), Path.Combine(dir, $"fall{k}-{what}.png"), step, step, relief, true, 2.2f * off, 60f, 60f, _ => { });
            }
        }
    }

    sealed class Fall
    {
        public readonly List<FeatureEdit> Cuts = new();
        public float X0 = 1e9f, Y0 = 1e9f, Z0 = 1e9f, X1 = -1e9f, Y1 = -1e9f, Z1 = -1e9f, Volume;
    }

    static bool In(in FeatureEdit e, float x, float y, float z) => x > e.Ax && x < e.Bx && y > e.Ay && y < e.By && z > e.Az && z < e.Bz && e.BlockSdf(x, y, z) < 0f;

    static List<Fall> Measure(GeneratedWorld w, TerrainDetail d, FeatureEdit[] blocks, string what, Action<string> say)
    {
        var cuts = blocks.Where(e => e.Kind == FeatureEdit.Carve).ToList();
        var normals = cuts.Select(e => Enumerable.Range(0, e.BlockPlanes).Select(k => { FeatureEdit.OctNormal(e.BlockCode(k), out float x, out float y, out float z); return (x, y, z); }).ToArray()).ToList();
        float par = (float)Math.Cos(5 * Math.PI / 180);
        int parallel = normals.Count(n => n.Any(p => n.Any(q => p.x * q.x + p.y * q.y + p.z * q.z < -par)));
        var falls = new List<Fall>();
        var of = Enumerable.Repeat(-1, cuts.Count).ToArray();
        for (int i = 0; i < cuts.Count; i++)
        {
            if (of[i] >= 0) continue;
            var f = new Fall();
            var open = new Stack<int>();
            of[i] = falls.Count;
            open.Push(i);
            while (open.Count > 0)
            {
                var e = cuts[open.Pop()];
                f.Cuts.Add(e);
                f.X0 = Math.Min(f.X0, e.Ax); f.Y0 = Math.Min(f.Y0, e.Ay); f.Z0 = Math.Min(f.Z0, e.Az);
                f.X1 = Math.Max(f.X1, e.Bx); f.Y1 = Math.Max(f.Y1, e.By); f.Z1 = Math.Max(f.Z1, e.Bz);
                for (int j = 0; j < cuts.Count; j++)
                    if (of[j] < 0 && Touch(e, cuts[j])) { of[j] = falls.Count; open.Push(j); }
            }
            falls.Add(f);
        }
        bool Air(float x, float y, float z) => y >= d.Sample(x, z) || cuts.Any(e => In(e, x, y, z));
        var mass = RockMass.Of(w);
        int CellOf(float x, float z) => (int)(z / w.Config.CellMeters) * w.Config.Size + (int)(x / w.Config.CellMeters);
        bool Soft(float x, float y, float z) => mass.Hardness(CellOf(x, z), y - 1f) < 0.85f * mass.Hardness(CellOf(x, z), y + 8f);
        int why = 0;
        foreach (var f in falls)
        {
            const float s = 0.5f;
            float low = 1e9f, lx = 0, lz = 0, high = -1e9f, hx = 0, hz = 0;
            for (float z = f.Z0; z <= f.Z1; z += s)
                for (float x = f.X0; x <= f.X1; x += s)
                {
                    float top = Math.Min(d.Sample(x, z), f.Y1);
                    for (float y = f.Y0; y <= top; y += s)
                    {
                        if (!f.Cuts.Any(e => In(e, x, y, z))) continue;
                        f.Volume += s * s * s;
                        if (y < low) { low = y; lx = x; lz = z; }
                        if (y > high) { high = y; hx = x; hz = z; }
                    }
                }
            if (f.Volume <= 0f) continue;
            float gx = (d.Sample(hx + 4, hz) - d.Sample(hx - 4, hz)) / 8, gz = (d.Sample(hx, hz + 4) - d.Sample(hx, hz - 4)) / 8, gl = Math.Max(1e-3f, (float)Math.Sqrt(gx * gx + gz * gz));
            float tx = -gz / gl, tz = gx / gl;
            bool lip = d.Sample(hx + 5 * gx / gl, hz + 5 * gz / gl) - high < 5f;
            bool corner = 0.5f * (d.Sample(hx + 8 * tx, hz + 8 * tz) + d.Sample(hx - 8 * tx, hz - 8 * tz)) - d.Sample(hx, hz) < -4f;
            if (lip || corner || Air(lx, low - 1f, lz) || Soft(lx, low, lz)) why++;
        }
        var turn = new List<float>();
        for (int i = 0; i < cuts.Count; i++)
        {
            int near = -1;
            float best = 1e9f;
            for (int j = 0; j < cuts.Count; j++)
            {
                if (of[i] == of[j]) continue;
                float dx = cuts[i].Ax + cuts[i].Bx - cuts[j].Ax - cuts[j].Bx, dy = cuts[i].Ay + cuts[i].By - cuts[j].Ay - cuts[j].By, dz = cuts[i].Az + cuts[i].Bz - cuts[j].Az - cuts[j].Bz, q = dx * dx + dy * dy + dz * dz;
                if (q < best) { best = q; near = j; }
            }
            if (near < 0) continue;
            foreach (var p in normals[i].Where(p => Math.Abs(p.y) < 0.6f)) turn.Add((float)(Math.Acos(Math.Clamp(normals[near].Max(q => p.x * q.x + p.y * q.y + p.z * q.z), -1f, 1f)) * 180 / Math.PI));
        }
        turn.Sort();
        falls = falls.Where(f => f.Volume > 0f).OrderBy(f => f.X0 + f.X1).ToList();
        var gaps = falls.Zip(falls.Skip(1), (a, b) => 0.5f * (b.X0 + b.X1 - a.X0 - a.X1)).ToArray();
        float mean = gaps.DefaultIfEmpty(0).Average(), dev = (float)Math.Sqrt(gaps.Select(v => (v - mean) * (v - mean)).DefaultIfEmpty(0).Average());
        var volume = falls.Select(f => f.Volume).OrderBy(x => x).ToList();
        float At(List<float> a, double q) => a.Count == 0 ? 0f : a[Math.Min(a.Count - 1, (int)(q * a.Count))];
        say(FormattableString.Invariant($"{what}: {cuts.Count} scars in {falls.Count} falls, {blocks.Length - cuts.Count} rocks, removed {volume.Sum():F0} m3; near-parallel opposite faces {100f * parallel / Math.Max(1, cuts.Count):F0}%; side angle to nearest neighbour p50 {At(turn, 0.5):F1} deg; gap spread {dev / Math.Max(1e-3f, mean):F2} of mean {mean:F1} m; volume p10/p50/p90/max {At(volume, 0.1):F1}/{At(volume, 0.5):F1}/{At(volume, 0.9):F1}/{At(volume, 1):F1} m3; explained {why}/{falls.Count}"));
        return falls.OrderByDescending(f => f.Volume).ToList();
    }

    static bool Touch(in FeatureEdit a, in FeatureEdit b)
    {
        float x0 = Math.Max(a.Ax, b.Ax), x1 = Math.Min(a.Bx, b.Bx), y0 = Math.Max(a.Ay, b.Ay), y1 = Math.Min(a.By, b.By), z0 = Math.Max(a.Az, b.Az), z1 = Math.Min(a.Bz, b.Bz);
        if (x0 > x1 || y0 > y1 || z0 > z1) return false;
        const int n = 6;
        for (int i = 0; i <= n; i++)
            for (int j = 0; j <= n; j++)
                for (int k = 0; k <= n; k++)
                {
                    float x = x0 + (x1 - x0) * i / n, y = y0 + (y1 - y0) * j / n, z = z0 + (z1 - z0) * k / n;
                    if (a.BlockSdf(x, y, z) < 0.35f && b.BlockSdf(x, y, z) < 0.35f) return true;
                }
        return false;
    }
}
