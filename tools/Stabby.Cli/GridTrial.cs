using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Stabby.World;

static class GridTrial
{
    public static int Run(Dictionary<string, string> opts, GeneratedWorld w)
    {
        var c = w.Config;
        int cells = c.Size * c.Size;
        if (opts.TryGetValue("heights", out var path))
        {
            var h = new float[cells];
            var sea = new byte[cells];
            for (int i = 0; i < cells; i++) { h[i] = w.HeightOf(i); sea[i] = w.Sea[i] ? (byte)1 : (byte)0; }
            Write(path + ".f32", h);
            File.WriteAllBytes(path + ".sea", sea);
            Console.WriteLine($"{c.Size} cells of {c.CellMeters} m to {path}");
        }
        if (opts.TryGetValue("patch", out var patches))
        {
            var detail = new TerrainDetail(w);
            foreach (var patch in patches.Split(';'))
            {
                var p = patch.Split(',');
                float F(int i) => float.Parse(p[i], CultureInfo.InvariantCulture);
                float x0 = F(1), z0 = F(2), a = F(3) * MathF.PI / 180f, along = F(4), across = F(5), step = F(6);
                float tx = MathF.Cos(a), tz = MathF.Sin(a);
                int na = (int)(along / step) + 1, nc = (int)(across / step) + 1;
                var smooth = new float[na * nc];
                var sample = new float[na * nc];
                Parallel.For(0, nc, j =>
                {
                    for (int i = 0; i < na; i++)
                    {
                        float s = i * step - along / 2f, t = j * step - across / 2f, x = x0 + s * tx - t * tz, z = z0 + s * tz + t * tx;
                        smooth[j * na + i] = detail.Smooth(x, z);
                        sample[j * na + i] = detail.Sample(x, z);
                    }
                });
                Write(opts["out"] + p[0] + "-smooth.f32", smooth);
                Write(opts["out"] + p[0] + "-sample.f32", sample);
                Console.WriteLine($"patch {p[0]} {na} x {nc}");
            }
        }
        if (opts.TryGetValue("features", out var tsv)) Features(w, tsv);
        return 0;
    }

    static readonly string[] Shapes = { "overhang", "arch", "cave", "cave room", "boulder", "tor", "hoodoo", "spring", "lip", "bridge", "speleothem", "crystal cell", "sink", "13", "shaft", "vault", "mine", "butte", "cenote", "sea stack", "slot canyon", "cliff", "pad", "trail", "slabs", "fall" };

    static readonly string[] RoadKinds = { "dirt", "ford", "lane", "tunnel", "bridge" };

