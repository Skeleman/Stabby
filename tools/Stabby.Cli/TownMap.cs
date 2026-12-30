using System.Diagnostics;
using System.Globalization;
using Stabby.Cache;
using Stabby.Content;
using Stabby.World;
using Img = (int w, int h, uint[] px);

namespace Stabby.Cli;

static class TownMap
{
    const int Small = 384, Big = 768, Strip = 16, RowPx = 12, PanelPx = 16, KeyPx = 18, Stride = 8, Picks = 6;
    const float MergeCos = 0.906f, WideCapM = 3f;
    const uint Void = 0x26262B, Sea = 0x3F78A8, Brook = 0x3565B5, Shallow = 0x9CCBE4, Crag = 0x75675A, Low = 0x7E9E60, High = 0xB7A878, Grown = 0xE4DDC6, Terrace = 0x7A5A3A, Paper = 0x9A968C;
    const uint White = 0xFFFFFF, Black = 0x101010, DirtRoad = 0x6B4A2B, TownLane = 0x3A2A1C, Plot = 0xC8542C, WallStone = 0x202020, Outline = 0xF0E060, Member = 0x1A1A1A;

    static readonly uint[] Tints = [0xE9A3A3, 0xA3C4E9, 0xB5E0A3, 0xE9D2A3, 0xC9A3E9, 0xA3E9DC, 0xE9A3CF, 0xD0E9A3, 0xA3A9E9, 0xE9BBA3, 0xA3E9B4, 0xDCA3E9];
    static readonly (string Name, float M, float Px, uint C, string Key)[] Look =
    [
        ("spine", 7f, 3f, 0x101010, "SPINE (FIRST MAIN STREET)"),
        ("main", 6f, 2.4f, 0x5A3A1E, "MAIN STREET"),
        ("ring", 5f, 2f, 0xE07010, "RING"),
        ("cross", 4f, 1.6f, 0x505050, "BLOCK STREET"),
        ("lane", 2.5f, 1.6f, 0x7030B0, "LANE (NO ROAD BED FITS)"),
        ("stair", 2.5f, 1.6f, 0xD02020, "STAIRS (NO LANE BED FITS)"),
        ("bridge", 6f, 2.4f, 0xFFFFFF, "BRIDGE OR FORD"),
        ("waterside", 6f, 2.4f, 0x1040D0, "WATER STREET"),
    ];
    static readonly StreetClass[] Order = [StreetClass.Cross, StreetClass.Ring, StreetClass.Main, StreetClass.Spine, StreetClass.Lane, StreetClass.Stair, StreetClass.Bridge, StreetClass.Waterside];
    const int Mid = 512, Wide = 1024, MostPx = 4096, EdgeCells = 8;
    const float RoofShare = 0.707f, WallM = 0.6f;
    const uint Lot = 0x4A4A44, Yard = 0xD8D2BC, CutWall = 0x101010, FillWall = 0xF4F4F4, Gold = 0xFFD21E, Quayside = 0xB08D57, Landing = 0xC2185B;
    static readonly uint[] Roofs = [0xB23A24, 0x2F62A8, 0xE0A810, 0x7A3FA0, 0x1E8C6A, 0xC05A9A];
    static readonly uint[] Hatches = [Lot, 0x1C4FD0, 0xB01818, 0x8A2BE2, 0x101010, Lot, 0xD2691E];
    static readonly int[] Limits = [Fallbacks.StreetRaster, Fallbacks.StreetArrivals, Fallbacks.StreetTries, Fallbacks.QuarterStreets, Fallbacks.TownQuarters];

    sealed class Site
    {
        public required string Name;
        public required GeneratedWorld W;
        public required TerrainDetail Detail;
        public required RiverGrid Rivers;
        public required RoadSegment[] Roads;
        public required float[] Arrivals;
        public required ObjectField Proof;
        public required ObjectLibrary Lib;
        public TownPlan? Stored;
        public string Note = "";
        public ulong Key;
        public float X, Z;
        public int Tier;
        public TownWater Water;
    }

    sealed class Laid
    {
        public required Site S;
        public required TownStreetPlan P;
        public float Lo, Hi;
        public string Row = "", Built = "";
        public TownPlotPlan Plots = new();
        public TownPlan? Shore;
    }

    sealed class Seen
    {
        public required GeneratedWorld W;
        public required TerrainDetail Detail;
        public required RiverGrid Rivers;
        public required RoadSegment[] Roads;
        public required ObjectField Proof;
        public required ObjectLibrary Lib;
        public List<Site> Towns = [];
        public Site? City;
        public int Plans;
    }

