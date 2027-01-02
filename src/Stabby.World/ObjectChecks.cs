using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;

namespace Stabby.World
{
    public static partial class WorldChecks
    {
        public const int ObjectCheckChunks = 4, FreshLinkChunks = 2;

        static void CheckObjects(GeneratedWorld w, TerrainDetail detail, EditGrid grid, ObjectField field, bool baked, List<string> e)
        {
            var edits = grid.Edits;
            int across = field.ChunksAcross;
            float span = field.ChunkMeters;
            List<float[]> segs = null;
            List<int>[] bed = null;
            float[] bogs = null, sands = null;
            Workers.Invoke(() => bed = RiverBedCells(w, out segs), () => bogs = field.BogPools(), () => sands = field.QuicksandPools());
            var picked = ObjectChunks(w, edits, bogs, sands, across, span);
            if (picked.Count == 0) return;
            var placed = new ObjectInstance[picked.Count][];
            var found = new List<KeyValuePair<int, string>>[picked.Count];
            int c0 = picked[0], cx0 = c0 % across, cz0 = c0 / across;
            var fresh = new string[5];
            ObjectInstance[] same = null, solid = null;
            ColumnRegion alone = null;
            var rebuilt = field.Fresh();
            Workers.Invoke(
                () => fresh[3] = FreshLinkFault(field, rebuilt, edits, span),
                () => fresh[4] = baked ? null : PlanFault(field, new ObjectField(w, detail, edits, w.Objects, field.Discoveries())),
                () => same = rebuilt.Place(cx0, cz0),
                () => solid = rebuilt.Place(cx0, cz0, true),
                () => alone = ColumnRegion.Build(rebuilt, c0),
                () => Workers.For(0, picked.Count, k =>
                {
                    placed[k] = field.Chunk(picked[k] % across, picked[k] / across);
                    found[k] = ObjectFaults(w, detail, grid, field, bed, segs, bogs, sands, picked[k], placed[k]);
                }));
            var a0 = placed[0];
            if (!SameObjects(a0, same)) fresh[0] = $"objects in chunk {cx0},{cz0} differ between runs";
            if (!SolidIdsMatch(a0, solid)) fresh[1] = $"object ids in chunk {cx0},{cz0} change when only solid objects are placed";
            string fault = RegionFault(field, alone, a0, c0);
            if (fault != null) fresh[2] = $"collision region {cx0},{cz0} {fault}";
            foreach (var f in fresh) if (f != null) { e.Add(f); return; }
            var anchored = new Dictionary<ulong, int>();
            for (int k = 0; k < placed.Length; k++)
                foreach (var o in placed[k])
                    if (ObjectIds.IsAnchor(o.Id) && !anchored.TryAdd(o.Id, picked[k]) && anchored[o.Id] != picked[k]) { e.Add($"anchor {o.Id:x} appears in chunks {anchored[o.Id]} and {picked[k]}"); return; }
            var seen = new HashSet<int>();
            foreach (var list in found)
                foreach (var f in list)
                    if (f.Key < 0 || seen.Add(f.Key)) e.Add(f.Value);
        }

        public static string PlanFault(ObjectField field, ObjectField again)
        {
            TownPlan[] kept = field.TownPlans(), planned = again.TownPlans();
            if (kept.Length != planned.Length) return $"{planned.Length} towns are planned from the placed edits, the world holds {kept.Length}";
            for (int k = 0; k < kept.Length; k++)
                if ((Moved(field, kept[k].Members, planned[k].Members) ?? Moved(field, kept[k].Works, planned[k].Works)) is string moved)
                    return $"town at {kept[k].X:F0},{kept[k].Z:F0} is planned differently from the placed edits: {moved}";
            return field.Roads().SequenceEqual(again.Roads()) ? null : "roads are planned differently from the placed edits";
        }

        static string Moved(ObjectField f, List<ObjectInstance> kept, List<ObjectInstance> again)
        {
            for (int k = 0; k < Math.Min(kept.Count, again.Count); k++)
                if (!SameObjects(new[] { kept[k] }, new[] { again[k] }))
                    return $"{f.Library.Objects[kept[k].Def].Id} at {kept[k].X:F1},{kept[k].Y:F2},{kept[k].Z:F1} becomes {f.Library.Objects[again[k].Def].Id} at {again[k].X:F1},{again[k].Y:F2},{again[k].Z:F1}";
            return kept.Count == again.Count ? null : $"{kept.Count} objects become {again.Count}";
        }

        public static string FreshLinkFault(ObjectField field, ObjectField fresh, FeatureEdit[] edits, float span, int limit = FreshLinkChunks)
        {
            int across = field.ChunksAcross;
            var chunks = new List<int>();
            foreach (var f in edits)
            {
                if (!f.Link) continue;
                int cx = Math.Max(0, Math.Min(across - 1, (int)(0.5f * (f.MinX + f.MaxX) / span))), cz = Math.Max(0, Math.Min(across - 1, (int)(0.5f * (f.MinZ + f.MaxZ) / span)));
                if (chunks.Contains(cz * across + cx)) continue;
                chunks.Add(cz * across + cx);
                if (chunks.Count >= limit) break;
            }
            var kept = new ObjectInstance[chunks.Count][];
            var rebuilt = new ObjectInstance[chunks.Count][];
            Workers.For(0, 2 * chunks.Count, j =>
            {
                int k = j >> 1, c = chunks[k];
                if ((j & 1) == 0) kept[k] = field.Chunk(c % across, c / across);
                else rebuilt[k] = fresh.Place(c % across, c / across);
            });
            for (int k = 0; k < chunks.Count; k++)
                if (!SameObjects(kept[k], rebuilt[k])) return $"rebuilt object field differs in dungeon link chunk {chunks[k] % across},{chunks[k] / across}";
            return null;
        }

        static List<KeyValuePair<int, string>> ObjectFaults(GeneratedWorld w, TerrainDetail detail, EditGrid grid, ObjectField field, List<int>[] bed, List<float[]> segs, float[] bogs, float[] sands, int c, ObjectInstance[] a)
        {
            var edits = grid.Edits;
            var ids = new List<int>();
            int n = w.Config.Size, across = field.ChunksAcross, cx = c % across, cz = c / across;
            float cm = w.Config.CellMeters, span = field.ChunkMeters;
            var found = new List<KeyValuePair<int, string>>();
            var seen = new bool[14];
            var idFaults = new List<string>();
            CheckObjectIds(field, a, c, idFaults);
            foreach (var m in idFaults) found.Add(new KeyValuePair<int, string>(-1, m));
            var contacts = new List<ObjectColumn>();
            foreach (var o in a)
            {
                var def = w.Objects.Objects[o.Def];
                float r = field.Footprint(o.Def) * o.Size;
                string At() => $"{def.Id} at {o.X:F0},{o.Z:F0}";
                void Fail(int kind, string message) { seen[kind] = true; found.Add(new KeyValuePair<int, string>(kind, At() + message)); }
                if (!seen[0] && (o.X < cx * span || o.X >= (cx + 1) * span || o.Z < cz * span || o.Z >= (cz + 1) * span)) Fail(0, " lies outside its chunk");
                int gx = Math.Min(n - 1, (int)(o.X / cm + 0.5f)), gz = Math.Min(n - 1, (int)(o.Z / cm + 0.5f)), i = gz * n + gx;
                float ground = ObjectField.GroundAt(detail, cm, o.X, o.Z), cenoteFoot = 0f;
                if (!ObjectField.IsCave(def) && !ObjectPart.Spans(def.Parts[0].Shape) && def.Parts[0].Shape != ObjectPart.PadWork && def.Parts[0].Shape != ObjectPart.RoadStair && def.Parts[0].Shape != ObjectPart.GradeStep)
                {
                    bool wall = field.IsTownWall(o.Def);
                    if (!seen[1] && (wall ? field.InWater(o.X, o.Z) : w.Sea[i])) Fail(1, wall ? " stands in water" : " stands in the sea");
                    int lake = w.Water.Lake(i), site = def.Placement.Bank == null ? -1 : BankSites.Of(def.Placement.Bank);
                    if (!seen[2] && !wall && site < 0 && (lake >= 0 || (lake = NearLake(w, gx, gz, ground)) >= 0)) Fail(2, $" stands in lake {lake}");
                    if (!seen[3] && !wall && site < 0 && OnBed(bed, segs, i, o.X, o.Z, 0.5f * r)) Fail(3, " lies on a river bed");
                    if (!seen[9] && site >= 0 && !OnBank(w, detail, site, o.X, o.Z, ground)) Fail(9, " is off its river or lake bank");
                    if (!seen[13] && !field.Rooted(o.Def, o.X, o.Z, ground)) Fail(13, " roots where the water washes the ground");
                    bool oasis = def.Placement.Oasis != null, cenote = def.Placement.PerCenote > 0 && field.CenoteFoot(o.X, o.Z, out cenoteFoot);
                    if (!seen[4] && !oasis)
                    {
                        grid.Near(o.X - 0.5f * r, o.Z - 0.5f * r, o.X + 0.5f * r, o.Z + 0.5f * r, ids);
                        if (def.Placement.Discovery > 0) ids.RemoveAll(f => edits[f].Shape == FeatureEdit.Spring || (def.Placement.Discovery == ObjectField.WolfDen && edits[f].Shape == FeatureEdit.Boulder));
                        if (field.IsRingWall(o.Def)) ids.RemoveAll(f => edits[f].Footprinted);
                        if (field.IsEdgeScree(o)) ids.RemoveAll(f => edits[f].Shape == FeatureEdit.Scar);
                        ids.RemoveAll(f => edits[f].Link || edits[f].Shape == FeatureEdit.Pad || edits[f].Shape == FeatureEdit.Trail || (cenote && edits[f].Shape == FeatureEdit.Cenote) || (edits[f].Shape == FeatureEdit.Vault && (def.Placement.Discovery > 0 || ground > edits[f].MaxY)));
                        if (ids.Count > 0) Fail(4, " sits inside a feature edit");
                    }
                    for (int k = 0; k < bogs.Length && !seen[11]; k += ObjectField.BogStride)
                    {
                        float bx = o.X - bogs[k], bz = o.Z - bogs[k + 1], reach = ObjectField.BogMargin(bogs[k + 2]) + 0.5f * r;
                        if (bx * bx + bz * bz < reach * reach) Fail(11, $" stands in the bog margin at {bogs[k]:F0},{bogs[k + 1]:F0}");
                    }
                    for (int k = 0; k < sands.Length && !seen[12]; k += ObjectField.BogStride)
                    {
                        float bx = o.X - sands[k], bz = o.Z - sands[k + 1], reach = ObjectField.BogMargin(sands[k + 2]) + 0.5f * r;
                        if (bx * bx + bz * bz < reach * reach) Fail(12, $" stands in the quicksand margin at {sands[k]:F0},{sands[k + 1]:F0}");
                    }
                    float foot = field.IsTownGate(o.Def) ? ground : field.BenchGround(o.X, o.Z, ground);
                    if (oasis) foot = field.OasisFoot(o.X, o.Z);
                    if (cenote) foot = cenoteFoot;
                    bool scree = field.IsEdgeScree(o);
                    if (scree) foot = field.EdgeGround(o.X, o.Z);
                    if (ObjectPart.IsDungeon(def.Parts[0].Shape)) ObjectField.SeatRange(detail, cm, ObjectField.Seats(def), o, out foot, out _);
                    float plot = 0f;
                    bool levelled = (field.OnPad(o.Def) || field.IsTownWall(o.Def) || field.IsCrop(o.Def)) && field.OnPlot(o.X, o.Z, out plot);
                    if (levelled) foot = plot;
                    if (!seen[5] && (o.Y > foot + 0.05f || o.Y < foot - o.Size)) Fail(5, $" is not grounded ({o.Y:F2} vs ground {foot:F2})");
                    if (scree && !seen[5] && field.OnStep(o.X, o.Z, def.FootprintRadius() * o.Size - 0.02f)) Fail(5, " lies on a road step");
                    if (scree && !seen[5] && field.OnCutFace(o)) Fail(5, " lies on a cut face");
                    if (!seen[8] && !oasis && !cenote && !scree && !levelled)
                    {
                        float sg = ObjectField.SlopeStepM, sx = (ObjectField.GroundAt(detail, cm, o.X + sg, o.Z) - ObjectField.GroundAt(detail, cm, o.X - sg, o.Z)) / (2 * sg);
                        float sz = (ObjectField.GroundAt(detail, cm, o.X, o.Z + sg) - ObjectField.GroundAt(detail, cm, o.X, o.Z - sg)) / (2 * sg), slope = (float)Math.Sqrt(sx * sx + sz * sz);
                        if (slope < def.Placement.SlopeMin - 1e-3f || slope > def.Placement.SlopeMax + 1e-3f) Fail(8, $" stands on slope {slope:F2} outside {def.Placement.SlopeMin:F2}-{def.Placement.SlopeMax:F2}");
                    }
                    if (!seen[7])
                    {
                        string seat = SeatFault(w, detail, field, o);
                        if (seat != null) Fail(7, seat);
                    }
                    if (!seen[12])
                    {
                        float pit = ObjectField.PitFloat(w.Objects, detail, cm, o);
                        if (pit > 0) Fail(12, $" root pit floats {pit:F2} m past its skirt");
                    }
                    var biomes = def.Placement.Biomes;
                    if (!seen[6] && biomes.Count > 0)
                    {
                        int ob = BiomeBorder.At(w, o.X, o.Z);
                        if (ob < 0 || !biomes.Contains(w.BiomeIds[ob])) Fail(6, " is outside its biomes");
                    }
                }
                if (!seen[10])
                {
                    string loose = field.ContactFault(o, contacts);
                    if (loose != null) Fail(10, loose);
                }
            }
            return found;
        }

        public const int SiteCheckLimit = 6;

        sealed class DecodedChunks
        {
            readonly ObjectField field;
            readonly Dictionary<int, ObjectInstance[]> seen = new Dictionary<int, ObjectInstance[]>();

            readonly bool nearRoads;

            public DecodedChunks(ObjectField field, bool nearRoads = false) { this.field = field; this.nearRoads = nearRoads; }

            ObjectInstance[] Load(int cx, int cz) => nearRoads ? field.ChunkNearRoads(cx, cz) : field.Chunk(cx, cz);

            public ObjectInstance[] Get(int cx, int cz)
            {
                int c = cz * field.ChunksAcross + cx;
                if (!seen.TryGetValue(c, out var o)) seen[c] = o = Load(cx, cz);
                return o;
            }

            public void Warm(List<int> chunks)
            {
                int across = field.ChunksAcross;
                var got = new ObjectInstance[chunks.Count][];
                Workers.For(0, chunks.Count, k => got[k] = Load(chunks[k] % across, chunks[k] / across));
                for (int k = 0; k < chunks.Count; k++) seen[chunks[k]] = got[k];
            }
        }

        static void CheckSites(GeneratedWorld w, TerrainDetail detail, EditGrid grid, ObjectField field, List<string> e)
        {
            int across = field.ChunksAcross, checkedSites = 0;
            float span = field.ChunkMeters;
            var columns = new List<ObjectColumn>();
            var decoded = new DecodedChunks(field);
            for (int c = 0; c < across * across && checkedSites < SiteCheckLimit; c++)
                foreach (var s in field.Sites(c % across, c / across))
                {
                    if (checkedSites++ >= SiteCheckLimit) break;
                    string at = $"{w.Objects.Objects[s.Def].Id} at {s.X:F0},{s.Z:F0}";
                    float reach = 2 * s.Size;
                    bool den = w.Objects.Objects[s.Def].Placement.Discovery == ObjectField.WolfDen;
                    foreach (var f in grid.Edits)
                        if (f.Shape == FeatureEdit.Boulder && !(den && field.LeansOn(s, f)) && field.SiteGap(s, 0.5f * (f.MinX + f.MaxX), 0.5f * (f.MinZ + f.MaxZ)) < f.R) { e.Add($"boulder edit sits inside {at}"); return; }
                    int x0 = Math.Max(0, (int)((s.X - reach) / span)), x1 = Math.Min(across - 1, (int)((s.X + reach) / span));
                    int z0 = Math.Max(0, (int)((s.Z - reach) / span)), z1 = Math.Min(across - 1, (int)((s.Z + reach) / span));
                    for (int cz = z0; cz <= z1; cz++)
                        for (int cx = x0; cx <= x1; cx++)
                            foreach (var o in decoded.Get(cx, cz))
                            {
                                if (field.IsSite(o.Def) || w.Objects.Objects[o.Def].Kind == ObjectLibrary.Structure) continue;
                                columns.Clear();
                                field.ColumnsOf(o, columns);
                                foreach (var col in columns)
                                    if (field.SiteGap(s, col.X, col.Z) < col.R) { e.Add($"{w.Objects.Objects[o.Def].Id} at {o.X:F0},{o.Z:F0} has a column inside {at}"); return; }
                            }
                }
        }

        public const string WorkKey = "work planned ", WorkPlacedKey = "work placed ";

        static string WorkName(List<ObjectDef> defs, in ObjectInstance o) => defs[o.Def].Parts[0].Shape == ObjectPart.TownLandmark && Structures.LandmarkKindOf(o.Variant) == Structures.Lighthouse ? "lighthouse" : defs[o.Def].Id;

        public static void TallyLandmarks(GeneratedWorld w, ObjectField field, IDictionary<string, int> tally)
        {
            int mark = w.Objects.Objects.FindIndex(d => d.Id == "town-landmark");
            void Add(string key, int v) { tally.TryGetValue(key, out int old); tally[key] = old + v; }
            foreach (var p in field.TownPlans())
            {
                bool lit = p.Works.Exists(o => o.Def == mark && !field.Unpadded(o) && Structures.LandmarkKindOf(o.Variant) == Structures.Lighthouse);
                if (p.Resource == TownPlan.Coast) { Add("lighthouse towns", 1); Add("lighthouses", lit ? 1 : 0); }
                foreach (var o in p.Works) { Add(WorkKey + WorkName(w.Objects.Objects, o), 1); Add(WorkPlacedKey + WorkName(w.Objects.Objects, o), field.Unpadded(o) ? 0 : 1); }
                Add("towns", 1);
                if (p.Members.Count == 0) continue;
                Add("towns irregular", p.Edge.Max() - p.Edge.Min() >= TownIrregular * p.Radius ? 1 : 0);
                Add("towns outline/hull area x100", (int)Math.Round(100 * TownAreaRatio(field, p)));
                Add(p.Members.Exists(m => field.IsTownWall(m.Def) && !field.IsYardWall(m.Def)) ? "towns ring walled" : "towns unwalled", 1);
                Add("towns asking a wall", p.WallAsked ? 1 : 0);
                Add("towns missing a wall", p.WallAsked && p.GateM <= 0f ? 1 : 0);
            }
        }

