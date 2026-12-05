using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static System.Collections.IEnumerator GroundPadsTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            Ground ground = default;
            bool found = false;
            foreach (var w in Unity.Entities.World.All)
            {
                if (w.Name != GameSettings.ViewClient) continue;
                var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (q.CalculateEntityCount() != 1) continue;
                ground = q.GetSingleton<Ground>();
                found = true;
                break;
            }
            if (!found) { GameStatus.Lines["~pads"] = GameStatus.Failure = "pads: no ground"; yield break; }
            int at = DeepestPadNear(ground, 13946.5f, 14701.7f, out var p, out int count);
            if (at < 0) { GameStatus.Lines["~pads"] = GameStatus.Failure = "pads: none placed"; yield break; }
            var c = new Vector3(0.5f * (p.Ax + p.Bx), p.Ay, 0.5f * (p.Az + p.Bz));
            float reach = 0.5f * Mathf.Sqrt((p.Bx - p.Ax) * (p.Bx - p.Ax) + (p.Bz - p.Az) * (p.Bz - p.Az)) + p.W + p.T;
            Vector3 eye = default;
            float best = float.MinValue;
            for (int k = 0; k < 16; k++)
            {
                float a = k * Mathf.PI / 8f;
                var e = new Vector3(c.x + (reach + 9f) * Mathf.Cos(a), 0f, c.z + (reach + 9f) * Mathf.Sin(a));
                e.y = ground.HeightAt(e.x, e.z) + 2.2f;
                float worst = float.MaxValue;
                for (int s = 1; s < 16; s++)
                {
                    var q = Vector3.Lerp(e, c, s / 16f);
                    worst = Mathf.Min(worst, q.y - ground.HeightAt(q.x, q.z));
                }
                float score = Mathf.Min(worst, 1f) + 0.3f * (e.y - c.y);
                if (score > best) { best = score; eye = e; }
            }
            cam.fieldOfView = 60f;
            for (var w = ShowHour(TownShotHour); w.MoveNext();) yield return null;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(c - eye));
            for (var w = Settle(240); w.MoveNext();) yield return null;
            Shot(cam, null, "warmup");
            GameStatus.Lines["~pads"] = $"pads: {count} near, edit {at} H {p.H:F2} T {p.T:F2} W {p.W:F1} top {p.Ay:F1} at {c.x:F0},{c.z:F0} eye {eye.x:F0},{eye.y:F0},{eye.z:F0}, GV {WorldConfig.GeneratorVersion}";
            Shot(cam, dir, "groundpads-near");
            var dirXZ = new Vector3(eye.x - c.x, 0f, eye.z - c.z).normalized;
            var far = c + 120f * dirXZ;
            far.y = Mathf.Max(ground.HeightAt(far.x, far.z), c.y) + 28f;
            cam.transform.SetPositionAndRotation(far, Quaternion.LookRotation(c - far));
            for (var w = Settle(240); w.MoveNext();) yield return null;
            Shot(cam, null, "warmup");
            Shot(cam, dir, "groundpads-mid");
        }

        static int DeepestPadNear(Ground ground, float x, float z, out FeatureEdit p, out int count)
        {
            ref var g = ref ground.Blob.Value;
            int at = -1, near = -1;
            float nearD = float.MaxValue;
            count = 0;
            for (int k = 0; k < g.Edits.Length; k++)
            {
                var e = g.Edits[k];
                if (e.Shape != FeatureEdit.Pad) continue;
                float dx = 0.5f * (e.Ax + e.Bx) - x, dz = 0.5f * (e.Az + e.Bz) - z, d = dx * dx + dz * dz;
                if (d < nearD) { nearD = d; near = k; }
                if (d > 400f * 400f) continue;
                count++;
                if (at < 0 || e.H > g.Edits[at].H) at = k;
            }
            if (at < 0) at = near;
            p = at < 0 ? default : g.Edits[at];
            return at;
        }
    }
}
