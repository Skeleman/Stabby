using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float BurntCampHour = 10f, BurntCampMoon = 0.5f, BurntCampEyeUp = 1.7f, BurntCampNearM = 8.5f, BurntCampAimUp = 0.3f, BurntCampSide = 0.6f, BurntCampMidM = 20f, BurntCampMidUp = 8f;

        static System.Collections.IEnumerator BurntCampTour(Camera cam, string dir)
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
            if (field == null) { GameStatus.Lines["~burntcamp"] = GameStatus.Failure = "burntcamp: no object field"; yield break; }
            int def = field.Library.Objects.FindIndex(o => o.Id == "burnt-camp");
            GameStatus.Lines["~burntcamp"] = "burntcamp: placing discoveries";
            var job = System.Threading.Tasks.Task.Run(() => field.Discoveries());
            while (!job.IsCompleted) yield return null;
            if (job.IsFaulted) { GameStatus.Lines["~burntcamp"] = GameStatus.Failure = "burntcamp: " + job.Exception; yield break; }
            var all = job.Result.Where(o => o.Def == def).ToArray();
            if (all.Length == 0) { GameStatus.Lines["~burntcamp"] = GameStatus.Failure = "burntcamp: none placed in this world"; yield break; }
            var s = all.OrderBy(o => new Vector2(o.X - home.x, o.Z - home.z).sqrMagnitude).First();
            float baseY = ground.HeightAt(s.X, s.Z);
            var centre = new Vector3(s.X, baseY, s.Z);
            GameStatus.Lines["~burntcamp"] = $"burntcamp: {all.Length} placed, settling at {s.X:F0},{s.Z:F0}";
            cam.fieldOfView = 60f;
            for (var w = ShowHour(BurntCampHour, BurntCampMoon); w.MoveNext();) yield return null;
            var sky = DayNightSystem.Shown;
            var sun = new Vector3(sky.SunX, 0, sky.SunZ);
            if (sun.sqrMagnitude < 1e-6f) sun = Vector3.forward;
            sun.Normalize();
            var side = new Vector3(sun.z, 0, -sun.x);
            var eye = centre + (sun + side * BurntCampSide).normalized * BurntCampNearM;
            eye.y = Mathf.Max(ground.HeightAt(eye.x, eye.z) + BurntCampEyeUp, baseY + 1.6f);
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(centre + Vector3.up * BurntCampAimUp - eye));
            for (var w = Settle(180); w.MoveNext();) yield return null;
            Shot(cam, null, "warmup");
            sky = DayNightSystem.Shown;
            GameStatus.Lines["~burntcamp"] = $"burntcamp: {all.Length} placed, shown {s.X:F0},{s.Z:F0} size {s.Size:F1} variant {s.Variant}, ground {baseY:F2}, GV {WorldConfig.GeneratorVersion}, pinned hour {sky.Hour:F2}";
            Shot(cam, dir, "burntcamp-close");
            var mid = centre + (sun - side * BurntCampSide).normalized * BurntCampMidM;
            mid.y = Mathf.Max(ground.HeightAt(mid.x, mid.z), baseY) + BurntCampMidUp;
            cam.transform.SetPositionAndRotation(mid, Quaternion.LookRotation(centre - mid));
            for (var w = Settle(120); w.MoveNext();) yield return null;
            Shot(cam, dir, "burntcamp-mid");
        }
    }
}
