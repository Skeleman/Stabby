using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Stabby.World
{
    public enum RockKind : byte { Granite, Limestone, Sandstone, Basalt, Shale }

    public sealed class GeoFields
    {
        public const int KindCount = 5;
        public static readonly string[] KindNames = { "granite", "limestone", "sandstone", "basalt", "shale" };
        static readonly float[] Weathering = { 0.55f, 0.4f, 0.6f, 0.85f, 1f };
        static readonly float[] Nutrient = { 0.35f, 0.75f, 0.25f, 1f, 0.7f };
        static readonly float[] OreShare = { 1f, 0.45f, 0.1f, 0.7f, 0.25f };
        public const float MaxSoilM = 2f;
        const float CoreUplift = 0.42f, BeltUplift = 0.18f, FloodCells = 6f;
        const float WarpShare = 0.06f, WarpFreq = 5f, FaciesFreq = 3f, BeltNoise = 0.06f, BeltFreq = 8f, EdgeNoise = 0.8f;
        const float LimeBelow = -0.12f, SandAbove = 0.15f, CoastLimeCells = 6f, ValleyShale = 0.6f, PlateauSand = 0.3f;
        const float MesaReach = 4f, VolcanoReach = 2.5f, HotspotReach = 1.3f, PlumeReachM = 1200f;

        readonly int n;
        readonly float cm;
        public readonly byte[] Rock;
        public readonly float[] SoilM, Fertility;
        readonly float[] toWater, toSea;
        readonly GeneratedWorld world;

        public float SeaDistanceM(int i) => toSea[i] * cm;

        public float WaterDistanceM(int i) => toWater[i] * cm;
        GeoFields(int size, float cellMeters) { n = size; cm = cellMeters; }

        public static ushort[] RockBlocks(GeneratedWorld w)
        {
            var c = w.Config;
            int n = c.Size, f = Math.Max(1, n / 256), m = n / f;
            var r = Rng.Stream(c.Seed, "geology");
            uint warp = r.NextU32(), facies = r.NextU32(), belt = r.NextU32();
            var geo = new GeoFields(n, c.CellMeters);
            var counts = new ushort[m * m * KindCount];
            Parallel.For(0, m, z =>
            {
                for (int x = 0; x < m; x++)
                {
                    int at = (z * m + x) * KindCount;
                    for (int dz = 0; dz < f; dz++)
                        for (int dx = 0; dx < f; dx++)
                        {
                            int cx = x * f + dx, cz = z * f + dz;
                            counts[at + (int)geo.KindAt(w, null, 0f, warp, facies, belt, cx, cz, cz * n + cx)]++;
                        }
                }
            });
            return counts;
        }

        public static GeoFields Of(GeneratedWorld w) => w.Geo ?? (w.Geo = new GeoFields(w));

        public GeoFields(GeneratedWorld w)
        {
            var c = w.Config;
            n = c.Size; cm = c.CellMeters; world = w;
            int cells = n * n;
            Rock = new byte[cells]; SoilM = new float[cells]; Fertility = new float[cells];
            var s = w.Sketch;
            var r = Rng.Stream(c.Seed, "geology");
            uint warp = r.NextU32(), facies = r.NextU32(), belt = r.NextU32();
            float top = 0f;
            if (s?.Uplift != null) foreach (float u in s.Uplift) top = Math.Max(top, u);
            var hy = w.Water;
            var dry = new bool[cells];
            for (int i = 0; i < cells; i++)
                dry[i] = !(w.Sea[i] || (hy?.RiverCells != null && hy.River(i)) || (hy?.LakeCells != null && hy.Lake(i) >= 0));
            toWater = WorldSketch.CoastDistance(n, dry);
            var land = new bool[cells];
            for (int i = 0; i < cells; i++) land[i] = !w.Sea[i];
            toSea = WorldSketch.CoastDistance(n, land);
            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    int i = y * n + x;
                    var k = KindAt(w, s, top, warp, facies, belt, x, y, i);
                    Rock[i] = (byte)k;
                    if (!dry[i]) continue;
                    float t = Tangent(x, y);
                    float rain = w.Climate?.PrecipitationMm != null ? w.Climate.PrecipitationMm[i] : 600f;
                    float temp = w.Climate?.TemperatureC != null ? w.Climate.TemperatureC[i] : 10f;
                    float steep = 1f - Grid.Smoothstep(0.15f, 0.7f, t);
                    float weather = Weathering[(int)k] * (0.4f + 0.6f * Grid.Smoothstep(100f, 1200f, rain)) * (0.3f + 0.7f * Grid.Smoothstep(-8f, 12f, temp));
                    float flood = Flood(i, t);
                    float soil = MaxSoilM * Math.Min(1f, weather * steep + 0.6f * flood);
                    soil *= EruptionLayers.Settled(w, x * cm, y * cm);
                    float moist = Grid.Smoothstep(150f, 700f, rain) * (1f - 0.35f * Grid.Smoothstep(2000f, 3500f, rain));
                    float warm = Grid.Smoothstep(-4f, 14f, temp);
                    SoilM[i] = soil;
                    Fertility[i] = Math.Min(1f, (Nutrient[(int)k] * Grid.Smoothstep(0f, 1.2f, soil) + 0.35f * flood) * moist * warm);
                }
            });
        }

        RockKind KindAt(GeneratedWorld w, WorldSketch s, float top, uint warp, uint facies, uint belt, int x, int y, int i)
        {
            float fx = x / (float)n, fy = y / (float)n, xm = (x + 0.5f) * cm, zm = (y + 0.5f) * cm;
            float wx = fx + WarpShare * Noise.Fbm(warp, fx * WarpFreq, fy * WarpFreq, 3);
            float wy = fy + WarpShare * Noise.Fbm(warp + 7u, fx * WarpFreq, fy * WarpFreq, 3);
            if (s != null)
            {
                float edge = 1f + EdgeNoise * Noise.Fbm(warp + 13u, wx * BeltFreq, wy * BeltFreq, 3);
                foreach (var v in s.Volcanoes)
                    if (Near(v.X - xm, v.Z - zm, edge * VolcanoReach * v.Ro)) return RockKind.Basalt;
                foreach (var h in s.Hotspots)
                    if (Near((h.X - x) * cm, (h.Y - y) * cm, edge * (h.Radius > 0f ? HotspotReach * h.Radius * cm : PlumeReachM))) return RockKind.Basalt;
                foreach (var m in s.Mesas)
                    if (Near(m.X - xm, m.Z - zm, edge * MesaReach * m.Half)) return RockKind.Sandstone;
                if (s.Plateau != null && s.Plateau[i] > PlateauSand) return RockKind.Sandstone;
            }
            float up = top > 0f ? s.Uplift[i] / top : 0f;
            up += BeltNoise * Noise.Fbm(belt, wx * BeltFreq, wy * BeltFreq, 2);
            if (up > CoreUplift) return RockKind.Granite;
            float f = Noise.Fbm(facies, wx * FaciesFreq, wy * FaciesFreq, 3);
            if (up > BeltUplift) return f < 0f ? RockKind.Limestone : RockKind.Shale;
            if (s?.Valley != null && s.Valley[i] > ValleyShale) return RockKind.Shale;
            if (s?.Coast != null) f -= 0.15f * (1f - Grid.Smoothstep(0f, CoastLimeCells, s.Coast[i]));
            return f < LimeBelow ? RockKind.Limestone : f > SandAbove ? RockKind.Sandstone : RockKind.Shale;
        }

        static bool Near(float dx, float dy, float reach) => dx * dx + dy * dy <= reach * reach;

        float Tangent(int x, int y)
        {
            int xp = Math.Min(n - 1, x + 1), xm = Math.Max(0, x - 1), yp = Math.Min(n - 1, y + 1), ym = Math.Max(0, y - 1);
            float s = Features.Slope(world.HeightOf(y * n + xp), world.HeightOf(y * n + xm), world.HeightOf(yp * n + x), world.HeightOf(ym * n + x), cm);
            return (float)Math.Sqrt(Math.Max(0f, s * s - 1f));
        }

        int Cell(float xm, float zm) => Math.Max(0, Math.Min(n - 1, (int)(zm / cm))) * n + Math.Max(0, Math.Min(n - 1, (int)(xm / cm)));

        public RockKind RockAt(float xm, float zm) => (RockKind)Rock[Cell(xm, zm)];

        public float SoilAt(float xm, float zm) => SoilM[Cell(xm, zm)];

        public float FertilityAt(float xm, float zm) => Fertility[Cell(xm, zm)];

        public float Flood(int i) => Flood(i, Tangent(i % n, i / n));

        float Flood(int i, float t) => (1f - Grid.Smoothstep(0f, FloodCells, toWater[i])) * (1f - Grid.Smoothstep(0.02f, 0.12f, t));

        public float Ore(int i) => OreShare[Rock[i]];
        static readonly float[] CaveRock = { 0.7f, 1.5f, 0.8f, 1.2f, 0.15f };
        const float KarstWaterCells = 8f, KarstBonus = 0.6f, SeaCaveCells = 4f, SeaCaveBonus = 0.6f, CaveSampleCap = 48f;

        public RockKind CaveSite(List<int> mouths, out float affinity)
        {
            int step = Math.Max(1, (int)(mouths.Count / CaveSampleCap)), seen = 0;
            var share = new float[KindCount];
            float sum = 0f;
            for (int k = 0; k < mouths.Count; k += step)
            {
                int i = mouths[k] >> 3, rk = Rock[i];
                float a = CaveRock[rk];
                if (rk == (int)RockKind.Limestone && toWater[i] <= KarstWaterCells) a += KarstBonus;
                if (toSea[i] <= SeaCaveCells) a += rk == (int)RockKind.Shale ? 0.5f * SeaCaveBonus : SeaCaveBonus;
                share[rk] += a; sum += a; seen++;
            }
            affinity = sum / seen;
            int best = 0;
            for (int k = 1; k < KindCount; k++) if (share[k] > share[best]) best = k;
            return (RockKind)best;
        }

        public static float LavaTubeShare(RockKind kind) => kind == RockKind.Basalt ? 1f : 0.5f;

        public static float CaveKindWeight(RockKind kind, CaveClass c)
        {
            if (kind == RockKind.Limestone) return c.Id == "labyrinth" ? 2.5f : c.Id == "hall" ? 1.5f : 1f;
            if (kind == RockKind.Basalt) return c.Id == "hall" ? 2.5f : c.Id == "chamber" ? 0.5f : 1f;
            return 1f;
        }

    }
}
