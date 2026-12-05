using System.IO;
using Stabby.World;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float HipHour = 10f, HipFov = 40f;

        static System.Collections.IEnumerator HipRoofTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            ObjectLibrary lib = null;
            GeneratedWorld map = null;
            Ground ground = default;
            bool found = false;
            foreach (var w in Unity.Entities.World.All)
            {
                if (w.Name != GameSettings.ViewClient) continue;
                lib = w.GetExistingSystemManaged<ObjectColumnsSystem>()?.Field?.Library;
                map = w.GetExistingSystemManaged<ClientMapSystem>()?.Map;
                var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (q.CalculateEntityCount() == 1) { ground = q.GetSingleton<Ground>(); found = true; }
            }
            var pick = variantOnly?.Split(':');
            string id = pick != null && pick.Length == 2 ? pick[0] : "town-building";
            int di = lib == null ? -1 : lib.Objects.FindIndex(o => o.Id == id);
            if (di < 0 || map == null || !found) { GameStatus.Lines["~hiproof"] = GameStatus.Failure = "hiproof: no " + id + ", map or ground"; yield break; }
            var colorOf = typeof(ObjectViewSystem).GetMethod("ColorBase", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            var def = lib.Objects[di];
            string tag = "gv" + WorldConfig.GeneratorVersion;
            int[] variants = pick != null && pick.Length == 2 ? System.Array.ConvertAll(pick[1].Split(','), int.Parse) : new[] { 10, 11 };
            float size = 0.5f * (def.Placement.SizeMinM + def.Placement.SizeMaxM);
            if (!KitSite(ground, map, 60f, out var start)) { GameStatus.Lines["~hiproof"] = GameStatus.Failure = "hiproof: no dry flat strip"; yield break; }
            cam.fieldOfView = HipFov;
            for (var w = ShowHour(HipHour, KitMoon); w.MoveNext();) yield return null;
            var shader = Shader.Find("Stabby/Object");
            var lines = new System.Text.StringBuilder();
            foreach (int v in variants)
            {
                var go = new GameObject("hiproof-" + v);
                float gx = start.x + 30f, gz = start.y, gy = ground.HeightAt(gx, gz);
                go.transform.position = new Vector3(gx, gy, gz);
                for (int p = 0; p < def.Parts.Count; p++)
                {
                    var part = def.Parts[p];
                    var m = ObjectMeshes.Build(part, ObjectMeshes.Key(def.Id, p, v), 0);
                    var pg = new GameObject(def.Id + "-" + p);
                    pg.transform.SetParent(go.transform, false);
                    pg.transform.localPosition = new Vector3(part.OffsetX, part.OffsetY, part.OffsetZ) * size;
                    pg.transform.localScale = new Vector3(part.ScaleX, part.ScaleY, part.ScaleZ) * size;
                    pg.AddComponent<MeshFilter>().sharedMesh = DungeonMesh(m);
                    var mat = new Material(shader);
                    var c = (float4)colorOf.Invoke(null, new object[] { part });
                    mat.SetColor("_BaseColor", new Color(c.x, c.y, c.z, c.w));
                    mat.SetVector("_Fade", new Vector4(1, 1, gy, size));
                    var r = pg.AddComponent<MeshRenderer>();
                    r.sharedMaterial = mat;
                    r.shadowCastingMode = ShadowCastingMode.On;
                }
                var b = new Bounds(go.transform.position, Vector3.zero);
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) b.Encapsulate(r.bounds);
                var corner = new Vector3(b.max.x, b.min.y + 0.72f * b.size.y, b.max.z);
                var target = Vector3.Lerp(corner, b.center + Vector3.up * 0.3f * b.size.y, 0.35f);
                var eye = corner + new Vector3(1f, 0.55f, 1f).normalized * 0.6f * b.extents.magnitude;
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
                for (var w = Settle(60); w.MoveNext();) yield return null;
                Shot(cam, null, "warmup");
                Shot(cam, dir, $"hiproof-{id}-v{v}-{tag}", 1280, 720);
                lines.Append($"v{v} bounds {b.size.x:F1}x{b.size.y:F1}x{b.size.z:F1} at {gx:F0},{gz:F0}; ");
                Object.Destroy(go);
                yield return null;
            }
            GameStatus.Lines["~hiproof"] = $"hiproof {tag}: GV {WorldConfig.GeneratorVersion} {lines}";
        }
    }
}
