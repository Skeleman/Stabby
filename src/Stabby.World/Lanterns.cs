using System;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const float HangingLanternM = 0.5f, PostLanternM = 1f, HandTorchM = 0.6f, BeaconFireM = 1f;

        static void WallTorch(StructureLayout l, ulong key, in Frame f)
        {
            var rng = Rng.Stream(key, "wall-torch");
            Torch(l, key, f, ref rng, ObjectPart.WallTorch);
        }

        static void HandTorch(StructureLayout l, ulong key, in Frame f)
        {
            var rng = Rng.Stream(key, "hand-torch");
            Torch(l, key, f.Child(0, -0.16f, 0), ref rng, ObjectPart.HandTorch);
        }

        static void Torch(StructureLayout l, ulong key, in Frame f, ref Rng rng, int shape)
        {
            float h = rng.Range(0.44f, 0.54f), w = rng.Range(0.04f, 0.05f);
            int turn = rng.Range(0, 16);
            Box(l, key, f, 0, 0, 0, 0.7f * w, h, 0.7f * w, Timber, GV, 0, Tiers - 1, Cos16(turn), Sin16(turn));
            Box(l, key, f, 0, h - 0.14f, 0, w + 0.03f, 0.05f, w + 0.03f, Iron, GV, 0, 0, Cos16(turn), Sin16(turn));
            Box(l, key, f, 0, h - 0.13f, 0, w + 0.02f, 0.12f, w + 0.02f, Ember, GV, 0, 1, Cos16(turn + 2), Sin16(turn + 2));
            l.Lights.Add(new StructureLight { X = f.X, Y = f.Y + f.U * (h + 0.05f), Z = f.Z, Shape = shape });
        }

        static void HangingLantern(StructureLayout l, ulong key, in Frame f)
        {
            var rng = Rng.Stream(key, "hanging-lantern");
            float g = rng.Range(0.11f, 0.14f), h = rng.Range(0.16f, 0.21f), drop = rng.Range(0.06f, 0.14f);
            int turn = rng.Range(0, 16);
            var r = f.Child(0, 0, 0, Cos16(turn), Sin16(turn));
            Box(l, key, r, 0, -drop, 0, 0.012f, drop, 0.012f, Iron, GV, 0, 1);
            LanternBody(l, key, r, g, h, -drop - 0.05f, 0);
        }

        static void LanternBody(StructureLayout l, ulong key, in Frame r, float g, float h, float top, int indoor)
        {
            float low = top - h;
            Box(l, key, r, 0, top, 0, g + 0.05f, 0.05f, g + 0.05f, Iron, GV);
            Box(l, key, r, 0, top + 0.05f, 0, 0.5f * g, 0.03f, 0.5f * g, Iron, GV, 0, 0, Cos16(2), Sin16(2));
            Box(l, key, r, 0, low - 0.03f, 0, g + 0.03f, 0.03f, g + 0.03f, Iron, GV);
            float e = 0.5f * g;
            for (int k = 0; k < 4; k++)
                Box(l, key, r, (k & 1) == 0 ? -e : e, low, (k & 2) == 0 ? -e : e, 0.016f, h, 0.016f, Iron, GV, 0, 0);
            l.Lights.Add(new StructureLight { X = r.X, Y = r.Y + r.U * (low + 0.5f * h), Z = r.Z, Shape = ObjectPart.HangingLantern, Indoor = indoor });
        }

        static void BedsideLantern(StructureLayout l, ulong key, in Frame f, in ObjectColumn seat)
        {
            var rng = Rng.Stream(key, "bedside-lantern");
            rng.NextFloat();
            float g = rng.Range(0.12f, 0.15f), h = rng.Range(0.17f, 0.22f);
            int turn = rng.Range(0, 16);
            var r = f.Child(rng.Range(-0.12f, 0.12f), (seat.Top - f.Y) / f.U, rng.Range(-0.12f, 0.12f), Cos16(turn), Sin16(turn));
            LanternBody(l, key, r, g, h, h + 0.03f, 1);
        }

        static void HearthFire(StructureLayout l, ulong key, in Frame h, float x, float sc)
        {
            var rng = Rng.Stream(key, "hearth-fire");
            float bed = rng.Range(0.75f, 0.95f), glow = rng.Range(0.05f, 0.09f), z = rng.Range(-0.06f, 0.06f);
            int turn = rng.Range(6, 10);
            Box(l, key, h, x - sc * 0.03f, Fy + 0.1f, 0, 0.36f, glow, bed, Ember, GZ);
            Box(l, key, h, x - sc * 0.06f, Fy + 0.24f, z, 0.11f, 0.11f, rng.Range(0.34f, 0.46f), Ember, GZ, 0, 1, Cos16(turn), Sin16(turn));
            var p = h.Child(x - sc * 0.55f, Fy + 0.75f, z);
            l.Lights.Add(new StructureLight { X = p.X, Y = p.Y, Z = p.Z, Shape = ObjectPart.FirePit, Indoor = 1 });
        }

        static void BeaconFire(StructureLayout l, ulong key, in Frame f)
        {
            var rng = Rng.Stream(key, "beacon-fire");
            Box(l, key, f, 0, 0, 0, 1.2f, 0.06f, 1.2f, Ember, GX, 0, 2);
            for (int i = 0; i < 16; i++)
            {
                int k = rng.Range(0, 16);
                float px = (i % 4 - 1.5f) * 0.22f + rng.Range(-0.04f, 0.04f), pz = (i / 4 - 1.5f) * 0.22f + rng.Range(-0.04f, 0.04f);
                float high = 0.12f + 0.16f * Math.Max(0, 1 - 4 * (px * px + pz * pz)) + rng.Range(0f, 0.05f);
                Box(l, rng.NextU64(), f, px, 0.03f, pz, rng.Range(0.17f, 0.24f), high, rng.Range(0.16f, 0.22f), i % 5 == 2 ? Charred : Ember, GV, 0, i % 2, Cos16(k), Sin16(k), rng.Range(-0.25f, 0.25f), 0, 0.4f);
            }
            l.Lights.Add(new StructureLight { X = f.X, Y = f.Y + f.U * 0.5f, Z = f.Z, Shape = ObjectPart.BeaconFire });
        }

        static void Bracket(StructureLayout l, ulong key, in Frame f, float reach)
        {
            Box(l, key, f, 0, -0.12f, 0.01f, 0.07f, 0.24f, 0.02f, Iron, GV, 0, 0);
            Box(l, key, f, 0, -0.02f, 0.5f * reach, 0.028f, 0.028f, reach, Iron, GZ, 0, 1);
            Box(l, key, f, 0, -0.22f, 0.25f * reach, 0.02f, 0.2f, 0.02f, Iron, GV, 0, 0, 1, 0, 0, 2 * reach);
            HangingLantern(l, Rng.Mix(key ^ 0x6C616E7465726EUL), f.Child(0, -0.02f, reach - 0.03f));
        }

        static void PostLantern(StructureLayout l, ulong key, in Frame f)
        {
            var rng = Rng.Stream(key, "post-lantern");
            float h = rng.Range(2.3f, 2.55f), w = rng.Range(0.11f, 0.14f), reach = rng.Range(0.45f, 0.6f);
            var r = f;
            Box(l, key, r, 0, -0.4f, 0, w, h + 0.4f, w, Timber, GV);
            Box(l, key, r, 0, h, 0, w + 0.04f, 0.05f, w + 0.04f, Timber, GV, 0, 1);
            Col(l, r, 0, 0, 0.5f * w + 0.02f, -0.4f, h);
            var arm = r.Child(0.5f * w, h - 0.12f, 0, 0, -1);
            Bracket(l, rng.NextU64(), arm, reach);
        }
    }
}
