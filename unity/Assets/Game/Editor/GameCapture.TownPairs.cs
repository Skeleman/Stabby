using System.Globalization;
using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using Unity.Mathematics;
using Unity.NetCode;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float PairBack = 1.25f, PairUp = 0.85f, PairSide = 0.35f, PairPlayerM = 14f;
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
                    float F(int i) => float.Parse(v[i], CultureInfo.InvariantCulture);
                    if (v.Length == 9)
                    {
                        if (!Placed(field, v[1], int.Parse(v[2]), out var o)) { GameStatus.Lines["~townpairs " + v[0]] = $"{v[0]}: no {v[1]} placed"; continue; }
                        var turn = new Quaternion(o.Qx, o.Qy, o.Qz, o.Qw);
                        var foot = new Vector3(o.X, o.Y, o.Z);
                        GameStatus.Lines["~townpairs " + v[0]] = $"{v[0]}: {v[1]} variant {o.Variant} at {o.X:F1},{o.Y:F1},{o.Z:F1}";
                        poses.Add((v[0], foot + turn * new Vector3(F(3), F(4), F(5)), foot + turn * new Vector3(F(6), F(7), F(8))));
                    }
                    if (v.Length == 6)
                    {
                        var stand = new Vector3(F(1), ground.HeightAt(F(1), F(2)) + F(4), F(2));
                        poses.Add((v[0], stand, stand + Quaternion.Euler(F(5), F(3), 0f) * Vector3.forward));
                    }
                    if (v.Length != 7) continue;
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
                    GameStatus.Lines["~townpair " + PairTiers[t]] = $"{PairTiers[t]}: tier {p.Tier} at {p.X:F0},{p.Z:F0}, radius {p.Radius:F0}, wall {p.WallM:F0}, {p.Members.Count} sites";
                }
                GameStatus.Lines["~townpairs poses"] = "poses " + string.Join(";", poses.Select(x => string.Format(CultureInfo.InvariantCulture, "{0},{1:F1},{2:F1},{3:F1},{4:F1},{5:F1},{6:F1}", x.name, x.eye.x, x.eye.y, x.eye.z, x.at.x, x.at.y, x.at.z)));
            }
            if (poses.Count == 0) { GameStatus.Lines["~townpairs"] = GameStatus.Failure = "townpairs: no poses"; yield break; }
            var server = ServerWorld();
            var view = ViewWorld();
            int id = -1;
            if (view != null)
            {
                using var nq = view.EntityManager.CreateEntityQuery(typeof(NetworkId));
                if (nq.CalculateEntityCount() == 1) id = nq.GetSingleton<NetworkId>().Value;
            }
            if (server == null || id < 0) { GameStatus.Lines["~townpairs"] = GameStatus.Failure = "townpairs: no server or network id"; yield break; }
            cam.fieldOfView = !string.IsNullOrEmpty(given) ? HipPoseFov : 60f;
            var hours = (System.Environment.GetEnvironmentVariable("STABBY_TOWN_HOUR") ?? TownShotHour.ToString(CultureInfo.InvariantCulture)).Split(',');
            float phase = float.TryParse(System.Environment.GetEnvironmentVariable(DayNightSystem.PhaseVariable), NumberStyles.Float, CultureInfo.InvariantCulture, out var moon) ? moon : SkyDef.FullMoon;
            var layer = System.Environment.GetEnvironmentVariable("STABBY_TOWN_LAYER");
            foreach (var hour in hours)
            {
                for (var w = ShowHour(float.Parse(hour, CultureInfo.InvariantCulture), phase); w.MoveNext();) yield return null;
                Shot(cam, null, "warmup");
                foreach (var (name, eye, at) in poses)
                {
                    cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye));
                    var off = PairPlayerM * new Vector3(eye.x - at.x, 0, eye.z - at.z).normalized;
                    PutPlayer(server, id, new float2(eye.x + off.x, eye.z + off.z), ground.HeightAt(eye.x + off.x, eye.z + off.z), new float2(at.x, at.z));
                    for (var w = Settle(240); w.MoveNext();) yield return null;
                    for (var w = SettleLights(view, $"townpairs {name} {hour}h"); w.MoveNext();) yield return null;
                    foreach (float seconds in ShaderTimes)
                    {
                        ShowTime(seconds);
                        var file = (hours.Length > 1 ? $"{name}-{hour}h" : name) + (ShaderTimes.Length > 1 ? $"-{seconds.ToString(CultureInfo.InvariantCulture)}s" : "");
                        for (var w = Settle(TimeSettle); ShaderTimes.Length > 1 && w.MoveNext();) yield return null;
                        if (!string.IsNullOrEmpty(layer))
                        {
                            BudgetLayer(cam, layer, true);
                            for (var w = Settle(TimeSettle); w.MoveNext();) yield return null;
                            Shot(cam, null, "warmup");
                            Shot(cam, dir, $"{file}-no-{layer}");
                            BudgetLayer(cam, layer, false);
                            for (var w = Settle(TimeSettle); w.MoveNext();) yield return null;
                        }
                        Shot(cam, null, "warmup");
                        Shot(cam, dir, file);
                    }
                    if (System.Environment.GetEnvironmentVariable("STABBY_TOWN_BENCH") != "1") continue;
                    var bench = Enumerable.Range(0, 5).Select(_ => BenchAt(cam, 1920, 1080)).OrderBy(x => x).ToArray();
                    var passes = new string[1];
                    for (var w = GpuPasses(cam, passes); w.MoveNext();) yield return null;
                    GameStatus.Lines[$"~townpairs bench {name} {hour}h"] = $"bench {name} {hour}h 1080p ms {string.Join(" ", bench.Select(x => x.ToString("F3", CultureInfo.InvariantCulture)))}; gpu {passes[0]}";
                }
            }
        }

        const float FarM = 1e6f;
        const int TimeSettle = 8;

        static bool Placed(ObjectField field, string id, int variant, out ObjectInstance pick)
        {
            pick = default;
            int d = field.Library.Objects.FindIndex(o => o.Id == id), n = field.ChunksAcross, chunk = -1, row = -1;
            float best = float.MaxValue;
            for (int c = 0; d >= 0 && c < n * n; c++)
            {
                var list = field.Chunk(c % n, c / n);
                for (int i = 0; i < list.Length; i++)
                {
                    var o = list[i];
                    if (o.Def != d || Dressed.Contains((c, i)) && o.Variant != variant) continue;
                    float score = new Vector2(o.X - home.x, o.Z - home.z).magnitude;
                    if (o.Variant != variant) score = FarM - score;
                    if (score >= best) continue;
                    best = score;
                    pick = o;
                    chunk = c;
                    row = i;
                }
            }
            if (chunk < 0) return false;
            if (pick.Variant == variant) return true;
            var worn = field.Chunk(chunk % n, chunk / n);
            worn[row].Variant = pick.Variant = variant;
            const System.Reflection.BindingFlags own = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var chunks = (System.Array)typeof(ObjectField).GetField("chunks", own).GetValue(field);
            chunks.SetValue(System.Activator.CreateInstance(chunks.GetType().GetElementType(), chunk, worn, typeof(ObjectField).GetField("keyOf", own).GetValue(field)), chunk);
            Dressed.Add((chunk, row));
            Reload(chunk, d);
            return true;
        }

        static void Reload(int chunk, int def)
        {
            const System.Reflection.BindingFlags own = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var view = ViewWorld().GetExistingSystemManaged<ObjectViewSystem>();
            T Held<T>(string name) => (T)typeof(ObjectViewSystem).GetField(name, own).GetValue(view);
            Held<Unity.Jobs.JobHandle>("chunkScan").Complete();
            Held<Unity.Jobs.JobHandle>("scan").Complete();
            Held<Unity.Collections.NativeList<int>>("unloads").Add(chunk);
            var classes = Held<ObjectClasses>("classes");
            var doomed = Held<Unity.Collections.NativeList<long>>("doomedKeys");
            foreach (long key in Held<Unity.Collections.NativeParallelHashSet<long>>("spawned"))
                if (classes.Def[(int)(key >> 40)] == def) doomed.Add(key);
        }

        static readonly System.Collections.Generic.HashSet<(int, int)> Dressed = new System.Collections.Generic.HashSet<(int, int)>();
    }
}
