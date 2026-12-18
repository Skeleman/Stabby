using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Globalization;
using System.Text;

using Stabby.World;

namespace Stabby.Cache;

static class CodeReach
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
    static readonly Dictionary<short, OperandType> Ops = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (OpCode)f.GetValue(null)!).ToDictionary(o => o.Value, o => o.OperandType);

    public static (byte[] Hash, IReadOnlyCollection<string> Methods, int Types, IReadOnlyCollection<FieldInfo> Reads) Of(IEnumerable<MethodBase> roots, IEnumerable<Type>? types = null)
    {
        var walk = new Walk();
        foreach (var r in roots) walk.Method(r);
        foreach (var t in types ?? []) walk.Type(t);
        while (walk.Queue.TryDequeue(out var m)) walk.Body(m);
        using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var t in walk.Types.OrderBy(t => t.ToString(), StringComparer.Ordinal)) h.AppendData(Encoding.UTF8.GetBytes(Shape(t)));
        foreach (var (name, bytes) in walk.Bodies.OrderBy(b => b.Key, StringComparer.Ordinal))
        {
            h.AppendData(Encoding.UTF8.GetBytes(name));
            h.AppendData(bytes);
        }
        return (h.GetHashAndReset(), walk.Bodies.Keys, walk.Types.Count, walk.Reads);
    }

    static bool Ours(Module m) => m.Assembly.GetName().Name is { } n && n.StartsWith("Stabby.", StringComparison.Ordinal) && !n.EndsWith(".Tests", StringComparison.Ordinal);

    static string Name(MemberInfo m) => $"{m.DeclaringType}::{m}";

    static string Shape(Type t)
    {
        var s = new StringBuilder(string.Create(Inv, $"type {t} : {t.BaseType} {t.Attributes} {t.StructLayoutAttribute?.Value} {t.StructLayoutAttribute?.Pack} {t.StructLayoutAttribute?.Size}\n"));
        foreach (var i in t.GetInterfaces().Select(i => i.ToString()).Order(StringComparer.Ordinal)) s.Append(Inv, $" : {i}\n");
        foreach (var f in t.GetFields(All).OrderBy(f => f.MetadataToken))
        {
            s.Append(Inv, $" {f.Attributes} {f.FieldType} {f.Name}");
            if (f.Attributes.HasFlag(FieldAttributes.HasFieldRVA)) s.Append(Inv, $" = {Convert.ToHexString(Rva(f))}");
            foreach (var a in f.CustomAttributes) s.Append(Inv, $" [{a}]");
            s.Append('\n');
        }
        return s.ToString();
    }

    static byte[] Rva(FieldInfo f)
    {
        var v = f.GetValue(null)!;
        int n = Marshal.SizeOf(v.GetType());
        var p = Marshal.AllocHGlobal(n);
        try
        {
            Marshal.StructureToPtr(v, p, false);
            var b = new byte[n];
            Marshal.Copy(p, b, 0, n);
            return b;
        }
        finally { Marshal.FreeHGlobal(p); }
    }

    sealed class Walk
    {
        public readonly Queue<MethodBase> Queue = new();
        public readonly HashSet<Type> Types = new();
        public readonly Dictionary<string, byte[]> Bodies = new();
        public readonly HashSet<FieldInfo> Reads = new();
        readonly HashSet<MethodBase> seen = new();

        public void Method(MethodBase m)
        {
            Type(m.DeclaringType);
            if (m is MethodInfo mi && mi.IsGenericMethod)
                foreach (var a in mi.GetGenericArguments()) Type(a);
            if (m.DeclaringType == null || m.DeclaringType.HasElementType || (m.MetadataToken & 0xFFFFFF) == 0 || !Ours(m.Module)) return;
            var def = m.Module.ResolveMethod(m.MetadataToken)!;
            if (seen.Add(def)) Queue.Enqueue(def);
        }

        public void Type(Type? t)
        {
            if (t == null) return;
            if (t.HasElementType) { Type(t.GetElementType()); return; }
            if (t.IsGenericParameter) return;
            if (t.IsGenericType && !t.IsGenericTypeDefinition)
            {
                foreach (var a in t.GetGenericArguments()) Type(a);
                t = t.GetGenericTypeDefinition();
            }
            if (!Ours(t.Module) || !Types.Add(t)) return;
            Type(t.DeclaringType);
            Type(t.BaseType);
            foreach (var f in t.GetFields(All)) Type(f.FieldType);
            if (t.TypeInitializer is { } init) Method(init);
            foreach (var m in t.GetMethods(All)) if (m.IsVirtual) Method(m);
        }

        public void Body(MethodBase m)
        {
            var body = m.GetMethodBody();
            var name = Name(m);
            foreach (var p in m.GetParameters()) Type(p.ParameterType);
            if (m is MethodInfo r) Type(r.ReturnType);
            if (body == null) { Bodies[name] = []; return; }
            var il = body.GetILAsByteArray() ?? [];
            var tArgs = m.DeclaringType!.IsGenericType ? m.DeclaringType.GetGenericArguments() : null;
            var mArgs = m.IsGenericMethod ? m.GetGenericArguments() : null;
            using var ms = new MemoryStream();
            var w = new BinaryWriter(ms, Encoding.UTF8);
            w.Write(string.Create(Inv, $"{m.Attributes} {body.InitLocals} {body.MaxStackSize}"));
            foreach (var l in body.LocalVariables) { Type(l.LocalType); w.Write(l.LocalType.ToString()); }
            foreach (var c in body.ExceptionHandlingClauses)
            {
                w.Write(string.Create(Inv, $"{c.Flags} {c.TryOffset} {c.TryLength} {c.HandlerOffset} {c.HandlerLength}"));
                if (c.Flags == ExceptionHandlingClauseOptions.Clause) { Type(c.CatchType); w.Write(c.CatchType!.ToString()); }
                if (c.Flags == ExceptionHandlingClauseOptions.Filter) w.Write(c.FilterOffset);
            }
            int i = 0;
            while (i < il.Length)
            {
                short op = il[i] == 0xFE ? (short)(0xFE00 | il[i + 1]) : il[i];
                i += il[i] == 0xFE ? 2 : 1;
                w.Write(op);
                var kind = Ops[op];
                int size = kind switch
                {
                    OperandType.InlineNone => 0,
                    OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                    OperandType.InlineVar => 2,
                    OperandType.InlineI8 or OperandType.InlineR => 8,
                    OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, i),
                    _ => 4,
                };
                int token = size == 4 ? BitConverter.ToInt32(il, i) : 0;
                switch (kind)
                {
                    case OperandType.InlineString:
                        w.Write(m.Module.ResolveString(token));
                        break;
                    case OperandType.InlineMethod:
                    case OperandType.InlineField:
                    case OperandType.InlineType:
                    case OperandType.InlineTok:
                        var member = m.Module.ResolveMember(token, tArgs, mArgs)!;
                        w.Write(member is Type ty ? ty.ToString() : Name(member));
                        if (member is MethodBase mb) Method(mb);
                        else if (member is FieldInfo f)
                        {
                            Type(f.DeclaringType); Type(f.FieldType);
                            if (op is 0x7B or 0x7C && Ours(f.Module)) Reads.Add(f);
                        }
                        else if (member is Type tt) Type(tt);
                        break;
                    case OperandType.InlineSig:
                        w.Write(m.Module.ResolveSignature(token));
                        break;
                    default:
                        w.Write(il, i, size);
                        break;
                }
                i += size;
            }
            w.Flush();
            Bodies[name] = ms.ToArray();
        }
    }
}
