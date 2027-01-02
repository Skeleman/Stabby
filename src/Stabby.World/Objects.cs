using System;
using System.Collections.Generic;
using System.Threading;

namespace Stabby.World
{
    public struct ObjectInstance
    {
        public int Def, Variant;
        public float X, Y, Z, Qx, Qy, Qz, Qw, Size;
        public ulong Id;
    }

    public readonly struct FineEye
    {
        public readonly float X, Z, Scale;

        public FineEye(float x, float z, float scale) { X = x; Z = z; Scale = scale; }

        public bool Stale(in FineEye now, float reach)
        {
            float dx = now.X - X, dz = now.Z - Z;
            return (float)Math.Sqrt(dx * dx + dz * dz) + reach * Math.Max(0f, now.Scale - Scale) > 0.5f * ObjectField.FineSlackShare * reach;
        }
    }

    public static class ObjectIds
    {
        public const int ChunkBits = 16, KeyBits = 14, OrdinalBits = 32;
        public const int TownBits = 10, DistrictBits = 5, PlotBits = 11, ItemBits = 12, SlotBits = 8;
        public const int MaxKey = (1 << KeyBits) - 1;
        public const int NoDistrict = (1 << DistrictBits) - 1, NoPlot = (1 << PlotBits) - 1, LoneTown = (1 << TownBits) - 1;
        public const ulong RuntimeBit = 1UL << 63, AnchorBit = 1UL << 62;
        const int KeyAt = OrdinalBits, ChunkAt = KeyAt + KeyBits;
        const int ItemAt = SlotBits, AnchorKeyAt = ItemAt + ItemBits, PlotAt = AnchorKeyAt + KeyBits, DistrictAt = PlotAt + PlotBits, TownAt = DistrictAt + DistrictBits;

        static bool Fits(int v, int bits) => v >= 0 && v < 1 << bits;
        static bool Level(int v, int none) => v >= -1 && v < none;
        static int Field(ulong id, int at, int bits) => (int)(id >> at) & ((1 << bits) - 1);

        public static ulong Make(int chunk, int key, int ordinal)
        {
            if (!Fits(chunk, ChunkBits) || !Fits(key, KeyBits)) throw new ArgumentOutOfRangeException(nameof(chunk), $"scatter id chunk {chunk} key {key} overflows its fields");
            return (ulong)(uint)chunk << ChunkAt | (ulong)(uint)key << KeyAt | (uint)ordinal;
        }

        public static bool AnchorFits(int town, int district, int plot, int key, int item, int slot) =>
            Fits(town, TownBits) && Level(district, NoDistrict) && Level(plot, NoPlot) && Fits(key, KeyBits) && Fits(item, ItemBits) && Fits(slot, SlotBits);

        public static ulong Anchor(int town, int district, int plot, int key, int item, int slot)
        {
            if (!AnchorFits(town, district, plot, key, item, slot)) throw new ArgumentOutOfRangeException(nameof(town), $"anchor {town}/{district}/{plot}/{key}/{item}/{slot} overflows its fields");
            ulong d = (uint)(district < 0 ? NoDistrict : district), p = (uint)(plot < 0 ? NoPlot : plot);
            return AnchorBit | (ulong)(uint)town << TownAt | d << DistrictAt | p << PlotAt | (ulong)(uint)key << AnchorKeyAt | (ulong)(uint)item << ItemAt | (uint)slot;
        }

        public static bool LoneFits(int site, int key, int item) => AnchorFits(LoneTown, -1, site, key, item, 0) && site >= 0;

        public static ulong Lone(int site, int key, int item) => LoneFits(site, key, item) ? Anchor(LoneTown, -1, site, key, item, 0) : 0;

        public static bool IsLone(ulong id) => IsAnchor(id) && Town(id) == LoneTown;

        public static ulong Runtime(ulong counter) => counter == 0 || counter >= RuntimeBit ? throw new ArgumentOutOfRangeException(nameof(counter)) : RuntimeBit | counter;

        public static bool IsRuntime(ulong id) => (id & RuntimeBit) != 0;
        public static bool IsAnchor(ulong id) => id >> 62 == 1;
        public static bool IsScatter(ulong id) => id >> 62 == 0;

        public static int Chunk(ulong id) => IsScatter(id) ? (int)(id >> ChunkAt) : -1;
        public static int Key(ulong id) => IsScatter(id) ? Field(id, KeyAt, KeyBits) : IsAnchor(id) ? Field(id, AnchorKeyAt, KeyBits) : 0;
        public static uint Ordinal(ulong id) => IsScatter(id) ? (uint)id : 0;

        public static int Town(ulong id) => Field(id, TownAt, TownBits);
        public static int District(ulong id) { int d = Field(id, DistrictAt, DistrictBits); return d == NoDistrict ? -1 : d; }
        public static int Plot(ulong id) { int p = Field(id, PlotAt, PlotBits); return p == NoPlot ? -1 : p; }
        public static int Item(ulong id) => Field(id, ItemAt, ItemBits);
        public static int Slot(ulong id) => Field(id, 0, SlotBits);
    }

    public sealed class RuntimeIds
    {
        ulong next;

        public RuntimeIds(ulong next = 1) { this.next = next == 0 ? 1 : next; }

        public ulong Next => next;

        public ulong Allocate() => ObjectIds.Runtime(next++);
    }

    sealed class PackedObjects
    {
        const int Fields = 10;
        readonly int chunk, count;
        readonly int[] keys;
        readonly ObjectInstance[] raw;
        readonly int[] lo;
        readonly byte[] width;
        readonly byte[][] lanes;

        public PackedObjects(int chunk, ObjectInstance[] o, int[] keys)
        {
            this.chunk = chunk;
            this.keys = keys;
            count = o.Length;
            lo = new int[Fields];
            width = new byte[Fields];
            lanes = new byte[Fields][];
            for (int f = 0; f < Fields; f++)
            {
                long min = 0, max = 0;
                for (int i = 0; i < count; i++)
                {
                    long v = Bits(o[i], f);
                    if (i == 0 || v < min) min = v;
                    if (i == 0 || v > max) max = v;
                }
                long range = max - min;
                int w = range <= 0xff ? 1 : range <= 0xffff ? 2 : range <= 0xffffff ? 3 : 4;
                lo[f] = (int)min;
                width[f] = (byte)w;
                var lane = lanes[f] = new byte[count * w];
                for (int i = 0; i < count; i++)
                {
                    uint d = (uint)(Bits(o[i], f) - min);
                    for (int k = 0; k < w; k++) lane[i * w + k] = (byte)(d >> (8 * k));
                }
            }
            if (Exact(o)) return;
            raw = o;
            lanes = null;
        }

        static long Bits(in ObjectInstance o, int f)
        {
            switch (f)
            {
                case 0: return o.Def;
                case 1: return o.Variant;
                case 2: return BitConverter.SingleToInt32Bits(o.X);
                case 3: return BitConverter.SingleToInt32Bits(o.Y);
                case 4: return BitConverter.SingleToInt32Bits(o.Z);
                case 5: return BitConverter.SingleToInt32Bits(o.Qx);
                case 6: return BitConverter.SingleToInt32Bits(o.Qy);
                case 7: return BitConverter.SingleToInt32Bits(o.Qz);
                case 8: return BitConverter.SingleToInt32Bits(o.Qw);
                default: return BitConverter.SingleToInt32Bits(o.Size);
            }
        }

        int Lane(int f, int i)
        {
            var lane = lanes[f];
            int w = width[f], at = i * w;
            uint d = lane[at];
            if (w > 1) d |= (uint)lane[at + 1] << 8;
            if (w > 2) d |= (uint)lane[at + 2] << 16;
            if (w > 3) d |= (uint)lane[at + 3] << 24;
            return unchecked(lo[f] + (int)d);
        }

        float Float(int f, int i) => BitConverter.Int32BitsToSingle(Lane(f, i));

        bool Exact(ObjectInstance[] o)
        {
            Span<int> ord = keys.Length <= 1024 ? stackalloc int[keys.Length] : new int[keys.Length];
            for (int i = 0; i < count; i++)
            {
                var r = o[i];
                if (r.Def < 0 || r.Def >= keys.Length) return false;
                var q = Get(i, ord);
                if (q.Def != r.Def || q.Variant != r.Variant || q.Id != r.Id || !Same(q.X, r.X) || !Same(q.Y, r.Y) || !Same(q.Z, r.Z)
                    || !Same(q.Qx, r.Qx) || !Same(q.Qy, r.Qy) || !Same(q.Qz, r.Qz) || !Same(q.Qw, r.Qw) || !Same(q.Size, r.Size)) return false;
            }
            return true;
        }

        static bool Same(float a, float b) => BitConverter.SingleToInt32Bits(a) == BitConverter.SingleToInt32Bits(b);

        ObjectInstance Get(int i, Span<int> ord)
        {
            int d = Lane(0, i);
            return new ObjectInstance
            {
                Def = d, Variant = Lane(1, i),
                X = Float(2, i), Y = Float(3, i), Z = Float(4, i),
                Qx = Float(5, i), Qy = Float(6, i), Qz = Float(7, i), Qw = Float(8, i),
                Size = Float(9, i),
                Id = ObjectIds.Make(chunk, keys[d], ord[d]++),
            };
        }

        public void AddTo(List<ObjectInstance> list)
        {
            if (raw != null) { list.AddRange(raw); return; }
            if (list.Capacity < list.Count + count) list.Capacity = list.Count + count;
            Span<int> ord = keys.Length <= 1024 ? stackalloc int[keys.Length] : new int[keys.Length];
            for (int i = 0; i < count; i++) list.Add(Get(i, ord));
        }

        public long Bytes => raw != null ? (long)raw.Length * System.Runtime.InteropServices.Marshal.SizeOf<ObjectInstance>() : SumLanes();

        long SumLanes()
        {
            long b = 0;
            foreach (var l in lanes) b += l.Length;
            return b;
        }

        public ObjectInstance[] ToArray()
        {
            if (raw != null) return (ObjectInstance[])raw.Clone();
            var r = new ObjectInstance[count];
            Span<int> ord = keys.Length <= 1024 ? stackalloc int[keys.Length] : new int[keys.Length];
            for (int i = 0; i < count; i++) r[i] = Get(i, ord);
            return r;
        }
    }

    public sealed partial class ObjectField
    {
        public const float SlopeStepM = 1f, ShoreClearM = 0.5f, RiverClearM = 1.5f, BankReachM = 3f, CrustThin = 0.85f;
        public const float BoulderMainR = 0.75f, BoulderLength = 0.25f, BoulderLift = 0.6f, BoulderSideR = 0.5f, BoulderSide = 0.4f, BoulderRelief = 0.12f;

        readonly GeneratedWorld w;
        readonly TerrainDetail detail;
        readonly ObjectLibrary lib;
        readonly int[] keyOf;
        readonly int n, across, objectTile;
        readonly float cm, worldM, contrast;
        readonly uint treeLine;
        readonly float leeA, leeB;
        readonly ulong stream, footStream, thinStream, patchStream, boulderStream, boulderThinStream, structureStream, structureThinStream, chainStream, bankStream, lakeReedStream, sinterStream, caveStream, oasisStream, cenoteStream, stepStream, walkStream;
        readonly int[] caveCarves;
        readonly CaveLightSpot[] caveLights;
        readonly ObjectInstance[] caveLit;
        readonly Dictionary<int, List<int>> caveLitCells;
        readonly float caveLitReach;
        readonly float[][] density, zoneDensity;
        readonly float[] crownReach, crownFoot;
        readonly bool[] openZone, spaced;
        readonly float[] peak;
        readonly float[] footprint;
        readonly bool[] fine, grows;
        readonly float fineReach;
        readonly int fineSubs;
        readonly PackedObjects[] fineTiles;
        readonly int[] fineHeld;
        readonly PartShapes shapes;
        readonly float[][] seats;
        readonly bool[] rooted;
        readonly bool[] canopy;
        readonly int[] chainHead;
        readonly ulong[] key;
        readonly int[] bankSite, bankStart, bankItems;
        readonly FeatureEdit[] edits;
        readonly FeatureEdit[] solid, plots;
        public readonly EditGrid EditBins;
        public readonly RiverGrid Rivers;
        readonly PackedObjects[] chunks;
        byte[] pack;
        int[] packAt, packRaw, packFine;
        ulong[] packSum;
        readonly object[] chunkGates;
        int chunkComputes;
        public bool Spread { get; set; }
        readonly SiteFit[] siteFits = new SiteFit[Landmarks.All.Length];

        public ObjectField(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, ObjectLibrary lib, ObjectInstance[] discoveries) : this(w, detail, edits, lib) => this.discoveries = discoveries;

        public ObjectField(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, ObjectLibrary lib) : this(w, detail, edits, lib, false) => builder = new Settler(this);

        public ObjectField(GeneratedWorld w, TerrainDetail detail, EditGrid bins, ObjectLibrary lib, ObjectInstance[] discoveries, PartShapes shapes) : this(w, detail, bins.Edits, lib, false, bins, shapes)
        {
            builder = new Settler(this);
            this.discoveries = discoveries;
        }

