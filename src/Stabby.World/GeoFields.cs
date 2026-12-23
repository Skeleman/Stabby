using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Stabby.World
{
    public enum RockKind : byte { Granite, Limestone, Sandstone, Basalt, Shale }

    public struct CaveSite
    {
        public int Mouth;
        public RockKind Rock;
        public float Pull;
    }

    public sealed class GeoFields
    {
        public const int KindCount = 5;
        public static readonly string[] KindNames = { "granite", "limestone", "sandstone", "basalt", "shale" };
        static readonly float[] Nutrient = { 0.35f, 0.75f, 0.25f, 1f, 0.7f };
        static readonly float[] OreShare = { 1f, 0.45f, 0.1f, 0.7f, 0.25f };
        public const float MaxSoilM = 2f;
        const float FloodCells = 6f;

        readonly int n;
        readonly float cm;
        public readonly byte[] Rock;
        public readonly float[] SoilM, Fertility;
        readonly float[] toWater, toSea;
        readonly GeneratedWorld world;

        public float SeaDistanceM(int i) => toSea[i] * cm;

        public float WaterDistanceM(int i) => toWater[i] * cm;
        GeoFields(int size, float cellMeters) { n = size; cm = cellMeters; }

        public static int ToneBlock(int size) => Math.Max(1, size / 1024);

        public static byte[] RockBlocks(GeneratedWorld w)
        {
            GenerationOnly.Ran("GeoFields.RockBlocks");
            var c = w.Config;
            int n = c.Size, f = ToneBlock(n), m = n / f;
            var mass = RockMass.Of(w);
            var counts = new byte[m * m * KindCount];
            Parallel.For(0, m, z =>
            {
                for (int x = 0; x < m; x++)
                {
                    int at = (z * m + x) * KindCount;
                    for (int dz = 0; dz < f; dz++)
                        for (int dx = 0; dx < f; dx++)
                        {
                            int i = (z * f + dz) * n + x * f + dx, k = mass.MassRock(i, w.HeightOf(i));
                            if (k >= 0) counts[at + k]++;
                        }
                }
            });
            return counts;
        }

        public static GeoFields Of(GeneratedWorld w)
        {
            var g = System.Threading.Volatile.Read(ref w.Geo);
            if (g != null) return g;
            lock (w.FieldGate) return w.Geo ?? (w.Geo = new GeoFields(w));
        }

        public GeoFields(GeneratedWorld w)
        {
            var c = w.Config;
            n = c.Size; cm = c.CellMeters; world = w;
            int cells = n * n;
            Rock = new byte[cells]; SoilM = new float[cells]; Fertility = new float[cells];
            var mass = RockMass.Of(w);
            var hy = w.Water;
            var dry = new bool[cells];
            for (int i = 0; i < cells; i++)
                dry[i] = !(w.Sea[i] || (hy?.RiverCells != null && hy.River(i)) || (hy?.LakeCells != null && hy.Lake(i) >= 0));
            toWater = WorldSketch.CoastDistance(n, dry);
            toSea = w.SeaCells();
            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    int i = y * n + x;
                    var k = mass.RockAt(i, w.HeightOf(i));
                    Rock[i] = (byte)k;
                    if (!dry[i]) continue;
                    float t = Tangent(x, y);
                    float rain = w.Climate?.PrecipitationMm != null ? w.Climate.PrecipitationMm[i] : 600f;
                    float temp = w.Climate?.TemperatureC != null ? w.Climate.TemperatureC[i] : 10f;
                    float flood = Flood(i, t);
                    float soil = w.Loose != null ? Math.Min(MaxSoilM, Regolith.Depth(w.Loose[i])) : 0f;
                    soil *= EruptionLayers.Settled(w, x * cm, y * cm);
                    float moist = Grid.Smoothstep(150f, 700f, rain) * (1f - 0.35f * Grid.Smoothstep(2000f, 3500f, rain));
                    float warm = Grid.Smoothstep(-4f, 14f, temp);
                    SoilM[i] = soil;
                    Fertility[i] = Math.Min(1f, (Nutrient[(int)k] * Grid.Smoothstep(0f, 1.2f, soil) + 0.35f * flood) * moist * warm);
                }
            });
        }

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
        const float KarstWaterCells = 8f, KarstBonus = 0.6f, SeaCaveCells = 4f, SeaCaveBonus = 0.6f;

        public CaveSite CaveAt(int mouth, float x, float y, float z)
        {
            int i = mouth / 8;
            var rock = RockMass.Of(world).RockAt(Cell(x, z), y);
            float pull = CaveRock[(int)rock];
            if (rock == RockKind.Limestone && toWater[i] <= KarstWaterCells) pull += KarstBonus;
            if (toSea[i] <= SeaCaveCells) pull += rock == RockKind.Shale ? 0.5f * SeaCaveBonus : SeaCaveBonus;
            return new CaveSite { Mouth = mouth, Rock = rock, Pull = pull };
        }

        public static RockKind BestCaveRock(List<CaveSite> sites, out float pull)
        {
            var best = sites[0].Rock;
            foreach (var s in sites) if (CaveRock[(int)s.Rock] > CaveRock[(int)best]) best = s.Rock;
            int count = 0;
            pull = 0f;
            foreach (var s in sites) if (s.Rock == best) { pull += s.Pull; count++; }
            pull /= count;
            return best;
        }

        public static int PickCaveSite(List<CaveSite> sites, float roll)
        {
            var best = BestCaveRock(sites, out _);
            float sum = 0f;
            int last = 0;
            foreach (var s in sites) if (s.Rock == best) sum += s.Pull;
            float left = roll * sum;
            for (int k = 0; k < sites.Count; k++)
            {
                if (sites[k].Rock != best) continue;
                last = k;
                if ((left -= sites[k].Pull) < 0f) break;
            }
            return last;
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
