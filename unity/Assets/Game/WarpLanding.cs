using Stabby.World;
using Unity.Mathematics;
using UnityEngine;

namespace Stabby.Game
{
    public static class WarpLanding
    {
        const float NearM = 10f, ShowSeconds = 6f, WaitSeconds = 20f;
        const int Frames = 10;
        static string line;
        static float2 spot;
        static float until;
        static bool arrived;
        static int shown;

        public static void Expect(string text, float2 at)
        {
            (line, spot, until, arrived, shown) = (text, at, Time.unscaledTime + WaitSeconds, false, 0);
            WarpHud.Show(null);
        }

        public static void Step(Unity.Entities.World view)
        {
            if (line == null) return;
            arrived |= DebugReadoutSystem.Have && math.distance(DebugReadoutSystem.Position.xz, spot) < NearM;
            shown = arrived && GameScene.Shown(view, Camera.main) ? shown + 1 : 0;
            if (shown < Frames && Time.unscaledTime < until) return;
            WarpHud.Show(line, ShowSeconds);
            line = null;
        }

        public static string Biome(GeneratedWorld w, float2 at)
        {
            int i = CaveBrooks.CellOf(w, at.x, at.y);
            if (w.Sea[i]) return "Sea";
            int b = w.Biome[i];
            return (b < 0 ? null : Biomes.Def(w, b)?.Name) ?? "No biome";
        }
    }
}