        ObjectField(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, ObjectLibrary lib, bool natural, EditGrid bins = null, PartShapes shapes = null)
        {
            Fallbacks.Enter("field");
            this.natural = natural;
            this.w = w; this.detail = detail; this.lib = lib;
            solid = Array.FindAll(edits ?? Array.Empty<FeatureEdit>(), e => e.Shape != FeatureEdit.Pad && e.Shape != FeatureEdit.Trail);
            plots = Array.FindAll(edits ?? Array.Empty<FeatureEdit>(), e => e.Shape == FeatureEdit.Pad && e.Kind == FeatureEdit.Carve && !e.PadRoad);
            this.edits = Array.FindAll(solid, e => PoolLattice.Shapes(e));
            n = w.Config.Size; cm = w.Config.CellMeters; worldM = n * cm;
            rstep = w.Config.ReferenceStride; rn = w.Config.ReferenceLayout.M; rcm = w.Config.ReferenceCellMeters;
            IndexBenches(Array.FindAll(edits ?? Array.Empty<FeatureEdit>(), e => e.PadRoad && e.Kind == FeatureEdit.Carve));
            objectTile = w.Config.ObjectTile;
            across = (n + objectTile - 1) / objectTile;
            chunks = new PackedObjects[across * across];
            chunkGates = new object[across * across];
            stream = Rng.Stream(w.Config.Seed, "objects").NextU64();
            footStream = Rng.Stream(w.Config.Seed, "objects-foot").NextU64();
            thinStream = Rng.Stream(w.Config.Seed, "objects-thin").NextU64();
            patchStream = Rng.Stream(w.Config.Seed, "objects-patch").NextU64();
            treeLine = Rng.Stream(w.Config.Seed, "objects-tree-line").NextU32();
            Dunes.Wind(w, out float leeX, out float leeZ);
            Heading(-leeZ, leeX, out leeA, out leeB);
            boulderStream = Rng.Stream(w.Config.Seed, "boulders").NextU64();
            boulderThinStream = Rng.Stream(w.Config.Seed, "boulders-thin").NextU64();
            structureStream = Rng.Stream(w.Config.Seed, "structures").NextU64();
            structureThinStream = Rng.Stream(w.Config.Seed, "structures-thin").NextU64();
            chainStream = Rng.Stream(w.Config.Seed, "structures-chain").NextU64();
            bankStream = Rng.Stream(w.Config.Seed, "objects-bank").NextU64();
            lakeReedStream = Rng.Stream(w.Config.Seed, "objects-lake-reeds").NextU64();
            sinterStream = Rng.Stream(w.Config.Seed, "objects-sinter").NextU64();
            caveStream = Rng.Stream(w.Config.Seed, "objects-cave").NextU64();
            oasisStream = Rng.Stream(w.Config.Seed, "objects-oasis").NextU64();
            cenoteStream = Rng.Stream(w.Config.Seed, "objects-cenote").NextU64();
            stepStream = Rng.Stream(w.Config.Seed, "objects-grade-step").NextU64();
            walkStream = Rng.Stream(w.Config.Seed, "objects-walkway").NextU64();
            Fallbacks.Enter("field/cave carves");
            caveCarves = CaveCarves(solid);
            Fallbacks.Leave("field/cave carves", caveCarves.Length);
            Fallbacks.Enter("field/cave lights");
            caveLights = PlanCaveLights(w, this.edits, Rng.Stream(w.Config.Seed, "objects-cave-lights").NextU64());
            Fallbacks.Leave("field/cave lights");
            contrast = w.Config.StrataContrast > 0 ? w.Config.StrataContrast : 1f;
            int defs = lib.Objects.Count, biomes = w.BiomeIds == null ? 0 : w.BiomeIds.Length;
            keyOf = new int[defs];
            for (int d = 0; d < defs; d++) keyOf[d] = lib.Objects[d].Key;
            Fallbacks.Enter("field/part shapes");
            this.shapes = shapes ?? PartShapes.Of(lib);
            Fallbacks.Leave("field/part shapes");
            seats = new float[defs][];
            rooted = new bool[defs];
            canopy = new bool[defs];
            density = new float[defs][];
            zoneDensity = new float[defs][];
            crownReach = new float[defs];
            crownFoot = new float[defs];
            spaced = new bool[defs];
            peak = new float[defs];
            var zones = w.Zones;
            openZone = Array.ConvertAll(zones, z => lib.Foliage.Stands.Open.Contains(Biomes.BiomeOf(z)));
            footprint = new float[defs];
            fine = new bool[defs];
            grows = new bool[defs];
            key = new ulong[defs];
            chainHead = new int[defs];
            Fallbacks.Enter("field/def tables");
            Classes = new ObjectClasses(lib);
            for (int d = 0; d < defs; d++)
            {
                var def = lib.Objects[d];
                density[d] = new float[biomes];
                for (int b = 0; b < biomes; b++)
                {
                    bool ok = def.Placement.Biomes.Count == 0 || def.Placement.Biomes.Contains(w.BiomeIds[b]);
                    float scale = 1f;
                    foreach (var bd in def.Placement.BiomeDensity) if (bd.Biome == w.BiomeIds[b]) scale = bd.Scale;
                    density[d][b] = ok ? scale : 0f;
                }
                zoneDensity[d] = new float[zones.Length];
                peak[d] = 1f;
                for (int z = 0; z < zones.Length; z++)
                {
                    float scale = def.Placement.ScaleIn(zones[z]);
                    zoneDensity[d][z] = scale;
                    peak[d] = Math.Max(peak[d], scale);
                }
                footprint[d] = def.FootprintRadius();
                foreach (var p in def.Parts)
                {
                    if (!ObjectPart.IsTree(p.Shape) || p.Form == null || def.Placement.PerHectare <= 0) continue;
                    crownReach[d] = p.Form.ShelterReach * Math.Max(p.ScaleX, p.ScaleZ);
                    crownFoot[d] = p.Form.ShelterHeight * p.ScaleY;
                }
                for (int z = 0; z < zones.Length && lib.Foliage.Stands.Apart > 0; z++) spaced[d] |= crownReach[d] > 0 && openZone[z] && zoneDensity[d][z] > 0;
                var kind = lib.KindOf(def);
                fine[d] = kind != null && kind.Fine;
                grows[d] = def.Placement.SoilNeed > 0;
                if (fine[d]) fineReach = Math.Max(fineReach, SpawnReach(d));
                key[d] = Key(def.Id);
                if (def.Placement.Discovery > 0) siteFits[def.Placement.Discovery] = def.Placement.SiteFit;
                seats[d] = Seats(def, this.shapes.Seats[d]);
                canopy[d] = def.Parts.Exists(p => ObjectPart.IsCanopy(p.Shape));
                rooted[d] = def.Parts.Exists(p => p.Shape == ObjectPart.Log && p.Ends == ObjectPart.EndsRooted);
                chainHead[d] = def.Placement.ChainHead == null ? -1 : lib.Objects.FindIndex(h => h.Id == def.Placement.ChainHead);
            }
            Fallbacks.Leave("field/def tables", defs);
            fineSubs = fineReach > 0 ? Math.Min(64, Math.Max(1, (int)Math.Ceiling(ChunkMeters / fineReach))) : 1;
            fineTiles = new PackedObjects[across * across * fineSubs * fineSubs];
            fineHeld = new int[across * across];
            Fallbacks.Enter("field/bank index");
            BankIndex(detail, lib, across, ChunkMeters, out bankSite, out bankStart, out bankItems);
            Fallbacks.Leave("field/bank index");
            Fallbacks.Enter("field/edit grid");
            EditBins = bins ?? new EditGrid(edits ?? Array.Empty<FeatureEdit>(), worldM);
            Fallbacks.Leave("field/edit grid");
            Fallbacks.Enter("field/river grid");
            Rivers = new RiverGrid(w.Water, cm, worldM);
            Fallbacks.Leave("field/river grid");
            Fallbacks.Enter("field/cave lights");
            caveLit = ResolveCaveLights(out caveLitCells, out caveLitReach);
            Fallbacks.Leave("field/cave lights");
            Fallbacks.Enter("field/towns init");
            InitTowns();
            Fallbacks.Leave("field/towns init");
            Fallbacks.Enter("field/sites init");
            InitSites();
            Fallbacks.Leave("field/sites init");
            Fallbacks.Leave("field");
        }

        static bool Bulk(in FeatureEdit f) => f.Shape != FeatureEdit.Pad && f.Shape != FeatureEdit.Trail;

        static ulong Key(string id)
        {
            ulong h = 14695981039346656037UL;
            foreach (char ch in id) { h ^= ch; h *= 1099511628211UL; }
            return Rng.Mix(h);
        }

        const int CoarsePart = 0, FinePart = 1;

        int Cell(float m) => Math.Min(n - 1, (int)(m / cm + 0.5f));

        public bool Rooted(int def, float x, float z, float ground) => !grows[def] || WaterQuery.Grows(w, Cell(x), Cell(z), ground) || Wades(def, x, z);

        public bool Wades(int def, float x, float z)
        {
            var stand = lib.Objects[def].Placement.Stand;
            return stand != null && stand.WadeM > 0 && Water(x, z).Depth <= stand.WadeM;
        }

        int ZoneFor(int def, float x, float z)
        {
            int zone = BiomeBorder.Zone(w, x, z);
            var stand = lib.Objects[def].Placement.Stand;
            if (zone >= 0 || stand == null || stand.WadeM <= 0) return zone;
            for (int k = 0; k < 16 && zone < 0; k++)
            {
                FanDir(k, 0.70710678f, out float ux, out float uz);
                float reach = PlantStand.WadeReachM * (k < 8 ? 0.5f : 1f);
                zone = BiomeBorder.Zone(w, x + ux * reach, z + uz * reach);
            }
            return zone;
        }

        public static float GroundAt(TerrainDetail d, float cellMeters, float x, float z) => d.HeightAt(x / cellMeters, z / cellMeters);

        public bool OnPlot(float x, float z, out float top)
        {
            top = 0f;
            foreach (var f in plots)
                if (!f.Tread && f.Under(x, z) && f.PadGap(x, z, out top) <= 0f) return true;
            return false;
        }
        public float GroundAt(float x, float z) => GroundAt(detail, cm, x, z);
        public TerrainDetail GroundDetail => detail;

        public SiteFit SiteFitOf(int kind) => siteFits[kind];

        public float Relief(float x, float z, float y, float r)
        {
            float relief = 0;
            for (int k = 0; k < 8; k++)
            {
                FanDir(k, 0.70710678f, out float ux, out float uz);
                float px = x + ux * r, pz = z + uz * r;
                if (px < 0 || pz < 0 || px >= worldM || pz >= worldM) return float.MaxValue;
                relief = Math.Max(relief, Math.Abs(GroundAt(detail, cm, px, pz) - y));
            }
            return relief;
        }

        public bool PointOffGround(float x, float z, float foot, float lo, float hi, out float g)
        {
            g = GroundAt(detail, cm, x, z) - foot;
            return g < lo || g > hi;
        }

        public bool PieceOffGround(in StructurePiece p, ObjectInstance o, float foot, float x, float z, SiteFit fit) => PointOffGround(x, z, foot, p.Y * o.Size - fit.FloatM, (p.Y + p.Sy) * o.Size - fit.BuryM, out _);

        public int ChunksAcross => across;
        public ObjectLibrary Library => lib;
        public PartShapes Shapes => shapes;
        public float Footprint(int def) => footprint[def];
        public float SpawnReach(int def) => Classes.Reach[Classes.First[def]];
        public readonly ObjectClasses Classes;
        public float FineReach => fineReach;
        public int FineSubs => fineSubs;
        public bool Fine(int def) => fine[def];
        public float FineSlack => FineSlackShare * fineReach;
        public float FineLimit(in FineEye eye, float reach) => reach * eye.Scale + FineSlack;
        public bool FineHeld(in FineEye eye, int sizeClass, float x0, float z0, float size) => BoxDistance(x0, z0, size, eye.X, eye.Z) <= FineLimit(eye, Classes.Reach[sizeClass]);

        public float SpawnTile(int def, float reach, float least)
        {
            float t = fine[def] ? ChunkMeters / fineSubs : ChunkMeters;
            while (t > reach / 3f && t * 0.5f >= least) t *= 0.5f;
            return t;
        }

        public float ChunkMeters => objectTile * cm;
        public float SpawnTileLeast => 0.5f * rcm;
        public void ColumnsOf(ObjectInstance o, List<ObjectColumn> list) => AddColumns(lib, shapes, o, list);
        public void ContactsOf(ObjectInstance o, List<ObjectColumn> list) => AddContacts(lib, shapes, footprint[o.Def], o, list);
        public void LushOf(ObjectInstance o, List<ObjectColumn> list) => AddLush(lib, shapes, o, list);

        public void EditContacts(int cx, int cz, List<int> ids, List<ObjectColumn> list)
        {
            float size = ChunkMeters, x0 = cx * size, z0 = cz * size;
            EditBins.Near(x0, z0, x0 + size, z0 + size, ids);
            foreach (int k in ids)
            {
                ref var e = ref EditBins.Edits[k];
                float x = 0.5f * (e.Ax + e.Bx), z = 0.5f * (e.Az + e.Bz);
                if (e.Kind == FeatureEdit.Add && e.Shape == FeatureEdit.Boulder && x >= x0 && z >= z0 && x < x0 + size && z < z0 + size) BoulderOutline(e, detail, cm, list);
            }
        }
        public void LightsOf(ObjectInstance o, List<StructureLight> list) => AddLights(lib, shapes, o, list);

