using System.Collections.Generic;
using Unity.Burst;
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
            public int Size;
            public bool Mips;
            public string Keyword;
            public Fill Fill;
            public NativeArray<Color32> Pixels;
            public JobHandle Job;
            public Texture2D Texture;
        }

        static readonly List<Entry> entries = new();
        static readonly System.Action[] Clients = { HashBake.Register };
        static readonly System.Diagnostics.Stopwatch clock = new();
        static bool started, reported;
        static double uploadMs;
        static long bytes;

        public static bool Enabled => System.Environment.GetEnvironmentVariable("STABBY_SURFACE_BAKE") != "0";

        public static void Register(string global, int size, Fill fill, bool mips = true, string keyword = null) => entries.Add(new Entry { Global = global, Size = size, Fill = fill, Mips = mips, Keyword = keyword });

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
                    e.Pixels = new NativeArray<Color32>(e.Size * e.Size, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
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
                e.Texture = new Texture2D(e.Size, e.Size, TextureFormat.RGBA32, e.Mips, true) { name = e.Global, wrapMode = TextureWrapMode.Repeat, filterMode = e.Mips ? FilterMode.Trilinear : FilterMode.Point, hideFlags = HideFlags.DontSave };
                e.Texture.SetPixelData(e.Pixels, 0);
                e.Texture.Apply(e.Mips, true);
                e.Pixels.Dispose();
                Shader.SetGlobalTexture(e.Global, e.Texture);
                if (e.Keyword != null) Shader.EnableKeyword(e.Keyword);
                bytes += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(e.Texture);
                uploadMs += clock.Elapsed.TotalMilliseconds - t0;
            }
            if (pending) return;
            reported = true;
            GameStatus.Lines["surface bake"] = $"surface bake {entries.Count} textures ready {clock.Elapsed.TotalMilliseconds:F1} ms after start (main-thread upload {uploadMs:F1} ms), {bytes / (1024.0 * 1024.0):F2} MB";
        }

        public static void Teardown()
        {
            foreach (var e in entries)
            {
                JobPoll.Teardown(e.Job);
                if (e.Pixels.IsCreated) e.Pixels.Dispose();
                if (e.Keyword != null) Shader.DisableKeyword(e.Keyword);
                if (e.Texture != null) Object.Destroy(e.Texture);
            }
            entries.Clear();
            started = reported = false;
            uploadMs = 0;
            bytes = 0;
        }
    }

    static class HashBake
    {
        public const int Size = 256;

        public static void Register() => SurfaceBake.Register("_StabbyHash", Size, Schedule, false, "STABBY_SURFACE_BAKE");

        static JobHandle Schedule(NativeArray<Color32> pixels, int size) => new HashJob { Size = size, Pixels = pixels }.Schedule(size * size, 256);
    }

    [BurstCompile]
    struct HashJob : IJobParallelFor
    {
        public int Size;
        [WriteOnly] public NativeArray<Color32> Pixels;

        static uint Hash(uint x, uint y, uint z)
        {
            uint h = x * 0x8da6b343u ^ y * 0xd8163841u ^ z * 0xcb1ab31fu;
            h ^= h >> 15; h *= 0x2c1b3c6du;
            h ^= h >> 12; h *= 0x297a2d39u;
            h ^= h >> 15;
            return h;
        }

        public void Execute(int i)
        {
            int m = Size - 1;
            uint x = (uint)(i % Size), y = (uint)(i / Size);
            uint g = Hash(x, y, 1);
            Pixels[i] = new Color32((byte)(Hash(x, y, 0) >> 24), (byte)(Hash((uint)(((int)x + 37) & m), (uint)(((int)y + 17) & m), 0) >> 24), (byte)(g & 255), (byte)(g >> 24));
        }
    }
}
