using System.Linq;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float TollHour = 10.5f, TollMoon = 0.5f, TollEyeM = 16f, TollEyeUp = 3f, TollAimUp = 1.6f, TollHighUp = 22f, TollHighBack = 6f;

        static System.Collections.IEnumerator TollHouseTour(Camera cam, string dir)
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
            if (field == null) { GameStatus.Lines["~tollhouse"] = GameStatus.Failure = "tollhouse: no object field"; yield break; }
            var job = System.Threading.Tasks.Task.Run(() => field.TollHouses());
            while (!job.IsCompleted) yield return null;
            if (job.IsFaulted) { GameStatus.Lines["~tollhouse"] = GameStatus.Failure = "tollhouse: " + job.Exception; yield break; }
            var all = job.Result;
            if (all.Length == 0) { GameStatus.Lines["~tollhouse"] = GameStatus.Failure = "tollhouse: none placed in this world"; yield break; }
            var s = all.OrderBy(o => new Vector2(o.X - home.x, o.Z - home.z).sqrMagnitude).First();
            float baseY = ground.HeightAt(s.X, s.Z);
            var centre = new Vector3(s.X, baseY, s.Z);
            field.RoadSide(s.X, s.Z, out float rx, out float rz);
            var toRoad = new Vector3(rx - s.X, 0, rz - s.Z);
            if (toRoad.sqrMagnitude < 1e-4f) toRoad = Vector3.forward;
            toRoad.Normalize();
            var along = new Vector3(toRoad.z, 0, -toRoad.x);
            cam.fieldOfView = 55f;
            for (var w = ShowHour(TollHour, TollMoon); w.MoveNext();) yield return null;
            var eye = centre + (toRoad * 1.2f + along).normalized * TollEyeM;
            eye.y = Mathf.Max(ground.HeightAt(eye.x, eye.z), baseY) + TollEyeUp;
            var aim = centre + Vector3.up * TollAimUp;
            for (int i = 0; i < 40 && !Clear(ground, eye, aim); i++) eye.y += 0.25f;
            var high = centre + new Vector3(0, TollHighUp, -TollHighBack);
            cam.transform.SetPositionAndRotation(high, Quaternion.LookRotation(centre - high));
            for (var w = Settle(240); w.MoveNext();) yield return null;
            Shot(cam, null, "warmup");
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(aim - eye));
            for (var w = Settle(120); w.MoveNext();) yield return null;
            GameStatus.Lines["~tollhouse"] = $"tollhouse: {all.Length} placed, shown {s.X:F0},{s.Z:F0} size {s.Size:F1} variant {s.Variant}, ground {baseY:F2} y {s.Y:F2}, road {Mathf.Sqrt((rx - s.X) * (rx - s.X) + (rz - s.Z) * (rz - s.Z)):F1} m, GV {WorldConfig.GeneratorVersion}";
            Shot(cam, dir, "tollhouse");
        }
    }
}
