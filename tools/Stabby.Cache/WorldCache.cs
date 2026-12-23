using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

using Stabby.World;

namespace Stabby.Cache;

static class WorldCache
{
    const int Format = 3;
    const int Extension = 7;
    const uint Magic = 0x43575453, End = 0x444E4553;
    const long CapBytes = 8L << 30;
    static readonly TimeSpan MaxAge = TimeSpan.FromDays(3);
    static readonly bool Enabled = Environment.GetEnvironmentVariable("STABBY_WORLD_CACHE") != "0";
    internal static bool ReadOnly = Environment.GetEnvironmentVariable("STABBY_WORLD_CACHE") == "read";
    static readonly object[] Externals = StageKeys.Own.SelectMany(s => s.Externals).ToArray();
    static readonly Lazy<(Dictionary<object, int> Map, List<object>[] Lists, byte[][] Roots)> ExternalIndex = new(IndexExternals);
    static readonly Lazy<string?> Dir = new(FindDir);
    static readonly Lazy<string>[] Keys = Enum.GetValues<CacheStage>().Select(st => new Lazy<string>(() => HashInputs(st))).ToArray();
    internal static string Key(CacheStage stage) => Keys[(int)stage].Value;
    static int pruned;

    internal static string? FailLoad;

    public static object[]? Load(string name, CacheStage stage, object[]? shared = null)
    {
        var key = Enabled && Dir.Value != null ? Key(stage) : null;
        Failures.TryRemove(name, out _);
        try
        {
            if (name == FailLoad) _ = new byte[int.MaxValue];
            if (key == null) return null;
            var path = PathFor(name, key);
            FileStream fs;
            try { fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1 << 20); }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return null; }
            using (fs)
            {
                var r = new BinaryReader(fs);
                if (r.ReadUInt32() != Magic || r.ReadInt32() != Format || r.ReadString() != key || r.ReadString() != name) return Fail(name, "header");
                var ext = For(stage, shared);
                if (!r.ReadBytes(32).AsSpan().SequenceEqual(ext.Hash)) return Fail(name, "externals");
                var parts = (object[])new Reader(r, ext.Lists).Ref()!;
                if (r.ReadUInt32() != End) return Fail(name, "end");
                if (!ReadOnly) try { File.SetLastWriteTimeUtc(path, DateTime.UtcNow); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                return parts;
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException) { return Fail(name, e.GetType().Name); }
    }

    public static string? Failure(string name) => Failures.TryRemove(name, out var why) ? why : null;

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> Failures = new();

    static object[]? Fail(string name, string why)
    {
        Failures[name] = why;
        return null;
    }

    public static bool Has(string name, CacheStage stage) => Enabled && Dir.Value != null && File.Exists(PathFor(name, Key(stage)));

