using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static readonly (string id, float near)[] RemoteSites = { ("lost-camp", 9f), ("ranger-hut", 14f), ("summit-cairn", 10f), ("castaway-wreck", 22f) };

        static System.Collections.IEnumerator RemoteSitesTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            ObjectField field = null;
            Ground ground = default;
            foreach (var w in Unity.Entities.World.All)
            {
                var f = w.Name == GameSettings.ViewClient ? w.GetExistingSystemManaged<ObjectColumnsSystem>()?.Field : null;
                var q = f == null ? default : w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (f == null || q.CalculateEntityCount() != 1) continue;
                field = f;
                ground = q.GetSingleton<Ground>();
                break;
            }
            if (field == null) { GameStatus.Lines["~remote"] = GameStatus.Failure = "remote: no object field"; yield break; }
            var job = System.Threading.Tasks.Task.Run(() => field.Discoveries());
            while (!job.IsCompleted) yield return null;
            if (job.IsFaulted) { GameStatus.Lines["~remote"] = GameStatus.Failure = "remote: " + job.Exception; yield break; }
            cam.fieldOfView = 60f;
            for (var w = ShowHour(BurntCampHour, BurntCampMoon); w.MoveNext();) yield return null;
            var sky = DayNightSystem.Shown;
            var sun = new Vector3(sky.SunX, 0, sky.SunZ);
            if (sun.sqrMagnitude < 1e-6f) sun = Vector3.forward;
            sun.Normalize();
            var side = new Vector3(sun.z, 0, -sun.x);
            bool warm = false;
            foreach (var (id, near) in RemoteSites)
            {
                int def = field.Library.Objects.FindIndex(o => o.Id == id);
                var all = job.Result.Where(o => o.Def == def).ToArray();
                if (all.Length == 0) { GameStatus.Lines["~remote " + id] = $"{id}: none placed"; continue; }
                var s = all.OrderBy(o => new Vector2(o.X - home.x, o.Z - home.z).sqrMagnitude).First();
                float baseY = ground.HeightAt(s.X, s.Z);
                var centre = new Vector3(s.X, baseY, s.Z);
                var eye = centre + (sun + side * BurntCampSide).normalized * near;
                eye.y = Mathf.Max(ground.HeightAt(eye.x, eye.z) + BurntCampEyeUp, baseY + near * 0.3f);
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(centre + Vector3.up * BurntCampAimUp - eye));
                for (var w = Settle(warm ? 150 : 240); w.MoveNext();) yield return null;
                if (!warm) { Shot(cam, null, "warmup"); warm = true; }
                GameStatus.Lines["~remote " + id] = $"{id}: {all.Length} placed, shown {s.X:F0},{s.Z:F0} size {s.Size:F1} variant {s.Variant}, GV {WorldConfig.GeneratorVersion}";
                Shot(cam, dir, id);
            }
        }
    }
}
