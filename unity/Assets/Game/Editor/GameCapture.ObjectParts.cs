using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const string RunsPath = "Assets/Game/Editor/ObjectRuns.shader", RunsOf = "Stabby/Object";
        const int RunSlots = 0x10000;

        static int RunSlot(float3 at)
        {
            uint3 a = (uint3)(int3)math.round(at * 8);
            uint h = a.x * 0x9E3779B1u ^ a.y * 0xC2B2AE3Du ^ a.z * 0x85EBCA77u;
            return (int)((h ^ h >> 15) & 0xFFFF);
        }

        static uint[] ObjectRuns(Camera cam, CompareFunction test)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(RunsPath);
            var renderer = cam.GetUniversalAdditionalCameraData().scriptableRenderer as UniversalRenderer;
            var worn = Resources.FindObjectsOfTypeAll<Material>().Where(m => m.shader != null && m.shader.name == RunsOf).Select(m => (mat: m, was: m.shader, words: m.shaderKeywords)).ToList();
            var rt = new RenderTexture(BudgetW, BudgetH, 24);
            var runs = new ComputeBuffer(2 * RunSlots, 4);
            var spare = new ComputeBuffer(1, 4);
            var got = new uint[2 * RunSlots];
            var none = new uint[2 * RunSlots];
            var early = new BlockPass { renderPassEvent = RenderPassEvent.BeforeRenderingPrePasses, Runs = runs, Seen = spare };
            var bind = new BlockPass { renderPassEvent = RenderPassEvent.BeforeRenderingOpaques, Runs = runs, Seen = spare };
            var free = new BlockPass { renderPassEvent = RenderPassEvent.AfterRenderingOpaques };
            bool waits = ShaderUtil.allowAsyncCompilation;
            void Bind(ScriptableRenderContext _, Camera c)
            {
                if (c != cam) return;
                renderer.EnqueuePass(early);
                renderer.EnqueuePass(bind);
                renderer.EnqueuePass(free);
            }
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                RenderPipelineManager.beginCameraRendering += Bind;
                Shader.SetGlobalFloat("_ObjectRunTest", (float)test);
                foreach (var m in worn) m.mat.shader = shader;
                for (int k = 0; k < 3; k++)
                {
                    runs.SetData(none);
                    cam.targetTexture = rt;
                    cam.Render();
                    cam.targetTexture = null;
                }
                runs.GetData(got);
            }
            finally
            {
                RenderPipelineManager.beginCameraRendering -= Bind;
                foreach (var m in worn) { m.mat.shader = m.was; m.mat.shaderKeywords = m.words; }
                ShaderUtil.allowAsyncCompilation = waits;
                Object.DestroyImmediate(rt);
                runs.Release();
                spare.Release();
            }
            return got;
        }

        static (int bad, float reach, float edge) MeshSanity(Mesh mesh)
        {
            using var all = MeshUtility.AcquireReadOnlyMeshData(mesh);
            var data = all[0];
            using var at = new NativeArray<Vector3>(data.vertexCount, Allocator.Temp);
            data.GetVertices(at);
            using var tris = new NativeArray<int>(data.GetSubMesh(0).indexCount, Allocator.Temp);
            data.GetIndices(tris, 0);
            int bad = 0;
            float reach = 0, edge = 0;
            foreach (var p in at)
                if (!math.all(math.isfinite((float3)p))) bad++;
                else reach = Mathf.Max(reach, ((Vector3)p - mesh.bounds.center).magnitude);
            for (int t = 0; t < tris.Length; t++) edge = Mathf.Max(edge, Vector3.Distance(at[tris[t]], at[tris[t % 3 == 2 ? t - 2 : t + 1]]));
            return (bad, reach / Mathf.Max(mesh.bounds.extents.magnitude, 1e-6f), edge);
        }

        static void ObjectParts(Camera cam, string name, List<string> lines)
        {
            ObjectViewSystem view = null;
            foreach (var w in Unity.Entities.World.All) if (w.Name == GameSettings.ViewClient) view = w.GetExistingSystemManaged<ObjectViewSystem>();
            if (view == null) { lines.Add($"parts {name}: no object view"); return; }
            uint[] runs = ObjectRuns(cam, CompareFunction.LessEqual), cover = ObjectRuns(cam, CompareFunction.Always);
            var parts = view.DrawnParts(GeometryUtility.CalculateFrustumPlanes(cam), false);
            long depth = 0, colour = 0, all = 0;
            for (int i = 0; i < RunSlots; i++) { depth += runs[2 * i]; colour += runs[2 * i + 1]; all += cover[2 * i]; }
            double screen = (double)BudgetW * BudgetH;
            var known = new HashSet<int>(parts.Select(p => RunSlot(p.part.Pos)));
            lines.Add($"parts {name}: {parts.Count} parts that are not foliage, prepass {depth} px ({depth / screen:P1} of the picture), {all} px with hidden ones, colour {colour} px ({colour / screen:P1}); not matched to a part {known.Aggregate(depth, (n, k) => n - runs[2 * k])} and {known.Aggregate(colour, (n, k) => n - runs[2 * k + 1])}");
            var sane = new Dictionary<Mesh, (int bad, float reach, float edge)>();
            var eye = cam.transform.position;
            foreach (var (kind, mesh, part) in parts.OrderByDescending(p => cover[2 * RunSlot(p.part.Pos)]))
            {
                if (!sane.TryGetValue(mesh, out var s)) sane[mesh] = s = MeshSanity(mesh);
                float3 to = part.Pos - (float3)eye;
                int k = RunSlot(part.Pos);
                lines.Add($"part {name} | {part.Slot} | {kind} | mat {part.Mat} | at {part.Pos.x:F1},{part.Pos.y:F1},{part.Pos.z:F1} | bearing {(math.degrees(math.atan2(to.x, to.z)) + 360) % 360:F0} | {math.length(to):F0} m | radius {part.Sphere.w:F2} | {mesh.GetIndexCount(0) / 3} t | fade {part.Fade.x:F2} | prepass {runs[2 * k]} | hidden too {cover[2 * k]} | colour {runs[2 * k + 1]} | bad {s.bad} reach {s.reach:F2} edge {s.edge:F2}");
            }
            foreach (bool off in new[] { false, true })
            {
                ObjectInstances.Drawing = !off;
                lines.Add($"parts {name} objects {(off ? "off" : "on")} ground {TerrainBlocks(cam, null)}");
            }
            ObjectInstances.Drawing = true;
        }
    }
}
