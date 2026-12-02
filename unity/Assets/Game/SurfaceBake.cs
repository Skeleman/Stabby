using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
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
            public Fill Fill;
            public NativeArray<Color32> Pixels;
            public JobHandle Job;
            public Texture2D Texture;
        }

        static readonly List<Entry> entries = new();
        static readonly System.Action[] Clients = { CragBake.Register };
        static readonly System.Diagnostics.Stopwatch clock = new();
        static bool started, reported;
        static double uploadMs;
        static long bytes;

        public static bool Enabled => System.Environment.GetEnvironmentVariable("STABBY_SURFACE_BAKE") == "1";

        public static void Register(string global, int size, Fill fill) => entries.Add(new Entry { Global = global, Size = size, Fill = fill });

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
                e.Texture = new Texture2D(e.Size, e.Size, TextureFormat.RGBA32, true, true) { name = e.Global, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontSave };
                e.Texture.SetPixelData(e.Pixels, 0);
                e.Texture.Apply(true, true);
                e.Pixels.Dispose();
                Shader.SetGlobalTexture(e.Global, e.Texture);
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
                if (e.Texture != null) Object.Destroy(e.Texture);
            }
            entries.Clear();
            started = reported = false;
            uploadMs = 0;
            bytes = 0;
        }
    }

    public static class CragBake
    {
        public const int Size = 512;
        public const float TileM = 64f;

        public static void Register() => SurfaceBake.Register("_StabbyCragTex", Size, Schedule);

        static JobHandle Schedule(NativeArray<Color32> pixels, int size)
        {
            var field = new NativeArray<float4>(size * size, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            var h = new CragFieldJob { Size = size, Field = field }.Schedule(size * size, 64);
            h = new CragPackJob { Size = size, Field = field, Pixels = pixels }.Schedule(size * size, 64, h);
            return field.Dispose(h);
        }
    }

    [BurstCompile]
    struct CragFieldJob : IJobParallelFor
    {
        public int Size;
        [WriteOnly] public NativeArray<float4> Field;

        static uint Hash(int2 c, uint salt)
        {
            uint h = (uint)c.x * 0x8da6b343u ^ (uint)c.y * 0xd8163841u ^ salt * 0xcb1ab31fu;
            h ^= h >> 16; h *= 0x7feb352du; h ^= h >> 15; h *= 0x846ca68bu; h ^= h >> 16;
            return h;
        }

        static float Hash01(int2 c, uint salt) => Hash(c, salt) * (1f / 4294967296f);

        static float2 Grad(int2 c, int2 period, uint salt)
        {
            c = ((c % period) + period) % period;
            uint h = Hash(c, salt);
            return new float2(h & 0xffffu, h >> 16) * (2f / 65535f) - 1f;
        }

        static float Noise(float2 p, int2 period, uint salt)
        {
            float2 fl = math.floor(p), f = p - fl;
            int2 i = (int2)fl;
            float2 u = f * f * f * (f * (f * 6 - 15) + 10);
            float a = math.dot(Grad(i, period, salt), f);
            float b = math.dot(Grad(i + new int2(1, 0), period, salt), f - new float2(1, 0));
            float c = math.dot(Grad(i + new int2(0, 1), period, salt), f - new float2(0, 1));
            float d = math.dot(Grad(i + 1, period, salt), f - 1);
            return a + (b - a) * u.x + (c - a) * u.y + (a - b - c + d) * u.x * u.y;
        }

        static float N(float2 t, int cu, int cy, uint salt) => Noise(t * new float2(cu, cy), new int2(cu, cy), salt);

        static float Cell(float2 t, float2 warp, int cu, int cy, uint salt, float edge, out float tone)
        {
            float2 p = t * new float2(cu, cy) + warp;
            float2 c = math.floor(p), e = math.min(p - c, 1 - p + c);
            int2 i = (int2)c;
            i = ((i % new int2(cu, cy)) + new int2(cu, cy)) % new int2(cu, cy);
            float k = math.smoothstep(0, edge, math.min(e.x, e.y));
            float2 tilt = new float2(Hash01(i, salt), Hash01(i, salt + 1)) - 0.5f;
            tone = k * (Hash01(i, salt + 2) - 0.5f);
            return k * math.dot(tilt, (p - c - 0.5f) * TileCell(cu, cy));
        }

        static float2 TileCell(int cu, int cy) => new float2(CragBake.TileM / cu, CragBake.TileM / cy);

        public void Execute(int idx)
        {
            float2 t = new float2(idx % Size, idx / Size) / Size;
            float b1 = N(t, 4, 1, 61), b2 = N(t, 10, 2, 17), fl = N(t, 38, 6, 33);
            float fw = N(t, 19, 16, 27);
            float a1 = math.sqrt(b1 * b1 + 0.0064f), a2 = math.sqrt(b2 * b2 + 0.0036f);
            float h = 5.0f * (a1 - 0.35f) + 1.7f * (a2 - 0.35f) + 0.22f * fl;
            float gully = (1 - math.smoothstep(0.02f, 0.3f, math.abs(b1))) + 0.6f * (1 - math.smoothstep(0.02f, 0.25f, math.abs(b2)));
            h += 0.6f * Cell(t, new float2(0.35f * b2 + 0.3f * fw, 0.35f * fl + 0.3f * fw), 7, 5, 41, 0.3f, out float t1);
            h += 0.25f * Cell(t, new float2(0.3f * fl + 0.15f * fw, 0.3f * b2 + 0.15f * fw), 25, 20, 47, 0.25f, out float t2);
            float sw = N(t, 12, 8, 81);
            float2 ts = t + new float2(1.1f * sw / CragBake.TileM, 0);
            float sa = 0.45f * N(ts, 27, 8, 13) + 0.5f * N(ts, 10, 3, 29) + 0.35f * gully;
            float s = math.saturate((sa - 0.1f) / 0.65f);
            float brk = math.smoothstep(-0.35f, 0.3f, N(t, 21, 15, 45));
            float lf = math.frac(t.y * 10 + 0.3f * b2);
            float band = math.lerp(0.35f, 1, lf * lf * math.smoothstep(1, 0.84f, lf)) * brk;
            float streak = s * s * (3 - 2 * s) * band;
            h -= 0.07f * streak;
            float cav = math.saturate(0.6f * gully - 0.15f * h);
            Field[idx] = new float4(h, cav, streak, 0.1f * t1 + 0.05f * t2);
        }
    }

    [BurstCompile]
    struct CragPackJob : IJobParallelFor
    {
        public int Size;
        [ReadOnly] public NativeArray<float4> Field;
        [WriteOnly] public NativeArray<Color32> Pixels;

        public void Execute(int idx)
        {
            int x = idx % Size, y = idx / Size, m = Size - 1;
            float texel = CragBake.TileM / Size;
            float gx = (Field[((x + 1) & m) + y * Size].x - Field[((x + m) & m) + y * Size].x) / (2 * texel);
            float gy = (Field[x + ((y + 1) & m) * Size].x - Field[x + ((y + m) & m) * Size].x) / (2 * texel);
            var f = Field[idx];
            Pixels[idx] = new Color32(Byte(0.5f + gx * 0.125f), Byte(0.5f + gy * 0.125f), Byte(f.y), Byte(f.z));
        }

        static byte Byte(float v) => (byte)math.clamp((int)math.round(v * 255), 0, 255);
    }
}
