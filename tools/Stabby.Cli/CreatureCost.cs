using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using Stabby.World;

namespace Stabby.Cli;

static class CreatureCost
{
    struct Hash
    {
        ulong h;

        public static Hash New() => new Hash { h = 14695981039346656037UL };

        public void Add(ulong v)
        {
            h = (h ^ v) * 1099511628211UL;
            h ^= h >> 29;
        }

        public void Add(int v) => Add((ulong)(uint)v);

        public void Add(float v) => Add((ulong)(uint)BitConverter.SingleToInt32Bits(v));

        public readonly ulong Value => h;
    }

    struct CountedSpots : IDrinkSpots
    {
        public DrinkSpotList List;
        public long[] Seen;

        public int First(int site) => List.First(site);

        public DrinkSpot Spot(int k)
        {
            Seen[0]++;
            return List.Spot(k);
        }
    }

    struct CountedGround : IHerdGround
    {
        public WorldWet Wet;
        public long[] Seen;

        public bool Blocked(float x, float z) => Wet.Blocked(x, z);

        public bool Crosses(float x0, float z0, float x1, float z1)
        {
            Seen[1]++;
            return Wet.Crosses(x0, z0, x1, z1);
        }
    }

    struct Herd
    {
        public int Body, Cell;
        public float X, Z;
        public ulong Seed;
        public HerdRoute Route;
        public HerdNeeds Needs;
    }

    public static ulong HashOf(List<CreatureSpawn> spawns) => HashOf(spawns, 0, spawns.Count);

    public static ulong HashOf(List<CreatureSpawn> spawns, int from, int to)
    {
        var h = Hash.New();
        for (int k = from; k < to; k++)
        {
            var s = spawns[k];
            h.Add(s.Id); h.Add(s.Body); h.Add(s.X); h.Add(s.Z); h.Add(s.Heading); h.Add(s.WalkSpeed); h.Add(s.Age); h.Add(s.Lead);
            h.Add(s.BodySeed); h.Add(s.HerdSeed); h.Add((ulong)s.Seed);
            for (int p = 0; p < HerdRoute.Points; p++) { h.Add(s.Route.X(p)); h.Add(s.Route.Z(p)); }
            h.Add(s.Route.Speed); h.Add(s.Route.Dwell); h.Add(s.Route.Phase);
            h.Add(s.Needs.GrazeX); h.Add(s.Needs.GrazeZ); h.Add(s.Needs.DrinkX); h.Add(s.Needs.DrinkZ);
            h.Add(s.Needs.WaterX); h.Add(s.Needs.WaterZ); h.Add(s.Needs.BedX); h.Add(s.Needs.BedZ); h.Add((int)s.Needs.Has);
        }
        return h.Value;
    }

    public static ulong HashOf(in DrinkSpotList drinks, bool filing)
    {
        var h = Hash.New();
        if (filing) foreach (int s in drinks.Start) h.Add(s);
        foreach (var d in drinks.Spots) { h.Add(d.X); h.Add(d.Z); h.Add(d.WaterX); h.Add(d.WaterZ); h.Add(d.Steep); h.Add(d.Cost); }
        foreach (float p in drinks.Pools) h.Add(p);
        return h.Value;
    }

    static T Timed<T>(out (long Ms, long Cpu) time, out long[] work, Func<T> run)
    {
        T value = default!;
        var me = Process.GetCurrentProcess();
        var cpu = me.TotalProcessorTime;
        var sw = Stopwatch.StartNew();
        work = Fallbacks.Measure(() => value = run());
        sw.Stop();
        me.Refresh();
        time = (sw.ElapsedMilliseconds, (long)(me.TotalProcessorTime - cpu).TotalMilliseconds);
        return value;
    }

    static string Work(long[] work) => string.Join(", ", Enumerable.Range(0, Fallbacks.Kinds).Where(k => work[k] != 0).Select(k => $"{Fallbacks.Names[k]} {work[k]}"));

