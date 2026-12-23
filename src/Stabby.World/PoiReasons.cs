using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public static readonly string[] NeedNames = { "water", "coast", "summit", "ridge", "pass", "remote", "road", "woods", "fertile", "barren", "stone", "ore", "heat", "oldSite", "farShore", "highPoint" };
        public const int NeedWater = 0, NeedCoast = 1, NeedSummit = 2, NeedRidge = 3, NeedPass = 4, NeedRemote = 5, NeedRoad = 6, NeedWoods = 7, NeedFertile = 8, NeedBarren = 9, NeedStone = 10, NeedOre = 11, NeedHeat = 12, NeedOldSite = 13, NeedFarShore = 14, NeedHighPoint = 15;
        public const float NeedFloor = 0.3f, PoiRegionM = 3000f, PoiRegionCap = 4f, PoiKinShare = 0.5f, PoiFitShare = 0.02f;
        public const float NeedShapeM = 160f, NeedFlatM = 60f, NeedWaterNearM = 60f, NeedWaterFarM = 800f, NeedCoastNearM = 50f, NeedCoastFarM = 300f, NeedRoadNearM = 30f, NeedRoadFarM = 300f;
        public const float NeedRemoteNearM = 800f, NeedRemoteFarM = 3000f, NeedOldTownM = 800f, NeedOldTownFarM = 2000f, NeedMineM = 400f, NeedDryWaterM = 300f, NeedDryWaterFarM = 1200f;
        public const float NeedRiseMinM = 0f, NeedRiseM = 8f, NeedPassM = 8f, NeedFlatMinM = 2f, NeedFlatMaxM = 8f, NeedSoilThinM = 0.5f, NeedSoilDeepM = 2f, NeedHeatFull = 0.2f, NeedValleyLow = 0.3f, NeedValleyHigh = 0.8f;
        public const float NeedHighM = 600f, NeedHighMinM = 10f, NeedHighFullM = 60f;
        static readonly float[] StoneShare = { 1f, 0.9f, 0.7f, 0.6f, 0.1f };
        static readonly float[] ShapeX = { 1, -1, 0, 0, 0.70710678f, -0.70710678f, -0.70710678f, 0.70710678f };
        static readonly float[] ShapeZ = { 0, 0, 1, -1, 0.70710678f, -0.70710678f, 0.70710678f, -0.70710678f };
        float[] toWater, toSea, toRoad;

        void NeedFields()
        {
            if (toRoad != null) return;
            var roads = builder.Roads();
            townMines ??= MineMouths();
            int cells = n * n;
            var water = new bool[cells];
            var sea = new bool[cells];
            var road = new bool[cells];
            var hy = w.Water;
            for (int i = 0; i < cells; i++)
            {
                water[i] = !((hy?.RiverCells != null && hy.River(i)) || (hy?.LakeCells != null && hy.Lake(i) >= 0));
                sea[i] = !w.Sea[i];
                road[i] = true;
            }
            foreach (var s in roads)
            {
                var box = RoadBox(s);
                int x0 = Math.Max(0, (int)Math.Floor(box.X0 / cm)), x1 = Math.Min(n - 1, (int)Math.Ceiling(box.X1 / cm)), z1 = Math.Min(n - 1, (int)Math.Ceiling(box.Z1 / cm));
                for (int gz = Math.Max(0, (int)Math.Floor(box.Z0 / cm)); gz <= z1; gz++)
                    for (int gx = x0; gx <= x1; gx++) road[gz * n + gx] = false;
            }
            var a = WorldSketch.CoastDistance(n, water);
            var b = WorldSketch.CoastDistance(n, sea);
            var c = WorldSketch.CoastDistance(n, road);
            for (int i = 0; i < cells; i++) { a[i] *= cm; b[i] *= cm; c[i] *= cm; }
            toWater = a; toSea = b; toRoad = c;
        }

        public float NeedScore(int d, float x, float z)
        {
            var need = lib.Objects[d].Placement.Needs;
            if (need == null) return 1f;
            NeedFields();
            float sum = 0, weight = 0, summit = 0, ridge = 0, pass = 0;
            if (need[NeedSummit] > 0 || need[NeedRidge] > 0 || need[NeedPass] > 0 || need[NeedHighPoint] > 0) Shape(x, z, out summit, out ridge, out pass);
            int i = NeedCell(x, z);
            for (int k = 0; k < need.Length; k++)
            {
                if (!(need[k] > 0)) continue;
                float t = k == NeedSummit ? summit : k == NeedRidge ? ridge : k == NeedPass ? pass : k == NeedHighPoint ? summit * Prominence(x, z) * Need(NeedRemote, i, x, z) : Need(k, i, x, z);
                sum += need[k] * t; weight += need[k];
            }
            return weight > 0 ? sum / weight : 1f;
        }

        int NeedCell(float x, float z) => Math.Max(0, Math.Min(n - 1, (int)(z / cm))) * n + Math.Max(0, Math.Min(n - 1, (int)(x / cm)));

        float NeedTerm(int k, float x, float z)
        {
            if (k == NeedWater || k == NeedCoast || k == NeedRoad || k == NeedOldSite) NeedFields();
            return Need(k, NeedCell(x, z), x, z);
        }

        float Need(int k, int i, float x, float z)
        {
            var geo = GeoFields.Of(w);
            switch (k)
            {
                case NeedWater: return 1 - Grid.Smoothstep(NeedWaterNearM, NeedWaterFarM, toWater[i]);
                case NeedCoast: return 1 - Grid.Smoothstep(NeedCoastNearM, NeedCoastFarM, toSea[i]);
                case NeedRemote: return Grid.Smoothstep(NeedRemoteNearM, NeedRemoteFarM, TownGap(x, z));
                case NeedRoad: return 1 - Grid.Smoothstep(NeedRoadNearM, NeedRoadFarM, toRoad[i]);
                case NeedWoods: return Woods(x, z);
                case NeedFertile: return geo.Fertility[i];
                case NeedBarren: return 1 - geo.Fertility[i];
                case NeedStone: return StoneShare[geo.Rock[i]] * (1 - Grid.Smoothstep(NeedSoilThinM, NeedSoilDeepM, geo.SoilM[i]));
                case NeedOre: return geo.Ore(i);
                case NeedHeat: return Grid.Smoothstep(0f, NeedHeatFull, Hotspots.Heat(x, z));
                case NeedOldSite: return OldSite(i, x, z);
                case NeedFarShore: return Need(NeedCoast, i, x, z) * Need(NeedRemote, i, x, z);
            }
            return 0f;
        }

        float TownGap(float x, float z)
        {
            float best = float.MaxValue;
            foreach (var l in Towns)
            {
                float dx = l.X * cm - x, dz = l.Y * cm - z;
                best = Math.Min(best, dx * dx + dz * dz);
            }
            return best == float.MaxValue ? best : (float)Math.Sqrt(best);
        }

        float OldSite(int i, float x, float z)
        {
            float y0 = GroundAt(x, z), spread = 0;
            for (int k = 0; k < 8; k++)
            {
                float px = Math.Max(0, Math.Min(worldM - 1, x + ShapeX[k] * NeedFlatM)), pz = Math.Max(0, Math.Min(worldM - 1, z + ShapeZ[k] * NeedFlatM));
                spread = Math.Max(spread, Math.Abs(GroundAt(px, pz) - y0));
            }
            float settled = (1 - Grid.Smoothstep(NeedFlatMinM, NeedFlatMaxM, spread)) * (1 - Grid.Smoothstep(NeedWaterNearM, NeedWaterFarM, toWater[i]));
            float mine = 0;
            foreach (var (mx, mz, _, _) in townMines)
            {
                float dx = mx - x, dz = mz - z;
                if (dx * dx + dz * dz < NeedMineM * NeedMineM) { mine = 1; break; }
            }
            var s = w.Sketch ?? sketch;
            float dried = s?.Valley != null ? Grid.Smoothstep(NeedValleyLow, NeedValleyHigh, s.Valley[i]) * Grid.Smoothstep(NeedDryWaterM, NeedDryWaterFarM, toWater[i]) : 0f;
            return Math.Max(Math.Max(settled, mine), dried) * Grid.Smoothstep(NeedOldTownM, NeedOldTownFarM, TownGap(x, z));
        }

        float Prominence(float x, float z)
        {
            float ring = 0;
            for (int k = 0; k < 8; k++)
            {
                float px = Math.Max(0, Math.Min(worldM - 1, x + ShapeX[k] * NeedHighM)), pz = Math.Max(0, Math.Min(worldM - 1, z + ShapeZ[k] * NeedHighM));
                ring += GroundAt(px, pz);
            }
            return Grid.Smoothstep(NeedHighMinM, NeedHighFullM, GroundAt(x, z) - 0.125f * ring);
        }

        void Shape(float x, float z, out float summit, out float ridge, out float pass)
        {
            float y0 = GroundAt(x, z);
            var y = new float[8];
            for (int k = 0; k < 8; k++)
            {
                float px = Math.Max(0, Math.Min(worldM - 1, x + ShapeX[k] * NeedShapeM)), pz = Math.Max(0, Math.Min(worldM - 1, z + ShapeZ[k] * NeedShapeM));
                y[k] = GroundAt(px, pz);
            }
            float lo = float.MaxValue, hi = float.MinValue, saddle = float.MinValue;
            for (int p = 0; p < 4; p++)
            {
                float rise = y0 - 0.5f * (y[2 * p] + y[2 * p + 1]);
                int q = p ^ 1;
                float across = y0 - 0.5f * (y[2 * q] + y[2 * q + 1]);
                lo = Math.Min(lo, rise); hi = Math.Max(hi, rise);
                saddle = Math.Max(saddle, Math.Min(rise, -across));
            }
            summit = Grid.Smoothstep(NeedRiseMinM, NeedRiseM, lo);
            ridge = Grid.Smoothstep(NeedRiseMinM, NeedRiseM, hi);
            pass = Grid.Smoothstep(NeedRiseMinM, NeedPassM, saddle);
        }

        void PlaceByReason(int d, float step, List<DiscoveryTry[]> all, int from, int to, List<ObjectInstance> list)
        {
            var pl = lib.Objects[d].Placement;
            var cands = new List<DiscoveryTry>();
            int habitable = 0;
            for (int c = from; c < to; c++)
            {
                bool any = false;
                foreach (var t in all[c])
                    if (t.Pass && t.Need >= NeedFloor) { cands.Add(t); any = true; }
                if (any) habitable++;
            }
            int budget = (int)Math.Round(pl.Chance * habitable);
            if (budget == 0) return;
            var order = new int[cands.Count];
            var key = new float[cands.Count];
            for (int c = 0; c < order.Length; c++) { order[c] = c; key[c] = cands[c].Need + PoiFitShare * Math.Max(-1f, Math.Min(1f, cands[c].Fit)); }
            Array.Sort(order, (a, b) => key[a] != key[b] ? key[b].CompareTo(key[a]) : a.CompareTo(b));
            int regions = Math.Max(1, (int)(worldM / PoiRegionM));
            float regionM = worldM / regions;
            int cap = Math.Max(2, (int)Math.Ceiling(PoiRegionCap * budget / (float)(regions * regions)));
            var held = new int[regions * regions];
            var kin = new List<ObjectInstance>();
            float gap = PoiKinShare * step;
            foreach (int c in order)
            {
                if (kin.Count >= budget) break;
                var t = cands[c];
                int r = Math.Min(regions - 1, (int)(t.Z / regionM)) * regions + Math.Min(regions - 1, (int)(t.X / regionM));
                if (held[r] >= cap) continue;
                bool near = false;
                foreach (var o in kin)
                    if ((o.X - t.X) * (o.X - t.X) + (o.Z - t.Z) * (o.Z - t.Z) < gap * gap) { near = true; break; }
                if (near || !ApartFromOthers(d, t.X, t.Z, list)) continue;
                held[r]++;
                kin.Add(t.O);
                list.Add(t.O);
            }
        }
    }
}
