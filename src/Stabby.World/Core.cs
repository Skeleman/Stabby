using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public struct Rng
    {
        ulong state;

        public Rng(ulong seed) { state = seed; }

        public static Rng Stream(ulong worldSeed, string name)
        {
            ulong h = 14695981039346656037UL;
            foreach (char c in name) { h ^= c; h *= 1099511628211UL; }
            return new Rng(Mix(worldSeed ^ Mix(h)));
        }

        public static ulong Mix(ulong z)
        {
            z += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        public ulong NextU64()
        {
            state += 0x9E3779B97F4A7C15UL;
            ulong z = state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        public float NextFloat() => (NextU64() >> 40) * (1f / 16777216f);
        public float Range(float a, float b) => a + (b - a) * NextFloat();
        public int Range(int a, int b) => a + (int)(NextU64() % (ulong)(b - a));
        public uint NextU32() => (uint)(NextU64() >> 32);
    }

    public static class Noise
    {
        static ReadOnlySpan<float> GX => new float[] { 1, -1, 0, 0, 0.70710678f, -0.70710678f, 0.70710678f, -0.70710678f };
        static ReadOnlySpan<float> GY => new float[] { 0, 0, 1, -1, 0.70710678f, 0.70710678f, -0.70710678f, -0.70710678f };

        public static uint Hash(uint seed, int x, int y)
        {
            uint h = seed ^ ((uint)x * 0x9E3779B1u) ^ ((uint)y * 0x85EBCA77u);
            h ^= h >> 16; h *= 0x7FEB352Du;
            h ^= h >> 15; h *= 0x846CA68Bu;
            h ^= h >> 16;
            return h;
        }

        static float Fade(float t) => t * t * t * (t * (t * 6 - 15) + 10);

        static float Dot(uint h, float dx, float dy)
        {
            h ^= h >> 16; h *= 0x7FEB352Du;
            h ^= h >> 15; h *= 0x846CA68Bu;
            int g = (int)((h ^ (h >> 16)) & 7);
            return GX[g] * dx + GY[g] * dy;
        }

        public static float Gradient(uint seed, float x, float y)
        {
            int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
            float fx = x - x0, fy = y - y0;
            float u = Fade(fx), v = Fade(fy);
            uint hx0 = (uint)x0 * 0x9E3779B1u, hx1 = hx0 + 0x9E3779B1u;
            uint hy0 = seed ^ ((uint)y0 * 0x85EBCA77u), hy1 = seed ^ ((uint)y0 * 0x85EBCA77u + 0x85EBCA77u);
            float a = Dot(hy0 ^ hx0, fx, fy);
            float b = Dot(hy0 ^ hx1, fx - 1, fy);
            float c = Dot(hy1 ^ hx0, fx, fy - 1);
            float d = Dot(hy1 ^ hx1, fx - 1, fy - 1);
            float ab = a + (b - a) * u, cd = c + (d - c) * u;
            return (ab + (cd - ab) * v) * 1.4f;
        }

        public static float Fbm(uint seed, float x, float y, int octaves, float gain = 0.5f)
        {
            float sum = 0, amp = 1, norm = 0;
            for (int i = 0; i < octaves; i++)
            {
                sum += amp * Gradient(seed + (uint)i * 101u, x, y);
                norm += amp;
                amp *= gain; x *= 2; y *= 2;
            }
            return sum / norm;
        }
    }

    public static class Grid
    {
        public static readonly int[] DX = { 1, 1, 0, -1, -1, -1, 0, 1 };
        public static readonly int[] DY = { 0, 1, 1, 1, 0, -1, -1, -1 };
        public static readonly float[] Dist = { 1, 1.41421356f, 1, 1.41421356f, 1, 1.41421356f, 1, 1.41421356f };

        public static bool Adjacent(int n, int a, int b)
        {
            int dx = Math.Abs(a % n - b % n), dy = Math.Abs(a / n - b / n);
            return Math.Max(dx, dy) == 1;
        }

        public static float Smoothstep(float a, float b, float x)
        {
            float t = Math.Max(0, Math.Min(1, (x - a) / (b - a)));
            return t * t * (3 - 2 * t);
        }
    }

    public sealed class MinHeap
    {
        ulong[] items = new ulong[1024];
        public int Count { get; private set; }

        public void Clear() => Count = 0;

        public void Push(float key, int val)
        {
            if (Count == items.Length) Array.Resize(ref items, Count * 2);
            uint b = (uint)BitConverter.SingleToInt32Bits(key + 0f);
            b ^= (b & 0x80000000u) != 0 ? 0xFFFFFFFFu : 0x80000000u;
            ulong item = ((ulong)b << 32) | (uint)val;
            int i = Count++;
            while (i > 0)
            {
                int p = (i - 1) >> 1;
                if (item >= items[p]) break;
                items[i] = items[p]; i = p;
            }
            items[i] = item;
        }

        public int Pop(out float key)
        {
            ulong top = items[0];
            ulong last = items[--Count];
            int i = 0;
            while (true)
            {
                int l = 2 * i + 1;
                if (l >= Count) break;
                int c = l + 1 < Count && items[l + 1] < items[l] ? l + 1 : l;
                if (items[c] >= last) break;
                items[i] = items[c]; i = c;
            }
            items[i] = last;
            uint b = (uint)(top >> 32);
            b ^= (b & 0x80000000u) != 0 ? 0x80000000u : 0xFFFFFFFFu;
            key = BitConverter.Int32BitsToSingle((int)b);
            return (int)(uint)top;
        }
    }
}
