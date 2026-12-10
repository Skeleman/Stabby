using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Stabby.World
{
    public sealed class MeshBake
    {
        public const int Format = 1, Lods = 3;
        public const string FileName = "objects.stabbymeshes";
        static readonly byte[] Magic = { (byte)'S', (byte)'T', (byte)'B', (byte)'M' };

        readonly Dictionary<ulong, ObjectMesh[]> parts;
        public readonly ulong Code;

        MeshBake(ulong code, Dictionary<ulong, ObjectMesh[]> parts) { Code = code; this.parts = parts; }

        public int Count => parts.Count;

        public bool TryGet(ObjectPart p, ulong key, out ObjectMesh[] lods) => parts.TryGetValue(PartKey(p, key), out lods);

        public static ulong PartKey(ObjectPart p, ulong key)
        {
            ulong h = key;
            foreach (int v in new[] { p.Shape, BitConverter.SingleToInt32Bits(p.ScaleX), BitConverter.SingleToInt32Bits(p.ScaleY), BitConverter.SingleToInt32Bits(p.ScaleZ), p.Ends, p.Trim, p.Form })
                h = Rng.Mix(h ^ (uint)v);
            return h;
        }

        public static ulong CodeKey(IEnumerable<(string name, byte[] data)> sources)
        {
            var all = new List<byte[]> { Encoding.ASCII.GetBytes($"meshes {Format} lods {Lods}") };
            foreach (var (name, data) in sources.OrderBy(f => f.name, StringComparer.Ordinal)) { all.Add(Encoding.UTF8.GetBytes(name)); all.Add(data); }
            return WorldFile.ContentHash(all.ToArray());
        }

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
            w.Write(Magic);
            w.Write(Format);
            w.Write(code);
            w.Write(Lods);
            var seen = new HashSet<ulong>();
            var keep = parts.Where(p => p.lods != null && p.lods.Length == Lods && seen.Add(p.key)).ToList();
            w.Write(keep.Count);
            foreach (var (key, lods) in keep)
            {
                w.Write(key);
                foreach (var mesh in lods)
                {
                    Floats(w, mesh.Positions); Floats(w, mesh.Normals);
                    if (mesh.Indices == null) w.Write(-1);
                    else { w.Write(mesh.Indices.Length); var b = new byte[mesh.Indices.Length * 4]; Buffer.BlockCopy(mesh.Indices, 0, b, 0, b.Length); w.Write(b); }
                    Floats(w, mesh.Uvs); Floats(w, mesh.Winds); Floats(w, mesh.Tones); Floats(w, mesh.Pivots);
                }
            }
            w.Flush();
            return m.ToArray();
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
            if (data.Length < 24 || !data.AsSpan(0, 4).SequenceEqual(Magic)) return null;
            int o = 4;
            if (Int(data, ref o) != Format) return null;
            ulong stored = BitConverter.ToUInt64(data, o);
            o += 8;
            if (code.HasValue && code.Value != stored) return null;
            if (Int(data, ref o) != Lods) return null;
            int count = Int(data, ref o);
            if (count < 0) return null;
            var parts = new Dictionary<ulong, ObjectMesh[]>(count);
            for (int k = 0; k < count; k++)
            {
                ulong key = BitConverter.ToUInt64(data, o);
                o += 8;
                var lods = new ObjectMesh[Lods];
                for (int l = 0; l < Lods; l++)
                    lods[l] = new ObjectMesh
                    {
                        Positions = Floats(data, ref o), Normals = Floats(data, ref o), Indices = Ints(data, ref o),
                        Uvs = Floats(data, ref o), Winds = Floats(data, ref o), Tones = Floats(data, ref o), Pivots = Floats(data, ref o),
                    };
                parts[key] = lods;
            }
            return new MeshBake(stored, parts);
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

        static int[] Ints(byte[] data, ref int o)
        {
            int n = Int(data, ref o);
            if (n < 0) return null;
            if (o + n * 4L > data.Length) throw new FormatException("mesh bake truncated");
            var a = new int[n];
            Buffer.BlockCopy(data, o, a, 0, n * 4);
            o += n * 4;
            return a;
        }
    }
}
