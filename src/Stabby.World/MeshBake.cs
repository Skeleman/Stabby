using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Stabby.World
{
    public static class BakeFile
    {
        public const int Head = 16;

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
    }

    public sealed class MeshBake
    {
        public const int Format = 2, Lods = 3;
        public const string FileName = "objects.stabbymeshes";
        static readonly byte[] Magic = { (byte)'S', (byte)'T', (byte)'B', (byte)'M' };

        readonly byte[] data;
        readonly Dictionary<ulong, int> parts;
        public readonly ulong Code;

        MeshBake(ulong code, byte[] data, Dictionary<ulong, int> parts) { Code = code; this.data = data; this.parts = parts; }

        public int Count => parts.Count;

        public bool Has(ObjectPart p, ulong key) => parts.ContainsKey(PartKey(p, key));

        public bool TryGet(ObjectPart p, ulong key, out ObjectMesh[] lods)
        {
            lods = null;
            if (!parts.TryGetValue(PartKey(p, key), out int o)) return false;
            lods = new ObjectMesh[Lods];
            for (int l = 0; l < Lods; l++)
                lods[l] = new ObjectMesh
                {
                    Positions = Positions(data, ref o), Normals = Normals(data, ref o), Indices = Indices(data, ref o),
                    Uvs = Floats(data, ref o), Winds = Floats(data, ref o), Tones = Floats(data, ref o), Pivots = Floats(data, ref o),
                };
            return true;
        }

        public static ulong PartKey(ObjectPart p, ulong key)
        {
            ulong h = key;
            foreach (int v in new[] { p.Shape, BitConverter.SingleToInt32Bits(p.ScaleX), BitConverter.SingleToInt32Bits(p.ScaleY), BitConverter.SingleToInt32Bits(p.ScaleZ), p.Ends, p.Trim, p.Form })
                h = Rng.Mix(h ^ (uint)v);
            return h;
        }

        public static ulong CodeKey(IEnumerable<(string name, byte[] data)> sources) => BakeFile.CodeKey($"meshes {Format} lods {Lods}", sources);

        public static List<(ObjectPart part, ulong key)> Parts(ObjectLibrary lib)
        {
            var list = new List<(ObjectPart, ulong)>();
            foreach (var def in lib.Objects)
                for (int p = 0; p < def.Parts.Count; p++)
                    for (int v = 0; v < def.Variants; v++)
                        list.Add((def.Parts[p], ObjectMeshes.Key(def.Id, p, v)));
            return list;
        }

        public static byte[] Build(ObjectLibrary lib, ulong code)
        {
            var parts = Parts(lib);
            var built = new ObjectMesh[parts.Count][];
            for (int k = 0; k < built.Length; k++) built[k] = new ObjectMesh[Lods];
            Parallel.For(0, parts.Count * Lods, j => built[j / Lods][j % Lods] = ObjectMeshes.Build(parts[j / Lods].part, parts[j / Lods].key, j % Lods));
            return Write(code, parts.Select((p, k) => (PartKey(p.part, p.key), built[k])).ToList());
        }

        public static byte[] Write(ulong code, IReadOnlyList<(ulong key, ObjectMesh[] lods)> parts)
        {
            var m = new MemoryStream();
            var w = new BinaryWriter(m);
            BakeFile.WriteHead(w, Magic, Format, code);
            w.Write(Lods);
            var seen = new HashSet<ulong>();
            var keep = parts.Where(p => p.lods != null && p.lods.Length == Lods && seen.Add(p.key)).ToList();
            w.Write(keep.Count);
            foreach (var (key, lods) in keep)
            {
                w.Write(key);
                foreach (var mesh in lods)
                {
                    Positions(w, mesh.Positions); Normals(w, mesh.Normals); Indices(w, mesh.Indices, mesh.Positions == null ? 0 : mesh.Positions.Length / 3);
                    Floats(w, mesh.Uvs); Floats(w, mesh.Winds); Floats(w, mesh.Tones); Floats(w, mesh.Pivots);
                }
            }
            w.Flush();
            return m.ToArray();
        }

        static void Positions(BinaryWriter w, float[] a)
        {
            if (a == null) { w.Write(-1); return; }
            w.Write(a.Length);
            var lo = new float[3];
            var span = new float[3];
            for (int c = 0; c < 3; c++)
            {
                float l = float.MaxValue, h = float.MinValue;
                for (int i = c; i < a.Length; i += 3) { l = Math.Min(l, a[i]); h = Math.Max(h, a[i]); }
                lo[c] = a.Length > 0 ? l : 0;
                span[c] = a.Length > 0 ? h - l : 0;
                w.Write(lo[c]);
                w.Write(span[c]);
            }
            var q = new ushort[a.Length];
            for (int i = 0; i < a.Length; i++)
            {
                float sp = span[i % 3];
                q[i] = sp > 0 ? (ushort)Math.Max(0, Math.Min(65535, Math.Round((a[i] - lo[i % 3]) / sp * 65535))) : (ushort)0;
            }
            Raw(w, q, q.Length * 2);
        }

        static void Normals(BinaryWriter w, float[] a)
        {
            if (a == null) { w.Write(-1); return; }
            w.Write(a.Length);
            var q = new short[a.Length / 3 * 2];
            for (int v = 0; v < a.Length / 3; v++)
            {
                float x = a[3 * v], y = a[3 * v + 1], z = a[3 * v + 2], sum = Math.Abs(x) + Math.Abs(y) + Math.Abs(z);
                if (sum > 0) { x /= sum; y /= sum; z /= sum; }
                if (z < 0) { float ox = x; x = (1 - Math.Abs(y)) * (ox >= 0 ? 1 : -1); y = (1 - Math.Abs(ox)) * (y >= 0 ? 1 : -1); }
                q[2 * v] = (short)Math.Round(Math.Max(-1, Math.Min(1, x)) * 32767);
                q[2 * v + 1] = (short)Math.Round(Math.Max(-1, Math.Min(1, y)) * 32767);
            }
            Raw(w, q, q.Length * 2);
        }

        static void Indices(BinaryWriter w, int[] a, int vertices)
        {
            if (a == null) { w.Write(-1); return; }
            w.Write(a.Length);
            bool narrow = vertices <= 65536;
            w.Write(narrow);
            if (!narrow) { Raw(w, a, a.Length * 4); return; }
            var q = new ushort[a.Length];
            for (int i = 0; i < a.Length; i++) q[i] = (ushort)a[i];
            Raw(w, q, q.Length * 2);
        }

        static void Raw(BinaryWriter w, Array a, int bytes)
        {
            var b = new byte[bytes];
            Buffer.BlockCopy(a, 0, b, 0, bytes);
            w.Write(b);
        }

        static void Floats(BinaryWriter w, float[] a)
        {
            if (a == null) { w.Write(-1); return; }
            w.Write(a.Length);
            var b = new byte[a.Length * 4];
            Buffer.BlockCopy(a, 0, b, 0, b.Length);
            w.Write(b);
        }

        public static MeshBake Read(byte[] data, ulong? code)
        {
            if (data.Length < 24 || !(BakeFile.Code(data, Magic, Format, code) is ulong stored)) return null;
            int o = BakeFile.Head;
            if (Int(data, ref o) != Lods) return null;
            int count = Int(data, ref o);
            if (count < 0) return null;
            var parts = new Dictionary<ulong, int>(count);
            for (int k = 0; k < count; k++)
            {
                Need(data, o, 8);
                ulong key = BitConverter.ToUInt64(data, o);
                o += 8;
                parts[key] = o;
                for (int l = 0; l < Lods; l++)
                {
                    Skip(data, ref o, 24, 2, 0);
                    Skip(data, ref o, 0, 0, 4);
                    int n = Int(data, ref o);
                    if (n >= 0) { Need(data, o, 1); bool narrow = data[o++] != 0; o += Bytes(data, o, n * (narrow ? 2L : 4L)); }
                    for (int f = 0; f < 4; f++) Skip(data, ref o, 0, 4, 0);
                }
            }
            return new MeshBake(stored, data, parts);
        }

        static void Skip(byte[] data, ref int o, int head, int each, int perVertex)
        {
            int n = Int(data, ref o);
            if (n < 0) return;
            o += Bytes(data, o, head + (long)n * each + (long)(n / 3) * perVertex);
        }

        static int Bytes(byte[] data, int o, long bytes)
        {
            Need(data, o, bytes);
            return (int)bytes;
        }

        static int Int(byte[] data, ref int o)
        {
            if (o + 4 > data.Length) throw new FormatException("mesh bake truncated");
            int v = BitConverter.ToInt32(data, o);
            o += 4;
            return v;
        }

        static float[] Floats(byte[] data, ref int o)
        {
            int n = Int(data, ref o);
            if (n < 0) return null;
            if (o + n * 4L > data.Length) throw new FormatException("mesh bake truncated");
            var a = new float[n];
            Buffer.BlockCopy(data, o, a, 0, n * 4);
            o += n * 4;
            return a;
        }

        static float Float(byte[] data, ref int o)
        {
            if (o + 4 > data.Length) throw new FormatException("mesh bake truncated");
            float v = BitConverter.ToSingle(data, o);
            o += 4;
            return v;
        }

        static void Need(byte[] data, int o, long bytes)
        {
            if (o + bytes > data.Length) throw new FormatException("mesh bake truncated");
        }

        static float[] Positions(byte[] data, ref int o)
        {
            int n = Int(data, ref o);
            if (n < 0) return null;
            var lo = new float[3];
            var step = new float[3];
            for (int c = 0; c < 3; c++) { lo[c] = Float(data, ref o); step[c] = Float(data, ref o) / 65535f; }
            Need(data, o, n * 2L);
            var a = new float[n];
            for (int i = 0; i < n; i++) a[i] = lo[i % 3] + BitConverter.ToUInt16(data, o + 2 * i) * step[i % 3];
            o += n * 2;
            return a;
        }

        static float[] Normals(byte[] data, ref int o)
        {
            int n = Int(data, ref o);
            if (n < 0) return null;
            int count = n / 3;
            Need(data, o, count * 4L);
            var a = new float[n];
            for (int v = 0; v < count; v++)
            {
                float x = BitConverter.ToInt16(data, o + 4 * v) / 32767f, y = BitConverter.ToInt16(data, o + 4 * v + 2) / 32767f, z = 1 - Math.Abs(x) - Math.Abs(y);
                float t = Math.Max(-z, 0);
                x += x >= 0 ? -t : t;
                y += y >= 0 ? -t : t;
                float len = (float)Math.Sqrt(x * x + y * y + z * z);
                a[3 * v] = x / len; a[3 * v + 1] = y / len; a[3 * v + 2] = z / len;
            }
            o += count * 4;
            return a;
        }

        static int[] Indices(byte[] data, ref int o)
        {
            int n = Int(data, ref o);
            if (n < 0) return null;
            Need(data, o, 1);
            bool narrow = data[o++] != 0;
            Need(data, o, n * (narrow ? 2L : 4L));
            var a = new int[n];
            if (narrow) for (int i = 0; i < n; i++) a[i] = BitConverter.ToUInt16(data, o + 2 * i);
            else Buffer.BlockCopy(data, o, a, 0, n * 4);
            o += n * (narrow ? 2 : 4);
            return a;
        }
    }
}
