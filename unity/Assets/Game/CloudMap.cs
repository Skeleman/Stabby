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
        const int Strips = 8;
        const float NearM = 4000f;
        const float MovedM = 400f, DriftedM = 30f, Changed = 0.01f;
        const int Tiles = 32;
        const float ClutterM = 60f;
        static readonly int MapId = Shader.PropertyToID("_StabbyCloudMap"), AtId = Shader.PropertyToID("_StabbyCloudMapAt"), SizeId = Shader.PropertyToID("_StabbyCloudMapSize");
        static readonly int OffId = Shader.PropertyToID("_StabbyCloudsOff"), CoverId = Shader.PropertyToID("_StabbyCloudCover"), SheetCoverId = Shader.PropertyToID("_StabbySheetCover");
        static readonly int DeckOnId = Shader.PropertyToID("_StabbyDeckOn");
        static readonly int ShapeId = Shader.PropertyToID("_StabbyCloudShape"), DriftId = Shader.PropertyToID("_StabbyCloudDrift"), WeatherId = Shader.PropertyToID("_StabbyWeather");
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
        static readonly RenderTexture[] maps = new RenderTexture[2];
        static MaterialPropertyBlock block;
        static Material material;
        static CommandBuffer cmd;
        static View shown, next;
        static int front, strip;
        static bool ready;

        struct View
        {
            public Vector4 At, Shape, Drift, Cover, Weather;

            public static View Now(Vector3 p) => new()
            {
                At = new Vector4(p.x, p.z, NearM, 1),
                Shape = Shader.GetGlobalVector(ShapeId),
                Drift = Shader.GetGlobalVector(DriftId),
                Cover = Shader.GetGlobalVector(CoverId),
                Weather = Shader.GetGlobalVector(WeatherId),
            };

            Vector2 DriftM(in View now) => (now.Drift - Drift) / Mathf.Max(Shape.z, 1e-6f);

            public bool Holds(in View now) =>
                Shape == now.Shape && ((Vector2)(now.At - At)).magnitude < MovedM && DriftM(now).magnitude < DriftedM &&
                Mathf.Abs(now.Cover.x - Cover.x) < Changed && Mathf.Abs(now.Weather.y - Weather.y) < Changed;

            public Vector4 ReadAt(in View now)
            {
                var d = DriftM(now);
                return new Vector4(At.x - d.x, At.y - d.y, At.z, At.w);
            }
        }

        public static void Enable()
        {
            Disable();
            var shader = Shader.Find("Hidden/Stabby/CloudMap");
            if (shader == null) return;
            material = new Material(shader) { hideFlags = HideFlags.DontSave };
            for (int i = 0; i < maps.Length; i++)
            {
                maps[i] = new RenderTexture(Size, Size, 0, RenderTextureFormat.ARGBHalf, 0) { name = "CloudMap", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, useMipMap = false, hideFlags = HideFlags.DontSave };
                maps[i].Create();
            }
            block = new MaterialPropertyBlock();
            ready = false;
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
            for (int i = 0; i < maps.Length; i++)
            {
                if (maps[i] != null) { maps[i].Release(); Object.DestroyImmediate(maps[i]); }
                maps[i] = null;
            }
            ready = false;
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
            var now = View.Now(p);
            if (!ready || !shown.Holds(now))
            {
                DrawRows(maps[front], now, 0, Size);
                shown = now;
                strip = 0;
                ready = true;
            }
            else
            {
                if (strip == 0) next = now;
                DrawRows(maps[1 - front], next, strip * (Size / Strips), Size / Strips);
                if (++strip == Strips)
                {
                    strip = 0;
                    front = 1 - front;
                    shown = next;
                }
            }
            cmd.SetGlobalVector(AtId, shown.ReadAt(now));
            cmd.SetGlobalTexture(MapId, maps[front]);
            context.ExecuteCommandBuffer(cmd);
        }

        static void DrawRows(RenderTexture map, in View v, int row, int rows)
        {
            block.SetVector(AtId, v.At);
            block.SetVector(SizeId, new Vector4(Size, Size, 1f / Size, 1f / Size));
            block.SetVector(ShapeId, v.Shape);
            block.SetVector(DriftId, v.Drift);
            block.SetVector(CoverId, v.Cover);
            block.SetVector(WeatherId, v.Weather);
            cmd.SetRenderTarget(map);
            cmd.EnableScissorRect(new Rect(0, row, Size, rows));
            cmd.DrawProcedural(Matrix4x4.identity, material, 0, MeshTopology.Triangles, 3, 1, block);
            cmd.DisableScissorRect();
        }
    }
}