    public static void Save(string name, object[] parts, CacheStage stage, object[]? shared = null)
    {
        if (!Enabled || ReadOnly || Dir.Value == null) return;
        var key = Key(stage);
        var path = PathFor(name, key);
        var tmp = $"{path}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20))
                Write(new BinaryWriter(fs), parts, name, key, For(stage, shared), Declared(stage));
            File.Move(tmp, path, true);
        }
        catch (Exception e)
        {
            try { File.Delete(tmp); } catch (Exception) { }
            if (e is UndeclaredContent) throw;
        }
        if (Interlocked.Exchange(ref pruned, 1) == 0) Task.Run(Prune);
    }

    public static byte[] Serialize(object[] parts, object[]? shared = null, CacheStage stage = CacheStage.Placed)
    {
        using var ms = new MemoryStream();
        Write(new BinaryWriter(ms), parts, "", Key(stage), For(stage, shared), Declared(stage));
        return ms.ToArray();
    }

    static void Write(BinaryWriter w, object[] parts, string name, string key, (Dictionary<object, int> Map, List<object>[] Lists, byte[] Hash) ext, int declared)
    {
        w.Write(Magic); w.Write(Format); w.Write(key); w.Write(name);
        w.Write(ext.Hash);
        new Writer(w, ext.Map, declared: declared).Ref(parts);
        w.Write(End);
        w.Flush();
    }

    public static object[] Deserialize(byte[] bytes, object[]? shared = null)
    {
        var r = new BinaryReader(new MemoryStream(bytes));
        r.ReadUInt32(); r.ReadInt32(); r.ReadString(); r.ReadString(); r.ReadBytes(32);
        var parts = (object[])new Reader(r, shared == null ? ExternalIndex.Value.Lists : Extend(shared).Lists).Ref()!;
        if (r.ReadUInt32() != End) throw new InvalidDataException("truncated world cache");
        return parts;
    }

    internal static string PathFor(string name, string key) => Path.Combine(Dir.Value!, $"{key[..16]}-{name}.bin");

    internal static int Declared(CacheStage stage) => StageKeys.Own.Take((int)stage + 1).Sum(s => s.Externals.Length);

    internal static IEnumerable<Type> ContentTypes(int root) => ExternalIndex.Value.Map.Where(e => (e.Value & Extension) == root).Select(e => e.Key.GetType()).Distinct();

    static byte[] ContentHash(int declared) => SHA256.HashData(ExternalIndex.Value.Roots.Take(declared).SelectMany(b => b).ToArray());

    static (Dictionary<object, int> Map, List<object>[] Lists, byte[] Hash) For(CacheStage stage, object[]? shared) =>
        shared == null ? (ExternalIndex.Value.Map, ExternalIndex.Value.Lists, ContentHash(Declared(stage))) : Extend(shared);

    static List<object>[] Lists(Dictionary<object, int> map)
    {
        var lists = Enumerable.Range(0, Extension + 1).Select(_ => new List<object>()).ToArray();
        foreach (var (o, i) in map)
        {
            var l = lists[i & Extension];
            while (l.Count <= i >> 3) l.Add(null!);
            l[i >> 3] = o;
        }
        return lists;
    }

    static (Dictionary<object, int>, List<object>[], byte[][]) IndexExternals()
    {
        var map = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        using var ms = new MemoryStream();
        var bw = new BinaryWriter(ms);
        var w = new Writer(bw, map, true);
        var roots = new byte[Externals.Length][];
        for (int i = 0; i < Externals.Length; i++)
        {
            bw.Flush();
            long at = ms.Length;
            w.Root = i;
            w.Ref(Externals[i]);
            bw.Flush();
            roots[i] = SHA256.HashData(ms.GetBuffer().AsSpan((int)at, (int)(ms.Length - at)));
        }
        return (map, Lists(map), roots);
    }

    static (Dictionary<object, int> Map, List<object>[] Lists, byte[] Hash) Extend(object[] shared)
    {
        var baseMap = ExternalIndex.Value.Map;
        var map = new Dictionary<object, int>(baseMap, ReferenceEqualityComparer.Instance);
        using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        h.AppendData(ContentHash(Externals.Length));
        var w = new BinaryWriter(new HashStream(h));
        new Writer(w, map, extend: true) { Root = Extension }.Ref(shared);
        w.Flush();
        return (map, Lists(map), h.GetHashAndReset());
    }

    sealed class UndeclaredContent(string message) : Exception(message);

    sealed class HashStream(IncrementalHash h) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => h.AppendData(buffer, offset, count);
        public override void Write(ReadOnlySpan<byte> buffer) => h.AppendData(buffer);
        public override void WriteByte(byte value) => h.AppendData([value]);
    }

    static string Repo => Path.GetDirectoryName(ContentLoaderRoot())!;

    static string ContentLoaderRoot() => Stabby.Content.ContentLoader.FindContentRoot(AppContext.BaseDirectory);

    static string? FindDir()
    {
        try
        {
            var dir = Environment.GetEnvironmentVariable("STABBY_WORLD_CACHE_DIR") is { Length: > 0 } d ? d : Path.Combine(CommonGitDir() ?? Path.Combine(Repo, "out"), "stabby-world-cache");
            Directory.CreateDirectory(dir);
            return dir;
        }
        catch (Exception) { return null; }
    }

    internal static string? CommonGitDir()
    {
        var dot = Path.Combine(Repo, ".git");
        if (Directory.Exists(dot)) return dot;
        if (!File.Exists(dot)) return null;
        var line = File.ReadAllText(dot).Trim();
        if (!line.StartsWith("gitdir:", StringComparison.Ordinal)) return null;
        var gitdir = Path.GetFullPath(line["gitdir:".Length..].Trim(), Repo);
        var common = Path.Combine(gitdir, "commondir");
        return File.Exists(common) ? Path.GetFullPath(File.ReadAllText(common).Trim(), gitdir) : gitdir;
    }

    internal static MethodBase[] Roots(CacheStage stage) => stage switch
    {
        CacheStage.Ground => [typeof(WorldGenerator).GetMethod(nameof(WorldGenerator.Generate))!, typeof(WorldConfig).GetConstructor(Type.EmptyTypes)!],
        CacheStage.Rock => [.. Roots(CacheStage.Ground), typeof(TerrainDetail).GetConstructor([typeof(GeneratedWorld)])!, typeof(Features).GetMethod(nameof(Features.Rock))!],
        CacheStage.Natural => [.. Roots(CacheStage.Rock), typeof(Features).GetMethod(nameof(Features.Natural))!],
        _ => [.. Roots(CacheStage.Natural), typeof(Features).GetMethods().Single(m => m.Name == nameof(Features.Place) && m.GetParameters().Any(p => p.ParameterType == typeof(Features.NaturalStage)))],
    };

    static string HashInputs(CacheStage stage)
    {
        var repo = Repo;
        var own = StageKeys.Own[(int)stage];
        var files = new List<string>();
        foreach (var c in own.Content)
        {
            var full = Path.Combine(repo, c);
            if (Directory.Exists(full))
                foreach (var f in Directory.EnumerateFiles(full, "*", SearchOption.AllDirectories)) files.Add(Path.GetRelativePath(repo, f).Replace('\\', '/'));
            else files.Add(c);
        }
        foreach (var f in new[] { "Directory.Build.props", "Directory.Build.targets", "global.json", "tests/Stabby.World.Tests/TestWorlds.cs", "tools/Stabby.Cache/WorldCache.cs", "tools/Stabby.Cache/CodeReach.cs", "tools/Stabby.Cache/StageKeys.cs" })
            if (File.Exists(Path.Combine(repo, f))) files.Add(f);
        files.Sort(StringComparer.Ordinal);
        using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        h.AppendData(Encoding.UTF8.GetBytes($"{Format}|{stage}|{own.Version}|{RuntimeInformation.FrameworkDescription}|{RuntimeInformation.ProcessArchitecture}\n"));
        if (stage > CacheStage.Ground) h.AppendData(Encoding.UTF8.GetBytes(Key(stage - 1)));
        h.AppendData(ContentHash(Declared(stage)));
        h.AppendData(CodeReach.Of(Roots(stage), Enumerable.Range(0, Declared(stage)).SelectMany(ContentTypes)).Hash);
        foreach (var rel in files)
        {
            var bytes = File.Exists(Path.Combine(repo, rel)) ? File.ReadAllBytes(Path.Combine(repo, rel)) : [];
            h.AppendData(Encoding.UTF8.GetBytes($"{rel}\n{bytes.Count(b => b != '\r')}\n"));
            h.AppendData(bytes.Where(b => b != '\r').ToArray());
        }
        return Convert.ToHexString(h.GetHashAndReset());
    }

    static void Prune()
    {
        try
        {
            var files = new DirectoryInfo(Dir.Value!).GetFiles().OrderByDescending(f => f.LastWriteTimeUtc).ToList();
            long total = 0;
            foreach (var f in files)
            {
                bool stale = DateTime.UtcNow - f.LastWriteTimeUtc > (f.Name.EndsWith(".tmp", StringComparison.Ordinal) ? TimeSpan.FromHours(1) : MaxAge);
                total += f.Length;
                if (stale || total > CapBytes) try { f.Delete(); } catch (Exception) { }
            }
        }
        catch (Exception) { }
    }

    static readonly Dictionary<Type, Shape> Shapes = new();

    sealed class Shape
    {
        public required FieldInfo[] Fields;
        public required Type[] FieldTypes;
        public int Bulk;
        public bool Primitive, Nullable;
        public MethodInfo? Add;
    }

    static Shape ShapeOf(Type t)
    {
        lock (Shapes)
        {
            if (Shapes.TryGetValue(t, out var s)) return s;
            var fields = new List<FieldInfo>();
            if (!t.IsArray && !t.IsPrimitive && !t.IsEnum && t != typeof(string))
                for (var b = t; b != null && b != typeof(object) && b != typeof(ValueType); b = b.BaseType)
                    fields.InsertRange(0, b.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Where(f => !f.IsDefined(typeof(NonSerializedAttribute))).OrderBy(f => f.MetadataToken));
            var e = t.IsArray ? t.GetElementType()! : t;
            bool refs = (bool)typeof(RuntimeHelpers).GetMethod(nameof(RuntimeHelpers.IsReferenceOrContainsReferences))!.MakeGenericMethod(e).Invoke(null, null)!;
            s = new Shape
            {
                Fields = fields.ToArray(),
                FieldTypes = fields.Select(f => f.FieldType).ToArray(),
                Bulk = e.IsValueType && !refs ? (int)typeof(Unsafe).GetMethod(nameof(Unsafe.SizeOf))!.MakeGenericMethod(e).Invoke(null, null)! : 0,
                Primitive = t.IsPrimitive || t.IsEnum,
                Nullable = System.Nullable.GetUnderlyingType(t) != null,
                Add = t.IsGenericType && t.GetGenericTypeDefinition() == typeof(HashSet<>) ? t.GetMethod("Add") : null,
            };
            Shapes[t] = s;
            return s;
        }
    }

    static bool IsMap(Type t) => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(Dictionary<,>);
    static bool IsSet(Type t) => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(HashSet<>);

    static void Allow(Type t)
    {
        if (t.IsValueType || t.IsArray || t == typeof(string) || t == typeof(object)) { if (t.IsArray && t.GetArrayRank() > 4) throw new NotSupportedException(t.FullName); return; }
        if (typeof(Delegate).IsAssignableFrom(t) || t.IsPointer || t.IsCOMObject) throw new NotSupportedException(t.FullName);
        var ns = t.Namespace ?? "";
        if (ns.StartsWith("System", StringComparison.Ordinal) && ns != "System.Collections.Generic") throw new NotSupportedException(t.FullName);
    }

    static Span<byte> Raw(Array a, int size) => MemoryMarshal.CreateSpan(ref MemoryMarshal.GetArrayDataReference(a), checked(a.Length * size));

    sealed class Writer(BinaryWriter w, Dictionary<object, int> externals, bool indexing = false, bool extend = false, int declared = Extension)
    {
        readonly Dictionary<object, int> seen = new(ReferenceEqualityComparer.Instance);
        readonly Dictionary<Type, int> types = new();
        int root, next;

        public int Root { set { root = value; next = 0; } }

        public void Ref(object? o)
        {
            if (o == null) { w.Write((byte)0); return; }
            bool empty = o is IList { Count: 0 };
            if (!empty && !indexing && externals.TryGetValue(o, out int ext))
            {
                if ((ext & Extension) < declared || (ext & Extension) == Extension || ext >> 3 == 0) { w.Write((byte)1); w.Write7BitEncodedInt(ext); return; }
                if (o is not string) throw new UndeclaredContent($"cached stage output holds a {o.GetType().Name} from {Externals[ext & Extension].GetType().Name} content its stage does not declare in StageKeys");
            }
            if (!empty && seen.TryGetValue(o, out int id)) { w.Write((byte)3); w.Write7BitEncodedInt(id); return; }
            var t = o.GetType();
            Allow(t);
            w.Write((byte)(empty ? 5 : 4));
            if (types.TryGetValue(t, out int ti)) w.Write7BitEncodedInt(ti);
            else { w.Write7BitEncodedInt(types.Count); w.Write(t.AssemblyQualifiedName!); types[t] = types.Count; }
            if (!t.IsValueType && !empty)
            {
                seen[o] = seen.Count;
                if (indexing || extend) externals[o] = next++ << 3 | root;
            }
            Body(o, t);
        }

        void Body(object o, Type t)
        {
            if (t == typeof(string)) { w.Write((string)o); return; }
            if (t.IsValueType) { Value(o, t); return; }
            if (t.IsArray)
            {
                var a = (Array)o;
                var e = t.GetElementType()!;
                if (a.Rank > 1)
                {
                    for (int d = 0; d < a.Rank; d++) w.Write7BitEncodedInt(a.GetLength(d));
                    foreach (var x in a) { if (e.IsValueType) Value(x, e); else Ref(x); }
                    return;
                }
                w.Write7BitEncodedInt(a.Length);
                var s = ShapeOf(t);
                if (s.Bulk > 0) w.Write(Raw(a, s.Bulk));
                else if (e.IsValueType) for (int i = 0; i < a.Length; i++) Value(a.GetValue(i), e);
                else foreach (var x in (object?[])a) Ref(x);
                return;
            }
            if (IsMap(t))
            {
                var args = t.GetGenericArguments();
                var cmp = t.GetProperty("Comparer")!.GetValue(o);
                Ref(Equals(cmp, typeof(EqualityComparer<>).MakeGenericType(args[0]).GetProperty("Default")!.GetValue(null)) ? null : cmp);
                var d = (IDictionary)o;
                w.Write7BitEncodedInt(d.Count);
                foreach (DictionaryEntry kv in d) { Value(kv.Key, args[0]); Value(kv.Value, args[1]); }
                return;
            }
            if (IsSet(t))
            {
                var e = t.GetGenericArguments()[0];
                var cmp = t.GetProperty("Comparer")!.GetValue(o);
                Ref(Equals(cmp, typeof(EqualityComparer<>).MakeGenericType(e).GetProperty("Default")!.GetValue(null)) ? null : cmp);
                var items = ((IEnumerable)o).Cast<object?>().ToList();
                w.Write7BitEncodedInt(items.Count);
                foreach (var x in items) Value(x, e);
                return;
            }
            var sh = ShapeOf(t);
            for (int i = 0; i < sh.Fields.Length; i++) Value(sh.Fields[i].GetValue(o), sh.FieldTypes[i]);
        }

        void Value(object? v, Type t)
        {
            if (!t.IsValueType) { Ref(v); return; }
            var s = ShapeOf(t);
            if (s.Primitive) { Prim(v!, t.IsEnum ? Enum.GetUnderlyingType(t) : t); return; }
            if (s.Nullable) { w.Write(v != null); if (v != null) Value(v, System.Nullable.GetUnderlyingType(t)!); return; }
            Allow(t);
            for (int i = 0; i < s.Fields.Length; i++) Value(s.Fields[i].GetValue(v), s.FieldTypes[i]);
        }

        void Prim(object v, Type t)
        {
            switch (Type.GetTypeCode(t))
            {
                case TypeCode.Boolean: w.Write((bool)v); break;
                case TypeCode.Byte: w.Write((byte)v); break;
                case TypeCode.SByte: w.Write((sbyte)v); break;
                case TypeCode.Char: w.Write((ushort)(char)v); break;
                case TypeCode.Int16: w.Write((short)v); break;
                case TypeCode.UInt16: w.Write((ushort)v); break;
                case TypeCode.Int32: w.Write((int)v); break;
                case TypeCode.UInt32: w.Write((uint)v); break;
                case TypeCode.Int64: w.Write((long)v); break;
                case TypeCode.UInt64: w.Write((ulong)v); break;
                case TypeCode.Single: w.Write(BitConverter.SingleToInt32Bits((float)v)); break;
                case TypeCode.Double: w.Write(BitConverter.DoubleToInt64Bits((double)v)); break;
                default: throw new NotSupportedException(t.FullName);
            }
        }
    }

    sealed class Reader(BinaryReader r, List<object>[] externals)
    {
        readonly List<object> seen = new();
        readonly List<Type> types = new();

        public object? Ref()
        {
            bool empty = false;
            switch (r.ReadByte())
            {
                case 0: return null;
                case 1: { int x = r.Read7BitEncodedInt(); return externals[x & Extension][x >> 3]; }
                case 3: return seen[r.Read7BitEncodedInt()];
                case 4: break;
                case 5: empty = true; break;
                default: throw new InvalidDataException("bad tag");
            }
            int ti = r.Read7BitEncodedInt();
            if (ti == types.Count) types.Add(Type.GetType(r.ReadString(), true)!);
            var t = types[ti];
            Allow(t);
            if (t == typeof(string)) { var str = r.ReadString(); seen.Add(str); return str; }
            if (t.IsValueType) return Value(t);
            if (t.IsArray)
            {
                var e = t.GetElementType()!;
                if (t.GetArrayRank() > 1)
                {
                    var n = new int[t.GetArrayRank()];
                    for (int d = 0; d < n.Length; d++) n[d] = r.Read7BitEncodedInt();
                    var g = Array.CreateInstance(e, n);
                    if (!empty) seen.Add(g);
                    var at = new int[n.Length];
                    for (int k = 0; k < g.Length; k++)
                    {
                        g.SetValue(e.IsValueType ? Value(e) : Ref(), at);
                        for (int d = n.Length - 1; d >= 0 && ++at[d] == n[d]; d--) at[d] = 0;
                    }
                    return g;
                }
                var a = Array.CreateInstance(e, r.Read7BitEncodedInt());
                if (!empty) seen.Add(a);
                var s = ShapeOf(t);
                if (s.Bulk > 0) r.BaseStream.ReadExactly(Raw(a, s.Bulk));
                else if (e.IsValueType) for (int i = 0; i < a.Length; i++) a.SetValue(Value(e), i);
                else { var oa = (object?[])a; for (int i = 0; i < oa.Length; i++) oa[i] = Ref(); }
                return a;
            }
            if (IsMap(t))
            {
                var args = t.GetGenericArguments();
                int at = seen.Count;
                seen.Add(null!);
                var cmp = Ref();
                var d = (IDictionary)Activator.CreateInstance(t, cmp == null ? Array.Empty<object>() : [cmp])!;
                seen[at] = d;
                int n = r.Read7BitEncodedInt();
                for (int i = 0; i < n; i++) { var k = Value(args[0])!; d.Add(k, Value(args[1])); }
                return d;
            }
            if (IsSet(t))
            {
                var e = t.GetGenericArguments()[0];
                int at = seen.Count;
                seen.Add(null!);
                var cmp = Ref();
                var set = Activator.CreateInstance(t, cmp == null ? Array.Empty<object>() : [cmp])!;
                seen[at] = set;
                var add = ShapeOf(t).Add!;
                int n = r.Read7BitEncodedInt();
                for (int i = 0; i < n; i++) add.Invoke(set, [Value(e)]);
                return set;
            }
            var o = RuntimeHelpers.GetUninitializedObject(t);
            if (!empty) seen.Add(o);
            var sh = ShapeOf(t);
            for (int i = 0; i < sh.Fields.Length; i++) sh.Fields[i].SetValue(o, Value(sh.FieldTypes[i]));
            return o;
        }

        object? Value(Type t)
        {
            if (!t.IsValueType) return Ref();
            var s = ShapeOf(t);
            if (s.Primitive) { var p = Prim(t.IsEnum ? Enum.GetUnderlyingType(t) : t); return t.IsEnum ? Enum.ToObject(t, p) : p; }
            if (s.Nullable) return r.ReadBoolean() ? Value(System.Nullable.GetUnderlyingType(t)!) : null;
            var box = RuntimeHelpers.GetUninitializedObject(t);
            for (int i = 0; i < s.Fields.Length; i++) s.Fields[i].SetValue(box, Value(s.FieldTypes[i]));
            return box;
        }

        object Prim(Type t) => Type.GetTypeCode(t) switch
        {
            TypeCode.Boolean => r.ReadBoolean(),
            TypeCode.Byte => r.ReadByte(),
            TypeCode.SByte => r.ReadSByte(),
            TypeCode.Char => (char)r.ReadUInt16(),
            TypeCode.Int16 => r.ReadInt16(),
            TypeCode.UInt16 => r.ReadUInt16(),
            TypeCode.Int32 => r.ReadInt32(),
            TypeCode.UInt32 => r.ReadUInt32(),
            TypeCode.Int64 => r.ReadInt64(),
            TypeCode.UInt64 => r.ReadUInt64(),
            TypeCode.Single => BitConverter.Int32BitsToSingle(r.ReadInt32()),
            TypeCode.Double => BitConverter.Int64BitsToDouble(r.ReadInt64()),
            _ => throw new NotSupportedException(t.FullName),
        };
    }
}
