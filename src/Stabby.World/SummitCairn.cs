using System;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const float SummitU = 1 / 10f;

        static void SummitCairn(StructureLayout l, ulong key, in Frame f)
        {
            var rng = Rng.Stream(key, "summit-cairn");
            float big = rng.Range(2.0f, 2.5f);
            int d0 = rng.Range(0, 16);
            Cairn(l, rng.NextU64(), f.Child(0, -0.04f, 0, Cos16(d0), Sin16(d0), 0, Tiers - 1, big));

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

            int pk = wk + 8 + rng.Range(-1, 2);
            float px = Cos16(pk) * 1.3f, pz = Sin16(pk) * 1.3f, ph = rng.Range(2.4f, 2.9f);
            Round(l, rng.NextU64(), f, px, -0.3f, pz, 0.09f, ph + 0.3f, 0.09f, Timber, GV, RoundStem, 0, 1);
            ulong dye = Rng.Mix(key ^ 0x7F4A7C159E3779B9UL);
            float wc = Cos16(wk + 8), ws = Sin16(wk + 8);
            Box(l, dye, f, px + 0.25f * wc, ph - 0.45f, pz + 0.25f * ws, 0.5f, 0.32f, 0.01f, Cloth, GV, 0, 1, wc, ws, 0, 0, -0.3f);
            for (int i = 0; i < 3; i++)
            {
                int k = pk + 5 * i + rng.Range(0, 2);
                float r = rng.Range(0.18f, 0.25f);
                Hewn(l, rng.NextU64(), f, px + Cos16(k) * r, -0.06f, pz + Sin16(k) * r, 0.24f, 0.16f, 0.18f, Cos16(k), Sin16(k), 0, 0, Squareness);
            }
            Touch(l, f, px, 0, pz, 0.05f);
            Col(l, f, px, pz, 0.05f, 0, ph);
        }
    }

    public sealed partial class ObjectField
    {
        public string SummitFault(ObjectInstance o) => Fitness(SummitCairn, o.X, o.Z) == float.MinValue ? "is not on a rise" : null;
    }
}
