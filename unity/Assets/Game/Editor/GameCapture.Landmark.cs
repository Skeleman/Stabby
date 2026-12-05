using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static System.Collections.IEnumerator LandmarkTour(Camera cam, string dir)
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
            if (field == null) { GameStatus.Lines["~landmark"] = GameStatus.Failure = "landmark: no object field"; yield break; }
            var plans = System.Threading.Tasks.Task.Run(() => field.TownPlans());
            while (!plans.IsCompleted) yield return null;
            if (plans.IsFaulted) { GameStatus.Lines["~landmark"] = GameStatus.Failure = "landmark: " + plans.Exception; yield break; }
            bool IsMark(int def) => field.Library.Objects[def].Id == "town-landmark";
            var marks = plans.Result.Where(t => t.Members.Any(m => IsMark(m.Def))).Select(t => (t, m: t.Members.First(m => IsMark(m.Def)))).ToList();
            GameStatus.Lines["~landmark"] = $"landmark: {marks.Count} of {plans.Result.Length} towns, GV {WorldConfig.GeneratorVersion}";
            if (marks.Count == 0) { GameStatus.Failure = "landmark: no town landmark"; yield break; }
            var (town, mark) = marks.OrderByDescending(p => p.t.Tier).ThenBy(p => new Vector2(p.t.X - home.x, p.t.Z - home.z).sqrMagnitude).First();
            string tag = "landmark-s" + (System.Environment.GetEnvironmentVariable("STABBY_SEED") ?? "x") + "-";
            cam.fieldOfView = 60f;
            for (var w = ShowHour(TownShotHour); w.MoveNext();) yield return null;
            GameStatus.Lines["~landmark pick"] = $"pick: town tier {town.Tier} at {town.X:F0},{town.Z:F0}, landmark {mark.X:F0},{mark.Y:F1},{mark.Z:F0}";
            var at = new Vector3(mark.X, mark.Y + 8f, mark.Z);
            var near = ClearEye(ground, at, 34f, mark.Y + 6f, out _);
            for (var w = Pose(cam, near, at, dir, tag + "near"); w.MoveNext();) yield return null;
            var far = ClearEye(ground, at, town.Radius + 260f, mark.Y + 70f, out _);
            for (var w = Pose(cam, far, at, dir, tag + "far"); w.MoveNext();) yield return null;
        }
    }
}
