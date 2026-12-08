using System;

namespace Stabby.World
{
    public static partial class Structures
    {
        static void FoodCache(StructureLayout l, ulong key, ref Rng rng, in Frame f)
        {
            float w = rng.Range(1.1f, 1.3f), d = rng.Range(1.0f, 1.2f), h = rng.Range(2.1f, 2.4f);
            for (int i = 0; i < 4; i++)
            {
                float x = (i & 1) == 0 ? -0.5f * w : 0.5f * w, z = (i & 2) == 0 ? -0.5f * d : 0.5f * d;
                Round(l, rng.NextU64(), f, x, -0.15f, z, 0.14f, h + 0.15f, 0.14f, Timber, GV, RoundStem, 0, 1);
                Box(l, key, f, x, h - 0.75f, z, 0.2f, 0.25f, 0.2f, Iron, GV, 0, 0);
                Touch(l, f, x, 0, z, 0.08f);
                Col(l, f, x, z, 0.08f, 0, h);
            }
            for (int e = -1; e <= 1; e += 2)
                Log(l, rng.NextU64(), f, 0, h, e * 0.5f * d, w + 0.3f, 0.1f, 1, 0, Timber, 0, 1);
            int boards = rng.Range(6, 8);
            for (int i = 0; i < boards; i++)
            {
                float x = (i - 0.5f * (boards - 1)) * (w + 0.2f) / boards;
                Box(l, rng.NextU64(), f, x, h + 0.05f, 0, (w + 0.2f) / boards * 0.94f, 0.04f, d + 0.25f, Plank, GZ, 0, 1);
            }
            float bh = rng.Range(0.6f, 0.75f);
            Box(l, rng.NextU64(), f, 0, h + 0.09f, 0, 0.85f * w, bh, 0.8f * d, Plank, GX, 0, 1, 1, 0, 0, 0, 0.04f);
            Box(l, rng.NextU64(), f, 0, h + 0.09f + bh, 0, 0.95f * w, 0.06f, 0.9f * d, Plank, GX, 0, 1, 1, 0, 0, 0, 0, 0.02f);
            float lx = rng.Range(-0.2f, 0.2f), foot = rng.Range(0.8f, 1.0f);
            for (int e = -1; e <= 1; e += 2)
                Box(l, rng.NextU64(), f, lx + e * 0.2f, 0, 0.5f * d + foot, 0.06f, h + 0.1f, 0.06f, Timber, GV, 0, 1, 1, 0, 0, -foot / h);
            int rungs = 5;
            for (int i = 1; i <= rungs; i++)
            {
                float t = i / (rungs + 1f);
                Box(l, rng.NextU64(), f, lx, t * h, 0.5f * d + foot * (1 - t), 0.46f, 0.04f, 0.04f, Timber, GX, 0, 0);
            }
        }

        static void RangerHut(StructureLayout l, ulong key, in Frame f)
        {
            var rng = Rng.Stream(key, "ranger-hut");
            Yaw(ref rng, 0.08f, out float c, out float s);
            float ox = rng.Range(-0.3f, 0.3f);
            var hut = f.Child(ox, 0, HutZ, c, s, 0, 2, HutScale);
            HermitHut(l, rng.NextU64(), hut, out float sc, out float dx);
            float gable = HutScale * 2.2f, front = HutZ + HutScale * 1.7f, ds = ox + dx * HutScale;

            LogPile(l, ref rng, hut.Child(-sc * (2.2f + 0.65f), 0, rng.Range(0.2f, 0.5f), 0, 1, 0, 2, 1.6f));
            LogPile(l, ref rng, hut.Child(-sc * (2.2f + 0.65f), 0, -1.15f + rng.Range(-0.05f, 0.05f), 0, 1, 0, 2, 1.4f));
            ChoppingBlock(l, rng.NextU64(), ref rng, f.Child(ox - sc * (gable + rng.Range(1.0f, 1.4f)), 0, front + rng.Range(0.4f, 0.9f)));

            Yaw(ref rng, 0.15f, out c, out s);
            DryingRack(l, rng.NextU64(), ref rng, f.Child(-sc * rng.Range(3.3f, 3.8f), 0, rng.Range(2.4f, 3.0f), c, s));

            Yaw(ref rng, 0.2f, out c, out s);
            FoodCache(l, rng.NextU64(), ref rng, f.Child(sc * rng.Range(3.4f, 3.9f), 0, rng.Range(1.6f, 2.4f), c, s));

            Barrel(l, rng.NextU64(), f.Child(ox + sc * (gable + 0.35f), 0, front - 0.1f));
            Yaw(ref rng, 0.12f, out c, out s);
            LogSeat(l, rng.NextU64(), f.Child(ds + (ds > 0 ? -1 : 1) * rng.Range(1.3f, 1.5f), 0, front + 0.75f, c, s));
            FirePit(l, rng.NextU64(), f.Child((ds > 0 ? -1 : 1) * rng.Range(0.9f, 1.3f), 0, rng.Range(3.6f, 4.0f), 1, 0, 0, 2, 0.75f));

            Yaw(ref rng, 0.3f, out c, out s);
            float tx = sc * rng.Range(1.0f, 1.6f), tz = rng.Range(4.6f, 5.2f);
            Box(l, rng.NextU64(), f, tx, -0.2f, tz, 0.12f, 1.55f, 0.12f, Timber, GV, 0, 1, c, s, 0, 0, -0.1f);
            Box(l, rng.NextU64(), f, tx, 1.05f, tz + 0.07f, 0.34f, 0.24f, 0.03f, Plank, GX, 0, 1, c, s);
            Touch(l, f, tx, 0, tz, 0.06f);
            Col(l, f, tx, tz, 0.06f, 0, 1.35f);
        }
    }

    public sealed partial class ObjectField
    {
        public string RangerFault(ObjectInstance o) => Fitness(RangerHut, o.X, o.Z) == float.MinValue ? "is not on level ground in deep woods" : null;
    }
}
