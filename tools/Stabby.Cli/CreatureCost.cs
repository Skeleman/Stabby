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

        public int Held(int site) => List.Held(site);

        public DrinkSpot Spot(int site, int k)
        {
            Seen[0]++;
            return List.Spot(site, k);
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
        public float[] Discs = null!;
        public TerrainDetail Detail = null!;
        public Action<string> Say = null!;

        static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

        static ulong PerSite<T>(GeneratedWorld w, CreatureLibrary lib, T cells, float[] pools, int[] order, out double poolMs, out double total, out double slowest) where T : struct, INearCells
        {
            var planner = new CreatureSites(w, lib);
            long t0 = Stopwatch.GetTimestamp();
            planner.Pools(cells, pools);
            poolMs = Ms(Stopwatch.GetTimestamp() - t0);
            var per = new CreatureSpawn[order.Length][];
            var scratch = new List<CreatureSpawn>();
            long sum = 0, worst = 0;
            foreach (int site in order)
            {
                scratch.Clear();
                long t = Stopwatch.GetTimestamp();
                planner.Plan(cells, site, scratch);
                long d = Stopwatch.GetTimestamp() - t;
                sum += d;
                worst = Math.Max(worst, d);
                per[site] = scratch.ToArray();
            }
            total = Ms(sum);
            slowest = Ms(worst);
            var rows = new List<CreatureSpawn>();
            var filed = new DrinkSpotList { Start = new int[order.Length + 1], Pools = pools };
            var spots = new List<DrinkSpot>();
            for (int site = 0; site < order.Length; site++)
            {
                rows.AddRange(per[site]);
                filed.Start[site] = spots.Count;
                planner.Spots(cells, site, spots);
            }
            filed.Start[order.Length] = spots.Count;
            filed.Spots = spots.ToArray();
            return HashOf(rows) ^ Rng.Mix(HashOf(filed, true));
        }

        static CreatureHeld Pieces<T>(CreatureNear near, T cells, float[] players, float pad, out int pieces, out double total, out double longest) where T : struct, INearCells
        {
            pieces = 0;
            total = 0;
            longest = 0;
            while (true)
            {
                long t = Stopwatch.GetTimestamp();
                bool done = near.Piece(cells, players, pad, out var held);
                double ms = Ms(Stopwatch.GetTimestamp() - t);
                pieces++;
                total += ms;
                longest = Math.Max(longest, ms);
                if (done) return held;
            }
        }

        static long Bytes(in CreatureHeld held) =>
            (long)held.Rows.Length * Unsafe.SizeOf<CreatureSpawn>() + (long)held.Drinks.Length * Unsafe.SizeOf<DrinkSpot>() + held.Wet.Length * 8L
            + (held.Sites.Length + held.RowStart.Length + held.DrinkStart.Length) * 4L + held.State.Length;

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
                    CreaturePlan.Site(w, cells, lib, root, s, ref drinks, list);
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
                    var d = CreaturePlan.Needs(w, cells, lib.Bodies[h.Body], h.Cell, ref drinks);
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
                    if (DrinkSpotList.Nearest(ref spots, ref ground, n, cm, h.X, h.Z, Footing.Grade(lib.Bodies[h.Body].MaxSlope), CreaturePlan.DrinkReach(cm), out _)) found++;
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
            ulong planHash = spawnHash ^ Rng.Mix(filedHash);
            int[] forward = Enumerable.Range(0, sites).ToArray();
            int[] scrambled = forward.OrderBy(s => Rng.Mix((ulong)(s + 1) * 0x9E3779B97F4A7C15UL)).ToArray();
            ulong forwardHash = PerSite(w, lib, cells, Pools, forward, out double poolSpotMs, out double forwardMs, out double forwardSlow);
            ulong scrambledHash = PerSite(w, lib, cells, Pools, scrambled, out _, out double scrambledMs, out double scrambledSlow);
            var banks = new CreatureSites(w, lib);
            double bankMs = 0, bankSlow = 0;
            for (int s = 0; s < sites; s++)
            {
                long t = Stopwatch.GetTimestamp();
                banks.Touch(cells, s);
                double ms = Ms(Stopwatch.GetTimestamp() - t);
                bankMs += ms;
                bankSlow = Math.Max(bankSlow, ms);
            }
            float pad = CreaturePlan.WantReach(reach, cm);
            float[] players = { px, pz };
            long open = Stopwatch.GetTimestamp();
            var nearSites = new CreatureSites(w, lib);
            nearSites.Hold(Discs);
            var nearSet = new CreatureNear(w, nearSites);
            double openMs = Ms(Stopwatch.GetTimestamp() - open);
            var first = Pieces(nearSet, cells, players, pad, out int firstPieces, out double firstMs, out double firstLong);
            int planned = first.State.Count(s => s == HeldSites.Planned), waits = first.State.Count(s => s == HeldSites.Waits);
            long poolsAt = Stopwatch.GetTimestamp();
            nearSites.Pools(cells, Pools);
            double poolPieceMs = Ms(Stopwatch.GetTimestamp() - poolsAt);
            var held = Pieces(nearSet, cells, players, pad, out int lastPieces, out double lastMs, out double lastLong);
            nearSites.Footprint(out int bankSites, out int bankSpots);
            var siteStart = new int[sites + 1];
            foreach (var s in list) siteStart[CreaturePlan.SiteOf(s.Id) + 1]++;
            for (int s = 0; s < sites; s++) siteStart[s + 1] += siteStart[s];
            int nearDiffer = 0, inner = 0;
            for (int s = 0; s < held.Sites.Length; s++)
            {
                if (held.State[s] != HeldSites.Planned) continue;
                inner++;
                int site = held.Sites[s], from = siteStart[site], count = siteStart[site + 1] - from;
                if (held.RowStart[s + 1] - held.RowStart[s] != count) { nearDiffer++; continue; }
                for (int k = 0; k < count; k++)
                    if (!WorldChecks.Same(held.Rows[held.RowStart[s] + k], list[from + k])) nearDiffer++;
            }
            int walkPlans = 0, walkPieces = 0, walkSteps = 64, boxFrom = -1, boxTo = -1;
            double walkMs = 0, walkSlow = 0, walkLong = 0;
            long walkBytes = 0;
            float stride = siteM / 4, turn = px + walkSteps * stride < WorldConfig.MapMeters ? 1 : -1;
            float[] at = { px, pz };
            CreaturePlan.SiteRange(px, pad, siteM, across, out boxFrom, out boxTo);
            for (int k = 1; k <= walkSteps; k++)
            {
                at[0] = px + turn * k * stride;
                CreaturePlan.SiteRange(at[0], pad, siteM, across, out int from, out int to);
                if (from == boxFrom && to == boxTo) continue;
                boxFrom = from;
                boxTo = to;
                var moved = Pieces(nearSet, cells, at, pad, out int stepPieces, out double stepMs, out double stepLong);
                walkPlans++;
                walkPieces += stepPieces;
                walkMs += stepMs;
                walkSlow = Math.Max(walkSlow, stepMs);
                walkLong = Math.Max(walkLong, stepLong);
                walkBytes = Math.Max(walkBytes, Bytes(moved));
            }
            var allSites = new CreatureSites(w, lib);
            allSites.Pools(cells, Pools);
            var allSet = new CreatureNear(w, allSites);
            var whole = Pieces(allSet, cells, players, WorldConfig.MapMeters * 2, out int wholePieces, out double wholeMs, out double wholeLong);
            ulong wholeHash = HashOf(new List<CreatureSpawn>(whole.Rows)) ^ Rng.Mix(HashOf(new DrinkSpotList { Start = whole.DrinkStart, Spots = whole.Drinks, Pools = Pools }, true));
            int wetDiffer = 0;
            for (int i = 0; i < n * n; i++)
                if (whole.WetCell(i) != CreaturePlan.Wet(w, i)) wetDiffer++;
            var violations = Timed(out var checkTime, out _, () => WorldChecks.Creatures(w, lib, Detail, Pools, null, Discs));
            bool paths = forwardHash == planHash && scrambledHash == planHash && wholeHash == planHash && nearDiffer == 0 && wetDiffer == 0;
            Say($"creature cost: seed {w.Config.Seed} size {n}, cell {F(cm)} m, {across} x {across} sites of {F(siteM)} m, {Environment.ProcessorCount} threads");
            Say($"  drink scan: {drinkTime.Ms} ms wall, {drinkTime.Cpu} ms cpu, {drinks.Spots.Length} spots ({Pools.Length / CreaturePlan.PoolStride} pools); {Work(drinkWork)}");
            Say($"  site loop: {siteTime.Ms} ms wall, {siteTime.Cpu} ms cpu, one piece; slowest site {F(slowest * 1000.0 / Stopwatch.Frequency)} ms; {filled} of {sites} sites hold a herd; {Work(siteWork)}");
            Say($"    routes run again: {routeTime.Ms} ms; {Work(routeWork)}");
            Say($"    needs run again: {needTime.Ms} ms; {Work(needWork)}");
            Say($"    drink lookups run again: {lookTime.Ms} ms for {herds.Count} lookups, {seen[0]} spots read, {seen[1]} crossings tested, {withDrink} found");
            Say($"    homes and members (rest): {siteTime.Ms - routeTime.Ms - needTime.Ms} ms; {drift} herds differ when run again");
            Say($"    per herd: " + string.Join(", ", Enumerable.Range(Fallbacks.WorldKinds, Fallbacks.Kinds - Fallbacks.WorldKinds).Where(k => siteWork[k] != 0).Select(k => $"{Fallbacks.Names[k]} {F((double)siteWork[k] / Math.Max(1, herds.Count))}")));
            Say($"  wet cells: {wetTime.Ms} ms, {wet.Wet.Length} bytes");
            Say($"  whole plan, sites in one piece: {drinkTime.Ms + siteTime.Ms} ms wall, {drinkTime.Cpu + siteTime.Cpu} ms cpu; Build with sites in parallel: {secondTime.Ms} ms wall, {secondTime.Cpu} ms cpu, {(same ? "identical" : "DIFFERENT")}");
            Say($"  herds {herds.Count}, bodies {list.Count}: " + string.Join(", ", lib.Bodies.Select((b, k) => $"{b.Id} {perBody[k * 3]}/{perBody[k * 3 + 1]} ({perBody[k * 3 + 2]} young)")));
            Say($"  plan bytes: spawns {spawnBytes} ({Unsafe.SizeOf<CreatureSpawn>()} each), drink spots {spotBytes}, site indexes {indexBytes}, wet cells {wet.Wet.Length}, in all {spawnBytes + spotBytes + indexBytes + wet.Wet.Length}");
            int herdBytes = Unsafe.SizeOf<HerdRoute>() + Unsafe.SizeOf<HerdNeeds>() + sizeof(ulong), slim = (Unsafe.SizeOf<CreatureSpawn>() - herdBytes + sizeof(int) + 7) / 8 * 8;
            Say($"  one record per herd: {F((double)list.Count / Math.Max(1, herds.Count))} bodies per herd, route {Unsafe.SizeOf<HerdRoute>()} + needs {Unsafe.SizeOf<HerdNeeds>()} + seed 8 bytes held once, spawns {slim} each: {(long)list.Count * slim + (long)herds.Count * herdBytes} bytes in place of {spawnBytes}");
            Say($"  near: {near} sites within {F(reach)} m of the start at ({F(px)}, {F(pz)}) hold {nearSpawns} bodies");
            Say($"  per site, one thread, forward: {F(forwardMs)} ms, slowest site {F(forwardSlow)} ms with its cold drink banks; pool spots {F(poolSpotMs)} ms; {(forwardHash == planHash ? "same hash" : "DIFFERENT")}");
            Say($"  per site, one thread, scrambled: {F(scrambledMs)} ms, slowest site {F(scrambledSlow)} ms; {(scrambledHash == planHash ? "same hash" : "DIFFERENT")}");
            Say($"  drink banks alone, one thread: {F(bankMs)} ms for {sites} sites, slowest {F(bankSlow)} ms");
            Say($"  near first, pieces of {F(CreatureNear.PieceMs)} ms: {inner} sites wanted within {F(pad)} m, {held.Sites.Length} held with the drink ring; open {F(openMs)} ms; before the pool list {planned} planned and {waits} wait, {F(firstMs)} ms in {firstPieces} pieces, longest {F(firstLong)} ms; pool spots {F(poolPieceMs)} ms; after the pool list {F(lastMs)} ms in {lastPieces} pieces, longest {F(lastLong)} ms; {nearDiffer} rows differ from the whole plan");
            Say($"  near held: {held.Rows.Length} bodies, {held.Drinks.Length} drink spots, {held.Wet.Length} wet words, {Bytes(held)} bytes; the planner keeps drink banks of {bankSites} sites, {bankSpots} spots with the pool spots");
            Say($"  walk of {F(walkSteps * stride)} m from the start: {walkPlans} near sets planned in {F(walkMs)} ms and {walkPieces} pieces, slowest set {F(walkSlow)} ms, longest piece {F(walkLong)} ms, at most {walkBytes} bytes held");
            Say($"  whole world through pieces: {F(wholeMs)} ms in {wholePieces} pieces, longest {F(wholeLong)} ms, {Bytes(whole)} bytes held; {(wholeHash == planHash ? "same hash" : "DIFFERENT")}; wet differs on {wetDiffer} cells");
            var chosen = WorldChecks.CreatureSample(w);
            var sampled = list.Where(s => Array.BinarySearch(chosen, CreaturePlan.SiteOf(s.Id)) >= 0).ToList();
            Say($"  creature checks: {violations.Count} violations in {checkTime.Ms} ms wall, {checkTime.Cpu} ms cpu, on {chosen.Length} of {sites} sites holding {sampled.Select(s => CreaturePlan.HerdOf(s.Id)).Distinct().Count()} herds and {sampled.Count} bodies");
            Say($"  plan hash {spawnHash ^ Rng.Mix(filedHash):x16} (spawns {spawnHash:x16}, drink spots {spotHash:x16}, with site filing {filedHash:x16})");
            return same && drift == 0 && paths ? 0 : 1;
        }
    }

    public static int Run(string path, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, ObjectLibrary objects, CaveLibrary caves, CreatureLibrary lib, Action<string> say)
    {
        var w = Timed(out var loadTime, out _, () => WorldFile.Read(File.ReadAllBytes(path), biomes, materials).ReadyToPlace(objects, caves));
        var g = w.Bake?.Ground ?? throw new InvalidOperationException(path + " holds no baked ground");
        var detail = Timed(out var detailTime, out _, () => new TerrainDetail(w, g.Detail));
        var field = Timed(out var fieldTime, out _, () => new ObjectField(w, detail, g.Edits, objects, g.Discoveries).Adopt(g.Field));
        var pools = Timed(out var poolTime, out _, () => CreaturePlan.Pools(field, g.Brooks));
        var discs = Timed(out var discTime, out _, () => CreaturePlan.PoolDiscs(g.Discoveries, objects, g.Brooks));
        say($"map {Path.GetFileName(path)}: generator {WorldConfig.GeneratorVersion}, read in {loadTime.Ms} ms, terrain detail in {detailTime.Ms} ms");
        say($"  object field: {fieldTime.Ms} ms wall, {fieldTime.Cpu} ms cpu; liquid pools: {poolTime.Ms} ms wall, {poolTime.Cpu} ms cpu; pool discs: {discs.Length / 3} in {discTime.Ms} ms");
        say("  liquid pools by kind (pools, nodes sampled, wet): " + string.Join(", ", field.LiquidPools().GroupBy(p => p.Kind).OrderBy(k => k.Key).Select(k => $"{k.Key}: {k.Count()}, {k.Sum(p => (long)p.Nx * p.Nz)}, {k.Count(p => p.WetCount > 0 && !p.Leaks)}")) + $"; {pools.Length / CreaturePlan.PoolStride} serve the plan");
        var bare = Timed(out var bareTime, out _, () => new ObjectField(w, detail, g.Edits, objects, g.Discoveries));
        var cold = bare.Adopt(g.Field);
        var steps = new (string Name, Func<int> Count)[]
        {
            ("oasis records", () => cold.OasisPools().Length / ObjectField.OasisStride),
            ("oasis pools", () => cold.OasisLiquidPools().Length),
            ("cave pools", () => cold.CavePools().Length),
            ("cenote pools", () => cold.CenotePools().Length),
            ("volcano pools", () => cold.VolcanoPools().Length),
            ("spring, bog and quicksand pools with the list", () => cold.LiquidPools().Length),
        };
        var split = new List<string>();
        foreach (var step in steps)
        {
            int count = Timed(out var stepTime, out _, step.Count);
            split.Add($"{step.Name} {count} in {stepTime.Ms} / {stepTime.Cpu}");
        }
        long nodes = field.LiquidPools().Sum(p => (long)p.Nx * p.Nz);
        say($"  liquid pools by step on a second field made in {bareTime.Ms} ms before it adopts (ms wall / cpu): {string.Join(", ", split)}");
        say($"  baked, the list would hold {nodes * 5 + field.LiquidPools().Length * 61L} bytes (4 of ground and 1 of wet a node, 61 a pool); the plan's 4 floats a pool hold {pools.Length * 4} bytes");
        return detail.View.Run(new Cost { W = w, Lib = lib, Pools = pools, Discs = discs, Detail = detail, Say = say });
    }
}
