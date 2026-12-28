using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Stabby.Cache;
using Stabby.World;

namespace Stabby.Cli;

static class Footprint
{
    public sealed class Row
    {
        public string Stage = "", Path = "", Type = "";
        public long Bytes, Elems, Live, Arrays, Zip;
        public double Occupancy => Elems == 0 ? 1 : (double)Live / Elems;
        public long Wasted => (long)(Bytes * (1 - Occupancy));
    }

    public sealed class Report
    {
        public ulong Seed;
        public int Size;
        public float CellMeters;
        public readonly Dictionary<string, int> Kinds = new();
        public readonly List<Row> Rows = new();
        public readonly List<(string Name, long Value)> Totals = new();
        public readonly List<string> Notes = new();
    }

    static readonly string[] Skip = { "MaterialLibrary", "ObjectLibrary", "CaveLibrary", "BiomeDef", "CreatureLibrary", "LoadTimes", "ErosionLedger" };

    sealed class Walker
    {
        readonly HashSet<object> seen = new(ReferenceEqualityComparer.Instance);
        readonly Dictionary<string, Row> rows = new();
        readonly string stage;
        readonly bool zip;

        public Walker(string stage, bool zip) { this.stage = stage; this.zip = zip; }

        public IEnumerable<Row> Rows => rows.Values;

        public void Mark(object? o)
        {
            if (o != null) seen.Add(o);
        }

        Row At(string path, string type)
        {
            if (!rows.TryGetValue(path, out var r)) rows[path] = r = new Row { Stage = stage, Path = path, Type = type };
            return r;
        }

        public void Visit(object? root, string name)
        {
            var stack = new Stack<(object o, string path, bool inline)>();
            if (root != null) stack.Push((root, name, false));
            while (stack.Count > 0)
            {
                var (o, path, inline) = stack.Pop();
                var t = o.GetType();
                if (!inline && (t.IsValueType ? false : !seen.Add(o))) continue;
                if (Skip.Contains(t.Name) || typeof(Delegate).IsAssignableFrom(t) || t.Namespace?.StartsWith("System.Threading", StringComparison.Ordinal) == true || t.Namespace?.StartsWith("System.Reflection", StringComparison.Ordinal) == true || t == typeof(Type) || t.Name.StartsWith("Lazy", StringComparison.Ordinal)) continue;
                if (o is string s) { var r0 = At(path, "string"); r0.Bytes += 22 + 2L * s.Length; continue; }
                if (o is Array a)
                {
                    var e = t.GetElementType()!;
                    var r = At(path, Name(e) + "[]");
                    r.Arrays++;
                    if (!e.IsValueType)
                    {
                        r.Bytes += 24 + 8L * a.Length;
                        r.Elems += a.Length;
                        for (int k = a.Length - 1; k >= 0; k--)
                        {
                            var v = a.GetValue(k);
                            if (v != null) { r.Live++; stack.Push((v, path + "[]", false)); }
                        }
                        continue;
                    }
                    int size = SizeOf(e);
                    r.Bytes += 24 + (long)size * a.Length;
                    r.Elems += a.Length;
                    if (!HasRefs(e))
                    {
                        var span = MemoryMarshal.CreateReadOnlySpan(ref MemoryMarshal.GetArrayDataReference(a), size * a.Length);
                        r.Live += Live(span, size, a.Length);
                        if (zip && span.Length >= 4096) r.Zip += Deflated(span);
                    }
                    else
                        for (int k = a.Length - 1; k >= 0; k--) { r.Live++; stack.Push((a.GetValue(k)!, path + "[]", true)); }
                    continue;
                }
                long own = inline ? 0 : 16;
                for (var bt = t; bt != null && bt != typeof(object); bt = bt.BaseType)
                    foreach (var f in bt.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        var ft = f.FieldType;
                        if (!ft.IsValueType) own += 8;
                        else if (!HasRefs(ft)) own += SizeOf(ft);
                        if (!ft.IsValueType || HasRefs(ft))
                        {
                            var v = f.GetValue(o);
                            if (v == null) continue;
                            string fn = Field(f.Name);
                            stack.Push((v, fn == "_items" ? path : path + "." + fn, ft.IsValueType));
                        }
                    }
                if (!inline) { var r = At(path, Name(t)); r.Bytes += own; }
                else At(path, Name(t)).Bytes += 0;
            }
        }
    }