    static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    sealed class Cost : INearWork<int>
    {
        public GeneratedWorld W = null!;
        public CreatureLibrary Lib = null!;
        public float[] Pools = null!;
        public Action<string> Say = null!;

        public int Run<T>(T cells) where T : struct, INearCells
        {
            var w = W;
            var lib = Lib;
            float cm = w.Config.CellMeters;
            int n = w.Config.Size, across = CreaturePlan.SitesAcross(n, cm), sites = across * across;
            ulong root = CreaturePlan.Root(w);
            var list = new List<CreatureSpawn>();
            var drinks = Timed(out var drinkTime, out long[] drinkWork, () => CreaturePlan.Drinks(w, cells, lib, Pools));
            long slowest = 0;
            int filled = Timed(out var siteTime, out long[] siteWork, () =>
            {
                int filled = 0;
                for (int s = 0; s < sites; s++)
                {
                    long t = Stopwatch.GetTimestamp();
                    int before = list.Count;
                    CreaturePlan.Site(w, cells, lib, root, s, drinks, list);
                    slowest = Math.Max(slowest, Stopwatch.GetTimestamp() - t);
                    if (list.Count > before) filled++;
                }
                return filled;
            });
            var herds = new List<Herd>();
            var perBody = new int[lib.Bodies.Count * 3];
            int last = -1;
            foreach (var s in list)
            {
                perBody[s.Body * 3 + 1]++;
                if (s.Lead >= 0) perBody[s.Body * 3 + 2]++;
                int herd = CreaturePlan.HerdOf(s.Id);
                if (herd == last) continue;
                last = herd;
                perBody[s.Body * 3]++;
                float hx = s.Route.X0, hz = s.Route.Z0;
                herds.Add(new Herd { Body = s.Body, X = hx, Z = hz, Cell = (int)(hz / cm) * n + (int)(hx / cm), Seed = s.HerdSeed, Route = s.Route, Needs = s.Needs });
            }
            int drift = Timed(out var routeTime, out long[] routeWork, () =>
            {
                int drift = 0;
                foreach (var h in herds)
                {
                    var r = CreaturePlan.Route(w, cells, lib.Bodies[h.Body], h.Seed, h.Cell, h.X, h.Z);
                    if (r.X3 != h.Route.X3 || r.Z3 != h.Route.Z3 || r.X1 != h.Route.X1 || r.Z1 != h.Route.Z1) drift++;
                }
                return drift;
            });
            drift += Timed(out var needTime, out long[] needWork, () =>
            {
                int drift = 0;
                foreach (var h in herds)
                {
                    var d = CreaturePlan.Needs(w, cells, lib.Bodies[h.Body], h.Cell, drinks);
                    if (d.Has != h.Needs.Has || d.GrazeX != h.Needs.GrazeX || d.BedX != h.Needs.BedX || d.DrinkX != h.Needs.DrinkX) drift++;
                }
                return drift;
            });
            var seen = new long[2];
            int withDrink = Timed(out var lookTime, out _, () =>
            {
                int found = 0;
                var spots = new CountedSpots { List = drinks, Seen = seen };
                var ground = new CountedGround { Wet = new WorldWet { World = w }, Seen = seen };
                foreach (var h in herds)
                    if (DrinkSpotList.Nearest(ref spots, ref ground, n, cm, h.X, h.Z, Footing.Grade(lib.Bodies[h.Body].MaxSlope), CreaturePlan.DrinkReach(cm)) >= 0) found++;
                return found;
            });
            var wet = Timed(out var wetTime, out _, () => CreaturePlan.Ground(w));
            var (second, again) = Timed(out var secondTime, out _, () =>
            {
                var spawns = CreaturePlan.Build(w, cells, lib, Pools, out var spots);
                return (spawns, spots);
            });
            ulong spawnHash = HashOf(list), spotHash = HashOf(drinks, false), filedHash = HashOf(drinks, true);
            bool same = HashOf(second) == spawnHash && HashOf(again, true) == filedHash;
            long spawnBytes = (long)list.Count * Unsafe.SizeOf<CreatureSpawn>(), spotBytes = (long)drinks.Spots.Length * Unsafe.SizeOf<DrinkSpot>();
            long indexBytes = 2L * (sites + 1) * sizeof(int) + drinks.Pools.Length * sizeof(float);
            float reach = 0;
            foreach (var def in lib.Bodies) reach = Math.Max(reach, CreaturePlan.DespawnReach(def));
            int mound = w.Bake != null && w.Bake.Mound >= 0 ? w.Bake.Mound : n / 2 * n + n / 2;
            float px = mound % n * cm, pz = mound / n * cm, siteM = CreaturePlan.SiteCells(cm) * cm;
            int near = 0, nearSpawns = 0;
            for (int s = 0; s < sites; s++)
            {
                float x0 = s % across * siteM, z0 = s / across * siteM;
                float dx = Math.Max(0, Math.Max(x0 - px, px - x0 - siteM)), dz = Math.Max(0, Math.Max(z0 - pz, pz - z0 - siteM));
                if (dx * dx + dz * dz <= reach * reach) near++;
            }
            foreach (var s in list)
                if ((s.X - px) * (s.X - px) + (s.Z - pz) * (s.Z - pz) <= reach * reach) nearSpawns++;
            Say($"creature cost: seed {w.Config.Seed} size {n}, cell {F(cm)} m, {across} x {across} sites of {F(siteM)} m, {Environment.ProcessorCount} threads");
            Say($"  drink scan: {drinkTime.Ms} ms wall, {drinkTime.Cpu} ms cpu, {drinks.Spots.Length} spots ({Pools.Length / CreaturePlan.PoolStride} pools); {Work(drinkWork)}");
            Say($"  site loop: {siteTime.Ms} ms wall, {siteTime.Cpu} ms cpu, one piece; slowest site {F(slowest * 1000.0 / Stopwatch.Frequency)} ms; {filled} of {sites} sites hold a herd; {Work(siteWork)}");
            Say($"    routes run again: {routeTime.Ms} ms; {Work(routeWork)}");
            Say($"    needs run again: {needTime.Ms} ms; {Work(needWork)}");
            Say($"    drink lookups run again: {lookTime.Ms} ms for {herds.Count} lookups, {seen[0]} spots read, {seen[1]} crossings tested, {withDrink} found");
            Say($"    homes and members (rest): {siteTime.Ms - routeTime.Ms - needTime.Ms} ms; {drift} herds differ when run again");
            Say($"    per herd: " + string.Join(", ", Enumerable.Range(Fallbacks.WorldKinds, Fallbacks.Kinds - Fallbacks.WorldKinds).Where(k => siteWork[k] != 0).Select(k => $"{Fallbacks.Names[k]} {F((double)siteWork[k] / Math.Max(1, herds.Count))}")));
            Say($"  wet cells: {wetTime.Ms} ms, {wet.Wet.Length} bytes");
            Say($"  whole plan: {drinkTime.Ms + siteTime.Ms} ms wall, {drinkTime.Cpu + siteTime.Cpu} ms cpu; second run {secondTime.Ms} ms wall, {secondTime.Cpu} ms cpu, {(same ? "identical" : "DIFFERENT")}");
            Say($"  herds {herds.Count}, bodies {list.Count}: " + string.Join(", ", lib.Bodies.Select((b, k) => $"{b.Id} {perBody[k * 3]}/{perBody[k * 3 + 1]} ({perBody[k * 3 + 2]} young)")));
            Say($"  plan bytes: spawns {spawnBytes} ({Unsafe.SizeOf<CreatureSpawn>()} each), drink spots {spotBytes}, site indexes {indexBytes}, wet cells {wet.Wet.Length}, in all {spawnBytes + spotBytes + indexBytes + wet.Wet.Length}");
            int herdBytes = Unsafe.SizeOf<HerdRoute>() + Unsafe.SizeOf<HerdNeeds>() + sizeof(ulong), slim = (Unsafe.SizeOf<CreatureSpawn>() - herdBytes + sizeof(int) + 7) / 8 * 8;
            Say($"  one record per herd: {F((double)list.Count / Math.Max(1, herds.Count))} bodies per herd, route {Unsafe.SizeOf<HerdRoute>()} + needs {Unsafe.SizeOf<HerdNeeds>()} + seed 8 bytes held once, spawns {slim} each: {(long)list.Count * slim + (long)herds.Count * herdBytes} bytes in place of {spawnBytes}");
            Say($"  near: {near} sites within {F(reach)} m of the start at ({F(px)}, {F(pz)}) hold {nearSpawns} bodies");
            Say($"  plan hash {spawnHash ^ Rng.Mix(filedHash):x16} (spawns {spawnHash:x16}, drink spots {spotHash:x16}, with site filing {filedHash:x16})");
            return same && drift == 0 ? 0 : 1;
        }
    }

