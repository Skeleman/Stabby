using System;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const int StairDepths = 4, StairVariants = Styles * StairDepths;
        public const float StairBury = 0.35f;
        public static readonly float[] StairDepth = { 0.14f, 0.25f, 0.5f, 1f };

        static void RoadStair(ulong key, StructureLayout l)
        {
            int v = Deck("road-stair", key, StairVariants), style = v / StairDepths;
            float deep = StairDepth[v % StairDepths];
            var f = Frame.Root(1);
            var rng = Rng.Stream(key, "road-stair");
            if (style == StyleAdobe)
            {
                Box(l, key, f, 0, -StairBury, 0.5f * deep, 1f, StairBury - 0.01f, deep, Adobe, GV);
                Box(l, key, f, 0, -0.07f, 0.035f, 1.01f, 0.07f, 0.07f, Stone, GX, 0, 1);
            }
            else if (style == StyleStilt || style == StyleTropical)
            {
                Box(l, key, f, 0, -StairBury, 0.5f * deep + 0.02f, 0.98f, StairBury - 0.025f, deep - 0.04f, Soil, GV);
                Box(l, key, f, 0, -0.09f, 0.03f, 1.02f, 0.09f, 0.06f, Timber, GX, 0, Tiers - 1, 1, 0, rng.Range(-0.01f, 0.01f));
                if (style == StyleTropical)
                    for (int k = -1; k <= 1; k += 2) Box(l, key, f, k * 0.42f, -0.16f, -0.02f, 0.04f, 0.18f, 0.04f, Timber, GV, 0, 1);
            }
            else
            {
                bool rough = style == StyleAlpine;
                Box(l, key, f, 0, -StairBury, 0.5f * deep, 1f, StairBury - 0.06f, deep, Stone, GV, 0, Tiers - 1, 1, 0, 0, 0.02f);
                for (float x = -0.5f; x < 0.48f;)
                {
                    float s = Math.Min(rng.Range(rough ? 0.2f : 0.28f, rough ? 0.4f : 0.5f), 0.5f - x);
                    Yaw(ref rng, rough ? 0.03f : 0.008f, out float c, out float sn);
                    Box(l, key, f, x + 0.5f * s, -0.06f - rng.Range(0f, rough ? 0.012f : 0.004f), 0.5f * deep, s - 0.008f, 0.06f, deep, Stone, GX, 0, 1, c, sn);
                    x += s;
                }
                Box(l, key, f, 0, -0.06f, 0.5f * deep, 1f, 0.06f, deep, Stone, GX, 2, Tiers - 1);
            }
            float r = Math.Min(0.2f, 0.5f * deep);
            for (float z = r; z < deep + 0.01f; z += 2 * r)
                for (float x = -0.5f + r; x < 0.5f; x += 2 * r) Col(l, f, x, Math.Min(z, deep - r), r, -StairBury, 0);
        }
    }
}
