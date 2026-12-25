using System.Collections.Generic;
using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using Unity.Profiling;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float FarCityEyeUp = 14f, FarCityAimUp = 6f, FarCityDayHour = 16f;
        static readonly float[] FarCityM = { 500f, 1500f, 3000f };
        static readonly string[] FarCityTiers = { "hamlet", "village", "town", "city" };

        static float FarCityClear(Ground ground, TownPlan p, float deg, float d)
        {
            float a = deg * Mathf.Deg2Rad, cx = Mathf.Cos(a), sz = Mathf.Sin(a);
            float ey = ground.HeightAt(p.X + cx * d, p.Z + sz * d) + FarCityEyeUp, ty = ground.HeightAt(p.X, p.Z) + FarCityAimUp;
            float clear = float.MaxValue;
            for (float t = 0.04f; t < 0.97f; t += 0.02f)
            {
                float r = d * (1f - t);
                if (r < p.Radius) break;
                clear = Mathf.Min(clear, Mathf.Lerp(ey, ty, t) - ground.HeightAt(p.X + cx * r, p.Z + sz * r));
            }
            return clear;
        }

        static float FarCityBearing(Ground ground, TownPlan p, int poses, out float clear)
        {
            float best = 0f;
            clear = float.MinValue;
            for (float deg = 0f; deg < 360f; deg += 15f)
            {
                float c = float.MaxValue;
                for (int i = 0; i < poses; i++) c = Mathf.Min(c, FarCityClear(ground, p, deg, FarCityM[i]));
                if (c > clear) { clear = c; best = deg; }
            }
            return best;
        }

        static System.Collections.IEnumerator FarCityTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            var view = ViewWorld();
            var server = ServerWorld();
            var field = view?.GetExistingSystemManaged<ObjectColumnsSystem>()?.Field;
            if (field == null) { GameStatus.Lines["~farcity"] = GameStatus.Failure = "farcity: no object field"; yield break; }
            var gq = view.EntityManager.CreateEntityQuery(typeof(Ground));
            if (gq.CalculateEntityCount() != 1) { GameStatus.Lines["~farcity"] = GameStatus.Failure = "farcity: no ground"; yield break; }
            var ground = gq.GetSingleton<Ground>();
            var plans = System.Threading.Tasks.Task.Run(() => field.TownPlans());
            while (!plans.IsCompleted) yield return null;
            if (plans.IsFaulted) { GameStatus.Lines["~farcity"] = GameStatus.Failure = "farcity: " + plans.Exception; yield break; }
            string tag = System.Environment.GetEnvironmentVariable("STABBY_FARCITY_TAG") ?? "after";
            var lines = new List<string> { $"farcity {tag}: GV {WorldConfig.GeneratorVersion}, quality scale {GameSettings.GraphicsScale:F2}" };
            cam.fieldOfView = 60f;
            PrecipSystem.PinnedPrecip = 0f;
            PrecipSystem.PinnedCover = 0.2f;
            var presenter = view.GetExistingSystemManaged<LightPresenterSystem>();
            for (int tier = 3; tier >= 1; tier--)
            {
                int poses = tier == 3 ? 3 : 2;
                TownPlan town = null;
                float deg = 0f, clear = float.MinValue;
                foreach (var p in plans.Result.Where(p => p.Tier == tier))
                {
                    float b = FarCityBearing(ground, p, poses, out float c);
                    if (c > clear) { clear = c; deg = b; town = p; }
                }
                string tn = FarCityTiers[tier];
                if (town == null) { lines.Add($"farcity {tn}: none in this world"); if (tier == 3) GameStatus.Failure = "farcity: no city"; continue; }
                var centre = new Vector3(town.X, ground.HeightAt(town.X, town.Z), town.Z);
                var ids = town.Members.GroupBy(m => field.Library.Objects[m.Def].Id).OrderBy(g => g.Key).ToArray();
                lines.Add($"farcity {tn}: at {town.X:F0},{centre.y:F0},{town.Z:F0}, radius {town.Radius:F0}, wall {town.WallM:F0}, {town.Members.Count} members ({string.Join(", ", ids.Select(g => g.Key + " " + g.Count()))}), bearing {deg:F0}, clearance {clear:F0} m");
                for (int i = 0; i < poses; i++)
                {
                    float d = FarCityM[i], a = deg * Mathf.Deg2Rad;
                    var eye = new Vector3(town.X + Mathf.Cos(a) * d, 0f, town.Z + Mathf.Sin(a) * d);
                    eye.y = ground.HeightAt(eye.x, eye.z) + FarCityEyeUp;
                    if (server != null) PlaceServerPlayers(server, new Vector2(eye.x, eye.z));
                    cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(centre + Vector3.up * FarCityAimUp - eye));
                    for (var w = ShowHour(FarCityDayHour); w.MoveNext();) yield return null;
                    for (var w = Settle(240); w.MoveNext();) yield return null;
                    cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(centre + Vector3.up * FarCityAimUp - eye));
                    Shot(cam, null, "warmup");
                    Shot(cam, dir, $"farcity-{tag}-{tn}-{d:F0}-day");
                    var stats = new long[2, 3];
                    int instDraws = 0, instVis = 0;
                    bool prof = UnityEngine.Profiling.Profiler.enabled;
                    UnityEngine.Profiling.Profiler.enabled = true;
                    var rt = new RenderTexture(1600, 900, 24);
                    var counters = new[] { "Draw Calls Count", "Batches Count", "Triangles Count" }.Select(cn => ProfilerRecorder.StartNew(ProfilerCategory.Render, cn)).ToArray();
                    int mask = cam.cullingMask;
                    for (int mode = 0; mode < 2; mode++)
                        for (int k = 0; k < 6; k++)
                        {
                            if (mode == 1) cam.cullingMask = 0;
                            cam.targetTexture = rt;
                            cam.Render();
                            if (k >= 3 && mode == 0) { instDraws = ObjectViewSystem.InstanceDraws; instVis = ObjectViewSystem.InstancesVisible; }
                            cam.targetTexture = null;
                            cam.cullingMask = mask;
                            yield return null;
                            if (k >= 3) for (int c = 0; c < counters.Length; c++) stats[mode, c] = counters[c].LastValue;
                        }
                    foreach (var r in counters) r.Dispose();
                    UnityEngine.Profiling.Profiler.enabled = prof;
                    Object.DestroyImmediate(rt);
                    float scale = GameSettings.GraphicsScale;
                    string live = string.Join(", ", ids.Select(g => $"{g.Key} {g.Count(m => new Vector2(m.X - eye.x, m.Z - eye.z).magnitude < field.Classes.Reach[field.Classes.Of(m.Def, m.Size)] * scale)}/{g.Count()}"));
                    lines.Add($"farcity {tn} {d:F0} m day: draws {stats[0, 0] - stats[1, 0]}, batches {stats[0, 1] - stats[1, 1]}, triangles {stats[0, 2] - stats[1, 2]} (raw {stats[0, 0]}/{stats[0, 1]}/{stats[0, 2]}), instances visible {instVis}, instance draws {instDraws}, live instances {ObjectViewSystem.LiveInstances}, live entities {ObjectViewSystem.LiveEntities}, live objects {ObjectViewSystem.LiveObjects}, frustum entities {FrustumObjects(view, cam)}, members in reach: {live}");
                    if (tier != 3) continue;
                    for (var w = ShowHour(DensityNightHour, SlotMoon); w.MoveNext();) yield return null;
                    for (var w = Settle(90); w.MoveNext();) yield return null;
                    for (int k = 0; k < 600 && presenter != null && presenter.Fading; k++) yield return null;
                    Shot(cam, null, "warmup");
                    Shot(cam, dir, $"farcity-{tag}-{tn}-{d:F0}-night");
                    using var eq = view.EntityManager.CreateEntityQuery(typeof(LightEmitter));
                    using var bq = view.EntityManager.CreateEntityQuery(typeof(LightBudgetState));
                    var lc = bq.CalculateEntityCount() == 1 ? bq.GetSingleton<LightBudgetState>().Counts : default;
                    lines.Add($"farcity {tn} {d:F0} m night: emitters {eq.CalculateEntityCount()}, shadowed {lc.Shadowed}, unshadowed {lc.Unshadowed}, glow {lc.Glow}, emissive {lc.Emissive}, real {presenter?.Real}, cores {presenter?.Cores}");
                }
            }
            PrecipSystem.PinnedPrecip = null;
            PrecipSystem.PinnedCover = null;
            GameStatus.Lines["~farcity"] = string.Join("\n", lines);
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, $"farcity-{tag}.txt"), string.Join("\n", lines) + "\n");
        }
    }
}