    static string Field(string n) => n.StartsWith('<') ? n.Substring(1, n.IndexOf('>') - 1) : n;

    static string Name(Type t) => t.IsGenericType && t.Name.Contains('`') ? string.Concat(t.Name.AsSpan(0, t.Name.IndexOf('`')), "<") + string.Join(",", t.GetGenericArguments().Select(Name)) + ">" : t.Name;

    static readonly Dictionary<Type, (int size, bool refs)> layout = new();

    static (int, bool) Layout(Type t)
    {
        lock (layout)
        {
            if (layout.TryGetValue(t, out var v)) return v;
            int size = (int)typeof(Unsafe).GetMethod(nameof(Unsafe.SizeOf))!.MakeGenericMethod(t).Invoke(null, null)!;
            bool refs = (bool)typeof(RuntimeHelpers).GetMethod(nameof(RuntimeHelpers.IsReferenceOrContainsReferences))!.MakeGenericMethod(t).Invoke(null, null)!;
            return layout[t] = (size, refs);
        }
    }

    static int SizeOf(Type t) => Layout(t).Item1;

    static bool HasRefs(Type t) => Layout(t).Item2;

    static long Live(ReadOnlySpan<byte> span, int size, int count)
    {
        if (count == 0) return 0;
        var first = span.Slice(0, size);
        long zero = 0, same = 0;
        for (int k = 0; k < count; k++)
        {
            var el = span.Slice(k * size, size);
            if (el.IndexOfAnyExcept((byte)0) < 0) zero++;
            if (el.SequenceEqual(first)) same++;
        }
        return count - Math.Max(zero, same);
    }

    static long Deflated(ReadOnlySpan<byte> span)
    {
        var m = new MemoryStream();
        using (var z = new DeflateStream(m, CompressionLevel.Fastest, true)) z.Write(span);
        return m.Length;
    }

    sealed class Peak : IDisposable
    {
        readonly Process p = Process.GetCurrentProcess();
        readonly Timer timer;
        long max;

        public Peak() { timer = new Timer(_ => Sample(), null, 0, 50); }

        void Sample()
        {
            p.Refresh();
            long v = p.WorkingSet64, m;
            do m = Interlocked.Read(ref max); while (v > m && Interlocked.CompareExchange(ref max, v, m) != m);
        }

        public long Take()
        {
            Sample();
            return Interlocked.Exchange(ref max, 0);
        }

        public void Dispose() => timer.Dispose();
    }

    static long Heap()
    {
        GC.Collect(2, GCCollectionMode.Forced, true, true);
        GC.WaitForPendingFinalizers();
        return GC.GetTotalMemory(true);
    }

    public static Report Measure(WorldConfig c, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, ObjectLibrary objects, CaveLibrary caves, bool timed)
    {
        var rep = new Report { Seed = c.Seed, Size = c.Size, CellMeters = c.CellMeters };
        var work = Fallbacks.Measure(() => Measure(rep, c, biomes, materials, objects, caves, timed));
        for (int k = 0; k < Fallbacks.WorldKinds; k++) rep.Totals.Add(($"work.{Fallbacks.Names[k]}", work[k]));
        return rep;
    }

    public static Report OfMap(string path, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials)
    {
        var bytes = File.ReadAllBytes(path);
        long base0 = Heap();
        var ms = new List<long>();
        GeneratedWorld back = null!;
        TerrainDetail detail = null!;
        GroundBake ground = null!;
        for (int r = 0; r < 5; r++)
        {
            back = null!;
            detail = null!;
            ground = null!;
            Heap();
            var sw = Stopwatch.StartNew();
            back = WorldFile.Read(bytes, biomes, materials);
            ground = back.Bake.Ground;
            detail = new TerrainDetail(back, ground.Detail);
            back.Shed();
            ms.Add(sw.ElapsedMilliseconds);
        }
        ms.Sort();
        var rep = new Report { Seed = back.Config.Seed, Size = back.Config.Size, CellMeters = back.Config.CellMeters };
        rep.Totals.Add(("load.ms", ms[2]));
        rep.Totals.Add(("load.heap", Heap() - base0));
        var load = new Walker("load", true);
        load.Visit(back, "W");
        load.Visit(detail, "Detail");
        load.Visit(ground, "Ground");
        rep.Rows.AddRange(load.Rows);
        PlayTimes.Run(rep, detail.Cells, back.HeightScale);
        return rep;
    }

