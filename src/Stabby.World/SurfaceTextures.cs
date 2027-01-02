using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Stabby.World
{
    public delegate Span<uint> PixelSpan();

    public sealed class SurfaceTexture
    {
        public string Name;
        public int Size, Slices, Scratch, Words = 1;
        public Action<PixelSpan, PixelSpan, Action<int, Action<int>>> Fill;

        public int Length => Words * (Slices > 0 ? Slices * SurfaceTextures.ChainLength(Size) : Size * Size);
    }

    public static class SurfaceTextures
    {
        public const int Format = 2;
        public const string FileName = "surfaces.stabbytextures";
        static readonly byte[] Magic = { (byte)'S', (byte)'T', (byte)'B', (byte)'T' };

        public static readonly string[] CodeFiles =
        {
            "Stabby.World/SurfaceTextures.cs", "Stabby.World/RockTiles.cs", "Stabby.World/StonePatterns.cs", "Stabby.World/StoneLayouts.cs", "Stabby.World/Materials.cs", "Stabby.World/Core.cs",
            "Stabby.World/FMath.cs", "Stabby.World/AncientTree.cs", "Stabby.World/LeafAtlas.cs", "Stabby.World/NoiseTextures.cs", "Stabby.Content/ContentLoader.cs", "Stabby.Content/Json.cs",
        };

        public static List<SurfaceTexture> All(MaterialLibrary lib, int shrink = 1) => Ground(lib, shrink).Concat(Shared(shrink)).ToList();

        public static List<SurfaceTexture> Shared(int shrink = 1) => Noise().Prepend(Leaves(shrink)).ToList();

        public static SurfaceTexture Leaves(int shrink = 1) => new SurfaceTexture { Name = "_LeafAtlas", Size = LeafAtlas.Size / shrink, Slices = 1, Fill = (pixels, _, _) => LeafAtlas.Fill(LeafAtlas.Size / shrink, pixels()) };

        public static SurfaceTexture[] Noise() => new[] { Halves("_StabbyNoiseG", NoiseTextures.Gradient), Halves("_StabbyNoiseV", NoiseTextures.Value) };

        static SurfaceTexture Halves(string name, Func<float[]> of) => new SurfaceTexture { Name = name, Size = NoiseTextures.Side, Slices = 1, Words = 2, Fill = (pixels, _, _) => NoiseTextures.HalfChain(of(), MemoryMarshal.Cast<uint, ushort>(pixels())) };

        public static List<SurfaceTexture> Ground(MaterialLibrary lib, int shrink = 1)
        {
            int stone = StonePatterns.Size / shrink, tile = RockTiles.Size / shrink;
            var beds = StonePatterns.Beds(lib).Select(StonePatterns.Plan).ToArray();
            var all = new List<SurfaceTexture> { new SurfaceTexture { Name = "_StabbyRockTile", Size = tile, Slices = RockTiles.Families, Fill = (pixels, _, rows) => Tiles(pixels, rows, tile) } };
            if (beds.Length > 0)
                all.Add(new SurfaceTexture { Name = "_StabbyStoneBed", Size = stone, Slices = 2 * beds.Length, Scratch = beds.Length * stone * stone, Fill = (pixels, heights, rows) => Stones(pixels, heights, rows, stone, beds) });
            return all;
        }

        static void Tiles(PixelSpan pixels, Action<int, Action<int>> rows, int size)
        {
            for (int f = 0; f < RockTiles.Families; f++) RockTiles.Fill(pixels, f * ChainLength(size), size, f, rows);
            Mips(pixels, rows, size, RockTiles.Families);
        }

        static void Stones(PixelSpan pixels, PixelSpan heights, Action<int, Action<int>> rows, int size, float[][] beds)
        {
            int chain = ChainLength(size);
            Span<float> Bed(int bed) => MemoryMarshal.Cast<uint, float>(heights().Slice(bed * size * size, size * size));
            rows(beds.Length * size, i =>
            {
                int bed = i / size, y = i % size;
                StonePatterns.Row(beds[bed], size, y, Bed(bed).Slice(y * size, size), pixels().Slice(2 * bed * chain + y * size, size));
            });
            rows(beds.Length * size, i =>
            {
                int bed = i / size, y = i % size;
                StonePatterns.Relief(beds[bed], Bed(bed), size, y, pixels().Slice((2 * bed + 1) * chain + y * size, size));
            });
            Mips(pixels, rows, size, 2 * beds.Length);
        }

        public static int ChainLength(int size)
        {
            int n = 0;
            for (int s = size; s >= 1; s /= 2) n += s * s;
            return n;
        }

        public static void Downsample(ReadOnlySpan<uint> src, int size, Span<uint> dst)
        {
            int h = size / 2;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < h; x++)
                {
                    int i = 2 * y * size + 2 * x;
                    uint a = src[i], b = src[i + 1], c = src[i + size], d = src[i + size + 1], r = 0;
                    for (int s = 0; s < 32; s += 8) r |= (((a >> s & 255) + (b >> s & 255) + (c >> s & 255) + (d >> s & 255) + 2) / 4) << s;
                    dst[y * h + x] = r;
                }
        }

        static void Mips(PixelSpan pixels, Action<int, Action<int>> rows, int size, int slices)
        {
            int chain = ChainLength(size);
            rows(slices, slice =>
            {
                var span = pixels().Slice(slice * chain, chain);
                for (int o = 0, n = size; n > 1; o += n * n, n /= 2) Downsample(span.Slice(o, n * n), n, span.Slice(o + n * n));
            });
        }

        public static uint[] Compute(SurfaceTexture t)
        {
            var pixels = new uint[t.Length];
            Compute(t, () => pixels);
            return pixels;
        }

        static void Compute(SurfaceTexture t, PixelSpan pixels)
        {
            var scratch = new uint[t.Scratch];
            t.Fill(pixels, () => scratch, (n, row) => Workers.For(0, n, row));
        }

        public static bool Held(bool read, IReadOnlyList<SurfaceTexture> all, Func<int, PixelSpan> into)
        {
            if (read) return true;
            Fallbacks.Add(Fallbacks.TextureComputed, all.Count);
            for (int i = 0; i < all.Count; i++) Compute(all[i], into(i));
            return false;
        }

        public static ulong CodeKey(Func<string, byte[]> read) => BakeFile.CodeKey($"textures {Format}", CodeFiles.Select(f => (f, read(f))));

        public static void Write(Stream s, ulong code, ulong materials, IReadOnlyList<SurfaceTexture> all, Func<int, PixelSpan> pixels)
        {
            using (var w = new BinaryWriter(s, Encoding.UTF8, true))
            {
                BakeFile.WriteHead(w, Magic, Format, code);
                w.Write(materials);
                w.Write(all.Count);
                long offset = 0;
                foreach (var t in all)
                {
                    w.Write(t.Name);
                    w.Write(t.Size);
                    w.Write(t.Slices);
                    w.Write(offset);
                    offset += 4L * t.Length;
                }
            }
            for (int i = 0; i < all.Count; i++)
                BakeFile.Put(s, MemoryMarshal.AsBytes(pixels(i)()));
        }

        public static bool Read(Stream s, ulong? code, ulong materials, IReadOnlyList<SurfaceTexture> all, Func<int, PixelSpan> into)
        {
            using var r = new BinaryReader(s, Encoding.UTF8, true);
            if (BakeFile.Code(r.ReadBytes(BakeFile.Head), Magic, Format, code) == null || r.ReadUInt64() != materials) return false;
            var offsets = new Dictionary<(string, int, int), long>();
            for (int n = r.ReadInt32(); n > 0; n--) offsets[(r.ReadString(), r.ReadInt32(), r.ReadInt32())] = r.ReadInt64();
            long start = s.Position;
            if (all.Any(t => !offsets.TryGetValue((t.Name, t.Size, t.Slices), out long at) || at < 0 || start + at + 4L * t.Length > s.Length)) return false;
            for (int i = 0; i < all.Count; i++)
            {
                s.Position = start + offsets[(all[i].Name, all[i].Size, all[i].Slices)];
                if (!BakeFile.Fill(s, MemoryMarshal.AsBytes(into(i)()))) return false;
            }
            return true;
        }
    }
}
