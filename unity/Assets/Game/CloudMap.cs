using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stabby.Game
{
    public static class CloudMap
    {
        const int Size = 1024;
        const float NearM = 4000f;
        const int Tiles = 32;
        const float ClutterM = 60f;
        static readonly int MapId = Shader.PropertyToID("_StabbyCloudMap"), AtId = Shader.PropertyToID("_StabbyCloudMapAt"), SizeId = Shader.PropertyToID("_StabbyCloudMapSize");
        static readonly int OffId = Shader.PropertyToID("_StabbyCloudsOff"), CoverId = Shader.PropertyToID("_StabbyCloudCover"), SheetCoverId = Shader.PropertyToID("_StabbySheetCover");
        static readonly int DeckOnId = Shader.PropertyToID("_StabbyDeckOn");
        public static bool DeckFogOff;
        static readonly int SheetShapeId = Shader.PropertyToID("_StabbySheetShape"), SheetDriftId = Shader.PropertyToID("_StabbySheetDrift");
        static readonly List<Vector4> sheetRead = new();
        static readonly Plane[] planes = new Plane[6];
        static readonly float[] tileTop = new float[Tiles * Tiles];
        static BlobAssetReference<GroundData> groundBlob;
        static float tileM;
        static NativeArray<float> tops;
        static JobHandle topsHandle;
        static bool topsPending;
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
            StopTops();
            RenderPipelineManager.beginCameraRendering -= Draw;
            Shader.SetGlobalVector(AtId, Vector4.zero);
            Shader.SetGlobalFloat(DeckOnId, 0);
            cmd?.Release();
            cmd = null;
            if (map != null) { map.Release(); Object.DestroyImmediate(map); }
            map = null;
            if (material != null) Object.DestroyImmediate(material);
            material = null;
        }

        [BurstCompile]
        struct TileTopJob : IJobParallelFor
        {
            public Ground G;
            public float TileM;
            [WriteOnly] public NativeArray<float> Tops;

            public void Execute(int t)
            {
                int i = t % Tiles, k = t / Tiles;
                G.Range(i * TileM, k * TileM, (i + 1) * TileM, (k + 1) * TileM, out _, out float hi);
                Tops[t] = hi + ClutterM;
            }
        }

        public static void SetGround(Ground g)
        {
            if (topsPending && JobPoll.Done(topsHandle))
            {
                topsPending = false;
                tops.CopyTo(tileTop);
                tops.Dispose();
                tileM = g.Top / Tiles;
            }
            if (groundBlob == g.Blob || !g.Blob.IsCreated) return;
            StopTops();
            groundBlob = g.Blob;
            tileM = 0;
            tops = new NativeArray<float>(Tiles * Tiles, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            topsHandle = new TileTopJob { G = g, TileM = g.Top / Tiles, Tops = tops }.Schedule(Tiles * Tiles, 1);
            topsPending = true;
            JobHandle.ScheduleBatchedJobs();
        }

        static void StopTops()
        {
            if (!topsPending) return;
            JobPoll.Teardown(topsHandle);
            tops.Dispose();
            topsPending = false;
            groundBlob = default;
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
            Shader.SetGlobalFloat(DeckOnId, 0);
            if (cam.cameraType == CameraType.Preview || cam.cameraType == CameraType.Reflection) return;
            if (Shader.GetGlobalFloat(OffId) > 0) return;
            var p = cam.transform.position;
            if (!DeckFogOff && DeckShows(cam, p)) Shader.SetGlobalFloat(DeckOnId, 1);
            if (Shader.GetGlobalVector(CoverId).x <= 0) return;
            cmd.Clear();
            cmd.SetGlobalVector(AtId, new Vector4(p.x, p.z, NearM, 1));
            cmd.SetGlobalVector(SizeId, new Vector4(Size, Size, 1f / Size, 1f / Size));
            cmd.SetRenderTarget(map);
            cmd.DrawProcedural(Matrix4x4.identity, material, 0, MeshTopology.Triangles, 3);
            cmd.SetGlobalTexture(MapId, map);
            context.ExecuteCommandBuffer(cmd);
        }
    }
}
