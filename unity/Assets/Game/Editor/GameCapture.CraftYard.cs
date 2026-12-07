using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float YardEyeM = 11f, YardEyeUp = 1.7f, YardAimUp = 0.8f, YardHighM = 14f, YardHighUp = 16f;

        static System.Collections.IEnumerator CraftYardTour(Camera cam, string dir)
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
            if (field == null) { GameStatus.Lines["~craftyard"] = GameStatus.Failure = "craftyard: no object field"; yield break; }
            var plans = System.Threading.Tasks.Task.Run(() => field.TownPlans());
            while (!plans.IsCompleted) yield return null;
            if (plans.IsFaulted) { GameStatus.Lines["~craftyard"] = GameStatus.Failure = "craftyard: " + plans.Exception; yield break; }
            var lib = field.Library;
            int yardDef = lib.Objects.FindIndex(o => o.Id == "craft-yard");
            int yards = plans.Result.Sum(p => p.Members.Count(m => m.Def == yardDef));
            var pose = System.Environment.GetEnvironmentVariable("STABBY_YARD_POSE")?.Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            float yx, yz, cx, cz;
            if (pose != null && pose.Length == 4) { yx = pose[0]; yz = pose[1]; cx = pose[2]; cz = pose[3]; }
            else
            {
                var crafted = plans.Result.Where(p => p.CraftArc > 0 && p.Members.Any(m => m.Def == yardDef)).ToArray();
                if (crafted.Length == 0) { GameStatus.Lines["~craftyard"] = GameStatus.Failure = "craftyard: no town with a craft yard"; yield break; }
                var t = crafted.OrderByDescending(p => p.Tier).ThenBy(p => new Vector2(p.X - home.x, p.Z - home.z).sqrMagnitude).First();
                var y0 = t.Members.Where(m => m.Def == yardDef).OrderBy(m => new Vector2(m.X - t.X, m.Z - t.Z).sqrMagnitude).First();
                yx = y0.X; yz = y0.Z; cx = t.X; cz = t.Z;
            }
            float gy = ground.HeightAt(yx, yz);
            var yard = new Vector3(yx, gy, yz);
            var inward = new Vector3(cx - yx, 0, cz - yz);
            if (inward.sqrMagnitude < 1e-4f) inward = Vector3.forward;
            inward.Normalize();
            var side = new Vector3(inward.z, 0, -inward.x);
            cam.fieldOfView = 60f;
            for (var w = ShowHour(TownShotHour); w.MoveNext();) yield return null;
            GameStatus.Lines["~craftyard"] = string.Format(System.Globalization.CultureInfo.InvariantCulture, "craftyard: {0} yards, pose {1:F1},{2:F1},{3:F1},{4:F1}, GV {5}", yards, yx, yz, cx, cz, WorldConfig.GeneratorVersion);
            var eye = yard + (inward + side * 0.5f).normalized * YardEyeM;
            eye.y = ground.HeightAt(eye.x, eye.z) + YardEyeUp;
            var aim = yard + Vector3.up * YardAimUp;
            for (int i = 0; i < 40 && !Clear(ground, eye, aim); i++) eye.y += 0.25f;
            var high = yard + (inward - side * 0.4f).normalized * YardHighM + Vector3.up * YardHighUp;
            high.y = Mathf.Max(high.y, ground.HeightAt(high.x, high.z) + 10f);
            for (var w = Pose(cam, high, yard, dir, "craftyard-raised"); w.MoveNext();) yield return null;
            for (var w = Pose(cam, eye, aim, dir, "craftyard-eye"); w.MoveNext();) yield return null;
        }
    }
}
