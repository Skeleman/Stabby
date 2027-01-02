using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Stabby.World
{
    public static class BakeFile
    {
        public const int Head = 16;
        const int Block = 1 << 16;

        public static ulong CodeKey(string tag, IEnumerable<(string name, byte[] data)> sources)
        {
            var all = new List<byte[]> { Encoding.ASCII.GetBytes(tag) };
            foreach (var (name, data) in sources.OrderBy(f => f.name, StringComparer.Ordinal)) { all.Add(Encoding.UTF8.GetBytes(name)); all.Add(data); }
            return WorldFile.ContentHash(all.ToArray());
        }

        public static void WriteHead(BinaryWriter w, byte[] magic, int format, ulong code)
        {
            w.Write(magic);
            w.Write(format);
            w.Write(code);
        }

        public static ulong? Code(byte[] data, byte[] magic, int format, ulong? code)
        {
            if (data.Length < Head || !data.AsSpan(0, 4).SequenceEqual(magic) || BitConverter.ToInt32(data, 4) != format) return null;
            ulong stored = BitConverter.ToUInt64(data, 8);
            return code.HasValue && code.Value != stored ? (ulong?)null : stored;
        }

        public static bool Fill(Stream s, Span<byte> left)
        {
            while (left.Length > 0)
            {
                int n = s.Read(left.Slice(0, Math.Min(left.Length, Block)));
                if (n == 0) return false;
                left = left.Slice(n);
            }
            return true;
        }

        public static void Put(Stream s, ReadOnlySpan<byte> left)
        {
            for (; left.Length > 0; left = left.Slice(Math.Min(left.Length, Block))) s.Write(left.Slice(0, Math.Min(left.Length, Block)));
        }

        public static void Copy(Stream from, Stream to, long left)
        {
            var block = new byte[Block];
            for (; left > 0; left -= block.Length)
            {
                var part = block.AsSpan(0, (int)Math.Min(left, block.Length));
                if (!Fill(from, part)) throw new EndOfStreamException();
                to.Write(part);
            }
        }
    }

    public struct PackedLod
    {
        public int Vertices, Indices, Uvs;
        public long At;

        public int Floats => MeshBake.Floats(Uvs);
        public bool Wide => Vertices > 65535;
        public long VertexBytes => 4L * Vertices * Floats;
        public long IndexBytes => (Wide ? 4L : 2L) * Indices;
        public long Bytes => VertexBytes + IndexBytes;
    }

    public sealed class PackedPart
    {
        internal const int RowBytes = 36 + 12 * MeshBake.Lods;
        public readonly ulong Key;
        public readonly PackedLod[] Lods = new PackedLod[MeshBake.Lods];
        public float X, Y, Z, HalfX, HalfY, HalfZ, Reach;
        internal readonly byte[][] Bytes;
        internal PartShape Shape;

        internal PackedPart(ulong key) { Key = key; Bytes = new byte[MeshBake.Lods][]; }

        internal PackedPart(BinaryReader r, ref long at)
        {
            Key = r.ReadUInt64();
            X = r.ReadSingle(); Y = r.ReadSingle(); Z = r.ReadSingle();
            HalfX = r.ReadSingle(); HalfY = r.ReadSingle(); HalfZ = r.ReadSingle(); Reach = r.ReadSingle();
            for (int l = 0; l < Lods.Length; l++)
            {
                Lods[l] = new PackedLod { Vertices = r.ReadInt32(), Indices = r.ReadInt32(), Uvs = r.ReadInt32(), At = at };
                at += Lods[l].Bytes;
            }
        }

        public bool Built => Bytes != null;

        internal void Row(BinaryWriter w)
        {
            w.Write(Key);
            foreach (float f in new[] { X, Y, Z, HalfX, HalfY, HalfZ, Reach }) w.Write(f);
            foreach (var l in Lods) { w.Write(l.Vertices); w.Write(l.Indices); w.Write(l.Uvs); }
        }

        internal void Pack(int lod, ObjectMesh m)
        {
            var row = new PackedLod { Vertices = m.VertexCount, Indices = m.Indices.Length, Uvs = m.Uvs != null ? 2 : m.Tones != null ? 1 : 0 };
            var bytes = new byte[row.Bytes];
            bool flip = m.Uvs == null && m.Tones == null && Inward(m);
            Vertices(m, flip, row.Floats, bytes.AsSpan(0, (int)row.VertexBytes));
            Indices(m.Indices, flip, row.Wide, bytes.AsSpan((int)row.VertexBytes));
            Lods[lod] = row;
            Bytes[lod] = bytes;
            if (lod == 0) Box(m.Positions);
        }

        static void Vertices(ObjectMesh m, bool flip, int floats, Span<byte> to)
        {
            var dst = MemoryMarshal.Cast<byte, float>(to);
            var halves = MemoryMarshal.Cast<byte, ushort>(to);
            float[] p = m.Positions, q = m.Normals, side = m.Uvs ?? m.Tones;
            for (int v = 0, o = 0; o < dst.Length; v++, o += floats)
            {
                for (int c = 0; c < 3; c++) { dst[o + c] = p[3 * v + c]; dst[o + 3 + c] = flip ? -q[3 * v + c] : q[3 * v + c]; }
                if (side != null) for (int c = 0; c < 4; c++) dst[o + 6 + c] = side[4 * v + c];
                if (m.Uvs != null) for (int c = 0; c < 4; c++) { dst[o + 10 + c] = m.Winds[4 * v + c]; halves[2 * (o + 14) + c] = NoiseTextures.ToHalf(m.Pivots[4 * v + c]); }
            }
        }

        static void Indices(int[] from, bool flip, bool wide, Span<byte> to)
        {
            var ints = MemoryMarshal.Cast<byte, int>(to);
            var shorts = MemoryMarshal.Cast<byte, ushort>(to);
            for (int i = 0; i < from.Length; i++)
            {
                int index = from[flip && i % 3 > 0 ? i + 3 - 2 * (i % 3) : i];
                if (wide) ints[i] = index;
                else shorts[i] = (ushort)index;
            }
        }

        static bool Inward(ObjectMesh m)
        {
            float[] p = m.Positions, q = m.Normals;
            double x = 0, y = 0, z = 0, outward = 0, n = Math.Max(1, m.VertexCount);
            for (int i = 0; i < p.Length; i += 3) { x += p[i] / n; y += p[i + 1] / n; z += p[i + 2] / n; }
            for (int i = 0; i < p.Length; i += 3) outward += q[i] * (p[i] - x) + q[i + 1] * (p[i + 1] - y) + q[i + 2] * (p[i + 2] - z);
            return outward < 0;
        }

        void Box(float[] p)
        {
            double lx = double.MaxValue, ly = lx, lz = lx, hx = -lx, hy = -lx, hz = -lx, far = 0;
            for (int i = 0; i < p.Length; i += 3)
            {
                lx = Math.Min(lx, p[i]); ly = Math.Min(ly, p[i + 1]); lz = Math.Min(lz, p[i + 2]);
                hx = Math.Max(hx, p[i]); hy = Math.Max(hy, p[i + 1]); hz = Math.Max(hz, p[i + 2]);
            }
            double x = 0.5 * (lx + hx), y = 0.5 * (ly + hy), z = 0.5 * (lz + hz);
            for (int i = 0; i < p.Length; i += 3) far = Math.Max(far, (p[i] - x) * (p[i] - x) + (p[i + 1] - y) * (p[i + 1] - y) + (p[i + 2] - z) * (p[i + 2] - z));
            X = (float)x; Y = (float)y; Z = (float)z;
            HalfX = (float)(hx - x); HalfY = (float)(hy - y); HalfZ = (float)(hz - z);
            Reach = (float)Math.Sqrt(far);
        }
    }

    public sealed class MeshBake : IDisposable
    {
        public const int Format = 11, Lods = 3;
        public const string FileName = "objects.stabbymeshes";
        const int Head = BakeFile.Head + 12;
        static readonly byte[] Magic = { (byte)'S', (byte)'T', (byte)'B', (byte)'M' };

        readonly Stream data;
        readonly Dictionary<ulong, PackedPart> parts;
        readonly int shapeBytes;
        public readonly ulong Code;

        MeshBake(ulong code, Stream data, Dictionary<ulong, PackedPart> parts, int shapeBytes) { Code = code; this.data = data; this.parts = parts; this.shapeBytes = shapeBytes; }

        public void Dispose() => data.Dispose();

        public static int Floats(int uvs) => uvs == 2 ? 16 : 6 + 4 * uvs;

        public static ulong PartKey(ObjectPart p, ulong key)
        {
            ulong h = key;
            foreach (int v in new[] { p.Shape, BitConverter.SingleToInt32Bits(p.ScaleX), BitConverter.SingleToInt32Bits(p.ScaleY), BitConverter.SingleToInt32Bits(p.ScaleZ), p.Ends, p.Trim })
                h = Rng.Mix(h ^ (uint)v);
            if (p.Form != null) h = Rng.Mix(h ^ p.Form.Print());
            if (p.LeafShares != null) foreach (float v in p.LeafShares) h = Rng.Mix(h ^ (uint)BitConverter.SingleToInt32Bits(v));
            if (p.StepPixels > 0) h = Rng.Mix(h ^ (uint)BitConverter.SingleToInt32Bits(p.StepPixels));
            return p.Lining == 0 ? h : Rng.Mix(h ^ (uint)p.Lining);
        }

        public static ulong CodeKey(IEnumerable<(string name, byte[] data)> sources) => BakeFile.CodeKey($"meshes {Format} lods {Lods}", sources);

        public static List<(ObjectPart part, ulong key)> Parts(ObjectLibrary lib)
        {
            var list = new List<(ObjectPart, ulong)>();
            foreach (var def in lib.Objects)
            {
                for (int p = 0; p < def.Meshes; p++)
                    for (int v = 0; v < def.Variants; v++)
                        list.Add(p == def.Parts.Count ? (def.Parts[0].Lined(Structures.LiningRoom), ObjectMeshes.Key(def.Id, 0, v)) : (p == 0 && def.Lined ? def.Parts[p].Lined(Structures.LiningShell) : def.Parts[p], ObjectMeshes.Key(def.Id, p, v)));
            }
            return list;
        }

        public static PackedPart[] Build(IReadOnlyList<(ObjectPart part, ulong key)> parts, int most)
        {
            var built = parts.Select(p => new PackedPart(PartKey(p.part, p.key))).ToArray();
            Workers.For(0, parts.Count * Lods, most, j =>
            {
                var (part, key) = parts[j / Lods];
                built[j / Lods].Pack(j % Lods, ObjectMeshes.Build(part, key, j % Lods));
                if (j % Lods == 0) built[j / Lods].Shape = new PartShape(part.Shape, key);
            });
            return built;
        }

        public static PackedPart[] Held(MeshBake bake, IReadOnlyList<(ObjectPart part, ulong key)> parts, int most)
        {
            var held = parts.Select(p => bake?.Find(PartKey(p.part, p.key))).ToArray();
            var missing = Enumerable.Range(0, held.Length).Where(k => held[k] == null).ToList();
            if (missing.Count == 0) return held;
            Fallbacks.Add(Fallbacks.MeshRebuilt, missing.Count);
            var built = Build(missing.Select(k => parts[k]).ToList(), most);
            for (int i = 0; i < built.Length; i++) held[missing[i]] = built[i];
            return held;
        }

        PackedPart Find(ulong key) => parts.TryGetValue(key, out var p) ? p : null;

        public static PartShapes Shapes(MeshBake bake, ObjectLibrary lib)
        {
            var stored = bake?.Stored();
            return PartShapes.Of(lib, (part, key) =>
            {
                if (stored != null && (stored.TryGetValue(PartKey(part, key), out var shape) || stored.TryGetValue(PartKey(part.Lined(Structures.LiningShell), key), out shape))) return shape;
                Fallbacks.Add(Fallbacks.ShapeRebuilt);
                return new PartShape(part.Shape, key);
            });
        }

        Dictionary<ulong, PartShape> Stored()
        {
            var shapes = new Dictionary<ulong, PartShape>();
            var block = new byte[shapeBytes];
            try
            {
                data.Position = Head + (long)parts.Count * PackedPart.RowBytes;
                if (!BakeFile.Fill(data, block)) return shapes;
                for (var i = new GroundBake.In(block); i.Left > 0;) shapes[i.Long()] = new PartShape(i);
            }
            catch (Exception e) when (e is IOException || e is FormatException) { }
            return shapes;
        }

        public static bool Read(MeshBake bake, PackedPart p, int lod, Span<byte> vertices, Span<byte> indices)
        {
            if (p.Built)
            {
                p.Bytes[lod].AsSpan(0, vertices.Length).CopyTo(vertices);
                p.Bytes[lod].AsSpan(vertices.Length).CopyTo(indices);
                return true;
            }
            try
            {
                bake.data.Position = p.Lods[lod].At;
                return BakeFile.Fill(bake.data, vertices) && BakeFile.Fill(bake.data, indices);
            }
            catch (IOException) { return false; }
        }

        public static void Write(Stream s, ulong code, IEnumerable<PackedPart> parts, MeshBake old)
        {
            var stored = old?.Stored();
            var block = new MemoryStream();
            var shapes = new GroundBake.Out(block);
            var keep = new List<PackedPart>();
            foreach (var wanted in parts)
            {
                var p = wanted.Built ? wanted : old?.Find(wanted.Key);
                var shape = p?.Shape;
                if (p == null || (shape == null && !stored.TryGetValue(p.Key, out shape))) continue;
                keep.Add(p);
                shapes.Long(p.Key);
                shape.Write(shapes);
            }
            using (var w = new BinaryWriter(s, Encoding.UTF8, true))
            {
                BakeFile.WriteHead(w, Magic, Format, code);
                w.Write(Lods);
                w.Write(keep.Count);
                w.Write((int)block.Length);
                foreach (var p in keep) p.Row(w);
                w.Flush();
                block.WriteTo(s);
            }
            foreach (var p in keep)
                for (int l = 0; l < Lods; l++)
                {
                    if (p.Built) { BakeFile.Put(s, p.Bytes[l]); continue; }
                    old.data.Position = p.Lods[l].At;
                    BakeFile.Copy(old.data, s, p.Lods[l].Bytes);
                }
        }

        public static MeshBake Open(Stream s, ulong? code)
        {
            MeshBake bake = null;
            try { return bake = Table(s, code); }
            catch (IOException) { return null; }
            finally { if (bake == null) s.Dispose(); }
        }

        static MeshBake Table(Stream s, ulong? code)
        {
            using var r = new BinaryReader(s, Encoding.UTF8, true);
            if (!(BakeFile.Code(r.ReadBytes(BakeFile.Head), Magic, Format, code) is ulong stored) || r.ReadInt32() != Lods) return null;
            int count = r.ReadInt32(), shapeBytes = r.ReadInt32();
            long at = Head + (long)count * PackedPart.RowBytes + shapeBytes;
            var parts = new Dictionary<ulong, PackedPart>();
            for (int k = 0; k < count; k++) { var p = new PackedPart(r, ref at); parts[p.Key] = p; }
            return at == s.Length ? new MeshBake(stored, s, parts, shapeBytes) : null;
        }
    }
}
