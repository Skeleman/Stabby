using System;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const float WalkModuleM = 4f, WalkPlankM = 0.06f, WalkPoleM = 0.16f, WalkBeamM = 0.2f, WalkBeamOutM = 0.95f, WalkBeamInM = 2.4f, WalkPropM = 3.8f, WalkBayM = 1.6f, WalkRailM = 1.02f, WalkLadderM = 3.25f, WalkLadderTallM = 3.85f, WalkTopRungM = 0.05f;
        public const int WalkPlanks = 14, WalkPole = WalkPlanks, WalkBeam = WalkPole + 4, WalkProp = WalkBeam + 4, WalkPost = WalkProp + 5, WalkRail = WalkPost + 5, WalkLadder = WalkRail + 5, WalkLadderTall = WalkLadder + 3, WalkVariants = WalkLadderTall + 1;
        public static readonly float[] WalkPlankWide = { 0.17f, 0.24f, 0.2f, 0.29f, 0.22f, 0.16f, 0.26f, 0.19f, 0.31f, 0.21f, 0.25f, 0.18f, 0.27f, 0.23f };

        static void Walkway(ulong key, StructureLayout l)
        {
            int v = Deck("trail-walkway", key, WalkVariants);
            var f = Frame.Root(1 / WalkModuleM);
            var rng = Rng.Stream(key, "trail-walkway");
            if (v < WalkPole) WalkBoard(l, key, f, ref rng, WalkPlankWide[v]);
            else if (v < WalkBeam) Log(l, key, f, 0, -WalkPoleM, 0, WalkBayM + 0.4f, WalkPoleM * rng.Range(0.95f, 1.1f), 1, 0, Timber, 0, Tiers - 1);
            else if (v < WalkProp)
            {
                float deep = WalkBeamM * rng.Range(0.95f, 1.1f), end = WalkBeamOutM + rng.Range(-0.12f, 0.12f);
                Box(l, key, f, 0, -deep, 0.5f * (end - WalkBeamInM), WalkBeamM * rng.Range(0.85f, 1.05f), deep, end + WalkBeamInM, Timber, GZ, 0, Tiers - 1, 1, 0, rng.Range(-0.06f, 0.06f));
            }
            else if (v < WalkPost)
            {
                float d = rng.Range(0.13f, 0.17f);
                Log(l, key, f, 0, -0.5f * d, 0.5f * WalkPropM - 0.1f, WalkPropM, d, 0, 1, Timber, 0, Tiers - 1);
            }
            else if (v < WalkRail)
            {
                float d = rng.Range(0.09f, 0.115f), top = WalkRailM + rng.Range(0.04f, 0.16f);
                Round(l, key, f, 0, -0.45f, 0, d, top + 0.45f, d, Timber, GV, RoundStem, 0, Tiers - 1);
                WalkLash(l, key, f, ref rng, -0.33f, d + 0.03f);
                WalkLash(l, key, f, ref rng, WalkRailM - 0.05f, d + 0.03f);
                Col(l, f, 0, 0, 0.5f * d, -0.45f, top);
            }
            else if (v < WalkLadder)
            {
                float d = rng.Range(0.062f, 0.08f);
                Log(l, key, f, rng.Range(-0.05f, 0.05f), -0.5f * d, 0, WalkBayM + rng.Range(0.3f, 0.5f), d, 1, rng.Range(-0.01f, 0.01f), Timber, 0, Tiers - 1);
            }
            else WalkRungs(l, key, f, ref rng, v < WalkLadderTall ? WalkLadderM : WalkLadderTallM);
            for (int i = 0; i < l.Pieces.Count; i++)
            {
                var p = l.Pieces[i];
                p.Base = -2f * WalkPropM * f.U;
                l.Pieces[i] = p;
            }
        }

        static void WalkBoard(StructureLayout l, ulong key, in Frame f, ref Rng rng, float wide)
        {
            float thick = WalkPlankM * rng.Range(0.9f, 1.15f), a = -rng.Range(0.82f, 1.05f), b = rng.Range(0.55f, 0.76f), yaw = rng.Range(-0.02f, 0.02f);
            Box(l, key, f, 0, -thick, 0.5f * (a + b), wide, thick, b - a, Plank, GZ, 0, Tiers - 1, 1, yaw, 0, 0, 0, rng.Range(0.012f, 0.03f));
            float part = wide * rng.Range(0.35f, 0.6f), side = rng.NextFloat() < 0.5f ? -1 : 1, more = rng.Range(0.02f, 0.09f);
            Box(l, key, f, side * 0.5f * (wide - part) - yaw * b, -0.92f * thick, b - 0.2f + 0.5f * more, part - 0.006f, 0.84f * thick, 0.4f + more, Plank, GZ, 0, 1, 1, yaw);
        }

        static void WalkLash(StructureLayout l, ulong key, in Frame f, ref Rng rng, float y, float d)
        {
            for (int i = 0; i < 3; i++) Round(l, key, f, 0, y + 0.028f * i, 0, d + rng.Range(0f, 0.008f), 0.026f, d + rng.Range(0f, 0.008f), Timber, GX, RoundStem, 0, 0);
        }

        static void WalkRungs(StructureLayout l, ulong key, in Frame f, ref Rng rng, float reach)
        {
            float half = 0.27f;
            for (int side = -1; side <= 1; side += 2)
            {
                float d = rng.Range(0.085f, 0.1f), end = reach + rng.Range(0.8f, 1.1f);
                Log(l, key, f, side * half, -0.5f * d, 0.5f * end - 0.03f, end, d, rng.Range(-0.006f, 0.006f), 1, Timber, 0, Tiers - 1);
            }
            int n = (int)(reach / 0.29f);
            float step = (reach - WalkTopRungM) / n;
            for (int i = 1; i <= n; i++)
            {
                float d = rng.Range(0.045f, 0.06f), z = i * step + rng.Range(-0.02f, 0.02f);
                Log(l, key, f, rng.Range(-0.03f, 0.03f), 0.035f - 0.5f * d, z, 2 * half + rng.Range(0.16f, 0.26f), d, 1, rng.Range(-0.04f, 0.04f), Timber, 0, 1);
                for (int side = -1; side <= 1; side += 2)
                    if (rng.NextFloat() < 0.8f) Box(l, key, f, side * half, -0.055f, z, 0.115f, 0.13f, 0.05f, Timber, GX, 0, 0, 1, rng.Range(-0.3f, 0.3f));
            }
        }
    }
}
