using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Profiling;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        sealed class RefSet : IEqualityComparer<object>
        {
            public new bool Equals(object a, object b) => ReferenceEquals(a, b);
            public int GetHashCode(object o) => RuntimeHelpers.GetHashCode(o);
        }

        sealed class TypeShape
        {
            public long Shallow;
            public FieldInfo[] Walk;
            public bool HasRefs;
        }

        sealed class HeapWalk
        {
            const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            readonly HashSet<object> seen = new HashSet<object>(new RefSet());
            readonly Dictionary<Type, TypeShape> shapes = new Dictionary<Type, TypeShape>();
            readonly Stack<(object o, bool inline)> stack = new Stack<(object, bool)>();
            public long Walked;

            static bool Skip(Type t) => typeof(Delegate).IsAssignableFrom(t) || typeof(MemberInfo).IsAssignableFrom(t) || typeof(UnityEngine.Object).IsAssignableFrom(t)
                || typeof(Unity.Entities.World).IsAssignableFrom(t) || typeof(ComponentSystemBase).IsAssignableFrom(t) || typeof(Assembly).IsAssignableFrom(t)
                || typeof(System.Threading.Thread).IsAssignableFrom(t) || t == typeof(System.Reflection.Pointer);

            static long Prim(Type t)
            {
                if (t.IsEnum) t = Enum.GetUnderlyingType(t);
                if (t == typeof(bool) || t == typeof(byte) || t == typeof(sbyte)) return 1;
                if (t == typeof(short) || t == typeof(ushort) || t == typeof(char)) return 2;
                if (t == typeof(int) || t == typeof(uint) || t == typeof(float)) return 4;
                if (t == typeof(decimal)) return 16;
                return 8;
            }

            TypeShape Shape(Type t)
            {
                if (shapes.TryGetValue(t, out var s)) return s;
                s = new TypeShape();
                shapes[t] = s;
                var walk = new List<FieldInfo>();
                long size = 0;
                for (var bt = t; bt != null && bt != typeof(object) && bt != typeof(ValueType); bt = bt.BaseType)
                    foreach (var f in bt.GetFields(Inst | BindingFlags.DeclaredOnly))
                    {
                        var ft = f.FieldType;
                        if (ft.IsPointer || ft.IsByRef) { size += 8; continue; }
                        size += FieldSize(ft);
                        if (!ft.IsValueType) { if (!Skip(ft) || ft.IsInterface || ft == typeof(object)) walk.Add(f); }
                        else if (!ft.IsPrimitive && !ft.IsEnum && Shape(ft).HasRefs) walk.Add(f);
                    }
                s.Shallow = t.IsValueType ? size : 16 + size;
                s.Walk = walk.ToArray();
                s.HasRefs = walk.Count > 0;
                return s;
            }

            long FieldSize(Type ft)
            {
                if (!ft.IsValueType) return 8;
                if (ft.IsPrimitive || ft.IsEnum) return Prim(ft);
                if (UnsafeUtility.IsBlittable(ft)) return UnsafeUtility.SizeOf(ft);
                return Shape(ft).Shallow;
            }

            public long Size(object root)
            {
                if (root == null) return 0;
                long before = Walked;
                Push(root, false);
                while (stack.Count > 0)
                {
                    var (o, inline) = stack.Pop();
                    var t = o.GetType();
                    if (o is string str) { Walked += 22 + 2L * str.Length; continue; }
                    if (o is Array arr)
                    {
                        var et = t.GetElementType();
                        bool refs = !et.IsValueType;
                        Walked += 32 + arr.LongLength * FieldSize(et);
                        if (refs ? !Skip(et) || et.IsInterface || et == typeof(object) : !et.IsPrimitive && !et.IsEnum && Shape(et).HasRefs)
                            foreach (var e in arr) if (e != null) Push(e, !refs);
                        continue;
                    }
                    var s = Shape(t);
                    if (!inline) Walked += s.Shallow;
                    foreach (var f in s.Walk)
                    {
                        object v;
                        try { v = f.GetValue(o); } catch { continue; }
                        if (v != null) Push(v, f.FieldType.IsValueType);
                    }
                }
                return Walked - before;
            }

            void Push(object o, bool inline)
            {
                var t = o.GetType();
                if (!inline && (Skip(t) || !seen.Add(o))) return;
                if (t.IsPrimitive || t.IsEnum || t.IsPointer) return;
                stack.Push((o, inline));
            }

            public List<(string name, long bytes)> Fields(object o)
            {
                var list = new List<(string, long)>();
                if (o == null) return list;
                if (seen.Add(o)) Walked += Shape(o.GetType()).Shallow;
                foreach (var f in Shape(o.GetType()).Walk)
                {
                    object v;
                    try { v = f.GetValue(o); } catch { continue; }
                    list.Add((f.Name.Trim('<', '>').Replace(">k__BackingField", ""), Size(v)));
                }
                return list.OrderByDescending(x => x.Item2).ToList();
            }
        }

        static string MbList(IEnumerable<(string name, long bytes)> items, int top, double minMb = 0.05) =>
            string.Join(", ", items.Where(x => x.bytes / MemMb >= minMb).Take(top).Select(x => $"{x.name} {x.bytes / MemMb:F1}"));

        static object TaskResult(object task)
        {
            if (task == null) return null;
            var t = task.GetType();
            var done = t.GetProperty("IsCompleted")?.GetValue(task) as bool?;
            return done == true && t.GetProperty("Status")?.GetValue(task)?.ToString() == "RanToCompletion" ? t.GetProperty("Result")?.GetValue(task) : null;
        }

        static string ManagedBreakdown(string at)
        {
            var heap = new HeapWalk();
            var lines = new List<string>();
            double mono = Profiler.GetMonoUsedSizeLong() / MemMb, gcUsed = RecorderMb("GC Used Memory");
            var entries = typeof(WorldStore).GetField("entries", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as System.Collections.IList;
            long storeTotal = 0;
            int k = 0;
            if (entries != null)
                foreach (var e in entries)
                {
                    var et = e.GetType();
                    object Get(string n) => et.GetField(n)?.GetValue(e);
                    long before = heap.Walked;
                    var map = heap.Fields(Get("Map"));
                    long mapBytes = map.Sum(x => x.bytes);
                    var nested = new List<string>();
                    var mapObj = Get("Map");
                    foreach (var n in new[] { "Water", "Climate", "Bake", "sketch", "Sketch" })
                    {
                        var f = mapObj?.GetType().GetField(n, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                        var v = f?.GetValue(mapObj);
                        if (v == null) continue;
                        var fresh = new HeapWalk();
                        nested.Add($"{n}: {MbList(fresh.Fields(v), 10)}");
                    }
                    long parts = heap.Size(Get("Parts"));
                    var objField = TaskResult(Get("Objects"));
                    var objs = heap.Fields(objField);
                    long objBytes = objs.Sum(x => x.bytes);
                    long rest = heap.Size(e);
                    long total = heap.Walked - before;
                    storeTotal += total;
                    lines.Add($"managed {at} store[{k}] {total / MemMb:F0} MB: map {mapBytes / MemMb:F0} ({MbList(map, 24)}); ground parts {parts / MemMb:F0}; object field {objBytes / MemMb:F0} ({MbList(objs, 16)}); other {rest / MemMb:F1}");
                    if (nested.Count > 0) lines.Add($"managed {at} store[{k}] map nested (own walk, may overlap): {string.Join(" | ", nested)}");
                    k++;
                }
            var systems = new List<(string name, long bytes, object sys)>();
            foreach (var w in Unity.Entities.World.All)
            {
                if (!w.IsCreated) continue;
                foreach (var s in w.Systems)
                {
                    long b = heap.Walked;
                    heap.Fields(s);
                    long sz = heap.Walked - b;
                    if (sz > 0) systems.Add(($"{w.Name}/{s.GetType().Name}", sz, s));
                }
            }
            systems.Sort((a, b) => b.bytes.CompareTo(a.bytes));
            long sysTotal = systems.Sum(x => x.bytes);
            lines.Add($"managed {at} systems {sysTotal / MemMb:F0} MB (after store): {MbList(systems.Select(x => (x.name, x.bytes)), 14)}");
            foreach (var s in systems.Take(4).Where(x => x.bytes / MemMb >= 1))
            {
                var fresh = new HeapWalk();
                lines.Add($"managed {at} system {s.name} fields (own walk): {MbList(fresh.Fields(s.sys), 10)}");
            }
            var statics = new List<(string name, long bytes)>();
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var an = asm.GetName().Name;
                if (!an.StartsWith("Stabby")) continue;
                Type[] types;
                try { types = asm.GetTypes(); } catch (ReflectionTypeLoadException ex) { types = ex.Types.Where(t => t != null).ToArray(); }
                foreach (var t in types)
                {
                    if (t.ContainsGenericParameters) continue;
                    foreach (var f in t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        if (f.IsLiteral || f.FieldType.IsPrimitive) continue;
                        object v;
                        try { v = f.GetValue(null); } catch { continue; }
                        long sz = heap.Size(v);
                        if (sz > 0) statics.Add(($"{t.Name}.{f.Name}", sz));
                    }
                }
            }
            statics.Sort((a, b) => b.bytes.CompareTo(a.bytes));
            long statTotal = statics.Sum(x => x.bytes);
            lines.Add($"managed {at} statics {statTotal / MemMb:F0} MB (after store+systems): {MbList(statics, 14)}");
            double walked = heap.Walked / MemMb;
            lines.Add($"managed {at}: gc_used {gcUsed:F0} MB (mono used {mono:F0}); walked owned {walked:F0} (store {storeTotal / MemMb:F0}, systems {sysTotal / MemMb:F0}, statics {statTotal / MemMb:F0}); unowned {mono - walked:F0} MB");
            foreach (var l in lines) Debug.Log("[mem] " + l);
            return string.Join("\n", lines);
        }
    }
}
