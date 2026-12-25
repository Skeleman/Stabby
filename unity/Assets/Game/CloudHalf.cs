using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Stabby.Game
{
    public sealed class CloudHalf : ScriptableRenderPass
    {
        sealed class Data
        {
            public CloudHalf Pass;
            public TextureHandle Depth;
        }

        static readonly int TargetId = Shader.PropertyToID("_StabbyCloudHalf"), UvId = Shader.PropertyToID("_StabbyCloudHalfUV"), OnId = Shader.PropertyToID("_StabbyCloudHalfOn");
        static readonly int RayId = Shader.PropertyToID("_HalfRay"), DepthId = Shader.PropertyToID("_HalfDepth"), DepthAtId = Shader.PropertyToID("_HalfDepthAt"), DepthFlipId = Shader.PropertyToID("_HalfDepthFlip");
        static readonly int OffId = Shader.PropertyToID("_StabbyCloudsOff"), CoverId = Shader.PropertyToID("_StabbyCloudCover"), SheetCoverId = Shader.PropertyToID("_StabbySheetCover");
        static readonly Dictionary<Camera, CloudHalf> Passes = new();
        static Material material;

        readonly MaterialPropertyBlock props = new();
        readonly Vector4[] ray = new Vector4[3], uv = new Vector4[3];
        Vector4 depthAt;
        RTHandle target;

        CloudHalf() => renderPassEvent = RenderPassEvent.BeforeRenderingSkybox;

        public static void Enable()
        {
            Disable();
            var shader = Shader.Find("Hidden/Stabby/CloudHalf");
            if (shader == null || !shader.isSupported) return;
            material = new Material(shader) { hideFlags = HideFlags.DontSave };
            RenderPipelineManager.beginCameraRendering += Enqueue;
            RenderPipelineManager.endCameraRendering += Close;
        }

        public static void Disable()
        {
            RenderPipelineManager.beginCameraRendering -= Enqueue;
            RenderPipelineManager.endCameraRendering -= Close;
            Shader.SetGlobalFloat(OnId, 0);
            Release();
            if (material != null) Object.DestroyImmediate(material);
            material = null;
        }

        static void Release()
        {
            foreach (var pass in Passes.Values) pass.target?.Release();
            Passes.Clear();
        }

        static bool Cloudy()
        {
            var sheets = Shader.GetGlobalVector(SheetCoverId);
            return Shader.GetGlobalFloat(OffId) <= 0 && (Shader.GetGlobalVector(CoverId).x > 0 || sheets.x > 0 || sheets.z > 0);
        }

        static void Close(ScriptableRenderContext context, Camera cam) => Shader.SetGlobalFloat(OnId, 0);

        static void Enqueue(ScriptableRenderContext context, Camera cam)
        {
            Shader.SetGlobalFloat(OnId, 0);
            if (cam.cameraType != CameraType.Game) return;
            if (!Cloudy()) { if (Passes.Count > 0) Release(); return; }
            if (cam.clearFlags != CameraClearFlags.Skybox || cam.orthographic) return;
            if (!Passes.TryGetValue(cam, out var pass))
            {
                foreach (var gone in Passes.Keys.Where(c => c == null).ToArray()) { Passes[gone].target?.Release(); Passes.Remove(gone); }
                Passes.Add(cam, pass = new CloudHalf());
            }
            cam.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);
        }

        void Aim(UniversalCameraData camera, float spanX, float spanY)
        {
            Matrix4x4 v = camera.GetViewMatrix(), p = camera.GetProjectionMatrix();
            Vector4 right = v.GetRow(0), up = v.GetRow(1), ahead = -v.GetRow(2);
            ray[1] = right * (2 * spanX / p.m00);
            ray[2] = up * (-2 * spanY / p.m11);
            ray[0] = ahead + right * ((p.m02 - 1) / p.m00) + up * ((p.m12 + 1) / p.m11);
            uv[0] = 0.5f / spanX * (p.m00 * right + (1 - p.m02) * ahead);
            uv[1] = 0.5f / spanY * ((1 + p.m12) * ahead - p.m11 * up);
            uv[2] = ahead;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var camera = frame.Get<UniversalCameraData>();
            var res = frame.Get<UniversalResourceData>();
            if (res.isActiveTargetBackBuffer) return;
            int width = camera.cameraTargetDescriptor.width, height = camera.cameraTargetDescriptor.height;
            int halfWidth = (width + 1) / 2, halfHeight = (height + 1) / 2;
            float spanX = 2f * halfWidth / width, spanY = 2f * halfHeight / height;
            Aim(camera, spanX, spanY);
            depthAt = new Vector4(1f / width, 1f / height, spanX, spanY);
            RenderingUtils.ReAllocateHandleIfNeeded(ref target, new RenderTextureDescriptor(halfWidth, halfHeight, GraphicsFormat.R16G16B16A16_SFloat, 0), FilterMode.Bilinear, TextureWrapMode.Clamp, name: "CloudHalf");
            using var builder = graph.AddRasterRenderPass<Data>("Stabby Clouds", out var data);
            var handle = graph.ImportTexture(target);
            data.Pass = this;
            data.Depth = res.activeDepthTexture;
            builder.UseTexture(data.Depth, AccessFlags.Read);
            builder.SetRenderAttachment(handle, 0, AccessFlags.WriteAll);
            builder.SetGlobalTextureAfterPass(handle, TargetId);
            builder.AllowGlobalStateModification(true);
            builder.AllowPassCulling(false);
            builder.SetRenderFunc(static (Data d, RasterGraphContext ctx) => d.Pass.Draw(d, ctx));
        }

        void Draw(Data d, RasterGraphContext ctx)
        {
            props.SetVectorArray(RayId, ray);
            props.SetTexture(DepthId, d.Depth);
            props.SetVector(DepthAtId, depthAt);
            props.SetFloat(DepthFlipId, ctx.GetTextureUVOrigin(d.Depth) == TextureUVOrigin.TopLeft ? 0 : 1);
            ctx.cmd.DrawProcedural(Matrix4x4.identity, material, 0, MeshTopology.Triangles, 3, 1, props);
            ctx.cmd.SetGlobalVectorArray(UvId, uv);
            ctx.cmd.SetGlobalFloat(OnId, 1);
        }
    }
}
