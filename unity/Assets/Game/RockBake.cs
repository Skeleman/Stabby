using Stabby.World;
using UnityEngine;

namespace Stabby.Game
{
    public static class RockBake
    {
        const int MaxSlots = SurfaceTextures.RockSlots;

        public static void Register(MaterialLibrary lib)
        {
            var tile = RockPatterns.TileM;
            var range = RockPatterns.SlopeRange;
            Shader.SetGlobalVector("_StabbyRockPatT0", new Vector4(tile[0], RockPatterns.CompositeSize, RockPatterns.CompositeRange, 0));
            Shader.SetGlobalVector("_StabbyRockPatT1", new Vector4(0, 0, 0, RockPatterns.Size));
            Shader.SetGlobalVector("_StabbyRockPatS0", new Vector4(range[0], 0, 0, 0));
            var slots = RockPatterns.Slots(lib);
            var tint = new Vector4[MaxSlots];
            var flags = new Vector4[MaxSlots];
            var tone = new Vector4[MaxSlots];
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
            }
            Shader.SetGlobalVectorArray("_StabbyRockMat", tint);
            Shader.SetGlobalVectorArray("_StabbyRockMatB", flags);
            Shader.SetGlobalVectorArray("_StabbyRockMatC", tone);
            Shader.SetGlobalVector("_StabbyRockLichen", Linear(lib.Find("lichen-mat")?.Color ?? 0x808080u, 0.85f));
            Shader.SetGlobalVector("_StabbyRockLichenB", Linear(lib.Find("lichen-yellow")?.Color ?? 0x808080u, 0));
        }

        static Vector4 Linear(uint c, float w) => new Vector4(Lin(c >> 16), Lin(c >> 8), Lin(c), w);

        static float Lin(uint c)
        {
            float x = (c & 255) / 255f;
            return x * (x * (x * 0.305306f + 0.682171f) + 0.012523f);
        }
    }
}