    public static int Run(string path, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, ObjectLibrary objects, CaveLibrary caves, CreatureLibrary lib, Action<string> say)
    {
        var w = Timed(out var loadTime, out _, () => WorldFile.Read(File.ReadAllBytes(path), biomes, materials).ReadyToPlace(objects, caves));
        var g = w.Bake?.Ground ?? throw new InvalidOperationException(path + " holds no baked ground");
        var detail = Timed(out var detailTime, out _, () => new TerrainDetail(w, g.Detail));
        var field = Timed(out var fieldTime, out _, () => new ObjectField(w, detail, g.Edits, objects, g.Discoveries).Adopt(g.Field));
        var pools = Timed(out var poolTime, out _, () => CreaturePlan.Pools(field, g.Brooks));
        say($"map {Path.GetFileName(path)}: generator {WorldConfig.GeneratorVersion}, read in {loadTime.Ms} ms, terrain detail in {detailTime.Ms} ms");
        say($"  object field: {fieldTime.Ms} ms wall, {fieldTime.Cpu} ms cpu; liquid pools: {poolTime.Ms} ms wall, {poolTime.Cpu} ms cpu");
        say("  liquid pools by kind (pools, nodes sampled, wet): " + string.Join(", ", field.LiquidPools().GroupBy(p => p.Kind).OrderBy(k => k.Key).Select(k => $"{k.Key}: {k.Count()}, {k.Sum(p => (long)p.Nx * p.Nz)}, {k.Count(p => p.WetCount > 0 && !p.Leaks)}")) + $"; {pools.Length / CreaturePlan.PoolStride} serve the plan");
        return detail.View.Run(new Cost { W = w, Lib = lib, Pools = pools, Say = say });
    }
}
