using Stabby.World;

namespace Stabby.Cache;

public enum TownWater { Corner, Sea, Lake, River }

public static class TownGround
{
    public const float SpanM = 540f, BaseM = 40f, PondAtM = 90f, PondM = 80f, PondDepthM = 4f, ShoreBaseM = 5f, BeachGrade = 0.08f, RainMm = 800f;
    public const float RoughAtM = 10f, RoughGrade = 0.3f, CliffAtM = 50f, CliffRunM = 12f, RampM = 30f;
    public const float LandFromDeg = 40f, LandArcDeg = 250f, PondDeg = 225f, PondClearM = 17f, Jitter = 0.6f;
    public const float BayM = 8f, BayLongM = 110f, BayShortM = 45f, BayShortShare = 0.35f, LakeRiseM = 2.4f, LakeShare = 0.4f, LakeStretch = 1.6f, OutletHalfM = 17f, RiverAtM = 15f, BayFadeM = 60f, RiverFall = 0.02f, RiverRainMm = 1.2e5f, WaterGapM = 25f;

    public static readonly (string Name, int Buildings, float[] Rings, int Arrivals, float SpanM, float PondAtM, float PondM, float ShoreM, float WaterM)[] Tiers =
    [
        ("hamlet", 4, [], 2, 360f, 95f, 75f, 68f, 40f),
        ("village", 16, [], 3, 405f, 102.5f, 75f, 95f, 60f),
        ("town", 50, [60f], 4, 495f, 120f, 80f, 138f, 95f),
        ("city", 1000, [150f, 300f], 6, 1350f, 320f, 153f, 477f, 350f),
    ];

    public static (float X, float Z) Turned(float x, float z, float spanM, float turn)
    {
        if (turn == 0f) return (x, z);
        float mid = spanM * 0.5f, dx = x - mid, dz = z - mid, c = (float)Math.Cos(turn * Math.PI / 180), s = (float)Math.Sin(turn * Math.PI / 180);
        return (mid + dx * c + dz * s, mid - dx * s + dz * c);
    }

    public static float Height(float x, float z, float spanM, float grade, float pondAtM, float pondM, float shoreM, float turn, float cliffM = 0f)
    {
        (x, z) = Turned(x, z, spanM, turn);
        float d = (float)Math.Sqrt((x - pondAtM) * (x - pondAtM) + (z - pondAtM) * (z - pondAtM)) / pondM;
        float h = (shoreM > 0f ? ShoreBaseM : BaseM) + Math.Max(0f, x - pondAtM - pondM) * grade - PondDepthM * Math.Max(0f, 1f - d * d);
        if (shoreM > 0f) h = Math.Min(h, (spanM * 0.5f + shoreM - z) * BeachGrade);
        float u = spanM * 0.5f - RoughAtM - z;
        if (cliffM <= 0f || u <= 0f) return h;
        float face = Math.Clamp((u - CliffAtM) / CliffRunM, 0f, 1f), side = Math.Clamp(Math.Abs(x - spanM * 0.5f) / RampM - 1f, 0f, 1f);
        return h + u * RoughGrade + cliffM * face * side;
    }

    static float Shoreline(float x, float spanM, float waterM) => spanM * 0.5f + waterM + BayM * ((float)Math.Sin(x * 2 * Math.PI / BayLongM) + BayShortShare * (float)Math.Sin(x * 2 * Math.PI / BayShortM + 1.0));

    public static float WaterHeight(TownWater water, int tier, float x, float z, float grade)
    {
        var (span, at) = (Tiers[tier].SpanM, Tiers[tier].WaterM);
        float mid = span * 0.5f, hill = Math.Max(0f, mid - at - z) * grade, u = Shoreline(x, span, at) - z;
        if (water == TownWater.Sea) return Math.Min(ShoreBaseM + hill, u * BeachGrade);
        if (water == TownWater.River) return BaseM * 0.25f + x * RiverFall + Math.Abs(mid + at - z + (u + z - mid - at) * Math.Clamp(1f - (mid + at - z) / BayFadeM, 0f, 1f) + RiverAtM) * BeachGrade + hill;
        float rz = LakeShare * (mid - at), rx = LakeStretch * rz, dx = x - mid, dz = z - mid - at - rz, d = (float)Math.Sqrt(dx * dx + dz * dz), ex = dx / rx, ez = dz / rz, q = (float)Math.Sqrt(ex * ex + ez * ez);
        float h = BaseM + Math.Clamp((q > 0f ? d * (1f - 1f / q) + z + u - mid - at : -rz) * BeachGrade, -PondDepthM, LakeRiseM) + hill;
        return Math.Abs(dx) < OutletHalfM && dz > 0f ? Math.Min(h, BaseM) : h;
    }

