using System.Collections.Generic;
using System.Linq;
using Stabby.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const int PackRounds = 3;

        static System.Collections.IEnumerator VertexPackTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            Ground ground = default;
            GeneratedWorld map = null;
            ObjectField field = null;
            foreach (var w in Unity.Entities.World.All)
            {
                if (w.Name != GameSettings.ViewClient) continue;
                map = w.GetExistingSystemManaged<ClientMapSystem>()?.Map;
                field = w.GetExistingSystemManaged<ObjectColumnsSystem>()?.Field;
                var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (q.CalculateEntityCount() == 1) ground = q.GetSingleton<Ground>();
            }
            if (map == null || field == null || !ground.Blob.IsCreated) { GameStatus.Lines["~pack"] = GameStatus.Failure = "pack: no map, field or ground"; yield break; }
            cam.fieldOfView = 60f;
            PrecipSystem.PinnedPrecip = 0f;
            PrecipSystem.PinnedCover = 0.45f;
            var plans = System.Threading.Tasks.Task.Run(() => field.TownPlans());
            while (!plans.IsCompleted) yield return null;
            var lines = new List<string>();
            string[] views = { "forest", "slope", "town", "nearcliff", "farlod" };
            int[] modes = (System.Environment.GetEnvironmentVariable("STABBY_PACK_MODES") ?? "1,0").Split(',').Select(int.Parse).ToArray();
            Vector3 slopeEye = default, slopeFwd = Vector3.forward;
            for (int v = 0; v < views.Length; v++)
            {
                string name = views[v];
                for (var w = ShowHour(SlotHour, SlotMoon); w.MoveNext();) yield return null;
                bool aimed = true;
                if (v == 0) { aimed = AimBiome(cam, "temperate-forest") && AimForest(cam, "temperate-forest", 2); cam.transform.rotation = Quaternion.Euler(4f, cam.transform.eulerAngles.y, 0f); }
                else if (v == 1) { aimed = AimSpikeCanyon(cam, ground, map, new List<Vector4>()); slopeEye = cam.transform.position; slopeFwd = cam.transform.forward; }
                else if (v == 2)
                {
                    var town = plans.IsFaulted ? null : plans.Result.OrderBy(p => new Vector2(p.X - home.x, p.Z - home.z).sqrMagnitude).FirstOrDefault();
                    aimed = town != null;
                    if (aimed)
                    {
                        var u = new Vector3(town.Ux, 0, town.Uz).normalized;
                        var centre = new Vector3(town.X, ground.HeightAt(town.X, town.Z), town.Z);
                        var eye = centre - u * (town.LaneM + TownEyeBack) + new Vector3(-u.z, 0, u.x) * 6f;
                        eye.y = Mathf.Max(ground.HeightAt(eye.x, eye.z), centre.y) + TownEyeUp;
                        cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(centre + Vector3.up * 2f - eye));
                    }
                }
                else if (v == 3) aimed = AimDenCliff(cam);
                else
                {
                    var f = new Vector3(slopeFwd.x, 0, slopeFwd.z).normalized;
                    var eye = slopeEye + Vector3.up * 90f;
                    eye.y = Mathf.Max(eye.y, ground.HeightAt(eye.x, eye.z) + 90f);
                    cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(f) * Quaternion.Euler(9f, 0, 0));
                }
                if (!aimed) { lines.Add($"pack {name}: no view"); continue; }
                for (var w = Settle(240); w.MoveNext();) yield return null;
                for (int k = 0; k < 1800 && ObjectViewSystem.Pending > 0; k++) yield return null;
                Shot(cam, null, "warmup");
                var p = cam.transform.position;
                var per = new Dictionary<int, List<double>>();
                for (int r = 0; r < PackRounds; r++)
                {
                    for (int mi = 0; mi < modes.Length; mi++)
                    {
                        int mode = modes[r % 2 == 0 ? mi : modes.Length - 1 - mi];
                        TerrainViewSystem.PackMode = mode;
                        for (int k = 0; k < 4; k++) yield return null;
                        for (var w = Settle(90); w.MoveNext();) yield return null;
                        for (int k = 0; k < 1800 && (GameStatus.TerrainBehind > 0 || ObjectViewSystem.Pending > 0); k++) yield return null;
                        for (var w = Settle(30); w.MoveNext();) yield return null;
                        Shot(cam, dir, $"pack-{name}-m{mode}-r{r}", 1280, 720);
                        var ms = new double[3];
                        for (int k = 0; k < ms.Length; k++) { ms[k] = BenchAt(cam, 3840, 2160); yield return null; }
                        System.Array.Sort(ms);
                        if (!per.TryGetValue(mode, out var list)) per[mode] = list = new List<double>();
                        list.Add(ms[1]);
                        lines.Add($"pack {name} m{mode} r{r}: {ms[1]:F2} ms ({ms[0]:F2}..{ms[2]:F2}), {PackMemory()}");
                        GameStatus.Lines["~pack"] = string.Join("\n", lines);
                    }
                }
                foreach (int mode in modes)
                {
                    var sorted = per[mode].OrderBy(m => m).ToArray();
                    lines.Add($"pack {name} m{mode} 2160p: median {sorted[sorted.Length / 2]:F2} ms, rounds {string.Join(" ", per[mode].Select(m => m.ToString("F2")))}, eye {p.x:F0},{p.y:F0},{p.z:F0}");
                }
                GameStatus.Lines["~pack"] = string.Join("\n", lines);
            }
            TerrainViewSystem.PackMode = 0;
            PrecipSystem.PinnedPrecip = null;
            PrecipSystem.PinnedCover = null;
            GameStatus.Lines["~pack"] = string.Join("\n", lines);
        }

        static string PackMemory()
        {
            long vb = 0, ib = 0, used = 0;
            int meshes = 0, stride = 0;
            foreach (var m in Resources.FindObjectsOfTypeAll<Mesh>())
            {
                if (m.vertexAttributeCount < 8 || !m.HasVertexAttribute(VertexAttribute.TexCoord4) || m.subMeshCount != 1 || m.name != "Terrain") continue;
                if (m.GetVertexAttributeFormat(VertexAttribute.Position) != VertexAttributeFormat.Float32) continue;
                stride = m.GetVertexBufferStride(0);
                if (stride != 52 && stride != 92 && stride != 64 && stride != 60) continue;
                meshes++;
                vb += (long)stride * m.vertexCount;
                ib += (long)m.GetIndexCount(0) * (m.indexFormat == IndexFormat.UInt32 ? 4 : 2);
                used += m.GetSubMesh(0).vertexCount;
            }
            return $"terrain {meshes} meshes, stride {stride} B, VB {vb / 1048576.0:F1} MB, IB {ib / 1048576.0:F1} MB, used verts {used} ({used * (long)stride / 1048576.0:F1} MB)";
        }
    }
}
