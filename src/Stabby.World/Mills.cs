using System;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const float WindmillM = 12f, WindmillU = 1 / WindmillM, WindmillFootM = 1.5f, WindmillAxleY = 9f, WindmillSailM = 6.2f, WindmillSailZ = 3.4f;
        public const float AnimalGinM = 14f, AnimalGinU = 1 / AnimalGinM, GinTrackM = 4.6f, GinArmY = 1.5f, GinHouseZ = 7.55f, GinFootM = 1f;
        public const float OreYardM = 14f, OreYardU = 1 / OreYardM, OreFloorX = 5.6f, OreFloorZ = 5f, OreYardFootM = 0.6f;

        static void Windmill(StructureLayout l, ulong key, in Frame f)
        {
            int style = Deck("windmill", key, Styles), start = l.Pieces.Count;
            var r = Rng.Stream(key, "windmill");
            float lean = r.Range(-0.02f, 0.02f), ax = WindmillAxleY, sz = WindmillSailZ, arm = WindmillSailM;
            l.DoorX = 0;
            l.DoorZ = -f.U * 2.6f;
            Round(l, key, f, 0, -WindmillFootM, 0, 7f, WindmillFootM + 0.3f, 7f, Stone, GV, RoundStem, 0, 2);
            Round(l, key, f, 0, 0.3f, 0, 5.2f, 2.7f, 5.2f, Plaster, GV, RoundStem, 0, 2);
            Round(l, key, f, lean, 3f, 0, 4.6f, 3f, 4.6f, Plaster, GV, RoundStem, 0, 2);
            Round(l, key, f, 2 * lean, 6f, 0, 4f, 2.5f, 4f, Plaster, GV, RoundStem, 0, 2);
            for (int k = 0; k < 2; k++)
                Round(l, key, f, k * lean, 3f + 3f * k - 0.12f, 0, 5.3f - 0.6f * k, 0.24f, 5.3f - 0.6f * k, Timber, GV, RoundStem, 0, 1);
            if (style == StyleAdobe) Round(l, key, f, 0, 8.5f, 0, 4.4f, 1.4f, 4.4f, Adobe, GV, RoundDome, 0, 2);
            else Round(l, key, f, 0, 8.5f, 0, 4.4f, 1.8f, 4.4f, StyleRoofMat(style, key), GV, RoundDome, 0, 2);

            Log(l, key, f, 0, ax - 0.22f, 0.5f * sz, sz, 0.45f, 0, 1, Timber, 0, 2);
            Box(l, key, f, 0, ax - 0.35f, sz, 0.7f, 0.7f, 0.5f, Timber, GZ, 0, 1);
            Box(l, key, f, 0, ax - arm, sz + 0.1f, 0.24f, 2 * arm, 0.2f, Timber, GV, 0, 2);
            Box(l, key, f, 0, ax - 0.12f, sz + 0.1f, 2 * arm, 0.24f, 0.2f, Timber, GX, 0, 2);
            for (int q = 0; q < 4; q++)
            {
                float ox = q == 0 ? 0.77f : q == 2 ? -0.77f : 0, oy = q == 1 ? -0.77f : q == 3 ? 0.77f : 0;
                bool up = (q & 1) == 0;
                float sg = q < 2 ? 1 : -1, mid = sg * 3.6f;
                if (up) Box(l, key, f, ox, ax + mid - 2.4f, sz + 0.2f, 1.3f, 4.8f, 0.04f, Cloth, GV, 0, 2);
                else Box(l, key, f, mid, ax + oy - 0.65f, sz + 0.2f, 4.8f, 1.3f, 0.04f, Cloth, GX, 0, 2);
                for (float t = 1.2f; t <= 6.01f; t += 0.8f)
                {
                    if (up) Box(l, key, f, ox, ax + sg * t - 0.03f, sz + 0.25f, 1.4f, 0.06f, 0.06f, Plank, GX, 0, 1);
                    else Box(l, key, f, sg * t, ax + oy - 0.7f, sz + 0.25f, 0.06f, 1.4f, 0.06f, Plank, GV, 0, 1);
                }
            }

            Box(l, key, f, 0, 0.3f, -2.62f, 1f, 2f, 0.1f, Plank, GV, 0, 1);
            Box(l, key, f, 0, 2.3f, -2.64f, 1.3f, 0.2f, 0.14f, Timber, GX, 0, 1);
            for (int lv = 0; lv < 2; lv++)
            {
                float wy = 4f + 3f * lv, wr = lv == 0 ? 2.3f : 2f;
                for (int k = 2 + 4 * lv; k < 16; k += 8)
                    Box(l, key, f, Cos16(k) * wr + lv * lean, wy, Sin16(k) * wr, 0.6f, 0.8f, 0.12f, Plank, GV, 0, 1, Cos16(k + 4), Sin16(k + 4));
            }
            var ir = f.Child(0, 0.3f, 0, 1, 0, 0, 1);
            Barrel(l, r.NextU64(), ir.Child(1.3f, 0, -2.95f));
            Crate(l, r.NextU64(), ir.Child(-1.4f, 0, -2.9f, Cos16(1), Sin16(1)));
            for (int k = 0; k < 3; k++)
                Box(l, key, ir, 2.95f - 0.05f * k, 0, 0.55f * k - 0.4f, 0.45f, r.Range(0.5f, 0.7f), 0.5f, Cloth, GV, 0, 0);
            Restyle(l, start, style);

            Col(l, f, 0, 0, 2.6f, -WindmillFootM, 8.5f);
            Col(l, f, 0, 0, 3.5f, -WindmillFootM, 0.3f);
            Touch(l, f, 0, -WindmillFootM, 0, 3.5f);
        }

        static void AnimalGin(StructureLayout l, ulong key, in Frame f)
        {
            int style = Deck("animal-gin", key, Styles), start = l.Pieces.Count;
            var r = Rng.Stream(key, "animal-gin");
            float rt = GinTrackM, hx = r.Range(2.0f, 2.3f), hz = r.Range(1.6f, 1.8f), hc = GinHouseZ, rr = r.Range(0.9f, 1.05f) * StylePitch(style), sc = r.NextFloat() < 0.5f ? -1 : 1;
            int turn = (int)(r.NextU64() % 16);
            l.DoorX = 0;
            l.DoorZ = f.U * (hc - hz);
            for (int k = 0; k < 16; k++)
            {
                float c = Cos16(k), s = Sin16(k), tc = Cos16(k + 4), ts = Sin16(k + 4);
                Box(l, key, f, c * rt, -0.5f, s * rt, 1.95f, 0.58f, 1.1f, Soil, GX, 0, 1, tc, ts);
                Box(l, key, f, c * (rt + 0.7f), -0.4f, s * (rt + 0.7f), 2.1f, 0.6f, 0.25f, Stone, GX, 0, 1, tc, ts);
                Box(l, key, f, c * (rt - 0.7f), -0.4f, s * (rt - 0.7f), 1.7f, 0.55f, 0.25f, Stone, GX, 0, 1, tc, ts);
            }
            Round(l, key, f, 0, -GinFootM, 0, 2.4f, GinFootM + 0.3f, 2.4f, Stone, GV, RoundStem, 0, 2);
            Round(l, key, f, 0, 0.3f, 0, 1.8f, 0.3f, 1.8f, Stone, GV, RoundDisc, 0, 1);
            Round(l, key, f, 0, 0.6f, 0, 1.75f, 0.28f, 1.75f, Stone, GV, RoundDisc, 0, 1, Cos16(turn), Sin16(turn));
            Round(l, key, f, 0, 0.3f, 0, 0.3f, 3.1f, 0.3f, Timber, GV, RoundStem, 0, 2);
            float ac = Cos16(turn), asn = Sin16(turn);
            Log(l, key, f, ac * 1.9f, GinArmY, asn * 1.9f, 6.2f, 0.2f, ac, asn, Timber, 0, 2);
            Box(l, key, f, ac * 4.8f, GinArmY - 0.35f, asn * 4.8f, 0.12f, 0.6f, 0.9f, Timber, GV, 0, 1, ac, asn);
            Box(l, key, f, ac * 4.8f, GinArmY - 0.4f, asn * 4.8f, 0.14f, 0.12f, 1.2f, Iron, GX, 0, 0, ac, asn);
            Round(l, key, f, 0, 3.1f, 0, 0.5f, 0.3f, 0.5f, Iron, GV, RoundDisc, 0, 1);
            Box(l, key, f, -sc * (rt + 1.6f), 0, -1.2f, 1.4f, 0.45f, 0.5f, Plank, GX, 0, 1, 0, 1);
            Box(l, key, f, sc * (rt + 1.7f), 0, -2f, 0.9f, 0.6f, 0.7f, Thatch, GX, 0, 1, Cos16(1), Sin16(1));

            var h = f.Child(0, 0, hc);
            Lodge(l, key, h, style, hx, hz, rr, sc, GinFootM);
            var ir = h.Child(0, 0.25f, 0, 1, 0, 0, 0);
            for (int k = 0; k < 3; k++)
                Box(l, key, ir, -sc * (hx - 0.55f), 0, -hz + 0.6f + 0.55f * k, 0.5f, r.Range(0.5f, 0.7f), 0.45f, Cloth, GV, 0, 0);
            Barrel(l, r.NextU64(), ir.Child(sc * (hx - 0.6f), 0, hz - 0.6f));
            Restyle(l, start, style);

            Col(l, f, 0, 0, 0.6f, -GinFootM, 3.4f);
            Touch(l, f, 0, -GinFootM, 0, 1.2f);
            LodgeCols(l, h, hx, hz, GinFootM);
        }

        static void Lodge(StructureLayout l, ulong key, in Frame h, int style, float hx, float hz, float rr, float sc, float foot, float plate = Plate)
        {
            float y0 = plate - 0.7f * rr, y1 = plate + hz * rr, wh = plate - 0.25f, door = 1.1f;
            Box(l, key, h, 0, -foot, 0, 2 * hx + 0.4f, foot + 0.25f, 2 * hz + 0.4f, Stone, GX, 0, 2);
            for (int i = 0; i < 4; i++)
            {
                float px = (i & 1) == 0 ? -hx : hx, pz = (i & 2) == 0 ? -hz : hz;
                Box(l, key, h, px, 0.25f, pz, 0.3f, wh, 0.3f, Timber, GV, 0, 1);
            }
            Box(l, key, h, 0, 0.25f, hz, 2 * hx, wh, 0.24f, Plaster, GX, 0, 2);
            for (int k = -1; k <= 1; k += 2)
                Box(l, key, h, k * hx, 0.25f, 0, 0.24f, wh, 2 * hz, Plaster, GZ, 0, 2);
            float side = hx - 0.5f * door;
            for (int k = -1; k <= 1; k += 2)
                Box(l, key, h, k * (0.5f * door + 0.5f * side), 0.25f, -hz, side, wh, 0.24f, Plaster, GX, 0, 2);
            Box(l, key, h, 0, 2.3f, -hz, door, wh - 2.05f, 0.24f, Plaster, GX, 0, 2);
            Box(l, key, h, 0, 0.25f, -hz - 0.02f, door, 2.05f, 0.08f, Plank, GV, 0, 1);
            Box(l, key, h, 0, plate - 0.2f, 0, 2 * hx + 0.3f, 0.2f, 0.2f, Timber, GX, 0, 1);
            StyleRoof(l, key, h, style, hx, hz, rr, y0, y1, 0.4f, 3, sc, true, plate);
        }

        static void OreYard(StructureLayout l, ulong key, in Frame f)
        {
            int style = Deck("ore-yard", key, Styles), start = l.Pieces.Count;
            var r = Rng.Stream(key, "ore-yard");
            float fx = OreFloorX, fz = OreFloorZ, foot = OreYardFootM, hx = r.Range(2.0f, 2.3f), hz = r.Range(1.6f, 1.8f), hc = r.Range(-3.5f, -3.2f), rr = r.Range(0.9f, 1.05f) * StylePitch(style), sc = r.NextFloat() < 0.5f ? -1 : 1;
            Box(l, key, f, 0, -foot, 0, 2 * fx, foot + 0.08f, 2 * fz, Soil, GX, 0, 2);
            for (int k = -1; k <= 1; k += 2)
                for (float z = -fz + 0.6f; z < fz; z += 1.25f)
                    Box(l, key, f, k * (fx + 0.15f), -0.3f, z, r.Range(0.4f, 0.55f), r.Range(0.6f, 0.8f), r.Range(1.0f, 1.2f), Stone, GX, 0, 1);
            for (float x = -fx + 0.6f; x < fx; x += 1.25f)
                Box(l, key, f, x, -0.3f, -fz - 0.15f, r.Range(1.0f, 1.2f), r.Range(0.6f, 0.8f), r.Range(0.4f, 0.55f), Stone, GX, 0, 1);
            for (int k = -1; k <= 1; k += 2)
                Box(l, key, f, k * 1.9f, -foot, fz - 0.1f, 0.28f, foot + 2.3f, 0.28f, Timber, GV, 0, 1);
            Box(l, key, f, 0, 2.15f, fz - 0.1f, 4.2f, 0.22f, 0.24f, Timber, GX, 0, 1);

            float rx = -sc * 2.6f;
            for (int k = 0; k < 2; k++) MineRail(l, key, f.Child(rx, 0.08f, -2.6f + MineSizeM * k), ref r);
            MineCart(l, key, f.Child(rx, 0.08f, r.Range(-1f, 2.5f)), ref r);
            for (int k = 0; k < 2; k++)
            {
                float sz = -2.8f + 4.2f * k;
                Spoil(l, key, f.Child(-sc * 4.4f, 0.08f, sz, 1, 0, 0, Tiers - 1, r.Range(3.2f, 3.8f)), ref r);
                Col(l, f, -sc * 4.4f, sz, 1.4f, 0, 1.1f);
            }
            float ox = sc * 3.3f, oz = r.Range(1.8f, 2.6f);
            for (int k = 0; k < 3; k++)
            {
                int dir = r.Range(0, 16);
                Box(l, key, f, ox + r.Range(-0.5f, 0.5f), 0, oz + r.Range(-0.5f, 0.5f), r.Range(1.4f, 2.0f), r.Range(0.7f, 1.0f), r.Range(1.3f, 1.8f), Stone, GV, 0, Tiers - 1, Cos16(dir), Sin16(dir), 0, 0, 0.6f);
            }
            Col(l, f, ox, oz, 1.3f, 0, 1f);
            float tx = sc * 0.6f, tz = hc + hz + 1.8f;
            Box(l, key, f, tx, 0.82f, tz, 2.2f, 0.08f, 0.85f, Plank, GX, 0, 1);
            for (int k = 0; k < 4; k++) Box(l, key, f, tx + ((k & 1) == 0 ? -0.95f : 0.95f), 0.08f, tz + ((k & 2) == 0 ? -0.3f : 0.3f), 0.1f, 0.74f, 0.1f, Timber, GV, 0, 1);
            Col(l, f, tx, tz, 0.6f, 0, 0.9f);
            Crate(l, r.NextU64(), f.Child(sc * 4.6f, 0.08f, -0.6f));
            Barrel(l, r.NextU64(), f.Child(sc * 4.7f, 0.08f, 0.4f));

            var h = f.Child(sc * 2.3f, 0, hc, -1, 0);
            Lodge(l, key, h, style, hx, hz, rr, sc, foot);
            l.DoorX = f.U * sc * 2.3f;
            l.DoorZ = f.U * (hc + hz);
            Restyle(l, start, style);

            Touch(l, f, 0, 0.08f, 0, 1.5f);
            LodgeCols(l, h, hx, hz, foot);
        }

        static void LodgeCols(StructureLayout l, in Frame h, float hx, float hz, float foot, float plate = Plate)
        {
            for (float x = -hx; x <= hx + 0.01f; x += 0.4f)
                for (int k = -1; k <= 1; k += 2) Col(l, h, x, k * hz, 0.2f, -foot, plate);
            for (float z = -hz; z <= hz + 0.01f; z += 0.4f)
                for (int k = -1; k <= 1; k += 2) Col(l, h, k * hx, z, 0.2f, -foot, plate);
            for (float x = -hx + 0.4f; x < hx; x += 0.8f)
                for (float z = -hz + 0.4f; z < hz; z += 0.8f)
                    Col(l, h, x, z, 0.5f, -foot, 0.25f);
        }
    }
}
