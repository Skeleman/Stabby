using System;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const int LandmarkVariants = 30, LandmarkKinds = 6, Lighthouse = 4, MarketHall = 5;
        const float LandmarkTop = 2.0f;

        public static int LandmarkKind(int tier) => Math.Max(0, Math.Min(3, tier));

        public static int LandmarkKindFor(int resource, int tier)
        {
            int k = LandmarkKind(tier);
            if (k == 0 || k == 3 || TownPlan.Defended(resource)) return k;
            return MarketHall;
        }

        public static int LandmarkVariant(int kind, int style) => kind * Styles + style;

        public static int LandmarkKindOf(int variant) => variant / Styles;

        static void TownLandmark(StructureLayout l, ulong key, in Frame f)
        {
            int v = Deck("town-landmark", key, LandmarkVariants), kind = v / Styles, style = v % Styles, start = l.Pieces.Count;
            bool adobe = style == StyleAdobe;
            float mid = 0, front = 0;
            Fit(l, f, g =>
            {
                mid = g.X;
                var rng = Rng.Stream(key, "town-landmark");
                float hk = rng.Range(0.95f, 1.08f);
                if (kind == 0)
                {
                    LandmarkTower(l, key, g.Child(0, 0, -1.2f), 2.6f, 7.5f * hk, style, adobe, false, 1.6f);
                    Well(l, key, g.Child(0, 0, 2.4f));
                    front = 3.2f * g.U;
                }
                else if (kind == Lighthouse)
                {
                    float w = 3.4f, z = 1.2f, hs = 1.2f;
                    var s = Home(l, key, g.Child(0, 0, z, 1, 0, 0, Tiers - 1, hs), 1, rng.Range(0, 4), style, -1);
                    float tz = z - hs * s.Hz - 0.5f * w + 0.3f;
                    LighthouseTower(l, key, g.Child(Aside(l, g, 0, tz, 0.6f * w), 0, tz), w, 13 * hk, style);
                    front = (z + hs * s.Hz) * g.U;
                }
                else if (kind == MarketHall)
                {
                    MarketHallBody(l, key, g, style, rng.Range(3.2f, 4.0f), rng.Range(2.2f, 2.6f));
                    front = 2.9f * g.U;
                }
                else if (kind == 3)
                {
                    LandmarkTower(l, key, g.Child(-0.8f, 0, 0.8f), 7, 11 * hk, style, true, true, 0);
                    LandmarkTower(l, key, g.Child(2.6f, 0, -2.6f), 3, 16 * hk, style, adobe, false, 3);
                    front = 4.3f * g.U;
                }
                else
                {
                    float sc = kind == 1 ? 1.2f : 1.3f, w = kind == 1 ? 2.8f : 3.2f, h = (kind == 1 ? 10 : 13) * hk;
                    var s = Home(l, key, g.Child(0, 0, 1.2f, 1, 0, 0, Tiers - 1, sc), 1, rng.Range(0, 4), style, -1);
                    float tz = 1.2f - s.Hz * sc - 0.5f * w + 0.3f;
                    LandmarkTower(l, key, g.Child(Aside(l, g, 0, tz, 0.6f * w), 0, tz), w, h, style, adobe || kind == 2, false, 2);
                    front = (1.2f + s.Hz * sc) * g.U;
                }
            }, FitReach, LandmarkTop);
            Restyle(l, start, style);
            l.DoorX = mid;
            l.DoorZ = front;
        }

        static void LandmarkTower(StructureLayout l, ulong key, in Frame f, float w, float h, int style, bool crenel, bool door, float spire)
        {
            int m = style == StyleAdobe ? Adobe : Stone, roof = style == StyleStilt || style == StyleTropical ? Thatch : Plank;
            float hw = 0.5f * w;
            Box(l, key, f, 0, -1.5f, 0, w + 0.4f, 2.1f, w + 0.4f, m, GX, 0, 2);
            Box(l, key, f, 0, 0.6f, 0, w, h - 0.6f, w, m, GX, 0, 2);
            Touch(l, f, 0, 0, 0, hw);
            for (int k = 0; k < 4; k++)
            {
                var fr = f.Child(0, 0, 0, Cos16(4 * k), Sin16(4 * k));
                Touch(l, fr, hw, 0, hw, 0.3f);
                for (float y = 3; y < h - 1; y += 3.5f)
                {
                    Box(l, key, fr, 0, y, hw + 0.05f, w + 0.2f, 0.18f, 0.1f, Stone, GV, 0, 1);
                    if (!(door && k == 0) || y > 3) Box(l, key, fr, 0, y + 0.6f, hw + 0.03f, 0.3f, 1.0f, 0.06f, Plank, GV, 0, 0);
                }
                if (k == 0) Box(l, key, fr, 0, 0.6f, hw + 0.04f, Math.Min(1.4f, 0.45f * w), 2.0f, 0.08f, Plank, GV, 0, 1);
            }
            float top;
            if (crenel)
            {
                float cw = w + 0.5f, ch = 0.5f * cw - 0.15f;
                Box(l, key, f, 0, h, 0, cw, 0.35f, cw, m, GX, 0, 1);
                Box(l, key, f, 0, h, 0, cw, 1.35f, cw, m, GX, 2, 2);
                int n = Math.Max(2, (int)(cw / 0.9f));
                for (int k = 0; k < 4; k++)
                {
                    var fr = f.Child(0, 0, 0, Cos16(4 * k), Sin16(4 * k));
                    Box(l, key, fr, 0, h + 0.35f, ch, cw, 0.5f, 0.3f, m, GV, 0, 1);
                    for (int i = 0; i < n; i++)
                        Box(l, key, fr, -0.5f * cw + 0.25f + (cw - 0.5f) * i / (n - 1), h + 0.85f, ch, 0.45f, 0.5f, 0.3f, m, GV, 0, 1);
                }
                top = h + 1.35f;
                if (spire > 0)
                {
                    float hz = 0.35f * w;
                    Pitched(l, key, f.Child(0, h + 0.35f - Plate, 0), hz, hz, spire, Plate - 0.2f * spire, Plate + hz * spire, 0, 1, roof, true);
                    top = Math.Max(top, h + 0.35f + hz * spire);
                }
            }
            else
            {
                const float Bay = 2.2f;
                Box(l, key, f, 0, h, 0, w + 0.2f, 0.2f, w + 0.2f, Timber, GX, 0, 1);
                Box(l, key, f, 0, h, 0, 0.9f * w, Bay, 0.9f * w, m, GX, 2, 2);
                for (int k = 0; k < 4; k++)
                {
                    var fr = f.Child(0, 0, 0, Cos16(4 * k), Sin16(4 * k));
                    Box(l, key, fr, hw - 0.2f, h + 0.2f, hw - 0.2f, 0.4f, Bay - 0.2f, 0.4f, m, GV, 0, 1);
                    Box(l, key, fr, 0, h + 0.2f, hw - 0.1f, w - 0.8f, 0.5f, 0.2f, m, GV, 0, 1);
                }
                Box(l, key, f, 0, h + 0.75f, 0, 0.7f, 0.9f, 0.7f, Iron, GV, 0, 0);
                Box(l, key, f, 0, h + 1.65f, 0, w - 0.4f, 0.15f, 0.15f, Timber, GX, 0, 0);
                float hz = hw + 0.1f, rr = Math.Max(1.2f, spire);
                Pitched(l, key, f.Child(0, h + Bay - Plate, 0), hz, hz, rr, Plate - 0.35f * rr, Plate + hz * rr, 0, 1, roof, true);
                top = h + Bay + hz * rr;
            }
            Shaft(l, f, w, top);
        }

        static void LighthouseTower(StructureLayout l, ulong key, in Frame f, float w, float h, int style)
        {
            int m = style == StyleAdobe ? Adobe : Stone;
            Box(l, key, f, 0, -1.5f, 0, w + 0.5f, 2.1f, w + 0.5f, m, GX, 0, 2);
            Touch(l, f, 0, 0, 0, 0.5f * w);
            float y = 0.6f, seg = (h - 0.6f) / 3, sw = w;
            for (int i = 0; i < 3; i++)
            {
                Box(l, key, f, 0, y, 0, sw, seg, sw, m, GX, 0, 2);
                Box(l, key, f, 0, y + seg - 0.1f, 0, sw + 0.25f, 0.25f, sw + 0.25f, Stone, GX, 0, 1);
                var fr = f.Child(0, 0, 0, Cos16(4 * i), Sin16(4 * i));
                Box(l, key, fr, 0, y + 0.45f * seg, 0.5f * sw + 0.03f, 0.3f, 0.9f, 0.06f, Plank, GV, 0, 0);
                y += seg;
                sw *= 0.86f;
            }
            Box(l, key, f, 0, 0.6f, 0.5f * w + 0.04f, 1.1f, 2.0f, 0.08f, Plank, GV, 0, 1);
            float gw = sw + 1.1f, hg = 0.5f * gw, lw = 0.75f * sw, room = 1.8f;
            Box(l, key, f, 0, h, 0, gw, 0.3f, gw, Stone, GX, 0, 2);
            for (int k = 0; k < 4; k++)
            {
                var fr = f.Child(0, 0, 0, Cos16(4 * k), Sin16(4 * k));
                Box(l, key, fr, 0, h - 0.45f, 0.5f * sw + 0.15f, 0.3f, 0.45f, 0.3f, Stone, GV, 0, 1);
                Box(l, key, fr, 0, h + 1.15f, hg - 0.05f, gw, 0.08f, 0.08f, Iron, GX, 0, 1);
                for (int i = 0; i < 3; i++) Box(l, key, fr, -hg + 0.05f + (gw - 0.1f) * i / 2, h + 0.3f, hg - 0.05f, 0.07f, 0.9f, 0.07f, Iron, GV, 0, 0);
                Box(l, key, fr, 0.5f * lw, h + 0.3f, 0.5f * lw, 0.12f, room, 0.12f, Iron, GV, 0, 1);
            }
            Box(l, key, f, 0, h + 0.3f, 0, lw, 0.35f, lw, Iron, GX, 0, 2);
            Box(l, key, f, 0, h + 0.65f, 0, 0.55f * lw, room - 0.5f, 0.55f * lw, Ember, GX, 0, 2);
            HangingLantern(l, key, f.Child(0, h + room, 0, 1, 0, 0, Tiers - 1, 3));
            float hz = 0.5f * lw + 0.2f, rr = 1.4f, cap = h + 0.3f + room;
            Pitched(l, key, f.Child(0, cap - Plate, 0), hz, hz, rr, Plate - 0.35f * rr, Plate + hz * rr, 0, 1, Iron, true);
            float top = cap + hz * rr;
            Box(l, key, f, 0, top - 0.1f, 0, 0.12f, 0.6f, 0.12f, Iron, GV, 0, 1);
            Shaft(l, f, w, top + 0.5f);
        }

        static void Shaft(StructureLayout l, in Frame f, float w, float top)
        {
            int from = l.Columns.Count;
            Col(l, f, 0, 0, 0.6f * w, -1.5f, top);
            Solid(l, f, from, 0, 0, 0.5f * w + 0.2f, 0.5f * w + 0.2f, -1.5f, 0.6f);
            Solid(l, f, l.Columns.Count, 0, 0, 0.5f * w, 0.5f * w, -1.5f, top);
        }

        static void MarketHallBody(StructureLayout l, ulong key, in Frame f, int style, float hx, float hz)
        {
            bool adobe = style == StyleAdobe;
            int post = adobe ? Adobe : Timber;
            float pw = adobe ? 0.5f : 0.3f, floor = 3f, wall = 2.2f, top = floor + 0.25f + wall, ov = 0.2f;
            Box(l, key, f, 0, -1.2f, 0, 2 * hx + 0.8f, 1.4f, 2 * hz + 0.8f, Stone, GX, 0, 2);
            Solid(l, f, l.Columns.Count, 0, 0, hx + 0.4f, hz + 0.4f, -1.2f, 0.2f);
            int nx = Math.Max(2, (int)Math.Round(2 * hx / 2.1f)), nz = Math.Max(1, (int)Math.Round(2 * hz / 2.1f));
            for (int i = 0; i <= nx; i++)
                for (int j = 0; j <= nz; j++)
                {
                    if (i > 0 && i < nx && j > 0 && j < nz) continue;
                    float x = -hx + 2 * hx * i / nx, z = -hz + 2 * hz * j / nz;
                    bool corner = (i == 0 || i == nx) && (j == 0 || j == nz);
                    Box(l, key, f, x, 0.2f, z, pw + 0.2f, 0.15f, pw + 0.2f, Stone, GV, 0, 1);
                    Box(l, key, f, x, 0.2f, z, pw, floor - 0.2f, pw, post, GV, 0, corner ? 2 : 1);
                    Touch(l, f, x, 0.2f, z, 0.5f * pw + 0.1f);
                    Col(l, f, x, z, 0.5f * pw, 0.2f, floor);
                }
            for (int k = 0; k < 2; k++)
            {
                var fr = f.Child(0, 0, 0, Cos16(8 * k), Sin16(8 * k));
                Box(l, key, fr, 0, floor - 0.3f, hz, 2 * hx + 0.3f, 0.3f, 0.3f, Timber, GX, 0, 1);
                Box(l, key, fr, hx, floor - 0.3f, 0, 0.3f, 0.3f, 2 * hz + 0.3f, Timber, GX, 0, 1);
                for (float x = -hx - ov + 0.1f; x <= hx + ov; x += 1.2f) Box(l, key, fr, x, floor + 0.25f, hz + ov + 0.02f, 0.18f, wall, 0.08f, Timber, GV, 0, 0);
                for (int i = -1; i <= 1; i += 2) Box(l, key, fr, 0.5f * hx * i, floor + 0.85f, hz + ov + 0.05f, 0.8f, 0.95f, 0.06f, Plank, GV, 0, 1);
            }
            Box(l, key, f, 0, floor, 0, 2 * hx + 2 * ov, 0.25f, 2 * hz + 2 * ov, Plank, GX, 0, 2);
            Box(l, key, f, 0, floor + 0.25f, 0, 2 * hx + 2 * ov, wall, 2 * hz + 2 * ov, Plaster, GX, 0, 2);
            float rx = hx + ov + 0.3f, rz = hz + ov + 0.3f, rr = 0.75f;
            StyleRoof(l, key, f.Child(0, top - Plate, 0), style, rx, rz, rr, Plate - 0.35f * rr, Plate + rz * rr, 0.2f, 1, 1, true);
            float ridge = adobe ? top + 0.3f : top + rz * rr - 0.25f, cw = 0.9f, ch = 1.0f;
            Box(l, key, f, 0, ridge, 0, cw, ch, cw, Timber, GX, 0, 1);
            Box(l, key, f, 0, ridge + 0.25f, 0, 0.45f, 0.5f, 0.45f, Iron, GV, 0, 0);
            float cz = 0.5f * cw + 0.1f;
            Pitched(l, key, f.Child(0, ridge + ch - Plate, 0), cz, cz, 1.2f, Plate - 0.42f, Plate + cz * 1.2f, 0, 1, adobe ? Adobe : Plank, true);
            for (int i = 0; i < nx; i++) Lane(l, f, hx * ((2 * i + 1f) / nx - 1), hz + 1.5f, hx * ((2 * i + 1f) / nx - 1), -hz - 1.5f, 0.2f);
            for (int j = 0; j < nz; j++) Lane(l, f, -hx - 1.5f, hz * ((2 * j + 1f) / nz - 1), hx + 1.5f, hz * ((2 * j + 1f) / nz - 1), 0.2f);
            Crate(l, key, f.Child(-0.5f * hx, 0.2f, 0.3f));
            Crate(l, key, f.Child(0.45f * hx, 0.2f, -0.4f, Cos16(1), Sin16(1)));
            int from = l.Columns.Count;
            for (int i = -1; i <= 1; i += 2) Col(l, f, 0.5f * hx * i, 0, hz + ov, floor, ridge + ch + cz * 1.2f);
            Solid(l, f, from, 0, 0, hx + ov, hz + ov, floor, ridge + ch + cz * 1.2f);
        }
    }
}
