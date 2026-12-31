using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const int PadLengths = 6, PadPieces = 2 * PadLengths, PadSpoil = PadPieces * Styles, PadWorkVariants = PadSpoil + 1;
        public const float PadBack = 0.5f, PadBottom = -1f, PadSoilTop = -0.16f, PadLap = 0.09f, PadColumnM = 0.3f, PadCopeOutM = 0.02f, PadRailOutM = 0.065f;

        static readonly float[] PadLong = { 1.5f, 1.5f, 1f, 0.5f, 0.3f, 0.25f };
        static readonly float[] PadThick = { 0.14f, 0.14f, 0.14f, 0.05f, 0.11f };

        public static float PadWide(int variant) => variant >= PadSpoil ? 1f : PadLong[variant % PadLengths];

        public static float PadTooth(int style) => PadThick[style];

        public static int PadPiece(int style, bool coped, int length) => PadPieces * style + (coped ? 0 : PadLengths) + length;

        public static bool PadCoped(int variant) => variant < PadSpoil && variant % PadPieces < PadLengths;

        static void PadWork(ulong key, StructureLayout l)
        {
            int v = Deck("pad-work", key, PadWorkVariants);
            var f = Frame.Root(1);
            var rng = Rng.Stream(key, "pad-work");
            if (v == PadSpoil) { Spoil(l, key, f, ref rng); return; }
            int style = v / PadPieces;
            bool coped = PadCoped(v);
            ulong set = ObjectMeshes.Key("pad-work", 0, PadPiece(style, coped, 0));
            var even = Rng.Stream(set, "pad-rows");
            float wide = PadWide(v), tooth = PadTooth(style), top = coped ? PadSoilTop : 0f;
            void Slab(float from, float to, float y, float z, float h, float d, int m, int g, int lo, int hi, float batter = 0f) =>
                Box(l, set, f, 0.5f * (from + to - wide), y, z, to - from, h, d, m, g, lo, hi, 1, 0, 0, batter);
            Slab(tooth - 0.04f, wide + tooth - 0.04f, PadBottom, -0.5f * PadBack - 0.04f, top - PadBottom, PadBack - 0.08f, Soil, GV, 0, Tiers - 1);
            if (style == StyleAdobe)
            {
                if (coped)
                {
                    Slab(0f, wide + PadLap, -0.64f, -0.07f, 0.6f, 0.14f, Adobe, GV, 0, Tiers - 1, -0.04f);
                    Slab(0f, wide + PadLap, -0.06f, -0.09f, 0.1f, 0.2f, Adobe, GX, 0, 1);
                }
                Coursed(l, key, f, ref rng, ref even, wide, tooth, PadBottom, coped ? -0.62f : 0f, 0.11f, 0.004f);
            }
            else if (style == StyleStilt)
            {
                Slab(0f, wide + 0.01f, PadBottom, -0.03f, -PadBottom, 0.05f, Plank, GV, 2, Tiers - 1);
                foreach (float y in coped ? new[] { -0.24f, -0.66f } : new[] { -0.04f, -0.5f }) Slab(tooth + PadRailOutM, wide + tooth + PadRailOutM, y, 0.03f, 0.08f, 0.07f, Timber, GX, 0, 1);
                int planks = Math.Max(2, (int)(wide / 0.105f + 0.5f));
                float each = wide / planks;
                for (int k = 0; k < planks; k++)
                    Box(l, key, f, (k + 0.5f) * each - 0.5f * wide, PadBottom - 0.05f, -0.03f + rng.Range(-0.008f, 0.008f), each - rng.Range(0.006f, 0.014f), -PadBottom + 0.05f + (coped ? rng.Range(0f, 0.06f) : 0f), 0.05f, Plank, GV, 0, 1, 1, 0, rng.Range(-0.006f, 0.006f));
            }
            else if (style == StyleTropical)
            {
                Slab(0f, wide + PadLap, PadBottom, -0.06f, -PadBottom, 0.11f, Timber, GX, 2, Tiers - 1);
                const int logs = 9;
                float step = -PadBottom / logs;
                for (int j = 0; j < logs; j++)
                {
                    float o = (j & 1) * tooth;
                    Box(l, key, f, o, PadBottom + j * step, -0.06f, wide - 0.006f, step - 0.004f, 0.11f, Timber, GX, 0, 1, 1, 0, rng.Range(-0.01f, 0.01f));
                    if ((j & 1) == 0) continue;
                    int ties = wide >= 1f ? 2 : 1;
                    for (int k = 0; k < ties; k++) Box(l, key, f, (k + 0.5f) / ties * wide - 0.5f * wide, PadBottom + j * step + 0.01f, -0.2f, 0.1f, 0.1f, 0.4f, Timber, GZ, 0, 1);
                }
            }
            else
            {
                bool rough = style == StyleAlpine;
                Coursed(l, key, f, ref rng, ref even, wide, tooth, PadBottom, coped ? -0.04f : 0f, rough ? 0.15f : 0.11f, rough ? 0.02f : 0.006f);
                if (coped)
                {
                    float x = tooth + PadCopeOutM - 0.5f * wide;
                    foreach (float s in Shares(ref rng, wide, 0.16f, 0.26f))
                    {
                        Box(l, key, f, x + 0.5f * s, -0.05f, -0.1f + rng.Range(-0.006f, 0.006f), s - 0.006f, rng.Range(0.08f, 0.1f), 0.24f, Stone, GX, 0, 1, 1, 0, rng.Range(-0.04f, 0.04f));
                        x += s;
                    }
                }
            }
            int columns = Math.Max(1, (int)Math.Ceiling(wide / PadColumnM - 0.01f));
            for (int k = 0; k < columns; k++) Col(l, f, 0.2f + k * wide / columns - 0.5f * wide, -0.25f, 0.25f, PadBottom, coped ? 0.04f : 0f);
        }

        static List<float> Shares(ref Rng rng, float whole, float least, float most)
        {
            var parts = new List<float>();
            float sum = 0f;
            while (sum < whole)
            {
                float s = rng.Range(least, most);
                if (parts.Count > 0 && sum + 0.5f * s > whole) break;
                parts.Add(s);
                sum += s;
            }
            for (int k = 0; k < parts.Count; k++) parts[k] *= whole / sum;
            return parts;
        }

        static void Coursed(StructureLayout l, ulong key, in Frame f, ref Rng rng, ref Rng even, float wide, float tooth, float y0, float y1, float course, float yaw)
        {
            Box(l, key, f, 0.5f * PadLap, y0, -0.07f, wide + PadLap, y1 - y0, 0.14f, Stone, GX, 2, Tiers - 1);
            int row = 0;
            foreach (float ch in Shares(ref even, y1 - y0, 0.8f * course, 1.2f * course))
            {
                float x = (row++ & 1) * tooth - 0.5f * wide;
                foreach (float s in Shares(ref rng, wide, 1.6f * course, 3.2f * course))
                {
                    Yaw(ref rng, yaw, out float c, out float sn);
                    Box(l, key, f, x + 0.5f * s, y0, -0.07f + rng.Range(-0.008f, 0.008f), s - 0.008f, ch - 0.006f, 0.14f, Stone, GX, 0, 1, c, sn);
                    x += s;
                }
                y0 += ch;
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
