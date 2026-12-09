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
                void Find(string name, System.Func<string, float, bool> want, float up, float slopeM)
                {
                    float best = float.MaxValue;
                    Vector3 eye = default, look = default;
                    for (int cz = 8; cz < n - 8; cz += 3)
                    for (int cx = 8; cx < n - 8; cx += 3)
                    {
                        float x = (cx + 0.5f) * cm, z = (cz + 0.5f) * cm, h = ground.HeightAt(x, z);
                        int zi = BiomeBorder.ZoneAt(map, cz * n + cx);
                        if (zi < 0 || zi >= map.Zones.Length || !want(map.Zones[zi], h)) continue;
                        float lx = x + GroundListsLookM, lz = z + GroundListsLookM * 0.5f, hl = ground.HeightAt(lx, lz);
                        if (Mathf.Abs(hl - h) > slopeM) continue;
                        float d = new Vector2(x - home.x, z - home.z).sqrMagnitude;
                        if (d >= best) continue;
                        best = d;
                        eye = new Vector3(x, h + up, z);
                        look = new Vector3(lx, hl, lz);
                    }
                    if (best < float.MaxValue) lines.Add(PoseLine(name, eye, Quaternion.LookRotation(look - eye)));
                }
                Find("gl-forest", (zn, h) => (zn.Contains("boreal") || zn.Contains("temperate-forest")) && !zn.Contains("bog") && !zn.Contains("meadow") && h > 6f, 2.5f, 4f);
                Find("gl-meadow", (zn, h) => (zn.Contains("meadow") || zn.Contains("steppe")) && h > 6f, 2.5f, 3f);
                Find("gl-wet", (zn, h) => (zn.Contains("wetland") || zn.Contains("bog")) && h > 1f, 3f, 3f);
                Find("gl-snow", (zn, h) => zn.Contains("alpine") && h > 720f, 4f, 14f);
                var far = new Vector3(home.x - 300f, ground.HeightAt(home.x - 300f, home.z - 300f) + 520f, home.z - 300f);
                lines.Add(PoseLine("gl-far", far, Quaternion.LookRotation(new Vector3(home.x + 2600f, 80f, home.z + 2600f) - far)));
                int wall = field == null ? -1 : field.Library.Objects.FindIndex(o => o.Id == "dry-stone-wall");
                if (wall >= 0)
                {
                    float best = float.MaxValue;
                    Vector3 at = default;
                    float chunk = field.ChunkMeters;
                    int hx = (int)(home.x / chunk), hz = (int)(home.z / chunk);
                    for (int r = 0; r < 16 && best == float.MaxValue; r++)
                    for (int cz = hz - r; cz <= hz + r; cz++)
                    for (int cx = hx - r; cx <= hx + r; cx++)
                    {
                        if (Mathf.Max(Mathf.Abs(cx - hx), Mathf.Abs(cz - hz)) != r || cx < 0 || cz < 0 || cx >= field.ChunksAcross || cz >= field.ChunksAcross) continue;
                        foreach (var o in field.Chunk(cx, cz))
                        {
                            if (o.Def != wall) continue;
                            float d = new Vector2(o.X - home.x, o.Z - home.z).sqrMagnitude;
                            if (d < best) { best = d; at = new Vector3(o.X, o.Y, o.Z); }
                        }
                    }
                    if (best < float.MaxValue)
                    {
                        var eye = at + new Vector3(-7f, 2.2f, -5f);
                        eye.y = Mathf.Max(eye.y, ground.HeightAt(eye.x, eye.z) + 1.7f);
                        lines.Add(PoseLine("gl-wall", eye, Quaternion.LookRotation(at + Vector3.up * 0.6f - eye)));
                    }
                }
                File.WriteAllLines(path, lines);
            }
            GameStatus.Lines["~groundlists"] = "groundlists: GV " + WorldConfig.GeneratorVersion + ", poses " + path + "\n" + File.ReadAllText(path);
            for (var w = PoseReplay(cam, dir, path, GroundListsHour); w.MoveNext();) yield return null;
            var dbg = Path.Combine(Path.GetDirectoryName(path), "gl-poses-g60.txt");
            File.WriteAllLines(dbg, System.Array.ConvertAll(File.ReadAllLines(path), l => l.Replace("gl-", "gl60-")));
            Stabby.Viewer.Editor.TerrainColour.SetMode(60);
            for (var w = PoseReplay(cam, dir, dbg, GroundListsHour); w.MoveNext();) yield return null;
            Stabby.Viewer.Editor.TerrainColour.SetMode(0);
        }
    }
}
