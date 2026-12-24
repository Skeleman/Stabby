using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class VolcanoSketch
    {
        public float X, Z, Ro, R, Rc, Rf, A, H, Base, RimLow, Lx, Lz, Drop, Fill;
        public uint Seed;
        public bool Breached, Active;
    }

    public static class Volcanoes
    {
        public const float MinRoM = 235f, MaxRoM = 250f, MinCrater = 0.26f, MaxCrater = 0.31f, FloorShare = 0.62f, ApronShare = 0.3f, A0 = 0.8f, Slope = 0.62f;
        public const float OutlineShare = 0.04f, CraterNoise = 0.04f, RimNoiseM = 1.5f, ReliefShare = 1f, RimSlackM = 0.3f;
        public const float MinDrop = 0.12f, MaxDrop = 0.2f, MinBreachDrop = 0.3f, MaxBreachDrop = 0.4f, BreachChance = 0.35f, ActiveChance = 0.5f;
        public const float MinLavaFill = 0.5f, MaxLavaFill = 0.85f, MinWaterFill = 0.3f, MaxWaterFill = 0.7f;
        public const float GapM = 3000f, LandmarkGapM = 1200f, RoadGapM = 500f, CoastPadM = 300f, RiverPadM = 300f, MesaPadM = 200f, SampleM = 20f;
        public const float CarveShare = 0.85f, CarveRound = 1.5f, CarveTaper = -1.4f, CarveP = -0.15f, CarveN = 0.3f, MinDepthM = 4f, MaxDepthM = 10f, RingPadM = 2f, TopPadM = 2f;
        public const float NoneChance = 0.3f, OneChance = 0.75f, RainPadMm = 120f;
        public const float BigMinRoM = 600f, BigMaxRoM = 1300f, StratoSearchM = 4000f, SpineJitterM = 250f, IslandSearchM = 400f, IslandPadM = 150f, MaxCarveM = 60f, CinderReachM = 6000f, CraterSearch = 1.5f, MinCraterM = 4f, MinPoolM = 12f, KeptShare = 0.5f, MinBigRiseM = 90f, MinSmallRiseM = 25f;
        public const int BigTries = 400, MaxClosed = 2, Tries = 1500, RingDirs = 48, ReachPasses = 4;
        const ulong CraterTag = 0xC4A7E5D1B3F29A61UL;

        public static void Place(WorldConfig c, WorldSketch s, bool[] sea, float[] h, Func<float[], ClimateField> weather, IReadOnlyList<BiomeDef> biomes)
        {
            PlaceBig(c, s, sea, h);
            PlaceSmall(c, s, sea, h, weather, biomes);
        }

        static void PlaceBig(WorldConfig c, WorldSketch s, bool[] sea, float[] h)
        {
            int n = c.Size;
            float cm = c.CellMeters;
            var v = new float[12];
            ulong bigSeed = Rng.Stream(c.Seed, "stratovolcanoes").NextU64();
            var spine = new List<float>();
            for (int k = 0; k < s.Hotspots.Count; k++)
            {
                var spot = s.Hotspots[k];
                if (spot.Kind == HotspotSketch.Plume) continue;
                bool island = spot.Kind == HotspotSketch.Ocean;
                float reach = island ? IslandSearchM : SpineJitterM;
                spine.Clear();
                if (!island) Spine(s, spot, cm, spine);
                for (int t = 0; t < BigTries; t++)
                {
                    var r = new Rng(Rng.Mix(bigSeed + (ulong)(k * BigTries + t)));
                    for (int q = 0; q < v.Length; q++) v[q] = r.NextFloat();
                    if (island) v[2] = 1f - (float)t / BigTries;
                    float px = spot.X * cm, pz = spot.Y * cm;
                    if (spine.Count > 0)
                    {
                        int j = Math.Min(spine.Count / 2 - 1, (int)(v[11] * (spine.Count / 2)));
                        px = spine[2 * j]; pz = spine[2 * j + 1];
                    }
                    var b = Shape(px + (2f * v[0] - 1f) * reach, pz + (2f * v[1] - 1f) * reach, v, BigMinRoM, BigMaxRoM);
                    if (!Site(c, s, sea, h, null, b, island ? IslandPadM : CoastPadM)) continue;
                    s.Volcanoes.Add(b);
                    break;
                }
            }
        }

        static void PlaceSmall(WorldConfig c, WorldSketch s, bool[] sea, float[] h, Func<float[], ClimateField> weather, IReadOnlyList<BiomeDef> biomes)
        {
            var root = Rng.Stream(c.Seed, "volcanoes");
            ulong baseSeed = root.NextU64();
            float roll = root.NextFloat();
            int count = roll < NoneChance ? 0 : roll < OneChance ? 1 : 2;
            if (count == 0 || biomes == null) return;
            int n = c.Size;
            float cm = c.CellMeters;
            var v = new float[12];
            var open = OpenCells(c, s, sea, h, weather(h), biomes);
            var coned = new float[h.Length];
            int edge = (int)Math.Ceiling((MaxRoM + CoastPadM) / cm) + 1;
            float near = CinderReachM / cm;
            var cells = new List<int>();
            for (int y = edge; y < n - edge; y++)
                for (int x = edge; x < n - edge; x++)
                {
                    int i = y * n + x;
                    if (sea[i] || h[i] <= 0f || !open[i]) continue;
                    foreach (var spot in s.Hotspots)
                        if (spot.Kind != HotspotSketch.Ocean && (spot.X - x) * (spot.X - x) + (spot.Y - y) * (spot.Y - y) <= near * near) { cells.Add(i); break; }
                }
            if (cells.Count == 0) return;
            for (int k = 0; k < count; k++)
                for (int t = 0; t < Tries; t++)
                {
                    var r = new Rng(Rng.Mix(baseSeed + (ulong)(k * Tries + t)));
                    for (int q = 0; q < v.Length; q++) v[q] = r.NextFloat();
                    int cell = cells[Math.Min(cells.Count - 1, (int)(v[0] * cells.Count))];
                    var b = Shape((cell % n + v[1] - 0.5f) * cm, (cell / n + v[11] - 0.5f) * cm, v, MinRoM, MaxRoM);
                    if (!Site(c, s, sea, h, open, b, CoastPadM)) continue;
                    Fallbacks.Enter("volcanoes stay open");
                    bool stays = StaysOpen(c, s, sea, h, coned, weather, biomes, b);
                    Fallbacks.Leave("volcanoes stay open");
                    if (!stays) continue;
                    s.Volcanoes.Add(b);
                    break;
                }
        }

        public static bool Big(VolcanoSketch v) => v.Ro > MaxRoM;

        static void Spine(WorldSketch s, HotspotSketch spot, float cm, List<float> spine)
        {
            float reach = StratoSearchM / cm;
            foreach (var r in s.Ranges)
            {
                bool own = false;
                for (int i = 0; i < r.X.Length; i++) own |= r.X[i] == spot.X && r.Y[i] == spot.Y;
                if (!own) continue;
                for (int i = 0; i < r.X.Length; i++)
                {
                    float dx = r.X[i] - spot.X, dy = r.Y[i] - spot.Y;
                    if (dx * dx + dy * dy > reach * reach) continue;
                    if (i + 1 < r.X.Length) { spine.Add((r.X[i] + r.X[i + 1]) * 0.5f * cm); spine.Add((r.Y[i] + r.Y[i + 1]) * 0.5f * cm); }
                    spine.Add(r.X[i] * cm); spine.Add(r.Y[i] * cm);
                }
                return;
            }
        }

        static float Mix(float a, float b, float t) => a + (b - a) * t;

        static VolcanoSketch Shape(float x, float z, float[] v, float minRo, float maxRo)
        {
            float ro = Mix(minRo, maxRo, v[2]), rc = Mix(MinCrater, MaxCrater, v[3]) * ro;
            float rr = (ro / (1f + OutlineShare) + ApronShare * rc) / (1f + ApronShare);
            bool breached = v[4] < BreachChance;
            float lx = 2f * v[6] - 1f, lz = 2f * v[7] - 1f, l = (float)Math.Sqrt(lx * lx + lz * lz);
            if (l < 0.2f) { lx = 1f; lz = 0f; } else { lx /= l; lz /= l; }
            bool active = v[8] < ActiveChance;
            float lmin = rr * (1f - OutlineShare) - rc * (1f + CraterNoise);
            return new VolcanoSketch
            {
                X = x, Z = z, Ro = ro, R = rr, Rc = rc, Rf = FloorShare * rc, A = ApronShare * (rr - rc), H = Slope * lmin / (2f - A0) - RimNoiseM,
                Lx = lx, Lz = lz, Breached = breached, Drop = breached ? Mix(MinBreachDrop, MaxBreachDrop, v[5]) : Mix(MinDrop, MaxDrop, v[5]),
                Active = active, Fill = active ? Mix(MinLavaFill, MaxLavaFill, v[9]) : Mix(MinWaterFill, MaxWaterFill, v[9]),
                Seed = (uint)(v[10] * 16777216f) * 0x9E3779B1u + 0x7F4A7C15u,
            };
        }

        public static void Ring(int k, int count, out float ux, out float uz)
        {
            float s = 8f * k / count;
            int side = (int)(s / 2f);
            float f = s - 2f * side - 1f;
            ux = side == 0 ? 1f : side == 1 ? -f : side == 2 ? -1f : f;
            uz = side == 0 ? f : side == 1 ? 1f : side == 2 ? -f : -1f;
            float l = (float)Math.Sqrt(ux * ux + uz * uz);
            ux /= l; uz /= l;
        }

        static bool[] OpenCells(WorldConfig c, WorldSketch s, bool[] sea, float[] h, ClimateField climate, IReadOnlyList<BiomeDef> biomes)
        {
            float inf = float.PositiveInfinity;
            var biome = new int[h.Length];
            for (int i = 0; i < h.Length; i++)
            {
                if (sea[i]) { biome[i] = -1; continue; }
                int dry = Stabby.World.Biomes.Pick(biomes, climate.TemperatureC[i], climate.PrecipitationMm[i], h[i], inf, inf, inf);
                int wet = Stabby.World.Biomes.Pick(biomes, climate.TemperatureC[i], climate.PrecipitationMm[i] + RainPadMm, h[i], inf, inf, inf);
                biome[i] = Listed(biomes, dry) && Listed(biomes, wet) ? dry : -1;
            }
            Stabby.World.Biomes.ApplyRegions(c, biomes, s, sea, biome);
            var open = new bool[h.Length];
            for (int i = 0; i < h.Length; i++) open[i] = Listed(biomes, biome[i]);
            return open;
        }

        static bool StaysOpen(WorldConfig c, WorldSketch s, bool[] sea, float[] h, float[] coned, Func<float[], ClimateField> weather, IReadOnlyList<BiomeDef> biomes, VolcanoSketch b)
        {
            int n = c.Size, cx = (int)Math.Round(b.X / c.CellMeters), cy = (int)Math.Round(b.Z / c.CellMeters), rr = (int)Math.Ceiling(b.Ro / c.CellMeters), cells = 0, kept = 0;
            float pile = Eruptions.SmallVolume * b.H;
            Array.Copy(h, coned, h.Length);
            for (int dy = -rr; dy <= rr; dy++)
                for (int dx = -rr; dx <= rr; dx++)
                {
                    float d = (float)Math.Sqrt(dx * dx + dy * dy) * c.CellMeters;
                    if (d < b.Ro) coned[(cy + dy) * n + cx + dx] += pile * (1f - d / b.Ro);
                }
            var open = OpenCells(c, s, sea, coned, weather(coned), biomes);
            for (int dy = -rr; dy <= rr; dy++)
                for (int dx = -rr; dx <= rr; dx++)
                {
                    if ((dx * dx + dy * dy) * c.CellMeters * c.CellMeters > b.Ro * b.Ro) continue;
                    cells++;
                    if (open[(cy + dy) * n + cx + dx]) kept++;
                }
            return kept >= WorldChecks.VolcanoBiomeShare * cells;
        }

        static bool Listed(IReadOnlyList<BiomeDef> biomes, int b) => b >= 0 && Biomes.Has(biomes[b], Biomes.Volcano);

        static bool OpenAt(WorldConfig c, bool[] open, float x, float z)
        {
            int n = c.Size, i = Math.Min(n - 1, Math.Max(0, (int)Math.Round(z / c.CellMeters))) * n + Math.Min(n - 1, Math.Max(0, (int)Math.Round(x / c.CellMeters)));
            return open[i];
        }

        public static float SegmentGap(float x, float z, float ax, float az, float bx, float bz)
        {
            float vx = bx - ax, vz = bz - az, l2 = vx * vx + vz * vz, t = l2 > 0f ? Math.Max(0f, Math.Min(1f, ((x - ax) * vx + (z - az) * vz) / l2)) : 0f;
            float dx = x - ax - t * vx, dz = z - az - t * vz;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        static bool Site(WorldConfig c, WorldSketch s, bool[] sea, float[] h, bool[] open, VolcanoSketch b, float pad)
        {
            bool big = open == null;
            int n = c.Size;
            float cm = c.CellMeters;
            int cx = (int)Math.Round(b.X / cm), cy = (int)Math.Round(b.Z / cm);
            int coast = (int)Math.Ceiling((pad + b.Ro) / cm);
            if (cx - coast < 1 || cy - coast < 1 || cx + coast >= n - 1 || cy + coast >= n - 1 || sea[cy * n + cx]) return false;
            if (!big)
            {
                if (!OpenAt(c, open, b.X, b.Z)) return false;
                int closed = 0;
                for (int k = 0; k < 8; k++)
                {
                    Ring(k, 8, out float ux, out float uz);
                    if (!OpenAt(c, open, b.X + ux * b.Ro, b.Z + uz * b.Ro)) closed++;
                }
                if (closed > MaxClosed) return false;
            }
            float landmarkGap = big ? Math.Max(LandmarkGapM, b.Ro + RoadGapM) : LandmarkGapM;
            foreach (var l in s.Landmarks)
            {
                float dx = l.X * cm - b.X, dz = l.Y * cm - b.Z;
                if (dx * dx + dz * dz < landmarkGap * landmarkGap) return false;
            }
            for (int p = 0; p < s.Landmarks.Count; p++)
                for (int q = p + 1; q < s.Landmarks.Count; q++)
                {
                    float ax = s.Landmarks[p].X * cm, az = s.Landmarks[p].Y * cm, bx = s.Landmarks[q].X * cm, bz = s.Landmarks[q].Y * cm;
                    if ((ax - bx) * (ax - bx) + (az - bz) * (az - bz) > ObjectField.RoadReachM * ObjectField.RoadReachM) continue;
                    if (SegmentGap(b.X, b.Z, ax, az, bx, bz) < b.Ro + RoadGapM) return false;
                }
            foreach (var m in s.Mesas)
            {
                float dx = m.X - b.X, dz = m.Z - b.Z, gap = b.Ro + Mesas.Reach(m, m.Top - m.Base) + MesaPadM;
                if (dx * dx + dz * dz < gap * gap) return false;
            }
            foreach (var o in s.Volcanoes)
            {
                float gap = Math.Max(GapM, o.Ro + b.Ro + MesaPadM);
                if ((o.X - b.X) * (o.X - b.X) + (o.Z - b.Z) * (o.Z - b.Z) < gap * gap) return false;
            }
            foreach (var lake in s.Lakes)
                if (lake.Gap(cx, cy, 1) < (b.Ro + RiverPadM) / cm) return false;
            int step = Math.Max(1, coast / 24);
            for (int dy = -coast; dy <= coast; dy += step)
                for (int dx = -coast; dx <= coast; dx += step)
                    if (dx * dx + dy * dy <= coast * coast && sea[(cy + dy) * n + cx + dx]) return false;
            int rr = (int)Math.Ceiling(b.Ro / cm);
            for (int dy = -rr; dy <= rr; dy++)
                for (int dx = -rr; dx <= rr; dx++)
                {
                    if (dx * dx + dy * dy > rr * rr) continue;
                    int i = (cy + dy) * n + cx + dx;
                    if (s.Beach[i] > 0f && s.Coast[i] * cm < c.BeachMeters) return false;
                    if (s.Landmark[i] || (!big && (s.Cliff[i] > 0f || s.Valley[i] > Mesas.ValleyMax))) return false;
                }
            return true;
        }

        public static bool HasCrater(VolcanoSketch v) => v.Rf > 0f;

        public static bool HasPool(GeneratedWorld w, VolcanoSketch v)
        {
            float cm = w.Config.CellMeters;
            return HasCrater(v) && (v.Active || w.Water == null || w.Water.Lake((int)Math.Round(v.Z / cm) * w.Config.Size + (int)Math.Round(v.X / cm)) < 0);
        }

        static bool Kept(WorldConfig c, VolcanoSketch v, float[] h, Eruptions eruptions)
        {
            int n = c.Size, cx = (int)Math.Round(v.X / c.CellMeters), cy = (int)Math.Round(v.Z / c.CellMeters), rr = (int)Math.Ceiling(v.Ro / c.CellMeters), all = 0, kept = 0;
            for (int y = Math.Max(0, cy - rr); y <= Math.Min(n - 1, cy + rr); y++)
                for (int x = Math.Max(0, cx - rr); x <= Math.Min(n - 1, cx + rr); x++)
                {
                    if (((x - cx) * (x - cx) + (y - cy) * (y - cy)) * c.CellMeters * c.CellMeters > v.Ro * v.Ro) continue;
                    all++;
                    if (eruptions.KindAt(y * n + x, h[y * n + x]) != EruptionLayers.None) kept++;
                }
            return kept >= KeptShare * all;
        }

        public static bool[] Measure(WorldConfig c, WorldSketch s, float[] h, Eruptions eruptions)
        {
            var heap = new MinHeap();
            var open = new bool[h.Length];
            s.Volcanoes.RemoveAll(v => !Kept(c, v, h, eruptions) || !Measure(c, v, h, heap, open));
            return open;
        }

        static bool Measure(WorldConfig c, VolcanoSketch v, float[] h, MinHeap heap, bool[] open)
        {
            int n = c.Size;
            float cm = c.CellMeters, around = 0f, top = float.MinValue, search = CraterSearch * v.Rc;
            int cx = (int)Math.Round(v.X / cm), cy = (int)Math.Round(v.Z / cm), rr = (int)Math.Ceiling(search / cm);
            for (int k = 0; k < RingDirs; k++)
            {
                Ring(k, RingDirs, out float ux, out float uz);
                around += h[Math.Min(n - 1, Math.Max(0, (int)Math.Round((v.Z + uz * v.Ro) / cm))) * n + Math.Min(n - 1, Math.Max(0, (int)Math.Round((v.X + ux * v.Ro) / cm)))] / RingDirs;
            }
            for (int dy = -rr; dy <= rr; dy++)
                for (int dx = -rr; dx <= rr; dx++)
                {
                    int x = cx + dx, y = cy + dy;
                    if (x < 1 || y < 1 || x >= n - 1 || y >= n - 1 || (dx * dx + dy * dy) * cm * cm > search * search) continue;
                    top = Math.Max(top, h[y * n + x]);
                }
            v.Base = around; v.H = top - around; v.Rf = 0f; v.RimLow = top;
            if (v.H < (Big(v) ? MinBigRiseM : MinSmallRiseM)) return false;
            var pool = Basin(n, (int)Math.Ceiling((search + v.Rc) / cm), cx, cy, 0.5f * search / cm, h, heap, out float level);
            if (pool.Count == 0) return true;
            int low = pool[0];
            foreach (int i in pool) if (h[i] < h[low]) low = i;
            if (level - h[low] < MinCraterM) return true;
            var inside = new HashSet<int>(pool);
            var rim = new List<int>();
            foreach (int i in pool)
                for (int k = 0; k < 8; k += 2)
                    if (!inside.Contains(i + Grid.DY[k] * n + Grid.DX[k])) { rim.Add(i); break; }
            float best = 0f, far = 0f;
            int at = low;
            foreach (int i in pool)
            {
                float gap = float.MaxValue;
                foreach (int b in rim) gap = Math.Min(gap, Gap(n, i, b));
                if (gap > best) { best = gap; at = i; }
            }
            foreach (int b in rim) far = Math.Max(far, Gap(n, at, b));
            if ((float)Math.Sqrt(best) * cm < MinPoolM) return true;
            v.X = at % n * cm; v.Z = at / n * cm;
            v.Rc = ((float)Math.Sqrt(far) + 1f) * cm; v.Rf = Math.Min(v.Rc, (float)Math.Sqrt(best) * cm);
            v.RimLow = level - RimSlackM;
            if (v.Active) foreach (int i in inside) open[i] = true;
            return true;
        }

        static List<int> Basin(int n, int r, int cx, int cy, float near, float[] h, MinHeap heap, out float level)
        {
            int w = 2 * r + 3;
            var fill = new float[w * w];
            heap.Clear();
            for (int j = 0; j < w * w; j++)
            {
                int dx = j % w - r - 1, dy = j / w - r - 1, x = cx + dx, y = cy + dy;
                fill[j] = float.MaxValue;
                if (dx * dx + dy * dy <= r * r && x > 0 && y > 0 && x < n - 1 && y < n - 1) continue;
                fill[j] = x < 0 || y < 0 || x >= n || y >= n ? float.MinValue : h[y * n + x];
                heap.Push(fill[j], j);
            }
            while (heap.Count > 0)
            {
                int j = heap.Pop(out float z);
                for (int k = 0; k < 8; k++)
                {
                    int ax = j % w + Grid.DX[k], ay = j / w + Grid.DY[k], a = ay * w + ax;
                    if (ax < 0 || ay < 0 || ax >= w || ay >= w || fill[a] < float.MaxValue) continue;
                    fill[a] = Math.Max(z, h[(cy + ay - r - 1) * n + cx + ax - r - 1]);
                    heap.Push(fill[a], a);
                }
            }
            var best = new List<int>();
            var seen = new bool[w * w];
            var todo = new Queue<int>();
            float most = 0f;
            level = 0f;
            for (int s = 0; s < w * w; s++)
            {
                if (seen[s]) continue;
                var part = new List<int>();
                float volume = 0f;
                bool close = false;
                seen[s] = true;
                todo.Enqueue(s);
                while (todo.Count > 0)
                {
                    int j = todo.Dequeue(), dx = j % w - r - 1, dy = j / w - r - 1, x = cx + dx, y = cy + dy;
                    if (x < 0 || y < 0 || x >= n || y >= n || fill[j] <= h[y * n + x]) continue;
                    part.Add(y * n + x);
                    volume += fill[j] - h[y * n + x];
                    if (dx * dx + dy * dy <= near * near) close = true;
                    for (int k = 0; k < 8; k++)
                    {
                        int ax = j % w + Grid.DX[k], ay = j / w + Grid.DY[k], a = ay * w + ax;
                        if (ax < 0 || ay < 0 || ax >= w || ay >= w || seen[a] || fill[a] != fill[j]) continue;
                        seen[a] = true;
                        todo.Enqueue(a);
                    }
                }
                if (close && volume > most) { most = volume; level = fill[s]; best = part; }
            }
            return best;
        }

        static float Gap(int n, int a, int b)
        {
            float dx = a % n - b % n, dy = a / n - b / n;
            return dx * dx + dy * dy;
        }

        public static float Near(WorldSketch s, float x, float z) => Near(s?.Volcanoes, x, z);

        public static float Near(List<VolcanoSketch> cones, float x, float z)
        {
            float best = float.MaxValue;
            if (cones == null) return best;
            foreach (var v in cones)
                best = Math.Min(best, (float)Math.Sqrt((v.X - x) * (v.X - x) + (v.Z - z) * (v.Z - z)) - v.Ro);
            return best;
        }

        public static float CarveRadius(VolcanoSketch v) => Math.Min(MaxCarveM, CarveShare * v.Rf * (1f - CraterNoise));

        public static bool IsCrater(VolcanoSketch v, FeatureEdit e) => e.Shape == FeatureEdit.Spring && e.Kind == FeatureEdit.Carve && e.Ax == v.X && e.Az == v.Z;

        public static FeatureEdit Crater(TerrainDetail detail, VolcanoSketch v)
        {
            float r = CarveRadius(v), hi = float.MinValue, lo = float.MaxValue, depth = Math.Max(MinDepthM, Math.Min(MaxDepthM, 0.25f * r)), reach = r;
            for (int pass = 0; pass < ReachPasses; pass++)
            {
                for (int k = 0; k < RingDirs; k++)
                {
                    Ring(k, RingDirs, out float ux, out float uz);
                    float g = detail.Sample(v.X + ux * (reach + RingPadM), v.Z + uz * (reach + RingPadM));
                    hi = Math.Max(hi, g); lo = Math.Min(lo, g);
                }
                depth = Math.Max(depth, lo - v.RimLow + TopPadM + MinDepthM);
                float need = -CarveTaper * (hi - lo + TopPadM + depth - 2f * CarveRound) + CarveRound * (1f + (float)Math.Sqrt(1f + CarveTaper * CarveTaper));
                if (need <= r) break;
                r = need;
                reach = Math.Max(reach, r);
            }
            float seed = (float)((Rng.Mix(((ulong)(uint)(int)(v.X * 64f) << 32 | (uint)(int)(v.Z * 64f)) ^ CraterTag) >> 40) / 16777216.0);
            return ObjectField.Disc(FeatureEdit.Carve, v.X, v.Z, hi + TopPadM, lo - depth, r, CarveRound, CarveTaper, CarveP, CarveN, seed, 0f, 0f);
        }
    }
}
