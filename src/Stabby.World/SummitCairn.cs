using System;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const float SummitU = 1 / 10f;

        static float TallCairn(StructureLayout l, ulong key, in Frame f)
        {
            var rng = Rng.Stream(key, "tall-cairn");
            float h = rng.Range(2.6f, 3.3f), r0 = rng.Range(0.9f, 1.1f), y = -0.1f;
            int layers = rng.Range(10, 13);
            float lh = (h + 0.1f) / layers;
            for (int j = 0; j < layers; j++)
            {
                float t = j / (float)layers, r = r0 * (1 - 0.72f * t), st = 0.42f * (1 - 0.45f * t), sy = lh * rng.Range(1.05f, 1.2f);
                int count = Math.Max(4, Math.Min(16, (int)(6.2831853f * r / (st * 0.9f) + 0.5f)));
                int off = rng.Range(0, 16);
                for (int i = 0; i < count; i++)
                {
                    int k = off + i * 16 / count;
                    float dx = Cos16(k), dz = Sin16(k), rr = r * rng.Range(0.93f, 1.04f);
                    Hewn(l, rng.NextU64(), f, dx * rr, y + rng.Range(-0.03f, 0.03f), dz * rr, st * rng.Range(1f, 1.3f), sy * rng.Range(0.85f, 1.05f), st * rng.Range(0.7f, 0.9f), -dz, dx, 0, 1, Squareness, 0, 0, 0.08f);
                }
                Hewn(l, key, f, 0, y, 0, 1.8f * r, sy, 1.8f * r, 1, 0, 0, 1, Squareness);
                int pd = rng.Range(0, 16);
                Hewn(l, key, f, 0, y, 0, 2 * r + 0.8f * st, lh * 1.1f, 2 * r + 0.8f * st, Cos16(pd), Sin16(pd), 2, 2, Squareness);
                Col(l, f, 0, 0, r + 0.4f * st, y, y + lh);
                y += lh;
            }
            float cap = r0 * 0.3f;
            int td = rng.Range(0, 16);
            Hewn(l, rng.NextU64(), f, 0, y, 0, cap, 0.22f, 0.8f * cap, Cos16(td), Sin16(td), 0, 2, Squareness);
            Touch(l, f, 0, 0, 0, r0);
            return y + 0.22f;
        }

        static void SummitCairn(StructureLayout l, ulong key, in Frame f)
        {
            var rng = Rng.Stream(key, "summit-cairn");
            float top = TallCairn(l, rng.NextU64(), f);

            int wk = rng.Range(0, 16);
            int stones = rng.Range(7, 11);
            float wr = rng.Range(2.3f, 2.7f);
            for (int i = 0; i < stones; i++)
            {
                int k = wk * 4 - 14 + 28 * i / (stones - 1);
                float a = k / 4f, t = a - (int)Math.Floor(a);
                int ka = (int)Math.Floor(a);
                float cx = Cos16(ka) + t * (Cos16(ka + 1) - Cos16(ka)), cz = Sin16(ka) + t * (Sin16(ka + 1) - Sin16(ka));
                float n = (float)Math.Sqrt(cx * cx + cz * cz);
                cx /= n; cz /= n;
                float r = wr * rng.Range(0.95f, 1.05f), sy = rng.Range(0.35f, 0.6f) * (1 - 0.5f * Math.Abs(i - 0.5f * (stones - 1)) / stones);
                Hewn(l, rng.NextU64(), f, cx * r, -0.12f, cz * r, rng.Range(0.6f, 0.85f), sy + 0.12f, rng.Range(0.4f, 0.55f), -cz, cx, 0, 1, Squareness, rng.Range(-0.08f, 0.08f));
                if (rng.NextFloat() < 0.5f)
                    Hewn(l, rng.NextU64(), f, cx * r, sy - 0.04f, cz * r, rng.Range(0.4f, 0.6f), rng.Range(0.18f, 0.26f), rng.Range(0.3f, 0.42f), -cz, cx, 0, 0, Squareness);
                Col(l, f, cx * r, cz * r, 0.25f, 0, sy);
            }

            int small = rng.Range(2, 5);
            for (int i = 0; i < small; i++)
            {
                int k = wk + 8 + (i - small / 2) * 2 + rng.Range(0, 2);
                float r = rng.Range(3.0f, 4.2f), sc = rng.Range(0.7f, 1.1f);
                int d = rng.Range(0, 16);
                Cairn(l, rng.NextU64(), f.Child(Cos16(k) * r, -0.02f, Sin16(k) * r, Cos16(d), Sin16(d), 0, Tiers - 1, sc));
            }

            float ph = rng.Range(1.0f, 1.3f), pb = top - 0.45f;
            Round(l, rng.NextU64(), f, 0, pb, 0, 0.09f, ph + 0.45f, 0.09f, Timber, GV, RoundStem, 0, 1);
            ulong dye = Rng.Mix(key ^ 0x7F4A7C159E3779B9UL);
            float wc = Cos16(wk + 8), ws = Sin16(wk + 8);
            Box(l, dye, f, 0.25f * wc, top + ph - 0.45f, 0.25f * ws, 0.5f, 0.32f, 0.01f, Cloth, GV, 0, 1, wc, ws, 0, 0, -0.3f);
            Col(l, f, 0, 0, 0.05f, top, top + ph);
        }
    }

    public sealed partial class ObjectField
    {
        public string SummitFault(ObjectInstance o) => Fitness(SummitCairn, o.X, o.Z) == float.MinValue ? "is not on a rise" : null;
    }
}
