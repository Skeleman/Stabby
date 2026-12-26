using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Stabby.Game
{
    public sealed class GroundOnce : ScriptableRenderPass
    {
        sealed class TargetData { public RendererListHandle List; }

        sealed class ShadeData
        {
            public TextureHandle A, B, C;
            public Vector4 Size;
        }

        public const string TargetPass = "Stabby Ground Targets", ShadePass = "Stabby Ground Shade";
        static readonly ShaderTagId Tag = new("StabbyGround");
        static readonly int RefId = Shader.PropertyToID("_GroundRef"), SizeId = Shader.PropertyToID("_GroundSize");
        static readonly int AId = Shader.PropertyToID("_GroundA"), BId = Shader.PropertyToID("_GroundB"), CId = Shader.PropertyToID("_GroundC");
        static readonly MaterialPropertyBlock Props = new();
        static Material near, far, shadeNear, shadeFar;
        static GroundOnce pass;
        static bool on;

        GroundOnce() => renderPassEvent = RenderPassEvent.BeforeRenderingOpaques;

        public static bool On
        {
            get => on;
            set { on = value; Switch(); }
        }

        public static void Use(Material nearGround, Material farGround)
        {
            Release();
            near = nearGround;
            far = farGround;
            Switch();
        }

        public static void Release()
        {
            Show(true);
            near = far = null;
            Switch();
        }

        static void Show(bool forward)
        {
            if (near != null) near.SetShaderPassEnabled("UniversalForward", forward);
            if (far != null) far.SetShaderPassEnabled("UniversalForward", forward);
        }

        static void Switch()
        {
            RenderPipelineManager.beginCameraRendering -= Enqueue;
            var shader = on && near != null && far != null ? Shader.Find("Hidden/Stabby/GroundOnce") : null;
            bool run = shader != null && shader.isSupported;
            Show(!run);
            if (!run)
            {
                if (shadeNear != null) Object.DestroyImmediate(shadeNear);
                if (shadeFar != null) Object.DestroyImmediate(shadeFar);
                shadeNear = shadeFar = null;
                return;
            }
            if (shadeNear == null) shadeNear = new Material(shader) { hideFlags = HideFlags.DontSave };
            if (shadeFar == null) shadeFar = new Material(shader) { hideFlags = HideFlags.DontSave };
            far.SetFloat(RefId, 2);
            shadeFar.SetFloat(RefId, 2);
            shadeFar.EnableKeyword("STABBY_TERRAIN_FAR");
            pass ??= new GroundOnce();
            RenderPipelineManager.beginCameraRendering += Enqueue;
        }

        static void Enqueue(ScriptableRenderContext context, Camera cam)
        {
            if (cam.cameraType == CameraType.Preview) return;
            cam.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var camera = frame.Get<UniversalCameraData>();
            var rendering = frame.Get<UniversalRenderingData>();
            var res = frame.Get<UniversalResourceData>();
            int width = camera.cameraTargetDescriptor.width, height = camera.cameraTargetDescriptor.height;
            TextureHandle Target(string name, GraphicsFormat format, bool clear) => graph.CreateTexture(new TextureDesc(width, height) { name = name, format = format, filterMode = FilterMode.Point, clearBuffer = clear, clearColor = Color.clear });
            var a = Target("StabbyGroundA", GraphicsFormat.R32G32B32A32_UInt, false);
            var b = Target("StabbyGroundB", GraphicsFormat.R32G32B32A32_UInt, false);
            var c = Target("StabbyGroundC", GraphicsFormat.R32G32_UInt, true);
            using (var builder = graph.AddRasterRenderPass<TargetData>(TargetPass, out var data, new ProfilingSampler(TargetPass)))
            {
                var sort = SortingCriteria.SortingLayer | SortingCriteria.RenderQueue | SortingCriteria.OptimizeStateChanges | SortingCriteria.CanvasOrder;
                var draw = RenderingUtils.CreateDrawingSettings(Tag, rendering, camera, frame.Get<UniversalLightData>(), sort);
                data.List = graph.CreateRendererList(new RendererListParams(rendering.cullResults, draw, new FilteringSettings(RenderQueueRange.opaque, camera.camera.cullingMask)));
                builder.UseRendererList(data.List);
                builder.SetRenderAttachment(a, 0, AccessFlags.Write);
                builder.SetRenderAttachment(b, 1, AccessFlags.Write);
                builder.SetRenderAttachment(c, 2, AccessFlags.Write);
                builder.SetRenderAttachmentDepth(res.activeDepthTexture, AccessFlags.ReadWrite);
                builder.UseAllGlobalTextures(true);
                builder.SetRenderFunc(static (TargetData d, RasterGraphContext ctx) => ctx.cmd.DrawRendererList(d.List));
            }
            using (var builder = graph.AddRasterRenderPass<ShadeData>(ShadePass, out var data, new ProfilingSampler(ShadePass)))
            {
                data.A = a;
                data.B = b;
                data.C = c;
                data.Size = new Vector4(width, height, 0, 0);
                builder.UseTexture(a, AccessFlags.Read);
                builder.UseTexture(b, AccessFlags.Read);
                builder.UseTexture(c, AccessFlags.Read);
                if (res.mainShadowsTexture.IsValid()) builder.UseTexture(res.mainShadowsTexture, AccessFlags.Read);
                if (res.additionalShadowsTexture.IsValid()) builder.UseTexture(res.additionalShadowsTexture, AccessFlags.Read);
                builder.UseAllGlobalTextures(true);
                builder.SetRenderAttachment(res.activeColorTexture, 0, AccessFlags.Write);
                builder.SetRenderAttachmentDepth(res.activeDepthTexture, AccessFlags.Read);
                builder.SetRenderFunc(static (ShadeData d, RasterGraphContext ctx) =>
                {
                    Props.SetTexture(AId, d.A);
                    Props.SetTexture(BId, d.B);
                    Props.SetTexture(CId, d.C);
                    Props.SetVector(SizeId, d.Size);
                    ctx.cmd.DrawProcedural(Matrix4x4.identity, shadeNear, 0, MeshTopology.Triangles, 3, 1, Props);
                    ctx.cmd.DrawProcedural(Matrix4x4.identity, shadeFar, 0, MeshTopology.Triangles, 3, 1, Props);
                });
            }
        }
    }
}
