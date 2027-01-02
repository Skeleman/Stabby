using Stabby.World;
using UnityEngine;

namespace Stabby.Game
{
    public static class RockBake
    {
        public static void Register(MaterialLibrary lib)
        {
            int kinds = MaterialLibrary.RockKindIds.Length;
            var tone = new Vector4[kinds];
            var of = new Vector4[kinds];
            for (int k = 0; k < kinds; k++)
            {
                var rock = lib.RockMaterial((RockKind)k);
                tone[k] = Linear(rock.Color, rock.Tiles.Tone);
                of[k] = new Vector4(rock.Tiles.Wall, rock.Tiles.Top);
            }
            var low = new Vector4[RockTiles.Families];
            var high = new Vector4[RockTiles.Families];
            foreach (var t in lib.RockTiles)
            {
                low[t.Family] = new Vector4(t.Dark[0], t.Dark[1], t.Dark[2], t.Relief);
                high[t.Family] = new Vector4(t.Light[0], t.Light[1], t.Light[2], t.BedScale);
            }
            Shader.SetGlobalVectorArray("_StabbyRockMatC", tone);
            Shader.SetGlobalVectorArray("_StabbyRockTileOf", of);
            Shader.SetGlobalVectorArray("_StabbyRockTileLo", low);
            Shader.SetGlobalVectorArray("_StabbyRockTileHi", high);
        }

        static Vector4 Linear(uint c, float w) => new Vector4(Lin(c >> 16), Lin(c >> 8), Lin(c), w);

        static float Lin(uint c)
        {
            float x = (c & 255) / 255f;
            return x * (x * (x * 0.305306f + 0.682171f) + 0.012523f);
        }
    }
}
