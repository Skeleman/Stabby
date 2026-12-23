using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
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

    static MaterialLibrary Trial(string root, string rock, string? sets, float sheetM, out string shown)
    {
        string path = Path.Combine(root, "geology.json"), looks = Path.Combine(root, "materials.json");
        var all = JsonNode.Parse(File.ReadAllText(path))!;
        var f = all["formations"]!.AsArray().First(x => (string?)x!["id"] == rock)!;
        if (f["members"]!.AsArray().Count == 0) f["members"]!.AsArray().Add(new JsonObject { ["stratum"] = "grey-limestone", ["thicknessM"] = 1000, ["strength"] = 0.9 });
        if (sets != null)
        {
            var list = new JsonArray();
            foreach (var s in sets.Split(','))
            {
                var v = s.Split('/').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                list.Add(new JsonObject { ["spacingM"] = v[0], ["strikeDeg"] = v[1], ["dipDeg"] = v[2], ["spread"] = v[3] });
            }
            f["fractures"] = list;
        }
        var column = all["columns"]![0]!;
        column["baseM"] = -200;
        column["formations"] = new JsonArray(column["formations"]!.AsArray().Select(x => (string)x!).Where(x => x != rock).Prepend(rock).Select(x => (JsonNode)x).ToArray());
        var g = ContentLoader.ParseGeology(all.ToJsonString(), path);
        g.Find(rock).SheetM = sheetM;
        shown = string.Join(" ", g.Find(rock).Fractures.Select(x => FormattableString.Invariant($"{x.SpacingM}/{x.StrikeDeg}/{x.DipDeg}/{x.Spread}")));
        return ContentLoader.ParseMaterials(File.ReadAllText(looks), looks, g);
    }

    static MaterialLibrary Oblique(string root)
    {
        string path = Path.Combine(root, "geology.json"), looks = Path.Combine(root, "materials.json");
        var all = JsonNode.Parse(File.ReadAllText(path))!;
        foreach (var f in all["formations"]!.AsArray())
        {
            bool bedded = ((int?)f!["cycles"] ?? 0) > 0;
            var turned = bedded ? new[] { (0, 68), (60, 64) } : new[] { (10, 62), (75, 56), (130, 36) };
            for (int k = 0; k < turned.Length; k++) (f["fractures"]![k]!["strikeDeg"], f["fractures"]![k]!["dipDeg"]) = (turned[k].Item1, turned[k].Item2);
        }
        var g = ContentLoader.ParseGeology(all.ToJsonString(), path);
        foreach (var f in g.Formations) if (f.Cycles == 0) f.SheetM = 3f;
        return ContentLoader.ParseMaterials(File.ReadAllText(looks), looks, g);
    }

    public static void FallCost(byte[] map, IReadOnlyList<BiomeDef> biomes, string root, Action<string> say)
    {
        var w = WorldFile.Read(map, biomes, Oblique(root));
        var detail = new TerrainDetail(w);
        var ground = w.Bake.Ground;
        var was = ground.Edits;
        var rest = was.Where(e => e.Shape != FeatureEdit.Block).ToList();
        long full = WorldFile.Write(w, 0, WorldBake.NotRaised, ground).LongLength;
        ground.Edits = rest.ToArray();
        long bare = WorldFile.Write(w, 0, WorldBake.NotRaised, ground).LongLength;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        RockSlabs.Place(w, detail, RockMass.Of(w), new List<FeatureEdit>(rest));
        say($"old stage {clock.ElapsedMilliseconds} ms");
        var falls = RockSlabs.FallsOf(w, detail, rest, say);
        ground.Edits = rest.Concat(falls.SelectMany(g => g)).ToArray();
        long now = WorldFile.Write(w, 0, WorldBake.NotRaised, ground).LongLength;
        say($"blocks {was.Length - rest.Count} | {falls.Sum(g => g.Count)}, bytes on disk {full - bare} | {now - bare}");
    }

    public static void Falls(IReadOnlyList<BiomeDef> biomes, string root, ObjectLibrary objects, CaveLibrary caves, string dir, string rock, string? sets, float sheetM, float baseM, float highM, ulong seed, float step, bool relief, bool draw, Action<string> say)
    {
        Directory.CreateDirectory(dir);
        foreach (string what in new[] { "before", "after" })
        {
            bool now = what == "after";
            var materials = Trial(root, rock, now ? sets : null, now ? sheetM : 0f, out string shown);
            say($"{what}: {rock} sets {shown}{(now ? $" sheet {sheetM}" : "")}");
            var w = FallWorld(biomes, materials, objects, caves, baseM, highM, seed);
            var ground = GroundBake.Run(w, default, false, out var detail);
            w.Bake = new WorldBake { Ground = ground };
            var blocks = ground.Edits.Where(e => e.Shape == FeatureEdit.Block).ToArray();
            var rest = ground.Edits.Where(e => e.Shape != FeatureEdit.Block).ToList();
            if (now) blocks = RockSlabs.FallsOf(w, detail, rest, say).SelectMany(g => g).ToArray();
            ground.Edits = rest.Concat(blocks).ToArray();
            var falls = Measure(w, detail, blocks, what, say);
            if (!draw) continue;
            float mid = 0.5f * w.Config.Size * w.Config.CellMeters, g = detail.Sample(mid, mid - 70f);
            View(w, Look(mid - 50f, g + 45f, mid - 150f, mid, g + 0.45f * highM, mid), Path.Combine(dir, $"wide-{what}.png"), step, step, relief, true, 230f, 60f, 60f, _ => { });
            View(w, Look(mid - 105f, g + 25f, mid - 60f, mid - 10f, g + 0.4f * highM, mid + 5f), Path.Combine(dir, $"side-{what}.png"), step, step, relief, true, 160f, 60f, 60f, _ => { });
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

    static void Outline(TerrainDetail d, List<FeatureEdit> cuts, out float square, out float right, out int corners)
    {
        double length = 0, level = 0;
        int near90 = 0;
        corners = 0;
        const double lean = 15 * Math.PI / 180;
        for (int c = 0; c < cuts.Count; c++)
        {
            var e = cuts[c];
            float cx = 0.5f * (e.Ax + e.Bx), cz = 0.5f * (e.Az + e.Bz), half = 0.5f * Math.Max(4f, Math.Max(e.Bx - e.Ax, e.Bz - e.Az)), best = float.MaxValue, px = cx, pz = cz;
            for (int i = -8; i <= 8; i++)
                for (int j = -8; j <= 8; j++)
                {
                    float x = cx + i * half / 8, z = cz + j * half / 8, off = Math.Abs(d.Sample(x, z) - 0.5f * (e.Ay + e.By)) + 0.2f * (Math.Abs(x - cx) + Math.Abs(z - cz));
                    if (off < best) { best = off; px = x; pz = z; }
                }
            double gx = (d.Sample(px + half, pz) - d.Sample(px - half, pz)) / (2 * half), gz = (d.Sample(px, pz + half) - d.Sample(px, pz - half)) / (2 * half), gl = Math.Sqrt(gx * gx + gz * gz);
            if (gl < 0.5) continue;
            double l = Math.Sqrt(1 + gl * gl), ox = -gx / l, oy = 1 / l, oz = -gz / l, tx = -gz / gl, tz = gx / gl, ux = -tz * oy, uy = tz * ox - tx * oz, uz = tx * oy;
            var planes = new List<(double x, double y, double z, double o)>();
            for (int k = 0; k < e.BlockPlanes; k++)
            {
                FeatureEdit.OctNormal(e.BlockCode(k), out float x, out float y, out float z);
                planes.Add((x, y, z, 0));
            }
            float py = d.Sample(px, pz);
            for (int k = 0; k < planes.Count; k++) planes[k] = (planes[k].x, planes[k].y, planes[k].z, e.BlockOffset(k) - planes[k].x * (px - e.P) - planes[k].y * (py - e.T) - planes[k].z * (pz - e.D));
            planes.Add((ox, oy, oz, 0));
            for (int f = 0; f < planes.Count - 1; f++)
            {
                var sides = new List<(double ax, double ay, double bx, double by, double x0, double y0, double z0, double x1, double y1, double z1)>();
                for (int g = 0; g < planes.Count; g++)
                {
                    if (g == f || !Edge(planes, f, g, out var a, out var b)) continue;
                    sides.Add((a.x * tx + a.z * tz, a.x * ux + a.y * uy + a.z * uz, b.x * tx + b.z * tz, b.x * ux + b.y * uy + b.z * uz, a.x, a.y, a.z, b.x, b.y, b.z));
                    if (g < f) continue;
                    for (int t = 0; t < 8; t++)
                    {
                        double q = (t + 0.5) / 8, x = px + a.x + q * (b.x - a.x), y = py + a.y + q * (b.y - a.y), z = pz + a.z + q * (b.z - a.z);
                        if (y > d.Sample((float)x, (float)z) + 1.5f || Inside(cuts, c, (float)x, (float)y, (float)z)) continue;
                        var s = sides[^1];
                        double part = Math.Sqrt((s.bx - s.ax) * (s.bx - s.ax) + (s.by - s.ay) * (s.by - s.ay)) / 8, turn = Math.Atan2(Math.Abs(s.by - s.ay), Math.Abs(s.bx - s.ax));
                        length += part;
                        if (turn < lean || turn > Math.PI / 2 - lean) level += part;
                    }
                }
                for (int i = 0; i < sides.Count; i++)
                    for (int j = i + 1; j < sides.Count; j++)
                    {
                        var (a, b) = (sides[i], sides[j]);
                        if (!Meet(a, b, out double vx, out double vy, out double vz, out double angle)) continue;
                        if (py + vy > d.Sample((float)(px + vx), (float)(pz + vz)) + 1.5f || Inside(cuts, c, (float)(px + vx), (float)(py + vy), (float)(pz + vz))) continue;
                        corners++;
                        if (Math.Abs(angle - Math.PI / 2) < lean) near90++;
                    }
            }
        }
        square = (float)(100 * level / Math.Max(1e-6, length));
        right = 100f * near90 / Math.Max(1, corners);
    }

    static bool Inside(List<FeatureEdit> cuts, int own, float x, float y, float z)
    {
        for (int k = 0; k < cuts.Count; k++)
        {
            var e = cuts[k];
            if (k != own && x > e.Ax && x < e.Bx && y > e.Ay && y < e.By && z > e.Az && z < e.Bz && e.BlockSdf(x, y, z) < -0.2f) return true;
        }
        return false;
    }

    static bool Meet(in (double ax, double ay, double bx, double by, double x0, double y0, double z0, double x1, double y1, double z1) a, in (double ax, double ay, double bx, double by, double x0, double y0, double z0, double x1, double y1, double z1) b, out double x, out double y, out double z, out double angle)
    {
        x = y = z = angle = 0;
        for (int i = 0; i < 2; i++)
            for (int j = 0; j < 2; j++)
            {
                double px = i == 0 ? a.x0 : a.x1, py = i == 0 ? a.y0 : a.y1, pz = i == 0 ? a.z0 : a.z1, qx = j == 0 ? b.x0 : b.x1, qy = j == 0 ? b.y0 : b.y1, qz = j == 0 ? b.z0 : b.z1;
                if (Math.Abs(px - qx) + Math.Abs(py - qy) + Math.Abs(pz - qz) > 0.02) continue;
                double ux = (a.bx - a.ax) * (i == 0 ? 1 : -1), uy = (a.by - a.ay) * (i == 0 ? 1 : -1), vx = (b.bx - b.ax) * (j == 0 ? 1 : -1), vy = (b.by - b.ay) * (j == 0 ? 1 : -1), l = Math.Sqrt((ux * ux + uy * uy) * (vx * vx + vy * vy));
                if (l < 1e-6) return false;
                (x, y, z, angle) = (px, py, pz, Math.Acos(Math.Clamp((ux * vx + uy * vy) / l, -1, 1)));
                return true;
            }
        return false;
    }

    static bool Edge(List<(double x, double y, double z, double o)> p, int f, int g, out (double x, double y, double z) a, out (double x, double y, double z) b)
    {
        a = b = default;
        var (m, n) = (p[f], p[g]);
        double dx = m.y * n.z - m.z * n.y, dy = m.z * n.x - m.x * n.z, dz = m.x * n.y - m.y * n.x, dd = dx * dx + dy * dy + dz * dz;
        if (dd < 1e-6) return false;
        double x = (m.o * (n.y * dz - n.z * dy) + n.o * (dy * m.z - dz * m.y)) / dd, y = (m.o * (n.z * dx - n.x * dz) + n.o * (dz * m.x - dx * m.z)) / dd, z = (m.o * (n.x * dy - n.y * dx) + n.o * (dx * m.y - dy * m.x)) / dd, lo = -1e4, hi = 1e4;
        for (int k = 0; k < p.Count; k++)
        {
            if (k == f || k == g) continue;
            double s = p[k].x * dx + p[k].y * dy + p[k].z * dz, r = p[k].o - p[k].x * x - p[k].y * y - p[k].z * z;
            if (Math.Abs(s) < 1e-9) { if (r < 0) return false; continue; }
            if (s > 0) hi = Math.Min(hi, r / s); else lo = Math.Max(lo, r / s);
        }
        if ((hi - lo) * Math.Sqrt(dd) < 0.3 || hi >= 1e4 || lo <= -1e4) return false;
        a = (x + lo * dx, y + lo * dy, z + lo * dz);
        b = (x + hi * dx, y + hi * dy, z + hi * dz);
        return true;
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
        int CellOf(float x, float z) => (int)Math.Round(z / w.Config.CellMeters) * w.Config.Size + (int)Math.Round(x / w.Config.CellMeters);
        bool Damp(float x, float y, float z) { int c = CellOf(x, z); return w.Water.WaterSurface[c] > w.Height[c] && Math.Abs(y - w.Water.WaterSurface[c]) < 6f; }
        bool Soft(float x, float y, float z) => new[] { -1f, 0f, 1f, 2f }.Any(u => Weak(x, y + u, z));
        bool Weak(float x, float y, float z) => mass.Bulk(CellOf(x, z), y - 1f) < 0.85f * mass.Bulk(CellOf(x, z), y + 8f);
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
            if (lip || corner || Air(lx, low - 1f, lz) || Soft(lx, low, lz) || Damp(lx, low, lz)) why++;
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
        var bases = blocks.Where(e => e.Kind != FeatureEdit.Carve).ToList();
        float lowest = bases.Select(e => e.Ay).DefaultIfEmpty(0f).Min();
        var perched = bases.Where(e => e.Ay > lowest + 30f).ToList();
        say(FormattableString.Invariant($"{what}: {perched.Count} rocks over 30 m above the lowest{string.Concat(perched.Take(4).Select(e => FormattableString.Invariant($" ({e.Ax:F0},{e.Ay:F0},{e.Az:F0})")))}"));
        Outline(d, cuts, out float square, out float right, out int corners);
        var rocks = blocks.Where(e => e.Kind != FeatureEdit.Carve).Select(e => (float)Math.Pow((double)(e.Bx - e.Ax) * (e.By - e.Ay) * (e.Bz - e.Az), 1 / 3.0)).OrderBy(x => x).ToList();
        say(FormattableString.Invariant($"{what}: {cuts.Count} scars in {falls.Count} falls, {blocks.Length - cuts.Count} rocks, removed {volume.Sum():F0} m3; near-parallel opposite faces {100f * parallel / Math.Max(1, cuts.Count):F0}%; side angle to nearest neighbour p50 {At(turn, 0.5):F1} deg; gap spread {dev / Math.Max(1e-3f, mean):F2} of mean {mean:F1} m; volume p10/p50/p90/max {At(volume, 0.1):F1}/{At(volume, 0.5):F1}/{At(volume, 0.9):F1}/{At(volume, 1):F1} m3; explained {why}/{falls.Count}; edge level or upright {square:F0}%, right-angle corners {right:F0}% of {corners}; rock size p10/p50/p90 {At(rocks, 0.1):F1}/{At(rocks, 0.5):F1}/{At(rocks, 0.9):F1} m"));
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
