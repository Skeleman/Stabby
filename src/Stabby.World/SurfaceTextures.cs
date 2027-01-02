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

        public int Length => Words * (Slices > 0 ? Slices * RockPatterns.ChainLength(Size) : Size * Size);
    }

    public static class SurfaceTextures
    {
        public const int Format = 2, RockSlots = 8;
        public const string FileName = "surfaces.stabbytextures";
        static readonly byte[] Magic = { (byte)'S', (byte)'T', (byte)'B', (byte)'T' };

        public static readonly string[] CodeFiles =
        {
            "Stabby.World/SurfaceTextures.cs", "Stabby.World/RockPatterns.cs", "Stabby.World/StonePatterns.cs", "Stabby.World/StoneLayouts.cs", "Stabby.World/Materials.cs", "Stabby.World/Core.cs",
            "Stabby.World/FMath.cs", "Stabby.World/AncientTree.cs", "Stabby.World/LeafAtlas.cs", "Stabby.World/NoiseTextures.cs", "Stabby.World/BorderShapes.cs", "Stabby.Content/ContentLoader.cs", "Stabby.Content/Json.cs",
        };

        public static List<SurfaceTexture> All(MaterialLibrary lib, int shrink = 1) => Ground(lib, shrink).Concat(Shared(lib, shrink)).ToList();

        public static List<SurfaceTexture> Shared(MaterialLibrary lib, int shrink = 1) => Tiles(lib, shrink).Prepend(Leaves(shrink)).ToList();

        public static List<SurfaceTexture> Tiles(MaterialLibrary lib, int shrink = 1) => Noise().Append(Shapes("_StabbyTufts", shrink, n => BorderShapes.Tufts(lib, n))).Append(Shapes("_StabbyCrumbs", shrink, n => BorderShapes.Crumbs(lib, n))).ToList();

        public static SurfaceTexture Leaves(int shrink = 1) => new SurfaceTexture { Name = "_LeafAtlas", Size = LeafAtlas.Size / shrink, Slices = 1, Fill = (pixels, _, _) => LeafAtlas.Fill(LeafAtlas.Size / shrink, pixels()) };

        public static SurfaceTexture[] Noise() => new[] { Halves("_StabbyNoiseG", NoiseTextures.Gradient), Halves("_StabbyNoiseV", NoiseTextures.Value) };

        static SurfaceTexture Halves(string name, Func<float[]> of) => new SurfaceTexture { Name = name, Size = NoiseTextures.Side, Slices = 1, Words = 2, Fill = (pixels, _, _) => NoiseTextures.HalfChain(of(), MemoryMarshal.Cast<uint, ushort>(pixels())) };

        static SurfaceTexture Shapes(string name, int shrink, Func<int, BorderShapes> of) => new SurfaceTexture { Name = name, Size = BorderShapes.Size / shrink, Slices = 1, Fill = (pixels, _, rows) => { var s = of(BorderShapes.Size / shrink); rows(s.Rows, y => s.Row(y, pixels())); } };

        public static List<SurfaceTexture> Ground(MaterialLibrary lib, int shrink = 1)
        {
            int detail = RockPatterns.Size / shrink, rock = RockPatterns.CompositeSize / shrink, stone = StonePatterns.Size / shrink;
            var rocks = BySlot(RockPatterns.Slots(lib), k => lib.RockMaterial((RockKind)k).Pattern).Take(RockSlots).ToArray();
            var beds = StonePatterns.Beds(lib).Select(StonePatterns.Plan).ToArray();
            var all = new List<SurfaceTexture> { new SurfaceTexture { Name = RockPatterns.Globals[0], Size = detail, Fill = (pixels, _, rows) => rows(detail, y => PatternRow(pixels(), 0, y, detail)) } };
            if (rocks.Length > 0)
                all.Add(new SurfaceTexture { Name = "_StabbyRockComp", Size = rock, Slices = 2 * rocks.Length, Scratch = (RockPatterns.Globals.Length - 1) * detail * detail, Fill = (pixels, sources, rows) => Rocks(pixels, sources, rows, rock, detail, rocks) });
            if (beds.Length > 0)
                all.Add(new SurfaceTexture { Name = "_StabbyStoneBed", Size = stone, Slices = 2 * beds.Length, Scratch = beds.Length * stone * stone, Fill = (pixels, heights, rows) => Stones(pixels, heights, rows, stone, beds) });
            return all;
        }

        static IEnumerable<float[]> BySlot(int[] slots, Func<int, float[]> of) => Enumerable.Range(0, slots.Length).Where(i => slots[i] >= 0).OrderBy(i => slots[i]).Select(of);

        static void PatternRow(Span<uint> pixels, int first, int y, int size)
        {
            int p = first + y / size, r = y % size, o = (p - first) * size * size + r * size;
            for (int x = 0; x < size; x++) pixels[o + x] = RockPatterns.Pixel(p, x, r, size);
        }

        static void Rocks(PixelSpan pixels, PixelSpan sources, Action<int, Action<int>> rows, int size, int source, float[][] rocks)
        {
            int chain = RockPatterns.ChainLength(size);
            rows((RockPatterns.Globals.Length - 1) * source, y => PatternRow(sources(), 1, y, source));
            rows(2 * rocks.Length * size, i =>
            {
                int slice = i / size, y = i % size;
                var src = sources();
                var dst = pixels().Slice(slice * chain + y * size, size);
                for (int x = 0; x < size; x++) dst[x] = RockPatterns.Composite(src, rocks[slice / 2], (slice & 1) == 1, x, y, size, source);
            });
            Mips(pixels, rows, size, 2 * rocks.Length);
        }

        static void Stones(PixelSpan pixels, PixelSpan heights, Action<int, Action<int>> rows, int size, float[][] beds)
        {
            int chain = RockPatterns.ChainLength(size);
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

        static void Mips(PixelSpan pixels, Action<int, Action<int>> rows, int size, int slices)
        {
            int chain = RockPatterns.ChainLength(size);
            rows(slices, slice =>
            {
                var span = pixels().Slice(slice * chain, chain);
                for (int o = 0, n = size; n > 1; o += n * n, n /= 2) RockPatterns.Downsample(span.Slice(o, n * n), n, span.Slice(o + n * n));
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
