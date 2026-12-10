using System.IO;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float GroundListsHour = 14.5f, GroundListsLookM = 36f;

        static System.Collections.IEnumerator GroundListsTour(Camera cam, string dir)
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../out/gl-poses-seed" + GameSettings.ActiveSeed + ".txt"));
            if (!File.Exists(path))
            {
                Ground ground = default;
                GeneratedWorld map = null;
                ObjectField field = null;
                foreach (var w in Unity.Entities.World.All)
                {
                    var q = w.Name == GameSettings.ViewClient ? w.EntityManager.CreateEntityQuery(typeof(Ground)) : default;
                    if (w.Name != GameSettings.ViewClient || q.CalculateEntityCount() != 1) continue;
                    var sys = w.GetExistingSystemManaged<ClientMapSystem>();
                    if (sys?.Map == null) continue;
                    ground = q.GetSingleton<Ground>();
                    map = sys.Map;
                    field = w.GetExistingSystemManaged<ObjectColumnsSystem>()?.Field;
                    break;
                }
                if (map == null) { GameStatus.Lines["~groundlists"] = GameStatus.Failure = "groundlists: no map"; yield break; }
                float cm = map.Config.CellMeters;
                int n = map.Config.Size;
                var lines = new System.Collections.Generic.List<string>();
                void Find(string name, System.Func<string, float, bool> want, float slopeLo, float slopeHi)
                {
                    float best = float.MaxValue, bestH = 0;
                    string bestZone = "";
                    Vector3 at = default;
                    int count = 0;
                    for (int cz = 8; cz < n - 8; cz += 2)
                    for (int cx = 8; cx < n - 8; cx += 2)
                    {
                        float x = (cx + 0.5f) * cm, z = (cz + 0.5f) * cm, h = ground.HeightAt(x, z);
                        int zi = BiomeBorder.ZoneAt(map, cz * n + cx);
                        if (zi < 0 || zi >= map.Zones.Length || !want(map.Zones[zi], h)) continue;
                        float gx = (ground.HeightAt(x + 4f, z) - ground.HeightAt(x - 4f, z)) / 8f, gz = (ground.HeightAt(x, z + 4f) - ground.HeightAt(x, z - 4f)) / 8f;
                        float slope = Mathf.Sqrt(gx * gx + gz * gz);
                        if (slope < slopeLo || slope > slopeHi) continue;
                        count++;
                        float d = new Vector2(x - home.x, z - home.z).sqrMagnitude;
                        if (d >= best) continue;
                        best = d;
                        at = new Vector3(x, h, z);
                        bestH = slope;
                        bestZone = map.Zones[zi];
                    }
                    GameStatus.Lines["~gl " + name] = name + ": " + count + " candidates" + (count > 0 ? ", pick " + at + " slope " + bestH + " zone " + bestZone : "");
                    if (count == 0) return;
                    var dir = new Vector3(0.894f, 0f, 0.447f);
                    foreach (var (tag, up) in new[] { ("near", 2f), ("mid", 15f) })
                    {
                        var eye = at + Vector3.up * up;
                        var look = at + dir * (up / Mathf.Tan(30f * Mathf.Deg2Rad));
                        look.y = ground.HeightAt(look.x, look.z);
                        eye.y = Mathf.Max(eye.y, ground.HeightAt(eye.x, eye.z) + 1.7f);
                        lines.Add(PoseLine(name + "-" + tag, eye, Quaternion.LookRotation(look - eye)));
                    }
                }
                Find("gl-forest", (zn, h) => (zn.Contains("boreal") || zn.Contains("temperate-forest")) && !zn.Contains("bog") && !zn.Contains("meadow") && h > 6f, 0.05f, 0.35f);
                Find("gl-dry", (zn, h) => (zn.Contains("steppe") || zn.Contains("shrubland") || zn.Contains("savanna")) && h > 6f, 0.3f, 0.5f);
                Find("gl-wet", (zn, h) => (zn.Contains("wetland") || zn.Contains("bog")) && h > 1f, 0f, 0.2f);
                Find("gl-snow", (zn, h) => (zn.Contains("alpine") || zn.Contains("boreal")) && h > 820f, 0f, 0.4f);
                Find("gl-desert", (zn, h) => zn.StartsWith("desert") && h > 6f, 0f, 0.3f);
                File.WriteAllLines(path, lines);
            }
            GameStatus.Lines["~groundlists"] = "groundlists: GV " + WorldConfig.GeneratorVersion + ", poses " + path + "\n" + File.ReadAllText(path);
            GrassViewSystem.Paused = true;
            for (var w = PoseReplay(cam, dir, path, GroundListsHour); w.MoveNext();) yield return null;
            GrassViewSystem.Paused = false;
        }
    }
}
