using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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

        static readonly System.Diagnostics.Stopwatch clock = new();
        static Entry[] entries = { };
        static Task<Entry[]> filling;
        static CancellationTokenSource stop;
        static volatile System.Exception failure;
        static bool started, reported;
        static string how;
        static volatile int computed = -1;
        static double uploadMs;
        static int uploadFrames, copies, expected;
        static long bytes;

        public static bool Enabled => System.Environment.GetEnvironmentVariable("STABBY_SURFACE_BAKE") != "0";

        static async Task<Entry[]> Fill(MaterialLibrary lib, Entry[] all, bool save, CancellationToken cancel)
        {
            var textures = all.Select(e => e.Of).ToArray();
            var shared = SurfaceTextures.Shared(lib);
            PixelSpan Span(int i) => () => all[i].Pixels.Span;
            PixelSpan Made(SurfaceTexture t) { var p = SurfaceTextures.Compute(t); return () => p; }
            try
            {
                if (MapFile.LoadTextures(textures, Span)) Took("read", cancel);
                else if (!cancel.IsCancellationRequested)
                {
                    computed = 0;
                    await Workers.RunLast("surface bake", () =>
                    {
                        Compute(all, save, cancel);
                        if (save && !cancel.IsCancellationRequested) MapFile.SaveTextures(textures.Concat(shared).ToList(), i => i < all.Length ? Span(i) : Made(shared[i - all.Length]));
                    });
                }
                foreach (var e in all) e.Ready = !cancel.IsCancellationRequested;
            }
            catch (System.Exception ex) { if (!cancel.IsCancellationRequested) failure = ex; }
            return all;
        }

        static void Took(string what, CancellationToken cancel)
        {
            if (!cancel.IsCancellationRequested) how = $"{what} in {clock.Elapsed.TotalMilliseconds:F0} ms";
        }

        static void Compute(Entry[] all, bool save, CancellationToken cancel)
        {
            void Rows(int count, System.Action<int> row) => Workers.For(0, count, (i, loop) =>
            {
                if (cancel.IsCancellationRequested) loop.Stop();
                else row(i);
            });
            foreach (var e in all)
            {
                if (cancel.IsCancellationRequested) return;
                var scratch = e.Of.Scratch > 0 ? Pixels.Alloc(e.Of.Scratch) : default;
                try { e.Of.Fill(() => e.Pixels.Span, () => scratch.Span, Rows); }
                finally { scratch.Free(); }
                Took("computed", cancel);
                if (!cancel.IsCancellationRequested) computed++;
                e.Ready = !cancel.IsCancellationRequested && !save;
            }
        }

        static string Status() => $"surface bake not ready {clock.Elapsed.TotalSeconds:F1} s after start, {(computed < 0 ? "file not read yet" : $"no current file, {computed} of {entries.Length} textures computed")}";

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
                var all = entries = SurfaceTextures.Ground(lib).Select(t => new Entry { Of = t, Pixels = Pixels.Alloc(t.Length) }).ToArray();
                bool save = Application.isEditor;
                failure = null;
                stop = new CancellationTokenSource();
                var cancel = stop.Token;
                filling = Workers.Run("ground textures", () => Fill(lib, all, save, cancel));
                GameStatus.Live["surface bake"] = Status;
                return;
            }
            if (reported || entries.Length == 0) return;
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
            filling = null;
            Shader.SetGlobalFloat("_StabbySurfaceBaked", 1);
            GameStatus.Live.Remove("surface bake");
            GameStatus.Lines["surface bake"] = $"surface bake {entries.Length} textures {how}, ready {clock.Elapsed.TotalMilliseconds:F1} ms after start (main-thread upload {uploadMs:F1} ms over {uploadFrames} frames, {copies}/{expected} slice mips), {bytes / (1024.0 * 1024.0):F2} MB";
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

        public static (Pixels Pixels, string How) ReadLeaves()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var leaves = SurfaceTextures.Leaves();
            var p = Pixels.Alloc(leaves.Length);
            try { return (p, $"{(MapFile.ReadOrComputeTextures(new[] { leaves }, _ => () => p.Span) ? "read" : "no current file, computed")} in {sw.ElapsedMilliseconds} ms"); }
            catch { p.Free(); throw; }
        }

        public static Texture2D UploadLeaves((Pixels Pixels, string How) leaves)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var t = new Texture2D(LeafAtlas.Size, LeafAtlas.Size, TextureFormat.RGBA32, true, true) { name = "Stabby leaf atlas", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            var pixels = leaves.Pixels.View();
            for (int m = 0, at = 0; m < t.mipmapCount; at += (LeafAtlas.Size >> m) * (LeafAtlas.Size >> m), m++) t.SetPixelData(pixels, m, at);
            t.Apply(false, true);
            leaves.Pixels.Free();
            GameStatus.Lines["leaf atlas"] = $"leaf atlas {leaves.How}, main-thread upload {sw.Elapsed.TotalMilliseconds:F1} ms";
            return t;
        }

        public static void Teardown()
        {
            stop?.Cancel();
            Owned.Release(filling, all => { foreach (var e in all) e.Pixels.Free(); });
            filling = null;
            foreach (var e in entries)
            {
                if (e.Texture != null) Object.Destroy(e.Texture);
                if (e.Target != null) Object.Destroy(e.Target);
                if (e.Stage != null) Object.Destroy(e.Stage);
            }
            entries = new Entry[0];
            Shader.SetGlobalFloat("_StabbySurfaceBaked", 0);
            GameStatus.Live.Remove("surface bake");
            started = reported = false;
            computed = -1;
            uploadMs = 0;
            uploadFrames = copies = expected = 0;
            bytes = 0;
        }
    }
}
