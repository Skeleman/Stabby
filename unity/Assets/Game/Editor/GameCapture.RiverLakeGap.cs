using System.Collections.Generic;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static System.Collections.IEnumerator RiverLakeGapTour(Camera cam, string dir)
        {
            var server = ServerWorld();
            var lines = new List<string>();
            string tag = $"gv{Stabby.World.WorldConfig.GeneratorVersion}";
            GameStatus.HoldCamera = true;
            cam.fieldOfView = 60f;
            PrecipSystem.PinnedPrecip = 0f;
            PrecipSystem.PinnedCover = 0.2f;
            var eye = new Vector3(9795f, 1068f, 10877f);
            var along = new Vector3(0.63f, 0f, -0.77f).normalized;
            if (server != null) PlaceServerPlayers(server, new Vector2(eye.x, eye.z));
            for (var w = ShowHour(16.7f); w.MoveNext();) yield return null;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(along) * Quaternion.Euler(21.6f, 0, 0));
            var ray = cam.ViewportPointToRay(new Vector3(850f / 1280f, 1f - 310f / 720f, 0));
            var hit = eye;
            for (float r = 0; r < 8000f; r += 5f)
            {
                var p = ray.origin + ray.direction * r;
                if (p.y <= GroundHeight(p.x, p.z)) { hit = p; break; }
            }
            for (var w = Settle(360); w.MoveNext();) yield return null;
            for (int k = 0; k < 1800 && ObjectViewSystem.Pending > 0; k++) yield return null;
            for (var w = Settle(120); w.MoveNext();) yield return null;
            Shot(cam, null, "warmup");
            Shot(cam, dir, $"rivlake-far-{tag}", 1280, 720);
            lines.Add($"rivlake-far-{tag}: eye {eye.x:F0},{eye.y:F0},{eye.z:F0}, gap ray hits {hit.x:F0},{hit.y:F1},{hit.z:F0}");
            var back = new Vector3(eye.x - hit.x, 0, eye.z - hit.z).normalized;
            var near = hit + back * 420f;
            near.y = Mathf.Max(GroundHeight(near.x, near.z), hit.y) + 160f;
            if (server != null) PlaceServerPlayers(server, new Vector2(hit.x, hit.z));
            cam.transform.SetPositionAndRotation(near, Quaternion.LookRotation(hit - near));
            for (var w = Settle(360); w.MoveNext();) yield return null;
            for (int k = 0; k < 1800 && ObjectViewSystem.Pending > 0; k++) yield return null;
            for (var w = Settle(120); w.MoveNext();) yield return null;
            Shot(cam, null, "warmup");
            Shot(cam, dir, $"rivlake-near-{tag}", 1280, 720);
            lines.Add($"rivlake-near-{tag}: eye {near.x:F0},{near.y:F0},{near.z:F0} looking at {hit.x:F0},{hit.z:F0}");
            PrecipSystem.PinnedPrecip = null;
            PrecipSystem.PinnedCover = null;
            GameStatus.Lines["~rivlake-tour"] = string.Join("\n", lines);
        }
    }
}
