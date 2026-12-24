using System.Diagnostics;
using Stabby.Cache;
using Stabby.Content;
using Stabby.World;

namespace Stabby.Cli;

static class TownMap
{
    const int Small = 384, Big = 768;
    const float TurnDeg = 22.5f, MergeCos = 0.906f;
    const uint Void = 0x26262B, Sea = 0x3F78A8, Brook = 0x3565B5, Shallow = 0x9CCBE4, Crag = 0x75675A, Low = 0x7E9E60, High = 0xB7A878, Grown = 0xE4DDC6;
    const uint White = 0xFFFFFF, Black = 0x101010, DirtRoad = 0x6B4A2B, TownLane = 0x3A2A1C, Plot = 0xC8542C, WallStone = 0x202020, Outline = 0xF0E060, Member = 0x1A1A1A;

    static readonly uint[] Tints = [0xE9A3A3, 0xA3C4E9, 0xB5E0A3, 0xE9D2A3, 0xC9A3E9, 0xA3E9DC, 0xE9A3CF, 0xD0E9A3, 0xA3A9E9, 0xE9BBA3, 0xA3E9B4, 0xDCA3E9];
    static readonly (string Name, float M, float Px, uint C)[] Look =
    [
        ("spine", 7f, 3f, 0x101010),
        ("main", 6f, 2.4f, 0x5A3A1E),
        ("ring", 5f, 2f, 0xE07010),
        ("cross", 4f, 1.6f, 0x505050),
        ("lane", 2.5f, 1.6f, 0x7030B0),
        ("stair", 2.5f, 1.6f, 0xD02020),
        ("bridge", 6f, 2.4f, 0xFFFFFF),
    ];
    static readonly StreetClass[] Order = [StreetClass.Cross, StreetClass.Ring, StreetClass.Main, StreetClass.Spine, StreetClass.Lane, StreetClass.Stair, StreetClass.Bridge];
    static readonly int[] Limits = [Fallbacks.StreetRaster, Fallbacks.StreetArrivals, Fallbacks.StreetTries, Fallbacks.QuarterStreets, Fallbacks.TownQuarters];

    sealed class Site
    {
        public required string Name;
        public required GeneratedWorld W;
        public required TerrainDetail Detail;
        public required RiverGrid Rivers;
        public required RoadSegment[] Roads;
        public required float[] Arrivals;
        public TownPlan? Today;
        public string Note = "";
        public ulong Key;
        public float X, Z;
        public int Tier;
    }

    public static int Run(string map, string dir, float degrees, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, ObjectLibrary objects, CaveLibrary caves, Action<string> say)
    {
        Directory.CreateDirectory(dir);
        var small = new List<Site>();
        var big = new List<Site>();
        for (int tier = 0; tier < 3; tier++) small.Add(Box(tier, degrees, 0f, biomes, materials, caves, say));
        small.Add(Box(2, degrees, TurnDeg, biomes, materials, caves, say));
        big.Add(Box(3, degrees, 0f, biomes, materials, caves, say));
        if (File.Exists(map))
            foreach (var s in Real(map, biomes, materials, objects, caves, say)) (s.Tier == 3 ? big : small).Add(s);
        else say($"no baked map at {map}: real sites left out");
        say("streets: " + string.Join(", ", Look.Select(l => $"{l.Name} #{l.C:X6}")) + "; each pair shows the street plan left and today's layout right");
        int bad = 0;
        var rows = new List<(int w, int h, uint[] px)>();
        for (int k = 0; k < small.Count; k += 2)
        {
            var a = Pair(small[k], Small, dir, say, ref bad);
            rows.Add(k + 1 < small.Count ? Beside(a, Pair(small[k + 1], Small, dir, say, ref bad)) : a);
        }
        foreach (var s in big) rows.Add(Pair(s, Big, dir, say, ref bad));
        var sheet = (w: 4 * Small, h: rows.Sum(r => r.h), px: new uint[4 * Small * rows.Sum(r => r.h)]);
        int top = 0;
        foreach (var r in rows)
        {
            Blit(sheet, r, 0, top);
            top += r.h;
        }
        string path = Path.Combine(dir, "sheet.png");
        Png.Write(path, sheet.w, sheet.h, sheet.px);
        say($"{path} {sheet.w}x{sheet.h}, rows top to bottom: {string.Join(" | ", small.Select(s => s.Name))} (two a row), then {string.Join(" | ", big.Select(s => s.Name))}");
        return bad;
    }

