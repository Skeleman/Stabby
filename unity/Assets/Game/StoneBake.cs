using Stabby.Viewer;
using Stabby.World;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace Stabby.Game
{
    public static class StoneBake
    {
        public static void Register()
        {
            var lib = ContentFiles.Materials(ContentFiles.MaterialsPath);
            var table = lib.GroundTable();
            var slots = StonePatterns.Slots(lib);
            var info = new Vector4[SurfaceDetail.MaxGround];
            int n = 0;
            for (int i = 0; i < slots.Length; i++) n = Mathf.Max(n, slots[i] + 1);
            Shader.SetGlobalFloat("_StabbyStoneSize", StonePatterns.Size);
            if (n == 0) { Shader.SetGlobalVectorArray("_StabbyStoneSlot", info); return; }
            int stride = StonePatterns.Stride;
            var param = new NativeArray<float>(n * stride, Allocator.Persistent);
            for (int i = 0; i < slots.Length && i < info.Length; i++)
            {
                if (slots[i] < 0) continue;
                var p = StonePatterns.Params(table[i].Ground.Stones, table[i].Id);
                for (int k = 0; k < stride; k++) param[slots[i] * stride + k] = p[k];
                info[i] = new Vector4(slots[i] + 1, 1f / table[i].Ground.Stones.TileM, StonePatterns.TopM(p), StonePatterns.SlopeRange / Mathf.Max(table[i].Ground.Normal, 0.1f));
            }
            Shader.SetGlobalVectorArray("_StabbyStoneSlot", info);
            SurfaceBake.RegisterArray("_StabbyStoneBed", StonePatterns.Size, 2 * n, (pixels, size) => Bake(pixels.Reinterpret<uint>(4), size, n, param));
        }

        static JobHandle Bake(NativeArray<uint> pixels, int size, int beds, NativeArray<float> param)
        {
            var heights = new NativeArray<float>(beds * size * size, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            int chain = RockPatterns.ChainLength(size);
            var job = new RowJob { Size = size, Chain = chain, Params = param, Heights = heights, Pixels = pixels }.Schedule(beds * size, 8);
            job = new ReliefJob { Size = size, Chain = chain, Params = param, Heights = heights, Pixels = pixels }.Schedule(beds * size, 8, job);
            job = new MipJob { Size = size, Chain = chain, Pixels = pixels }.Schedule(2 * beds, 1, job);
            return JobHandle.CombineDependencies(heights.Dispose(job), param.Dispose(job));
        }

        struct RowJob : IJobParallelFor
        {
            public int Size, Chain;
            [ReadOnly] public NativeArray<float> Params;
            [NativeDisableParallelForRestriction] public NativeArray<float> Heights;
            [NativeDisableParallelForRestriction] public NativeArray<uint> Pixels;

            public void Execute(int i)
            {
                int bed = i / Size, y = i % Size;
                var p = Params.AsReadOnlySpan().Slice(bed * StonePatterns.Stride, StonePatterns.Stride);
                StonePatterns.Row(p, Size, y, Heights.AsSpan().Slice((bed * Size + y) * Size, Size), Pixels.AsSpan().Slice(2 * bed * Chain + y * Size, Size));
            }
        }

        struct ReliefJob : IJobParallelFor
        {
            public int Size, Chain;
            [ReadOnly] public NativeArray<float> Params;
            [ReadOnly] public NativeArray<float> Heights;
            [NativeDisableParallelForRestriction] public NativeArray<uint> Pixels;

            public void Execute(int i)
            {
                int bed = i / Size, y = i % Size;
                var p = Params.AsReadOnlySpan().Slice(bed * StonePatterns.Stride, StonePatterns.Stride);
                StonePatterns.Relief(p, Heights.AsReadOnlySpan().Slice(bed * Size * Size, Size * Size), Size, y, Pixels.AsSpan().Slice((2 * bed + 1) * Chain + y * Size, Size));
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