        public const string FoundKey = "found ";
        public const float HighPeakM = 600f, HallPoolM = 60f;

        static void TallyFound(IDictionary<string, int> tally, string what, bool found)
        {
            tally.TryGetValue(FoundKey + what, out int seeds);
            tally[FoundKey + what] = seeds + (found ? 1 : 0);
        }

        public static void TallyFeatures(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, CaveGraph[] caves, RoadSegment[] roads, ObjectField field, IDictionary<string, int> tally)
        {
            void Add(string what, bool found) => TallyFound(tally, what, found);
            var finds = new HashSet<int>();
            foreach (var o in field.Discoveries()) finds.Add(w.Objects.Objects[o.Def].Placement.Discovery);
            foreach (var m in Landmarks.All) if (m.Id > 0 && w.Objects.Objects.Any(d => d.Placement.Discovery == m.Id)) Add(m.Name, finds.Contains(m.Id));
            var shapes = new HashSet<int>();
            foreach (var x in edits) shapes.Add(x.Shape);
            for (int s = 0; s < FeatureEdit.Shapes; s++) if (FeatureEdit.ShapeNames[s] != "") Add(FeatureEdit.ShapeNames[s], shapes.Contains(s));

            var classes = new HashSet<string>();
            foreach (var g in caves) classes.Add(g.Class);
            if (w.Caves != null) foreach (var c in w.Caves.Classes) Add(c.Id + " cave", classes.Contains(c.Id));
            Add("ice cave", caves.Any(g => g.Ice));
            Add("obsidian cave", caves.Any(g => g.Obsidian));
            Add("road tunnel", roads != null && roads.Any(s => s.Kind == RoadSegment.Tunnel));
            var brooks = CaveBrooks.Build(w, detail, edits, caves);
            Add("cave fall", brooks.Any(b => b.End == CaveBrook.Plunge));
            Add("cave sink", brooks.Any(b => b.End == CaveBrook.Sink));
            var pools = field.CavePools();
            Add("cave pool", pools.Any(p => !field.LavaPool(p)));
            Add("cave lava pool", pools.Any(field.LavaPool));
            Add("hall pool", pools.Any(p => caves.Any(g => g.Nodes.Exists(n => n.Hall && (n.X - p.X) * (n.X - p.X) + (n.Z - p.Z) * (n.Z - p.Z) < HallPoolM * HallPoolM))));
            bool lit = false;
            for (int i = 0; i < field.CaveLightCount && !lit; i++) lit = field.CaveLightAt(i, out _);
            Add("cave light", lit);

            var towns = field.TownPlans();
            for (int k = 0; k < TownPlan.Resources.Length; k++) Add(TownPlan.Resources[k] + " town", towns.Any(p => p.Resource == k));
            Add("harbour town", towns.Any(p => Array.IndexOf(p.QuarterRoles, TownDistrict.Harbour) >= 0));
            Add("craft quarter", towns.Any(p => Array.IndexOf(p.QuarterRoles, TownDistrict.Craft) >= 0));
            Add("town rows", towns.Any(p => p.Members.Exists(m => field.IsRowHouse(m.Def))));
            Add("windmill", towns.Any(p => p.Works.Exists(o => o.Def == field.TownWindmill)));
            Add("animal gin", towns.Any(p => p.Works.Exists(o => o.Def == field.TownGin)));
            Add("toll house", field.TollHouses().Length > 0);

            Add("bog pool", field.BogPools().Length > 0);
            Add("quicksand", field.QuicksandPools().Length > 0);
            Add("oasis", field.OasisPools().Length > 0);
            Add("river delta", w.Water.Deltas.Count > 0);
            Add("split fall", w.Water.Rivers.Exists(r => r.Falls.Exists(f => Hydrology.LipRuns(f).Count >= 4)));
            Add("moraine", w.Sketch.Moraines.Count > 0);
            Add("fresh lava", w.Erupted != null && w.Erupted.Exists(x => x.Fresh));
            Add("old lava", w.Erupted != null && w.Erupted.Exists(x => !x.Fresh));
            float peak = 0;
            for (int i = 0; i < w.Height.Length; i++) peak = Math.Max(peak, w.Height[i]);
            Add("peak above 600 m", peak > HighPeakM);
        }

        public static void TallyMines(GeneratedWorld w, ObjectField field, IDictionary<string, int> tally)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters, r = ObjectField.TrailMouthM + 0.05f;
            var segs = field.Roads();
            var land = new int[n * n];
            var queue = new Queue<int>();
            bool Dry(int i) => !w.Sea[i] && w.Water.Lake(i) < 0;
            int Cell(float x, float z) => Math.Max(0, Math.Min(n - 1, (int)(z / cm + 0.5f))) * n + Math.Max(0, Math.Min(n - 1, (int)(x / cm + 0.5f)));
            void Fill(int i, int id)
            {
                if (!Dry(i) || land[i] != 0) return;
                land[i] = id; queue.Enqueue(i);
                while (queue.Count > 0)
                {
                    int k = queue.Dequeue(), x = k % n;
                    if (x > 0 && Dry(k - 1) && land[k - 1] == 0) { land[k - 1] = id; queue.Enqueue(k - 1); }
                    if (x < n - 1 && Dry(k + 1) && land[k + 1] == 0) { land[k + 1] = id; queue.Enqueue(k + 1); }
                    if (k >= n && Dry(k - n) && land[k - n] == 0) { land[k - n] = id; queue.Enqueue(k - n); }
                    if (k < n * (n - 1) && Dry(k + n) && land[k + n] == 0) { land[k + n] = id; queue.Enqueue(k + n); }
                }
            }
            var mouths = field.MineMouths();
            for (int m = 0; m < mouths.Count; m++) Fill(Cell(mouths[m].x, mouths[m].z), m + 1);
            var served = new HashSet<int>();
            foreach (var s in segs)
            {
                if (ObjectField.IsTrail(s)) continue;
                served.Add(land[Cell(s.X0, s.Z0)]);
                served.Add(land[Cell(s.X1, s.Z1)]);
            }
            foreach (var p in field.TownPlans()) served.Add(land[Cell(p.X, p.Z)]);
            int linked = 0, cut = 0;
            foreach (var (mx, mz, _, _) in mouths)
            {
                bool hit = false;
                foreach (var s in segs)
                    if (ObjectField.IsTrail(s) && ((s.X0 - mx) * (s.X0 - mx) + (s.Z0 - mz) * (s.Z0 - mz) <= r * r || (s.X1 - mx) * (s.X1 - mx) + (s.Z1 - mz) * (s.Z1 - mz) <= r * r)) { hit = true; break; }
                if (hit) linked++;
                else if (!served.Contains(land[Cell(mx, mz)])) cut++;
            }
            tally.TryGetValue("mines", out int all); tally["mines"] = all + mouths.Count;
            tally.TryGetValue("mines linked", out int ln); tally["mines linked"] = ln + linked;
            tally.TryGetValue("mines cut off", out int co); tally["mines cut off"] = co + cut;
        }

        public const float TrailAlongM = 0.5f, TrailAlongMaxM = 1f, TrailJoinM = 0.05f;

        public static float Alongside(in RoadSegment a, in RoadSegment b)
        {
            float dx = a.X1 - a.X0, dz = a.Z1 - a.Z0, la = (float)Math.Sqrt(dx * dx + dz * dz);
            if (la < 1e-3f) return 0f;
            float ux = dx / la, uz = dz / la;
            float d0 = (b.X0 - a.X0) * uz - (b.Z0 - a.Z0) * ux, d1 = (b.X1 - a.X0) * uz - (b.Z1 - a.Z0) * ux;
            if (Math.Abs(d0) > TrailAlongM || Math.Abs(d1) > TrailAlongM) return 0f;
            float s0 = (b.X0 - a.X0) * ux + (b.Z0 - a.Z0) * uz, s1 = (b.X1 - a.X0) * ux + (b.Z1 - a.Z0) * uz;
            return Math.Min(la, Math.Max(s0, s1)) - Math.Max(0f, Math.Min(s0, s1));
        }

        public static string PathOverlapFault(RoadSegment[] segs)
        {
            int first = 0;
            float shared = 0f;
            for (int k = 0; k < segs.Length; k++)
            {
                var a = segs[k];
                if (k == 0 || Math.Abs(segs[k - 1].X1 - a.X0) > TrailJoinM || Math.Abs(segs[k - 1].Z1 - a.Z0) > TrailJoinM) { first = k; shared = 0f; }
                if (!ObjectField.Open(a)) continue;
                float dx = a.X1 - a.X0, dz = a.Z1 - a.Z0, most = 0f;
                for (int q = 0; q < first; q++)
                    if (ObjectField.Open(segs[q]) && ObjectField.Within(a, segs[q], a.HalfWidth + segs[q].HalfWidth - TrailJoinM, out float from, out float to)) most = Math.Max(most, to - from);
                shared += most * (float)Math.Sqrt(dx * dx + dz * dz);
                if (shared > 2f * a.HalfWidth + TrailJoinM) return $"path at {a.X0:F0},{a.Z0:F0} shares {shared:F1} m with an earlier path past its joins";
            }
            return null;
        }

        public static void CheckTrails(GeneratedWorld w, ObjectField field, List<string> e)
        {
            const float tol = TrailJoinM;
            var segs = field.Roads();
            string over = PathOverlapFault(segs);
            if (over != null) { e.Add(over); return; }
            var trail = new List<int>();
            for (int k = 0; k < segs.Length; k++) if (ObjectField.IsTrail(segs[k])) trail.Add(k);
            if (trail.Count == 0) return;
            int trails = trail.Count;
            for (int a = 0; a < trails; a++)
                for (int b = a + 1; b < trails; b++)
                {
                    var p = segs[trail[a]]; var q = segs[trail[b]];
                    float along = Math.Max(Alongside(p, q), Alongside(q, p));
                    if (along > TrailAlongMaxM) { e.Add($"trails at {q.X0:F0},{q.Z0:F0} run along each other for {along:F0} m"); return; }
                }
            for (int k = 0; k < segs.Length; k++) if (segs[k].Kind == RoadSegment.Bridge) trail.Add(k);
            var up = new int[trail.Count];
            for (int k = 0; k < up.Length; k++) up[k] = k;
            int Root(int k) { while (up[k] != k) k = up[k] = up[up[k]]; return k; }
            bool Near(float ax, float az, float bx, float bz) => Math.Abs(ax - bx) < tol && Math.Abs(az - bz) < tol;
            bool Touch(RoadSegment a, float x, float z) => Near(a.X0, a.Z0, x, z) || Near(a.X1, a.Z1, x, z);
            bool Meets(float x, float z, RoadSegment s, float r) => ObjectField.PointSegment2(x, z, s.X0, s.Z0, s.X1, s.Z1) < r * r;
            bool Ends(RoadSegment a, RoadSegment b)
            {
                float r = tol + (ObjectField.Open(a) && ObjectField.Open(b) ? a.HalfWidth + b.HalfWidth : 0f);
                return Meets(a.X0, a.Z0, b, r) || Meets(a.X1, a.Z1, b, r);
            }
            for (int a = 0; a < trail.Count; a++)
                for (int b = a + 1; b < trail.Count; b++)
                {
                    var p = segs[trail[a]]; var q = segs[trail[b]];
                    if (Touch(q, p.X0, p.Z0) || Touch(q, p.X1, p.Z1) || Ends(p, q) || Ends(q, p)) up[Root(a)] = Root(b);
                }
            var mouths = field.MineMouths();
            var heads = new List<(float x, float z, float r)>();
            foreach (var m in mouths) heads.Add((m.x, m.z, ObjectField.TrailMouthM + tol));
            foreach (var o in field.Discoveries())
                if (ObjectField.TrailLandmark(w.Objects.Objects[o.Def].Placement.Discovery)) heads.Add((o.X, o.Z, field.TrailHeadM(o) + tol));
            bool OnNet(float x, float z)
            {
                foreach (var s in segs)
                {
                    if (ObjectField.Open(s) && !ObjectField.IsTrail(s) && Meets(x, z, s, ObjectField.TrailHalfM + s.HalfWidth + tol)) return true;
                    if (s.Kind == RoadSegment.Lane && Touch(s, x, z)) return true;
                }
                return false;
            }
            bool AtHead(float x, float z)
            {
                foreach (var h in heads) if ((x - h.x) * (x - h.x) + (z - h.z) * (z - h.z) <= h.r * h.r) return true;
                return false;
            }
            var net = new HashSet<int>();
            var head = new HashSet<int>();
            for (int k = 0; k < trail.Count; k++)
            {
                var s = segs[trail[k]];
                int r = Root(k);
                if (OnNet(s.X0, s.Z0) || OnNet(s.X1, s.Z1)) net.Add(r);
                if (AtHead(s.X0, s.Z0) || AtHead(s.X1, s.Z1)) head.Add(r);
            }
            for (int k = 0; k < trails; k++)
            {
                int r = Root(k);
                var s = segs[trail[k]];
                if (!net.Contains(r)) { e.Add($"trail through {s.X0:F0},{s.Z0:F0} never reaches a road or town"); return; }
                if (!head.Contains(r)) { e.Add($"trail through {s.X0:F0},{s.Z0:F0} starts at no mine or landmark"); return; }
            }
        }

        public static void CheckRoads(GeneratedWorld w, EditGrid grid, ObjectField field, List<string> e)
        {
            foreach (int town in field.CutOffTowns()) e.Add($"town at landmark {town} could reach a neighbour but has no road to one");
            int had = e.Count;
            CheckRoadsButBenchShare(w, grid, field, e, out int hill, out int level);
            if (level >= BenchShare * hill) return;
            e.RemoveRange(had, e.Count - had);
            e.Add($"only {level} of {hill} road and trail spots on a slope lie level across");
        }

        public static void CheckRoadsButBenchShare(GeneratedWorld w, EditGrid grid, ObjectField field, List<string> e, out int hill, out int level)
        {
            hill = level = 0;
            var defs = w.Objects.Objects;
            var segs = field.Roads();
            float span = field.ChunkMeters;
            int across = field.ChunksAcross;
            var chunks = new HashSet<int>();
            CheckWalkways(field, e);
            string close = ObjectField.CrowdedBridges(segs, ObjectField.BridgeCheckM);
            if (close != null) { e.Add(close); return; }
            foreach (var s in segs)
            {
                string at = $"road {s.X0:F0},{s.Z0:F0} to {s.X1:F0},{s.Z1:F0}";
                if (s.Kind == RoadSegment.Bridge)
                {
                    string f = field.BridgeFault(s.X0, s.Z0, s.X1, s.Z1, out _, out _, out _);
                    if (f != null) { e.Add($"bridge {s.X0:F0},{s.Z0:F0} to {s.X1:F0},{s.Z1:F0} {f}"); return; }
                }
                else if (s.Kind != RoadSegment.Lane && s.Kind != RoadSegment.Tunnel)
                {
                    string f = field.RoadFault(s.X0, s.Z0, s.X1, s.Z1, out bool ford, ObjectField.IsTrail(s) ? ObjectField.TrailGrade : ObjectField.RoadGrade);
                    if (f != null) { e.Add($"{at} {f}"); return; }
                    if (ford != (s.Kind == RoadSegment.Ford)) { e.Add($"{at} fords a river without being marked as a ford"); return; }
                }
                int x0 = Math.Max(0, (int)((Math.Min(s.X0, s.X1) - s.HalfWidth) / span)), x1 = Math.Min(across - 1, (int)((Math.Max(s.X0, s.X1) + s.HalfWidth) / span));
                int z0 = Math.Max(0, (int)((Math.Min(s.Z0, s.Z1) - s.HalfWidth) / span)), z1 = Math.Min(across - 1, (int)((Math.Max(s.Z0, s.Z1) + s.HalfWidth) / span));
                for (int cz = z0; cz <= z1; cz++) for (int cx = x0; cx <= x1; cx++) chunks.Add(cz * across + cx);
            }
            for (int k = 0; k < segs.Length; k++)
                foreach (var g in field.GradeStepsOf(k))
                {
                    if (g.Rise < ObjectField.StepRiseMin - 1e-4f || g.Rise > ObjectField.StepRiseMax + 1e-4f || (g.Spacing > 0 && g.Spacing < Structures.StepDepth[0] + ObjectField.StepGapM - 1e-4f)) { e.Add($"grade step at {g.X:F0},{g.Z:F0} rises {g.Rise:F2} m after {g.Spacing:F2} m"); return; }
                    float off = field.ContactField(new ObjectInstance { Def = field.GradeStepDef(), X = g.X, Y = g.Top, Z = g.Z }) - (g.Top - g.Rise);
                    if (Math.Abs(off) > ObjectField.StepGuessM) { e.Add($"grade step at {g.X:F0},{g.Z:F0} reads its foot {off:F2} m off the tread below it"); return; }
                }
            string bench = BenchFault(grid, field, segs, out int hills, out int levels);
            if (bench != null) { e.Add(bench); return; }
            hill = hills; level = levels;
            foreach (var plan in field.TownPlans())
                foreach (var f in BankFaults(grid, field, plan)) { e.Add(f); return; }
            string edge = EdgeFault(grid, field);
            if (edge != null) { e.Add(edge); return; }
            var bored = new HashSet<int>();
            field.TunnelEdits(out var bores);
            foreach (var g in bores) bored.Add(g.Tile);
            foreach (var f in grid.Edits)
                if (f.Link && !bored.Contains(Features.TileOf(f, w.Config.CellMeters)) && field.OnRoad(0.5f * (f.MinX + f.MaxX), 0.5f * (f.MinZ + f.MaxZ), 0.5f * (float)Math.Sqrt((f.MaxX - f.MinX) * (f.MaxX - f.MinX) + (f.MaxZ - f.MinZ) * (f.MaxZ - f.MinZ)))) { e.Add($"dungeon link edit at {f.Ax:F0},{f.Az:F0} meets a road"); return; }
            var decoded = new DecodedChunks(field, true);
            decoded.Warm(new List<int>(chunks));
            foreach (int c in chunks)
                foreach (var o in decoded.Get(c % across, c / across))
                {
                    if (field.IsTownMember(o.Def) || defs[o.Def].Placement.Cave > 0 || o.Def == field.BridgeDef() || o.Def == field.PadWorkDef() || o.Def == field.StairDef() || o.Def == field.GradeStepDef() || o.Def == field.WalkwayDef() || o.Def == field.BarrierDef() || o.Def == field.TollDef()) continue;
                    if (field.IsEdgeScree(o)) continue;
                    if (field.OnRoad(o.X, o.Z, defs[o.Def].FootprintRadius() * o.Size)) { e.Add($"{defs[o.Def].Id} at {o.X:F0},{o.Z:F0} sits on a road"); return; }
                }
            foreach (var s in field.Discoveries())
                if (field.OnRoad(s.X, s.Z, field.SiteRadius(s))) { e.Add($"discovery {defs[s.Def].Id} at {s.X:F0},{s.Z:F0} sits on a road"); return; }
        }