        public void RoofsNear(float x0, float z0, float x1, float z1, List<ObjectInstance> scratch, List<Roof> roofs)
        {
            roofs.Clear();
            float size = ChunkMeters;
            int cx1 = Math.Min(across - 1, (int)Math.Floor(x1 / size)), cz1 = Math.Min(across - 1, (int)Math.Floor(z1 / size));
            for (int cz = Math.Max(0, (int)Math.Floor(z0 / size)); cz <= cz1; cz++)
                for (int cx = Math.Max(0, (int)Math.Floor(x0 / size)); cx <= cx1; cx++)
                {
                    SolidInto(cx, cz, scratch);
                    foreach (var o in scratch)
                    {
                        if (o.Def < 0 || o.Def >= lib.Objects.Count || o.X < x0 || o.X > x1 || o.Z < z0 || o.Z > z1 || !AnySolid(o.Def)) continue;
                        var def = lib.Objects[o.Def];
                        var t = Shelter.Template(def, Math.Min(Math.Max(o.Variant, 0), Math.Max(1, def.Variants) - 1), shapes.Roofs[o.Def]);
                        if (t.Valid) roofs.Add(Shelter.Place(t, o));
                    }
                }
        }

        public void PartContactsOf(ObjectInstance o, int part, List<ObjectColumn> list) => AddPart(lib, shapes, o, part, list, true);

        public int ChunkComputes => chunkComputes;

        public long CacheBytes(out int chunkCount, out int fineCount)
        {
            long b = 0;
            chunkCount = fineCount = 0;
            for (int c = 0; c < chunks.Length; c++) { var s = Volatile.Read(ref chunks[c]); if (s != null) { b += s.Bytes; chunkCount++; } }
            for (int c = 0; c < fineTiles.Length; c++) { var s = Volatile.Read(ref fineTiles[c]); if (s != null) { b += s.Bytes; fineCount++; } }
            return b;
        }

        public ObjectInstance[] Chunk(int cx, int cz) => Packed(cx, cz).ToArray();

        public ObjectInstance[] ChunkOf(int cx, int cz, int def)
        {
            var list = new List<ObjectInstance>();
            if (Volatile.Read(ref chunks[cz * across + cx]) != null || HasBake(cx, cz) || lib.Objects[def].Placement.ChainMax > 1 || Array.IndexOf(chainHead, def) >= 0 || spaced[def])
            {
                foreach (var o in Packed(cx, cz).ToArray()) if (o.Def == def) list.Add(o);
                return list.ToArray();
            }
            PlaceInto(cx, cz, false, list, null, onlyDef: def);
            list.RemoveAll(o => o.Def != def);
            return list.ToArray();
        }

        public ObjectInstance[] ChunkWithFine(int cx, int cz)
        {
            var list = new List<ObjectInstance>();
            Packed(cx, cz).AddTo(list);
            PlaceInto(cx, cz, false, list, null, part: FinePart);
            return list.ToArray();
        }

        public ObjectInstance[] ChunkNearRoads(int cx, int cz)
        {
            int c = cz * across + cx;
            if (Volatile.Read(ref chunks[c]) != null || HasBake(cx, cz)) return Chunk(cx, cz);
            var list = new List<ObjectInstance>();
            PlaceInto(cx, cz, false, list, null, nearRoads: true, spread: Spread);
            return list.ToArray();
        }

        PackedObjects Packed(int cx, int cz)
        {
            int c = cz * across + cx;
            var s = Volatile.Read(ref chunks[c]);
            if (s != null) return s;
            var gate = Volatile.Read(ref chunkGates[c]) ?? Interlocked.CompareExchange(ref chunkGates[c], new object(), null) ?? chunkGates[c];
            lock (gate)
            {
                s = chunks[c];
                if (s != null) return s;
                var packed = Volatile.Read(ref pack);
                var baked = packed != null && packAt[c + 1] > packAt[c] ? PlacedPack.TryUnpack(packed, packAt[c], packAt[c + 1] - packAt[c], packRaw[c], packSum[c], c, keyOf, lib) : null;
                if (baked != null) s = new PackedObjects(c, baked, keyOf);
                else
                {
                    var list = new List<ObjectInstance>();
                    PlaceInto(cx, cz, false, list, null, spread: Spread);
                    s = new PackedObjects(c, list.ToArray(), keyOf);
                    Interlocked.Increment(ref chunkComputes);
                }
                Volatile.Write(ref chunks[c], s);
                return s;
            }
        }

        bool HasBake(int cx, int cz)
        {
            int c = cz * across + cx;
            return Volatile.Read(ref pack) != null && packAt[c + 1] > packAt[c];
        }

        [ThreadStatic] static List<ObjectInstance> scratch;

        public ObjectInstance[] Place(int cx, int cz, bool solidOnly = false)
        {
            var list = scratch ?? (scratch = new List<ObjectInstance>());
            list.Clear();
            PlaceInto(cx, cz, solidOnly, list, null);
            return list.ToArray();
        }

        public void SolidInto(int cx, int cz, List<ObjectInstance> list)
        {
            list.Clear();
            var cached = Volatile.Read(ref chunks[cz * across + cx]) ?? (HasBake(cx, cz) ? Packed(cx, cz) : null);
            if (cached != null) cached.AddTo(list);
            else PlaceInto(cx, cz, true, list, null);
        }

        public void PlaceInto(int cx, int cz, List<ObjectInstance> list)
        {
            list.Clear();
            Packed(cx, cz).AddTo(list);
        }

        public void PlaceInto(int cx, int cz, List<ObjectInstance> list, float minReach, float eyeX, float eyeZ, float fineLimit)
        {
            list.Clear();
            Packed(cx, cz).AddTo(list);
            if (fineReach <= 0 || minReach > fineReach) return;
            float sub = ChunkMeters / fineSubs;
            for (int s = 0; s < fineSubs * fineSubs; s++)
            {
                float x0 = cx * objectTile * cm + (s % fineSubs) * sub, z0 = cz * objectTile * cm + (s / fineSubs) * sub;
                float dx = Math.Max(0, Math.Max(x0 - eyeX, eyeX - x0 - sub)), dz = Math.Max(0, Math.Max(z0 - eyeZ, eyeZ - z0 - sub));
                if (dx * dx + dz * dz <= fineLimit * fineLimit) FinePacked(cx, cz, s).AddTo(list);
            }
        }

        PackedObjects FinePacked(int cx, int cz, int sub)
        {
            int c = cz * across + cx, at = c * fineSubs * fineSubs + sub;
            var s = Volatile.Read(ref fineTiles[at]);
            if (s != null) return s;
            var packed = Volatile.Read(ref pack);
            int k = packed != null ? Array.BinarySearch(packFine, at) : -1;
            if (k >= 0) k += chunks.Length;
            var baked = k >= 0 && packAt[k + 1] > packAt[k] ? PlacedPack.TryUnpack(packed, packAt[k], packAt[k + 1] - packAt[k], packRaw[k], packSum[k], c, keyOf, lib) : null;
            s = new PackedObjects(c, baked ?? FineTile(cx, cz, sub), keyOf);
            var had = Interlocked.CompareExchange(ref fineTiles[at], s, null);
            if (had != null) return had;
            Interlocked.Increment(ref fineHeld[c]);
            return s;
        }

        ObjectInstance[] FineTile(int cx, int cz, int sub)
        {
            var list = new List<ObjectInstance>();
            PlaceInto(cx, cz, false, list, null, part: FinePart, sub: sub);
            return list.ToArray();
        }

        public List<ObjectInstance> FineOnPaving(TownPlan p, int tiles)
        {
            var list = new List<ObjectInstance>();
            var done = new HashSet<int>();
            if (fineReach <= 0 || p.Grounds == null) return list;
            float sub = ChunkMeters / fineSubs;
            int wide = across * fineSubs, step = Math.Max(1, p.Grounds.Length / tiles);
            for (int k = 0; k < p.Grounds.Length; k += step)
            {
                var g = p.Grounds[k];
                int x = (int)(0.5f * (g.X0 + g.X1) / sub), z = (int)(0.5f * (g.Z0 + g.Z1) / sub);
                if (x >= 0 && z >= 0 && x < wide && z < wide && done.Add(z * wide + x)) list.AddRange(FineTile(x / fineSubs, z / fineSubs, z % fineSubs * fineSubs + x % fineSubs));
            }
            return list;
        }

        int[] SpawnFineTiles(int every, float spawnX, float spawnZ)
        {
            var near = new List<int>();
            if (fineReach <= 0 || float.IsNaN(spawnX) || float.IsNaN(spawnZ)) return near.ToArray();
            float top = 1f;
            foreach (var l in lib.Quality.Levels) top = Math.Max(top, l.Scale);
            float span = ChunkMeters, sub = span / fineSubs, keep = (top + FineSlackShare) * fineReach + sub;
            for (int t = 0; t < fineTiles.Length; t++)
            {
                int c = t / (fineSubs * fineSubs), s = t % (fineSubs * fineSubs);
                if (c % every != 0) continue;
                float x0 = c % across * span + s % fineSubs * sub, z0 = c / across * span + s / fineSubs * sub;
                if (BoxDistance(x0, z0, sub, spawnX, spawnZ) <= keep) near.Add(t);
            }
            return near.ToArray();
        }

        public const float FineSlackShare = 0.4f;

        public int Trim(float eyeX, float eyeZ, float chunkKeep, float fineKeep)
        {
            int dropped = 0;
            float span = ChunkMeters, sub = span / fineSubs;
            for (int c = 0; c < chunks.Length; c++)
            {
                float x0 = (c % across) * span, z0 = (c / across) * span;
                if (BoxDistance(x0, z0, span, eyeX, eyeZ) > chunkKeep && Volatile.Read(ref chunks[c]) != null)
                {
                    Volatile.Write(ref chunks[c], null);
                    dropped++;
                }
                if (Volatile.Read(ref fineHeld[c]) <= 0) continue;
                for (int s = 0; s < fineSubs * fineSubs; s++)
                {
                    if (BoxDistance(x0 + (s % fineSubs) * sub, z0 + (s / fineSubs) * sub, sub, eyeX, eyeZ) <= fineKeep) continue;
                    if (Interlocked.Exchange(ref fineTiles[c * fineSubs * fineSubs + s], null) == null) continue;
                    Interlocked.Decrement(ref fineHeld[c]);
                    dropped++;
                }
            }
            return dropped;
        }

