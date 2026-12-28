using System;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const int StairDepths = 4, StairVariants = Styles * StairDepths;
        public const float StairBury = 0.35f, StairLift = 0.012f, StairStoneLift = 0.004f;
        public static readonly float[] StairDepth = { 0.14f, 0.25f, 0.5f, 1f };

        static void TreadCore(StructureLayout l, ulong key, in Frame f, float front, float back, int m)
        {
            Box(l, key, f, 0, -StairBury, 0.5f * (front + back), 1f, StairBury, back - front, m, GV);
            Saw(l);
        }

        static void Saw(StructureLayout l)
        {
            var p = l.Pieces[l.Pieces.Count - 1];
            if (p.M == Stone) p.Q = Sawn;
            else p.Coursed = true;
            l.Pieces[l.Pieces.Count - 1] = p;
        }

        static void RoadStair(ulong key, StructureLayout l)
        {
            int v = Deck("road-stair", key, StairVariants), style = v / StairDepths;
            float deep = StairDepth[v % StairDepths];
            var f = Frame.Root(1);
            var rng = Rng.Stream(key, "road-stair");
            if (style == StyleAdobe)
            {
                TreadCore(l, key, f, 0, deep, Adobe);
                for (int k = 0; k < 4; k++)
                {
                    bool whole = k == 3;
                    Box(l, key, f, whole ? 0 : (k - 1) * 0.337f, StairLift - 0.035f, 0.03f, whole ? 1.01f : 0.337f, 0.035f, 0.08f, Stone, GX, whole ? 1 : 0, whole ? 1 : 0);
                    Saw(l);
                }
            }
            else if (style == StyleStilt || style == StyleTropical)
            {
                TreadCore(l, key, f, 0.03f, deep, Soil);
                Box(l, key, f, 0, 2 * StairLift - 0.09f, 0.03f, 1.02f, 0.09f, 0.06f, Timber, GX, 0, Tiers - 1, 1, 0, rng.Range(-0.01f, 0.01f));
                if (style == StyleTropical)
                    for (int k = -1; k <= 1; k += 2) Box(l, key, f, k * 0.42f, 2 * StairLift - 0.16f, -0.02f, 0.04f, 0.18f, 0.04f, Timber, GV, 0, 1);
            }
            else
            {
                bool rough = style == StyleAlpine;
                TreadCore(l, key, f, 0, deep, Stone);
                for (float x = -0.5f; x < 0.48f;)
                {
                    float s = Math.Min(rng.Range(rough ? 0.2f : 0.28f, rough ? 0.4f : 0.5f), 0.5f - x);
                    Yaw(ref rng, rough ? 0.03f : 0.008f, out float c, out float sn);
                    Box(l, key, f, x + 0.5f * s, StairStoneLift - 0.06f - rng.Range(0f, (rough ? 0.5f : 0.2f) * StairStoneLift), 0.5f * deep, s - 0.008f, 0.06f, deep, Stone, GX, 0, 1, c, sn);
                    x += s;
                }
                Box(l, key, f, 0, StairStoneLift - 0.06f, 0.5f * deep, 1f, 0.06f, deep, Stone, GX, 2, Tiers - 1);
            }
            float r = Math.Min(0.2f, 0.5f * deep);
            for (float z = r; z < deep + 0.01f; z += 2 * r)
                for (float x = -0.5f + r; x < 0.5f; x += 2 * r) Col(l, f, x, Math.Min(z, deep - r), r, -StairBury, style <= StyleAlpine ? StairStoneLift : 0);
        }
    }
}