        public const float BenchShare = 0.95f, BenchSlack = 0.005f, BedStepShare = 0.002f;

        static string BenchFault(EditGrid grid, ObjectField field, RoadSegment[] segs, out int hill, out int level)
        {
            hill = level = 0;
            int apart = 0;
            foreach (var e in grid.Edits)
                if (e.PadRoad && e.PadClimb > ObjectField.BedClimbMost) return $"road bed at {e.Ax:F0},{e.Az:F0} climbs {100 * e.PadClimb:F0} % in one ramp";
            foreach (var end in BedEnds(grid, field))
                if (end.Step > ObjectField.BedStepMost) return $"road bed at {end.X:F0},{end.Z:F0} ends in a step of {end.Step:F2} m across its tread";
            foreach (var f in StreetFaults(grid, field))
            {
                if (f.Climbs) return $"street at {f.X:F0},{f.Z:F0} climbs {100 * f.Climb:F0} % over {f.Rise:F1} m without steps";
                if (f.Step > StreetStepMost) return $"street beds at {f.X:F0},{f.Z:F0} meet with a step of {f.Step:F2} m";
            }
            var tilts = RoadTilts(grid, field);
            for (int k = 0; k < segs.Length; k++)
            {
                if (!ObjectField.Benched(segs[k])) continue;
                foreach (var t in tilts[k])
                {
                    if (t.Step > ObjectField.BedStepMost) return $"road beds at {t.X:F0},{t.Z:F0} lie {t.Step:F2} m apart in one tread";
                    if (t.Step > ObjectField.StepRiseMax) apart++;
                    if (!OnSlope(segs[k], t, out bool flat)) continue;
                    hill++;
                    if (flat) level++;
                    else if (t.Levelled && OwnBed(grid, segs[k], k, t)) return $"road bed at {t.X:F0},{t.Z:F0} tilts {t.Tilt:F2} across its tread";
                }
            }
            return apart > BedStepShare * hill ? $"road beds lie over {ObjectField.StepRiseMax:F2} m apart in one tread at {apart} spots, {(int)(BedStepShare * hill)} allowed" : null;
        }

        public static bool OnSlope(in RoadSegment s, in RoadTilt t, out bool level)
        {
            float most = ObjectField.TiltMost(s) + BenchSlack, off = Math.Max(t.Tilt, t.Twist);
            level = off <= most;
            return t.Natural <= CliffSlope && (t.Natural > most || !level);
        }

        static bool OwnBed(EditGrid grid, in RoadSegment s, int k, in RoadTilt t)
        {
            float dx = s.X1 - s.X0, dz = s.Z1 - s.Z0, len = (float)Math.Sqrt(dx * dx + dz * dz), ox = len > 0f ? s.HalfWidth * dz / len : 0f, oz = len > 0f ? -s.HalfWidth * dx / len : 0f;
            int bed = -1;
            for (int side = -1; side <= 1; side++)
            {
                float x = t.X + side * ox, z = t.Z + side * oz;
                var c = grid.Cell(x, z);
                int on = -1;
                for (int q = 0; q < c.Count; q++)
                {
                    var f = c.At(q);
                    if (f.Shape == FeatureEdit.Trail && f.Groove(x, z) > 0f && Math.Max(ObjectField.SegDist(s, f.Ax, f.Az), ObjectField.SegDist(s, f.Bx, f.Bz)) > PadFlatM) return false;
                    if (f.Shape != FeatureEdit.Pad || f.Kind != FeatureEdit.Carve || f.PadGap(x, z, out _) >= f.T) continue;
                    if (on >= 0 || f.P != k + 1 || f.PadGap(x, z, out _) > 0f) return false;
                    on = c.Ids[c.Start + q];
                }
                if (on < 0 || bed >= 0 && on != bed) return false;
                bed = on;
            }
            return true;
        }

        static bool OnRoadPad(EditGrid grid, int k, float x, float z, out float top)
        {
            top = 0f;
            var c = grid.Cell(x, z);
            for (int q = 0; q < c.Count; q++)
            {
                var f = c.At(q);
                if (f.PadRoad && f.Kind == FeatureEdit.Carve && f.PadGap(x, z, out top) <= 0f) return true;
            }
            return false;
        }

        public const float PadFlatM = 0.1f;
        public const int FieldFences = 7;
        public const float TownOutlineSlackM = 0.01f, TownWallSlackM = 0.5f, TownIrregular = 0.1f, TownAreaRatioMax = 3f;

