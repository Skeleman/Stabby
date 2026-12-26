using System.Globalization;
using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float PairBack = 1.25f, PairUp = 0.85f, PairSide = 0.35f;
        static readonly string[] PairTiers = { "hamlet", "village", "town", "city" };

        static System.Collections.IEnumerator TownPairsTour(Camera cam, string dir)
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
            if (field == null) { GameStatus.Lines["~townpairs"] = GameStatus.Failure = "townpairs: no object field"; yield break; }
            var poses = new System.Collections.Generic.List<(string name, Vector3 eye, Vector3 at)>();
            var given = System.Environment.GetEnvironmentVariable("STABBY_TOWN_POSES");
            if (!string.IsNullOrEmpty(given))
            {
                foreach (var entry in given.Split(';'))
                {
                    var v = entry.Split(',');
                    if (v.Length != 7) continue;
                    float F(int i) => float.Parse(v[i], CultureInfo.InvariantCulture);
                    poses.Add((v[0], new Vector3(F(1), F(2), F(3)), new Vector3(F(4), F(5), F(6))));
                }
            }
            else
            {
                var plans = System.Threading.Tasks.Task.Run(() => field.TownPlans());
                while (!plans.IsCompleted) yield return null;
                if (plans.IsFaulted) { GameStatus.Lines["~townpairs"] = GameStatus.Failure = "townpairs: " + plans.Exception; yield break; }
                for (int t = PairTiers.Length - 1; t >= 0; t--)
                {
                    var p = plans.Result.Where(x => x.Tier == t).OrderByDescending(x => x.Members.Count).FirstOrDefault();
                    if (p == null) continue;
                    var u = new Vector3(p.Ux, 0, p.Uz).normalized;
                    var side = new Vector3(-u.z, 0, u.x);
                    var r = Mathf.Max(p.Radius, p.WallM);
                    var at = new Vector3(p.X, ground.HeightAt(p.X, p.Z), p.Z);
                    var eye = at - u * (r * PairBack) + side * (r * PairSide) + Vector3.up * (r * PairUp);
                    eye.y = Mathf.Max(eye.y, ground.HeightAt(eye.x, eye.z) + 20f);
                    poses.Add(("townpair-" + PairTiers[t], eye, at));
                    GameStatus.Lines["~townpair " + PairTiers[t]] = $"{PairTiers[t]}: tier {p.Tier} at {p.X:F0},{p.Z:F0}, radius {p.Radius:F0}, wall {p.WallM:F0}, square {p.SquareM:F0}, {p.Members.Count} sites";
                }
                GameStatus.Lines["~townpairs poses"] = "poses " + string.Join(";", poses.Select(x => string.Format(CultureInfo.InvariantCulture, "{0},{1:F1},{2:F1},{3:F1},{4:F1},{5:F1},{6:F1}", x.name, x.eye.x, x.eye.y, x.eye.z, x.at.x, x.at.y, x.at.z)));
            }
            if (poses.Count == 0) { GameStatus.Lines["~townpairs"] = GameStatus.Failure = "townpairs: no poses"; yield break; }
            cam.fieldOfView = 60f;
            for (var w = ShowHour(float.TryParse(System.Environment.GetEnvironmentVariable("STABBY_TOWN_HOUR"), NumberStyles.Float, CultureInfo.InvariantCulture, out float hour) ? hour : TownShotHour); w.MoveNext();) yield return null;
            Shot(cam, null, "warmup");
            foreach (var (name, eye, at) in poses)
            {
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye));
                for (var w = Settle(240); w.MoveNext();) yield return null;
                Shot(cam, dir, name);
            }
        }
    }
}
