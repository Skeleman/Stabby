using System;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const int RowLooks = 12, RowHouseVariants = RowLooks * Styles, RowNarrow = 8, RowOpenEast = 1, RowOpenWest = 2;
        public const float RowLapM = 0.02f, LanternShare = 0.55f, PartyFootM = 2f;
        const float PartyOut = 0.22f, PartyIn = 0.1f, RowStairFoot = 0.45f, RowTop = 8.6f;
        static readonly int[] RowOpen = { 0, 0, 0, 0, RowOpenEast, RowOpenEast, RowOpenWest, RowOpenWest, 0, 0, RowOpenEast, RowOpenWest };
        internal static readonly float[] RowSeat = { 0, 0, 0.23f, 0.36f, -0.23f, 0.36f, 0.23f, -0.36f, -0.23f, -0.36f }, RowNarrowSeat = { 0, 0, 0.18f, 0.27f, -0.18f, 0.27f, 0.18f, -0.27f, -0.18f, -0.27f };

        public static int RowHouseVariant(int style, int k) => style * RowLooks + k;

        public static int RowLook(int variant) => variant % RowLooks;

        public static int RowOpenSides(int variant) => RowOpen[variant % RowLooks];

        public static bool RowLantern(int variant)
        {
            int k = variant % RowLooks, i = RowOpen[k] == 0 && k < RowNarrow ? k : k % 2;
            float at = 0.2f * (variant / RowLooks) + LanternShare * i;
            return (int)(at + LanternShare) > (int)at;
        }

        static void RowHouse(StructureLayout l, ulong key, in Frame f)
        {
            int v = Deck("row-house", key, RowHouseVariants), style = v / RowLooks, k = v % RowLooks, open = RowOpenSides(v), start = l.Pieces.Count;
            bool narrow = k >= RowNarrow;
            l.Seat = narrow ? RowNarrowSeat : RowSeat;
            var rng = Rng.Stream(key, "row-house");
            bool adobe = style == StyleAdobe;
            var roofs = StyleKits[style][KitRoofing];
            int rf = Array.IndexOf(KitOptionNames[KitRoofing], roofs[k % roofs.Length]), m = RoofingMat[rf], gable = style == StyleTemperate ? (k + k / 3) % 3 : 0;
            float hx = narrow ? 2.3f + 0.06f * (k * 2 % 5) : 2.8f + 0.12f * (k * 7 % 10), hz = narrow ? 3.4f + 0.05f * (k * 3 % 5) : 4.25f + 0.083f * (k * 3 % 10), dy = k % 3 == 0 ? 0 : rng.Range(2.45f, 2.65f), wt = Plate + dy;
            float hd = dy > 0 && !adobe ? hz + 0.15f : hz, mu = f.Metres, head = DoorHead(mu);
            float rr = Math.Min(rng.Range(0.8f, 1.0f) * StylePitch(style), (RowTop - wt) / (hx - 0.2f)), th = RoofDepth(m) / rr, hr = hx + 0.18f - 1.4f * th, trim = 0.4f * th + 0.02f, y1 = Plate + hr * rr;
            float sc = open == RowOpenEast ? -1 : open == RowOpenWest ? 1 : rng.NextFloat() < 0.5f ? -1 : 1;
            int door = rng.Range(0, 2);
            var kf = new[] { 2, 2 };
            kf[door] = 1;
            var kb = new[] { rng.NextFloat() < 0.6f ? 2 : 0, rng.NextFloat() < 0.6f ? 2 : 0 };
            var ks = new[] { 2, 2, 2 };
            float dx = door == 0 ? -0.5f * hx : 0.5f * hx, inner = door == 0 ? 1 : -1;
            l.DoorX = f.X + f.U * dx;
            l.DoorZ = f.U * hz;
            Room(l, f, hx - WallInner, hz - WallInner, Fy, Plate, 0);

            var front = f.Child(0, 0, hz, 1, 0);
            var back = f.Child(0, 0, -hz, -1, 0);
            var side = open == RowOpenEast ? f.Child(hx, 0, 0, 0, -1) : f.Child(-hx, 0, 0, 0, 1);
            if (adobe)
            {
                var ar = Rng.Stream(key, "adobe-house");
                AdobeWall(l, key, ref rng, ref ar, front, 2 * hx, kf, wt, head, false, true);
                AdobeWall(l, key, ref rng, ref ar, back, 2 * hx, kb, wt, head);
                if (open != 0) AdobeWall(l, key, ref rng, ref ar, side, 2 * hz, ks, wt, head);
                Canopy(l, key, front, dx);
            }
            else
            {
                float low = dy > 0 ? 0 : trim;
                InnWall(l, key, ref rng, front, 2 * hx, kf, low, 0, head);
                InnWall(l, key, ref rng, back, 2 * hx, kb, low, 0, head);
                if (open != 0) InnWall(l, key, ref rng, side, 2 * hz, ks, 0, 0, head);
                Plinth(l, key, ref rng, front, 2 * hx);
                Plinth(l, key, ref rng, back, 2 * hx);
                if (open != 0) Plinth(l, key, ref rng, side, 2 * hz);
                for (int i = 0; i < 4; i++)
                {
                    int s = (i & 1) == 0 ? -1 : 1;
                    float reach = (open & (s > 0 ? RowOpenEast : RowOpenWest)) != 0 ? 0.15f : PartyOut - 0.5f * RowLapM;
                    Box(l, key, f, s * (hx + 0.5f * (reach - 0.15f)), 0.35f, (i & 2) == 0 ? -hz : hz, 0.15f + reach, Plate - 0.35f - low * rr, 0.3f, Timber, GV, 0, 1);
                }
            }
            Box(l, key, f, 0, -0.35f, 0, 2 * hx + 0.35f, 0.7f, 2 * hz + 0.35f, Stone, GX, 1, 2);
            Box(l, key, f, 0, 0.35f, 0, 2 * hx + 0.2f, wt - 0.35f, 2 * hz + 0.2f, Plaster, GX, 2, 2);
            Floor(l, key, f, hx, hz, Fy, Plank);
            if (dy > 0 && adobe) Storey(l, key, f, hx, hz, hz, dy, -sc, RowStairFoot, dx);
            else if (dy > 0) Upper(l, key, ref rng, f, hx, hz, dy, -sc, RowStairFoot, dx, trim, 0, (RowOpenEast | RowOpenWest) & ~open, open);
            for (int s = -1; s <= 1; s += 2) Party(l, key, f, s, hx, hz, hd, wt, adobe ? 0.45f : Math.Max(0.3f, 0.2f * rr + 0.15f), (open & (s > 0 ? RowOpenEast : RowOpenWest)) != 0, adobe, style == StyleAlpine);

            var fr = f.Child(0, dy, 0);
            if (adobe) FlatRoof(l, key, fr, hx, hz, sc, Plate, true);
            else
            {
                var t = fr.Child(0, 0, 0, 0, 1);
                float verge = gable > 0 ? -0.1f : style == StyleAlpine ? 0.75f : rng.Range(0.3f, 0.5f);
                if (rf == 0) Roof(l, key, ref rng, t, hd, hr, rr, Plate, y1, verge, 3);
                else Pitched(l, key, t, hd, hr, rr, Plate, y1, verge, 3, m, false);
                Lined(l, key, t, hd, hr, rr);
                if (gable == 0)
                {
                    Gables(l, key, t, hd, hr, rr, -1);
                    for (int s = -1; s <= 1; s += 2) Box(l, key, t, s * hd, Plate - 0.02f, 0, 0.18f, 0.12f, 2 * (hr + th - 0.11f / rr), Plaster, GZ, 0, 0);
                }
                else GableWalls(l, key, t, hd, hx + 0.1f, hr + th, rr, gable == 1);
                if (style == StyleAlpine) RoofStones(l, key, t, hd, hr, rr);
            }
            var flue = Flue(l, f, sc, hx);
            if (style == StyleTemperate || style == StyleAlpine)
            {
                float cx = sc * (hx - 0.42f), foot = Math.Min(y1, Plate + (hr + th - hx + 0.8f) * rr) + dy + 0.1f;
                if (dy > 0)
                {
                    int from = l.Pieces.Count;
                    Box(l, key, flue.Child(0, 0, 0, 1, 0, 0, 0), cx, Plate, 0, 0.7f, dy + 0.12f, 0.86f, Stone, GX);
                    l.Inside.Add((from, l.Pieces.Count, InsideFurnish));
                    Solid(l, flue, l.Columns.Count, cx, 0, 0.35f, 0.43f, Plate - 0.1f, wt);
                }
                Box(l, key, flue, cx, wt + 0.1f, 0, 0.76f, foot - wt - 0.1f, 0.9f, Stone, GX);
                var breast = l.Pieces[l.Pieces.Count - 1];
                breast.Q = Sawn;
                l.Pieces[l.Pieces.Count - 1] = breast;
                Chimney(l, key, ref rng, flue, cx, y1 + dy, y1 + dy + 0.35f, foot - 0.02f);
            }
            int fixtures = l.Pieces.Count;
            Hearth(l, key, ref rng, flue, sc, hx);
            var r = f.Child(0, 0, 0, 1, 0, 0, 0);
            Seating(l, ref rng, r, (dy > 0 ? sc : -sc) * (hx - 1.4f), -hz + 1.1f);
            float far = hx - 0.5f, near = hz - 0.5f;
            PlaceCrate(l, ref rng, r, (-sc * far, near), (sc * far, near), (sc * far, 1.4f));
            if (dy > 0) Bedroom(l, key, ref rng, f, hx, hz, sc);
            l.Inside.Add((fixtures, l.Pieces.Count, InsideFurnish));
            Steps(l, key, adobe ? front.Child(0, 0, 0.1f) : front, dx);
            var lamp = Rng.Stream(key, "door-lantern");
            if (RowLantern(v)) Bracket(l, lamp.NextU64(), front.Child(dx + inner * 0.86f, 2.55f, adobe ? 0.2f : 0.14f), lamp.Range(0.36f, 0.46f));

            var none = new int[3];
            WallCols(l, front, 2 * hx, kf, wt);
            WallCols(l, back, 2 * hx, kb, wt);
            WallCols(l, f.Child(hx, 0, 0, 0, -1), 2 * hz, none, wt);
            WallCols(l, f.Child(-hx, 0, 0, 0, 1), 2 * hz, none, wt);
            for (float x = -hx + 0.4f; x < hx; x += 0.8f)
                for (float z = -hz + 0.4f; z < hz; z += 0.8f)
                    Col(l, f, x, z, 0.5f, -0.35f, Fy);
            Restyle(l, start, style);
        }

        static void Party(StructureLayout l, ulong key, in Frame f, int s, float hx, float hz, float hd, float wt, float up, bool open, bool adobe, bool timber)
        {
            float a = hx - PartyIn, sx = PartyIn + PartyOut, x = s * (a + 0.5f * sx), proud = s > 0 ? 0.12f : 0.095f, step = s > 0 ? 0.015f : 0, top = wt + up + step, seam = adobe ? wt : wt - 0.1f;
            if (adobe)
                for (int e = -1; e <= 1; e += 2)
                {
                    float w = PartyOut + 0.42f;
                    Box(l, key, f, s * (hx + PartyOut - 0.5f * w), -0.3f, e * (hz + AdobePierOut + 0.5f * (proud - 0.12f)), w, wt + 1.15f + step, AdobePier, Plaster, GX, 0, 1, 1, 0, 0, 0, 0, 0.15f);
                    Col(l, f, s * hx, e * (hz + AdobePierOut), 0.4f, -0.35f, wt + 0.85f);
                }
            if (!open)
            {
                Box(l, key, f, x, -PartyFootM, 0, sx, PartyFootM + 0.35f, 2 * (hz + proud), Stone, GZ);
                Box(l, key, f, x, 0.35f, 0, sx, Math.Min(Plate, seam) - 0.35f, 2 * (hz + proud), Plaster, GZ);
                if (wt > Plate) Box(l, key, f, x, Plate, 0, sx, seam - Plate, 2 * (hd + proud), Plaster, GZ);
            }
            else if (adobe) return;
            Box(l, key, f, x, seam, 0, sx, top - seam, 2 * (hd + proud), timber ? Stone : Plaster, GZ);
            if (!adobe) Box(l, key, f, s * (hx + PartyOut - 0.5f * (sx + 0.06f)), top, 0, sx + 0.06f, 0.09f, 2 * (hd + proud + 0.03f), Stone, GZ);
        }

        static void Lined(StructureLayout l, ulong key, in Frame t, float hd, float hr, float rr)
        {
            const float Board = 0.08f, Under = 0.05f, Drop = 0.08f;
            float high = hr * rr - 0.1f;
            for (int sg = -1; sg <= 1; sg += 2)
                Box(l, key, t, 0, Plate - Drop, sg * (hr + (0.5f * Board - Under + 0.5f * (Drop - high)) / rr), 2 * hd, high + Drop, Board / rr, Plank, GX, 0, 0, 1, 0, 0, -sg / rr);
        }

        static void GableWalls(StructureLayout l, ulong key, in Frame t, float hd, float w, float edge, float rr, bool stepped)
        {
            const float Over = 0.22f, Thick = 0.3f, Cap = 0.08f;
            float At(float z) => Plate + (edge - z) * rr + Over;
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * (hd - 0.01f);
                if (stepped)
                {
                    const int Rises = 4;
                    float y = Plate;
                    for (int i = 0; i < Rises; i++)
                    {
                        float z = w * (Rises - i) / Rises, top = At(w * (Rises - i - 1) / Rises);
                        Box(l, key, t, x, y, 0, Thick, top - y, 2 * z, Plaster, GZ, 0, 2);
                        Box(l, key, t, x, top, 0, Thick + 0.08f, Cap, 2 * z + 0.06f, Stone, GZ, 0, 1);
                        y = top;
                    }
                }
                else
                {
                    const float Tip = 0.15f;
                    float ys = At(w), yt = At(Tip), h = yt - ys, tz = 0.11f / rr;
                    Box(l, key, t, x, Plate, 0, Thick, ys - Plate, 2 * w, Plaster, GZ, 0, 2);
                    Box(l, key, t, x, ys, 0, Thick, h, w + Tip, Plaster, GV, 0, 2, 1, 0, 0, 0, (w - Tip) / h);
                    for (int g = -1; g <= 1; g += 2)
                    {
                        Box(l, key, t, x, ys, g * (0.5f * (w + Tip) + 0.5f * tz), Thick + 0.08f, h, tz, Stone, GV, 0, 1, 1, 0, 0, -g / rr);
                        Box(l, key, t, x, ys - 0.1f, g * (w - 0.03f), Thick + 0.1f, 0.2f, 0.24f, Stone, GZ, 0, 1);
                    }
                    Box(l, key, t, x, yt - 0.02f, 0, Thick + 0.1f, 0.16f, 2 * (Tip + tz), Stone, GZ, 0, 1);
                }
                if (s < 0) continue;
                float hy = Plate + 0.32f * (edge * rr), face = hd - 0.01f + 0.5f * Thick;
                Box(l, key, t, face, hy, 0, FillM, 0.62f, 0.5f, Plank, GZ, 0, 1);
                Box(l, key, t, face + 0.02f, hy + 0.62f, 0, 0.12f, 0.12f, 0.74f, Timber, GZ, 0, 0);
                Box(l, key, t, face + 0.02f, hy - 0.07f, 0, 0.14f, 0.07f, 0.66f, Stone, GZ, 0, 0);
            }
        }
    }
}
