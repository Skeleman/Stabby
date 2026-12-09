using System.IO;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float GroundVarietyHour = 15.5f, GroundVarietyEyeUp = 3f, GroundVarietyLookM = 40f, GroundVarietyShoreM = 4f;

        static System.Collections.IEnumerator GroundVarietyTour(Camera cam, string dir)
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../out/gv-poses-seed" + GameSettings.ActiveSeed + ".txt"));
            if (!File.Exists(path))
            {
                Ground ground = default;
                GeneratedWorld map = null;
                SurfaceDetail surface = null;
                foreach (var w in Unity.Entities.World.All)
                {
                    var q = w.Name == GameSettings.ViewClient ? w.EntityManager.CreateEntityQuery(typeof(Ground)) : default;
                    if (w.Name != GameSettings.ViewClient || q.CalculateEntityCount() != 1) continue;
                    var sys = w.GetExistingSystemManaged<ClientMapSystem>();
                    if (sys?.Map == null || sys.Materials?.Surface == null) continue;
                    ground = q.GetSingleton<Ground>();
                    map = sys.Map;
                    surface = sys.Materials.Surface;
                    break;
                }
                if (map == null) { GameStatus.Lines["~groundvariety"] = GameStatus.Failure = "groundvariety: no map"; yield break; }
                var at = new Vector3(11500, 140, 6800);
                var lines = new System.Collections.Generic.List<string> { PoseLine("gv-overview", at, Quaternion.LookRotation(new Vector3(12100, 10, 6400) - at)) };
                var far = new Vector3(11500, 700, 6800);
                lines.Add(PoseLine("gv-far", far, Quaternion.LookRotation(new Vector3(8300, 60, 5450) - far)));
                var rd = new Vector3(600, 0, -400).normalized;
                var bed = at;
                for (float t = 100; t < 720; t += 2)
                {
                    var p = at + rd * t;
                    p.y = ground.HeightAt(p.x, p.z);
                    if (t == 100 || p.y < bed.y) bed = p;
                }
                var re = bed - rd * 35 + Vector3.up * 14;
                lines.Add(PoseLine("gv-river", re, Quaternion.LookRotation(bed + rd * 12 - re)));
                float cm = map.Config.CellMeters;
                int n = map.Config.Size;
                foreach (var kind in new[] { "meadow", "steppe" })
                {
                    float best = float.MaxValue;
                    Vector3 eye = default, look = default;
                    for (int cz = 8; cz < n - 8; cz += 4)
                    for (int cx = 8; cx < n - 8; cx += 4)
                    {
                        float x = (cx + 0.5f) * cm, z = (cz + 0.5f) * cm;
                        if (TrailCoat(map, surface, x, z) != 0 || !map.Zones[BiomeBorder.ZoneAt(map, cz * n + cx)].Contains(kind)) continue;
                        float h = ground.HeightAt(x, z), lx = x + GroundVarietyLookM, lz = z + GroundVarietyLookM * 0.5f, hl = ground.HeightAt(lx, lz);
                        bool flat = true;
                        for (int k = 0; k < 9 && flat; k++)
                        {
                            float sx = x + (k % 3 - 1) * 30f + GroundVarietyLookM * 0.5f, sz = z + (k / 3 - 1) * 30f;
                            flat = TrailCoat(map, surface, sx, sz) == 0 && Mathf.Abs(ground.HeightAt(sx, sz) - h) < 3f;
                        }
                        if (!flat || h < GroundVarietyShoreM) continue;
                        float d = new Vector2(x - home.x, z - home.z).sqrMagnitude;
                        if (d >= best) continue;
                        best = d;
                        eye = new Vector3(x, h + GroundVarietyEyeUp, z);
                        look = new Vector3(lx, hl, lz);
                    }
                    if (best < float.MaxValue) lines.Add(PoseLine("gv-" + kind, eye, Quaternion.LookRotation(look - eye)));
                }
                File.WriteAllLines(path, lines);
            }
            GameStatus.Lines["~groundvariety"] = "groundvariety: GV " + WorldConfig.GeneratorVersion + ", poses " + path + "\n" + File.ReadAllText(path);
            for (var w = PoseReplay(cam, dir, path, GroundVarietyHour); w.MoveNext();) yield return null;
        }
    }
}
