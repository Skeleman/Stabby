using System;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const float SiteInnZ = -0.12f, SiteInnScale = 0.63f;
        public const float InnU = 1 / 12f, HouseU = 1 / 8f, Fy = 0.55f;
        const float YardU = 1 / 19f, Plate = 3.3f, Eaves = Plate - 0.8f;

        static readonly float[] InnSeat = { 0, 0, 0.4f, 0.25f, -0.4f, 0.25f, 0.4f, -0.25f, -0.4f, -0.25f };
        static readonly float[] WatchSeat = { 0, 0, 0.3f, 0, -0.3f, 0, 0, 0.3f, 0, -0.3f, 0.21f, 0.21f, -0.21f, 0.21f, 0.21f, -0.21f, -0.21f, -0.21f };
        static readonly float[] YardSeat = { 0, 0, 0.35f, 0.35f, -0.35f, 0.35f, 0.35f, -0.35f, -0.35f, -0.35f };
        static readonly float[] WaysideSeats = { 0, 0, 0.24f, -0.09f, -0.24f, -0.09f, 0, -0.16f, 0.1f, -0.16f, -0.1f, -0.16f, 0, 0.15f, 0, 0.3f };
        static readonly float[] HouseSeat = { 0, 0, 0.4f, 0.3f, -0.4f, 0.3f, 0.4f, -0.3f, -0.4f, -0.3f };
        static readonly float[] KitSeats = { 0, 0, 0.3f, 0.2f, -0.3f, 0.2f, 0.3f, -0.2f, -0.3f, -0.2f };


        static void Built(int shape, ulong key, StructureLayout l)
        {
            switch (shape)
            {
                case ObjectPart.Inn: Inn(l, key, Frame.Root(InnU)); l.Seat = InnSeat; break;
                case ObjectPart.House: House(l, key, Frame.Root(HouseU)); l.Seat = HouseSeat; break;
                case ObjectPart.TownBuilding: TownBuilding(l, key, Frame.Root(HouseU)); l.Seat = HouseSeat; break;
                case ObjectPart.TownLandmark: TownLandmark(l, key, Frame.Root(1 / 12f)); l.Seat = HouseSeat; break;
                case ObjectPart.Bones: Bones(l, key, Frame.Root(BonesU)); l.Seat = BonesSeat; break;
                case ObjectPart.InnYard: Yard(l, key, Frame.Root(YardU)); l.Seat = YardSeat; break;
                case ObjectPart.Table: Table(l, key, Frame.Root(1 / 1.6f)); break;
                case ObjectPart.Bench: Bench(l, key, Frame.Root(1 / 1.4f)); break;
                case ObjectPart.Barrel: Barrel(l, key, Frame.Root(1 / 0.85f)); break;
                case ObjectPart.Crate: Crate(l, key, Frame.Root(1 / 0.7f)); break;
                case ObjectPart.Stall: Stall(l, key, Frame.Root(1 / 3f)); break;
                case ObjectPart.Well: Well(l, key, Frame.Root(1 / 2.6f)); break;
                case ObjectPart.StoneRing: StoneRing(l, key); l.Seat = RingSeat; break;
                case ObjectPart.Tent: Tent(l, key, Frame.Root(1 / 4.4f)); break;
                case ObjectPart.FirePit: FirePit(l, key, Frame.Root(1 / 1.8f)); break;
                case ObjectPart.LogSeat: LogSeat(l, key, Frame.Root(1 / 1.6f)); break;
                case ObjectPart.Campsite: Campsite(l, key, Frame.Root(CampU)); l.Seat = YardSeat; break;
                case ObjectPart.HermitHut: HermitHut(l, key, Frame.Root(HutU), out _, out _); break;
                case ObjectPart.Hermitage: Hermitage(l, key, Frame.Root(HermitU)); l.Seat = YardSeat; break;
                case ObjectPart.RoadShrine: RoadShrine(l, key, Frame.Root(ShrineU)); break;
                case ObjectPart.Wayside: Wayside(l, key, Frame.Root(WaysideU)); l.Seat = WaysideSeats; break;
                case ObjectPart.Ruin: Ruin(l, key, Frame.Root(RuinU)); l.Seat = YardSeat; break;
                case ObjectPart.HotSpring: HotSpring(l, key, Frame.Root(SpringU)); l.Seat = SpringSeats; break;
                case ObjectPart.Mushroom: Mushroom(l, key, Frame.Root(MushroomU), key); break;
                case ObjectPart.FairyRing: FairyRing(l, key, Frame.Root(FairyU)); l.Seat = YardSeat; break;
                case ObjectPart.Geyser: Geyser(l, key, Frame.Root(SpringU)); l.Seat = VentSeats; break;
                case ObjectPart.MudPot: MudPot(l, key, Frame.Root(SpringU)); l.Seat = VentSeats; break;
                case ObjectPart.WolfDen: WolfDen(l, key, Frame.Root(WolfU)); l.Seat = YardSeat; break;
                case ObjectPart.Overlook: Overlook(l, key, Frame.Root(OverlookU)); l.Seat = YardSeat; break;
                case ObjectPart.InnRoadside: Roadside(l, key, Frame.Root(RoadsideU)); l.Seat = RoadsideSeats; break;
                case ObjectPart.SaltTower: SaltTower(l, key, Frame.Root(SaltU)); l.Seat = YardSeat; break;
                case ObjectPart.Monument: Monument(l, key, Frame.Root(MonumentU)); l.Seat = YardSeat; break;
                case ObjectPart.Watchtower: Watchtower(l, key, Frame.Root(WatchtowerU)); l.Seat = WatchSeat; break;
                case ObjectPart.SunkenTemple: SunkenTemple(l, key, Frame.Root(TempleU)); l.Seat = TempleSeats; break;
                case ObjectPart.FumaroleField: Fumarole(l, key, Frame.Root(FumaroleU)); l.Seat = VentSeats; break;
                case ObjectPart.GreatMushroom: GreatMushroom(l, key, Frame.Root(GreatMushroomU)); l.Seat = GreatMushroomSeats; break;
                case ObjectPart.Lodestone: Lodestone(l, key, Frame.Root(LodestoneU)); l.Seat = LodestoneSeats; break;
                case ObjectPart.PetrifiedForest: PetrifiedForest(l, key, Frame.Root(PetrifiedU)); l.Seat = PetrifiedSeats; break;
                case ObjectPart.BurntCamp: BurntCamp(l, key, Frame.Root(CampU)); l.Seat = YardSeat; break;
                case ObjectPart.CraftYard: CraftYard(l, key, Frame.Root(1 / 7f)); l.Seat = YardSeat; break;
                case ObjectPart.Shipwreck: Shipwreck(l, key, Frame.Root(ShipwreckU)); l.Seat = YardSeat; break;
                case ObjectPart.Bridge: Bridge(l, key, Frame.Root(BridgeU)); break;
                case ObjectPart.WaterMill: WaterMill(l, key, Frame.Root(WaterMillU)); break;
                case ObjectPart.Windmill: Windmill(l, key, Frame.Root(WindmillU)); break;
                case ObjectPart.AnimalGin: AnimalGin(l, key, Frame.Root(AnimalGinU)); break;
                case ObjectPart.TollHouse: TollHouse(l, key, Frame.Root(TollU)); l.Seat = TollSeat; break;
                case ObjectPart.BarrierPole: BarrierPole(l, key, Frame.Root(BarrierU)); l.Seat = BarrierSeat; break;
                case ObjectPart.Quay: Quay(l, key, Frame.Root(QuayU)); break;
                case ObjectPart.FallenTree: FallenTree(l, key, Frame.Root(TreeU)); l.Seat = TreeSeats; break;
                case ObjectPart.AncientTree: AncientTree(l, key, Frame.Root(AncientU)); l.Seat = AncientSeats; break;
                case ObjectPart.WallTorch: WallTorch(l, key, Frame.Root(1 / 0.7f)); break;
                case ObjectPart.HangingLantern: HangingLantern(l, key, Frame.Root(1 / HangingLanternM).Child(0, 0.5f, 0)); break;
                case ObjectPart.PostLantern: PostLantern(l, key, Frame.Root(1 / PostLanternM)); break;
                case ObjectPart.HandTorch: HandTorch(l, key, Frame.Root(1 / HandTorchM)); break;
            }
        }

        static void Inn(StructureLayout l, ulong key, in Frame f)
        {
            int style = InnStyle(key), start = l.Pieces.Count;
            var rng = Rng.Stream(key, "inn");
            float hx = rng.Range(4.5f, 5.0f), hz = rng.Range(2.9f, 3.2f), rr = rng.Range(1.0f, 1.2f), e = 0.7f, verge = rng.Range(0.55f, 0.6f);
            float sc = rng.NextFloat() < 0.5f ? -1 : 1;
            rr *= StylePitch(style);
            if (style == StyleAlpine) verge = 0.95f;
            if (style == StyleTropical) e = 1.5f;
            float y0 = Plate - e * rr, y1 = Plate + hz * rr, ytop = y1 + 0.9f;
            int nf = Math.Max(3, (int)Math.Round(2 * hx / 2.2f)), ns = Math.Max(2, (int)Math.Round(2 * hz / 2.2f));
            int door = rng.Range(1, nf - 1);
            float dx = -hx + 2 * hx * (door + 0.5f) / nf;
            l.DoorX = f.U * dx;
            l.DoorZ = f.U * hz;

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
                bool end = i == 0 || i == nf - 1;
                kf[i] = i == door ? 1 : rng.NextFloat() < (end ? 0.5f : 0.85f) ? 2 : 0;
                kb[i] = rng.NextFloat() < 0.45f ? 2 : 0;
            }
            for (int i = 0; i < ns; i++)
            {
                bool end = i == 0 || i == ns - 1;
                float xm = -hz + 2 * hz * (i + 0.5f) / ns;
                ke[i] = SideWindow(ref rng, sc > 0, end, -xm) ? 2 : 0;
                kw[i] = SideWindow(ref rng, sc < 0, end, xm) ? 2 : 0;
            }

            InnWall(l, key, ref rng, front, 2 * hx, kf);
            InnWall(l, key, ref rng, back, 2 * hx, kb);
            InnWall(l, key, ref rng, east, 2 * hz, ke);
            InnWall(l, key, ref rng, west, 2 * hz, kw);
            Plinth(l, key, ref rng, front, 2 * hx);
            Plinth(l, key, ref rng, back, 2 * hx);
            Plinth(l, key, ref rng, east, 2 * hz);
            Plinth(l, key, ref rng, west, 2 * hz);
            Box(l, key, f, 0, -0.35f, 0, 2 * hx + 0.35f, 0.7f, 2 * hz + 0.35f, Stone, GX, 1, 2);
            Box(l, key, f, 0, 0.35f, 0, 2 * hx + 0.2f, Plate - 0.35f, 2 * hz + 0.2f, Plaster, GX, 2, 2);

            for (int i = 0; i < 4; i++)
            {
                float px = (i & 1) == 0 ? -hx : hx, pz = (i & 2) == 0 ? -hz : hz;
                Box(l, key, f, px, 0.35f, pz, 0.3f, Plate - 0.35f, 0.3f, Timber, GV, 0, 1);
            }

            for (float z = -hz + 0.25f; z < hz - 0.1f; z += 0.2f)
            {
                float cut = rng.Range(-0.6f * hx, 0.6f * hx), w = Math.Min(0.19f, hz - 0.12f - z);
                Box(l, key, f, 0.5f * (-hx + 0.15f + cut), 0.5f, z, cut + hx - 0.15f - 0.01f, 0.05f, w, Plank, GX, 0, 0);
                Box(l, key, f, 0.5f * (hx - 0.15f + cut), 0.5f, z, hx - 0.15f - cut - 0.01f, 0.05f, w, Plank, GX, 0, 0);
            }

            if (style == StyleTemperate)
            {
                Roof(l, key, ref rng, f, hx, hz, rr, y0, y1, verge, nf);
                Gables(l, key, f, hx, hz, rr, sc);
            }
            else StyleRoof(l, key, f, style, hx, hz, rr, y0, y1, verge, nf, sc, true);
            if (style == StyleAdobe) ytop = Plate + 1.3f;
            Chimney(l, key, ref rng, f, sc * (hx + 0.45f), y1, ytop);
            Hearth(l, key, ref rng, f, sc, hx);
            Interior(l, ref rng, f, sc, hx, hz, dx);
            Porch(l, key, front, dx);
            Bracket(l, Rng.Mix(key ^ 0x646F6F72UL), front.Child(dx - 1.05f, 2.55f, 0.14f), 0.42f);

            for (int w = 0; w < 4; w++)
            {
                var wf = w == 0 ? front : w == 1 ? back : w == 2 ? east : west;
                float h = w < 2 ? hx : hz;
                for (float x = -h; x <= h + 0.01f; x += 0.4f)
                    if (w != 0 || Math.Abs(x - dx) >= 0.95f) Col(l, wf, x, 0, 0.25f, -0.35f, Plate);
            }
            for (float x = -hx + 0.4f; x < hx; x += 0.8f)
                for (float z = -hz + 0.4f; z < hz; z += 0.8f)
                    Col(l, f, x, z, 0.5f, -0.35f, Fy);
            Col(l, f, sc * (hx + 0.45f), 0, 0.55f, -0.35f, ytop);
            Restyle(l, start, style);
        }

        public static string HouseSignature(StructureLayout l)
        {
            float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
            foreach (var c in l.Columns)
            {
                x0 = Math.Min(x0, c.X - c.R);
                x1 = Math.Max(x1, c.X + c.R);
                z0 = Math.Min(z0, c.Z - c.R);
                z1 = Math.Max(z1, c.Z + c.R);
            }
            int thatch = 0, plank = 0, stone = 0, irons = 0;
            bool gable = false;
            foreach (var p in l.Pieces)
            {
                if (p.M == Iron) irons++;
                if (p.Y < 0.4f) continue;
                if (p.M == Thatch) thatch++;
                else if (p.M == Plank) plank++;
                else if (p.M == Stone && p.T != 0) stone++;
                else if (p.M == Plaster && p.T != 0) gable = true;
            }
            int roof = thatch >= plank && thatch >= stone ? Thatch : plank >= stone ? Plank : Stone;
            return $"{Math.Round((x1 - x0) * 80)}x{Math.Round((z1 - z0) * 80)}|{roof}{(gable ? "g" : "h")}|{irons}@{Math.Round(l.DoorX * 80)}";
        }

        static void Steps(StructureLayout l, ulong key, in Frame w, float dx)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                Box(l, key, w, dx + s * 0.32f, -0.1f, 0.3f, 0.62f, 0.45f, 0.4f, Stone, GX, 0, 1);
                Col(l, w, dx + s * 0.32f, 0.3f, 0.3f, -0.1f, 0.35f);
            }
        }

        static void WallCols(StructureLayout l, in Frame w, float len, int[] kind, float top)
        {
            float h = 0.5f * len;
            int n = kind.Length;
            for (float x = -h; x <= h + 0.01f; x += 0.4f)
            {
                bool open = false;
                for (int i = 0; i < n; i++)
                    if (kind[i] == 1 && Math.Abs(x - (-h + len * (i + 0.5f) / n)) < 0.95f) open = true;
                if (!open) Col(l, w, x, 0, 0.25f, -0.35f, top);
            }
        }

        static void Upper(StructureLayout l, ulong key, ref Rng rng, in Frame f, float hx, float hz, float dy, float trim = 0, float cut = 0)
        {
            float jz = hz + 0.15f, top = Plate + dy, wy = Plate + 0.45f, wh = Math.Min(0.75f, dy - 0.85f);
            for (int sg = -1; sg <= 1; sg += 2)
            {
                var w = f.Child(0, 0, sg * jz, sg, 0);
                Box(l, key, w, 0, Plate, 0, 2 * hx + 0.4f, 0.2f, 0.3f, Timber, GX, 0, 1);
                Box(l, key, w, 0, top - 0.2f, -0.5f * cut, 2 * hx + 0.4f - 2 * trim, 0.2f, 0.3f - cut, Timber, GX, 0, 1);
                Box(l, key, w, 0, Plate + 0.2f, -0.02f, 2 * hx + 0.3f, dy - 0.4f, 0.2f, Plaster, GX, 1, 2);
                for (float x = -hx + 0.25f; x < hx; x += 0.5f)
                    Box(l, key, w, x, Plate - 0.16f, -0.12f, 0.14f, 0.16f, 0.36f, Timber, GZ, 0, 0);
                int nw = rng.Range(1, 3);
                var wx = new float[nw];
                for (int i = 0; i < nw; i++) wx[i] = -hx + 2 * hx * (i + 0.5f) / nw + rng.Range(-0.25f, 0.25f);
                float px = -hx - 0.15f;
                for (int i = 0; i <= nw; i++)
                {
                    float qx = i < nw ? wx[i] - 0.35f : hx + 0.15f;
                    if (qx - px > 0.02f) Box(l, key, w, 0.5f * (px + qx), Plate + 0.2f, -0.02f, qx - px, dy - 0.4f, 0.2f, Plaster, GX, 0, 0);
                    if (i == nw) break;
                    Box(l, key, w, wx[i], Plate + 0.2f, -0.02f, 0.7f, wy - 0.08f - Plate - 0.2f, 0.2f, Plaster, GX, 0, 0);
                    Box(l, key, w, wx[i], wy + wh + 0.08f, -0.02f, 0.7f, top - 0.2f - wy - wh - 0.08f, 0.2f, Plaster, GX, 0, 0);
                    px = wx[i] + 0.35f;
                }
                for (float x = -hx; x <= hx + 0.01f; x += 0.55f)
                {
                    bool clear = true;
                    foreach (float c in wx) if (Math.Abs(x - c) < 0.5f) clear = false;
                    if (clear) Box(l, key, w, x, Plate + 0.2f, 0.03f, 0.12f, dy - 0.4f, 0.22f, Timber, GV, 0, 0);
                }
                foreach (float c in wx)
                {
                    for (int s = -1; s <= 1; s += 2) Box(l, key, w, c + s * 0.4f, Plate + 0.2f, 0.03f, 0.1f, dy - 0.4f, 0.22f, Timber, GV, 0, 0);
                    Box(l, key, w, c, wy - 0.08f, 0.04f, 0.8f, 0.08f, 0.26f, Timber, GX, 0, 0);
                    Box(l, key, w, c, wy + wh, 0.03f, 0.7f, 0.08f, 0.22f, Timber, GX, 0, 0);
                    Pane(l, key, w, c, wy, 0, 0.7f, wh, 0, 1);
                    Box(l, key, w, c, wy, 0.06f, 0.04f, wh, 0.06f, Timber, GV, 0, 0);
                }
            }
            for (int sx = -1; sx <= 1; sx += 2)
            {
                var w = f.Child(sx * hx, 0, 0, 0, -sx);
                Box(l, key, w, 0, Plate, -0.02f, 2 * jz, dy, 0.2f, Plaster, GX, 0, 2);
                Box(l, key, w, 0, top - 0.2f, 0, 2 * jz + 0.1f, 0.2f, 0.26f, Timber, GX, 0, 1);
                float qc = Math.Min(cut, 0.21f), qt = Math.Min(trim, 0.21f);
                for (int s = -1; s <= 1; s += 2) Box(l, key, w, s * (jz - 0.5f * qc), Plate, -0.5f * qt, 0.26f - qc, dy, 0.26f - qt, Timber, GV, 0, 1);
                Box(l, key, w, 0, Plate + 0.5f * dy, 0.02f, 2 * jz, 0.14f, 0.22f, Timber, GX, 0, 0);
            }
            Box(l, key, f, 0, Plate - 0.04f, 0, 2 * hx - 0.1f, 0.06f, 2 * hz - 0.1f, Plank, GX, 0, 1);
            for (float x = -hx + 0.25f; x < hx; x += 0.5f)
                Box(l, key, f, x, Plate - 0.2f, 0, 0.14f, 0.16f, 2 * hz, Timber, GZ, 0, 0);
        }

        static void Annex(StructureLayout l, ulong key, ref Rng rng, in Frame f, float hx, float hz, float sc)
        {
            float d = rng.Range(1.2f, 1.45f), ha = hz - 0.1f, e1 = Plate - 0.15f, e2 = rng.Range(2.1f, 2.35f), s = (e1 - e2) / d, hh = e1 - e2;
            var a = f.Child(-sc * hx, 0, 0, 0, sc);
            var outer = a.Child(0, 0, d, 1, 0);
            var sa = a.Child(ha, 0, 0.5f * d, 0, -1);
            var sb = a.Child(-ha, 0, 0.5f * d, 0, 1);
            Box(l, key, a, 0, -0.35f, 0.5f * d, 2 * ha + 0.35f, 0.7f, d + 0.2f, Stone, GX, 1, 2);
            Box(l, key, a, 0, 0.35f, 0.5f * d, 2 * ha + 0.2f, e2 - 0.35f, d + 0.1f, Plank, GV, 2, 2);
            Plinth(l, key, ref rng, outer, 2 * ha);
            Plinth(l, key, ref rng, sa, d);
            Plinth(l, key, ref rng, sb, d);
            Box(l, key, a, 0, 0.5f, 0.5f * d, 2 * ha - 0.2f, 0.05f, d - 0.15f, Plank, GX, 0, 0);
            if (rng.NextFloat() < 0.6f)
            {
                for (int sx = -1; sx <= 1; sx += 2) Box(l, key, outer, sx * 0.55f * ha, 0.35f, 0, 0.9f * ha, e2 - 0.35f, 0.18f, Plank, GV, 0, 1);
                Box(l, key, outer, 0, 0.35f, 0, 0.2f * ha, 1.0f, 0.18f, Plank, GV, 0, 1);
                Box(l, key, outer, 0, 1.75f, 0, 0.2f * ha, e2 - 1.75f, 0.18f, Plank, GV, 0, 1);
                Pane(l, key, outer, 0, 1.35f, -0.02f, 0.2f * ha, 0.4f, 0, 1);
                Box(l, key, outer, 0, 1.3f, 0.04f, 0.2f * ha + 0.16f, 0.06f, 0.22f, Timber, GX, 0, 0);
            }
            else Box(l, key, outer, 0, 0.35f, 0, 2 * ha, e2 - 0.35f, 0.18f, Plank, GV, 0, 1);
            Box(l, key, outer, 0, e2 - 0.18f, 0.02f, 2 * ha + 0.2f, 0.18f, 0.24f, Timber, GX, 0, 1);
            for (int sx = -1; sx <= 1; sx += 2)
            {
                Box(l, key, a, sx * ha, 0.35f, 0.5f * d, 0.18f, e2 - 0.35f, d, Plank, GV, 0, 1);
                Box(l, key, a, sx * ha, e2, 0.25f * d, 0.18f, hh, 0.5f * d, Plank, GV, 0, 1, 1, 0, 0, -0.5f * d / hh, 0.5f * d / hh);
                Box(l, key, a, sx * ha, 0.35f, d, 0.22f, e2 - 0.35f, 0.22f, Timber, GV, 0, 1);
                Box(l, key, a, sx * ha, 0.35f, 0.5f * d, 0.2f, 0.2f, d, Timber, GZ, 0, 0);
            }
            var tr = Rng.Stream(key, "annex-roof");
            Panel(l, key, ref tr, a, ha + 0.15f, e2 - 0.25f * s, e1 + 0.1f, (e1 - Plate) / s, s, Plank, 0);
            var ar = a.Child(0, 0, 0, 1, 0, 0, 0);
            Barrel(l, rng.NextU64(), ar.Child(-sc * 0.55f, Fy, d - 0.4f));
            Crate(l, rng.NextU64(), ar.Child(-sc * (ha - 0.45f), Fy, 0.45f));
            WallCols(l, outer, 2 * ha, new int[1], e2);
            for (float z = 0.2f; z < d + 0.05f; z += 0.4f)
                for (int sx = -1; sx <= 1; sx += 2) Col(l, a, sx * ha, z, 0.25f, -0.35f, e2);
            for (float x = -ha + 0.4f; x < ha; x += 0.8f)
                for (float z = 0.4f; z < d; z += 0.8f)
                    Col(l, a, x, z, 0.5f, -0.35f, Fy);
        }

        static void Pitched(StructureLayout l, ulong key, in Frame f, float hx, float hz, float rr, float y0, float y1, float verge, int nf, int m, bool hip, float plate = Plate)
        {
            Cover(l, f, hx, hz, plate - 0.8f);
            var tr = Rng.Stream(key, "roof");
            float e = (plate - y0) / rr;
            for (int sg = -1; sg <= 1; sg += 2)
            {
                var fs = f.Child(0, 0, 0, sg, 0);
                if (hip)
                {
                    Panel(l, key, ref tr, fs, hx + e, y0, y1, hz, rr, m, 1 / rr, 1, plate);
                    Panel(l, key, ref tr, f.Child(0, 0, 0, 0, -sg), hz + e, y0, y1, hx, rr, m, 1 / rr, 0, plate);
                }
                else
                {
                    Panel(l, key, ref tr, fs, hx + verge, y0, y1, hz, rr, m, 0, 0, plate);
                    for (int s = -1; s <= 1; s += 2)
                        Box(l, key, fs, s * (hx + verge - 0.03f), y0, hz - 0.15f / rr - (0.5f * (y0 + y1) - plate) / rr, 0.05f, y1 - y0, 0.3f / rr, Plank, GV, 0, 1, 1, 0, 0, -1 / rr);
                }
                Box(l, key, f, 0, plate + 0.5f * hz * rr - 0.33f, sg * 0.5f * hz, 2 * (hip ? Under(hx, plate + 0.5f * hz * rr - 0.15f, hx, rr, plate) : hx), 0.18f, 0.18f, Timber, GX, 0, 0);
            }
            float rl = hip ? hx - hz + 0.15f : hx + verge + 0.05f;
            Box(l, key, f, 0, y1 - 0.12f, 0, 2 * rl, 0.26f, 0.5f, m, GX, 0, 2);
            Box(l, key, f, 0, y1 - 0.37f, 0, 2 * (hip ? Under(hx + 0.1f, y1 - 0.15f, hx, rr, plate) : hx + 0.1f), 0.22f, 0.2f, Timber, GX, 0, 0);
            for (int i = 1; i < nf; i++)
            {
                float x = -hx + 2 * hx * i / nf;
                float kt = hip ? Math.Min(y1 - 0.37f, plate + rr * (hx - Math.Abs(x) - 0.09f)) : y1 - 0.37f;
                Box(l, key, f, x, plate, 0, 0.22f, 0.24f, 2 * Under(hz + 0.05f, plate + 0.26f - RoofDepth(m), hz, rr, plate), Timber, GZ, 0, 0);
                if (kt > plate + 0.24f) Box(l, key, f, x, plate + 0.24f, 0, 0.18f, kt - plate - 0.24f, 0.18f, Timber, GV, 0, 0);
            }
        }

        static float Under(float h, float top, float edge, float rr, float plate = Plate) => Math.Max(0.05f, Math.Min(h, edge - (top - plate) / rr));

        static float RoofDepth(int m) => m == Thatch ? 0.45f : m == Stone ? 0.16f : 0.13f;

        static void Panel(StructureLayout l, ulong key, ref Rng tr, in Frame f, float rw, float y0, float y1, float zp, float s, int m, float t, float hl = 0, float plate = Plate)
        {
            float vt = RoofDepth(m), th = vt / s, ym = 0.5f * (y0 + y1);
            int bands = m == Thatch ? 8 : m == Stone ? 11 : 14;
            float lap = m == Thatch ? 0.08f : 0.05f, cmin = m == Thatch ? 0.9f : m == Stone ? 0.45f : 0.5f, cmax = m == Thatch ? 1.6f : m == Stone ? 0.8f : 0.9f;
            Box(l, key, f, 0, y0, zp - (ym - plate) / s + 0.5f * th, th, y1 - y0, 2 * (rw - t * (ym - y0) + hl * (th + 0.01f)), m, GV, 1, 2, 0, 1, -1 / s, 0, t);
            for (int k = 0; k < bands; k++)
            {
                float a = y0 + (y1 - y0) * k / bands - (k == 0 ? 0 : lap) + tr.Range(-0.02f, 0.01f), b = y0 + (y1 - y0) * (k + 1) / bands, yk = 0.5f * (a + b);
                float tk = th * tr.Range(1.0f, 1.15f) * (k == 0 ? 1.2f : 1), zk = zp - (yk - plate) / s + 0.5f * tk;
                float wk = rw - t * (yk - y0);
                if (wk <= 0.02f) break;
                float lift = m == Plank ? tk * tr.Range(0.35f, 0.7f) : 0;
                if (t > 0)
                {
                    Box(l, key, f, 0, a, zk + 0.5f * lift, tk, b - a, 2 * (wk + hl * (tk + 0.01f)), m, GV, 0, 0, 0, 1, -1 / s - lift / (b - a), 0, t);
                    continue;
                }
                float x = -wk + (k & 1) * tr.Range(0, 0.5f * cmin);
                if (x > -wk) Box(l, key, f, 0.5f * (x - wk), a, zk + 0.5f * lift, tk, b - a, x + wk + 0.02f, m, GV, 0, 0, 0, 1, -1 / s - lift / (b - a));
                while (x < wk)
                {
                    float x1 = Math.Min(x + tr.Range(cmin, cmax), wk);
                    if (wk - x1 < 0.5f * cmin) x1 = wk;
                    float lj = lift > 0 ? lift * tr.Range(0.75f, 1.25f) : 0;
                    Box(l, key, f, 0.5f * (x + x1), a, zk + 0.5f * lj, tk * tr.Range(0.95f, 1.05f), b - a, x1 - x + 0.01f, m, GV, 0, 0, 0, 1, -1 / s - lj / (b - a));
                    x = x1;
                }
            }
        }

        static bool SideWindow(ref Rng rng, bool chimney, bool end, float z)
        {
            float r = rng.NextFloat();
            if (chimney) return end && r < 0.4f;
            return z > 0.8f && r < 0.7f;
        }

        static void InnWall(StructureLayout l, ulong key, ref Rng rng, in Frame w, float len, int[] kind, float trim = 0, float cut = 0)
        {
            int n = kind.Length;
            float h = 0.5f * len;
            Box(l, key, w, 0, 0.35f, 0, len, 0.25f, 0.28f, Timber, GX, 0, 0);
            Box(l, key, w, 0, 3.08f, -0.5f * cut, len + 0.3f - 2 * trim, 0.22f, 0.28f - cut, Timber, GX, 0, 1);
            int door = -1;
            for (int i = 0; i < n; i++)
            {
                float x0 = -h + len * i / n, x1 = -h + len * (i + 1) / n, mid = 0.5f * (x0 + x1);
                float a = x0 + (i == 0 ? 0.12f : 0.11f), b = x1 - (i == n - 1 ? 0.12f : 0.11f);
                if (i > 0) Box(l, key, w, x0, 0.6f, 0, 0.22f, 2.48f, 0.26f, Timber, GV, 0, 0, 1, 0, rng.Range(-0.006f, 0.006f));
                bool brace = i == 0 || i == n - 1 || rng.NextFloat() < 0.4f;
                float lean = (i < n / 2 ? 1 : -1) * (rng.NextFloat() < 0.15f ? -1 : 1);
                if (kind[i] == 1)
                {
                    door = i;
                    Cell(l, key, w, a, mid - 0.67f, false, 0);
                    Cell(l, key, w, mid + 0.67f, b, false, 0);
                    Box(l, key, w, mid, 2.88f, -0.02f, 1.34f, 0.2f, 0.2f, Plaster, GX, 0, 0);
                    for (int s = -1; s <= 1; s += 2) Box(l, key, w, mid + s * 0.61f, 0.6f, 0, 0.12f, 2.1f, 0.26f, Timber, GV, 0, 0);
                    Box(l, key, w, mid, 2.7f, 0, 1.46f, 0.18f, 0.28f, Timber, GX, 0, 0);
                    var leaf = w.Child(mid - 0.55f, 0.6f, -0.05f, 0.383f, -0.924f, 0, 0);
                    DoorLeaf(l, key, ref rng, leaf, 2.08f);
                    Fill(l, key, w, mid, 0.6f, 0.115f, 1.1f, 2.1f, 1, 1);
                }
                else if (kind[i] == 2)
                {
                    Cell(l, key, w, a, mid - 0.505f, brace && mid - 0.505f - a > 0.6f, lean);
                    Cell(l, key, w, mid + 0.505f, b, brace && b - mid - 0.505f > 0.6f, -lean);
                    Box(l, key, w, mid, 1.5f, 0, 1.01f, 0.15f, 0.24f, Timber, GX, 0, 0);
                    Box(l, key, w, mid, 0.6f, -0.02f, 1.01f, 0.9f, 0.2f, Plaster, GX, 0, 0);
                    Box(l, key, w, mid, 2.8f, -0.02f, 1.01f, 0.28f, 0.2f, Plaster, GX, 0, 0);
                    for (int s = -1; s <= 1; s += 2) Box(l, key, w, mid + s * 0.465f, 1.65f, 0, 0.08f, 1.05f, 0.24f, Timber, GV, 0, 0);
                    Box(l, key, w, mid, 2.7f, 0, 1.01f, 0.1f, 0.26f, Timber, GX, 0, 0);
                    Box(l, key, w, mid, 1.6f, 0.05f, 1.15f, 0.06f, 0.34f, Timber, GX, 0, 0);
                    Box(l, key, w, mid, 1.65f, -0.01f, 0.06f, 1.05f, 0.1f, Timber, GV, 0, 0);
                    Pane(l, key, w, mid, 1.65f, -0.03f, 0.85f, 1.05f, 0, 0);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float sx = mid + s * (0.715f + rng.Range(0, 0.03f));
                        Box(l, key, w, sx, 1.65f, 0.15f, 0.42f, 1.05f, 0.04f, Plank, GV, 0, 0, 1, 0, rng.Range(-0.01f, 0.01f));
                        for (int p = 0; p < 2; p++) Box(l, key, w, sx, 1.8f + 0.6f * p, 0.18f, 0.38f, 0.07f, 0.025f, Timber, GX, 0, 0);
                    }
                    Pane(l, key, w, mid, 1.65f, 0.12f, 0.85f, 1.05f, 1, 1);
                }
                else Cell(l, key, w, a, b, brace, lean);
            }
            if (door < 0)
            {
                Box(l, key, w, 0, 0.35f, 0, len, Plate - 0.35f, 0.22f, Plaster, GX, 1, 1);
                Box(l, key, w, 0, 1.5f, 0, len, 0.15f, 0.26f, Timber, GX, 1, 1);
            }
            else
            {
                float dm = -h + len * (door + 0.5f) / n, la = dm - 0.55f + h, lb = h - dm - 0.55f;
                Box(l, key, w, -h + 0.5f * la, 0.35f, 0, la, Plate - 0.35f, 0.22f, Plaster, GX, 1, 1);
                Box(l, key, w, h - 0.5f * lb, 0.35f, 0, lb, Plate - 0.35f, 0.22f, Plaster, GX, 1, 1);
                Box(l, key, w, dm, 2.7f, 0, 1.1f, Plate - 2.7f, 0.22f, Plaster, GX, 1, 1);
                Box(l, key, w, -h + 0.5f * la, 1.5f, 0, la, 0.15f, 0.26f, Timber, GX, 1, 1);
                Box(l, key, w, h - 0.5f * lb, 1.5f, 0, lb, 0.15f, 0.26f, Timber, GX, 1, 1);
            }
        }

        static void Cell(StructureLayout l, ulong key, in Frame w, float a, float b, bool brace, float lean)
        {
            float wd = b - a, c = 0.5f * (a + b);
            if (wd <= 0.02f) return;
            Box(l, key, w, c, 1.5f, 0, wd, 0.15f, 0.24f, Timber, GX, 0, 0);
            Box(l, key, w, c, 0.6f, -0.02f, wd, 0.9f, 0.2f, Plaster, GX, 0, 0);
            Box(l, key, w, c, 1.65f, -0.02f, wd, 1.43f, 0.2f, Plaster, GX, 0, 0);
            if (brace && wd > 0.4f) Box(l, key, w, c, 0.6f, 0, 0.14f, 0.9f, 0.25f, Timber, GV, 0, 0, 1, 0, lean * Math.Min(1, (wd - 0.2f) / 0.9f));
        }

        static void Plinth(StructureLayout l, ulong key, ref Rng rng, in Frame w, float len)
        {
            float h = 0.5f * len + 0.2f;
            for (int j = 0; j < 2; j++)
            {
                float x = -h - (j == 1 ? rng.Range(0.25f, 0.4f) : 0);
                while (x < h)
                {
                    float x1 = Math.Min(x + rng.Range(0.5f, 0.9f), h);
                    if (h - x1 < 0.2f) x1 = h;
                    float xa = Math.Max(x, -h);
                    if (x1 - xa > 0.12f)
                        Box(l, key, w, 0.5f * (xa + x1), -0.35f + 0.35f * j, rng.Range(-0.02f, 0.03f), x1 - xa - 0.02f, 0.35f * rng.Range(0.93f, 1.0f), 0.35f * rng.Range(0.92f, 1.05f), Stone, GX, 0, 0);
                    x = x1;
                }
            }
        }

        static void Roof(StructureLayout l, ulong key, ref Rng rng, in Frame f, float hx, float hz, float rr, float y0, float y1, float verge, int nf)
        {
            Cover(l, f, hx, hz, Eaves);
            var tr = Rng.Stream(key, "thatch");
            float rw = hx + verge, ym = 0.5f * (y0 + y1), sz = 0.45f / rr;
            const int bands = 8;
            var cut = new float[bands + 1];
            for (int sg = -1; sg <= 1; sg += 2)
            {
                float bt = -sg / rr;
                Box(l, key, f, 0, y0, sg * (hz + 0.5f * sz - (ym - Plate) / rr), 2 * rw, y1 - y0, sz, Thatch, GV, 1, 2, 1, 0, 0, bt);
                cut[0] = 0;
                for (int k = 1; k <= bands; k++) cut[k] = cut[k - 1] + tr.Range(0.75f, 1.25f);
                for (int k = 0; k < bands; k++)
                {
                    bool eave = k == 0;
                    float a = y0 + (y1 - y0) * cut[k] / cut[bands] - (eave ? 0 : 0.08f), b = y0 + (y1 - y0) * cut[k + 1] / cut[bands];
                    float x = -rw;
                    while (x < rw)
                    {
                        float x1 = Math.Min(x + (eave ? tr.Range(0.35f, 0.7f) : tr.Range(0.9f, 1.6f)), rw);
                        if (rw - x1 < (eave ? 0.2f : 0.4f)) x1 = rw;
                        float th = sz * tr.Range(1f, 1.2f) * (eave ? 1.3f : 1), ya = a + (eave ? tr.Range(-0.09f, 0.03f) : tr.Range(-0.035f, 0.025f)), yk = 0.5f * (ya + b);
                        float tuck = eave ? 0.9f * sz - 0.925f * th : 0;
                        Box(l, key, f, 0.5f * (x + x1), ya, sg * (hz + 0.5f * th + 0.5f * tuck - (yk - Plate) / rr), x1 - x + 0.02f, b - ya, 1.05f * th, Thatch, GV, 0, 0, 1, 0, 0, bt + sg * tuck / (b - ya), 0.2f * th / (b - ya));
                        x = x1;
                    }
                }
                float szb = 0.3f / rr, szr = 0.15f / rr;
                for (int s = -1; s <= 1; s += 2)
                    Box(l, key, f, s * (rw - 0.03f), y0, sg * (hz - 0.5f * szb - (ym - Plate) / rr), 0.05f, y1 - y0, szb, Plank, GV, 0, 1, 1, 0, 0, bt);
                for (float x = -hx + 0.3f; x < hx; x += 0.6f)
                    Box(l, key, f, x, y0, sg * (hz - 0.5f * szr - (ym - Plate) / rr), 0.1f, y1 - y0, szr, Timber, GV, 0, 0, 1, 0, 0, bt);
                Box(l, key, f, 0, Plate + 0.5f * hz * rr - 0.33f, sg * 0.5f * hz, 2 * hx, 0.18f, 0.18f, Timber, GX, 0, 0);
            }
            Box(l, key, f, 0, y1 - 0.1f, 0, 2 * rw + 0.1f, 0.4f, 2 * sz + 0.3f, Thatch, GX, 0, 2);
            float rd = sz + 0.32f;
            Box(l, key, f, 0, y1 + 0.22f, 0, 2 * rw + 0.15f, 0.22f, 0.8f * rd, Thatch, GX, 0, 0, 1, 0, 0, 0, 0.2f * rd / 0.22f);
            float wb = 2 * sz + 0.36f, wt = 0.6f * rd + 0.04f;
            for (float x = -rw + tr.Range(0.25f, 0.4f); x < rw - 0.15f; x += tr.Range(0.5f, 0.7f))
                Box(l, key, f, x, y1 - 0.12f, 0, 0.06f, 0.59f, 0.5f * (wb + wt), Timber, GZ, 0, 0, 1, 0, 0, 0, (wb - wt) / (2 * 0.59f));
            Box(l, key, f, 0, y1 - 0.37f, 0, 2 * hx + 0.2f, 0.22f, 0.2f, Timber, GX, 0, 0);
            for (int i = 1; i < nf; i++)
            {
                float x = -hx + 2 * hx * i / nf;
                Box(l, key, f, x, Plate, 0, 0.22f, 0.24f, 2 * hz + 0.1f, Timber, GZ, 0, 0);
                Box(l, key, f, x, Plate + 0.24f, 0, 0.18f, y1 - 0.37f - Plate - 0.24f, 0.18f, Timber, GV, 0, 0);
            }
        }

        static void Gables(StructureLayout l, ulong key, in Frame f, float hx, float hz, float rr, float sc, float plate = Plate)
        {
            float gh = hz * rr, bh = Under(hz - 0.2f, plate, hz, rr, plate) * rr;
            for (int sx = -1; sx <= 1; sx += 2)
            {
                Box(l, key, f, sx * hx, plate, 0, 0.2f, gh, hz + 0.05f, Plaster, GV, 0, 2, 1, 0, 0, 0, (hz - 0.05f) / gh);
                float xg = sx * (hx + 0.03f);
                Box(l, key, f, xg, plate, 0, 0.16f, gh - 0.15f, 0.18f, Timber, GV, 0, 0);
                Box(l, key, f, xg, plate + 0.45f * gh, 0, 0.16f, 0.16f, 1.05f * hz, Timber, GZ, 0, 0);
                for (int sg = -1; sg <= 1; sg += 2)
                    Box(l, key, f, xg, plate, sg * (hz - 0.08f - 0.5f * bh / rr), 0.16f, bh, 0.2f, Timber, GV, 0, 0, 1, 0, 0, -sg / rr);
            }
            Box(l, key, f, -sc * (hx + 0.105f), plate + 0.55f * gh, 0, FillM, 0.3f, 0.35f, Plank, GZ, 0, 1);
        }

        static void Chimney(StructureLayout l, ulong key, ref Rng rng, in Frame f, float cx, float y1, float ytop)
        {
            int j = 0;
            for (float y = -0.35f; y < ytop - 0.05f; y += 0.4f, j++)
            {
                bool low = y < Plate;
                float wx = low ? 0.9f : 0.72f, wz = low ? 1.1f : 0.86f, hy = Math.Min(0.4f, ytop - y);
                float su = (j & 1) == 0 ? 0.1f : -0.1f, sv = (j & 1) == 0 ? -0.12f : 0.12f;
                for (int q = 0; q < 4; q++)
                {
                    float u0 = (q & 1) == 0 ? -0.5f * wx : su, u1 = (q & 1) == 0 ? su : 0.5f * wx;
                    float v0 = (q & 2) == 0 ? -0.5f * wz : sv, v1 = (q & 2) == 0 ? sv : 0.5f * wz;
                    Box(l, key, f, cx + 0.5f * (u0 + u1), y, 0.5f * (v0 + v1), u1 - u0 - 0.015f, hy * rng.Range(0.96f, 1.0f), v1 - v0 - 0.015f, Stone, GX, 0, 0);
                }
            }
            Box(l, key, f, cx, ytop, 0, 0.84f, 0.1f, 0.98f, Stone, GX, 0, 1);
            Box(l, key, f, cx, ytop + 0.1f, 0, 0.22f, 0.35f, 0.22f, Iron, GV, 0, 1);
            Box(l, key, f, cx, -0.35f, 0, 0.9f, Plate + 0.35f, 1.1f, Stone, GX, 1, 2);
            Box(l, key, f, cx, Plate, 0, 0.72f, ytop - Plate, 0.86f, Stone, GX, 1, 2);
        }

        static void Hearth(StructureLayout l, ulong key, ref Rng rng, in Frame f, float sc, float hx)
        {
            float x = sc * (hx - 0.45f);
            var h = f.Child(0, 0, 0, 1, 0, 0, 0);
            Box(l, key, h, x, Fy, 0, 0.75f, 0.1f, 1.5f, Stone, GX);
            for (int s = -1; s <= 1; s += 2)
            {
                Box(l, key, h, x, Fy + 0.1f, s * 0.6f, 0.6f, 0.95f, 0.28f, Stone, GX);
                Box(l, key, h, x - sc * 0.05f, Fy + 0.1f, s * 0.3f, 0.35f, 0.15f, 0.04f, Iron, GX);
            }
            Box(l, key, h, x, Fy + 1.05f, 0, 0.66f, 0.25f, 1.5f, Stone, GX);
            float hy = 3.08f - Fy - 1.3f;
            Box(l, key, h, sc * (hx - 0.4f), Fy + 1.3f, 0, 0.6f, hy, 1.3f, Plaster, GV, 0, 0, 1, 0, 0, 0, 0.2f / hy);
            for (int s = -1; s <= 1; s += 2)
            {
                float t = rng.Range(-0.15f, 0.15f);
                Box(l, key, h, x - sc * 0.05f + s * 0.08f, Fy + 0.22f, 0, 0.12f, 0.12f, 0.6f, Timber, GZ, 0, 0, (float)Math.Sqrt(1 - t * t), t);
            }
            Col(l, f, x, 0, 0.6f, -0.35f, Fy + 1);
        }

        static void Interior(StructureLayout l, ref Rng rng, in Frame f, float sc, float hx, float hz, float dx)
        {
            var r = f.Child(0, 0, 0, 1, 0, 0, 0);
            ulong key = rng.NextU64();
            float bx = -sc * (hx - 1.5f), z0 = -hz + 0.3f, z1 = hz - 1.4f, zb = 0.5f * (z0 + z1), bl = z1 - z0;
            Box(l, key, r, bx, Fy + 1.0f, zb, 0.6f, 0.06f, bl, Plank, GZ);
            for (float z = z0; z < z1 - 0.05f; z += 0.2f)
                Box(l, key, r, bx + sc * 0.22f, Fy, z + 0.1f, 0.04f, 1.0f + rng.Range(-0.01f, 0.0f), 0.19f, Plank, GV);
            for (int s = 0; s < 2; s++) Box(l, key, r, bx, Fy, s == 0 ? z0 + 0.05f : z1 - 0.05f, 0.42f, 1.0f, 0.1f, Timber, GV);
            Box(l, key, r, bx - sc * 0.1f, Fy + 0.45f, zb, 0.3f, 0.04f, bl - 0.1f, Plank, GZ);
            Box(l, key, r, bx + sc * 0.32f, Fy + 0.15f, zb, 0.05f, 0.05f, bl, Iron, GZ);
            int mugs = rng.Range(3, 6);
            for (int i = 0; i < mugs; i++) Box(l, key, r, bx + rng.Range(-0.15f, 0.15f), Fy + 1.06f, z0 + bl * rng.NextFloat(), 0.08f, 0.11f, 0.08f, Plank, GV);
            for (float z = z0; z <= z1 + 0.01f; z += 0.5f) Col(l, f, bx, z, 0.35f, -0.35f, Fy + 1.1f);

            float wx = -sc * (hx - 0.6f);
            for (int i = 0; i < 3; i++) Barrel(l, rng.NextU64(), r.Child(wx + rng.Range(-0.05f, 0.05f), Fy, -1.8f + 0.7f * i));
            for (int s = 0; s < 2; s++)
            {
                float y = Fy + 1.6f + 0.5f * s, sx = -sc * (hx - 0.28f);
                Box(l, key, r, sx, y, -0.8f, 0.28f, 0.04f, 2.2f, Plank, GZ);
                for (int b = -1; b <= 1; b += 2) Box(l, key, r, sx + sc * 0.02f, y - 0.15f, -0.8f + b * 0.9f, 0.2f, 0.15f, 0.03f, Iron, GV);
                int n = rng.Range(4, 8);
                for (int i = 0; i < n; i++)
                {
                    float w = rng.Range(0.07f, 0.12f);
                    Box(l, key, r, sx + rng.Range(-0.05f, 0.05f), y + 0.04f, -1.8f + 2 * (i + rng.Range(0.2f, 0.8f)) / n, w, w * rng.Range(1.0f, 1.8f), w, rng.NextFloat() < 0.7f ? Plank : Iron, GV);
                }
            }

            float xa = -sc * (hx - 2.3f), xb = sc * (hx - 1.6f), lo = Math.Min(xa, xb), hi = Math.Max(xa, xb);
            for (int i = 0; i < 2; i++)
                Seating(l, ref rng, r, lo + (hi - lo) * (i == 0 ? 0.27f : 0.73f), -0.8f + rng.Range(-0.15f, 0.15f));
            for (int i = 0; i < 2; i++)
            {
                float x = lo + (hi - lo) * (i == 0 ? 0.5f : 0.78f);
                if (Math.Abs(x - dx) <= 2.0f) continue;
                Seating(l, ref rng, r, x, 1.2f);
                break;
            }
            float cxr = -sc * (hx - 0.55f);
            Yaw(ref rng, 0.15f, out float c, out float sn);
            Crate(l, rng.NextU64(), r.Child(cxr, Fy, hz - 0.55f, c, sn));
            Crate(l, rng.NextU64(), r.Child(cxr, Fy, hz - 1.3f));
            Yaw(ref rng, 0.4f, out c, out sn);
            Crate(l, rng.NextU64(), r.Child(cxr, Fy + 0.7f, hz - 0.55f, c, sn, 0, 2, 0.8f));
        }

        static void Seating(StructureLayout l, ref Rng rng, in Frame r, float x, float z)
        {
            Yaw(ref rng, 0.08f, out float c, out float s);
            var t = r.Child(x, Fy, z, c, s);
            Table(l, rng.NextU64(), t);
            Bench(l, rng.NextU64(), t.Child(rng.Range(-0.1f, 0.1f), 0, 0.62f));
            Bench(l, rng.NextU64(), t.Child(rng.Range(-0.1f, 0.1f), 0, -0.62f));
        }

        static void Porch(StructureLayout l, ulong key, in Frame w, float dx)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                float x = dx + s * 0.35f;
                Box(l, key, w, x, -0.1f, 0.315f, 0.68f, 0.45f, 0.37f, Stone, GX, 0, 1);
                Box(l, key, w, x, -0.1f, 0.675f, 0.68f, 0.25f, 0.35f, Stone, GX, 0, 1);
                Col(l, w, x, 0.315f, 0.3f, -0.1f, 0.35f);
                Col(l, w, x, 0.675f, 0.3f, -0.1f, 0.15f);
            }
            Col(l, w, dx, 0, 0.3f, -0.35f, 0.6f);
            float ax = dx + 1.0f;
            Box(l, key, w, ax, 3.0f, 0.565f, 0.04f, 0.05f, 0.87f, Iron, GZ, 0, 1);
            Box(l, key, w, ax, 2.6f, 0.365f, 0.03f, 0.4f, 0.03f, Iron, GV, 0, 0, 1, 0, 0, 0.47f / 0.4f);
            for (int s = 0; s < 2; s++) Box(l, key, w, ax, 2.7f, s == 0 ? 0.42f : 0.98f, 0.015f, 0.3f, 0.015f, Iron, GV, 0, 0);
            Box(l, key, w, ax, 2.2f, 0.7f, 0.05f, 0.5f, 0.7f, Plank, GZ, 0, 1);
            for (int s = -1; s <= 1; s += 2)
            {
                Box(l, key, w, ax + s * 0.03f, 2.3f, 0.66f, 0.02f, 0.22f, 0.16f, Cloth, GV, 0, 0);
                Box(l, key, w, ax + s * 0.03f, 2.34f, 0.79f, 0.02f, 0.12f, 0.06f, Cloth, GV, 0, 0);
            }
        }

        static void Yard(StructureLayout l, ulong key, in Frame f)
        {
            var rng = Rng.Stream(key, "inn-yard");
            float gx = rng.Range(-0.6f, 0.6f), fx = 8.6f, fb = -7.6f, ff = 8.6f;
            Fence(l, key, ref rng, f, -fx, ff, -fx, fb);
            Fence(l, key, ref rng, f, -fx, fb, fx, fb);
            Fence(l, key, ref rng, f, fx, fb, fx, ff);
            Fence(l, key, ref rng, f, fx, ff, gx + 1.2f, ff);
            Fence(l, key, ref rng, f, gx - 1.2f, ff, -fx, ff);
            for (int s = -1; s <= 1; s += 2)
            {
                Box(l, key, f, gx + s * 1.2f, -0.4f, ff, 0.2f, 1.9f, 0.2f, Timber, GV, 0, 1);
                Col(l, f, gx + s * 1.2f, ff, 0.15f, -0.4f, 1.5f);
            }
            var gate = f.Child(gx - 1.1f, 0, ff, 0.5f, 0.866f, 0, 0);
            for (int s = 0; s < 2; s++)
            {
                Box(l, key, gate, 0.05f + 1.0f * s, 0.1f, 0, 0.08f, 1.0f, 0.06f, Timber, GV);
                Box(l, key, gate, 0.55f, 0.25f + 0.6f * s, 0, 1.1f, 0.09f, 0.05f, Timber, GX);
            }
            Box(l, key, gate, 0.55f, 0.25f, 0.01f, 0.08f, 0.69f, 0.04f, Timber, GV, 0, 0, 1, 0, 0.9f / 0.69f);

            Yaw(ref rng, 0.35f, out float c, out float s0);
            var stall = f.Child(-5.5f + rng.Range(-0.4f, 0.4f), 0, 5.4f + rng.Range(-0.4f, 0.4f), c, s0);
            Stall(l, rng.NextU64(), stall);
            Barrel(l, rng.NextU64(), stall.Child(1.95f, 0, 0.25f));
            Barrel(l, rng.NextU64(), stall.Child(2.05f, 0, -0.45f));
            Crate(l, rng.NextU64(), stall.Child(-2.0f, 0, 0.3f));
            if (rng.NextFloat() < 0.6f) Crate(l, rng.NextU64(), stall.Child(-2.0f, 0.7f, 0.3f, 0.95f, 0.31f, 0, 2, 0.85f));

            Yaw(ref rng, 1f, out c, out s0);
            Well(l, rng.NextU64(), f.Child(5.0f + rng.Range(-0.4f, 0.4f), 0, 4.4f + rng.Range(-0.4f, 0.4f), c, s0));

            float px = gx + 1.9f + rng.Range(0, 0.3f), pz = ff - 0.7f;
            Box(l, key, f, px, -0.4f, pz, 0.16f, 3.0f, 0.16f, Timber, GV, 0, 2);
            Box(l, key, f, px + 0.45f, 2.3f, pz, 0.95f, 0.1f, 0.1f, Timber, GX, 0, 1);
            Box(l, key, f, px + 0.35f, 1.9f, pz, 0.03f, 0.45f, 0.03f, Timber, GV, 0, 0, 1, 0, -0.7f);
            for (int s = 0; s < 2; s++) Box(l, key, f, px + 0.35f + 0.5f * s, 2.0f, pz, 0.015f, 0.3f, 0.015f, Iron, GV, 0, 0);
            Box(l, key, f, px + 0.6f, 1.5f, pz, 0.7f, 0.5f, 0.05f, Plank, GX, 0, 1);
            for (int s = -1; s <= 1; s += 2)
            {
                Box(l, key, f, px + 0.6f, 1.62f, pz + s * 0.03f, 0.3f, 0.24f, 0.02f, Cloth, GX, 0, 0);
                Box(l, key, f, px + 0.6f, 1.58f, pz + s * 0.035f, 0.42f, 0.04f, 0.02f, Iron, GX, 0, 0);
            }
            Col(l, f, px, pz, 0.12f, -0.4f, 2.6f);
            Bracket(l, Rng.Mix(key ^ 0x7969617264UL), f.Child(px - 0.08f, 2.75f, pz, 0, 1), 0.45f);

            Barrel(l, rng.NextU64(), f.Child(-7.5f, 0, -6.5f));
            Crate(l, rng.NextU64(), f.Child(-6.8f, 0, -6.7f, 0.98f, 0.2f));
            Barrel(l, rng.NextU64(), f.Child(7.6f, 0, 7.5f));

            float wpx = 7.2f, wpz = -2.0f;
            LogStack(l, key, f, wpx, wpz, 4, ref rng);

            int stones = rng.Range(6, 11);
            for (int i = 0, tries = 0; i < stones && tries < 60; tries++)
            {
                float x = rng.Range(-8f, 8f), z = rng.Range(-7f, 8f), sz = rng.Range(0.25f, 0.6f);
                if (Math.Abs(x) < 6.4f && z > -6.2f && z < 2.4f) continue;
                if (Math.Abs(x) < 2.8f && z > 1.5f) continue;
                if ((x + 5.5f) * (x + 5.5f) + (z - 5.4f) * (z - 5.4f) < 7 || (x - 5f) * (x - 5f) + (z - 4.4f) * (z - 4.4f) < 4) continue;
                if ((x - wpx) * (x - wpx) + (z - wpz) * (z - wpz) < 4) continue;
                int d = rng.Range(0, 16);
                Box(l, key, f, x, -0.4f * sz, z, sz * rng.Range(1.0f, 1.5f), sz, sz * rng.Range(0.8f, 1.2f), Stone, GX, 0, 1, Cos16(d), Sin16(d));
                i++;
            }
        }

        static void CraftYard(StructureLayout l, ulong key, in Frame f)
        {
            var rng = Rng.Stream(key, "craft-yard");
            float side = rng.NextFloat() < 0.5f ? -1 : 1, fb = -3.2f, fs = side * 3.2f, fe = rng.Range(0.8f, 2.0f);
            Fence(l, key, ref rng, f, -3.2f, fb, 3.2f, fb);
            Fence(l, key, ref rng, f, fs, fb, fs, fe);

            float lx = -side * rng.Range(1.3f, 1.7f), hw = rng.Range(1.1f, 1.4f), zb = fb + 0.35f, zf = zb + rng.Range(1.6f, 1.9f);
            float yb = rng.Range(2.25f, 2.45f), yf = rng.Range(1.85f, 2.0f), k = (yb - yf) / (zf - zb);
            for (int e = -1; e <= 1; e += 2)
            {
                Box(l, key, f, lx + e * hw, -0.3f, zb, 0.16f, yb + 0.3f, 0.16f, Timber, GV, 0, 1);
                Box(l, key, f, lx + e * hw, -0.3f, zf, 0.16f, yf + 0.3f, 0.16f, Timber, GV, 0, 1);
                Col(l, f, lx + e * hw, zb, 0.12f, -0.3f, yb);
                Col(l, f, lx + e * hw, zf, 0.12f, -0.3f, yf);
            }
            Box(l, key, f, lx, yb - 0.14f, zb, 2 * hw + 0.3f, 0.12f, 0.12f, Timber, GX, 0, 1);
            Box(l, key, f, lx, yf - 0.14f, zf, 2 * hw + 0.3f, 0.12f, 0.12f, Timber, GX, 0, 1);
            float z1 = zb - 0.2f, z2 = zf + 0.3f, y1 = yb + 0.2f * k, y2 = yf - 0.3f * k, run = z2 - z1, drop = y1 - y2;
            int boards = (int)((2 * hw + 0.5f) / 0.26f);
            for (int i = 0; i < boards; i++)
            {
                float bx = lx - hw - 0.25f + (i + 0.5f) * (2 * hw + 0.5f) / boards, sag = rng.Range(-0.015f, 0.015f);
                Box(l, key, f, bx, y2 + 0.04f + sag, 0.5f * (z1 + z2), 0.25f, drop, 0.06f * run / drop, Plank, GZ, 0, 1, 1, 0, 0, -run / drop);
            }
            Yaw(ref rng, 0.08f, out float c, out float s0);
            var bench = f.Child(lx, 0, 0.5f * (zb + zf) - 0.1f, c, s0);
            Table(l, rng.NextU64(), bench);
            int tools = rng.Range(2, 5);
            for (int i = 0; i < tools; i++)
            {
                int d = rng.Range(0, 16);
                float tx = rng.Range(-0.6f, 0.6f), tz = rng.Range(-0.25f, 0.25f);
                Box(l, key, bench, tx, 0.75f, tz, rng.Range(0.18f, 0.32f), 0.03f, rng.Range(0.04f, 0.07f), Iron, GX, 0, 0, Cos16(d), Sin16(d));
            }

            float wx = side * rng.Range(1.6f, 2.0f), wz = rng.Range(-2.2f, -1.6f);
            LogStack(l, key, f, wx, wz, rng.Range(3, 5), ref rng);
            Box(l, key, f, wx - 0.9f, 0.5f, wz + 1.4f, 0.24f, 0.05f, 0.08f, Iron, GX, 0, 0, 0.92f, 0.38f);

            float bz = rng.Range(0.6f, 1.0f);
            Barrel(l, rng.NextU64(), f.Child(side * rng.Range(2.6f, 2.8f), 0, bz));
            if (rng.NextFloat() < 0.6f) Barrel(l, rng.NextU64(), f.Child(side * 2.65f, 0, bz - 0.6f));
            Yaw(ref rng, 0.3f, out c, out s0);
            float cx = -side * rng.Range(2.4f, 2.7f), cz = rng.Range(0.2f, 0.8f);
            Crate(l, rng.NextU64(), f.Child(cx, 0, cz, c, s0));
            if (rng.NextFloat() < 0.6f) Crate(l, rng.NextU64(), f.Child(cx, 0.7f, cz, 0.95f, 0.31f, 0, 2, 0.85f));

            if (rng.NextFloat() < 0.6f)
            {
                Yaw(ref rng, 0.15f, out c, out s0);
                var trough = f.Child(rng.Range(-0.4f, 0.4f), 0, rng.Range(0.1f, 0.5f), c, s0);
                float tl = Trough(l, key, trough, ref rng);
                int heap = rng.Range(5, 9);
                for (int i = 0; i < heap; i++)
                {
                    int d = rng.Range(0, 16);
                    float sz = rng.Range(0.12f, 0.24f), hx = 0.5f * tl + 0.4f + rng.Range(-0.2f, 0.25f), hz = rng.Range(-0.3f, 0.3f);
                    Box(l, key, trough, hx, -0.4f * sz + (i > 4 ? 0.1f : 0), hz, sz * rng.Range(1, 1.5f), sz, sz * rng.Range(0.8f, 1.2f), i % 3 == 0 ? Iron : Stone, GX, 0, 0, Cos16(d), Sin16(d));
                }
            }
            else
            {
                Yaw(ref rng, 0.2f, out c, out s0);
                var rack = f.Child(rng.Range(-0.6f, 0.6f), 0, rng.Range(0.0f, 0.4f), c, s0);
                float rw = rng.Range(0.8f, 1.0f);
                for (int e = -1; e <= 1; e += 2)
                {
                    Box(l, key, rack, e * rw, -0.3f, 0, 0.1f, 2.0f, 0.1f, Timber, GV, 0, 1);
                    Col(l, rack, e * rw, 0, 0.1f, -0.3f, 1.7f);
                }
                Box(l, key, rack, 0, 1.6f, 0, 2 * rw + 0.25f, 0.08f, 0.08f, Timber, GX, 0, 1);
                Box(l, key, rack, rng.Range(-0.15f, 0.15f), 0.75f, 0.03f, rng.Range(0.8f, 1.1f), 0.85f, 0.02f, Cloth, GX, 0, 1);
            }

            int stones = rng.Range(3, 7);
            for (int i = 0, tries = 0; i < stones && tries < 30; tries++)
            {
                float x = rng.Range(-3f, 3f), z = rng.Range(-2.9f, 3f), sz = rng.Range(0.15f, 0.35f);
                if (Math.Abs(x) < 2.3f && z > -3f && z < 1.4f) continue;
                int d = rng.Range(0, 16);
                Box(l, key, f, x, -0.4f * sz, z, sz * rng.Range(1.0f, 1.5f), sz, sz * rng.Range(0.8f, 1.2f), Stone, GX, 0, 1, Cos16(d), Sin16(d));
                i++;
            }
        }

        static void Fence(StructureLayout l, ulong key, ref Rng rng, in Frame f, float x0, float z0, float x1, float z1)
        {
            float dx = x1 - x0, dz = z1 - z0, len = (float)Math.Sqrt(dx * dx + dz * dz), c = dx / len, s = dz / len;
            int n = Math.Max(1, (int)Math.Round(len / 2));
            for (int k = 0; k < n; k++)
            {
                float t0 = (float)k / n, t1 = (float)(k + 1) / n;
                float px = x0 + dx * t0, pz = z0 + dz * t0;
                Box(l, key, f, px, -0.4f, pz, 0.14f, 1.5f * rng.Range(0.95f, 1.05f), 0.14f, Timber, GV, 0, 1, c, s, rng.Range(-0.04f, 0.04f));
                float mx = x0 + dx * 0.5f * (t0 + t1), mz = z0 + dz * 0.5f * (t0 + t1), sl = len / n + 0.15f;
                for (int r = 0; r < 2; r++)
                {
                    float y = r == 0 ? 0.45f : 0.85f;
                    if (rng.NextFloat() < 0.93f)
                        Box(l, key, f, mx - s * 0.08f, y + rng.Range(-0.03f, 0.03f), mz + c * 0.08f, sl, 0.08f, 0.05f, Timber, GX, 0, 1, c, s);
                    else if (rng.NextFloat() < 0.5f)
                        Box(l, key, f, mx - s * 0.5f, -0.02f, mz + c * 0.5f, sl * 0.9f, 0.08f, 0.06f, Timber, GX, 0, 0, c, s);
                }
                for (float t = 0; t < len / n; t += 0.5f)
                {
                    float u = t0 + t / len;
                    Col(l, f, x0 + dx * u, z0 + dz * u, 0.15f, -0.4f, 1.1f);
                }
            }
        }
    }
}
