using Stabby.World;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace Stabby.Game
{
    public static class RockBake
    {
        public static void Register()
        {
            var tile = RockPatterns.TileM;
            var range = RockPatterns.SlopeRange;
            Shader.SetGlobalVector("_StabbyRockPatT0", new Vector4(tile[0], tile[1], tile[2], tile[3]));
            Shader.SetGlobalVector("_StabbyRockPatT1", new Vector4(tile[4], tile[5], tile[6], RockPatterns.Size));
            Shader.SetGlobalVector("_StabbyRockPatS0", new Vector4(range[0], range[1], range[2], range[3]));
            Shader.SetGlobalVector("_StabbyRockPatS1", new Vector4(range[4], range[5], range[6], 0));
            for (int p = 0; p < RockPatterns.Globals.Length; p++)
            {
                int pattern = p;
                SurfaceBake.Register(RockPatterns.Globals[p], RockPatterns.Size, (pixels, size) => new PatternJob { Pattern = pattern, Size = size, Pixels = pixels.Reinterpret<uint>(4) }.Schedule(size, 4));
            }
        }

        struct PatternJob : IJobParallelFor
        {
            public int Pattern, Size;
            [NativeDisableParallelForRestriction] public NativeArray<uint> Pixels;

            public void Execute(int y)
            {
                for (int x = 0; x < Size; x++) Pixels[y * Size + x] = RockPatterns.Pixel(Pattern, x, y, Size);
            }
        }
    }
}
