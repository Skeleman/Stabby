using System.Collections.Generic;
using System.Globalization;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float FarTreesStepM = 160f, FarTreesEyeUp = 25f, FarTreesLookM = 1800f;

        static System.Collections.IEnumerator FarTreesTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            GeneratedWorld map = null;
            for (int wait = 0; wait < 3600 && (map == null || !FarTreeSystem.Ready); wait++)
            {
                foreach (var w in Unity.Entities.World.All)
                    if (w.Name == GameSettings.ViewClient) map = w.GetExistingSystemManaged<ClientMapSystem>()?.Map;
                yield return null;
            }
            if (map == null || !FarTreeSystem.Ready) { GameStatus.Lines["~fartrees"] = GameStatus.Failure = "fartrees: far tree ring never built"; yield break; }
            int n = map.Config.Size;
            float cm = map.Config.CellMeters, worldM = n * cm;
            float H(float x, float z)
            {
                int cx = Mathf.Clamp((int)(x / cm), 0, n - 1), cz = Mathf.Clamp((int)(z / cm), 0, n - 1);
                return map.Sea[cz * n + cx] ? -1f : map.Height[cz * n + cx];
            }
            (Vector3 eye, Vector3 aim, int forest, float rise) best = default, wide = default;
            float bestScore = 0, wideScore = 0;
            for (float z = 2000f; z < worldM - 2000f; z += FarTreesStepM)
                for (float x = 2000f; x < worldM - 2000f; x += FarTreesStepM)
                {
                    float h = H(x, z);
                    if (h <= 0) continue;
                    float ring = 0;
                    for (int a = 0; a < 8; a++) ring += Mathf.Max(0, H(x + 1500f * Mathf.Cos(a * 0.785398f), z + 1500f * Mathf.Sin(a * 0.785398f)));
                    float rise = h - ring / 8;
                    for (int a = 0; a < 16; a++)
                    {
                        float ca = Mathf.Cos(a * 0.392699f), sa = Mathf.Sin(a * 0.392699f);
                        int forest = 0, below = 0;
                        for (float r = 500f; r <= 3000f; r += 250f)
                        {
                            float px = x + ca * r, pz = z + sa * r;
                            if (!FarTreeSystem.Forest(px, pz)) continue;
                            forest++;
                            if (H(px, pz) < h - 40f) below++;
                        }
                        var eye = new Vector3(x, h + FarTreesEyeUp, z);
                        var at = new Vector3(x + ca * FarTreesLookM, H(x + ca * FarTreesLookM, z + sa * FarTreesLookM), z + sa * FarTreesLookM);
                        float score = below * Mathf.Clamp(rise, 0, 400f);
                        if (score > bestScore) { bestScore = score; best = (eye, at, below, rise); }
                        float flat = forest * (FarTreeSystem.Forest(x, z) ? 1 : 0) / (1 + Mathf.Abs(rise) * 0.05f);
                        if (flat > wideScore) { wideScore = flat; wide = (new Vector3(x, h + 60f, z), at + Vector3.up * 20f, forest, rise); }
                    }
                }
            if (bestScore <= 0 || wideScore <= 0) { GameStatus.Lines["~fartrees"] = GameStatus.Failure = "fartrees: no forested summit or forest plain"; yield break; }
            cam.fieldOfView = 60f;
            for (var w = ShowHour(TreesHour, TreesMoon); w.MoveNext();) yield return null;
            var notes = new List<string>();
            foreach (var (name, pose) in new[] { ("fartrees-summit", best), ("fartrees-forest", wide) })
            {
                cam.transform.SetPositionAndRotation(pose.eye, Quaternion.LookRotation(pose.aim - pose.eye));
                for (var w = Settle(300); w.MoveNext();) yield return null;
                var ms = new double[2];
                for (int k = 0; k < 4; k++)
                {
                    FarTreeSystem.Paused = (k & 1) == 0;
                    ms[k & 1] += BenchAt(cam, 3840, 2160) / 2;
                }
                FarTreeSystem.Paused = true;
                Shot(cam, null, "warmup");
                Shot(cam, dir, name + "-before");
                FarTreeSystem.Paused = false;
                Shot(cam, null, "warmup");
                Shot(cam, dir, name + "-after");
                notes.Add(string.Format(CultureInfo.InvariantCulture, "{0} eye {1:F0},{2:F0},{3:F0} aim {4:F0},{5:F0},{6:F0} forest {7} rise {8:F0}: 2160p {9:F2} ms off, {10:F2} ms on; {11}",
                    name, pose.eye.x, pose.eye.y, pose.eye.z, pose.aim.x, pose.aim.y, pose.aim.z, pose.forest, pose.rise, ms[0], ms[1], FarTreeSystem.Counts()));
            }
            GameStatus.Lines["~fartrees"] = "fartrees: " + string.Join(" | ", notes);
        }
    }
}