        static float BoxDistance(float x0, float z0, float size, float x, float z)
        {
            float dx = Math.Max(0, Math.Max(x0 - x, x - x0 - size)), dz = Math.Max(0, Math.Max(z0 - z, z - z0 - size));
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        public FeatureEdit[] Boulders()
        {
            var list = new List<FeatureEdit>();
            var scratch = new List<ObjectInstance>();
            FallBoulders(list);
            for (int cz = 0; cz < across; cz++)
                for (int cx = 0; cx < across; cx++)
                    PlaceInto(cx, cz, false, scratch, list);
            var made = list.ToArray();
            System.Threading.Volatile.Write(ref rockBins, BinRocks(made));
            return made;
        }

        void PlaceInto(int cx, int cz, bool solidOnly, List<ObjectInstance> list, List<FeatureEdit> boulders, bool sitesOnly = false, bool builtOnly = false, int stageDef = -1, bool nearRoads = false, int part = CoarsePart, int sub = -1, bool spread = false, int onlyDef = -1)
        {
            if (part == FinePart && (fineReach <= 0 || solidOnly || boulders != null || sitesOnly || builtOnly || nearRoads)) return;
            if (sub < 0 && part == FinePart)
            {
                for (int s = 0; s < fineSubs * fineSubs; s++) PlaceInto(cx, cz, solidOnly, list, boulders, sitesOnly, builtOnly, stageDef, nearRoads, FinePart, s);
                return;
            }
            float span = ChunkMeters;
            float x0 = cx * span, z0 = cz * span;
            if (sub >= 0)
            {
                span /= fineSubs;
                x0 += (sub % fineSubs) * span;
                z0 += (sub / fineSubs) * span;
            }
            float sx = Math.Min(span, worldM - x0), sz = Math.Min(span, worldM - z0);
            if (sx <= 0 || sz <= 0) return;
            int chunk = cz * across + cx;
            ulong chunkKey = Rng.Mix((ulong)chunk + 1);
            if (sub >= 0) chunkKey = Rng.Mix(chunkKey ^ ((ulong)(sub + 1) << 32));
            var near = sitesOnly || stageDef >= 0 ? null : SitesNear(cx, cz);
            if (onlyDef >= 0)
            {
                int h = 0;
                Fallbacks.Begin(Fallbacks.BakeKinds + onlyDef);
                PlaceDef(onlyDef, chunk, chunkKey, x0, z0, sx, sz, near, solidOnly, list, boulders, sitesOnly, builtOnly, stageDef, nearRoads, part, sub, ref h);
                Fallbacks.End(Fallbacks.BakeKinds + onlyDef);
                return;
            }
            int from = list.Count;
            bool whole = part == CoarsePart && boulders == null && !sitesOnly && !builtOnly && stageDef < 0;
            if (spread)
            {
                var parts = new List<ObjectInstance>[lib.Objects.Count];
                var made = new int[parts.Length];
                Workers.For(0, parts.Length, d =>
                {
                    var own = new List<ObjectInstance>();
                    int h = 0;
                    Fallbacks.Begin(Fallbacks.BakeKinds + d);
                    PlaceDef(d, chunk, chunkKey, x0, z0, sx, sz, near, solidOnly, own, boulders, sitesOnly, builtOnly, stageDef, nearRoads, part, sub, ref h);
                    Fallbacks.End(Fallbacks.BakeKinds + d);
                    parts[d] = own;
                    made[d] = h;
                });
                int chained = 0;
                foreach (int h in made) if (h > 0) chained++;
                if (chained <= 1)
                {
                    foreach (var own in parts) list.AddRange(own);
                    if (whole) KeepApart(list, from);
                    return;
                }
            }
            int heads = 0;
            for (int d = 0; d < lib.Objects.Count; d++)
            {
                Fallbacks.Begin(Fallbacks.BakeKinds + d);
                PlaceDef(d, chunk, chunkKey, x0, z0, sx, sz, near, solidOnly, list, boulders, sitesOnly, builtOnly, stageDef, nearRoads, part, sub, ref heads);
                Fallbacks.End(Fallbacks.BakeKinds + d);
            }
            if (whole) KeepApart(list, from);
        }

        void KeepApart(List<ObjectInstance> list, int from)
        {
            float apart = lib.Foliage.Stands.Apart;
            var trees = new List<int>();
            float widest = 0;
            bool any = false;
            for (int i = from; i < list.Count; i++)
            {
                var o = list[i];
                if (crownReach[o.Def] <= 0) continue;
                trees.Add(i);
                any |= spaced[o.Def];
                widest = Math.Max(widest, crownReach[o.Def] * o.Size);
            }
            if (!any) return;
            trees.Sort((a, b) => list[a].X != list[b].X ? list[a].X.CompareTo(list[b].X) : list[a].Id.CompareTo(list[b].Id));
            var order = new int[trees.Count];
            for (int k = 0; k < order.Length; k++) order[k] = k;
            Array.Sort(order, (a, b) => list[trees[a]].Size != list[trees[b]].Size ? list[trees[b]].Size.CompareTo(list[trees[a]].Size) : a.CompareTo(b));
            var gone = new bool[trees.Count];
            foreach (int k in order)
            {
                if (gone[k]) continue;
                var big = list[trees[k]];
                float own = crownReach[big.Def] * big.Size, reach = apart * (own + widest);
                for (int way = -1; way <= 1; way += 2)
                    for (int j = k + way; j >= 0 && j < gone.Length; j += way)
                    {
                        var o = list[trees[j]];
                        float dx = o.X - big.X, dz = o.Z - big.Z;
                        if (Math.Abs(dx) > reach) break;
                        if (gone[j] || o.Size > big.Size || o.Size <= crownFoot[big.Def] * big.Size) continue;
                        float gap = apart * (own + crownReach[o.Def] * o.Size);
                        if (dx * dx + dz * dz >= gap * gap) continue;
                        int zone = BiomeBorder.Zone(w, o.X, o.Z);
                        gone[j] = zone >= 0 && openZone[zone];
                    }
            }
            int write = from;
            var lost = new HashSet<int>();
            for (int k = 0; k < gone.Length; k++) if (gone[k]) lost.Add(trees[k]);
            if (lost.Count == 0) return;
            for (int i = from; i < list.Count; i++) if (!lost.Contains(i)) list[write++] = list[i];
            list.RemoveRange(write, list.Count - write);
        }

        void PlaceDef(int d, int chunk, ulong chunkKey, float x0, float z0, float sx, float sz, SiteIndex near, bool solidOnly, List<ObjectInstance> list, List<FeatureEdit> boulders, bool sitesOnly, bool builtOnly, int stageDef, bool nearRoads, int part, int sub, ref int heads)
        {
            if (stageDef >= 0 && d != stageDef) return;
            if (fine[d] != (part == FinePart)) return;
            int ordinal = sub >= 0 ? sub << 20 : 0;
            var pl = lib.Objects[d].Placement;
            if (sitesOnly && siteBox[d] == null) return;
            if (bankSite[d] >= 0)
            {
                if (boulders == null && (!solidOnly || AnySolid(d))) PlaceBank(d, chunk, chunkKey, x0, z0, sx, sz, near, list, nearRoads);
                return;
            }
            if (pl.Discovery > 0)
            {
                if (!builtOnly && boulders == null && (!solidOnly || AnySolid(d))) EmitDiscoveries(d, chunk, x0, z0, sx, sz, list);
                return;
            }
            if (pl.Cave > 0)
            {
                if (!nearRoads && !builtOnly && !sitesOnly && boulders == null && (!solidOnly || AnySolid(d))) EmitCave(d, chunk, x0, z0, sx, sz, list, ref ordinal);
                return;
            }
            if (pl.Oasis != null)
            {
                if (!builtOnly && !sitesOnly && boulders == null && (!solidOnly || AnySolid(d))) EmitOasis(d, chunk, x0, z0, sx, sz, list, ref ordinal);
                return;
            }
            if ((townMember[d] || townGoods[d]) && stageDef < 0 && !builtOnly && boulders == null && (!solidOnly || AnySolid(d))) builder.Town(d, chunk, list, ref ordinal);
            if (!builtOnly && !nearRoads && !sitesOnly && stageDef < 0 && boulders == null && !solidOnly && IsCrop(d)) builder.Crops(d, chunk, x0, z0, sx, sz, list, ref ordinal);
            if (pl.PerCenote > 0 && stageDef < 0 && !builtOnly && !sitesOnly && boulders == null && (!solidOnly || AnySolid(d))) EmitCenote(d, chunk, x0, z0, sx, sz, list, ref ordinal, nearRoads);
            if ((d == CutScreeDef() || d == FallBlockDef()) && stageDef < 0 && !builtOnly && !sitesOnly && boulders == null && (!solidOnly || AnySolid(d))) EmitScree(d, chunk, x0, z0, sx, sz, list, ref ordinal, nearRoads);
            if (d == BridgeDef() || d == TollDef() || d == BarrierDef() || d == PadWorkDef() || d == StairDef() || d == GradeStepDef() || d == WalkwayDef())
            {
                if (stageDef < 0 && !sitesOnly && boulders == null && (!solidOnly || AnySolid(d))) builder.Works(d, chunk, list, ref ordinal);
                return;
            }
            if (stageDef < 0 && RoadSite(d))
            {
                if (boulders == null && (!solidOnly || AnySolid(d))) builder.RoadSites(d, chunk, list, ref ordinal);
                return;
            }
            if (pl.PerHectare <= 0 || (solidOnly && !AnySolid(d)) || (boulders != null && pl.EditMinSizeM <= 0)) return;
            if (nearRoads && pl.ChainMax <= 1 && RoadBarred(d, false)) return;
            bool foot = pl.FootRiseM > 0, built = seats[d] != null;
            var rng = new Rng(Rng.Mix((boulders != null ? boulderStream : built ? structureStream : foot ? footStream : stream) ^ chunkKey ^ key[d]));
            var thin = new Rng(Rng.Mix((boulders != null ? boulderThinStream : built ? structureThinStream : thinStream) ^ chunkKey ^ key[d]));
            float expected = pl.PerHectare * peak[d] * sx * sz / 10000f / pl.ClusterCount;
            int clusters = (int)expected + (rng.NextFloat() < expected - (int)expected ? 1 : 0);
            for (int k = 0; k < clusters; k++)
            {
                float ax = x0 + rng.NextFloat() * sx, az = z0 + rng.NextFloat() * sz;
                bool open = Open(d, ax, az) && (!foot || Foot(pl, ax, az));
                if (foot && !open) continue;
                float fx = 0, fz = 0, fan = 0;
                if (pl.FanM > 0) fan = Fan(pl, ax, az, out fx, out fz);
                for (int m = 0; m < pl.ClusterCount; m++)
                {
                    float ox = rng.Range(-1f, 1f), oz = rng.Range(-1f, 1f), t = rng.NextFloat(), qa = rng.Range(-1f, 1f), qb = rng.Range(-1f, 1f);
                    int variant = (int)(rng.NextU32() % (uint)lib.Objects[d].Variants);
                    if (!open) continue;
                    float px = m == 0 ? ax : ax + ox * pl.ClusterRadiusM, pz = m == 0 ? az : az + oz * pl.ClusterRadiusM, grade = 1f;
                    if (fan > 0 && m > 0)
                    {
                        float along = 0.15f + 0.85f * Math.Abs(oz), reach = along * fan, side = ox * (0.2f + 0.8f * along) * 0.55f * reach;
                        px = ax + fx * reach - fz * side;
                        pz = az + fz * reach + fx * side;
                        grade = ObjectPlacement.FanLeast + ObjectPlacement.FanGrows * along;
                    }
                    if (px < x0 || pz < z0 || px >= x0 + sx || pz >= z0 + sz) continue;
                    float keep = Density(d, px, pz) / peak[d];
                    if (keep < 1f && thin.NextFloat() >= keep) continue;
                    if (pl.PatchM > 0 && thin.NextFloat() >= Patch(d, pl, px, pz)) continue;
                    if (pl.RainMinMm > 0 && w.Climate != null && w.Climate.PrecipitationMm[Cell(pz) * n + Cell(px)] < pl.RainMinMm) continue;
                    if (pl.Stand != null && !Stands(pl.Stand, px, pz, ref thin, ref qa, ref qb)) continue;
                    float size = (pl.SizeMinM + (pl.SizeMaxM - pl.SizeMinM) * t * t) * grade;
                    if ((pl.EditMinSizeM > 0 && size >= pl.EditMinSizeM) != (boulders != null)) continue;
                    if (!built && Cleared(near, px, pz, footprint[d] * size * (boulders != null ? BoulderReach : 1f))) continue;
                    if (boulders != null && OnTread(px, pz, footprint[d] * size * BoulderReach)) continue;
                    if (boulders != null && NearFall(px, pz)) continue;
                    if (!Accept(d, px, pz, size, qa, qb, out var o, built: builtOnly || sitesOnly || stageDef >= 0, variant: variant, shared: builtOnly)) continue;
                    if (built && boulders == null && OnDiscovery(o, true)) continue;
                    o.Id = ObjectIds.Make(chunk, lib.Objects[d].Key, ordinal++);
                    if (boulders == null) list.Add(o);
                    else AddBoulder(o, footprint[d] * size, qa, qb, x0, z0, sx, sz, boulders);
                    if (pl.ChainMax > 1 && boulders == null) Chain(d, o, chunk, chunkKey, x0, z0, sx, sz, ref ordinal, ref heads, list, builtOnly || sitesOnly || stageDef >= 0, builtOnly);
                }
            }
        }

        void Chain(int d, ObjectInstance o, int chunk, ulong chunkKey, float x0, float z0, float sx, float sz, ref int ordinal, ref int heads, List<ObjectInstance> list, bool built, bool shared)
        {
            var def = lib.Objects[d];
            var pl = def.Placement;
            ulong chainKey = Rng.Mix(chainStream ^ chunkKey ^ key[d] ^ ((ulong)ordinal * 0x9E3779B97F4A7C15UL));
            var rng = new Rng(chainKey);
            int count = rng.Range(pl.ChainMin, pl.ChainMax + 1) - 1, h = chainHead[d], cap = 0;
            float size = o.Size, span = Structures.WallSpan * size, thick = Structures.WallBase * size;
            Rotate(o, 1, 0, 0, out float ux, out _, out float uz);
            float ex = o.X + ux * 0.5f * span, ez = o.Z + uz * 0.5f * span;
            bool open = true;
            if (h >= 0) Head(h, chunk, chainKey, cap++, o.X - ux * 0.5f * span, o.Z - uz * 0.5f * span, size, ux, uz, x0, z0, sx, sz, ref heads, list, built, shared);
            for (int k = 0; k < count; k++)
            {
                float ox = ex, oz = ez, odx = ux, odz = uz;
                float roll = rng.NextFloat(), turn = rng.NextFloat() < 0.5f ? -1f : 1f, wander = rng.Range(-0.1f, 0.1f);
                int variant = (int)(rng.NextU32() % (uint)def.Variants);
                bool gate = rng.NextFloat() < pl.ChainGate, corner = roll < pl.ChainCorner;
                float bx = ex, bz = ez;
                if (corner)
                {
                    bx -= ux * 0.5f * thick; bz -= uz * 0.5f * thick;
                    float t = ux; ux = -uz * turn; uz = t * turn;
                }
                else
                {
                    float gx = GroundAt(detail, cm, ex + SlopeStepM, ez) - GroundAt(detail, cm, ex - SlopeStepM, ez);
                    float gz = GroundAt(detail, cm, ex, ez + SlopeStepM) - GroundAt(detail, cm, ex, ez - SlopeStepM);
                    float gl = (float)Math.Sqrt(gx * gx + gz * gz);
                    if (gl > 0.02f * SlopeStepM)
                    {
                        float cx = -gz / gl, cz = gx / gl;
                        if (cx * ux + cz * uz < 0) { cx = -cx; cz = -cz; }
                        ux += 0.8f * (cx - ux); uz += 0.8f * (cz - uz);
                    }
                    float px = -uz, pz = ux;
                    ux += wander * px; uz += wander * pz;
                    float ul = (float)Math.Sqrt(ux * ux + uz * uz);
                    ux /= ul; uz /= ul;
                    bx -= ux * Structures.WallOverlap * size; bz -= uz * Structures.WallOverlap * size;
                }
                if (gate)
                {
                    if (h >= 0 && open) Head(h, chunk, chainKey, cap++, ox, oz, size, odx, odz, x0, z0, sx, sz, ref heads, list, built, shared);
                    open = false;
                    ex = bx + ux * Structures.GateSpan * span; ez = bz + uz * Structures.GateSpan * span;
                    continue;
                }
                bool placed = false;
                float ax = ux, az = uz, sbx = bx, sbz = bz;
                for (int tries = 0; tries < (corner ? 1 : 3) && !placed; tries++)
                {
                    if (tries > 0)
                    {
                        float side = tries == 1 ? turn : -turn;
                        bx = sbx - ax * 0.5f * thick; bz = sbz - az * 0.5f * thick;
                        ux = -az * side; uz = ax * side;
                    }
                    float mx = bx + ux * 0.5f * span, mz = bz + uz * 0.5f * span, fx = bx + ux * span, fz = bz + uz * span;
                    if (Math.Min(bx, fx) < x0 || Math.Min(bz, fz) < z0 || Math.Max(bx, fx) >= x0 + sx || Math.Max(bz, fz) >= z0 + sz) continue;
                    float qw = (float)Math.Sqrt(Math.Max(0, 0.5f * (1 + ux))), qy = (uz > 0 ? -1f : 1f) * (float)Math.Sqrt(Math.Max(0, 0.5f * (1 - ux)));
                    if (!Accept(d, mx, mz, size, qw, qy, out var s, built: built, shared: shared, variant: variant) || OnDiscovery(s, shared)) continue;
                    s.Id = ObjectIds.Make(chunk, lib.Objects[d].Key, ordinal++);
                    list.Add(s);
                    if (h >= 0) Head(h, chunk, chainKey, cap++, bx, bz, size, ux, uz, x0, z0, sx, sz, ref heads, list, built, shared);
                    ex = fx; ez = fz;
                    placed = true;
                }
                if (!placed)
                {
                    if (h >= 0 && open) Head(h, chunk, chainKey, cap++, ox, oz, size, odx, odz, x0, z0, sx, sz, ref heads, list, built, shared);
                    return;
                }
                open = true;
            }
            if (h >= 0 && open) Head(h, chunk, chainKey, cap, ex, ez, size, ux, uz, x0, z0, sx, sz, ref heads, list, built, shared);
        }

        void Head(int h, int chunk, ulong chainKey, int cap, float x, float z, float size, float ux, float uz, float x0, float z0, float sx, float sz, ref int heads, List<ObjectInstance> list, bool built, bool shared)
        {
            if (x < x0 || z < z0 || x >= x0 + sx || z >= z0 + sz) return;
            float qw = (float)Math.Sqrt(Math.Max(0, 0.5f * (1 + ux))), qy = (uz > 0 ? -1f : 1f) * (float)Math.Sqrt(Math.Max(0, 0.5f * (1 - ux)));
            int variant = (int)(Rng.Mix(chainKey ^ ((ulong)(cap + 1) * 0xD1B54A32D192ED03UL)) % (ulong)lib.Objects[h].Variants);
            if (!Accept(h, x, z, size, qw, qy, out var s, built: built, shared: shared, variant: variant) || OnDiscovery(s, shared)) return;
            s.Id = ObjectIds.Make(chunk, lib.Objects[h].Key, heads++);
            list.Add(s);
        }

        bool AddBoulder(ObjectInstance o, float reach, float qa, float qb, float x0, float z0, float sx, float sz, List<FeatureEdit> boulders)
        {
            float ql = (float)Math.Sqrt(qa * qa + qb * qb);
            float yw = ql > 1e-4f ? qa / ql : 1f, yy = ql > 1e-4f ? qb / ql : 0f;
            float ux = yw * yw - yy * yy, uz = 2 * yw * yy, side = (o.Variant & 1) == 0 ? 1f : -1f;
            float r = BoulderMainR * reach, h = BoulderLength * reach, y = o.Y + BoulderLift * r;
            float r2 = BoulderSideR * reach, sx2 = o.X - uz * side * BoulderSide * reach, sz2 = o.Z + ux * side * BoulderSide * reach;
            var a = new FeatureEdit { Kind = FeatureEdit.Add, Shape = FeatureEdit.Boulder, R = r, N = BoulderRelief * r, Ax = o.X - ux * h, Ay = y, Az = o.Z - uz * h, Bx = o.X + ux * h, By = y, Bz = o.Z + uz * h };
            var b = new FeatureEdit { Kind = FeatureEdit.Add, Shape = FeatureEdit.Boulder, R = r2, N = BoulderRelief * r2, Ax = sx2, Ay = o.Y + BoulderLift * r2, Az = sz2, Bx = sx2, By = o.Y + BoulderLift * r2, Bz = sz2 };
            if (!Within(a, x0, z0, sx, sz) || !Within(b, x0, z0, sx, sz) || Wet(a) || Wet(b) || Hangs(a) || Hangs(b) || NearBog(a) || NearBog(b) || NearQuicksand(a) || NearQuicksand(b) || NearOasis(a) || NearOasis(b) || InSiteFoot(a, x0, z0) || InSiteFoot(b, x0, z0) || InTownGround(o.X, o.Z, reach, true)) return false;
            boulders.Add(a);
            boulders.Add(b);
            return true;
        }

        void Settle(ref FeatureEdit e) => e.H = Math.Max(0f, e.MinY - Foot(e, out _));

        float Foot(FeatureEdit e, out float hi)
        {
            int c = WorldChecks.BoulderFootColumns;
            float lo = float.MaxValue;
            hi = float.MinValue;
            for (int j = 0; j <= c; j++)
                for (int i = 0; i <= c; i++)
                {
                    float g = GroundAt(detail, cm, e.MinX + (e.MaxX - e.MinX) * i / c, e.MinZ + (e.MaxZ - e.MinZ) * j / c);
                    lo = Math.Min(lo, g); hi = Math.Max(hi, g);
                }
            return lo;
        }

        bool Wet(FeatureEdit e)
        {
            float x = 0.5f * (e.MinX + e.MaxX), z = 0.5f * (e.MinZ + e.MaxZ);
            int gx = Cell(x), gz = Cell(z), i = gz * n + gx;
            if (w.Sea[i]) return true;
            if (w.Water == null) return false;
            float g = GroundAt(detail, cm, x, z);
            for (int dz = -rstep; dz <= rstep; dz++)
                for (int dx = -rstep; dx <= rstep; dx++)
                {
                    int ax = gx + dx, az = gz + dz;
                    if (ax < 0 || az < 0 || ax >= n || az >= n) continue;
                    int l = w.Water.Lake(az * n + ax);
                    if (l >= 0 && (ax == gx && az == gz || g < w.Water.Lakes[l].Level)) return true;
                }
            return false;
        }

        bool Hangs(FeatureEdit e)
        {
            float lo = Foot(e, out float hi);
            return lo < e.MinY + WorldChecks.BoulderFootSkin || hi - lo > WorldChecks.BoulderFootRise * e.R || WorldChecks.BoulderFootGap(detail, cm, e) != null;
        }

        static bool Within(FeatureEdit e, float x0, float z0, float sx, float sz) => e.MinX >= x0 && e.MaxX < x0 + sx && e.MinZ >= z0 && e.MaxZ < z0 + sz;

        float Patch(int d, ObjectPlacement pl, float x, float z)
        {
            ulong k = Rng.Mix(patchStream ^ key[d]);
            float n = Noise.Fbm((uint)(k ^ (k >> 32)), x / pl.PatchM, z / pl.PatchM, 3), edge = (0.5f - pl.PatchCover) * 0.6f;
            return Grid.Smoothstep(edge - 0.08f, edge + 0.08f, n);
        }

        bool Stands(PlantStand s, float x, float z, ref Rng thin, ref float qa, ref float qb)
        {
            float y = GroundAt(detail, cm, x, z);
            if (s.ColdestC > PlantStand.AnyCold)
            {
                float sway = PlantStand.TreeLineSwayC * Noise.Fbm(treeLine, x / PlantStand.TreeLineSwayM, z / PlantStand.TreeLineSwayM, 3);
                if (w.TemperatureAt(x, z, y) + sway < s.ColdestC) return false;
            }
            if (s.Picky && !(s.NearWaterM > 0 && NearWater(x, z, s.NearWaterM)) && !(s.HollowM > 0 && InHollow(x, z, y, s)) && thin.NextFloat() >= s.Elsewhere) return false;
            qa += s.AlignToWind * (leeA - qa);
            qb += s.AlignToWind * (leeB - qb);
            return true;
        }

        bool NearWater(float x, float z, float reach)
        {
            if (RiverGap(x, z, reach) <= reach) return true;
            for (int k = 0; k < 16; k++)
            {
                FanDir(k, 0.70710678f, out float ux, out float uz);
                float r = k < 8 ? reach : 0.5f * reach;
                int i = Math.Max(0, Cell(z + uz * r)) * n + Math.Max(0, Cell(x + ux * r));
                if (w.Sea[i] || w.Water.Lake(i) >= 0) return true;
            }
            return false;
        }

        bool InHollow(float x, float z, float y, PlantStand s)
        {
            float rim = 0f;
            for (int k = 0; k < 8; k++)
            {
                FanDir(k, 0.70710678f, out float ux, out float uz);
                rim += GroundAt(detail, cm, x + ux * s.HollowReachM, z + uz * s.HollowReachM);
            }
            return rim / 8f - y >= s.HollowM;
        }

        float Density(int d, float x, float z)
        {
            if (x < 0 || z < 0 || x >= worldM || z >= worldM) return 0f;
            int b = ZoneFor(d, x, z);
            if (b < 0) return 0f;
            var pl = lib.Objects[d].Placement;
            return pl.SoilNeed > 0 ? zoneDensity[d][b] * pl.RootsIn(EruptionLayers.Settled(w, x, z)) : zoneDensity[d][b];
        }

        public bool Foot(ObjectPlacement pl, float x, float z)
        {
            int gx = Cell(x), gz = Cell(z);
            float h0 = detail.Height(gz * n + gx), span = 0;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int ax = Math.Max(0, Math.Min(n - 1, gx + dx * rstep)), az = Math.Max(0, Math.Min(n - 1, gz + dz * rstep));
                    span = Math.Max(span, Math.Abs(detail.Height(az * n + ax) - h0));
                }
            float r = pl.FootReachM;
            if (span / rcm * r * 1.5f + detail.Amplitude(gz * n + gx) < pl.FootRiseM) return false;
            float gxs = detail.Height(gz * n + Math.Min(n - 1, gx + rstep)) - detail.Height(gz * n + Math.Max(0, gx - rstep));
            float gzs = detail.Height(Math.Min(n - 1, gz + rstep) * n + gx) - detail.Height(Math.Max(0, gz - rstep) * n + gx);
            float gl = (float)Math.Sqrt(gxs * gxs + gzs * gzs);
            float y = GroundAt(detail, cm, x, z), diag = r * 0.70710678f, best = 0, below = 0;
            if (gl > 1e-3f && GroundAt(detail, cm, x + gxs / gl * r, z + gzs / gl * r) - y < 0.4f * pl.FootRiseM) return false;
            for (int k = 0; k < 8; k++)
            {
                float ux = k == 0 ? r : k == 1 ? -r : k < 4 ? 0 : k == 4 || k == 6 ? diag : -diag;
                float uz = k == 2 ? r : k == 3 ? -r : k < 2 ? 0 : k == 4 || k == 5 ? diag : -diag;
                float rise = GroundAt(detail, cm, x + ux, z + uz) - y;
                if (rise > best) { best = rise; below = y - GroundAt(detail, cm, x - ux, z - uz); }
            }
            return best >= pl.FootRiseM && below < 0.5f * best;
        }

