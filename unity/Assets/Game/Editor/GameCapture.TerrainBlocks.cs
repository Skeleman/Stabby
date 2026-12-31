using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const string BlocksPath = "Assets/Game/Editor/TerrainBlocks.shader", BlocksOf = "Stabby/VertexLit";

        struct BlockPixel { public uint Id, Bits, At; }

        sealed class BlockPass : ScriptableRenderPass
        {
            public ComputeBuffer Runs, Seen;

            sealed class Data { public ComputeBuffer Runs, Seen; }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                using var builder = graph.AddUnsafePass<Data>("Ground block targets", out var data);
                (data.Runs, data.Seen) = (Runs, Seen);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (Data d, UnsafeGraphContext ctx) =>
                {
                    if (d.Runs == null) { ctx.cmd.ClearRandomWriteTargets(); return; }
                    ctx.cmd.SetRandomWriteTarget(4, d.Runs, false);
                    ctx.cmd.SetRandomWriteTarget(5, d.Seen, false);
                });
            }
        }

        static string TerrainBlocks(Camera cam, string dump)
        {
            RequirePinnedTime("terrain blocks");
            GameStatus.ToolFrame = Time.frameCount;
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(BlocksPath);
            var renderer = cam.GetUniversalAdditionalCameraData().scriptableRenderer as UniversalRenderer;
            var split = GroundOnce.Mode;
            GroundOnce.Mode = GroundMode.Off;
            var worn = new List<(Material mat, Shader shader, string[] words, bool dirty)>();
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                if (m.shader != null && m.shader.name == BlocksOf) worn.Add((m, m.shader, m.shaderKeywords, EditorUtility.IsDirty(m)));
            if (shader == null || renderer == null || worn.Count == 0) { GroundOnce.Mode = split; return "blocks: no shader, renderer or terrain material"; }
            int w = BudgetW & ~1, h = BudgetH & ~1;
            var rt = new RenderTexture(w, h, 24);
            var runs = new ComputeBuffer(1, 4);
            var seen = new ComputeBuffer(w * h, 12);
            var none = new BlockPixel[w * h];
            var ground = new BlockPixel[w * h];
            var cover = new BlockPixel[w * h];
            var priming = renderer.depthPrimingMode;
            bool waits = ShaderUtil.allowAsyncCompilation;
            var count = new uint[1];
            var bind = new BlockPass { renderPassEvent = RenderPassEvent.BeforeRenderingOpaques, Runs = runs, Seen = seen };
            var free = new BlockPass { renderPassEvent = RenderPassEvent.AfterRenderingOpaques };
            void Bind(ScriptableRenderContext _, Camera c)
            {
                if (c != cam) return;
                renderer.EnqueuePass(bind);
                renderer.EnqueuePass(free);
            }
            uint Count(DepthPrimingMode mode, CompareFunction test, BlockPixel[] into)
            {
                renderer.depthPrimingMode = mode;
                Shader.SetGlobalFloat("_StabbyBlockTest", (float)test);
                Shader.SetGlobalFloat("_StabbyBlockWide", w);
                seen.SetData(none);
                count[0] = 0;
                runs.SetData(count);
                cam.targetTexture = rt;
                cam.Render();
                cam.targetTexture = null;
                runs.GetData(count);
                seen.GetData(into);
                return count[0];
            }
            uint primed, bare = 0;
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                RenderPipelineManager.beginCameraRendering += Bind;
                foreach (var m in worn) m.mat.shader = shader;
                for (int warmup = 0; warmup < 2; warmup++) bare = Count(DepthPrimingMode.Disabled, CompareFunction.LessEqual, ground);
                Count(DepthPrimingMode.Disabled, CompareFunction.Always, cover);
                primed = Count(DepthPrimingMode.Forced, CompareFunction.LessEqual, ground);
            }
            finally
            {
                RenderPipelineManager.beginCameraRendering -= Bind;
                foreach (var m in worn)
                {
                    m.mat.shader = m.shader;
                    m.mat.shaderKeywords = m.words;
                    if (!m.dirty) EditorUtility.ClearDirty(m.mat);
                }
                renderer.depthPrimingMode = priming;
                GroundOnce.Mode = split;
                ShaderUtil.allowAsyncCompilation = waits;
                Object.DestroyImmediate(rt);
                runs.Release();
                seen.Release();
            }
            long pixels = 0, shaded = 0, filled = 0;
            for (int y = 0; y < h; y += 2)
                for (int x = 0; x < w; x += 2)
                {
                    int at = y * w + x;
                    uint a = ground[at].Id, b = ground[at + 1].Id, c = ground[at + w].Id, d = ground[at + w + 1].Id;
                    int held = (a != 0 ? 1 : 0) + (b != 0 ? 1 : 0) + (c != 0 ? 1 : 0) + (d != 0 ? 1 : 0);
                    if (held == 0) continue;
                    pixels += held;
                    filled += 4;
                    shaded += 4 * ((a != 0 ? 1 : 0) + (b != 0 && b != a ? 1 : 0) + (c != 0 && c != a && c != b ? 1 : 0) + (d != 0 && d != a && d != b && d != c ? 1 : 0));
                }
            if (dump != null)
            {
                File.WriteAllBytes(dump + ".ground", MemoryMarshal.AsBytes<BlockPixel>(ground).ToArray());
                File.WriteAllBytes(dump + ".cover", MemoryMarshal.AsBytes<BlockPixel>(cover).ToArray());
            }
            if (pixels == 0 || bare < pixels) return $"blocks at {w}x{h}: the counter missed draws, {bare} runs for {pixels} ground pixels";
            double all = (double)w * h, seenGround = pixels, done = shaded;
            return $"blocks at {w}x{h}: ground {pixels} px ({pixels / all:P1} of the picture), shaded {shaded} px in 2x2 blocks ({shaded / seenGround:F3} a ground pixel), {(shaded - filled) / done:P1} of it for blocks split between triangles, {(filled - pixels) / done:P1} for the ground's outline; runs with priming {primed} ({primed / seenGround:F3}), without {bare} ({bare / seenGround:F3})";
        }
    }
}