    static Site Box(int tier, float degrees, float turn, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, CaveLibrary caves, Action<string> say)
    {
        Site? site = null;
        foreach (bool only in new[] { true, false })
        {
            var lib = ContentLoader.LoadObjects(CacheContent.Root, biomes.Select(b => b.Id).ToList());
            if (only) lib.Towns.RemoveAll(t => t.Tier != tier);
            var w = TownGround.World(tier, degrees, turn, 1, biomes, materials, lib, caves);
            var detail = new TerrainDetail(w);
            var edits = Features.Place(w, detail, out _, out var sites, out var roads);
            var field = new ObjectField(w, detail, edits, lib, sites);
            float mid = w.Config.Size * w.Config.CellMeters * 0.5f;
            ulong key = TownStreets.Key(w, 0);
            TownPlan? today = null;
            long[] hits = Fallbacks.Measure(() => today = field.TownPlans().FirstOrDefault());
            string tried = $"{(only ? "its own tier only" : "every tier")}: {hits[Fallbacks.TownScored]} spots scored, {hits[Fallbacks.TownLaid]} laid, {hits[Fallbacks.TownSpots] + hits[Fallbacks.TownTries]} given up";
            site = new Site
            {
                Name = "box-" + TownGround.Tiers[tier].Name + (turn != 0f ? "-turned" : ""), W = w, Detail = detail, Rivers = field.Rivers, Roads = roads, Today = today,
                Note = site == null ? tried : site.Note + "; " + tried, Key = key, X = mid, Z = mid, Tier = tier, Arrivals = TownGround.Arrivals(key, tier, turn),
            };
            if (today != null) break;
        }
        return site!;
    }

    static List<Site> Real(string map, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, ObjectLibrary objects, CaveLibrary caves, Action<string> say)
    {
        var w = WorldFile.Read(File.ReadAllBytes(map), biomes, materials).ReadyToPlace(objects, caves);
        var g = w.Bake?.Ground ?? throw new InvalidOperationException(map + " holds no baked ground");
        var detail = new TerrainDetail(w, g.Detail);
        var field = new ObjectField(w, detail, g.Edits, objects, g.Discoveries).Adopt(g.Field);
        var found = new List<Site>();
        say($"seed {w.Config.Seed}: " + string.Join(", ", TownGround.Tiers.Select((t, k) => $"{g.Field.Plans.Count(q => q.Tier == k)} {t.Name}")) + " plans");
        foreach (int tier in new[] { 0, 2, 3 })
        {
            var p = g.Field.Plans.FirstOrDefault(q => q.Tier == tier);
            string note = "";
            if (p == null && tier == 3)
            {
                p = g.Field.Plans.FirstOrDefault(q => q.Rank == TownPlan.Capital);
                if (p != null) note = $"no city plan in this world: the city row is laid on its capital, a {TownGround.Tiers[p.Tier].Name}";
            }
            if (p == null) continue;
            found.Add(new Site
            {
                Name = $"seed{w.Config.Seed}-{TownGround.Tiers[tier].Name}", W = w, Detail = detail, Rivers = field.Rivers, Roads = g.Field.Roads, Today = p, Note = note,
                Key = TownStreets.Key(w, p.Landmark), X = p.X, Z = p.Z, Tier = tier, Arrivals = Bearings(p, g.Field.Roads, TownStreets.BandM(TownGround.Tiers[tier].Buildings)),
            });
        }
        return found;
    }

