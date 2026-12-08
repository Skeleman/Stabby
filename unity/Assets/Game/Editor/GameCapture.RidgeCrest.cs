using Stabby.Viewer;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float RidgeMinM = 5500f, RidgeMaxM = 6200f, RidgeSideM = 150f;

        static System.Collections.IEnumerator RidgeCrestTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            cam.fieldOfView = 24f;
            var eye = new Vector3(11518f, 0f, 11542f);
            float h0 = GroundHeight(eye.x, eye.z);
            eye.y = h0 + 60f;
            Vector3 best = default;
            float bestRise = 0f;
            for (int a = 0; a < 360; a += 2)
            {
                var d = Quaternion.Euler(0, a, 0) * Vector3.forward;
                var side = new Vector3(d.z, 0, -d.x);
                for (float r = RidgeMinM; r <= RidgeMaxM; r += 50f)
                {
                    var p = eye + d * r;
                    float h = GroundHeight(p.x, p.z);
                    float prom = h - 0.5f * (GroundHeight(p.x + side.x * RidgeSideM, p.z + side.z * RidgeSideM) + GroundHeight(p.x - side.x * RidgeSideM, p.z - side.z * RidgeSideM));
                    if (prom < 15f || h < 40f || h > 600f) continue;
                    bool seen = true;
                    for (float t = 100f; t < r && seen; t += 100f) seen = GroundHeight(eye.x + d.x * t, eye.z + d.z * t) < eye.y + (h - eye.y) * t / r - 2f;
                    float ang = (h - eye.y) / r;
                    for (float t = r + 100f; t <= r + 3000f && seen; t += 100f) seen = (GroundHeight(eye.x + d.x * t, eye.z + d.z * t) - eye.y) / t < ang - 0.002f;
                    if (seen && prom > bestRise) { bestRise = prom; best = new Vector3(p.x, h, p.z); }
                }
            }
            GameStatus.Lines["~ridgecrest"] = $"ridgecrest: eye {eye.x:F0},{eye.y:F0},{eye.z:F0} crest {best.x:F0},{best.y:F0},{best.z:F0} prominence {bestRise:F0} range {Vector3.Distance(eye, best):F0}";
            if (bestRise <= 0f) yield break;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(best - eye));
            for (var w = Settle(360); w.MoveNext();) yield return null;
            for (int k = 0; k < 1800 && ObjectViewSystem.Pending > 0; k++) yield return null;
            for (var w = Settle(120); w.MoveNext();) yield return null;
            Shot(cam, null, "warmup");
            Shot(cam, dir, "ridgecrest", 800, 450);
        }
    }
}