    public static int Run(string map, string dir, float degrees, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, ObjectLibrary objects, CaveLibrary caves, Action<string> say)
    {
        Directory.CreateDirectory(dir);
        say("streets: " + string.Join(", ", Look.Select(l => $"{l.Name} #{l.C:X6}")));
        int bad = 0;
        var boxes = new List<Laid>();
        var sized = new List<Laid>();
        Laid Keep(Laid l)
        {
            sized.Add(l);
            return l;
        }
        for (int tier = 0; tier < TownGround.Tiers.Length; tier++) boxes.Add(Keep(Lay(Box(tier, degrees, 0f, biomes, materials, caves), say, ref bad)));
        var pairs = new List<Img> { Duo(boxes[2], Small, $"GENTLE TOWN (SANDBOX, {degrees:F0} DEG)") };
        var rows = new List<Img>();
        if (!File.Exists(map)) say($"no baked map at {map}: real sites left out");
        else
        {
            var seen = Real(map, biomes, materials, objects, caves, say);
            var table = new List<string>
            {
                $"SEED {seen.W.Config.Seed}, SIZE {seen.W.Config.Size}: BUILDABLE GROUND A STREET CAN REACH AT A SENSIBLE COST, M2",
                "",
                $"{"SITE",-22}{"TIER",-9}{"WANTED",8}{"NO WALL",9}{"CAP 1.5",9}{"CAP 3.0",9}{"HILL 1.5",10}{"HILL 3.0",10}",
            };
            foreach (var s in seen.Towns) table.Add(Areas(s));
            if (seen.Towns.FirstOrDefault(s => s.Tier == 0) is { } hamlet) pairs.Add(Duo(Keep(Lay(hamlet, say, ref bad)), Small, "REAL HAMLET"));
            if (seen.Towns.FirstOrDefault(s => s.Tier == 2) is { } town) pairs.Add(Duo(Keep(Lay(town, say, ref bad)), Small, "REAL TOWN"));
            if (seen.City != null)
            {
                table.Add(Areas(seen.City));
                rows.Add(Duo(Keep(Lay(seen.City, say, ref bad)), Big, "CAPITAL SITE PLANNED AS A CITY"));
            }
            var best = Best(seen, say);
            if (best != null)
            {
                table.Add(Areas(best));
                table.AddRange(
                [
                    "",
                    "EACH ROW COUNTS INSIDE THE SEARCH DISC OF ITS TIER.",
                    "NO WALL: THE GROUND UNDER A HOUSE SEAT SPANS UP TO 1.0 M.",
                    "CAP 1.5: A PLOT FITS UNDER THE PAD CAP OF TODAY (SPAN UP TO 2.6 M).",
                    "CAP 3.0: THE SAME IF THE CAP WERE 3 M (SPAN UP TO 5.6 M). A COUNT ONLY.",
                    "HILL: SHARE OF THE DRY GROUND THAT NEEDS A WALL WHERE A PLOT FITS UNDER THAT CAP",
                    "(- = LESS THAN ONE LOT OF SUCH GROUND).",
                    "",
                    $"BEST CITY SITE: THE BEST OF {Picks} PLACES RANKED BY A COARSE COUNT OF GENTLE GROUND,",
                    "THEN MEASURED WITH THE SAME REACH AS THE OTHER ROWS.",
                ]);
                rows.Add(Beside(Labelled(Left(Keep(Lay(best, say, ref bad)), Big), (6, "BEST CITY SITE: NEW PLAN")), Panel(Big, Big + Strip, table)));
            }
            foreach (string line in table) say(line);
        }
        say($"{"SITE",-24}{"WANTED",9}{"USED",9}{"EXTENT",9}{"OUTLINE",9}{"GENTLE",7}{"SLOPE",7}{"STEEP",7}{"MS",7}  (M2; STREET M PER HA OF EXTENT)");
        foreach (var l in sized) say(l.Row);
        pairs.Add(Key(2 * Small, Small + Strip));
        for (int k = pairs.Count - 2 + pairs.Count % 2; k >= 0; k -= 2) rows.Insert(0, k + 1 < pairs.Count ? Beside(pairs[k], pairs[k + 1]) : pairs[k]);
        var sheet = Fill(4 * Small, rows.Sum(r => r.h), Void);
        int top = 0;
        foreach (var r in rows)
        {
            Blit(sheet, r, 0, top);
            top += r.h;
        }
        string path = Path.Combine(dir, "sheet.png");
        Png.Write(path, sheet.w, sheet.h, sheet.px);
        say($"{path} {sheet.w}x{sheet.h}");
        var lines = new List<string> { $"{"SITE",-24}{"PLOTS",6}{"BUILT",7}{"WANTED",7}{"WATER",7}{"SLOPE",7}{"DEPTH",7}{"NO FIT",7}{"PAD",7}{"SPARE",7}{"LEVELLED",9}{"WALLED",8}{"MS",8}" };
        lines.AddRange(sized.Select(l => l.Built));
        lines.AddRange(
        [
            "",
            "WATER, SLOPE, DEPTH, NO FIT, PAD: EMPTY PLOTS BY REASON. SLOPE: CLIFF UNDER THE PLOT. PAD: NO PAD WITHIN THE LEVELLING CAP.",
            "SPARE: FITS, BEYOND ITS BLOCK'S SHARE OF THE WANTED NUMBER.",
            "LEVELLED: SHARE OF BUILDINGS WHOSE PAD MOVES THE GROUND OVER 0.15 M WITHOUT A WALL.",
            "WALLED: SHARE WITH A RETAINING WALL OR BANK ON SOME SIDE. MS: STREETS, PLOTS AND PADS.",
        ]);
        foreach (string line in lines) say(line);
        var kinds = sized.SelectMany(l => l.Plots.Buildings.Select(o => l.S.Lib.Objects[o.Def].Id)).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList();
        string Title(Laid l) => $"{l.S.Name.ToUpperInvariant()}: {l.Plots.Buildings.Count} OF {TownGround.Tiers[l.S.Tier].Buildings}";
        var small = sized.Where(l => l.S.Tier < 3 && (boxes.Contains(l) || l.S.Tier == 2)).Select(l => Labelled(Plots(l, Mid, kinds), (6, Title(l)))).ToList();
        var large = sized.Where(l => l.S.Tier == 3).Select(l => Labelled(Plots(l, Wide, kinds), (6, Title(l)))).ToList();
        large.Insert(Math.Min(1, large.Count), PlotKey(Wide, Wide + Strip, kinds, lines));
        var tiers = new List<Img>();
        for (int k = 0; k < small.Count; k += 4) tiers.Add(small.Skip(k).Take(4).Aggregate(Beside));
        for (int k = 0; k < large.Count; k += 2) tiers.Add(large.Skip(k).Take(2).Aggregate(Beside));
        var built = Fill(4 * Mid, tiers.Sum(r => r.h), Void);
        top = 0;
        foreach (var r in tiers)
        {
            Blit(built, r, 0, top);
            top += r.h;
        }
        path = Path.Combine(dir, "plots.png");
        Png.Write(path, built.w, built.h, built.px);
        say($"{path} {built.w}x{built.h}");
        return bad;
    }

    static readonly (TownWater Water, int Tier)[] Waters = [(TownWater.Sea, 2), (TownWater.Lake, 2), (TownWater.River, 2), (TownWater.Sea, 1), (TownWater.Lake, 1), (TownWater.River, 1)];

    public static int Shores(string dir, string only, float degrees, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, CaveLibrary caves, Action<string> say)
    {
        Directory.CreateDirectory(dir);
        int bad = 0;
        var sites = new List<Laid>();
        foreach (var (water, tier) in Waters)
        {
            if (only != "all" && !string.Equals(only, water.ToString(), StringComparison.OrdinalIgnoreCase)) continue;
            var clock = Stopwatch.StartNew();
            var box = Box(tier, degrees, 0f, biomes, materials, caves, water);
            say($"{box.Name}: ground in {clock.ElapsedMilliseconds} ms");
            sites.Add(Lay(box, say, ref bad));
        }
        var kinds = sites.SelectMany(l => l.Plots.Buildings.Select(o => l.S.Lib.Objects[o.Def].Id)).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList();
        var tiles = sites.Select(l => Labelled(Plots(l, Mid, kinds), (6, $"{l.S.Name.ToUpperInvariant()}: {l.Plots.Buildings.Count} OF {TownGround.Tiers[l.S.Tier].Buildings}"))).ToList();
        int across = tiles.Count / 2;
        var sheet = Fill(across * Mid, 2 * tiles[0].h, Void);
        for (int row = 0; row < 2; row++) Blit(sheet, tiles.Skip(across * row).Take(across).Aggregate(Beside), 0, row * tiles[0].h);
        string path = Path.Combine(dir, only == "all" ? "water.png" : $"water-{only}.png");
        Png.Write(path, sheet.w, sheet.h, sheet.px);
        say($"{path} {sheet.w}x{sheet.h}");
        return bad;
    }

    static Site Box(int tier, float degrees, float turn, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, CaveLibrary caves, TownWater water = TownWater.Corner)
    {
        Site? site = null;
        foreach (bool only in new[] { true, false })
        {
            var lib = ContentLoader.LoadObjects(CacheContent.Root, biomes.Select(b => b.Id).ToList());
            if (only) lib.Towns.RemoveAll(t => t.Tier != tier);
            var w = TownGround.World(tier, degrees, turn, 1, biomes, materials, lib, caves, water);
            var detail = new TerrainDetail(w);
            var edits = Features.Place(w, detail, out _, out var sites, out var roads);
            var field = new ObjectField(w, detail, edits, lib, sites);
            TownPlan? stored = null;
            long[] hits = Fallbacks.Measure(() => stored = field.TownPlans().FirstOrDefault());
            float mid = w.Config.Size * w.Config.CellMeters * 0.5f;
            ulong key = TownStreets.Key(w, 0);
            string tried = $"{(only ? "its own tier only" : "every tier")}: {hits[Fallbacks.TownScored]} spots scored, {hits[Fallbacks.TownLaid]} laid, {hits[Fallbacks.TownSpots] + hits[Fallbacks.TownTries]} given up";
            site = new Site
            {
                Name = "box-" + (water == TownWater.Corner ? "" : water.ToString().ToLowerInvariant() + "-") + TownGround.Tiers[tier].Name, W = w, Detail = detail, Rivers = field.Rivers, Roads = roads, Stored = stored, Proof = ObjectField.WithoutTowns(w, detail, edits, lib, sites, field.CachesWithoutChunks()), Lib = lib,
                Note = site == null ? tried : site.Note + "; " + tried, Key = key, X = mid, Z = mid, Tier = tier, Water = water, Arrivals = TownGround.Arrivals(key, tier, turn, water),
            };
            if (stored != null) break;
        }
        return site!;
    }