    static float[] Bearings(TownPlan p, RoadSegment[] roads, float band)
    {
        var found = new List<float>();
        foreach (var r in roads)
        {
            if (r.Kind == RoadSegment.Lane) continue;
            float ax = r.X0 - p.X, az = r.Z0 - p.Z, bx = r.X1 - p.X, bz = r.Z1 - p.Z;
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
        if (found.Count == 0) found.AddRange([p.Ux, p.Uz, -p.Ux, -p.Uz]);
        return found.ToArray();
    }

    static (int w, int h, uint[] px) Pair(Site s, int tile, string dir, Action<string> say, ref int bad)
    {
        var row = TownGround.Tiers[s.Tier];
        TownStreetPlan? made = null;
        var clock = Stopwatch.StartNew();
        long[] hits = Fallbacks.Measure(() => made = TownStreets.Plan(s.W, s.Detail, s.Rivers, s.Key, s.X, s.Z, row.Buildings, row.Rings, s.Arrivals));
        double ms = clock.Elapsed.TotalMilliseconds;
        var p = made!;
        var faults = TownStreetChecks.Faults(p, s.Detail);
        if (faults.Count > 0) bad++;
        var metres = new float[Look.Length];
        for (int k = 0; k < p.Streets; k++)
            for (int i = p.StreetStart[k]; i + 1 < p.StreetStart[k + 1]; i++) metres[(int)p.SegClass[i]] += p.SegmentM(i);
        int land = 0;
        var blocks = new HashSet<int>();
        float lo = float.MaxValue, hi = float.MinValue;
        var kinds = new int[6];
        for (int c = 0; c < p.Kind.Length; c++)
        {
            kinds[p.Kind[c]]++;
            if (p.Kind[c] != TownStreetPlan.Land && p.Kind[c] != TownStreetPlan.Cliff && p.Kind[c] != TownStreetPlan.Ford) continue;
            land++;
            lo = Math.Min(lo, p.Height[c]); hi = Math.Max(hi, p.Height[c]);
            if (p.Block[c] >= 0) blocks.Add(p.Quarter[c] * 65536 + p.Block[c]);
        }
        say($"{s.Name}: {row.Buildings} buildings, raster {p.Side}x{p.Side} = {p.RasterCells} cells, {p.RasterBytes} bytes, {ms:F0} ms, {p.Streets} streets, {p.Edges.Length} edges, {p.Quarters} quarters, built {p.BuiltM2:F0} of {p.WantedM2:F0} m2, relief {(land > 0 ? hi - lo : 0f):F0} m, {s.Arrivals.Length / 2} arrivals");
        say("  metres: " + string.Join(", ", Look.Select((l, k) => $"{l.Name} {metres[k]:F0}")) + "; limits hit: " + string.Join(", ", Limits.Select(k => $"{Fallbacks.BakeNames[k - Fallbacks.Kinds]} {hits[k]}")));
        say($"  cells: land {kinds[TownStreetPlan.Land]}, wet {kinds[TownStreetPlan.Wet]}, river {kinds[TownStreetPlan.River]}, ford {kinds[TownStreetPlan.Ford]}, cliff {kinds[TownStreetPlan.Cliff]}; {blocks.Count} blocks");
        say((s.Today == null ? "  today: no plan" : $"  today: tier {s.Today.Tier}, radius {s.Today.Radius:F0} m, {s.Today.Members.Count} members, {s.Today.Plots.Length} plots, {s.Today.Lanes.Length / 4} lanes") + (s.Note.Length > 0 ? $" ({s.Note})" : ""));
        say($"  faults: {faults.Count}" + (faults.Count > 0 ? " - " + string.Join("; ", faults.Take(4)) : ""));
        var left = Ground(p, tile, lo, hi, true);
        Streets(left, p, tile);
        Marks(left, p, s, tile);
        var right = Ground(p, tile, lo, hi, false);
        Today(right, p, s, tile);
        Marks(right, p, s, tile);
        var pair = Beside(left, right);
        Png.Write(Path.Combine(dir, s.Name + ".png"), pair.w, pair.h, pair.px);
        return pair;
    }

    static (int w, int h, uint[] px) Beside((int w, int h, uint[] px) a, (int w, int h, uint[] px) b)
    {
        var img = (w: a.w + b.w, h: Math.Max(a.h, b.h), px: new uint[(a.w + b.w) * Math.Max(a.h, b.h)]);
        Blit(img, a, 0, 0);
        Blit(img, b, a.w, 0);
        return img;
    }

    static void Blit((int w, int h, uint[] px) to, (int w, int h, uint[] px) from, int left, int top)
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

    static (int w, int h, uint[] px) Ground(TownStreetPlan p, int tile, float lo, float hi, bool blocks)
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
                    tone = p.Quarter[c] >= 0 && p.Block[c] >= 0 ? Render.Mul(Tints[p.Quarter[c] % Tints.Length], 0.8f + 0.1f * (p.Block[c] % 3)) : Render.Lerp(tone, Grown, 0.5f);
                cell[c] = Render.Mul(tone, shade);
            }
        }
        var img = (w: tile, h: tile, px: new uint[tile * tile]);
        for (int y = 0; y < tile; y++)
            for (int x = 0; x < tile; x++)
                img.px[y * tile + x] = cell[Math.Min(p.Side - 1, (tile - 1 - y) * p.Side / tile) * p.Side + Math.Min(p.Side - 1, x * p.Side / tile)];
        return img;
    }

    static void Streets((int w, int h, uint[] px) img, TownStreetPlan p, int tile)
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

    static void Marks((int w, int h, uint[] px) img, TownStreetPlan p, Site site, int tile)
    {
        float s = tile / (p.Side * p.CellM), cx = (p.X - p.OriginX) * s, cz = (p.Z - p.OriginZ) * s, near = (p.Side / 2 - 3f) * p.CellM * s, far = p.Side / 2 * p.CellM * s;
        Render.Ring(img, tile, 1, cx, cz, 5f, 3f, White);
        Render.Ring(img, tile, 1, cx, cz, 5f, 1f, Black);
        for (int a = 0; a + 1 < site.Arrivals.Length; a += 2)
            Render.Line(img, tile, 1, cx + site.Arrivals[a] * near, cz + site.Arrivals[a + 1] * near, cx + site.Arrivals[a] * far, cz + site.Arrivals[a + 1] * far, 3f, White);
        Render.Line(img, tile, 1, 8f, 8f, 8f + 100f * s, 8f, 4f, Black);
        Render.Line(img, tile, 1, 9f, 8f, 7f + 100f * s, 8f, 2f, White);
    }

    static void Today((int w, int h, uint[] px) img, TownStreetPlan p, Site site, int tile)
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
        var t = site.Today;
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
            bool wall = t.WallM > 0 && !t.Natural(k);
            Render.Line(img, tile, 1, U(ax), V(az), U(bx), V(bz), wall ? 3f : 1f, wall ? WallStone : Outline);
        }
    }

    static void Pad((int w, int h, uint[] px) img, int tile, float ax, float ay, float bx, float by, float half, uint c)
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
