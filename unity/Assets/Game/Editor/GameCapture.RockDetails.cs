using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static System.Collections.IEnumerator RockDetailsTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../out/rd-poses-seed" + GameSettings.ActiveSeed + ".txt"));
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
            if (map == null) { GameStatus.Lines["~rockdetails"] = GameStatus.Failure = "rockdetails: no map"; yield break; }
            for (var w = ShowHour(RockColourHour); w.MoveNext();) yield return null;
            if (!File.Exists(path)) File.WriteAllLines(path, RockDetailPoses(ground, map));
            GameStatus.Lines["~rockdetails"] = "rockdetails: GV " + WorldConfig.GeneratorVersion + ", poses " + path + "\n" + File.ReadAllText(path);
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
                bool under = p[0].StartsWith("rd-cave") || p[0].StartsWith("rd-mine");
                Light lamp = null;
                if (under)
                {
                    lamp = new GameObject("RockLamp").AddComponent<Light>();
                    lamp.type = LightType.Point;
                    lamp.range = 120f;
                    lamp.intensity = 90f;
                    lamp.color = new Color(1f, 0.93f, 0.82f);
                    lamp.shadows = LightShadows.Soft;
                    LightPresenterSystem.TightShadows(lamp);
                    lamp.transform.position = cam.transform.position - 3f * cam.transform.right + 1.5f * Vector3.up;
                }
                for (int off = 0; off < 2; off++)
                {
                    Shader.SetGlobalFloat("_StabbyTmProbe", off);
                    string name = p[0] + (off == 0 ? "-after" : "-before");
                    if (under) GeometryShot(cam, dir, name); else Shot(cam, dir, name);
                }
                Shader.SetGlobalFloat("_StabbyTmProbe", 0);
                if (lamp != null) Object.DestroyImmediate(lamp.gameObject);
            }
        }

        static List<string> RockDetailPoses(Ground ground, GeneratedWorld map)
        {
            var wd = WallDetail.Field(map, out int m);
            var sun = RenderSettings.sun != null ? RenderSettings.sun : System.Array.Find(Object.FindObjectsByType<Light>(), l => l.type == LightType.Directional);
            var away = sun != null ? sun.transform.forward : Vector3.forward;
            var toSun = -away;
            away = new Vector3(away.x, 0, away.z).normalized;
            float size = map.Config.Size * map.Config.CellMeters, tm = size / m;
            float Field(float x, float z, int ch) => wd[4 * (Mathf.Clamp((int)(z / tm), 0, m - 1) * m + Mathf.Clamp((int)(x / tm), 0, m - 1)) + ch] / 255f;
            var lines = new List<string>();
            var best = new (float s, Vector3 p, Vector3 d)[2];
            for (float z = 200; z < size - 200; z += 16)
                for (float x = 200; x < size - 200; x += 16)
                {
                    float h = ground.HeightAt(x, z);
                    if (h < 8f) continue;
                    for (int k = 0; k < 8; k++)
                    {
                        float a = k * Mathf.PI / 4;
                        var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                        if (Vector3.Dot(d, away) < 0.7f) continue;
                        float r = ground.HeightAt(x + 15 * d.x, z + 15 * d.z) - h;
                        if (r < 10f) continue;
                        if (ground.HeightAt(x - 20 * d.x, z - 20 * d.z) > h + 3f || ground.HeightAt(x - 35 * d.x, z - 35 * d.z) > h + 3f) continue;
                        float fx = x + 8 * d.x, fz = z + 8 * d.z;
                        float vein = Field(fx, fz, 0) + 0.3f * Field(fx, fz, 3), seep = Field(fx, fz, 1) * (0.3f + Field(fx, fz, 2));
                        float lift = Mathf.Min(r, 30f) / 30f;
                        float[] score = { vein * lift, seep * lift };
                        for (int j = 0; j < 2; j++)
                            if (score[j] > best[j].s && Sunlit(ground, new Vector3(fx, h + 0.4f * r, fz), toSun) && Sunlit(ground, new Vector3(x + 12 * d.x, h + 0.7f * r, z + 12 * d.z), toSun)) best[j] = (score[j], new Vector3(x, h, z), d);
                    }
                }
            string[] names = { "rd-cliff-veins", "rd-cliff-seep" };
            for (int j = 0; j < 2; j++)
            {
                if (best[j].s <= 0) continue;
                var (_, p, d) = best[j];
                float r = ground.HeightAt(p.x + 15 * d.x, p.z + 15 * d.z) - p.y;
                var c = p + d * 10f;
                c.y = p.y + 0.45f * r;
                var eye = p - d * 28f;
                eye.y = Mathf.Max(ground.HeightAt(eye.x, eye.z) + 2f, p.y + 0.3f * r);
                lines.Add(PoseLine(names[j], eye, Quaternion.LookRotation(c - eye)));
            }
            ref var g = ref ground.Blob.Value;
            FeatureEdit room = default, mine = default;
            float roomS = 0, mineS = 0;
            for (int k = 0; k < g.Edits.Length; k++)
            {
                var e = g.Edits[k];
                if (e.Kind != FeatureEdit.Carve || e.Ice || e.Obsidian) continue;
                float s = Field(e.Ax, e.Az, 0) + Field(e.Ax, e.Az, 1) + Field(e.Ax, e.Az, 3);
                if (e.Shape == FeatureEdit.CaveRoom && e.R >= 8f && s * e.R > roomS) { roomS = s * e.R; room = e; }
                float len = new Vector2(e.Bx - e.Ax, e.Bz - e.Az).magnitude;
                if (e.Shape == FeatureEdit.Mine && len > 12f && Mathf.Abs(e.By - e.Ay) < 0.3f * len && s + 0.01f > mineS) { mineS = s + 0.01f; mine = e; }
            }
            if (roomS > 0)
            {
                var toward = new Vector3(room.Bx - room.Ax, 0, room.Bz - room.Az);
                toward = toward.sqrMagnitude > 1e-3f ? toward.normalized : Vector3.forward;
                float floor = room.Ay - room.R * Features.CaveHollow;
                var eye = new Vector3(room.Ax, floor + Mathf.Min(0.45f * room.R * Features.CaveHollow, 4f), room.Az);
                var look = new Vector3(room.Ax + toward.x * room.R, floor + 0.4f * room.R * Features.CaveHollow, room.Az + toward.z * room.R);
                lines.Add(PoseLine("rd-cave", eye, Quaternion.LookRotation(look - eye)));
            }
            if (mineS > 0)
            {
                var a = new Vector3(mine.Ax, mine.Ay, mine.Az);
                var b = new Vector3(mine.Bx, mine.By, mine.Bz);
                var eye = Vector3.Lerp(a, b, 0.25f);
                var look = Vector3.Lerp(a, b, 0.75f) + Vector3.Cross(b - a, Vector3.up).normalized * 0.6f * mine.R;
                lines.Add(PoseLine("rd-mine", eye, Quaternion.LookRotation(look - eye)));
            }
            return lines;
        }
    }
}