    static Seen Real(string map, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, ObjectLibrary objects, CaveLibrary caves, Action<string> say)
    {
        var w = WorldFile.Read(File.ReadAllBytes(map), biomes, materials).ReadyToPlace(objects, caves);
        var g = w.Bake?.Ground ?? throw new InvalidOperationException(map + " holds no baked ground");
        var detail = new TerrainDetail(w, g.Detail);
        var field = new ObjectField(w, detail, g.Edits, objects, g.Discoveries).Adopt(g.Field);
        var seen = new Seen { W = w, Detail = detail, Rivers = field.Rivers, Roads = g.Field.Roads, Plans = g.Field.Plans.Length, Proof = ObjectField.WithoutTowns(w, detail, g.Edits, objects, g.Discoveries, g.Field), Lib = objects };
        say($"seed {w.Config.Seed}: " + string.Join(", ", TownGround.Tiers.Select((t, k) => $"{g.Field.Plans.Count(q => q.Tier == k)} {t.Name}")) + " plans");
        foreach (var s in g.Field.Plans.OrderByDescending(p => p.Tier).GroupBy(field.TownStyle))
            say($"{Structures.StyleIds[s.Key]} style: " + string.Join(", ", s.Select(p => string.Create(CultureInfo.InvariantCulture, $"{TownGround.Tiers[p.Tier].Name} {p.X:F0},{p.Z:F0}"))));
        Site At(TownPlan p, int tier, string name, string note) => new()
        {
            Name = name, W = w, Detail = detail, Rivers = field.Rivers, Roads = g.Field.Roads, Stored = p, Note = note, Proof = seen.Proof, Lib = objects,
            Key = TownStreets.Key(w, p.Landmark), X = p.X, Z = p.Z, Tier = tier, Arrivals = Bearings(p.X, p.Z, p.Ux, p.Uz, g.Field.Roads, TownStreets.BandM(TownGround.Tiers[tier].Buildings)),
        };
        var count = new int[TownGround.Tiers.Length];
        foreach (var p in g.Field.Plans.OrderBy(q => q.Tier))
            seen.Towns.Add(At(p, p.Tier, $"seed{w.Config.Seed}-{TownGround.Tiers[p.Tier].Name}" + (count[p.Tier]++ > 0 ? "-" + count[p.Tier] : ""), ""));
        var city = g.Field.Plans.FirstOrDefault(q => q.Tier == 3) ?? g.Field.Plans.FirstOrDefault(q => q.Rank == TownPlan.Capital);
        if (city != null) seen.City = At(city, 3, $"seed{w.Config.Seed}-capital-as-city", city.Tier == 3 ? "" : $"no city plan in this world: the city row is laid on its capital, a {TownGround.Tiers[city.Tier].Name}");
        return seen;
    }

    static float[] Bearings(float px, float pz, float ux, float uz, RoadSegment[] roads, float band)
    {
        var found = new List<float>();
        foreach (var r in roads)
        {
            if (r.Kind == RoadSegment.Lane) continue;
            float ax = r.X0 - px, az = r.Z0 - pz, bx = r.X1 - px, bz = r.Z1 - pz;
            float da = MathF.Sqrt(ax * ax + az * az), db = MathF.Sqrt(bx * bx + bz * bz);
            if (da < band == db < band) continue;
            float t = (band - da) / (db - da), x = ax + (bx - ax) * t, z = az + (bz - az) * t, l = MathF.Sqrt(x * x + z * z);
            if (l < 1e-3f) continue;
            x /= l; z /= l;
            bool merged = false;
            for (int k = 0; k < found.Count; k += 2) merged |= found[k] * x + found[k + 1] * z > MergeCos;
            if (merged) continue;
            found.Add(x); found.Add(z);
        }
        if (found.Count == 0) found.AddRange([ux, uz, -ux, -uz]);
        return found.ToArray();
    }

    static int Bed(StreetClass k) => k == StreetClass.Lane ? 1 : k == StreetClass.Stair ? 2 : k == StreetClass.Bridge ? 3 : 0;

    static string Areas(Site s)
    {
        var t = TownGround.Tiers[s.Tier];
        var now = TownStreets.Reach(s.W, s.Detail, s.Rivers, s.Key, s.X, s.Z, t.Buildings, s.Arrivals);
        var wide = TownStreets.Reach(s.W, s.Detail, s.Rivers, s.Key, s.X, s.Z, t.Buildings, s.Arrivals, WideCapM);
        float hill = now.LandM2 - now.EasyM2;
        string Share(TownSiteGround g) => hill < TownStreets.LotM2 ? "-" : $"{100f * (g.PlotM2 - g.EasyM2) / hill:F0} %";
        return $"{s.Name,-22}{t.Name,-9}{t.Buildings * TownStreets.LotM2,8:F0}{now.FlatM2,9:F0}{now.ReachedM2,9:F0}{wide.ReachedM2,9:F0}{Share(now),10}{Share(wide),10}";
    }

