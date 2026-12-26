using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public struct TownSpot
    {
        public int Landmark, Town, Hub;
        public float X, Z, Radius;
    }

    public sealed partial class ObjectField
    {
        const float TownCoreWidths = 3f;

        static float TownCoreM(TownDef t) => TownCoreWidths * t.LaneWidthM;

        List<TownSpot> SiteTowns(List<LandmarkSketch> marks)
        {
            var hub = new int[marks.Count];
            var order = new List<(int q, int k)>();
            for (int k = 0; k < marks.Count; k++)
            {
                int near = 0;
                for (int j = 0; j < marks.Count; j++)
                {
                    float dx = (marks[j].X - marks[k].X) * cm, dz = (marks[j].Y - marks[k].Y) * cm;
                    if (j != k && dx * dx + dz * dz < TownHubM * TownHubM) near++;
                }
                hub[k] = near >= 2 ? 1 : 0;
                order.Add((SiteQuality(marks[k].X * cm, marks[k].Y * cm) + hub[k], k));
            }
            order.Sort((a, b) => a.q != b.q ? b.q.CompareTo(a.q) : a.k.CompareTo(b.k));
            var tiers = new List<int>();
            for (int ti = 0; ti < lib.Towns.Count; ti++) tiers.Add(ti);
            tiers.Sort((a, b) => lib.Towns[a].Tier != lib.Towns[b].Tier ? lib.Towns[b].Tier.CompareTo(lib.Towns[a].Tier) : a.CompareTo(b));
            var used = new int[lib.Towns.Count];
            var placed = new List<TownSpot>();
            foreach (var (_, k) in order)
            {
                Fallbacks.Enter("towns/site");
                float slope = TerraceSlope(k), x = marks[k].X * cm, z = marks[k].Y * cm;
                ulong key = TownStreets.Key(w, k);
                bool found = SiteTown(k, x, z, hub[k], marks.Count, tiers, used, key, placed, slope, out var spot);
                if (!found && slope > 0f) found = SiteTown(k, x, z, hub[k], marks.Count, tiers, used, key, placed, 0f, out spot);
                Fallbacks.Leave("towns/site");
                if (!found) continue;
                used[spot.Town]++;
                placed.Add(spot);
            }
            return placed;
        }

        bool SiteTown(int landmark, float lx, float lz, int hub, int count, List<int> tiers, int[] used, ulong key, List<TownSpot> placed, float slope, out TownSpot spot)
        {
            var rng = new Rng(Rng.Mix(key ^ 0x7D5C1B6E2F9A4833UL));
            var offsets = new List<(float x, float z)>();
            for (int k = 0; k <= TownTries; k++)
            {
                float ox = rng.Range(-1f, 1f), oz = rng.Range(-1f, 1f);
                if (k > 0 && ox * ox + oz * oz > 1) continue;
                offsets.Add(k == 0 ? (0f, 0f) : (ox, oz));
            }
            spot = default;
            var quality = new Dictionary<(float, float), int>();
            for (int at = 0; at < tiers.Count; at++)
            {
                int ti = tiers[at];
                var t = lib.Towns[ti];
                if (used[ti] >= Math.Max(1, (int)Math.Round(t.Share * count))) continue;
                float radius = TownStreets.NominalM(t.Buildings);
                var spots = new List<(float score, int k)>();
                var places = new List<(float x, float z)>();
                foreach (var o in offsets) places.Add((lx + o.x * t.SeekM, lz + o.z * t.SeekM));
                foreach (var (sx, sz, sr, _) in Wells())
                {
                    float dx = lx - sx, dz = lz - sz, reach = sr + TownCoreM(t) + 2 * FootClearM;
                    if (dx * dx + dz * dz > t.SeekM * t.SeekM || reach >= radius) continue;
                    for (int k = 0; k < TownRing; k++)
                    {
                        FanDir(k, 0.70710678f, out float ux, out float uz);
                        places.Add((sx + ux * reach, sz + uz * reach));
                    }
                }
                for (int k = 0; k < places.Count; k++)
                {
                    float score = TownScore(t, places[k].x, places[k].z, radius, placed, slope);
                    if (score < float.MaxValue) spots.Add((k >= offsets.Count ? score - WellPullM : score, k));
                }
                Fallbacks.Add(Fallbacks.TownScored, places.Count);
                spots.Sort((a, b) => a.score != b.score ? a.score.CompareTo(b.score) : a.k.CompareTo(b.k));
                float wanted = t.Buildings * TownStreets.LotM2, most = TownMinMembers * TownStreets.LotM2;
                bool last = at == tiers.Count - 1, found = false;
                int tried = 0;
                for (int j = 0; j < spots.Count && tried < TownSpots; j++)
                {
                    var (x, z) = places[spots[j].k];
                    if (t.Quality > 0)
                    {
                        if (!quality.TryGetValue((x, z), out int q)) quality[(x, z)] = q = SiteQuality(x, z) + hub;
                        if (q < t.Quality) continue;
                    }
                    tried++;
                    var ground = TownStreets.Reach(w, detail, Rivers, key, x, z, t.Buildings, null, keeps: StreetKeeps(t, x, z, TownStreets.HalfM(t.Buildings)));
                    float land = ground.Open ? ground.ReachedM2 : 0f;
                    if (land < wanted && !(last && land >= most)) continue;
                    spot = new TownSpot { Landmark = landmark, Town = ti, Hub = hub, X = x, Z = z, Radius = radius };
                    found = true;
                    if (land >= wanted) break;
                    most = land + 1f;
                }
                Fallbacks.Add(Fallbacks.TownLaid, tried);
                Fallbacks.Add(Fallbacks.TownShort, !found && tried > 0);
                Fallbacks.Add(Fallbacks.TownSpots, !found && tried >= TownSpots);
                Fallbacks.Add(Fallbacks.TownTries, !found && tried < TownSpots);
                if (found) return true;
            }
            return false;
        }

        float[] ArrivalsOf(List<TownSpot> spots, int at)
        {
            var ways = new List<(int landmark, float x, float z)>();
            var me = spots[at];
            float Far2(int a, int b) => (spots[a].X - spots[b].X) * (spots[a].X - spots[b].X) + (spots[a].Z - spots[b].Z) * (spots[a].Z - spots[b].Z);
            bool Picks(int a, int b)
            {
                float d2 = Far2(a, b);
                if (d2 >= RoadReachM * RoadReachM) return false;
                int nearer = 0;
                for (int c = 0; c < spots.Count; c++)
                    if (c != a && c != b && (Far2(a, c) < d2 || Far2(a, c) == d2 && spots[c].Landmark < spots[b].Landmark)) nearer++;
                return nearer < RoadLinks;
            }
            for (int b = 0; b < spots.Count; b++)
            {
                if (b == at || !Picks(at, b) && !Picks(b, at)) continue;
                float l = (float)Math.Sqrt(Far2(at, b));
                ways.Add((spots[b].Landmark, (spots[b].X - me.X) / l, (spots[b].Z - me.Z) / l));
            }
            ways.Sort((a, b) => a.landmark.CompareTo(b.landmark));
            var found = new List<float>();
            foreach (var (_, x, z) in ways) { found.Add(x); found.Add(z); }
            if (ways.Count > 0) return found.ToArray();
            int way = (int)(new Rng(Rng.Mix(TownStreets.Key(w, me.Landmark) ^ 0x3C79AC492BA7B653UL)).NextU32() % (uint)TownRing);
            for (int k = 0; k <= TownRing / 2; k += TownRing / 2)
            {
                FanDir(way + k, 0.70710678f, out float ux, out float uz);
                found.Add(ux); found.Add(uz);
            }
            return found.ToArray();
        }

        float TownScore(TownDef t, float x, float z, float radius, List<TownSpot> placed, float slope)
        {
            float band = TownStreets.BandM(t.Buildings);
            if (x - band < 0 || z - band < 0 || x + band >= worldM || z + band >= worldM) return float.MaxValue;
            foreach (var p in placed)
            {
                float dx = p.X - x, dz = p.Z - z, g = p.Radius + radius + TownSpaceM;
                if (dx * dx + dz * dz < g * g) return float.MaxValue;
            }
            int b = w.Biome[Cell(z) * n + Cell(x)];
            if (b < 0 || !t.Biomes.Contains(w.BiomeIds[b])) return float.MaxValue;
            if (detail.DuneNear(x - radius, z - radius, x + radius, z + radius)) return float.MaxValue;
            if (Volcanoes.Near(Cones, x, z) < radius) return float.MaxValue;
            var moraines = MoraineShapes;
            if (moraines != null)
                foreach (var m in moraines)
                    if (Glacial.CrestGap(m, x, z) < radius + m.W) return float.MaxValue;
            float y0 = GroundAt(detail, cm, x, z), lo = y0, hi = y0, core = TownCoreM(t) + FootClearM;
            for (int ring = 1; ring <= 2; ring++)
                for (int k = 0; k < TownRing; k++)
                {
                    FanDir(k, 0.70710678f, out float ux, out float uz);
                    float rx = x + ux * radius * ring * 0.5f, rz = z + uz * radius * ring * 0.5f;
                    int i = Cell(rz) * n + Cell(rx);
                    if (w.Sea[i] || w.Water.Lake(i) >= 0)
                    {
                        if (ring == 1) return float.MaxValue;
                        continue;
                    }
                    if (w.Biome[i] < 0 || !t.Biomes.Contains(w.BiomeIds[w.Biome[i]])) return float.MaxValue;
                    if (ring > 1) continue;
                    float g = GroundAt(detail, cm, rx, rz);
                    lo = Math.Min(lo, g); hi = Math.Max(hi, g);
                }
            for (int p = 0; p < Rivers.Count; p++)
            {
                float d = Rivers.Distance(p, x, z) - core;
                if (d < Rivers.Half[p] + RiverClearM || (d < 2 * Rivers.Half[p] + BankReachM && lo < Rivers.Surface[p] + ShoreClearM)) return float.MaxValue;
            }
            float water = TownWater(x, z, t.WaterM);
            if (water > t.WaterM) return float.MaxValue;
            foreach (var f in edits)
            {
                if (f.Shape == FeatureEdit.Vault || f.Link) continue;
                if (f.FootGap(x, z) < (f.Footprinted ? core : radius)) return float.MaxValue;
            }
            if (KeepGap(x, z) < core) return float.MaxValue;
            if (NaturalFindGap(x, z) < band + GardenReachM) return float.MaxValue;
            return Math.Abs(hi - lo - slope * radius) + 0.02f * water;
        }
    }
}
