using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game
{
    public static class StoneBake
    {
        public static void Register(MaterialLibrary lib)
        {
            var table = lib.GroundTable();
            var beds = StonePatterns.Beds(lib);
            var info = new Vector4[SurfaceDetail.MaxGround];
            Shader.SetGlobalFloat("_StabbyStoneSize", StonePatterns.Size);
            for (int i = 0; i < table.Count && i < info.Length; i++) info[i] = TerrainLook.StoneLook(beds, table[i]);
            Shader.SetGlobalVectorArray("_StabbyStoneSlot", info);
        }
    }
}
