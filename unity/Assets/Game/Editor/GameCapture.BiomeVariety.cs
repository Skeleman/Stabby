using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float VarietyReachM = 9000f, VarietyStepM = 40f, VarietyFarM = 240f, VarietyEyeUpM = 32f, VarietyFov = 55f, VarietyRiseM = 45f;
        static readonly float[] VarietyOpenM = { 200f, 120f };
        static readonly string[] MeadowSet = { "variety-meadow", "temperate-forest/meadow", "temperate-forest/oak", "temperate-forest/beech" };
        static readonly string[][] VarietySets =
        {
            new[] { "variety-bog", "boreal/bog", "boreal/spruce", "boreal/fir" },
            MeadowSet,
            new[] { "variety-firspruce", "boreal/fir", "boreal/spruce" },
            new[] { "variety-desert", "desert/reg", "desert/dunes", "desert/hamada" },
        };

        static int VarietyZone(Stabby.World.GeneratedWorld map, float x, float z)
        {
            float cm = map.Config.CellMeters;
            int n = map.Config.Size, cx = (int)(x / cm), cz = (int)(z / cm);
            if (cx < 0 || cz < 0 || cx >= n || cz >= n) return -1;
            int i = cz * n + cx;
            if (map.Sea[i] || map.Biome[i] < 0 || map.Surface(i) > map.HeightOf(i) + 0.05f) return -1;
            return Stabby.World.BiomeBorder.ZoneAt(map, i);
        }

        static float VarietyHeight(Stabby.World.GeneratedWorld map, float x, float z)
        {
            float cm = map.Config.CellMeters;
            int n = map.Config.Size, cx = Mathf.Clamp((int)(x / cm), 0, n - 1), cz = Mathf.Clamp((int)(z / cm), 0, n - 1);
            return map.HeightOf(cz * n + cx);
        }

        static bool VarietyFind(Stabby.World.GeneratedWorld map, int open, int[] forest, out Vector3 eye, out Vector3 aim, out int found)
        {
            eye = aim = Vector3.zero;
            found = -1;
            float world = map.Config.Size * map.Config.CellMeters, best = float.MaxValue;
            int[] dx = { 1, -1, 0, 0 }, dz = { 0, 0, 1, -1 };
            foreach (float openM in VarietyOpenM)
            {
                for (float z = Mathf.Max(0, home.z - VarietyReachM); z < Mathf.Min(world, home.z + VarietyReachM); z += VarietyStepM)
                    for (float x = Mathf.Max(0, home.x - VarietyReachM); x < Mathf.Min(world, home.x + VarietyReachM); x += VarietyStepM)
                    {
                        if (VarietyZone(map, x, z) != open) continue;
                        for (int d = 0; d < 4; d++)
                        {
                            float lo = float.MaxValue, hi = float.MinValue;
                            bool ok = true;
                            for (float t = 0; ok && t <= openM; t += VarietyStepM)
                            {
                                ok = VarietyZone(map, x + dx[d] * t, z + dz[d] * t) == open;
                                float h = VarietyHeight(map, x + dx[d] * t, z + dz[d] * t);
                                lo = Mathf.Min(lo, h); hi = Mathf.Max(hi, h);
                            }
                            int f = ok ? VarietyZone(map, x + dx[d] * (openM + VarietyStepM), z + dz[d] * (openM + VarietyStepM)) : -1;
                            if (System.Array.IndexOf(forest, f) < 0) continue;
                            for (float t = openM + VarietyStepM; ok && t <= openM + VarietyFarM; t += VarietyStepM)
                            {
                                ok = VarietyZone(map, x + dx[d] * t, z + dz[d] * t) == f;
                                float h = VarietyHeight(map, x + dx[d] * t, z + dz[d] * t);
                                lo = Mathf.Min(lo, h); hi = Mathf.Max(hi, h);
                            }
                            if (!ok || hi - lo > VarietyRiseM) continue;
                            float score = Mathf.Abs(x - home.x) + Mathf.Abs(z - home.z) + 40f * (hi - lo);
                            if (score >= best) continue;
                            best = score;
                            found = f;
                            float ax = x + dx[d] * (openM + 80f), az = z + dz[d] * (openM + 80f);
                            eye = new Vector3(x, 0, z);
                            aim = new Vector3(ax, 0, az);
                        }
                    }
                if (found >= 0) break;
            }
            if (found < 0) return false;
            eye.y = GroundHeight(eye.x, eye.z) + VarietyEyeUpM;
            aim.y = GroundHeight(aim.x, aim.z) + 4f;
            return true;
        }

        static bool VarietySpot(Stabby.World.GeneratedWorld map, string[] set, out Vector3 eye, out Vector3 aim, out string pair)
        {
            int open = System.Array.IndexOf(map.Zones, set[1]);
            var forest = new int[set.Length - 2];
            for (int k = 2; k < set.Length; k++) forest[k - 2] = System.Array.IndexOf(map.Zones, set[k]);
            eye = aim = Vector3.zero;
            pair = null;
            if (open < 0 || !VarietyFind(map, open, forest, out eye, out aim, out int f)) return false;
            pair = $"{map.Zones[open]} -> {map.Zones[f]}";
            return true;
        }

        static System.Collections.IEnumerator BiomeVarietyTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            cam.fieldOfView = VarietyFov;
            var map = ShownMap();
            if (map == null || map.Variant == null) { GameStatus.Lines["~biomevariety"] = GameStatus.Failure = "biomevariety: no map or variants"; yield break; }
            for (var w = ShowHour(PinnedMidday); w.MoveNext();) yield return null;
            var lines = new System.Collections.Generic.List<string>();
            int shots = 0;
            foreach (var set in VarietySets)
            {
                if (!VarietySpot(map, set, out var eye, out var aim, out string pair)) { lines.Add($"{set[0]}: none"); continue; }
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(aim - eye, Vector3.up));
                for (var e = Settle(400); e.MoveNext();) yield return null;
                Shot(cam, null, "warmup");
                Shot(cam, dir, set[0]);
                shots++;
                lines.Add($"{set[0]}: {pair} eye ({eye.x:F0},{eye.y:F0},{eye.z:F0})");
            }
            GameStatus.Lines["~biomevariety"] = "biomevariety: " + string.Join(" | ", lines);
            if (shots < 2) GameStatus.Failure = "biomevariety: fewer than two zone pairs found";
        }
    }
}
