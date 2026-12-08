using System;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const int StepDepths = 4, StepWidths = 4, StepSlabs = StepDepths * StepWidths, StepVariants = StepSlabs + 4;
        public const float StepBury = 0.35f, StepStoneBury = 0.18f, StepSquare = SlabSquare;
        public static readonly float[] StepDepth = { 0.28f, 0.34f, 0.4f, 0.46f };
        public static readonly float[] StepWidth = { 0.55f, 0.7f, 0.85f, 1f };

        static void GradeStep(ulong key, StructureLayout l)
        {
            int v = Deck("grade-step", key, StepVariants);
            var f = Frame.Root(1);
            var rng = Rng.Stream(key, "grade-step");
            if (v >= StepSlabs)
            {
                float r = rng.Range(0.16f, 0.24f), h = r * rng.Range(0.9f, 1.4f);
                Yaw(ref rng, 0.4f, out float c, out float s);
                Hewn(l, key, f, 0, -StepStoneBury, 0, 2 * r * rng.Range(1f, 1.3f), h + StepStoneBury, 2 * r * rng.Range(0.75f, 0.95f), c, s, 0, Tiers - 1, Squareness, rng.Range(-0.06f, 0.06f));
                int bits = rng.Range(1, 3);
                for (int i = 0; i < bits; i++)
                {
                    float a = rng.Range(-1f, 1f), b = (i % 2 == 0 ? 1 : -1) * (float)Math.Sqrt(Math.Max(0f, 1 - a * a)), rr = r * rng.Range(0.3f, 0.5f), d = r + 0.8f * rr;
                    Hewn(l, key, f, a * d, -StepStoneBury, b * d, 2 * rr, rr + StepStoneBury, 2 * rr * rng.Range(0.7f, 1f), b, a, 0, 1, Squareness);
                }
                Col(l, f, 0, 0, r, -StepStoneBury, h);
                return;
            }
            float deep = StepDepth[v / StepWidths], w = StepWidth[v % StepWidths];
            Yaw(ref rng, 0.03f, out float sc, out float ss);
            float lean = rng.Range(-0.03f, 0.03f), taper = rng.Range(0f, 0.1f), cut = w * rng.Range(0.35f, 0.65f), gap = 0.012f;
            Hewn(l, key, f, 0, -StepBury, 0.5f * deep, w, StepBury, deep, sc, ss, Tiers - 1, Tiers - 1, StepSquare, lean, 0, taper);
            Hewn(l, key, f, sc * (0.5f * cut - 0.5f * w), -StepBury, 0.5f * deep + ss * (0.5f * cut - 0.5f * w), cut - gap, StepBury, deep * rng.Range(0.92f, 1f), sc, ss, 0, Tiers - 2, StepSquare, lean, 0, taper);
            Hewn(l, key, f, sc * (0.5f * cut), -StepBury, 0.5f * deep + ss * (0.5f * cut), w - cut - gap, StepBury - rng.Range(0f, 0.02f), deep * rng.Range(0.92f, 1f), sc, ss, 0, Tiers - 2, StepSquare, rng.Range(-0.03f, 0.03f), 0, taper);
            float cr = Math.Min(0.2f, 0.5f * deep);
            for (float x = -0.5f * w + cr; x < 0.5f * w; x += 2 * cr) Col(l, f, Math.Min(x, 0.5f * w - cr), 0.5f * deep, cr, -StepBury, 0);
        }
    }
}
