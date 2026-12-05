using System;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const float WaterMillM = 10f, WaterMillU = 1 / WaterMillM, MillWheelR = 2.2f, MillHubY = 0.3f, MillWheelGap = 0.8f, MillFootM = 3f;
        public const float QuayM = 24f, QuayU = 1 / QuayM, QuayLandM = 4f, QuayLengthM = 20f, QuayPileM = 12f, QuayStoneM = 10f;

        public static bool StoneQuay(int style) => style == StyleTemperate || style == StyleAdobe;

        public static float MillWheelZ(float hz) => hz + MillWheelGap;

        static void WaterMill(StructureLayout l, ulong key, in Frame f)
        {
            int style = Deck("water-mill", key, Styles), start = l.Pieces.Count;
            var r = Rng.Stream(key, "water-mill");
            float hx = r.Range(2.9f, 3.3f), hz = r.Range(2.3f, 2.6f), rr = r.Range(0.9f, 1.05f) * StylePitch(style), sc = r.NextFloat() < 0.5f ? -1 : 1;
            float y0 = Plate - 0.7f * rr, y1 = Plate + hz * rr, wh = Plate - 0.25f, door = 1.1f;
            l.DoorX = 0;
            l.DoorZ = -f.U * hz;
            Box(l, key, f, 0, -MillFootM, 0, 2 * hx + 0.5f, MillFootM + 0.25f, 2 * hz + 0.5f, Stone, GX, 0, 2);
            for (int i = 0; i < 4; i++)
            {
                float px = (i & 1) == 0 ? -hx : hx, pz = (i & 2) == 0 ? -hz : hz;
                Box(l, key, f, px, 0.25f, pz, 0.3f, wh, 0.3f, Timber, GV, 0, 1);
            }
            Box(l, key, f, 0, 0.25f, hz, 2 * hx, wh, 0.24f, Plaster, GX, 0, 2);
            Box(l, key, f, -sc * hx, 0.25f, 0, 0.24f, wh, 2 * hz, Plaster, GZ, 0, 2);
            Box(l, key, f, sc * hx, 0.25f, 0, 0.24f, wh, 2 * hz, Plaster, GZ, 0, 2);
            float side = hx - 0.5f * door;
            for (int k = -1; k <= 1; k += 2)
                Box(l, key, f, k * (0.5f * door + 0.5f * side), 0.25f, -hz, side, wh, 0.24f, Plaster, GX, 0, 2);
            Box(l, key, f, 0, 2.3f, -hz, door, wh - 2.05f, 0.24f, Plaster, GX, 0, 2);
            Box(l, key, f, 0, 0.25f, -hz - 0.02f, door, 2.05f, 0.08f, Plank, GV, 0, 1);
            Box(l, key, f, 0, Plate - 0.2f, 0, 2 * hx + 0.3f, 0.2f, 0.2f, Timber, GX, 0, 1);
            StyleRoof(l, key, f, style, hx, hz, rr, y0, y1, 0.5f, 3, sc, true);

            float wz = MillWheelZ(hz), hub = MillHubY, rim = MillWheelR;
            for (int k = -1; k <= 1; k += 2)
                Log(l, key, f, 0, hub - rim, wz + k * 0.35f, 0.08f, 2 * rim, 0, 1, Timber, 0, 2);
            for (int k = 0; k < 16; k++)
            {
                float c = Cos16(k), s = Sin16(k), px = rim * 0.85f * c, py = hub + rim * 0.85f * s;
                if (Math.Abs(s) < 0.2f)
                {
                    Box(l, key, f, px, py - 0.04f, wz, 0.6f, 0.08f, 0.62f, Plank, GX, 0, 1);
                    continue;
                }
                float h = 0.6f * Math.Abs(s);
                Box(l, key, f, px, py - 0.5f * h, wz, 0.08f / Math.Abs(s), h, 0.62f, Plank, GV, 0, 1, 1, 0, c / s);
            }
            Log(l, key, f, 0, hub - 0.2f, 0.5f * (hz + wz + 0.6f), wz + 0.6f - hz, 0.4f, 0, 1, Timber, 0, 1);
            Log(l, key, f, 0, hub - 0.35f, wz, 0.9f, 0.7f, 0, 1, Timber, 0, 1);
            Box(l, key, f, 0, -MillFootM, wz + 0.6f, 0.5f, MillFootM + hub - 0.2f, 0.7f, Stone, GX, 0, 2);
            Col(l, f, 0, wz + 0.6f, 0.35f, -MillFootM, hub);
            Touch(l, f, 0, -MillFootM, wz + 0.6f, 0.4f);

            float sx = sc * (hx - 0.9f);
            for (int k = 0; k < 2; k++)
                Box(l, key, f, sx, 0.25f + 0.3f * k, 0.3f * hz, 1.2f - 0.1f * k, 0.28f, 1.2f - 0.1f * k, Stone, GX, 0, 1, 1, 0, 0, 0, 0.1f);
            var ir = f.Child(0, 0.25f, 0, 1, 0, 0, 0);
            for (int k = 0; k < 3; k++)
                Box(l, key, ir, -sc * (hx - 0.6f), 0.0f, -hz + 0.6f + 0.55f * k, 0.5f, r.Range(0.5f, 0.7f), 0.45f, Cloth, GV, 0, 0);
            Crate(l, r.NextU64(), ir.Child(sc * (hx - 0.6f), 0, -hz + 0.7f));
            Restyle(l, start, style);

            for (float x = -hx; x <= hx + 0.01f; x += 0.4f)
                for (int k = -1; k <= 1; k += 2) Col(l, f, x, k * hz, 0.2f, -MillFootM, Plate);
            for (float z = -hz; z <= hz + 0.01f; z += 0.4f)
                for (int k = -1; k <= 1; k += 2) Col(l, f, k * hx, z, 0.2f, -MillFootM, Plate);
            for (float x = -hx + 0.4f; x < hx; x += 0.8f)
                for (float z = -hz + 0.4f; z < hz; z += 0.8f)
                    Col(l, f, x, z, 0.5f, -MillFootM, 0.25f);
        }

        static void Quay(StructureLayout l, ulong key, in Frame f)
        {
            int style = Deck("quay", key, Styles);
            var r = Rng.Stream(key, "quay");
            float hw = r.Range(2.0f, 2.4f), z0 = -QuayLandM, z1 = QuayLengthM, len = z1 - z0, zc = 0.5f * (z0 + z1);
            if (StoneQuay(style))
            {
                int cap = style == StyleAdobe ? Adobe : Stone;
                Box(l, key, f, 0, -QuayStoneM, zc, 2 * hw, QuayStoneM - 0.3f, len, Stone, GX, 0, 2, 1, 0, 0, 0.04f);
                Box(l, key, f, 0, -0.3f, zc, 2 * hw + 0.2f, 0.3f, len + 0.1f, cap, GZ, 0, 2);
                for (float z = z0 + 1; z < z1; z += r.Range(3.5f, 5f))
                    for (int k = -1; k <= 1; k += 2)
                        Box(l, key, f, k * (hw - 0.3f), 0, z, 0.35f, 0.55f, 0.35f, Stone, GV, 0, 1);
                for (int s = 0; s < 4; s++)
                    Box(l, key, f, hw + 0.5f, -0.3f - 0.3f * (s + 1), z1 - 1.2f - 0.4f * s, 0.8f, 0.3f, 0.5f, Stone, GX, 0, 1);
            }
            else
            {
                for (float z = z0 + 0.15f; z < z1; z += r.Range(0.3f, 0.36f))
                    Box(l, key, f, r.Range(-0.03f, 0.03f), -0.09f + r.Range(-0.015f, 0.01f), z, 2 * hw * r.Range(0.97f, 1.02f), 0.08f, r.Range(0.26f, 0.31f), Plank, GX, 0, 1, 1, r.Range(-0.01f, 0.01f));
                Box(l, key, f, 0, -0.1f, zc, 2 * hw, 0.08f, len, Plank, GX, 2, 2);
                for (int k = -1; k <= 1; k += 2)
                    Box(l, key, f, k * (hw - 0.3f), -0.38f, zc, 0.26f, 0.28f, len, Timber, GZ);
                for (float z = 0; z <= z1 + 0.01f; z += 3f)
                {
                    Box(l, key, f, 0, -0.62f, z, 2 * hw + 0.2f, 0.24f, 0.24f, Timber, GX, 0, 1);
                    for (int k = -1; k <= 1; k += 2)
                    {
                        float w = r.Range(0.26f, 0.32f), px = k * (hw - 0.1f);
                        Box(l, key, f, px, -QuayPileM, z, w, QuayPileM + 0.4f, w, Timber, GV, 0, Tiers - 1, 1, 0, r.Range(-0.02f, 0.02f));
                        Col(l, f, px, z, 0.5f * w, -QuayPileM, 0.3f);
                        Touch(l, f, px, -QuayPileM, z, 0.6f * w);
                    }
                }
                Box(l, key, f, 0, -2f, z0 + 0.5f * QuayLandM, 2 * hw + 0.4f, 1.9f, QuayLandM, Stone, GX, 0, 2);
                for (int s = 0; s < 5; s++)
                    Box(l, key, f, hw + 0.35f, -0.4f - 0.35f * s, z1 - 1.5f, 0.5f, 0.06f, 0.08f, Timber, GX, 0, 0);
                for (int k = 0; k < 2; k++)
                    Box(l, key, f, hw + 0.35f, -2.2f, z1 - 1.5f + (k == 0 ? -0.25f : 0.25f), 0.08f, 2.2f, 0.08f, Timber, GV, 0, 0);
            }
            for (int k = -1; k <= 1; k += 2)
                Log(l, key, f, k * (hw - 0.35f), 0, z1 - 0.6f, 0.6f, 0.36f, 1, 0, StoneQuay(style) ? Stone : Timber, 0, 1);
            var ir = f.Child(0, 0, 0, 1, 0, 0, 0);
            Barrel(l, r.NextU64(), ir.Child(-hw + 0.7f, 0, z0 + 1.2f));
            Crate(l, r.NextU64(), ir.Child(-hw + 0.7f, 0, z0 + 2.2f));
            Box(l, key, ir, hw - 0.9f, 0, 2f, 0.9f, 0.18f, 3.2f, Cloth, GZ, 0, 0);
            float bottom = StoneQuay(style) ? -QuayStoneM : -2f;
            for (float x = -hw + 0.5f; x < hw; x += 1f)
                for (float z = z0 + 0.5f; z < z1; z += 1f)
                    Col(l, f, x, z, 0.6f, z < 0 || StoneQuay(style) ? bottom : -0.4f, -0.01f);
        }
    }
}