        public static float TownAreaRatio(ObjectField field, TownPlan p)
        {
            float outline = 0;
            for (int k = 0; k < TownPlan.Rays; k++) outline += p.Edge[k] * p.Edge[(k + 1) % TownPlan.Rays];
            outline *= 0.5f * Structures.Sin16(1);
            var pts = new List<(float x, float z)>();
            foreach (var m in p.Members)
            {
                if (field.IsTownWall(m.Def)) continue;
                float r = field.Library.Objects[m.Def].FootprintRadius() * m.Size;
                for (int k = 0; k < TownPlan.Rays; k += 2) pts.Add((m.X + r * Structures.Cos16(k), m.Z + r * Structures.Sin16(k)));
            }
            if (pts.Count == 0) return float.MaxValue;
            pts.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.z.CompareTo(b.z));
            var hull = new List<(float x, float z)>();
            for (int pass = 0; pass < 2; pass++)
            {
                int start = hull.Count;
                for (int i = 0; i < pts.Count; i++)
                {
                    var q = pts[pass == 0 ? i : pts.Count - 1 - i];
                    while (hull.Count >= start + 2 && (hull[hull.Count - 1].x - hull[hull.Count - 2].x) * (q.z - hull[hull.Count - 2].z) - (hull[hull.Count - 1].z - hull[hull.Count - 2].z) * (q.x - hull[hull.Count - 2].x) <= 0) hull.RemoveAt(hull.Count - 1);
                    hull.Add(q);
                }
                hull.RemoveAt(hull.Count - 1);
            }
            float area = 0;
            for (int i = 0; i < hull.Count; i++) area += hull[i].x * hull[(i + 1) % hull.Count].z - hull[(i + 1) % hull.Count].x * hull[i].z;
            area = 0.5f * Math.Abs(area);
            return area > 1e-3f ? outline / area : float.MaxValue;
        }

        static int ByPlace(FeatureEdit a, FeatureEdit b) => (a.Ax, a.Az, a.Bx, a.Bz, a.W, a.Ay, a.Kind).CompareTo((b.Ax, b.Az, b.Bx, b.Bz, b.W, b.Ay, b.Kind));

        static string PadFault(GeneratedWorld w, EditGrid grid, ObjectField field, TownPlan[] plans)
        {
            var pads = Array.FindAll(grid.Edits, f => f.Shape == FeatureEdit.Pad && !f.PadRoad && !f.Tread);
            var want = field.PadEdits(grid.Edits);
            int treads = Array.FindAll(grid.Edits, f => f.Tread).Length, steps = field.TreadEdits().Length;
            if (treads != steps) return $"grade steps want {steps} tread pad edits, the world holds {treads}";
            if (want.Length != pads.Length) return $"town house plots want {want.Length} ground pad edits, the world holds {pads.Length}";
            Array.Sort(pads, ByPlace);
            Array.Sort(want, ByPlace);
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            var ground = new DetailGround { Detail = field.GroundDetail };
            foreach (var f in grid.Edits)
            {
                if (!f.Tread || f.Kind != FeatureEdit.Carve) continue;
                float x = 0.5f * (f.Ax + f.Bx), z = 0.5f * (f.Az + f.Bz), level = f.Ay;
                var cell = grid.Cell(x, z);
                for (int q = 0; q < cell.Count; q++) if (cell.At(q).Tread) level = cell.At(q).Lay(x, z, level);
                float y = Walk.Surface(ground, cell, Features.LatticeStepM, x, z, f.MaxY, f.MinY);
                if (Math.Abs(y - level) > PadFlatM) return $"step tread at {x:F0},{z:F0} lies {y - level:F2} m off its level";
            }
            for (int k = 0; k < pads.Length; k++)
            {
                var f = pads[k];
                var g = want[k];
                string at = $"ground pad at {0.5f * (f.Ax + f.Bx):F0},{0.5f * (f.Az + f.Bz):F0}";
                if (f.Kind != g.Kind || f.Ax != g.Ax || f.Az != g.Az || f.Bx != g.Bx || f.Bz != g.Bz || f.Ay != g.Ay || f.W != g.W || f.T != g.T || f.H != g.H || f.F != g.F || f.D != g.D) return at + " differs from its house plot";
                if (f.Kind != FeatureEdit.Carve) continue;
                for (int gz = (int)(f.MinZ / cm); gz <= (int)(f.MaxZ / cm); gz++)
                    for (int gx = (int)(f.MinX / cm); gx <= (int)(f.MaxX / cm); gx++)
                        if (!Features.Dry(w, gz * n + gx)) return at + " reaches water";
                float ex = f.Bx - f.Ax, ez = f.Bz - f.Az, len = (float)Math.Sqrt(ex * ex + ez * ez), ux = ex / len, uz = ez / len;
                for (int j = 0; j < 9; j++)
                {
                    float a = (j % 3 - 1) * 0.5f * len, b = (j / 3 - 1) * f.W, x = 0.5f * (f.Ax + f.Bx) + ux * a - uz * b, z = 0.5f * (f.Az + f.Bz) + uz * a + ux * b;
                    float y = Walk.Surface(ground, grid.Cell(x, z), Features.LatticeStepM, x, z, f.MaxY, f.MinY);
                    f.PadGap(x, z, out float level);
                    if (Math.Abs(y - level) > PadFlatM) return $"{at} leaves its plot {Math.Abs(y - level):F2} m off level";
                }
                foreach (var p in plans)
                    foreach (var m in p.Members)
                        if (!field.IsYardWall(m.Def) && f.Under(m.X, m.Z) && f.PadGap(m.X, m.Z, out _) > 0f) return $"{at} moves the ground under {w.Objects.Objects[m.Def].Id} at {m.X:F0},{m.Z:F0}";
            }
            return null;
        }

        static string GardenFault(ObjectField field, TownPlan p, int fields)
        {
            int fences = 0;
            foreach (var m in p.Members) if (field.IsTownWall(m.Def) && !field.IsYardWall(m.Def) && (p.GateM <= 0f || p.InsideGap(m.X, m.Z) > TownWallSlackM)) fences++;
            if (fences < fields * FieldFences) return $"wants {fields} fenced fields but has {fences} fence pieces";
            foreach (var a in p.Plots)
            {
                if (a.Bank || a.Footing) continue;
                bool built = ObjectField.Concat(p.Members, p.Works).Any(m => field.Plotted(m.Def) && a.PadGap(m.X, m.Z, out _) <= 0f);
                if (a.Tilled == built) return $"{(built ? "house" : "garden")} plot at {0.5f * (a.Ax + a.Bx):F0},{0.5f * (a.Az + a.Bz):F0} is {(built ? "tilled" : "not tilled")}";
                if (!a.Tilled) continue;
                foreach (var b in p.Plots)
                    if ((a.Ax != b.Ax || a.Az != b.Az) && ObjectField.RectGap(a, b) <= 0f) return $"garden plot at {0.5f * (a.Ax + a.Bx):F0},{0.5f * (a.Az + a.Bz):F0} overlaps another plot";
            }
            return null;
        }

        static string LandmarkFault(List<ObjectDef> defs, ObjectField field, TownPlan p)
        {
            int count = 0;
            foreach (var m in ObjectField.Concat(p.Members, p.Works))
            {
                if (defs[m.Def].Parts.Count == 0 || defs[m.Def].Parts[0].Shape != ObjectPart.TownLandmark) continue;
                count++;
                bool shore = p.Works.Contains(m);
                if (shore && p.Resource != TownPlan.Coast) return $"landmark at {m.X:F0},{m.Z:F0} stands outside resource {p.Resource} town";
                int kind = shore ? Structures.Lighthouse : Structures.LandmarkKindFor(p.Resource, p.Tier);
                if (Structures.LandmarkKindOf(m.Variant) != kind) return $"landmark kind {Structures.LandmarkKindOf(m.Variant)} does not match {kind} for resource {p.Resource} tier {p.Tier}";
                if (shore && field.ShoreGap(m.X, m.Z, ObjectField.LighthouseShoreM) > ObjectField.LighthouseShoreM) return $"lighthouse at {m.X:F0},{m.Z:F0} stands farther than {ObjectField.LighthouseShoreM:F0} m from the shore";
            }
            return count == 1 ? null : count == 0 ? "has no landmark" : $"has {count} landmarks";
        }

        const int PavingTiles = 12;

        public static void CheckTowns(GeneratedWorld w, EditGrid grid, ObjectField field, List<string> e)
        {
            var defs = w.Objects.Objects;
            float span = field.ChunkMeters;
            int across = field.ChunksAcross;
            var plans = field.TownPlans();
            string rank = ObjectField.PeopleRankFault(plans, w.Objects.Peoples.Count);
            if (rank != null) e.Add("town ranks: " + rank);
            string anchors = field.AnchorFault();
            if (anchors != null) e.Add("anchors: " + anchors);
            string area = AreaStatic.Fault(field.AreaIndex(), plans);
            if (area != null) e.Add("area index: " + area);
            int tolls = field.TollHouses().Length, gates = field.TollBarriers().Length;
            if (tolls != gates) e.Add($"toll houses: {tolls} tolls but {gates} barriers");
            var under = new SortedSet<int>();
            foreach (var p in plans)
            {
                int x0 = Math.Max(0, (int)((p.X - p.Radius) / span)), x1 = Math.Min(across - 1, (int)((p.X + p.Radius) / span));
                int z0 = Math.Max(0, (int)((p.Z - p.Radius) / span)), z1 = Math.Min(across - 1, (int)((p.Z + p.Radius) / span));
                for (int cz = z0; cz <= z1; cz++)
                    for (int cx = x0; cx <= x1; cx++)
                        under.Add(cz * across + cx);
                foreach (var m in p.Members)
                    under.Add(Math.Min(across - 1, (int)(m.Z / span)) * across + Math.Min(across - 1, (int)(m.X / span)));
                foreach (var m in p.Works)
                    under.Add(Math.Min(across - 1, (int)(m.Z / span)) * across + Math.Min(across - 1, (int)(m.X / span)));
            }
            var chunks = new List<int>(under);
            var decoded = new DecodedChunks(field);
            decoded.Warm(chunks);
            var placed = new Dictionary<ulong, (float X, float Z)>();
            var homes = new HashSet<ulong>();
            var jobOf = new Dictionary<ulong, int>();
            string washed = null;
            foreach (int c in chunks)
                foreach (var o in decoded.Get(c % across, c / across))
                {
                    placed[o.Id] = (o.X, o.Z);
                    if (field.IsHouse(o.Def)) homes.Add(o.Id);
                    if (washed == null && field.IsCrop(o.Def) && !field.Rooted(o.Def, o.X, o.Z, field.GroundAt(o.X, o.Z))) washed = $"crop {defs[o.Def].Id} at {o.X:F0},{o.Z:F0} roots where the water washes the ground";
                    int job = field.JobOf(o.Def, o.Variant);
                    if (job != HouseholdJob.None) jobOf[o.Id] = job;
                }
            if (washed != null) e.Add(washed);
            string kin = ObjectField.HouseholdFault(field.Households(), plans.Length, w.Objects.Peoples.Count, placed, homes, jobOf);
            if (kin != null) e.Add("households: " + kin);
            string named = ObjectField.NameJobFault(field.Households(), w.Objects.Peoples, jobOf);
            if (named != null) e.Add("household names: " + named);
            string pad = PadFault(w, grid, field, plans);
            if (pad != null) { e.Add(pad); return; }
            foreach (var p in plans)
                foreach (var m in p.Works)
                    if (!Array.Exists(decoded.Get(Math.Min(across - 1, (int)(m.X / span)), Math.Min(across - 1, (int)(m.Z / span))), o => o.Def == m.Def && o.X == m.X && o.Z == m.Z))
                        e.Add($"town {w.Objects.Towns[p.Town].Id} at {p.X:F0},{p.Z:F0}: {WorkName(defs, m)} at {m.X:F0},{m.Z:F0} is planned but not placed, {field.SeatText(m)}");
            var graphs = field.TownGraphs();
            foreach (var p in plans)
            {
                var t = w.Objects.Towns[p.Town];
                string at = $"town {t.Id} at {p.X:F0},{p.Z:F0}";
                if (p.Members.Count == 0) { e.Add(at + " has no sites"); return; }
                string lanes = LaneFault(p) ?? LaneCrossFault(p) ?? DeadGateFault(field, p) ?? RoadEndFault(field, p) ?? LaneStepFault(field, p) ?? field.WallFold(p) ?? field.WallGap(p) ?? field.GateFault(p) ?? field.WallFault(p) ?? PlaceFault(w, field, p) ?? GraphFault(field, p, graphs[Array.IndexOf(plans, p)]);
                if (lanes != null) { e.Add($"{at} {lanes}"); return; }
                if (p.Resource == TownPlan.Coast && field.TownQuay >= 0 && !p.Works.Exists(o => o.Def == field.TownQuay))
                {
                    var shores = field.QuayShores(p);
                    if (shores.Count > 0) { e.Add($"{at} is coastal with no quay though shore at {shores[0].x:F0},{shores[0].z:F0} is low"); return; }
                }
                if (p.Resource == TownPlan.River && field.TownMill >= 0 && !p.Works.Exists(o => o.Def == field.TownMill)) { e.Add($"{at} is a river town with no mill"); return; }
                string mark = LandmarkFault(defs, field, p);
                if (mark != null) { e.Add($"{at} {mark}"); return; }
                string garden = GardenFault(field, p, t.FieldsMin);
                if (garden != null) { e.Add($"{at} {garden}"); return; }
                float ratio = TownAreaRatio(field, p);
                if (ratio > TownAreaRatioMax) { e.Add($"{at}: outline area is {ratio:F2}x the hull of its sites"); return; }
                for (int a = 0; a < p.Members.Count; a++)
                {
                    var m = p.Members[a];
                    float ra = defs[m.Def].FootprintRadius() * m.Size;
                    bool wall = field.IsTownWall(m.Def);
                    for (int b = a + 1; b < p.Members.Count; b++)
                    {
                        var o = p.Members[b];
                        bool owall = field.IsTownWall(o.Def);
                        if (wall && owall) continue;
                        if (wall || owall)
                        {
                            var wm = wall ? m : o;
                            var bm = wall ? o : m;
                            WallSpan(wm, out float ax, out float az, out float bx, out float bz);
                            if (field.IsYardWall(wm.Def) && field.Plotted(bm.Def))
                            {
                                if (field.YardBlocked(bm, ax, az, bx, bz, field.TownWallHalf(wm.Def, wm.Size))) { e.Add($"{at}: a yard wall at {wm.X:F0},{wm.Z:F0} bars {defs[bm.Def].Id}"); return; }
                                continue;
                            }
                            float need = defs[bm.Def].FootprintRadius() * bm.Size + field.TownWallHalf(wm.Def, wm.Size);
                            if (Math.Sqrt(ObjectField.PointSegment2(bm.X, bm.Z, ax, az, bx, bz)) < need) { e.Add($"{at}: {defs[bm.Def].Id} at {bm.X:F0},{bm.Z:F0} overlaps its wall"); return; }
                            continue;
                        }
                        float g = ra + defs[o.Def].FootprintRadius() * o.Size, dx = m.X - o.X, dz = m.Z - o.Z;
                        if (dx * dx + dz * dz < g * g && field.EavesGap(m, o) < 0f && !field.Joined(m, o)) { e.Add($"{at}: {defs[m.Def].Id} and {defs[o.Def].Id} overlap"); return; }
                        if (Math.Abs(m.Y - o.Y) > Structures.PartyFootM && field.Joined(m, o)) { e.Add($"{at}: row houses at {m.X:F0},{m.Z:F0} step {Math.Abs(m.Y - o.Y):F1} m, open under the party wall"); return; }
                    }
                    int cx = Math.Min(across - 1, (int)(m.X / span)), cz = Math.Min(across - 1, (int)(m.Z / span));
                    if (!field.Unpadded(m) && !Array.Exists(decoded.Get(cx, cz), o => o.Def == m.Def && o.X == m.X && o.Z == m.Z)) { e.Add($"{at}: {defs[m.Def].Id} at {m.X:F0},{m.Z:F0} is missing from its chunk"); return; }
                    if (Math.Sqrt((m.X - p.X) * (m.X - p.X) + (m.Z - p.Z) * (m.Z - p.Z)) + ra > p.Radius) { e.Add($"{at}: {defs[m.Def].Id} lies outside the town"); return; }
                    if (!wall && !p.Inside(m.X, m.Z, ra - TownOutlineSlackM)) { e.Add($"{at}: {defs[m.Def].Id} at {m.X:F0},{m.Z:F0} crosses the town outline"); return; }
                    if (wall)
                    {
                        if (p.GateM > 0f && p.InsideGap(m.X, m.Z) < -TownWallSlackM) { e.Add($"{at}: wall at {m.X:F0},{m.Z:F0} stands outside the outline"); return; }
                        if (field.InWater(m.X, m.Z)) { e.Add($"{at}: wall at {m.X:F0},{m.Z:F0} stands in water"); return; }
                    }
                }
                var houses = new List<string>();
                int style = field.TownStyle(p);
                string family = field.StyleFamily(style);
                bool styled = style != Structures.StyleTemperate, smithy = false, civic = false;
                var roles = new HashSet<int>();
                foreach (var m in p.Members)
                {
                    if (defs[m.Def].Parts.Count == 0) continue;
                    int shape = defs[m.Def].Parts[0].Shape, ms = Structures.StyleOf(shape, m.Variant);
                    string mf = defs[m.Def].Style != null ? field.FamilyOfStyle(defs[m.Def].Style) : field.StyleFamily(ms);
                    if (mf != null && mf != family) { e.Add($"{at}: {defs[m.Def].Id} is {mf} in a {family} town"); return; }
                    if (ms >= 0 && ms != style) { e.Add($"{at}: {defs[m.Def].Id} style {ms} differs from its town style {style}"); return; }
                    if (shape != ObjectPart.TownBuilding) continue;
                    civic = true;
                    int role = m.Variant / Structures.Styles;
                    smithy |= role == Structures.Smithy;
                    if (!roles.Add(role)) { e.Add($"{at}: two town buildings share role {role}"); return; }
                    if (!Structures.RoleInTier(role, p.Tier)) { e.Add($"{at}: role {role} is above tier {p.Tier}"); return; }
                }
                if (civic && !smithy && Structures.RoleInTier(Structures.Smithy, p.Tier)) { e.Add($"{at}: has town buildings but no smithy"); return; }
                foreach (var m in p.Members)
                    if (defs[m.Def].Parts.Count > 0 && defs[m.Def].Parts[0].Shape == ObjectPart.House)
                        houses.Add(m.Variant + "|" + Structures.HouseSignature(Structures.Layout(ObjectPart.House, ObjectMeshes.Key(defs[m.Def].Id, 0, m.Variant))));
                if (houses.Count >= 2)
                    for (int k = 0; k < 4; k++)
                    {
                        var parts = new HashSet<string>();
                        if (k == 2 && styled) continue;
                        foreach (var h in houses) parts.Add(h.Split('|')[k]);
                        if (parts.Count < 2) { e.Add($"{at}: its {houses.Count} houses share one {(k == 0 ? "variant" : k == 1 ? "footprint" : k == 2 ? "roof" : "opening layout")}"); return; }
                    }
                if (houses.Count >= 2)
                {
                    var seen = new HashSet<string>(houses);
                    int kinds = TownPlots.Kinds(houses.Count);
                    if (seen.Count < kinds) { e.Add($"{at}: {houses.Count} houses show only {seen.Count} distinct builds"); return; }
                }
                string roadFault = TownRoadFault(field, p, defs);
                if (roadFault != null) { e.Add($"{at}: {roadFault}"); return; }
                float water = field.TownWater(p.X, p.Z, t.WaterM);
                if (water > t.WaterM) { e.Add($"{at} lies {water:F0} m from water, over {t.WaterM:F0}"); return; }
                foreach (var f in grid.Edits)
                {
                    if (f.Shape == FeatureEdit.Pad || f.Shape == FeatureEdit.Trail) continue;
                    if (p.HoldsBox(f.MinX, f.MinZ, f.MaxX, f.MaxZ) && field.FootOnTown(p, f) is string part) { e.Add($"{at} holds a feature edit of shape {f.Shape} on {part}"); return; }
                }
                foreach (var s in field.Discoveries())
                {
                    if (!field.IsVent(s) && field.OnTownGround(p, s.X, s.Z, field.SiteRadius(s), true)) { e.Add($"{at} overlaps discovery {defs[s.Def].Id}"); return; }
                }
                int x0 = Math.Max(0, (int)((p.X - p.Radius) / span)), x1 = Math.Min(across - 1, (int)((p.X + p.Radius) / span));
                int z0 = Math.Max(0, (int)((p.Z - p.Radius) / span)), z1 = Math.Min(across - 1, (int)((p.Z + p.Radius) / span));
                for (int cz = z0; cz <= z1; cz++)
                    for (int cx = x0; cx <= x1; cx++)
                        foreach (var o in decoded.Get(cx, cz))
                        {
                            if (field.IsTownMember(o.Def) || field.IsSite(o.Def) || defs[o.Def].Placement.Cave > 0 || o.Def == field.PadWorkDef() || o.Def == field.StairDef() || o.Def == field.GradeStepDef() || o.Def == field.WalkwayDef()) continue;
                            if (field.IsEdgeScree(o) || field.IsSown(o) || field.IsGoods(o.Def)) continue;
                            float foot = defs[o.Def].FootprintRadius() * o.Size;
                            if (p.Paved(o.X, o.Z, foot)) { e.Add($"{defs[o.Def].Id} at {o.X:F0},{o.Z:F0} stands on the paving of {at}"); return; }
                            if (field.InTownGround(o.X, o.Z, foot, defs[o.Def].Kind == ObjectLibrary.Structure)) { e.Add($"{defs[o.Def].Id} at {o.X:F0},{o.Z:F0} sits on the ground of {at}"); return; }
                            if (field.IsCanopy(o.Def) && defs[o.Def].Placement.Oasis == null && p.Settled(o.X, o.Z, foot)) { e.Add($"wild {defs[o.Def].Id} at {o.X:F0},{o.Z:F0} grows inside the wall of {at}"); return; }
                        }
                foreach (var o in field.FineOnPaving(p, PavingTiles))
                    if (!field.IsSown(o) && p.Paved(o.X, o.Z, defs[o.Def].FootprintRadius() * o.Size)) { e.Add($"{defs[o.Def].Id} at {o.X:F0},{o.Z:F0} stands on the paving of {at}"); return; }
            }
            if (plans.Length >= 4)
            {
                var tiers = new HashSet<int>();
                int lo = int.MaxValue, hi = 0;
                foreach (var p in plans)
                {
                    tiers.Add(p.Tier);
                    int c = 0;
                    foreach (var m in p.Members) if (!field.IsTownWall(m.Def)) c++;
                    lo = Math.Min(lo, c); hi = Math.Max(hi, c);
                }
                if (tiers.Count < 2) e.Add($"all {plans.Length} towns share one tier");
                else if (hi < 2 * lo) e.Add($"town sizes stay within {lo}-{hi} buildings");
            }
            CheckTierOrder(plans, field, e);
        }

        static void CheckTierOrder(TownPlan[] plans, ObjectField field, List<string> e)
        {
            var sizes = new SortedDictionary<int, List<int>>();
            foreach (var p in plans)
            {
                int c = field.Housed(p);
                if (!sizes.TryGetValue(p.Tier, out var list)) sizes[p.Tier] = list = new List<int>();
                list.Add(c);
            }
            int below = -1;
            float belowMedian = 0;
            foreach (var kv in sizes)
            {
                kv.Value.Sort();
                int n = kv.Value.Count;
                float median = 0.5f * (kv.Value[(n - 1) / 2] + kv.Value[n / 2]);
                if (below >= 0 && median < belowMedian)
                    e.Add($"{TownDef.TierNames[kv.Key]} median of {median} buildings falls below the {TownDef.TierNames[below]} median of {belowMedian}");
                below = kv.Key;
                belowMedian = median;
            }
        }

        static float WallSpan(ObjectInstance m, out float ax, out float az, out float bx, out float bz)
        {
            float dx = 1 - 2 * (m.Qy * m.Qy + m.Qz * m.Qz), dz = 2 * (m.Qx * m.Qz - m.Qw * m.Qy), half = 0.5f * Structures.WallSpan * m.Size;
            float l = (float)Math.Sqrt(dx * dx + dz * dz);
            if (l > 1e-6f) { dx /= l; dz /= l; }
            ax = m.X - dx * half; az = m.Z - dz * half; bx = m.X + dx * half; bz = m.Z + dz * half;
            return half;
        }

        static float SeatDistance(in ObjectInstance m, float[] seat, in RoadSegment r)
        {
            const int Side = 5;
            float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue, d = float.MaxValue;
            for (int k = 0; k < seat.Length; k += 2)
            {
                x0 = Math.Min(x0, seat[k]); x1 = Math.Max(x1, seat[k]);
                z0 = Math.Min(z0, seat[k + 1]); z1 = Math.Max(z1, seat[k + 1]);
            }
            for (int i = 0; i < Side * Side; i++)
            {
                ObjectField.Rotate(m, (x0 + (x1 - x0) * (i % Side) / (Side - 1)) * m.Size, 0, (z0 + (z1 - z0) * (i / Side) / (Side - 1)) * m.Size, out float bx, out _, out float bz);
                d = Math.Min(d, r.Distance(m.X + bx, m.Z + bz));
            }
            return d;
        }

        static string TownRoadFault(ObjectField field, TownPlan p, List<ObjectDef> defs)
        {
            float reach = p.Radius + 2 * ObjectField.RoadHalfM;
            foreach (var r in field.Roads())
            {
                if (r.Kind == RoadSegment.Yard || r.Kind == RoadSegment.Path) continue;
                if (Math.Sqrt(ObjectField.PointSegment2(p.X, p.Z, r.X0, r.Z0, r.X1, r.Z1)) > reach) continue;
                foreach (var m in p.Members)
                {
                    float d = r.Distance(m.X, m.Z);
                    if (field.IsTownWall(m.Def))
                    {
                        WallSpan(m, out float ax, out float az, out float bx, out float bz);
                        float wd = float.MaxValue;
                        for (int k = 0; k <= 4; k++) wd = Math.Min(wd, r.Distance(ax + (bx - ax) * 0.25f * k, az + (bz - az) * 0.25f * k));
                        if (wd < r.HalfWidth + field.TownWallHalf(m.Def, m.Size)) return $"a wall at {m.X:F0},{m.Z:F0} stands on a road";
                    }
                    else if ((field.SeatOf(m.Def, m.Variant) is { } seat ? SeatDistance(m, seat, r) : d - 0.5f * defs[m.Def].FootprintRadius() * m.Size) < r.HalfWidth) return $"{defs[m.Def].Id} at {m.X:F0},{m.Z:F0} stands on a road";
                }
            }
            return null;
        }

        public static string DeadGateFault(ObjectField field, TownPlan p)
        {
            for (int k = 0; k < p.Gates; k++)
            {
                float x = p.Arrivals[2 * k], z = p.Arrivals[2 * k + 1];
                int met = 0;
                foreach (var r in field.Roads()) if (r.X0 == x && r.Z0 == z || r.X1 == x && r.Z1 == z) met++;
                if (met == 1 && !field.DoorsAt(p, x, z, TownPlots.FrontHiM)) return $"has a street to {x:F0},{z:F0} that no road goes on from";
                if (met < 2 && p.GateM > 0f && p.Gates > 1) return $"has a wall open at {x:F0},{z:F0} where no road goes through";
            }
            return null;
        }

        public static string RoadEndFault(ObjectField field, TownPlan p)
        {
            var near = Array.FindAll(field.Roads(), r => r.Kind != RoadSegment.Yard && r.Kind != RoadSegment.Path && r.Distance(p.X, p.Z) <= p.Radius + ObjectField.RoadHalfM);
            foreach (var r in near)
                for (int e = 0; e < 2; e++)
                {
                    float x = e == 0 ? r.X0 : r.X1, z = e == 0 ? r.Z0 : r.Z1;
                    if ((x - p.X) * (x - p.X) + (z - p.Z) * (z - p.Z) > p.Radius * p.Radius) continue;
                    if (Array.FindAll(near, o => o.Distance(x, z) <= LaneJoinM).Length > 1) continue;
                    if (r.Kind == RoadSegment.Lane) { if (!field.DoorsAt(p, x, z, TownPlots.FrontHiM)) return $"has a street that ends at nothing at {x:F0},{z:F0}"; }
                    else if (!ObjectField.IsTrail(r) && !field.SiteBeside(x, z)) return $"has a road that ends at nothing at {x:F0},{z:F0}";
                }
            return null;
        }

        public const float LaneJoinM = 0.05f, FrontTurn = 0.7f;

        public static string LaneFault(TownPlan p)
        {
            var l = p.Lanes;
            if (l.Length == 0 || l.Length % 4 != 0) return "has no lanes";
            int n = l.Length / 4;
            var group = new int[n];
            for (int i = 0; i < n; i++) group[i] = i;
            bool Touch(int a, int b)
            {
                for (int e = 0; e < 4; e += 2)
                    if (ObjectField.PointSegment2(l[4 * a + e], l[4 * a + e + 1], l[4 * b], l[4 * b + 1], l[4 * b + 2], l[4 * b + 3]) <= LaneJoinM * LaneJoinM) return true;
                return false;
            }
            for (int a = 0; a < n; a++)
                for (int b = a + 1; b < n; b++)
                {
                    if (!Touch(a, b) && !Touch(b, a)) continue;
                    int from = TownStreetChecks.Root(group, a), to = TownStreetChecks.Root(group, b);
                    if (from != to) group[from] = to;
                }
            int all = TownStreetChecks.Root(group, 0);
            for (int i = 0; i < n; i++)
            {
                if (TownStreetChecks.Root(group, i) != all) return $"has a lane at {l[4 * i]:F0},{l[4 * i + 1]:F0} that joins no other lane";
                for (int e = 0; e < 4; e += 2)
                {
                    float dx = l[4 * i + e] - p.X, dz = l[4 * i + e + 1] - p.Z;
                    if (dx * dx + dz * dz > (p.Radius + LaneJoinM) * (p.Radius + LaneJoinM)) return $"has a lane reaching past its edge at {l[4 * i + e]:F0},{l[4 * i + e + 1]:F0}";
                }
            }
            if (p.Gates == 0) return "has no gate";
            for (int k = 0; k < p.Gates; k++)
                if (p.LaneGap(p.Arrivals[2 * k], p.Arrivals[2 * k + 1], out _, out _) > p.LaneWidthM) return $"has a gate at {p.Arrivals[2 * k]:F0},{p.Arrivals[2 * k + 1]:F0} off its lanes";
            return null;
        }

        public static string PlaceFault(GeneratedWorld w, ObjectField field, TownPlan p)
        {
            var defs = field.Library.Objects;
            if (p.MemberDistricts.Length != p.Members.Count || p.MemberPlots.Length != p.Members.Count) return "has members without a quarter";
            float back = FrontReachM(field, p);
            var seen = new HashSet<(int, int)>();
            for (int i = 0; i < p.Members.Count; i++)
            {
                var m = p.Members[i];
                int q = p.MemberDistricts[i], o = p.MemberPlots[i];
                string at = $"{defs[m.Def].Id} at {m.X:F0},{m.Z:F0}";
                if (q >= ObjectIds.NoDistrict || o >= ObjectIds.NoPlot || (q < 0) != (o < 0)) return $"has {at} on plot {o} of quarter {q}";
                if (!field.Plotted(m.Def)) continue;
                if (q >= 0 && !seen.Add((q, o))) return $"has {at} on plot {o} of quarter {q}, which is taken";
                if (!field.DryAt(m.X, m.Z)) return $"has {at} in water";
                bool level = false;
                foreach (var pad in p.Plots)
                {
                    if (pad.Tread || !pad.Under(m.X, m.Z) || pad.PadGap(m.X, m.Z, out _) > 0f) continue;
                    level = true;
                    if (pad.H - FeatureEdit.PadSlackM > ObjectField.PadCapM + LaneJoinM) return $"has {at} on ground levelled by {pad.H - FeatureEdit.PadSlackM:F1} m";
                }
                if (!level && !field.SeatedLevel(m)) return $"has {at} on uneven ground";
                if (defs[m.Def].Parts[0].Shape == ObjectPart.TownLandmark) continue;
                float fx = 2 * (m.Qx * m.Qz + m.Qw * m.Qy), fz = 1 - 2 * (m.Qx * m.Qx + m.Qy * m.Qy), reach = back + defs[m.Def].FootprintRadius() * m.Size;
                bool fronts = false;
                for (int k = 0; k + 3 < p.Lanes.Length && !fronts; k += 4)
                {
                    float ax = p.Lanes[k], az = p.Lanes[k + 1], dx = p.Lanes[k + 2] - ax, dz = p.Lanes[k + 3] - az, l2 = dx * dx + dz * dz;
                    float s = l2 > 1e-9f ? Math.Max(0f, Math.Min(1f, ((m.X - ax) * dx + (m.Z - az) * dz) / l2)) : 0f;
                    float tx = ax + s * dx - m.X, tz = az + s * dz - m.Z, far = (float)Math.Sqrt(tx * tx + tz * tz);
                    fronts = far <= reach && fx * tx + fz * tz >= FrontTurn * far;
                }
                if (!fronts) return $"has {at} that fronts no street";
            }
            return null;
        }

        public const float LanePlotMarginM = 0.5f;

        public static string LaneCrossFault(TownPlan p)
        {
            var l = p.Lanes;
            for (int a = 0; a + 3 < l.Length; a += 4)
            {
                for (int b = a + 4; b + 3 < l.Length; b += 4)
                {
                    if (Shares(l, a, b)) continue;
                    if (ObjectField.LegsCross(l[a], l[a + 1], l[a + 2], l[a + 3], l[b], l[b + 1], l[b + 2], l[b + 3], out float x, out float z))
                        return $"has lanes crossing at {x:F0},{z:F0}";
                }
                foreach (var plot in p.Plots)
                    if (ThroughPlot(plot, l[a], l[a + 1], l[a + 2], l[a + 3], out float x, out float z))
                        return $"has a lane through the plot at {x:F0},{z:F0}";
            }
            return null;
        }

        static bool Shares(float[] l, int a, int b)
        {
            for (int i = 0; i < 4; i += 2)
                for (int j = 0; j < 4; j += 2)
                    if (l[a + i] == l[b + j] && l[a + i + 1] == l[b + j + 1]) return true;
            return false;
        }

        static bool ThroughPlot(FeatureEdit e, float ax, float az, float bx, float bz, out float x, out float z)
        {
            x = z = 0;
            float ex = e.Bx - e.Ax, ez = e.Bz - e.Az, len = (float)Math.Sqrt(ex * ex + ez * ez);
            float ux = len > 0 ? ex / len : 1f, uz = len > 0 ? ez / len : 0f, mx = 0.5f * (e.Ax + e.Bx), mz = 0.5f * (e.Az + e.Bz);
            float half = 0.5f * len - LanePlotMarginM, wide = e.W - LanePlotMarginM;
            if (half <= 0 || wide <= 0) return false;
            float dx = bx - ax, dz = bz - az, leg = (float)Math.Sqrt(dx * dx + dz * dz);
            int n = Math.Max(1, (int)(leg / (0.5f * LanePlotMarginM)));
            for (int i = 0; i <= n; i++)
            {
                float px = ax + dx * i / n - mx, pz = az + dz * i / n - mz;
                if (Math.Abs(px * ux + pz * uz) < half && Math.Abs(pz * ux - px * uz) < wide) { x = px + mx; z = pz + mz; return true; }
            }
            return false;
        }

        public static string LaneStepFault(ObjectField field, TownPlan p)
        {
            var l = p.Lanes;
            RoadSegment[] stairs = null;
            for (int k = 0; k + 3 < l.Length; k += 4)
            {
                int pieces = ObjectField.LanePieces(l[k], l[k + 1], l[k + 2], l[k + 3]);
                for (int i = 0; i < pieces; i++)
                {
                    bool steps = field.LaneStepped(p, k, i, pieces, out float g);
                    if (!steps && p.LaneClass == null) continue;
                    float t = (i + 0.5f) / pieces, x = l[k] + (l[k + 2] - l[k]) * t, z = l[k + 1] + (l[k + 3] - l[k + 1]) * t;
                    if (steps && g > ObjectField.LaneStairGrade) return $"has a lane at {x:F0},{z:F0} climbing {g:F2}, past the lane stair grade";
                    if (!steps && g > TownStreets.GradeCap(p.LaneClass[k / 4])) return $"has a {p.LaneClass[k / 4]} street at {x:F0},{z:F0} climbing {g:F2} as a ramp, past the street grade";
                    stairs ??= Array.FindAll(field.Roads(), s => s.Kind == RoadSegment.Lane && s.Steps != 0);
                    bool stepped = false;
                    foreach (var s in stairs)
                        if (ObjectField.PointSegment2(x, z, s.X0, s.Z0, s.X1, s.Z1) < 0.01f) { stepped = true; break; }
                    if (steps && !stepped) return $"has a lane at {x:F0},{z:F0} climbing {g:F2} without steps";
                    if (!steps && stepped) return $"has a {p.LaneClass[k / 4]} street at {x:F0},{z:F0} climbing {g:F2} on steps";
                }
            }
            return null;
        }

        static string RegionFault(ObjectField full, ColumnRegion got, ObjectInstance[] placed, int c)
        {
            var columns = new List<ObjectColumn>();
            var owners = new List<ulong>();
            ColumnRegion.Collect(full, placed, columns, owners);
            var want = ColumnRegion.Of(c, columns, owners);
            if (!want.Grid.Equals(got.Grid)) return "has a different grid when built alone";
            if (want.Count != got.Count) return $"holds {got.Count} columns, its placements give {want.Count}";
            for (int k = 0; k < want.Count; k++)
            {
                var x = want.Items[k]; var y = got.Items[k];
                if (want.Owners[k] != got.Owners[k] || x.X != y.X || x.Z != y.Z || x.R != y.R || x.Bottom != y.Bottom || x.Top != y.Top) return $"column {k} differs from its chunk placements";
                if (full.ChunkOf(got.Owners[k]) != c) return $"column {k} belongs to chunk {full.ChunkOf(got.Owners[k])}";
            }
            for (int b = 0; b <= got.Grid.Cells; b++)
                if (want.Starts[b] != got.Starts[b]) return "cell starts differ from its chunk placements";
            for (int b = 0; b < got.Grid.Cells; b++)
                for (int k = got.Starts[b]; k < got.Starts[b + 1]; k++)
                    if ((ColumnRegion.CellOf(got.Items[k].Z) - got.Grid.Z0) * got.Grid.W + ColumnRegion.CellOf(got.Items[k].X) - got.Grid.X0 != b) return $"column {k} sits in the wrong cell";
            return null;
        }

        public const int StructureSweep = 16;

        public static string SeatFault(GeneratedWorld w, TerrainDetail detail, ObjectField field, ObjectInstance o)
        {
            var seat = field.SeatOf(o.Def, o.Variant);
            if (seat == null) return null;
            if (field.IsRingWall(o.Def)) return field.WallLoose(o) is var loose && loose > 0f ? $" floats {loose:F2} m above its lowest ground" : null;
            if (field.IsYardWall(o.Def)) return field.YardWallFault(o);
            if (field.IsTownGate(o.Def)) return field.GateSeatFault(o);
            ObjectField.SeatRange(field.BenchGround, seat, o, out float lo, out float hi);
            if ((field.OnPad(o.Def) || field.IsTownWall(o.Def)) && field.OnPlot(o.X, o.Z, out float top)) lo = hi = top;
            if (o.Y > lo + 0.05f) return $" floats above its lowest seat ({o.Y:F2} vs {lo:F2})";
            if (field.Buried(o, hi)) return $" is buried {hi - o.Y:F2} m at its highest seat";
            return null;
        }

        static void CheckStructures(GeneratedWorld w, TerrainDetail detail, EditGrid grid, ObjectField field, List<string> e)
        {
            int across = field.ChunksAcross, found = 0;
            for (int c = 0; c < across * across && found < StructureSweep; c++)
                foreach (var o in field.Place(c % across, c / across, true))
                {
                    if (ObjectField.Seats(w.Objects.Objects[o.Def]) == null) continue;
                    found++;
                    int own = field.ChunkOf(o.Id), ox = (int)Math.Floor(o.X / field.ChunkMeters), oz = (int)Math.Floor(o.Z / field.ChunkMeters);
                    if (own != c || ox != c % across || oz != c / across) { e.Add($"{w.Objects.Objects[o.Def].Id} at {o.X:F0},{o.Z:F0} leaves its object chunk"); return; }
                    string seat = SeatFault(w, detail, field, o);
                    if (seat != null) { e.Add($"{w.Objects.Objects[o.Def].Id} at {o.X:F0},{o.Z:F0}" + seat); return; }
                }
        }

        public const float BoulderStepM = 1f, BoulderTolerance = 1f;
        public const float BoulderSteepNy = 0.5f, BoulderLowNy = -0.3f, BoulderNormalLift = 0.3f, BoulderNormalShare = 0.1f, BoulderNormalFloor = 2f;

        public static string BoulderNormalFault<TCols>(TCols cols, NetsBuffers m, FeatureEdit b, FeatureEdit[] near, float s) where TCols : struct, IColumnField
        {
            int steep = 0, bad = 0;
            float ex = b.Bx - b.Ax, ey = b.By - b.Ay, ez = b.Bz - b.Az, ll = ex * ex + ey * ey + ez * ez;
            foreach (int t in new HashSet<int>(m.Tris))
            {
                int v = t * 6;
                float x = m.Verts[v], y = m.Verts[v + 1], z = m.Verts[v + 2], ny = m.Verts[v + 4];
                float px = x - b.Ax, py = y - b.Ay, pz = z - b.Az;
                float u = ll > 0 ? Math.Max(0f, Math.Min(1f, (px * ex + py * ey + pz * ez) / ll)) : 0f;
                float qx = px - u * ex, qy = Math.Max(0f, py - u * ey), qz = pz - u * ez, d = (float)Math.Sqrt(qx * qx + qy * qy + qz * qz);
                int ci = (int)Math.Floor(x / s), ck = (int)Math.Floor(z / s);
                float fx = x / s - ci, fz = z / s - ck;
                float ground = (1 - fz) * ((1 - fx) * cols.Height(ci, ck) + fx * cols.Height(ci + 1, ck)) + fz * ((1 - fx) * cols.Height(ci, ck + 1) + fx * cols.Height(ci + 1, ck + 1));
                if (d <= 0f || Math.Abs(d - b.R) > 0.5f * s + b.N || y - ground < 0.5f * s) continue;
                float ty = qy / d;
                if (ty > BoulderSteepNy || ty < BoulderLowNy) continue;
                bool shared = false;
                foreach (var f in near)
                    shared |= (f.Ax != b.Ax || f.Ay != b.Ay || f.Az != b.Az) && f.Kind == FeatureEdit.Add && f.Shape == FeatureEdit.Boulder && f.BoulderDistance(x, y, z) < f.R + s;
                if (shared) continue;
                steep++;
                if (ny - ty > BoulderNormalLift) bad++;
            }
            return bad > Math.Max(BoulderNormalFloor, BoulderNormalShare * steep) ? $" tilts {bad} of {steep} steep-face normals upward" : null;
        }
        public const int BoulderMeshSamples = 12, BoulderFootColumns = 12;
        public const float BoulderFootStep = 0.08f, BoulderFootSkin = 0.05f, BoulderFootRise = 2.25f;

        public const float BoulderStampSlack = 0.2f;

        static void CheckBoulderFoot(TerrainDetail detail, float cm, FeatureEdit b, List<string> e)
        {
            string gap = BoulderFootGap(detail, cm, b) ?? BoulderStampFault(detail, cm, b);
            if (gap != null) e.Add(gap);
        }

        public static string BoulderFootGap(TerrainDetail detail, float cm, FeatureEdit b)
        {
            for (int j = 0; j <= BoulderFootColumns; j++)
                for (int i = 0; i <= BoulderFootColumns; i++)
                {
                    float x = b.MinX + (b.MaxX - b.MinX) * i / BoulderFootColumns, z = b.MinZ + (b.MaxZ - b.MinZ) * j / BoulderFootColumns;
                    float ground = ObjectField.GroundAt(detail, cm, x, z);
                    bool air = false;
                    for (float y = ground + BoulderFootSkin; y <= b.MaxY; y += BoulderFootStep * b.R)
                    {
                        if (!b.Reach(x, y, z, out _)) { air = true; continue; }
                        if (air) return $"boulder at {x:F1},{z:F1} leaves an overhang gap {y - ground:F2} m above its base";
                        break;
                    }
                }
            return null;
        }

        public static string BoulderStampFault(TerrainDetail detail, float cm, FeatureEdit b)
        {
            var stamps = new List<ObjectColumn>();
            ObjectField.BoulderOutline(b, detail, cm, stamps);
            for (int j = 0; j <= BoulderFootColumns; j++)
                for (int i = 0; i <= BoulderFootColumns; i++)
                {
                    float x = b.MinX + (b.MaxX - b.MinX) * i / BoulderFootColumns, z = b.MinZ + (b.MaxZ - b.MinZ) * j / BoulderFootColumns, past = float.MaxValue;
                    foreach (var c in stamps) past = Math.Min(past, (float)Math.Sqrt((x - c.X) * (x - c.X) + (z - c.Z) * (z - c.Z)) - c.R);
                    bool solid = b.BoulderDistance(x, ObjectField.GroundAt(detail, cm, x, z) + BoulderFootSkin, z) < b.R;
                    if (solid && stamps.Count == 0) return $"boulder at {b.Ax:F1},{b.Az:F1} leaves no contact stamp";
                    if (solid ? past > BoulderStampSlack * b.R : past < -BoulderStampSlack * b.R) return $"boulder at {x:F1},{z:F1} has its contact stamp {Math.Abs(past):F2} m off its foot";
                }
            return null;
        }

        public static void CheckBoulders(GeneratedWorld w, TerrainDetail detail, EditGrid grid, List<string> e)
        {
            var edits = grid.Edits;
            int n = w.Config.Size;
            float cm = w.Config.CellMeters, span = w.Config.ObjectTile * cm, worldM = n * cm;
            var bed = RiverBedCells(w, out var segs);
            var ids = new List<int>();
            var boulders = new List<int>();
            for (int q = 0; q < edits.Length; q++)
            {
                var b = edits[q];
                if (b.Shape != FeatureEdit.Boulder) continue;
                float x = 0.5f * (b.MinX + b.MaxX), z = 0.5f * (b.MinZ + b.MaxZ), r = 0.5f * Math.Max(b.MaxX - b.MinX, b.MaxZ - b.MinZ) - b.FlankPad;
                string at = $"boulder at {x:F0},{z:F0}";
                if (b.Kind != FeatureEdit.Add) { e.Add(at + " carves solid"); return; }
                float cx0 = (float)Math.Floor(x / span) * span, cz0 = (float)Math.Floor(z / span) * span;
                if (b.MinX < cx0 || b.MaxX >= Math.Min(cx0 + span, worldM) || b.MinZ < cz0 || b.MaxZ >= Math.Min(cz0 + span, worldM)) { e.Add(at + " leaves its object chunk"); return; }
                int gx = Math.Min(n - 1, (int)(x / cm + 0.5f)), gz = Math.Min(n - 1, (int)(z / cm + 0.5f)), i = gz * n + gx;
                float ground = ObjectField.GroundAt(detail, cm, x, z);
                if (w.Sea[i]) { e.Add(at + " stands in the sea"); return; }
                int lake = w.Water.Lake(i);
                if (lake >= 0 || (lake = NearLake(w, gx, gz, ground)) >= 0) { e.Add(at + $" stands in lake {lake}"); return; }
                if (OnBed(bed, segs, i, x, z, r)) { e.Add(at + " lies on a river bed"); return; }
                grid.Near(x - r, z - r, x + r, z + r, ids);
                bool chock = false;
                foreach (int f in ids)
                {
                    float p = edits[f].FlankPad;
                    if (edits[f].MaxX - p <= x - r || edits[f].MinX + p >= x + r || edits[f].MaxZ - p <= z - r || edits[f].MinZ + p >= z + r) continue;
                    if (edits[f].Shape == FeatureEdit.SlotCanyon) chock = true;
                    else if (edits[f].Shape != FeatureEdit.Boulder && edits[f].Shape != FeatureEdit.Trail && !edits[f].Tread && !edits[f].PadRoad && !edits[f].Link) { e.Add(at + " overlaps a terrain feature"); return; }
                }
                if (!chock) boulders.Add(q);
            }
            int found = e.Count;
            foreach (int q in boulders)
            {
                CheckBoulderFoot(detail, cm, edits[q], e);
                if (e.Count > found) return;
            }
            int samples = Math.Min(BoulderMeshSamples, boulders.Count);
            for (int k = 0; k < samples; k++)
            {
                var b = edits[boulders[(int)((long)k * boulders.Count / samples)]];
                int before = e.Count;
                CheckBoulderMesh(detail, grid, b, e);
                if (e.Count == before) CheckBoulderFade(detail, grid, b, e);
                if (e.Count > before) return;
            }
        }

        static FeatureEdit[] NearAt(EditGrid grid, float s, int x0, int z0, int cells, List<int> ids)
        {
            float bx0 = x0 * s, bz0 = z0 * s, bx1 = (x0 + cells) * s, bz1 = (z0 + cells) * s;
            grid.Near(bx0 - FeatureEdit.NearSteps * s, bz0 - FeatureEdit.NearSteps * s, bx1 + FeatureEdit.NearSteps * s, bz1 + FeatureEdit.NearSteps * s, ids);
            var near = new List<FeatureEdit>();
            foreach (int q in ids) if (grid.Edits[q].MeshedIn(s, bx0, bz0, bx1, bz1)) near.Add(grid.Edits[q].AtStep(s));
            return near.ToArray();
        }

        static NetsChunk BoulderChunk(FeatureEdit b, float s)
        {
            int x0 = (int)Math.Floor(b.MinX / s) - 3, z0 = (int)Math.Floor(b.MinZ / s) - 3;
            int cells = Math.Max((int)Math.Ceiling(b.MaxX / s) + 3 - x0, (int)Math.Ceiling(b.MaxZ / s) + 3 - z0);
            return new NetsChunk { X0 = x0, Z0 = z0, Cells = cells, StepM = s };
        }

        static void MeshBoulder(TerrainDetail detail, EditArray list, NetsChunk c, out NetsBuffers m, out NetsBuffers g, out NetsBuffers h)
        {
            float s = c.StepM;
            var cols = new DetailColumns { Detail = detail, StepM = s };
            SurfaceNets.HeightRange(cols, c, out int jMin, out int jMax);
            foreach (var f in list.Items)
            {
                jMin = Math.Min(jMin, (int)Math.Floor(f.MinY / s) - 2);
                jMax = Math.Max(jMax, (int)Math.Floor(f.MaxY / s) + 3);
            }
            m = new NetsBuffers();
            SurfaceNets.Edited(cols, list, c, ref m);
            g = new NetsBuffers();
            SurfaceNets.General(new EditedSolid<DetailColumns, EditArray> { Columns = cols, Edits = list, StepM = s }, c, jMin, jMax, ref g);
            h = new NetsBuffers();
            SurfaceNets.Heightfield(cols, c, ref h);
        }

        static void CheckBoulderFade(TerrainDetail detail, EditGrid grid, FeatureEdit b, List<string> e)
        {
            string at = $"boulder at {b.Ax:F0},{b.Az:F0}";
            float s = BoulderStepM;
            while (b.R >= FeatureEdit.MinMeshSteps * s) s *= 2;
            if (s > NearField.NodeStep(NearField.NodeLevels - 1)) return;
            var a = b.AtStep(s);
            if (a.R < FeatureEdit.MinMeshSteps * s || Math.Abs(a.MaxY - b.MaxY) > 1e-3f) { e.Add(at + $" does not keep its top when it fades at step {s:F0}"); return; }
            var c = BoulderChunk(a, s);
            var list = new EditArray { Items = NearAt(grid, s, c.X0, c.Z0, c.Cells, new List<int>()) };
            MeshBoulder(detail, list, c, out var m, out var g, out var h);
            if (!m.SameSurfaceAs(g)) e.Add(at + $" faded mesh at step {s:F0} differs from the general mesher");
            if (m.SameSurfaceAs(h)) e.Add(at + $" vanishes at step {s:F0} instead of fading");
        }

        static void CheckBoulderMesh(TerrainDetail detail, EditGrid grid, FeatureEdit b, List<string> e)
        {
            float s = b.Fine ? 0.5f * NearField.NodeStep(0) : BoulderStepM;
            string at = $"boulder at {b.Ax:F0},{b.Az:F0}";
            if (!b.MeshedIn(s, b.MinX, b.MinZ, b.MaxX, b.MaxZ)) { e.Add(at + " is too small to mesh at the finest step"); return; }
            var c = BoulderChunk(b, s);
            var list = new EditArray { Items = NearAt(grid, s, c.X0, c.Z0, c.Cells, new List<int>()) };
            MeshBoulder(detail, list, c, out var m, out var g, out var h);
            if (!m.SameSurfaceAs(g)) e.Add(at + " mesh differs from the general mesher");
            if (m.SameSurfaceAs(h)) e.Add(at + " leaves the ground unchanged");
            string tilt = BoulderNormalFault(new DetailColumns { Detail = detail, StepM = s }, m, b, list.Items, s);
            if (tilt != null) e.Add(at + tilt);
            var ground = new DetailGround { Detail = detail };
            float mx = 0.5f * (b.Ax + b.Bx), mz = 0.5f * (b.Az + b.Bz), top = TopAt(b, mx, mz);
            foreach (var f in list.Items) top = Math.Max(top, TopAt(f, mx, mz));
            float wx = mx, wy = top + Walk.StepUp, wz = mz;
            Walk.Step(ground, list, Features.LatticeStepM, ref wx, ref wy, ref wz, 0, 0, Walk.Reach);
            float meshTop = float.NegativeInfinity;
            foreach (int t in m.Tris)
            {
                int v = t * 6;
                float vx = m.Verts[v], vy = m.Verts[v + 1], vz = m.Verts[v + 2];
                if (Math.Abs(vx - mx) <= s && Math.Abs(vz - mz) <= s) meshTop = Math.Max(meshTop, vy);
                if (vx < b.MinX || vx > b.MaxX || vz < b.MinZ || vz > b.MaxZ || vy < b.MinY) continue;
                bool solid = false, open = false;
                for (int dz = -1; dz <= 1 && !(solid && open); dz++)
                    for (int dy = -1; dy <= 1 && !(solid && open); dy++)
                        for (int dx = -1; dx <= 1 && !(solid && open); dx++)
                        {
                            float d = Walk.Solid(ground, list, Features.LatticeStepM, vx + dx * Features.LatticeStepM, vy + dy * Features.LatticeStepM, vz + dz * Features.LatticeStepM);
                            solid |= d >= 0; open |= d < 0;
                        }
                if (!(solid && open)) { e.Add(at + $" collision misses mesh vertex {vx:F1},{vy:F1},{vz:F1}"); return; }
            }
            if (Math.Abs(wy - top) > Walk.Probe) e.Add(at + $" walker stands at {wy:F2}, boulder top is {top:F2}");
            float high = top;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    foreach (var f in list.Items) high = Math.Max(high, TopAt(f, mx + dx * s, mz + dz * s));
            if (meshTop < top - BoulderTolerance || meshTop > high + BoulderTolerance) e.Add(at + $" mesh top {meshTop:F2} misses boulder top {top:F2}");
        }

        static float TopAt(FeatureEdit f, float x, float z)
        {
            if (f.Kind != FeatureEdit.Add || f.Shape != FeatureEdit.Boulder) return float.NegativeInfinity;
            float ex = f.Bx - f.Ax, ez = f.Bz - f.Az, ll = ex * ex + ez * ez;
            float best = TopAlong(f, x, z, ll > 0 ? Math.Max(0f, Math.Min(1f, ((x - f.Ax) * ex + (z - f.Az) * ez) / ll)) : 0f);
            if (f.Ay != f.By)
                for (int i = 0; i <= TopSamples; i++) best = Math.Max(best, TopAlong(f, x, z, i / (float)TopSamples));
            return best;
        }

        const int TopSamples = 64;

        static float TopAlong(FeatureEdit f, float x, float z, float t)
        {
            float qx = x - f.Ax - t * (f.Bx - f.Ax), qz = z - f.Az - t * (f.Bz - f.Az), dd = f.R * f.R - qx * qx - qz * qz;
            if (dd <= 0) return float.NegativeInfinity;
            float y = f.Ay + t * (f.By - f.Ay), r = f.R - f.Weathering(x, y + (float)Math.Sqrt(dd), z);
            dd = r * r - qx * qx - qz * qz;
            return dd > 0 ? y + (float)Math.Sqrt(dd) : float.NegativeInfinity;
        }

        static List<int> ObjectChunks(GeneratedWorld w, FeatureEdit[] edits, float[] bogs, float[] sands, int across, float span)
        {
            var picked = new List<int>();
            foreach (var f in edits)
            {
                int c = Math.Min(across - 1, (int)(f.Az / span)) * across + Math.Min(across - 1, (int)(f.Ax / span));
                if (!picked.Contains(c)) picked.Add(c);
                if (picked.Count >= ObjectCheckChunks / 2) break;
            }
            for (int k = 0; k < bogs.Length && k < 2 * ObjectField.BogStride; k += ObjectField.BogStride)
            {
                int c = Math.Min(across - 1, (int)(bogs[k + 1] / span)) * across + Math.Min(across - 1, (int)(bogs[k] / span));
                if (!picked.Contains(c)) picked.Add(c);
            }
            for (int k = 0; k < sands.Length && k < 2 * ObjectField.BogStride; k += ObjectField.BogStride)
            {
                int c = Math.Min(across - 1, (int)(sands[k + 1] / span)) * across + Math.Min(across - 1, (int)(sands[k] / span));
                if (!picked.Contains(c)) picked.Add(c);
            }
            int quota = picked.Count + ObjectCheckChunks / 2;
            var rivers = new List<int>();
            foreach (var r in w.Water.Rivers)
            {
                if (r.X.Count == 0) continue;
                int k = r.X.Count / 2;
                int c = Math.Min(across - 1, (int)(r.Y[k] * w.Config.CellMeters / span)) * across + Math.Min(across - 1, (int)(r.X[k] * w.Config.CellMeters / span));
                if (!picked.Contains(c)) picked.Add(c);
                if (picked.Count >= quota) break;
            }
            return picked;
        }

        static bool OnBank(GeneratedWorld w, TerrainDetail detail, int site, float x, float z, float ground)
        {
            if (BankSites.Nearest(detail.Cells, x, z, out var q, out float d, out float t))
            {
                float hw = q.Wa + (q.Wb - q.Wa) * t;
                if (d <= hw + NearField.Bank(hw) + BankSites.ReachPadM && BankSites.InBand(site, ground - (q.Sa + (q.Sb - q.Sa) * t))) return true;
            }
            if (site != BankSites.Reed) return false;
            int n = w.Config.Size, rs = w.Config.ReferenceStride, last = NodeLayout.Across(n, rs) - 1;
            float rcm = w.Config.ReferenceCellMeters;
            int gx = Math.Min(last, (int)(x / rcm + 0.5f)) * rs, gz = Math.Min(last, (int)(z / rcm + 0.5f)) * rs;
            for (int dz = -rs; dz <= rs; dz++)
                for (int dx = -rs; dx <= rs; dx++)
                {
                    int ax = gx + dx, az = gz + dz;
                    if (ax < 0 || az < 0 || ax >= n || az >= n) continue;
                    int l = w.Water.Lake(az * n + ax);
                    if (l >= 0 && BankSites.InBand(site, ground - w.Water.Lakes[l].Level)) return true;
                }
            return false;
        }

        static int NearLake(GeneratedWorld w, int gx, int gz, float y)
        {
            int n = w.Config.Size, rs = w.Config.ReferenceStride;
            for (int dz = -rs; dz <= rs; dz++)
                for (int dx = -rs; dx <= rs; dx++)
                {
                    int ax = gx + dx, az = gz + dz;
                    if (ax < 0 || az < 0 || ax >= n || az >= n) continue;
                    int l = w.Water.Lake(az * n + ax);
                    if (l >= 0 && y < w.Water.Lakes[l].Level) return l;
                }
            return -1;
        }

        static List<int>[] RiverBedCells(GeneratedWorld w, out List<float[]> segs)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            var cells = new List<int>[n * n];
            segs = new List<float[]>();
            foreach (var r in w.Water.Rivers)
                for (int k = 0; k + 1 < r.X.Count; k++)
                {
                    float ax = r.X[k] * cm, az = r.Y[k] * cm, bx = r.X[k + 1] * cm, bz = r.Y[k + 1] * cm;
                    float hw = 0.5f * Math.Max(r.Width[k], r.Width[k + 1]), pad = hw + 30f;
                    int id = segs.Count;
                    segs.Add(new[] { ax, az, bx, bz, hw });
                    int x0 = Math.Max(0, (int)Math.Floor((Math.Min(ax, bx) - pad) / cm)), x1 = Math.Min(n - 1, (int)Math.Ceiling((Math.Max(ax, bx) + pad) / cm));
                    int z0 = Math.Max(0, (int)Math.Floor((Math.Min(az, bz) - pad) / cm)), z1 = Math.Min(n - 1, (int)Math.Ceiling((Math.Max(az, bz) + pad) / cm));
                    for (int gz = z0; gz <= z1; gz++)
                        for (int gx = x0; gx <= x1; gx++)
                            (cells[gz * n + gx] ??= new List<int>()).Add(id);
                }
            return cells;
        }

        static bool OnBed(List<int>[] cells, List<float[]> segs, int i, float x, float z, float r)
        {
            if (cells[i] == null) return false;
            foreach (int id in cells[i])
            {
                var s = segs[id];
                float bx = s[2] - s[0], bz = s[3] - s[1], l2 = bx * bx + bz * bz;
                float t = l2 > 0 ? Math.Max(0, Math.Min(1, ((x - s[0]) * bx + (z - s[1]) * bz) / l2)) : 0;
                float ex = x - s[0] - bx * t, ez = z - s[1] - bz * t;
                if (ex * ex + ez * ez < (s[4] + r) * (s[4] + r)) return true;
            }
            return false;
        }

        static void CheckObjectIds(ObjectField field, ObjectInstance[] a, int chunk, List<string> e)
        {
            var lib = field.Library;
            var ids = new HashSet<ulong>();
            foreach (var o in a)
            {
                if (!ids.Add(o.Id)) { e.Add($"object id {o.Id:x} repeats in chunk {chunk}"); return; }
                if (field.IsLoneKind(o.Def) && !ObjectIds.IsLone(o.Id)) { e.Add($"lone {lib.Objects[o.Def].Id} at {o.X:F0},{o.Z:F0} holds id {o.Id:x}, not a lone anchor"); return; }
                if (field.ChunkOf(o.Id) != chunk || ObjectIds.Key(o.Id) != lib.Objects[o.Def].Key) { e.Add($"object id {o.Id:x} does not name chunk {chunk} key {lib.Objects[o.Def].Key}"); return; }
            }
        }

        static bool SolidIdsMatch(ObjectInstance[] all, ObjectInstance[] solid)
        {
            var byId = new Dictionary<ulong, ObjectInstance>();
            foreach (var o in all) byId[o.Id] = o;
            foreach (var o in solid)
                if (!byId.TryGetValue(o.Id, out var p) || p.X != o.X || p.Z != o.Z || p.Def != o.Def) return false;
            return true;
        }

        static bool SameObjects(ObjectInstance[] a, ObjectInstance[] b)
        {
            if (a.Length != b.Length) return false;
            for (int k = 0; k < a.Length; k++)
            {
                var p = a[k]; var q = b[k];
                if (p.Id != q.Id || p.Def != q.Def || p.Variant != q.Variant || p.X != q.X || p.Y != q.Y || p.Z != q.Z || p.Size != q.Size || p.Qx != q.Qx || p.Qy != q.Qy || p.Qz != q.Qz || p.Qw != q.Qw) return false;
            }
            return true;
        }

        public const float RoomEdge = 0.01f;

        public static string InteriorFreezeFault(int shape, ulong key) => InteriorFreezeFault(shape, Structures.Layout(shape, key));

        public static string InteriorFreezeFault(int shape, StructureLayout l)
        {
            var allowed = new bool[l.Pieces.Count];
            foreach (var a in l.Inside)
            {
                if (a.Kind == Structures.InsideFurnish && !Structures.HasTemplate(shape)) return $"shape {shape} adds interior furnishing; interiors are templates now";
                for (int i = a.Start; i < a.End; i++) allowed[i] = true;
            }
            for (int i = 0; i < l.Pieces.Count; i++)
            {
                if (allowed[i]) continue;
                var p = l.Pieces[i];
                float c = Math.Abs(l.RoomCos * p.C + l.RoomSin * p.S), s = Math.Abs(l.RoomCos * p.S - l.RoomSin * p.C), ax = 0.5f * (c * p.Sx + s * p.Sz), az = 0.5f * (s * p.Sx + c * p.Sz);
                Structures.ToRoom(l.RoomCos, l.RoomSin, p.X, p.Z, out float px, out float pz);
                foreach (var r in l.Rooms)
                    if (px - ax > r.X0 + RoomEdge * p.Unit && px + ax < r.X1 - RoomEdge * p.Unit && pz - az > r.Z0 + RoomEdge * p.Unit && pz + az < r.Z1 - RoomEdge * p.Unit
                        && p.Y > r.Y0 + RoomEdge * p.Unit && p.Y + p.Sy < r.Y1 - RoomEdge * p.Unit)
                        return $"shape {shape} piece {i} (material {p.M}) at {p.X / p.Unit:F2},{p.Y / p.Unit:F2},{p.Z / p.Unit:F2} m lies inside room {r.Floor}";
            }
            return null;
        }

        public static string InteriorTemplateFault(StructureLayout l, InteriorTemplate t)
        {
            float u = t.Unit, edge = RoomEdge * u, inset = Structures.WallInner * u;
            if (t.Rooms.Length == 0 || u <= 0) return "template has no rooms";
            if (t.Slots.Length > InteriorTemplate.Outside) return $"template has {t.Slots.Length} slots, more than {InteriorTemplate.Outside - 1}";
            if (l.Columns.Count == 0) return "building has no footprint columns";
            float fx0 = float.MaxValue, fx1 = float.MinValue, fz0 = float.MaxValue, fz1 = float.MinValue;
            foreach (var c in l.Columns)
            {
                Structures.ToRoom(t.C, t.S, c.X, c.Z, out float cx, out float cz);
                fx0 = Math.Min(fx0, cx - c.R); fx1 = Math.Max(fx1, cx + c.R); fz0 = Math.Min(fz0, cz - c.R); fz1 = Math.Max(fz1, cz + c.R);
            }
            for (int r = 0; r < t.Rooms.Length; r++)
            {
                var m = t.Rooms[r];
                if (m.X0 < fx0 - edge || m.X1 > fx1 + edge || m.Z0 < fz0 - edge || m.Z1 > fz1 + edge) return $"room {r} leaves the footprint";
            }
            bool door = false;
            for (int i = 0; i < t.Portals.Length; i++)
            {
                var p = t.Portals[i];
                if (p.RoomA >= t.Rooms.Length) return $"portal {i} has no room";
                if (p.Kind == Structures.PortalStair)
                {
                    if (p.RoomB >= t.Rooms.Length || t.Rooms[p.RoomA].Floor + 1 != t.Rooms[p.RoomB].Floor || !Structures.InPlan(t, p.RoomA, p.X, p.Z) || !Structures.InPlan(t, p.RoomB, p.X, p.Z)) return $"stair {i} joins rooms {p.RoomA} and {p.RoomB}, which are not one above the other";
                    continue;
                }
                Structures.ToRoom(t.C, t.S, Structures.Cos16(p.Facing), Structures.Sin16(p.Facing), out float fx, out float fz);
                if (Math.Max(Math.Abs(fx), Math.Abs(fz)) < 0.5f * (1 + Structures.Cos16(1))) return $"portal {i} faces off the room axes";
                var m = t.Rooms[p.RoomA];
                Structures.ToRoom(t.C, t.S, p.X, p.Z, out float px, out float pz);
                float nx = Math.Abs(fx) >= Math.Abs(fz) ? Math.Sign(fx) : 0, nz = Math.Abs(fx) >= Math.Abs(fz) ? 0 : Math.Sign(fz), cx = 0.5f * (m.X0 + m.X1), cz = 0.5f * (m.Z0 + m.Z1);
                float hn = Math.Abs(nx) * 0.5f * (m.X1 - m.X0) + Math.Abs(nz) * 0.5f * (m.Z1 - m.Z0), ht = Math.Abs(nz) * 0.5f * (m.X1 - m.X0) + Math.Abs(nx) * 0.5f * (m.Z1 - m.Z0);
                float off = (px - cx) * nx + (pz - cz) * nz - hn, side = Math.Abs((px - cx) * nz - (pz - cz) * nx) + NoiseTextures.FromHalf(p.HalfW);
                if (Math.Abs(off - inset) > edge || side > ht + inset + edge) return $"portal {i} at {p.X:F3},{p.Z:F3} is not on a wall of room {p.RoomA}";
                if (p.RoomB != InteriorTemplate.Outside)
                {
                    if (p.RoomB >= t.Rooms.Length || p.RoomB == p.RoomA) return $"portal {i} has a bad second room";
                    var b = t.Rooms[p.RoomB];
                    float bx = 0.5f * (b.X0 + b.X1), bz = 0.5f * (b.Z0 + b.Z1), bn = Math.Abs(nx) * 0.5f * (b.X1 - b.X0) + Math.Abs(nz) * 0.5f * (b.Z1 - b.Z0);
                    if (Math.Abs((bx - px) * nx + (bz - pz) * nz - bn - inset) > edge) return $"portal {i} at {p.X:F3},{p.Z:F3} is not on a wall of room {p.RoomB}";
                }
                if (p.Y - NoiseTextures.FromHalf(p.HalfH) < m.Y0 - edge || p.Y + NoiseTextures.FromHalf(p.HalfH) > m.Y1 + edge) return $"portal {i} leaves the height of room {p.RoomA}";
                if (p.Kind == Structures.PortalDoor && Math.Abs(p.X - l.DoorX) <= edge && Math.Abs(p.Z - l.DoorZ) <= edge) door = true;
            }
            if (!door) return $"no door portal at the door {l.DoorX:F3},{l.DoorZ:F3}";
            for (int i = 0; i < t.Slots.Length; i++)
            {
                var s = t.Slots[i];
                if (s.Room >= t.Rooms.Length || !Structures.InRoom(t, s.Room, s))
                    return $"slot {i} (role {s.Role}) lies outside its room";
            }
            return null;
        }

        public static void CheckInteriors(ObjectLibrary lib, PartShapes shapes, List<string> e)
        {
            var all = new List<(int Def, int Part, int Variant)>();
            for (int def = 0; def < lib.Objects.Count; def++)
                for (int p = 0; p < lib.Objects[def].Parts.Count; p++)
                    for (int v = 0; v < lib.Objects[def].Variants && ObjectPart.IsStructure(lib.Objects[def].Parts[p].Shape); v++) all.Add((def, p, v));
            var found = new string[all.Count];
            Workers.For(0, all.Count, k => found[k] = InteriorFault(lib, shapes, all[k].Def, all[k].Part, all[k].Variant));
            for (int k = 0; k < found.Length; k++)
                if (found[k] != null) e.Add($"interiors: {lib.Objects[all[k].Def].Id} variant {all[k].Variant}: {found[k]}");
        }

        static string InteriorFault(ObjectLibrary lib, PartShapes shapes, int def, int p, int v)
        {
            var d = lib.Objects[def];
            int shape = d.Parts[p].Shape;
            ulong key = ObjectMeshes.Key(d.Id, p, v);
            var l = Structures.Layout(shape, key);
            var t = Structures.Template(shape, key);
            string f = Structures.HasTemplate(shape) ? InteriorFreezeFault(shape, l) : null;
            if (f == null && t != null) f = InteriorTemplateFault(l, t);
            f ??= AtSizes(d.Placement, size => DoorFault(lib, shapes, def, p, v, size, l));
            f ??= RoomWalkFault(lib, shapes, def, p, v, d.Placement.SizeMinM, l);
            f ??= StairFault(l);
            bool lined = p == 0 && t != null;
            if (f != null || l.Rooms.Count == 0) return f;
            var parts = new ObjectMesh[2];
            var room = Structures.Build(shape, key, 0, 0, lined ? Structures.LiningRoom : 0, false, parts);
            f = ShellFault(new Structures.SurfaceGrid(Triangles(parts[0])), l, true);
            return f ?? (lined ? LiningFault(Triangles(parts[1]), Triangles(room), l, t) : null);
        }

        public const float StairRiseM = 0.25f, StairRunM = 0.25f, StairWideM = 0.9f, StairHeadM = 2.1f, LadderRiseM = 0.4f, StairSlackM = 0.005f;

        public static string StairFault(StructureLayout l)
        {
            if (l.Stairs.Count == 0) return null;
            float u = l.RoomUnit;
            var tris = new Structures.SurfaceGrid(Structures.SurfaceTris(l, true));
            for (int i = 0; i < l.Stairs.Count; i++)
            {
                var s = l.Stairs[i];
                float most = s.Ladder ? LadderRiseM : StairRiseM, least = s.Ladder ? 0 : StairRunM;
                if (s.Rise > (most + StairSlackM) * u || s.Run < (least - StairSlackM) * u || 2 * s.HalfW < StairWideM * u) return $"stair {i} rises {s.Rise / u:F2} m over {s.Run / u:F2} m and is {2 * s.HalfW / u:F2} m wide";
                int n = (int)Math.Round((s.Y1 - s.Y0) / s.Rise);
                float dx = (s.X1 - s.X0) / (n - 1), dz = (s.Z1 - s.Z0) / (n - 1), run = (float)Math.Sqrt(dx * dx + dz * dz);
                for (int k = 0; k <= n; k++)
                    for (int e = -1; e <= 1; e++)
                    {
                        float across = 0.45f * StairWideM * u * e / run, y = s.Y0 + s.Rise * k, x = s.X0 + dx * (k - 0.5f) - dz * across, z = s.Z0 + dz * (k - 0.5f) + dx * across, over = tris.Over(x, z, y + 0.1f * u) - y;
                        if (over < StairHeadM * u) return $"stair {i} leaves {over / u:F2} m head room over tread {k} of {n}";
                    }
            }
            return null;
        }

        static string AtSizes(ObjectPlacement at, Func<float, string> fault) => fault(at.SizeMinM) ?? (at.SizeMaxM == at.SizeMinM ? null : fault(at.SizeMaxM));

        public struct FlatGround : IGroundHeight
        {
            public float H;

            public float HeightAt(float x, float z) => H;
        }

        public const float FloodPerM = 4f, FloodMarginM = Walk.Radius + 1.5f;

        public static void FloodBox(List<ObjectColumn> cols, out int x0, out int x1, out int z0, out int z1)
        {
            float lx = float.MaxValue, hx = float.MinValue, lz = float.MaxValue, hz = float.MinValue;
            foreach (var c in cols) { float r = c.Reach; lx = Math.Min(lx, c.X - r); hx = Math.Max(hx, c.X + r); lz = Math.Min(lz, c.Z - r); hz = Math.Max(hz, c.Z + r); }
            x0 = (int)Math.Floor((lx - FloodMarginM) * FloodPerM); x1 = (int)Math.Ceiling((hx + FloodMarginM) * FloodPerM);
            z0 = (int)Math.Floor((lz - FloodMarginM) * FloodPerM); z1 = (int)Math.Ceiling((hz + FloodMarginM) * FloodPerM);
        }

        public static HashSet<(int X, int Z, float Y)> Flood(List<ObjectColumn> cols, float ground, (int X, int Z, float Y)? from = null, bool body = true, Func<float, float, float, bool> shut = null, bool toEdge = false)
        {
            var table = ColumnRegions.Whole(cols);
            var flat = new FlatGround { H = ground };
            FloodBox(cols, out int x0, out int x1, out int z0, out int z1);
            var seen = new HashSet<(int X, int Z, float Y)>();
            if (from != null) seen.Add(from.Value);
            for (int x = x0; x <= x1 && from == null; x++) { seen.Add((x, z0, ground)); seen.Add((x, z1, ground)); }
            for (int z = z0; z <= z1 && from == null; z++) { seen.Add((x0, z, ground)); seen.Add((x1, z, ground)); }
            var open = new Queue<(int X, int Z, float Y)>(seen);
            while (open.Count > 0)
            {
                var p = open.Dequeue();
                if (toEdge && (p.X == x0 || p.X == x1 || p.Z == z0 || p.Z == z1)) break;
                for (int k = 0; k < 9; k++)
                {
                    int nx = p.X + k / 3 - 1, nz = p.Z + k % 3 - 1;
                    if (k == 4 || nx < x0 || nx > x1 || nz < z0 || nz > z1) continue;
                    float x = p.X / FloodPerM, y = p.Y, z = p.Z / FloodPerM, tx = nx / FloodPerM, tz = nz / FloodPerM;
                    bool moved = body
                        ? Walk.Step(flat, default(NoEdits), table, 1, ref x, ref y, ref z, tx - x, tz - z, Walk.Reach)
                        : Walk.Step(flat, default(NoEdits), new ColumnsBelow<ColumnRegions> { Table = table, Top = y + Walk.StepUp }, 1, ref x, ref y, ref z, tx - x, tz - z, Walk.Reach);
                    if (moved && x == tx && z == tz && !(shut != null && shut(x, y, z)) && seen.Add((nx, nz, y))) open.Enqueue((nx, nz, y));
                }
            }
            return seen;
        }

        static bool WalkTo<T>(T table, ref float x, ref float y, ref float z, float tx, float tz, List<(float X, float Y, float Z)> path = null) where T : struct, IColumnTable
        {
            float dx = tx - x, dz = tz - z, x0 = x, z0 = z;
            int n = Math.Max(1, (int)Math.Ceiling(2 * (float)Math.Sqrt(dx * dx + dz * dz) / Walk.Radius));
            for (int k = 1; k <= n; k++)
            {
                float nx = x0 + dx * k / n, nz = z0 + dz * k / n;
                Walk.Step(default(FlatGround), default(NoEdits), table, 1, ref x, ref y, ref z, nx - x, nz - z, Walk.Reach);
                if (Math.Abs(x - nx) > 1e-3f || Math.Abs(z - nz) > 1e-3f) return false;
                path?.Add((x, y, z));
            }
            return true;
        }

        static (float Under, float X, float Z) LowestOver(Structures.SurfaceGrid tris, ObjectPart p, float size, float sink, List<(float X, float Y, float Z)> path)
        {
            const int Sub = 4;
            const float Rise = 0.3f;
            var low = (Under: float.PositiveInfinity, X: 0f, Z: 0f);
            for (int i = 1; i < path.Count; i++)
                for (int k = 0; k <= Sub; k++)
                {
                    var (a, b) = (path[i - 1], path[i]);
                    float t = (float)k / Sub, x = a.X + (b.X - a.X) * t, z = a.Z + (b.Z - a.Z) * t, y = 2 * k <= Sub ? a.Y : b.Y;
                    float over = tris.Over((x / size - p.OffsetX) / p.ScaleX, (z / size - p.OffsetZ) / p.ScaleZ, ((y + sink + Rise) / size - p.OffsetY) / p.ScaleY);
                    float under = size * (p.OffsetY + p.ScaleY * over) - sink - y;
                    if (under < low.Under) low = (under, x, z);
                }
            return low;
        }

        public static float[] Triangles(ObjectMesh m)
        {
            var tris = new float[3 * m.Indices.Length];
            for (int i = 0; i < tris.Length; i++) tris[i] = m.Positions[3 * m.Indices[i / 3] + i % 3];
            return tris;
        }

        public static string LiningFault(float[] outside, float[] inside, StructureLayout l, InteriorTemplate t)
        {
            const int Across = 48, Up = 24;
            if (inside.Length == 0) return "its inside mesh is empty";
            var lining = new Structures.SurfaceGrid(inside);
            var both = new Structures.SurfaceGrid(outside.Concat(inside).ToArray());
            var turned = (float[])outside.Clone();
            string f = ShellFault(both, l, true);
            if (f != null) return "with its lining, " + f;
            for (int i = 0; i < turned.Length; i += 9)
                for (int c = 3; c < 6; c++) (turned[i + c], turned[i + c + 3]) = (turned[i + c + 3], turned[i + c]);
            var seen = new Structures.SurfaceGrid(turned);
            f = ShellFault(seen, l, false) ?? WallFault(seen, l);
            if (f != null) return "the outside alone lets light in: " + f;
            float unit = l.RoomUnit, wall = 2.2f * Structures.WallInner * unit;
            var shell = new Structures.SurfaceGrid(Within(outside, l, wall));
            var wallPosts = Structures.WallPosts(l);
            var onPlane = new List<(float At, float Y, float W, float H, bool Window, bool Blind, bool Arched)>();
            int bare = 0, shut = 0, posts = 0, left = 0, through = 0;
            var slants = new Structures.SurfaceGrid[4];
            for (int side = 0; side < 4; side++)
            {
                float sx = SideX(side), sz = SideX(side ^ 2);
                float least = LeastOut(l, sx, sz) - PostViewM * unit;
                var facing = Toward(lining, l, sx, sz, least);
                var outer = Toward(shell, l, sx, sz, least);
                foreach (var r in l.Rooms)
                {
                    float plane = Math.Max(sx * r.X0, sx * r.X1) + Math.Max(sz * r.Z0, sz * r.Z1);
                    foreach (var (x, z, y) in wallPosts)
                        if (Math.Abs(sx * x + sz * z - plane) < OpeningDeepM * unit && y > r.Y0 && y < r.Y1 && (sx != 0 ? z > r.Z0 && z < r.Z1 : x > r.X0 && x < r.X1) && facing.Over(sx * z - sz * x, y, plane - PostViewM * unit) - plane > -0.01f * unit) posts++;
                    float mid = sx * 0.5f * (r.Z0 + r.Z1) - sz * 0.5f * (r.X0 + r.X1), half = 0.5f * (sx != 0 ? r.Z1 - r.Z0 : r.X1 - r.X0);
                    OpeningsOn(l, t.Portals, sx, sz, plane, onPlane);
                    for (int i = 0; i < Across * Up; i++)
                    {
                        float at = mid + half * (2 * (i % Across + 0.5f) / Across - 1), y = r.Y0 + (r.Y1 - r.Y0) * (i / Across + 0.5f) / Up, open = -1;
                        bool glazed = false, blind = false;
                        foreach (var q in onPlane)
                        {
                            float within = Structures.OpeningEdge(at - q.At, y - q.Y, q.W, q.H, q.Arched);
                            if (within > open) (open, glazed, blind) = (within, q.Window, q.Blind);
                        }
                        if (Math.Abs(open) < OpeningEdgeM * unit) continue;
                        float hit = facing.Over(at, y, plane - LiningNearM * unit) - plane;
                        for (int k = -1; k <= 1 && glazed && open > 0; k += 2)
                        {
                            float near = Half * (plane - LiningNearM * unit);
                            float dx = Half * (sx - k * sz), dz = Half * (sz + k * sx);
                            var slant = slants[(dx > 0 ? 1 : 0) + (dz > 0 ? 2 : 0)] ??= Toward(both, l, dx, dz);
                            if (slant.Over(Half * at - k * near, y, near + k * Half * at) - near - k * Half * at > WindowDeepM * unit) through++;
                        }
                        if ((open < 0 || blind) && outer.Over(at, y, plane - PostViewM * unit) < facing.Over(at, y, plane - PostViewM * unit) - 0.002f * unit) left++;
                        if (open < 0 ? hit > 0.005f * unit : !blind && hit < OpeningDeepM * unit) { if (open < 0) bare++; else shut++; }
                    }
                }
            }
            foreach (var r in l.Rooms)
                for (int i = 0; i < Up * Up; i++)
                {
                    float x = r.X0 + (r.X1 - r.X0) * (i % Up + 0.5f) / Up, z = r.Z0 + (r.Z1 - r.Z0) * (i / Up + 0.5f) / Up, wx = l.RoomCos * x - l.RoomSin * z, wz = l.RoomSin * x + l.RoomCos * z, mid = 0.5f * (r.Y0 + r.Y1);
                    if (shell.Over(wx, wz, mid) < lining.Over(wx, wz, mid) - 0.002f * unit || shell.Under(wx, wz, mid) > lining.Under(wx, wz, mid) + 0.002f * unit) left++;
                }
            if (left > 0) return $"the outside keeps {left} points only seen from inside";
            if (posts > 0) return $"its lining hides {posts} posts of the frame";
            if (bare > 0) return $"its lining leaves {bare} wall points bare";
            if (through > 0) return $"its windows show {through} points without a pane";
            return shut > 0 ? $"its lining covers {shut} points of its openings" : null;
        }

        static void OpeningsOn(StructureLayout l, IReadOnlyList<InteriorPortal> portals, float sx, float sz, float plane, List<(float At, float Y, float W, float H, bool Window, bool Blind, bool Arched)> onPlane)
        {
            onPlane.Clear();
            for (int i = 0; i < portals.Count; i++)
            {
                var q = portals[i];
                if (q.Kind == Structures.PortalStair) continue;
                Structures.ToRoom(l.RoomCos, l.RoomSin, q.X, q.Z, out float px, out float pz);
                if (Math.Abs(sx * px + sz * pz - plane) < OpeningDeepM * l.RoomUnit) onPlane.Add((sx * pz - sz * px, q.Y, NoiseTextures.FromHalf(q.HalfW), NoiseTextures.FromHalf(q.HalfH), q.Kind == Structures.PortalWindow, Structures.BlindWindow(l, q), l.Arched[i]));
            }
        }

        static float[] Within(float[] tris, StructureLayout l, float wall)
        {
            var all = new List<float>();
            for (int i = 0; i < tris.Length; i += 9)
            {
                bool In(StructureRoom r)
                {
                    for (int c = i; c < i + 9; c += 3)
                    {
                        Structures.ToRoom(l.RoomCos, l.RoomSin, tris[c], tris[c + 2], out float x, out float z);
                        if (x < r.X0 - wall || x > r.X1 + wall || z < r.Z0 - wall || z > r.Z1 + wall) return false;
                    }
                    return true;
                }
                bool Opening(InteriorPortal q)
                {
                    float w = NoiseTextures.FromHalf(q.HalfW), h = NoiseTextures.FromHalf(q.HalfH), e = OpeningTrimM * l.RoomUnit, sin = Structures.Sin16(q.Facing), cos = Structures.Cos16(q.Facing);
                    for (int c = i; c < i + 9; c += 3)
                    {
                        float dx = tris[c] - q.X, dz = tris[c + 2] - q.Z;
                        if (Math.Abs(tris[c + 1] - q.Y) > h + e || Math.Abs(cos * dz - sin * dx) > w + e || Math.Abs(cos * dx + sin * dz) > 2 * w + e) return false;
                    }
                    return true;
                }
                if (l.Rooms.Exists(In) && !l.Portals.Exists(q => q.Kind != Structures.PortalStair && Opening(q))) for (int c = i; c < i + 9; c++) all.Add(tris[c]);
            }
            return all.ToArray();
        }

        const float OpeningTrimM = 0.2f, OpeningDeepM = 0.28f, OpeningEdgeM = 0.03f, LiningNearM = 0.06f, PostViewM = 0.5f, WindowDeepM = 0.6f;

        public static string ShellFault(Structures.SurfaceGrid tris, StructureLayout l, bool floor)
        {
            if (l.Rooms.Count == 0) return null;
            const int Side = 12;
            int sky = 0, skyRoom = 0, gap = 0, gapRoom = 0, slit = 0, slitRoom = 0, eave = 0, eaveRoom = 0, room = 0;
            var turned = new Structures.SurfaceGrid[4];
            var facing = new Structures.SurfaceGrid[8];
            for (int c = 0; c < 4; c++)
            {
                float sx = (c & 1) == 0 ? -Half : Half, sz = (c & 2) == 0 ? -Half : Half;
                turned[c] = Toward(tris, l, sx, sz, LeastOut(l, sx, sz) - CornerInM * l.RoomUnit);
            }
            for (int k = 0; k < 8; k++)
            {
                float sx = SideX(k & 3), sz = SideX(k & 3 ^ 2);
                facing[k] = Toward(tris, l, sx, sz, LeastOut(l, sx, sz) - EaveInM * l.RoomUnit, k < 4 ? 0 : EaveFall);
            }
            bool Hole(float x, float z, float y)
            {
                float wx = l.RoomCos * x - l.RoomSin * z, wz = l.RoomSin * x + l.RoomCos * z, near = StairHoleM * l.RoomUnit;
                return l.Stairs.Exists(s => s.Over(wx, wz, near) && (Math.Abs(s.Y1 - y) < near || s.Y1 > y && RoomAt(l, s.X1, s.Y1 + near, s.Z1) < 0));
            }
            foreach (var r in l.Rooms)
            {
                int over = 0, under = 0;
                float mid = 0.5f * (r.Y0 + r.Y1), e = 0.005f * l.RoomUnit;
                for (int i = 0; i < Side * Side; i++)
                {
                    float u = (i % Side + 0.5f) / Side, v = (i / Side + 0.5f) / Side, x = r.X0 + (r.X1 - r.X0) * u, z = r.Z0 + (r.Z1 - r.Z0) * v;
                    if (!Hole(x, z, r.Y1) && float.IsPositiveInfinity(tris.Over(l.RoomCos * x - l.RoomSin * z, l.RoomSin * x + l.RoomCos * z, mid))) over++;
                    x = r.X0 + e + (r.X1 - r.X0 - 2 * e) * (i % Side) / (Side - 1);
                    z = r.Z0 + e + (r.Z1 - r.Z0 - 2 * e) * (i / Side) / (Side - 1);
                    if (Hole(x, z, r.Y0)) continue;
                    if (tris.Under(l.RoomCos * x - l.RoomSin * z, l.RoomSin * x + l.RoomCos * z, mid) < r.Y0 - FloorDropM * l.RoomUnit) under++;
                }
                if (over > sky) (sky, skyRoom) = (over, room);
                if (under > gap) (gap, gapRoom) = (under, room);
                int open = 0;
                for (int i = 0; i < 4 * CornerRays; i++)
                {
                    float sx = (i & 1) == 0 ? -1 : 1, sz = (i & 2) == 0 ? -1 : 1, x = sx < 0 ? r.X0 : r.X1, z = sz < 0 ? r.Z0 : r.Z1;
                    int ray = i / 4;
                    float side = Half * (sx * z - sz * x) + (ray % 5 - 2) * 0.01f * l.RoomUnit, y = r.Y0 + (r.Y1 - r.Y0) * (ray / 5 + 0.5f) / (CornerRays / 5);
                    if (float.IsPositiveInfinity(turned[i & 3].Over(side, y, Half * (sx * x + sz * z) - CornerInM * l.RoomUnit))) open++;
                }
                if (open > slit) (slit, slitRoom) = (open, room);
                open = 0;
                for (int i = 0; i < 4 * EaveRays; i++)
                {
                    int side = i & 3, low = i / 4 & 1;
                    float sx = SideX(side), sz = SideX(side ^ 2), at = (i / 4 + 0.5f) / EaveRays, into = EaveInM * l.RoomUnit;
                    float x = sx != 0 ? (sx < 0 ? r.X0 : r.X1) - sx * into : r.X0 + (r.X1 - r.X0) * at, z = sz != 0 ? (sz < 0 ? r.Z0 : r.Z1) - sz * into : r.Z0 + (r.Z1 - r.Z0) * at;
                    float outward = sx * x + sz * z, top = tris.Over(l.RoomCos * x - l.RoomSin * z, l.RoomSin * x + l.RoomCos * z, mid);
                    float y = low == 0 ? top - EaveUnderM * l.RoomUnit : r.Y1 + EaveUpM * l.RoomUnit + EaveFall * into;
                    if (top >= r.Y1 && y < top && float.IsPositiveInfinity(facing[side + 4 * low].Over(sx * z - sz * x, y + low * EaveFall * outward, outward))) open++;
                }
                if (open > eave) (eave, eaveRoom) = (open, room);
                room++;
            }
            if (sky > 0) return $"room {skyRoom} shows the sky through its roof at {sky} of {Side * Side} points";
            if (floor && gap > 0) return $"room {gapRoom} shows the ground through its floor at {gap} of {Side * Side} points";
            if (slit > 0) return $"room {slitRoom} is open at its corners at {slit} of {4 * CornerRays} points";
            return eave > 0 ? $"room {eaveRoom} is open under its eaves at {eave} of {4 * EaveRays} points" : null;
        }

        static string WallFault(Structures.SurfaceGrid tris, StructureLayout l)
        {
            float unit = l.RoomUnit, past = PostViewM * unit, near = LiningNearM * unit;
            var openings = new List<(float At, float Y, float W, float H, bool Window, bool Blind, bool Arched)>();
            var toward = new Structures.SurfaceGrid[12];
            int most = 0, worst = 0;
            for (int room = 0; room < l.Rooms.Count; room++)
            {
                var r = l.Rooms[room];
                int open = 0;
                for (int side = 0; side < 4; side++)
                {
                    float sx = SideX(side), sz = SideX(side ^ 2), plane = Math.Max(sx * r.X0, sx * r.X1) + Math.Max(sz * r.Z0, sz * r.Z1);
                    float mid = sx * 0.5f * (r.Z0 + r.Z1) - sz * 0.5f * (r.X0 + r.X1), half = 0.5f * (sx != 0 ? r.Z1 - r.Z0 : r.X1 - r.X0);
                    OpeningsOn(l, l.Portals, sx, sz, plane, openings);
                    for (int i = 0; i < 3 * WallRays * WallRows; i++)
                    {
                        int k = i % 3 - 1, across = i / 3 % WallRays, row = i / 3 / WallRays;
                        float at = mid + half * (2 * (across + (row + 0.5f) / WallRows) / WallRays - 1), y = r.Y0 + (r.Y1 - r.Y0) * (row + 0.5f) / WallRows;
                        if (Math.Abs(at - k * near - mid) > half || openings.Exists(q => Structures.OpeningEdge(at - q.At, y - q.Y, q.W, q.H, q.Arched) > -OpeningEdgeM * unit)) continue;
                        float x = sx * plane - sz * at, z = sz * plane + sx * at, tilt = k == 0 ? 1 : Half, dx = tilt * (sx - k * sz), dz = tilt * (sz + k * sx);
                        float ox = x + past * dx / tilt, oz = z + past * dz / tilt, along = dx * x + dz * z;
                        if (RoomAt(l, l.RoomCos * ox - l.RoomSin * oz, y, l.RoomSin * ox + l.RoomCos * oz) >= 0) continue;
                        var seen = toward[3 * side + i % 3] ??= Toward(tris, l, dx, dz);
                        if (float.IsPositiveInfinity(seen.Over(dx * z - dz * x, y, along - near))) open++;
                    }
                }
                if (open > most) (most, worst) = (open, room);
            }
            return most > 0 ? $"room {worst} shows through its walls at {most} of {12 * WallRays * WallRows} points" : null;
        }

        static float SideX(int side) => side == 0 ? -1 : side == 1 ? 1 : 0;

        static float LeastOut(StructureLayout l, float sx, float sz)
        {
            float least = float.MaxValue;
            foreach (var r in l.Rooms) least = Math.Min(least, Math.Max(sx * r.X0, sx * r.X1) + Math.Max(sz * r.Z0, sz * r.Z1));
            return least;
        }

        static Structures.SurfaceGrid Toward(Structures.SurfaceGrid from, StructureLayout l, float sx, float sz, float least = float.NegativeInfinity, float fall = 0)
        {
            var tris = from.T;
            var t = ArrayPool<float>.Shared.Rent(tris.Length);
            int n = 0;
            for (int i = 0; i < tris.Length; i += 9)
            {
                float most = float.NegativeInfinity;
                for (int c = 0; c < 9; c += 3)
                {
                    Structures.ToRoom(l.RoomCos, l.RoomSin, tris[i + c], tris[i + c + 2], out float x, out float z);
                    float along = sx * x + sz * z;
                    (t[n + c], t[n + c + 1], t[n + c + 2]) = (sx * z - sz * x, along, tris[i + c + 1] + fall * along);
                    most = Math.Max(most, along);
                }
                if (most > least - TowardSlackM) n += 9;
            }
            var kept = t.AsSpan(0, n).ToArray();
            ArrayPool<float>.Shared.Return(t);
            return new Structures.SurfaceGrid(kept);
        }

        const float TowardSlackM = 0.01f, FloorDropM = 0.1f, CornerInM = 0.4f, StairHoleM = 0.2f, EaveInM = 0.3f, EaveUpM = 0.04f, EaveUnderM = 0.01f, EaveFall = 0.1f, Half = 0.70710678f;
        const int CornerRays = 40, EaveRays = 24, WallRays = 48, WallRows = 24;

        public static string DoorFault(ObjectLibrary lib, PartShapes shapes, int def, int part, int variant, float size, StructureLayout l)
        {
            var p = lib.Objects[def].Parts[part];
            float sink = lib.Objects[def].Placement.Sink * size;
            List<ObjectColumn> cols = null;
            var reached = new Dictionary<int, HashSet<(int X, int Z, float Y)>>();
            Structures.SurfaceGrid tris = null;
            var path = new List<(float X, float Y, float Z)>();
            var all = new List<string>();
            foreach (var q in l.Portals)
            {
                if (q.Kind != Structures.PortalDoor) continue;
                if (cols == null) ObjectField.AddColumns(lib, shapes, new ObjectInstance { Def = def, Variant = variant, Y = -sink, Qw = 1, Size = size }, cols = new List<ObjectColumn>());
                var table = ColumnRegions.Whole(cols);
                var w = l.Lanes.Find(a => Math.Abs(0.5f * (a.X0 + a.X1) - q.X) < 1e-4f && Math.Abs(0.5f * (a.Z0 + a.Z1) - q.Z) < 1e-4f);
                float ox = size * (p.OffsetX + p.ScaleX * w.X0), oz = size * (p.OffsetZ + p.ScaleZ * w.Z0), ix = size * (p.OffsetX + p.ScaleX * w.X1), iz = size * (p.OffsetZ + p.ScaleZ * w.Z1);
                float sill = size * (p.OffsetY + p.ScaleY * w.Y) - sink, x = 0.5f * (ox + ix), z = 0.5f * (oz + iz), y = sill;
                string at = $"at size {size:F1} the door at {x:F2},{z:F2} with its sill {sill:F2} m up";
                if (w.X0 == w.X1 && w.Z0 == w.Z1) { all.Add($"{at} has no lane"); continue; }
                Walk.Step(default(FlatGround), default(NoEdits), table, 1, ref x, ref y, ref z, 0, 0, Walk.Reach);
                float sx = x, sz = z;
                path.Clear();
                if (!WalkTo(table, ref x, ref y, ref z, ox, oz)) { all.Add($"{at} lets a body out only {Math.Sqrt((x - sx) * (x - sx) + (z - sz) * (z - sz)):F2} m"); }
                else
                {
                    float outside = y;
                    int behind = RoomAt(l, w.X1, w.Y, w.Z1);
                    bool Shut(float ax, float ay, float az) => behind >= 0 && RoomAt(l, (ax / size - p.OffsetX) / p.ScaleX, ((ay + sink) / size - p.OffsetY) / p.ScaleY, (az / size - p.OffsetZ) / p.ScaleZ) == behind;
                    if (!reached.TryGetValue(behind, out var ground)) reached[behind] = ground = Flood(cols, 0, shut: Shut);
                    bool up = false, down = false;
                    foreach (var s in ground)
                    {
                        float fx = s.X / FloodPerM, fy = s.Y, fz = s.Z / FloodPerM;
                        if (up = Math.Abs(fx - ox) < 1 / FloodPerM && Math.Abs(fz - oz) < 1 / FloodPerM && WalkTo(table, ref fx, ref fy, ref fz, ox, oz) && Math.Abs(fy - outside) < 0.01f) break;
                    }
                    FloodBox(cols, out int x0, out int x1, out int z0, out int z1);
                    for (int k = 0; k < 4 && !down; k++)
                    {
                        int nx = (int)Math.Floor(ox * FloodPerM) + k % 2, nz = (int)Math.Floor(oz * FloodPerM) + k / 2;
                        float fx = ox, fy = outside, fz = oz;
                        if (!WalkTo(table, ref fx, ref fy, ref fz, nx / FloodPerM, nz / FloodPerM)) continue;
                        foreach (var s in Flood(cols, 0, (nx, nz, fy), shut: Shut, toEdge: true)) if (down = s.X == x0 || s.X == x1 || s.Z == z0 || s.Z == z1) break;
                    }
                    if (!up) all.Add($"{at} cannot be reached from open ground without going through the room behind it, a body stands {outside:F2} m up in front of it");
                    if (!down) all.Add($"{at} does not lead to open ground, a body stands {outside:F2} m up in front of it");
                    path.Add((x, y, z));
                    if (!WalkTo(table, ref x, ref y, ref z, ix, iz, path)) all.Add($"{at} lets a body in only to {Math.Sqrt((x - sx) * (x - sx) + (z - sz) * (z - sz)):F2} m from it");
                    else if (!WalkTo(table, ref x, ref y, ref z, ox, oz)) all.Add($"{at} does not let a body out again");
                    else
                    {
                        var low = LowestOver(tris ??= new Structures.SurfaceGrid(Structures.SurfaceTris(l, true)), p, size, sink, path);
                        if (low.Under < Walk.Height) all.Add($"{at} has a part {low.Under:F2} m over the way through at {low.X:F2},{low.Z:F2}, a body stands {Walk.Height:F1} m");
                    }
                }
            }
            return all.Count > 0 ? string.Join("; ", all) : null;
        }

        const float RoomMiddleM = 0.75f, StoreyTallM = 4f;

        public static string RoomWalkFault(ObjectLibrary lib, PartShapes shapes, int def, int part, int variant, float size, StructureLayout l)
        {
            if (l.Rooms.Count == 0 && l.Deck == null) return null;
            var p = lib.Objects[def].Parts[part];
            float sink = lib.Objects[def].Placement.Sink * size;
            var cols = new List<ObjectColumn>();
            ObjectField.AddColumns(lib, shapes, new ObjectInstance { Def = def, Variant = variant, Y = -sink, Qw = 1, Size = size }, cols);
            var ground = Flood(cols, 0);
            var all = new List<string>();
            bool Reaches(float x, float z, float y, float hx, float hz)
            {
                float wx = size * (p.OffsetX + p.ScaleX * x), wz = size * (p.OffsetZ + p.ScaleZ * z), wy = size * (p.OffsetY + p.ScaleY * y) - sink;
                foreach (var s in ground)
                    if (Math.Abs(s.X / FloodPerM - wx) < hx && Math.Abs(s.Z / FloodPerM - wz) < hz && Math.Abs(s.Y - wy) < 0.2f) return true;
                return false;
            }
            for (int r = 0; r < l.Rooms.Count; r++)
            {
                var m = l.Rooms[r];
                float cx = 0.5f * (m.X0 + m.X1), cz = 0.5f * (m.Z0 + m.Z1), tall = size * p.ScaleY * (m.Y1 - m.Y0);
                if (tall > StoreyTallM) all.Add($"room {r} is {tall:F2} m tall, two storeys without a floor between them");
                if (!Reaches(l.RoomCos * cx - l.RoomSin * cz, l.RoomSin * cx + l.RoomCos * cz, m.Y0, RoomMiddleM, RoomMiddleM)) all.Add($"nobody can walk from the ground to the middle of room {r} on floor {m.Floor}");
            }
            if (l.Deck is { } d && !Reaches(0.5f * (d[0] + d[1]), 0.5f * (d[2] + d[3]), d[4], 0.5f * size * p.ScaleX * (d[1] - d[0]), 0.5f * size * p.ScaleZ * (d[3] - d[2]))) all.Add("nobody can walk from the ground onto its deck");
            return all.Count > 0 ? string.Join("; ", all) : null;
        }

        static int RoomAt(StructureLayout l, float x, float y, float z)
        {
            Structures.ToRoom(l.RoomCos, l.RoomSin, x, z, out float rx, out float rz);
            return l.Rooms.FindIndex(m => rx > m.X0 && rx < m.X1 && rz > m.Z0 && rz < m.Z1 && y > m.Y0 - 0.1f * (m.Y1 - m.Y0) && y < m.Y1);
        }

        public static string HeadRoomFault(ObjectLibrary lib, PartShapes shapes, int def, int part, int variant, float size, StructureLayout l)
        {
            var p = lib.Objects[def].Parts[part];
            var cols = new List<ObjectColumn>();
            ObjectField.AddColumns(lib, shapes, new ObjectInstance { Def = def, Variant = variant, Qw = 1, Size = size }, cols);
            var table = ColumnRegions.Whole(cols);
            foreach (var w in l.Lanes)
            {
                float dx = p.ScaleX * (w.X1 - w.X0), dz = p.ScaleZ * (w.Z1 - w.Z0), y = size * (p.OffsetY + p.ScaleY * w.Y);
                int n = Math.Max(1, (int)Math.Ceiling(2 * size * (float)Math.Sqrt(dx * dx + dz * dz) / Walk.Radius));
                for (int k = 0; k <= n; k++)
                {
                    float x = size * (p.OffsetX + p.ScaleX * w.X0 + dx * k / n), z = size * (p.OffsetZ + p.ScaleZ * w.Z0 + dz * k / n);
                    Obstacles.Top(table, x, z, Walk.Radius, y, y + Walk.StepUp, out float under);
                    if (under < y + Walk.Height) return $"at size {size:F1} a part hangs {under - y:F2} m over the way through at {x:F2},{z:F2}, a body needs {Walk.Height:F1} m";
                }
            }
            return null;
        }

        public static void CheckHeadRoom(ObjectLibrary lib, PartShapes shapes, List<string> e)
        {
            for (int def = 0; def < lib.Objects.Count; def++)
            {
                var d = lib.Objects[def];
                for (int p = 0; p < d.Parts.Count; p++)
                    for (int v = 0; v < d.Variants && ObjectPart.IsStructure(d.Parts[p].Shape); v++)
                    {
                        var l = Structures.Layout(d.Parts[p].Shape, ObjectMeshes.Key(d.Id, p, v));
                        if (l.Lanes.Count == 0) continue;
                        string f = AtSizes(d.Placement, size => HeadRoomFault(lib, shapes, def, p, v, size, l));
                        if (f != null) e.Add($"head room: {d.Id} variant {v}: {f}");
                    }
            }
        }

        public static string SiteFitFault(ObjectField field, ObjectInstance o)
        {
            var fit = field.Library.Objects[o.Def].Placement.SiteFit;
            if (fit == null) return null;
            float relief = field.Relief(o.X, o.Z, field.GroundAt(o.X, o.Z), fit.ProbeM);
            return relief > fit.ReliefM ? $"stands on ground with {relief:F2} m relief over {fit.ProbeM:F0} m" : null;
        }
    }
}
