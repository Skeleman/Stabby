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

        static void LogCabin(StructureLayout l, ulong key, in Frame f, out float sc, out float dx)
        {
            var rng = Rng.Stream(key, "log-cabin");
            float hx = rng.Range(1.8f, 2.0f), hz = rng.Range(1.35f, 1.5f), d = rng.Range(0.22f, 0.26f), rr = rng.Range(0.5f, 0.6f);
            int courses = rng.Range(8, 10);
            float step = 0.9f * d, wh = 0.12f + courses * step, e = 0.5f, verge = 0.35f;
            sc = rng.NextFloat() < 0.5f ? -1 : 1;
            dx = sc * rng.Range(0.3f, 0.6f);
            float wz = rng.Range(-0.3f, 0.3f);

            Box(l, key, f, 0, -0.3f, 0, 2 * hx + 0.3f, 0.42f, 2 * hz + 0.3f, Stone, GX, 0, 2);
            Box(l, key, f, 0, 0.12f, 0, 2 * hx, wh - 0.12f, 2 * hz, Timber, GX, 2, 2);
            for (int i = 0; i < courses; i++)
            {
                float y = 0.12f + i * step, half = (i & 1) == 0 ? 0 : 0.5f * step;
                for (int sg = -1; sg <= 1; sg += 2)
                {
                    float z = sg * hz, len = 2 * hx + rng.Range(0.35f, 0.5f);
                    if (sg > 0 && y < 1.75f)
                    {
                        float a = -0.5f * len, b = dx - 0.48f, c0 = dx + 0.48f, b1 = 0.5f * len;
                        Log(l, rng.NextU64(), f, 0.5f * (a + b), y + half, z, b - a, d, 1, 0, Timber, 0, 1);
                        Log(l, rng.NextU64(), f, 0.5f * (c0 + b1), y + half, z, b1 - c0, d, 1, 0, Timber, 0, 1);
                    }
                    else Log(l, rng.NextU64(), f, rng.Range(-0.05f, 0.05f), y + half, z, len, d, 1, 0, Timber, 0, 1);
                    float x = sg * hx, lz = 2 * hz + rng.Range(0.35f, 0.5f), sy = y + step * 0.5f - half;
                    if (sg == -sc && sy > 0.85f && sy < 1.5f)
                    {
                        float a = -0.5f * lz, b = wz - 0.32f, c0 = wz + 0.32f, b1 = 0.5f * lz;
                        Log(l, rng.NextU64(), f, x, sy, 0.5f * (a + b), b - a, d, 0, 1, Timber, 0, 1);
                        Log(l, rng.NextU64(), f, x, sy, 0.5f * (c0 + b1), b1 - c0, d, 0, 1, Timber, 0, 1);
                    }
                    else Log(l, rng.NextU64(), f, x, sy, rng.Range(-0.05f, 0.05f), lz, d, 0, 1, Timber, 0, 1);
                }
            }
            Box(l, key, f, dx, 0.12f, hz - 0.03f, 0.9f, 1.66f, 0.06f, Plank, GV, 0, 1);
            Box(l, key, f, dx, 1.78f, hz + 0.02f, 1.1f, 0.12f, 0.16f, Timber, GX, 0, 1);
            Box(l, key, f, -sc * (hx - 0.03f), 0.95f, wz, 0.06f, 0.55f, 0.6f, Plank, GV, 0, 1);

            float gh = hz * rr;
            for (int sx = -1; sx <= 1; sx += 2)
                Box(l, key, f, sx * hx, wh, 0, 0.16f, gh, hz + 0.05f, Plank, GV, 0, 2, 1, 0, 0, 0, (hz - 0.05f) / gh);
            Box(l, key, f, 0, wh + gh - 0.12f, 0, 2 * hx + 2 * verge, d, d, Timber, GX, 0, 1);

            float y0 = wh - e * rr, y1 = wh + gh, ym = 0.5f * (y0 + y1), sz = 0.12f / rr, rw = hx + verge;
            Cover(l, f, hx, hz, y0);
            for (int sg = -1; sg <= 1; sg += 2)
            {
                float bt = -sg / rr, zc = sg * (hz + 0.5f * sz - (ym - wh) / rr);
                Box(l, key, f, 0, y0, zc, 2 * rw, y1 - y0, sz, Plank, GV, 2, 2, 1, 0, 0, bt);
                for (float x = -rw; x < rw - 0.05f;)
                {
                    float w = Math.Min(rng.Range(0.24f, 0.34f), rw - x), lift = rng.Range(-0.03f, 0.02f);
                    Box(l, rng.NextU64(), f, x + 0.5f * w, y0 + lift, zc, w - 0.015f, y1 - y0 - lift, sz, Plank, GV, 0, 1, 1, 0, 0, bt);
                    x += w;
                }
            }

            float pd = rng.Range(1.0f, 1.2f), pt = y0 - 0.06f, pb = pt - rng.Range(0.3f, 0.38f), pw = 2 * hx - 0.3f;
            Box(l, key, f, 0, pb, hz + 0.5f * pd, pw, pt - pb, 0.1f, Plank, GV, 0, 1, 1, 0, 0, -pd / (pt - pb));
            for (int s = -1; s <= 1; s += 2)
            {
                float px = s * (0.5f * pw - 0.12f), pz = hz + pd - 0.12f;
                Round(l, rng.NextU64(), f, px, -0.15f, pz, 0.14f, pb + 0.15f, 0.14f, Timber, GV, RoundStem, 0, 1);
                Touch(l, f, px, 0, pz, 0.07f);
                Col(l, f, px, pz, 0.08f, 0, pb);
            }
            Log(l, rng.NextU64(), f, 0, pb - 0.12f, hz + pd - 0.12f, pw + 0.2f, 0.13f, 1, 0, Timber, 0, 1);

            for (int w = 0; w < 4; w++)
            {
                float h = w < 2 ? hx : hz;
                for (float t = -h; t <= h + 0.01f; t += 0.4f)
                {
                    if (w == 0 && Math.Abs(t - dx) < 0.55f) continue;
                    float x = w < 2 ? t : (w == 2 ? hx : -hx), z = w < 2 ? (w == 0 ? hz : -hz) : t;
                    Col(l, f, x, z, 0.2f, -0.3f, wh);
                }
            }
        }

        static void RangerHut(StructureLayout l, ulong key, in Frame f)
        {
            var rng = Rng.Stream(key, "ranger-hut");
            Yaw(ref rng, 0.08f, out float c, out float s);
            float ox = rng.Range(-0.3f, 0.3f);
            var hut = f.Child(ox, 0, HutZ, c, s, 0, 2, HutScale);
            LogCabin(l, rng.NextU64(), hut, out float sc, out float dx);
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
