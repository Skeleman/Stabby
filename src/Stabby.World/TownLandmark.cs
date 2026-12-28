using System;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const int LandmarkVariants = 30, LandmarkKinds = 6, Lighthouse = 4, MarketHall = 5;
        const float LandmarkTop = 2.0f, LandmarkReach = 0.6f, TowerSkirt = 0.45f;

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
                float side = rng.NextFloat() < 0.5f ? -1 : 1;
                if (kind == 0)
                {
                    LandmarkTower(l, key, g, TowerHalf, 3, side, style, adobe, adobe ? 0 : 1.6f);
                    Well(l, key, g.Child(3.4f * side, 0, TowerHalf + 1.9f));
                    front = g.Z + TowerHalf * g.U;
                }
                else if (kind == MarketHall)
                {
                    float hz = rng.Range(2.8f, 3.3f);
                    MarketHallBody(l, key, g, style, rng.Range(4.0f, 4.8f), hz);
                    front = g.Z + (hz + 0.4f) * g.U;
                }
                else if (kind == 3)
                {
                    LandmarkTower(l, key, g.Child(-side * 3.0f, 0, 0), KeepHalf, 4, side, style, true, 0);
                    LandmarkTower(l, key, g.Child(side * 3.8f, 0, -0.5f, Cos16(4), -side * Sin16(4)), TowerHalf, 5, side, style, adobe, adobe ? 0 : 3);
                    mid = g.X - g.U * side * 3.0f;
                    front = g.Z + KeepHalf * g.U;
                }
                else
                {
                    int hall = l.Pieces.Count;
                    Home(l, key, g, 1, rng.Range(0, 4), style, -1, null, true);
                    var t = g.Child(side * 1.2f, 0, (Behind(l, hall) - g.Z) / g.U - TowerSkirt - TowerHalf, Cos16(4), side * Sin16(4));
                    if (kind == Lighthouse) LighthouseTower(l, key, t, side, style);
                    else LandmarkTower(l, key, t, TowerHalf, kind == 1 ? 4 : 5, side, style, adobe || kind == 2, adobe && kind == 1 ? 0 : 2);
                    mid = l.DoorX;
                    front = g.Z + l.DoorZ;
                }
            }, LandmarkReach, LandmarkTop, true);
            Restyle(l, start, style);
            l.DoorX = mid;
            l.DoorZ = front;
        }

        static float Behind(StructureLayout l, int from)
        {
            float back = float.MaxValue;
            for (int i = from; i < l.Pieces.Count; i++) back = Math.Min(back, l.Pieces[i].Z - PieceDeep(l.Pieces[i]));
            return back;
        }

        const float TowerHalf = 2.8f, KeepHalf = 3.3f, TowerStorey = Plate - Fy, TowerOut = 0.22f;

        static void TowerWall(StructureLayout l, ulong key, in Frame w, float x, float y, float wide, float top, int m)
        {
            Box(l, key, w, x, y, 0.5f * (TowerOut - WallInner), wide, top - y, WallInner + TowerOut, m, GX);
            if (m != Stone) return;
            var p = l.Pieces[l.Pieces.Count - 1];
            p.Q = Sawn;
            l.Pieces[l.Pieces.Count - 1] = p;
        }

        static float TowerBody(StructureLayout l, ulong key, in Frame f, float hw, int storeys, float side, int style, bool roofed)
        {
            int m = style == StyleAdobe ? Adobe : Stone, first = l.Rooms.Count;
            float top = Fy + storeys * TowerStorey, foot = hw - WallInner - StairFoot, head = 2.6f;
            var rng = Rng.Stream(key + (ulong)first, "tower-body");
            Box(l, key, f, 0, -1.5f, 0, 2 * hw + 0.8f, 2.0f, 2 * hw + 0.8f, m, GX, 0, 2);
            Touch(l, f, 0, 0, 0, hw);
            Floor(l, key, f, hw, hw, Fy, Plank);
            for (int k = 0; k < 4; k++)
            {
                var w = f.Child(hw * Sin16(4 * k), 0, hw * Cos16(4 * k), Cos16(4 * k), -Sin16(4 * k));
                float half = (k & 1) == 0 ? hw + TowerOut : hw;
                Touch(l, w, 0, 0, 0, 0.3f);
                if (k == 0)
                {
                    for (int s = -1; s <= 1; s += 2) TowerWall(l, key, w, s * 0.5f * (half + 0.55f), 0.2f, half - 0.55f, top, m);
                    TowerWall(l, key, w, 0, head, 1.1f, top, m);
                    AdobeDoor(l, key, ref rng, w, 0, head, false, m);
                }
                else TowerWall(l, key, w, 0, 0.2f, 2 * half, top, m);
                for (int j = 0; j < storeys; j++)
                {
                    float climb = (j & 1) == 0 ? side : -side;
                    var v = w.Child(0, j * TowerStorey, 0);
                    if (j > 0) Box(l, key, v, 0, Fy - 0.12f, TowerOut + 0.04f, 2 * half + ((k & 1) == 0 ? 0.16f : 0.6f), 0.18f, 0.1f, Stone, GV, 0, 1);
                    if (k == 0 && j == 0 || (k & 1) != 0 && (k == 1 ? 1 : -1) == climb) continue;
                    Round(l, key, v, 0, 1.525f, 0.17f, 0.12f, 0.95f, 0.95f, m, GX, RoundLog, 0, 0, 0, 1);
                    ArchedWindow(l, key, v, 0, 1.66f, 2.34f, 0.235f, 0.34f);
                    Box(l, key, v, 0, 1.66f, 0.25f, 0.04f, 0.68f, 0.03f, Timber, GV, 0, 0);
                    Box(l, key, v, 0, 1.49f, 0.2f, 0.8f, 0.08f, 0.16f, Timber, GX, 0, 0);
                }
                WallCols(l, w, 2 * hw, new[] { k == 0 ? 1 : 0 }, roofed ? top + 0.85f : top);
            }
            Steps(l, key, f.Child(0, 0, hw + 0.2f), 0);
            Solid(l, f, l.Columns.Count, 0, 0, hw, hw, -1.5f, Fy);
            Room(l, f, hw - WallInner, hw - WallInner, Fy, Plate, 0);
            for (int j = 1; j < storeys; j++)
            {
                float climb = (j & 1) == 1 ? side : -side;
                Storey(l, key, f.Child(0, (j - 1) * TowerStorey, 0), hw, hw, hw, TowerStorey, climb, foot, j == 1 ? 0 : -climb * 0.5f * hw);
            }
            if (roofed) Climb(l, key, f.Child(0, (storeys - 1) * TowerStorey, 0), hw, hw, (storeys & 1) == 1 ? side : -side, foot, l.Rooms.Count - 1, -1);
            if (roofed) Box(l, key, f, 0, top - 0.2f, 0, 2 * hw, 0.2f, 2 * hw, Plank, GX, 1, 2);
            else
            {
                Box(l, key, f, 0, top, 0, 2 * hw + 0.5f, 0.2f, 2 * hw + 0.5f, Timber, GX, 0, 2);
                Solid(l, f, l.Columns.Count, 0, 0, hw, hw, top, top + 0.2f);
            }
            int fittings = l.Pieces.Count;
            var r = f.Child(0, 0, 0, 1, 0, 0, 0);
            PlaceCrate(l, ref rng, r, (-side * (hw - 0.65f), -hw + 0.65f), (-side * (hw - 0.65f), hw - 0.65f));
            Table(l, rng.NextU64(), r.Child(-side * (hw - 0.9f), Fy, 0, 0, 1));
            for (int j = 1; j < storeys; j++)
            {
                float climb = (j & 1) == 1 ? side : -side;
                Crate(l, rng.NextU64(), r.Child(climb * (hw - 0.6f), j * TowerStorey + Fy + SlabProud, hw - 0.6f));
            }
            l.Inside.Add((fittings, l.Pieces.Count, InsideFurnish));
            return top;
        }

        static void LandmarkTower(StructureLayout l, ulong key, in Frame f, float hw, int storeys, float side, int style, bool crenel, float spire)
        {
            int m = style == StyleAdobe ? Adobe : Stone, roof = style == StyleStilt || style == StyleTropical ? Thatch : Plank;
            bool open = crenel && spire <= 0;
            float h = TowerBody(l, key, f, hw, storeys, side, style, open), top;
            if (crenel)
            {
                float cw = 2 * hw + 0.6f, ch = 0.5f * cw - 0.15f;
                if (!open) Box(l, key, f, 0, h, 0, cw, 0.35f, cw, m, GX, 0, 1);
                Box(l, key, f, 0, h, 0, cw, 1.35f, cw, m, GX, 2, 2);
                int n = Math.Max(2, (int)(cw / 0.9f));
                for (int k = 0; k < 4; k++)
                {
                    var fr = f.Child(0, 0, 0, Cos16(4 * k), Sin16(4 * k));
                    Box(l, key, fr, 0, h - 0.15f, ch, (k & 1) == 0 ? cw : cw - 0.6f, 1.0f, 0.3f, m, GV, 0, 1);
                    for (int i = 0; i < n; i++)
                        if ((k & 1) == 0 || i > 0 && i < n - 1) Box(l, key, fr, -0.5f * cw + 0.25f + (cw - 0.5f) * i / (n - 1), h + 0.85f, ch, 0.45f, 0.5f, 0.3f, m, GV, 0, 1);
                }
                top = h + 1.35f;
                if (spire > 0)
                {
                    float hz = 0.7f * hw;
                    Pitched(l, key, f.Child(0, h + 0.35f - Plate, 0), hz, hz, spire / hw, Plate - 0.2f * spire / hw, Plate + hz * spire / hw, 0, 1, roof, true);
                    top = Math.Max(top, h + 0.35f + hz * spire / hw);
                }
            }
            else
            {
                float hz = hw + TowerOut, rr = Math.Max(1.2f, spire) / 1.5f;
                Pitched(l, key, f.Child(0, h + 0.2f - Plate, 0), hz, hz, rr, Plate - 0.35f * rr, Plate + hz * rr, 0, 1, roof, true);
                top = h + 0.2f + hz * rr;
            }
            if (open) l.Deck = TowerDeck(f, hw - 0.2f, h);
            else Solid(l, f, l.Columns.Count, 0, 0, 0.6f * hw, 0.6f * hw, h, top);
        }

        static float[] TowerDeck(in Frame f, float reach, float h) => new[] { f.X - f.U * reach, f.X + f.U * reach, f.Z - f.U * reach, f.Z + f.U * reach, f.Y + f.U * (h + SlabProud) };

        static void LighthouseTower(StructureLayout l, ulong key, in Frame f, float side, int style)
        {
            const float Out = 0.75f, Lamp = 1.5f, Room = 1.8f;
            float hw = TowerHalf, h = TowerBody(l, key, f, hw, 4, side, style, true), hg = hw + Out, mid = 0.5f * (hg + hw - 0.05f), deep = hg - hw + 0.05f;
            for (int k = 0; k < 4; k++)
            {
                var fr = f.Child(0, 0, 0, Cos16(4 * k), Sin16(4 * k));
                Box(l, key, fr, 0, h - 0.28f, mid, 2 * ((k & 1) == 0 ? hg : hw - 0.05f), 0.3f, deep, Stone, GX, 0, 2);
                Solid(l, fr, l.Columns.Count, 0, mid, hg, 0.5f * deep, h - 0.28f, h + 0.02f);
                Solid(l, fr, l.Columns.Count, 0, hg - 0.05f, hg, 0.05f, h, h + 0.95f);
                Box(l, key, fr, 0, h + 0.87f, hg - 0.05f, 2 * hg, 0.08f, 0.08f, Iron, GX, 0, 1);
                for (int i = 0; i < 6; i++) Box(l, key, fr, -hg + 0.05f + (2 * hg - 0.1f) * i / 6, h, hg - 0.05f, 0.07f, 0.9f, 0.07f, Iron, GV, 0, 0);
                Box(l, key, fr, 0.5f * Lamp, h, 0.5f * Lamp, 0.12f, Room, 0.12f, Iron, GV, 0, 1);
            }
            Box(l, key, f, 0, h, 0, Lamp, 0.35f, Lamp, Iron, GX, 0, 2);
            Box(l, key, f, 0, h + 0.35f, 0, 0.55f * Lamp, Room - 0.5f, 0.55f * Lamp, Ember, GX, 0, 2);
            HangingLantern(l, key, f.Child(0, h + Room - 0.3f, 0, 1, 0, 0, Tiers - 1, 3));
            float hz = 0.5f * Lamp + 0.2f, rr = 1.4f, cap = h + Room;
            Pitched(l, key, f.Child(0, cap - Plate, 0), hz, hz, rr, Plate - 0.35f * rr, Plate + hz * rr, 0, 1, Iron, true);
            float top = cap + hz * rr;
            Box(l, key, f, 0, top - 0.1f, 0, 0.12f, 0.6f, 0.12f, Iron, GV, 0, 1);
            Solid(l, f, l.Columns.Count, 0, 0, 0.5f * Lamp, 0.5f * Lamp, h, top);
            l.Deck = TowerDeck(f, hw - 0.2f, h);
        }

        static void MarketHallBody(StructureLayout l, ulong key, in Frame f, int style, float hx, float hz)
        {
            bool adobe = style == StyleAdobe;
            int post = adobe ? Adobe : Timber;
            float pw = adobe ? 0.5f : 0.3f, top = 3.6f, ov = 0.2f;
            Box(l, key, f, 0, -1.2f, 0, 2 * hx + 0.8f, 1.4f, 2 * hz + 0.8f, Stone, GX, 0, 2);
            Solid(l, f, l.Columns.Count, 0, 0, hx + 0.4f, hz + 0.4f, -1.2f, 0.2f);
            int nx = 2 * Math.Max(1, (int)Math.Round(hx / 2.1f - 0.5f)) + 1, nz = Math.Max(1, (int)Math.Round(2 * hz / 2.1f));
            for (int i = 0; i <= nx; i++)
                for (int j = 0; j <= nz; j++)
                {
                    if (i > 0 && i < nx && j > 0 && j < nz) continue;
                    float x = -hx + 2 * hx * i / nx, z = -hz + 2 * hz * j / nz;
                    bool corner = (i == 0 || i == nx) && (j == 0 || j == nz);
                    Box(l, key, f, x, 0.2f, z, pw + 0.2f, 0.15f, pw + 0.2f, Stone, GV, 0, 1);
                    Box(l, key, f, x, 0.2f, z, pw, top - 0.2f, pw, post, GV, 0, corner ? 2 : 1);
                    Touch(l, f, x, 0.2f, z, 0.5f * pw + 0.1f);
                    Col(l, f, x, z, 0.5f * pw, 0.2f, top);
                }
            for (int k = 0; k < 2; k++)
            {
                var fr = f.Child(0, 0, 0, Cos16(8 * k), Sin16(8 * k));
                Box(l, key, fr, 0, top - 0.3f, hz, 2 * hx + 0.3f, 0.3f, 0.3f, Timber, GX, 0, 1);
                Box(l, key, fr, hx, top - 0.3f, 0, 0.3f, 0.3f, 2 * hz + 0.3f, Timber, GX, 0, 1);
            }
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
            for (int i = -1; i <= 1; i += 2) Col(l, f, 0.5f * hx * i, 0, hz + ov, top, ridge + ch + cz * 1.2f);
            Solid(l, f, from, 0, 0, hx + ov, hz + ov, top, ridge + ch + cz * 1.2f);
        }
    }
}
