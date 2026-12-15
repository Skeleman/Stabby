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
        const float DripstoneHour = 15f;
        static readonly string[] HostRocks = { "small-rock", "scree", "talus", "cliff-scree", "field-stone", "boulder", "large-boulder", "boulder-cluster", "fallen-slab", "stalactite", "stalagmite", "cave-rubble", "dripstone-column" };

        static System.Collections.IEnumerator DripstoneTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../out/dp-poses-seed" + GameSettings.ActiveSeed + ".txt"));
            Ground ground = default;
            ObjectField field = null;
            GeneratedWorld map = null;
            foreach (var w in Unity.Entities.World.All)
            {
                var s = w.GetExistingSystemManaged<ClientMapSystem>();
                var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                var oq = w.EntityManager.CreateEntityQuery(typeof(ObjectColumns));
                if (s?.Map == null || q.CalculateEntityCount() != 1 || oq.CalculateEntityCount() != 1) continue;
                map = s.Map;
                ground = q.GetSingleton<Ground>();
                field = oq.GetSingleton<ObjectColumns>().Field;
                break;
            }
            if (map == null || field == null) { GameStatus.Lines["~dripstone"] = GameStatus.Failure = "dripstone: no map"; yield break; }
            for (var w = ShowHour(DripstoneHour); w.MoveNext();) yield return null;
            if (!File.Exists(path)) File.WriteAllLines(path, DripstonePoses(ground, field));
            GameStatus.Lines["~dripstone"] = "dripstone: GV " + WorldConfig.GeneratorVersion + ", poses " + path + "\n" + File.ReadAllText(path);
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
                bool under = p[0].StartsWith("dp-cave") || p[0].StartsWith("dp-host-under");
                if (!under) { Shot(cam, dir, p[0]); continue; }
                var lamp = new GameObject("DripLamp").AddComponent<Light>();
                lamp.type = LightType.Point;
                lamp.range = 80f;
                lamp.intensity = 60f;
                lamp.color = new Color(1f, 0.93f, 0.82f);
                lamp.shadows = LightShadows.None;
                lamp.transform.position = cam.transform.position - 3f * cam.transform.right + 1.5f * Vector3.up;
                GeometryShot(cam, dir, p[0]);
                Object.DestroyImmediate(lamp.gameObject);
            }
        }

        static List<string> DripstonePoses(Ground ground, ObjectField field)
        {
            var lines = new List<string>();
            ref var g = ref ground.Blob.Value;
            var drips = new List<FeatureEdit>();
            for (int k = 0; k < g.Edits.Length; k++)
                if (g.Edits[k].Shape == FeatureEdit.Speleothem && g.Edits[k].T == 1f) drips.Add(g.Edits[k]);
            var rooms = new List<(int n, FeatureEdit e, Vector3 at)>();
            for (int k = 0; k < g.Edits.Length; k++)
            {
                var e = g.Edits[k];
                if (e.Shape != FeatureEdit.CaveRoom || e.Kind != FeatureEdit.Carve || e.Ice || e.Obsidian || e.R < 6f) continue;
                var near = drips.Where(d => new Vector2(d.Ax - e.Ax, d.Az - e.Az).magnitude < 1.5f * e.R).ToList();
                if (near.Count == 0) continue;
                var at = new Vector3(near.Average(d => 0.5f * (d.Ax + d.Bx)), near.Average(d => 0.5f * (d.Ay + d.By)), near.Average(d => 0.5f * (d.Az + d.Bz)));
                rooms.Add((near.Count, e, at));
            }
            foreach (var (n, e, at) in rooms.OrderByDescending(r => r.n).Take(4))
            {
                float floor = e.Ay - e.R * Features.CaveHollow;
                var eye = new Vector3(e.Ax, floor + Mathf.Min(0.45f * e.R * Features.CaveHollow, 4f), e.Az);
                var flat = new Vector3(at.x - eye.x, 0, at.z - eye.z);
                if (flat.magnitude < 6f)
                {
                    var away = flat.sqrMagnitude > 1e-3f ? flat.normalized : new Vector3(e.Bx - e.Ax, 0, e.Bz - e.Az).normalized;
                    eye = new Vector3(at.x - away.x * 8f, eye.y, at.z - away.z * 8f);
                }
                lines.Add(PoseLine("dp-cave-" + lines.Count + "-n" + n, eye, Quaternion.LookRotation(at - eye)));
            }
            var lib = field.Library;
            var want = new Dictionary<int, string>();
            foreach (var id in HostRocks)
            {
                int d = lib.Objects.FindIndex(o => o.Id == id);
                if (d >= 0) want[d] = id;
            }
            var found = new Dictionary<int, ObjectInstance>();
            int across = field.ChunksAcross, mid = across / 2;
            for (int ring = 0; ring < mid && found.Count < want.Count; ring++)
                for (int cz = mid - ring; cz <= mid + ring; cz++)
                    for (int cx = mid - ring; cx <= mid + ring; cx++)
                    {
                        if (System.Math.Max(System.Math.Abs(cx - mid), System.Math.Abs(cz - mid)) != ring || cx < 0 || cz < 0 || cx >= across || cz >= across) continue;
                        foreach (var o in field.Chunk(cx, cz).Concat(field.CaveChunk(cx, cz)))
                            if (want.ContainsKey(o.Def) && (!found.TryGetValue(o.Def, out var best) || o.Size > best.Size)) found[o.Def] = o;
                    }
            foreach (var kv in found)
            {
                var o = kv.Value;
                bool under = o.Y < ground.HeightAt(o.X, o.Z) - 2f;
                float reach = Mathf.Max(2.5f, 3.5f * o.Size);
                var c = new Vector3(o.X, o.Y + 0.3f * o.Size, o.Z);
                var eye = c + new Vector3(reach * 0.8f, reach * 0.45f, reach * 0.6f);
                if (!under) eye.y = Mathf.Max(eye.y, ground.HeightAt(eye.x, eye.z) + 1.2f);
                lines.Add(PoseLine((under ? "dp-host-under-" : "dp-host-") + want[kv.Key], eye, Quaternion.LookRotation(c - eye)));
            }
            return lines;
        }
    }
}
