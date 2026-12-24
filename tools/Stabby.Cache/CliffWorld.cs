using System.Globalization;
using Stabby.Content;
using Stabby.World;

namespace Stabby.Cache;

public static class CliffWorld
{
    public const float SpanM = 2430f, PlainM = 30f, RiseM = 240f, HalfXM = 100f, HalfZM = 50f, RampM = 90f, ApartM = 480f, BodyM = 240f, WallZM = 700f, EdgeM = 45f, RainMm = 700f, BackM = 450f, EyeM = 300f;
    public const string Biome = "steppe";

    static readonly (string Name, RockKind Rock, float Hard)[] Walls =
    [
        ("granite-pluton", RockKind.Granite, RockMass.StockHardness),
        ("upland-siltstone", RockKind.Shale, RockMass.SandstoneHardness),
        ("platform-limestone", RockKind.Limestone, RockMass.LimestoneHardness),
        ("flood-basalt", RockKind.Basalt, RockMass.BasaltHardness),
        ("red-beds", RockKind.Sandstone, RockMass.SandstoneHardness),
    ];

    public static int Count => Walls.Length;

    public static string Name(int k) => Walls[k].Name;

    public static float Mid(int k) => SpanM * 0.5f + (k - 2) * ApartM;

    public static int Cells(float cellMeters) => (int)MathF.Round(SpanM / cellMeters);

    public static WorldConfig Config(ulong seed, float cellMeters) => new() { Seed = seed, Size = Cells(cellMeters), CellMeters = cellMeters };

    public static GeneratedWorld Build(WorldConfig c, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, ObjectLibrary objects, CaveLibrary caves)
    {
        int n = c.Size;
        float cm = c.CellMeters;
        var height = new float[n * n];
        var sea = new bool[n * n];
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                int i = z * n + x;
                float px = (x + 0.5f) * cm, pz = (z + 0.5f) * cm, h = PlainM;
                if (Math.Min(Math.Min(px, pz), Math.Min(n * cm - px, n * cm - pz)) < EdgeM) { sea[i] = true; height[i] = -20f; continue; }
                for (int k = 0; k < Walls.Length; k++)
                {
                    float dx = Math.Max(0f, Math.Abs(px - Mid(k)) - HalfXM), dz = Math.Max(0f, Math.Abs(pz - WallZM) - HalfZM), d = MathF.Sqrt(dx * dx + dz * dz);
                    if (d < RampM) h = Math.Max(h, PlainM + RiseM * (1f - Smooth(d / RampM)));
                }
                height[i] = h;
            }
        var bodies = new List<RockBody>();
        for (int k = 0; k < Walls.Length; k++)
            bodies.Add(new RockBody { Kind = RockBody.Intrusion, Rock = Walls[k].Rock, X = Mid(k) / cm, Y = WallZM / cm, X2 = Mid(k) / cm, Y2 = WallZM / cm, R = BodyM / cm, Hard = Walls[k].Hard, Seed = (uint)(k + 1) });
        return WorldGenerator.Authored(c, height, sea, RainMm, biomes, materials, Biome, objects, caves, null, bodies);
    }

    static float Smooth(float t) => t <= 0f ? 0f : t >= 1f ? 1f : t * t * (3f - 2f * t);

    public static string Poses()
    {
        var parts = new List<string>();
        float foot = WallZM + HalfZM + RampM;
        for (int k = 0; k < Walls.Length; k++)
        {
            float x = Mid(k);
            parts.Add(string.Format(CultureInfo.InvariantCulture, "{0}-whole:{1:F1},{2:F1},{3:F1},{4:F1},{5:F1},{6:F1}", Walls[k].Name, x, PlainM + 130f, foot + BackM, x, PlainM + 110f, WallZM + HalfZM));
            parts.Add(string.Format(CultureInfo.InvariantCulture, "{0}-eye:{1:F1},{2:F1},{3:F1},{4:F1},{5:F1},{6:F1}", Walls[k].Name, x + 60f, PlainM + 3.5f, foot + EyeM, x, PlainM + 110f, WallZM + HalfZM));
        }
        return string.Join(";", parts);
    }
}
