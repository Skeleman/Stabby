using Stabby.Viewer;
using Stabby.World;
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
            var param = new float[n * stride];
            for (int i = 0; i < slots.Length && i < info.Length; i++)
            {
                if (slots[i] < 0) continue;
                var p = StonePatterns.Params(table[i].Ground.Stones, table[i].Id);
                for (int k = 0; k < stride; k++) param[slots[i] * stride + k] = p[k];
                info[i] = new Vector4(slots[i] + 1, 1f / table[i].Ground.Stones.TileM, StonePatterns.TopM(p), StonePatterns.SlopeRange / Mathf.Max(table[i].Ground.Normal, 0.1f));
            }
            Shader.SetGlobalVectorArray("_StabbyStoneSlot", info);
            SurfaceBake.RegisterArray("_StabbyStoneBed", StonePatterns.Size, 2 * n, (pixels, size) => Bake(pixels, size, n, param));
        }

        static void Bake(SurfaceBake.Pixels pixels, int size, int beds, float[] param)
        {
            var heights = new float[beds * size * size];
            int chain = RockPatterns.ChainLength(size), stride = StonePatterns.Stride;
            SurfaceBake.For(beds * size, i =>
            {
                int bed = i / size, y = i % size;
                StonePatterns.Row(new System.ReadOnlySpan<float>(param, bed * stride, stride), size, y, new System.Span<float>(heights, (bed * size + y) * size, size), pixels.Span.Slice(2 * bed * chain + y * size, size));
            });
            SurfaceBake.For(beds * size, i =>
            {
                int bed = i / size, y = i % size;
                StonePatterns.Relief(new System.ReadOnlySpan<float>(param, bed * stride, stride), new System.ReadOnlySpan<float>(heights, bed * size * size, size * size), size, y, pixels.Span.Slice((2 * bed + 1) * chain + y * size, size));
            });
            SurfaceBake.For(2 * beds, slice =>
            {
                var span = pixels.Span.Slice(slice * chain, chain);
                for (int o = 0, n = size; n > 1; o += n * n, n /= 2) RockPatterns.Downsample(span.Slice(o, n * n), n, span.Slice(o + n * n));
            });
        }
    }
}
