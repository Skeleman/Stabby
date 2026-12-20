using Stabby.Viewer;
using Stabby.World;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace Stabby.Game
{
    public static class RockBake
    {
        const int MaxSlots = 8;

        public static void Register()
        {
            var tile = RockPatterns.TileM;
            var range = RockPatterns.SlopeRange;
            Shader.SetGlobalVector("_StabbyRockPatT0", new Vector4(tile[0], RockPatterns.CompositeSize, RockPatterns.CompositeRange, 0));
            Shader.SetGlobalVector("_StabbyRockPatT1", new Vector4(0, 0, 0, RockPatterns.Size));
            Shader.SetGlobalVector("_StabbyRockPatS0", new Vector4(range[0], 0, 0, 0));
            SurfaceBake.Register(RockPatterns.Globals[0], RockPatterns.Size, (pixels, size) => new PatternJob { Pattern = 0, Size = size, Pixels = pixels.Reinterpret<uint>(4) }.Schedule(size, 4));
            var lib = ContentFiles.Materials(ContentFiles.MaterialsPath);
            var slots = RockPatterns.Slots(lib);
            int n = 0;
            var tint = new Vector4[MaxSlots];
            var flags = new Vector4[MaxSlots];
            var tone = new Vector4[MaxSlots];
            int stride = LibraryMaterial.PatternNames.Length;
            var weights = new NativeArray<float>(MaxSlots * stride, Allocator.Persistent);
            for (int k = 0; k < slots.Length; k++)
            {
                if (slots[k] < 0 || slots[k] >= MaxSlots) continue;
                var mat = lib.RockMaterial((RockKind)k);
                var w = mat.Pattern;
                var t = RockPatterns.Tint(w);
                int s = slots[k];
                tint[s] = new Vector4(t[0], t[1], t[2], w[7]);
                flags[s] = new Vector4(Mathf.Max(w[2], w[4]), w[6], w[9], w[11]);
                tone[s] = Linear(mat.Color, w[8]);
                for (int i = 0; i < stride; i++) weights[s * stride + i] = w[i];
                n = Mathf.Max(n, s + 1);
            }
            Shader.SetGlobalVectorArray("_StabbyRockMat", tint);
            Shader.SetGlobalVectorArray("_StabbyRockMatB", flags);
            Shader.SetGlobalVectorArray("_StabbyRockMatC", tone);
            Shader.SetGlobalVector("_StabbyRockLichen", Linear(lib.Find("lichen-mat")?.Color ?? 0x808080u, 0.85f));
            Shader.SetGlobalVector("_StabbyRockLichenB", Linear(lib.Find("lichen-yellow")?.Color ?? 0x808080u, 0));
            if (n == 0) { weights.Dispose(); return; }
            SurfaceBake.RegisterArray("_StabbyRockComp", RockPatterns.CompositeSize, 2 * n, (pixels, size) => Composite(pixels.Reinterpret<uint>(4), size, 2 * n, weights));
        }

        static JobHandle Composite(NativeArray<uint> pixels, int size, int slices, NativeArray<float> weights)
        {
            int ss = RockPatterns.Size;
            var sources = new NativeArray<uint>((RockPatterns.Globals.Length - 1) * ss * ss, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            var all = new PatternJob { Pattern = 1, Size = ss, Pixels = sources }.Schedule((RockPatterns.Globals.Length - 1) * ss, 4);
            int chain = RockPatterns.ChainLength(size);
            var job = new CompositeJob { Size = size, Chain = chain, Stride = LibraryMaterial.PatternNames.Length, Sources = sources, Weights = weights, Pixels = pixels }.Schedule(slices * size, 8, all);
            job = new MipJob { Size = size, Chain = chain, Pixels = pixels }.Schedule(slices, 1, job);
            return JobHandle.CombineDependencies(sources.Dispose(job), weights.Dispose(job));
        }

        struct PatternJob : IJobParallelFor
        {
            public int Pattern, Size;
            [NativeDisableParallelForRestriction] public NativeArray<uint> Pixels;

            public void Execute(int y)
            {
                int p = Pattern + y / Size, r = y % Size, o = (p - Pattern) * Size * Size + r * Size;
                for (int x = 0; x < Size; x++) Pixels[o + x] = RockPatterns.Pixel(p, x, r, Size);
            }
        }

        static Vector4 Linear(uint c, float w) => new Vector4(Lin(c >> 16), Lin(c >> 8), Lin(c), w);

        static float Lin(uint c)
        {
            float x = (c & 255) / 255f;
            return x * (x * (x * 0.305306f + 0.682171f) + 0.012523f);
        }

        struct CompositeJob : IJobParallelFor
        {
            public int Size, Chain, Stride;
            [ReadOnly] public NativeArray<uint> Sources;
            [ReadOnly] public NativeArray<float> Weights;
            [NativeDisableParallelForRestriction] public NativeArray<uint> Pixels;

            public void Execute(int i)
            {
                int slice = i / Size, y = i % Size, o = slice * Chain + y * Size;
                var w = Weights.AsReadOnlySpan().Slice(slice / 2 * Stride, Stride);
                var src = Sources.AsReadOnlySpan();
                for (int x = 0; x < Size; x++) Pixels[o + x] = RockPatterns.Composite(src, w, (slice & 1) == 1, x, y, Size);
            }
        }

        struct MipJob : IJobParallelFor
        {
            public int Size, Chain;
            [NativeDisableParallelForRestriction] public NativeArray<uint> Pixels;

            public void Execute(int slice)
            {
                var span = Pixels.AsSpan().Slice(slice * Chain, Chain);
                for (int o = 0, n = Size; n > 1; o += n * n, n /= 2) RockPatterns.Downsample(span.Slice(o, n * n), n, span.Slice(o + n * n));
            }
        }
    }
}
