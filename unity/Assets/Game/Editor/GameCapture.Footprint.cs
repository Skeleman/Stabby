using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Profiling;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const string FootprintBefore = "Stabby.Footprint.Before.";
        const double FootprintHoldSeconds = 10;
        static readonly string[] FootprintTotals = { "managed heap", "managed reserved", "native", "native reserved", "graphics driver" };
        static readonly string[] FootprintCounters =
        {
            "Total Used Memory", "GC Used Memory", "Gfx Used Memory", "Audio Used Memory", "Profiler Used Memory", "App Committed Memory", "System Used Memory",
            "Texture Memory", "Mesh Memory", "Material Memory", "Render Textures Bytes", "Used Buffers Bytes",
        };
        static ProfilerRecorder[] footprintRecorders;
        static double footprintSettled = -1, footprintSay;

        static long[] FootprintNow()
        {
            for (int i = 0; i < 2; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
            return new[]
            {
                Profiler.GetMonoUsedSizeLong(), Profiler.GetMonoHeapSizeLong(), Profiler.GetTotalAllocatedMemoryLong(),
                Profiler.GetTotalReservedMemoryLong(), Profiler.GetAllocatedMemoryForGraphicsDriver(),
            };
        }

        static void FootprintBaseline()
        {
            if (only != "footprint") return;
            var now = FootprintNow();
            for (int i = 0; i < now.Length; i++) SessionState.SetString(FootprintBefore + i, now[i].ToString(CultureInfo.InvariantCulture));
        }

        static bool FootprintTick(Camera cam)
        {
            if (only != "footprint") return false;
            double now = EditorApplication.timeSinceStartup;
            if (GameStatus.WorldReady && cam != null) GameStatus.HoldCamera = true;
            bool waiting = !GameStatus.WorldReady || cam == null || Loading();
            if (now > footprintSay)
            {
                footprintSay = now + 20;
                Debug.Log($"GameCapture: footprint wait, world ready {GameStatus.WorldReady}, waiting {waiting}, terrain behind {GameStatus.TerrainBehind}, terrain unsettled since {terrainSince:F0}, objects pending {ObjectViewSystem.Pending} for {ObjectViewSystem.PendingWhy}, frame {Time.frameCount}");
            }
            if (waiting) { footprintSettled = -1; return true; }
            if (footprintSettled < 0) footprintSettled = now;
            footprintRecorders ??= FootprintCounters.Select(n => ProfilerRecorder.StartNew(n.EndsWith("Bytes", StringComparison.Ordinal) ? ProfilerCategory.Render : ProfilerCategory.Memory, n)).ToArray();
            if (now - footprintSettled < FootprintHoldSeconds) return true;
            Debug.Log($"GameCapture: footprint, world settled {now - FootprintHoldSeconds - playAt:F0} s after entering play mode");
            var totals = FootprintNow();
            var rows = new List<(string Kind, string Name, long Bytes)>();
            for (int i = 0; i < totals.Length; i++)
            {
                long before = long.Parse(SessionState.GetString(FootprintBefore + i, "0"), CultureInfo.InvariantCulture);
                rows.Add(("total", FootprintTotals[i], totals[i]));
                rows.Add(("total", FootprintTotals[i] + " over empty editor", totals[i] - before));
            }
            for (int i = 0; i < FootprintCounters.Length; i++)
            {
                if (footprintRecorders[i].Valid) rows.Add(("counter", FootprintCounters[i], footprintRecorders[i].LastValue));
                footprintRecorders[i].Dispose();
            }
            foreach (var g in Resources.FindObjectsOfTypeAll<UnityEngine.Object>().GroupBy(o => o.GetType().Name))
                rows.Add(("objects", g.Key, g.Sum(o => Profiler.GetRuntimeMemorySizeLong(o))));
            foreach (var w in Unity.Entities.World.All)
            {
                w.EntityManager.CompleteAllTrackedJobs();
                rows.Add(("native", $"entity chunks {w.Name}", w.EntityManager.UniversalQuery.CalculateChunkCountWithoutFiltering() * 16384L));
            }
            var walk = new MemoryWalk();
            walk.Run();
            rows.AddRange(walk.Rows());
            string file = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "out", $"footprint-unity-{GameSettings.ActiveSeed}-{GameSettings.Size}.tsv"));
            File.WriteAllLines(file, rows.GroupBy(r => (r.Kind, r.Name)).Select(g => (g.Key.Kind, g.Key.Name, Bytes: g.Sum(r => r.Bytes)))
                .OrderBy(r => r.Kind, StringComparer.Ordinal).ThenByDescending(r => r.Bytes)
                .Select(r => FormattableString.Invariant($"{GameSettings.ActiveSeed}:{GameSettings.Size}\t{r.Kind}\t{r.Name}\t{r.Bytes}\t1.000")));
            Debug.Log($"GameCapture: footprint rows in {file}");
            Finish(0);
            return true;
        }

        sealed class MemoryWalk
        {
            const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            const BindingFlags Shared = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

            sealed class ByReference : IEqualityComparer<object>
            {
                bool IEqualityComparer<object>.Equals(object a, object b) => ReferenceEquals(a, b);
                int IEqualityComparer<object>.GetHashCode(object o) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
            }

            readonly HashSet<object> seen = new HashSet<object>(new ByReference());
            readonly HashSet<long> pointers = new HashSet<long>();
            readonly Queue<(object Value, string Path)> open = new Queue<(object, string)>();
            readonly Dictionary<Type, FieldInfo[]> fields = new Dictionary<Type, FieldInfo[]>();
            readonly Dictionary<Type, bool> holds = new Dictionary<Type, bool>();
            readonly List<(string, string, long)> rows = new List<(string, string, long)>();
            readonly HashSet<UnityEngine.Object> assets = new HashSet<UnityEngine.Object>();
            readonly HashSet<IntPtr> meshBuffers = new HashSet<IntPtr>();
            int skipped;

            public IEnumerable<(string, string, long)> Rows() => rows;

            static bool Ours(Assembly a) => a.GetName().Name.StartsWith("Stabby", StringComparison.Ordinal);

            static bool Walked(Type t)
            {
                if (Ours(t.Assembly)) return true;
                string s = t.Namespace ?? "";
                return s.StartsWith("System.Collections", StringComparison.Ordinal) || s == "Unity.Rendering" || t.IsGenericType && (s == "System" || s == "System.Threading.Tasks");
            }

            public void Run()
            {
                foreach (var m in Resources.FindObjectsOfTypeAll<Mesh>())
                {
                    if (m.vertexCount == 0) continue;
                    for (int i = 0; i < m.vertexBufferCount; i++) meshBuffers.Add(m.GetNativeVertexBufferPtr(i));
                    meshBuffers.Add(m.GetNativeIndexBufferPtr());
                }
                foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (!Ours(a) || a.GetName().Name.EndsWith(".Editor", StringComparison.Ordinal)) continue;
                    foreach (var t in a.GetTypes())
                    {
                        if (t.ContainsGenericParameters) continue;
                        foreach (var f in t.GetFields(Shared))
                            if (!f.IsLiteral && Holds(f.FieldType)) Add(Read(f, null), $"{Name(t)}.{Clean(f.Name)}");
                    }
                }
                foreach (var w in Unity.Entities.World.All)
                    foreach (var s in w.Systems) if (Walked(s.GetType())) Add(s, $"{Name(s.GetType())}");
                foreach (var m in Resources.FindObjectsOfTypeAll<MonoBehaviour>()) if (Ours(m.GetType().Assembly)) Add(m, Name(m.GetType()));
                long steps = 0;
                while (open.Count > 0)
                {
                    var (v, p) = open.Dequeue();
                    Visit(v, p);
                    if (++steps % 1000000 == 0) Debug.Log($"GameCapture: footprint walk {steps} steps, {open.Count} open, at {p}");
                }
                Debug.Log($"GameCapture: footprint walk done, {steps} steps");
                Remaining();
                if (skipped > 0) rows.Add(("walk", "fields that could not be read, count", skipped));
            }

            object Read(FieldInfo f, object on)
            {
                try { return f.GetValue(on); }
                catch (Exception) { skipped++; return null; }
            }

            static string Name(Type t) => t.DeclaringType != null ? $"{Name(t.DeclaringType)}.{t.Name}" : t.Name;

            static string Clean(string field) => field.StartsWith("<", StringComparison.Ordinal) && field.IndexOf('>') is var e && e > 1 ? field.Substring(1, e - 1) : field;

            bool Holds(Type t)
            {
                if (t.IsPrimitive || t.IsEnum || t.IsPointer || t == typeof(decimal)) return false;
                if (!t.IsValueType) return true;
                if (holds.TryGetValue(t, out bool h)) return h;
                holds[t] = false;
                return holds[t] = Native(t) || FieldsOf(t).Length > 0;
            }

            static bool Native(Type t) => t.IsGenericType && (t.Namespace == "Unity.Collections" || t.Namespace == "Unity.Collections.LowLevel.Unsafe" || t.GetGenericTypeDefinition() == typeof(BlobAssetReference<>));

            FieldInfo[] FieldsOf(Type t)
            {
                if (fields.TryGetValue(t, out var list)) return list;
                var all = new List<FieldInfo>();
                for (var b = t; b != null && b != typeof(object) && b != typeof(ValueType) && b != typeof(MonoBehaviour) && b != typeof(ComponentSystemBase); b = b.BaseType)
                    foreach (var f in b.GetFields(Own)) if (Holds(f.FieldType)) all.Add(f);
                return fields[t] = all.ToArray();
            }

            void Add(object v, string path)
            {
                if (v == null) return;
                var t = v.GetType();
                if (!t.IsValueType && !seen.Add(v)) return;
                open.Enqueue((v, path));
            }

            static long SizeOf(Type t)
            {
                if (!t.IsValueType) return IntPtr.Size;
                try { return UnsafeUtility.SizeOf(t); }
                catch (Exception) { return 16; }
            }

            void Visit(object v, string path)
            {
                var t = v.GetType();
                if (v is string s) { rows.Add(("managed", path, 2L * s.Length + 22)); return; }
                if (v is GraphicsBuffer g) { if (g.IsValid() && !meshBuffers.Contains(g.GetNativeBufferPtr())) rows.Add(("gpu", "buffer " + path, (long)g.count * g.stride)); return; }
                if (v is ComputeBuffer c) { if (c.IsValid()) rows.Add(("gpu", "buffer " + path, (long)c.count * c.stride)); return; }
                if (v is Texture x) { if (x != null) AddTexture(x, path); return; }
                if (v is Mesh m) { if (m != null) AddMesh(m, path); return; }
                if (v is Array a)
                {
                    var e = t.GetElementType();
                    rows.Add(("managed", path, a.LongLength * SizeOf(e)));
                    if (Holds(e)) foreach (var item in a) Add(item, path + "[]");
                    return;
                }
                if (Native(t)) { NativeRow(v, t, path); return; }
                if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>) && t.GetField("_items", Own)?.GetValue(v) is Array held)
                {
                    var e = held.GetType().GetElementType();
                    if (!seen.Add(held)) return;
                    rows.Add(("managed", path + "._items", held.LongLength * SizeOf(e)));
                    if (Holds(e)) foreach (var item in (System.Collections.IList)v) Add(item, path + "._items[]");
                    return;
                }
                if (v is UnityEngine.Object && !(v is MonoBehaviour) || v is Delegate || v is Type || v is MemberInfo) return;
                if (!t.IsValueType && !Walked(t)) return;
                foreach (var f in FieldsOf(t)) Add(Read(f, v), $"{path}.{Clean(f.Name)}");
            }

            static unsafe long PointerIn(FieldInfo f, object v) => f?.GetValue(v) is Pointer p ? (long)System.Reflection.Pointer.Unbox(p) : 0;

            static bool Alive(object v, Type t)
            {
                var f = t.GetField("m_Safety", Own);
                if (f == null) return true;
                try { AtomicSafetyHandle.CheckExistsAndThrow((AtomicSafetyHandle)f.GetValue(v)); return true; }
                catch (Exception) { return false; }
            }

            unsafe void NativeRow(object v, Type t, string path)
            {
                var args = t.GetGenericArguments();
                if (t.GetGenericTypeDefinition() == typeof(BlobAssetReference<>))
                {
                    var data = t.GetField("m_data", Own);
                    long at = PointerIn(data?.FieldType.GetField("m_Ptr", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic), data?.GetValue(v));
                    if (at == 0 || *(long*)(at - 32) is var mark && mark != at && mark != ~at || !pointers.Add(at)) return;
                    long whole = *(int*)(at - 24), named = 0;
                    foreach (var f in args[0].GetFields(Own))
                    {
                        if (!f.FieldType.IsGenericType || f.FieldType.GetGenericTypeDefinition() != typeof(BlobArray<>)) continue;
                        long bytes = *(int*)(at + UnsafeUtility.GetFieldOffset(f) + 4) * SizeOf(f.FieldType.GetGenericArguments()[0]);
                        rows.Add(("native", $"blob {Name(args[0])}.{f.Name}", bytes));
                        named += bytes;
                    }
                    rows.Add(("native", $"blob {Name(args[0])} rest", whole - named));
                    return;
                }
                if (!Alive(v, t)) return;
                try
                {
                    var buffer = t.GetField("m_Buffer", Own) ?? t.GetField("m_ListData", Own) ?? t.GetField("Ptr", Own) ?? t.GetField("m_Data", Own);
                    long at = PointerIn(buffer, v);
                    if (buffer != null && (at == 0 || !pointers.Add(at))) return;
                    if (t.GetProperty("IsCreated")?.GetValue(v) is false) return;
                    var count = t.GetProperty("Capacity") ?? t.GetProperty("Length") ?? t.GetProperty("Count");
                    if (count == null) return;
                    long n = Convert.ToInt64(count.GetValue(v), CultureInfo.InvariantCulture);
                    rows.Add(("native", path, n * args.Sum(SizeOf)));
                }
                catch (Exception) { skipped++; }
            }

            static bool Asset(UnityEngine.Object o, out string path)
            {
                path = AssetDatabase.GetAssetPath(o);
                return !string.IsNullOrEmpty(path);
            }

            static string Label(UnityEngine.Object o, string path) => string.IsNullOrEmpty(o.name) ? path : $"{Regex.Replace(o.name, "[0-9]+", "#")} ({path})";

            void AddTexture(Texture x, string path)
            {
                if (!assets.Add(x)) return;
                int slices = x is Texture3D v ? v.depth : x is Texture2DArray a ? a.depth : x is RenderTexture d ? Math.Max(1, d.volumeDepth) : x is Cubemap ? 6 : 1;
                int samples = x is RenderTexture r ? Math.Max(1, r.antiAliasing) : 1;
                if (x is RenderTexture made && !made.IsCreated()) return;
                long bytes = 0;
                for (int m = 0; m < Math.Max(1, x.mipmapCount); m++)
                {
                    int w = Math.Max(1, x.width >> m), h = Math.Max(1, x.height >> m);
                    if (x.graphicsFormat != GraphicsFormat.None) bytes += GraphicsFormatUtility.ComputeMipmapSize(w, h, x.graphicsFormat);
                    if (x is RenderTexture z && z.depthStencilFormat != GraphicsFormat.None) bytes += GraphicsFormatUtility.ComputeMipmapSize(w, h, z.depthStencilFormat);
                }
                bytes *= slices * samples;
                rows.Add(("gpu", $"texture {Label(x, path)}", bytes));
                if (x.isReadable && !(x is RenderTexture)) rows.Add(("native", $"readable copy of texture {Label(x, path)}", bytes));
                rows.Add(("beyond", $"texture {Label(x, path)}", Profiler.GetRuntimeMemorySizeLong(x) - (x.isReadable && !(x is RenderTexture) ? 2 : 1) * bytes));
            }

            void AddMesh(Mesh m, string path)
            {
                if (!assets.Add(m)) return;
                long bytes = 0;
                for (int s = 0; s < m.vertexBufferCount; s++) bytes += (long)m.GetVertexBufferStride(s) * m.vertexCount;
                if (m.vertexCount > 0) using (var indices = m.GetIndexBuffer()) if (indices != null) bytes += (long)indices.count * indices.stride;
                rows.Add(("gpu", $"mesh {Label(m, path)}", bytes));
                if (m.isReadable) rows.Add(("native", $"readable copy of mesh {Label(m, path)}", bytes));
                rows.Add(("beyond", $"mesh {Label(m, path)}", Profiler.GetRuntimeMemorySizeLong(m) - (m.isReadable ? 2 : 1) * bytes));
            }

            void Remaining()
            {
                foreach (var x in Resources.FindObjectsOfTypeAll<Texture>())
                {
                    if (assets.Contains(x)) continue;
                    bool asset = Asset(x, out string at);
                    if (asset && !at.StartsWith("Assets/", StringComparison.Ordinal)) continue;
                    AddTexture(x, asset ? at : "no owner found");
                }
                foreach (var m in Resources.FindObjectsOfTypeAll<Mesh>())
                    if (!assets.Contains(m) && !Asset(m, out _)) AddMesh(m, "no owner found");
            }
        }
    }
}
