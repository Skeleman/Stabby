using System.IO;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float GroundProfilesHour = 14.5f;

        static System.Collections.IEnumerator GroundProfilesTour(Camera cam, string dir)
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../out/gp2-poses-seed" + GameSettings.ActiveSeed + ".txt"));
            if (!File.Exists(path))
            {
                Ground ground = default;
                GeneratedWorld map = null;
                foreach (var w in Unity.Entities.World.All)
                {
                    var q = w.Name == GameSettings.ViewClient ? w.EntityManager.CreateEntityQuery(typeof(Ground)) : default;
                    if (w.Name != GameSettings.ViewClient || q.CalculateEntityCount() != 1) continue;
                    var sys = w.GetExistingSystemManaged<ClientMapSystem>();
                    if (sys?.Map == null) continue;
                    ground = q.GetSingleton<Ground>();
                    map = sys.Map;
                    break;
                }
                if (map == null || TerrainLook.Forest == null) { GameStatus.Lines["~groundprofiles"] = GameStatus.Failure = "groundprofiles: no map"; yield break; }
                float cm = map.Config.CellMeters, fcm = TerrainLook.ForestCellM;
                int n = map.Config.Size, fn = TerrainLook.ForestN;
                float ForestAt(float x, float z)
                {
                    int i = Mathf.Clamp((int)(x / fcm), 0, fn - 1), k = Mathf.Clamp((int)(z / fcm), 0, fn - 1), b = 4 * (k * fn + i);
                    return (TerrainLook.Forest[b] + TerrainLook.Forest[b + 1]) / 255f;
                }
                var lines = new System.Collections.Generic.List<string>();
                int Find(string name, System.Func<string, float, float, bool> want, float slopeLo, float slopeHi, System.Func<Vector3, Vector3, bool> ok = null, bool fromBelow = false)
                {
                    float best = float.MaxValue;
                    Vector3 at = default;
                    var down = Vector3.zero;
                    int count = 0;
                    for (int cz = 8; cz < n - 8; cz += 2)
                    for (int cx = 8; cx < n - 8; cx += 2)
                    {
                        float x = (cx + 0.5f) * cm, z = (cz + 0.5f) * cm, h = ground.HeightAt(x, z);
                        int zi = BiomeBorder.ZoneAt(map, cz * n + cx);
                        if (zi < 0 || zi >= map.Zones.Length || !want(map.Zones[zi], h, ForestAt(x, z))) continue;
                        float gx = (ground.HeightAt(x + 4f, z) - ground.HeightAt(x - 4f, z)) / 8f, gz = (ground.HeightAt(x, z + 4f) - ground.HeightAt(x, z - 4f)) / 8f;
                        float slope = Mathf.Sqrt(gx * gx + gz * gz);
                        if (slope < slopeLo || slope > slopeHi) continue;
                        var dn = slope > 0.05f ? new Vector3(-gx, 0, -gz).normalized : new Vector3(0.894f, 0f, 0.447f);
                        if (fromBelow) dn = -dn;
                        if (ok != null && !ok(new Vector3(x, h, z), dn)) continue;
                        count++;
                        float d = new Vector2(x - home.x, z - home.z).sqrMagnitude;
                        if (d >= best) continue;
                        best = d;
                        at = new Vector3(x, h, z);
                        down = dn;
                    }
                    GameStatus.Lines["~gp " + name] = name + ": " + count + " candidates" + (count > 0 ? ", pick " + at : "");
                    if (count == 0) return 0;
                    foreach (var (tag, up, back) in new[] { ("close", 1.6f, 1.5f), ("mid", 9f, 14f) })
                    {
                        var eye = at + Vector3.up * up - down * back;
                        eye.y = Mathf.Max(eye.y, ground.HeightAt(eye.x, eye.z) + 1.4f);
                        var look = at + down * (tag == "close" ? 1.5f : 4f);
                        look.y = ground.HeightAt(look.x, look.z);
                        lines.Add(PoseLine(name + "-" + tag, eye, Quaternion.LookRotation(look - eye)));
                    }
                    return count;
                }
                float SlopeAt(float x, float z)
                {
                    float gx = (ground.HeightAt(x + 4f, z) - ground.HeightAt(x - 4f, z)) / 8f, gz = (ground.HeightAt(x, z + 4f) - ground.HeightAt(x, z - 4f)) / 8f;
                    return Mathf.Sqrt(gx * gx + gz * gz);
                }
                Find("gp-scree", (zn, h, f) => zn.StartsWith("alpine") && h > 6f, 0.62f, 0.82f, (a, d) => SlopeAt(a.x + d.x * 12f, a.z + d.z * 12f) > 1.1f, true);
                Find("gp-pavement", (zn, h, f) => zn.StartsWith("desert") && h > 2f, 0.2f, 0.3f);
                if (Find("gp-litter", (zn, h, f) => (zn.Contains("forest") || zn.Contains("boreal")) && h > 6f && f > 0.5f, 0f, 0.3f, (a, d) => ForestAt(a.x - d.x * 14f, a.z - d.z * 14f) < 0.15f && ForestAt(a.x - d.x * 7f, a.z - d.z * 7f) < 0.35f && ForestAt(a.x - d.x * 3f, a.z - d.z * 3f) < 0.55f) == 0) Find("gp-litter", (zn, h, f) => (zn.Contains("forest") || zn.Contains("boreal")) && h > 6f && f > 0.4f, 0f, 0.4f, (a, d) => ForestAt(a.x - d.x * 14f, a.z - d.z * 14f) < 0.3f && ForestAt(a.x - d.x * 7f, a.z - d.z * 7f) < 0.45f);
                GameStatus.Lines["~gp zones"] = "zones: " + string.Join(" ", map.Zones);
                File.WriteAllLines(path, lines);
            }
            GameStatus.Lines["~groundprofiles"] = "groundprofiles: GV " + WorldConfig.GeneratorVersion + ", poses " + path + "\n" + File.ReadAllText(path);
            GrassViewSystem.Paused = true;
            for (var w = PoseReplay(cam, dir, path, GroundProfilesHour); w.MoveNext();) yield return null;
            foreach (var line in File.ReadAllLines(path))
            {
                var p = line.Split(' ');
                if (p.Length != 8) continue;
                float F(int i) => float.Parse(p[i], System.Globalization.CultureInfo.InvariantCulture);
                cam.transform.SetPositionAndRotation(new Vector3(F(1), F(2), F(3)), new Quaternion(F(4), F(5), F(6), F(7)));
                for (var w = Settle(60); w.MoveNext();) yield return null;
                var off = new double[5];
                var on = new double[5];
                for (int k = 0; k < 5; k++)
                {
                    Shader.SetGlobalFloat("_StabbyDetailOff", 1);
                    off[k] = BenchAt(cam, 3840, 2160);
                    Shader.SetGlobalFloat("_StabbyDetailOff", 0);
                    on[k] = BenchAt(cam, 3840, 2160);
                }
                System.Array.Sort(off);
                System.Array.Sort(on);
                GameStatus.Lines["~gp bench " + p[0]] = $"bench {p[0]} 2160p (ms, detail off/on, median of 5): {off[2]:F2}/{on[2]:F2}, ground detail {on[2] - off[2]:F2}";
            }
            GrassViewSystem.Paused = false;
        }
    }
}