    public static bool WaterSea(TownWater water, int tier, float x, float z)
    {
        var (span, at) = (Tiers[tier].SpanM, Tiers[tier].WaterM);
        float cm = WorldConfig.GameCellMeters;
        return water == TownWater.Sea ? z > Shoreline(x, span, at) : water == TownWater.River ? x < cm : z > span - cm && Math.Abs(x - span * 0.5f) < OutletHalfM;
    }

    public static float WaterRain(TownWater water, int tier) => water == TownWater.River ? RiverRainMm * (SpanM / Tiers[tier].SpanM) * (SpanM / Tiers[tier].SpanM) : RainMm;

    public static int Cells(int tier) => (int)Math.Round(Tiers[tier].SpanM / WorldConfig.GameCellMeters);

    public static bool Sea(float x, float z, float spanM, float shoreM, float turn) => Turned(x, z, spanM, turn).Z > spanM * 0.5f + shoreM;

    public static GeneratedWorld World(int tier, float degrees, float turn, ulong seed, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, ObjectLibrary objects, CaveLibrary caves, TownWater water = TownWater.Corner)
    {
        var t = Tiers[tier];
        float cm = WorldConfig.GameCellMeters, grade = (float)Math.Tan(degrees * Math.PI / 180);
        int cells = Cells(tier);
        var c = new WorldConfig { Seed = seed, Size = cells, CellMeters = cm, SeaLevelTempC = 9f, UniformRainMm = 0f };
        var h = new float[cells * cells];
        var s = new bool[cells * cells];
        for (int z = 0; z < cells; z++)
            for (int x = 0; x < cells; x++)
            {
                float px = (x + 0.5f) * cm, pz = (z + 0.5f) * cm;
                if (water != TownWater.Corner)
                {
                    h[z * cells + x] = WaterHeight(water, tier, px, pz, grade);
                    s[z * cells + x] = WaterSea(water, tier, px, pz);
                    continue;
                }
                h[z * cells + x] = Height(px, pz, t.SpanM, grade, t.PondAtM, t.PondM, t.ShoreM, turn);
                s[z * cells + x] = Sea(px, pz, t.SpanM, t.ShoreM, turn);
            }
        var w = WorldGenerator.Authored(c, h, s, WaterRain(water, tier), biomes, materials, "temperate-forest", objects, caves);
        w.Sketch.Landmarks.Add(new LandmarkSketch { Kind = "town", X = cells * 0.5f, Y = cells * 0.5f });
        return w;
    }

    public static float[] Arrivals(ulong key, int tier, float turn, TownWater water = TownWater.Corner)
    {
        var t = Tiers[tier];
        int n = t.Arrivals;
        double away = (t.SpanM * 0.5 - t.PondAtM) * Math.Sqrt(2), band = TownStreets.BandM(t.Buildings), reach = t.PondM + PondClearM;
        double half = Math.Acos(Math.Clamp((away * away + band * band - reach * reach) / (2 * away * band), -1, 1)) * 180 / Math.PI;
        double shore = Math.Acos(Math.Clamp((t.WaterM - WaterGapM) / band, -1, 1)) * 180 / Math.PI;
        var rng = new Rng(Rng.Mix(key ^ 0xA24BAED4963EE407UL));
        var found = new float[2 * n];
        for (int k = 0; k < n; k++)
        {
            double at = (k + 0.5f + Jitter * rng.Range(-0.5f, 0.5f)) / n, deg = 90f + LandFromDeg + (LandArcDeg - 2 * half) * at;
            if (deg > PondDeg - half) deg += 2 * half;
            if (water != TownWater.Corner) deg = 90 + shore + (360 - 2 * shore) * at;
            double a = (turn + deg) * Math.PI / 180;
            found[2 * k] = (float)Math.Cos(a);
            found[2 * k + 1] = (float)Math.Sin(a);
        }
        return found;
    }
}
