using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float BurrowColonyHour = 10f, BurrowColonyMoon = 0.5f, BurrowColonyEyeUp = 2.2f, BurrowColonyNearM = 9f, BurrowColonyAimUp = -0.5f, BurrowColonySide = 0.35f, BurrowColonyMidM = 22f, BurrowColonyMidUp = 7f, BurrowColonySlopeM = 12f;

        static System.Collections.IEnumerator BurrowColonyTour(Camera cam, string dir)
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
            if (field == null) { GameStatus.Lines["~burrowcolony"] = GameStatus.Failure = "burrowcolony: no object field"; yield break; }
            int def = field.Library.Objects.FindIndex(o => o.Id == "burrow-colony");
            var job = System.Threading.Tasks.Task.Run(() => field.Discoveries());
            while (!job.IsCompleted) yield return null;
            if (job.IsFaulted) { GameStatus.Lines["~burrowcolony"] = GameStatus.Failure = "burrowcolony: " + job.Exception; yield break; }
            var all = job.Result.Where(o => o.Def == def).ToArray();
            if (all.Length == 0) { GameStatus.Lines["~burrowcolony"] = GameStatus.Failure = "burrowcolony: none placed in this world"; yield break; }
            var s = all.OrderBy(o => new Vector2(o.X - home.x, o.Z - home.z).sqrMagnitude).First();
            float baseY = ground.HeightAt(s.X, s.Z);
            var centre = new Vector3(s.X, baseY, s.Z);
            cam.fieldOfView = 60f;
            for (var w = ShowHour(BurrowColonyHour, BurrowColonyMoon); w.MoveNext();) yield return null;
            var sky = DayNightSystem.Shown;
            var sun = new Vector3(sky.SunX, 0, sky.SunZ);
            if (sun.sqrMagnitude < 1e-6f) sun = Vector3.forward;
            sun.Normalize();
            var side = new Vector3(sun.z, 0, -sun.x);
            var eye = centre + (sun + side * BurrowColonySide).normalized * BurrowColonyNearM;
            eye.y = ground.HeightAt(eye.x, eye.z) + BurrowColonyEyeUp;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(centre + Vector3.up * BurrowColonyAimUp - eye));
            for (var w = Settle(180); w.MoveNext();) yield return null;
            Shot(cam, null, "warmup");
            sky = DayNightSystem.Shown;
            GameStatus.Lines["~burrowcolony"] = $"burrowcolony: {all.Length} placed, shown {s.X:F0},{s.Z:F0} size {s.Size:F1} variant {s.Variant}, ground {baseY:F2} fit {field.BurrowColonyFit(s.X, s.Z):F2}, GV {WorldConfig.GeneratorVersion}, pinned hour {sky.Hour:F2}";
            Shot(cam, dir, "burrowcolony");
            eye = centre + (sun - side * BurrowColonySide).normalized * BurrowColonyMidM;
            eye.y = ground.HeightAt(eye.x, eye.z) + BurrowColonyMidUp;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(centre - eye));
            for (var w = Settle(120); w.MoveNext();) yield return null;
            Shot(cam, dir, "burrowcolony-mid");
            var t = all.OrderByDescending(o => o.Qx * o.Qx + o.Qz * o.Qz).First();
            centre = new Vector3(t.X, ground.HeightAt(t.X, t.Z), t.Z);
            eye = centre + (sun + side * BurrowColonySide).normalized * BurrowColonySlopeM;
            eye.y = ground.HeightAt(eye.x, eye.z) + BurrowColonyEyeUp;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(centre + Vector3.up * BurrowColonyAimUp - eye));
            for (var w = Settle(180); w.MoveNext();) yield return null;
            GameStatus.Lines["~burrowslope"] = $"burrowslope: shown {t.X:F0},{t.Z:F0} tilt {2 * Mathf.Asin(Mathf.Sqrt(t.Qx * t.Qx + t.Qz * t.Qz)) * Mathf.Rad2Deg:F1} deg";
            Shot(cam, dir, "burrowcolony-slope");
        }
    }
}
