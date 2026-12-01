using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stabby.Game
{
    public static class CloudMap
    {
        const int Size = 1024;
        const float NearM = 4000f;
        const int LayersDivisor = 4, Tiles = 32;
        const float ClutterM = 60f;
        static readonly int MapId = Shader.PropertyToID("_StabbyCloudMap"), AtId = Shader.PropertyToID("_StabbyCloudMapAt"), SizeId = Shader.PropertyToID("_StabbyCloudMapSize");
        static readonly int OffId = Shader.PropertyToID("_StabbyCloudsOff"), CoverId = Shader.PropertyToID("_StabbyCloudCover"), SheetCoverId = Shader.PropertyToID("_StabbySheetCover");
        static readonly int LayersId = Shader.PropertyToID("_StabbySkyLayers"), LayersVPId = Shader.PropertyToID("_StabbySkyLayersVP"), LayersRayId = Shader.PropertyToID("_StabbySkyLayersRay"),
            LayersSizeId = Shader.PropertyToID("_StabbySkyLayersSize"), LayersOnId = Shader.PropertyToID("_StabbySkyLayersOn"), CameraPosId = Shader.PropertyToID("_WorldSpaceCameraPos");
        static readonly int SheetShapeId = Shader.PropertyToID("_StabbySheetShape"), SheetDriftId = Shader.PropertyToID("_StabbySheetDrift");
        static readonly Dictionary<Camera, RenderTexture> layers = new();
        static readonly List<Camera> gone = new();
        static readonly List<Vector4> sheetRead = new();
        static readonly Plane[] planes = new Plane[6];
        static readonly float[] tileTop = new float[Tiles * Tiles];
        static BlobAssetReference<GroundData> groundBlob;
        static float tileM;
        static RenderTexture map;
        static Material material;
        static CommandBuffer cmd;
        static int prunedFrame = -1;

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
            Shader.SetGlobalFloat(LayersOnId, 0);
            cmd?.Release();
            cmd = null;
            if (map != null) { map.Release(); Object.DestroyImmediate(map); }
            foreach (var rt in layers.Values) if (rt != null) { rt.Release(); Object.DestroyImmediate(rt); }
            layers.Clear();
            map = null;
            if (material != null) Object.DestroyImmediate(material);
            material = null;
        }

        public static void SetGround(Ground g)
        {
            if (groundBlob == g.Blob || !g.Blob.IsCreated) return;
            groundBlob = g.Blob;
            tileM = g.Top / Tiles;
            for (int k = 0; k < Tiles; k++)
                for (int i = 0; i < Tiles; i++)
                {
                    g.Range(i * tileM, k * tileM, (i + 1) * tileM, (k + 1) * tileM, out _, out float hi);
                    tileTop[k * Tiles + i] = hi + ClutterM;
                }
        }

        static void Prune()
        {
            foreach (var kv in layers) if (kv.Key == null) gone.Add(kv.Key);
            for (int i = 0; i < gone.Count; i++)
            {
                var rt = layers[gone[i]];
                layers.Remove(gone[i]);
                if (rt != null) { rt.Release(); Object.DestroyImmediate(rt); }
            }
            gone.Clear();
        }

        static bool DeckShows(Camera cam, Vector3 p)
        {
            if (Shader.GetGlobalVector(SheetCoverId).z <= 0) return false;
            Shader.GetGlobalVectorArray(SheetShapeId, sheetRead);
            float deckY = sheetRead.Count > 1 ? sheetRead[1].x : 0;
            Shader.GetGlobalVectorArray(SheetDriftId, sheetRead);
            float band = sheetRead.Count > 1 ? sheetRead[1].z : 0;
            if (deckY <= 0 || band <= 0) return false;
            if (p.y > deckY - 1.5f * band || tileM <= 0) return true;
            float floor = deckY - 2.5f * band;
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            for (int t = 0; t < tileTop.Length; t++)
            {
                if (tileTop[t] <= floor) continue;
                var b = new Bounds();
                b.SetMinMax(new Vector3(t % Tiles * tileM, floor, t / Tiles * tileM), new Vector3((t % Tiles + 1) * tileM, tileTop[t], (t / Tiles + 1) * tileM));
                if (GeometryUtility.TestPlanesAABB(planes, b)) return true;
            }
            return false;
        }

        static void Draw(ScriptableRenderContext context, Camera cam)
        {
            Shader.SetGlobalFloat(LayersOnId, 0);
            if (Time.frameCount != prunedFrame) { prunedFrame = Time.frameCount; Prune(); }
            if (cam.cameraType == CameraType.Preview || cam.cameraType == CameraType.Reflection) return;
            if (Shader.GetGlobalFloat(OffId) > 0) return;
            var p = cam.transform.position;
            bool clouds = Shader.GetGlobalVector(CoverId).x > 0, deck = DeckShows(cam, p);
            if (!clouds && !deck) return;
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
                if (rt == null) Prune();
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
            cmd.SetGlobalFloat(LayersOnId, 1);
        }
    }
}
