using System.Collections.Generic;
using System.IO;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float StrataRangesHour = 12f;

        static System.Collections.IEnumerator StrataRangesTour(Camera cam, string dir)
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../out/sr-poses-seed" + GameSettings.ActiveSeed + ".txt"));
            if (!File.Exists(path))
            {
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
                if (map == null) { GameStatus.Lines["~strataranges"] = GameStatus.Failure = "strataranges: no map"; yield break; }
                for (var w = ShowHour(StrataRangesHour); w.MoveNext();) yield return null;
                var sun = RenderSettings.sun != null ? RenderSettings.sun : System.Array.Find(Object.FindObjectsByType<Light>(), l => l.type == LightType.Directional);
                var away = sun != null ? sun.transform.forward : Vector3.forward;
                away = new Vector3(away.x, 0, away.z).normalized;
                int n = map.Config.Size, blk = Mathf.Max(8, (int)(2000f / map.Config.CellMeters));
                float cm = map.Config.CellMeters, size = n * cm;
                var peaks = new List<Vector3>();
                for (int bz = 0; bz + blk <= n; bz += blk)
                for (int bx = 0; bx + blk <= n; bx += blk)
                {
                    float best = 0;
                    var at = Vector3.zero;
                    for (int z = bz; z < bz + blk; z += 2)
                    for (int x = bx; x < bx + blk; x += 2)
                    {
                        int i = z * n + x;
                        if (!map.Sea[i] && map.HeightOf(i) > best) { best = map.HeightOf(i); at = new Vector3(x * cm, best, z * cm); }
                    }
                    if (best > 0) peaks.Add(at);
                }
                peaks.Sort((a, b) => b.y.CompareTo(a.y));
                var pa = peaks[0];
                var pb = peaks.Find(p => new Vector2(p.x - pa.x, p.z - pa.z).magnitude > 4000f);
                Vector3 Clamp(Vector3 p) => new Vector3(Mathf.Clamp(p.x, 50, size - 50), p.y, Mathf.Clamp(p.z, 50, size - 50));
                var lines = new List<string>();
                void Add(string name, Vector3 peak, float back, float up, float aim)
                {
                    var e = Clamp(peak - away * back);
                    e.y = Mathf.Max(ground.HeightAt(e.x, e.z), 0) + up;
                    lines.Add(PoseLine(name, e, Quaternion.LookRotation(new Vector3(peak.x, peak.y * aim, peak.z) - e)));
                }
                Add("sr-far-a", pa, 3500f, 150f, 0.6f);
                Add("sr-far-b", pb, 3500f, 150f, 0.6f);
                Add("sr-mid-a", pa, 1200f, 60f, 0.75f);
                Add("sr-mid-b", pb, 1200f, 60f, 0.75f);
                var faces = FaceGroups(ground, CliffGroups(CliffSegments(ground)));
                if (faces.Count > 0)
                {
                    FeatureEdit pick = faces[0][0];
                    foreach (var e in faces[0])
                        if (0.5f * (e.Ay + e.By - e.P - e.T) > 0.5f * (pick.Ay + pick.By - pick.P - pick.T)) pick = e;
                    var o = Outward(ground, pick);
                    float rim = 0.5f * (pick.Ay + pick.By), foot = 0.5f * (pick.P + pick.T);
                    var c = new Vector3(0.5f * (pick.Ax + pick.Bx), foot + 0.45f * (rim - foot), 0.5f * (pick.Az + pick.Bz));
                    var e2 = c + new Vector3(o.x, 0, o.z).normalized * (FeatureEdit.CliffRimShare * pick.W + 45f);
                    e2.y = Mathf.Max(foot, ground.HeightAt(e2.x, e2.z)) + 2f;
                    lines.Add(PoseLine("sr-near-face", e2, Quaternion.LookRotation(c - e2)));
                }
                File.WriteAllLines(path, lines);
            }
            GameStatus.Lines["~strataranges"] = "strataranges: GV " + WorldConfig.GeneratorVersion + ", poses " + path + "\n" + File.ReadAllText(path);
            var lifted = path.Replace(".txt", "-lifted.txt");
            var poses = File.ReadAllLines(path);
            foreach (var w in Unity.Entities.World.All)
            {
                var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (q.CalculateEntityCount() != 1) continue;
                var g = q.GetSingleton<Ground>();
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                var sb = new System.Text.StringBuilder("strataranges ground:");
                for (int i = 0; i < poses.Length; i++)
                {
                    var p = poses[i].Split(' ');
                    float x = float.Parse(p[1], inv), y = float.Parse(p[2], inv), z = float.Parse(p[3], inv), h = g.HeightAt(x, z);
                    sb.Append(' ').Append(p[0]).Append(' ').Append(p[2]).Append('/').Append(h.ToString("F1", inv));
                    if (h > y - 2f) { p[2] = (h + 30f).ToString("F2", inv); poses[i] = string.Join(" ", p); sb.Append(" lifted"); }
                }
                GameStatus.Lines["~strataranges ground"] = sb.ToString();
                break;
            }
            File.WriteAllLines(lifted, poses);
            for (var w = PoseReplay(cam, dir, lifted, StrataRangesHour); w.MoveNext();) yield return null;
            var looks = (System.Environment.GetEnvironmentVariable("STABBY_LOOKS") ?? "").Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries);
            var shown = new System.Collections.Generic.List<int> { 0, 2 };
            if (looks.Length > 0) { shown.Clear(); for (int i = 0; i < poses.Length; i++) shown.Add(i); }
            foreach (var idx in shown)
            {
                var p = poses[idx].Split(' ');
                float F(int i) => float.Parse(p[i], System.Globalization.CultureInfo.InvariantCulture);
                cam.transform.SetPositionAndRotation(new Vector3(F(1), F(2), F(3)), new Quaternion(F(4), F(5), F(6), F(7)));
                for (var w = Settle(120); w.MoveNext();) yield return null;
                foreach (var look in looks)
                {
                    var l = look.Split(':');
                    Shader.EnableKeyword(Stabby.Viewer.Editor.TerrainColour.Keyword);
                    Shader.SetGlobalFloat("_StabbyTerrainDebug", int.Parse(l[1]));
                    Shader.SetGlobalFloat("_StabbyTmProbe", int.Parse(l[2]));
                    for (var w = Settle(60); w.MoveNext();) yield return null;
                    Shot(cam, dir, p[0] + "-" + l[0]);
                    Shader.SetGlobalFloat("_StabbyTerrainDebug", 0);
                    Shader.SetGlobalFloat("_StabbyTmProbe", 0);
                    Shader.DisableKeyword(Stabby.Viewer.Editor.TerrainColour.Keyword);
                }
                if (looks.Length == 0) GameStatus.Lines["~strataranges bench " + p[0]] = Bench(cam, "strataranges " + p[0]);
            }
        }
    }
}
