using System;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const int LandmarkVariants = 20, LandmarkKinds = 4;
        const float LandmarkTop = 2.0f;

        public static int LandmarkKind(int tier) => Math.Max(0, Math.Min(LandmarkKinds - 1, tier));

        public static int LandmarkVariant(int kind, int style) => kind * Styles + style;

        public static int LandmarkKindOf(int variant) => variant / Styles;

        static void TownLandmark(StructureLayout l, ulong key, in Frame f)
        {
            int v = Deck("town-landmark", key, LandmarkVariants), kind = v / Styles, style = v % Styles, start = l.Pieces.Count;
            bool adobe = style == StyleAdobe;
            float front = 0;
            Fit(l, f, g =>
            {
                var rng = Rng.Stream(key, "town-landmark");
                float hk = rng.Range(0.95f, 1.08f);
                if (kind == 0)
                {
                    LandmarkTower(l, key, g.Child(0, 0, -1.2f), 2.6f, 7.5f * hk, style, adobe, false, 1.6f);
                    Well(l, key, g.Child(0, 0, 2.4f));
                    front = 3.2f * g.U;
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
                    LandmarkTower(l, key, g.Child(0, 0, 1.2f - s.Hz * sc - 0.5f * w + 0.3f), w, h, style, adobe || kind == 2, false, 2);
                    front = (1.2f + s.Hz * sc) * g.U;
                }
            }, FitReach, LandmarkTop);
            Restyle(l, start, style);
            l.DoorX = 0;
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
            Col(l, f, 0, 0, 0.6f * w, -1.5f, top);
        }
    }
}
