using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Stabby.World
{
    public static partial class WorldChecks
    {
        public const float SurfaceTolerance = 1e-3f;
        public const float CorridorFollowShare = 0.7f;
        public const float LowCoastShare = 0.5f;
        public const float CliffMinRise = 30f, CliffBeachM = 90f, BeachMaxDepth = 4f, BeachShelfStep = 0.1f, BeachShelfShare = 0.25f, ShoreToeMaxBend = 3f, BeachTerraceShare = 0.05f, TerraceDepthM = 3f, TerraceMeters = 60f, BeachRippleBend = 0.05f, BeachRippleShare = 0.04f;
        public const int ShoreToeMinPairs = 20;

        static int FirstUndrained(GeneratedWorld w)
        {
            int n = w.Config.Size;
            var recv = w.Water.Receiver;
            var state = new byte[n * n];
            var path = new List<int>();
            for (int i = 0; i < n * n; i++)
            {
                if (w.Sea[i] || state[i] != 0) continue;
                path.Clear();
                int c = i;
                while (!w.Sea[c] && state[c] == 0) { state[c] = 1; path.Add(c); c = recv[c]; }
                byte result = w.Sea[c] || state[c] == 2 ? (byte)2 : (byte)3;
                foreach (int p in path) state[p] = result;
                if (result == 3) return i;
            }
            return -1;
        }

        public static readonly string[] Groups = { "core", "hydrology", "lakes", "biomes", "sketch", "surface", "meshing", "work", "caves", "sites", "roads", "objects", "creatures", "erosion" };
        public static readonly string[] Unplaced = { "core", "hydrology", "lakes", "biomes", "sketch", "erosion" };

        sealed class GroupClock
        {
            readonly ICollection<string> only;
            readonly Action<string> enter;

            public GroupClock(ICollection<string> only, Action<string> enter) { this.only = only; this.enter = enter; }

            public bool Has(string g) => only == null || only.Contains(g);

            public bool Start(string g)
            {
                Stop();
                if (!Has(g)) return false;
                Time(g);
                return true;
            }

            public void Time(string g) => enter?.Invoke(g);

            public void Stop() => enter?.Invoke(null);
        }

        public static List<string> Run(GeneratedWorld w) => Run(w, null, null);

        public static List<string> Run(GeneratedWorld w, ICollection<string> groups, Action<string> enter) => Run(w, groups, enter, null);

        public static List<string> Run(GeneratedWorld w, ICollection<string> groups, Action<string> enter, CreatureLibrary creatures) => Run(w, groups, enter, creatures, null);

        public static List<string> Run(GeneratedWorld w, ICollection<string> groups, Action<string> enter, CreatureLibrary creatures, IDictionary<string, int> tally) => Run(w, groups, enter, creatures, tally, null, null, null, null, null, null);

        public static List<string> Run(GeneratedWorld w, ICollection<string> groups, Action<string> enter, CreatureLibrary creatures, IDictionary<string, int> tally, TerrainDetail detail, Features.RockStage rock) => Run(w, groups, enter, creatures, tally, null, null, null, null, detail, rock);

        public static List<string> Run(GeneratedWorld w, FeatureEdit[] edits, CaveGraph[] caves, ObjectInstance[] sites, RoadSegment[] roads) => Run(w, null, null, null, null, edits, caves, sites, roads, null, null);

        public static List<string> Run(GeneratedWorld w, Action<string> enter, FeatureEdit[] edits, CaveGraph[] caves, ObjectInstance[] sites, RoadSegment[] roads, TerrainDetail detail, ObjectField baked) => Run(w, null, enter, null, null, edits, caves, sites, roads, detail, null, baked);

        public static bool Places(ICollection<string> groups, bool creatures) => Places(g => groups == null || groups.Contains(g), creatures);

        static bool Places(Func<string, bool> has, bool creatures) => has("surface") || has("meshing") || has("work") || has("caves") || has("sites") || has("roads") || has("objects") || (creatures && has("creatures"));

        static List<string> Run(GeneratedWorld w, ICollection<string> groups, Action<string> enter, CreatureLibrary creatures, IDictionary<string, int> tally, FeatureEdit[] edits, CaveGraph[] caves, ObjectInstance[] sites, RoadSegment[] roads, TerrainDetail given, Features.RockStage rock, ObjectField baked = null)
        {
            var e = new List<string>();
            var clock = new GroupClock(groups, enter);
            bool rivers = clock.Has("hydrology") || clock.Has("surface");
            TerrainDetail detail = null;
            List<RiverLine> lines = null;
            if (rivers || clock.Has("meshing") || clock.Has("work") || clock.Has("caves") || clock.Has("sites") || clock.Has("roads") || clock.Has("objects") || (creatures != null && clock.Has("creatures")))
            {
                clock.Time("features");
                detail = given ?? new TerrainDetail(w);
                detail.Memoize = true;
                if (rivers) lines = NearField.Lines(w);
            }
            if (clock.Start("core")) CheckCore(w, e);
            if (clock.Start("hydrology")) CheckHydrology(w, detail, lines, e);
            if (clock.Start("lakes")) CheckLakeWalls(w, e);
            if (clock.Start("erosion")) CheckErosion(w, e);
            if (clock.Start("biomes")) CheckBiomes(w, e);
            if (clock.Start("sketch") && w.Sketch != null) { CheckSketch(w, e); CheckVolcanoes(w, e); CheckGlacial(w, e); }
            if (clock.Start("surface")) { CheckShoreGround(w, w.Ground, e); CheckBedGround(w, w.Ground, e); CheckDetail(w, detail, lines, e); CheckNearField(w, detail, lines, e); CheckGeometry(w, detail, e); }
            CheckFeatures(w, detail, e, clock, creatures, tally, edits, caves, sites, roads, rock, baked);
            clock.Stop();
            return e;
        }

        static void CheckCore(GeneratedWorld w, List<string> e)
        {
            int n = w.Config.Size;
            var hy = w.Water;

            for (int x = 0; x < n; x++)
                if (!w.Sea[x] || !w.Sea[(n - 1) * n + x] || !w.Sea[x * n] || !w.Sea[x * n + n - 1])
                { e.Add("land touches the map border"); break; }

            for (int i = 0; i < n * n; i++)
                if (w.Sea[i] && w.Height[i] >= 0) { e.Add($"sea cell {i} is above sea level"); break; }

            for (int i = 0; i < n * n; i++)
                if (w.Sea[i] != WorldChunks.SeaFromHeight(w, i)) { e.Add($"cell {i} at {w.Height[i]:F2} m disagrees with sea from height (sea {w.Sea[i]}, lake {hy.Lake(i)})"); break; }

            CheckLeastHeight(w, e);
            CheckRills(w, e);
            CheckRockMass(w, e);
            CheckRockAgrees(w, e);
            CheckFaceRepeats(w, e);
            CheckRest(w, e);
            CheckGround(w, e);

            if (hy.Receiver == null) return;
            int bad = FirstUndrained(w);
            if (bad >= 0) e.Add($"cell {bad} never drains to the sea");

            for (int i = 0; i < n * n; i++)
            {
                if (w.Sea[i]) continue;
                int r = hy.Receiver[i];
                if (!Grid.Adjacent(n, i, r)) { e.Add($"cell {i} drains to non-neighbour {r}"); break; }
                if (hy.DischargeM3s[r] + 1e-6f < hy.DischargeM3s[i] && !w.Sea[r] && !IsDeltaApex(hy, i))
                { e.Add($"discharge drops from {i} to {r}"); break; }
            }
        }

        public const int RockCheckGrid = 256;

        static void CheckRockMass(GeneratedWorld w, List<string> e)
        {
            var bodies = w.RockBodies;
            if (bodies == null || w.Materials == null) return;
            if (bodies.Count > RockMass.MaxBodies) e.Add($"{bodies.Count} rock bodies, limit {RockMass.MaxBodies}");
            foreach (var b in bodies)
            {
                bool finite = !float.IsNaN(b.X + b.Y + b.X2 + b.Y2 + b.R + b.Hard + b.Ragged + b.Z0 + b.Dip + b.Span + b.Flare) && !float.IsInfinity(b.X + b.Y + b.X2 + b.Y2 + b.R + b.Hard + b.Ragged + b.Z0 + b.Dip + b.Span + b.Flare);
                if (!finite || b.Kind > RockBody.Clear || !(b.Inner >= 0 && b.Inner < 1) || !(b.R > 0) || !(b.Hard >= 0 && b.Hard <= 1) || !(b.Lo <= b.Hi) || b.Ragged < 0 || b.Ragged >= 1)
                { e.Add($"rock body {RockBody.KindNames[Math.Min(b.Kind, RockBody.Clear)]} at {b.X:F0},{b.Y:F0} is malformed"); return; }
            }
            int n = w.Config.Size, step = Math.Max(1, n / RockCheckGrid);
            var rock = RockMass.Of(w);
            for (int y = step / 2; y < n; y += step)
                for (int x = step / 2; x < n; x += step)
                {
                    int i = y * n + x;
                    if (w.Sea[i]) continue;
                    float hd = rock.Hardness(i, EruptionLayers.Under(w.Erupted, x, y, w.Height[i]));
                    if (!(hd >= 0 && hd <= 1)) { e.Add($"rock hardness {hd} at cell {i} is outside 0..1"); return; }
                }
        }

        public const float RockAgreeSlope = 1f, RockAgreeMaxShare = 0.01f;

        static void CheckRockAgrees(GeneratedWorld w, List<string> e)
        {
            if (w.Materials == null || w.Materials.Strata.Count == 0) return;
            var rock = RockMass.Of(w);
            int n = w.Config.Size, step = Math.Max(1, n / RockCheckGrid), steep = 0, differ = 0;
            float cm = w.Config.CellMeters;
            for (int y = 1; y < n - 1; y += step)
                for (int x = 1; x < n - 1; x += step)
                {
                    int i = y * n + x;
                    if (w.Sea[i]) continue;
                    float h = w.Height[i], s = Math.Max(Math.Max(Math.Abs(w.Height[i + 1] - h), Math.Abs(w.Height[i - 1] - h)), Math.Max(Math.Abs(w.Height[i + n] - h), Math.Abs(w.Height[i - n] - h))) / cm;
                    if (s < RockAgreeSlope || rock.MassRock(i, h) >= 0) continue;
                    steep++;
                    var g = new GeoSample();
                    rock.Geology.At(i, h + rock.Offset(i), ref g);
                    if (g.Rock != rock.StrataRock(i, h)) differ++;
                }
            if (steep > 0 && differ > RockAgreeMaxShare * steep) e.Add($"drawn rock differs from strength rock on {differ} of {steep} steep faces");
        }

        public const float FaceRiseM = 300f, FaceReachM = 150f, FaceScanM = 2f;

        static void CheckFaceRepeats(GeneratedWorld w, List<string> e)
        {
            var lib = w.Materials?.Geology;
            if (lib == null || lib.Beds.Count == 0) return;
            var rock = RockMass.Of(w);
            int n = w.Config.Size, step = Math.Max(1, n / RockCheckGrid), reach = Math.Max(1, (int)MathF.Ceiling(FaceReachM / w.Config.CellMeters));
            var seen = new Dictionary<int, int>();
            for (int y = reach; y < n - reach; y += step)
                for (int x = reach; x < n - reach; x += step)
                {
                    int i = y * n + x;
                    if (w.Sea[i]) continue;
                    float lo = w.Height[i], hi = lo;
                    for (int dy = -reach; dy <= reach; dy++)
                        for (int dx = -reach; dx <= reach; dx++)
                        {
                            float v = w.Height[i + dy * n + dx];
                            lo = Math.Min(lo, v); hi = Math.Max(hi, v);
                        }
                    if (hi - lo < FaceRiseM || FaceRepeat(rock, lib, i, lo, hi, seen, skipMass: false) == null) continue;
                    var why = FaceRepeat(rock, lib, i, lo, hi, seen, skipMass: true);
                    if (why != null) { e.Add(why); return; }
                }
        }

        static string FaceRepeat(RockMass rock, GeologyLibrary lib, int i, float lo, float hi, Dictionary<int, int> seen, bool skipMass)
        {
            var g = new GeoSample();
            float off = rock.Offset(i);
            int prev = -1;
            seen.Clear();
            for (float z = lo; z <= hi; z += FaceScanM)
            {
                rock.Geology.At(i, z + off, ref g);
                int key = g.Formation * 64 + g.Member;
                if (key == prev || (skipMass && rock.MassRock(i, z) >= 0)) continue;
                prev = key;
                seen[key] = seen.TryGetValue(key, out int c) ? c + 1 : 1;
                int cycles = lib.Formations[g.Formation].Cycles;
                if (seen[key] > Math.Max(1, cycles)) return $"member {g.Member} of {lib.Formations[g.Formation].Id} appears {seen[key]} times on the face at cell {i}, more than its {cycles} cycles";
            }
            return null;
        }

        static void CheckRest(GeneratedWorld w, List<string> e)
        {
            if (w.Rest == null) return;
            if (w.Rest.Length != w.Height.Length) { e.Add($"rest grid has {w.Rest.Length} cells, expected {w.Height.Length}"); return; }
            int bad = 0, at = -1;
            for (int i = 0; i < w.Rest.Length; i++)
                if (w.Sea[i] && w.Rest[i] != 0) { bad++; at = at < 0 ? i : at; }
            if (bad > 0) e.Add($"{bad} sea cells carry rested material, first at cell {at}");
        }

        static void CheckGround(GeneratedWorld w, List<string> e)
        {
            if (w.Ground == null) return;
            if (w.Ground.Length != w.Height.Length) { e.Add($"ground grid has {w.Ground.Length} cells, expected {w.Height.Length}"); return; }
            int count = w.Materials?.GroundTable().Count ?? 0, bad = 0, at = -1;
            if (count == 0 || w.Biome == null) return;
            for (int i = 0; i < w.Ground.Length; i++)
                if (w.Ground[i] >= count) { bad++; at = at < 0 ? i : at; }
            if (bad > 0) e.Add($"{bad} cells carry no ground index or one outside the table, first at cell {at}");
        }

        static void CheckLeastHeight(GeneratedWorld w, List<string> e)
        {
            int low = 0, at = -1;
            float least = Erosion.MinLandHeight - SurfaceTolerance - (w.HeightScale < 0 ? 0 : (float)ChunkCodes.Step(w.HeightScale));
            for (int i = 0; i < w.Height.Length; i++)
            {
                if (w.Sea[i] || w.Water.Lake(i) >= 0 || w.Height[i] >= least) continue;
                low++;
                if (at < 0 || w.Height[i] < w.Height[at]) at = i;
            }
            if (low > 0) e.Add($"{low} land cells lie under {Erosion.MinLandHeight} m, lowest cell {at} at {w.Height[at]:F2} m");
        }

        static void CheckRills(GeneratedWorld w, List<string> e)
        {
            int n = w.Config.Size, land = 0, rills = 0;
            float cm = w.Config.CellMeters, limit = Erosion.RillCheckSlope * cm;
            if (cm > Erosion.RillMaxCellM) return;
            var h = w.Height;
            for (int y = 2; y < n - 2; y++)
                for (int x = 2; x < n - 2; x++)
                {
                    int i = y * n + x;
                    if (w.Sea[i] || w.Sea[i - 2] || w.Sea[i + 2] || w.Sea[i - 2 * n] || w.Sea[i + 2 * n] || Erosion.RillGate(h, i, n, cm) < 1) continue;
                    land++;
                    float mx = Erosion.Rill(h, i, 1), my = Erosion.Rill(h, i, n);
                    if (!(mx > 0 && my > 0 && Erosion.Sink(h, i, n)) && Math.Max(Math.Abs(mx), Math.Abs(my)) > limit) rills++;
                }
            if (rills > Erosion.RillCheckShare * land) e.Add($"{rills} of {land} gentle land cells are one-cell rills over {limit:F1} m");
        }

        static void CheckHydrology(GeneratedWorld w, TerrainDetail d, List<RiverLine> lines, List<string> e)
        {
            int n = w.Config.Size;
            var hy = w.Water;

            foreach (var s in hy.Rivers)
            {
                for (int k = 1; k < s.Cells.Count; k++)
                {
                    if (!Grid.Adjacent(n, s.Cells[k - 1], s.Cells[k]))
                    { e.Add($"river {s.Id} has a gap at point {k}"); break; }
                    if (s.Surface[k] > s.Surface[k - 1] + SurfaceTolerance)
                    { e.Add($"river {s.Id} flows uphill at point {k}"); break; }
                    if (s.Depth[k] + 1e-4f < s.Depth[k - 1])
                    { e.Add($"river {s.Id} gets shallower downstream at point {k}"); break; }
                }
                CheckRiverBed(w, s, e);
                int last = s.Cells[s.Cells.Count - 1];
                switch (s.End)
                {
                    case RiverEnd.Sea:
                        if (!w.Sea[last]) e.Add($"river {s.Id} ends at sea but last cell is land");
                        break;
                    case RiverEnd.Lake:
                        if (hy.Lake(last) != s.LakeId) e.Add($"river {s.Id} misses its lake");
                        else if (s.Surface[s.Surface.Count - 2] + SurfaceTolerance < hy.Lakes[s.LakeId].Level)
                            e.Add($"river {s.Id} enters lake {s.LakeId} below its level");
                        break;
                    case RiverEnd.Junction:
                        var down = hy.Rivers[s.Downstream];
                        if (down.Cells[0] != last) e.Add($"river {s.Id} does not meet river {down.Id}");
                        break;
                }
            }

            foreach (var lake in hy.Lakes)
            {
                if (lake.Outlet < 0) { e.Add($"lake {lake.Id} has no outlet"); continue; }
                int outlets = 0;
                foreach (int i in lake.Cells)
                {
                    if (hy.Receiver != null && hy.Lake(hy.Receiver[i]) != lake.Id) outlets++;
                    if (w.Height[i] > lake.Level + SurfaceTolerance) e.Add($"lake {lake.Id} cell {i} above its surface");
                }
                if (hy.Receiver != null && outlets != 1) e.Add($"lake {lake.Id} has {outlets} outlets");
                if (lake.Level < Erosion.MinLandHeight) e.Add($"lake {lake.Id} lies at sea level");
                int below = lake.Below;
                if (!w.Sea[below] && w.Surface(below) > lake.Level + SurfaceTolerance)
                    e.Add($"lake {lake.Id} spills uphill");
                if (!w.Sea[below] && lake.Outflow >= w.Config.RiverMinDischarge && !hy.River(below) && hy.Lake(below) < 0)
                    e.Add($"lake {lake.Id} outflow has no river");
            }

            CheckRiverMouths(w, d, lines, e);
            CheckLakeOutlets(w, d, lines, e);
            CheckLakeJoins(w, d, e);
            CheckFalls(w, d, e);
            CheckCoastSteps(w, lines, e);
            CheckRiverShape(w, d, e);
            CheckDeltas(w, e);
        }

        static bool IsDeltaApex(Hydrology hy, int i)
        {
            foreach (var d in hy.Deltas) if (d.Apex == i) return true;
            return false;
        }

        public static void CheckDeltas(GeneratedWorld w, List<string> e)
        {
            int n = w.Config.Size;
            var hy = w.Water;
            foreach (var d in hy.Deltas)
            {
                if (!hy.River(d.Apex)) { e.Add($"delta apex {d.Apex} is not a river"); continue; }
                float level = w.Surface(d.Apex), backwater = RiverDeltas.Backwater(w.Config, hy.DischargeM3s[d.Apex]);
                if (level > backwater * BackwaterSlack) e.Add($"delta {d.Apex} splits at {level:F1} m, above the {backwater:F1} m its floods back up from the sea");
                if (d.Heads.Count == 0 || d.Main < 0 || d.Branches.Count != d.Heads.Count) e.Add($"delta {d.Apex} has {d.Heads.Count} heads, {d.Branches.Count} branches, main {d.Main}");
                var starts = hy.Receiver == null ? new List<int>() : new List<int>(d.Heads) { hy.Receiver[d.Apex] };
                foreach (int start in starts)
                {
                    if (!Grid.Adjacent(n, d.Apex, start)) { e.Add($"delta {d.Apex} distributary {start} is not connected"); continue; }
                    int i = start, steps = 0;
                    float surf = w.Surface(d.Apex);
                    for (; !w.Sea[i] && steps < n * n; i = hy.Receiver[i], steps++)
                    {
                        if (!hy.River(i)) { e.Add($"delta {d.Apex} distributary {start} leaves the river at {i}"); break; }
                        if (w.Surface(i) > surf + SurfaceTolerance) { e.Add($"delta {d.Apex} distributary {start} flows uphill at {i}"); break; }
                        if (w.Height[i] > w.Surface(i) + SurfaceTolerance) { e.Add($"delta {d.Apex} islet crosses distributary {start} at {i}"); break; }
                        surf = w.Surface(i);
                    }
                    if (!w.Sea[i]) e.Add($"delta {d.Apex} distributary {start} never reaches the sea");
                }
                foreach (int b in d.Branches)
                {
                    var r = hy.Rivers[b];
                    if (r.Cells[0] != d.Apex) e.Add($"delta {d.Apex} branch river {b} does not start at the apex");
                    for (int k = 0; r.End == RiverEnd.Junction && k < hy.Rivers.Count; k++) r = hy.Rivers[r.Downstream];
                    if (r.End != RiverEnd.Sea) e.Add($"delta {d.Apex} branch river {b} ends at {r.End}, not the sea");
                }
                float perched = 0, high = 0;
                foreach (int b in new HashSet<int>(d.Branches) { d.Main })
                    if (b >= 0) perched += Perched(w, hy.Rivers[b], d.Apex, ref high);
                if (perched > PerchedReachM) e.Add($"delta {d.Apex} carries {perched:F0} m of channel more than {w.Config.RiverBankRise:F0} m above the plain on both sides, up to {high:F1} m");
            }
        }

        const float PerchedReachM = 100f, BackwaterSlack = 1.1f;

        static float Perched(GeneratedWorld w, RiverSegment r, int apex, ref float high)
        {
            var c = w.Config;
            int n = c.Size;
            float length = 0;
            for (int k = Math.Max(0, r.Cells.IndexOf(apex)); k + 1 < r.Cells.Count; k++)
            {
                float ex = r.X[k + 1] - r.X[k], ey = r.Y[k + 1] - r.Y[k], el = (float)Math.Sqrt(ex * ex + ey * ey);
                if (el <= 0) continue;
                float beyond = (r.Width[k] * 0.5f / c.CellMeters * c.RiverSoftBed * (1 + c.RiverBankWidths) + 1) / el, low = float.MinValue;
                for (int side = -1; side <= 1; side += 2)
                {
                    int x = (int)Math.Round(r.X[k] - side * ey * beyond), y = (int)Math.Round(r.Y[k] + side * ex * beyond);
                    low = x < 0 || y < 0 || x >= n || y >= n || w.Sea[y * n + x] ? float.MaxValue : Math.Max(low, w.Height[y * n + x]);
                    if (low == float.MaxValue) break;
                }
                float over = r.Surface[k] - low;
                if (over <= c.RiverBankRise) continue;
                length += el * c.CellMeters;
                high = Math.Max(high, over);
            }
            return length;
        }

        static void CheckBiomes(GeneratedWorld w, List<string> e)
        {
            int n = w.Config.Size;
            if (w.Biome != null)
                for (int i = 0; i < n * n; i++)
                    if (!w.Sea[i] && w.Biome[i] < 0 && w.Water.Lake(i) < 0) { e.Add($"land cell {i} has no biome"); break; }

            CheckTint(w, e);
            CheckLakeCover(w, e);
            CheckCoatContrast(w, w.Biomes, e);
            CheckVariants(w, e);
            CheckNodeGrids(w, e);
        }

        static void CheckNodeGrids(GeneratedWorld w, List<string> e)
        {
            var c = w.Config;
            if (w.Biome != null && (w.Biome.Layout.M != c.ZoneLayout.M || w.Biome.Nodes.Length != c.ZoneLayout.Count)) e.Add("zone grid does not match the configured stride");
            if (w.Variant != null && w.Variant.Nodes.Length != c.ZoneLayout.Count) e.Add("variant grid does not match the zone stride");
            if (w.Climate == null) return;
            if (w.Climate.TemperatureC.Nodes.Length != c.ClimateLayout.Count || w.Climate.PrecipitationMm.Nodes.Length != c.ClimateLayout.Count) { e.Add("climate nodes do not match the configured stride"); return; }
            for (int i = 0; i < c.ClimateLayout.Count; i++)
            {
                float t = w.Climate.TemperatureC.Nodes[i], p = w.Climate.PrecipitationMm.Nodes[i];
                if (float.IsNaN(t) || float.IsNaN(p) || p < 0) { e.Add($"climate node {i} is invalid"); return; }
            }
        }

        public const float VariantAreaM2 = 4e6f, VariantShareAreaM2 = 16e6f, VariantShareMax = 0.8f;

        static void CheckVariants(GeneratedWorld w, List<string> e)
        {
            if (w.Biome == null || w.Variant == null || w.BiomeIds == null) return;
            var zones = w.Zones;
            int nb = w.BiomeIds.Length, M = Biomes.MaxVariants;
            var count = new int[nb * M];
            for (int i = 0; i < w.Biome.Cells; i++)
            {
                int b = w.Biome[i], v = w.Variant[i];
                if (b < 0)
                {
                    if (v != 0) { e.Add($"cell {i} has variant {v} but no biome"); return; }
                    continue;
                }
                if (v >= M || (v > 0 && zones[b * M + v] == w.BiomeIds[b])) { e.Add($"cell {i} has unknown variant {v} of {w.BiomeIds[b]}"); return; }
                count[b * M + v]++;
            }
            float cell = w.Config.CellMeters * w.Config.CellMeters;
            for (int b = 0; b < nb; b++)
            {
                if (zones[b * M + 1] == w.BiomeIds[b]) continue;
                int total = 0, top = 0, shown = 0;
                for (int v = 0; v < M; v++) { int c = count[b * M + v]; total += c; top = Math.Max(top, c); if (c > 0) shown++; }
                if (total * cell < VariantAreaM2) continue;
                if (shown < 2) e.Add($"{w.BiomeIds[b]} shows {shown} variant over {total} cells");
                else if (total * cell >= VariantShareAreaM2 && top > VariantShareMax * total) e.Add($"{w.BiomeIds[b]} has one variant on {100f * top / total:F0}% of {total} cells");
            }
        }

        public const float ZoneToneStep = 18f, ZoneCoverRatio = 1.5f, ZoneCoverFloor = 0.02f;

        public static List<string> CheckZoneLooks(IReadOnlyList<BiomeDef> defs, ObjectLibrary objects, SurfaceDetail surface)
        {
            var e = new List<string>();
            foreach (var d in defs)
            {
                if (d.Variants.Count < 2) continue;
                int m = d.Variants.Count;
                var zones = new string[m];
                var cover = new float[m];
                var tone = new uint[m];
                var coat = new int[m];
                var tree = new string[m];
                var ground = new string[m];
                for (int v = 0; v < m; v++)
                {
                    string z = zones[v] = d.Id + "/" + d.Variants[v].Id;
                    var t = surface.ToneOf(z) ?? surface.ToneOf(d.Id);
                    tone[v] = t == null ? 0u : t.Tone;
                    coat[v] = surface.CoatOf(z);
                    if (coat[v] < 0) coat[v] = surface.CoatOf(d.Id);
                    float topTree = 0, topGround = 0;
                    foreach (var o in objects.Objects)
                    {
                        if (o.Kind == "structure" || o.Parts.Count == 0) continue;
                        var pl = o.Placement;
                        float a = pl.SizeMinM, b = pl.SizeMaxM, reach = pl.PerHectare * pl.ScaleIn(z) * (a * a + a * b + b * b) / 3f / 10000f;
                        if (reach <= 0) continue;
                        var p = o.Parts[0];
                        if (p.Shape == ObjectPart.Broadleaf || p.Shape == ObjectPart.Conifer)
                        {
                            float spread = ObjectPart.FormSpread[p.Form];
                            reach *= spread * spread;
                            cover[v] += reach;
                            if (reach > topTree) { topTree = reach; tree[v] = o.Id; }
                        }
                        else if (pl.FootRiseM <= 0 && reach > topGround) { topGround = reach; ground[v] = o.Id; }
                    }
                }
                for (int i = 0; i < m; i++)
                    for (int j = i + 1; j < m; j++)
                    {
                        float dr = ((tone[i] >> 16) & 255) - (float)((tone[j] >> 16) & 255), dg = ((tone[i] >> 8) & 255) - (float)((tone[j] >> 8) & 255), db = (tone[i] & 255) - (float)(tone[j] & 255);
                        float dist = (float)Math.Sqrt(dr * dr + dg * dg + db * db);
                        if (dist < ZoneToneStep) e.Add($"{zones[i]} and {zones[j]} share a ground tone (distance {dist:F0})");
                        float hi = Math.Max(cover[i], cover[j]) + ZoneCoverFloor, lo = Math.Min(cover[i], cover[j]) + ZoneCoverFloor;
                        if (hi < ZoneCoverRatio * lo && tree[i] == tree[j] && ground[i] == ground[j] && coat[i] == coat[j])
                            e.Add($"{zones[i]} and {zones[j]} share a stand (cover {cover[i]:F2} vs {cover[j]:F2}, lead tree {tree[i] ?? "none"}, ground {ground[i] ?? "none"})");
                    }
            }
            return e;
        }

        static void CheckRiverBed(GeneratedWorld w, RiverSegment s, List<string> e)
        {
            if (s.X.Count != s.Cells.Count || s.Y.Count != s.Cells.Count) { e.Add($"river {s.Id} has no centreline"); return; }
            int n = w.Config.Size;
            float quantum = SurfaceTolerance + (w.HeightScale < 0 ? 0 : (float)ChunkCodes.Step(w.HeightScale));
            for (int k = 0; k < s.Cells.Count; k++)
            {
                int i = s.Cells[k];
                float reach = Hydrology.ReachCells(w.Config, s.Width[k]) + SurfaceTolerance;
                float dx = s.X[k] - i % n, dy = s.Y[k] - i / n;
                if (dx * dx + dy * dy > reach * reach) { e.Add($"river {s.Id} meanders off its cell at point {k}"); return; }
                if (w.Sea[i] || w.Water.Lake(i) >= 0) continue;
                float bed = Math.Max(Erosion.MinLandHeight, s.Surface[k] - 0.5f * s.Depth[k]);
                if (w.Height[i] > bed + quantum) { e.Add($"river {s.Id} has no bed at point {k}"); return; }
            }
        }

        static void CheckDetail(GeneratedWorld w, TerrainDetail d, List<RiverLine> lines, List<string> e)
        {
            int n = w.Config.Size, ring = Math.Max(0, (int)Math.Ceiling(NearField.CutMaxM / w.Config.CellMeters - 0.5f)), open = w.Config.ReferenceStride;
            var hy = w.Water;
            var mouth = MouthCells(w, lines);
            for (int y = 0; y < n - 1; y++)
                for (int x = 0; x < n - 1; x++)
                {
                    int i = y * n + x;
                    bool wet = (w.Sea[i] || hy.Lake(i) >= 0) && !d.Cells.HasPiece(i);
                    if (wet && d.HeightAt(x, y) != w.Height[i]) { e.Add($"detail moves water cell {i}"); return; }
                    if (w.Height[i] > 0 && w.Height[i + 1] > 0 && w.Height[i + n] > 0 && w.Height[i + n + 1] > 0
                        && !mouth.Contains(i) && d.HeightAt(x + 0.5f, y + 0.5f) <= 0 && LandWithin(w, x, y, ring)) { e.Add($"detail sinks land below the sea near cell {i}"); return; }
                    if (x >= open && y >= open && x < n - 1 - open && y < n - 1 - open && OpenSea(w, i, open) && d.HeightAt(x + 0.5f, y + 0.5f) > 0 && !InFall(w, (x + 0.5f) * w.Config.CellMeters, (y + 0.5f) * w.Config.CellMeters, true))
                    { e.Add($"detail raises open sea above the water near cell {i}"); return; }
                }
            CheckDunes(w, d, e);
            float toe = ShoreToeBend(w, d, out int pairs);
            if (pairs >= ShoreToeMinPairs && toe > ShoreToeMaxBend) e.Add($"beach shore toe creases: median bend {toe:F2} over {pairs} coasts");
        }

        public static float ShoreToeBend(GeneratedWorld w, TerrainDetail d, out int pairs)
        {
            int n = w.Config.Size;
            const int m = 16;
            var bends = new List<float>();
            for (int y = 4; y < n - 4; y++)
                for (int x = 4; x < n - 4; x++)
                {
                    int l = y * n + x;
                    if (w.Sea[l] || w.Sketch == null || w.Sketch.Beach[l] < 0.5f) continue;
                    for (int k = 0; k < 8; k += 2)
                    {
                        int s = Grid.DY[k] * n + Grid.DX[k];
                        if (w.Sea[l - s] || !w.Sea[l + s] || !w.Sea[l + 2 * s] || !w.Sea[l + 3 * s]) continue;
                        float step = w.Height[l] - w.Height[l + s];
                        if (step <= 0) continue;
                        float bend = 0, prev = float.NaN, h0 = NearField.Base(d.Cells, x, y);
                        for (int t = 1; t <= 2 * m; t++)
                        {
                            float h1 = NearField.Base(d.Cells, x + Grid.DX[k] * t / (float)m, y + Grid.DY[k] * t / (float)m);
                            float slope = (h1 - h0) * m;
                            if (!float.IsNaN(prev) && h0 < 0) bend = Math.Max(bend, Math.Abs(slope - prev) * m);
                            prev = slope; h0 = h1;
                        }
                        bends.Add(bend / step);
                    }
                }
            pairs = bends.Count;
            if (pairs == 0) return 0;
            bends.Sort();
            return bends[pairs / 2];
        }

        static bool OpenSea(GeneratedWorld w, int i, int ring)
        {
            int n = w.Config.Size;
            for (int dy = -ring; dy <= 1 + ring; dy++)
                for (int dx = -ring; dx <= 1 + ring; dx++)
                {
                    int j = i + dy * n + dx;
                    if (!w.Sea[j] || w.Height[j] >= 0) return false;
                }
            return true;
        }

        static bool LandWithin(GeneratedWorld w, int x, int y, int ring)
        {
            int n = w.Config.Size;
            for (int v = Math.Max(0, y - ring); v <= Math.Min(n - 1, y + 1 + ring); v++)
                for (int u = Math.Max(0, x - ring); u <= Math.Min(n - 1, x + 1 + ring); u++)
                    if (!(w.Height[v * n + u] > 0)) return false;
            return true;
        }

        static HashSet<int> MouthCells(GeneratedWorld w, List<RiverLine> lines)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            var cells = new HashSet<int>();
            foreach (var l in lines)
            {
                int m = l.X.Length;
                if (!w.Sea[NearField.CellOf(l.X[m - 1], l.Z[m - 1], cm, n)]) continue;
                for (int j = m - 1; j >= 0 && l.S[j] <= 0.5f * Erosion.MinLandHeight + 1e-4f; j--)
                {
                    int r = (int)(l.W[j] / cm) + 2, cx = (int)(l.X[j] / cm), cz = (int)(l.Z[j] / cm);
                    for (int y = Math.Max(0, cz - r); y <= Math.Min(n - 1, cz + r); y++)
                        for (int x = Math.Max(0, cx - r); x <= Math.Min(n - 1, cx + r); x++) cells.Add(y * n + x);
                }
            }
            return cells;
        }

        public const float ReliefRockMax = 0.25f, SeamEpsilonM = 0.01f, SeamTolerance = 0.05f, MeshTolerance = 0.25f, BankTolerance = 0.05f, NearStepM = 1f, MouthDepthM = 0.2f;
        public const int SeamStride = 3, NearCells = 24;

        public const float BedPaintM = 0.3f, FallPoolDepthM = 0.5f, FallEdgeM = 1f, FallEdgeShare = 0.5f, IsleTolerance = 0.05f, IsleProbe = 0.25f, IsleAboveM = 0.5f;
        public const int IsleRows = 4;

        static void CheckCoastSteps(GeneratedWorld w, List<RiverLine> lines, List<string> e)
        {
            foreach (var l in lines)
                for (int k = 0; k < l.X.Length; k++)
                    if (l.P[k] > 0 && Hydrology.NearSea(w.Config, w.Sea, l.X[k], l.Z[k]))
                    {
                        e.Add($"river step plunges at {l.X[k]:F0},{l.Z[k]:F0} within {Hydrology.FallCoastCells} cells of the sea");
                        return;
                    }
        }

        public static bool CheckFallRuns(RiverSegment s, in RiverFall f, List<string> e)
        {
            var runs = Hydrology.LipRuns(f);
            float lim = f.SheetHalf + IsleTolerance;
            for (int r = 0; r < runs.Count; r += 2)
            {
                bool bad = runs[r] < -lim || runs[r + 1] > lim || runs[r + 1] < runs[r] || r > 0 && runs[r] <= runs[r - 1];
                if (!bad) continue;
                e.Add($"river {s.Id} fall at {f.LipX:F0},{f.LipZ:F0} has lip runs out of order or outside its sheet: run {runs[r]:F1} to {runs[r + 1]:F1}, half {f.SheetHalf:F1}");
                return true;
            }
            return false;
        }

        static void CheckFalls(GeneratedWorld w, TerrainDetail d, List<string> e)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            var hy = w.Water;
            bool pool = false, edge = false, lake = false, sheet = false, shelf = false, isle = false, bare = false, centre = false, runOrder = false, stack = false, level = false, fill = false;
            foreach (var s in hy.Rivers)
                for (int i = 0; i < s.Falls.Count; i++)
                {
                    var f = s.Falls[i];
                    if (!stack && i > 0 && Hydrology.Overlaps(f, s.Falls[i - 1]))
                    {
                        stack = true;
                        e.Add($"river {s.Id} fall at {f.LipX:F0},{f.LipZ:F0} and the fall above at {s.Falls[i - 1].LipX:F0},{s.Falls[i - 1].LipZ:F0} have a lip inside the other's pool");
                    }
                    float stage = Hydrology.Stage(w.Config, s, f.K);
                    if (!level && Math.Abs(f.LipY - stage) > SurfaceTolerance)
                    {
                        level = true;
                        e.Add($"river {s.Id} fall at {f.LipX:F0},{f.LipZ:F0} has its lip off the river's level where it stands: lip {f.LipY:F1}, river {stage:F1}");
                    }
                    int lip = Cell(n, cm, f.LipX, f.LipZ), bottom = Cell(n, cm, f.BaseX, f.BaseZ);
                    bool wetLip = w.Sea[lip] || hy.Lake(lip) >= 0, wetBase = w.Sea[bottom] || hy.Lake(bottom) >= 0;
                    if (!lake && (wetLip || wetBase && f.BaseY < w.Surface(bottom) - SurfaceTolerance))
                    {
                        lake = true;
                        e.Add($"river {s.Id} fall at {f.LipX:F0},{f.LipZ:F0} lies inside a {(w.Sea[lip] || w.Sea[bottom] ? "sea" : "lake")}: lip {f.LipY:F1}, base {f.BaseY:F1}, water {w.Surface(wetLip ? lip : bottom):F1}");
                    }
                    float up = d.Sample(f.LipX - f.DirX * FallEdgeM, f.LipZ - f.DirZ * FallEdgeM), down = d.Sample(f.BaseX + f.DirX * FallEdgeM, f.BaseZ + f.DirZ * FallEdgeM);
                    if (!edge && (f.Drop < Hydrology.FallMinDrop || up - down < FallEdgeShare * f.Drop && !UnderLake(w, f.LipX - f.DirX * FallEdgeM, f.LipZ - f.DirZ * FallEdgeM, up) && !UnderLake(w, f.BaseX + f.DirX * FallEdgeM, f.BaseZ + f.DirZ * FallEdgeM, down)))
                    {
                        edge = true;
                        e.Add($"river {s.Id} fall at {f.LipX:F0},{f.LipZ:F0} has no lip above its base: drop {f.Drop:F1}, ground {up:F1} above to {down:F1} below");
                    }
                    if (!runOrder) runOrder = CheckFallRuns(s, f, e);
                    if (wetBase || f.BaseY < Erosion.MinLandHeight + FallPoolDepthM) continue;
                    float cx = f.LipX + f.DirX * f.PoolCentre, cz = f.LipZ + f.DirZ * f.PoolCentre, g = d.Sample(cx, cz);
                    if (!pool && g > f.BaseY - FallPoolDepthM)
                    {
                        pool = true;
                        e.Add($"river {s.Id} fall at {f.LipX:F0},{f.LipZ:F0} has no plunge pool: ground {g:F1} at {cx:F0},{cz:F0}, water {f.BaseY:F1}");
                    }
                    if (!fill)
                    {
                        float raise = PoolFill(w, d, f, out float fx, out float fz), rise = NearField.Rise(0.5f * f.Width);
                        if (raise > rise)
                        {
                            fill = true;
                            e.Add($"river {s.Id} fall at {f.LipX:F0},{f.LipZ:F0} has its pool standing on bank fill: {raise:F1} m at {fx:F0},{fz:F0}, a bank rises {rise:F1}");
                        }
                    }
                    float th = Hydrology.FallThrow(f.Drop);
                    var runs = Hydrology.LipRuns(f);
                    for (int r = 0; r < runs.Count; r += 2)
                        for (float a = runs[r]; a <= runs[r + 1]; a += 0.5f * NearStepM)
                        {
                            Hydrology.LipAt(f, a, out float lx, out float lz);
                            float x = lx + f.DirX * th, z = lz + f.DirZ * th, h = d.Sample(x, z);
                            if (!sheet && h > f.BaseY + BankTolerance)
                            {
                                sheet = true;
                                e.Add($"river {s.Id} fall at {f.LipX:F0},{f.LipZ:F0} has rock inside its sheet foot: ground {h:F1} at {x:F0},{z:F0}, {a:F1} m off centre, water {f.BaseY:F1}");
                            }
                            if (isle || runs.Count < 4) continue;
                            for (int k = 1; k <= IsleRows; k++)
                            {
                                float y = f.Drop * k / IsleRows, t = Hydrology.FallThrow(y), ix = lx + f.DirX * t, iz = lz + f.DirZ * t, gi = d.Sample(ix, iz);
                                if (gi <= f.LipY - y + IsleTolerance) continue;
                                isle = true;
                                e.Add($"river {s.Id} fall at {f.LipX:F0},{f.LipZ:F0} has rock inside a curtain beside its islands: ground {gi:F1} at {ix:F0},{iz:F0}, {a:F1} m off centre, sheet {f.LipY - y:F1}");
                                break;
                            }
                        }
                    for (int r = 2; !centre && r < runs.Count; r += 2)
                    {
                        if (runs[r - 1] >= 0 || runs[r] <= 0) continue;
                        centre = true;
                        e.Add($"river {s.Id} fall at {f.LipX:F0},{f.LipZ:F0} has a lip island across its channel: gap {runs[r - 1]:F1} to {runs[r]:F1} m off centre");
                    }
                    for (int r = 2; !bare && r < runs.Count; r += 2)
                    {
                        float mid = 0.5f * (runs[r - 1] + runs[r]), back = IsleProbe * (runs[r] - runs[r - 1]);
                        Hydrology.LipAt(f, mid, out float lx, out float lz);
                        float x = lx - f.DirX * back, z = lz - f.DirZ * back, h = d.Sample(x, z);
                        if (h >= f.LipY + IsleAboveM) continue;
                        bare = true;
                        e.Add($"river {s.Id} fall at {f.LipX:F0},{f.LipZ:F0} has a lip gap with no island: ground {h:F1} at {x:F0},{z:F0}, water {f.LipY:F1}");
                    }
                    for (int k = 0; !shelf && f.LipPts != null && k < f.LipPts.Length; k += 2)
                    {
                        float x = f.LipPts[k] - f.DirX * FallEdgeM, z = f.LipPts[k + 1] - f.DirZ * FallEdgeM, h = d.Sample(x, z);
                        if (h <= f.LipY + BankTolerance) continue;
                        shelf = true;
                        e.Add($"river {s.Id} shelf fall at {f.LipX:F0},{f.LipZ:F0} has a dry lip: ground {h:F1} at {x:F0},{z:F0}, water {f.LipY:F1}");
                    }
                }
        }

        public static float PoolFill(GeneratedWorld w, TerrainDetail d, in RiverFall f, out float x, out float z)
        {
            float sure = (1 - 0.6f * NearField.FallRadiusNoise) * f.PoolRadius, most = 0;
            x = f.LipX + f.DirX * f.PoolCentre;
            z = f.LipZ + f.DirZ * f.PoolCentre;
            for (float a = -sure; a <= sure; a += NearStepM)
            {
                Hydrology.LipAt(f, a, out float lx, out float lz);
                float half = (float)Math.Sqrt(sure * sure - a * a);
                for (float t = Math.Max(NearField.FallJagM + NearField.FallBlendM, f.PoolCentre - half); t <= f.PoolCentre + half; t += NearStepM)
                {
                    float px = lx + f.DirX * t, pz = lz + f.DirZ * t, raise = d.Fill(px, pz);
                    if (raise <= most || UnderLake(w, px, pz, f.BaseY)) continue;
                    most = raise;
                    x = px;
                    z = pz;
                }
            }
            return most;
        }

        static void CheckFallPools(GeneratedWorld w, List<RiverPiece> pieces, List<RiverLine> lines, List<string> e)
        {
            foreach (var q in pieces)
            {
                if (q.Fr <= 0) continue;
                foreach (var s in w.Water.Rivers)
                    foreach (var f in s.Falls)
                        if (f.LipX == q.Lx && f.LipZ == q.Lz && (f.PoolRadius != q.Fr || f.PoolCentre != q.Fc))
                        {
                            e.Add($"river {s.Id} fall at {f.LipX:F0},{f.LipZ:F0} draws a {f.PoolRadius:F2} m pool at {f.PoolCentre:F2} m but carves {q.Fr:F2} m at {q.Fc:F2} m");
                            return;
                        }
            }
            foreach (var l in lines)
                for (int k = 1; k < l.X.Length; k++)
                {
                    if (Array.IndexOf(l.Lip, k - 1) >= 0 || !NearField.StepFall(l, k, out _, out _, out float half, out _, out float r)) continue;
                    if (2 * half > NearField.StepSpan * NearField.StepDropMax)
                    {
                        e.Add($"river step fall at {l.X[k]:F0},{l.Z[k]:F0} stands straight across a {2 * half:F1} m wide channel");
                        return;
                    }
                    if (r > 0 && r <= half + 1e-4f) continue;
                    e.Add($"river step fall at {l.X[k]:F0},{l.Z[k]:F0} draws a {r:F2} m pool in a {half:F2} m carved channel");
                    return;
                }
        }

        static int Cell(int n, float cm, float x, float z)
        {
            int cx = Math.Max(0, Math.Min(n - 1, (int)Math.Floor(x / cm + 0.5f))), cz = Math.Max(0, Math.Min(n - 1, (int)Math.Floor(z / cm + 0.5f)));
            return cz * n + cx;
        }

        public static void CheckShoreGround(GeneratedWorld w, SparseBytes ground, List<string> e)
        {
            var s = w.Materials?.Surface;
            if (s == null || ground == null || w.Biome == null || w.BiomeIds == null) return;
            var table = w.Materials.GroundTable();
            int n = w.Config.Size, bad = 0, first = 0;
            for (int i = 0; i < ground.Length; i++)
            {
                if (w.Sea[i] || w.Biome[i] < 0 || WaterQuery.Wash(w, i % n, i / n, w.Height[i] + SurfaceDetail.ShoreJitterM) <= 0.5f) continue;
                string id = ground[i] < table.Count ? table[ground[i]].Id : "";
                if (id == s.ShoreMaterial || id == s.ShoreGravel || EruptionLayers.At(w.Erupted, i % n, i / n, w.Height[i]) != EruptionLayers.None) continue;
                if (bad++ == 0) first = i;
            }
            if (bad > 0) e.Add($"{bad} washed shore cells wear ground that is neither sand nor gravel, first {first % n},{first / n}");
        }

        public static void CheckBedGround(GeneratedWorld w, SparseBytes ground, List<string> e)
        {
            var s = w.Materials?.Surface;
            if (s == null || ground == null || w.Biome == null || w.BiomeIds == null) return;
            var table = w.Materials.GroundTable();
            var beds = new bool[table.Count];
            foreach (var l in s.Bed) beds[table.IndexOf(w.Materials.Find(l.Material))] = true;
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            var level = WaterQuery.LevelGrid(w);
            var shape = TerrainDetail.WaterShape(w);
            var bad = new bool[n * n];
            var inland = new bool[n * n];
            var holes = new bool[n * n];
            Workers.For(0, n, y =>
            {
                for (int x = 0, i = y * n; x < n; x++, i++)
                {
                    holes[i] = LakeHole(w, x, y);
                    inland[i] = level[i] > 0 && !w.Sea[i] && WaterQuery.Beach(w.ShoreM(i)) - SurfaceDetail.TidalJitter > 0.5f && ground[i] < table.Count && table[ground[i]].Id != s.ShoreMaterial
                        && EruptionLayers.At(w.Erupted, x, y, w.Height[i]) == EruptionLayers.None && NearField.Sample(shape, x * cm, y * cm) < level[i];
                    if (level[i] <= 0 || w.Sea[i] || (ground[i] < beds.Length && (beds[ground[i]] || table[ground[i]].Id == s.ShoreMaterial))) continue;
                    if (EruptionLayers.At(w.Erupted, x, y, w.Height[i]) != EruptionLayers.None) continue;
                    bad[i] = NearField.Sample(shape, x * cm, y * cm) < level[i] - BedPaintM;
                }
            });
            int first = Array.IndexOf(bad, true);
            if (first >= 0) e.Add($"{Array.FindAll(bad, b => b).Length} cells of river or lake bed wear land ground, first {first % n},{first / n}");
            first = Array.IndexOf(inland, true);
            if (first >= 0) e.Add($"{Array.FindAll(inland, b => b).Length} cells of river bed by the sea are not sand like the sea bed, first {first % n},{first / n}");
            first = Array.IndexOf(holes, true);
            if (first >= 0) e.Add($"{Array.FindAll(holes, b => b).Length} cells by a lake lie under its level without its water, first {first % n},{first / n}");
        }

        static bool LakeHole(GeneratedWorld w, int x, int y)
        {
            int n = w.Config.Size, i = y * n + x;
            if (w.Water == null || w.Sea[i] || WaterQuery.LakeHeight(w, x, y) != float.MinValue) return false;
            for (int k = 0; k < 8; k++)
            {
                int nx = x + Grid.DX[k], ny = y + Grid.DY[k], id = nx < 0 || ny < 0 || nx >= n || ny >= n ? -1 : w.Water.Lake(ny * n + nx);
                if (id >= 0 && w.HeightOf(i) >= w.Water.Lakes[id].Level - 0.5f * WaterQuery.LakeLift) return true;
            }
            return false;
        }

        static void CheckNearField(GeneratedWorld w, TerrainDetail d, List<RiverLine> lines, List<string> e)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            var pieces = new List<RiverPiece>(d.Arrays.Pieces);
            var pools = pieces.FindAll(q => q.Fr > 0);
            var spots = new List<(float, float)>();
            for (int y = 1; y < n - 1; y += SeamStride)
                for (int x = 1; x < n - 1; x += SeamStride)
                    if (!w.Sea[y * n + x]) spots.Add((x * cm, y * cm));
            foreach (var p in pieces) spots.Add((0.5f * (p.Ax + p.Bx), 0.5f * (p.Az + p.Bz)));
            var jumps = new string[spots.Count];
            Workers.For(0, spots.Count, k => jumps[k] = SeamFault(spots[k].Item1, spots[k].Item2));
            foreach (var fault in jumps) if (fault != null) { e.Add(fault); return; }
            string SeamFault(float sx, float sz)
            {
                for (int half = 0; half < 2; half++)
                {
                    float bx = (float)Math.Floor(sx / cm) * cm + half * 0.5f * cm, bz = (float)Math.Floor(sz / cm) * cm + half * 0.5f * cm;
                    float jx = Jump(d, bx, sz, 1, 0), jz = Jump(d, sx, bz, 0, 1);
                    if (jx > SeamTolerance && InFall(w, bx, sz)) jx = 0;
                    if (jz > SeamTolerance && InFall(w, sx, bz)) jz = 0;
                    if (jx > SeamTolerance) return $"near field jumps {jx:F2} m across x = {bx:F1} at z = {sz:F0}";
                    if (jz > SeamTolerance) return $"near field jumps {jz:F2} m across z = {bz:F1} at x = {sx:F0}";
                }
                return null;
            }

            int top = 0;
            for (int i = 1; i < w.Height.Length; i++) if (w.Height[i] > w.Height[top]) top = i;
            var areas = new List<(float, float)> { (top % n * cm, top / n * cm) };
            if (pieces.Count > 0) areas.Add((pieces[pieces.Count / 2].Ax, pieces[pieces.Count / 2].Az));
            var ground = new DetailGround { Detail = d };
            var none = new EditArray { Items = Array.Empty<FeatureEdit>() };
            var heights = new string[areas.Count];
            Workers.For(0, areas.Count, k => heights[k] = HeightFault(areas[k].Item1, areas[k].Item2));
            foreach (var fault in heights) if (fault != null) { e.Add(fault); return; }
            string HeightFault(float ax, float az)
            {
                var c = new NetsChunk { X0 = (int)Math.Floor(ax / NearStepM) - NearCells / 2, Z0 = (int)Math.Floor(az / NearStepM) - NearCells / 2, Cells = NearCells, StepM = NearStepM };
                var f = new NetsBuffers();
                SurfaceNets.Heightfield(new DetailColumns { Detail = d, StepM = NearStepM }, c, ref f);
                for (int t = 0; t < f.Tris.Count; t += 7)
                {
                    int v = 6 * f.Tris[t];
                    float x = f.Verts[v], y = f.Verts[v + 1], z = f.Verts[v + 2], wy = y + 0.5f;
                    Walk.Step(ground, none, LatticeStepM, ref x, ref wy, ref z, 0, 0, Walk.Reach);
                    bool off = MeshOff(d, x, y, z, out float h);
                    if (Math.Abs(wy - h) > SeamEpsilonM && wy > y + 0.5f - Walk.Reach + SeamEpsilonM || off && !InFall(w, x, z, true)) return $"collision height {wy:F2} differs from mesh height {y:F2} at {x:F0},{z:F0}";
                }
                return null;
            }

            var crowd = CrowdBounds(pieces);
            var banks = new string[pieces.Count];
            Workers.For(0, pieces.Count, p => banks[p] = BankFault(p));
            foreach (var fault in banks) if (fault != null) { e.Add(fault); return; }
            string BankFault(int p)
            {
                var q = pieces[p];
                float mx = 0.5f * (q.Ax + q.Bx), mz = 0.5f * (q.Az + q.Bz), ex = q.Bx - q.Ax, ez = q.Bz - q.Az, l = (float)Math.Sqrt(ex * ex + ez * ez);
                if (l < 1e-3f || w.Sea[NearField.CellOf(q.Ax, q.Az, cm, n)] || w.Sea[NearField.CellOf(q.Bx, q.Bz, cm, n)]) return null;
                float s = 0.5f * (q.Sa + q.Sb), hw = 0.5f * (q.Wa + q.Wb), depth = 0.5f * (q.Da + q.Db), reach = hw + NearField.Bank(hw);
                if (!Crowded(pieces, crowd, p, mx, mz, -1, float.MinValue) && depth > 0.2f && s > Erosion.MinLandHeight + depth && d.Sample(mx, mz) > s - 0.1f * depth)
                    return $"river bed at {mx:F0},{mz:F0} sits above its water {s:F1}";
                for (int side = -1; side <= 1; side += 2)
                {
                    float bx = mx + side * ez / l * reach, bz = mz - side * ex / l * reach;
                    int bc = NearField.CellOf(bx, bz, cm, n);
                    if (s < Erosion.MinLandHeight || w.Sea[bc] || w.Water.Lake(bc) >= 0 || Crowded(pieces, crowd, p, bx, bz, reach, s) || InFall(w, bx, bz) || pools.Exists(o => NearField.InPoolWater(o, bx, bz))) continue;
                    float h = d.Sample(bx, bz), held = Math.Min(s, Math.Min(q.Sa, q.Sb) + NearField.Rise(hw));
                    if (h < held - BankTolerance && !UnderLake(w, bx, bz, h) && !Ridge(d, mx, mz, bx, bz, hw, reach, held)) return $"river at {mx:F0},{mz:F0} spills over its bank at {bx:F0},{bz:F0}: bank {h:F1}, water {held:F1}";
                }
                return null;
            }

            CheckFallPools(w, pieces, lines, e);
            foreach (var l in lines)
                for (int f = 0; f < l.Lip.Length; f++)
                {
                    var fall = l.Falls[f];
                    float run = 0, reach = NearField.PoolReach(fall.PoolCentre, fall.PoolRadius);
                    for (int k = l.Lip[f] + 1; k + 1 < l.X.Length && run < reach; k++)
                    {
                        float ex = l.X[k + 1] - l.X[k], ez = l.Z[k + 1] - l.Z[k], len = (float)Math.Sqrt(ex * ex + ez * ez);
                        for (float a = 0; a < len && run + a < reach; a += NearStepM)
                        {
                            float x = l.X[k] + ex * a / len, z = l.Z[k] + ez * a / len, g = d.Sample(x, z);
                            if (run + a > NearField.FallJagM + NearStepM && g > fall.BaseY + BankTolerance) { e.Add($"plunge pool below fall at {fall.LipX:F0},{fall.LipZ:F0} has no outlet: ground {g:F1} at {x:F0},{z:F0}, {run + a:F0} m down, above water {fall.BaseY:F1}"); return; }
                        }
                        run += len;
                    }
                }
        }

        public static bool MeshOff(TerrainDetail d, float x, float y, float z, out float h)
        {
            h = d.Sample(x, z);
            float he = d.Sample(x + NearStepM, z), hw = d.Sample(x - NearStepM, z), hn = d.Sample(x, z + NearStepM), hs = d.Sample(x, z - NearStepM);
            float bend = Math.Max(Math.Abs(he + hw - 2 * h), Math.Abs(hn + hs - 2 * h)), gx = (he - hw) / (2 * NearStepM), gz = (hn - hs) / (2 * NearStepM);
            return Math.Abs(h - y) / (float)Math.Sqrt(1 + gx * gx + gz * gz) > MeshTolerance + 0.25f * bend;
        }

        static void CheckRiverMouths(GeneratedWorld w, TerrainDetail d, List<RiverLine> lines, List<string> e)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            foreach (var l in lines)
            {
                int m = l.X.Length;
                if (!w.Sea[NearField.CellOf(l.X[m - 1], l.Z[m - 1], cm, n)]) continue;
                int k = m - 1;
                while (k > 0 && w.Sea[NearField.CellOf(l.X[k - 1], l.Z[k - 1], cm, n)]) k--;
                for (int j = k - 1; j >= 0 && l.S[j] <= 0.5f * Erosion.MinLandHeight + 1e-4f; j--)
                {
                    float g = d.Sample(l.X[j], l.Z[j]);
                    if (g > -MouthDepthM && !InFall(w, l.X[j], l.Z[j], true)) { e.Add($"river mouth at {l.X[j]:F0},{l.Z[j]:F0} is too shallow for the sea to run in: ground {g:F2} above {-MouthDepthM:F2}"); return; }
                }
                for (int j = Math.Max(0, k - 1); j + 1 < m; j++)
                {
                    float ex = l.X[j + 1] - l.X[j], ez = l.Z[j + 1] - l.Z[j], len = (float)Math.Sqrt(ex * ex + ez * ez);
                    bool foot = j > 0 && Math.Abs(l.X[j - 1] - l.X[j]) + Math.Abs(l.Z[j - 1] - l.Z[j]) < NearStepM && l.S[j - 1] > l.S[j];
                    for (float a = foot ? NearStepM : 0; a < len; a += NearStepM)
                    {
                        float t = a / len, x = l.X[j] + ex * t, z = l.Z[j] + ez * t, s = Math.Max(0, l.S[j] + (l.S[j + 1] - l.S[j]) * t), g = d.Sample(x, z);
                        if (g > s + BankTolerance) { e.Add($"river mouth at {x:F0},{z:F0} has a land lip: ground {g:F1} above water {s:F1}"); return; }
                    }
                }
            }
        }

        static void CheckLakeOutlets(GeneratedWorld w, TerrainDetail d, List<RiverLine> lines, List<string> e)
        {
            var hy = w.Water;
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            var lineOf = new RiverLine[hy.Rivers.Count];
            for (int r = 0, l = 0; r < hy.Rivers.Count; r++) if (hy.Rivers[r].Cells.Count >= 2) lineOf[r] = lines[l++];
            var spill = NearField.Spills(hy);
            foreach (var lake in hy.Lakes)
            {
                if (lake.Outlet < 0 || lake.Outflow < w.Config.RiverMinDischarge || hy.Receiver == null) continue;
                int c = lake.Below, steps = 0;
                while (!w.Sea[c] && hy.Lake(c) < 0 && hy.Receiver[c] != c && steps++ < n * n) c = hy.Receiver[c];
                if (!w.Sea[c]) continue;
                int below = lake.Below;
                int first = hy.Rivers.FindIndex(s => s.Cells.Count >= 2 && s.Cells.Contains(below));
                if (first < 0 || lineOf[first] == null) { e.Add($"lake {lake.Id} drains to the sea with no outlet river"); continue; }
                float px = lake.Outlet % n * cm, pz = lake.Outlet / n * cm, ps = lake.Level;
                int start = 0;
                if (hy.Rivers[first].Cells[0] != below || spill[below] != lake)
                {
                    var l0 = lineOf[first]; float bx = below % n * cm, bz = below / n * cm, near = float.MaxValue;
                    for (int j = 0; j < l0.X.Length; j++)
                    {
                        float dd = (l0.X[j] - bx) * (l0.X[j] - bx) + (l0.Z[j] - bz) * (l0.Z[j] - bz);
                        if (dd < near) { near = dd; start = j; }
                    }
                }
                for (int r = first; r >= 0; r = hy.Rivers[r].End == RiverEnd.Junction ? hy.Rivers[r].Downstream : -1)
                {
                    var l = lineOf[r];
                    if (l == null) break;
                    bool blocked = false;
                    for (int j = start - 1; j + 1 < l.X.Length && !blocked; j++)
                    {
                        float ax = j < start ? px : l.X[j], az = j < start ? pz : l.Z[j], sa = j < start ? ps : l.S[j];
                        float ex = l.X[j + 1] - ax, ez = l.Z[j + 1] - az, len = (float)Math.Sqrt(ex * ex + ez * ez);
                        for (float a = 0; a < len; a += NearStepM)
                        {
                            float t = a / len, x = ax + ex * t, z = az + ez * t, s = Math.Max(0, sa + (l.S[j + 1] - sa) * t), g = d.Sample(x, z);
                            int ci = NearField.CellOf(x, z, cm, n);
                            if (hy.Lake(ci) == lake.Id || hy.Cover(ci) == lake.Id) s = Math.Max(s, lake.Level);
                            if (g > s + BankTolerance && !InFall(w, x, z, true))
                            { e.Add($"lake {lake.Id} outlet to the sea is blocked at {x:F0},{z:F0}: ground {g:F1} above water {s:F1}"); blocked = true; break; }
                        }
                    }
                    if (blocked) break;
                    if (hy.Rivers[r].End != RiverEnd.Junction) break;
                    int m = l.X.Length - 1;
                    px = l.X[m]; pz = l.Z[m]; ps = l.S[m]; start = 0;
                }
            }
        }

        static bool Ridge(TerrainDetail d, float mx, float mz, float bx, float bz, float hw, float reach, float held)
        {
            for (float r = hw + NearStepM; r < reach; r += NearStepM)
            {
                float u = r / reach;
                if (d.Sample(mx + (bx - mx) * u, mz + (bz - mz) * u) >= held) return true;
            }
            return false;
        }

        static bool UnderLake(GeneratedWorld w, float x, float z, float h)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            int x0 = (int)Math.Floor(x / cm), z0 = (int)Math.Floor(z / cm);
            var hy = w.Water;
            for (int k = 0; k < 4; k++)
            {
                int cx = Math.Min(Math.Max(x0 + (k & 1), 0), n - 1), cz = Math.Min(Math.Max(z0 + (k >> 1), 0), n - 1), c = cz * n + cx;
                int id = hy.Lake(c) >= 0 ? hy.Lake(c) : hy.Cover(c);
                if (id >= 0 && hy.Lakes[id].Level >= h - BankTolerance) return true;
            }
            return false;
        }

        public static void CheckLakeJoins(GeneratedWorld w, TerrainDetail d, List<string> e)
        {
            var hy = w.Water;
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            var open = new sbyte[n * n];
            var seen = new int[n * n];
            var queue = new List<int>();
            int stamp = 0;
            bool Wet(int c, Lake lake)
            {
                if (hy.Lake(c) != lake.Id && hy.Cover(c) != lake.Id) return false;
                if (open[c] == 0) open[c] = (sbyte)(d.Sample(c % n * cm, c / n * cm) <= lake.Level + BankTolerance ? 1 : -1);
                return open[c] > 0;
            }
            bool Reaches(int from, Lake lake, int body, float head)
            {
                stamp++;
                queue.Clear();
                if (!Wet(from, lake) && d.Sample(from % n * cm, from / n * cm) > head + BankTolerance) return false;
                queue.Add(from); seen[from] = stamp;
                for (int q = 0; q < queue.Count; q++)
                {
                    int c = queue[q], x = c % n, z = c / n;
                    if (c == body) return true;
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = x + dx, nz = z + dz, m = nz * n + nx;
                            if (nx < 0 || nz < 0 || nx >= n || nz >= n || seen[m] == stamp) continue;
                            seen[m] = stamp;
                            if (Wet(m, lake)) queue.Add(m);
                        }
                }
                return false;
            }
            var body = new int[hy.Lakes.Count];
            foreach (var lake in hy.Lakes)
            {
                int b = -1;
                foreach (int c in lake.Cells) if (b < 0 || w.Height[c] < w.Height[b]) b = c;
                body[lake.Id] = b;
                if (b >= 0 && lake.Outlet >= 0 && lake.Outflow >= w.Config.RiverMinDischarge && !Reaches(lake.Outlet, lake, b, lake.Level))
                    e.Add($"lake {lake.Id} outlet at {lake.Outlet % n * cm:F0},{lake.Outlet / n * cm:F0} has no open water to the lake body");
            }
            foreach (var s in hy.Rivers)
            {
                if (s.End != RiverEnd.Lake || s.LakeId < 0) continue;
                var lake = hy.Lakes[s.LakeId];
                int last = s.Cells[s.Cells.Count - 1];
                if (body[lake.Id] >= 0 && !Reaches(last, lake, body[lake.Id], s.Cells.Count > 1 ? Math.Max(lake.Level, w.Surface(s.Cells[s.Cells.Count - 2])) : lake.Level))
                    e.Add($"river {s.Id} ends at {last % n * cm:F0},{last / n * cm:F0} with no open water to lake {lake.Id}");
            }
        }

        static bool InFall(GeneratedWorld w, float x, float z, bool wall = false)
        {
            foreach (var s in w.Water.Rivers)
                foreach (var f in s.Falls)
                {
                    float dx = x - f.LipX, dz = z - f.LipZ, along = dx * f.DirX + dz * f.DirZ, side = dx * f.DirZ - dz * f.DirX, fs = f.ShelfHalf;
                    if (fs > 0)
                    {
                        float u = Math.Max(-1f, Math.Min(1f, side / fs));
                        along -= f.ShelfBow * u * u;
                    }
                    side = Math.Max(0, Math.Abs(side) - fs);
                    float c = f.PoolCentre, r = NearField.PoolReach(f.PoolCentre, f.PoolRadius) - c + NearStepM;
                    float lip = NearField.FallJagM + NearStepM, span = f.Width + NearField.PoolReach(f.PoolCentre, f.PoolRadius) + f.Drop / NearField.FallOutletSlope;
                    if (along <= lip && along >= -lip - Math.Max(0, side - 0.5f * f.Width) && side <= span) return true;
                    if (wall && along >= -NearField.FallJagM - NearStepM && (along - c) * (along - c) + side * side < r * r) return true;
                }
            return false;
        }

        static float Jump(TerrainDetail d, float x, float z, float ux, float uz)
        {
            float e = SeamEpsilonM;
            float a = d.Sample(x - 3 * e * ux, z - 3 * e * uz), b = d.Sample(x - e * ux, z - e * uz), c = d.Sample(x + e * ux, z + e * uz), f = d.Sample(x + 3 * e * ux, z + 3 * e * uz);
            return Math.Abs(c - b) - 1.5f * Math.Max(Math.Abs(b - a), Math.Abs(f - c));
        }

        const int CrowdBlock = 16;

        static float[] CrowdBounds(List<RiverPiece> pieces)
        {
            int n = pieces.Count, blocks = (n + CrowdBlock - 1) / CrowdBlock;
            var b = new float[6 * (n + blocks)];
            for (int r = 0; r < n; r++)
            {
                var q = pieces[r];
                float hw = Math.Max(q.Wa, q.Wb), wb = hw + NearField.Bank(hw), slack = Math.Abs(q.Fb) * (float)Math.Sqrt(q.Ux * q.Ux + q.Uz * q.Uz) + 1;
                b[6 * r] = Math.Min(q.Ax, q.Bx); b[6 * r + 1] = Math.Max(q.Ax, q.Bx);
                b[6 * r + 2] = Math.Min(q.Az, q.Bz); b[6 * r + 3] = Math.Max(q.Az, q.Bz);
                b[6 * r + 4] = Math.Max(hw, wb) + slack; b[6 * r + 5] = wb + slack - Math.Min(q.Sa, q.Sb);
            }
            for (int k = 0; k < blocks; k++)
            {
                int o = 6 * (n + k);
                b[o] = b[o + 2] = float.MaxValue;
                b[o + 1] = b[o + 3] = b[o + 4] = b[o + 5] = float.MinValue;
                for (int r = k * CrowdBlock; r < Math.Min(n, (k + 1) * CrowdBlock); r++)
                {
                    b[o] = Math.Min(b[o], b[6 * r]); b[o + 1] = Math.Max(b[o + 1], b[6 * r + 1]);
                    b[o + 2] = Math.Min(b[o + 2], b[6 * r + 2]); b[o + 3] = Math.Max(b[o + 3], b[6 * r + 3]);
                    b[o + 4] = Math.Max(b[o + 4], b[6 * r + 4]); b[o + 5] = Math.Max(b[o + 5], b[6 * r + 5]);
                }
            }
            return b;
        }

        static bool Outside(float[] b, int o, float x, float z, float stage)
        {
            float bx = Math.Max(0, Math.Max(b[o] - x, x - b[o + 1])), bz = Math.Max(0, Math.Max(b[o + 2] - z, z - b[o + 3])), far = Math.Max(b[o + 4], b[o + 5] + stage);
            return bx > far || bz > far || bx * bx + bz * bz > far * far;
        }

        static bool Crowded(List<RiverPiece> pieces, float[] bounds, int self, float x, float z, float own, float stage)
        {
            int n = pieces.Count;
            for (int k = 0; k * CrowdBlock < n; k++)
            {
                if (Outside(bounds, 6 * (n + k), x, z, stage)) continue;
                for (int r = k * CrowdBlock; r < Math.Min(n, (k + 1) * CrowdBlock); r++)
                {
                    if (r == self || Outside(bounds, 6 * r, x, z, stage)) continue;
                    var q = pieces[r];
                    NearField.Project(q, x, z, out float d, out float t);
                    float hw = q.Wa + (q.Wb - q.Wa) * t, s = q.Sa + (q.Sb - q.Sa) * t;
                    float wb = hw + NearField.Bank(hw);
                    if (d < hw || d < wb - 0.5f && (own < 0 || d < own - 0.5f || s < stage + BankTolerance)) return true;
                    if (Math.Abs(r - self) > 2 && s < stage && d < wb + stage - s) return true;
                }
            }
            return false;
        }

        public const float SharpBend = 0.06f, BarLead = 0.15f, BendShare = 0.7f, SteepGradient = 0.04f, StepRatio = 2.5f, StepShare = 0.8f, PlungeFrac = 0.25f, CutBankAt = 0.3f, WallSlopeSkip = 0.5f;
        public const int MinBends = 6, MinSteep = 4, StepWindow = 16;

        static void CheckRiverShape(GeneratedWorld w, TerrainDetail d, List<string> e)
        {
            float cm = w.Config.CellMeters;
            int n = w.Config.Size;
            var starts = d.PieceStarts;
            var pieces = new List<RiverPiece>(d.Arrays.Pieces);
            var box = Boxes(pieces);
            int bends = 0, cut = 0, steep = 0, stepped = 0, falls = 0, plunged = 0;
            for (int p = 2; p + 2 < pieces.Count; p++)
            {
                if (!Joined(pieces, p - 2, p + 2) || Spans(starts, p - 1, p + 2)) continue;
                var q = pieces[p];
                float x0 = pieces[p - 2].Ax, z0 = pieces[p - 2].Az, x2 = pieces[p + 2].Bx, z2 = pieces[p + 2].Bz;
                float ax = q.Ax - x0, az = q.Az - z0, bx = x2 - q.Ax, bz = z2 - q.Az, cx = x2 - x0, cz = z2 - z0;
                float la = (float)Math.Sqrt(ax * ax + az * az), lb = (float)Math.Sqrt(bx * bx + bz * bz), lc = (float)Math.Sqrt(cx * cx + cz * cz);
                if (la < 1e-3f || lb < 1e-3f || lc < 1e-3f) continue;
                float cross = ax * bz - az * bx, hw = q.Wa, depth = q.Da, s = q.Sa;
                if (hw < 3f || depth < 0.4f || s < Erosion.MinLandHeight + 2 * depth) continue;
                if (hw * 2 * Math.Abs(cross) / (la * lb * lc) < SharpBend) continue;
                float ex = q.Bx - q.Ax, ez = q.Bz - q.Az, l = (float)Math.Sqrt(ex * ex + ez * ez);
                if (l < 1e-3f) continue;
                float side = cross > 0 ? 1f : -1f, nx = -ez / l * side, nz = ex / l * side;
                float ix = q.Ax + nx * 0.7f * hw, iz = q.Az + nz * 0.7f * hw, ox = q.Ax - nx * 0.7f * hw, oz = q.Az - nz * 0.7f * hw;
                float bank = hw + CutBankAt * NearField.Bank(hw);
                float jx = q.Ax + nx * bank, jz = q.Az + nz * bank, kx = q.Ax - nx * bank, kz = q.Az - nz * bank;
                if (Foreign(pieces, box, p, jx, jz) || Foreign(pieces, box, p, kx, kz)) continue;
                if (w.Water.Lake(NearField.CellOf(jx, jz, cm, n)) >= 0 || w.Water.Lake(NearField.CellOf(kx, kz, cm, n)) >= 0) continue;
                if (d.Smooth(jx, jz) - d.Smooth(kx, kz) > WallSlopeSkip * depth) continue;
                bends++;
                if (d.Sample(ix, iz) - d.Sample(ox, oz) >= BarLead * depth && d.Sample(kx, kz) > d.Sample(jx, jz)) cut++;
            }
            if (bends >= MinBends && cut < BendShare * bends)
                e.Add($"river bends are symmetric: {cut} of {bends} sharp bends have a point bar inside and a cut bank outside");

            for (int p = 0; p + StepWindow <= pieces.Count; p += StepWindow / 2)
            {
                int last = p + StepWindow - 1;
                if (!Joined(pieces, p, last)) continue;
                float run = 0, peak = 0, wide = 0;
                int at = p;
                for (int k = p; k <= last; k++)
                {
                    var q = pieces[k];
                    float ex = q.Bx - q.Ax, ez = q.Bz - q.Az, l = (float)Math.Sqrt(ex * ex + ez * ez);
                    run += l;
                    wide = Math.Max(wide, 2 * Math.Max(q.Wa, q.Wb));
                    float g = l > 1e-3f ? (q.Sa - q.Sb) / l : 0;
                    if (g > peak) { peak = g; at = k; }
                }
                float mean = run > 1e-3f ? (pieces[p].Sa - pieces[last].Sb) / run : 0;
                if (mean < SteepGradient || wide > NearField.StepSpan * NearField.StepDropMin || pieces[last].Sb < Erosion.MinLandHeight + 2 * pieces[last].Db) continue;
                steep++;
                if (peak < StepRatio * mean) continue;
                stepped++;
                if (at + 1 > last) continue;
                if (at > 0 && pieces[at - 1].Fr > 0) { falls++; plunged++; continue; }
                var below = pieces[at + 1];
                float drop = NearField.PoolDrop(pieces[at].Sa - pieces[at].Sb, pieces[at].Db), sb = below.Sb;
                if (Foreign(pieces, box, at + 1, below.Bx, below.Bz)) continue;
                falls++;
                if (d.Sample(below.Bx, below.Bz) <= sb - below.Db - PlungeFrac * drop) plunged++;
            }
            if (steep >= MinSteep && stepped < StepShare * steep)
                e.Add($"steep river reaches never step: {stepped} of {steep} steep windows hold a fall");
            if (falls >= MinSteep && plunged < StepShare * falls)
                e.Add($"river falls lack plunge pools: {plunged} of {falls}");
        }

        static float[] Boxes(List<RiverPiece> pieces)
        {
            var box = new float[pieces.Count * 4];
            for (int r = 0; r < pieces.Count; r++)
            {
                var q = pieces[r];
                float m = NearField.Reach(Math.Max(q.Wa, q.Wb), 0) + (q.Fs > 0 && q.Fr > 0 ? Math.Abs(q.Fb) * (float)Math.Sqrt(q.Ux * q.Ux + q.Uz * q.Uz) : 0) + 1f;
                box[r * 4] = Math.Min(q.Ax, q.Bx) - m;
                box[r * 4 + 1] = Math.Max(q.Ax, q.Bx) + m;
                box[r * 4 + 2] = Math.Min(q.Az, q.Bz) - m;
                box[r * 4 + 3] = Math.Max(q.Az, q.Bz) + m;
            }
            return box;
        }

        static bool Foreign(List<RiverPiece> pieces, float[] box, int self, float x, float z)
        {
            for (int r = 0; r < pieces.Count; r++)
            {
                if (x < box[r * 4] || x > box[r * 4 + 1] || z < box[r * 4 + 2] || z > box[r * 4 + 3]) continue;
                if (Math.Abs(r - self) <= 6 && Joined(pieces, Math.Min(r, self), Math.Max(r, self))) continue;
                var q = pieces[r];
                NearField.Project(q, x, z, out float d, out float t);
                float hw = q.Wa + (q.Wb - q.Wa) * t;
                if (d < NearField.Reach(hw, 0)) return true;
            }
            return false;
        }

        static bool Spans(int[] starts, int a, int b)
        {
            int i = Array.BinarySearch(starts, a);
            if (i < 0) i = ~i;
            return i < starts.Length && starts[i] <= b;
        }

        static bool Joined(List<RiverPiece> pieces, int a, int b)
        {
            for (int k = a; k < b; k++)
                if (pieces[k].Bx != pieces[k + 1].Ax || pieces[k].Bz != pieces[k + 1].Az) return false;
            return true;
        }

        public const float LatticeStepM = Features.LatticeStepM;

        struct ColumnCache : IColumnField
        {
            DetailColumns inner;
            int i0, k0, w;
            float[] h;

            public static ColumnCache Over(DetailColumns inner, int i0, int k0, int w, bool corners = false)
            {
                var c = new ColumnCache { inner = inner, i0 = i0, k0 = k0, w = w, h = new float[w * w] };
                float h00 = 0, h10 = 0, h01 = 0, h11 = 0, t = 1f / (w - 1);
                if (corners) (h00, h10, h01, h11) = (inner.Height(i0, k0), inner.Height(i0 + w - 1, k0), inner.Height(i0, k0 + w - 1), inner.Height(i0 + w - 1, k0 + w - 1));
                for (int k = 0; k < w; k++)
                    for (int i = 0; i < w; i++)
                        c.h[k * w + i] = corners ? (h00 * (1 - i * t) + h10 * i * t) * (1 - k * t) + (h01 * (1 - i * t) + h11 * i * t) * k * t : inner.Height(i0 + i, k0 + k);
                return c;
            }

            public float At(float x, float z) => inner.At(x, z);

            public float Height(int i, int k)
            {
                int a = i - i0, b = k - k0;
                return a >= 0 && b >= 0 && a < w && b < w ? h[b * w + a] : inner.Height(i, k);
            }
        }

        static void CheckGeometry(GeneratedWorld w, TerrainDetail d, List<string> e)
        {
            int n = w.Config.Size, top = 0;
            for (int i = 1; i < w.Height.Length; i++) if (w.Height[i] > w.Height[top]) top = i;
            float cm = w.Config.CellMeters;
            var cols = new DetailColumns { Detail = d, StepM = LatticeStepM };
            var c = new NetsChunk { X0 = (int)(top % n * cm / LatticeStepM) - 8, Z0 = (int)(top / n * cm / LatticeStepM) - 8, Cells = 16, StepM = LatticeStepM };
            SurfaceNets.HeightRange(cols, c, out int jMin, out int jMax);
            var g = new NetsBuffers();
            SurfaceNets.General(new HeightSolid<DetailColumns> { Columns = cols, StepM = c.StepM }, c, jMin, jMax, ref g);
            var f = new NetsBuffers();
            SurfaceNets.Heightfield(cols, c, ref f);
            if (f.Tris.Count == 0) { e.Add($"heightfield mesher made no triangles near cell {top}"); return; }
            if (!f.SameAs(g)) e.Add($"heightfield mesher differs from the general mesher near cell {top}");
        }

        static void CheckChunkBounds(GeneratedWorld w, TerrainDetail detail, EditGrid grid, List<string> e)
        {
            var placed = grid.Edits;
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            var all = new EditArray { Items = placed };
            var spots = new List<(float, float)>();
            int top = 0;
            for (int i = 1; i < w.Height.Length; i++) if (w.Height[i] > w.Height[top]) top = i;
            spots.Add((top % n * cm, top / n * cm));
            if (placed.Length > 0) spots.Add((placed[0].Ax, placed[0].Az));
            var pieces = detail.Arrays.Pieces;
            if (pieces.Length > 0) spots.Add((pieces[pieces.Length / 2].Ax, pieces[pieces.Length / 2].Az));
            int brook = Array.FindIndex(placed, CaveBrooks.Channel);
            if (brook >= 0)
            {
                spots.Add((placed[brook].Ax, placed[brook].Az));
                if (!FineSeamsMatch(detail, grid, placed[brook], out string at)) { e.Add(at); return; }
            }
            int open = Array.FindIndex(placed, x => x.Fine && !x.CaveCarve);
            if (open >= 0 && !FineSeamsMatch(detail, grid, placed[open], out string seam)) { e.Add(seam); return; }
            var nodes = new List<(float X, float Z, int Level)>();
            foreach (var (sx, sz) in spots)
                for (int level = 0; level < NearField.NodeLevels; level++)
                {
                    float size = NearField.NodeSize(level);
                    var node = ((float)Math.Floor(sx / size) * size, (float)Math.Floor(sz / size) * size, level);
                    if (!nodes.Contains(node)) nodes.Add(node);
                }
            var faults = new string[nodes.Count];
            Workers.For(0, faults.Length, k => faults[k] = BoundsFault(nodes[k].X, nodes[k].Z, nodes[k].Level));
            foreach (var fault in faults) if (fault != null) { e.Add(fault); return; }
            string BoundsFault(float x0, float z0, int level)
            {
                var ids = new List<int>();
                {
                    float sm = NearField.NodeStep(level), size = NearField.NodeSize(level), x1 = x0 + size, z1 = z0 + size;
                    detail.ChunkRange(all, x0, z0, size, sm, out float lo, out float hi);
                    var cols = new DetailColumns { Detail = detail, StepM = sm };
                    var c = new NetsChunk { X0 = (int)(x0 / sm), Z0 = (int)(z0 / sm), Cells = NearField.NodeQuads, StepM = sm };
                    var meshed = new List<FeatureEdit>();
                    grid.Near(x0 - FeatureEdit.NearSteps * sm, z0 - FeatureEdit.NearSteps * sm, x1 + FeatureEdit.NearSteps * sm, z1 + FeatureEdit.NearSteps * sm, ids);
                    foreach (int q in ids) if (placed[q].MeshedIn(sm, x0, z0, x1, z1)) meshed.Add(placed[q].AtStep(sm));
                    var f = new NetsBuffers();
                    var list = new EditArray { Items = meshed.ToArray() };
                    var mc = meshed.Count > 0 ? ColumnCache.Over(cols, c.X0 - 3, c.Z0 - 3, c.Cells + 7) : default;
                    if (meshed.Count > 0) SurfaceNets.EditedRows(mc, list, c, ref f, 2);
                    else SurfaceNets.Heightfield(cols, c, ref f);
                    if (meshed.Count > 0 && !StitchTargetsMatch(mc, list, c, f))
                        return $"node {x0:F0},{z0:F0} at level {level} has border vertices a finer neighbour cannot stitch to";
                    foreach (int t in f.Tris)
                    {
                        int v = t * 6 + 1;
                        if (f.Verts[v] < lo || f.Verts[v] > hi)
                            return $"bounds {lo:F0}..{hi:F0} miss vertex {f.Verts[v - 1]:F0},{f.Verts[v]:F0},{f.Verts[v + 1]:F0} of node {x0:F0},{z0:F0} at level {level}";
                    }
                }
                return null;
            }
        }

        public const float PinchedShare = 0.2f, AboveGroundSteps = 2f, EdgeMarchSteps = 0.05f;
        public const int ThinSolidSamples = 3, ThinSolidLevels = 2;

        static void CheckThinSolids(TerrainDetail detail, EditGrid grid, List<string> e)
        {
            var placed = grid.Edits;
            var picks = new List<int>();
            for (int q = 0; q < placed.Length && picks.Count < ThinSolidSamples; q++) if (placed[q].Shape == FeatureEdit.Hoodoo && placed[q].P > 0) picks.Add(q);
            var faults = new string[picks.Count * ThinSolidLevels];
            Workers.For(0, faults.Length, k => faults[k] = Fault(placed[picks[k / ThinSolidLevels]], 1 + k % ThinSolidLevels));
            foreach (var fault in faults) if (fault != null) e.Add(fault);
            string Fault(FeatureEdit pillar, int level)
            {
                float sm = NearField.NodeStep(level), size = NearField.NodeSize(level);
                float x0 = (float)Math.Floor(pillar.Ax / size) * size, z0 = (float)Math.Floor(pillar.Az / size) * size;
                var ids = new List<int>();
                grid.Near(x0 - FeatureEdit.NearSteps * sm, z0 - FeatureEdit.NearSteps * sm, x0 + size + FeatureEdit.NearSteps * sm, z0 + size + FeatureEdit.NearSteps * sm, ids);
                var meshed = new List<FeatureEdit>();
                foreach (int q in ids) if (placed[q].MeshedIn(sm, x0, z0, x0 + size, z0 + size)) meshed.Add(placed[q].AtStep(sm));
                if (meshed.Count == 0) return null;
                var cols = new DetailColumns { Detail = detail, StepM = sm };
                var c = new NetsChunk { X0 = (int)(x0 / sm), Z0 = (int)(z0 / sm), Cells = NearField.NodeQuads, StepM = sm };
                var list = new EditArray { Items = meshed.ToArray() };
                var f = new NetsBuffers();
                SurfaceNets.EditedRows(ColumnCache.Over(cols, c.X0 - 3, c.Z0 - 3, c.Cells + 7), list, c, ref f, 2);
                foreach (int t in f.Tris)
                {
                    float x = f.Verts[6 * t], y = f.Verts[6 * t + 1], z = f.Verts[6 * t + 2], below = detail.Sample(x, z) - y;
                    float dx = x - pillar.Ax, dz = z - pillar.Az, r = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (below > -AboveGroundSteps * sm || y > pillar.By - sm || r > 2 * pillar.R || Math.Abs(f.Verts[6 * t + 4]) > 0.5f || Features.Edit(list, below, pillar.Ax, y, pillar.Az, true) <= 0) continue;
                    float ux = r > 1e-3f ? dx / r : 1, uz = r > 1e-3f ? dz / r : 0, edge = 0;
                    for (float q = 0; q < 2 * pillar.R; q += EdgeMarchSteps * sm)
                    {
                        float px = pillar.Ax + q * ux, pz = pillar.Az + q * uz;
                        if (Features.Edit(list, detail.Sample(px, pz) - y, px, y, pz, true) <= 0) break;
                        edge = q;
                    }
                    if (edge >= sm && r < (1 - PinchedShare) * edge)
                        return $"vertex {x:F1},{y:F1},{z:F1} of node {x0:F0},{z0:F0} at level {level} sits {r:F1} m from the axis of a {edge:F1} m pillar";
                }
                return null;
            }
        }

        public const int FlankSamples = 6, FlankRays = 4, FallSamples = 24;
        public const float FlankMarchM = 0.25f, FlankReachM = 4f, FlankJumpM = 0.1f, FlankNearShare = 0.75f, FallMarginM = 3f;

        static void CheckEditFlanks(TerrainDetail detail, EditGrid grid, List<string> e)
        {
            var placed = grid.Edits;
            var picks = new List<int>();
            for (int q = 0; q < placed.Length && picks.Count < FlankSamples; q++) if (placed[q].Flanks && placed[q].By - placed[q].Ay > 4 * placed[q].R) picks.Add(q);
            var faults = new string[picks.Count];
            Workers.For(0, picks.Count, k => faults[k] = Fault(placed[picks[k]]));
            foreach (var fault in faults) if (fault != null) e.Add(fault);
            string Fault(FeatureEdit pillar)
            {
                float reach = pillar.R + FlankReachM;
                var ids = new List<int>();
                grid.Near(pillar.Ax - reach, pillar.Az - reach, pillar.Ax + reach, pillar.Az + reach, ids);
                var near = new FeatureEdit[ids.Count];
                for (int q = 0; q < near.Length; q++) near[q] = placed[ids[q]];
                var list = new EditArray { Items = near };
                float y = 0.5f * (pillar.Ay + pillar.By);
                for (int ray = 0; ray < FlankRays; ray++)
                {
                    float ux = ray == 0 ? 1 : ray == 2 ? -1 : 0, uz = ray == 1 ? 1 : ray == 3 ? -1 : 0, lastF = 0, lastG = 0;
                    for (float q = 0.5f * pillar.R; q <= reach; q += FlankMarchM)
                    {
                        float x = pillar.Ax + q * ux, z = pillar.Az + q * uz, g = detail.Sample(x, z) - y, f = Features.Edit(list, g, x, y, z, true);
                        if (q > 0.5f * pillar.R && Math.Min(Math.Abs(f), Math.Abs(lastF)) < FlankNearShare * FeatureEdit.FlankPadM && Math.Abs(f - lastF) > Math.Abs(g - lastG) + 2 * FlankMarchM + FlankJumpM)
                            return $"solid field jumps {f - lastF:F2} m over {FlankMarchM} m near its surface at {x:F1},{y:F1},{z:F1} beside a shape {pillar.Shape} edit of radius {pillar.R:F1}";
                        lastF = f;
                        lastG = g;
                    }
                }
                return null;
            }
        }

        static void CheckFallsMeshed(TerrainDetail detail, EditGrid grid, List<string> e)
        {
            var placed = grid.Edits;
            var bricks = new List<int>();
            for (int q = 0; q < placed.Length; q++) if (placed[q].Shape == FeatureEdit.Fall) bricks.Add(q);
            int stride = Math.Max(1, bricks.Count / FallSamples), n = (bricks.Count + stride - 1) / stride;
            var faults = new string[n];
            float sm = NearField.NodeStep(0);
            Workers.For(0, n, b => faults[b] = Fault(placed[bricks[b * stride]]));
            foreach (var fault in faults) if (fault != null) e.Add(fault);
            string Fault(FeatureEdit br)
            {
                float m = FallMarginM, x0 = (float)Math.Floor(br.MinX - m), y0 = br.Ay - m, z0 = (float)Math.Floor(br.MinZ - m);
                int nx = (int)((br.MaxX - br.MinX + 2 * m) / sm) + 1, ny = (int)((br.By - br.Ay + 2 * m) / sm) + 1, nz = (int)((br.MaxZ - br.MinZ + 2 * m) / sm) + 1;
                float x1 = x0 + nx * sm, z1 = z0 + nz * sm;
                var ids = new List<int>();
                grid.Near(x0, z0, x1, z1, ids);
                var meshed = new List<FeatureEdit>();
                foreach (int q in ids) if (placed[q].MeshedIn(sm, x0, z0, x1, z1)) meshed.Add(placed[q].AtStep(sm));
                var list = new EditArray { Items = meshed.ToArray() };
                var solid = new bool[nx * ny * nz];
                for (int k = 0; k < nz; k++)
                    for (int i = 0; i < nx; i++)
                    {
                        float x = x0 + i * sm, z = z0 + k * sm, g = detail.Sample(x, z);
                        for (int j = 0; j < ny; j++) solid[(k * ny + j) * nx + i] = Features.Edit(list, g - (y0 + j * sm), x, y0 + j * sm, z, true) > 0;
                    }
                var seen = new bool[solid.Length];
                var stack = new Stack<int>();
                for (int c = 0; c < solid.Length; c++)
                {
                    int i = c % nx, j = c / nx % ny, k = c / nx / ny;
                    if (solid[c] && (i == 0 || j == 0 || k == 0 || i == nx - 1 || j == ny - 1 || k == nz - 1)) { seen[c] = true; stack.Push(c); }
                }
                while (stack.Count > 0)
                {
                    int c = stack.Pop(), i = c % nx, j = c / nx % ny, k = c / nx / ny;
                    for (int d = 0; d < 6; d++)
                    {
                        int ii = i + (d == 0 ? -1 : d == 1 ? 1 : 0), jj = j + (d == 2 ? -1 : d == 3 ? 1 : 0), kk = k + (d == 4 ? -1 : d == 5 ? 1 : 0);
                        if (ii < 0 || jj < 0 || kk < 0 || ii >= nx || jj >= ny || kk >= nz) continue;
                        int o = (kk * ny + jj) * nx + ii;
                        if (solid[o] && !seen[o]) { seen[o] = true; stack.Push(o); }
                    }
                }
                for (int c = 0; c < solid.Length; c++)
                    if (solid[c] && !seen[c])
                        return $"rock at {x0 + c % nx * sm:F0},{y0 + c / nx % ny * sm:F0},{z0 + c / nx / ny * sm:F0} floats at the {sm:F0} m mesh step beside a fallen brick";
                return null;
            }
        }

        public const float StitchReachSteps = 3f;
        public const int StitchSampleCols = 4;

        static void CheckArchStitch(TerrainDetail detail, EditGrid grid, List<string> e)
        {
            var placed = grid.Edits;
            int a = Array.FindIndex(placed, x => x.Shape == FeatureEdit.Arch);
            if (a < 0) return;
            int end = a;
            while (end + 1 < placed.Length && placed[end + 1].Shape == FeatureEdit.Arch && placed[end + 1].Ax == placed[end].Bx && placed[end + 1].Az == placed[end].Bz) end++;
            int mid = (a + end) / 2;
            float ax = (placed[mid].Ax + placed[mid].Bx) / 2, az = (placed[mid].Az + placed[mid].Bz) / 2;
            bool Near(float x, float z, float r)
            {
                for (int b = a; b <= end; b++)
                    if (x >= placed[b].MinX - r && x <= placed[b].MaxX + r && z >= placed[b].MinZ - r && z <= placed[b].MaxZ + r) return true;
                return false;
            }
            int m = NearField.NodeQuads, w = m + 1;
            var faults = new string[NearField.NodeLevels - 1];
            Workers.For(0, faults.Length, level => faults[level] = ArchStitchLevel(level));
            foreach (var fault in faults) if (fault != null) { e.Add(fault); return; }
            string ArchStitchLevel(int level)
            {
                var ids = new List<int>();
                float s = NearField.NodeStep(level), size = NearField.NodeSize(level), reach = StitchReachSteps * 2 * s;
                var cols = new DetailColumns { Detail = detail, StepM = s };
                var coarse = new DetailColumns { Detail = detail, StepM = 2 * s };
                int nx = (int)Math.Floor(ax / size), nz = (int)Math.Floor(az / size);
                float x0 = nx * size, z0 = nz * size, x1 = x0 + size, z1 = z0 + size;
                var list = MeshedAt(grid, s, x0, z0, x1, z1, ids);
                if (list.Count == 0) return null;
                var near = MeshedAt(grid, 2 * s, x0 - m * s, z0 - m * s, x1 + m * s, z1 + m * s, ids);
                var c = new NetsChunk { X0 = nx * m, Z0 = nz * m, Cells = m, StepM = s };
                var f = new NetsBuffers();
                SurfaceNets.EditedRows(cols, list, c, ref f, 2);
                var used = new bool[f.Verts.Count / 6];
                foreach (int t in f.Tris) used[t] = true;
                for (int k = 0; k < w; k++)
                    for (int i = 0; i < w; i++)
                    {
                        if (i % StitchSampleCols != 0 && k % StitchSampleCols != 0 && i != m && k != m) continue;
                        int col = k * w + i;
                        for (int j = f.ColumnStart(col); j < f.ColumnEnd(col); j++)
                        {
                            int v = f.ColumnBase(col) + j - f.ColumnStart(col);
                            if (!used[v]) continue;
                            float px = f.Verts[6 * v], py = f.Verts[6 * v + 1], pz = f.Verts[6 * v + 2];
                            if (!Near(px, pz, reach)) continue;
                            if (!LodStitch.Target(coarse, near, 2 * s, c.X0, c.Z0, i, j, k, py, out var p)) continue;
                            float dx = p.X - px, dy = p.Y - py, dz = p.Z - pz, d = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                            if (d > reach) return $"arch node {x0:F0},{z0:F0} at level {level} stitches vertex {px:F0},{py:F0},{pz:F0} {d:F0} m away to {p.X:F0},{p.Y:F0},{p.Z:F0}";
                        }
                    }
                return null;
            }
        }

        public const int BorderTiles = 32, BorderFacesMin = 200;
        public const float FoldedCos = 0.2f, FoldedShare = 0.0015f, BorderGapSteps = 0.5f, BorderGapShare = 0.03f, BorderProbeM = 2f;

        public static List<(int X, int Z)> SteepBorders(TerrainDetail detail, EditGrid grid, int most)
        {
            float tile = NearField.FineTileSize, s = NearField.NodeStep(0) / 2;
            var tiles = new HashSet<(int X, int Z)>();
            foreach (var x in grid.Edits)
                if (x.Fine)
                    for (int tz = (int)Math.Floor(x.MinZ / tile); tz <= (int)Math.Floor(x.MaxZ / tile); tz++)
                        for (int tx = (int)Math.Floor(x.MinX / tile); tx <= (int)Math.Floor(x.MaxX / tile); tx++) tiles.Add((tx, tz));
            var all = new List<(int X, int Z)>(tiles);
            all.Sort((a, b) => a.Z != b.Z ? a.Z.CompareTo(b.Z) : a.X.CompareTo(b.X));
            var steep = new int[all.Count];
            var order = new int[all.Count];
            Workers.For(0, steep.Length, q => { order[q] = q; steep[q] = Steep(all[q].X * tile, all[q].Z * tile); });
            Array.Sort(order, (a, b) => steep[a] != steep[b] ? steep[b].CompareTo(steep[a]) : a.CompareTo(b));
            var picks = new List<(int X, int Z)>();
            for (int q = 0; q < order.Length && q < most && steep[order[q]] > 0; q++) picks.Add(all[order[q]]);
            return picks;

            int Steep(float x0, float z0)
            {
                var list = MeshedAt(grid, s, x0, z0, x0 + tile, z0 + tile, new List<int>());
                if (list.Count == 0) return 0;
                float low = float.MaxValue, high = float.MinValue;
                for (int q = 0; q < list.Count; q++)
                {
                    low = Math.Min(low, list.At(q).MinY);
                    high = Math.Max(high, list.At(q).MaxY);
                }
                int rows = (int)((high - low) / BorderProbeM) + 2, side = (int)(tile / BorderProbeM), found = 0;
                bool[] was = new bool[rows], wasCut = new bool[rows];
                for (int i = 0; i <= 4 * side; i++)
                {
                    float a = i % side * BorderProbeM, x = x0, z = z0;
                    switch (i / side % 4)
                    {
                        case 0: x += a; break;
                        case 1: x += tile; z += a; break;
                        case 2: x += tile - a; z += tile; break;
                        default: z += tile - a; break;
                    }
                    float h = detail.Sample(x, z);
                    var here = new EditArray { Items = Array.FindAll(list.Items, o => x >= o.MinX && x <= o.MaxX && z >= o.MinZ && z <= o.MaxZ) };
                    bool below = true, belowCut = false;
                    for (int j = 0; j < rows; j++)
                    {
                        float y = low + j * BorderProbeM;
                        bool solid = Features.Edit(here, h - y, x, y, z) > 0, cut = solid != h - y > 0;
                        if (i > 0 && solid != was[j] && (cut || wasCut[j])) found++;
                        if (solid && !below && belowCut) found++;
                        was[j] = below = solid;
                        wasCut[j] = belowCut = cut;
                    }
                }
                return found;
            }
        }

        public static void CheckTileBorders(TerrainDetail detail, EditGrid grid, List<string> e)
        {
            float tile = NearField.FineTileSize, s = NearField.NodeStep(0) / 2;
            int m = (int)(tile / s);
            var picks = SteepBorders(detail, grid, BorderTiles);
            var tiles = new List<(int X, int Z)>(picks);
            foreach (var (x, z) in picks) if (!tiles.Contains((x + 1, z))) tiles.Add((x + 1, z));
            var meshes = new (NetsBuffers Mesh, EditArray Edits, ColumnCache Columns)[tiles.Count];
            Workers.For(0, meshes.Length, q => meshes[q] = Mesh(tiles[q].X, tiles[q].Z));
            var counts = new (int Folded, int All, int Off, int Carved, string Seam)[picks.Count];
            Workers.For(0, picks.Count, q => counts[q] = Border(meshes[q], meshes[tiles.IndexOf((picks[q].X + 1, picks[q].Z))].Mesh));
            int folded = 0, all = 0, worst = 0, off = 0, carved = 0, gap = 0;
            for (int q = 0; q < counts.Length; q++)
            {
                if (counts[q].Seam != null) { e.Add(counts[q].Seam); return; }
                folded += counts[q].Folded;
                all += counts[q].All;
                off += counts[q].Off;
                carved += counts[q].Carved;
                if (counts[q].Folded > counts[worst].Folded) worst = q;
                if (counts[q].Off > counts[gap].Off) gap = q;
            }
            if (all >= BorderFacesMin && folded > FoldedShare * all)
                e.Add($"{folded} of {all} carved tile border faces are folded, most in tile {picks[worst].X * tile:F0},{picks[worst].Z * tile:F0}");
            if (carved >= BorderFacesMin && off > BorderGapShare * carved)
                e.Add($"{off} of {carved} carved tile border vertices stand off the surface, most in tile {picks[gap].X * tile:F0},{picks[gap].Z * tile:F0}");

            (NetsBuffers, EditArray, ColumnCache) Mesh(int tx, int tz)
            {
                var c = new NetsChunk { X0 = tx * m, Z0 = tz * m, Cells = m, StepM = s };
                var list = MeshedAt(grid, s, tx * tile, tz * tile, tx * tile + tile, tz * tile + tile, new List<int>());
                var cols = ColumnCache.Over(new DetailColumns { Detail = detail, StepM = s }, c.X0 - 3, c.Z0 - 3, m + 7);
                var f = new NetsBuffers();
                if (list.Count > 0) SurfaceNets.EditedRows(cols, list, c, ref f, 2);
                else SurfaceNets.Heightfield(cols, c, ref f);
                return (f, list, cols);
            }

            (int, int, int, int, string) Border((NetsBuffers, EditArray, ColumnCache) own, NetsBuffers right)
            {
                var (f, list, cols) = own;
                int w = m + 1, seen = 0, bad = 0, gaps = 0, held = 0;
                bool[] rim = new bool[f.Verts.Count / 6], tried = new bool[rim.Length];
                for (int k = 0; k < w; k++)
                    for (int i = 0; i < w; i += k == 0 || k == m ? 1 : m)
                        for (int v = f.ColumnBase(k * w + i), end = v + f.ColumnEnd(k * w + i) - f.ColumnStart(k * w + i); v < end; v++) rim[v] = true;
                for (int t = 0; t < f.Tris.Count; t += 3)
                {
                    int a = f.Tris[t], b = f.Tris[t + 1], d = f.Tris[t + 2];
                    if (!rim[a] && !rim[b] && !rim[d]) continue;
                    seen++;
                    if (Folded(f.Verts, 6 * a, 6 * b, 6 * d)) bad++;
                    Gap(a);
                    Gap(b);
                    Gap(d);
                }
                for (int k = 0; k < w; k++)
                {
                    int a = k * w + m, b = k * w;
                    for (int j = Math.Max(f.ColumnStart(a), right.ColumnStart(b)); j < Math.Min(f.ColumnEnd(a), right.ColumnEnd(b)); j++)
                    {
                        int p = 6 * (f.ColumnBase(a) + j - f.ColumnStart(a)), q = 6 * (right.ColumnBase(b) + j - right.ColumnStart(b));
                        if (f.Verts[p] != right.Verts[q] || f.Verts[p + 1] != right.Verts[q + 1] || f.Verts[p + 2] != right.Verts[q + 2])
                            return (0, 0, 0, 0, $"carved tiles do not share their border vertex at {f.Verts[p]:F1},{f.Verts[p + 1]:F1},{f.Verts[p + 2]:F1}");
                    }
                }
                return (bad, seen, gaps, held, null);

                void Gap(int v)
                {
                    if (!rim[v] || tried[v]) return;
                    tried[v] = true;
                    float x = f.Verts[6 * v], y = f.Verts[6 * v + 1], z = f.Verts[6 * v + 2];
                    bool inside = false;
                    for (int q = 0; q < list.Count && !inside; q++)
                    {
                        var o = list.At(q);
                        inside = x >= o.MinX && x <= o.MaxX && z >= o.MinZ && z <= o.MaxZ;
                    }
                    if (!inside) return;
                    held++;
                    if (Math.Abs(SurfaceNets.FieldAt(cols, list, s, x, y, z)) > BorderGapSteps * s) gaps++;
                }
            }
        }

        static bool Folded(List<float> v, int a, int b, int c)
        {
            float ux = v[b] - v[a], uy = v[b + 1] - v[a + 1], uz = v[b + 2] - v[a + 2], wx = v[c] - v[a], wy = v[c + 1] - v[a + 1], wz = v[c + 2] - v[a + 2];
            float nx = uy * wz - uz * wy, ny = uz * wx - ux * wz, nz = ux * wy - uy * wx;
            float gx = v[a + 3] + v[b + 3] + v[c + 3], gy = v[a + 4] + v[b + 4] + v[c + 4], gz = v[a + 5] + v[b + 5] + v[c + 5];
            return nx * gx + ny * gy + nz * gz < FoldedCos * (float)Math.Sqrt((nx * nx + ny * ny + nz * nz) * (gx * gx + gy * gy + gz * gz));
        }

        static bool FineSeamsMatch(TerrainDetail detail, EditGrid grid, FeatureEdit b, out string at)
        {
            at = null;
            float s = NearField.NodeStep(0), size = NearField.NodeSize(0), tile = NearField.FineTileSize;
            int per = NearField.FineTiles, tq = NearField.NodeQuads / per;
            int t0x = (int)Math.Floor((b.MinX - s) / tile), t1x = (int)Math.Floor((b.MaxX + s) / tile), t0z = (int)Math.Floor((b.MinZ - s) / tile), t1z = (int)Math.Floor((b.MaxZ + s) / tile);
            var ids = new List<int>();
            var fine = new List<FeatureEdit>();
            grid.Near(t0x * tile - 2 * size, t0z * tile - 2 * size, (t1x + 1) * tile + 2 * size, (t1z + 1) * tile + 2 * size, ids);
            foreach (int q in ids) if (grid.Edits[q].Fine) fine.Add(grid.Edits[q]);
            bool FineIn(float x0, float z0, float span) => fine.Exists(e => e.FineIn(x0, z0, x0 + span, z0 + span));
            var cols = new DetailColumns { Detail = detail, StepM = s };
            var meshed = new Dictionary<(int, int, bool), (NetsChunk, NetsBuffers, ColumnCache)>();
            for (int tz = t0z; tz <= t1z; tz++)
                for (int tx = t0x; tx <= t1x; tx++)
                {
                    if (!FineIn(tx * tile, tz * tile, tile)) continue;
                    var near = MeshedAt(grid, s, tx * tile - size, tz * tile - size, (tx + 1) * tile + size, (tz + 1) * tile + size, ids);
                    for (int d = 0; d < 9; d++)
                    {
                        int ntx = tx + d % 3 - 1, ntz = tz + d / 3 - 1, nx = (int)Math.Floor(ntx / (float)per), nz = (int)Math.Floor(ntz / (float)per);
                        bool inFine = FineIn(nx * size, nz * size, size);
                        if (inFine && FineIn(ntx * tile, ntz * tile, tile)) continue;
                        var key = inFine ? (ntx, ntz, true) : (nx, nz, false);
                        if (!meshed.TryGetValue(key, out var m))
                        {
                            int cells = inFine ? tq : NearField.NodeQuads;
                            var c = new NetsChunk { X0 = key.Item1 * cells, Z0 = key.Item2 * cells, Cells = cells, StepM = s };
                            var list = MeshedAt(grid, s, c.X0 * s, c.Z0 * s, (c.X0 + cells) * s, (c.Z0 + cells) * s, ids);
                            var f = new NetsBuffers();
                            var cc = ColumnCache.Over(cols, c.X0 - 3, c.Z0 - 3, c.Cells + 7);
                            if (list.Count > 0) SurfaceNets.Edited(cc, list, c, ref f);
                            else SurfaceNets.Heightfield(cols, c, ref f);
                            m = (c, f, cc);
                            meshed[key] = m;
                        }
                        if (!StitchTargetsMatch(m.Item3, near, m.Item1, m.Item2))
                        {
                            at = $"fine brook tile {tx * tile:F0},{tz * tile:F0} cannot stitch to its 1 m neighbour {(inFine ? "tile" : "node")} {m.Item1.X0 * s:F0},{m.Item1.Z0 * s:F0}";
                            return false;
                        }
                    }
                }
            return true;
        }

        static EditArray MeshedAt(EditGrid grid, float s, float x0, float z0, float x1, float z1, List<int> ids)
        {
            var list = new List<FeatureEdit>();
            grid.Near(x0 - FeatureEdit.NearSteps * s, z0 - FeatureEdit.NearSteps * s, x1 + FeatureEdit.NearSteps * s, z1 + FeatureEdit.NearSteps * s, ids);
            foreach (int q in ids) if (grid.Edits[q].MeshedIn(s, x0, z0, x1, z1)) list.Add(grid.Edits[q].AtStep(s));
            return new EditArray { Items = list.ToArray() };
        }

        static bool StitchTargetsMatch(ColumnCache cols, EditArray edits, NetsChunk c, NetsBuffers f)
        {
            int w = c.Cells + 1;
            for (int k = 0; k < w; k++)
                for (int i = 0; i < w; i++)
                {
                    if (i != 0 && k != 0 && i != c.Cells && k != c.Cells && (i + k) % 7 != 0) continue;
                    int col = k * w + i;
                    bool crossed = false;
                    for (int j = f.ColumnStart(col); j < f.ColumnEnd(col); j++)
                    {
                        if (!SurfaceNets.CrossingVertex(cols, edits, c.StepM, c.X0 - 1 + i, j, c.Z0 - 1 + k, out float x, out float y, out float z, out float nx, out float ny, out float nz)) continue;
                        crossed = true;
                        int v = 6 * (f.ColumnBase(col) + j - f.ColumnStart(col));
                        if (x != f.Verts[v] || y != f.Verts[v + 1] || z != f.Verts[v + 2]) return false;
                        if (nx != f.Verts[v + 3] || ny != f.Verts[v + 4] || nz != f.Verts[v + 5]) return false;
                    }
                    if (crossed) continue;
                    for (int j = f.ColumnStart(col); j < f.ColumnEnd(col); j++)
                    {
                        int cell = SurfaceNets.CoarseVertex(cols, edits, c.StepM, c.X0 - 1 + i, j, c.Z0 - 1 + k, out float x, out float y, out float z, out float nx, out float ny, out float nz);
                        if (cell < f.ColumnStart(col) || cell >= f.ColumnEnd(col)) return false;
                        int v = 6 * (f.ColumnBase(col) + cell - f.ColumnStart(col));
                        if (x != f.Verts[v] || y != f.Verts[v + 1] || z != f.Verts[v + 2]) return false;
                        if (nx != f.Verts[v + 3] || ny != f.Verts[v + 4] || nz != f.Verts[v + 5]) return false;
                    }
                }
            return true;
        }

        public static void CheckArches(GeneratedWorld w, FeatureEdit[] edits, List<string> e)
        {
            for (int a = 0; a < edits.Length; a++)
            {
                if (edits[a].Shape != FeatureEdit.Arch || (a > 0 && edits[a - 1].Shape == FeatureEdit.Arch && edits[a - 1].Bx == edits[a].Ax && edits[a - 1].Bz == edits[a].Az)) continue;
                int b = a;
                while (b + 1 < edits.Length && edits[b + 1].Shape == FeatureEdit.Arch && edits[b + 1].Ax == edits[b].Bx && edits[b + 1].Az == edits[b].Bz) b++;
                string at = $"arch at {edits[a].Ax:F0},{edits[a].Az:F0}";
                if (!Borne(edits[a].Ax, edits[a].Ay, edits[a].Az) || !Borne(edits[b].Bx, edits[b].By, edits[b].Bz)) { e.Add(at + " has a foot on no remnant"); return; }
                int mid = (a + b) / 2;
                if (edits[mid].By + (1f - edits[mid].P) * edits[mid].R > Math.Max(RockRemnants.TopOf(edits[a]), RockRemnants.TopOf(edits[b])) + 0.01f) { e.Add(at + " has a crown above the rock it spans"); return; }
            }
            bool Borne(float x, float y, float z)
            {
                foreach (var o in edits) if (o.Shape == FeatureEdit.Hoodoo && o.P > 0f && (o.Ax - x) * (o.Ax - x) + (o.Az - z) * (o.Az - z) < o.R * o.R && y > o.Ay && y < o.By + 2f * o.R) return true;
                return false;
            }
        }

        public const float RemnantStepM = 2f;

        public static void CheckRemnants(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, ObjectField field, List<string> e)
        {
            var mass = RockMass.Of(w);
            var plans = field != null ? field.TownPlans() : null;
            var roads = field != null ? field.Roads() : null;
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            var picks = new List<int>();
            for (int q = 0; q < edits.Length; q++) if (RockRemnants.Is(edits[q].Shape)) picks.Add(q);
            string[] fault = { "stands at no rock edge", "rises above the edge it came from", "has no hard bed over a soft one at its neck", "stands in water", "stands in a town, field or road" };
            var found = new int[picks.Count];
            Workers.For(0, picks.Count, k => found[k] = Faults(edits[picks[k]]));
            for (int f = 0; f < fault.Length; f++)
            {
                int count = 0, first = -1;
                for (int k = 0; k < found.Length; k++) if ((found[k] >> f & 1) != 0) { count++; if (first < 0) first = picks[k]; }
                if (count > 0) e.Add($"{Landforms.Name(edits[first].Shape)} at {edits[first].Ax:F0},{edits[first].Az:F0} {fault[f]} ({count} of {found.Length})");
            }
            int Faults(FeatureEdit x)
            {
                float mx = 0.5f * (x.Ax + x.Bx), mz = 0.5f * (x.Az + x.Bz);
                int bad = 0, i = Node(n, mx / cm, mz / cm);
                if (!RockRemnants.Edge(w, mx, mz, (x.Shape == FeatureEdit.Butte ? RockRemnants.WideFrontM : RockRemnants.FrontM) + RockRemnants.SnapM, out float level)) bad |= 1;
                else if (RockRemnants.TopOf(x) > level + RockRemnants.LevelM) bad |= 2;
                if (x.Shape == FeatureEdit.Butte || x.Shape == FeatureEdit.Hoodoo && x.P > 0f)
                {
                    float neck = x.Ay + (x.Shape == FeatureEdit.Butte ? x.P : x.T * (x.By - x.Ay)), top = RockRemnants.TopOf(x);
                    bool hard = false;
                    for (float v = neck; v <= top && !hard; v += RockRemnants.BedStepM) hard = mass.Bulk(i, v) >= RockRemnants.HardMin;
                    if (!hard || mass.Bulk(i, neck) > RockRemnants.SoftMax + 0.05f) bad |= 4;
                }
                if (x.Shape == FeatureEdit.Arch) return bad;
                var near = new List<RoadSegment>();
                float half = Math.Max(x.MaxX - x.MinX, x.MaxZ - x.MinZ);
                if (roads != null) foreach (var r in roads) if (r.Distance(mx, mz) <= half + r.HalfWidth) near.Add(r);
                for (float z = x.MinZ; z <= x.MaxZ; z += RemnantStepM)
                    for (float v = x.MinX; v <= x.MaxX; v += RemnantStepM)
                    {
                        if (!x.Under(v, z)) continue;
                        int c = Node(n, v / cm, z / cm);
                        if (c < 0 || !Features.Dry(w, c)) bad |= 8;
                        if (Used(near, v, z)) bad |= 16;
                    }
                return bad;
            }
            bool Used(List<RoadSegment> near, float x, float z)
            {
                foreach (var r in near) if (r.Distance(x, z) <= r.HalfWidth) return true;
                if (plans != null)
                    foreach (var p in plans)
                    {
                        if (p.Settled(x, z, 0f)) return true;
                        foreach (var f in p.Fields) if (x >= f.MinX && x <= f.MaxX && z >= f.MinZ && z <= f.MaxZ) return true;
                    }
                return false;
            }
        }

        static void Together(List<string> e, params Action<List<string>>[] checks)
        {
            var found = new List<string>[checks.Length];
            Workers.For(0, checks.Length, k => checks[k](found[k] = new List<string>()));
            foreach (var f in found) e.AddRange(f);
        }

        static int Node(int n, float x, float z)
        {
            int ix = (int)Math.Round(x), iz = (int)Math.Round(z);
            return ix >= 0 && iz >= 0 && ix < n && iz < n ? iz * n + ix : -1;
        }

        public static List<string> Sites(GeneratedWorld w, FeatureEdit[] edits, ObjectInstance[] sites)
        {
            var e = new List<string>();
            var detail = new TerrainDetail(w) { Memoize = true };
            var field = w.Objects != null && w.Biome != null ? new ObjectField(w, detail, edits, w.Objects, sites) { Spread = true } : null;
            CheckSiteGroup(w, detail, edits, new EditGrid(edits, w.Config.Size * w.Config.CellMeters), sites, field, e);
            return e;
        }

        static void CheckSiteGroup(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, EditGrid grid, ObjectInstance[] sites, ObjectField field, List<string> e)
        {
            if (sites != null) CheckSiteFootprints(w, grid, sites, e);
            if (field != null) Together(e, f => CheckSites(w, detail, grid, field, f), f => CheckStructures(w, detail, grid, field, f), f => CheckDiscoveries(w, field, f), f => CheckTowns(w, grid, field, f), f => CheckDuneSites(detail, field, f), f => CheckHeadRoom(w.Objects, field.Shapes, f), f => CheckKeptSites(w, detail, edits, field, f));
        }

        static void CheckFeatures(GeneratedWorld w, TerrainDetail detail, List<string> e, GroupClock clock, CreatureLibrary creatures, IDictionary<string, int> tally, FeatureEdit[] edits, CaveGraph[] caves, ObjectInstance[] sites, RoadSegment[] roads, Features.RockStage rock, ObjectField baked)
        {
            bool sited = clock.Has("sites"), roaded = clock.Has("roads"), objects = clock.Has("objects");
            if (!Places(clock.Has, creatures != null)) return;
            clock.Time("features");
            if (edits == null) edits = rock == null ? Features.Place(w, detail, out caves, out sites, out roads) : Features.Place(w, detail, rock, out caves, out sites, out roads, out _);
            float cm = w.Config.CellMeters;
            var grid = new EditGrid(edits, w.Config.Size * cm);
            var field = (sited || roaded || objects) && w.Objects != null && w.Biome != null ? baked ?? new ObjectField(w, detail, edits, w.Objects, sites) : null;
            if (field != null) { field.Spread = true; field.Roads(); }
            if (clock.Start("sites")) CheckSiteGroup(w, detail, edits, grid, sites, field, e);
            if (clock.Start("roads"))
            {
                if (field != null) { CheckRoads(w, grid, field, e); CheckTrails(w, field, e); if (tally != null) { TallyMines(w, field, tally); TallyLandmarks(w, field, tally); TallyFeatures(w, detail, edits, caves, roads, field, tally); } }
            }
            if (clock.Start("objects"))
            {
                Together(e,
                    f => { if (field != null) CheckObjects(w, detail, grid, field, baked != null, f); },
                    f => CheckLandforms(w, detail, edits, f),
                    f => CheckSlabs(detail, edits, f),
                    f => CheckCenotes(w, detail, edits, field, f),
                    f => CheckSlotCanyons(w, detail, edits, field, f),
                    f => CheckCliffs(w, detail, edits, field, f),
                    f => CheckArches(w, edits, f),
                    f => CheckRemnants(w, detail, edits, field, f),
                    f => CheckSeaStacks(w, detail, edits, field, f),
                    f => { if (w.Objects != null && w.Biome != null) CheckBoulders(w, detail, grid, f); },
                    f => { if (field != null) CheckGlacialGround(w, detail, grid, field, f); });
            }
            if (clock.Start("caves"))
            {
                Together(e,
                    f => CheckCavePaths(w, detail, edits, f),
                    f => CheckCaves(w, detail, edits, caves, f),
                    f => CheckMines(w, detail, edits, caves, f),
                    f => CheckDungeonLinks(w, detail, edits, caves, sites, f),
                    f => CheckRoadTunnels(w, detail, edits, caves, roads, f),
                    f => CheckNpcSites(w, detail, edits, caves, field, f),
                    f => CheckCaveIce(w, edits, caves, f),
                    f => CheckCaveObsidian(w, edits, caves, f),
                    f => CheckCaveNormals(w, detail, grid, caves, f));
            }
            if (creatures != null && clock.Start("creatures"))
            {
                var pooled = field ?? (w.Objects != null && w.Biome != null ? new ObjectField(w, detail, edits, w.Objects, sites) : null);
                if (pooled != null) pooled.Spread = true;
                var brooks = CaveBrooks.Build(w, detail, edits, caves);
                e.AddRange(Creatures(w, creatures, detail, CreaturePlan.Pools(pooled?.PoolRecords(), brooks), tally));
            }
            if (clock.Start("surface"))
            {
                Together(e, f => CheckChunkBounds(w, detail, grid, f), f => CheckThinSolids(detail, grid, f), f => CheckEditFlanks(detail, grid, f), f => CheckFallsMeshed(detail, grid, f), f => CheckArchStitch(detail, grid, f), f => CheckTileBorders(detail, grid, f), f => CheckCliffFoot(w, detail, edits, f), f => CheckReliefContrast(w, detail, f));
                int told = e.Count;
                CheckTiles(edits, cm, e);
                if (e.Count > told) return;
            }
            if (clock.Start("work") && tally != null) TallyWork(w, detail, grid, tally);
            if (!clock.Start("meshing")) return;
            var seen = new bool[FeatureEdit.Shapes];
            var firsts = new List<Action<List<string>>>();
            foreach (var x in edits)
            {
                if (x.Shape == FeatureEdit.Boulder || x.Shape == FeatureEdit.Spring || x.Shape == FeatureEdit.Speleothem || seen[x.Shape]) continue;
                seen[x.Shape] = true;
                firsts.Add(f => CheckMeshed(detail, edits, cm, x, f));
            }
            Together(e, firsts.ToArray());
        }

        static void CheckMeshed(TerrainDetail detail, FeatureEdit[] edits, float cm, FeatureEdit x, List<string> e)
        {
            float minX = x.MinX, maxX = x.MaxX, minZ = x.MinZ, maxZ = x.MaxZ;
            int tile = Features.TileOf(x, cm);
            bool cave = x.Shape == FeatureEdit.Cave || x.Shape == FeatureEdit.CaveRoom || x.Shape == FeatureEdit.CrystalCell || x.Shape == FeatureEdit.Sink || x.Shape == FeatureEdit.Vault || x.Shape == FeatureEdit.Mine || x.Shape == FeatureEdit.SlotCanyon || x.Shape == FeatureEdit.Pad || x.Shape == FeatureEdit.Trail;
            float s = cave || x.Shape == FeatureEdit.Shaft ? (x.Fine ? 0.5f : 1f) * NearField.NodeStep(0) : LatticeStepM;
            var group = new List<FeatureEdit>();
            foreach (var y in edits)
                if (((y.Shape == x.Shape || (x.Shape == FeatureEdit.Bridge && FeatureEdit.IsCaveCarve(y.Shape))) && Features.TileOf(y, cm) == tile || x.Shape == FeatureEdit.Fall && y.Shape == FeatureEdit.Slabs)
                    && y.MinX < x.MaxX && y.MaxX > x.MinX && y.MinZ < x.MaxZ && y.MaxZ > x.MinZ)
                {
                    group.Add(y);
                    minX = Math.Min(minX, y.MinX); maxX = Math.Max(maxX, y.MaxX);
                    minZ = Math.Min(minZ, y.MinZ); maxZ = Math.Max(maxZ, y.MaxZ);
                }
            int x0 = (int)Math.Floor(minX / s) - 3, z0 = (int)Math.Floor(minZ / s) - 3;
            int cells = Math.Max((int)Math.Ceiling(maxX / s) + 3 - x0, (int)Math.Ceiling(maxZ / s) + 3 - z0);
            var cols = ColumnCache.Over(new DetailColumns { Detail = detail, StepM = s }, x0 - 4, z0 - 4, cells + 9);
            var c = new NetsChunk { X0 = x0, Z0 = z0, Cells = cells, StepM = s };
            SurfaceNets.HeightRange(cols, c, out int jMin, out int jMax);
            var list = new EditArray { Items = group.ToArray() };
            foreach (var y in group)
            {
                jMin = Math.Min(jMin, (int)Math.Floor(y.MinY / s) - 2);
                jMax = Math.Max(jMax, (int)Math.Floor(y.MaxY / s) + 3);
            }
            NetsBuffers f = new NetsBuffers(), g = new NetsBuffers(), h = new NetsBuffers();
            Workers.Invoke(
                () => SurfaceNets.Edited(cols, list, c, ref f),
                () => SurfaceNets.General(new EditedSolid<ColumnCache, EditArray> { Columns = cols, Edits = list, StepM = s }, c, jMin, jMax, ref g),
                () => SurfaceNets.Heightfield(cols, c, ref h));
            string kind = x.Shape == FeatureEdit.Arch ? "arch" : x.Shape == FeatureEdit.Cave ? "cave" : x.Shape == FeatureEdit.CaveRoom ? "cave room" : x.Shape == FeatureEdit.CrystalCell ? "crystal cell" : x.Shape == FeatureEdit.Lip ? "mesa lip" : x.Shape == FeatureEdit.Bridge ? "rock bridge" : x.Shape == FeatureEdit.Sink ? "brook sink" : x.Shape == FeatureEdit.Shaft ? "skylight shaft" : x.Shape == FeatureEdit.Vault ? "dungeon vault" : x.Shape == FeatureEdit.Mine ? "mine" : x.Shape == FeatureEdit.SeaStack ? "sea stack" : x.Shape == FeatureEdit.SlotCanyon ? "slot canyon" : x.Shape == FeatureEdit.Pad ? "ground pad" : x.Shape == FeatureEdit.Trail ? "trail groove" : x.Shape == FeatureEdit.Cliff ? "cliff" : Landforms.Of(x.Shape) ? Landforms.Name(x.Shape) : "overhang";
            if (!f.SameSurfaceAs(g)) e.Add($"{kind} mesh at {x.Ax:F0},{x.Az:F0} differs from the general mesher");
            if (f.SameSurfaceAs(h)) e.Add($"{kind} at {x.Ax:F0},{x.Az:F0} leaves the ground unchanged");
            if (!f.SameRimAs(h, cells)) e.Add($"{kind} at {x.Ax:F0},{x.Az:F0} moves chunk rim vertices");
            if (x.Shape == FeatureEdit.Cave)
            {
                int bi = (int)Math.Round(x.Bx / s), bj = (int)Math.Round(x.By / s), bk = (int)Math.Round(x.Bz / s);
                var solid = new EditedSolid<ColumnCache, EditArray> { Columns = cols, Edits = list, StepM = s };
                if (solid.Density(bi, bj, bk) >= 0) e.Add($"cave at {x.Ax:F0},{x.Az:F0} is not hollow at its first bend");
                if (cols.Height(bi, bk) < x.By + x.R) e.Add($"cave at {x.Ax:F0},{x.Az:F0} has no roof at its first bend");
            }
        }

        static bool SharesJoint(FeatureEdit x, FeatureEdit y)
        {
            if (x.H != y.H || x.P != y.P || x.Coarse != y.Coarse) return x.F == 0f && y.D == 0f;
            if (x.F != y.D || x.SlabLimit(true) != y.SlabLimit(false) || x.SlabStrikeAt(true) != y.SlabStrikeAt(false)) return false;
            float foot = x.S, near = 0.25f * x.H / 255f;
            for (int k = 0; k < x.SlabCount; foot = x.SlabTop(k++))
            {
                float from = y.S;
                for (int j = 0; j < y.SlabCount; from = y.SlabTop(j++))
                    if (Math.Abs(from - foot) < near && Math.Abs(y.SlabTop(j) - x.SlabTop(k)) < near
                        && (FeatureEdit.SlabNibble(x.JointFar, k) != FeatureEdit.SlabNibble(y.JointNear, j) || FeatureEdit.SlabNibble(x.RiseFar, k) != FeatureEdit.SlabNibble(y.RiseNear, j))) return false;
            }
            return true;
        }

        public static void CheckSlabs(TerrainDetail detail, FeatureEdit[] edits, List<string> e)
        {
            for (int q = 0; q < edits.Length; q++)
            {
                var x = edits[q];
                if (x.Shape != FeatureEdit.Slabs) continue;
                string at = $"slab stack at {x.Ax:F0},{x.Az:F0}";
                if (x.Kind != FeatureEdit.Carve) { e.Add(at + " adds solid"); return; }
                if (Math.Max(Math.Abs(x.D), Math.Abs(x.F)) > FeatureEdit.SlabMaxMitre) { e.Add(at + " has a joint too sharp to mitre"); return; }
                if (Math.Min(x.Ay, x.By) < 1f) { e.Add(at + " cuts its foot below the sea"); return; }
                if (q + 1 < edits.Length && edits[q + 1].Shape == FeatureEdit.Slabs && edits[q + 1].Ax == x.Bx && edits[q + 1].Az == x.Bz && edits[q + 1].P == x.P && edits[q + 1].Coarse == x.Coarse && !SharesJoint(x, edits[q + 1])) { e.Add(at + " does not share its joint with the next stack"); return; }
                float was = x.S, ex = x.Bx - x.Ax, ez = x.Bz - x.Az, len = (float)Math.Sqrt(ex * ex + ez * ez);
                for (int k = 0; k < x.SlabCount; k++)
                {
                    float top = x.SlabTop(k);
                    if (top <= was) { e.Add($"{at} has an empty slab {k}"); return; }
                    was = top;
                    if (x.SlabBack(k) > FeatureEdit.SlabDeepM) { e.Add($"{at} sets slab {k} back {x.SlabBack(k):F1} m"); return; }
                }
                if (!x.SlabTopped) { e.Add(at + " leaves rock over its top slab"); return; }
                float mx = 0.5f * (x.Ax + x.Bx) - ez / len * x.W, mz = 0.5f * (x.Az + x.Bz) + ex / len * x.W;
                if (detail.Sample(mx, mz) > x.MaxY) { e.Add(at + " stops below the rim"); return; }
            }
        }

        public static void CheckLandforms(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, List<string> e)
        {
            float cm = w.Config.CellMeters, span = w.Config.Size * cm;
            int n = w.Config.Size;
            var count = new Dictionary<int, int>();
            foreach (var x in edits)
            {
                if (x.Recessed && !Overhangs.Roofed(detail, x)) { e.Add($"overhang at {x.Ax:F0},{x.Az:F0} has no roof"); return; }
                if (!Landforms.Of(x.Shape)) continue;
                string at = $"{Landforms.Name(x.Shape)} at {x.Ax:F0},{x.Az:F0}";
                if (x.Kind != (x.Shape == FeatureEdit.Cenote ? FeatureEdit.Carve : FeatureEdit.Add)) { e.Add(at + (x.Kind == FeatureEdit.Add ? " adds solid" : " carves solid")); return; }
                if (x.MinX < 0 || x.MinZ < 0 || x.MaxX > span || x.MaxZ > span) { e.Add(at + " leaves the map"); return; }
                int tile = Features.TileOf(x, cm);
                count.TryGetValue(tile, out int k);
                count[tile] = ++k;
                if (k > Landforms.TileBudget) { e.Add($"{at} pushes its tile past {Landforms.TileBudget} landform edits"); return; }
                int i0 = Math.Max(0, (int)Math.Floor(x.MinX / cm)), i1 = Math.Min(n - 1, (int)Math.Ceiling(x.MaxX / cm));
                int j0 = Math.Max(0, (int)Math.Floor(x.MinZ / cm)), j1 = Math.Min(n - 1, (int)Math.Ceiling(x.MaxZ / cm));
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                        if (x.Under(i * cm, j * cm) && !Features.Dry(w, j * n + i)) { e.Add(at + " stands in water"); return; }
                if (x.Shape == FeatureEdit.Tor && TorOverhangs(detail, x, cm, out string why)) { e.Add(at + why); return; }
                foreach (var y in edits)
                    if (!Landforms.Of(y.Shape) && y.Shape != FeatureEdit.Boulder && y.Shape != FeatureEdit.Trail && !y.Tread && !y.PadRoad && Features.TileOf(y, cm) == tile
                        && (y.Shape == FeatureEdit.Slabs ? y.SlabMeets(x) : x.MinX < y.MaxX && x.MaxX > y.MinX && x.MinY < y.MaxY && x.MaxY > y.MinY && x.MinZ < y.MaxZ && x.MaxZ > y.MinZ)) { e.Add($"{at} overlaps a terrain feature (shape {y.Shape} at {y.Ax:F0},{y.Az:F0})"); return; }
            }
        }

        public static bool TorOverhangs(TerrainDetail detail, FeatureEdit x, float cm, out string why)
        {
            why = null;
            float ex = x.Bx - x.Ax, ez = x.Bz - x.Az, half = 0.5f * (float)Math.Sqrt(ex * ex + ez * ez);
            float ux = half > 0f ? ex / (2f * half) : 1f, uz = half > 0f ? ez / (2f * half) : 0f;
            float mx = 0.5f * (x.Ax + x.Bx), mz = 0.5f * (x.Az + x.Bz), bottom = x.Ay - x.H - x.R, mid = detail.HeightAt(mx / cm, mz / cm);
            if (mid < bottom) return false;
            float lo = float.MaxValue, hi = float.MinValue;
            for (int a = -1; a <= 1; a++)
                for (int b = -1; b <= 1; b++)
                {
                    float px = mx + ux * half * a - uz * x.W * b, pz = mz + uz * half * a + ux * x.W * b, h = detail.HeightAt(px / cm, pz / cm);
                    lo = Math.Min(lo, h);
                    hi = Math.Max(hi, h);
                }
            if (lo < bottom - x.R) { why = $" overhangs falling ground by {bottom - lo:F1} m"; return true; }
            if (hi - lo > Landforms.TorDropM * (1f + 0.08f)) { why = $" stands on a {hi - lo:F1} m drop"; return true; }
            return false;
        }

        public static void CheckTiles(FeatureEdit[] edits, float cm, List<string> e)
        {
            foreach (var x in edits)
                if (x.Shape != FeatureEdit.Boulder && x.Shape != FeatureEdit.Spring && x.Shape != FeatureEdit.Pad && x.Shape != FeatureEdit.Trail && x.Shape != FeatureEdit.Cliff && x.Shape != FeatureEdit.Slabs && x.Shape != FeatureEdit.Fall && !Features.Inside(x, cm)) { e.Add($"feature edit at {x.Ax:F0},{x.Az:F0} leaves its tile interior"); return; }
        }

        public static void CheckSeaStacks(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, ObjectField field, List<string> e)
        {
            float cm = w.Config.CellMeters;
            var plans = field != null ? field.TownPlans() : null;
            foreach (var x in edits)
            {
                if (x.Shape != FeatureEdit.SeaStack) continue;
                string at = $"sea stack at {x.Ax:F0},{x.Az:F0}";
                if (x.Kind != FeatureEdit.Add) { e.Add(at + " carves solid"); return; }
                if (!Features.Inside(x, cm)) { e.Add(at + " leaves its tile interior"); return; }
                if (x.Ay >= 0f || x.By <= 0f) { e.Add($"{at} spans {x.Ay:F1}..{x.By:F1} m, not across sea level"); return; }
                float foot = x.D * (1f + FeatureEdit.StackLobe);
                if (!SeaStacks.Wet(w, detail, x.Ax, x.Az, foot) || !SeaStacks.Wet(w, detail, x.Bx, x.Bz, foot)) { e.Add(at + " stands outside the sea"); return; }
                float mx = 0.5f * (x.Ax + x.Bx), mz = 0.5f * (x.Az + x.Bz);
                if (!SeaStacks.Clear(w, mx, mz, SeaStacks.CheckClearM)) { e.Add(at + " touches a river mouth, lake or beach strip"); return; }
                if (plans != null)
                    foreach (var p in plans)
                    {
                        float cx = Math.Max(x.MinX, Math.Min(p.X, x.MaxX)), cz = Math.Max(x.MinZ, Math.Min(p.Z, x.MaxZ));
                        if ((cx - p.X) * (cx - p.X) + (cz - p.Z) * (cz - p.Z) < p.Radius * p.Radius) { e.Add($"{at} touches town {p.Town}"); return; }
                    }
                if (x.P <= 0f) continue;
                if (!SeaStacks.Offshore(w, mx, mz, SeaStacks.ArchReach(x))) { e.Add($"{at} arch stands within {SeaStacks.ArchOffM:F0} m of land"); return; }
                if (x.T + 1.25f * x.P < 0.95f * 1.55f * SeaStacks.ArchMinP) { e.Add($"{at} arch hole rises only {x.T + 1.25f * x.P:F1} m above the sea"); return; }
                float ex = x.Bx - x.Ax, ez = x.Bz - x.Az, len = (float)Math.Sqrt(ex * ex + ez * ez);
                if (len <= 0f) { e.Add(at + " has a hole but no stub"); return; }
                float tx = -ez / len, tz = ex / len, y = FeatureEdit.StackNotchY;
                for (float a = -x.R; a <= x.R; a += 0.5f)
                {
                    float px = mx + tx * a, pz = mz + tz * a;
                    if (!x.StackOpen(px, y, pz) || detail.HeightAt(px / cm, pz / cm) >= y) { e.Add($"{at} has its arch hole blocked at {px:F0},{pz:F0}"); return; }
                }
            }
        }

        public static void CheckCenotes(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, ObjectField field, List<string> e)
        {
            float cm = w.Config.CellMeters;
            int n = w.Config.Size;
            var ground = new DetailGround { Detail = detail };
            foreach (var c in edits)
            {
                if (c.Shape != FeatureEdit.Cenote) continue;
                string at = $"cenote at {c.Ax:F0},{c.Az:F0}";
                int i0 = Math.Max(0, (int)Math.Floor(c.MinX / cm)), i1 = Math.Min(n - 1, (int)Math.Ceiling(c.MaxX / cm));
                int j0 = Math.Max(0, (int)Math.Floor(c.MinZ / cm)), j1 = Math.Min(n - 1, (int)Math.Ceiling(c.MaxZ / cm));
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                        if (c.Under(i * cm, j * cm) && !Features.Dry(w, j * n + i)) { e.Add(at + " breaks into open water"); return; }
                var near = new List<FeatureEdit>();
                foreach (var y in edits)
                {
                    if (c.MinX >= y.MaxX || c.MaxX <= y.MinX || c.MinZ >= y.MaxZ || c.MaxZ <= y.MinZ) continue;
                    if (y.CaveCarve || y.Shape == FeatureEdit.Shaft || y.Shape == FeatureEdit.Sink || y.Shape == FeatureEdit.Vault || CaveBrooks.Channel(y)) { e.Add($"{at} breaks into a carve of shape {y.Shape}"); return; }
                    if (y.Shape != FeatureEdit.Boulder && y.Shape != FeatureEdit.Trail) near.Add(y);
                }
                float rim = float.MaxValue, ring = c.CenoteWall + c.R + 1f, len = c.CenoteAxis(out float ux, out float uz);
                for (int k = 0; k < 16; k++)
                {
                    float a = k * (float)Math.PI / 8f;
                    rim = Math.Min(rim, detail.Sample(c.Ax + ring * (float)Math.Cos(a), c.Az + ring * (float)Math.Sin(a)));
                }
                if (!(c.P <= rim - Cenotes.MinDrop + 0.5f)) { e.Add($"{at} holds water at {c.P:F1} m, too close to its rim at {rim:F1} m"); return; }
                if (field != null)
                {
                    LiquidPool pool = null;
                    foreach (var p in field.CenotePools()) if (p.X == c.Ax && p.Z == c.Az) pool = p;
                    if (pool == null) { e.Add(at + " has no pool"); return; }
                    if (!(pool.Level <= rim - Cenotes.MinDrop + 0.5f)) { e.Add($"{at} pool stands at {pool.Level:F1} m, too close to its rim at {rim:F1} m"); return; }
                    for (int j = 0; j < pool.Nz; j++)
                        for (int i = 0; i < pool.Nx; i++)
                            if (pool.Wet[j * pool.Nx + i] && !c.Reach(pool.NodeX(i), pool.Level, pool.NodeZ(j), out _)) { e.Add($"{at} pool spreads outside its carve at {pool.NodeX(i):F1},{pool.NodeZ(j):F1}"); return; }
                }
                var list = new EditArray { Items = near.ToArray() };
                float u = FeatureEdit.CenoteFoot * c.D + FeatureEdit.CenoteToeM / c.T, px = c.Ax + ux * u, pz = c.Az + uz * u;
                float py = Walk.Surface(ground, list, Features.LatticeStepM, px, pz, c.P + 2f, c.By - 2f);
                if (float.IsNaN(py) || float.IsNegativeInfinity(py)) { e.Add(at + " has no talus at its water edge"); return; }
                int steps = (int)((len + 2f - u) / WalkStride);
                float sx = ux * WalkStride, sz = uz * WalkStride, fall = Walk.FallSpeed * WalkStride / 6f;
                for (int t = 0; t < steps; t++)
                {
                    float ox = px, oz = pz;
                    Walk.Step(ground, list, Features.LatticeStepM, ref px, ref py, ref pz, sx, sz, fall);
                    if (Math.Abs(px - ox - sx) > 1e-3f || Math.Abs(pz - oz - sz) > 1e-3f) { e.Add($"{at} talus walker is stopped at {px:F1},{py:F1},{pz:F1}"); return; }
                }
                if (py < rim - 2f) { e.Add($"{at} talus walker ends at {py:F1} m, below the rim at {rim:F1} m"); return; }
            }
        }

        public static void CheckSlotCanyons(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, ObjectField field, List<string> e)
        {
            float cm = w.Config.CellMeters;
            int n = w.Config.Size;
            var ground = new DetailGround { Detail = detail };
            var canyons = new List<List<FeatureEdit>>();
            foreach (var c in edits)
            {
                if (c.Shape != FeatureEdit.SlotCanyon) continue;
                if (canyons.Count == 0 || canyons[canyons.Count - 1][0].S != c.S) canyons.Add(new List<FeatureEdit>());
                canyons[canyons.Count - 1].Add(c);
            }
            foreach (var g in canyons)
            {
                var mouth = g[g.Count - 1];
                string at = $"slot canyon at {mouth.Bx:F0},{mouth.Bz:F0}";
                float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
                foreach (var c in g)
                {
                    if (c.Kind != FeatureEdit.Carve) { e.Add(at + " adds solid"); return; }
                    if (!(c.W >= SlotCanyons.CheckMinW && c.W <= SlotCanyons.CheckMaxW)) { e.Add($"{at} is {2f * c.W:F1} m wide, outside {2f * SlotCanyons.CheckMinW:F1}-{2f * SlotCanyons.CheckMaxW:F1} m"); return; }
                    minX = Math.Min(minX, c.MinX); maxX = Math.Max(maxX, c.MaxX); minZ = Math.Min(minZ, c.MinZ); maxZ = Math.Max(maxZ, c.MaxZ);
                    int i0 = Math.Max(0, (int)Math.Floor(c.MinX / cm)), i1 = Math.Min(n - 1, (int)Math.Ceiling(c.MaxX / cm));
                    int j0 = Math.Max(0, (int)Math.Floor(c.MinZ / cm)), j1 = Math.Min(n - 1, (int)Math.Ceiling(c.MaxZ / cm));
                    for (int j = j0; j <= j1; j++)
                        for (int i = i0; i <= i1; i++)
                            if (c.Under(i * cm, j * cm) && !Features.Dry(w, j * n + i)) { e.Add(at + " breaks into open water"); return; }
                }
                var near = new List<FeatureEdit>();
                foreach (var y in edits)
                {
                    if (minX >= y.MaxX || maxX <= y.MinX || minZ >= y.MaxZ || maxZ <= y.MinZ) continue;
                    if (y.Shape != FeatureEdit.Boulder && y.Shape != FeatureEdit.SlotCanyon && y.Shape != FeatureEdit.Trail)
                        foreach (var c in g)
                            if (c.MinX < y.MaxX && c.MaxX > y.MinX && c.MinZ < y.MaxZ && c.MaxZ > y.MinZ) { e.Add($"{at} overlaps a feature of shape {y.Shape}"); return; }
                    near.Add(y);
                }
                var line = new List<float>();
                for (int k = g.Count - 1; k >= 0; k--)
                {
                    var c = g[k];
                    float ex = c.Ax - c.Bx, ez = c.Az - c.Bz, len = (float)Math.Sqrt(ex * ex + ez * ez), nx = ez / len, nz = -ex / len;
                    int parts = Math.Max(1, (int)Math.Ceiling(len / WalkStride));
                    for (int m = k == g.Count - 1 ? 0 : 1; m <= parts; m++)
                    {
                        float t = (float)m / parts, ax = c.Bx + ex * t, az = c.Bz + ez * t, sway = c.SlotSway(ax, az);
                        sway = c.SlotSway(ax + nx * sway, az + nz * sway);
                        line.Add(ax + nx * sway);
                        line.Add(az + nz * sway);
                    }
                }
                if (field != null)
                    for (int k = 0; k < line.Count; k += 16)
                        if (field.OnRoad(line[k], line[k + 1], mouth.W) || field.InTownGround(line[k], line[k + 1], mouth.W, false)) { e.Add($"{at} crosses a road or town at {line[k]:F0},{line[k + 1]:F0}"); return; }
                var list = new EditArray { Items = near.ToArray() };
                float ox = mouth.Bx - mouth.Ax, oz = mouth.Bz - mouth.Az, ol = (float)Math.Sqrt(ox * ox + oz * oz);
                float px = mouth.Bx + ox / ol * SlotCanyons.OpenM, pz = mouth.Bz + oz / ol * SlotCanyons.OpenM;
                float py = Walk.Surface(ground, list, Features.LatticeStepM, px, pz, mouth.T + 10f, mouth.By - 10f);
                if (float.IsNaN(py) || float.IsNegativeInfinity(py)) { e.Add(at + " has no open ground at its mouth"); return; }
                if (py - mouth.By > SlotCanyons.OpenRiseM + SlotCanyons.MouthCut + 1f || mouth.By - py > SlotCanyons.OpenDrop * SlotCanyons.OpenM + 1f) { e.Add($"{at} mouth floor at {mouth.By:F1} m misses the open ground at {py:F1} m"); return; }
                float fall = Walk.FallSpeed * WalkStride / 6f;
                int steps = (int)Math.Ceiling(SlotCanyons.OpenM / WalkStride);
                for (int k = 0; k <= steps + line.Count / 2 - 1; k++)
                {
                    float tx, tz;
                    if (k < steps) { float f = 1f - (k + 1f) / steps; tx = line[0] + ox / ol * SlotCanyons.OpenM * f; tz = line[1] + oz / ol * SlotCanyons.OpenM * f; }
                    else { tx = line[2 * (k - steps)]; tz = line[2 * (k - steps) + 1]; }
                    float sx = tx - px, sz = tz - pz, bx = px, bz = pz;
                    if (sx * sx + sz * sz < 1e-8f) continue;
                    Walk.Step(ground, list, Features.LatticeStepM, ref px, ref py, ref pz, sx, sz, fall);
                    if (Math.Abs(px - bx - sx) > 1e-3f || Math.Abs(pz - bz - sz) > 1e-3f) { e.Add($"{at} floor walker is stopped at {px:F1},{py:F1},{pz:F1}"); return; }
                }
                float head = g[0].SlotFloor(px, pz);
                if (Math.Abs(py - head) > 1.5f) { e.Add($"{at} floor walker ends at {py:F1} m, off the head floor at {head:F1} m"); return; }
            }
        }

        static void CheckCavePaths(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, List<string> e)
        {
            float cm = w.Config.CellMeters;
            foreach (var p in edits)
            {
                if (p.Shape != FeatureEdit.Cave) continue;
                float run = (float)Math.Sqrt((p.Bx - p.Ax) * (p.Bx - p.Ax) + (p.Bz - p.Az) * (p.Bz - p.Az));
                if (Math.Abs(p.By - p.Ay) > Features.CaveGrade * run + 1e-3f) { e.Add($"cave path at {p.Ax:F0},{p.Az:F0} is steeper than the cave grade"); return; }
                int tile = Features.TileOf(p, cm);
                var near = new List<FeatureEdit>();
                foreach (var y in edits) if (Features.TileOf(y, cm) == tile && !CaveBrooks.Channel(y)) near.Add(y);
                string fault = Underground.PathFault(detail, near.ToArray(), p);
                if (fault != null) { e.Add(fault); return; }
            }
        }

        public const float WalkStride = Underground.WalkStride;

        public static void CheckCaveIce(GeneratedWorld w, FeatureEdit[] edits, CaveGraph[] caves, List<string> e)
        {
            if (caves == null) return;
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            var iced = new HashSet<int>();
            foreach (var g in caves)
            {
                if (!g.Ice) continue;
                iced.Add(g.Tile);
                float t = Underground.EntranceTempC(w, g);
                if (t <= w.Caves.IceMaxTempC && !g.Crystal) continue;
                var m = g.Nodes.Find(q => q.Entrance);
                int x = m == null ? 0 : Math.Min(n - 1, Math.Max(0, (int)Math.Round(m.X / cm))), z = m == null ? 0 : Math.Min(n - 1, Math.Max(0, (int)Math.Round(m.Z / cm)));
                string biome = m != null && w.Biome != null && w.BiomeIds != null ? w.BiomeIds[w.Biome[z * n + x]] : "unknown";
                e.Add($"caves: ice cave on tile {g.Tile} sits in {biome} at {t:F1} C, warmer than {w.Caves.IceMaxTempC:F1} C or crystal");
                return;
            }
            foreach (var x in edits)
                if (x.Ice && (!x.CaveCarve || !iced.Contains(Features.TileOf(x, cm)))) { e.Add($"caves: ice edit at {x.Ax:F0},{x.Az:F0} outside an ice cave"); return; }
        }

        public static void CheckCaveObsidian(GeneratedWorld w, FeatureEdit[] edits, CaveGraph[] caves, List<string> e)
        {
            if (caves == null) return;
            float cm = w.Config.CellMeters;
            var hot = new HashSet<int>();
            foreach (var g in caves)
            {
                if (!g.Obsidian) continue;
                hot.Add(g.Tile);
                if (g.Ice || g.Crystal || !Underground.Volcanic(w, w.Caves, g)) { e.Add($"caves: obsidian cave on tile {g.Tile} is iced, crystal or outside the hot, dry climate limits"); return; }
            }
            var rooms = new List<FeatureEdit>();
            foreach (var x in edits) if (x.Kind == FeatureEdit.Carve && FeatureEdit.IsRoom(x.Shape)) rooms.Add(x);
            for (int i = 0; i < edits.Length; i++)
            {
                var x = edits[i];
                if (!x.Obsidian) continue;
                bool basin = Underground.PoolBasin(rooms, x);
                if (!(x.CaveCarve || basin) || !hot.Contains(Features.TileOf(x, cm))) { e.Add($"caves: obsidian edit at {x.Ax:F0},{x.Az:F0} outside an obsidian cave"); return; }
                if (!basin) continue;
                var near = new List<FeatureEdit>();
                foreach (var y in edits) if (y.Shape == FeatureEdit.Cave && Features.TileOf(y, cm) == Features.TileOf(x, cm)) near.Add(y);
                string fault = Underground.LavaFault(near, 0, x.Ax, x.Az, Underground.BasinReach(x));
                if (fault != null) { e.Add("caves: " + fault); return; }
            }
        }

        public static void CheckCaves(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, CaveGraph[] caves, List<string> e)
        {
            float cm = w.Config.CellMeters;
            foreach (var x in edits)
                if (FeatureEdit.IsCaveCarve(x.Shape) && Underground.Wet(w, x)) { e.Add($"cave at {x.Ax:F0},{x.Az:F0} breaks into the sea or a lake"); return; }
            var rooms = new List<FeatureEdit>();
            foreach (var x in edits) if (x.Kind == FeatureEdit.Carve && FeatureEdit.IsRoom(x.Shape)) rooms.Add(x);
            foreach (var x in edits)
            {
                if (x.Shape != FeatureEdit.Shaft) continue;
                if (!Underground.SkylightOpen(w, detail, x, w.Caves.SkylightDepthM)) { e.Add($"skylight shaft at {x.Ax:F0},{x.Az:F0} does not open onto dry ground within {w.Caves.SkylightDepthM:F0} m of its chamber"); return; }
                if (!Underground.InChamber(rooms, x.Ax, x.Ay, x.Az)) { e.Add($"skylight shaft at {x.Ax:F0},{x.Az:F0} does not drop into a cave chamber"); return; }
            }
            var ground = new DetailGround { Detail = detail };
            int probes = 0, settled = 0;
            var tiles = new Dictionary<int, List<FeatureEdit>>();
            foreach (var g in caves) tiles[g.Tile] = new List<FeatureEdit>();
            foreach (var q in edits) if (tiles.TryGetValue(Features.TileOf(q, cm), out var list)) list.Add(q);
            var faults = new List<string>[caves.Length];
            var counts = new int[caves.Length * 2];
            Workers.For(0, caves.Length, k => faults[k] = CaveFaults(caves[k], out counts[2 * k], out counts[2 * k + 1]));
            for (int k = 0; k < caves.Length; k++)
            {
                if (faults[k].Count > 0) { e.AddRange(faults[k]); return; }
                probes += counts[2 * k];
                settled += counts[2 * k + 1];
            }
            List<string> CaveFaults(CaveGraph g, out int tried, out int held)
            {
                tried = held = 0;
                var found = new List<string>();
                var items = tiles[g.Tile].ToArray();
                foreach (var q in items)
                {
                    if (q.Shape != FeatureEdit.Bridge) continue;
                    string fault = Underground.BridgeFault(detail, items, q);
                    if (fault != null) { found.Add(fault); return found; }
                }
                string tight = null;
                var dry = Array.FindAll(items, q => !CaveBrooks.Channel(q));
                foreach (var edge in g.Edges) if ((tight = Underground.Cramped(detail, dry, g, edge)) != null) break;
                if (tight != null) found.Add(tight);
                string why = Underground.Unreached(detail, dry, g);
                if (why != null) found.Add(why);
                if (found.Count > 0) return found;
                var rock = new List<FeatureEdit>();
                foreach (var q in items) if (q.Shape != FeatureEdit.Speleothem) rock.Add(q);
                var bare = rock.ToArray();
                var field = new EditArray { Items = bare };
                foreach (var q in items)
                {
                    if (q.Shape != FeatureEdit.Speleothem) continue;
                    if (!Underground.Dissolves(bare, 0, bare.Length, q)) { found.Add($"speleothem at {q.Ax:F0},{q.Az:F0} grows from rock that does not dissolve"); return found; }
                    string fault = Underground.DripFault(ground, field, LatticeStepM, q, bare, 0, bare.Length, Underground.PassM);
                    if (fault != null) { found.Add(fault); return found; }
                }
                Underground.SettledFloor(detail, Array.FindAll(bare, q => !CaveBrooks.Channel(q)), ref tried, ref held);
                return found;
            }
            if (probes > 0 && settled < Underground.SettledShare * probes) e.Add($"cave floors are not settled: {settled} of {probes} side probes sit within {Underground.SettledM:F1} m of the passage centre");
            var pools = CheckCaveObjects(w, detail, edits, e);
            var brooks = CaveBrooks.Build(w, detail, edits, caves);
            CheckCaveBrooks(w, caves, edits, brooks, pools, e, detail);
            CheckCaveFalls(detail, edits, brooks, pools, e);
            CheckCaveBrookBanks(w, detail, edits, caves, brooks, e);
        }

        public const float StreamSlackM = 1e-3f, StreamEndM = 1f, StreamPoolM = 0.05f, StreamHeadM = 0.1f, MouthLipM = 0.05f;
        public const float BankPadM = 0.3f, BankRiseM = 0.1f, BankShare = 0.95f, BankProbeM = 1.5f, BedShowM = 0.05f, BedShare = 0.9f, BedCapM = 0.5f;
        public const int BedEvery = 8, BedCells = 8;

        static int MouthRow(CaveBrook s, CaveNode end, out float d)
        {
            int m = 0;
            d = float.MaxValue;
            for (int k = 0; k < s.Rows; k++)
            {
                float dx = s.Points[k * CaveBrook.Stride] - end.X, dz = s.Points[k * CaveBrook.Stride + 2] - end.Z, dk = (float)Math.Sqrt(dx * dx + dz * dz);
                if (dk <= d) { d = dk; m = k; }
            }
            return m;
        }

        public static void CheckCaveBrookBanks(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, CaveGraph[] caves, CaveBrook[] streams, List<string> e)
        {
            float fine = 0.5f * NearField.NodeStep(0);
            foreach (var c in edits)
                if (CaveBrooks.Channel(c) && !c.MeshedIn(fine, c.MinX, c.MinZ, c.MaxX, c.MaxZ))
                {
                    e.Add($"cave stream channel at {c.Ax:F0},{c.Ay:F1},{c.Az:F0} is {c.Thick:F2} m thick, too thin to mesh at the {fine:F1} m feature step");
                    return;
                }
            var ground = new DetailGround { Detail = detail };
            var grid = new EditGrid(edits, w.Config.Size * w.Config.CellMeters);
            var counts = new (int Beds, int Sunk, int Probes, int Banked)[streams.Length];
            Workers.For(0, streams.Length, i => counts[i] = Counts(streams[i]));
            int beds = 0, sunk = 0;
            bool lying = false;
            for (int i = 0; i < streams.Length; i++)
            {
                var c = counts[i];
                beds += c.Beds;
                sunk += c.Sunk;
                if (lying || c.Probes == 0 || c.Banked >= BankShare * c.Probes) continue;
                e.Add($"cave stream in {caves[streams[i].Graph].Class} graph {streams[i].Graph} lies on the floor: {c.Banked} of {c.Probes} bank probes {BankPadM:F1} m out rise {BankRiseM:F2} m above the water");
                lying = true;
            }
            if (beds > 0 && sunk < BedShare * beds) e.Add($"cave stream beds hide the water: {sunk} of {beds} meshed beds at the {fine:F1} m step sit {BedShowM:F2} m below the water surface");

            (int Beds, int Sunk, int Probes, int Banked) Counts(CaveBrook s)
            {
                var ids = new List<int>();
                var meshed = new List<FeatureEdit>();
                var q = s.Points;
                int rows = s.Rows, st = CaveBrook.Stride, probes = 0, banked = 0, beds = 0, sunk = 0;
                float pool = s.End == CaveBrook.Pool ? q[(rows - 1) * st + 1] + StreamSlackM : float.MinValue;
                var at = new float[rows];
                for (int k = 1; k < rows; k++) at[k] = at[k - 1] + Plan(q, k, st);
                float total = at[s.End == CaveBrook.Spring ? MouthRow(s, caves[s.Graph].Nodes[s.Nodes[s.Nodes.Length - 1]], out _) : rows - 1];
                for (int k = 0; k < rows; k++)
                {
                    float along = at[k], tail = total - along;
                    if (along < CaveBrooks.TaperM || tail < CaveBrooks.TaperM || q[k * st + 1] <= pool) continue;
                    int a = Math.Max(k - 1, 0) * st, b = Math.Min(k + 1, rows - 1) * st, o = k * st;
                    float tx = q[b] - q[a], tz = q[b + 2] - q[a + 2], tl = (float)Math.Sqrt(tx * tx + tz * tz);
                    if (tl <= 0f) continue;
                    float px = -tz / tl, pz = tx / tl, y = q[o + 1], d = q[o + 3] + BankPadM;
                    if (k % BedEvery == 0)
                    {
                        beds++;
                        if (MeshedFloor(detail, edits, grid, ids, meshed, fine, q[o], y, q[o + 2]) <= y - BedShowM) sunk++;
                    }
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float x = q[o] + side * px * d, z = q[o + 2] + side * pz * d;
                        if (Folded(q, at, k, x, z, d + BankProbeM)) continue;
                        float f = Walk.Surface(ground, grid.Cell(x, z), LatticeStepM, x, z, y + BankProbeM, y - BankProbeM);
                        probes++;
                        if (f >= y + BankRiseM) banked++;
                    }
                }
                return (beds, sunk, probes, banked);
            }
        }

        static float MeshedFloor(TerrainDetail detail, FeatureEdit[] edits, EditGrid grid, List<int> ids, List<FeatureEdit> meshed, float sm, float x, float y, float z)
        {
            int i0 = (int)Math.Floor(x / sm) - BedCells / 2, k0 = (int)Math.Floor(z / sm) - BedCells / 2;
            float x0 = i0 * sm, z0 = k0 * sm, x1 = x0 + BedCells * sm, z1 = z0 + BedCells * sm;
            meshed.Clear();
            grid.Near(x0 - FeatureEdit.NearSteps * sm, z0 - FeatureEdit.NearSteps * sm, x1 + FeatureEdit.NearSteps * sm, z1 + FeatureEdit.NearSteps * sm, ids);
            foreach (int id in ids) if (edits[id].MeshedIn(sm, x0, z0, x1, z1)) meshed.Add(edits[id].AtStep(sm));
            var f = new NetsBuffers();
            var cols = new DetailColumns { Detail = detail, StepM = sm };
            SurfaceNets.Edited(cols, new EditArray { Items = meshed.ToArray() }, new NetsChunk { X0 = i0, Z0 = k0, Cells = BedCells, StepM = sm }, ref f);
            float top = float.MinValue;
            for (int t = 0; t + 2 < f.Tris.Count; t += 3)
            {
                int a = f.Tris[t] * 6, b = f.Tris[t + 1] * 6, c = f.Tris[t + 2] * 6;
                float ax = f.Verts[a] - x, az = f.Verts[a + 2] - z, bx = f.Verts[b] - x, bz = f.Verts[b + 2] - z, cx = f.Verts[c] - x, cz = f.Verts[c + 2] - z;
                float det = (bx - ax) * (cz - az) - (cx - ax) * (bz - az);
                if (Math.Abs(det) < 1e-9f) continue;
                float u = (-ax * (cz - az) + (cx - ax) * az) / det, v = (-(bx - ax) * az + ax * (bz - az)) / det;
                if (u < 0f || v < 0f || u + v > 1f) continue;
                float h = f.Verts[a + 1] + u * (f.Verts[b + 1] - f.Verts[a + 1]) + v * (f.Verts[c + 1] - f.Verts[a + 1]);
                if (h < y + BedCapM && h > top) top = h;
            }
            return top;
        }

        static bool Folded(float[] q, float[] at, int k, float x, float z, float near)
        {
            int st = CaveBrook.Stride;
            for (int j = 0; j < at.Length; j++)
            {
                if (Math.Abs(at[j] - at[k]) < 2f * near) continue;
                float dx = q[j * st] - x, dz = q[j * st + 2] - z, r = q[j * st + 3] + BankProbeM;
                if (dx * dx + dz * dz < r * r) return true;
            }
            return false;
        }

        static float Plan(float[] q, int k, int st)
        {
            float dx = q[k * st] - q[(k - 1) * st], dz = q[k * st + 2] - q[(k - 1) * st + 2];
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        static string StreamHead(CaveBrook s, FeatureEdit[] edits, LiquidPool[] pools)
        {
            float hx = s.Points[0], hy = s.Points[1], hz = s.Points[2], dx = hx - s.HeadX, dz = hz - s.HeadZ;
            string at = $" at {hx:F0},{hz:F0}";
            if (s.HeadReach <= 0f) return " begins on open floor" + at;
            if (dx * dx + dz * dz > (s.HeadReach + StreamEndM) * (s.HeadReach + StreamEndM) || Math.Abs(hy - s.HeadLevel - CaveBrooks.PoolSkimM) > StreamSlackM) return " begins away from its source pool" + at;
            if (s.Source == CaveBrook.Inflow)
            {
                bool hole = false;
                foreach (var x in edits)
                    if (CaveBrooks.InflowHole(x) && Underground.Same(x.Ax, x.Az, s.HeadX, s.HeadZ) && s.LipY > x.Ay && s.LipY < x.By && x.Ay - s.HeadLevel >= CaveBrooks.InflowMinM - CaveBrooks.InflowInM) hole = true;
                if (!hole) return " is fed by a roof inflow with no conduit" + at;
            }
            if (s.Source == CaveBrook.Wall)
            {
                foreach (var x in edits)
                    if (CaveBrooks.WallHole(x) && x.Reach(s.HeadX, s.HeadLevel + 0.5f * CaveBrooks.WallHoleM, s.HeadZ, out float d) && x.Hole(d) < 0f) return null;
                return " is fed by a wall spring with no conduit" + at;
            }
            if (pools == null) return null;
            foreach (var p in pools)
            {
                float px = hx - p.X, pz = hz - p.Z;
                if (p.Kind == ObjectField.CavePool && px * px + pz * pz <= (p.Reach + StreamEndM) * (p.Reach + StreamEndM) && hy >= p.Level - StreamPoolM && hy <= p.Level + StreamHeadM) return null;
            }
            return " has no source pool holding water" + at;
        }

        public static void CheckCaveBrooks(GeneratedWorld w, CaveGraph[] caves, FeatureEdit[] edits, CaveBrook[] streams, LiquidPool[] pools, List<string> e, TerrainDetail detail = null)
        {
            var ground = new DetailGround { Detail = detail };
            EditGrid grid = null;
            foreach (var s in streams)
            {
                var g = caves[s.Graph];
                int rows = s.Rows, last = (rows - 1) * CaveBrook.Stride;
                string at = $"cave stream in {g.Class} graph {s.Graph}";
                if (rows < 2 || s.Nodes.Length < 2) { e.Add(at + " has no run"); return; }
                for (int k = 1; k < rows; k++)
                    if (s.Points[k * CaveBrook.Stride + 1] > s.Points[(k - 1) * CaveBrook.Stride + 1] + StreamSlackM) { e.Add(at + $" flows uphill at {s.Points[k * CaveBrook.Stride]:F0},{s.Points[k * CaveBrook.Stride + 2]:F0}"); return; }
                string head = StreamHead(s, edits, pools);
                if (head != null) { e.Add(at + head); return; }
                float ex = s.Points[last], ey = s.Points[last + 1], ez = s.Points[last + 2];
                var end = g.Nodes[s.Nodes[s.Nodes.Length - 1]];
                if (s.End == CaveBrook.Spring)
                {
                    int m = MouthRow(s, end, out float d);
                    if (!end.Entrance || d > StreamEndM) { e.Add(at + " springs away from a cave mouth"); return; }
                    float hl = (float)Math.Sqrt(end.Hx * end.Hx + end.Hz * end.Hz), ox = hl > 0f ? -end.Hx / hl : 0f, oz = hl > 0f ? -end.Hz / hl : 0f;
                    for (int k = Math.Max(1, m); k < rows; k++)
                    {
                        int a = (k - 1) * CaveBrook.Stride, b = k * CaveBrook.Stride;
                        if ((s.Points[b] - s.Points[a]) * ox + (s.Points[b + 2] - s.Points[a + 2]) * oz <= 0f) { e.Add(at + " runs back into its cave mouth"); return; }
                    }
                    if (s.Outlet != CaveBrooks.CellOf(w, end.X, end.Z) || w.Sea[s.Outlet]) { e.Add(at + " springs onto no drainage cell"); return; }
                    if (detail != null)
                    {
                        grid ??= new EditGrid(edits, w.Config.Size * w.Config.CellMeters);
                        float lip = float.MinValue;
                        for (float t = CaveBrooks.SpillProbeM; t <= CaveBrooks.SpillReachM; t += CaveBrooks.SpillProbeM)
                        {
                            float x = ex + ox * t, z = ez + oz * t;
                            lip = Math.Max(lip, Walk.Surface(ground, grid.Cell(x, z), LatticeStepM, x, z, ey + 1f, ey - 2f) - ey);
                        }
                        if (lip > MouthLipM) { e.Add(at + $" leaves a {lip:F2} m lip outside its cave mouth at {ex:F0},{ez:F0}"); return; }
                    }
                }
                else if (s.End == CaveBrook.Pool)
                {
                    if (pools == null) continue;
                    bool fed = false;
                    float over = float.NaN;
                    foreach (var p in pools)
                        if (p.Kind == ObjectField.CavePool && (ex - p.X) * (ex - p.X) + (ez - p.Z) * (ez - p.Z) <= (p.Reach + StreamEndM) * (p.Reach + StreamEndM) && ey >= p.Level - StreamPoolM)
                        {
                            if (ey <= p.Level + StreamPoolM) fed = true;
                            else over = ey - p.Level;
                        }
                    if (!fed) { e.Add(at + (float.IsNaN(over) ? $" ends at {ex:F0},{ez:F0} with no cave pool to fill" : $" ends {over:F2} m above the cave pool it fills at {ex:F0},{ez:F0}")); return; }
                }
                else if (s.End == CaveBrook.Plunge) continue;
                else if (s.End == CaveBrook.Sink)
                {
                    if (end.Entrance || CaveBrooks.Lower(w, g, s.Nodes[s.Nodes.Length - 1], s.Nodes, out _) >= 0) { e.Add(at + " sinks where it could still run downhill"); return; }
                    bool hole = false;
                    foreach (var x in edits)
                        if (x.Kind == FeatureEdit.Carve && x.Shape == FeatureEdit.Sink && x.Reach(ex, end.Y - CaveBrooks.SinkProbeM, ez, out float d) && x.Hole(d) < 0f
                            && (ex - end.X) * (ex - end.X) + (ez - end.Z) * (ez - end.Z) <= (CaveBrooks.SinkOffM + StreamEndM) * (CaveBrooks.SinkOffM + StreamEndM) && ey < end.Y) hole = true;
                    if (!hole) { e.Add(at + $" sinks at {ex:F0},{ez:F0} into no hole"); return; }
                }
                else { e.Add(at + " ends at no spring, pool or sink"); return; }
            }
        }

        public const float FallMinM = 3f, FallAirM = 0.1f, FallRimOutM = 0.5f, FallBasinM = 1f, FallWaterM = 0.5f;

        public static void CheckCaveFalls(TerrainDetail detail, FeatureEdit[] edits, CaveBrook[] streams, LiquidPool[] pools, List<string> e)
        {
            var air = new Hollow { Ground = new DetailGround { Detail = detail }, Field = new EditArray { Items = edits } };
            const float Diag = 0.70710678f;
            float[] ring = { 1f, 0f, Diag, Diag, 0f, 1f, -Diag, Diag, -1f, 0f, -Diag, -Diag, 0f, -1f, Diag, -Diag };
            foreach (var s in streams)
            {
                if (s.End != CaveBrook.Plunge) continue;
                var q = s.Points;
                int st = CaveBrook.Stride;
                string at = $"cave fall in graph {s.Graph}";
                if (s.Fall < 1 || s.Fall >= s.Rows) { e.Add(at + " has no fall row"); return; }
                int l = (s.Fall - 1) * st, c = s.Fall * st;
                float lx = q[l], ly = q[l + 1], lz = q[l + 2], cx = q[c], py = q[c + 1], cz = q[c + 2], drop = ly - py;
                if (drop < FallMinM) { e.Add(at + $" at {lx:F0},{lz:F0} drops only {drop:F1} m"); return; }
                float dx = cx - lx, dz = cz - lz, d = (float)Math.Sqrt(dx * dx + dz * dz);
                if (d < 1e-3f) { e.Add(at + " has no fall direction"); return; }
                dx /= d; dz /= d;
                float th = Hydrology.FallThrow(drop), fx = lx + dx * th, fz = lz + dz * th;
                if (!air.At(lx, ly + FallAirM, lz) || !air.At(lx + 0.7f * dx * th, ly - 0.5f * drop, lz + 0.7f * dz * th) || !air.At(fx, py + FallAirM, fz))
                {
                    e.Add(at + $" at {lx:F0},{lz:F0} leaves its carve");
                    return;
                }
                bool floor = false;
                for (float y = py - FallAirM; y >= py - CaveBrooks.PlungeHoleM - FallBasinM && !floor; y -= 0.25f) floor = !air.At(fx, y, fz);
                bool rim = true;
                for (int k = 0; k < ring.Length && rim; k += 2) rim = !air.At(cx + ring[k] * (CaveBrooks.PlungeHoleM + FallRimOutM), py - FallAirM, cz + ring[k + 1] * (CaveBrooks.PlungeHoleM + FallRimOutM));
                if (!floor || !rim) { e.Add(at + $" at {lx:F0},{lz:F0} has no pool or basin under it"); return; }
                if (pools != null && !Watered(pools, fx, fz, py)) { e.Add(at + $" at {lx:F0},{lz:F0} drops into no water"); return; }
                float carved = -1f;
                foreach (var ed in edits)
                    if (CaveBrooks.PlungeShaft(ed) && Math.Abs(ed.Bx - cx) < 1e-2f && Math.Abs(ed.Bz - cz) < 1e-2f) carved = Math.Max(carved, ed.R * Features.CaveHollow);
                if (s.PoolR <= 0f || s.PoolR > carved + 1e-3f) { e.Add(at + $" at {lx:F0},{lz:F0} draws a {s.PoolR:F2} m pool in a {carved:F2} m shaft"); return; }
            }
        }

        static bool Watered(LiquidPool[] pools, float x, float z, float level)
        {
            foreach (var p in pools)
            {
                if (p.Kind != ObjectField.CavePool || Math.Abs(p.Level - level) > FallWaterM) continue;
                int i = (int)Math.Round(x / ObjectField.PoolStepM) - p.I0, j = (int)Math.Round(z / ObjectField.PoolStepM) - p.J0;
                if (i >= 0 && j >= 0 && i < p.Nx && j < p.Nz && p.Wet[j * p.Nx + i]) return true;
            }
            return false;
        }

        struct Hollow
        {
            public DetailGround Ground;
            public EditArray Field;

            public bool At(float x, float y, float z) => Walk.Solid(Ground, Field, LatticeStepM, x, y, z) <= 0f;
        }

        public const int CaveObjectChunks = 6;

        public static void CheckMines(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, CaveGraph[] caves, List<string> e)
        {
            float cm = w.Config.CellMeters;
            int count = 0;
            foreach (var g in caves)
            {
                if (!Mines.IsMine(g)) continue;
                if (++count > Mines.Most) { e.Add($"mines: more than {Mines.Most} mines"); return; }
                if (g.Nodes.Count == 0 || !g.Nodes[0].Entrance) { e.Add($"mines: mine in tile {g.Tile} has no entrance"); return; }
                var m = g.Nodes[0];
                if (!Mines.Approach(w, detail, m.X, m.Z, -m.Hx, -m.Hz)) { e.Add($"mines: mouth at {m.X:F0},{m.Z:F0} has no walkable approach"); return; }
                var near = new List<FeatureEdit>();
                foreach (var q in edits) if (Features.TileOf(q, cm) == g.Tile) near.Add(q);
                var items = near.ToArray();
                int own = 0;
                foreach (var q in items)
                {
                    if (q.Shape != FeatureEdit.Mine) continue;
                    own++;
                    if (Mines.Vertical(q)) continue;
                    float gx = q.Ax / Structures.KitCellM, gz = q.Az / Structures.KitCellM;
                    if (Math.Abs(q.Ax - q.Bx) > 0.01f && Math.Abs(q.Az - q.Bz) > 0.01f) { e.Add($"mines: passage at {q.Ax:F0},{q.Az:F0} leaves the kit grid"); return; }
                    if (Math.Abs(q.Ax - q.Bx) > 0.01f ? Math.Abs(gz - Math.Round(gz)) > 0.001f : Math.Abs(gx - Math.Round(gx)) > 0.001f) { e.Add($"mines: passage at {q.Ax:F0},{q.Az:F0} is off the kit grid"); return; }
                    string why = Underground.PathFault(detail, items, q);
                    if (why != null) { e.Add($"mines: passage at {q.Ax:F0},{q.Az:F0} {why}"); return; }
                }
                if (own == 0) { e.Add($"mines: mine in tile {g.Tile} carves nothing"); return; }
            }
            foreach (var q in edits)
                if (q.Shape == FeatureEdit.Mine && q.Kind != FeatureEdit.Carve) { e.Add($"mines: edit at {q.Ax:F0},{q.Az:F0} is not a carve"); return; }
        }

        public static void CheckNpcSites(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, CaveGraph[] caves, ObjectField field, List<string> e)
        {
            var sites = NpcSites.Build(w, detail, edits, caves);
            float cm = w.Config.CellMeters;
            var ground = new DetailGround { Detail = detail };
            var per = new Dictionary<int, int>();
            var near = new List<int>();
            var cols = new List<ObjectColumn>();
            var built = new Dictionary<int, List<ObjectInstance>>();
            float reach = field == null ? 0 : ObjectRegions.Reach(field.Library);
            foreach (var s in sites)
            {
                var a = s.At;
                string at = $"npc sites: {s.Kind} site at {a.X:F0},{a.Y:F0},{a.Z:F0}";
                if (s.Graph < 0 || s.Graph >= caves.Length || !NpcSites.Hosts(caves[s.Graph])) { e.Add(at + " belongs to no mine or tunnel"); return; }
                if (s.Kind < 0 || s.Kind >= NpcSite.Kinds) { e.Add(at + " has an unknown kind"); return; }
                if (Math.Abs(a.Hx * a.Hx + a.Hz * a.Hz - 1f) > 0.01f) { e.Add(at + " has no unit facing"); return; }
                per.TryGetValue(s.Graph, out int n);
                if ((per[s.Graph] = n + 1) > NpcSite.Kinds) { e.Add(at + $" is one of more than {NpcSite.Kinds} in its graph"); return; }
                for (int k = 0; k < sites.Length && sites[k] != s; k++)
                    if (sites[k].Graph == s.Graph && NpcSites.Crowded(new[] { sites[k] }, 0, a.X, a.Z)) { e.Add(at + $" is within {NpcSites.SpaceM:F0} m of another site"); return; }
                var fault = NpcSites.Fault(ground, NpcSites.Rock(edits, caves[s.Graph], cm), a.X, a.Y, a.Z);
                if (fault != null) { e.Add(at + " " + fault); return; }
                if (field == null) continue;
                near.Clear();
                cols.Clear();
                ObjectRegions.Near(field.ChunksAcross, field.ChunkMeters, a.X, a.Z, reach, near);
                foreach (int c in near)
                {
                    if (!built.TryGetValue(c, out var solid)) field.SolidInto(c % field.ChunksAcross, c / field.ChunksAcross, built[c] = solid = new List<ObjectInstance>());
                    foreach (var o in solid)
                        if ((o.X - a.X) * (o.X - a.X) + (o.Z - a.Z) * (o.Z - a.Z) <= reach * reach) field.ColumnsOf(o, cols);
                }
                float top = Obstacles.Top(ColumnRegions.Whole(cols), a.X, a.Z, Walk.Radius, a.Y + NpcSites.FloorM, a.Y + NpcSites.HeadM);
                if (top > a.Y + NpcSites.FloorM) { e.Add(at + $" stands inside an object reaching {top - a.Y:F1} m"); return; }
            }
        }

        public const float LinkSocketM = 0.5f, TunnelPortalM = 1f;

        public static void CheckRoadTunnels(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, CaveGraph[] caves, RoadSegment[] roads, List<string> e)
        {
            if (caves == null || roads == null) return;
            float cm = w.Config.CellMeters;
            var bores = new List<CaveGraph>();
            var tiles = new HashSet<int>();
            foreach (var g in caves)
            {
                if (!ObjectField.IsTunnel(g)) continue;
                string at = $"road tunnels: tunnel in tile {g.Tile}";
                if (!tiles.Add(g.Tile)) { e.Add(at + " shares its tile with another tunnel"); return; }
                int ends = 0;
                foreach (var nd in g.Nodes) if (nd.Entrance) ends++;
                if (ends != 2) { e.Add($"{at} has {ends} portals, not 2"); return; }
                var near = new List<FeatureEdit>();
                foreach (var q in edits) if (Features.TileOf(q, cm) == g.Tile) near.Add(q);
                var items = near.ToArray();
                string why = Underground.Through(detail, items, g);
                if (why != null) { e.Add($"{at}: {why}"); return; }
                float width = DungeonLinks.Width(detail, items, g);
                if (!DungeonLinks.Fits(width)) { e.Add($"{at} averages {width:F1} m wide at 1 m, outside {DungeonLinks.WidthMin:F0}-{DungeonLinks.WidthMax:F1} m"); return; }
                bores.Add(g);
            }
            int count = 0;
            foreach (var s in roads)
            {
                if (s.Kind != RoadSegment.Tunnel) continue;
                count++;
                string at = $"road tunnels: tunnel road {s.X0:F0},{s.Z0:F0} to {s.X1:F0},{s.Z1:F0}";
                if (!bores.Exists(g => Portal(g, s.X0, s.Z0) && Portal(g, s.X1, s.Z1))) { e.Add(at + " has no bored tunnel between its ends"); return; }
                if (!Meets(roads, s.X0, s.Z0) || !Meets(roads, s.X1, s.Z1)) { e.Add(at + " has a portal that no road reaches"); return; }
            }
            if (count != bores.Count) e.Add($"road tunnels: {bores.Count} bored tunnels but {count} tunnel roads");
        }

        static bool Portal(CaveGraph g, float x, float z)
        {
            foreach (var nd in g.Nodes)
                if (nd.Entrance && Math.Abs(nd.X - x) < TunnelPortalM && Math.Abs(nd.Z - z) < TunnelPortalM) return true;
            return false;
        }

        static bool Meets(RoadSegment[] roads, float x, float z)
        {
            foreach (var s in roads)
                if (s.Kind != RoadSegment.Tunnel && ((Math.Abs(s.X0 - x) < TunnelPortalM && Math.Abs(s.Z0 - z) < TunnelPortalM) || (Math.Abs(s.X1 - x) < TunnelPortalM && Math.Abs(s.Z1 - z) < TunnelPortalM))) return true;
            return false;
        }

        public static void CheckDungeonLinks(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, CaveGraph[] caves, ObjectInstance[] sites, List<string> e)
        {
            if (caves == null) return;
            float cm = w.Config.CellMeters;
            var tiles = new HashSet<int>();
            var sockets = new List<CaveNode>();
            var bored = new HashSet<int>();
            foreach (var g in caves) if (ObjectField.IsTunnel(g)) bored.Add(g.Tile);
            if (sites != null && w.Objects != null)
                foreach (var o in sites)
                    if (ObjectField.IsDungeon(w.Objects, o) && ObjectField.BreachOf(w.Objects, o, out var m)) sockets.Add(m);
            foreach (var q in edits)
                for (int t = 0; q.Link && !bored.Contains(Features.TileOf(q, cm)) && t <= 2; t++)
                {
                    float f = 0.5f * t, x = q.Ax + (q.Bx - q.Ax) * f, z = q.Az + (q.Bz - q.Az) * f, top = q.Ay + (q.By - q.Ay) * f + q.R * (1f - Features.CaveHollow);
                    if (detail.HeightAt(x / cm, z / cm) < top) { e.Add($"dungeon links: link carve at {x:F0},{z:F0} opens to the surface"); return; }
                }
            foreach (var g in caves)
            {
                if (!DungeonLinks.IsLink(g)) continue;
                string at = $"dungeon links: link in tile {g.Tile}";
                if (!tiles.Add(g.Tile)) { e.Add(at + " shares its tile with another link"); return; }
                var n0 = g.Nodes.Count == 0 ? null : g.Nodes[0];
                if (n0 == null || !n0.Entrance || !sockets.Exists(m => Math.Abs(m.X - n0.X) < LinkSocketM && Math.Abs(m.Z - n0.Z) < LinkSocketM && Math.Abs(m.Y - n0.Y) < LinkSocketM)) { e.Add(at + " does not start at a dungeon breach socket"); return; }
                for (int k = 1; k < g.Nodes.Count; k++) if (g.Nodes[k].Entrance) { e.Add(at + " has a second entrance"); return; }
                var near = new List<FeatureEdit>();
                foreach (var q in edits) if (Features.TileOf(q, cm) == g.Tile) near.Add(q);
                var items = near.ToArray();
                string why = Underground.Unreached(detail, items, g);
                if (why != null) { e.Add($"{at}: {why}"); return; }
                float width = DungeonLinks.Width(detail, items, g);
                if (!DungeonLinks.Fits(width)) { e.Add($"{at} passages average {width:F1} m wide at 1 m, outside {DungeonLinks.WidthMin:F0}-{DungeonLinks.WidthMax:F1} m"); return; }
            }
            foreach (var q in edits)
            {
                if (!q.Link) continue;
                int tile = Features.TileOf(q, cm);
                if (bored.Contains(tile)) continue;
                if ((!q.CaveCarve && !(q.Kind == FeatureEdit.Add && q.Shape == FeatureEdit.Speleothem)) || !tiles.Contains(tile)) { e.Add($"dungeon links: edit at {q.Ax:F0},{q.Az:F0} is not a carve of a link cave"); return; }
            }
        }

        public static LiquidPool[] CheckCaveObjects(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, List<string> e)
        {
            if (w.Objects == null) return null;
            var field = new ObjectField(w, detail, edits, w.Objects);
            var pools = field.CavePools();
            CheckCavePools(w, detail, edits, pools, e);
            float span = field.ChunkMeters;
            int across = field.ChunksAcross;
            var picked = new List<int>();
            foreach (var x in edits)
            {
                if (x.Kind != FeatureEdit.Carve || x.Shape != FeatureEdit.Cave) continue;
                float mx = 0.5f * (x.Ax + x.Bx), mz = 0.5f * (x.Az + x.Bz);
                int c = Math.Min(across - 1, Math.Max(0, (int)(mz / span))) * across + Math.Min(across - 1, Math.Max(0, (int)(mx / span)));
                if (!picked.Contains(c)) picked.Add(c);
                if (picked.Count >= CaveObjectChunks) break;
            }
            int gems = 0, cells = 0, mineEdits = 0, timbers = 0;
            foreach (var x in edits)
            {
                if (x.Shape != FeatureEdit.Mine || Mines.Vertical(x)) continue;
                mineEdits++;
                float mx = 0.5f * (x.Ax + x.Bx), mz = 0.5f * (x.Az + x.Bz);
                int c = Math.Min(across - 1, Math.Max(0, (int)(mz / span))) * across + Math.Min(across - 1, Math.Max(0, (int)(mx / span)));
                if (!picked.Contains(c)) picked.Add(c);
            }
            foreach (var x in edits)
            {
                if (x.Kind != FeatureEdit.Carve || x.Shape != FeatureEdit.CrystalCell) continue;
                int c = Math.Min(across - 1, Math.Max(0, (int)(x.Az / span))) * across + Math.Min(across - 1, Math.Max(0, (int)(x.Ax / span)));
                if (!picked.Contains(c)) picked.Add(c);
                if (++cells >= CaveObjectChunks) break;
            }
            float length = 0f;
            foreach (var x in edits)
            {
                if (x.Kind != FeatureEdit.Carve || x.Shape != FeatureEdit.Cave || x.Link || x.Obsidian) continue;
                float mx = 0.5f * (x.Ax + x.Bx), mz = 0.5f * (x.Az + x.Bz), ex = x.Bx - x.Ax, ez = x.Bz - x.Az;
                if (!Underground.Dissolves(x, mx, 0.5f * (x.Ay + x.By), mz)) continue;
                int c = Math.Min(across - 1, Math.Max(0, (int)(mz / span))) * across + Math.Min(across - 1, Math.Max(0, (int)(mx / span)));
                if (picked.Contains(c)) length += (float)Math.Sqrt(ex * ex + ez * ez);
            }
            int drips = 0;
            var contacts = new List<ObjectColumn>();
            Workers.For(0, picked.Count, k => field.CaveChunk(picked[k] % across, picked[k] / across));
            foreach (int c in picked)
                foreach (var o in field.CaveChunk(c % across, c / across))
                {
                    var def = w.Objects.Objects[o.Def];
                    if (!ObjectField.IsCave(def)) continue;
                    if (def.Placement.Cave == ObjectField.CaveStalactite) drips++;
                    if (def.Placement.Cave == ObjectField.CaveCrystal) gems++;
                    if (def.Placement.Cave == ObjectField.CaveMineTimber) timbers++;
                    string loose = field.ContactFault(o, contacts);
                    string fault = field.CaveFault(o) ?? (loose == null ? null : $"{def.Id} at {o.X:F0},{o.Z:F0}{loose}");
                    if (fault != null) { e.Add(fault); return pools; }
                }
            if (cells > 0 && gems == 0) e.Add($"caves: {cells} crystal cells hold no crystals");
            if (mineEdits > 0 && timbers == 0) e.Add($"mines: {mineEdits} passages hold no timber supports");
            if (length >= ObjectField.CaveDripSurveyM && drips * 100f < ObjectField.CaveDripPerHundredM * length)
                e.Add($"caves: {drips} stalactites over {length:F0} m of passage, under {ObjectField.CaveDripPerHundredM} per 100 m");
            CheckCaveLights(w, edits, field, e);
            return pools;
        }

        public static void CheckCaveLights(GeneratedWorld w, FeatureEdit[] edits, ObjectField field, List<string> e)
        {
            var perTile = new Dictionary<int, int>();
            for (int i = 0; i < field.CaveLightCount; i++)
            {
                var p = field.CaveLight(i);
                perTile.TryGetValue(p.Tile, out int had);
                if ((perTile[p.Tile] = had + 1) > w.Caves.LightMost) { e.Add($"caves: tile {p.Tile} holds more than {w.Caves.LightMost} natural lights"); return; }
                var c = edits[p.Edit];
                if ((p.Kind == ObjectField.CaveSkylight) != (c.Shape == FeatureEdit.Shaft)) { e.Add($"caves: light {i} pairs a skylight with a non-shaft edit or a shaft with another light"); return; }
                if ((p.Kind == ObjectField.CaveLava) != ObjectField.LavaBasin(c)) { e.Add($"caves: light {i} pairs a lava glow with a non-lava edit or a lava pool with another light"); return; }
                if (!field.CaveLightAt(i, out var o)) continue;
                string fault = field.CaveFault(o) ?? CaveLightOverlap(w, field, o);
                if (fault != null) { e.Add(fault); return; }
                if (p.Kind != ObjectField.CaveSkylight) continue;
                float dx = o.X - c.Ax, dz = o.Z - c.Az;
                if (dx * dx + dz * dz > c.HoleR * c.HoleR || o.Y > c.Ay) { e.Add($"caves: skylight light at {o.X:F0},{o.Z:F0} does not sit under its shaft"); return; }
            }
        }

        static string CaveLightOverlap(GeneratedWorld w, ObjectField field, ObjectInstance o)
        {
            var defs = w.Objects.Objects;
            float reach = defs[o.Def].FootprintRadius() * o.Size, span = field.ChunkMeters, edge = 2f * reach + ObjectField.CaveColumnGapMaxM;
            int across = field.ChunksAcross, cx = Math.Min(across - 1, (int)(o.X / span)), cz = Math.Min(across - 1, (int)(o.Z / span));
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int ax = cx + dx, az = cz + dz;
                    if (ax < 0 || az < 0 || ax >= across || az >= across) continue;
                    if ((dx < 0 && o.X - cx * span > edge) || (dx > 0 && (cx + 1) * span - o.X > edge)) continue;
                    if ((dz < 0 && o.Z - cz * span > edge) || (dz > 0 && (cz + 1) * span - o.Z > edge)) continue;
                    foreach (var m in field.CaveChunk(ax, az))
                    {
                        int kind = defs[m.Def].Placement.Cave;
                        if (kind != ObjectField.CaveStalagmite && kind != ObjectField.CaveColumn) continue;
                        float gx = m.X - o.X, gz = m.Z - o.Z, keep = reach + defs[m.Def].FootprintRadius() * m.Size;
                        if (gx * gx + gz * gz < keep * keep) return $"{defs[o.Def].Id} at {o.X:F0},{o.Z:F0} overlaps {defs[m.Def].Id} at {m.X:F0},{m.Z:F0}";
                    }
                }
            return null;
        }

        public const float CavePoolHeadM = 1f, CavePoolSealM = 0.3f;

        public static void CheckCavePools(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, LiquidPool[] pools, List<string> e)
        {
            var ground = new DetailGround { Detail = detail };
            float s = ObjectField.PoolSlopeM;
            foreach (var p in pools)
            {
                if (p.Kind != ObjectField.CavePool) continue;
                if (p.Leaks) { e.Add($"cave pool at {p.X:F0},{p.Z:F0} leaks out through its chamber"); return; }
                if (p.WetCount == 0 || !(p.Level - p.Floor >= ObjectField.PoolMinDepthM)) { e.Add($"cave pool at {p.X:F0},{p.Z:F0} holds no water"); return; }
                float x0 = p.NodeX(0), z0 = p.NodeZ(0), x1 = p.NodeX(p.Nx - 1), z1 = p.NodeZ(p.Nz - 1);
                var near = new List<FeatureEdit>();
                foreach (var f in edits)
                    if (f.MaxX >= x0 - s && f.MinX <= x1 + s && f.MaxZ >= z0 - s && f.MinZ <= z1 + s) near.Add(f);
                var list = new EditArray { Items = near.ToArray() };
                for (int k = 0; k < p.Wet.Length; k++)
                {
                    if (!p.Wet[k]) continue;
                    float x = p.NodeX(k % p.Nx), z = p.NodeZ(k / p.Nx), head = p.Level + CavePoolHeadM;
                    if (Walk.Solid(ground, list, s, x, p.Ground[k] - CavePoolSealM, z) < 0) { e.Add($"cave pool at {p.X:F0},{p.Z:F0} drains through its floor at {x:F1},{z:F1}"); return; }
                    if (Walk.Solid(ground, list, s, x, head, z) >= 0 || !Underground.InCave(near, x, head, z) && !CaveBrooks.InShaft(near, x, head, z)) { e.Add($"cave pool at {p.X:F0},{p.Z:F0} spills outside its carved chamber at {x:F1},{z:F1}"); return; }
                }
            }
        }

        public const float CaveNormalDeg = 1.5f;
        public const int CaveNormalLevels = 3, CaveCoverSteps = 4, CaveNormalMin = 16;

        public static void CheckCaveNormals(GeneratedWorld w, TerrainDetail detail, EditGrid grid, CaveGraph[] caves, List<string> e)
        {
            if (caves == null || caves.Length == 0) return;
            CaveNode spot = null;
            foreach (var g in caves) foreach (var nd in g.Nodes) if (spot == null || nd.Hall && !spot.Hall) spot = nd;
            if (spot == null) return;
            var placed = grid.Edits;
            var ids = new List<int>();
            for (int level = 0; level < CaveNormalLevels; level++)
            {
                float sm = NearField.NodeStep(level), size = NearField.NodeSize(level);
                float x0 = (float)Math.Floor(spot.X / size) * size, z0 = (float)Math.Floor(spot.Z / size) * size, x1 = x0 + size, z1 = z0 + size;
                var meshed = new List<FeatureEdit>();
                grid.Near(x0 - FeatureEdit.NearSteps * sm, z0 - FeatureEdit.NearSteps * sm, x1 + FeatureEdit.NearSteps * sm, z1 + FeatureEdit.NearSteps * sm, ids);
                foreach (int q in ids) if (placed[q].MeshedIn(sm, x0, z0, x1, z1)) meshed.Add(placed[q].AtStep(sm));
                if (meshed.Count == 0) continue;
                var list = new EditArray { Items = meshed.ToArray() };
                var f = new NetsBuffers();
                var c = new NetsChunk { X0 = (int)(x0 / sm), Z0 = (int)(z0 / sm), Cells = NearField.NodeQuads, StepM = sm };
                var cols = ColumnCache.Over(new DetailColumns { Detail = detail, StepM = sm }, c.X0 - 3, c.Z0 - 3, c.Cells + 7);
                SurfaceNets.Edited(cols, list, c, ref f);
                var bounds = meshed.ConvertAll(m => (m.MinX, m.MinY, m.MinZ, m.MaxX, m.MaxY, m.MaxZ)).ToArray();
                var close = new List<FeatureEdit>();
                var about = new EditArray();
                void Gather(float x, float y, float z)
                {
                    const float side = 0.5f;
                    float tall = 2.75f * sm + side;
                    close.Clear();
                    for (int q = 0; q < bounds.Length; q++)
                    {
                        var b = bounds[q];
                        if (b.MaxX >= x - side && b.MinX <= x + side && b.MaxZ >= z - side && b.MinZ <= z + side && b.MaxY >= y - tall && b.MinY <= y + tall) close.Add(list.Items[q]);
                    }
                    about.Items = close.ToArray();
                }
                float Base(int i, float y, int k) => Features.Level(cols, cols.Height(i, k) - y, i, k, sm);
                float Field(float x, float y, float z)
                {
                    int i = (int)Math.Floor(x / sm), k = (int)Math.Floor(z / sm);
                    float u = x / sm - i, w = z / sm - k;
                    float a = Base(i, y, k) + (Base(i + 1, y, k) - Base(i, y, k)) * u, b = Base(i, y, k + 1) + (Base(i + 1, y, k + 1) - Base(i, y, k + 1)) * u;
                    return Features.Edit(about, a + (b - a) * w, x, y, z);
                }
                bool Thin(float x, float y, float z)
                {
                    float most = 2 * sm, at = float.NaN;
                    for (float o = 0; o <= 0.75f * sm && float.IsNaN(at); o += 0.25f)
                        if (Field(x, y + o, z) < 0) at = y + o; else if (Field(x, y - o, z) < 0) at = y - o;
                    if (float.IsNaN(at)) return false;
                    float up = 0, down = 0;
                    while (up + down < most && Field(x, at + up + 0.25f, z) < 0) up += 0.25f;
                    while (up + down < most && Field(x, at - down - 0.25f, z) < 0) down += 0.25f;
                    return up + down < most;
                }
                var miss = new List<double>();
                foreach (int t in new HashSet<int>(f.Tris))
                {
                    float x = f.Verts[6 * t], y = f.Verts[6 * t + 1], z = f.Verts[6 * t + 2];
                    Gather(x, y, z);
                    bool cave = false;
                    foreach (var m in close) if (m.CaveCarve && m.Shape != FeatureEdit.Mine && m.Reach(x, y, z, out _)) { cave = true; break; }
                    if (!cave || Math.Abs(Field(x, y, z)) > 0.75f * sm || detail.Sample(x, z) - y < CaveCoverSteps * sm || Thin(x, y, z)) continue;
                    const float d = 0.05f;
                    float gx = Field(x + d, y, z) - Field(x - d, y, z), gy = Field(x, y + d, z) - Field(x, y - d, z), gz = Field(x, y, z + d) - Field(x, y, z - d);
                    float gl = (float)Math.Sqrt(gx * gx + gy * gy + gz * gz);
                    if (!(gl > 0)) continue;
                    float dot = -(gx * f.Verts[6 * t + 3] + gy * f.Verts[6 * t + 4] + gz * f.Verts[6 * t + 5]) / gl;
                    miss.Add(Math.Acos(Math.Max(-1f, Math.Min(1f, dot))) * 180 / Math.PI);
                }
                if (miss.Count < CaveNormalMin) continue;
                miss.Sort();
                double mid = miss[miss.Count / 2];
                if (mid > CaveNormalDeg)
                { e.Add($"cave wall normals near {spot.X:F0},{spot.Z:F0} at level {level} miss the field gradient by a median {mid:F1} degrees"); return; }
            }
        }

        public const float CliffSlope = 1.1f, FootSlope = 0.35f, FootWalkM = 24f;
        public const int CliffFeet = 160;

        public const float CoatContrastMin = 13.5f;

        public static void CheckCoatContrast(GeneratedWorld w, IReadOnlyList<BiomeDef> defs, List<string> e)
        {
            if (w.Biome == null || w.BiomeIds == null || defs == null) return;
            int n = w.Config.Size, nb = w.BiomeIds.Length;
            var lab = new double[nb][];
            for (int b = 0; b < nb; b++)
                foreach (var d in defs)
                    if (d.Id == w.BiomeIds[b]) lab[b] = Lab(d.Color);
            var seen = new bool[nb * nb];
            void Pair(int a, int b)
            {
                if (b < 0 || a == b || seen[a * nb + b] || lab[a] == null || lab[b] == null) return;
                seen[a * nb + b] = seen[b * nb + a] = true;
                double dl = lab[a][0] - lab[b][0], da = lab[a][1] - lab[b][1], db = lab[a][2] - lab[b][2];
                double de = Math.Sqrt(dl * dl + da * da + db * db);
                if (de < CoatContrastMin) e.Add($"coat contrast {w.BiomeIds[a]}/{w.BiomeIds[b]} dE {de:F1} < {CoatContrastMin}");
            }
            for (int y = 0; y < n - 1; y++)
                for (int x = 0; x < n - 1; x++)
                {
                    int b = w.Biome[y * n + x];
                    if (b < 0) continue;
                    Pair(b, w.Biome[y * n + x + 1]);
                    Pair(b, w.Biome[(y + 1) * n + x]);
                }
        }

        public static double[] Lab(uint rgb)
        {
            double r = SurfaceDetail.Linear((rgb >> 16) & 255), g = SurfaceDetail.Linear((rgb >> 8) & 255), bl = SurfaceDetail.Linear(rgb & 255);
            double F(double t) => t > 0.008856 ? FMath.Pow(t, 1.0 / 3.0) : 7.787 * t + 16.0 / 116.0;
            double fx = F((0.4124 * r + 0.3576 * g + 0.1805 * bl) / 0.95047), fy = F(0.2126 * r + 0.7152 * g + 0.0722 * bl), fz = F((0.0193 * r + 0.1192 * g + 0.9505 * bl) / 1.08883);
            return new[] { 116 * fy - 16, 500 * (fx - fy), 200 * (fy - fz) };
        }

        public const float ReliefContrastMin = 1.3f;

        static void CheckReliefContrast(GeneratedWorld w, TerrainDetail detail, List<string> e)
        {
            if (w.Biome == null || w.BiomeIds == null) return;
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            var table = Relief.KindTable(w);
            var adj = new bool[Relief.Kinds * Relief.Kinds];
            int Z(int i) => w.Biome[i] < 0 ? -1 : BiomeBorder.ZoneAt(w, i);
            for (int y = 0; y < n - 1; y++)
                for (int x = 0; x < n - 1; x++)
                {
                    int b = Z(y * n + x);
                    if (b < 0) continue;
                    int r = Z(y * n + x + 1), d = Z((y + 1) * n + x);
                    if (r >= 0 && table[r] != table[b]) { adj[table[b] * Relief.Kinds + table[r]] = true; adj[table[r] * Relief.Kinds + table[b]] = true; }
                    if (d >= 0 && table[d] != table[b]) { adj[table[b] * Relief.Kinds + table[d]] = true; adj[table[d] * Relief.Kinds + table[b]] = true; }
                }
            int reach = Math.Max(1, (int)Math.Round(Relief.BlendM / cm)) + 2, stride = Math.Max(1, n / 128);
            var rough = new double[Relief.Kinds];
            var swell = new double[Relief.Kinds];
            var count = new int[Relief.Kinds];
            const float Fine = 4f, Broad = 20f;
            float R(float px, float pz) => detail.Sample(px, pz) - detail.Smooth(px, pz);
            for (int y = reach; y < n - reach; y += stride)
                for (int x = reach; x < n - reach; x += stride)
                {
                    int i = y * n + x, b = Z(i);
                    if (b < 0 || detail.Amplitude(i) < 1f || detail.Outcrop(i) > ReliefRockMax) continue;
                    int k = table[b];
                    bool core = true;
                    for (int dy = -reach; dy <= reach && core; dy += reach)
                        for (int dx = -reach; dx <= reach && core; dx += reach)
                        {
                            int o = Z((y + dy) * n + x + dx);
                            core = o >= 0 && table[o] == k && detail.Amplitude((y + dy) * n + x + dx) > 0;
                        }
                    if (!core) continue;
                    float px = x * cm, pz = y * cm, c0 = R(px, pz);
                    rough[k] += 0.5 * (Math.Abs(R(px + Fine, pz) + R(px - Fine, pz) - 2 * c0) + Math.Abs(R(px, pz + Fine) + R(px, pz - Fine) - 2 * c0));
                    swell[k] += 0.5 * (Math.Abs(R(px + Broad, pz) + R(px - Broad, pz) - 2 * c0) + Math.Abs(R(px, pz + Broad) + R(px, pz - Broad) - 2 * c0));
                    count[k]++;
                }
            const int MinSamples = 64;
            for (int k1 = 0; k1 < Relief.Kinds; k1++)
                for (int k2 = k1 + 1; k2 < Relief.Kinds; k2++)
                {
                    if (!adj[k1 * Relief.Kinds + k2] || count[k1] < MinSamples || count[k2] < MinSamples) continue;
                    double r1 = rough[k1] / count[k1], r2 = rough[k2] / count[k2], s1 = swell[k1] / count[k1], s2 = swell[k2] / count[k2];
                    double rr = Math.Max(r1, r2) / Math.Max(1e-6, Math.Min(r1, r2)), sr = Math.Max(s1, s2) / Math.Max(1e-6, Math.Min(s1, s2));
                    if (rr < ReliefContrastMin && sr < ReliefContrastMin)
                        e.Add($"relief {Relief.Names[k1]} and {Relief.Names[k2]} look alike: roughness {r1:F3}/{r2:F3}, swell {s1:F3}/{s2:F3} ({count[k1]}/{count[k2]} samples)");
                }
        }

        static void CheckCliffFoot(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, List<string> e)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters, s = LatticeStepM;
            var h = w.Height;
            var ground = new DetailGround { Detail = detail };
            var none = new EditArray { Items = Array.Empty<FeatureEdit>() };
            int cliffs = 0;
            for (int i = n + 1; i < n * n - n - 1; i++)
            {
                int x = i % n;
                if (x == 0 || x == n - 1 || h[i] <= 0) continue;
                float gx = (h[i + 1] - h[i - 1]) / (2 * cm), gz = (h[i + n] - h[i - n]) / (2 * cm);
                if (gx * gx + gz * gz > CliffSlope * CliffSlope) cliffs++;
            }
            if (cliffs == 0) return;
            int stride = Math.Max(1, cliffs / CliffFeet), seen = 0;
            for (int i = n + 1; i < n * n - n - 1; i++)
            {
                int ix = i % n;
                if (ix == 0 || ix == n - 1 || h[i] <= 0) continue;
                float gx = (h[i + 1] - h[i - 1]) / (2 * cm), gz = (h[i + n] - h[i - n]) / (2 * cm), g2 = gx * gx + gz * gz;
                if (g2 <= CliffSlope * CliffSlope || seen++ % stride != 0) continue;
                float inv = 1f / (float)Math.Sqrt(g2), dx = -gx * inv, dz = -gz * inv;
                float fx = ix * cm, fz = i / n * cm;
                bool found = false;
                for (int t = 0; t < 200 && !found; t++, fx += 2f * dx, fz += 2f * dz)
                    found = BaseSlope(detail, fx, fz) < FootSlope;
                if (!found || !FootClear(w, detail, edits, fx, fz, -dz, dx)) continue;
                float px = fx + 0.5f * FootWalkM * dz, pz = fz - 0.5f * FootWalkM * dx, py = detail.Sample(px, pz);
                int steps = (int)(FootWalkM / WalkStride);
                float sx = -dz * WalkStride, sz = dx * WalkStride, fall = Walk.FallSpeed * WalkStride / 6f;
                for (int t = 0; t < steps; t++)
                {
                    float ox = px, oz = pz;
                    Walk.Step(ground, none, s, ref px, ref py, ref pz, sx, sz, fall);
                    if (Math.Abs(px - ox - sx) > 1e-3f || Math.Abs(pz - oz - sz) > 1e-3f) { e.Add($"walker at the cliff foot near {fx:F0},{fz:F0} is stopped at {px:F0},{py:F0},{pz:F0}"); return; }
                }
            }
        }

        static float BaseSlope(TerrainDetail d, float x, float z)
        {
            const float r = 2f;
            float gx = (d.Smooth(x + r, z) - d.Smooth(x - r, z)) / (2 * r), gz = (d.Smooth(x, z + r) - d.Smooth(x, z - r)) / (2 * r);
            return (float)Math.Sqrt(gx * gx + gz * gz);
        }

        static bool FootClear(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, float fx, float fz, float ux, float uz)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters, half = 0.5f * FootWalkM;
            for (float t = -half - 2f; t <= half + 2f; t += 1f)
            {
                float x = fx + ux * t, z = fz + uz * t;
                if (x < cm || z < cm || x > (n - 2) * cm || z > (n - 2) * cm) return false;
                int cell = NearField.CellOf(x, z, cm, n);
                if (w.Sea[cell] || (w.Water != null && w.Water.Lake(cell) >= 0)) return false;
                if (detail.Cells.HasPiece(cell) || detail.OutcropAt(x, z) > ReliefRockMax) return false;
                if (BaseSlope(detail, x, z) > FootSlope + 0.1f) return false;
                foreach (var f in edits)
                    if (x >= f.MinX - 2f && x <= f.MaxX + 2f && z >= f.MinZ - 2f && z <= f.MaxZ + 2f) return false;
            }
            return true;
        }

        static void CheckSketch(GeneratedWorld w, List<string> e)
        {
            int n = w.Config.Size;
            var s = w.Sketch;
            var hy = w.Water;

            var island = Components(n, w.Sea.Dense());
            for (int k = 0; k < s.Landmasses.Count; k++)
            {
                var m = s.Landmasses[k];
                int a = island[(int)m.Y * n + (int)m.X];
                if (a < 0) { e.Add($"landmass {k} centre is sea"); continue; }
                for (int j = 0; j < k; j++)
                {
                    var o = s.Landmasses[j];
                    if (island[(int)o.Y * n + (int)o.X] == a) e.Add($"landmasses {j} and {k} are joined");
                }
            }
            CheckShores(w, island, e);
            CheckBeachShelf(w, e);
            var offshore = Erosion.Offshore(n, w.Sea.Dense());
            CheckBeachTerrace(w, offshore, e);
            CheckBeachRipple(w, offshore, e);
            if (s.Landmasses.Count > 1)
            {
                int a = island[(int)s.Landmasses[0].Y * n + (int)s.Landmasses[0].X];
                var notA = new bool[n * n];
                for (int i = 0; i < n * n; i++) notA[i] = a < 0 || island[i] != a;
                var dist = WorldSketch.CoastDistance(n, notA);
                float min = w.Config.ChannelFraction * n - WorldSketch.LandmarkPadCells - 1;
                for (int k = 1; k < s.Landmasses.Count; k++)
                {
                    var m = s.Landmasses[k];
                    int b = island[(int)m.Y * n + (int)m.X];
                    if (b < 0 || b == a) continue;
                    float gap = float.MaxValue;
                    for (int i = 0; i < n * n; i++) if (island[i] == b) gap = Math.Min(gap, dist[i]);
                    if (gap < min) e.Add($"channel between landmasses 0 and {k} is {gap:F0} cells");
                }
            }

            for (int k = 0; k < s.Corridors.Count; k++)
            {
                var cor = s.Corridors[k];
                float total = 0;
                for (int p = 1; p < cor.X.Length; p++) total += Length(cor, p);
                int samples = 0, near = 0; float along = 0;
                for (int p = 1; p < cor.X.Length; p++)
                {
                    float len = Length(cor, p);
                    for (float t = 0; t < len; t += 1f)
                    {
                        float pos = along + t;
                        if (pos < 0.25f * total) continue;
                        float x = cor.X[p - 1] + (cor.X[p] - cor.X[p - 1]) * t / len;
                        float y = cor.Y[p - 1] + (cor.Y[p] - cor.Y[p - 1]) * t / len;
                        int cx = (int)x, cy = (int)y;
                        if (cx < 0 || cy < 0 || cx >= n || cy >= n || w.Sea[cy * n + cx]) continue;
                        samples++;
                        if (WaterWithin(n, hy, w.Sea, cx, cy, (int)Math.Ceiling(cor.Width))) near++;
                    }
                    along += len;
                }
                if (samples > 0 && near < CorridorFollowShare * samples)
                    e.Add($"corridor {k}: river follows only {near} of {samples} points");
            }

            if (w.Biome != null)
                foreach (var r in s.Regions)
                {
                    if (Array.IndexOf(w.BiomeIds, r.Biome) < 0) { e.Add($"region biome {r.Biome} is not in the content"); continue; }
                    int bad = 0, total = 0;
                    for (int y = Math.Max(0, (int)(r.Y - r.Radius)); y < Math.Min(n, (int)(r.Y + r.Radius) + 1); y++)
                        for (int x = Math.Max(0, (int)(r.X - r.Radius)); x < Math.Min(n, (int)(r.X + r.Radius) + 1); x++)
                        {
                            int i = y * n + x;
                            float dx = x - r.X, dy = y - r.Y;
                            if (w.Sea[i] || hy.Lake(i) >= 0 || dx * dx + dy * dy > Biomes.RegionCore * Biomes.RegionCore * r.Radius * r.Radius) continue;
                            total++;
                            if (w.Biome[i] < 0 || w.BiomeIds[w.Biome[i]] != r.Biome) bad++;
                        }
                    if (bad > 0) e.Add($"region {r.Biome}: {bad} of {total} core cells have another biome");
                }

            for (int k = 0; w.Config.DugLakes && k < s.Lakes.Count; k++)
                if (hy.Lake((int)s.Lakes[k].Y * n + (int)s.Lakes[k].X) < 0) e.Add($"sketched lake {k} is dry");

            for (int k = 0; k < s.Landmarks.Count; k++)
            {
                var l = s.Landmarks[k];
                int i = (int)l.Y * n + (int)l.X;
                if (w.Sea[i]) e.Add($"landmark {k} ({l.Kind}) is in the sea");
                else if (hy.Lake(i) >= 0) e.Add($"landmark {k} ({l.Kind}) is under lake {hy.Lake(i)}");
            }
        }

        public static void CheckShores(GeneratedWorld w, int[] island, List<string> e)
        {
            int n = w.Config.Size, need = Math.Max(3, n / 40);
            float beachMax = Erosion.MinLandHeight + 2.5f + w.Config.BeachGrade * w.Config.CellMeters, beachReach = CliffBeachM + w.Config.CellMeters;
            int beaches = 0, shores = 0;
            for (int k = 0; k < w.Sketch.Landmasses.Count; k++)
            {
                var m = w.Sketch.Landmasses[k];
                int a = island[(int)m.Y * n + (int)m.X];
                if (a < 0) continue;
                int cliff = 0, beach = 0, shore = 0;
                for (int y = 1; y < n - 1; y++)
                    for (int x = 1; x < n - 1; x++)
                    {
                        int i = y * n + x;
                        if (island[i] != a) continue;
                        bool coast = false, shallow = true, foot = false;
                        for (int d = 0; d < 8; d++)
                        {
                            int j = (y + Grid.DY[d]) * n + x + Grid.DX[d];
                            if (!w.Sea[j])
                            {
                                foot |= w.Height[j] <= beachMax && w.SeaDistanceM(j) < beachReach;
                                continue;
                            }
                            coast = true;
                            if (w.Height[j] < -BeachMaxDepth) shallow = false;
                        }
                        if ((coast || foot) && w.Height[i] >= CliffMinRise) cliff++;
                        if (!coast) continue;
                        shore++;
                        if (w.Height[i] <= beachMax && shallow) beach++;
                    }
                if (cliff < need) e.Add($"landmass {k} has {cliff} cliff cells");
                if (beach < need) e.Add($"landmass {k} has {beach} beach cells");
                beaches += beach;
                shores += shore;
            }
            if (w.Config.CellMeters <= TerraceMeters && beaches < LowCoastShare * shores) e.Add($"world coast is {100f * beaches / Math.Max(1, shores):F0}% low beach of {shores} cells");
        }

        static void CheckBeachShelf(GeneratedWorld w, List<string> e)
        {
            int n = w.Config.Size, pairs = 0, flat = 0;
            for (int y = 2; y < n - 2; y++)
                for (int x = 2; x < n - 2; x++)
                {
                    int i = y * n + x;
                    if (!w.Sea[i] || TouchesLand(w, n, i, 0)) continue;
                    for (int d = 0; d < 8; d++)
                    {
                        int j = i + Grid.DY[d] * n + Grid.DX[d];
                        if (!w.Sea[j] || !TouchesLand(w, n, j, 0.5f)) continue;
                        pairs++;
                        if (w.Height[i] > w.Height[j] - BeachShelfStep) flat++;
                        break;
                    }
                }
            if (pairs > 0 && flat > pairs * BeachShelfShare) e.Add($"beach seabed is flat beside the shore at {flat} of {pairs} cells");
        }

        public static void CheckBeachTerrace(GeneratedWorld w, float[] offshore, List<string> e)
        {
            var c = w.Config;
            int n = c.Size, cells = 0, flat = 0;
            for (int i = 0; i < n * n; i++)
            {
                if (!w.Sea[i] || w.Sketch.Beach[i] < 0.5f || offshore[i] < 2 || offshore[i] > 20) continue;
                cells++;
                float floor = -1 - TerraceDepthM * (1 - (float)FMath.Exp(-offshore[i] * c.CellMeters / TerraceMeters));
                if (w.Height[i] > Math.Max(floor - 0.005f, Erosion.WaveBase(c, offshore[i] * c.CellMeters))) flat++;
            }
            if (cells > 0 && flat > cells * BeachTerraceShare) e.Add($"beach seabed sits on the -1 m terrace at {flat} of {cells} near-shore cells");
        }

        static float Alternation(float[] h, int i, int step)
        {
            float a = h[i - 2 * step] + h[i] - 2 * h[i - step], b = h[i - step] + h[i + step] - 2 * h[i], c = h[i] + h[i + 2 * step] - 2 * h[i + step];
            if (a * b >= 0 || b * c >= 0) return 0;
            return Math.Min(Math.Abs(b), Math.Min(Math.Abs(a), Math.Abs(c)));
        }

        static void CheckBeachRipple(GeneratedWorld w, float[] offshore, List<string> e)
        {
            int n = w.Config.Size, cells = 0, bent = 0;
            var h = w.Height;
            for (int y = 2; y < n - 2; y++)
                for (int x = 2; x < n - 2; x++)
                {
                    int i = y * n + x;
                    if (!w.Sea[i] || w.Sketch.Beach[i] < 0.5f || offshore[i] < 4 || offshore[i] > 20) continue;
                    cells++;
                    if (Math.Max(Alternation(h, i, 1), Alternation(h, i, n)) > BeachRippleBend) bent++;
                }
            if (cells > 0 && bent > cells * BeachRippleShare) e.Add($"beach seabed ripples along grid lines at {bent} of {cells} near-shore cells");
        }

        static bool TouchesLand(GeneratedWorld w, int n, int i, float beach)
        {
            for (int d = 0; d < 8; d++)
            {
                int j = i + Grid.DY[d] * n + Grid.DX[d];
                if (!w.Sea[j] && w.Sketch.Beach[j] >= beach) return true;
            }
            return false;
        }

        static float Length(CorridorSketch c, int p)
        {
            float dx = c.X[p] - c.X[p - 1], dy = c.Y[p] - c.Y[p - 1];
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        static bool WaterWithin(int n, Hydrology hy, CellBits sea, int cx, int cy, int r)
        {
            for (int y = Math.Max(0, cy - r); y <= Math.Min(n - 1, cy + r); y++)
                for (int x = Math.Max(0, cx - r); x <= Math.Min(n - 1, cx + r); x++)
                {
                    int i = y * n + x;
                    if ((x - cx) * (x - cx) + (y - cy) * (y - cy) > r * r) continue;
                    if (hy.River(i) || hy.Lake(i) >= 0) return true;
                }
            return false;
        }

        static int[] Components(int n, bool[] sea)
        {
            var id = new int[n * n];
            for (int i = 0; i < id.Length; i++) id[i] = -1;
            var queue = new List<int>();
            int next = 0;
            for (int s = 0; s < n * n; s++)
            {
                if (sea[s] || id[s] >= 0) continue;
                queue.Clear(); queue.Add(s); id[s] = next;
                for (int q = 0; q < queue.Count; q++)
                {
                    int i = queue[q], x = i % n, y = i / n;
                    if (x > 0 && !sea[i - 1] && id[i - 1] < 0) { id[i - 1] = next; queue.Add(i - 1); }
                    if (x < n - 1 && !sea[i + 1] && id[i + 1] < 0) { id[i + 1] = next; queue.Add(i + 1); }
                    if (y > 0 && !sea[i - n] && id[i - n] < 0) { id[i - n] = next; queue.Add(i - n); }
                    if (y < n - 1 && !sea[i + n] && id[i + n] < 0) { id[i + n] = next; queue.Add(i + n); }
                }
                next++;
            }
            return id;
        }
    }
}
