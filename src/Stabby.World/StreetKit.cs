using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class StreetHouse
    {
        public const int SideP = 1, SideN = 2, Front = 4, Back = 8;
        public int Def, Variant, Open;
        public float Size, Lo, Hi, FrontM, BackM, StandLo, StandHi, StandFrontM, StandBackM;
        public bool Civic;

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

    public sealed class StreetKit
    {
        public const float StandGapM = 0.5f * ObjectField.PadWallM + 0.05f, SlackM = 0.05f, RearM = 0.1f;
        public StreetHouse Landmark;
        public StreetHouse[] Houses = Array.Empty<StreetHouse>(), Civic = Array.Empty<StreetHouse>();
        public TownFront[] Fronts = Array.Empty<TownFront>();
        public TownFront? Waterside;
        public float LaneWidthM;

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
            var part = lib.Objects[def].Parts[0];
            box = new[] { float.MaxValue, float.MinValue, float.MaxValue, float.MinValue };
            foreach (var c in Structures.Layout(part.Shape, ObjectMeshes.Key(lib.Objects[def].Id, 0, variant)).Pieces)
                for (int k = 0; k < 4; k++)
                {
                    float hx = (k & 1) == 0 ? -0.5f * c.Sx : 0.5f * c.Sx, hz = k < 2 ? -0.5f * c.Sz : 0.5f * c.Sz;
                    float x = c.X + c.C * hx - c.S * hz, z = c.Z + c.S * hx + c.C * hz;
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

        FeatureEdit Stand(in ObjectInstance o)
        {
            RectUnder(o, SeatBox(seats[o.Def]), PadApronM, out var stand);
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
            float[] roof = Eaves(def, variant), seat = SeatBox(seats[def]);
            int open = 0;
            foreach (var h in Structures.Layout(part.Shape, ObjectMeshes.Key(lib.Objects[def].Id, 0, variant)).Portals)
                for (int side = 0; side < 4; side++)
                    if (((h.Facing - 4 * side + 2) & 15) <= 4) open |= side == 0 ? StreetHouse.SideP : side == 1 ? StreetHouse.Front : side == 2 ? StreetHouse.SideN : StreetHouse.Back;
            return new StreetHouse
            {
                Def = def, Variant = variant, Size = size, Open = open == 0 ? StreetHouse.Front : open, Civic = part.Shape == ObjectPart.TownBuilding,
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
            foreach (var s in t.Sites)
            {
                int d = lib.Objects.FindIndex(o => o.Id == s.ObjectId);
                if (d < 0 || !Plotted(d) || seats[d] == null) continue;
                var place = lib.Objects[d].Placement;
                int shape = lib.Objects[d].Parts[0].Shape;
                if (s.Place == TownSite.Landmark && shape == ObjectPart.TownLandmark)
                    for (float size = place.SizeMaxM; ; size -= 0.25f)
                    {
                        kit.Landmark = House(d, Structures.LandmarkVariant(Structures.LandmarkKindFor(resource, t.Tier), style), Math.Max(size, place.SizeMinM));
                        if (size <= place.SizeMinM || (kit.Landmark.WidthM(0f) <= TownPlots.FrontHiM && kit.DepthM(kit.Landmark, 0f) <= TownPlots.LandmarkDepthM)) break;
                    }
                if (s.Place != TownSite.Lane) continue;
                if (shape == ObjectPart.House)
                    for (int k = 0; k < Structures.StyledHouses; k++) houses.Add(House(d, Structures.HouseVariant(style, k), place.SizeMaxM));
                if (shape != ObjectPart.TownBuilding) continue;
                var roles = TownRoles(new Rng(Rng.Mix(Rng.Stream(w.Config.Seed, "street-roles").NextU64() ^ (ulong)landmark)), t.Tier);
                if (Structures.RoleInTier(Structures.Smithy, t.Tier)) roles.Insert(0, Structures.Smithy);
                for (int i = 0; i < roles.Count && i < s.Max; i++) civic.Add(House(d, Structures.TownBuildingVariant(roles[i], style), place.SizeMaxM));
            }
            kit.Houses = houses.ToArray();
            kit.Civic = civic.ToArray();
            return kit;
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
