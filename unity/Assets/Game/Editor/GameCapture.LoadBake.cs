using System.IO;
using Stabby.Viewer;
using Stabby.World;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static int loadStep;
        static (Vector3 pos, Quaternion rot) loadPose;
        static double loadBuilt, loadNext, loadClear = -1, loadView = -1;
        static int loadWait;
        static bool loadSawView;
        static string loadTrace = "";

        static bool LoadBakeTick(Camera cam)
        {
            if (only != "loadbake") return false;
            if (cam == null) return true;
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;
            if (loadStep == 0)
            {
                GeneratedWorld map = null;
                Ground ground = default;
                float2 spawn = default;
                bool haveSpawn = false;
                foreach (var w in Unity.Entities.World.All)
                {
                    var s = w.GetExistingSystemManaged<ClientMapSystem>();
                    using var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                    if (s?.Map != null && q.CalculateEntityCount() == 1) { map = s.Map; ground = q.GetSingleton<Ground>(); }
                    using var sq = w.EntityManager.CreateEntityQuery(typeof(SpawnPoint));
                    if (sq.CalculateEntityCount() == 1) { spawn = sq.GetSingleton<SpawnPoint>().XZ; haveSpawn = true; }
                }
                if (map == null || !haveSpawn) return true;
                int n = map.Config.Size;
                float cm = map.Config.CellMeters, best = float.MinValue;
                Vector3 peak = default;
                for (int z = 2; z < n - 2; z += 2)
                for (int x = 2; x < n - 2; x += 2)
                {
                    float dx = x * cm - spawn.x, dz = z * cm - spawn.y, d2 = dx * dx + dz * dz;
                    if (d2 < 1500f * 1500f || d2 > 9000f * 9000f) continue;
                    float h = map.HeightOf(z * n + x);
                    if (h > best) { best = h; peak = new Vector3(x * cm, h, z * cm); }
                }
                var home = new Vector3(spawn.x, ground.HeightAt(spawn.x, spawn.y), spawn.y);
                var eye = home + Vector3.up * 120f;
                loadPose = (eye, Quaternion.LookRotation(peak - eye));
                GameStatus.Lines["~loadbake pose"] = $"eye {eye:F0} looking at peak {peak:F0} ({best:F0} m, {Vector3.Distance(eye, peak):F0} m away)";
                loadStep = 1;
            }
            GameStatus.HoldCamera = true;
            cam.transform.SetPositionAndRotation(loadPose.pos, loadPose.rot);
            if (dir == null) { dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "out", "unity", "game")); Directory.CreateDirectory(dir); }
            double now = EditorApplication.timeSinceStartup - playAt;
            if (loadStep == 1)
            {
                if (!GameStatus.TerrainBuilt) return true;
                if (loadBuilt == 0) { loadBuilt = now; GameStatus.Lines["~loadbake coarse"] = $"coarse terrain shown {now:F2} s after entering play mode"; }
                if (++loadWait < 3) return true;
                Shot(cam, dir, "loadbake-coarse", 1280, 720);
                loadStep = 2;
                return true;
            }
            if (loadStep == 2)
            {
                if (now >= loadNext) { loadTrace += $" {now:F1}s:{GameStatus.TerrainBehind}/{GameStatus.TerrainViewBehind}"; loadNext = now + 0.5; GameStatus.Lines["~loadbake trace"] = "behind over time" + loadTrace; }
                if (GameStatus.TerrainViewBehind > 0) loadSawView = true;
                if ((loadSawView || GameStatus.TerrainBehind == 0) && GameStatus.TerrainViewBehind == 0 && loadView < 0) { loadView = now; GameStatus.Lines["~loadbake view"] = $"no in-view terrain nodes behind {now:F2} s after entering play mode"; }
                if (GameStatus.TerrainBehind == 0 && loadClear < 0) { loadClear = now; GameStatus.Lines["~loadbake clear"] = $"no terrain nodes behind {now:F2} s after entering play mode"; }
                bool settled = false;
                foreach (var w in Unity.Entities.World.All)
                    if (w.Name == GameSettings.ViewClient) settled = w.GetExistingSystemManaged<TerrainViewSystem>()?.Settled(cam) ?? false;
                if (!settled || GameStatus.TerrainBehind > 0) return true;
                GameStatus.Lines["~loadbake refined"] = $"terrain refined around spawn {now:F2} s after entering play mode";
                Shot(cam, dir, "loadbake-settled", 1280, 720);
                File.WriteAllText(Path.Combine(dir, "stats.txt"), Status());
                Finish(0);
                loadStep = 3;
            }
            return true;
        }
    }
}
