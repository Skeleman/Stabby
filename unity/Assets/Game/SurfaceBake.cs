using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace Stabby.Game
{
    public static class SurfaceBake
    {
        public delegate JobHandle Fill(NativeArray<Color32> pixels, int size);

        sealed class Entry
        {
            public string Global;
            public int Size, Slices;
            public Fill Fill;
            public NativeArray<Color32> Pixels;
            public JobHandle Job;
            public Texture Texture;
        }

        static readonly List<Entry> entries = new();
        static readonly System.Action[] Clients = { RockBake.Register, StoneBake.Register };
        static readonly System.Diagnostics.Stopwatch clock = new();
        static bool started, reported;
        static double uploadMs;
        static long bytes;

        public static bool Enabled => System.Environment.GetEnvironmentVariable("STABBY_SURFACE_BAKE") != "0";

        public static void Register(string global, int size, Fill fill) => entries.Add(new Entry { Global = global, Size = size, Fill = fill });

        public static void RegisterArray(string global, int size, int slices, Fill fill) => entries.Add(new Entry { Global = global, Size = size, Slices = slices, Fill = fill });

        public static void Tick()
        {
            if (!started)
            {
                started = true;
                if (!Enabled) return;
                foreach (var c in Clients) c();
                clock.Restart();
                foreach (var e in entries)
                {
                    e.Pixels = new NativeArray<Color32>(e.Slices > 0 ? e.Slices * Stabby.World.RockPatterns.ChainLength(e.Size) : e.Size * e.Size, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                    e.Job = e.Fill(e.Pixels, e.Size);
                }
                return;
            }
            if (reported || entries.Count == 0) return;
            bool pending = false;
            foreach (var e in entries)
            {
                if (e.Texture != null) continue;
                if (!JobPoll.Done(e.Job)) { pending = true; continue; }
                var t0 = clock.Elapsed.TotalMilliseconds;
                e.Texture = e.Slices > 0 ? UploadArray(e) : Upload(e);
                e.Pixels.Dispose();
                Shader.SetGlobalTexture(e.Global, e.Texture);
                bytes += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(e.Texture);
                uploadMs += clock.Elapsed.TotalMilliseconds - t0;
            }
            if (pending) return;
            reported = true;
            Shader.SetGlobalFloat("_StabbySurfaceBaked", 1);
            GameStatus.Lines["surface bake"] = $"surface bake {entries.Count} textures ready {clock.Elapsed.TotalMilliseconds:F1} ms after start (main-thread upload {uploadMs:F1} ms), {bytes / (1024.0 * 1024.0):F2} MB";
        }

        static Texture Upload(Entry e)
        {
            var t = new Texture2D(e.Size, e.Size, TextureFormat.RGBA32, true, true) { name = e.Global, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontSave };
            t.SetPixelData(e.Pixels, 0);
            t.Apply(true, true);
            return t;
        }

        static Texture UploadArray(Entry e)
        {
            var t = new Texture2DArray(e.Size, e.Size, e.Slices, TextureFormat.RGBA32, true, true) { name = e.Global, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontSave };
            for (int s = 0, o = 0; s < e.Slices; s++)
                for (int m = 0, n = e.Size; n >= 1; m++, n /= 2)
                {
                    t.SetPixelData(e.Pixels, m, s, o);
                    o += n * n;
                }
            t.Apply(false, true);
            return t;
        }

        public static void Teardown()
        {
            foreach (var e in entries)
            {
                JobPoll.Teardown(e.Job);
                if (e.Pixels.IsCreated) e.Pixels.Dispose();
                if (e.Texture != null) Object.Destroy(e.Texture);
            }
            entries.Clear();
            Shader.SetGlobalFloat("_StabbySurfaceBaked", 0);
            started = reported = false;
            uploadMs = 0;
            bytes = 0;
        }
    }
}
