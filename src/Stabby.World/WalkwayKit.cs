using System;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const float WalkKitM = 2f, WalkPlankM = 0.06f, WalkPoleM = 0.16f, WalkBeamM = 0.2f, WalkBeamInM = 2.4f, WalkPropM = 3.8f, WalkRailM = 1f, WalkRailX = 0.68f, WalkRockX = 0.95f, WalkGradeStep = 0.2f, WalkLapM = 0.03f, WalkLadderLean = 2f, WalkLadderHalfM = 0.45f, WalkStrutX = 0.55f, WalkStrutInM = 1.35f, WalkStrutTopM = 0.36f, WalkStrutTallM = 2.6f, WalkLegX = 0.55f, WalkBeamDownM = 0.32f, WalkSeatX = 0.7f, WalkFootX = 0.2f;
        public const int WalkHolds = 3, WalkGradeMost = 1, WalkGrades = 2 * WalkGradeMost + 1, WalkLongLooks = 1, WalkBendMost = 2, WalkBends = 2 * WalkBendMost + 1, WalkLadderRises = 3, WalkLadderLooks = 2;
        public const int WalkStrut = 0, WalkBeam = 1, WalkLegs = 2;
        public const int WalkShortAt = WalkLongLooks * WalkGrades * WalkHolds, WalkLadderAt = WalkShortAt + WalkBends * WalkGrades * WalkHolds, WalkVariants = WalkLadderAt + WalkLadderRises * WalkLadderLooks;

        static readonly float[] WalkBendCos = { 1f, 0.9925462f, 0.9063078f }, WalkBendSin = { 0f, 0.1218693f, 0.4226183f };

        public static void WalkTurn(int bend, ref float x, ref float z)
        {
            float c = WalkBendCos[Math.Abs(bend)], s = bend < 0 ? -WalkBendSin[-bend] : WalkBendSin[bend];
            (x, z) = (x * c - z * s, z * c + x * s);
        }

        public static int WalkBendOf(int variant) => variant < WalkShortAt || variant >= WalkLadderAt ? 0 : (variant - WalkShortAt) / (WalkGrades * WalkHolds) - WalkBendMost;

        public static int WalkVariant(bool two, int look, int bend, float grade, int hold) =>
            (two ? look % WalkLongLooks * WalkGrades * WalkHolds : WalkShortAt + (bend + WalkBendMost) * WalkGrades * WalkHolds) + (Math.Max(-WalkGradeMost, Math.Min(WalkGradeMost, (int)Math.Round(grade / WalkGradeStep))) + WalkGradeMost) * WalkHolds + hold;

        public static int WalkLadderVariant(int rise, int look) => WalkLadderAt + look % WalkLadderLooks * WalkLadderRises + rise - 1;

        public static int WalkLadderRise(int variant) => variant < WalkLadderAt ? 0 : (variant - WalkLadderAt) % WalkLadderRises + 1;

        public static int WalkHoldOf(int variant) => variant < WalkLadderAt ? variant % WalkHolds : -1;

        public static float WalkLengthM(int variant) => variant < WalkShortAt ? WalkKitM : 0.5f * WalkKitM;

        static void Walkway(ulong key, StructureLayout l)
        {
            int v = Deck("trail-walkway", key, WalkVariants);
            var f = Frame.Root(1 / WalkKitM);
            var rng = Rng.Stream(key, "trail-walkway");
            if (v >= WalkLadderAt) WalkLadder(l, key, f, ref rng, WalkLadderRise(v));
            else WalkSpan(l, key, f, ref rng, WalkLengthM(v), WalkBendOf(v), (v / WalkHolds % WalkGrades - WalkGradeMost) * WalkGradeStep, WalkHoldOf(v));
            for (int i = 0; i < l.Pieces.Count; i++)
            {
                var p = l.Pieces[i];
                p.Base = -2f * WalkPropM * f.U;
                l.Pieces[i] = p;
            }
        }

        static void WalkSpan(StructureLayout l, ulong key, in Frame f, ref Rng rng, float len, int bend, float grade, int hold)
        {
            float half = 0.5f * len + WalkLapM, ec = 1f, es = 0f;
            WalkTurn(bend, ref ec, ref es);
            float fan = 2f * es / len, bow = 0.5f * fan, flat = 0.5f * len - 0.004f;
            float Out(float at) => bow * (0.25f * len * len - at * at);
            for (float z = -flat; z < flat - 0.08f;)
            {
                float wide = Math.Min(rng.Range(0.16f, 0.31f), flat - z), thick = WalkPlankM * rng.Range(0.9f, 1.2f), a = -rng.Range(WalkRockX - 0.1f, WalkRockX + 0.14f), b = rng.Range(0.7f, 0.92f), yaw = rng.Range(-0.018f, 0.018f);
                if (flat - z - wide < 0.08f) wide = flat - z;
                float at = z + 0.5f * wide, s = fan * at, c = (float)Math.Sqrt(1f - s * s), mid = 0.5f * (a + b);
                Box(l, key, f, Out(at) + c * mid, -thick + rng.Range(-0.012f, 0.004f), at + s * mid, b - a, thick, wide * (1f + fan * mid) - rng.Range(0.008f, 0.03f), Plank, GX, 0, 1, c - s * yaw, s + c * yaw, 0, 0, 0, rng.Range(0.012f, 0.03f));
                Fan(l, fan * wide);
                z += wide;
            }
            Box(l, key, f, 0.5f * (0.8f - WalkRockX), -WalkPlankM, 0, 0.8f + WalkRockX, WalkPlankM, 2f * half * (1f + 0.5f * fan * (0.8f - WalkRockX)), Plank, GX, 2, 2);
            Fan(l, 2f * half * fan);
            float under = -WalkPlankM - WalkPoleM - 0.01f;
            for (int side = -1; side <= 1; side += 2)
            {
                float d = WalkPoleM * rng.Range(0.85f, 1.12f);
                Log(l, key, f, side * 0.5f * ec + rng.Range(-0.05f, 0.05f), -0.02f - WalkPlankM - d, rng.Range(-0.06f, 0.06f), 2f * half + side * es + rng.Range(0.06f, 0.2f), d, rng.Range(-0.02f, 0.02f), 1, Timber, 0, 1);
            }
            float bz = rng.Range(-0.1f, 0.1f) * len, deep = WalkBeamM * rng.Range(0.92f, 1.12f), top = under + 0.02f;
            if (hold == WalkLegs)
            {
                float reach = 0.8f + rng.Range(0f, 0.12f);
                Box(l, key, f, 0, top - deep, bz, 2f * reach, deep, WalkBeamM * rng.Range(0.85f, 1.1f), Timber, GX, 0, Tiers - 1, 1, rng.Range(-0.04f, 0.04f), 0, 0, 0, 0.02f);
                for (int side = -1; side <= 1; side += 2)
                {
                    float w = rng.Range(0.15f, 0.19f), foot = top - 0.5f * deep, tall = WalkPropM + foot;
                    Box(l, key, f, side * WalkLegX, -WalkPropM, bz - grade * 0.5f * tall, w, tall, w * rng.Range(0.9f, 1.05f), Timber, GV, 0, Tiers - 1, 1, 0, rng.Range(-0.012f, 0.012f), grade + rng.Range(-0.012f, 0.012f), 0, 0.02f);
                    Touch(l, f, side * WalkLegX, -WalkPropM, bz - grade * tall, 0.12f);
                }
            }
            else
            {
                float end = WalkRailX + rng.Range(0.16f, 0.38f);
                Box(l, key, f, 0.5f * (end - WalkBeamInM), top - deep, bz, end + WalkBeamInM, deep, WalkBeamM * rng.Range(0.85f, 1.1f), Timber, GX, 0, Tiers - 1, 1, rng.Range(-0.04f, 0.04f), 0, 0, 0, 0.02f);
                Touch(l, f, -WalkSeatX, top - deep, bz, 0.12f);
                if (hold == WalkStrut)
                {
                    float w = rng.Range(0.12f, 0.16f), lean = (WalkStrutX + WalkStrutInM) / WalkStrutTallM;
                    Box(l, key, f, 0.5f * (WalkStrutX - WalkStrutInM), -WalkStrutTopM - WalkStrutTallM, bz - grade * 0.5f * WalkStrutTallM, w, WalkStrutTallM, w * rng.Range(0.9f, 1.1f), Timber, GV, 0, Tiers - 1, 1, 0, lean, grade, 0, 0.015f);
                    float seat = (WalkStrutX + WalkFootX) / lean;
                    Touch(l, f, -WalkFootX, -WalkStrutTopM - seat, bz - grade * seat, 0.12f);
                }
            }
            float rail = WalkRailM + rng.Range(-0.04f, 0.05f);
            int posts = len > 1.5f ? rng.NextFloat() < 0.5f ? 2 : 1 : 1;
            for (int i = 0; i < posts; i++)
            {
                float d = rng.Range(0.09f, 0.125f), from = -0.46f, up = rail + rng.Range(0.05f, 0.24f), pz = posts == 1 ? rng.Range(-0.28f, 0.28f) * len : (i - 0.5f) * len * rng.Range(0.42f, 0.62f), mid = 0.5f * (from + up);
                Box(l, key, f, WalkRailX, from, pz + grade * mid, d, up - from, d * rng.Range(0.9f, 1.1f), Timber, GV, 0, 1, 1, 0, rng.Range(-0.035f, 0.035f), grade + rng.Range(-0.05f, 0.05f), 0, 0.018f);
                WalkLash(l, key, f, ref rng, WalkRailX, rail - 0.05f, pz + grade * rail, d + 0.04f);
                WalkLash(l, key, f, ref rng, WalkRailX, -0.2f, pz - 0.2f * grade, d + 0.04f);
            }
            for (int i = 0; i < 2; i++)
            {
                float d = i == 0 ? rng.Range(0.066f, 0.09f) : rng.Range(0.05f, 0.068f), y = i == 0 ? rail : 0.5f * rail + rng.Range(-0.06f, 0.06f), more = rng.Range(0.08f, 0.32f);
                Log(l, key, f, (WalkRailX - 0.05f) * ec + rng.Range(-0.015f, 0.015f), y, grade * y + rng.Range(-0.08f, 0.08f), 2f * (half + WalkRailX * es) + more, d, rng.Range(-0.012f, 0.012f), 1, Timber, 0, 1 - i);
            }
            int parts = (int)Math.Round(2f * len), halves = bend == 0 ? 1 : 2;
            for (int i = 0; i < parts * halves; i++)
            {
                float hx = 0.8f / halves, x = (2 * (i % halves) + 1 - halves) * hx, longer = 1f + fan * x;
                Solid(l, f, l.Columns.Count, x, ((i / halves + 0.5f) * len / parts - 0.5f * len) * longer, hx, 0.5f * len / parts * longer + 0.02f, under, 0);
            }
            for (int i = 0; i < parts; i++)
                Solid(l, f, l.Columns.Count, WalkRailX, ((i + 0.5f) * len / parts - 0.5f * len) * (1f + fan * WalkRailX), 0.05f, 0.5f * len / parts * (1f + fan * WalkRailX) + 0.02f, 0, WalkRailM);
        }

        static void Fan(StructureLayout l, float by)
        {
            var p = l.Pieces[l.Pieces.Count - 1];
            p.F = by;
            l.Pieces[l.Pieces.Count - 1] = p;
        }

        static void WalkLash(StructureLayout l, ulong key, in Frame f, ref Rng rng, float x, float y, float z, float d)
        {
            for (int i = 0; i < 3; i++) Round(l, key, f, x, y + 0.028f * i, z, d + rng.Range(0f, 0.012f), 0.026f, d + rng.Range(0f, 0.012f), Timber, GX, RoundStem, 0, 0);
        }

        static void WalkLadder(StructureLayout l, ulong key, in Frame f, ref Rng rng, int rise)
        {
            const float lean = 1f / WalkLadderLean;
            for (int side = -1; side <= 1; side += 2)
            {
                float w = rng.Range(0.09f, 0.115f), tall = rise + rng.Range(0.78f, 1.02f) + 0.12f, mid = 0.5f * tall - 0.12f;
                Box(l, key, f, side * (WalkLadderHalfM + 0.04f), -0.12f, lean * mid + 0.05f, w, tall, w * 1.3f, Timber, GV, 0, Tiers - 1, 1, 0, side * rng.Range(-0.01f, 0.02f), lean, 0, 0.018f);
                Touch(l, f, side * WalkLadderHalfM, -0.05f, 0, 0.06f);
            }
            int n = 4 * rise;
            for (int i = 1; i < n; i++)
            {
                float y = 0.25f * i, z = lean * y, thick = rng.Range(0.045f, 0.06f);
                Box(l, key, f, 0, y - thick + rng.Range(-0.008f, 0.004f), z, 2f * WalkLadderHalfM + rng.Range(0f, 0.14f), thick, rng.Range(0.17f, 0.21f), Plank, GX, 0, 1, 1, rng.Range(-0.02f, 0.02f), 0, 0, 0, 0.014f);
                Solid(l, f, l.Columns.Count, 0, z, WalkLadderHalfM, 0.1f, y - 0.05f, y);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                WalkLash(l, key, f, ref rng, side * (WalkLadderHalfM + 0.04f), 0.22f, lean * 0.22f + 0.05f, 0.14f);
                WalkLash(l, key, f, ref rng, side * (WalkLadderHalfM + 0.04f), rise - 0.28f, lean * (rise - 0.28f) + 0.05f, 0.14f);
            }
        }
    }
}
