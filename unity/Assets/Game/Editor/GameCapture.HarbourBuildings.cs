using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float HarbourNearM = 17f, HarbourNearUp = 3.5f, HarbourNearSide = 0.5f, HarbourMidOut = 45f, HarbourMidUp = 24f;

        static System.Collections.IEnumerator HarbourBuildingsTour(Camera cam, string dir)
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
            if (field == null) { GameStatus.Lines["~harbour"] = GameStatus.Failure = "harbour: no object field"; yield break; }
            int hb = field.Library.Objects.FindIndex(o => o.Id == "harbour-building");
            var plans = System.Threading.Tasks.Task.Run(() => field.TownPlans());
            while (!plans.IsCompleted) yield return null;
            if (plans.IsFaulted) { GameStatus.Lines["~harbour"] = GameStatus.Failure = "harbour: " + plans.Exception; yield break; }
            var built = plans.Result.Where(p => p.Members.Any(m => m.Def == hb)).ToArray();
            if (built.Length == 0) { GameStatus.Lines["~harbour"] = GameStatus.Failure = "harbour: no town with harbour buildings"; yield break; }
            var t = built.OrderByDescending(p => p.Members.Count(m => m.Def == hb)).ThenBy(p => new Vector2(p.X - home.x, p.Z - home.z).sqrMagnitude).First();
            string tag = "harbour-s" + (System.Environment.GetEnvironmentVariable("STABBY_SEED") ?? "x") + "-";
            cam.fieldOfView = 60f;
            for (var w = ShowHour(TownShotHour); w.MoveNext();) yield return null;
            var members = t.Members.Where(m => m.Def == hb).ToArray();
            GameStatus.Lines["~harbour"] = $"harbour: {built.Length}/{plans.Result.Length} towns with harbour buildings, shown tier {t.Tier} at {t.X:F0},{t.Z:F0}, role/style {string.Join(",", members.Select(m => $"{m.Variant / Structures.Styles}/{m.Variant % Structures.Styles}"))}, GV {WorldConfig.GeneratorVersion}";
            foreach (var (role, name) in new[] { (Structures.Warehouse, "warehouse"), (Structures.BoatShed, "boatshed") })
            {
                var pick = members.Where(m => m.Variant / Structures.Styles == role).ToArray();
                if (pick.Length == 0) continue;
                var m = pick[0];
                var c = new Vector3(m.X, ground.HeightAt(m.X, m.Z), m.Z);
                var front = new Vector3(2f * (m.Qx * m.Qz + m.Qw * m.Qy), 0, 1f - 2f * (m.Qx * m.Qx + m.Qy * m.Qy)).normalized;
                var eye = c + (front + new Vector3(-front.z, 0, front.x) * HarbourNearSide).normalized * HarbourNearM;
                eye.y = Mathf.Max(ground.HeightAt(eye.x, eye.z), c.y) + HarbourNearUp;
                for (var w = Pose(cam, eye, c + Vector3.up * 2.5f, dir, tag + name); w.MoveNext();) yield return null;
            }
            t.Ray(t.HarbourFrom + t.HarbourArc / 2, 1f, out float ax, out float az);
            t.Ray(t.HarbourFrom + (t.HarbourArc + 1) / 2, 1f, out float bx, out float bz);
            var outDir = new Vector3(ax + bx - 2 * t.X, 0, az + bz - 2 * t.Z).normalized;
            float mx = members.Average(m => m.X), mz = members.Average(m => m.Z);
            var quarter = new Vector3(mx, ground.HeightAt(mx, mz), mz);
            var mid = quarter + (outDir + new Vector3(-outDir.z, 0, outDir.x) * 0.4f).normalized * HarbourMidOut + Vector3.up * HarbourMidUp;
            mid.y = Mathf.Max(mid.y, ground.HeightAt(mid.x, mid.z) + 12f);
            for (var w = Pose(cam, mid, quarter, dir, tag + "mid"); w.MoveNext();) yield return null;
        }
    }
}