        float Fan(ObjectPlacement pl, float x, float z, out float fx, out float fz)
        {
            float r = pl.FootReachM, diag = 0.70710678f, y = GroundAt(detail, cm, x, z), best = float.MinValue;
            int top = 0;
            Span<float> rise = stackalloc float[8];
            for (int k = 0; k < 8; k++)
            {
                FanDir(k, diag, out float ux, out float uz);
                rise[k] = GroundAt(detail, cm, x + ux * r, z + uz * r) - y;
                if (rise[k] > best) { best = rise[k]; top = k; }
            }
            FanDir(top, diag, out fx, out fz);
            fx = -fx; fz = -fz;
            bool gully = best > 0 && rise[(top + 1) & 7] > 0.7f * best && rise[(top + 7) & 7] > 0.7f * best;
            return gully ? 1.6f * pl.FanM : pl.FanM;
        }

        internal static void FanDir(int k, float diag, out float ux, out float uz)
        {
            int a = k & 7;
            ux = a == 0 ? 1 : a == 4 ? -1 : a == 2 || a == 6 ? 0 : a < 2 || a > 6 ? diag : -diag;
            uz = a == 2 ? 1 : a == 6 ? -1 : a == 0 || a == 4 ? 0 : a < 4 ? diag : -diag;
        }

        bool Open(int d, float x, float z)
        {
            if (x < 0 || z < 0 || x >= worldM || z >= worldM) return false;
            int b = ZoneFor(d, x, z);
            return b >= 0 ? zoneDensity[d][b] > 0 : IsRingWall(d);
        }

        bool RoadBarred(int d, bool town) => !town && lib.Objects[d].Placement.Cave <= 0;