    static void Measure(Report rep, WorldConfig c, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, ObjectLibrary objects, CaveLibrary caves, bool timed)
    {
        var sw = Stopwatch.StartNew();
        long base0 = Heap();
        using var peak = new Peak();
        peak.Take();
        var w = WorldGenerator.Generate(c, biomes, materials, null, null, objects, caves);
        rep.Totals.Add(("gen.ms", sw.ElapsedMilliseconds));
        rep.Totals.Add(("gen.peak.ws", peak.Take()));
        rep.Totals.Add(("gen.heap", Heap() - base0));
        var gen = new Walker("gen", false);
        gen.Visit(w, "W");
        rep.Rows.AddRange(gen.Rows);
        sw.Restart();
        var raised = WorldFile.Read(WorldFile.Write(w), biomes, materials).ReadyToPlace(objects, caves);
        int mound = Mound.Raise(raised);
        var played = WorldFile.Read(WorldFile.Write(raised, 0, mound, null), biomes, materials).ReadyToPlace(objects, caves);
        w = null; raised = null;
        float cm = c.CellMeters;
        var ground = GroundBake.Run(played, 0, true, out var bakeDetail, spawnX: mound >= 0 ? mound % c.Size * cm : float.NaN, spawnZ: mound >= 0 ? mound / c.Size * cm : float.NaN);
        rep.Totals.Add(("bake.ms", sw.ElapsedMilliseconds));
        rep.Totals.Add(("bake.peak.ws", peak.Take()));
        rep.Totals.Add(("bake.heap", Heap() - base0));
        var bakeW = new Walker("bake", false);
        bakeW.Visit(played, "W");
        bakeW.Visit(bakeDetail, "Detail");
        bakeW.Visit(ground, "Ground");
        rep.Rows.AddRange(bakeW.Rows);
        var edits = ground.Edits;
        var bytes = WorldFile.Write(played, 0, mound, ground);
        var g = ground.Write();
        WorldChecks.TallyFeatures(played, bakeDetail, edits, ground.Caves, ground.Roads, Adopted(new ObjectField(played, bakeDetail, edits, objects, ground.Discoveries), ground.Field), rep.Kinds);
        rep.Kinds[WorldChecks.FoundKey + "dunes"] = bakeDetail.HasDunes ? 1 : 0;
        played = null; ground = null; bakeDetail = null;
        Disk(rep, bytes, g);
        Sums(rep, g);
        sw.Restart();
        GeneratedWorld back = null!;
        GroundBake kept = null!;
        TerrainDetail detail = null!;
        var ran = GenerationOnly.Measure(() =>
        {
            back = WorldFile.Read(bytes, biomes, materials);
            kept = back.Bake.Ground;
            detail = new TerrainDetail(back, kept.Detail);
            back.Shed();
        });
        rep.Totals.Add(("load.ms", sw.ElapsedMilliseconds));
        rep.Totals.Add(("load.peak.ws", peak.Take()));
        rep.Totals.Add(("load.heap", Heap() - base0));
        var load = new Walker("load", true);
        load.Visit(back, "W");
        load.Visit(detail, "Detail");
        load.Visit(kept, "Ground");
        rep.Rows.AddRange(load.Rows);
        foreach (var m in GenerationOnly.Members) rep.Totals.Add(($"load.genonly.{m}", ran.Count(r => r == m)));
        Edits(rep, edits);
        if (timed) Near(rep, detail.Cells, back.Water);
        Placement(rep, back.ReadyToPlace(objects, caves), detail, kept, objects, timed);
        GC.KeepAlive(detail);
    }

    public static string Kind(string total) =>
        total.StartsWith("disk.", StringComparison.Ordinal) ? "disk" :
        total.StartsWith("work.", StringComparison.Ordinal) || total.StartsWith("load.genonly.", StringComparison.Ordinal) || total.StartsWith("edits.", StringComparison.Ordinal) ? "work" :
        total.EndsWith(".heap", StringComparison.Ordinal) || total.EndsWith(".peak.ws", StringComparison.Ordinal) ? "process" :
        total.EndsWith(".ms", StringComparison.Ordinal) || total.EndsWith(".us", StringComparison.Ordinal) || total.EndsWith(".ns", StringComparison.Ordinal) || total.Contains(".ps ") ? "time" : "other";

