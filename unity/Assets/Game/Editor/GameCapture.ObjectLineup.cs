using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Stabby.Viewer;
using Stabby.World;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float LineupHour = 15f, LineupMoon = 0.5f, LineupEyeM = 1.7f, LineupSunDeg = 35f, LineupHalfM = 800f, LineupUpM = 5f, LineupStepM = 100f;
        static readonly Color lineupSoil = new Color(0.45f, 0.39f, 0.28f);

        static T LineupRead<T>(ObjectViewSystem view, string name) => (T)typeof(ObjectViewSystem).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(view);

        static Vector3 LineupStage(Ground ground, float side)
        {
            int n = (int)(side / LineupStepM), reach = (int)(LineupHalfM / LineupStepM);
            var high = new float[n * n];
            for (int i = 0; i < high.Length; i++) high[i] = ground.HeightAt((i % n + 0.5f) * LineupStepM, (i / n + 0.5f) * LineupStepM);
            var best = new Vector3(0, float.MaxValue, 0);
            for (int z = reach; z < n - reach; z++)
                for (int x = reach; x < n - reach; x++)
                {
                    float top = WaterQuery.SeaLevel;
                    for (int dz = -reach; dz <= reach; dz++)
                        for (int dx = -reach; dx <= reach; dx++) top = Mathf.Max(top, high[(z + dz) * n + x + dx]);
                    if (top < best.y) best = new Vector3((x + 0.5f) * LineupStepM, top, (z + 0.5f) * LineupStepM);
                }
            return best + LineupUpM * Vector3.up;
        }

        static System.Collections.IEnumerator ObjectLineupTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            ObjectViewSystem view = null;
            ObjectField field = null;
            GeneratedWorld map = null;
            foreach (var w in Unity.Entities.World.All)
            {
                if (w.Name != GameSettings.ViewClient) continue;
                view = w.GetExistingSystemManaged<ObjectViewSystem>();
                field = w.GetExistingSystemManaged<ObjectColumnsSystem>()?.Field;
                map = w.GetExistingSystemManaged<ClientMapSystem>()?.Map;
            }
            string asked = System.Environment.GetEnvironmentVariable("STABBY_LINEUP");
            if (view == null || field == null || map == null || !FindGround(out var ground)) { GameStatus.Failure = "object lineup: no object view"; yield break; }
            if (string.IsNullOrEmpty(asked)) { GameStatus.Failure = "object lineup: STABBY_LINEUP names no picture"; yield break; }
            for (var w = ShowHour(LineupHour, LineupMoon); w.MoveNext();) yield return null;
            var stage = LineupStage(ground, map.Config.Size * map.Config.CellMeters);
            var sky = DayNightSystem.Shown;
            var toward = Quaternion.Euler(0, LineupSunDeg, 0) * -new Vector3(sky.SunX, 0, sky.SunZ).normalized;
            var right = Vector3.Cross(Vector3.up, toward);
            var eye = stage + LineupEyeM * Vector3.up;
            var floor = new GameObject("lineup-floor");
            floor.transform.position = stage;
            floor.AddComponent<MeshFilter>().sharedMesh = BoardQuad(2f * LineupHalfM, Vector3.forward, _ => Vector4.zero);
            var soil = floor.AddComponent<MeshRenderer>();
            soil.sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            soil.sharedMaterial.SetColor("_BaseColor", lineupSoil);
            soil.sharedMaterial.SetFloat("_Smoothness", 0f);
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(toward));
            cam.fieldOfView = 60f;
            for (var w = Settle(30); w.MoveNext();) yield return null;
            Shot(cam, null, "warmup");
            var meshes = LineupRead<Mesh[]>(view, "meshes");
            var meshBase = LineupRead<int[][]>(view, "meshBase");
            var lods = LineupRead<NativeArray<ObjectDefLod>>(view, "defLods");
            var slots = LineupRead<NativeArray<int>>(view, "slotsNative");
            var colors = LineupRead<NativeArray<float4>>(view, "colorNative");
            var leaves = LineupRead<NativeArray<float4>>(view, "leafNative");
            var casts = LineupRead<bool[]>(view, "shadowMesh");
            var foliage = LineupRead<bool[]>(view, "foliageMesh");
            var materials = (leaf: LineupRead<Material>(view, "foliageMaterial"), plain: LineupRead<Material>(view, "material"));
            float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);
            foreach (var spec in asked.Split(';'))
            {
                var s = spec.Split('|');
                string name = s[0];
                float distance = F(s[1]);
                int wide = int.Parse(s[3]), high = int.Parse(s[4]);
                var detail = DetailView.Current;
                detail.Camera = eye;
                detail.PixelsPerMetre = Detail.ReferencePixelsPerMetre;
                var root = new GameObject("lineup-" + name);
                var said = new List<string>();
                foreach (var item in s[5].Split(','))
                {
                    var v = item.Split(':');
                    int d = field.Library.Objects.FindIndex(o => o.Id == v[0]), look = int.Parse(v[1]);
                    if (d < 0) { GameStatus.Failure = "object lineup: no object " + v[0]; yield break; }
                    var def = field.Library.Objects[d];
                    float size = F(v[2]);
                    var foot = stage + toward * (distance + F(v[4])) + right * F(v[3]);
                    var turn = Quaternion.Euler(0, v.Length > 5 ? F(v[5]) : 0, 0);
                    for (int p = 0; p < def.Parts.Count; p++)
                    {
                        var part = def.Parts[p];
                        int mesh = meshBase[d][p] + look;
                        var at = foot - def.Placement.Sink * size * Vector3.up + turn * new Vector3(part.OffsetX, part.OffsetY, part.OffsetZ) * size;
                        float radius = 0.5f * part.Longest * size;
                        var r = ObjectLodEval.Evaluate(detail, lods[d], casts[mesh], slots[mesh], foliage[mesh], true, radius, at, default);
                        var shown = meshes[mesh * ObjectViewSystem.Stride + r.Offset];
                        said.Add($"{def.Id}/{p} look {look} size {size:F1} m: {Detail.ScreenSize(2f * radius, Vector3.Distance(at, eye), detail.PixelsPerMetre):F0} px, mesh {r.Offset}, far picture {r.Imp:F2}, {(shown == null ? 0 : shown.GetIndexCount(0) / 3)} triangles{(r.On ? "" : ", hidden")}");
                        if (!r.On || shown == null) continue;
                        var go = new GameObject(def.Id);
                        go.transform.SetParent(root.transform, false);
                        go.transform.SetPositionAndRotation(at, turn);
                        go.transform.localScale = size * new Vector3(part.ScaleX, part.ScaleY, part.ScaleZ);
                        go.AddComponent<MeshFilter>().sharedMesh = shown;
                        var draw = go.AddComponent<MeshRenderer>();
                        draw.sharedMaterial = foliage[mesh] ? materials.leaf : materials.plain;
                        draw.shadowCastingMode = r.Shadow > 0 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                        var leaf = leaves[mesh];
                        leaf.w = r.Wind;
                        var block = new MaterialPropertyBlock();
                        block.SetVector("_BaseColor", colors[mesh]);
                        block.SetVector("_Leaf", leaf);
                        block.SetVector("_Fade", new Vector4(r.Fade, ObjectFade.Pack(r.Shadow, 0), stage.y, size));
                        block.SetFloat("_Imp", r.Imp);
                        block.SetFloat("_Thin", r.Thin);
                        draw.SetPropertyBlock(block);
                    }
                }
                cam.fieldOfView = 2f * Mathf.Rad2Deg * Mathf.Atan(0.5f * high / Detail.ReferencePixelsPerMetre);
                cam.transform.rotation = Quaternion.LookRotation(toward) * Quaternion.Euler(-F(s[2]), 0, 0);
                for (var w = Settle(4); w.MoveNext();) yield return null;
                Shot(cam, dir, name, wide, high);
                GameStatus.Lines["~lineup " + name] = string.Join("; ", said.Distinct());
                Object.DestroyImmediate(root);
            }
            Object.DestroyImmediate(floor);
        }
    }
}