    static void Features(GeneratedWorld w, string path)
    {
        var ground = w.Bake.Ground;
        var rows = new List<string>();
        void Row(string group, string name, double n) => rows.Add(string.Create(CultureInfo.InvariantCulture, $"{group}\t{name}\t{n:0.##}"));
        foreach (var g in ground.Edits.GroupBy(e => e.Shape).OrderBy(g => g.Key))
        {
            var e = g.ToArray();
            string name = g.Key < Shapes.Length ? Shapes[g.Key] : g.Key.ToString(CultureInfo.InvariantCulture);
            Row("pieces", name, e.Length);
            Row("groups", name, Groups(e, 15f));
        }
        foreach (var g in ground.Caves.GroupBy(g => g.Class).OrderBy(g => g.Key))
        {
            Row("caves", g.Key, g.Count());
            Row("cave entrances", g.Key, g.Sum(c => c.Nodes.Count(n => n.Entrance)));
            Row("cave passages", g.Key, g.Sum(c => c.Edges.Count));
        }
        Row("caves", "all", ground.Caves.Length);
        Row("caves", "with a hall", ground.Caves.Count(c => c.Nodes.Any(n => n.Hall)));
        Row("caves", "crystal", ground.Caves.Count(c => c.Crystal));
        Row("caves", "ice", ground.Caves.Count(c => c.Ice));
        Row("caves", "obsidian", ground.Caves.Count(c => c.Obsidian));
        Row("caves", "brooks", ground.Brooks.Length);
        foreach (var g in ground.NpcSites.GroupBy(s => s.Kind).OrderBy(g => g.Key)) Row("npc sites", g.Key.ToString(CultureInfo.InvariantCulture), g.Count());
        foreach (var g in ground.Roads.GroupBy(r => r.Kind).OrderBy(g => g.Key))
            Row("road km", RoadKinds[g.Key], g.Sum(r => Math.Sqrt((r.X1 - r.X0) * (r.X1 - r.X0) + (r.Z1 - r.Z0) * (r.Z1 - r.Z0))) / 1000.0);
        Row("world", "volcanoes", w.Cones?.Count ?? 0);
        Row("world", "mesas", w.MesaShapes?.Count ?? 0);
        Row("world", "moraines", w.MoraineShapes?.Count ?? 0);
        Row("world", "rock bodies", w.RockBodies?.Count ?? 0);
        Row("world", "rock falls", w.Falls?.Length ?? 0);
        Row("world", "undercut hectares", (w.UndercutCells?.Length ?? 0) * (double)w.Config.CellMeters * w.Config.CellMeters / 1e4);
        Row("world", "lakes", w.Water.Lakes.Count);
        Row("world", "rivers", w.Water.Rivers.Count);
        Row("world", "waterfalls", w.Water.Rivers.Sum(r => r.Falls.Count));
        Row("world", "hot spring fields", ground.Field?.HotX.Length ?? 0);
        Row("world", "towns", ground.Field?.Towns.Length ?? 0);
        string Id(int def) => w.Objects.Objects[def].Id;
        foreach (var g in ground.Discoveries.GroupBy(o => Id(o.Def)).OrderBy(g => g.Key)) Row("discoveries", g.Key, g.Count());
        var field = new ObjectField(w, new TerrainDetail(w), ground.Edits, w.Objects, ground.Discoveries).Adopt(ground.Field);
        foreach (var t in field.TownPlans()) Row("town members", string.Create(CultureInfo.InvariantCulture, $"{TownPlan.Resources[t.Resource]} tier {t.Tier} at {t.X:0} {t.Z:0} radius {t.Radius:0}"), t.Members.Count);
        int across = (int)MathF.Round(w.Config.Size * w.Config.CellMeters / field.ChunkMeters);
        var counts = new int[w.Objects.Objects.Count];
        Parallel.For(0, across * across, c =>
        {
            foreach (var o in field.Chunk(c % across, c / across)) System.Threading.Interlocked.Increment(ref counts[o.Def]);
        });
        for (int d = 0; d < counts.Length; d++) if (counts[d] > 0) Row("placed", Id(d), counts[d]);
        Row("check", "chunks computed instead of read", field.ChunkComputes);
        File.WriteAllText(path, string.Join("\n", rows) + "\n");
        Console.WriteLine($"{rows.Count} rows to {path}");
    }

    static int Groups(FeatureEdit[] e, float reach)
    {
        var root = Enumerable.Range(0, e.Length).ToArray();
        int Find(int i) { while (root[i] != i) i = root[i] = root[root[i]]; return i; }
        var cells = new Dictionary<(int, int), List<(int Edit, float X, float Z)>>();
        for (int i = 0; i < e.Length; i++)
            foreach (var (x, z) in new[] { (e[i].Ax, e[i].Az), (e[i].Bx, e[i].Bz) })
            {
                int cx = (int)MathF.Floor(x / reach), cz = (int)MathF.Floor(z / reach);
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (cells.TryGetValue((cx + dx, cz + dz), out var near))
                            foreach (var n in near)
                                if ((n.X - x) * (n.X - x) + (n.Z - z) * (n.Z - z) <= reach * reach) root[Find(n.Edit)] = Find(i);
                if (!cells.TryGetValue((cx, cz), out var own)) cells[(cx, cz)] = own = new List<(int, float, float)>();
                own.Add((i, x, z));
            }
        return Enumerable.Range(0, e.Length).Count(i => Find(i) == i);
    }

    static void Write(string path, float[] v)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path, MemoryMarshal.AsBytes(v.AsSpan()).ToArray());
    }
}
