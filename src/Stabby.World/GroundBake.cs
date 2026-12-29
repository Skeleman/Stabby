using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace Stabby.World
{
    public sealed class DetailArrays
    {
        public float[] Amp, Offsets;
        public byte[] RockBlocks;
        public byte[] Wall;
        public byte[] Hard, Bare;
        public RiverPiece[] Pieces;
        public int[] PieceBins, PieceEnds, Items;
        public byte[] PieceLocal;
        public int[] DuneTiles;
        public ushort[] Dunes;
        public DuneSpec[] DuneSpecs;
        public byte[] Relief;
        public RiverPiece[] LakePieces;
        public RiverSpan[] Spans;
        public uint[] Tints;
    }

    public sealed class GroundBake
    {
        public const int Format = 53, Sections = 10, Stored = 3;

        public ulong Key;
        public DetailArrays Detail;
        public CellMap Shore;
        public FeatureEdit[] Edits;
        public CaveGraph[] Caves;
        public ObjectInstance[] Discoveries;
        public RoadSegment[] Roads;
        public CaveBrook[] Brooks;
        public PoolRecord[] Pools;
        public NpcSite[] NpcSites;
        public InteriorTemplate[] Interiors;
        public FieldCaches Field;
        public ViewBake View;

        public static GroundBake Run(GeneratedWorld w, ulong key, bool caches, out TerrainDetail detail, int every = 1, float spawnX = float.NaN, float spawnZ = float.NaN) => Run(w, key, caches, out detail, out _, every, spawnX, spawnZ);

        public static GroundBake Run(GeneratedWorld w, ulong key, bool caches, out TerrainDetail detail, out ObjectField live, int every = 1, float spawnX = float.NaN, float spawnZ = float.NaN) => Run(w, key, caches, out detail, out live, out _, every, spawnX, spawnZ);

        public static GroundBake Run(GeneratedWorld w, ulong key, bool caches, out TerrainDetail detail, out ObjectField live, out ObjectField baked, int every = 1, float spawnX = float.NaN, float spawnZ = float.NaN, Func<TerrainDetail, Features.NaturalStage, TownPlan[]> towns = null)
        {
            GenerationOnly.Ran("GroundBake.Run");
            Fallbacks.Enter("bake/terrain detail");
            detail = new TerrainDetail(w);
            Fallbacks.Leave("bake/terrain detail");
            var stage = Features.Natural(w, detail, Features.Rock(w, detail));
            if (towns != null) stage.Towns = towns(detail, stage);
            var edits = Features.Place(w, detail, stage, out var caves, out var discoveries, out var roads, out live);
            Fallbacks.Enter("bake/rock blocks and wall detail");
            detail.Arrays.RockBlocks = GeoFields.RockBlocks(w);
            detail.Arrays.Wall = WallDetail.Field(w, out _);
            Fallbacks.Leave("bake/rock blocks and wall detail");
            Fallbacks.Enter("bake/shore cells");
            var shore = w.ShoreCells();
            Fallbacks.Leave("bake/shore cells");
            Fallbacks.Enter("bake/cave brooks");
            var brooks = CaveBrooks.Build(w, detail, edits, caves);
            Fallbacks.Leave("bake/cave brooks");
            Fallbacks.Enter("bake/npc sites");
            var sites = Stabby.World.NpcSites.Build(w, detail, edits, caves);
            Fallbacks.Leave("bake/npc sites");
            Fallbacks.Enter("bake/interiors");
            var interiors = w.Objects != null ? Structures.Templates(w.Objects) : Array.Empty<InteriorTemplate>();
            Fallbacks.Leave("bake/interiors", interiors.Length);
            var bake = new GroundBake
            {
                Key = key, Detail = detail.Arrays, Shore = shore, Edits = edits, Caves = caves, Discoveries = discoveries, Roads = roads,
                Brooks = brooks,
                NpcSites = sites,
                Interiors = interiors,
            };
            baked = null;
            bake.Pools = Array.Empty<PoolRecord>();
            if (w.Objects != null && w.Biome != null)
            {
                Fallbacks.Enter("bake/fresh field");
                var field = live.Fresh(edits, discoveries);
                Fallbacks.Leave("bake/fresh field");
                Fallbacks.Enter("bake/pools");
                bake.Pools = field.PoolRecords();
                Fallbacks.Leave("bake/pools", bake.Pools.Length);
                if (caches)
                {
                    baked = field;
                    bake.Field = field.Caches(every, spawnX, spawnZ);
                }
            }
            if (caches)
            {
                Fallbacks.Enter("bake/view");
                bake.View = ViewBake.Of(w, detail, edits);
                Fallbacks.Leave("bake/view");
            }
            return bake;
        }

        public static readonly string[] KeyFiles = { "biomes.json", "materials.json", "objects.json", "caves.json", "peoples.json", "geology.json" };

        public static ulong KeyOf(IReadOnlyList<byte[]> files, float density)
        {
            var all = new byte[files.Count + 1][];
            for (int i = 0; i < files.Count; i++) all[i] = files[i];
            all[files.Count] = Encoding.ASCII.GetBytes($"ground {Format} generator {WorldConfig.GeneratorVersion} chunks {WorldChunks.Version} density {BitConverter.SingleToInt32Bits(density)}");
            return WorldFile.ContentHash(all);
        }

        public byte[] Write()
        {
            var parts = new byte[Sections][];
            Workers.For(0, Sections, s =>
            {
                var o = new Out(new MemoryStream());
                switch (s)
                {
                    case 0: o.Raw(Detail.Amp); break;
                    case 1: o.Raw(Detail.Offsets); o.Raw(Detail.Hard); o.Raw(Detail.Bare); o.Raw(Detail.RockBlocks); o.Raw(Detail.Wall); break;
                    case 2: o.Raw(Detail.PieceBins); o.Raw(Detail.PieceLocal); o.Raw(Detail.PieceEnds); o.Raw(Detail.Items); o.Raw(Detail.Pieces); o.Raw(Detail.DuneTiles); o.Raw(Detail.Dunes); o.Raw(Detail.DuneSpecs); o.Raw(Detail.Relief); o.Raw(Detail.LakePieces); o.Raw(Detail.Spans); o.Raw(Detail.Tints); break;
                    case Stored: o.Raw(Field?.PlacedPack); break;
                    case 4: o.Raw(Field?.PlacedAt); o.Raw(Field?.PlacedRaw); o.Raw(Field?.PlacedSum); o.Raw(Field?.PlacedFine); break;
                    case 5: o.Long(View?.Key ?? 0); o.Raw(View?.Nodes); o.Raw(View?.CanopyTable); o.Raw(View?.PlumeTable); o.Raw(View?.WaterTable); o.Raw(View?.Plume); break;
                    case 6: o.Raw(View?.Canopy); break;
                    case 7: o.Raw(View?.Water); break;
                    case 8: o.Raw(View?.FieldTable); o.Raw(View?.Field); break;
                    default: Rest(o); break;
                }
                parts[s] = o.ToArray();
            });
            var packed = new byte[Sections][];
            Workers.For(0, Sections, s =>
            {
                if (s == Stored) { packed[s] = parts[s]; return; }
                var m = new MemoryStream();
                using (var z = new DeflateStream(m, CompressionLevel.Optimal, true)) z.Write(parts[s], 0, parts[s].Length);
                packed[s] = m.ToArray();
            });
            var head = new Out(new MemoryStream());
            head.Int(Format); head.Long(Key); head.Int(Sections);
            for (int s = 0; s < Sections; s++) { head.Int(parts[s].Length); head.Int(packed[s].Length); head.Long(s == Stored ? 0 : WorldChunks.Checksum(parts[s])); }
            var m2 = new MemoryStream();
            var h = head.ToArray();
            m2.Write(h, 0, h.Length);
            foreach (var p in packed) m2.Write(p, 0, p.Length);
            return m2.ToArray();
        }

        public static GroundBake Read(byte[] data, int at, int count, LoadTimes times = null)
        {
            var head = new In(data, at, count);
            if (head.Int() != Format) throw new FormatException("ground bake has another format");
            ulong key = head.Long();
            if (head.Int() != Sections) throw new FormatException("ground bake has another section count");
            var raw = new int[Sections];
            var len = new int[Sections];
            var sum = new ulong[Sections];
            var start = new int[Sections];
            long o = 0;
            for (int s = 0; s < Sections; s++)
            {
                raw[s] = head.Int(); len[s] = head.Int(); sum[s] = head.Long();
                if (s == Stored && raw[s] != len[s]) throw new FormatException("ground bake placed section is not stored whole");
                if (raw[s] < 0 || len[s] < 0) throw new FormatException($"ground bake section {s} has a negative length");
                o += len[s];
            }
            if (o != head.Left) throw new FormatException($"ground bake sections need {o} bytes, {head.Left} remain");
            int pos = head.Position;
            for (int s = 0; s < Sections; s++) { start[s] = pos; pos += len[s]; }
            var bake = new GroundBake { Key = key, Detail = new DetailArrays() };
            var d = bake.Detail;
            var v = new ViewBake();
            byte[] placedPack = null;
            int[] placedAt = null, placedRaw = null, placedFine = null;
            ulong[] placedSum = null;
            try
            {
                Workers.For(0, Sections, s =>
                {
                    if (s == Stored) { var i3 = new In(data, start[Stored], len[Stored]); placedPack = i3.Raw<byte>(); i3.End(); return; }
                    var b = new byte[raw[s]];
                    int got = 0;
                    using (var z = new DeflateStream(new MemoryStream(data, start[s], len[s], false), CompressionMode.Decompress))
                    {
                        for (int r; got < b.Length && (r = z.Read(b, got, b.Length - got)) > 0;) got += r;
                        if (got < b.Length || z.ReadByte() >= 0) throw new FormatException($"ground bake section {s} inflates to the wrong length");
                    }
                    if (WorldChunks.Checksum(b) != sum[s]) throw new FormatException($"ground bake section {s} fails its checksum");
                    var i = new In(b);
                    switch (s)
                    {
                        case 0: d.Amp = i.Raw<float>(); break;
                        case 1: d.Offsets = i.Raw<float>(); d.Hard = i.Raw<byte>(); d.Bare = i.Raw<byte>(); d.RockBlocks = i.Raw<byte>(); d.Wall = i.Raw<byte>(); break;
                        case 2: d.PieceBins = i.Raw<int>(); d.PieceLocal = i.Raw<byte>(); d.PieceEnds = i.Raw<int>(); d.Items = i.Raw<int>(); d.Pieces = i.Raw<RiverPiece>(); d.DuneTiles = i.Raw<int>(); d.Dunes = i.Raw<ushort>(); d.DuneSpecs = i.Raw<DuneSpec>(); d.Relief = i.Raw<byte>(); d.LakePieces = i.Raw<RiverPiece>(); d.Spans = i.Raw<RiverSpan>(); d.Tints = i.Raw<uint>(); break;
                        case 4: placedAt = i.Raw<int>(); placedRaw = i.Raw<int>(); placedSum = i.Raw<ulong>(); placedFine = i.Raw<int>(); break;
                        case 5: v.Key = i.Long(); v.Nodes = i.Raw<float>(); v.CanopyTable = i.Raw<float>(); v.PlumeTable = i.Raw<float>(); v.WaterTable = i.Raw<float>(); v.Plume = i.Raw<byte>(); break;
                        case 6: v.Canopy = i.Raw<byte>(); break;
                        case 7: v.Water = i.Raw<float>(); break;
                        case 8: v.FieldTable = i.Raw<float>(); v.Field = i.Raw<float>(); break;
                        default: bake.Rest(i); break;
                    }
                    i.End();
                });
            }
            catch (AggregateException e)
            {
                var f = e.Flatten().InnerExceptions[0];
                throw f is FormatException ? (FormatException)f : new FormatException($"ground bake is corrupt: {f.Message}", f);
            }
            if (v.Nodes != null) bake.View = v;
            times?.Mark("inflate and parse");
            if ((placedAt == null) != (placedPack == null) || (placedAt == null) != (placedRaw == null) || (placedAt == null) != (placedSum == null)
                || (placedAt == null) != (placedFine == null) || placedAt != null && (bake.Field == null || !Increasing(placedFine) || !Ascending(placedAt, placedPack.Length) || placedRaw.Length != placedAt.Length - 1 || placedSum.Length != placedRaw.Length || Array.Exists(placedRaw, r => r < 0)))
                throw new FormatException("ground bake placed objects do not fit their chunk table");
            if (bake.Field != null) { bake.Field.PlacedPack = placedPack; bake.Field.PlacedAt = placedAt; bake.Field.PlacedRaw = placedRaw; bake.Field.PlacedSum = placedSum; bake.Field.PlacedFine = placedFine; }
            if (d.Amp == null || d.Offsets == null || d.PieceBins == null || d.PieceLocal == null || d.PieceEnds == null || d.Items == null || d.Hard == null || d.Bare == null || d.Pieces == null || d.DuneTiles == null || d.Dunes == null || d.DuneSpecs == null || d.Relief == null || d.LakePieces == null || d.Spans == null || d.Tints == null || bake.Edits == null || bake.Caves == null || bake.Roads == null || bake.Brooks == null || bake.NpcSites == null || bake.Interiors == null)
                throw new FormatException("ground bake is missing a section");
            return bake;
        }

        void Rest(Out o)
        {
            o.Int(Shore.N); o.Raw(Shore.Start); o.Raw(Shore.Local); o.Raw(Shore.Value);
            Write(o, Edits);
            o.Int(Caves.Length);
            foreach (var g in Caves)
            {
                o.Str(g.Class); o.Int(g.Tile); o.Bool(g.Crystal); o.Bool(g.Ice); o.Bool(g.Obsidian);
                o.Int(g.Nodes.Count);
                foreach (var n in g.Nodes) { o.Float(n.X); o.Float(n.Y); o.Float(n.Z); o.Float(n.Hx); o.Float(n.Hz); o.Bool(n.Entrance); o.Bool(n.Hall); }
                o.Int(g.Edges.Count);
                foreach (var e in g.Edges) { o.Int(e.A); o.Int(e.B); o.Float(e.R); o.Raw(e.Points); }
            }
            o.Raw(Discoveries);
            o.Raw(Roads);
            o.Int(Brooks.Length);
            foreach (var b in Brooks)
            {
                o.Int(b.Graph); o.Int(b.End); o.Int(b.Outlet); o.Int(b.Fall); o.Int(b.Source);
                o.Float(b.Flow); o.Float(b.BasinX); o.Float(b.BasinZ); o.Float(b.BasinReach); o.Float(b.PoolR);
                o.Float(b.HeadX); o.Float(b.HeadZ); o.Float(b.HeadReach); o.Float(b.HeadLevel); o.Float(b.LipX); o.Float(b.LipY); o.Float(b.LipZ);
                o.Raw(b.Points); o.Raw(b.Tops); o.Raw(b.Nodes);
            }
            o.Raw(Pools);
            o.Int(NpcSites.Length);
            foreach (var n in NpcSites) { o.Int(n.Graph); o.Int(n.Kind); o.Float(n.At.X); o.Float(n.At.Y); o.Float(n.At.Z); o.Float(n.At.Hx); o.Float(n.At.Hz); }
            o.Int(Interiors.Length);
            foreach (var t in Interiors) { o.Long(t.Key); o.Float(t.Unit); o.Float(t.C); o.Float(t.S); o.Raw(t.Rooms); o.Raw(t.Portals); o.Raw(t.Slots); }
            var f = Field;
            o.Bool(f != null);
            if (f == null) return;
            o.Raw(f.BogPools); o.Raw(f.QuicksandPools); o.Raw(f.Roads); o.Raw(f.Sites); o.Raw(f.SiteChunks);
            o.Int(f.Plans.Length);
            foreach (var p in f.Plans)
            {
                o.Int(p.Town); o.Int(p.Landmark);
                o.Float(p.X); o.Float(p.Z); o.Float(p.Ux); o.Float(p.Uz); o.Float(p.Radius); o.Float(p.LaneWidthM); o.Int(p.Tier); o.Float(p.WallM); o.Float(p.GateM); o.Bool(p.WallAsked); o.Byte((byte)p.Resource); o.Float(p.MineX); o.Float(p.MineZ);
                o.Raw(p.Lanes); o.Raw(Array.ConvertAll(p.LaneClass, c => (byte)c)); o.Raw(p.Arrivals); o.Raw(p.Edge); o.Raw(p.Members.ToArray()); o.Raw(p.Works.ToArray());
                Write(o, p.Plots); o.Raw(p.MemberDistricts); o.Raw(p.MemberPlots); o.Raw(p.PlotDistricts); o.Raw(p.PlotOrdinals); o.Raw(p.QuarterRoles); o.Int(p.People); o.Int(p.Rank); o.Raw(p.Mix); o.Raw(p.Grounds);
            }
            o.Int(f.Towns.Length);
            foreach (var t in f.Towns) { o.Str(t.Kind); o.Float(t.X); o.Float(t.Y); }
            o.Raw(f.HotX); o.Raw(f.HotZ); o.Raw(f.HotR);
            o.Raw(f.Tolls); o.Raw(f.Barriers); o.Raw(f.OasisPools);
        }

        static CellMap ReadShore(In i)
        {
            int n = i.Int();
            int[] start = i.Raw<int>();
            var local = i.Raw<byte>();
            int[] bits = i.Raw<int>();
            if (n <= 0 || n > 1 << 14 || !CellMap.Fits(n, start, local, bits)) throw new FormatException("ground bake shore cells do not fit their world");
            return CellMap.Of(n, start, local, bits);
        }

        void Rest(In i)
        {
            Shore = ReadShore(i);
            Edits = ReadEdits(i);
            Caves = new CaveGraph[i.Count(4)];
            for (int k = 0; k < Caves.Length; k++)
            {
                var g = new CaveGraph { Class = i.Str(), Tile = i.Int(), Crystal = i.Bool(), Ice = i.Bool(), Obsidian = i.Bool() };
                for (int n = i.Count(22); n > 0; n--) g.Nodes.Add(new CaveNode { X = i.Float(), Y = i.Float(), Z = i.Float(), Hx = i.Float(), Hz = i.Float(), Entrance = i.Bool(), Hall = i.Bool() });
                for (int n = i.Count(16); n > 0; n--) g.Edges.Add(new CaveEdge { A = i.Int(), B = i.Int(), R = i.Float(), Points = i.Raw<float>() });
                Caves[k] = g;
            }
            Discoveries = i.Raw<ObjectInstance>();
            Roads = i.Raw<RoadSegment>();
            Brooks = new CaveBrook[i.Count(80)];
            for (int k = 0; k < Brooks.Length; k++)
                Brooks[k] = new CaveBrook
                {
                    Graph = i.Int(), End = i.Int(), Outlet = i.Int(), Fall = i.Int(), Source = i.Int(),
                    Flow = i.Float(), BasinX = i.Float(), BasinZ = i.Float(), BasinReach = i.Float(), PoolR = i.Float(),
                    HeadX = i.Float(), HeadZ = i.Float(), HeadReach = i.Float(), HeadLevel = i.Float(), LipX = i.Float(), LipY = i.Float(), LipZ = i.Float(),
                    Points = i.Raw<float>(), Tops = i.Raw<float>(), Nodes = i.Raw<int>(),
                };
            Pools = i.Raw<PoolRecord>() ?? throw new FormatException("ground bake holds no pool records");
            NpcSites = new NpcSite[i.Count(28)];
            for (int k = 0; k < NpcSites.Length; k++)
                NpcSites[k] = new NpcSite { Graph = i.Int(), Kind = i.Int(), At = new CaveNode { X = i.Float(), Y = i.Float(), Z = i.Float(), Hx = i.Float(), Hz = i.Float() } };
            Interiors = new InteriorTemplate[i.Count(32)];
            for (int k = 0; k < Interiors.Length; k++)
            {
                Interiors[k] = new InteriorTemplate { Key = i.Long(), Unit = i.Float(), C = i.Float(), S = i.Float(), Rooms = i.Raw<StructureRoom>(), Portals = i.Raw<InteriorPortal>(), Slots = i.Raw<InteriorSlot>() };
                if (Interiors[k].Rooms == null || Interiors[k].Portals == null || Interiors[k].Slots == null) throw new FormatException("ground bake interior template is missing a part");
            }
            if (!i.Bool()) return;
            var f = Field = new FieldCaches { BogPools = i.Raw<float>(), QuicksandPools = i.Raw<float>(), Roads = i.Raw<RoadSegment>(), Sites = i.Raw<ObjectInstance>(), SiteChunks = i.Raw<int>() };
            f.Plans = new TownPlan[i.Count(64)];
            for (int k = 0; k < f.Plans.Length; k++)
            {
                var p = new TownPlan
                {
                    Town = i.Int(), Landmark = i.Int(),
                    X = i.Float(), Z = i.Float(), Ux = i.Float(), Uz = i.Float(), Radius = i.Float(), LaneWidthM = i.Float(), Tier = i.Int(), WallM = i.Float(), GateM = i.Float(), WallAsked = i.Bool(), Resource = i.Byte(), MineX = i.Float(), MineZ = i.Float(),
                };
                p.Lanes = i.Raw<float>() ?? throw new FormatException("ground bake town plan has no lanes");
                p.LaneClass = Array.ConvertAll(i.Raw<byte>() ?? Array.Empty<byte>(), c => (StreetClass)c);
                if (4 * p.LaneClass.Length != p.Lanes.Length) throw new FormatException("ground bake town plan has no street classes");
                p.Arrivals = i.Raw<float>() ?? throw new FormatException("ground bake town plan has no arrivals");
                p.Edge = i.Raw<float>();
                if (p.Edge == null || p.Edge.Length != TownPlan.Rays) throw new FormatException("ground bake town plan has no outline");
                p.Members.AddRange(i.Raw<ObjectInstance>() ?? throw new FormatException("ground bake town plan has no members"));
                p.Works.AddRange(i.Raw<ObjectInstance>() ?? throw new FormatException("ground bake town plan has no works"));
                p.Plots = ReadEdits(i);
                p.MemberDistricts = i.Raw<int>();
                p.MemberPlots = i.Raw<int>();
                p.PlotDistricts = i.Raw<int>();
                p.PlotOrdinals = i.Raw<int>();
                p.QuarterRoles = i.Raw<int>() ?? Array.Empty<int>();
                if (p.MemberDistricts == null || p.MemberPlots == null || p.PlotDistricts == null || p.PlotOrdinals == null) throw new FormatException("ground bake town plan has no districts");
                p.People = i.Int();
                p.Rank = i.Int();
                p.Mix = i.Raw<float>() ?? Array.Empty<float>();
                p.Grounds = i.Raw<RoadSegment>() ?? Array.Empty<RoadSegment>();
                f.Plans[k] = p;
            }
            f.Towns = new LandmarkSketch[i.Count(12)];
            for (int k = 0; k < f.Towns.Length; k++) f.Towns[k] = new LandmarkSketch { Kind = i.Str(), X = i.Float(), Y = i.Float() };
            f.HotX = i.Raw<float>(); f.HotZ = i.Raw<float>(); f.HotR = i.Raw<float>();
            f.Tolls = i.Raw<ObjectInstance>(); f.Barriers = i.Raw<ObjectInstance>(); f.OasisPools = i.Raw<float>();
            if (f.BogPools == null || f.QuicksandPools == null || f.Roads == null || f.Sites == null || f.SiteChunks == null || f.Sites.Length != f.SiteChunks.Length || f.HotX == null || f.HotZ == null || f.HotR == null || f.HotX.Length != f.HotZ.Length || f.HotX.Length != f.HotR.Length || f.Tolls == null || f.Barriers == null || f.Tolls.Length != f.Barriers.Length || f.OasisPools == null || f.OasisPools.Length % ObjectField.OasisStride != 0)
                throw new FormatException("ground bake object caches do not fit together");
        }

        static void Write(Out o, FeatureEdit[] edits)
        {
            o.Int(edits.Length);
            foreach (var e in edits)
            {
                o.Int(e.Kind); o.Int(e.Shape);
                o.Float(e.Ax); o.Float(e.Ay); o.Float(e.Az); o.Float(e.Bx); o.Float(e.By); o.Float(e.Bz); o.Float(e.R);
                o.Float(e.W); o.Float(e.H); o.Float(e.P); o.Float(e.T); o.Float(e.D); o.Float(e.F); o.Float(e.N); o.Float(e.S); o.Float(e.Coarse); o.Float(e.Bed); o.Float(e.Above);
                o.Bool(e.Fine); o.Bool(e.Ice); o.Bool(e.Obsidian); o.Bool(e.Link);
                if (e.Shape == FeatureEdit.Slabs || e.Shape == FeatureEdit.Fall) { o.Long(e.TopLo); o.Long(e.TopHi); o.Long(e.BackLo); o.Long(e.BackHi); o.Long(e.TiltLo); o.Long(e.TiltHi); o.Long(e.JointNear); o.Long(e.JointFar); o.Long(e.RiseNear); o.Long(e.RiseFar); o.Long(e.ChipLo); o.Long(e.ChipHi); o.Long(e.Worn); o.Float(e.Step); }
            }
        }

        static FeatureEdit[] ReadEdits(In i)
        {
            var edits = new FeatureEdit[i.Count(8)];
            for (int k = 0; k < edits.Length; k++)
            {
                edits[k] = new FeatureEdit
                {
                    Kind = i.Int(), Shape = i.Int(),
                    Ax = i.Float(), Ay = i.Float(), Az = i.Float(), Bx = i.Float(), By = i.Float(), Bz = i.Float(), R = i.Float(),
                    W = i.Float(), H = i.Float(), P = i.Float(), T = i.Float(), D = i.Float(), F = i.Float(), N = i.Float(), S = i.Float(), Coarse = i.Float(), Bed = i.Float(), Above = i.Float(),
                    Fine = i.Bool(), Ice = i.Bool(), Obsidian = i.Bool(), Link = i.Bool(),
                };
                if (edits[k].Shape != FeatureEdit.Slabs && edits[k].Shape != FeatureEdit.Fall) continue;
                edits[k].TopLo = i.Long(); edits[k].TopHi = i.Long(); edits[k].BackLo = i.Long(); edits[k].BackHi = i.Long(); edits[k].TiltLo = i.Long(); edits[k].TiltHi = i.Long(); edits[k].JointNear = i.Long(); edits[k].JointFar = i.Long(); edits[k].RiseNear = i.Long(); edits[k].RiseFar = i.Long(); edits[k].ChipLo = i.Long(); edits[k].ChipHi = i.Long(); edits[k].Worn = i.Long(); edits[k].Step = i.Float();
            }
            return edits;
        }

        static bool Increasing(int[] v)
        {
            for (int k = 1; k < v.Length; k++) if (v[k] <= v[k - 1]) return false;
            return v.Length == 0 || v[0] >= 0;
        }

        static bool Ascending(int[] start, int total)
        {
            if (start.Length == 0 || start[0] != 0 || start[start.Length - 1] != total) return false;
            for (int k = 1; k < start.Length; k++) if (start[k] < start[k - 1]) return false;
            return true;
        }

        static class Size<T> where T : unmanaged
        {
            public static readonly int Bytes = MemoryMarshal.AsBytes(new T[1].AsSpan()).Length;
        }

        internal sealed class Out
        {
            readonly MemoryStream m;
            readonly byte[] b = new byte[8];

            public Out(MemoryStream into) => m = into;

            public void Byte(byte v) => m.WriteByte(v);
            public void Int(int v) { BitConverter.TryWriteBytes(b, v); m.Write(b, 0, 4); }
            public void Long(ulong v) { BitConverter.TryWriteBytes(b, v); m.Write(b, 0, 8); }
            public void Float(float v) => Int(BitConverter.SingleToInt32Bits(v));
            public void Bool(bool v) => m.WriteByte(v ? (byte)1 : (byte)0);

            public void Str(string s)
            {
                if (s == null) { Int(-1); return; }
                var t = Encoding.UTF8.GetBytes(s);
                Int(t.Length);
                m.Write(t, 0, t.Length);
            }

            public void Raw<T>(T[] a) where T : unmanaged
            {
                if (a == null) { Int(-1); return; }
                Int(a.Length);
                m.Write(MemoryMarshal.AsBytes(a.AsSpan()));
            }

            public byte[] ToArray() => m.ToArray();
        }

        internal sealed class In
        {
            readonly byte[] d;
            readonly int end;
            int o;

            public In(byte[] d) : this(d, 0, d.Length) { }

            public In(byte[] d, int at, int count)
            {
                if (at < 0 || count < 0 || at > d.Length - count) throw new FormatException("ground bake lies outside the file");
                this.d = d; o = at; end = at + count;
            }

            public int Position => o;
            public int Left => end - o;

            void Need(long n) { if (n < 0 || n > end - o) throw new FormatException("ground bake ends early"); }

            public byte Byte() { Need(1); return d[o++]; }
            public int Int() { Need(4); int v = BitConverter.ToInt32(d, o); o += 4; return v; }
            public ulong Long() { Need(8); ulong v = BitConverter.ToUInt64(d, o); o += 8; return v; }
            public float Float() => BitConverter.Int32BitsToSingle(Int());
            public bool Bool() { Need(1); return d[o++] != 0; }

            public int Count(int minBytes)
            {
                int n = Int();
                Need((long)n * minBytes);
                return n;
            }

            public string Str()
            {
                int n = Int();
                if (n == -1) return null;
                Need(n);
                var s = Encoding.UTF8.GetString(d, o, n);
                o += n;
                return s;
            }

            public T[] Raw<T>() where T : unmanaged
            {
                int n = Int();
                if (n == -1) return null;
                long bytes = (long)n * Size<T>.Bytes;
                Need(bytes);
                var a = new T[n];
                new ReadOnlySpan<byte>(d, o, (int)bytes).CopyTo(MemoryMarshal.AsBytes(a.AsSpan()));
                o += (int)bytes;
                return a;
            }

            public void End() { if (o != end) throw new FormatException($"ground bake has {end - o} stray bytes"); }
        }
    }
}
