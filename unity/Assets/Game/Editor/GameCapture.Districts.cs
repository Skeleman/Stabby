using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static System.Collections.IEnumerator DistrictTour(Camera cam, string dir)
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
            if (field == null) { GameStatus.Lines["~districts"] = GameStatus.Failure = "districts: no object field"; yield break; }
            var plans = System.Threading.Tasks.Task.Run(() => field.TownPlans());
            while (!plans.IsCompleted) yield return null;
            if (plans.IsFaulted) { GameStatus.Lines["~districts"] = GameStatus.Failure = "districts: " + plans.Exception; yield break; }
            var crafted = plans.Result.Where(p => p.CraftArc > 0).ToArray();
            if (crafted.Length == 0) { GameStatus.Lines["~districts"] = GameStatus.Failure = "districts: no craft quarter"; yield break; }
            var t = crafted.OrderByDescending(p => p.Tier).ThenBy(p => new Vector2(p.X - home.x, p.Z - home.z).sqrMagnitude).First();
            string tag = "districts-s" + (System.Environment.GetEnvironmentVariable("STABBY_SEED") ?? "x") + "-";
            float y = ground.HeightAt(t.X, t.Z);
            var c = new Vector3(t.X, y, t.Z);
            t.Ray(t.CraftFrom + t.CraftArc / 2, 1f, out float ax, out float az);
            t.Ray(t.CraftFrom + (t.CraftArc + 1) / 2, 1f, out float bx, out float bz);
            var dirOut = new Vector3(ax + bx - 2 * t.X, 0, az + bz - 2 * t.Z).normalized;
            float qx = t.X + dirOut.x * t.Radius * 0.6f, qz = t.Z + dirOut.z * t.Radius * 0.6f;
            var quarter = new Vector3(qx, ground.HeightAt(qx, qz), qz);
            cam.fieldOfView = 60f;
            for (var w = ShowHour(TownShotHour); w.MoveNext();) yield return null;
            GameStatus.Lines["~districts"] = $"districts: {crafted.Length}/{plans.Result.Length} towns with a craft quarter, shown tier {t.Tier} at {t.X:F0},{t.Z:F0} radius {t.Radius:F0}, craft sectors {t.CraftFrom}+{t.CraftArc}, quarter centre {qx:F0},{qz:F0}, GV {WorldConfig.GeneratorVersion}";
            var above = c + Vector3.up * (t.Radius * 2.1f + 20f) + dirOut * (t.Radius * 0.3f);
            for (var w = Pose(cam, above, c, dir, tag + "above"); w.MoveNext();) yield return null;
            var oblique = c + dirOut * (t.Radius * 1.6f + 20f) + Vector3.up * (t.Radius * 0.8f + 18f);
            oblique.y = Mathf.Max(oblique.y, ground.HeightAt(oblique.x, oblique.z) + 12f);
            for (var w = Pose(cam, oblique, (quarter + c) * 0.5f, dir, tag + "oblique"); w.MoveNext();) yield return null;
        }
    }
}
