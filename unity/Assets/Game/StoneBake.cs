using Stabby.World;
using UnityEngine;

namespace Stabby.Game
{
    public static class StoneBake
    {
        public static void Register(MaterialLibrary lib)
        {
            var table = lib.GroundTable();
            var slots = StonePatterns.Slots(lib);
            var info = new Vector4[SurfaceDetail.MaxGround];
            Shader.SetGlobalFloat("_StabbyStoneSize", StonePatterns.Size);
            for (int i = 0; i < slots.Length && i < info.Length; i++)
            {
                if (slots[i] < 0) continue;
                var p = StonePatterns.Params(table[i].Ground.Stones, table[i].Id);
                info[i] = new Vector4(slots[i] + 1, 1f / table[i].Ground.Stones.TileM, StonePatterns.TopM(p), StonePatterns.SlopeRange / Mathf.Max(table[i].Ground.Normal, 0.1f));
            }
            Shader.SetGlobalVectorArray("_StabbyStoneSlot", info);
        }
    }
}
