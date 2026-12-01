using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stabby.Game
{
    public static class CloudMap
    {
        const int Size = 1024;
        const float NearM = 4000f;
        const int LayersDivisor = 4;
        static readonly int MapId = Shader.PropertyToID("_StabbyCloudMap"), AtId = Shader.PropertyToID("_StabbyCloudMapAt"), SizeId = Shader.PropertyToID("_StabbyCloudMapSize");
        static readonly int OffId = Shader.PropertyToID("_StabbyCloudsOff"), CoverId = Shader.PropertyToID("_StabbyCloudCover"), SheetCoverId = Shader.PropertyToID("_StabbySheetCover");
        static readonly int LayersId = Shader.PropertyToID("_StabbySkyLayers"), LayersVPId = Shader.PropertyToID("_StabbySkyLayersVP"), LayersRayId = Shader.PropertyToID("_StabbySkyLayersRay"),
            LayersSizeId = Shader.PropertyToID("_StabbySkyLayersSize"), CameraPosId = Shader.PropertyToID("_WorldSpaceCameraPos");
        static readonly Dictionary<Camera, RenderTexture> layers = new();
        static RenderTexture map;
        static Material material;
        static CommandBuffer cmd;

        public static void Enable()
        {
            Disable();
            var shader = Shader.Find("Hidden/Stabby/CloudMap");
            if (shader == null) return;
            material = new Material(shader) { hideFlags = HideFlags.DontSave };
            map = new RenderTexture(Size, Size, 0, RenderTextureFormat.ARGBHalf, 0) { name = "CloudMap", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, useMipMap = false, hideFlags = HideFlags.DontSave };
            map.Create();
            cmd = new CommandBuffer { name = "CloudMap" };
            RenderPipelineManager.beginCameraRendering += Draw;
        }

        public static void Disable()
        {
            RenderPipelineManager.beginCameraRendering -= Draw;
            Shader.SetGlobalVector(AtId, Vector4.zero);
            cmd?.Release();
            cmd = null;
            if (map != null) { map.Release(); Object.DestroyImmediate(map); }
            foreach (var rt in layers.Values) if (rt != null) { rt.Release(); Object.DestroyImmediate(rt); }
            layers.Clear();
            map = null;
            if (material != null) Object.DestroyImmediate(material);
            material = null;
        }

        static void Draw(ScriptableRenderContext context, Camera cam)
        {
            if (cam.cameraType == CameraType.Preview || cam.cameraType == CameraType.Reflection) return;
            if (Shader.GetGlobalFloat(OffId) > 0) return;
            bool clouds = Shader.GetGlobalVector(CoverId).x > 0, deck = Shader.GetGlobalVector(SheetCoverId).z > 0;
            if (!clouds && !deck) return;
            var p = cam.transform.position;
            cmd.Clear();
            if (clouds)
            {
                cmd.SetGlobalVector(AtId, new Vector4(p.x, p.z, NearM, 1));
                cmd.SetGlobalVector(SizeId, new Vector4(Size, Size, 1f / Size, 1f / Size));
                cmd.SetRenderTarget(map);
                cmd.DrawProcedural(Matrix4x4.identity, material, 0, MeshTopology.Triangles, 3);
                cmd.SetGlobalTexture(MapId, map);
            }
            if (deck) DrawLayers(cam, p);
            context.ExecuteCommandBuffer(cmd);
        }

        static void DrawLayers(Camera cam, Vector3 p)
        {
            int w = Mathf.Max(1, cam.pixelWidth / LayersDivisor), h = Mathf.Max(1, cam.pixelHeight / LayersDivisor);
            if (!layers.TryGetValue(cam, out var rt) || rt == null || rt.width != w || rt.height != h)
            {
                if (rt != null) { rt.Release(); Object.DestroyImmediate(rt); }
                rt = new RenderTexture(w, h, 0, RenderTextureFormat.RGB111110Float, 0) { name = "SkyLayers", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, useMipMap = false, hideFlags = HideFlags.DontSave };
                rt.Create();
                layers[cam] = rt;
            }
            var view = cam.worldToCameraMatrix;
            view.SetColumn(3, new Vector4(0, 0, 0, 1));
            var vp = cam.projectionMatrix * view;
            cmd.SetViewProjectionMatrices(cam.worldToCameraMatrix, cam.projectionMatrix);
            cmd.SetGlobalVector(CameraPosId, p);
            cmd.SetGlobalMatrix(LayersVPId, vp);
            cmd.SetGlobalMatrix(LayersRayId, vp.inverse);
            cmd.SetGlobalVector(LayersSizeId, new Vector4(w, h, 1f / w, 1f / h));
            cmd.SetRenderTarget(rt);
            cmd.DrawProcedural(Matrix4x4.identity, material, 1, MeshTopology.Triangles, 3);
            cmd.SetGlobalTexture(LayersId, rt);
        }
    }
}