        bool Accept(int d, float x, float z, float size, float qa, float qb, out ObjectInstance o, bool bank = false, bool town = false, bool terraced = false, bool site = false, bool built = false, int variant = 0, bool shared = false, bool banked = false)
        {
            o = default;
            if (!bank && !Open(d, x, z)) return false;
            var pl = lib.Objects[d].Placement;
            int gx = Cell(x), gz = Cell(z), i = gz * n + gx;
            float r = footprint[d] * size;
            if (!town && pl.Cave <= 0 && InTownGround(x, z, r, seats[d] != null, canopy[d])) return false;
            if (!town && NearToll(x, z, r)) return false;
            if (RoadBarred(d, town) && (OnRoad(x, z, r) || (!site && !built && OnBench(x, z, r)))) return false;
            if (pl.Cave <= 0 && InCrater(x, z, r)) return false;
            if (!town && !bank && !site && !(built && seats[d] != null) && pl.Cave <= 0 && InOasis(x, z, r)) return false;
            float y = GroundAt(detail, cm, x, z);
            float hard = Math.Min(1f, detail.HardAt(x / cm, z / cm) / contrast);
            if (hard < pl.HardnessMin || hard > pl.HardnessMax) return false;
            bool leans = IsRingWall(d);
            if (!Clear(gx, gz, x, y, z, r, bank, pl.Discovery, town, shared, leans, Wades(d, x, z))) return false;
            if (!Rooted(d, x, z, y)) return false;
            float s = SlopeStepM;
            float gxs = (GroundAt(detail, cm, x + s, z) - GroundAt(detail, cm, x - s, z)) / (2 * s);
            float gzs = (GroundAt(detail, cm, x, z + s) - GroundAt(detail, cm, x, z - s)) / (2 * s);
            float slope = (float)Math.Sqrt(gxs * gxs + gzs * gzs);
            bool padded = banked || terraced && Plotted(d);
            if (slope < pl.SlopeMin || (slope > pl.SlopeMax && !padded)) return false;
            float nx = -gxs * pl.AlignToSlope, nz = -gzs * pl.AlignToSlope, nl = (float)Math.Sqrt(nx * nx + 1 + nz * nz);
            nx /= nl; nz /= nl;
            float ny = 1f / nl;
            float tx = nz, tz = -nx, tw = 1 + ny, tl = (float)Math.Sqrt(tx * tx + tz * tz + tw * tw);
            tx /= tl; tz /= tl; tw /= tl;
            float ql = (float)Math.Sqrt(qa * qa + qb * qb);
            float yw = ql > 1e-4f ? qa / ql : 1f, yy = ql > 1e-4f ? qb / ql : 0f;
            o = new ObjectInstance
            {
                Def = d, Variant = variant, X = x, Z = z, Size = size,
                Y = y - pl.Sink * size - slope * r * 0.5f * (1 - pl.AlignToSlope),
                Qx = tx * yw - tz * yy, Qy = tw * yy, Qz = tz * yw + tx * yy, Qw = tw * yw,
            };
            if (!town && lib.Objects[d].Variants == Structures.InnVariants && lib.Objects[d].Parts[0].Shape == ObjectPart.Inn) o.Variant = Structures.InnVariant(StyleAt(x, z), variant);
            if (rooted[d] && PitFloat(lib, detail, cm, o) > 0) return false;
            if ((built || town) && NearKeep(o, town)) return false;
            return SeatOn(ref o, padded || leans);
        }

        WaterQuery openWater;

        WaterSample Water(float x, float z) => (openWater ??= new WaterQuery(w, detail, NearField.Lines(w), null, OasisLiquidPools())).Sample(x, z, 0f);

        public bool InWater(float x, float z)
        {
            var s = Water(x, z);
            return s.Wet && s.Depth > s.Swell;
        }

        bool NearKeep(ObjectInstance o, bool anyVariant = false)
        {
            if (siteBox[o.Def] == null) return false;
            int from = anyVariant ? 0 : o.Variant, to = anyVariant ? lib.Objects[o.Def].Variants : o.Variant + 1;
            foreach (var (v, r) in Keeps())
            {
                float reach = r + siteReach, dx = v.X - o.X, dz = v.Z - o.Z;
                if (dx * dx + dz * dz >= reach * reach) continue;
                for (int k = from; k < to; k++)
                {
                    var t = o;
                    t.Variant = k;
                    if (Math.Min(SiteGap(t, v.X, v.Z), SiteGap(v, t.X, t.Z)) < r) return true;
                }
            }
            return false;
        }

        bool SeatOn(ref ObjectInstance o, bool padded = false)
        {
            var seat = SeatOf(o.Def, o.Variant);
            if (seat == null) return true;
            SeatRange(detail, cm, seat, o, out float lo, out float hi);
            if (hi - lo > Structures.SeatM && !padded) return false;
            o.Y = lo - lib.Objects[o.Def].Placement.Sink * o.Size;
            return true;
        }

        public static float[] Seats(ObjectDef def, float[][] outlines = null)
        {
            List<float> pts = null;
            for (int pi = 0; pi < def.Parts.Count; pi++)
            {
                var p = def.Parts[pi];
                if (!ObjectPart.IsStructure(p.Shape) || ObjectPart.IsMine(p.Shape) || ObjectPart.Spans(p.Shape) || p.Shape == ObjectPart.PadWork || p.Shape == ObjectPart.RoadStair || p.Shape == ObjectPart.GradeStep) continue;
                pts = pts ?? new List<float>();
                var seat = outlines == null ? Structures.Seat(p.Shape) : outlines[pi];
                for (int k = 0; k < seat.Length; k += 2) { pts.Add(p.OffsetX + seat[k] * p.ScaleX); pts.Add(p.OffsetZ + seat[k + 1] * p.ScaleZ); }
            }
            return pts?.ToArray();
        }

        public static void SeatRange(TerrainDetail detail, float cellMeters, float[] seat, ObjectInstance o, out float lo, out float hi) => SeatRange((x, z) => GroundAt(detail, cellMeters, x, z), seat, o, out lo, out hi);

        public static void SeatRange(Func<float, float, float> ground, float[] seat, ObjectInstance o, out float lo, out float hi)
        {
            lo = float.MaxValue; hi = float.MinValue;
            for (int k = 0; k < seat.Length; k += 2)
            {
                Rotate(o, seat[k] * o.Size, 0, seat[k + 1] * o.Size, out float rx, out _, out float rz);
                float g = ground(o.X + rx, o.Z + rz);
                lo = Math.Min(lo, g); hi = Math.Max(hi, g);
            }
        }

        public const float PitFloatShare = 0.6f;

        public static float PitFloat(ObjectLibrary lib, TerrainDetail detail, float cellMeters, ObjectInstance o)
        {
            var def = lib.Objects[o.Def];
            float worst = float.NegativeInfinity;
            for (int pi = 0; pi < def.Parts.Count; pi++)
            {
                var p = def.Parts[pi];
                if (p.Shape != ObjectPart.Log || p.Ends != ObjectPart.EndsRooted) continue;
                ObjectMeshes.RootPlate(ObjectMeshes.Key(def.Id, pi, o.Variant), out float rp, out _, out float thick);
                ObjectMeshes.PitReach(rp, thick, out float pcx, out float rr);
                float rad = 0.5f * p.ScaleY * o.Size, radZ = 0.5f * p.ScaleZ * o.Size, allow = PitFloatShare * ObjectMeshes.PitSkirt * rad;
                float bx = (p.OffsetX - 0.5f * p.ScaleX) * o.Size + pcx * rad, by = (p.OffsetY + 0.5f * p.ScaleY) * o.Size + ObjectMeshes.PitRimY * rad;
                for (int k = 0; k < 8; k++)
                {
                    FanDir(k, 0.7071f, out float c, out float s);
                    Rotate(o, bx + 0.7f * rr * c * rad, by, p.OffsetZ * o.Size + rr * s * radZ, out float rx, out float ry, out float rz);
                    worst = Math.Max(worst, o.Y + ry - GroundAt(detail, cellMeters, o.X + rx, o.Z + rz) - allow);
                }
            }
            return worst;
        }

        static bool InPlan(in FeatureEdit f, float x, float y, float z, float r, int site)
            => (f.Shape != FeatureEdit.Vault || (site <= 0 && y <= f.MaxY)) && x + r >= f.MinX && x - r <= f.MaxX && z + r >= f.MinZ && z - r <= f.MaxZ;

        public bool DryAt(float x, float z)
        {
            foreach (int p in Rivers.Near(x, z, 0f)) if (Rivers.Distance(p, x, z) < Rivers.Half[p]) return false;
            return Ashore(Cell(x), Cell(z), GroundAt(detail, cm, x, z), false);
        }

        bool Ashore(int gx, int gz, float y, bool bank)
        {
            for (int dz = -rstep; dz <= rstep; dz++)
                for (int dx = -rstep; dx <= rstep; dx++)
                {
                    int ax = gx + dx, az = gz + dz;
                    if (ax < 0 || az < 0 || ax >= n || az >= n) continue;
                    int j = az * n + ax;
                    if (w.Sea[j] && (dx == 0 && dz == 0 || y < ShoreClearM)) return false;
                    int lake = w.Water.Lake(j);
                    if (!bank && lake >= 0 && (dx == 0 && dz == 0 || y < w.Water.Lakes[lake].Level + ShoreClearM)) return false;
                }
            return true;
        }

        bool OffEdits(float x, float y, float z, float r, bool scars = false)
        {
            foreach (int e in EditBins.Ids(x - r, z - r, x + r, z + r))
            {
                ref var f = ref EditBins.Edits[e];
                if (Bulk(f) && !f.Link && !(scars && f.Shape == FeatureEdit.Scar) && InPlan(f, x, y, z, r, 0)) return false;
            }
            return true;
        }

        bool Clear(int gx, int gz, float x, float y, float z, float r, bool bank, int site = 0, bool town = false, bool shared = false, bool shore = false, bool wades = false)
        {
            if (shore ? InWater(x, z) : !wades && !Ashore(gx, gz, y, bank)) return false;
            if (!shared)
                foreach (int e in EditBins.Ids(x - r, z - r, x + r, z + r))
                {
                    ref var f = ref EditBins.Edits[e];
                    if (!Bulk(f) || f.Link || shore && f.Footprinted) continue;
                    if (site > 0 && (f.Shape == FeatureEdit.Spring || ((site == WolfDen || Pooled(site)) && f.Shape == FeatureEdit.Boulder))) continue;
                    if (InPlan(f, x, y, z, r, site)) return false;
                    if (f.Crusts && CrustDraw(x, z) < CrustThin * f.Crust(x, z)) return false;
                }
            return bank || shore || wades || OffRivers(x, y, z, r);
        }

        bool InRiver(int item, float x, float y, float z, float r)
        {
            float dist = Rivers.Distance(item, x, z), hw = Rivers.Half[item];
            return dist < hw + r + RiverClearM || dist < 2 * hw + r + BankReachM && y < Rivers.Surface[item] + ShoreClearM;
        }

        bool OffRivers(float x, float y, float z, float r)
        {
            foreach (int p in Rivers.Near(x, z, r)) if (InRiver(p, x, y, z, r)) return false;
            return true;
        }

        float CrustDraw(float x, float z)
        {
            ulong h = Rng.Mix(sinterStream ^ ((ulong)(uint)(int)Math.Floor(x * 16f) << 32 | (uint)(int)Math.Floor(z * 16f)));
            return (h >> 40) * (1f / 16777216f);
        }

        bool AnySolid(int d)
        {
            var def = lib.Objects[d];
            foreach (var p in def.Parts) if (lib.PartSolid(def, p)) return true;
            return false;
        }

        public static void AddColumns(ObjectLibrary lib, PartShapes shapes, ObjectInstance o, List<ObjectColumn> list)
        {
            var def = lib.Objects[o.Def];
            for (int pi = 0; pi < def.Parts.Count; pi++)
                if (lib.PartSolid(def, def.Parts[pi])) AddPart(lib, shapes, o, pi, list, false);
        }

        public static void AddContacts(ObjectLibrary lib, PartShapes shapes, float footprint, ObjectInstance o, List<ObjectColumn> list)
        {
            var def = lib.Objects[o.Def];
            for (int pi = 0; pi < def.Parts.Count; pi++)
            {
                int k = list.Count;
                AddPart(lib, shapes, o, pi, list, true);
                if (def.Parts[pi].Shape != ObjectPart.Rock) continue;
                while (k < list.Count)
                {
                    var c = RockOutline(def.Placement, footprint, o, list[k]);
                    if (c.R > 0f) list[k++] = c;
                    else list.RemoveAt(k);
                }
            }
        }

        const float RockWaist = 0.3f;

        public static ObjectColumn RockOutline(ObjectPlacement pl, float footprint, ObjectInstance o, ObjectColumn c)
        {
            Rotate(o, 0, 1, 0, out float ux, out float uy, out float uz);
            float tall = c.Top - c.Bottom, half = (1f - RockWaist) * tall;
            if (uy < 0.3f || half <= 0f) return c;
            ux /= uy;
            uz /= uy;
            float align = pl.AlignToSlope, sx = align > 0f ? -ux / align : 0f, sz = align > 0f ? -uz / align : 0f;
            float ground = o.Y + pl.Sink * o.Size + (float)Math.Sqrt(sx * sx + sz * sz) * footprint * o.Size * 0.5f * (1f - align) + sx * (c.X - o.X) + sz * (c.Z - o.Z);
            float a = Math.Max(-RockWaist / (1f - RockWaist), (ground - c.Bottom - RockWaist * tall) / half);
            float bx = (sx + ux) * c.R / half, bz = (sz + uz) * c.R / half, q = 1f + bx * bx + bz * bz;
            c.X -= c.R * a * bx / q;
            c.Z -= c.R * a * bz / q;
            c.R *= (float)Math.Sqrt(Math.Max(0f, 1f - a * a / q));
            return c;
        }

        public static void BoulderOutline(FeatureEdit e, TerrainDetail detail, float cellMeters, List<ObjectColumn> list)
        {
            BoulderDisc(e, e.Ax, e.Ay, e.Az, detail, cellMeters, list);
            if (e.Bx != e.Ax || e.Bz != e.Az) BoulderDisc(e, e.Bx, e.By, e.Bz, detail, cellMeters, list);
        }

        public const float BoulderEndFrac = 0.1f;
        const int FootSteps = 8, FootHalvings = 5;

