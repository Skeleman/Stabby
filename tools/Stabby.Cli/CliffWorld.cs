using System;
using System.Collections.Generic;
using System.Globalization;
using Stabby.World;

static class CliffWorld
{
    public const float PlainM = 30f, RiseM = 320f, HalfXM = 400f, HalfZM = 300f, RampM = 130f, ApartM = 1800f, EdgeShare = 0.03f, BodyM = 680f;
    static readonly (string Name, RockKind Rock, float Hard)[] Walls =
    {
        ("granite-pluton", RockKind.Granite, RockMass.StockHardness),
        ("upland-siltstone", RockKind.Shale, RockMass.SandstoneHardness),
        ("platform-limestone", RockKind.Limestone, RockMass.LimestoneHardness),
        ("flood-basalt", RockKind.Basalt, RockMass.BasaltHardness),
        ("red-beds", RockKind.Sandstone, RockMass.SandstoneHardness),
    };

    static float Mid(int k) => WorldConfig.MapMeters * 0.5f + (k - 2) * ApartM;

    public static GeneratedWorld Build(WorldConfig c, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, ObjectLibrary objects, CaveLibrary caves)
    {
        int n = c.Size;
        float cm = c.CellMeters, mid = WorldConfig.MapMeters * 0.5f, edge = EdgeShare * n;
        var height = new float[n * n];
        var sea = new bool[n * n];
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                int i = z * n + x;
                float px = (x + 0.5f) * cm, pz = (z + 0.5f) * cm, h = PlainM;
                if (x < edge || z < edge || x >= n - edge || z >= n - edge) { sea[i] = true; height[i] = -20f; continue; }
                for (int k = 0; k < Walls.Length; k++)
                {
                    float dx = Math.Max(0f, Math.Abs(px - Mid(k)) - HalfXM), dz = Math.Max(0f, Math.Abs(pz - mid) - HalfZM), d = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (d < RampM) h = Math.Max(h, PlainM + RiseM * (1f - Smooth(d / RampM)));
                }
                height[i] = h;
            }
        var bodies = new List<RockBody>();
        for (int k = 0; k < Walls.Length; k++)
            bodies.Add(new RockBody { Kind = RockBody.Intrusion, Rock = Walls[k].Rock, X = Mid(k) / cm, Y = mid / cm, X2 = Mid(k) / cm, Y2 = mid / cm, R = BodyM / cm, Hard = Walls[k].Hard, Seed = (uint)(k + 1) });
        return WorldGenerator.Authored(c, height, sea, 700f, biomes, materials, null, objects, caves, null, bodies);
    }

    static float Smooth(float t) => t <= 0f ? 0f : t >= 1f ? 1f : t * t * (3f - 2f * t);

    public static string Poses()
    {
        var parts = new List<string>();
        float mid = WorldConfig.MapMeters * 0.5f, foot = mid - HalfZM - RampM;
        for (int k = 0; k < Walls.Length; k++)
        {
            float x = Mid(k);
            parts.Add(string.Format(CultureInfo.InvariantCulture, "{0}-whole:{1:F1},{2:F1},{3:F1},{4:F1},{5:F1},{6:F1}", Walls[k].Name, x, PlainM + 170f, foot - 900f, x, PlainM + 170f, mid - HalfZM - 40f));
            parts.Add(string.Format(CultureInfo.InvariantCulture, "{0}-eye:{1:F1},{2:F1},{3:F1},{4:F1},{5:F1},{6:F1}", Walls[k].Name, x + 60f, PlainM + 3.5f, foot - 120f, x, PlainM + 80f, foot + 40f));
        }
        return string.Join(";", parts);
    }
}
