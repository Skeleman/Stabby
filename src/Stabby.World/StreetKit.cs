using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class StreetHouse
    {
        public const int SideP = 1, SideN = 2, Front = 4, Back = 8;
        public int Def, Variant, Open;
        public float Size, Lo, Hi, FrontM, BackM, StandLo, StandHi, StandFrontM, StandBackM;
        public bool Civic, Prop;
        public int Role = -1;
        public string[] Signs = Array.Empty<string>();
        public StreetHouse[] Row;
        public float[] At;

        public int Alike(StreetHouse other)
        {
            int same = 0;
            for (int i = 0; i < Signs.Length && i < other.Signs.Length; i++) if (Signs[i] == other.Signs[i]) same++;
            return same;
        }

        public static StreetHouse Joined(StreetHouse[] row)
        {
            var a = row[0];
            var all = new StreetHouse { Def = a.Def, Variant = a.Variant, Size = a.Size, Lo = a.Lo, StandLo = a.StandLo, Row = row, At = new float[row.Length] };
            for (int i = 0; i < row.Length; i++)
            {
                var h = row[i];
                if (i > 0) all.At[i] = all.At[i - 1] + row[i - 1].Hi - h.Lo - Structures.RowLapM;
                all.Open |= h.Open;
                all.Hi = all.At[i] + h.Hi;
                all.StandHi = all.At[i] + h.StandHi;
                all.FrontM = Math.Max(all.FrontM, h.FrontM); all.BackM = Math.Max(all.BackM, h.BackM);
                all.StandFrontM = Math.Max(all.StandFrontM, h.StandFrontM); all.StandBackM = Math.Max(all.StandBackM, h.StandBackM);
            }
            return all;
        }

        public void Span(float gapM, int side, out float from, out float to)
        {
            float lo = Math.Min(Lo - 0.5f * gapM, StandLo - StreetKit.StandGapM), hi = Math.Max(Hi + 0.5f * gapM, StandHi + StreetKit.StandGapM);
            from = side > 0 ? -hi : lo;
            to = side > 0 ? -lo : hi;
        }

        public float WidthM(float gapM)
        {
            Span(gapM, 1, out float from, out float to);
            return to - from;
        }
    }

    public sealed class RowSet
    {
        public StreetHouse[] Mid, East, West;

        public RowSet(StreetHouse[] looks)
        {
            Mid = Array.FindAll(looks, h => (h.Open & (StreetHouse.SideP | StreetHouse.SideN)) == 0);
            East = Array.FindAll(looks, h => (h.Open & StreetHouse.SideP) != 0);
            West = Array.FindAll(looks, h => (h.Open & StreetHouse.SideN) != 0);
        }

        public bool Holds(StreetHouse h) => Array.IndexOf(Mid, h) >= 0 || Array.IndexOf(East, h) >= 0 || Array.IndexOf(West, h) >= 0;

        public float HomeM
        {
            get
            {
                float sum = 0f;
                foreach (var h in Mid) sum += h.Hi - h.Lo - Structures.RowLapM;
                return sum / Mid.Length;
            }
        }

        public float ThinM
        {
            get
            {
                float thin = float.MaxValue;
                foreach (var h in Mid) thin = Math.Min(thin, h.Hi - h.Lo - Structures.RowLapM);
                return thin;
            }
        }

        public float EndsM(float gapM)
        {
            var row = new[] { West[0], East[0] };
            float ends = StreetHouse.Joined(row).WidthM(gapM);
            foreach (var h in row) ends -= h.Hi - h.Lo - Structures.RowLapM;
            return ends;
        }
    }

    public sealed class StreetKit
    {
        public const float StandGapM = 0.5f * ObjectField.PadWallM + 0.05f, SlackM = 0.05f, RearM = 0.1f;
        public const int RowLeast = 2;
        public StreetHouse Landmark;
        public StreetHouse[] Houses = Array.Empty<StreetHouse>(), Civic = Array.Empty<StreetHouse>();
        public TownFront[] Fronts = Array.Empty<TownFront>();
        public TownFront? Waterside;
        public float LaneWidthM;
        public int[] QuarterRoles = Array.Empty<int>();
        public RowSet[] Rows = Array.Empty<RowSet>();

        public bool Rowed(TownFront front) => Rows.Length > 0 && front.RowHi >= RowLeast;

        public float LotM(TownFront front)
        {
            float whole = MeanM(0.5f * (front.GapLoM + front.GapHiM)), metres = 0f;
            if (!Rowed(front)) return whole;
            int homes = 0;
            for (int row = front.RowLo; row <= front.RowHi; row++)
            {
                metres += row > 1 ? row * Rows[0].HomeM + Rows[0].EndsM(front.GapLoM) : whole;
                homes += row;
            }
            return metres / homes;
        }

        public float OffM(StreetHouse h, float setbackM) => Math.Max(setbackM + h.FrontM, h.StandFrontM + Math.Max(0f, ObjectField.RoadHalfM - 0.5f * LaneWidthM) + ObjectField.PadRoadM + ObjectField.PadWallM + SlackM);
        public float DepthM(StreetHouse h, float setbackM) => OffM(h, setbackM) + Math.Max(h.BackM, h.StandBackM) + RearM;

        public float LeastM(float gapM)
        {
            float least = float.MaxValue;
            foreach (var h in Houses) least = Math.Min(least, h.WidthM(gapM));
            return least;
        }

        public float MeanM(float gapM)
        {
            float sum = 0f;
            foreach (var h in Houses) sum += h.WidthM(gapM);
            return sum / Math.Max(1, Houses.Length);
        }
    }

    public sealed partial class ObjectField
    {
        public const float EavesClearM = 0.05f;
        readonly Dictionary<(int def, int variant), float[]> eaves = new Dictionary<(int def, int variant), float[]>();

        float[] Eaves(int def, int variant)
        {
            if (eaves.TryGetValue((def, variant), out var box)) return box;
            var parts = lib.Objects[def].Parts;
            box = new[] { float.MaxValue, float.MinValue, float.MaxValue, float.MinValue };
            for (int part = 0; part < parts.Count; part++)
                foreach (var c in Structures.Layout(parts[part].Shape, ObjectMeshes.Key(lib.Objects[def].Id, part, variant)).Pieces)
                    for (int k = 0; k < 4; k++)
                    {
                        float hx = (k & 1) == 0 ? -0.5f * c.Sx : 0.5f * c.Sx, hz = k < 2 ? -0.5f * c.Sz : 0.5f * c.Sz;
                        float x = parts[part].OffsetX + parts[part].ScaleX * (c.X + c.C * hx - c.S * hz), z = parts[part].OffsetZ + parts[part].ScaleZ * (c.Z + c.S * hx + c.C * hz);
                        box[0] = Math.Min(box[0], x); box[1] = Math.Max(box[1], x);
                        box[2] = Math.Min(box[2], z); box[3] = Math.Max(box[3], z);
                    }
            return eaves[(def, variant)] = box;
        }

        public float EavesGap(in ObjectInstance a, in ObjectInstance b)
        {
            float dx = a.X - b.X, dz = a.Z - b.Z, far = 2f * (a.Size + b.Size);
            if (dx * dx + dz * dz > far * far) return float.MaxValue;
            RectUnder(a, Eaves(a.Def, a.Variant), 0f, out var ra);
            RectUnder(b, Eaves(b.Def, b.Variant), 0f, out var rb);
            return RectGap(ra, rb, 1f);
        }

        public bool IsRowHouse(int def) => lib.Objects[def].Parts.Count > 0 && lib.Objects[def].Parts[0].Shape == ObjectPart.RowHouse;

        public bool Joined(in ObjectInstance a, in ObjectInstance b) => PartyJoin(a, b, 1) || PartyJoin(b, a, 1);

        public bool PartyJoin(in ObjectInstance a, in ObjectInstance b, int side)
        {
            if (!IsRowHouse(a.Def) || !IsRowHouse(b.Def) || Math.Abs(a.Qy * b.Qw - a.Qw * b.Qy) > 1e-3f) return false;
            if ((Structures.RowOpenSides(a.Variant) & (side > 0 ? Structures.RowOpenEast : Structures.RowOpenWest)) != 0) return false;
            if ((Structures.RowOpenSides(b.Variant) & (side > 0 ? Structures.RowOpenWest : Structures.RowOpenEast)) != 0) return false;
            Rotate(a, 1f, 0f, 0f, out float ux, out _, out float uz);
            float dx = b.X - a.X, dz = b.Z - a.Z, along = side * (dx * ux + dz * uz), off = dx * -uz + dz * ux;
            float gap = along - (side > 0 ? Eaves(a.Def, a.Variant)[1] : -Eaves(a.Def, a.Variant)[0]) * a.Size - (side > 0 ? -Eaves(b.Def, b.Variant)[0] : Eaves(b.Def, b.Variant)[1]) * b.Size;
            return Math.Abs(off) < Structures.RowLapM && gap < 0f && gap > -2f * Structures.RowLapM;
        }

        readonly Dictionary<(int def, int variant), float[][]> yards = new Dictionary<(int def, int variant), float[][]>();

        float[][] DoorYards(int def, int variant)
        {
            if (yards.TryGetValue((def, variant), out var found)) return found;
            var part = lib.Objects[def].Parts[0];
            var way = WayIn(def, variant);
            var list = new List<float[]>();
            if (Plotted(def) && seats[def] != null)
                foreach (var q in Structures.OuterDoors(part.Shape, ObjectMeshes.Key(lib.Objects[def].Id, 0, variant)))
                {
                    float x = part.OffsetX + part.ScaleX * q.X, z = part.OffsetZ + part.ScaleZ * q.Z;
                    if (Math.Abs(x - way.x) > 1e-3f || Math.Abs(z - way.z) > 1e-3f) list.Add(new[] { x, z, ((q.Facing + 2) & 15) / 4 });
                }
            return yards[(def, variant)] = list.ToArray();
        }

        bool DoorsClear(in ObjectInstance o, in ObjectInstance by)
        {
            float dx = o.X - by.X, dz = o.Z - by.Z, far = 2f * (o.Size + by.Size);
            if (dx * dx + dz * dz > far * far) return true;
            foreach (var d in DoorYards(o.Def, o.Variant))
            {
                RectUnder(o, DoorYard(o, d), 0f, out var yard);
                RectUnder(by, Eaves(by.Def, by.Variant), 0f, out var house);
                if (RectGap(yard, house, 1f) < EavesClearM) return false;
            }
            return true;
        }

        float[] DoorYard(in ObjectInstance o, float[] door)
        {
            var seat = StandBox(o.Def, o.Variant, o.Size);
            float half = 0.5f * DoorFlightM / o.Size, deep = (PadApronM + FeatureEdit.PadSteepM + DoorFlightM) / o.Size, x = door[0], z = door[1];
            switch ((int)door[2])
            {
                case 0: return new[] { x, seat[1] + deep, z - half, z + half };
                case 1: return new[] { x - half, x + half, z, seat[3] + deep };
                case 2: return new[] { seat[0] - deep, x, z - half, z + half };
                default: return new[] { x - half, x + half, seat[2] - deep, z };
            }
        }

        bool DoorsOffLanes(PlotHost plan, in ObjectInstance o)
        {
            foreach (var d in DoorYards(o.Def, o.Variant))
            {
                RectUnder(o, DoorYard(o, d), 0f, out var yard);
                foreach (var (x, z) in PadRim(yard)) if (OnLane(plan, x, z)) return false;
            }
            return true;
        }

        static bool OnLane(PlotHost plan, float x, float z) => Math.Min(plan.LaneGap(x, z, out _, out _), plan.GateGap(x, z)) < Math.Max(RoadHalfM, 0.5f * plan.LaneWidthM);

        bool DoorsOffLanes(PlotHost plan, in FeatureEdit plot, in ObjectInstance o, int side)
        {
            var s = PadSide.Of(plot, side);
            float off = s.Reach + FeatureEdit.PadSteepM + DoorFlightM;
            foreach (var d in DoorYards(o.Def, o.Variant))
            {
                Rotate(o, d[0] * o.Size, 0, d[1] * o.Size, out float dx, out _, out float dz);
                if (NearestSide(plot, o.X + dx, o.Z + dz) != side) continue;
                float t = (o.X + dx - s.Cx) * s.Tx + (o.Z + dz - s.Cz) * s.Tz;
                for (int k = -1; k <= 1; k++) if (OnLane(plan, s.X(off, t + 0.5f * k * DoorFlightM), s.Z(off, t + 0.5f * k * DoorFlightM))) return false;
            }
            return true;
        }

        public const float DeckGapM = Walk.Radius + 0.4f;
        readonly Dictionary<(int def, int variant), float[]> decks = new Dictionary<(int def, int variant), float[]>();

        public float[] DeckBox(int def, int variant)
        {
            if (decks.TryGetValue((def, variant), out var found)) return found;
            var part = lib.Objects[def].Parts[0];
            var deck = Structures.Layout(part.Shape, ObjectMeshes.Key(lib.Objects[def].Id, 0, variant)).Deck;
            return decks[(def, variant)] = deck == null ? null : new[] { part.OffsetX + part.ScaleX * deck[0], part.OffsetX + part.ScaleX * deck[1], part.OffsetZ + part.ScaleZ * deck[2], part.OffsetZ + part.ScaleZ * deck[3] };
        }

        readonly System.Collections.Concurrent.ConcurrentDictionary<(int def, int variant), float[]> variantSeats = new System.Collections.Concurrent.ConcurrentDictionary<(int def, int variant), float[]>();

        public float[] SeatOf(int def, int variant)
        {
            var seat = seats[def];
            if (seat == null || !Plotted(def)) return seat;
            if (variantSeats.TryGetValue((def, variant), out var found)) return found;
            var part = lib.Objects[def].Parts[0];
            var box = Structures.Stand(Structures.Layout(part.Shape, ObjectMeshes.Key(lib.Objects[def].Id, 0, variant)));
            if (box != null)
            {
                float x0 = part.OffsetX + part.ScaleX * box[0], x1 = part.OffsetX + part.ScaleX * box[1], z0 = part.OffsetZ + part.ScaleZ * box[2], z1 = part.OffsetZ + part.ScaleZ * box[3];
                seat = new[] { 0.5f * (x0 + x1), 0.5f * (z0 + z1), x1, z1, x0, z1, x1, z0, x0, z0 };
            }
            return variantSeats[(def, variant)] = seat;
        }

        float[] StandBox(int def, int variant, float size)
        {
            var box = SeatBox(SeatOf(def, variant));
            if (IsRowHouse(def))
            {
                float[] roof = Eaves(def, variant);
                float inset = (Stabby.World.StreetKit.StandGapM + PadApronM) / size;
                int open = Structures.RowOpenSides(variant);
                if ((open & Structures.RowOpenWest) == 0) box[0] = roof[0] + inset;
                if ((open & Structures.RowOpenEast) == 0) box[1] = roof[1] - inset;
            }
            var deck = DeckBox(def, variant);
            if (deck == null) return box;
            float gap = (DeckGapM - PadApronM) / size;
            for (int k = 0; k < 4; k += 2)
            {
                box[k] = Math.Min(box[k], deck[k] - gap);
                box[k + 1] = Math.Max(box[k + 1], deck[k + 1] + gap);
            }
            return box;
        }

        FeatureEdit Stand(in ObjectInstance o)
        {
            RectUnder(o, StandBox(o.Def, o.Variant, o.Size), PadApronM, out var stand);
            return stand;
        }

        bool StandClear(PlotHost plan, in ObjectInstance o)
        {
            if (seats[o.Def] == null) return OffTerraces(plan, o.X, o.Z, footprint[o.Def] * o.Size);
            var stand = Stand(o);
            foreach (var e in plan.Terraces)
                if (RectGap(stand, e, PadWallM) < PadWallM) return false;
            foreach (var (x, z, r) in plan.Approaches)
                if (stand.PadGap(x, z, out _) < r) return false;
            return true;
        }

        StreetHouse House(int def, int variant, float size)
        {
            var part = lib.Objects[def].Parts[0];
            float[] roof = Eaves(def, variant), seat = seats[def] != null ? StandBox(def, variant, size) : roof;
            int open = 0;
            var layout = Structures.Layout(part.Shape, ObjectMeshes.Key(lib.Objects[def].Id, 0, variant));
            foreach (var h in layout.Portals)
                for (int side = 0; side < 4; side++)
                    if (h.Kind != Structures.PortalStair && ((h.Facing - 4 * side + 2) & 15) <= 4) open |= side == 0 ? StreetHouse.SideP : side == 1 ? StreetHouse.Front : side == 2 ? StreetHouse.SideN : StreetHouse.Back;
            return new StreetHouse
            {
                Def = def, Variant = variant, Size = size, Signs = Structures.HouseSignature(layout).Split('|'), Open = open == 0 ? StreetHouse.Front : open, Civic = part.Shape == ObjectPart.TownBuilding,
                Lo = roof[0] * size, Hi = roof[1] * size, FrontM = roof[3] * size, BackM = -roof[2] * size,
                StandLo = seat[0] * size - PadApronM, StandHi = seat[1] * size + PadApronM, StandFrontM = seat[3] * size + PadApronM, StandBackM = PadApronM - seat[2] * size,
            };
        }

        public StreetKit StreetKit(TownStreetPlan p, TownDef t, int landmark = 0)
        {
            int style = TownStyle(new TownPlan { X = p.X, Z = p.Z, People = TownPeople(landmark, p.X, p.Z) });
            SiteQuality(p.X, p.Z, 0, out int resource, out _, out _);
            var kit = new StreetKit { Fronts = t.Fronts.ToArray(), Waterside = t.Waterfront?.Front, LaneWidthM = t.LaneWidthM };
            var houses = new List<StreetHouse>();
            var civic = new List<StreetHouse>();
            var props = new List<StreetHouse>();
            kit.QuarterRoles = QuarterRoles(p, t);
            foreach (var s in t.Sites)
            {
                int d = lib.Objects.FindIndex(o => o.Id == s.ObjectId);
                if (d < 0) continue;
                var place = lib.Objects[d].Placement;
                int shape = lib.Objects[d].Parts[0].Shape;
                if (s.Place == TownSite.Market)
                {
                    int count = s.Min + (int)(new Rng(Rng.Mix(TownStreets.Key(w, landmark) ^ key[d])).NextU32() % (uint)(s.Max - s.Min + 1));
                    bool prop = shape != ObjectPart.Inn;
                    for (int k = 0; k < count; k++)
                    {
                        var h = House(d, prop ? k % lib.Objects[d].Variants : Structures.InnVariant(style, k), place.SizeMinM);
                        h.Civic = true;
                        h.Prop = prop;
                        h.Role = TownDistrict.Market;
                        (prop ? props : civic).Add(h);
                    }
                    continue;
                }
                if (!Plotted(d) || seats[d] == null) continue;
                if (s.Place == TownSite.Landmark && shape == ObjectPart.TownLandmark)
                    kit.Landmark = House(d, Structures.LandmarkVariant(Structures.LandmarkKindFor(resource, t.Tier), style), place.SizeMaxM);
                if (s.Place != TownSite.Lane) continue;
                if (shape == ObjectPart.House)
                    for (int k = 0; k < Structures.StyledHouses; k++) houses.Add(House(d, Structures.HouseVariant(style, k), place.SizeMaxM));
                if (shape != ObjectPart.TownBuilding) continue;
                var roles = TownRoles(new Rng(Rng.Mix(Rng.Stream(w.Config.Seed, "town-roles").NextU64() ^ (ulong)landmark)), t.Tier);
                if (Structures.RoleInTier(Structures.Smithy, t.Tier)) roles.Insert(0, Structures.Smithy);
                for (int i = 0; i < roles.Count && i < s.Max; i++) 
                {
                    var h = House(d, Structures.TownBuildingVariant(roles[i], style), place.SizeMaxM);
                    h.Role = QuarterFor(roles[i]);
                    civic.Add(h);
                }
            }
            kit.Houses = houses.ToArray();
            int rowed = lib.Objects.FindIndex(o => o.Id == "row-house");
            if (rowed >= 0 && seats[rowed] != null)
            {
                var row = new StreetHouse[Structures.RowLooks];
                for (int k = 0; k < row.Length; k++)
                {
                    int v = Structures.RowHouseVariant(style, k), open = Structures.RowOpenSides(v);
                    var h = row[k] = House(rowed, v, lib.Objects[rowed].Placement.SizeMaxM);
                    h.Open = StreetHouse.Front | ((open & Structures.RowOpenEast) != 0 ? StreetHouse.SideP : 0) | ((open & Structures.RowOpenWest) != 0 ? StreetHouse.SideN : 0);
                }
                kit.Rows = new[] { new RowSet(Array.FindAll(row, h => Structures.RowLook(h.Variant) < Structures.RowNarrow)), new RowSet(Array.FindAll(row, h => Structures.RowLook(h.Variant) >= Structures.RowNarrow)) };
            }
            civic.AddRange(props);
            kit.Civic = civic.ToArray();
            return kit;
        }

        static int QuarterFor(int role) => role == Structures.Smithy || role == Structures.Workshop ? TownDistrict.Craft : role == Structures.Shrine ? TownDistrict.Civic : role == Structures.Granary ? TownDistrict.Harbour : TownDistrict.Market;

        static int[] QuarterRoles(TownStreetPlan p, TownDef t)
        {
            int n = p.Quarters;
            if (n < 2) return Array.Empty<int>();
            float[] near = new float[n], rise = new float[n], shore = new float[n];
            var cells = new int[n];
            for (int c = 0; c < p.Quarter.Length; c++)
            {
                int q = p.Quarter[c];
                if (q < 0 || !p.Extent[c]) continue;
                float dx = p.OriginX + (c % p.Side + 0.5f) * p.CellM - p.X, dz = p.OriginZ + (c / p.Side + 0.5f) * p.CellM - p.Z;
                near[q] += (float)Math.Sqrt(dx * dx + dz * dz);
                rise[q] += p.Height[c];
                cells[q]++;
            }
            for (int s = 0; s < p.Streets; s++)
                for (int i = p.StreetStart[s]; i + 1 < p.StreetStart[s + 1]; i++)
                {
                    if (p.SegClass[i] != StreetClass.Waterside) continue;
                    int c = p.CellAt(0.5f * (p.Points[2 * i] + p.Points[2 * i + 2]), 0.5f * (p.Points[2 * i + 1] + p.Points[2 * i + 3]));
                    if (c >= 0 && p.Quarter[c] >= 0) shore[p.Quarter[c]] += p.SegmentM(i);
                }
            var roles = new int[n];
            int open = 0;
            for (int q = 0; q < n; q++)
            {
                roles[q] = TownDistrict.Residential;
                if (cells[q] == 0) { roles[q] = -1; continue; }
                near[q] /= cells[q];
                rise[q] /= cells[q];
                open++;
            }
            void Claim(int role, Func<int, float> cost)
            {
                if (open < 2 || !t.Districts.Exists(d => d.Role == role)) return;
                int best = -1;
                float low = float.MaxValue;
                for (int q = 0; q < n; q++)
                {
                    if (roles[q] != TownDistrict.Residential) continue;
                    float at = cost(q);
                    if (at < low) { low = at; best = q; }
                }
                if (best < 0) return;
                roles[best] = role;
                open--;
            }
            Claim(TownDistrict.Market, q => near[q]);
            Claim(TownDistrict.Harbour, q => shore[q] > 0f ? -shore[q] : float.MaxValue);
            Claim(TownDistrict.Craft, q => rise[q]);
            Claim(TownDistrict.Civic, q => -rise[q]);
            return roles;
        }

        static List<int> TownRoles(Rng rng, int tier)
        {
            var roles = new List<int>();
            for (int r = 1; r < Structures.Roles; r++) if (Structures.RoleInTier(r, tier)) roles.Add(r);
            for (int i = roles.Count - 1; i > 0; i--)
            {
                int j = (int)(rng.NextU32() % (uint)(i + 1));
                (roles[i], roles[j]) = (roles[j], roles[i]);
            }
            return roles;
        }
    }
}