        static void BoulderDisc(FeatureEdit e, float x, float y, float z, TerrainDetail detail, float cellMeters, List<ObjectColumn> list)
        {
            float r = e.R - 0.5f * e.N, ground = GroundAt(detail, cellMeters, x, z);
            float gx = (GroundAt(detail, cellMeters, x + e.R, z) - GroundAt(detail, cellMeters, x - e.R, z)) / (2f * e.R);
            float gz = (GroundAt(detail, cellMeters, x, z + e.R) - GroundAt(detail, cellMeters, x, z - e.R)) / (2f * e.R);
            float g = (float)Math.Sqrt(gx * gx + gz * gz), ux = g > 0f ? gx / g : 1f, uz = g > 0f ? gz / g : 0f;
            if (y - r >= ground || !FootSpan(detail, cellMeters, x, y, z, r, 0f, 0f, ux, uz, out float along, out float half)) return;
            if (!FootSpan(detail, cellMeters, x, y, z, r, ux * along, uz * along, -uz, ux, out float across, out float wide)) return;
            var c = new ObjectColumn { X = x + ux * along - uz * across, Z = z + uz * along + ux * across, R = 0.5f * (half + wide), Bottom = ground, Top = y + r };
            float end = Math.Abs(wide - half);
            if (end <= BoulderEndFrac * e.R) { list.Add(c); return; }
            float ox = wide > half ? -uz * end : ux * end, oz = wide > half ? ux * end : uz * end;
            c.R = Math.Min(half, wide);
            list.Add(c);
            c.X += ox; c.Z += oz;
            list.Add(c);
            c.X -= 2f * ox; c.Z -= 2f * oz;
            list.Add(c);
        }

        static bool FootSpan(TerrainDetail detail, float cellMeters, float x, float y, float z, float r, float sx, float sz, float ux, float uz, out float mid, out float half)
        {
            bool In(float t)
            {
                float dx = sx + ux * t, dz = sz + uz * t, rise = Math.Max(0f, GroundAt(detail, cellMeters, x + dx, z + dz) - y);
                return dx * dx + dz * dz + rise * rise < r * r;
            }
            float Edge(float inside, float outside)
            {
                for (int i = 0; i < FootHalvings; i++)
                {
                    float t = 0.5f * (inside + outside);
                    if (In(t)) inside = t; else outside = t;
                }
                return 0.5f * (inside + outside);
            }
            int first = int.MaxValue, last = 0;
            for (int i = -FootSteps; i <= FootSteps; i++)
                if (In(r * i / FootSteps)) { first = Math.Min(first, i); last = i; }
            mid = half = 0f;
            if (first == int.MaxValue) return false;
            float lo = Edge(r * first / FootSteps, r * (first - 1) / FootSteps), hi = Edge(r * last / FootSteps, r * (last + 1) / FootSteps);
            mid = 0.5f * (lo + hi);
            half = 0.5f * (hi - lo);
            return true;
        }

        public const float ContactReach = 0.35f, ContactReachPerM = 0.1f;

        public const int StampFloor = 1, StampCeiling = 2;

        public static float StampFoot(ObjectLibrary lib, ObjectInstance o)
        {
            var def = lib.Objects[o.Def];
            if (def.Kind != ObjectLibrary.Structure) return 0f;
            return (def.Placement.StampFoot >= 0 ? def.Placement.StampFoot : Structures.FootReach) * o.Size;
        }

        public static bool Stamps(ObjectLibrary lib, ObjectInstance o, ObjectColumn c)
        {
            Rotate(o, 0, 1, 0, out float ux, out float uy, out float uz);
            float up = ux * (c.X - o.X) + uy * (c.Bottom - o.Y) + uz * (c.Z - o.Z);
            return up <= (lib.Objects[o.Def].Placement.Sink + ContactReachPerM) * o.Size + ContactReach;
        }

        public static int StampNeeds(ObjectLibrary lib, ObjectInstance o)
        {
            int cave = lib.Objects[o.Def].Placement.Cave;
            if (cave == CaveCrystal)
            {
                Rotate(o, 0, 1, 0, out _, out float up, out _);
                return up < 0 ? StampCeiling : StampFloor;
            }
            return cave == CaveStalactite ? StampCeiling : cave == CaveColumn || cave == CaveMineTimber ? StampFloor | StampCeiling : StampFloor;
        }

        public static void ContactEnds(ObjectLibrary lib, ObjectInstance o, out float floor, out float ceiling)
        {
            float sink = lib.Objects[o.Def].Placement.Sink * o.Size;
            int needs = StampNeeds(lib, o);
            bool spans = needs == (StampFloor | StampCeiling);
            if (lib.Objects[o.Def].Placement.Cave == CaveMineTimber)
            {
                floor = o.Y;
                ceiling = o.Y + o.Size / Structures.KitCellM * Structures.MineCapTopM;
                return;
            }
            floor = (needs & StampFloor) != 0 ? o.Y + (spans ? CaveColumnEmbedM : sink) : float.NaN;
            ceiling = (needs & StampCeiling) != 0 ? (spans ? o.Y + o.Size - CaveColumnEmbedM : o.Y - sink) : float.NaN;
        }

        public static int StampChannel(ObjectLibrary lib, ObjectInstance o, ObjectColumn c)
        {
            var def = lib.Objects[o.Def];
            return IsCave(def) || (def.Parts.Count > 0 && ObjectPart.IsDungeon(def.Parts[0].Shape) && c.Top < o.Y - 1) ? 2 : 0;
        }

        public static int StampSides(ObjectLibrary lib, ObjectInstance o, ObjectColumn c)
        {
            int needs = StampNeeds(lib, o), sides = 0;
            if ((needs & StampFloor) != 0 && Stamps(lib, o, c)) sides |= StampFloor;
            if ((needs & StampCeiling) != 0)
            {
                ContactEnds(lib, o, out _, out float ceiling);
                if (c.Top >= ceiling - ContactReachPerM * o.Size - ContactReach) sides |= StampCeiling;
            }
            return sides;
        }

        public string ContactFault(ObjectInstance o, List<ObjectColumn> scratch) => ContactFault(lib, shapes, o, scratch);

        public static string ContactFault(ObjectLibrary lib, PartShapes shapes, ObjectInstance o, List<ObjectColumn> scratch)
        {
            var def = lib.Objects[o.Def];
            int needs = StampNeeds(lib, o);
            for (int pi = 0; pi < def.Parts.Count; pi++)
            {
                scratch.Clear();
                AddPart(lib, shapes, o, pi, scratch, true);
                int sides = 0;
                foreach (var c in scratch) sides |= StampSides(lib, o, c);
                if ((needs & ~sides & StampFloor) != 0) return $" part {def.Parts[pi].Id} leaves no contact stamp";
                string bare = GroundFault(lib, shapes, o, pi, scratch);
                if (bare != null) return bare;
                if ((needs & ~sides & StampCeiling) != 0) return $" part {def.Parts[pi].Id} leaves no ceiling contact stamp";
            }
            return null;
        }

        static string GroundFault(ObjectLibrary lib, PartShapes shapes, ObjectInstance o, int pi, List<ObjectColumn> scratch)
        {
            var grounds = shapes.Grounds[o.Def][pi];
            if (grounds == null || (StampNeeds(lib, o) & StampFloor) == 0) return null;
            var p = lib.Objects[o.Def].Parts[pi];
            float foot = StampFoot(lib, o);
            foreach (var g in grounds[o.Variant])
            {
                Rotate(o, (p.OffsetX + g.X * p.ScaleX) * o.Size, (p.OffsetY + g.Bottom * p.ScaleY) * o.Size, (p.OffsetZ + g.Z * p.ScaleZ) * o.Size, out float gx, out _, out float gz);
                gx += o.X;
                gz += o.Z;
                bool hit = false;
                foreach (var c in scratch)
                {
                    if ((StampSides(lib, o, c) & StampFloor) == 0) continue;
                    float dx = c.X - gx, dz = c.Z - gz, reach = Math.Max(c.R, foot) + 0.01f;
                    if (dx * dx + dz * dz <= reach * reach) { hit = true; break; }
                }
                if (!hit) return $" part {p.Id} ground piece at {gx:F1},{gz:F1} has no contact stamp";
            }
            return null;
        }

        public static void AddLush(ObjectLibrary lib, PartShapes shapes, ObjectInstance o, List<ObjectColumn> list)
        {
            var def = lib.Objects[o.Def];
            for (int pi = 0; pi < def.Parts.Count; pi++)
            {
                var bands = shapes.Lush[o.Def][pi];
                if (bands == null || bands[o.Variant] == null) continue;
                var p = def.Parts[pi];
                float rs = Math.Min(p.ScaleX, p.ScaleZ) * o.Size;
                foreach (var c in bands[o.Variant])
                {
                    Rotate(o, (p.OffsetX + c.X * p.ScaleX) * o.Size, 0, (p.OffsetZ + c.Z * p.ScaleZ) * o.Size, out float cx, out _, out float cz);
                    list.Add(new ObjectColumn { X = cx + o.X, Z = cz + o.Z, R = c.R * rs, Bottom = c.Bottom * rs, Top = o.Y });
                }
            }
        }

        public static void AddLights(ObjectLibrary lib, PartShapes shapes, ObjectInstance o, List<StructureLight> list)
        {
            var def = lib.Objects[o.Def];
            if (def.Light != null && def.Kind != ObjectLibrary.Structure)
            {
                list.Add(new StructureLight { X = o.X, Y = o.Y + def.Light.LiftM, Z = o.Z, Shape = -1 });
                return;
            }
            for (int pi = 0; pi < def.Parts.Count; pi++)
            {
                var anchors = shapes.Lights[o.Def][pi];
                if (anchors == null || anchors[o.Variant] == null) continue;
                var p = def.Parts[pi];
                foreach (var a in anchors[o.Variant])
                {
                    Rotate(o, (p.OffsetX + a.X * p.ScaleX) * o.Size, (p.OffsetY + a.Y * p.ScaleY) * o.Size, (p.OffsetZ + a.Z * p.ScaleZ) * o.Size, out float lx, out float ly, out float lz);
                    list.Add(new StructureLight { X = lx + o.X, Y = ly + o.Y, Z = lz + o.Z, Shape = a.Shape, Indoor = a.Indoor, Drape = a.Drape });
                }
            }
        }

        public static void AddPart(ObjectLibrary lib, PartShapes shapes, ObjectInstance o, int pi, List<ObjectColumn> list, bool contact)
        {
            var def = lib.Objects[o.Def];
            var local = shapes.Columns[o.Def][pi];
            var p = new ColumnPart(def.Parts[pi], local != null);
            var v = p.Variant(shapes.Heights[o.Def][pi][o.Variant], def.Id, pi, o.Variant);
            var sink = new ColumnList { List = list };
            var templates = new ColumnArrays();
            if (local != null)
            {
                templates.Columns = local[o.Variant];
                v.Count = templates.Columns.Length;
                templates.Boxes = contact ? null : shapes.Boxes[o.Def][pi]?[o.Variant];
                v.BoxCount = templates.Boxes?.Length ?? 0;
            }
            p.Expand(o, v, contact, ref templates, ref sink);
            if (!contact || local == null) return;
            float rs = Math.Min(p.ScaleX, p.ScaleZ) * o.Size;
            foreach (var c in shapes.Contacts[o.Def][pi][o.Variant]) list.Add(p.Place(o, c, rs));
        }

        public static void Rotate(ObjectInstance q, float vx, float vy, float vz, out float rx, out float ry, out float rz)
        {
            float tx = 2 * (q.Qy * vz - q.Qz * vy), ty = 2 * (q.Qz * vx - q.Qx * vz), tz = 2 * (q.Qx * vy - q.Qy * vx);
            rx = vx + q.Qw * tx + (q.Qy * tz - q.Qz * ty);
            ry = vy + q.Qw * ty + (q.Qz * tx - q.Qx * tz);
            rz = vz + q.Qw * tz + (q.Qx * ty - q.Qy * tx);
        }
    }

    public sealed class PartShape
    {
        public readonly float Height = 1f;
        public readonly float[] Seat;
        public readonly ObjectColumn[] Columns, Contacts, Grounds, Lush;
        public readonly SolidBox[] Boxes;
        public readonly StructureLight[] Lights;
        public readonly RoomLight[] Rooms;
        public readonly RoomOpening[] Openings;
        public readonly RoofTemplate Roof;

        public PartShape(int shape, ulong key)
        {
            if (shape == ObjectPart.Rock) Height = ObjectMeshes.RockHeight(key);
            if (shape == ObjectPart.RockSlab) ObjectMeshes.SlabForm(key, out Height, out _);
            if (!ObjectPart.IsStructure(shape)) return;
            var l = Structures.Layout(shape, key);
            var grounds = new List<ObjectColumn>();
            Structures.GroundPoints(shape, l, grounds);
            Seat = Structures.Seat(shape);
            Columns = l.Columns.ToArray();
            Contacts = l.Contacts.ToArray();
            Grounds = grounds.ToArray();
            if (l.Lush.Count > 0) Lush = l.Lush.ToArray();
            if (l.Boxes.Count > 0) Boxes = l.Boxes.ToArray();
            if (l.Lights.Count > 0) Lights = l.Lights.ToArray();
            Roof = l.Roof;
            var t = Structures.Template(shape, key);
            if (t != null) Daylight.Of(t, out Rooms, out Openings);
        }

        internal PartShape(GroundBake.In i)
        {
            Height = i.Float();
            Seat = i.Raw<float>();
            Columns = i.Raw<ObjectColumn>(); Contacts = i.Raw<ObjectColumn>(); Grounds = i.Raw<ObjectColumn>(); Lush = i.Raw<ObjectColumn>();
            Boxes = i.Raw<SolidBox>();
            Lights = i.Raw<StructureLight>();
            Rooms = i.Raw<RoomLight>();
            Openings = i.Raw<RoomOpening>();
            if (i.Bool()) Roof = new RoofTemplate { OffsetX = i.Float(), OffsetZ = i.Float(), Hx = i.Float(), Hz = i.Float(), Y = i.Float(), Round = i.Bool(), Valid = true };
        }

