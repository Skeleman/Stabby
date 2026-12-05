using System.Collections.Generic;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float PoolOutlineBack = 2.6f, PoolOutlineBackM = 5f, PoolOutlineRise = 0.95f;

        static System.Collections.IEnumerator PoolOutlineTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            ObjectField field = null;
            foreach (var w in Unity.Entities.World.All)
                if (w.Name == GameSettings.ViewClient) field = w.GetExistingSystemManaged<ObjectColumnsSystem>()?.Field;
            if (field == null) { GameStatus.Lines["~pooloutline"] = GameStatus.Failure = "pooloutline: no object field"; yield break; }
            var job = System.Threading.Tasks.Task.Run(() => field.Discoveries());
            while (!job.IsCompleted) yield return null;
            if (job.IsFaulted) { GameStatus.Lines["~pooloutline"] = GameStatus.Failure = "pooloutline: " + job.Exception; yield break; }
            int[] kinds = { ObjectField.Spring, ObjectField.Geyser, ObjectField.MudPot };
            string[] names = { "pool-spring", "pool-geyser", "pool-mud" };
            var lines = new List<string> { $"GV {WorldConfig.GeneratorVersion}" };
            cam.fieldOfView = 60f;
            for (var e = ShowHour(PinnedMidday); e.MoveNext();) yield return null;
            for (int k = 0; k < kinds.Length; k++)
            {
                var pick = default(ObjectInstance);
                float best = float.MaxValue;
                foreach (var o in job.Result)
                {
                    if (!field.IsVent(o) || field.VentKind(o) != kinds[k]) continue;
                    float d = new Vector2(o.X - home.x, o.Z - home.z).sqrMagnitude;
                    if (d < best) { best = d; pick = o; }
                }
                if (best == float.MaxValue) { lines.Add(names[k] + ": none placed"); continue; }
                var pools = new List<float>();
                field.SpringPoolsAt(pick, pools);
                var c = new Vector3(pools[0], pools[4], pools[1]);
                if (kinds[k] == ObjectField.Geyser)
                {
                    Structures.GeyserCycle(field.VentSeed(pick), out float interval, out float duration, out float offset);
                    TerrainViewSystem.ClockOverride = offset + duration + 0.5 * (interval - duration);
                }
                float back = PoolOutlineBack * pools[3] + PoolOutlineBackM;
                var eye = new Vector3(c.x + 0.6f * back, 0, c.z - 0.8f * back);
                eye.y = GroundHeight(pick.X, pick.Z) + PoolOutlineRise * back;
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(new Vector3(c.x, GroundHeight(pick.X, pick.Z), c.z) - eye));
                for (var e = Settle(600); e.MoveNext();) yield return null;
                Shot(cam, null, "warmup");
                Shot(cam, dir, names[k]);
                TerrainViewSystem.ClockOverride = null;
                lines.Add($"{names[k]}: at {c.x:F0},{c.z:F0} radius {pools[2]:F1} m, level {pools[4]:F2} m, eye {back:F0} m back");
            }
            GameStatus.Lines["~pooloutline"] = string.Join("\n", lines);
        }
    }
}
