using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float StylesHour = 15f, StylesNearM = 15f, StylesNearUp = 3f, StylesNearSide = 0.35f, StylesMidM = 40f, StylesMidUp = 14f, StylesCityBack = 1.15f, StylesCitySide = 0.35f, StylesCityUp = 0.55f;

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
                    if (m.Def == house) return Structures.StyleOfHouse(m.Variant);
                }
                return Structures.StyleTemperate;
            }
            var civic = plans.Result.Where(p => p.Members.Count(m => m.Def == tb) >= 2).OrderByDescending(p => p.Members.Count(m => m.Def == tb)).ThenBy(Dist).FirstOrDefault();
            if (civic == null) { GameStatus.Lines["~buildingstyles"] = GameStatus.Failure = "buildingstyles: no town with role buildings"; yield break; }
            var focus = civic.Members.Where(m => m.Def == tb).OrderBy(m => m.Variant / Structures.Styles == Structures.Smithy ? 0 : 1).First();
            var centre = new Vector3(focus.X, ground.HeightAt(focus.X, focus.Z), focus.Z);
            var front = new Vector3(2f * (focus.Qx * focus.Qz + focus.Qw * focus.Qy), 0, 1f - 2f * (focus.Qx * focus.Qx + focus.Qy * focus.Qy)).normalized;
            var side = new Vector3(-front.z, 0, front.x);
            var eye = centre + (front + side * StylesNearSide).normalized * StylesNearM;
            eye.y = Mathf.Max(ground.HeightAt(eye.x, eye.z), centre.y) + StylesNearUp;
            var poses = new System.Collections.Generic.List<string> { PoseLine("building-styles-close", eye, Quaternion.LookRotation(centre + Vector3.up * 2.5f - eye)) };
            var inside = centre - front + Vector3.up * 1.7f;
            poses.Add(PoseLine("building-styles-inside", inside, Quaternion.LookRotation(centre + front * 5f + Vector3.up * 1.3f - inside)));
            var roles = string.Join(",", civic.Members.Where(m => m.Def == tb).Select(m => $"{m.Variant / Structures.Styles}/{m.Variant % Structures.Styles}"));
            GameStatus.Lines["~buildingstyles"] = $"buildingstyles: {plans.Result.Length} towns, GV {WorldConfig.GeneratorVersion}\nclose: town {civic.X:F0},{civic.Z:F0} style {StyleOf(civic)} weather {field.WeatherAt(civic.X, civic.Z)} role/style {roles}, focus variant {focus.Variant}";
            foreach (var (style, name) in new[] { (Structures.StyleAdobe, "adobe"), (Structures.StyleAlpine, "alpine"), (Structures.StyleStilt, "stilt"), (Structures.StyleTemperate, "temperate") })
            {
                var town = plans.Result.Where(p => StyleOf(p) == style).OrderByDescending(p => p.Members.Count).ThenBy(Dist).FirstOrDefault();
                if (town == null) continue;
                var mid = new Vector3(town.X, ground.HeightAt(town.X, town.Z), town.Z);
                var u = new Vector3(town.Ux, 0, town.Uz).normalized;
                var at = mid - u * StylesMidM + new Vector3(-u.z, 0, u.x) * 12f;
                at.y = Mathf.Max(ground.HeightAt(at.x, at.z), mid.y) + StylesMidUp;
                poses.Add(PoseLine("building-styles-" + name, at, Quaternion.LookRotation(mid + Vector3.up * 2f - at)));
                GameStatus.Lines["~buildingstyles " + name] = $"{name}: town {town.X:F0},{town.Z:F0}, {town.Members.Count} sites, {town.Members.Count(m => m.Def == tb)} role buildings, weather {field.WeatherAt(town.X, town.Z)}";
                if (style == Structures.StyleAdobe || style == Structures.StyleTemperate) HouseClose(town, name, style == Structures.StyleAdobe);
            }
            var dry = plans.Result.Where(p => field.WeatherAt(p.X, p.Z) >> 4 == 2).OrderByDescending(p => field.WeatherAt(p.X, p.Z) & 15).ThenByDescending(p => p.Members.Count).FirstOrDefault();
            if (dry != null)
            {
                HouseClose(dry, "dust", false);
                GameStatus.Lines["~buildingstyles dust"] = $"dust: town {dry.X:F0},{dry.Z:F0} style {StyleOf(dry)}, weather {field.WeatherAt(dry.X, dry.Z)}";
            }
            void HouseClose(TownPlan town, string name, bool withInside)
            {
                int style = StyleOf(town);
                var homes = town.Members.Where(m => m.Def == house && Structures.StyleOfHouse(m.Variant) == style).OrderBy(m => (m.X - town.X) * (m.X - town.X) + (m.Z - town.Z) * (m.Z - town.Z)).ToArray();
                if (homes.Length == 0) return;
                var near = homes[0];
                var hc = new Vector3(near.X, ground.HeightAt(near.X, near.Z), near.Z);
                var hf = new Vector3(2f * (near.Qx * near.Qz + near.Qw * near.Qy), 0, 1f - 2f * (near.Qx * near.Qx + near.Qy * near.Qy)).normalized;
                var he = hc + (hf + new Vector3(-hf.z, 0, hf.x) * 0.6f).normalized * 11f;
                he.y = Mathf.Max(ground.HeightAt(he.x, he.z), hc.y) + 2.2f;
                poses.Add(PoseLine("building-styles-" + name + "-house", he, Quaternion.LookRotation(hc + Vector3.up * 2.4f - he)));
                if (withInside)
                {
                    var hi = hc - hf + Vector3.up * 1.7f;
                    poses.Add(PoseLine("building-styles-" + name + "-inside", hi, Quaternion.LookRotation(hc + hf * 5f + Vector3.up * 1.3f - hi)));
                }
                GameStatus.Lines["~buildingstyles " + name + " house"] = $"{name} house: {near.X:F0},{near.Z:F0} variant {near.Variant}";
            }
            var city = plans.Result.OrderByDescending(p => p.Tier).ThenByDescending(p => p.Members.Count).ThenBy(Dist).First();
            var cityMid = new Vector3(city.X, ground.HeightAt(city.X, city.Z), city.Z);
            var cityU = new Vector3(city.Ux, 0, city.Uz).normalized;
            var cityEye = cityMid - cityU * city.Radius * StylesCityBack + new Vector3(-cityU.z, 0, cityU.x) * city.Radius * StylesCitySide;
            cityEye.y = Mathf.Max(ground.HeightAt(cityEye.x, cityEye.z), cityMid.y) + city.Radius * StylesCityUp;
            poses.Add(PoseLine("building-styles-city", cityEye, Quaternion.LookRotation(cityMid - cityEye)));
            GameStatus.Lines["~buildingstyles city"] = $"city: tier {city.Tier} at {city.X:F0},{city.Z:F0} style {StyleOf(city)}, {city.Members.Count} sites, {city.Members.Count(m => m.Def == tb)} role buildings, {city.Members.Count(m => m.Def == house)} houses";
            string path = System.IO.Path.Combine(dir, "building-poses.txt");
            System.IO.File.WriteAllLines(path, poses);
            for (var w = PoseReplay(cam, dir, path, StylesHour); w.MoveNext();) yield return null;
        }
    }
}