        internal void Write(GroundBake.Out o)
        {
            o.Float(Height);
            o.Raw(Seat);
            o.Raw(Columns); o.Raw(Contacts); o.Raw(Grounds); o.Raw(Lush);
            o.Raw(Boxes);
            o.Raw(Lights);
            o.Raw(Rooms);
            o.Raw(Openings);
            o.Bool(Roof.Valid);
            if (Roof.Valid) { o.Float(Roof.OffsetX); o.Float(Roof.OffsetZ); o.Float(Roof.Hx); o.Float(Roof.Hz); o.Float(Roof.Y); o.Bool(Roof.Round); }
        }
    }

    public sealed class PartShapes
    {
        public float[][][] Heights, Seats;
        public ObjectColumn[][][][] Columns, Contacts, Lush, Grounds;
        public SolidBox[][][][] Boxes;
        public StructureLight[][][][] Lights;
        public RoomLight[][][][] Rooms;
        public RoomOpening[][][][] Openings;
        public RoofTemplate[][][] Roofs;

        public static PartShapes Of(ObjectLibrary lib) => Of(lib, (part, key) => new PartShape(part.Shape, key));

        public static PartShapes Of(ObjectLibrary lib, Func<ObjectPart, ulong, PartShape> of)
        {
            int n = lib.Objects.Count;
            var s = new PartShapes { Heights = new float[n][][], Seats = new float[n][][], Columns = new ObjectColumn[n][][][], Contacts = new ObjectColumn[n][][][], Lush = new ObjectColumn[n][][][], Grounds = new ObjectColumn[n][][][], Boxes = new SolidBox[n][][][], Lights = new StructureLight[n][][][], Rooms = new RoomLight[n][][][], Openings = new RoomOpening[n][][][], Roofs = new RoofTemplate[n][][] };
            for (int d = 0; d < n; d++)
            {
                var def = lib.Objects[d];
                s.Heights[d] = new float[def.Parts.Count][];
                s.Seats[d] = new float[def.Parts.Count][];
                s.Columns[d] = new ObjectColumn[def.Parts.Count][][];
                s.Contacts[d] = new ObjectColumn[def.Parts.Count][][];
                s.Lush[d] = new ObjectColumn[def.Parts.Count][][];
                s.Grounds[d] = new ObjectColumn[def.Parts.Count][][];
                s.Boxes[d] = new SolidBox[def.Parts.Count][][];
                s.Lights[d] = new StructureLight[def.Parts.Count][][];
                s.Rooms[d] = new RoomLight[def.Parts.Count][][];
                s.Openings[d] = new RoomOpening[def.Parts.Count][][];
                s.Roofs[d] = new RoofTemplate[def.Parts.Count][];
                for (int p = 0; p < def.Parts.Count; p++)
                {
                    s.Heights[d][p] = new float[def.Variants];
                    for (int v = 0; v < def.Variants; v++)
                    {
                        var shape = of(def.Parts[p], ObjectMeshes.Key(def.Id, p, v));
                        s.Heights[d][p][v] = shape.Height;
                        s.Seats[d][p] = shape.Seat;
                        Keep(ref s.Columns[d][p], shape.Columns);
                        Keep(ref s.Contacts[d][p], shape.Contacts);
                        Keep(ref s.Grounds[d][p], shape.Grounds);
                        Keep(ref s.Lush[d][p], shape.Lush);
                        Keep(ref s.Boxes[d][p], shape.Boxes);
                        Keep(ref s.Lights[d][p], shape.Lights);
                        Keep(ref s.Rooms[d][p], shape.Rooms);
                        Keep(ref s.Openings[d][p], shape.Openings);
                        if (ObjectPart.IsStructure(def.Parts[p].Shape)) (s.Roofs[d][p] ??= new RoofTemplate[def.Variants])[v] = shape.Roof;

                        void Keep<T>(ref T[][] all, T[] one)
                        {
                            if (one != null) (all ??= new T[def.Variants][])[v] = one;
                        }
                    }
                }
            }
            return s;
        }
    }

    public struct ObjectColumn
    {
        public const float HalfStepM = 0.02f;

        const int BoxMark = unchecked((int)0xE0000000), HalfMost = 1007, HalfBits = 0x3FF, HxShift = 19, HzShift = 9, TurnBits = 0x1FF, TurnZero = 256;
        const float TurnPer = 615f;

        public float X, Z, R, Bottom, Top;

        public readonly bool IsBox => BitConverter.SingleToInt32Bits(R) < 0;

        public readonly float Reach
        {
            get
            {
                if (!IsBox) return R;
                Half(BitConverter.SingleToInt32Bits(R), out float hx, out float hz);
                return (float)Math.Sqrt(hx * hx + hz * hz);
            }
        }

        public static float Box(float hx, float hz, float c, float s)
        {
            if (Math.Abs(s) > Math.Abs(c)) (hx, hz, c, s) = (hz, hx, s, -c);
            if (c < 0f) (c, s) = (-c, -s);
            int q = TurnZero + (int)Math.Floor(s / (1f + c) * TurnPer + 0.5f);
            return BitConverter.Int32BitsToSingle(BoxMark | Steps(hx) << HxShift | Steps(hz) << HzShift | q);
        }

        static int Steps(float m) => Math.Max(1, Math.Min(HalfMost, (int)Math.Floor(m / HalfStepM + 0.5f)));

        static void Half(int bits, out float hx, out float hz)
        {
            hx = HalfStepM * (bits >> HxShift & HalfBits);
            hz = HalfStepM * (bits >> HzShift & HalfBits);
        }

        public readonly void Sides(out float hx, out float hz, out float c, out float s)
        {
            int bits = BitConverter.SingleToInt32Bits(R);
            Half(bits, out hx, out hz);
            float t = ((bits & TurnBits) - TurnZero) / TurnPer, q = 1f / (1f + t * t);
            c = (1f - t * t) * q;
            s = 2f * t * q;
        }

        public readonly bool Touches(float x, float z, float r)
        {
            float dx = X - x, dz = Z - z, rr = r + R;
            return !(dx * dx + dz * dz >= rr * rr) && (!IsBox || BoxTouches(dx, dz, r));
        }

        readonly bool BoxTouches(float dx, float dz, float r)
        {
            Sides(out float hx, out float hz, out float c, out float s);
            float ox = Math.Max(0f, Math.Abs(dx * c + dz * s) - hx), oz = Math.Max(0f, Math.Abs(dz * c - dx * s) - hz);
            return ox * ox + oz * oz < r * r;
        }

        public static bool Ahead(float dx, float dz, float hx, float hz, float c, float s, out float near)
        {
            float far = float.PositiveInfinity;
            near = float.NegativeInfinity;
            return Slab(dx * c + dz * s, c, hx, ref near, ref far) && Slab(dz * c - dx * s, -s, hz, ref near, ref far) && far > 0f;
        }

        static bool Slab(float at, float along, float half, ref float near, ref float far)
        {
            if (Math.Abs(along) < 1e-6f) return Math.Abs(at) < half;
            float a = (at - half) / along, b = (at + half) / along;
            near = Math.Max(near, Math.Min(a, b));
            far = Math.Min(far, Math.Max(a, b));
            return near < far;
        }
    }

    public struct SolidBox
    {
        public int From, To;
        public float X, Z, Hx, Hz, C, S, Bottom, Top;

        public readonly ObjectColumn Place(in ObjectInstance o, float ox, float oy, float oz, float sx, float sy, float sz)
        {
            ObjectField.Rotate(o, (ox + X * sx) * o.Size, (oy + Bottom * sy) * o.Size, (oz + Z * sz) * o.Size, out float cx, out float cy, out float cz);
            ObjectField.Rotate(o, C * Hx * sx * o.Size, 0f, S * Hx * sz * o.Size, out float ux, out _, out float uz);
            ObjectField.Rotate(o, -S * Hz * sx * o.Size, 0f, C * Hz * sz * o.Size, out float vx, out _, out float vz);
            float hx = (float)Math.Sqrt(ux * ux + uz * uz), hz = (float)Math.Sqrt(vx * vx + vz * vz);
            return new ObjectColumn { X = cx + o.X, Z = cz + o.Z, R = ObjectColumn.Box(hx, hz, ux / hx, uz / hx), Bottom = cy + o.Y, Top = cy + o.Y + (Top - Bottom) * sy * o.Size };
        }
    }

    public interface IColumnTable
    {
        float CellM { get; }
        float RegionM { get; }
        int Across { get; }
        bool Grid(int region, out RegionGrid g);
        int Start(int region, int cell);
        ObjectColumn Column(int region, int k);
    }

    public struct NoColumns : IColumnTable
    {
        public float CellM => 1;
        public float RegionM => 1;
        public int Across => 0;
        public bool Grid(int region, out RegionGrid g) { g = default; return false; }
        public int Start(int region, int cell) => 0;
        public ObjectColumn Column(int region, int k) => default;
    }

    public struct ColumnsBelow<T> : IColumnTable where T : struct, IColumnTable
    {
        public T Table;
        public float Top;

        public float CellM => Table.CellM;
        public float RegionM => Table.RegionM;
        public int Across => Table.Across;
        public bool Grid(int region, out RegionGrid g) => Table.Grid(region, out g);
        public int Start(int region, int cell) => Table.Start(region, cell);

        public ObjectColumn Column(int region, int k)
        {
            var c = Table.Column(region, k);
            if (c.Bottom >= Top) c.Bottom = float.PositiveInfinity;
            return c;
        }
    }

    public interface IColumnVisitor
    {
        void Visit(in ObjectColumn c, Span<float> tops);
    }

    public static class Obstacles
    {
        public static readonly ObjectColumn Dead = new ObjectColumn { Bottom = float.PositiveInfinity, Top = float.NegativeInfinity };

        public static bool IsDead(ObjectColumn c) => c.Top < c.Bottom;

        public static float Top<T>(T t, float x, float z, float r, float bottom, float top) where T : struct, IColumnTable => Top(t, x, z, r, bottom, top, out _);

        public static float Top<T>(T t, float x, float z, float r, float bottom, float top, out float under) where T : struct, IColumnTable
        {
            var tops = new Tops { X = x, Z = z, R = r, Bottom = bottom, Top = top, Best = float.NegativeInfinity, Under = float.PositiveInfinity };
            Near(t, x, z, r, ref tops, default);
            under = tops.Under;
            return tops.Best;
        }

        struct Tops : IColumnVisitor
        {
            public float X, Z, R, Bottom, Top, Best, Under;

            public void Visit(in ObjectColumn c, Span<float> _)
            {
                if (!c.Touches(X, Z, R)) return;
                if (c.Bottom >= Top) Under = Math.Min(Under, c.Bottom);
                else if (c.Top > Bottom && c.Top > Best) Best = c.Top;
            }
        }

        public static float Rest<T>(T t, float x, float z, float y, out bool grazes) where T : struct, IColumnTable
        {
            var rests = new Rests { X = x, Z = z, Y = y, Best = float.NegativeInfinity };
            Near(t, x, z, Walk.Radius, ref rests, default);
            grazes = rests.Grazes;
            return rests.Best <= y + Walk.StepUp ? rests.Best : float.NegativeInfinity;
        }

        struct Rests : IColumnVisitor
        {
            public float X, Z, Y, Best;
            public bool Grazes;

            public void Visit(in ObjectColumn c, Span<float> _)
            {
                if (c.Bottom >= Y + Walk.StepUp || !c.Touches(X, Z, Walk.Radius)) return;
                bool within = c.Touches(X, Z, Walk.Radius - Walk.Skin);
                if (within || c.Top <= Y + Walk.ObjectStep) Best = Math.Max(Best, c.Top);
                else Grazes = true;
            }
        }

        public static void Near<T, TV>(T t, float x, float z, float r, ref TV visitor, Span<float> tops) where T : struct, IColumnTable where TV : struct, IColumnVisitor
        {
            int across = t.Across;
            if (across <= 0) return;
            float size = t.RegionM, cell = t.CellM;
            int rx = (int)Math.Floor(x / size), rz = (int)Math.Floor(z / size);
            for (int qz = Math.Max(0, rz - 1); qz <= Math.Min(across - 1, rz + 1); qz++)
                for (int qx = Math.Max(0, rx - 1); qx <= Math.Min(across - 1, rx + 1); qx++)
                {
                    int region = qz * across + qx;
                    if (!t.Grid(region, out var g) || g.W == 0) continue;
                    float reach = r + g.Max;
                    int x0 = Math.Max(g.X0, (int)Math.Floor((x - reach) / cell)), x1 = Math.Min(g.X0 + g.W - 1, (int)Math.Floor((x + reach) / cell));
                    int z0 = Math.Max(g.Z0, (int)Math.Floor((z - reach) / cell)), z1 = Math.Min(g.Z0 + g.H - 1, (int)Math.Floor((z + reach) / cell));
                    if (x0 > x1 || z0 > z1) continue;
                    for (int cz = z0; cz <= z1; cz++)
                    {
                        int row = (cz - g.Z0) * g.W - g.X0;
                        for (int k = t.Start(region, row + x0), e = t.Start(region, row + x1 + 1); k < e; k++) visitor.Visit(t.Column(region, k), tops);
                    }
                }
        }
    }
}
