using System;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const int Warehouse = 0, BoatShed = 1, HarbourRoles = 2, HarbourBuildingVariants = HarbourRoles * Styles;

        public static int HarbourBuildingVariant(int role, int style) => role * Styles + style;

        static void HarbourBuilding(StructureLayout l, ulong key, in Frame f)
        {
            int v = Deck("harbour-building", key, HarbourBuildingVariants), role = v / Styles, style = v % Styles, start = l.Pieces.Count;
            Fit(l, f, g =>
            {
                if (role == Warehouse) WarehouseHall(l, key, g, style);
                else BoatShedHall(l, key, g, style);
            });
            Restyle(l, start, style);
        }

        static void WarehouseHall(StructureLayout l, ulong key, in Frame f, int style)
        {
            var r = Rng.Stream(key, "warehouse");
            float hx = r.Range(2.8f, 3.1f), hz = r.Range(1.9f, 2.2f), p2 = r.Range(4.4f, 4.9f), rr = r.Range(0.85f, 0.95f) * StylePitch(style), sc = r.NextFloat() < 0.5f ? -1 : 1;
            float fl = r.Range(2.3f, 2.5f), dw = r.Range(1.8f, 2.1f), dh = r.Range(1.9f, 2.1f), dx = sc * r.Range(0.3f, 0.7f);
            float y0 = p2 - (style == StyleTropical ? 1.5f : 0.7f) * rr, y1 = p2 + hz * rr, gh = hz * rr;
            int lm = style == StyleAdobe ? Adobe : style == StyleStilt || style == StyleTropical ? Plank : Stone;
            bool gabled = style != StyleAdobe && style != StyleTropical;
            l.DoorX = f.U * dx;
            l.DoorZ = f.U * hz;
            Box(l, key, f, 0, -0.35f, 0, 2 * hx + 0.4f, 0.6f, 2 * hz + 0.4f, Stone, GX, 0, 2);

            float lh = fl - 0.25f, d0 = dx - 0.5f * dw, d1 = dx + 0.5f * dw;
            Box(l, key, f, 0, 0.25f, -hz, 2 * hx, lh, 0.3f, lm, GX, 0, 2);
            for (int s = -1; s <= 1; s += 2) Box(l, key, f, s * hx, 0.25f, 0, 0.3f, lh, 2 * hz - 0.3f, lm, GZ, 0, 2);
            Box(l, key, f, 0.5f * (d0 - hx), 0.25f, hz, d0 + hx, lh, 0.3f, lm, GX, 0, 2);
            Box(l, key, f, 0.5f * (d1 + hx), 0.25f, hz, hx - d1, lh, 0.3f, lm, GX, 0, 2);
            Box(l, key, f, dx, 0.25f + dh, hz, dw, lh - dh, 0.3f, lm, GX, 0, 2);
            Box(l, key, f, dx, 0.25f + dh, hz + 0.17f, dw + 0.3f, 0.2f, 0.06f, Timber, GX, 0, 1);
            for (int s = -1; s <= 1; s += 2)
            {
                float lx = dx + s * 0.25f * dw;
                Box(l, key, f, lx, 0.25f, hz - 0.04f, 0.5f * dw - 0.03f, dh, 0.08f, Plank, GV, 0, 2);
                for (int k = 0; k < 2; k++) Box(l, key, f, lx, 0.6f + k * (dh - 0.75f), hz + 0.01f, 0.5f * dw - 0.12f, 0.06f, 0.03f, Iron, GX, 0, 0);
            }

            Box(l, key, f, 0, fl, 0, 2 * hx + 0.14f, 0.18f, 2 * hz + 0.14f, Timber, GX, 0, 2);
            float ub = fl + 0.18f, uh = p2 - ub;
            for (int s = -1; s <= 1; s += 2)
            {
                Box(l, key, f, 0, ub, s * hz, 2 * hx, uh, 0.24f, Plaster, GX, 0, 2);
                Box(l, key, f, s * hx, ub, 0, 0.24f, uh, 2 * hz - 0.24f, Plaster, GZ, 0, 2);
                Box(l, key, f, 0, p2 - 0.2f, s * (hz + 0.13f), 2 * hx + 0.1f, 0.2f, 0.06f, Timber, GX, 0, 1);
                for (int i = 0; i < 4; i++)
                    Box(l, key, f, (i - 1.5f) * (2 * hx - 0.2f) / 3, ub, s * (hz + 0.13f), 0.2f, uh, 0.06f, Timber, GV, 0, 1);
            }
            for (int i = -1; i <= 1; i++) Shutter(l, key, f, i * (2 * hx - 0.2f) / 3, ub + 0.5f, hz + 0.16f);
            for (int s = -1; s <= 1; s += 2) Shutter(l, key, f.Child(0, 0, 0, -1, 0), s * hx / 3, ub + 0.5f, hz + 0.16f);
            StyleRoof(l, key, f, style, hx, hz, rr, y0, y1, 0.5f, 3, sc, true, p2);

            if (gabled)
            {
                float hy = p2 + 0.85f * gh, ex = -sc * (hx + 0.85f), ry = hy - 1.7f;
                Box(l, key, f, -sc * (hx + 0.35f), hy, 0, 1.2f, 0.16f, 0.16f, Timber, GX, 0, 1);
                Box(l, key, f, -sc * (hx + 0.2f), hy - 0.6f, 0, 0.1f, 0.6f, 0.1f, Timber, GV, 0, 0, 1, 0, sc * 0.6f);
                Box(l, key, f, ex, ry, 0, 0.03f, 1.7f, 0.03f, Cloth, GV, 0, 0);
                Box(l, key, f, ex, ry - 0.14f, 0, 0.08f, 0.14f, 0.04f, Iron, GV, 0, 0);
            }

            var gr = f.Child(0, 0, 0, 1, 0, 0, 0);
            float cz = hz + 0.65f;
            Crate(l, r.NextU64(), gr.Child(-sc * (hx - 0.7f), 0, cz));
            Crate(l, r.NextU64(), gr.Child(-sc * (hx - 1.45f), 0, cz, Cos16(1), Sin16(1)));
            Crate(l, r.NextU64(), gr.Child(-sc * (hx - 0.72f), 0.66f, cz + 0.02f, Cos16(15), Sin16(15)));
            Barrel(l, r.NextU64(), gr.Child(sc * (hx - 0.45f), 0, cz - 0.1f));
            if (r.NextFloat() < 0.5f) Barrel(l, r.NextU64(), gr.Child(sc * (hx - 0.45f), 0, cz + 0.55f));
            if (r.NextFloat() < 0.5f) NetRack(l, r.NextU64(), f.Child(sc * (hx + 0.7f), 0, -0.2f, 0, 1), 2 * hz - 0.6f);

            for (float x = -hx; x <= hx + 0.01f; x += 0.4f)
            {
                Col(l, f, x, -hz, 0.2f, -0.35f, p2);
                if (x < d0 - 0.1f || x > d1 + 0.1f) Col(l, f, x, hz, 0.2f, -0.35f, p2);
            }
            for (float z = -hz; z <= hz + 0.01f; z += 0.4f)
                for (int s = -1; s <= 1; s += 2) Col(l, f, s * hx, z, 0.2f, -0.35f, p2);
            for (float x = -hx + 0.4f; x < hx; x += 0.8f)
                for (float z = -hz + 0.4f; z < hz; z += 0.8f)
                    Col(l, f, x, z, 0.5f, -0.35f, 0.25f);
        }

        static void Shutter(StructureLayout l, ulong key, in Frame f, float x, float y, float z)
        {
            Box(l, key, f, x, y, z, 0.68f, 0.95f, 0.06f, Plank, GV, 0, 1);
            Box(l, key, f, x, y - 0.08f, z + 0.02f, 0.86f, 0.08f, 0.1f, Timber, GX, 0, 0);
            Box(l, key, f, x, y + 0.95f, z + 0.01f, 0.86f, 0.08f, 0.08f, Timber, GX, 0, 0);
            Box(l, key, f, x, y + 0.42f, z + 0.035f, 0.6f, 0.05f, 0.02f, Iron, GX, 0, 0);
        }

        static void BoatShedHall(StructureLayout l, ulong key, in Frame f, int style)
        {
            var r = Rng.Stream(key, "boat-shed");
            float hx = r.Range(2.7f, 3.0f), hz = r.Range(1.8f, 2.0f), rr = r.Range(0.85f, 1.0f) * StylePitch(style), sc = r.NextFloat() < 0.5f ? -1 : 1;
            float y0 = Plate - (style == StyleTropical ? 1.5f : 0.7f) * rr, y1 = Plate + hz * rr, wh = Plate - 0.5f;
            int wm = style == StyleAdobe || style == StyleTropical ? StyleWall(style) : Plank;
            l.DoorX = 0;
            l.DoorZ = f.U * hz;
            Box(l, key, f, 0, -0.35f, 0, 2 * hx + 0.4f, 0.6f, 2 * hz + 0.4f, Stone, GX, 0, 2);
            for (int i = 0; i < 6; i++)
            {
                float px = (i % 3 - 1) * hx, pz = i < 3 ? -hz : hz;
                if (i == 4) continue;
                Box(l, key, f, px, 0.25f, pz, 0.28f, Plate - 0.25f, 0.28f, Timber, GV, 0, 1);
                Col(l, f, px, pz, 0.2f, -0.35f, Plate);
            }
            Box(l, key, f, 0, 0.25f, -hz, 2 * hx, wh, 0.12f, wm, GV, 0, 2);
            for (int s = -1; s <= 1; s += 2) Box(l, key, f, s * hx, 0.25f, 0, 0.12f, wh, 2 * hz, wm, GV, 0, 2);
            if (wm == Plank)
            {
                for (float x = -hx + 0.35f; x < hx - 0.2f; x += 0.5f) Box(l, key, f, x, 0.25f, -hz - 0.08f, 0.06f, wh, 0.04f, Timber, GV, 0, 0);
                for (int s = -1; s <= 1; s += 2)
                    for (float z = -hz + 0.35f; z < hz - 0.2f; z += 0.5f) Box(l, key, f, s * (hx + 0.08f), 0.25f, z, 0.04f, wh, 0.06f, Timber, GV, 0, 0);
            }
            Box(l, key, f, 0, Plate - 0.3f, hz, 2 * hx + 0.3f, 0.3f, 0.26f, Timber, GX, 0, 1);
            Box(l, key, f, 0, Plate - 0.2f, -hz, 2 * hx + 0.3f, 0.2f, 0.2f, Timber, GX, 0, 1);
            StyleRoof(l, key, f, style, hx, hz, rr, y0, y1, 0.5f, 3, sc, true);

            float len = Math.Min(2 * hx - 0.6f, r.Range(4.0f, 4.6f)), beam = r.Range(1.3f, 1.6f), depth = r.Range(0.55f, 0.7f), kw = 0.12f, top = 0.85f, bz = -0.1f;
            var h = new Hull(len, beam, depth, r.Range(0.25f, 0.4f), 0);
            float half = 0.5f * h.Len * 0.94f;
            for (int s = -1; s <= 1; s += 2)
            {
                float tx = s * 0.26f * len;
                for (int e = -1; e <= 1; e += 2) Box(l, key, f, tx, 0.25f, bz + e * 0.45f, 0.08f, top - 0.25f, 0.08f, Timber, GV, 0, 1, 1, 0, 0, -e * 0.25f);
                Box(l, key, f, tx, top - 0.1f, bz, 0.12f, 0.1f, 1.1f, Timber, GZ, 0, 1);
            }
            var bf = f.Child(0, top + ShipwreckSinkM + 0.8f * kw, bz);
            Keel(l, key, h, bf, 4, kw, 0, 1);
            for (int side = -1; side <= 1; side += 2)
            {
                for (int j = 0; j < 4; j++)
                    for (int k = 0; k < 4; k++)
                        Strake(l, key, h, bf, side, j, j + 1, -half + half * k / 2, -half + half * (k + 1) / 2, 0.05f, 0, 1);
                for (int k = 0; k < 2; k++) Strake(l, key, h, bf, side, 0, 4, -half + half * k, half * k, 0.1f, 2, 2);
                for (int i = 0; i < 5; i++) Rib(l, key, h, bf, -0.7f * half + 0.35f * half * i, side, 0, 4, 0.05f, 0, 0, 0);
            }
            for (int i = -1; i <= 1; i += 2)
            {
                float tx = i * 0.3f * half;
                h.Point(tx, 1, 4, 0, out float tz, out float ty);
                Box(l, key, bf, tx, ty - 0.22f, 0, 0.2f, 0.04f, 2 * tz - 0.06f, Plank, GZ, 0, 0);
            }
            for (float x = -half + 0.4f; x < half; x += 0.8f) Col(l, f, x, bz, 0.5f * beam, -0.35f, top + depth + 0.3f);

            float ox = -sc * r.Range(1.0f, 1.6f);
            for (int i = 0; i < 2; i++)
            {
                float x = ox + i * 0.22f;
                Box(l, key, f, x, 0.25f, -hz + 0.4f, 0.05f, 2.4f, 0.05f, Timber, GV, 0, 0, 1, 0, 0, -0.1f);
                Box(l, key, f, x, 0.25f, -hz + 0.4f, 0.14f, 0.6f, 0.03f, Plank, GV, 0, 0, 1, 0, 0, -0.1f);
            }
            Box(l, key, f, sc * (hx - 0.1f), 0.9f, -0.2f, 0.03f, 1.3f, 1.8f, Cloth, GZ, 0, 0, 1, 0, 0, 0, 0.12f);
            Box(l, key, f, sc * (hx - 0.12f), 2.2f, -0.2f, 0.06f, 0.06f, 2.0f, Timber, GZ, 0, 0);
            Round(l, key, f, -sc * (hx - 0.55f), 0.25f, hz - 0.6f, 0.5f, 0.14f, 0.5f, Cloth, GX, RoundStem, 0, 0);
            NetRack(l, r.NextU64(), f.Child(sc * (hx - 0.9f), 0, hz + 1.0f, 1, 0), 2.0f);

            for (float x = -hx; x <= hx + 0.01f; x += 0.4f) Col(l, f, x, -hz, 0.2f, -0.35f, Plate);
            for (float z = -hz; z <= hz + 0.01f; z += 0.4f)
                for (int s = -1; s <= 1; s += 2) Col(l, f, s * hx, z, 0.2f, -0.35f, Plate);
            for (float x = -hx + 0.4f; x < hx; x += 0.8f)
                for (float z = -hz + 0.4f; z < hz; z += 0.8f)
                    Col(l, f, x, z, 0.5f, -0.35f, 0.25f);
        }

        static void NetRack(StructureLayout l, ulong key, in Frame f, float len)
        {
            var r = Rng.Stream(key, "net-rack");
            float h = r.Range(1.6f, 1.8f), hl = 0.5f * len;
            for (int s = -1; s <= 1; s += 2)
            {
                Round(l, key, f, s * hl, -0.2f, 0, 0.12f, h + 0.25f, 0.12f, Timber, GV, RoundStem, 0, 1);
                Col(l, f, s * hl, 0, 0.1f, -0.2f, h);
                Touch(l, f, s * hl, 0, 0, 0.2f);
            }
            Log(l, key, f, 0, h - 0.04f, 0, len + 0.24f, 0.09f, 1, 0, Timber, 0, 1);
            int n = r.Range(2, 4);
            float w = len / n;
            for (int i = 0; i < n; i++)
            {
                float x = -hl + (i + 0.5f) * w, ph = r.Range(0.9f, 1.3f), bot = h - 0.04f - ph;
                Box(l, key, f, x, bot, 0, w - 0.08f, ph, 0.02f, Cloth, GX, 0, 1, 1, 0, r.Range(-0.04f, 0.04f), 0, 0.12f);
                for (int k = 0; k < 3; k++) Box(l, key, f, x + (k - 1) * 0.3f * w, bot - 0.02f, 0, 0.07f, 0.05f, 0.05f, Plank, GX, 0, 0);
            }
        }
    }
}
