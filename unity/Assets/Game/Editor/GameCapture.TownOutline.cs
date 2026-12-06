using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static System.Collections.IEnumerator TownOutlineTour(Camera cam, string dir)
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
            if (field == null) { GameStatus.Lines["~townoutline"] = GameStatus.Failure = "townoutline: no object field"; yield break; }
            var plans = System.Threading.Tasks.Task.Run(() => field.TownPlans());
            while (!plans.IsCompleted) yield return null;
            if (plans.IsFaulted) { GameStatus.Lines["~townoutline"] = GameStatus.Failure = "townoutline: " + plans.Exception; yield break; }
            if (plans.Result.Length == 0) { GameStatus.Lines["~townoutline"] = GameStatus.Failure = "townoutline: no towns"; yield break; }
            var at = System.Environment.GetEnvironmentVariable("STABBY_TOWN_AT")?.Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            var t = at != null && at.Length == 2
                ? plans.Result.OrderBy(p => new Vector2(p.X - at[0], p.Z - at[1]).sqrMagnitude).First()
                : plans.Result.OrderByDescending(p => p.Tier >= 2 ? 1 : 0).ThenBy(p => new Vector2(p.X - home.x, p.Z - home.z).sqrMagnitude).First();
            string tag = (System.Environment.GetEnvironmentVariable("STABBY_TOWN_TAG") ?? "townoutline") + "-s" + (System.Environment.GetEnvironmentVariable("STABBY_SEED") ?? "x") + "-";
            float y = ground.HeightAt(t.X, t.Z);
            var c = new Vector3(t.X, y, t.Z);
            var side = new Vector3(-t.Uz, 0, t.Ux);
            cam.fieldOfView = 60f;
            for (var w = ShowHour(TownShotHour); w.MoveNext();) yield return null;
            GameStatus.Lines["~townoutline"] = $"townoutline: {plans.Result.Length} towns, shown tier {t.Tier} at {t.X:F0},{t.Z:F0} radius {t.Radius:F0} wall {t.WallM:F0}, GV {WorldConfig.GeneratorVersion}";
            var above = c + Vector3.up * (t.Radius * 2.1f + 20f) - side * (t.Radius * 0.15f);
            for (var w = Pose(cam, above, c, dir, tag + "above"); w.MoveNext();) yield return null;
            var oblique = c + side * (t.Radius * 1.5f + 20f) + Vector3.up * (t.Radius * 0.9f + 18f);
            oblique.y = Mathf.Max(oblique.y, ground.HeightAt(oblique.x, oblique.z) + 12f);
            for (var w = Pose(cam, oblique, c, dir, tag + "oblique"); w.MoveNext();) yield return null;
        }
    }
}