    public static List<FootprintRow> Rows(Report rep) =>
        [.. rep.Totals.Select(t => new FootprintRow(rep.Seed, rep.Size, Kind(t.Name), t.Name, t.Value, 1)),
         .. rep.Rows.GroupBy(r => FootprintLog.Field(r.Stage, r.Path)).Select(g =>
         {
             long bytes = g.Sum(r => r.Bytes);
             return new FootprintRow(rep.Seed, rep.Size, "managed", g.Key, bytes, bytes == 0 ? 1 : g.Sum(r => r.Bytes * r.Occupancy) / bytes);
         })];

    static void Near(Report rep, NearArrays c, Hydrology? hy)
    {
        int n = c.N;
        var all = new List<int>();
        for (int i = 0; i < n * n; i += 7) all.Add(i);
        var lake = new List<int>();
        if (hy != null) foreach (var l in hy.Lakes) lake.AddRange(l.Cells);
        rep.Totals.Add(("near.sample.ps all", Samples(c, all)));
        rep.Totals.Add(("near.sample.ps lakes", Samples(c, lake)));
        var river = new List<int>();
        for (int i = 0; i < n * n; i++) if (c.HasPiece(i)) river.Add(i);
        rep.Totals.Add(("near.river.cells", river.Count));
        rep.Totals.Add(("near.sample.ps rivers", Samples(c, river)));
        rep.Totals.Add(("near.lake.ps all", Lookups(c, all)));
        rep.Totals.Add(("near.lake.ps lakes", Lookups(c, lake)));
    }

    static readonly string[] ObjectIndex = { "blockStart", "blockItems", "EditBins.Start", "EditBins.Items", "Rivers.Start", "Rivers.Items" };

    static long Best(int runs, Action act)
    {
        long best = long.MaxValue;
        for (int r = 0; r < runs; r++)
        {
            var sw = Stopwatch.StartNew();
            act();
            best = Math.Min(best, sw.Elapsed.Ticks / 10);
        }
        return best;
    }

    static ObjectField Adopted(ObjectField to, FieldCaches? f) => to.Adopt(f == null ? null : new FieldCaches { BogPools = f.BogPools, QuicksandPools = f.QuicksandPools, OasisPools = f.OasisPools, Roads = f.Roads, Sites = f.Sites, SiteChunks = f.SiteChunks, Plans = f.Plans, Towns = f.Towns, HotX = f.HotX, HotZ = f.HotZ, HotR = f.HotR, Tolls = f.Tolls, Barriers = f.Barriers });

