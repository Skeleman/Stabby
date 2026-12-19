using System.Collections.Concurrent;
using System.Reflection;

namespace Stabby.World.Tests;

static class Footprint
{
    static readonly ConcurrentDictionary<Type, (FieldInfo[] Refs, long Bytes)> Layouts = new();

    public static long Of(object root, params object[] shared)
    {
        var seen = new HashSet<object>(shared, ReferenceEqualityComparer.Instance);
        var stack = new Stack<object>();
        stack.Push(root);
        long bytes = 0;
        while (stack.Count > 0)
        {
            var o = stack.Pop();
            if (!seen.Add(o)) continue;
            var t = o.GetType();
            if (o is string s) { bytes += 22 + 2L * s.Length; continue; }
            if (o is Delegate || o is MemberInfo || o is Thread || o is Task) continue;
            if (o is Array a)
            {
                var e = t.GetElementType()!;
                bytes += 24 + a.LongLength * Slot(e);
                if (!e.IsValueType) { foreach (var x in a) if (x != null) stack.Push(x); }
                else if (Layout(e).Refs.Length > 0) foreach (var x in a) Walk(x!, e, stack);
                continue;
            }
            bytes += 16 + Layout(t).Bytes;
            Walk(o, t, stack);
        }
        return bytes;
    }

    static void Walk(object o, Type t, Stack<object> stack)
    {
        foreach (var f in Layout(t).Refs)
        {
            var v = f.GetValue(o);
            if (v == null) continue;
            if (f.FieldType.IsValueType) Walk(v, f.FieldType, stack);
            else stack.Push(v);
        }
    }

    static long Slot(Type t) => !t.IsValueType ? 8 : t.IsEnum ? Slot(Enum.GetUnderlyingType(t)) : t.IsPrimitive ? Marshal(t) : Math.Max(1, Layout(t).Bytes);

    static long Marshal(Type t) => t == typeof(bool) || t == typeof(byte) || t == typeof(sbyte) ? 1 : t == typeof(char) || t == typeof(short) || t == typeof(ushort) ? 2 : t == typeof(int) || t == typeof(uint) || t == typeof(float) ? 4 : 8;

    static (FieldInfo[] Refs, long Bytes) Layout(Type t) => Layouts.GetOrAdd(t, ty =>
    {
        var fields = new List<FieldInfo>();
        for (var b = ty; b != null; b = b.BaseType) fields.AddRange(b.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly));
        long size = fields.Sum(f => Slot(f.FieldType));
        var refs = fields.Where(f => !f.FieldType.IsPointer && f.FieldType != typeof(IntPtr) && f.FieldType != typeof(UIntPtr) && (!f.FieldType.IsValueType || (!f.FieldType.IsPrimitive && !f.FieldType.IsEnum && f.FieldType != ty && Layout(f.FieldType).Refs.Length > 0))).ToArray();
        return (refs, size);
    });
}
