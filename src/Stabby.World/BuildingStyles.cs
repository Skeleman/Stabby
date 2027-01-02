using System;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const int StyleTemperate = 0, StyleAlpine = 1, StyleAdobe = 2, StyleStilt = 3, StyleTropical = 4, Styles = 5;
        public const int Smithy = 0, Granary = 1, Shrine = 2, Workshop = 3, Townhouse = 4, Market = 5, Roles = 6;
        public const int StyledHouses = 12, HouseVariants = StyledHouses * Styles, TownBuildingVariants = Roles * Styles, InnLooks = 3, InnVariants = InnLooks * Styles;
        public static readonly string[] StyleIds = { "temperate", "alpine", "adobe", "stilt", "tropical" };

        public const int KitPlan = 0, KitRoof = 1, KitRoofing = 2, KitPitch = 3, KitDoor = 4, KitWindows = 5, KitPillars = 6, KitTrim = 7, KitSlots = 8;
        public static readonly string[] KitSlotNames = { "plans", "roofs", "roofing", "pitch", "doors", "windows", "pillars", "trim" };
        public static readonly string[][] KitOptionNames =
        {
            new[] { "square", "long", "storey", "annex" },
            new[] { "gable", "hip", "flat" },
            new[] { "straw", "thatch", "plank", "stone", "earth" },
            new[] { "low", "mid", "steep" },
            new[] { "centre", "offset", "back" },
            new[] { "few", "many" },
            new[] { "posts", "bare" },
            new[] { "lantern", "plain" },
        };
        static readonly float[] KitPitches = { 0.6f, 1, 1.35f };

        public static readonly string[][][] StyleKits =
        {
            new[] { new[] { "square", "long", "storey", "annex" }, new[] { "gable", "hip" }, new[] { "straw", "thatch", "plank", "stone" }, new[] { "mid", "steep" }, new[] { "centre", "offset", "back" }, new[] { "few", "many" }, new[] { "posts", "bare" }, new[] { "lantern", "plain" } },
            new[] { new[] { "square", "long", "storey", "annex" }, new[] { "gable" }, new[] { "plank" }, new[] { "low" }, new[] { "centre", "offset", "back" }, new[] { "few", "many" }, new[] { "posts" }, new[] { "lantern", "plain" } },
            new[] { new[] { "square", "long", "storey", "annex" }, new[] { "flat" }, new[] { "earth" }, new[] { "mid" }, new[] { "centre", "offset", "back" }, new[] { "few", "many" }, new[] { "posts", "bare" }, new[] { "lantern", "plain" } },
            new[] { new[] { "square", "long", "storey" }, new[] { "gable", "hip" }, new[] { "thatch", "plank" }, new[] { "steep" }, new[] { "centre", "offset" }, new[] { "few", "many" }, new[] { "posts", "bare" }, new[] { "plain" } },
            new[] { new[] { "square", "long", "storey" }, new[] { "hip", "gable" }, new[] { "thatch" }, new[] { "mid", "steep" }, new[] { "centre", "offset" }, new[] { "few", "many" }, new[] { "posts", "bare" }, new[] { "plain" } },
        };

        static readonly int[][] HouseKits = BuildHouseKits();

        static int[][] BuildHouseKits()
        {
            var kits = new int[HouseVariants][];
            for (int s = 0; s < Styles; s++)
            {
                var all = new System.Collections.Generic.List<int[]>();
                var c = new int[KitSlots];
                void Walk(int slot)
                {
                    if (slot == KitSlots)
                    {
                        bool flat = c[KitRoof] == 2, earth = c[KitRoofing] == 4;
                        if (flat == earth && (c[KitRoofing] != 0 || c[KitRoof] == 0)) all.Add((int[])c.Clone());
                        return;
                    }
                    foreach (var name in StyleKits[s][slot])
                    {
                        c[slot] = Array.IndexOf(KitOptionNames[slot], name);
                        Walk(slot + 1);
                    }
                }
                Walk(0);
                var taken = new bool[all.Count];
                for (int k = 0; k < StyledHouses; k++)
                {
                    int best = (int)(Rng.Mix((ulong)s + 1) % (ulong)all.Count), bestMin = -1, bestSum = -1;
                    if (k > 0)
                        for (int i = 0; i < all.Count; i++)
                        {
                            if (taken[i]) continue;
                            int min = KitSlots, sum = 0;
                            for (int j = 0; j < k; j++) { int d = KitDistance(all[i], kits[s * StyledHouses + j]); min = Math.Min(min, d); sum += d; }
                            if (min > bestMin || (min == bestMin && sum > bestSum)) { best = i; bestMin = min; bestSum = sum; }
                        }
                    taken[best] = true;
                    kits[s * StyledHouses + k] = all[best];
                }
            }
            return kits;
        }

        static int KitDistance(int[] a, int[] b)
        {
            int d = 0;
            for (int i = 0; i < KitSlots; i++) if (a[i] != b[i]) d++;
            return d;
        }

        public static int HouseKit(int variant, int slot) => HouseKits[variant][slot];

        public static bool RoleInTier(int role, int tier) => tier <= 0 ? role == Granary || role == Shrine : tier == 1 ? role <= Workshop : role < Roles;

        public static int HouseVariant(int style, int k) => style * StyledHouses + (int)((uint)k % StyledHouses);

        public static int TownBuildingVariant(int role, int style) => role * Styles + style;

        public static int StyleOfHouse(int variant) => variant / StyledHouses;

        public static int InnVariant(int style, int k) => style * InnLooks + (int)((uint)k % InnLooks);

        public static int StyleOf(int shape, int variant) => shape == ObjectPart.House ? StyleOfHouse(variant) : shape == ObjectPart.RowHouse ? variant / RowLooks : shape == ObjectPart.TownBuilding || shape == ObjectPart.TownLandmark || shape == ObjectPart.WaterMill || shape == ObjectPart.Windmill || shape == ObjectPart.AnimalGin || shape == ObjectPart.TollHouse || shape == ObjectPart.Quay || shape == ObjectPart.TownWall || shape == ObjectPart.TownGate ? variant % Styles : shape == ObjectPart.Inn ? variant / InnLooks : -1;

        static int InnStyle(ulong key)
        {
            for (int v = 0; v < InnVariants; v++)
                if (ObjectMeshes.Key("inn", 0, v) == key) return v / InnLooks;
            return StyleTemperate;
        }

        static int Dealt(string id, ulong key, int n)
        {
            for (int v = 0; v < n; v++)
                if (ObjectMeshes.Key(id, 0, v) == key) return v;
            return -1;
        }

        static int Deck(string id, ulong key, int n) => Dealt(id, key, n) is var v && v >= 0 ? v : (int)(Rng.Mix(key) % (ulong)n);

        public const int TownWallLooks = 2;

        public const int TownWallGrades = 9;
        public const float TownWallGradeStep = 0.1f;

        public static float TownWallGrade(int variant) => TownWallGradeStep * (variant / Styles);

        static void TownWall(ulong key, StructureLayout l)
        {
            int ring = Dealt("town-wall", key, Styles * TownWallGrades), yard = Dealt("yard-wall", key, Styles);
            int style = (ring >= 0 ? ring : yard >= 0 ? yard : Deck("field-wall", key, TownWallLooks * Styles)) % Styles, m = TownWallMat(style);
            if (ring >= 0) RingWall(key, l, TownWallGrade(ring) / RingScaleY);
            else if (yard >= 0) RingWall(key, l, 0f);
            else Wall(key, l);
            l.Dressed = ring >= 0 && style != StyleAlpine;
            for (int i = 0; i < l.Pieces.Count; i++) { var p = l.Pieces[i]; p.M = m; l.Pieces[i] = p; }
        }

        static int StyleWall(int style) => style == StyleAlpine ? Timber : style == StyleAdobe ? Adobe : style == StyleStilt ? Plank : style == StyleTropical ? Thatch : Plaster;

        static readonly int[] RoofingMat = { Thatch, Thatch, Plank, Stone, Adobe };

        public static int[] StyleKit(int style)
        {
            var kit = new System.Collections.Generic.List<int>();
            void Add(int m) { if (!kit.Contains(m)) kit.Add(m); }
            Add(Stone); Add(Timber); Add(Plank); Add(StyleWall(style)); Add(StyleRoofMat(style, false)); Add(StyleRoofMat(style, true));
            foreach (string roofing in StyleKits[style][KitRoofing]) Add(RoofingMat[System.Array.IndexOf(KitOptionNames[KitRoofing], roofing)]);
            return kit.ToArray();
        }

        static float StyleLift(int style, int role) => style == StyleStilt ? 1.3f : role == Granary ? 0.8f : style == StyleTropical ? 0.6f : 0;

        static float StylePitch(int style) => style == StyleAlpine ? 0.6f : style == StyleStilt ? 1.35f : 1;

        static void Restyle(StructureLayout l, int start, int style)
        {
            int m = StyleWall(style);
            if (m == Plaster) return;
            for (int i = start; i < l.Pieces.Count; i++)
            {
                var p = l.Pieces[i];
                if (p.M != Plaster) continue;
                p.M = m;
                p.Infill = true;
                l.Pieces[i] = p;
            }
        }

        struct Shell
        {
            public float Hx, Hz, Sc, Dx, Lift;
            public int Plan;
        }

        static void House(StructureLayout l, ulong key, in Frame f)
        {
            int v = Deck("house", key, HouseVariants), style = StyleOfHouse(v);
            var kit = HouseKits[v];
            Fit(l, f, g => Home(l, key, g, kit[KitPlan], 0, style, -1, kit));
        }

        static void TownBuilding(StructureLayout l, ulong key, in Frame f)
        {
            int v = Deck("town-building", key, TownBuildingVariants), role = v / Styles, style = v % Styles, start = l.Pieces.Count;
            Fit(l, f, g =>
            {
                var pr = Rng.Stream(key, "town-building");
                int plan = pr.Range(0, 2);
                if (role == Smithy) SmithyShed(l, key, g, style);
                else if (role == Shrine) ShrineCourt(l, key, g, style);
                else if (role == Market) MarketSquare(l, key, g, style);
                else if (role == Townhouse) Home(l, key, g, 2, pr.Range(0, 4), style, role);
                else
                {
                    var s = Home(l, key, g, plan, pr.Range(0, 4), style, role);
                    if (role == Workshop) WorkShed(l, key, g, style, s);
                }
            });
            Restyle(l, start, style);
        }

        const float CrateR = 0.35f;
        const int FitPasses = 4;
        const float FitReach = 0.52f, FitTop = 1.0f, FitMid = 0.002f;

        static void Fit(StructureLayout l, Frame f, Action<Frame> build, float maxReach = FitReach, float maxTop = FitTop, bool centre = false)
        {
            int p0 = l.Pieces.Count, c0 = l.Columns.Count, b0 = l.Boxes.Count, k0 = l.Contacts.Count, u0 = l.Lush.Count, g0 = l.Lights.Count, m0 = l.Rooms.Count, x0 = l.Inside.Count, q0 = l.Portals.Count, s0 = l.Slots.Count, w0 = l.Lanes.Count, t0 = l.Stairs.Count;
            var r0 = l.Roof;
            for (int pass = 0; pass < FitPasses; pass++)
            {
                build(f);
                float west = float.MaxValue, east = float.MinValue, back = float.MaxValue, ahead = float.MinValue, top = 0;
                for (int i = p0; i < l.Pieces.Count; i++)
                {
                    var p = l.Pieces[i];
                    float c = Math.Abs(p.C), s = Math.Abs(p.S);
                    float hx = 0.5f * (c * p.Sx + s * p.Sz);
                    west = Math.Min(west, p.X - hx);
                    east = Math.Max(east, p.X + hx);
                    back = Math.Min(back, p.Z - PieceDeep(p));
                    ahead = Math.Max(ahead, p.Z + PieceDeep(p));
                    top = Math.Max(top, p.Y + p.Sy);
                }
                float mid = 0.5f * (west + east), midZ = centre ? 0.5f * (back + ahead) : 0, k = Math.Min(maxReach / Math.Max(Math.Max(east - mid, Math.Max(ahead - midZ, midZ - back)), 1e-3f), maxTop / Math.Max(top, 1e-3f));
                if (k >= 1 && Math.Max(Math.Abs(mid), Math.Abs(midZ)) <= FitMid || pass == FitPasses - 1) return;
                k = k >= 1 ? 1 : k * 0.99f;
                l.Pieces.RemoveRange(p0, l.Pieces.Count - p0);
                l.Columns.RemoveRange(c0, l.Columns.Count - c0);
                l.Boxes.RemoveRange(b0, l.Boxes.Count - b0);
                l.Contacts.RemoveRange(k0, l.Contacts.Count - k0);
                l.Lush.RemoveRange(u0, l.Lush.Count - u0);
                l.Lights.RemoveRange(g0, l.Lights.Count - g0);
                l.Rooms.RemoveRange(m0, l.Rooms.Count - m0);
                l.Inside.RemoveRange(x0, l.Inside.Count - x0);
                l.Portals.RemoveRange(q0, l.Portals.Count - q0);
                l.Arched.RemoveRange(q0, l.Arched.Count - q0);
                l.Slots.RemoveRange(s0, l.Slots.Count - s0);
                l.Lanes.RemoveRange(w0, l.Lanes.Count - w0);
                l.Stairs.RemoveRange(t0, l.Stairs.Count - t0);
                l.Roof = r0;
                f = new Frame(k * (f.X - mid), f.Y, centre ? k * (f.Z - midZ) : f.Z, f.C, f.S, f.U * k, f.Lo, f.Hi, f.Size);
            }
        }

        static float PieceDeep(in StructurePiece p) => 0.5f * (Math.Abs(p.S) * p.Sx + Math.Abs(p.C) * p.Sz);

        static int StyleRoofMat(int style, bool second) => style == StyleAlpine || style == StyleTemperate && second ? Plank : Thatch;

        static int StyleRoofMat(int style, ulong key) => StyleRoofMat(style, (Rng.Mix(key) & 1) != 0);

        static void StyleRoof(StructureLayout l, ulong key, in Frame f, int style, float hx, float hz, float rr, float y0, float y1, float verge, int nf, float sc, bool gables, float plate = Plate)
        {
            if (style == StyleAdobe) { FlatRoof(l, key, f, hx, hz, sc, plate); return; }
            bool hip = style == StyleTropical;
            Pitched(l, key, f, hx, hz, rr, y0, y1, verge, nf, StyleRoofMat(style, key), hip, plate);
            if (!hip && gables) Gables(l, key, f, hx, hz, rr, sc, plate);
            if (style == StyleAlpine) RoofStones(l, key, f, hx, hz, rr, plate);
        }

        static void RoofStones(StructureLayout l, ulong key, in Frame f, float hx, float hz, float rr, float plate = Plate)
        {
            var sr = Rng.Stream(key, "roof-stones");
            for (int sg = -1; sg <= 1; sg += 2)
                for (float x = -hx + 0.6f; x < hx; x += sr.Range(0.9f, 1.4f))
                {
                    float z = sg * hz * sr.Range(0.35f, 0.65f), w = sr.Range(0.25f, 0.4f);
                    Box(l, key, f, x, plate + (hz - Math.Abs(z)) * rr + 0.12f, z, w, sr.Range(0.14f, 0.22f), w * sr.Range(0.8f, 1.2f), Stone, GX, 0, 1);
                }
        }

        static void FlatRoof(StructureLayout l, ulong key, in Frame f, float hx, float hz, float sc, float plate = Plate, bool piers = false)
        {
            Cover(l, f, hx, hz, plate - 0.8f);
            var r = Rng.Stream(key, "flat-roof");
            float py = plate + 0.25f, ph = r.Range(0.35f, 0.55f);
            if (piers)
            {
                Box(l, key, f, 0, plate - 0.05f, 0, 2 * hx - 0.2f, 0.3f, 2 * hz - 0.2f, Adobe, GX, 0, 1);
                Box(l, key, f, 0, plate - 0.05f, 0, 2 * hx + 0.3f, 0.3f, 2 * hz + 0.3f, Adobe, GX, 2, 2);
            }
            else
            {
                Box(l, key, f, 0, plate - 0.05f, 0, 2 * hx + 0.3f, 0.3f, 2 * hz + 0.3f, Adobe, GX, 0, 2);
                for (int s = -1; s <= 1; s += 2)
                {
                    Box(l, key, f, 0, py, s * (hz + 0.05f), 2 * hx + 0.3f, ph, 0.32f, Adobe, GX, 0, 1, 1, 0, 0, 0, 0, 0.16f);
                    Box(l, key, f, s * (hx + 0.05f), py, 0, 0.32f, ph, 2 * hz - 0.34f, Adobe, GZ, 0, 1, 1, 0, 0, 0, 0, 0.16f);
                }
            }
            if (piers && r.NextFloat() < 0.3f)
            {
                float bx = -sc * 0.45f * hx, bw = hx * r.Range(0.7f, 0.9f), bd = hz * r.Range(0.8f, 1.1f), bh = r.Range(1.3f, 1.6f), bz = -0.25f * hz;
                Round(l, key, f, bx, py - 0.05f, bz, bw, bh + 0.1f, bd, Plaster, GV, RoundDome, 0, 1);
            }
            float cx = sc * (hx - (piers ? 0.9f : 0.4f)), cz = -hz + (piers ? 0.55f : 0.4f), ca = piers ? r.Range(0.2f, 0.25f) : 0;
            Box(l, key, f, cx, py, cz, 0.5f, 1.0f, 0.5f, Adobe, GX, 0, 1, 1, 0, 0, 0, 0.15f, ca);
            Box(l, key, f, cx, py + 1.0f, cz, 0.6f, 0.08f, 0.6f, Adobe, GX, 0, 0);
        }

        static void Platform(StructureLayout l, ulong key, in Frame f0, float hx, float hz, float lift, float front, bool staddles)
        {
            float top = lift + 0.35f, cz = 0.5f * front;
            Box(l, key, f0, 0, lift + 0.1f, cz, 2 * hx + 0.5f, 0.25f, 2 * hz + 0.5f + front, Plank, GX, 0, 2);
            for (int s = -1; s <= 1; s += 2)
                Box(l, key, f0, 0, lift - 0.12f, s * (hz + 0.1f) + (s > 0 ? front : 0), 2 * hx + 0.5f, 0.22f, 0.22f, Timber, GX, 0, 1);
            float ex = hx + 0.1f, ez0 = -hz - 0.1f, ez1 = hz + 0.1f + front;
            int nx = Math.Max(2, (int)(2 * ex / 1.6f) + 1), nz = Math.Max(2, (int)((ez1 - ez0) / 1.6f) + 1);
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    float x = -ex + 2 * ex * i / (nx - 1), z = ez0 + (ez1 - ez0) * j / (nz - 1);
                    if (staddles)
                    {
                        Box(l, key, f0, x, -0.5f, z, 0.32f, lift - 0.15f + 0.5f, 0.32f, Stone, GX, 0, 1, 1, 0, 0, 0, 0.3f);
                        Box(l, key, f0, x, lift - 0.25f, z, 0.62f, 0.12f, 0.62f, Stone, GX, 0, 1);
                    }
                    else Box(l, key, f0, x, -1.2f, z, 0.24f, lift - 0.24f + 1.2f, 0.24f, Timber, GV, 0, 1);
                    Col(l, f0, x, z, staddles ? 0.3f : 0.15f, -1.2f, top);
                }
            int from = l.Columns.Count;
            for (float x = -hx + 0.4f; x < hx; x += 0.8f)
                for (float z = -hz + 0.4f; z < hz + front; z += 0.8f)
                    Col(l, f0, x, z, 0.5f, lift - 0.24f, z < hz ? lift + Fy : top);
            Solid(l, f0, from, 0, cz, hx + 0.25f, hz + 0.25f + 0.5f * front, lift - 0.24f, top);
            l.Deck = new[] { f0.X - f0.U * (hx + 0.25f), f0.X + f0.U * (hx + 0.25f), f0.Z - f0.U * (hz + 0.25f), f0.Z + f0.U * (hz + 0.25f + front), f0.Y + f0.U * top };
            Solid(l, f0, l.Columns.Count, 0, 0, hx, hz, lift - 0.24f, lift + Fy);
        }

        public const float PorchWide = 1.1f;
        const float PorchRise = 0.25f, PorchRun = 0.3f, PorchDeep = 1.1f, PorchFoot = 0.4f;

        static void Stair(StructureLayout l, ulong key, in Frame f0, float top, float x0, float z, float dir)
        {
            int n = (int)Math.Ceiling(top / PorchRise), all = n - 1 + (int)Math.Ceiling(PorchDeep / PorchRise);
            float rise = top / n, run = PorchRun * (all - 1);
            for (int i = 0; i < all; i++)
            {
                float yt = top - rise * (i + 1), x = x0 + dir * PorchRun * (i + 0.5f);
                Box(l, key, f0, x, yt - 0.06f, z, PorchRun + 0.02f, 0.06f, PorchWide, Plank, GX, 0, i < n - 1 ? 1 : 0);
                if (i % 2 == 0)
                    for (int s = -1; s <= 1; s += 2)
                        Box(l, key, f0, x, -PorchDeep - PorchFoot, z + s * (0.5f * PorchWide - 0.05f), 0.08f, yt - 0.06f + PorchDeep + PorchFoot, 0.08f, Timber, GV, 0, 0);
                Solid(l, f0, l.Columns.Count, x, z, 0.5f * PorchRun, 0.5f * PorchWide, -PorchDeep - PorchFoot, yt);
            }
            for (int s = -1; s <= 1; s += 2)
                Box(l, key, f0, x0 + dir * 0.5f * (run + PorchRun), top - rise * all - 0.16f, z + s * (0.5f * PorchWide + 0.02f), PorchRun, rise * (all - 1), 0.05f, Timber, GX, 0, 0, 1, 0, -dir * PorchRun / rise);
        }

        static void Landing(StructureLayout l, ulong key, in Frame f0, float top, float x, float z)
        {
            Box(l, key, f0, x, top - 0.06f, z, 1.2f, 0.06f, PorchWide, Plank, GX, 0, 1);
            for (int s = -1; s <= 1; s += 2)
                for (int k = -1; k <= 1; k += 2) Box(l, key, f0, x + k * 0.54f, -PorchDeep, z + s * (0.5f * PorchWide - 0.05f), 0.1f, top - 0.06f + PorchDeep, 0.1f, Timber, GV, 0, 1);
            Solid(l, f0, l.Columns.Count, x, z, 0.6f, 0.5f * PorchWide, -PorchDeep, top);
        }

        static void Railing(StructureLayout l, ulong key, in Frame f0, float y, float hx, float z, float gap)
        {
            for (float x = -hx; x <= hx + 0.01f; x += 0.55f)
                if (Math.Abs(x - gap) > 0.6f) Box(l, key, f0, x, y, z, 0.08f, 0.85f, 0.08f, Timber, GV, 0, 1);
            for (int s = -1; s <= 1; s += 2)
            {
                float a = s < 0 ? -hx : gap + 0.6f, b = s < 0 ? gap - 0.6f : hx;
                if (b - a <= 0.1f) continue;
                Box(l, key, f0, 0.5f * (a + b), y + 0.8f, z, b - a, 0.08f, 0.1f, Timber, GX, 0, 1);
                Solid(l, f0, l.Columns.Count, 0.5f * (a + b) + s * 0.05f, z, 0.5f * (b - a) - 0.05f, 0.05f, y, y + 0.88f);
            }
        }

        static void Woodpile(StructureLayout l, ulong key, in Frame back, float x0, ref Rng r)
        {
            int cols = r.Range(5, 8), rows = r.Range(4, 6);
            x0 = Aside(l, back, x0, 0.32f, 0.1f * cols + 0.1f);
            for (int i = 0; i < cols; i++)
                for (int j = 0; j < rows; j++)
                    Box(l, key, back, x0 + 0.2f * (i - 0.5f * (cols - 1)) + r.Range(-0.02f, 0.02f), 0.35f + 0.19f * j, 0.32f + r.Range(-0.03f, 0.03f), 0.18f, 0.18f, 0.5f, Timber, GZ, 0, 0);
            Box(l, key, back, x0, 0.35f + 0.19f * rows + 0.1f, 0.4f, 0.2f * cols + 0.3f, 0.06f, 0.8f, Plank, GX, 0, 1);
            Col(l, back, x0, 0.32f, 0.1f * cols + 0.1f, -0.35f, 0.35f + 0.19f * rows);
        }

        static void Sign(StructureLayout l, ulong key, in Frame w, float x, float z, int sym)
        {
            Box(l, key, w, x, -0.2f, z, 0.14f, 2.85f, 0.14f, Timber, GV, 0, 1);
            Box(l, key, w, x + 0.4f, 2.45f, z, 0.95f, 0.1f, 0.1f, Timber, GX, 0, 1);
            for (int s = -1; s <= 1; s += 2) Box(l, key, w, x + 0.45f + s * 0.28f, 2.0f, z, 0.02f, 0.45f, 0.02f, Iron, GV, 0, 0);
            Box(l, key, w, x + 0.45f, 1.45f, z, 0.72f, 0.55f, 0.06f, Plank, GX, 0, 1);
            for (int s = -1; s <= 1; s += 2) Box(l, key, w, x + 0.45f, 1.6f, z + s * 0.04f, 0.26f, 0.26f, 0.03f, sym, GX, 0, 0);
            Col(l, w, x, z, 0.1f, -0.2f, 2.6f);
        }

        static Shell Home(StructureLayout l, ulong key, in Frame f0, int plan, int roofStyle, int style, int role, int[] kit = null, bool blind = false)
        {
            var rng = Rng.Stream(key, "house");
            var sr = Rng.Stream(key, "house-style");
            int start = l.Pieces.Count;
            bool granary = role == Granary;
            float lift = StyleLift(style, role);
            if (lift > 0 && plan == 3) plan = 0;
            float hx, hz, rr;
            if (plan == 1) { hx = rng.Range(4.5f, role == Workshop ? 5.0f : 5.5f); hz = rng.Range(2.75f, 3.25f); rr = rng.Range(0.75f, 0.9f); }
            else if (plan == 2) { hx = rng.Range(3.75f, 4.5f); hz = rng.Range(3.25f, 3.75f); rr = rng.Range(0.7f, 0.85f); }
            else if (plan == 3) { hx = rng.Range(3.5f, 4.25f); hz = rng.Range(3.0f, 3.25f); rr = rng.Range(0.8f, 0.95f); }
            else { hx = rng.Range(3.5f, 4.25f); hz = rng.Range(3.0f, 3.5f); rr = rng.Range(0.8f, 0.95f); }
            if (role == Townhouse) { hx = rng.Range(4.0f, 5.0f); hz = rng.Range(4.0f, 4.5f); rr = rng.Range(0.65f, 0.75f); }
            rr *= kit != null ? KitPitches[kit[KitPitch]] : StylePitch(style);
            float verge = rng.Range(0.45f, 0.55f), sc = rng.NextFloat() < 0.5f ? -1 : 1;
            if (style == StyleAlpine) verge = 0.95f;
            float dy = plan == 2 ? rng.Range(2.45f, 2.65f) : 0;
            int nf = Math.Max(2, (int)(2 * hx / rng.Range(1.7f, 2.4f))), ns = 2;
            float pf = rng.Range(0.35f, 0.95f), pb = rng.Range(0, 0.6f), ps = rng.Range(0.2f, 0.8f);
            int door = rng.Range(0, nf), bdoor = rng.NextFloat() < 0.3f ? (sc > 0 ? 0 : nf - 1) : -1;
            if (kit != null)
            {
                bool many = kit[KitWindows] == 1;
                pf = many ? Math.Max(pf, 0.8f) : Math.Min(pf, 0.45f);
                pb = many ? Math.Max(pb, 0.45f) : Math.Min(pb, 0.15f);
                ps = many ? Math.Max(ps, 0.65f) : Math.Min(ps, 0.3f);
                if (kit[KitDoor] == 0) door = nf / 2;
                bdoor = kit[KitDoor] == 2 ? (sc > 0 ? 0 : nf - 1) : -1;
            }
            if (lift > 0 || blind) bdoor = -1;
            if (blind) pb = 0;
            if (plan == 2 && Math.Abs(-sc * (2 * hx * (door + 0.5f) / nf - hx) - (hx - WallInner - StairWide)) < BodyRoom(f0) + RailSolid) door = (nf & 1) == 1 ? nf / 2 : nf - 1 - door;
            float dx = -hx + 2 * hx * (door + 0.5f) / nf;
            if (bdoor >= 0) hz = Math.Max(hz, DoorLaneM + HearthBetween(f0, sc * (hx - HearthInM) - dx, hx / nf - HearthInM));
            float hr = plan == 2 && style != StyleAdobe ? hz + 0.15f : hz;
            float mu = f0.Metres, head = DoorHead(mu), y0 = EaveEdge(Plate + dy, (style == StyleTropical ? 1.5f : 0.7f) * rr, mu) - dy, y1 = Plate + hr * rr, ytop = y1 + dy + (plan == 2 ? 0.6f : 0.8f);
            l.DoorX = f0.X + f0.U * dx;
            l.DoorZ = f0.U * hz;
            var f = lift > 0 ? f0.Child(0, lift, 0) : f0;
            bool adobe = style == StyleAdobe && lift == 0;
            Room(l, f, hx - WallInner, hz - WallInner, Fy, Plate, 0);

            var front = f.Child(0, 0, hz, 1, 0);
            var back = f.Child(0, 0, -hz, -1, 0);
            var east = f.Child(hx, 0, 0, 0, -1);
            var west = f.Child(-hx, 0, 0, 0, 1);
            var kf = new int[nf];
            var kb = new int[nf];
            var ke = new int[ns];
            var kw = new int[ns];
            for (int i = 0; i < nf; i++)
            {
                kf[i] = i == door ? 1 : rng.NextFloat() < pf ? 2 : 0;
                kb[i] = i == bdoor ? 1 : rng.NextFloat() < pb ? 2 : 0;
            }
            for (int i = 0; i < ns; i++)
            {
                ke[i] = sc < 0 && rng.NextFloat() < ps ? 2 : 0;
                kw[i] = sc > 0 && rng.NextFloat() < ps ? 2 : 0;
            }
            if (plan == 3)
            {
                var ka = sc > 0 ? kw : ke;
                ka[0] = 0;
                ka[1] = 0;
                ka[sc > 0 ? 1 : 0] = 1;
            }
            if (granary)
            {
                for (int i = 0; i < nf; i++) { if (kf[i] == 2) kf[i] = 0; if (kb[i] == 2) kb[i] = 0; }
                for (int i = 0; i < ns; i++) { ke[i] = 0; kw[i] = 0; }
            }

            int pm = -1;
            bool ph = false;
            if (kit != null) { if (kit[KitRoof] != 2 && kit[KitRoofing] != 0) { pm = RoofingMat[kit[KitRoofing]]; ph = kit[KitRoof] == 1; } }
            else if (style != StyleAdobe && !(style == StyleTemperate && roofStyle == 0)) { pm = StyleRoofMat(style, key); ph = style == StyleTropical; }
            float pt = Plate + 0.02f - dy - (pm < 0 ? 0 : RoofDepth(pm));
            float tx = pm >= 0 && ph ? hx + 0.15f - Under(hx + 0.15f, pt, hx, rr) : 0, cx = pm >= 0 ? hz + 0.14f - Under(hz + 0.14f, pt, hr, rr) : 0;
            float tz = pm >= 0 ? hz + 0.15f - Under(hz + 0.15f, pt, hr, rr) : 0, cz = pm >= 0 && ph ? hx + 0.14f - Under(hx + 0.14f, pt, hx, rr) : 0;
            float wt = Plate + dy;
            bool posts = kit == null || kit[KitPillars] == 0;
            float end = posts ? 0.12f : -0.08f;
            if (adobe)
            {
                var ar = Rng.Stream(key, "adobe-house");
                AdobeWall(l, key, ref rng, ref ar, front, 2 * hx, kf, wt, head, plan == 3 && sc > 0, true);
                AdobeWall(l, key, ref rng, ref ar, back, 2 * hx, kb, wt, head);
                AdobeWall(l, key, ref rng, ref ar, east, 2 * hz, ke, wt, head, front: ArchFrontRoom);
                AdobeWall(l, key, ref rng, ref ar, west, 2 * hz, kw, wt, head, front: ArchFrontRoom);
                AdobeTrim(l, key, f, front, back, east, west, hx, hz, dx, plan, sc, kb, bdoor, wt);
            }
            else
            {
                InnWall(l, key, ref rng, front, 2 * hx, kf, tx, cx, head, plan == 3 && sc > 0, end);
                InnWall(l, key, ref rng, back, 2 * hx, kb, tx, cx, head, end: end);
                InnWall(l, key, ref rng, east, 2 * hz, ke, tz, cz, head);
                InnWall(l, key, ref rng, west, 2 * hz, kw, tz, cz, head);
            }
            float veranda = style == StyleStilt ? 1.3f : 0;
            if (lift > 0) Platform(l, key, f0, hx, hz, lift, veranda, granary);
            else if (adobe) Box(l, key, f, 0, -0.35f, 0, 2 * hx + 0.35f, 0.7f, 2 * hz + 0.35f, Stone, GX, 1, 2);
            else
            {
                Plinth(l, key, ref rng, front, 2 * hx);
                Plinth(l, key, ref rng, back, 2 * hx);
                Plinth(l, key, ref rng, east, 2 * hz);
                Plinth(l, key, ref rng, west, 2 * hz);
                Box(l, key, f, 0, -0.35f, 0, 2 * hx + 0.35f, 0.7f, 2 * hz + 0.35f, Stone, GX, 1, 2);
            }
            Box(l, key, f, 0, 0.35f, 0, 2 * hx + 0.2f, Plate + dy - 0.35f, 2 * hr + 0.2f, Plaster, GX, 2, 2);
            for (int i = 0; i < (posts ? 4 : 0); i++)
            {
                float px = (i & 1) == 0 ? -hx : hx, pz = (i & 2) == 0 ? -hz : hz;
                float qx = Math.Min(tx, 0.25f), qz = Math.Min(tz, 0.25f);
                Box(l, key, f, px - Math.Sign(px) * 0.5f * qx, 0.35f, pz - Math.Sign(pz) * 0.5f * qz, 0.3f - qx, Plate - 0.35f, 0.3f - qz, Timber, GV, 0, 1);
            }
            Floor(l, key, f, hx, hz, Fy, Plank);

            var fr = f.Child(0, dy, 0);
            float foot = hz - WallInner - StairFoot;
            if (plan == 2 && adobe) Storey(l, key, f, hx, hz, hz, dy, -sc, foot, dx);
            else if (plan == 2) Upper(l, key, ref rng, f, hx, hz, dy, -sc, foot, dx, pm >= 0 && ph ? hx + 0.2f - Under(hx + 0.2f, pt + dy, hx, rr) : 0, pm >= 0 ? hz + 0.3f - Under(hz + 0.3f, pt + dy, hr, rr) : 0, 0, granary ? 0 : sc > 0 ? RowOpenWest : RowOpenEast);
            bool chimney = !granary && (style == StyleTemperate || style == StyleAlpine);
            if (adobe) FlatRoof(l, key, fr, hx, hr, sc, Plate, true);
            else if (kit != null)
            {
                int rf = kit[KitRoofing];
                bool hip = kit[KitRoof] == 1;
                if (kit[KitRoof] == 2) FlatRoof(l, key, fr, hx, hr, sc);
                else if (rf == 0) Roof(l, key, ref rng, fr, hx, hr, rr, y0, y1, verge, nf);
                else Pitched(l, key, fr, hx, hr, rr, y0, y1, verge, nf, RoofingMat[rf], hip);
                if (kit[KitRoof] == 0) Gables(l, key, fr, hx, hr, rr, sc);
                if (style == StyleAlpine) RoofStones(l, key, fr, hx, hr, rr);
            }
            else if (style == StyleTemperate && roofStyle == 0)
            {
                Roof(l, key, ref rng, fr, hx, hr, rr, y0, y1, verge, nf);
                Gables(l, key, fr, hx, hr, rr, sc);
            }
            else StyleRoof(l, key, fr, style, hx, hr, rr, y0, y1, verge, nf, sc, true);
            var flue = Flue(l, f, sc, hx);
            if (chimney) Chimney(l, key, ref rng, flue, sc * (hx + 0.45f), y1 + dy, ytop);
            int fixtures = l.Pieces.Count;
            if (!granary)
            {
                Hearth(l, key, ref rng, flue, sc, hx);
                var r = f.Child(0, 0, 0, 1, 0, 0, 0);
                float far = hx - 0.5f, near = hz - 0.5f;
                if (plan == 2)
                {
                    Seating(l, ref rng, r, sc * (hx - (bdoor >= 0 ? hx / nf + 1.35f : 1.4f)), -hz + 1.1f);
                    PlaceCrate(l, ref rng, r, (sc * far, near), (-sc * far, -near), (sc * far, 1.15f));
                    Bedroom(l, key, ref rng, f, hx, hz, sc);
                }
                else
                {
                    Seating(l, ref rng, r, -sc * (hx - 1.4f), -hz + 1.1f);
                    float side = plan == 3 ? sc : -sc;
                    PlaceCrate(l, ref rng, r, (side * far, near), (-side * far, near), (sc * far, -near));
                }
            }
            else
            {
                var r = f.Child(0, 0, 0, 1, 0, 0, 0);
                for (int i = 0; i < 4; i++)
                {
                    var cf = r.Child(-hx + 0.6f + i * 0.75f, Fy, -hz + 0.55f);
                    Crate(l, sr.NextU64(), cf);
                    Slot(l, cf, SlotCrate);
                }
            }
            l.Inside.Add((fixtures, l.Pieces.Count, InsideFurnish));
            if (lift > 0)
            {
                float dir = dx > 0 ? -1 : 1, top = lift + 0.35f;
                if (veranda > 0) Railing(l, key, f0, top, hx + 0.2f, hz + veranda + 0.2f, dx);
                float porch = hz + veranda + 0.25f + 0.5f * PorchWide;
                Landing(l, key, f0, top, dx, porch);
                if (veranda == 0) l.Deck[3] = f0.Z + f0.U * (porch + 0.5f * PorchWide);
                Stair(l, key, f0, top, dx + dir * 0.6f, porch, dir);
            }
            else
            {
                Steps(l, key, adobe ? front.Child(0, 0, 0.1f) : front, dx);
                var lamp = Rng.Stream(key, "door-lantern");
                bool lit = lamp.NextFloat() < LanternShare;
                if (kit != null) lit = kit[KitTrim] == 0;
                if (lit) Bracket(l, lamp.NextU64(), front.Child(dx + (lamp.NextFloat() < 0.5f ? -1.05f : 1.05f), 2.55f, adobe ? 0.2f : 0.14f), lamp.Range(0.36f, 0.46f));
                if (bdoor >= 0) Steps(l, key, adobe ? back.Child(0, 0, 0.1f) : back, -hx + 2 * hx * (bdoor + 0.5f) / nf);
            }
            if (plan == 3) Annex(l, key, ref rng, f, hx, hz, sc, sc > 0 ? kw : ke);
            if (style == StyleAlpine && lift == 0) Woodpile(l, key, back, -sc * 0.4f * hx, ref sr);

            WallCols(l, front, 2 * hx, kf, wt);
            WallCols(l, back, 2 * hx, kb, wt);
            WallCols(l, east, 2 * hz, ke, wt);
            WallCols(l, west, 2 * hz, kw, wt);
            if (lift == 0)
                for (float x = -hx + 0.4f; x < hx; x += 0.8f)
                    for (float z = -hz + 0.4f; z < hz; z += 0.8f)
                        Col(l, f, x, z, 0.5f, -0.35f, Fy);
            if (chimney) Col(l, flue, sc * (hx + 0.45f), 0, 0.55f, -0.35f, ytop);
            Restyle(l, start, style);
            return new Shell { Hx = hx, Hz = hz, Sc = sc, Dx = dx, Lift = lift, Plan = plan };
        }

        static void WorkShed(StructureLayout l, ulong key, in Frame f, int style, Shell s)
        {
            var r = Rng.Stream(key, "work-shed");
            float d = r.Range(1.6f, 1.9f), ha = s.Hz - 0.1f, e1 = Plate - 0.15f, e2 = r.Range(2.2f, 2.4f), sl = (e1 - e2) / d;
            var a = f.Child(-s.Sc * s.Hx, 0, 0, 0, s.Sc);
            Box(l, key, a, 0, -0.35f, 0.5f * d, 2 * ha + 0.2f, 0.6f, d + 0.2f, Stone, GX, 0, 2);
            for (int sx = -1; sx <= 1; sx += 2)
            {
                Box(l, key, a, sx * ha, 0.25f, d, 0.22f, e2 - 0.25f, 0.22f, Timber, GV, 0, 1);
                Box(l, key, a, sx * ha, e2 - 0.2f, 0.5f * d, 0.18f, 0.18f, d + 0.1f, Timber, GZ, 0, 0);
                Col(l, a, sx * ha, d, 0.15f, -0.35f, e2);
            }
            Box(l, key, a, 0, e2 - 0.2f, d, 2 * ha + 0.2f, 0.2f, 0.2f, Timber, GX, 0, 1);
            var tr = Rng.Stream(key, "work-roof");
            float lift = s.Lift;
            Panel(l, key, ref tr, a, ha + 0.15f, e2 - 0.25f * sl, e1 + 0.1f, (e1 - Plate) / sl, sl, style == StyleStilt || style == StyleTropical ? Thatch : Plank, 0);
            if (lift > 0) Box(l, key, a, 0, e1 + 0.05f, 0.1f, 2 * ha + 0.3f, 0.12f, 0.3f, Timber, GX, 0, 0);
            var ar = a.Child(0, 0.25f, 0, 1, 0, 0, 0);
            Table(l, r.NextU64(), ar.Child(0, 0, 0.55f * d));
            Bench(l, r.NextU64(), ar.Child(r.Range(-0.3f, 0.3f), 0, 0.55f * d + 0.75f));
            Barrel(l, r.NextU64(), ar.Child(-ha + 0.45f, 0, 0.35f));
            Crate(l, r.NextU64(), ar.Child(ha - 0.45f, 0, 0.4f));
            for (int i = 0; i < 4; i++)
                Box(l, key, a, ha - 0.25f - 0.12f * i, 0.25f, 0.15f, 0.1f, r.Range(1.6f, 2.0f), 0.24f, Plank, GV, 0, 0, 1, 0, 0, 0.12f);
            Sign(l, key, a.Child(0, 0, d, 1, 0), -ha + 0.2f, 0.35f, Timber);
            for (float x = -ha + 0.4f; x < ha; x += 0.8f)
                for (float z = 0.4f; z < d; z += 0.8f)
                    Col(l, a, x, z, 0.5f, -0.35f, 0.25f);
        }

        static void SmithyShed(StructureLayout l, ulong key, in Frame f, int style)
        {
            var r = Rng.Stream(key, "smithy");
            float hx = r.Range(2.6f, 3.0f), hz = r.Range(1.9f, 2.2f), rr = r.Range(0.85f, 1.05f) * StylePitch(style), sc = r.NextFloat() < 0.5f ? -1 : 1;
            float y0 = EaveEdge(Plate, (style == StyleTropical ? 1.5f : 0.7f) * rr, f.Metres), y1 = Plate + hz * rr, ytop = y1 + 0.7f;
            int wm = style == StyleTemperate ? Stone : StyleWall(style);
            l.DoorX = f.X;
            l.DoorZ = f.U * hz;
            Box(l, key, f, 0, -0.35f, 0, 2 * hx + 0.4f, 0.6f, 2 * hz + 0.4f, Stone, GX, 0, 2);
            for (int i = 0; i < 6; i++)
            {
                float px = (i % 3 - 1) * hx, pz = i < 3 ? -hz : hz;
                if (i == 4) continue;
                Box(l, key, f, px, 0.25f, pz, 0.3f, Plate - 0.25f, 0.3f, Timber, GV, 0, 1);
                Col(l, f, px, pz, 0.2f, -0.35f, Plate);
            }
            float wh = r.Range(1.2f, 1.6f);
            Box(l, key, f, 0, 0.25f, -hz, 2 * hx, wh, 0.24f, wm, GX, 0, 2);
            Box(l, key, f, -sc * hx, 0.25f, 0, 0.24f, wh, 2 * hz, wm, GZ, 0, 2);
            Box(l, key, f, sc * hx, 0.25f, -0.3f * hz, 0.24f, Plate - 0.25f, 1.4f * hz, wm, GZ, 0, 2);
            for (float x = -hx; x <= hx + 0.01f; x += 0.4f) Col(l, f, x, -hz, 0.2f, -0.35f, 0.25f + wh);
            for (float z = -hz; z <= hz + 0.01f; z += 0.4f) Col(l, f, -sc * hx, z, 0.2f, -0.35f, 0.25f + wh);
            for (float z = -hz; z <= 0.4f * hz; z += 0.4f) Col(l, f, sc * hx, z, 0.2f, -0.35f, Plate);
            Box(l, key, f, 0, Plate - 0.2f, 0, 2 * hx + 0.3f, 0.2f, 0.2f, Timber, GX, 0, 1);
            StyleRoof(l, key, f, style, hx, hz, rr, y0, y1, 0.5f, 3, sc, true);

            float fx = sc * (hx - 0.75f), fz = -0.35f * hz;
            Box(l, key, f, fx, 0.25f, fz, 1.2f, 0.75f, 1.4f, Stone, GX, 0, 1);
            Box(l, key, f, fx, 1.0f, fz, 0.86f, 0.05f, 1.06f, Ember, GX, 0, 1);
            foreach (int e in new[] { -1, 1 })
            {
                Box(l, key, f, fx + e * 0.51f, 1.0f, fz, 0.18f, 0.12f, 1.4f, Stone, GZ, 0, 0);
                Box(l, key, f, fx, 1.0f, fz + e * 0.61f, 0.96f, 0.11f, 0.17f, Stone, GX, 0, 0);
            }
            var coals = Rng.Stream(key, "forge-coals");
            for (int i = 0; i < 24; i++)
            {
                int k = coals.Range(0, 16);
                float px = (i % 4 - 1.5f) * 0.2f + coals.Range(-0.03f, 0.03f), pz = (i / 4 - 2.5f) * 0.17f + coals.Range(-0.03f, 0.03f);
                bool dark = i % 5 == 2;
                float heap = 0.12f * Math.Max(0, 1 - 4 * (px * px + pz * pz)), high = heap + (dark ? coals.Range(0.07f, 0.1f) : coals.Range(0.1f, 0.15f));
                Box(l, coals.NextU64(), f, fx + px, 1.02f, fz + pz, coals.Range(0.12f, 0.18f), high, coals.Range(0.12f, 0.17f), dark ? Charred : Ember, GV, 0, 0, Cos16(k), Sin16(k), coals.Range(-0.25f, 0.25f), 0, 0.4f);
            }
            var fire = f.Child(fx, 1.42f, fz);
            l.Lights.Add(new StructureLight { X = fire.X, Y = fire.Y, Z = fire.Z, Shape = ObjectPart.FirePit });
            Box(l, key, f, fx, 1.85f, fz, 1.2f, 0.7f, 1.3f, Stone, GX, 0, 1, 1, 0, 0, 0, 0.3f);
            Box(l, key, f, fx, 2.55f, fz, 0.6f, Plate - 2.55f + 0.4f, 0.6f, Stone, GX, 0, 1);
            Col(l, f, fx, fz, 0.7f, -0.35f, 1.0f);
            Chimney(l, key, ref r, f, sc * (hx + 0.45f), y1, ytop);
            Col(l, f, sc * (hx + 0.45f), 0, 0.55f, -0.35f, ytop);
            Box(l, key, f, fx - sc * 0.85f, 0.45f, fz - 0.3f, 0.5f, 0.3f, 0.7f, Plank, GZ, 0, 0);
            Box(l, key, f, fx - sc * 0.85f, 0.75f, fz - 0.3f, 0.45f, 0.08f, 0.6f, Cloth, GZ, 0, 0);

            float ax = sc * (hx - 2.2f), az = 0.45f * hz;
            Box(l, key, f, ax, 0.25f, az, 0.48f, 0.5f, 0.48f, Timber, GV, 0, 1);
            Box(l, key, f, ax, 0.75f, az, 0.62f, 0.2f, 0.26f, Iron, GX, 0, 1);
            Box(l, key, f, ax + 0.4f, 0.82f, az, 0.22f, 0.1f, 0.12f, Iron, GX, 0, 0, 1, 0, 0, 0, 0.5f);
            Box(l, key, f, ax - 0.05f, 0.95f, az + 0.05f, 0.08f, 0.04f, 0.3f, Iron, GZ, 0, 0);
            Col(l, f, ax, az, 0.35f, -0.35f, 0.95f);
            var ir = f.Child(0, 0.25f, 0, 1, 0, 0, 0);
            Barrel(l, r.NextU64(), ir.Child(ax - sc * 0.8f, 0, az - 0.2f));
            Crate(l, r.NextU64(), ir.Child(-sc * (hx - 0.55f), 0, -hz + 0.6f));
            Crate(l, r.NextU64(), ir.Child(-sc * (hx - 0.55f), 0, -hz + 1.35f));
            float rz = -hz + 0.2f, rx = -sc * 0.6f;
            Box(l, key, f, rx, 1.9f, rz, 1.6f, 0.1f, 0.12f, Timber, GX, 0, 0);
            for (int i = 0; i < 5; i++)
                Box(l, key, f, rx - 0.6f + 0.3f * i, 1.4f + r.Range(-0.1f, 0.1f), rz + 0.08f, 0.06f, r.Range(0.4f, 0.55f), 0.04f, Iron, GV, 0, 0);
            Sign(l, key, f.Child(0, 0, hz, 1, 0), -sc * (hx - 0.3f), 0.55f, Iron);
            for (float x = -hx + 0.4f; x < hx; x += 0.8f)
                for (float z = -hz + 0.4f; z < hz; z += 0.8f)
                    Col(l, f, x, z, 0.5f, -0.35f, 0.25f);
        }

        static void ShrineCourt(StructureLayout l, ulong key, in Frame f, int style)
        {
            var r = Rng.Stream(key, "shrine-court");
            float h = r.Range(2.0f, 2.3f), top = 0.4f;
            int bm = style == StyleAdobe ? Adobe : style == StyleStilt || style == StyleTropical ? Plank : Stone;
            l.DoorX = f.X;
            l.DoorZ = f.U * h;
            Box(l, key, f, 0, -0.35f, 0, 2 * h + 0.4f, top + 0.35f, 2 * h + 0.4f, bm, GX, 0, 2);
            Box(l, key, f, 0, top - 0.06f, 0, 2 * h + 0.6f, 0.08f, 2 * h + 0.6f, bm == Plank ? Timber : Stone, GX, 0, 1);
            var fw = f.Child(0, 0, h + 0.2f, 1, 0);
            Box(l, key, fw, 0, -0.35f, 0.25f, 1.6f, 0.55f, 0.5f, Stone, GX, 0, 1);
            Col(l, fw, 0, 0.25f, 0.6f, -0.35f, 0.2f);
            RoadShrine(l, r.NextU64(), f.Child(0, top, -0.6f, 1, 0, 0, Tiers - 1, r.Range(1.1f, 1.3f)));
            var ir = f.Child(0, top, 0, 1, 0, 0, 0);
            for (int s = -1; s <= 1; s += 2) Bench(l, r.NextU64(), ir.Child(s * (h - 0.6f), 0, 0.5f, 0, s));
            for (int i = 0; i < 3; i++) Box(l, key, f, -0.5f + 0.5f * i, top, 1.0f, 0.22f, 0.12f, 0.22f, Stone, GX, 0, 0, 1, 0, 0, 0, -0.3f);
            float ph = h - 0.25f;
            for (int i = 0; i < 4; i++)
            {
                float px = (i & 1) == 0 ? -ph : ph, pz = (i & 2) == 0 ? -ph : ph;
                Box(l, key, f, px, top, pz, 0.28f, Plate - top, 0.28f, style == StyleAdobe ? Adobe : Timber, GV, 0, 1);
                Col(l, f, px, pz, 0.2f, -0.35f, Plate);
            }
            for (int s = -1; s <= 1; s += 2)
            {
                Box(l, key, f, 0, Plate - 0.22f, s * ph, 2 * ph + 0.3f, 0.22f, 0.22f, Timber, GX, 0, 1);
                Box(l, key, f, s * ph, Plate - 0.22f, 0, 0.22f, 0.22f, 2 * ph + 0.3f, Timber, GZ, 0, 1);
            }
            float rr = r.Range(0.75f, 0.95f);
            if (style == StyleAdobe) FlatRoof(l, key, f, ph, ph, 1);
            else Pitched(l, key, f, ph, ph, rr, Plate - 0.6f * rr, Plate + ph * rr, 0.5f, 2, style == StyleTemperate || style == StyleAlpine ? Plank : Thatch, true);
            if (style == StyleTropical || style == StyleStilt)
                for (int i = 0; i < 4; i++)
                {
                    float px = (i & 1) == 0 ? -ph : ph, pz = (i & 2) == 0 ? -ph : ph;
                    Box(l, key, f, px * 1.05f, Plate - 1.0f, pz * 1.05f, 0.04f, 0.9f, 0.12f, Cloth, GV, 0, 0);
                }
            for (float x = -h + 0.4f; x < h; x += 0.8f)
                for (float z = -h + 0.4f; z < h; z += 0.8f)
                    Col(l, f, x, z, 0.5f, -0.35f, top);
        }

        static void MarketSquare(StructureLayout l, ulong key, in Frame f, int style)
        {
            var r = Rng.Stream(key, "market-square");
            float hx = r.Range(3.1f, 3.4f), hz = r.Range(2.2f, 2.5f), top = 0.1f;
            l.DoorX = f.X;
            l.DoorZ = f.U * hz;
            Box(l, key, f, 0, -0.35f, 0, 2 * hx + 0.3f, top + 0.35f, 2 * hz + 0.3f, style == StyleAdobe ? Adobe : Stone, GX, 0, 2);
            var st = f.Child(0, top, 0);
            float sx = r.Range(1.6f, 1.75f);
            for (int s = -1; s <= 1; s += 2) Stall(l, r.NextU64(), st.Child(s * sx, 0, 0.35f));
            var ir = f.Child(0, top, 0, 1, 0, 0, 0);
            for (int i = 0; i < 3; i++) Crate(l, r.NextU64(), ir.Child(r.Range(-2.6f, 2.6f), 0, -hz + 0.5f + r.Range(0, 0.3f)));
            for (int s = -1; s <= 1; s += 2) Barrel(l, r.NextU64(), ir.Child(s * (hx - 0.4f), 0, hz - 0.5f));
            float ch = r.Range(2.8f, 3.1f), cz = -0.9f, cd = hz + 0.5f;
            int cm = style == StyleStilt || style == StyleTropical ? Thatch : style == StyleAlpine ? Plank : Cloth;
            for (int i = 0; i < 4; i++)
            {
                float px = (i & 1) == 0 ? -hx + 0.2f : hx - 0.2f, pz = (i & 2) == 0 ? cz - 0.5f * cd : cz + 0.5f * cd;
                Box(l, key, f, px, top, pz, 0.22f, ch - top, 0.22f, Timber, GV, 0, 1);
                Col(l, f, px, pz, 0.18f, -0.35f, ch);
            }
            for (int s = -1; s <= 1; s += 2) Box(l, key, f, 0, ch - 0.18f, cz + s * 0.5f * cd, 2 * hx, 0.18f, 0.18f, Timber, GX, 0, 1);
            if (style == StyleAdobe)
            {
                for (float x = -hx + 0.3f; x < hx; x += 0.5f) Box(l, key, f, x, ch, cz, 0.12f, 0.12f, cd + 0.4f, Timber, GZ, 0, 1);
                for (float z = cz - 0.5f * cd; z < cz + 0.5f * cd; z += 0.22f) Box(l, key, f, 0, ch + 0.12f, z + r.Range(-0.03f, 0.03f), 2 * hx - 0.2f, 0.05f, 0.08f, Timber, GX, 0, 0);
            }
            else
            {
                for (int k = 0; k < 2; k++)
                    Box(l, key, f, 0, ch + 0.05f + 0.25f * k, cz - 0.25f * cd + 0.5f * cd * k, 2 * hx + 0.5f, cm == Thatch ? 0.25f : 0.07f, 0.55f * cd, cm, GX, 0, 2);
                if (cm == Cloth)
                    for (float x = -hx; x < hx; x += 0.5f) Box(l, key, f, x + 0.25f, ch - 0.2f, cz + 0.5f * cd + 0.28f, 0.48f, 0.22f, 0.03f, Cloth, GX, 0, 0);
            }
            for (float x = -hx + 0.4f; x < hx; x += 0.8f)
                for (float z = -hz + 0.4f; z < hz; z += 0.8f)
                    Col(l, f, x, z, 0.5f, -0.35f, top);
        }
    }
}
