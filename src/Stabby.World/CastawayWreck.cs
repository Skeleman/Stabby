using System;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const float CastawayU = 1 / 20f, CastawayHullZ = 2.5f;

        static void CastawayWreck(StructureLayout l, ulong key, in Frame f)
        {
            var rng = Rng.Stream(key, "castaway-wreck");
            Shipwreck(l, rng.NextU64(), f.Child(0, 0, CastawayHullZ));

            float cx = rng.Range(-2.5f, 2.5f), cz = rng.Range(-6.2f, -5.4f);
            Yaw(ref rng, 0.3f, out float c, out float s);
            var camp = f.Child(cx, 0, cz, c, s);
            float w = rng.Range(2.2f, 2.6f), d = rng.Range(1.6f, 1.9f), h = rng.Range(1.3f, 1.6f);
            for (int e = -1; e <= 1; e += 2)
            {
                Round(l, rng.NextU64(), camp, e * 0.5f * w, -0.2f, -0.5f * d, 0.1f, h + 0.2f, 0.1f, Timber, GV, RoundStem, 0, 1);
                Touch(l, camp, e * 0.5f * w, 0, -0.5f * d, 0.06f);
                Col(l, camp, e * 0.5f * w, -0.5f * d, 0.06f, 0, h);
            }
            Log(l, rng.NextU64(), camp, 0, h - 0.04f, -0.5f * d, w + 0.4f, 0.09f, 1, 0, Timber, 0, 1);
            int sail = l.Pieces.Count;
            ulong dye = Rng.Mix(key ^ 0x7F4A7C159E3779B9UL);
            Box(l, dye, camp, 0, 0, 0.5f * d, w, h, 0.02f, Cloth, GV, 0, 2, 1, 0, 0, -d / h);
            Box(l, dye, camp, -0.5f * w, 0, 0.5f * d - 0.05f, 0.02f, 0.85f * h, 0.9f * d, Cloth, GV, 0, 1, 1, 0, 0, -0.9f * d / h, 0.4f);
            for (int k = sail; k < l.Pieces.Count; k++)
            {
                var p = l.Pieces[k];
                p.Key = dye;
                l.Pieces[k] = p;
            }
            Col(l, camp, 0, 0, 0.6f * d, 0, h);

            int pit = l.Pieces.Count, lights = l.Lights.Count;
            float fx = cx + rng.Range(-0.6f, 0.6f), fz = cz - d - rng.Range(1.1f, 1.4f);
            FirePit(l, rng.NextU64(), f.Child(fx, 0, fz, 1, 0, 0, 2, 0.85f));
            l.Lights.RemoveRange(lights, l.Lights.Count - lights);
            Cold(l, pit);

            Yaw(ref rng, 0.6f, out float bc, out float bs);
            Crate(l, rng.NextU64(), f.Child(cx + 0.5f * w + rng.Range(0.6f, 0.9f), 0, cz + rng.Range(-0.2f, 0.4f), bc, bs));
            if (rng.NextFloat() < 0.6f)
                Barrel(l, rng.NextU64(), f.Child(cx - 0.5f * w - rng.Range(0.6f, 0.8f), 0, cz + rng.Range(-0.3f, 0.3f)));
            int planks = rng.Range(3, 6);
            for (int i = 0; i < planks; i++)
            {
                Yaw(ref rng, 0.9f, out float pc, out float ps);
                Box(l, rng.NextU64(), f, rng.Range(-4.5f, 4.5f), 0, rng.Range(-3.5f, -1.5f), rng.Range(1.2f, 2.4f), 0.05f, 0.22f, Plank, GX, 0, 0, pc, ps);
            }
            Yaw(ref rng, 0.4f, out float oc, out float os);
            Box(l, rng.NextU64(), f, cx + rng.Range(-1.5f, 1.5f), 0, cz - d - rng.Range(2.4f, 3.0f), 0.08f, 1.9f, 0.08f, Timber, GV, 0, 1, oc, os, rng.Range(-0.15f, 0.15f), 0.1f);
        }
    }
}
