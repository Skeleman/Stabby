using System.IO;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float FarStrataHour = 15f;

        static System.Collections.IEnumerator FarStrataTour(Camera cam, string dir)
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../out/fs-poses-seed" + GameSettings.ActiveSeed + ".txt"));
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
                if (map == null) { GameStatus.Lines["~farstrata"] = GameStatus.Failure = "farstrata: no map"; yield break; }
                int n = map.Config.Size;
                float cm = map.Config.CellMeters, size = n * cm;
                float bestSea = 0, bestPeak = 0, bestNear = float.MaxValue;
                Vector3 sea = default, seaDir = default, peak = default, near = default, nearDir = default;
                for (int z = 4; z < n - 4; z += 2)
                for (int x = 4; x < n - 4; x += 2)
                {
                    int i = z * n + x;
                    if (map.Sea[i]) continue;
                    float h = map.HeightOf(i);
                    if (h > bestPeak) { bestPeak = h; peak = new Vector3(x * cm, h, z * cm); }
                    if (h > bestSea)
                        for (int k = 0; k < 4; k++)
                        {
                            int dx = k == 0 ? 3 : k == 1 ? -3 : 0, dz = k == 2 ? 3 : k == 3 ? -3 : 0;
                            if (!map.Sea[(z + dz) * n + x + dx]) continue;
                            bestSea = h; sea = new Vector3(x * cm, h, z * cm); seaDir = new Vector3(dx, 0, dz).normalized;
                            break;
                        }
                    float gx = (map.HeightOf(i + 1) - map.HeightOf(i - 1)) / (2 * cm), gz = (map.HeightOf(i + n) - map.HeightOf(i - n)) / (2 * cm);
                    if (gx * gx + gz * gz < 2f || h < 5) continue;
                    float d = new Vector2(x * cm - home.x, z * cm - home.z).sqrMagnitude;
                    if (d >= bestNear) continue;
                    bestNear = d; near = new Vector3(x * cm, h, z * cm); nearDir = new Vector3(-gx, 0, -gz).normalized;
                }
                Vector3 Clamp(Vector3 p) => new Vector3(Mathf.Clamp(p.x, 50, size - 50), p.y, Mathf.Clamp(p.z, 50, size - 50));
                var lines = new System.Collections.Generic.List<string>();
                var se = Clamp(sea + seaDir * 1400f);
                se.y = Mathf.Max(ground.HeightAt(se.x, se.z), 0) + 40f;
                lines.Add(PoseLine("fs-seacliff", se, Quaternion.LookRotation(new Vector3(sea.x, sea.y * 0.5f, sea.z) - se)));
                var toHome = new Vector3(home.x - peak.x, 0, home.z - peak.z).normalized;
                var me = Clamp(peak + toHome * 3500f);
                me.y = ground.HeightAt(me.x, me.z) + 120f;
                lines.Add(PoseLine("fs-mountains", me, Quaternion.LookRotation(new Vector3(peak.x, peak.y * 0.6f, peak.z) - me)));
                near.y = ground.HeightAt(near.x, near.z);
                var ne = near + nearDir * 30f;
                ne.y = Mathf.Max(near.y + 6f, ground.HeightAt(ne.x, ne.z) + 1.7f);
                lines.Add(PoseLine("fs-nearcliff", ne, Quaternion.LookRotation(near + Vector3.up * 4f - ne)));
                File.WriteAllLines(path, lines);
            }
            GameStatus.Lines["~farstrata"] = "farstrata: GV " + WorldConfig.GeneratorVersion + ", poses " + path + "\n" + File.ReadAllText(path);
            for (var w = PoseReplay(cam, dir, path, FarStrataHour); w.MoveNext();) yield return null;
            var first = File.ReadAllLines(path)[0].Split(' ');
            float F(int i) => float.Parse(first[i], System.Globalization.CultureInfo.InvariantCulture);
            cam.transform.SetPositionAndRotation(new Vector3(F(1), F(2), F(3)), new Quaternion(F(4), F(5), F(6), F(7)));
            for (var w = Settle(120); w.MoveNext();) yield return null;
            GameStatus.Lines["~farstrata bench"] = Bench(cam, "farstrata seacliff");
        }
    }
}