    static void Placement(Report rep, GeneratedWorld w, TerrainDetail detail, GroundBake kept, ObjectLibrary objects, bool timed)
    {
        ObjectField Field() => new ObjectField(w, detail, kept.Edits, objects, kept.Discoveries);
        ObjectField f = null!;
        rep.Totals.Add(("objects.build.us", Best(4, () => f = Field())));
        var index = new Walker("load", false);
        foreach (var name in ObjectIndex)
        {
            object? held = f;
            foreach (var part in name.Split('.')) held = held?.GetType().GetField(part, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(held);
            if (held != null) index.Visit(held, "Objects." + name);
        }
        ObjectField Kept() => Adopted(Field(), kept.Field);
        index.Visit(Kept().TownGraphs(), "Objects.townGraphs");
        rep.Rows.AddRange(index.Rows);
        rep.Totals.Add(("objects.index.bytes", index.Rows.Sum(r => r.Bytes)));
        if (!timed) return;
        int across = f.ChunksAcross, step = Math.Max(1, across * across / 256), count = (across * across + step - 1) / step;
        long Fresh(int runs, Func<ObjectField> make, Action<ObjectField> act)
        {
            long best = long.MaxValue;
            var total = Stopwatch.StartNew();
            for (int k = 0; k < runs && (k == 0 || total.ElapsedMilliseconds < 60_000); k++)
            {
                var field = make();
                var sw = Stopwatch.StartNew();
                act(field);
                best = Math.Min(best, sw.Elapsed.Ticks / 10);
            }
            return best;
        }
        rep.Totals.Add(("objects.chunk.us", Fresh(5, Kept, o => { for (int c = 0; c < across * across; c += step) o.Chunk(c % across, c / across); }) / count));
        rep.Totals.Add(("objects.cavechunk.us", Fresh(5, Kept, o => { for (int c = 0; c < across * across; c += step) o.CaveChunk(c % across, c / across); }) / count));
        rep.Totals.Add(("objects.quicksand.us", Fresh(5, () => { var o = Field(); o.BogPools(); return o; }, o => o.QuicksandPools())));
        rep.Totals.Add(("objects.discoveries.us", Fresh(3, () => new ObjectField(w, detail, kept.Edits, objects), o => o.Discoveries())));
        rep.Totals.Add(("objects.roads.us", Fresh(5, Field, o => o.Roads())));
        rep.Totals.Add(("objects.towngraphs.us", Fresh(5, Kept, o => o.TownGraphs())));
        ulong sum = 14695981039346656037UL;
        var placed = Field();
        for (int c = 0; c < across * across; c++)
            foreach (var o in placed.CaveChunk(c % across, c / across)) sum = (sum ^ WorldChunks.Checksum(MemoryMarshal.AsBytes(new[] { o }.AsSpan()).ToArray())) * 1099511628211UL;
        rep.Notes.Add($"cave objects sum {sum:x16}");
        const int Probes = 200_000;
        var rng = new Random(7);
        var at = new (float x, float z)[Probes];
        for (int k = 0; k < Probes; k++) at[k] = ((float)(rng.NextDouble() * f.ChunksAcross * f.ChunkMeters * 0.999), (float)(rng.NextDouble() * f.ChunksAcross * f.ChunkMeters * 0.999));
        float gap = 0;
        rep.Totals.Add(("objects.rivergap.ns", Best(4, () => { foreach (var (x, z) in at) gap += f.RiverGap(x, z, 40f) < 40f ? 1 : 0; }) * 1000 / Probes));
        rep.Totals.Add(("objects.rivergap.near40", (long)(gap / 4)));
    }

    static void Sums(Report rep, byte[] g)
    {
        int sections = BitConverter.ToInt32(g, 12);
        rep.Notes.Add("ground section sums: " + string.Join(" ", Enumerable.Range(0, sections).Select(s => BitConverter.ToUInt64(g, 16 + 16 * s + 8).ToString("x16", CultureInfo.InvariantCulture))));
    }

    static long Samples(NearArrays c, List<int> cells)
    {
        if (cells.Count == 0) return 0;
        int n = c.N;
        float cm = c.CellMeters, sum = 0;
        long best = long.MaxValue;
        for (int r = 0; r < 4; r++)
        {
            var sw = Stopwatch.StartNew();
            foreach (int i in cells) sum += NearField.Sample(c, (Math.Min(i % n, n - 2) + 0.37f) * cm, (Math.Min(i / n, n - 2) + 0.61f) * cm);
            if (r > 0) best = Math.Min(best, sw.Elapsed.Ticks);
        }
        GC.KeepAlive(sum);
        return best * 100_000 / cells.Count;
    }

    static long Lookups(NearArrays c, List<int> cells)
    {
        if (cells.Count == 0) return 0;
        float sum = 0;
        long best = long.MaxValue;
        for (int r = 0; r < 11; r++)
        {
            var sw = Stopwatch.StartNew();
            foreach (int i in cells) sum += NearField.LakeLevel(c, i);
            if (r > 0) best = Math.Min(best, sw.Elapsed.Ticks);
        }
        GC.KeepAlive(sum);
        return best * 100_000 / cells.Count;
    }

    static void Disk(Report rep, byte[] file, byte[] ground)
    {
        rep.Totals.Add(("disk.file", file.Length));
        rep.Totals.Add(("disk.ground", ground.Length));
        int o = 12;
        int sections = BitConverter.ToInt32(ground, o); o += 4;
        string[] names = { "amp", "offsets+hard+bare+rockblocks+wall", "rivers+dunes+relief", "placed objects", "placed index", "view nodes+tables+plume", "view canopy", "view water", "view field", "edits+caves+roads+towns" };
        for (int s = 0; s < sections; s++)
        {
            int raw = BitConverter.ToInt32(ground, o), packed = BitConverter.ToInt32(ground, o + 4);
            o += 16;
            rep.Totals.Add(($"disk.ground.{s} {(s < names.Length ? names[s] : "")} raw", raw));
            rep.Totals.Add(($"disk.ground.{s} {(s < names.Length ? names[s] : "")} packed", packed));
        }
        rep.Totals.Add(("disk.chunks+water+header", file.Length - ground.Length - 4));
    }

    static readonly string[] Payload = { "TopLo", "TopHi", "BackLo", "BackHi", "TiltLo", "TiltHi", "JointNear", "JointFar", "RiseNear", "RiseFar", "ChipLo", "ChipHi", "Worn" };

    static void Edits(Report rep, FeatureEdit[] edits)
    {
        int size = Unsafe.SizeOf<FeatureEdit>();
        var fields = Payload.Select(n => typeof(FeatureEdit).GetField(n)!).ToArray();
        int slabFall = 0, carrying = 0;
        var shapes = new SortedDictionary<int, int>();
        foreach (var e in edits)
        {
            shapes[e.Shape] = shapes.GetValueOrDefault(e.Shape) + 1;
            if (e.Shape == FeatureEdit.Slabs || e.Shape == FeatureEdit.Fall) slabFall++;
            object boxed = e;
            if (fields.Any(f => (ulong)f.GetValue(boxed)! != 0)) carrying++;
        }
        rep.Totals.Add(("edits.count", edits.Length));
        rep.Totals.Add(("edits.sizeof", size));
        rep.Totals.Add(("edits.payload.bytes.each", 8 * Payload.Length));
        rep.Totals.Add(("edits.slab+fall", slabFall));
        rep.Totals.Add(("edits.payload.nonzero", carrying));
        rep.Notes.Add("edit shapes: " + string.Join(" ", shapes.Select(kv => $"{kv.Key}:{kv.Value}")));
    }

    public static void Print(IReadOnlyList<Report> reps, Action<string> say, int top)
    {
        foreach (var rep in reps)
        {
            say($"seed {rep.Seed} size {rep.Size} cell {rep.CellMeters:F1} m");
            foreach (var (n, v) in rep.Totals) say($"  {n} {v.ToString(CultureInfo.InvariantCulture)}");
            foreach (var n in rep.Notes) say("  " + n);
        }
        if (top == 0) return;
        foreach (var rep in reps)
            foreach (var stage in new[] { "gen", "bake", "load" })
            {
                var rows = rep.Rows.Where(x => x.Stage == stage).ToList();
                say($"seed {rep.Seed} size {rep.Size} stage {stage}: KB per structure, occupancy, wasted KB, zip KB");
                foreach (var row in rows.OrderByDescending(x => x.Wasted + x.Bytes / 4).Take(top))
                    say($"  {row.Path,-60} {row.Type,-18} {row.Bytes / 1024,9} {row.Occupancy,6:P1} {row.Wasted / 1024,9} {(row.Zip > 0 ? (row.Zip / 1024).ToString(CultureInfo.InvariantCulture) : "-"),7}");
                say($"  total {stage}: {rows.Sum(x => x.Bytes) / 1024} KB, wasted {rows.Sum(x => x.Wasted) / 1024} KB");
            }
        foreach (var g in reps.GroupBy(r => r.Seed).Where(g => g.Count() > 1)) Sides(g.MinBy(r => r.Size)!, g.MaxBy(r => r.Size)!, say, top);
    }

    static void Sides(Report small, Report big, Action<string> say, int top)
    {
        var (a, b) = (Rows(small).ToDictionary(r => r.Name), Rows(big));
        foreach (var part in new[] { "gen ", "bake ", "load ", "disk." })
        {
            var rows = b.Where(r => r.Name.StartsWith(part, StringComparison.Ordinal)).OrderByDescending(r => r.Value).ToList();
            if (part != "disk.") rows.Insert(0, new FootprintRow(big.Seed, big.Size, "managed", part + "total", rows.Sum(r => r.Value), 1));
            a[part + "total"] = new FootprintRow(small.Seed, small.Size, "managed", part + "total", a.Values.Where(r => r.Name.StartsWith(part, StringComparison.Ordinal)).Sum(r => r.Value), 1);
            say($"seed {big.Seed} {part.Trim('.', ' ')}: {small.Size}, {big.Size}, growth per 4x side, held at {big.Size}");
            foreach (var r in rows.Take(top))
            {
                a.TryGetValue(r.Name, out var s);
                say(string.Create(CultureInfo.InvariantCulture, $"  {r.Name,-52} {(s == null ? "-" : FootprintLog.Bytes(s.Value)),10} {FootprintLog.Bytes(r.Value),10} {(s == null || s.Value <= 0 ? "-" : $"x{FootprintLog.Ratio(s.Value, small.Size, r.Value, big.Size):F1}"),7} {(part == "disk." ? "-" : $"{100 * r.Held:F0}%"),5}"));
            }
        }
    }
}
