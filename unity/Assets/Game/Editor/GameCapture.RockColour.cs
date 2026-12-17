using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float RockColourHour = 15f;

        static System.Collections.IEnumerator RockColourTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../out/rc-poses-seed" + GameSettings.ActiveSeed + ".txt"));
            Ground ground = default;
            GeneratedWorld map = null;
            foreach (var w in Unity.Entities.World.All)
            {
                var s = w.GetExistingSystemManaged<ClientMapSystem>();
                var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (s?.Map == null || q.CalculateEntityCount() != 1) continue;
                map = s.Map;
                ground = q.GetSingleton<Ground>();
                break;
            }
            if (map == null) { GameStatus.Lines["~rockcolour"] = GameStatus.Failure = "rockcolour: no map"; yield break; }
            for (var w = ShowHour(RockColourHour); w.MoveNext();) yield return null;
            if (!File.Exists(path)) File.WriteAllLines(path, RockColourPoses(ground, map));
            GameStatus.Lines["~rockcolour"] = "rockcolour: GV " + WorldConfig.GeneratorVersion + ", poses " + path + "\n" + File.ReadAllText(path);
            cam.fieldOfView = 60f;
            bool warm = false;
            foreach (var line in File.ReadAllLines(path))
            {
                var p = line.Split(' ');
                if (p.Length != 8) continue;
                float F(int i) => float.Parse(p[i], CultureInfo.InvariantCulture);
                cam.transform.SetPositionAndRotation(new Vector3(F(1), F(2), F(3)), new Quaternion(F(4), F(5), F(6), F(7)));
                for (var w = Settle(180); w.MoveNext();) yield return null;
                if (!warm) { Shot(cam, null, "warmup"); warm = true; }
                Shot(cam, dir, p[0]);
                if (p[0].StartsWith("rc-cave"))
                {
                    var lamp = new GameObject("RockLamp").AddComponent<Light>();
                    lamp.type = LightType.Point;
                    lamp.range = 120f;
                    lamp.intensity = 90f;
                    lamp.color = new Color(1f, 0.93f, 0.82f);
                    lamp.shadows = LightShadows.Soft;
                    LightPresenterSystem.TightShadows(lamp);
                    lamp.transform.position = cam.transform.position - 5f * cam.transform.right + 2.5f * Vector3.up;
                    GeometryShot(cam, dir, p[0] + "-lit");
                    Object.DestroyImmediate(lamp.gameObject);
                }
            }
        }

        static bool Sunlit(Ground ground, Vector3 p, Vector3 toSun)
        {
            if (toSun.y < 0.1f) return false;
            for (float t = 4f; t < 600f; t += 8f)
            {
                var q = p + toSun * t;
                if (ground.HeightAt(q.x, q.z) > q.y) return false;
            }
            return true;
        }

        static List<string> RockColourPoses(Ground ground, GeneratedWorld map)
        {
            var geo = GeoFields.Of(map);
            var sun = RenderSettings.sun != null ? RenderSettings.sun : System.Array.Find(Object.FindObjectsByType<Light>(), l => l.type == LightType.Directional);
            var away = sun != null ? sun.transform.forward : Vector3.forward;
            var toSun = -away;
            away = new Vector3(away.x, 0, away.z).normalized;
            var lines = new List<string>();
            float size = map.Config.Size * map.Config.CellMeters;
            var steep = new Dictionary<RockKind, (float r, Vector3 p, Vector3 d)>();
            for (float z = 200; z < size - 200; z += 24)
                for (float x = 200; x < size - 200; x += 24)
                {
                    float h = ground.HeightAt(x, z);
                    if (h < 8f) continue;
                    for (int k = 0; k < 8; k++)
                    {
                        float a = k * Mathf.PI / 4;
                        var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                        if (Vector3.Dot(d, away) < 0.8f) continue;
                        float r = ground.HeightAt(x + 25 * d.x, z + 25 * d.z) - h;
                        if (ground.HeightAt(x - 30 * d.x, z - 30 * d.z) > h + 4f || ground.HeightAt(x - 60 * d.x, z - 60 * d.z) > h + 4f || ground.HeightAt(x - 90 * d.x, z - 90 * d.z) > h + 4f) continue;
                        var kind = geo.RockAt(x + 12 * d.x, z + 12 * d.z);
                        if ((!steep.TryGetValue(kind, out var cur) || r > cur.r) && Sunlit(ground, new Vector3(x + 10 * d.x, h + 0.2f * r, z + 10 * d.z), toSun) && Sunlit(ground, new Vector3(x + 18 * d.x, h + 0.5f * r, z + 18 * d.z), toSun) && Sunlit(ground, new Vector3(x + 22 * d.x, h + 0.8f * r, z + 22 * d.z), toSun)) steep[kind] = (r, new Vector3(x, h, z), d);
                    }
                }
            foreach (var kv in steep.OrderByDescending(kv => kv.Value.r).Take(4))
            {
                var (r, p, d) = kv.Value;
                var c = p + d * 20f;
                c.y = p.y + 0.5f * r;
                var eye = p - d * 90f;
                eye.y = Mathf.Max(ground.HeightAt(eye.x, eye.z) + 3f, p.y + 0.4f * r);
                lines.Add(PoseLine("rc-cliff-" + kv.Key.ToString().ToLowerInvariant(), eye, Quaternion.LookRotation(c - eye)));
            }
            ref var g = ref ground.Blob.Value;
            var rooms = new Dictionary<RockKind, FeatureEdit>();
            for (int k = 0; k < g.Edits.Length; k++)
            {
                var e = g.Edits[k];
                if (e.Shape != FeatureEdit.CaveRoom || e.Kind != FeatureEdit.Carve || e.Ice || e.Obsidian || e.R < 8f) continue;
                var kind = geo.RockAt(e.Ax, e.Az);
                if (!rooms.TryGetValue(kind, out var best) || e.R > best.R) rooms[kind] = e;
            }
            foreach (var kv in rooms)
            {
                var e = kv.Value;
                var toward = new Vector3(e.Bx - e.Ax, 0, e.Bz - e.Az);
                toward = toward.sqrMagnitude > 1e-3f ? toward.normalized : Vector3.forward;
                float floor = e.Ay - e.R * Features.CaveHollow;
                var eye = new Vector3(e.Ax, floor + Mathf.Min(0.45f * e.R * Features.CaveHollow, 4f), e.Az);
                var look = new Vector3(e.Ax + toward.x * e.R, floor + 0.3f * e.R * Features.CaveHollow, e.Az + toward.z * e.R);
                lines.Add(PoseLine("rc-cave-" + kv.Key.ToString().ToLowerInvariant(), eye, Quaternion.LookRotation(look - eye)));
            }
            var stones = new Dictionary<RockKind, FeatureEdit>();
            for (int k = 0; k < g.Edits.Length; k++)
            {
                var e = g.Edits[k];
                if (e.Shape != FeatureEdit.Boulder || e.S != 0f || (e.Ax == e.Bx && e.Az == e.Bz)) continue;
                var kind = geo.RockAt(e.Ax, e.Az);
                if ((!stones.TryGetValue(kind, out var best) || e.R > best.R) && Sunlit(ground, new Vector3(0.5f * (e.Ax + e.Bx), 0.5f * (e.Ay + e.By) + 0.5f * e.R, 0.5f * (e.Az + e.Bz)) - away * e.R, toSun)) stones[kind] = e;
            }
            int n = 0;
            foreach (var kv in stones)
            {
                if (n++ >= 3) break;
                var b = kv.Value;
                var mid = new Vector3(0.5f * (b.Ax + b.Bx), 0.5f * (b.Ay + b.By), 0.5f * (b.Az + b.Bz));
                var eye = mid - away * 3.2f * b.R;
                eye.y = Mathf.Max(mid.y + 0.6f * b.R, ground.HeightAt(eye.x, eye.z) + 1.7f);
                lines.Add(PoseLine("rc-boulder-" + kv.Key.ToString().ToLowerInvariant(), eye, Quaternion.LookRotation(mid + Vector3.up * 0.2f * b.R - eye)));
            }
            int cells = map.Config.Size;
            float cm = map.Config.CellMeters, top = 0;
            var peak = Vector3.zero;
            for (int z = 0; z < cells; z += 4)
                for (int x = 0; x < cells; x += 4)
                {
                    int i = z * cells + x;
                    if (!map.Sea[i] && map.HeightOf(i) > top) { top = map.HeightOf(i); peak = new Vector3(x * cm, top, z * cm); }
                }
            var far = peak - away * 2500f;
            far = new Vector3(Mathf.Clamp(far.x, 50, size - 50), 0, Mathf.Clamp(far.z, 50, size - 50));
            far.y = Mathf.Max(ground.HeightAt(far.x, far.z), 0) + 120f;
            lines.Add(PoseLine("rc-far", far, Quaternion.LookRotation(new Vector3(peak.x, peak.y * 0.65f, peak.z) - far)));
            return lines;
        }
    }
}
