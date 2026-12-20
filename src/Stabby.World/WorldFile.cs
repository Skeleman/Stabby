using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace Stabby.World
{
    public sealed class WorldBake
    {
        public const int NotRaised = -2;
        public int Mound = NotRaised;
        public ulong[] Sums;
        public byte[] Packed;
        public int[] At, Len;
        public GroundBake Ground;
        public bool Raised => Mound != NotRaised;
    }

    public static class WorldFile
    {
        public const int Version = 21, HeaderBytes = 48, MaxSize = 8192, MaxBiomes = 1024, MaxIdBytes = 256, MaxVolcanoes = 64, VolcanoInts = 17, MaxMesas = 256, MesaInts = 14, MaxMesaLobes = 64, MoraineInts = 12, MaxMoraineFloats = 64, RockBodyInts = 17;
        static readonly byte[] Magic = { (byte)'S', (byte)'T', (byte)'B', (byte)'W' };

        static void Layers(List<byte> head, List<EruptionLayers> all)
        {
            Int(head, all?.Count ?? 0);
            if (all == null) return;
            foreach (var e in all)
            {
                int cells = e.W * e.H, tops = e.Tops.Length;
                var raw = new byte[cells + 3 * tops];
                for (int j = 0; j < cells; j++)
                {
                    raw[j] = (byte)(e.Start[j + 1] - e.Start[j]);
                    int before = 0;
                    for (int k = e.Start[j]; k < e.Start[j + 1]; k++)
                    {
                        int step = e.Tops[k] - before;
                        raw[cells + k] = e.Kinds[k]; raw[cells + tops + k] = (byte)step; raw[cells + 2 * tops + k] = (byte)(step >> 8);
                        before = e.Tops[k];
                    }
                }
                var zip = ChunkZip.Deflate(raw);
                Int(head, e.X0); Int(head, e.Y0); Int(head, e.W); Int(head, e.H); Int(head, e.Fresh ? 1 : 0); Int(head, tops); Int(head, zip.Length);
                head.AddRange(zip);
            }
        }

        static List<EruptionLayers> Layers(byte[] data, ref int o, int n)
        {
            if (o + 4 > data.Length) throw new FormatException("world file ends before its eruption layers");
            int count = Next(data, ref o);
            if (count < 0 || count > MaxVolcanoes) throw new FormatException($"world file eruption count {count} is bad");
            var all = new List<EruptionLayers>(count);
            for (int q = 0; q < count; q++)
            {
                if (o + 28 > data.Length) throw new FormatException("world file ends inside its eruption layers");
                var e = new EruptionLayers { X0 = Next(data, ref o), Y0 = Next(data, ref o), W = Next(data, ref o), H = Next(data, ref o), Fresh = Next(data, ref o) != 0 };
                int tops = Next(data, ref o), zip = Next(data, ref o);
                if (e.X0 < 0 || e.Y0 < 0 || e.W < 1 || e.H < 1 || e.W > n - e.X0 || e.H > n - e.Y0 || tops < 0 || tops > (long)e.W * e.H * EruptionLayers.MaxLayers || zip < 0 || zip > data.Length - o) throw new FormatException($"world file eruption window {q} is bad");
                int cells = e.W * e.H, at = 0;
                var packed = new byte[zip];
                Buffer.BlockCopy(data, o, packed, 0, zip);
                o += zip;
                var raw = ChunkZip.Inflate(packed, cells + 3 * tops);
                e.Start = new int[cells + 1]; e.Tops = new short[tops]; e.Kinds = new byte[tops];
                for (int j = 0; j < cells; j++)
                {
                    e.Start[j] = at;
                    int end = at + raw[j], z = 0;
                    if (end > tops) throw new FormatException($"world file eruption window {q} has too many layers");
                    for (; at < end; at++)
                    {
                        z += (short)(raw[cells + tops + at] | raw[cells + 2 * tops + at] << 8);
                        e.Tops[at] = (short)z; e.Kinds[at] = raw[cells + at];
                    }
                }
                e.Start[cells] = at;
                if (at != tops) throw new FormatException($"world file eruption window {q} has {at} layers, header says {tops}");
                all.Add(e);
            }
            return all;
        }

        public static byte[] Write(GeneratedWorld w, ulong contentHash = 0) => Write(w, contentHash, WorldBake.NotRaised, null);

        public static byte[] Write(GeneratedWorld w, ulong contentHash, int mound, GroundBake ground)
        {
            var c = w.Config;
            int a = WorldChunks.Across(c.Size), count = a * a + 1;
            WorldChunks.FitHeights(w);
            var head = new List<byte>(Magic);
            Int(head, Version); Int(head, WorldConfig.GeneratorVersion); Int(head, WorldChunks.Version); Long(head, contentHash);
            Long(head, c.Seed); Int(head, c.Size); Int(head, BitConverter.SingleToInt32Bits(c.CellMeters));
            Int(head, w.BiomeIds == null ? -1 : w.BiomeIds.Length);
            if (w.BiomeIds != null)
                foreach (var id in w.BiomeIds) { var b = Encoding.UTF8.GetBytes(id); Int(head, b.Length); head.AddRange(b); }
            if (w.BiomeIds != null)
                foreach (var id in w.Zones) { var b = Encoding.UTF8.GetBytes(id); Int(head, b.Length); head.AddRange(b); }
            Int(head, mound);
            var cones = w.Sketch?.Volcanoes ?? w.Cones ?? new List<VolcanoSketch>();
            Int(head, cones.Count);
            foreach (var v in cones)
                foreach (float f in new[] { v.X, v.Z, v.Ro, v.R, v.Rc, v.Rf, v.A, v.H, v.Base, v.RimLow, v.Lx, v.Lz, v.Drop, v.Fill })
                    Int(head, BitConverter.SingleToInt32Bits(f));
            foreach (var v in cones) { Int(head, (int)v.Seed); Int(head, v.Breached ? 1 : 0); Int(head, v.Active ? 1 : 0); }
            var mesas = w.Sketch?.Mesas ?? w.MesaShapes ?? new List<MesaSketch>();
            Int(head, mesas.Count);
            foreach (var t in mesas)
            {
                foreach (float f in new[] { t.X, t.Z, t.Half, t.Top, t.Cap, t.Base, t.Hi, t.Spread, t.Tx, t.Tz, t.Flat })
                    Int(head, BitConverter.SingleToInt32Bits(f));
                Int(head, (int)t.Seed); Int(head, t.Butte ? 1 : 0); Int(head, t.L.Length);
                foreach (float f in t.L) Int(head, BitConverter.SingleToInt32Bits(f));
            }
            var moraines = w.Sketch?.Moraines ?? w.MoraineShapes ?? new List<MoraineSketch>();
            Int(head, moraines.Count);
            foreach (var moraine in moraines)
            {
                foreach (float f in new[] { moraine.X, moraine.Z, moraine.Fx, moraine.Fz, moraine.R, moraine.L, moraine.H, moraine.W, moraine.Recess })
                    Int(head, BitConverter.SingleToInt32Bits(f));
                Int(head, (int)moraine.Seed);
                foreach (var list in new[] { moraine.Kettles, moraine.Breaches })
                {
                    Int(head, list.Count);
                    foreach (float f in list) Int(head, BitConverter.SingleToInt32Bits(f));
                }
            }
            var rocks = w.RockBodies ?? new List<RockBody>();
            Int(head, rocks.Count);
            foreach (var b in rocks)
            {
                Int(head, b.Kind); Int(head, (int)b.Rock);
                foreach (float f in new[] { b.X, b.Y, b.X2, b.Y2, b.R, b.Lo, b.Hi, b.Hard, b.Ragged, b.Inner, b.Z0, b.Dip, b.Span, b.Flare })
                    Int(head, BitConverter.SingleToInt32Bits(f));
                Int(head, (int)b.Seed);
            }
            int cuts = w.UndercutCells?.Length ?? 0;
            Int(head, cuts);
            for (int k = 0; k < cuts; k++) { Int(head, w.UndercutCells[k]); Int(head, BitConverter.SingleToInt32Bits(w.UndercutM[k])); }
            int falls = w.Falls?.Length ?? 0;
            Int(head, falls);
            for (int k = 0; k < falls; k++) { Int(head, w.Falls[k].Cell); Int(head, BitConverter.SingleToInt32Bits(w.Falls[k].VolumeM3)); Int(head, BitConverter.SingleToInt32Bits(w.Falls[k].BoulderM3)); Int(head, BitConverter.SingleToInt32Bits(w.Falls[k].SourceY)); Int(head, w.Falls[k].Rock | w.Falls[k].Direction << 8 | w.Falls[k].Age << 16); }
            int stands = w.Stands?.Length ?? 0;
            Int(head, stands);
            for (int k = 0; k < stands; k++) { Int(head, w.Stands[k].Cell); foreach (float f in new[] { w.Stands[k].Top, w.Stands[k].Firm, w.Stands[k].Ox, w.Stands[k].Oz }) Int(head, BitConverter.SingleToInt32Bits(f)); }
            Layers(head, w.Erupted);
            var sums = new ulong[count];
            var packed = new byte[count][];
            var pool = new ConcurrentBag<byte[]>();
            packed[a * a] = WorldChunks.PackWater(w, out sums[a * a]);
            Parallel.For(0, a * a, () => pool.TryTake(out var u) ? u : new byte[WorldChunks.MaxBytes], (k, _, u) =>
            {
                int len = WorldChunks.Pack(w, k % a, k / a, u, 0);
                sums[k] = WorldChunks.Checksum(u, len);
                packed[k] = ChunkZip.Deflate(u, len);
                return u;
            }, pool.Add);
            var g = ground?.Write();
            var m = new MemoryStream();
            m.Write(head.ToArray(), 0, head.Count);
            var cell = new byte[12];
            for (int k = 0; k < count; k++)
            {
                BitConverter.TryWriteBytes(cell.AsSpan(0, 8), sums[k]);
                BitConverter.TryWriteBytes(cell.AsSpan(8, 4), packed[k].Length);
                m.Write(cell, 0, 12);
            }
            foreach (var p in packed) m.Write(p, 0, p.Length);
            BitConverter.TryWriteBytes(cell.AsSpan(0, 4), g == null ? 0 : g.Length);
            m.Write(cell, 0, 4);
            if (g != null) m.Write(g, 0, g.Length);
            return m.ToArray();
        }

        public static int GeneratorVersionOf(byte[] data) => data.Length >= 12 && HasMagic(data) ? GetInt(data, 8) : -1;

        public static int VersionOf(byte[] data) => data.Length >= 8 && HasMagic(data) ? GetInt(data, 4) : -1;

        public static string Rebake(byte[] data) =>
            data.Length >= 36 && HasMagic(data) ? $"stabby bake --seed {(uint)GetInt(data, 24) | (ulong)(uint)GetInt(data, 28) << 32} --size {GetInt(data, 32)}" : "stabby bake --seed N --size N";

        public static ulong ContentHashOf(byte[] data) =>
            data.Length >= 24 && HasMagic(data) && GetInt(data, 4) == Version ? (uint)GetInt(data, 16) | (ulong)(uint)GetInt(data, 20) << 32 : 0;

        public static ulong ContentHash(params byte[][] files)
        {
            ulong h = 14695981039346656037UL;
            foreach (var f in files)
            {
                long n = 0;
                foreach (var b in f)
                {
                    if (b == (byte)'\r') continue;
                    h = (h ^ b) * 1099511628211UL;
                    n++;
                }
                for (int i = 0; i < 8; i++) h = (h ^ (byte)(n >> (8 * i))) * 1099511628211UL;
            }
            return h;
        }

        public static GeneratedWorld Read(byte[] data, MaterialLibrary materials, LoadTimes times = null)
        {
            if (data.Length < HeaderBytes || !HasMagic(data)) throw new FormatException("not a Stabby world file");
            int o = 4;
            int version = Next(data, ref o), gen = Next(data, ref o), chunkVersion = Next(data, ref o);
            if (version != Version || gen != WorldConfig.GeneratorVersion || chunkVersion != WorldChunks.Version)
                throw new FormatException($"world file v{version} generator {gen} chunks v{chunkVersion}, expected v{Version} generator {WorldConfig.GeneratorVersion} chunks v{WorldChunks.Version}; rebake it with: {Rebake(data)}");
            o += 8;
            ulong seed = (uint)Next(data, ref o) | (ulong)(uint)Next(data, ref o) << 32;
            var c = new WorldConfig { Seed = seed, Size = Next(data, ref o), CellMeters = BitConverter.Int32BitsToSingle(Next(data, ref o)) };
            if (c.Size < 1 || c.Size > MaxSize) throw new FormatException($"world file size {c.Size} outside 1..{MaxSize}");
            if (!(c.CellMeters > 0) || float.IsInfinity(c.CellMeters)) throw new FormatException($"world file cell size {c.CellMeters} is not a positive number");
            int ids = Next(data, ref o);
            if (ids < -1 || ids > MaxBiomes) throw new FormatException($"world file biome count {ids} outside -1..{MaxBiomes}");
            string[] biomeIds = null, zoneIds = null;
            if (ids >= 0)
            {
                biomeIds = Ids(data, ref o, ids, "biome id");
                zoneIds = Ids(data, ref o, ids * Biomes.MaxVariants, "zone id");
            }
            int a = WorldChunks.Across(c.Size), count = a * a + 1;
            if (o + 4 + 12L * count > data.Length) throw new FormatException("world file ends inside its chunk table");
            int mound = Next(data, ref o);
            if (mound < WorldBake.NotRaised || mound >= c.Size * c.Size) throw new FormatException($"world file mound {mound} outside the map");
            int coneCount = Next(data, ref o);
            if (coneCount < 0 || coneCount > MaxVolcanoes || o + 4L * VolcanoInts * coneCount + 12L * count > data.Length) throw new FormatException($"world file volcano count {coneCount} is bad");
            var cones = new List<VolcanoSketch>();
            for (int k = 0; k < coneCount; k++)
            {
                var f = new float[VolcanoInts - 3];
                for (int j = 0; j < f.Length; j++) f[j] = BitConverter.Int32BitsToSingle(Next(data, ref o));
                cones.Add(new VolcanoSketch { X = f[0], Z = f[1], Ro = f[2], R = f[3], Rc = f[4], Rf = f[5], A = f[6], H = f[7], Base = f[8], RimLow = f[9], Lx = f[10], Lz = f[11], Drop = f[12], Fill = f[13] });
            }
            foreach (var v in cones) { v.Seed = (uint)Next(data, ref o); v.Breached = Next(data, ref o) != 0; v.Active = Next(data, ref o) != 0; }
            int mesaCount = Next(data, ref o);
            if (mesaCount < 0 || mesaCount > MaxMesas || o + 4L * MesaInts * mesaCount + 12L * count > data.Length) throw new FormatException($"world file mesa count {mesaCount} is bad");
            var mesas = new List<MesaSketch>();
            for (int k = 0; k < mesaCount; k++)
            {
                var f = new float[MesaInts - 3];
                for (int j = 0; j < f.Length; j++) f[j] = BitConverter.Int32BitsToSingle(Next(data, ref o));
                var m = new MesaSketch { X = f[0], Z = f[1], Half = f[2], Top = f[3], Cap = f[4], Base = f[5], Hi = f[6], Spread = f[7], Tx = f[8], Tz = f[9], Flat = f[10] };
                m.Seed = (uint)Next(data, ref o);
                m.Butte = Next(data, ref o) != 0;
                int lobes = Next(data, ref o);
                if (lobes < 0 || lobes > MaxMesaLobes || o + 4L * lobes + 12L * count > data.Length) throw new FormatException($"world file mesa {k} has bad lobe count {lobes}");
                m.L = new float[lobes];
                for (int j = 0; j < lobes; j++) m.L[j] = BitConverter.Int32BitsToSingle(Next(data, ref o));
                mesas.Add(m);
            }
            int moraineCount = Next(data, ref o);
            if (moraineCount < 0 || moraineCount > Glacial.MaxMoraines || o + 4L * MoraineInts * moraineCount + 12L * count > data.Length) throw new FormatException($"world file moraine count {moraineCount} is bad");
            var moraines = new List<MoraineSketch>();
            for (int k = 0; k < moraineCount; k++)
            {
                var f = new float[MoraineInts - 3];
                for (int j = 0; j < f.Length; j++) f[j] = BitConverter.Int32BitsToSingle(Next(data, ref o));
                var m = new MoraineSketch { X = f[0], Z = f[1], Fx = f[2], Fz = f[3], R = f[4], L = f[5], H = f[6], W = f[7], Recess = f[8], Seed = (uint)Next(data, ref o) };
                foreach (var list in new[] { m.Kettles, m.Breaches })
                {
                    int floats = Next(data, ref o);
                    if (floats < 0 || floats > MaxMoraineFloats || o + 4L * floats + 12L * count > data.Length) throw new FormatException($"world file moraine {k} has bad list length {floats}");
                    for (int j = 0; j < floats; j++) list.Add(BitConverter.Int32BitsToSingle(Next(data, ref o)));
                }
                moraines.Add(m);
            }
            int rockCount = Next(data, ref o);
            if (rockCount < 0 || rockCount > RockMass.MaxBodies || o + 4L * RockBodyInts * rockCount + 12L * count > data.Length) throw new FormatException($"world file rock body count {rockCount} is bad");
            var rocks = new List<RockBody>(rockCount);
            for (int k = 0; k < rockCount; k++)
            {
                var b = new RockBody { Kind = (byte)Next(data, ref o), Rock = (RockKind)Next(data, ref o) };
                var f = new float[RockBodyInts - 3];
                for (int j = 0; j < f.Length; j++) f[j] = BitConverter.Int32BitsToSingle(Next(data, ref o));
                b.X = f[0]; b.Y = f[1]; b.X2 = f[2]; b.Y2 = f[3]; b.R = f[4]; b.Lo = f[5]; b.Hi = f[6]; b.Hard = f[7]; b.Ragged = f[8]; b.Inner = f[9]; b.Z0 = f[10]; b.Dip = f[11]; b.Span = f[12]; b.Flare = f[13];
                b.Seed = (uint)Next(data, ref o);
                rocks.Add(b);
            }
            int cuts = Next(data, ref o);
            if (cuts < 0 || cuts > c.Size * c.Size || o + 8L * cuts + 12L * count > data.Length) throw new FormatException($"world file undercut count {cuts} is bad");
            var cutCells = new int[cuts];
            var cutM = new float[cuts];
            for (int k = 0; k < cuts; k++)
            {
                cutCells[k] = Next(data, ref o);
                cutM[k] = BitConverter.Int32BitsToSingle(Next(data, ref o));
                if (cutCells[k] < (k == 0 ? 0 : cutM[k - 1] < 0 && cutM[k] >= 0 ? cutCells[k - 1] : cutCells[k - 1] + 1) || cutCells[k] >= c.Size * c.Size) throw new FormatException($"world file undercut cell {cutCells[k]} is out of order or off the map");
            }
            int fallCount = Next(data, ref o);
            if (fallCount < 0 || fallCount > c.Size * c.Size || o + 20L * fallCount + 12L * count > data.Length) throw new FormatException($"world file fall count {fallCount} is bad");
            var falls = new Fall[fallCount];
            for (int k = 0; k < fallCount; k++)
            {
                falls[k].Cell = Next(data, ref o);
                falls[k].VolumeM3 = BitConverter.Int32BitsToSingle(Next(data, ref o));
                falls[k].BoulderM3 = BitConverter.Int32BitsToSingle(Next(data, ref o));
                falls[k].SourceY = BitConverter.Int32BitsToSingle(Next(data, ref o));
                int bits = Next(data, ref o);
                (falls[k].Rock, falls[k].Direction, falls[k].Age) = ((byte)bits, (byte)(bits >> 8), (ushort)(bits >> 16));
                if (falls[k].Cell <= (k > 0 ? falls[k - 1].Cell : -1) || falls[k].Cell >= c.Size * c.Size) throw new FormatException($"world file fall cell {falls[k].Cell} is out of order or off the map");
            }
            int standCount = Next(data, ref o);
            if (standCount < 0 || standCount > c.Size * c.Size || o + 20L * standCount + 12L * count > data.Length) throw new FormatException($"world file stand count {standCount} is bad");
            var stands = new Stand[standCount];
            for (int k = 0; k < standCount; k++)
            {
                stands[k].Cell = Next(data, ref o);
                stands[k].Top = BitConverter.Int32BitsToSingle(Next(data, ref o));
                stands[k].Firm = BitConverter.Int32BitsToSingle(Next(data, ref o));
                stands[k].Ox = BitConverter.Int32BitsToSingle(Next(data, ref o));
                stands[k].Oz = BitConverter.Int32BitsToSingle(Next(data, ref o));
                if (stands[k].Cell <= (k > 0 ? stands[k - 1].Cell : -1) || stands[k].Cell >= c.Size * c.Size) throw new FormatException($"world file stand cell {stands[k].Cell} is out of order or off the map");
            }
            var erupted = Layers(data, ref o, c.Size);
            if (o + 12L * count > data.Length) throw new FormatException("world file ends inside its eruption layers");
            var bake = new WorldBake { Mound = mound, Sums = new ulong[count], Packed = data, At = new int[count], Len = new int[count] };
            long at = o + 12L * count;
            for (int k = 0; k < count; k++)
            {
                bake.Sums[k] = BitConverter.ToUInt64(data, o);
                int len = BitConverter.ToInt32(data, o + 8);
                o += 12;
                if (len <= 0 || at + len > data.Length) throw new FormatException($"world file chunk {k} has bad length {len}");
                bake.At[k] = (int)at;
                bake.Len[k] = len;
                at += len;
            }
            if (at + 4 > data.Length) throw new FormatException("world file ends before its ground section");
            o = (int)at;
            int groundLen = Next(data, ref o);
            if (groundLen < 0 || (long)o + groundLen != data.Length) throw new FormatException($"world file is {data.Length} bytes, header implies {(long)o + groundLen}");
            times?.Mark("table");
            var w = Empty(c, biomeIds, materials);
            w.ZoneIds = zoneIds;
            w.Cones = cones;
            w.Erupted = erupted;
            w.MesaShapes = mesas;
            w.MoraineShapes = moraines;
            w.RockBodies = rocks;
            w.UndercutCells = cutCells;
            w.UndercutM = cutM;
            w.Falls = falls;
            w.Stands = stands;
            times?.Mark("empty");
            var pool = new ConcurrentBag<byte[]>();
            try
            {
                var water = Task.Run(() => WorldChunks.UnpackWater(w, data, bake.At[a * a], bake.Len[a * a]));
                Parallel.For(0, a * a, () => pool.TryTake(out var u) ? u : new byte[WorldChunks.MaxBytes], (k, _, u) =>
                {
                    int cx = k % a, cy = k / a, bytes = WorldChunks.Bytes(c, cx, cy);
                    ChunkZip.Inflate(data, bake.At[k], bake.Len[k], bytes, u);
                    if (WorldChunks.Checksum(u, bytes) != bake.Sums[k]) throw new InvalidDataException($"chunk {cx},{cy} fails its checksum");
                    WorldChunks.Unpack(w, cx, cy, u, 0);
                    return u;
                }, pool.Add);
                if (water.GetAwaiter().GetResult() != bake.Sums[a * a]) throw new InvalidDataException("the water block fails its checksum");
                WorldChunks.DeriveSea(w);
            }
            catch (InvalidDataException e) { throw new FormatException("world file water block is corrupt: " + e.Message, e); }
            catch (AggregateException e)
            {
                var inner = e.Flatten().InnerException;
                throw new FormatException("world file chunk is corrupt: " + inner.Message, inner);
            }
            times?.Mark("chunks");
            var groundTimes = times == null ? null : new LoadTimes();
            int groundAt = o;
            var ground = groundLen > 0 ? Task.Run(() => GroundBake.Read(data, groundAt, groundLen, groundTimes)) : null;
            if (ground != null) bake.Ground = ground.GetAwaiter().GetResult();
            times?.Add("ground", groundTimes);
            w.Bake = bake;
            return w;
        }

        public static GeneratedWorld Empty(WorldConfig c, string[] biomeIds, MaterialLibrary materials)
        {
            int cells = c.Size * c.Size;
            var hy = Hydrology.Dry(c.Size);
            var w = new GeneratedWorld
            {
                Config = c, Sea = new bool[cells], Height = new float[cells], Water = hy,
                Climate = ClimateNodes.Empty(c),
                Biome = biomeIds == null ? null : new NodeGrid<int>(c.ZoneLayout), BiomeIds = biomeIds, Materials = materials,
                Variant = biomeIds == null ? null : new NodeGrid<byte>(c.ZoneLayout), Rest = new byte[cells], Ground = biomeIds == null ? null : new byte[cells],
            };
            if (w.Ground != null) Array.Fill(w.Ground, SurfaceDetail.NoGround);
            return w;
        }

        static string[] Ids(byte[] data, ref int o, int count, string what)
        {
            var r = new string[count];
            for (int b = 0; b < count; b++)
            {
                if (o + 4 > data.Length) throw new FormatException($"world file ends inside {what} {b}");
                int len = Next(data, ref o);
                if (len < 0 || len > MaxIdBytes || o + len > data.Length) throw new FormatException($"world file {what} {b} has bad length {len}");
                r[b] = Encoding.UTF8.GetString(data, o, len);
                o += len;
            }
            return r;
        }

        static bool HasMagic(byte[] d) => d[0] == Magic[0] && d[1] == Magic[1] && d[2] == Magic[2] && d[3] == Magic[3];

        static void Int(List<byte> d, int v) { d.Add((byte)v); d.Add((byte)(v >> 8)); d.Add((byte)(v >> 16)); d.Add((byte)(v >> 24)); }

        static void Long(List<byte> d, ulong v) { Int(d, (int)(uint)v); Int(d, (int)(uint)(v >> 32)); }

        static int GetInt(byte[] d, int o) => d[o] | d[o + 1] << 8 | d[o + 2] << 16 | d[o + 3] << 24;

        static int Next(byte[] d, ref int o) { int v = GetInt(d, o); o += 4; return v; }
    }
}
