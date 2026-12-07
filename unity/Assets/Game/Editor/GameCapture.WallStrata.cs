using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const string WallStrataAtVariable = "STABBY_WALLSTRATA_AT";
        const float WallStrataRadiusM = 700f, WallStrataStepM = 8f, WallStrataMinSlopeDeg = 58f;

        struct WallSpot { public Vector2 P; public Vector2 Out; public float H, Relief; }

        static System.Collections.IEnumerator WallStrataTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            Ground ground = default;
            bool found = false;
            foreach (var w in Unity.Entities.World.All)
            {
                if (w.Name != GameSettings.ViewClient) continue;
                var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (q.CalculateEntityCount() != 1) continue;
                ground = q.GetSingleton<Ground>();
                found = true;
                break;
            }
            if (!found) { GameStatus.Lines["~wallstrata"] = GameStatus.Failure = "wallstrata: no ground"; yield break; }
            var at = new Vector2(13219f, 9754f);
            var env = System.Environment.GetEnvironmentVariable(WallStrataAtVariable);
            if (!string.IsNullOrEmpty(env))
            {
                var parts = env.Split(',');
                at = new Vector2(float.Parse(parts[0], CultureInfo.InvariantCulture), float.Parse(parts[1], CultureInfo.InvariantCulture));
            }
            cam.fieldOfView = 60f;
            PrecipSystem.PinnedPrecip = 0f;
            PrecipSystem.PinnedCover = 0f;
            for (var w = ShowHour(12f, 0.5f); w.MoveNext();) yield return null;
            var sun = RenderSettings.sun != null ? RenderSettings.sun : Object.FindObjectsByType<Light>().FirstOrDefault(l => l.type == LightType.Directional);
            Vector3 f = sun != null ? sun.transform.forward : new Vector3(0, -1, 0);
            var upsun = -new Vector2(f.x, f.z).normalized;
            var walls = FindWalls(ground, at);
            if (walls.Count == 0) { GameStatus.Lines["~wallstrata"] = GameStatus.Failure = $"wallstrata: no wall near {at.x:F0},{at.y:F0}"; yield break; }
            float tanE = -f.y / Mathf.Max(0.01f, new Vector2(f.x, f.z).magnitude);
            var lit = walls.Where(s => Vector2.Dot(s.Out, upsun) > 0.5f && Sunlit(ground, s, upsun, tanE)).DefaultIfEmpty(walls[0]).First();
            var dark = walls.Where(s => Vector2.Dot(s.Out, upsun) < -0.5f).DefaultIfEmpty(walls[0]).First();
            lit = Pinned(ground, "STABBY_WALLSTRATA_WALL", lit);
            dark = Pinned(ground, "STABBY_WALLSTRATA_SHADOW", dark);
            var best = lit;
            var info = new List<string> { $"wallstrata: GV {WorldConfig.GeneratorVersion}, near {at.x:F0},{at.y:F0}, {walls.Count} steep cells, sun forward {f.x:F2},{f.y:F2},{f.z:F2}" };
            var poses = new (string name, WallSpot s, float back, float up)[]
            {
                ("wallstrata-wall", best, 28f, 2f),
                ("wallstrata-mid", best, 160f, 40f),
                ("wallstrata-lit", lit, 60f, 10f),
                ("wallstrata-shadow", dark, 45f, 6f),
                ("wallstrata-far", best, 800f, 320f),
                ("wallstrata-range", best, 2600f, 450f),
                ("wallstrata-hill", Pinned(ground, "STABBY_WALLSTRATA_HILL", FindHill(ground, at, upsun)), 140f, 25f),
            };
            for (int k = 0; k < poses.Length; k++)
            {
                var (name, s, back, up) = poses[k];
                var target = new Vector3(s.P.x, s.H, s.P.y);
                var e2 = s.P + s.Out * back;
                float floor = ground.HeightAt(e2.x, e2.y);
                var eye = new Vector3(e2.x, Mathf.Max(floor + 2f, s.H - 0.25f * back) + up, e2.y);
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
                for (var w = Settle(k == 0 || back > 500f ? 180 : 90); w.MoveNext();) yield return null;
                Shot(cam, null, "warmup");
                Shot(cam, dir, name);
                info.Add($"{name}: wall {s.P.x:F0},{s.H:F0},{s.P.y:F0} relief {s.Relief:F0} m, out {s.Out.x:F2},{s.Out.y:F2} (sun dot {Vector2.Dot(s.Out, upsun):F2}), eye {eye.x:F0},{eye.y:F0},{eye.z:F0}");
                if (k < 2)
                    foreach (var (bw, bh) in new[] { (1920, 1080), (3840, 2160) })
                    {
                        var ms = new double[5];
                        for (int r = 0; r < 5; r++) ms[r] = BenchAt(cam, bw, bh);
                        System.Array.Sort(ms);
                        info.Add($"{name} frame ms at {bw}x{bh} (median of 5): {ms[2]:F3} ({ms[0]:F3}..{ms[4]:F3})");
                    }
            }
            PrecipSystem.PinnedPrecip = null;
            PrecipSystem.PinnedCover = null;
            GameStatus.Lines["~wallstrata"] = string.Join("\n", info);
        }

        static bool Sunlit(Ground ground, WallSpot w, Vector2 upsun, float tanE)
        {
            for (float s = 4f; s <= 400f; s += 4f)
            {
                var u = w.P + upsun * s;
                if (ground.HeightAt(u.x, u.y) > w.H + s * tanE + 1f) return false;
            }
            return true;
        }

        static WallSpot Pinned(Ground ground, string env, WallSpot found)
        {
            var v = System.Environment.GetEnvironmentVariable(env);
            if (string.IsNullOrEmpty(v)) return found;
            var n = v.Split(',').Select(t => float.Parse(t, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            var o = new Vector2(n[2], n[3]).normalized;
            return new WallSpot { P = new Vector2(n[0], n[1]), Out = o, H = ground.HeightAt(n[0], n[1]), Relief = found.Relief };
        }

        static bool Steep(Ground ground, float x, float z, float hi)
        {
            const float d = 3f;
            float gx = (ground.HeightAt(x + d, z) - ground.HeightAt(x - d, z)) / (2 * d);
            float gz = (ground.HeightAt(x, z + d) - ground.HeightAt(x, z - d)) / (2 * d);
            return gx * gx + gz * gz > hi * hi;
        }

        static WallSpot FindHill(Ground ground, Vector2 at, Vector2 upsun)
        {
            var best = new WallSpot { P = at, Out = Vector2.right, H = ground.HeightAt(at.x, at.y) };
            float bestScore = float.MinValue, lo = Mathf.Tan(6f * Mathf.Deg2Rad), hi = Mathf.Tan(26f * Mathf.Deg2Rad);
            const float d = 3f, r = 60f, reach = 1600f, step = 24f;
            for (float x = at.x - reach; x <= at.x + reach; x += step)
                for (float z = at.y - reach; z <= at.y + reach; z += step)
                {
                    float gx = (ground.HeightAt(x + d, z) - ground.HeightAt(x - d, z)) / (2 * d);
                    float gz = (ground.HeightAt(x, z + d) - ground.HeightAt(x, z - d)) / (2 * d);
                    float g = Mathf.Sqrt(gx * gx + gz * gz);
                    if (g < lo || g > hi || Vector2.Dot(new Vector2(-gx, -gz) / g, upsun) < 0.2f) continue;
                    if (Steep(ground, x + r, z, hi) || Steep(ground, x - r, z, hi) || Steep(ground, x, z + r, hi) || Steep(ground, x, z - r, hi)) continue;
                    float h = ground.HeightAt(x, z);
                    float mean = (ground.HeightAt(x + r, z) + ground.HeightAt(x - r, z) + ground.HeightAt(x, z + r) + ground.HeightAt(x, z - r)) * 0.25f;
                    float score = h - mean;
                    if (score > hi * r) continue;
                    if (score <= bestScore) continue;
                    bestScore = score;
                    best = new WallSpot { P = new Vector2(x, z), Out = new Vector2(-gx, -gz) / g, H = h, Relief = score };
                }
            return best;
        }

        static List<WallSpot> FindWalls(Ground ground, Vector2 at)
        {
            var list = new List<WallSpot>();
            float tanMin = Mathf.Tan(WallStrataMinSlopeDeg * Mathf.Deg2Rad);
            const float d = 3f;
            for (float x = at.x - WallStrataRadiusM; x <= at.x + WallStrataRadiusM; x += WallStrataStepM)
                for (float z = at.y - WallStrataRadiusM; z <= at.y + WallStrataRadiusM; z += WallStrataStepM)
                {
                    float gx = (ground.HeightAt(x + d, z) - ground.HeightAt(x - d, z)) / (2 * d);
                    float gz = (ground.HeightAt(x, z + d) - ground.HeightAt(x, z - d)) / (2 * d);
                    float g = Mathf.Sqrt(gx * gx + gz * gz);
                    if (g < tanMin) continue;
                    var o = new Vector2(-gx, -gz) / g;
                    float h = ground.HeightAt(x, z);
                    float top = ground.HeightAt(x - o.x * 25f, z - o.y * 25f), foot = ground.HeightAt(x + o.x * 25f, z + o.y * 25f);
                    float relief = top - foot;
                    float clear = ground.HeightAt(x + o.x * 45f, z + o.y * 45f);
                    if (relief < 25f || clear > h) continue;
                    float dist = (new Vector2(x, z) - at).magnitude;
                    list.Add(new WallSpot { P = new Vector2(x, z), Out = o, H = h, Relief = relief - 0.02f * dist });
                }
            list.Sort((a, b) => b.Relief.CompareTo(a.Relief));
            return list;
        }
    }
}
