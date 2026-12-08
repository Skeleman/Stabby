using System;

namespace Stabby.World
{
    public static partial class Structures
    {
        static void Cold(StructureLayout l, int before)
        {
            for (int k = before; k < l.Pieces.Count; k++)
            {
                var p = l.Pieces[k];
                if (p.M == Ember) p.M = Ash;
                l.Pieces[k] = p;
            }
        }

        static void LostCamp(StructureLayout l, ulong key, in Frame f)
        {
            var rng = Rng.Stream(key, "lost-camp");
            int pit = l.Pieces.Count, lights = l.Lights.Count;
            FirePit(l, rng.NextU64(), f);
            l.Lights.RemoveRange(lights, l.Lights.Count - lights);
            Cold(l, pit);

            int k0 = rng.Range(0, 16);
            float dx = Cos16(k0), dz = Sin16(k0), td = rng.Range(2.7f, 3.1f);
            var tent = f.Child(dx * td, 0, dz * td, -dz, dx);
            float len = rng.Range(2.2f, 2.6f), hw = rng.Range(1.0f, 1.2f), side = rng.NextFloat() < 0.5f ? -1 : 1;
            int sheet = l.Pieces.Count;
            ulong dye = Rng.Mix(key ^ 0x7F4A7C159E3779B9UL);
            Yaw(ref rng, 0.12f, out float c0, out float s0);
            Box(l, dye, tent, 0.2f * side, 0.004f, 0, 1.7f * hw, 0.012f, len * 0.95f, Cloth, GV, 0, 1, c0, s0);
            Yaw(ref rng, 0.4f, out float c1, out float s1);
            Box(l, dye, tent, -0.6f * side * hw, 0.01f, rng.Range(-0.3f, 0.3f), 0.9f * hw, 0.012f, 0.6f * len, Cloth, GV, 0, 1, c1, s1);
            float h = rng.Range(1.0f, 1.3f);
            Box(l, dye, tent, side * 0.7f * hw, 0, -0.5f * len, 0.03f, 0.55f * h, 0.8f * hw, Cloth, GV, 0, 1, 0, 1, 0, -side * 0.9f);
            for (int k = sheet; k < l.Pieces.Count; k++)
            {
                var p = l.Pieces[k];
                p.Key = dye;
                l.Pieces[k] = p;
            }
            Drape(l, sheet);
            Yaw(ref rng, 0.25f, out float rc, out float rs);
            Log(l, rng.NextU64(), tent, 0.1f * side, 0.03f, 0.15f * side, len + 0.3f, 0.05f, rs, rc, Timber, 0, 1);
            Box(l, rng.NextU64(), tent, 0, 0, -0.5f * len - 0.08f, 0.05f, h, 0.05f, Timber, GV, 0, 1, 1, 0, side * rng.Range(0.35f, 0.6f), rng.Range(-0.15f, 0.15f));
            Yaw(ref rng, 0.6f, out float pc, out float ps);
            Log(l, rng.NextU64(), tent, -0.4f * side, 0.025f, 0.5f * len + 0.3f, h, 0.05f, pc, ps, Timber, 0, 0);
            for (int e = -1; e <= 1; e += 2)
                Box(l, rng.NextU64(), tent, e * (hw + 0.06f), -0.04f, rng.Range(-0.4f, 0.4f) * len, 0.03f, 0.12f, 0.03f, Timber, GV, 0, 0, 1, 0, e * 0.3f);
            Col(l, tent, 0, 0, 0.9f, 0, 0.25f);

            int seats = rng.Range(1, 3);
            for (int i = 0; i < seats; i++)
            {
                int k = k0 + 6 + 4 * i + rng.Range(-1, 2);
                float sx = Cos16(k), sz = Sin16(k), sr = rng.Range(1.5f, 1.8f);
                Yaw(ref rng, 0.3f, out float c, out float s);
                LogSeat(l, rng.NextU64(), f.Child(sx * sr, 0, sz * sr, -sz * c - sx * s, sx * c - sz * s));
            }

            int gk = k0 + (rng.NextFloat() < 0.5f ? 3 : -3);
            float gr = rng.Range(1.8f, 2.4f);
            Yaw(ref rng, 0.9f, out float gc, out float gs);
            Round(l, rng.NextU64(), f, Cos16(gk) * gr, 0.15f, Sin16(gk) * gr, 0.3f, 0.28f, 0.28f, Iron, GV, RoundTube, 0, 1, gc, gs);
            int bk = k0 - 4 - rng.Range(0, 3);
            float br = rng.Range(2.4f, 3.2f), bd = rng.Range(0.19f, 0.23f);
            Yaw(ref rng, 0.9f, out float bc, out float bs);
            var roll = f.Child(Cos16(bk) * br, 0, Sin16(bk) * br, bc, bs);
            Round(l, rng.NextU64(), roll, 0, -0.04f * bd, 0, rng.Range(0.62f, 0.76f), 0.86f * bd, bd, Cloth, GX, RoundLog, 0, 1);
            if (rng.NextFloat() < 0.7f)
            {
                Yaw(ref rng, 0.9f, out float cc, out float cs);
                int ck = bk - 2;
                Crate(l, rng.NextU64(), f.Child(Cos16(ck) * rng.Range(2.8f, 3.5f), 0, Sin16(ck) * rng.Range(2.8f, 3.5f), cc, cs));
            }
            int scraps = rng.Range(2, 4);
            for (int i = 0; i < scraps; i++)
            {
                int k = rng.Range(0, 16);
                float r = rng.Range(2.2f, 4.2f);
                Yaw(ref rng, 0.9f, out float c, out float s);
                Log(l, rng.NextU64(), f, Cos16(k) * r, 0.02f, Sin16(k) * r, rng.Range(0.5f, 1.1f), rng.Range(0.04f, 0.07f), c, s, Timber, 0, 0);
            }
        }
    }

    public sealed partial class ObjectField
    {
        public string LostCampFault(ObjectInstance o) => Fitness(LostCamp, o.X, o.Z) == float.MinValue ? "is not on level ground" : null;
    }
}
