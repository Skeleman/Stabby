using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float StylesHour = 15f, StylesNearM = 15f, StylesNearUp = 3f, StylesNearSide = 0.35f, StylesMidM = 60f, StylesMidUp = 26f;

        static System.Collections.IEnumerator BuildingStylesTour(Camera cam, string dir)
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
            if (field == null) { GameStatus.Lines["~buildingstyles"] = GameStatus.Failure = "buildingstyles: no object field"; yield break; }
            int tb = field.Library.Objects.FindIndex(o => o.Id == "town-building"), house = field.Library.Objects.FindIndex(o => o.Id == "house");
            var plans = System.Threading.Tasks.Task.Run(() => field.TownPlans());
            while (!plans.IsCompleted) yield return null;
            if (plans.IsFaulted) { GameStatus.Lines["~buildingstyles"] = GameStatus.Failure = "buildingstyles: " + plans.Exception; yield break; }
            float Dist(TownPlan p) => new Vector2(p.X - home.x, p.Z - home.z).sqrMagnitude;
            int StyleOf(TownPlan p)
            {
                foreach (var m in p.Members)
                {
                    if (m.Def == tb) return m.Variant % Structures.Styles;
                    if (m.Def == house && m.Variant >= 16) return Structures.StyleOfHouse(m.Variant);
                }
                return Structures.StyleTemperate;
            }
            var civic = plans.Result.Where(p => p.Members.Count(m => m.Def == tb) >= 2).OrderByDescending(p => p.Members.Count(m => m.Def == tb)).ThenBy(Dist).FirstOrDefault();
            if (civic == null) { GameStatus.Lines["~buildingstyles"] = GameStatus.Failure = "buildingstyles: no town with role buildings"; yield break; }
            var focus = civic.Members.Where(m => m.Def == tb).OrderBy(m => m.Variant / Structures.Styles == Structures.Smithy ? 0 : 1).First();
            cam.fieldOfView = 60f;
            for (var w = ShowHour(StylesHour); w.MoveNext();) yield return null;
            var centre = new Vector3(focus.X, ground.HeightAt(focus.X, focus.Z), focus.Z);
            var front = new Vector3(2f * (focus.Qx * focus.Qz + focus.Qw * focus.Qy), 0, 1f - 2f * (focus.Qx * focus.Qx + focus.Qy * focus.Qy)).normalized;
            var side = new Vector3(-front.z, 0, front.x);
            var eye = centre + (front + side * StylesNearSide).normalized * StylesNearM;
            eye.y = Mathf.Max(ground.HeightAt(eye.x, eye.z), centre.y) + StylesNearUp;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(centre + Vector3.up * 2.5f - eye));
            for (var w = Settle(180); w.MoveNext();) yield return null;
            Shot(cam, null, "warmup");
            var sky = DayNightSystem.Shown;
            var roles = string.Join(",", civic.Members.Where(m => m.Def == tb).Select(m => $"{m.Variant / Structures.Styles}/{m.Variant % Structures.Styles}"));
            GameStatus.Lines["~buildingstyles"] = $"buildingstyles: {plans.Result.Length} towns, GV {WorldConfig.GeneratorVersion}\nclose: town {civic.X:F0},{civic.Z:F0} style {StyleOf(civic)} role/style {roles}, focus variant {focus.Variant}, pinned hour {sky.Hour:F2}";
            Shot(cam, dir, "building-styles-close");
            var regional = plans.Result.Where(p => StyleOf(p) == Structures.StyleAlpine || StyleOf(p) == Structures.StyleAdobe).OrderBy(Dist).FirstOrDefault();
            if (regional == null) { GameStatus.Lines["~buildingstyles mid"] = GameStatus.Failure = "buildingstyles: no alpine or adobe town"; yield break; }
            var mid = new Vector3(regional.X, ground.HeightAt(regional.X, regional.Z), regional.Z);
            var u = new Vector3(regional.Ux, 0, regional.Uz).normalized;
            var at = mid - u * StylesMidM + new Vector3(-u.z, 0, u.x) * 12f;
            at.y = Mathf.Max(ground.HeightAt(at.x, at.z), mid.y) + StylesMidUp;
            cam.transform.SetPositionAndRotation(at, Quaternion.LookRotation(mid + Vector3.up * 2f - at));
            for (var w = Settle(180); w.MoveNext();) yield return null;
            GameStatus.Lines["~buildingstyles mid"] = $"mid: town {regional.X:F0},{regional.Z:F0} style {StyleOf(regional)}, {regional.Members.Count} sites, {regional.Members.Count(m => m.Def == tb)} role buildings";
            Shot(cam, dir, "building-styles-mid");
        }
    }
}
