using System;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const int PadWorkVariants = 6, PadSpoil = 5;
        public const float PadHalfX = 0.5f * ObjectField.PadWallWide, PadBack = 0.5f, PadBottom = -1f, PadSoilTop = -0.16f;

        static void PadWork(ulong key, StructureLayout l)
        {
            int v = Deck("pad-work", key, PadWorkVariants);
            var f = Frame.Root(1);
            var rng = Rng.Stream(key, "pad-work");
            if (v == PadSpoil) { Spoil(l, key, f, ref rng); return; }
            Box(l, key, f, 0, PadBottom, -0.5f * PadBack - 0.04f, 2 * PadHalfX - 0.24f, PadSoilTop - PadBottom, PadBack - 0.08f, Soil, GV);
            if (v == StyleAdobe)
            {
                Coursed(l, key, f, ref rng, PadBottom, -0.62f, 0.11f, 0.004f);
                Box(l, key, f, 0, -0.64f, -0.07f, 2 * PadHalfX - 0.02f, 0.6f, 0.14f, Adobe, GV, 0, Tiers - 1, 1, 0, 0, 0.04f);
                Box(l, key, f, 0, -0.06f, -0.09f, 2 * PadHalfX, 0.1f, 0.2f, Adobe, GX, 0, 1);
            }
            else if (v == StyleStilt)
            {
                for (float x = -PadHalfX + 0.05f; x < PadHalfX; x += rng.Range(0.1f, 0.12f))
                    Box(l, key, f, x, PadBottom - 0.05f, -0.03f + rng.Range(-0.008f, 0.008f), rng.Range(0.085f, 0.1f), -PadBottom + 0.05f + rng.Range(0f, 0.06f), 0.05f, Plank, GV, 0, 1, 1, 0, rng.Range(-0.01f, 0.01f));
                Box(l, key, f, 0, PadBottom, -0.03f, 2 * PadHalfX, -PadBottom, 0.05f, Plank, GV, 2, Tiers - 1);
                Box(l, key, f, 0, -0.24f, 0.03f, 2 * PadHalfX + 0.06f, 0.08f, 0.07f, Timber, GX, 0, 1);
                Box(l, key, f, 0, -0.66f, 0.03f, 2 * PadHalfX + 0.06f, 0.08f, 0.07f, Timber, GX, 0, 1);
            }
            else if (v == StyleTropical)
            {
                int j = 0;
                for (float y = PadBottom; y < -0.02f; y += 0.115f, j++)
                {
                    Box(l, key, f, rng.Range(-0.03f, 0.03f), y, -0.06f, 2 * PadHalfX + rng.Range(0f, 0.1f), 0.11f, 0.11f, Timber, GX, 0, 1, 1, 0, rng.Range(-0.01f, 0.01f));
                    if ((j & 1) == 1)
                        for (int k = -1; k <= 1; k += 2) Box(l, key, f, k * (PadHalfX - 0.12f), y + 0.02f, -0.2f, 0.1f, 0.1f, 0.4f, Timber, GZ, 0, 1);
                }
                Box(l, key, f, 0, PadBottom, -0.06f, 2 * PadHalfX, -PadBottom, 0.11f, Timber, GX, 2, Tiers - 1);
            }
            else
            {
                bool rough = v == StyleAlpine;
                Coursed(l, key, f, ref rng, PadBottom, -0.04f, rough ? 0.15f : 0.11f, rough ? 0.02f : 0.006f);
                for (float x = -PadHalfX; x < PadHalfX - 0.02f;)
                {
                    float s = Math.Min(rng.Range(0.16f, 0.26f), PadHalfX - x);
                    Box(l, key, f, x + 0.5f * s, -0.05f, -0.1f + rng.Range(-0.006f, 0.006f), s - 0.006f, rng.Range(0.08f, 0.1f), 0.24f, Stone, GX, 0, 1, 1, 0, rng.Range(-0.04f, 0.04f));
                    x += s;
                }
            }
            for (float x = -PadHalfX + 0.2f; x < PadHalfX; x += 0.3f) Col(l, f, x, -0.25f, 0.25f, PadBottom, 0.04f);
        }

        static void Coursed(StructureLayout l, ulong key, in Frame f, ref Rng rng, float y0, float y1, float course, float yaw)
        {
            Box(l, key, f, 0, y0, -0.07f, 2 * PadHalfX, y1 - y0, 0.14f, Stone, GX, 2, Tiers - 1, 1, 0, 0, 0.05f);
            for (float y = y0; y < y1 - 0.02f;)
            {
                float ch = Math.Min(course * rng.Range(0.8f, 1.2f), y1 - y);
                for (float x = -PadHalfX + rng.Range(-0.12f, 0f); x < PadHalfX;)
                {
                    float s = rng.Range(1.6f, 3.2f) * course, a = Math.Max(x, -PadHalfX), e = Math.Min(x + s, PadHalfX);
                    if (e - a > 0.02f)
                    {
                        Yaw(ref rng, yaw, out float c, out float sn);
                        Box(l, key, f, 0.5f * (a + e), y, -0.07f + rng.Range(-0.008f, 0.008f), e - a - 0.008f, ch - 0.006f, 0.14f, Stone, GX, 0, 1, c, sn);
                    }
                    x += s;
                }
                y += ch;
            }
        }

        static void Spoil(StructureLayout l, ulong key, in Frame f, ref Rng rng)
        {
            int heaps = rng.Range(3, 6);
            for (int k = 0; k < heaps; k++)
            {
                float r = rng.Range(0.18f, 0.32f), a = rng.Range(0f, 6.2832f), d = k == 0 ? 0 : rng.Range(0.1f, 0.3f);
                int dir = rng.Range(0, 16);
                Box(l, key, f, d * (float)Math.Cos(a), -0.06f, d * (float)Math.Sin(a), 2 * r, r * rng.Range(0.6f, 1f), 2 * r * rng.Range(0.7f, 1f), Soil, GV, 0, Tiers - 1, Cos16(dir), Sin16(dir), 0, 0, 0.6f);
            }
            int stones = rng.Range(3, 7);
            for (int k = 0; k < stones; k++)
            {
                float s = rng.Range(0.06f, 0.12f), a = rng.Range(0f, 6.2832f), d = rng.Range(0.15f, 0.45f);
                int dir = rng.Range(0, 16);
                Box(l, key, f, d * (float)Math.Cos(a), -0.3f * s, d * (float)Math.Sin(a), s * rng.Range(1.1f, 1.6f), s * rng.Range(0.6f, 0.9f), s, Stone, GX, 0, 1, Cos16(dir), Sin16(dir));
            }
        }
    }
}