    static Site? Best(Seen seen, Action<string> say)
    {
        var w = seen.W;
        var city = TownGround.Tiers[3];
        int n = w.Config.Size, reach = (int)(Math.Min(TownStreets.WantedSide(city.Buildings), TownStreets.MaxSide) / 2 * TownStreets.CellM / w.Config.CellMeters);
        float cm = w.Config.CellMeters;
        var sum = new int[(n + 1) * (n + 1)];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int i = y * n + x, ok = 0;
                if (x > 0 && y > 0 && x < n - 1 && y < n - 1 && !w.Sea[i] && w.Water.Lake(i) < 0 && !w.Water.River(i) && w.HeightOf(i) > 0)
                {
                    float sx = (w.HeightOf(i + 1) - w.HeightOf(i - 1)) / (2f * cm), sz = (w.HeightOf(i + n) - w.HeightOf(i - n)) / (2f * cm);
                    if (sx * sx + sz * sz <= ObjectField.RoadGrade * ObjectField.RoadGrade) ok = 1;
                }
                sum[(y + 1) * (n + 1) + x + 1] = ok + sum[y * (n + 1) + x + 1] + sum[(y + 1) * (n + 1) + x] - sum[y * (n + 1) + x];
            }
        var spots = new List<(int Count, int X, int Y)>();
        for (int y = reach + 1; y + reach + 1 < n; y += Stride)
            for (int x = reach + 1; x + reach + 1 < n; x += Stride)
                spots.Add((sum[(y + reach + 1) * (n + 1) + x + reach + 1] - sum[(y - reach) * (n + 1) + x + reach + 1] - sum[(y + reach + 1) * (n + 1) + x - reach] + sum[(y - reach) * (n + 1) + x - reach], x, y));
        spots.Sort((a, b) => b.Count != a.Count ? b.Count.CompareTo(a.Count) : (a.Y * n + a.X).CompareTo(b.Y * n + b.X));
        var picked = new List<(int Count, int X, int Y)>();
        foreach (var s in spots)
        {
            if (picked.Count == Picks) break;
            if (picked.All(p => Math.Abs(p.X - s.X) >= reach || Math.Abs(p.Y - s.Y) >= reach)) picked.Add(s);
        }
        Site? best = null;
        float most = -1f;
        ulong key = TownStreets.Key(w, seen.Plans);
        foreach (var s in picked)
        {
            float x = (s.X + 0.5f) * cm, z = (s.Y + 0.5f) * cm;
            float[] arrivals = Bearings(x, z, 1f, 0f, seen.Roads, TownStreets.BandM(city.Buildings));
            var got = TownStreets.Reach(w, seen.Detail, seen.Rivers, key, x, z, city.Buildings, arrivals);
            say($"city candidate at {x:F0}, {z:F0}: {s.Count * cm * cm:F0} m2 of stored ground under road grade in its square, reached {got.ReachedM2:F0} m2, no wall {got.FlatM2:F0} m2");
            if (got.ReachedM2 <= most) continue;
            most = got.ReachedM2;
            best = new Site { Name = $"seed{w.Config.Seed}-best-city", W = w, Detail = seen.Detail, Rivers = seen.Rivers, Roads = seen.Roads, Proof = seen.Proof, Lib = seen.Lib, Key = key, X = x, Z = z, Tier = 3, Arrivals = arrivals, Note = "no town stands here today" };
        }
        return best;
    }

    static Laid Lay(Site s, Action<string> say, ref int bad)
    {
        var row = TownGround.Tiers[s.Tier];
        TownStreetPlan? made = null;
        long[] hits = [];
        double ms = double.MaxValue;
        for (int run = 0; run < (s.Tier < 3 ? 3 : 1); run++)
        {
            var clock = Stopwatch.StartNew();
            hits = Fallbacks.Measure(() => made = TownStreets.Plan(s.W, s.Detail, s.Rivers, s.Key, s.X, s.Z, row.Buildings, row.Rings, s.Arrivals, front: s.Lib.Towns.First(d => d.Tier == s.Tier).Waterfront));
            ms = Math.Min(ms, clock.Elapsed.TotalMilliseconds);
        }
        var p = made!;
        var faults = TownStreetChecks.Faults(p, s.Detail);
        if (faults.Count > 0) bad++;
        float[] metres = new float[Look.Length], mains = new float[Look.Length], inner = new float[Look.Length];
        int changes = 0, bends = 0;
        float turn = 0f;
        for (int k = 0; k < p.Streets; k++)
        {
            bool main = p.Role[k] == StreetClass.Spine || p.Role[k] == StreetClass.Main;
            for (int i = p.StreetStart[k]; i + 1 < p.StreetStart[k + 1]; i++)
            {
                float m = p.SegmentM(i);
                metres[(int)p.SegClass[i]] += m;
                if (main) mains[(int)p.SegClass[i]] += m;
                else if (p.StreetQuarter[k] >= 0) inner[(int)p.SegClass[i]] += m;
                if (!main || i == p.StreetStart[k]) continue;
                if (Bed(p.SegClass[i]) != Bed(p.SegClass[i - 1])) changes++;
                float ax = p.Points[2 * i] - p.Points[2 * i - 2], az = p.Points[2 * i + 1] - p.Points[2 * i - 1], bx = p.Points[2 * i + 2] - p.Points[2 * i], bz = p.Points[2 * i + 3] - p.Points[2 * i + 1];
                float bend = MathF.Abs(MathF.Atan2(ax * bz - az * bx, ax * bx + az * bz)) * 180f / MathF.PI;
                turn += bend;
                if (bend > 20f) bends++;
            }
        }
        int land = 0;
        var blocks = new HashSet<int>();
        float lo = float.MaxValue, hi = float.MinValue;
        int[] kinds = new int[6], town = new int[4];
        for (int c = 0; c < p.Kind.Length; c++)
        {
            kinds[p.Kind[c]]++;
            if (p.Kind[c] != TownStreetPlan.Land && p.Kind[c] != TownStreetPlan.Cliff && p.Kind[c] != TownStreetPlan.Ford) continue;
            land++;
            lo = Math.Min(lo, p.Height[c]); hi = Math.Max(hi, p.Height[c]);
            if (p.Block[c] >= 0) blocks.Add(p.Quarter[c] * 65536 + p.Block[c]);
            if (p.Extent[c]) town[p.Plot[c] == TownStreetPlan.NoPlot ? 2 : p.Block[c] < 0 ? 3 : p.Plot[c] == TownStreetPlan.FlatPlot ? 0 : 1]++;
        }
        float cell = p.CellM * p.CellM, mainM = mains.Sum(), innerM = inner.Sum();
        say($"{s.Name}: {row.Buildings} buildings, raster {p.Side}x{p.Side} = {p.RasterCells} cells, {p.RasterBytes} bytes, {ms:F0} ms, {p.Streets} streets, {p.Edges.Length} edges, {p.Quarters} quarters, built {p.BuiltM2:F0} of {p.WantedM2:F0} m2 (reached {p.ReachedM2:F0}, no wall {p.FlatM2:F0}), relief {(land > 0 ? hi - lo : 0f):F0} m, {s.Arrivals.Length / 2} arrivals");
        say("  metres: " + string.Join(", ", Look.Select((l, k) => $"{l.Name} {metres[k]:F0}")) + "; limits hit: " + string.Join(", ", Limits.Select(k => $"{Fallbacks.BakeNames[k - Fallbacks.Kinds]} {hits[k]}")));
        say($"  main streets: {mainM:F0} m, lane {mains[(int)StreetClass.Lane]:F0}, stair {mains[(int)StreetClass.Stair]:F0}, bed changes {changes}, bends over 20 deg {bends}, turn {(mainM > 0f ? 100f * turn / mainM : 0f):F0} deg per 100 m; block streets: {innerM:F0} m, lane {inner[(int)StreetClass.Lane]:F0}, stair {inner[(int)StreetClass.Stair]:F0}");
        say($"  cells: land {kinds[TownStreetPlan.Land]}, wet {kinds[TownStreetPlan.Wet]}, river {kinds[TownStreetPlan.River]}, ford {kinds[TownStreetPlan.Ford]}, cliff {kinds[TownStreetPlan.Cliff]}; {blocks.Count} blocks; town ground: {town[0] * cell:F0} m2 no wall, {town[1] * cell:F0} m2 levelled, {town[2] * cell:F0} m2 not buildable, {town[3] * cell:F0} m2 buildable under a street or outside a block");
        string[] size = Size(p);
        foreach (string line in size.Skip(1)) say(line);
        say(Lattice(s, p));
        say((s.Stored == null ? "  in the world: no plan" : $"  in the world: tier {s.Stored.Tier}, radius {s.Stored.Radius:F0} m, {s.Stored.Members.Count} members, {s.Stored.Plots.Length} plots, {s.Stored.Lanes.Length / 4} lanes") + (s.Note.Length > 0 ? $" ({s.Note})" : ""));
        say($"  faults: {faults.Count}" + (faults.Count > 0 ? " - " + string.Join("; ", faults.Take(4)) : ""));
        var laid = new Laid { S = s, P = p, Lo = lo, Hi = hi, Row = $"{s.Name,-24}{size[0]}{ms,7:F0}" };
        Seat(laid, ms, say, ref bad);
        return laid;
    }

    static void Seat(Laid l, double streetMs, Action<string> say, ref int bad)
    {
        var s = l.S;
        var t = s.Lib.Towns.First(d => d.Tier == s.Tier);
        int wanted = TownGround.Tiers[s.Tier].Buildings;
        var clock = Stopwatch.StartNew();
        var plots = TownPlots.Cut(l.P, TownPlots.Key(s.W, s.Key), s.Proof.StreetKit(l.P, t), TownGround.Tiers[s.Tier].Rings, wanted, s.Proof.Stands(l.P, t));
        double cutMs = clock.Elapsed.TotalMilliseconds;
        clock.Restart();
        s.Proof.SeatPlots(l.P, plots, t);
        double seatMs = clock.Elapsed.TotalMilliseconds;
        var faults = TownStreetChecks.PlotFaults(l.P, plots, s.Proof, TownPlots.Least(plots.Wanted), TownPlots.Most(plots.Wanted));
        if (faults.Count > 0) bad++;
        int[] why = plots.Reasons();
        int built = plots.Buildings.Count;
        string Share(int n) => built > 0 ? $"{100f * n / built:F0} %" : "-";
        TownStreets.DropIdle(l.P, plots);
        l.Plots = plots;
        if (s.Water != TownWater.Corner)
        {
            l.Shore = ObjectField.StreetTown(l.P, s.Detail, s.Lib, s.Lib.Towns.IndexOf(t), 0);
            clock.Restart();
            s.Proof.Settle(l.P, l.Shore, plots);
            var bank = l.Shore.Plots.Where(q => q.Bank).ToArray();
            say($"  water edge: {bank.Length} pads, {bank.Sum(q => MathF.Sqrt((q.Bx - q.Ax) * (q.Bx - q.Ax) + (q.Bz - q.Az) * (q.Bz - q.Az))):F0} m long, {(bank.Length > 0 ? bank.Average(q => 2f * q.W) : 0f):F1} m deep, {bank.Count(q => Sides(q).Any(e => e.Cut || e.Fill))} walled; {l.Shore.Works.Count} quay; settled in {clock.Elapsed.TotalMilliseconds:F0} ms");
        }
        l.Built = $"{s.Name,-24}{plots.Plots.Length,6}{built,7}{wanted,7}{why[TownPlot.Water],7}{why[TownPlot.Slope],7}{why[TownPlot.Shallow],7}{why[TownPlot.NoFit],7}{why[TownPlot.NoPad],7}{why[TownPlot.Spare],7}{Share(plots.Levelled),9}{Share(plots.Walled),8}{streetMs + cutMs + seatMs,8:F0}";
        say($"  plots: {plots.Plots.Length} in {plots.Blocks.Length} blocks, {built} buildings of {wanted} wanted, landmark {(plots.Landmark >= 0 && plots.Plots[plots.Landmark].Building >= 0 ? "built" : plots.Landmark >= 0 ? "plot empty" : "no plot")}; cut {cutMs:F0} ms, seat and level {seatMs:F0} ms; pads {plots.Padded}, levelled {plots.Levelled}, walled {plots.Walled}");
        say($"  empty plots: " + string.Join(", ", TownPlot.ReasonNames.Select((n, k) => $"{n} {why[k]}").Skip(1)) + $"; limits hit: plot cap {plots.Capped}, claim tries {plots.ClaimMisses}, pad failed {plots.PadFails}, dropped after seating {plots.Dropped}");
        if (s.Water != TownWater.Corner)
        {
            var faced = plots.Plots.Where(q => q.Edge >= 0 && l.P.Edges[q.Edge].Class == StreetClass.Waterside).ToArray();
            say($"  water street plots: {faced.Count(q => q.Building >= 0)} built of {faced.Length}: " + string.Join(", ", TownPlot.ReasonNames.Select((n, k) => $"{n} {faced.Count(q => q.Reason == k)}")));
        }
        say($"  plot faults: {faults.Count}" + (faults.Count > 0 ? " - " + string.Join("; ", faults.Take(4)) : ""));
    }

    static IEnumerable<PadSide> Sides(FeatureEdit pad) => Enumerable.Range(0, 4).Select(k => PadSide.Of(pad, k));

    static int Band(float grade) => grade <= TownStreets.GentleGrade ? 0 : grade <= ObjectField.RoadGrade ? 1 : 2;

    static string[] Size(TownStreetPlan p)
    {
        int side = p.Side, n = side * side;
        float cell = p.CellM * p.CellM;
        int[] ground = new int[3], used = new int[3], within = new int[4];
        float[] metres = new float[3];
        var grade = new float[n];
        var from = new float[n];
        var far = new List<float>();
        var near = new List<float>();
        double sx = 0.0, sz = 0.0, sxx = 0.0, szz = 0.0, sxz = 0.0, cost = 0.0, costLeft = 0.0;
        for (int c = 0; c < n; c++)
        {
            int k = c % side, l = c / side;
            if (k > 0 && l > 0 && k < side - 1 && l < side - 1)
            {
                float dx = p.Height[c + 1] - p.Height[c - 1], dz = p.Height[c + side] - p.Height[c - side];
                grade[c] = MathF.Sqrt(dx * dx + dz * dz) / (2f * p.CellM);
            }
            float x = p.OriginX + (k + 0.5f) * p.CellM - p.X, z = p.OriginZ + (l + 0.5f) * p.CellM - p.Z;
            from[c] = MathF.Sqrt(x * x + z * z);
            if (p.Kind[c] == TownStreetPlan.Land && p.Plot[c] != TownStreetPlan.NoPlot) near.Add(from[c]);
            if (!p.Extent[c]) continue;
            sx += x; sz += z; sxx += x * x; szz += z * z; sxz += x * z;
            ground[Band(grade[c])]++;
            if (p.Plot[c] != TownStreetPlan.NoPlot) used[Band(grade[c])]++;
            far.Add(from[c]);
        }
        float mainIn = 0f, mainOut = 0f;
        for (int k = 0; k < p.Streets; k++)
        {
            bool main = p.Role[k] == StreetClass.Spine || p.Role[k] == StreetClass.Main;
            for (int i = p.StreetStart[k]; i + 1 < p.StreetStart[k + 1]; i++)
            {
                int c = p.CellAt(0.5f * (p.Points[2 * i] + p.Points[2 * i + 2]), 0.5f * (p.Points[2 * i + 1] + p.Points[2 * i + 3]));
                bool inside = c >= 0 && p.Extent[c];
                float m = p.SegmentM(i);
                if (inside) metres[Band(grade[c])] += m;
                if (main && inside) mainIn += m;
                else if (main) mainOut += m;
            }
        }
        var seen = new bool[n];
        var stack = new Stack<int>();
        int parts = 0, most = 0, open = 0;
        for (int pass = 0; pass < 2; pass++)
            for (int first = 0; first < n; first++)
            {
                bool edge = first % side == 0 || first / side == 0 || first % side == side - 1 || first / side == side - 1;
                if (seen[first] || (pass == 0 ? p.Extent[first] || !edge : !p.Extent[first])) continue;
                int count = 0;
                seen[first] = true;
                stack.Push(first);
                while (stack.Count > 0)
                {
                    int c = stack.Pop();
                    count++;
                    for (int d = 0; d < 4; d++)
                    {
                        int nb = d == 0 ? c - 1 : d == 1 ? c + 1 : d == 2 ? c - side : c + side;
                        if (nb < 0 || nb >= n || (d < 2 && nb / side != c / side) || seen[nb] || p.Extent[nb] != p.Extent[first]) continue;
                        seen[nb] = true;
                        stack.Push(nb);
                    }
                }
                if (pass == 0) open += count;
                else
                {
                    parts++;
                    most = Math.Max(most, count);
                }
            }
        far.Sort();
        near.Sort();
        int all = far.Count, built = used.Sum(), want = (int)(p.WantedM2 / cell), usedIn = 0, leftIn = 0;
        double mx = sx / Math.Max(1, all), mz = sz / Math.Max(1, all), vxx = sxx / Math.Max(1, all) - mx * mx, vzz = szz / Math.Max(1, all) - mz * mz, vxz = sxz / Math.Max(1, all) - mx * mz;
        double mean = 0.5 * (vxx + vzz), spread = Math.Sqrt(0.25 * (vxx - vzz) * (vxx - vzz) + vxz * vxz);
        float longM = 2f * (float)Math.Sqrt(Math.Max(0.0, mean + spread)), shortM = 2f * (float)Math.Sqrt(Math.Max(0.0, mean - spread));
        float compact = near.Count == 0 ? 0f : near[Math.Min(near.Count - 1, want)], compact90 = near.Count == 0 ? 0f : near[Math.Min(near.Count - 1, (int)(0.9f * want))];
        float disc = MathF.Sqrt(p.WantedM2 / MathF.PI), half = all > 0 ? far[all / 2] : 0f, most90 = all > 0 ? far[(int)(0.9f * (all - 1))] : 0f, last = all > 0 ? far[all - 1] : 0f;
        for (int c = 0; c < n; c++)
            if (from[c] <= most90)
            {
                if (p.Kind[c] == TownStreetPlan.Land && p.Plot[c] != TownStreetPlan.NoPlot && from[c] > 0f && !float.IsPositiveInfinity(p.Reach[c]))
                {
                    if (p.Extent[c]) { cost += p.Reach[c] / from[c]; usedIn++; }
                    else { costLeft += p.Reach[c] / from[c]; leftIn++; }
                }
                within[p.Kind[c] != TownStreetPlan.Land && p.Kind[c] != TownStreetPlan.Cliff && p.Kind[c] != TownStreetPlan.Ford ? 3 : p.Plot[c] == TownStreetPlan.NoPlot ? 2 : p.Extent[c] ? 0 : 1]++;
            }
        float inside90 = Math.Max(1, within.Sum()), flatHa = ground[0] * cell / 10000f, slopeHa = (ground[1] + ground[2]) * cell / 10000f, steepHa = ground[2] * cell / 10000f;
        float flat = flatHa > 0f ? metres[0] / flatHa : 0f, slope = slopeHa > 0f ? (metres[1] + metres[2]) / slopeHa : 0f, steep = steepHa > 0f ? metres[2] / steepHa : 0f;
        return
        [
            $"{p.WantedM2,9:F0}{built * cell,9:F0}{all * cell,9:F0}{(n - open) * cell,9:F0}{flat,7:F0}{slope,7:F0}{steep,7:F0}",
            $"  size: wanted {p.WantedM2:F0} m2, used {built * cell:F0} ({(p.WantedM2 > 0f ? 100f * built * cell / p.WantedM2 : 0f):F0} %), extent {all * cell:F0} (not buildable {(all - built) * cell:F0}), outline with its holes {(n - open) * cell:F0}; {parts} parts, {(all - most) * cell:F0} m2 outside the largest; main streets {mainIn:F0} m inside the extent, {mainOut:F0} m outside" + (built * cell < 0.9f * p.WantedM2 ? $"; STAYS SMALLER THAN WANTED: plots fit on {p.ReachedM2:F0} m2 of the ground in reach" : ""),
            $"  reach: a disc of the wanted land {disc:F0} m, half the extent within {half:F0} m, nine tenths within {most90:F0} m, farthest {last:F0} m; inside the nine tenths: {100f * within[0] / inside90:F0} % used, {100f * within[1] / inside90:F0} % buildable and left, {100f * within[2] / inside90:F0} % no plot fits, {100f * within[3] / inside90:F0} % water or off the map",
            $"  shape: the nearest buildable ground holds the wanted land within {compact:F0} m (nine tenths within {compact90:F0} m); the extent is {longM:F0} m by {shortM:F0} m across its long and short axis, centre of area {Math.Sqrt(mx * mx + mz * mz):F0} m from the town centre; street travel per metre from the centre: {(usedIn > 0 ? cost / usedIn : 0.0):F2} on used ground, {(leftIn > 0 ? costLeft / leftIn : 0.0):F2} on buildable ground left inside the nine tenths",
            $"  streets per hectare of extent: gentle (to {TownStreets.GentleGrade:F2}) {flat:F0} m on {flatHa:F1} ha, steeper {slope:F0} m on {slopeHa:F1} ha, of that over {ObjectField.RoadGrade:F2} {steep:F0} m on {steepHa:F1} ha; used ground: gentle {used[0] * cell:F0}, to {ObjectField.RoadGrade:F2} {used[1] * cell:F0}, steeper {used[2] * cell:F0} m2",
        ];
    }

    static string Lattice(Site s, TownStreetPlan p)
    {
        float cm = s.W.Config.CellMeters, worldM = s.W.Config.Size * cm, far = (p.Side / 2 + 1) * p.CellM;
        var ms = new double[2];
        var reads = new int[2];
        for (int pass = 0; pass < 2; pass++)
        {
            float step = pass == 0 ? TownStreets.FineM : p.CellM, start = pass == 0 ? 0f : 0.5f * p.CellM, sum = 0f;
            int side = pass == 0 ? 2 * p.Side + 1 : p.Side;
            var clock = Stopwatch.StartNew();
            for (int l = 0; l < side; l++)
                for (int k = 0; k < side; k++)
                {
                    float x = p.OriginX + start + k * step, z = p.OriginZ + start + l * step, dx = x - p.X, dz = z - p.Z;
                    if (dx * dx + dz * dz > far * far || x < cm || z < cm || x > worldM - cm || z > worldM - cm) continue;
                    sum += s.Detail.Sample(x, z);
                    reads[pass]++;
                }
            ms[pass] = clock.Elapsed.TotalMilliseconds;
            GC.KeepAlive(sum);
        }
        return $"  2 m lattice: {reads[0]} height reads in {ms[0]:F1} ms (the 4 m cell centres alone: {reads[1]} reads in {ms[1]:F1} ms)";
    }

    static Img Left(Laid l, int tile)
    {
        var img = Ground(l.P, tile, l.Lo, l.Hi, true);
        Streets(img, l.P, tile);
        Marks(img, l.P, l.S, tile);
        return img;
    }

    static Img Duo(Laid l, int tile, string name)
    {
        var right = Ground(l.P, tile, l.Lo, l.Hi, false);
        World(right, l.P, l.S, tile);
        Marks(right, l.P, l.S, tile);
        return Labelled(Beside(Left(l, tile), right), (6, name + ": NEW PLAN"), (tile + 6, "IN THE WORLD"));
    }

    static Img Fill(int w, int h, uint c)
    {
        var img = (w, h, px: new uint[w * h]);
        Array.Fill(img.px, c);
        return img;
    }

    static Img Labelled(Img img, params (int X, string Text)[] labels)
    {
        var all = Fill(img.w, img.h + Strip, Black);
        Blit(all, img, 0, Strip);
        foreach (var l in labels) Render.Text(all, l.X, 3, 2, White, l.Text);
        return all;
    }

    static Img Panel(int w, int h, List<string> lines)
    {
        var img = Fill(w, h, Void);
        for (int k = 0; k < lines.Count; k++) Render.Text(img, 8, 8 + k * PanelPx, 2, White, lines[k]);
        return img;
    }

    static void Bar(Img img, int left, int top, int w, int h, uint c)
    {
        for (int y = Math.Max(0, top); y < Math.Min(img.h, top + h); y++)
            for (int x = Math.Max(0, left); x < Math.Min(img.w, left + w); x++) img.px[y * img.w + x] = c;
    }

    static Img Plots(Laid l, int tile, List<string> kinds)
    {
        var p = l.P;
        int i0 = p.Side, j0 = p.Side, i1 = -1, j1 = -1;
        for (int c = 0; c < p.Extent.Length; c++)
        {
            if (!p.Extent[c]) continue;
            int i = c % p.Side, j = c / p.Side;
            i0 = Math.Min(i0, i); i1 = Math.Max(i1, i); j0 = Math.Min(j0, j); j1 = Math.Max(j1, j);
        }
        if (i1 < 0) { i0 = j0 = 0; i1 = j1 = p.Side - 1; }
        int cells = Math.Min(p.Side, Math.Max(i1 - i0, j1 - j0) + 1 + 2 * EdgeCells), full = Math.Clamp(tile * p.Side / cells, tile, MostPx);
        float s = full / (p.Side * p.CellM);
        int left = Math.Clamp((int)((i0 + i1 + 1) * 0.5f * p.CellM * s) - tile / 2, 0, full - tile), bottom = Math.Clamp((int)((j0 + j1 + 1) * 0.5f * p.CellM * s) - tile / 2, 0, full - tile);
        float U(float x) => (x - p.OriginX) * s;
        float V(float z) => (z - p.OriginZ) * s;
        var img = Ground(p, full, l.Lo, l.Hi, false);
        foreach (var g in l.Shore?.Grounds.Where(g => g.Kind == RoadSegment.Yard) ?? []) Render.Line(img, full, 1, U(g.X0), V(g.Z0), U(g.X1), V(g.Z1), Math.Max(1f, 2f * g.HalfWidth * s), Quayside);
        Streets(img, p, full);
        foreach (var q in l.Plots.Plots)
            Patch(img, full, U(q.X + 0.5f * q.Depth * q.Nx), V(q.Z + 0.5f * q.Depth * q.Nz), q, s, q.Building >= 0, q.Building < 0 && q.Reason != TownPlot.Spare, q.Landmark ? Gold : Lot, Hatches[q.Reason]);
        foreach (var q in l.Plots.Plots)
        {
            if (q.Building < 0) continue;
            float h = RoofShare * q.Br;
            uint c = Roofs[kinds.IndexOf(l.S.Lib.Objects[l.Plots.Buildings[q.Building].Def].Id) % Roofs.Length];
            Pad(img, full, U(q.Bx - q.Ux * h), V(q.Bz - q.Uz * h), U(q.Bx + q.Ux * h), V(q.Bz + q.Uz * h), Math.Max(1f, h * s), c);
            if (q.Pad < 0) continue;
            for (int side = 0; side < 4; side++)
            {
                var e = PadSide.Of(l.Plots.Pads[q.Pad], side);
                if (e.Cut || e.Fill) Render.Line(img, full, 1, U(e.X(e.Reach, e.Lo)), V(e.Z(e.Reach, e.Lo)), U(e.X(e.Reach, e.Hi)), V(e.Z(e.Reach, e.Hi)), Math.Max(1.5f, WallM * s), e.Cut ? CutWall : FillWall);
            }
        }
        if (l.Shore != null)
        {
            foreach (var e in l.Shore.Plots.Where(q => q.Bank).SelectMany(Sides).Where(e => e.Cut || e.Fill))
                Render.Line(img, full, 1, U(e.X(e.Reach, e.Lo)), V(e.Z(e.Reach, e.Lo)), U(e.X(e.Reach, e.Hi)), V(e.Z(e.Reach, e.Hi)), Math.Max(1.5f, WallM * s), e.Cut ? CutWall : FillWall);
            foreach (var q in l.Shore.Works)
            {
                var fore = System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitZ, new System.Numerics.Quaternion(q.Qx, q.Qy, q.Qz, q.Qw));
                Render.Line(img, full, 1, U(q.X - Structures.QuayLandM * fore.X), V(q.Z - Structures.QuayLandM * fore.Z), U(q.X + Structures.QuayLengthM * fore.X), V(q.Z + Structures.QuayLengthM * fore.Z), 2f * ObjectField.QuayHalfM * s, Landing);
            }
        }
        var cut = (w: tile, h: tile, px: new uint[tile * tile]);
        for (int y = 0; y < tile; y++) Array.Copy(img.px, (full - bottom - tile + y) * full + left, cut.px, y * tile, tile);
        Render.Line(cut, tile, 1, 8f, 8f, 8f + 50f * s, 8f, 4f, Black);
        Render.Line(cut, tile, 1, 9f, 8f, 7f + 50f * s, 8f, 2f, White);
        return cut;
    }

    static void Patch(Img img, int tile, float cx, float cy, in TownPlot q, float s, bool taken, bool hatched, uint edge, uint hatch)
    {
        float hu = 0.5f * q.Frontage * s, hn = 0.5f * q.Depth * s, ex = MathF.Abs(q.Ux) * hu + MathF.Abs(q.Nx) * hn, ey = MathF.Abs(q.Uz) * hu + MathF.Abs(q.Nz) * hn;
        for (int y = Math.Max(0, (int)(cy - ey)); y <= Math.Min(tile - 1, (int)(cy + ey) + 1); y++)
            for (int x = Math.Max(0, (int)(cx - ex)); x <= Math.Min(img.w - 1, (int)(cx + ex) + 1); x++)
            {
                float dx = x + 0.5f - cx, dy = y + 0.5f - cy, a = MathF.Abs(dx * q.Ux + dy * q.Uz), b = MathF.Abs(dx * q.Nx + dy * q.Nz);
                if (a > hu || b > hn) continue;
                int at = (tile - 1 - y) * img.w + x;
                if (a > hu - 1f || b > hn - 1f) img.px[at] = edge;
                else if (taken) img.px[at] = Yard;
                else if (hatched && (x + y) % 4 == 0) img.px[at] = hatch;
            }
    }

    static Img PlotKey(int w, int h, List<string> kinds, List<string> lines)
    {
        var img = Fill(w, h, Paper);
        var rows = new List<(uint C, int H, string Text)>();
        for (int k = 0; k < kinds.Count; k++) rows.Add((Roofs[k % Roofs.Length], 10, "BUILDING: " + kinds[k].ToUpperInvariant()));
        rows.AddRange(
        [
            (Yard, 10, "PLOT WITH A BUILDING"),
            (Gold, 3, "LANDMARK PLOT (OUTLINE)"),
            (Lot, 2, "SPARE PLOT (OUTLINE ONLY)"),
            (Hatches[TownPlot.Water], 10, "EMPTY, HATCHED: WATER"),
            (Hatches[TownPlot.Slope], 10, "EMPTY, HATCHED: SLOPE"),
            (Hatches[TownPlot.Shallow], 10, "EMPTY, HATCHED: TOO SHALLOW"),
            (Hatches[TownPlot.NoFit], 10, "EMPTY, HATCHED: NO MEMBER FITS"),
            (Hatches[TownPlot.NoPad], 10, "EMPTY, HATCHED: PAD OVER THE CAP"),
            (CutWall, 4, "RETAINING WALL, CUT SIDE"),
            (FillWall, 4, "RETAINING WALL, FILL SIDE"),
            (Quayside, 10, "PAVED YARD OR WATER EDGE"),
            (Landing, 6, "SEA QUAY"),
        ]);
        Render.Text(img, 8, 6, 2, Black, "PLOTS AND BUILDINGS ON THE NEW STREET PLAN. NOTHING IS STORED. BAR AT THE BOTTOM LEFT: 50 M.");
        int half = (rows.Count + 1) / 2;
        for (int k = 0; k < rows.Count; k++)
        {
            int x = k < half ? 8 : w / 2, y = 30 + k % half * KeyPx;
            Bar(img, x, y + 5 - rows[k].H / 2, 40, rows[k].H, rows[k].C);
            Render.Text(img, x + 50, y, 2, Black, rows[k].Text);
        }
        for (int k = 0; k < lines.Count; k++) Render.Text(img, 8, 50 + half * KeyPx + k * PanelPx, 2, Black, lines[k]);
        return img;
    }

    static Img Key(int w, int h)
    {
        var img = Fill(w, h, Paper);
        uint tint = Render.Mul(Tints[1], 0.9f);
        (uint C, int H, string Text)[] ground =
        [
            (tint, 10, "PLOT FITS, NO WALL (TINT = QUARTER)"),
            (Render.Lerp(tint, Terrace, 0.45f), 10, "LEVELLED PLOT, WALL UP TO 1.5 M"),
            (Render.Lerp(Low, Grown, 0.6f), 10, "IN TOWN, NOT BUILDABLE"),
            (Crag, 10, "CLIFF"),
            (Sea, 10, "SEA OR LAKE"),
            (Brook, 10, "RIVER"),
            (Shallow, 10, "FORD"),
            (Render.Lerp(Low, High, 0.5f), 10, "OUTSIDE THE TOWN (GREEN LOW, TAN HIGH)"),
        ];
        (uint C, int H, string Text)[] today =
        [
            (DirtRoad, 4, "ROAD"),
            (TownLane, 2, "TOWN LANE"),
            (Plot, 10, "PLOT PAD"),
            (Member, 4, "BUILDING OR PROP"),
            (Outline, 2, "TOWN EDGE"),
            (WallStone, 4, "TOWN WALL"),
        ];
        Render.Text(img, 8, 6, 2, Black, "NEW PLAN: STREETS");
        for (int k = 0; k < Look.Length; k++)
        {
            int px = Math.Max(2, (int)MathF.Round(Look[k].Px * 1.5f));
            Bar(img, 8, 26 + k * KeyPx + 5 - px / 2, 40, px, Look[k].C);
            Render.Text(img, 58, 26 + k * KeyPx, 2, Black, Look[k].Key);
        }
        Render.Text(img, w / 2, 6, 2, Black, "NEW PLAN: GROUND");
        for (int k = 0; k < ground.Length; k++)
        {
            Bar(img, w / 2, 26 + k * KeyPx + 5 - ground[k].H / 2, 40, ground[k].H, ground[k].C);
            Render.Text(img, w / 2 + 50, 26 + k * KeyPx, 2, Black, ground[k].Text);
        }
        int top = 26 + Math.Max(Look.Length, ground.Length) * KeyPx + 14;
        Render.Text(img, 8, top, 2, Black, "IN THE WORLD");
        for (int k = 0; k < today.Length; k++)
        {
            int x = k < 3 ? 8 : w / 2, y = top + 20 + k % 3 * KeyPx;
            Bar(img, x, y + 5 - today[k].H / 2, 40, today[k].H, today[k].C);
            Render.Text(img, x + 50, y, 2, Black, today[k].Text);
        }
        Render.Text(img, 8, top + 20 + 3 * KeyPx + 14, 2, Black, "WHITE TICKS AT THE RIM: ARRIVING ROADS. BAR AT THE BOTTOM LEFT: 100 M.");
        Render.Text(img, 8, top + 20 + 4 * KeyPx + 14, 2, Black, "A MAIN STREET KEEPS ITS CLASS WHEREVER A ROAD BED CAN BE LEVELLED.");
        return img;
    }

    static Img Beside(Img a, Img b)
    {
        var img = Fill(a.w + b.w, Math.Max(a.h, b.h), Void);
        Blit(img, a, 0, 0);
        Blit(img, b, a.w, 0);
        return img;
    }

    static void Blit(Img to, Img from, int left, int top)
    {
        for (int y = 0; y < from.h; y++) Array.Copy(from.px, y * from.w, to.px, (top + y) * to.w + left, from.w);
    }

    static float Shade(TownStreetPlan p, int i, int j)
    {
        float own = p.Height[j * p.Side + i];
        float H(int a, int b)
        {
            float h = p.Height[Math.Clamp(b, 0, p.Side - 1) * p.Side + Math.Clamp(a, 0, p.Side - 1)];
            return float.IsNaN(h) ? own : h;
        }
        float nx = -(H(i + 1, j) - H(i - 1, j)) / p.CellM, nz = -(H(i, j + 1) - H(i, j - 1)) / p.CellM;
        return Math.Clamp(0.45f + 0.75f * (nx * -0.5f + nz * 0.5f + 0.707f) / MathF.Sqrt(nx * nx + nz * nz + 1f), 0.25f, 1.25f);
    }

    static Img Ground(TownStreetPlan p, int tile, float lo, float hi, bool blocks)
    {
        var cell = new uint[p.Kind.Length];
        for (int c = 0; c < cell.Length; c++)
        {
            byte kind = p.Kind[c];
            if (kind == TownStreetPlan.Out) cell[c] = Void;
            else if (kind == TownStreetPlan.Wet) cell[c] = Sea;
            else if (kind == TownStreetPlan.River) cell[c] = Brook;
            else if (kind == TownStreetPlan.Ford) cell[c] = Shallow;
            else
            {
                float shade = Shade(p, c % p.Side, c / p.Side);
                uint tone = kind == TownStreetPlan.Cliff ? Crag : Render.Lerp(Low, High, (p.Height[c] - lo) / Math.Max(1f, hi - lo));
                if (blocks && kind == TownStreetPlan.Land && p.Extent[c])
                {
                    if (p.Plot[c] == TownStreetPlan.NoPlot || p.Quarter[c] < 0) tone = Render.Lerp(tone, Grown, 0.6f);
                    else
                    {
                        tone = Render.Mul(Tints[p.Quarter[c] % Tints.Length], 0.8f + 0.1f * (Math.Max(0, (int)p.Block[c]) % 3));
                        if (p.Plot[c] == TownStreetPlan.WalledPlot) tone = Render.Lerp(tone, Terrace, 0.45f);
                    }
                }
                cell[c] = Render.Mul(tone, shade);
            }
        }
        var img = (w: tile, h: tile, px: new uint[tile * tile]);
        for (int y = 0; y < tile; y++)
            for (int x = 0; x < tile; x++)
                img.px[y * tile + x] = cell[Math.Min(p.Side - 1, (tile - 1 - y) * p.Side / tile) * p.Side + Math.Min(p.Side - 1, x * p.Side / tile)];
        return img;
    }

    static void Streets(Img img, TownStreetPlan p, int tile)
    {
        float s = tile / (p.Side * p.CellM);
        foreach (var cls in Order)
            for (int k = 0; k < p.Streets; k++)
                for (int i = p.StreetStart[k]; i + 1 < p.StreetStart[k + 1]; i++)
                {
                    if (p.SegClass[i] != cls) continue;
                    var look = Look[(int)cls];
                    Render.Line(img, tile, 1, (p.Points[2 * i] - p.OriginX) * s, (p.Points[2 * i + 1] - p.OriginZ) * s, (p.Points[2 * i + 2] - p.OriginX) * s, (p.Points[2 * i + 3] - p.OriginZ) * s, Math.Max(look.Px, look.M * s), look.C);
                }
    }

    static void Marks(Img img, TownStreetPlan p, Site site, int tile)
    {
        float s = tile / (p.Side * p.CellM), cx = (p.X - p.OriginX) * s, cz = (p.Z - p.OriginZ) * s, near = (p.Side / 2 - 3f) * p.CellM * s, far = p.Side / 2 * p.CellM * s;
        Render.Ring(img, tile, 1, cx, cz, 5f, 3f, White);
        Render.Ring(img, tile, 1, cx, cz, 5f, 1f, Black);
        for (int a = 0; a + 1 < site.Arrivals.Length; a += 2)
            Render.Line(img, tile, 1, cx + site.Arrivals[a] * near, cz + site.Arrivals[a + 1] * near, cx + site.Arrivals[a] * far, cz + site.Arrivals[a + 1] * far, 3f, White);
        Render.Line(img, tile, 1, 8f, 8f, 8f + 100f * s, 8f, 4f, Black);
        Render.Line(img, tile, 1, 9f, 8f, 7f + 100f * s, 8f, 2f, White);
    }

    static void World(Img img, TownStreetPlan p, Site site, int tile)
    {
        float s = tile / (p.Side * p.CellM), span = p.Side * p.CellM;
        float U(float x) => (x - p.OriginX) * s;
        float V(float z) => (z - p.OriginZ) * s;
        bool Near(float x, float z) => x > p.OriginX - 50f && z > p.OriginZ - 50f && x < p.OriginX + span + 50f && z < p.OriginZ + span + 50f;
        foreach (var r in site.Roads)
        {
            if (!Near(r.X0, r.Z0) && !Near(r.X1, r.Z1)) continue;
            uint c = r.Kind == RoadSegment.Bridge ? White : r.Kind == RoadSegment.Ford ? Shallow : r.Kind == RoadSegment.Tunnel ? Black : r.Kind == RoadSegment.Lane ? TownLane : DirtRoad;
            Render.Line(img, tile, 1, U(r.X0), V(r.Z0), U(r.X1), V(r.Z1), Math.Max(1.6f, 2f * r.HalfWidth * s), c);
        }
        var t = site.Stored;
        if (t == null) return;
        for (int k = 0; k + 3 < t.Lanes.Length; k += 4)
            Render.Line(img, tile, 1, U(t.Lanes[k]), V(t.Lanes[k + 1]), U(t.Lanes[k + 2]), V(t.Lanes[k + 3]), Math.Max(1.6f, t.LaneWidthM * s), TownLane);
        foreach (var q in t.Plots)
            if (q.Shape == FeatureEdit.Pad) Pad(img, tile, U(q.Ax), V(q.Az), U(q.Bx), V(q.Bz), Math.Max(0.8f, q.W * s), Plot);
        foreach (var m in t.Members) Render.Line(img, tile, 1, U(m.X), V(m.Z), U(m.X), V(m.Z), Math.Max(2f, 2f * s), Member);
        for (int k = 0; k < TownPlan.Rays; k++)
        {
            t.Ray(k, t.Edge == null ? t.Radius : t.Edge[k], out float ax, out float az);
            t.Ray(k + 1, t.Edge == null ? t.Radius : t.Edge[(k + 1) & (TownPlan.Rays - 1)], out float bx, out float bz);
            bool wall = t.GateM > 0f;
            Render.Line(img, tile, 1, U(ax), V(az), U(bx), V(bz), wall ? 3f : 1f, wall ? WallStone : Outline);
        }
    }

    static void Pad(Img img, int tile, float ax, float ay, float bx, float by, float half, uint c)
    {
        float dx = bx - ax, dy = by - ay, len = MathF.Sqrt(dx * dx + dy * dy);
        if (len < 1e-3f) return;
        dx /= len; dy /= len;
        int x0 = (int)MathF.Floor(Math.Min(ax, bx) - half), x1 = (int)MathF.Ceiling(Math.Max(ax, bx) + half), y0 = (int)MathF.Floor(Math.Min(ay, by) - half), y1 = (int)MathF.Ceiling(Math.Max(ay, by) + half);
        for (int y = Math.Max(0, y0); y <= Math.Min(tile - 1, y1); y++)
            for (int x = Math.Max(0, x0); x <= Math.Min(img.w - 1, x1); x++)
            {
                float px = x + 0.5f - ax, py = y + 0.5f - ay, along = px * dx + py * dy, across = py * dx - px * dy;
                if (along >= 0f && along <= len && Math.Abs(across) <= half) img.px[(tile - 1 - y) * img.w + x] = c;
            }
    }
}
