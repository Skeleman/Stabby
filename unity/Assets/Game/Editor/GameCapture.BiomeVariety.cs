using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float VarietyWindowM = 1500f, VarietyReachM = 5000f, VarietyFov = 50f;
        const int VarietySamples = 32;

        static System.Collections.IEnumerator BiomeVarietyTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            cam.fieldOfView = VarietyFov;
            var map = ShownMap();
            if (map == null || map.Variant == null) { GameStatus.Lines["~biomevariety"] = GameStatus.Failure = "biomevariety: no map or variants"; yield break; }
            for (var w = ShowHour(PinnedMidday); w.MoveNext();) yield return null;
            int n = map.Config.Size;
            float cm = map.Config.CellMeters;
            int win = Mathf.RoundToInt(VarietyWindowM / cm), reach = Mathf.RoundToInt(VarietyReachM / cm), step = Mathf.Max(1, win / VarietySamples);
            int hx = (int)(home.x / cm), hz = (int)(home.z / cm);
            int zones = map.Zones.Length;
            var count = new int[zones];
            float best = float.MinValue;
            int bx = -1, bz = -1, pickBiome = -1, pickA = -1, pickB = -1;
            float pickShare = 0;
            for (int z0 = Mathf.Max(0, hz - reach); z0 < Mathf.Min(n - win, hz + reach); z0 += step * 2)
                for (int x0 = Mathf.Max(0, hx - reach); x0 < Mathf.Min(n - win, hx + reach); x0 += step * 2)
                {
                    System.Array.Clear(count, 0, zones);
                    int total = 0, wet = 0;
                    float lo = float.MaxValue, hi = float.MinValue;
                    for (int z = z0; z < z0 + win; z += step)
                        for (int x = x0; x < x0 + win; x += step)
                        {
                            int i = z * n + x;
                            total++;
                            if (map.Sea[i] || map.Biome[i] < 0 || map.Water.WaterSurface[i] > map.Height[i] + 0.05f) { wet++; continue; }
                            count[Stabby.World.BiomeBorder.ZoneAt(map, i)]++;
                            lo = Mathf.Min(lo, map.Height[i]);
                            hi = Mathf.Max(hi, map.Height[i]);
                        }
                    if (wet * 10 > total) continue;
                    int b = -1, bc = 0;
                    for (int k = 0; k < map.BiomeIds.Length; k++)
                    {
                        int c = 0;
                        for (int v = 0; v < Stabby.World.Biomes.MaxVariants && k * Stabby.World.Biomes.MaxVariants + v < zones; v++) c += count[k * Stabby.World.Biomes.MaxVariants + v];
                        if (c > bc) { bc = c; b = k; }
                    }
                    if (b < 0 || bc * 10 < (total - wet) * 9) continue;
                    int last = -1, a1 = -1, a2 = -1;
                    for (int v = 0; v < Stabby.World.Biomes.MaxVariants; v++)
                    {
                        int zi = b * Stabby.World.Biomes.MaxVariants + v;
                        if (zi < zones && map.Zones[zi] != null && map.Zones[zi].Contains("/")) last = zi;
                    }
                    float share = 0, pairScore = float.MinValue;
                    for (int v1 = 0; v1 < Stabby.World.Biomes.MaxVariants; v1++)
                        for (int v2 = v1 + 1; v2 < Stabby.World.Biomes.MaxVariants; v2++)
                        {
                            int z1 = b * Stabby.World.Biomes.MaxVariants + v1, z2 = b * Stabby.World.Biomes.MaxVariants + v2;
                            if (z2 >= zones || count[z1] == 0 || count[z2] == 0) continue;
                            float s = (float)Mathf.Min(count[z1], count[z2]) / bc;
                            if (s < 0.15f) continue;
                            float ps = s + (z2 == last ? 0.25f : 0f);
                            if (ps > pairScore) { pairScore = ps; share = s; a1 = count[z1] >= count[z2] ? z1 : z2; a2 = a1 == z1 ? z2 : z1; }
                        }
                    if (a2 < 0 || hi - lo > 250f) continue;
                    float score = pairScore - 0.00005f * Mathf.Max(Mathf.Abs(x0 - hx), Mathf.Abs(z0 - hz)) * cm - 0.001f * (hi - lo);
                    if (score > best) { best = score; bx = x0; bz = z0; pickBiome = b; pickA = a1; pickB = a2; pickShare = share; }
                }
            if (bx < 0) { GameStatus.Lines["~biomevariety"] = GameStatus.Failure = "biomevariety: no window with two variants near home"; yield break; }
            float cx = (bx + 0.5f * win) * cm, cz = (bz + 0.5f * win) * cm, ground = GroundHeight(cx, cz);
            var high = new Vector3(cx, ground + 0.75f * VarietyWindowM, cz - 0.55f * VarietyWindowM);
            cam.transform.SetPositionAndRotation(high, Quaternion.LookRotation(new Vector3(cx, ground, cz) - high, Vector3.up));
            for (var e = Settle(400); e.MoveNext();) yield return null;
            Shot(cam, null, "warmup");
            Shot(cam, dir, "variety-top");
            var eye = new Vector3(cx, ground + 0.45f * VarietyWindowM, cz - 0.9f * VarietyWindowM);
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(new Vector3(cx, ground, cz) - eye, Vector3.up));
            for (var e = Settle(400); e.MoveNext();) yield return null;
            Shot(cam, null, "warmup");
            Shot(cam, dir, "variety-oblique");
            GameStatus.Lines["~biomevariety"] = $"biomevariety: {map.BiomeIds[pickBiome]} {map.Zones[pickA]} | {map.Zones[pickB]} (minor {pickShare:P0}) window {bx},{bz} centre ({cx:F0},{cz:F0})";
        }
    }
}
