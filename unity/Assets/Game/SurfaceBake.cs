using System.Collections.Generic;
using System.Threading;
using Stabby.Viewer;
using Stabby.World;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace Stabby.Game
{
    public static class SurfaceBake
    {
        public readonly unsafe struct Pixels
        {
            readonly uint* data;
            public readonly int Length;

            Pixels(uint* data, int length) { this.data = data; Length = length; }

            public static Pixels Alloc(int length) => new Pixels((uint*)UnsafeUtility.Malloc((long)length * sizeof(uint), 64, Allocator.Persistent), length);

            public bool IsCreated => data != null;

            public System.Span<uint> Span => new System.Span<uint>(data, Length);

            public void Free() { if (data != null) UnsafeUtility.Free(data, Allocator.Persistent); }

            public NativeArray<uint> View()
            {
                var a = NativeArrayUnsafeUtility.ConvertExistingDataToNativeArray<uint>(data, Length, Allocator.None);
#if ENABLE_UNITY_COLLECTIONS_CHECKS
                NativeArrayUnsafeUtility.SetAtomicSafetyHandle(ref a, AtomicSafetyHandle.GetTempMemoryHandle());
#endif
                return a;
            }
        }

        sealed class Entry
        {
            public SurfaceTexture Of;
            public string Global => Of.Name;
            public int Size => Of.Size;
            public int Slices => Of.Slices;
            public Pixels Pixels;
            public volatile bool Ready;
            public Texture Texture;
            public RenderTexture Target;
            public Texture2D Stage;
            public int Slice, Mip, Offset;
        }

        static readonly List<Entry> entries = new();
        static readonly System.Diagnostics.Stopwatch clock = new();
        static Thread worker;
        static volatile bool cancel;
        static volatile System.Exception failure;
        static bool started, reported;
        static string how;
        static double uploadMs;
        static int uploadFrames, copies, expected;
        static long bytes;

        public static bool Enabled => System.Environment.GetEnvironmentVariable("STABBY_SURFACE_BAKE") != "0";

        static void For(int count, System.Action<int> body)
        {
            int next = -1;
            System.Exception error = null;
            void Loop()
            {
                try
                {
                    for (int i; !cancel && (i = Interlocked.Increment(ref next)) < count;) body(i);
                }
                catch (System.Exception ex) { error = ex; cancel = true; }
            }
            var helpers = new Thread[Mathf.Max(0, System.Environment.ProcessorCount - 2)];
            for (int k = 0; k < helpers.Length; k++)
            {
                helpers[k] = new Thread(Loop) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal, Name = "surface bake" };
                helpers[k].Start();
            }
            Loop();
            foreach (var h in helpers) h.Join();
            if (error != null) throw error;
        }

        static void Run(IReadOnlyList<SurfaceTexture> all, bool save)
        {
            PixelSpan Span(int i) => () => entries[i].Pixels.Span;
            try
            {
                if (MapFile.LoadTextures(all, Span)) how = $"read in {clock.Elapsed.TotalMilliseconds:F0} ms";
                else
                {
                    Thread.CurrentThread.Priority = System.Threading.ThreadPriority.BelowNormal;
                    foreach (var e in entries)
                    {
                        if (cancel) return;
                        var scratch = e.Of.Scratch > 0 ? Pixels.Alloc(e.Of.Scratch) : default;
                        try { e.Of.Fill(() => e.Pixels.Span, () => scratch.Span, For); }
                        finally { scratch.Free(); }
                        how = $"computed in {clock.Elapsed.TotalMilliseconds:F0} ms";
                        e.Ready = !cancel && !save;
                    }
                    if (save && !cancel) MapFile.SaveTextures(all, Span);
                }
                foreach (var e in entries) e.Ready = !cancel;
            }
            catch (System.Exception ex) { failure = ex; }
        }

        public static void Tick()
        {
            if (!started)
            {
                started = true;
                if (!Enabled) return;
                var lib = ContentFiles.Materials(ContentFiles.MaterialsPath);
                RockBake.Register(lib);
                StoneBake.Register(lib);
                clock.Restart();
                var all = SurfaceTextures.All(lib);
                foreach (var t in all) entries.Add(new Entry { Of = t, Pixels = Pixels.Alloc(t.Length) });
                bool save = Application.isEditor;
                cancel = false;
                failure = null;
                worker = new Thread(() => Run(all, save)) { IsBackground = true, Name = "surface bake" };
                worker.Start();
                return;
            }
            if (reported || entries.Count == 0) return;
            if (failure != null)
            {
                reported = true;
                Debug.LogException(failure);
                return;
            }
            bool pending = false, worked = false;
            var budget = new FrameBudget(FrameBudget.SurfaceUploadBytes);
            foreach (var e in entries)
            {
                if (e.Texture != null) continue;
                if (!e.Ready) { pending = true; continue; }
                if (!worked) { worked = true; uploadFrames++; }
                var t0 = clock.Elapsed.TotalMilliseconds;
                bool done = e.Slices > 0 ? UploadArray(e, ref budget) : Upload(e);
                uploadMs += clock.Elapsed.TotalMilliseconds - t0;
                if (!done) { pending = true; continue; }
                e.Pixels.Free();
                e.Pixels = default;
                Shader.SetGlobalTexture(e.Global, e.Texture);
                bytes += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(e.Texture);
            }
            if (pending) return;
            reported = true;
            worker = null;
            Shader.SetGlobalFloat("_StabbySurfaceBaked", 1);
            GameStatus.Lines["surface bake"] = $"surface bake {entries.Count} textures {how}, ready {clock.Elapsed.TotalMilliseconds:F1} ms after start (main-thread upload {uploadMs:F1} ms over {uploadFrames} frames, {copies}/{expected} slice mips), {bytes / (1024.0 * 1024.0):F2} MB";
        }

        static bool Upload(Entry e)
        {
            var t = new Texture2D(e.Size, e.Size, TextureFormat.RGBA32, true, true) { name = e.Global, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontSave };
            t.SetPixelData(e.Pixels.View(), 0);
            t.Apply(true, true);
            e.Texture = t;
            return true;
        }

        static bool UploadArray(Entry e, ref FrameBudget budget)
        {
            const GraphicsFormat format = GraphicsFormat.R8G8B8A8_UNorm;
            int mips = 0;
            for (int n = e.Size; n >= 1; n /= 2) mips++;
            if (e.Target == null)
            {
                var d = new RenderTextureDescriptor(e.Size, e.Size, format, GraphicsFormat.None) { dimension = UnityEngine.Rendering.TextureDimension.Tex2DArray, volumeDepth = e.Slices, useMipMap = true, autoGenerateMips = false, mipCount = mips, msaaSamples = 1 };
                e.Target = new RenderTexture(d) { name = e.Global, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontSave };
                e.Target.Create();
                expected += e.Slices * mips;
                return false;
            }
            var pixels = e.Pixels.View();
            while (e.Slice < e.Slices)
            {
                int n = Mathf.Max(1, e.Size >> e.Mip);
                if (!budget.Take(n * n * 4)) return false;
                if (e.Stage == null) e.Stage = new Texture2D(n, n, format, TextureCreationFlags.DontInitializePixels) { name = e.Global + " stage", hideFlags = HideFlags.DontSave };
                else if (e.Stage.width != n) e.Stage.Reinitialize(n, n, format, false);
                e.Stage.SetPixelData(pixels, 0, e.Offset);
                e.Stage.Apply(false, false);
                Graphics.CopyTexture(e.Stage, 0, 0, e.Target, e.Slice, e.Mip);
                copies++;
                e.Offset += n * n;
                if (++e.Mip >= mips) { e.Mip = 0; e.Slice++; }
            }
            Object.Destroy(e.Stage);
            e.Stage = null;
            e.Texture = e.Target;
            e.Target = null;
            return true;
        }

        public static void Teardown()
        {
            cancel = true;
            worker?.Join();
            worker = null;
            foreach (var e in entries)
            {
                e.Pixels.Free();
                e.Pixels = default;
                if (e.Texture != null) Object.Destroy(e.Texture);
                if (e.Target != null) Object.Destroy(e.Target);
                if (e.Stage != null) Object.Destroy(e.Stage);
            }
            entries.Clear();
            Shader.SetGlobalFloat("_StabbySurfaceBaked", 0);
            started = reported = false;
            uploadMs = 0;
            uploadFrames = copies = expected = 0;
            bytes = 0;
        }
    }
}
