using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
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
        if (opts.TryGetValue("fingerprint", out var prints)) Fingerprint(w, prints);
        return 0;
    }

    static readonly float[] Across = { 1.5f, 4f, 9f, 20f, 45f };
    static readonly float[] Shoreward = { 4f, 12f };
    const float LatticeM = 90f, LatticeAt = 37.3f;
    static readonly float[] ViewScales = { 0.5f, 1f, 2f };

    static void Fingerprint(GeneratedWorld w, string path)
    {
        var c = w.Config;
        var g = w.Bake.Ground;
        var d = g.Detail;
        int n = c.Size;
        float cm = c.CellMeters, span = n * cm;
        var detail = new TerrainDetail(w, d);
        var lines = new List<string>();
        void Line(string name, ulong h) => lines.Add($"{name} {h:x16}");
        Line("stored-fields", w.OutputFingerprint());
        Line("chunk-sums", Sum(w.Bake.Sums));
        var rivers = NearField.Lines(w);
        Line("river-lines", Sum(rivers));
        Line("river-pieces", Sum(d.Pieces));
        Line("river-tints", Sum(d.LakePieces, d.Spans, d.Tints));
        Line("piece-index", Sum(d.PieceBins, d.PieceLocal, d.PieceEnds, d.Items));
        Line("detail-strength", Sum(d.Amp));
        Line("detail-fields", Sum(d.Offsets, d.Hard, d.Bare, d.RockBlocks, d.Wall, d.DuneTiles, d.Dunes, d.DuneSpecs, d.Relief));

        var lattice = new List<(float X, float Z)>();
        for (float z = LatticeAt; z < span; z += LatticeM)
            for (float x = LatticeAt; x < span; x += LatticeM) lattice.Add((x, z));
        var along = new List<(float X, float Z)>();
        foreach (var r in w.Water.Rivers)
            for (int k = 0; k < r.Cells.Count; k++) Cross(along, r.X[k] * cm, r.Y[k] * cm, Across, span);
        var shores = new List<(float X, float Z)>();
        var lakes = new List<(float X, float Z)>();
        for (int y = 1; y + 1 < n; y++)
            for (int x = 1; x + 1 < n; x++)
            {
                int i = y * n + x;
                if (w.Sea[i]) continue;
                if (w.Sea[i - 1] || w.Sea[i + 1] || w.Sea[i - n] || w.Sea[i + n]) Cross(shores, x * cm, y * cm, Shoreward, span);
                int lake = w.Water.Lake(i);
                if (lake >= 0 && (w.Water.Lake(i - 1) != lake || w.Water.Lake(i + 1) != lake || w.Water.Lake(i - n) != lake || w.Water.Lake(i + n) != lake)) Cross(lakes, x * cm, y * cm, Shoreward, span);
            }
        Line("sample-lattice", Sampled(lattice, detail.Sample));
        Line("sample-rivers", Sampled(along, detail.Sample));
        Line("sample-shores", Sampled(shores, detail.Sample));
        Line("sample-lakes", Sampled(lakes, detail.Sample));
        Line("smooth-lattice", Sampled(lattice, detail.Smooth));
        Line("smooth-rivers", Sampled(along, detail.Smooth));

        var field = new ObjectField(w, detail, g.Edits, w.Objects, g.Discoveries).Adopt(g.Field);
        var water = new WaterQuery(w, detail, rivers, g.Brooks, field.LiquidPools());
        ulong Wet(List<(float X, float Z)> at)
        {
            var v = new WaterSample[at.Count];
            Parallel.For(0, at.Count, i => v[i] = water.Sample(at[i].X, at[i].Z, 0f));
            return Sum(v);
        }
        Line("water-rivers", Wet(along));
        Line("water-lakes", Wet(lakes));
        Line("water-lattice", Wet(lattice));

        Line("edits", Sum(g.Edits));
        foreach (var s in g.Edits.GroupBy(e => e.Shape).OrderBy(s => s.Key))
            Line("edits." + (s.Key < Shapes.Length ? Shapes[s.Key].Replace(' ', '-') : s.Key.ToString(CultureInfo.InvariantCulture)), Sum(s.ToArray()));
        Line("roads", Sum(g.Roads));
        foreach (var s in g.Roads.GroupBy(r => r.Kind).OrderBy(s => s.Key)) Line("roads." + RoadKinds[s.Key], Sum(s.ToArray()));
        Line("caves", Sum(g.Caves));
        Line("brooks", Sum(g.Brooks));
        Line("npc-sites", Sum(g.NpcSites));
        Line("discoveries", Sum(g.Discoveries));
        Line("shore-cells", Sum(g.Shore.Start, g.Shore.Local, g.Shore.Value));
        var f = g.Field;
        Line("field-pools", Sum(f.BogPools, f.QuicksandPools, f.OasisPools, f.HotX, f.HotZ, f.HotR));
        Line("field-roads", Sum(f.Roads));
        Line("field-sites", Sum(f.Sites, f.SiteChunks));
        Line("field-tolls", Sum(f.Tolls, f.Barriers));
        Line("field-towns", Sum(f.Plans, f.Towns));
        Line("placed-pack", Sum(f.PlacedPack, f.PlacedAt, f.PlacedRaw, f.PlacedSum, f.PlacedFine));

        int across = (int)MathF.Round(span / field.ChunkMeters);
        var coarse = new ulong[across * across];
        var fine = new ulong[across * across];
        var counts = new long[2];
        Parallel.For(0, across * across, k =>
        {
            var some = field.Chunk(k % across, k / across);
            var all = field.ChunkWithFine(k % across, k / across);
            coarse[k] = Sum(some);
            fine[k] = Sum(all);
            System.Threading.Interlocked.Add(ref counts[0], some.Length);
            System.Threading.Interlocked.Add(ref counts[1], all.Length);
        });
        Line("objects", Sum(coarse));
        Line("objects-with-fine", Sum(fine));
        var tiles = new List<float>();
        float least = field.SpawnTileLeast;
        for (int k = 0; k < field.Classes.Count; k++)
            foreach (float scale in ViewScales)
                tiles.Add(field.SpawnTile(field.Classes.Def[k], field.Classes.Reach[k] * scale, least));
        Line("spawn-tiles", Sum(tiles.ToArray()));

        var bake = g.Write();
        string[] sections = { "amp", "fields", "rivers", "placed", "placed-index", "view", "view-canopy", "view-water", "view-field", "rest" };
        for (int s = 0; s < GroundBake.Sections; s++) Line("bake." + sections[s], s == GroundBake.Stored ? Sum(f.PlacedPack) : sections[s] == "view" ? Sum(g.View.Nodes, g.View.CanopyTable, g.View.PlumeTable, g.View.WaterTable, g.View.Plume) : BitConverter.ToUInt64(bake, 16 + s * 16 + 8));

        File.WriteAllText(path, string.Join("\n", lines) + "\n");
        Console.WriteLine("bake bytes raw/packed: " + string.Join(", ", Enumerable.Range(0, GroundBake.Sections).Select(s => $"{sections[s]} {BitConverter.ToInt32(bake, 16 + s * 16)}/{BitConverter.ToInt32(bake, 16 + s * 16 + 4)}")));
        Console.WriteLine($"{lines.Count} lines to {path}: {rivers.Count} rivers, {d.Pieces.Length} pieces, {g.Edits.Length} edits, {g.Roads.Length} road segments, {counts[0]} objects in {across * across} chunks, {counts[1]} with fine, {lattice.Count + along.Count + shores.Count + lakes.Count} sample points, {field.ChunkComputes} chunks computed instead of read");
    }

    static void Cross(List<(float X, float Z)> into, float x, float z, float[] steps, float span)
    {
        void Add(float px, float pz) { if (px >= 0 && pz >= 0 && px < span && pz < span) into.Add((px, pz)); }
        Add(x, z);
        foreach (float s in steps) { Add(x + s, z); Add(x - s, z); Add(x, z + s); Add(x, z - s); }
    }

    static ulong Sampled(List<(float X, float Z)> at, Func<float, float, float> sample)
    {
        var v = new float[at.Count];
        Parallel.For(0, at.Count, i => v[i] = sample(at[i].X, at[i].Z));
        return Sum(v);
    }

    static ulong Sum(params object[] parts)
    {
        var h = new Fnv();
        foreach (var p in parts) h.Any(p, 0);
        return h.H;
    }

    sealed class Fnv
    {
        public ulong H = 14695981039346656037UL;
        static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, FieldInfo[]> Fields = new();
        const int NotSerialized = 0x80;

        void Mix(ulong v) { H ^= v; H *= 1099511628211UL; }

        void Raw<T>(T[] a) where T : unmanaged
        {
            Mix((ulong)a.Length + 1);
            foreach (byte b in MemoryMarshal.AsBytes(a.AsSpan())) Mix(b);
        }

        public void Any(object? o, int depth)
        {
            if (depth > 12) throw new InvalidOperationException("fingerprint value nests too deep");
            switch (o)
            {
                case null: Mix(0); break;
                case bool v: Mix(v ? 1UL : 2UL); break;
                case byte v: Mix(v); break;
                case sbyte v: Mix((ulong)v); break;
                case short v: Mix((ulong)v); break;
                case ushort v: Mix(v); break;
                case int v: Mix((ulong)v); break;
                case uint v: Mix(v); break;
                case long v: Mix((ulong)v); break;
                case ulong v: Mix(v); break;
                case char v: Mix(v); break;
                case float v: Mix((uint)BitConverter.SingleToInt32Bits(v)); break;
                case double v: Mix((ulong)BitConverter.DoubleToInt64Bits(v)); break;
                case string v: Mix((ulong)v.Length + 1); foreach (char ch in v) Mix(ch); break;
                case float[] a: Raw(a); break;
                case int[] a: Raw(a); break;
                case uint[] a: Raw(a); break;
                case byte[] a: Raw(a); break;
                case ushort[] a: Raw(a); break;
                case ulong[] a: Raw(a); break;
                case ObjectInstance[] a: Raw(a); break;
                case RoadSegment[] a: Raw(a); break;
                case RiverPiece[] a: Raw(a); break;
                case WaterSample[] a: Raw(a); break;
                case System.Collections.IEnumerable e:
                    int count = 0;
                    foreach (var x in e) { Any(x, depth + 1); count++; }
                    Mix((ulong)count + 1);
                    break;
                default:
                    var t = o.GetType();
                    if (t.IsEnum) { Mix((ulong)Convert.ToInt64(o, CultureInfo.InvariantCulture)); break; }
                    if (t.Assembly != typeof(GeneratedWorld).Assembly) throw new InvalidOperationException($"fingerprint cannot read a {t}");
                    foreach (var fi in Fields.GetOrAdd(t, k => k.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(x => ((int)x.Attributes & NotSerialized) == 0).OrderBy(x => x.Name, StringComparer.Ordinal).ToArray()))
                        Any(fi.GetValue(o), depth + 1);
                    break;
            }
        }
    }

    static readonly string[] Shapes = { "overhang", "arch", "cave", "cave room", "boulder", "tor", "hoodoo", "spring", "lip", "bridge", "speleothem", "crystal cell", "sink", "13", "shaft", "vault", "mine", "butte", "cenote", "sea stack", "slot canyon", "cliff", "pad", "trail", "slabs", "fall" };

    static readonly string[] RoadKinds = { "dirt", "ford", "lane", "tunnel", "bridge", "yard", "path", "turf" };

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
        foreach (var g in ground.Roads.GroupBy(r => r.Kind).OrderBy(g => g.Key))
            Row("road runs", RoadKinds[g.Key], Enumerable.Range(0, ground.Roads.Length).Count(i => ground.Roads[i].Kind == g.Key && (i == 0 || ground.Roads[i - 1].Kind != g.Key || ground.Roads[i - 1].X1 != ground.Roads[i].X0 || ground.Roads[i - 1].Z1 != ground.Roads[i].Z0)));
        var held = ground.Detail;
        Row("sizes", "river pieces", held.Pieces.Length);
        Row("sizes", "piece index bytes", 4.0 * held.PieceBins.Length + held.PieceLocal.Length + 4.0 * held.PieceEnds.Length + 4.0 * held.Items.Length);
        Row("sizes", "piece index occupied %", 100.0 * held.PieceEnds.Length / Math.Max(1.0, (double)w.Config.ReferenceLayout.M * w.Config.ReferenceLayout.M));
        Row("sizes", "detail strength bytes", 4.0 * held.Amp.Length);
        Row("sizes", "detail strength occupied %", 100.0 * held.Amp.Count(a => a != 0) / Math.Max(1, held.Amp.Length));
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
        int full = 0;
        Parallel.For(0, across * across, c =>
        {
            int any = 0;
            foreach (var o in field.Chunk(c % across, c / across)) { System.Threading.Interlocked.Increment(ref counts[o.Def]); any = 1; }
            System.Threading.Interlocked.Add(ref full, any);
        });
        for (int d = 0; d < counts.Length; d++) if (counts[d] > 0) Row("placed", Id(d), counts[d]);
        Row("sizes", "objects", counts.Sum(k => (double)k));
        Row("sizes", "object tiles", across * across);
        Row("sizes", "object tiles occupied %", 100.0 * full / Math.Max(1, across * across));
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
