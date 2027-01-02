using System.Collections.Generic;
using Stabby.Viewer;
using Stabby.World;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Stabby.Game
{
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class GrassViewSystem : SystemBase
    {
        sealed class MeshBuffers
        {
            public GraphicsBuffer Verts, Indices;
            public int Seen;
        }

        sealed class GrassPass : ScriptableRenderPass
        {
            sealed class Data
            {
                public Material Material;
                public GraphicsBuffer Args;
                public MaterialPropertyBlock[] Lods;
            }

            Material material;
            GraphicsBuffer args;
            MaterialPropertyBlock[] lods;

            public GrassPass() { renderPassEvent = RenderPassEvent.BeforeRenderingOpaques; }

            public void Setup(Material m, GraphicsBuffer a, MaterialPropertyBlock[] l)
            {
                material = m;
                args = a;
                lods = l;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var res = frame.Get<UniversalResourceData>();
                using var builder = graph.AddRasterRenderPass<Data>("Stabby Grass", out var data);
                data.Material = material;
                data.Args = args;
                data.Lods = lods;
                builder.SetRenderAttachment(res.activeColorTexture, 0, AccessFlags.Write);
                builder.SetRenderAttachmentDepth(res.activeDepthTexture, AccessFlags.Write);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (Data d, RasterGraphContext ctx) =>
                {
                    for (int i = 0; i < d.Lods.Length; i++) ctx.cmd.DrawProceduralIndirect(Matrix4x4.identity, d.Material, 0, MeshTopology.Triangles, d.Args, i * 16, d.Lods[i]);
                });
            }
        }

        static readonly int VertsId = Shader.PropertyToID("_Verts"), IndicesId = Shader.PropertyToID("_Indices"), ArgsId = Shader.PropertyToID("_Args"),
            BladesId = Shader.PropertyToID("_Blades"), PlanesId = Shader.PropertyToID("_Planes"), EyeId = Shader.PropertyToID("_Eye"),
            GrassAId = Shader.PropertyToID("_GrassA"), GrassBId = Shader.PropertyToID("_GrassB"), GrassCId = Shader.PropertyToID("_GrassC"), GrassDId = Shader.PropertyToID("_GrassD"), GrassEId = Shader.PropertyToID("_GrassE"), GrassKindId = Shader.PropertyToID("_GrassKind"), LayoutId = Shader.PropertyToID("_Layout"), SpanId = Shader.PropertyToID("_GrassSpan"), NearId = Shader.PropertyToID("_GrassNear");

        static readonly int[] TextureIds = { Shader.PropertyToID("_StabbyBareTable"), Shader.PropertyToID("_StabbyBareAtlas"), Shader.PropertyToID("_StabbyNoiseG"), Shader.PropertyToID("_StabbySlope"), Shader.PropertyToID("_StabbyBiomeTable"), Shader.PropertyToID("_StabbyBiomeAtlas"), Shader.PropertyToID("_StabbyGroundTable"), Shader.PropertyToID("_StabbyGroundAtlas"), Shader.PropertyToID("_StabbyWaterTable"), Shader.PropertyToID("_StabbyWaterAtlas") };
        static readonly int[] VectorIds = { Shader.PropertyToID("_StabbyBareUV"), Shader.PropertyToID("_StabbyCoverHold"), Shader.PropertyToID("_StabbyNoiseTex"), Shader.PropertyToID("_StabbySand"), Shader.PropertyToID("_StabbyFieldUV"), Shader.PropertyToID("_StabbyBiomeUV"), Shader.PropertyToID("_StabbyCoatUV"), Shader.PropertyToID("_StabbySurface"), Shader.PropertyToID("_StabbyDetail"), Shader.PropertyToID("_StabbyStrataWobble"), Shader.PropertyToID("_StabbyWaterUV"), Shader.PropertyToID("_StabbyShoreKinds"), Shader.PropertyToID("_StabbyRoadHalf") };
        static readonly int ContactId = Shader.PropertyToID("_StabbyContact"), ContactUVId = Shader.PropertyToID("_StabbyContactUV");
        static readonly int CoatAId = Shader.PropertyToID("_StabbyCoatA"), CoatBId = Shader.PropertyToID("_StabbyCoatB"), BiomeColorsId = Shader.PropertyToID("_StabbyBiomeColors"), TonesId = Shader.PropertyToID("_StabbyTones"), DetailOffId = Shader.PropertyToID("_StabbyDetailOff"), PaveFadeId = Shader.PropertyToID("_StabbyPaveFade"), GrassFarId = Shader.PropertyToID("_StabbyGrassFar"), GroundLvId = Shader.PropertyToID("_StabbyGroundLv");
        static readonly int[] GroundIds = { Shader.PropertyToID("_StabbyGroundC"), Shader.PropertyToID("_StabbyGroundP"), Shader.PropertyToID("_StabbyGroundR"), Shader.PropertyToID("_StabbyGroundF"), Shader.PropertyToID("_StabbyRoadC"), Shader.PropertyToID("_StabbyRoadD") };

        public static bool Paused, Rescatter;
        static GrassViewSystem live;
        static readonly int[] LodTris = { 7, 3, 1 };

        ComputeShader scatter;
        Material material;
        GrassPass pass;
        GraphicsBuffer blades, counts, args;
        CommandBuffer cmd;
        TerrainViewSystem terrain;
        GrassDef grass;
        float tallest = 1;
        int kernel, stamp, lastNear = -1;
        Vector4 lastEye, lastLook;
        int lastMeshes, offered;
        bool scattered;
        bool hooked;
        readonly Dictionary<Mesh, MeshBuffers> cache = new Dictionary<Mesh, MeshBuffers>();
        readonly List<Mesh> near = new List<Mesh>(), stale = new List<Mesh>();
        readonly Plane[] planes = new Plane[6];
        readonly Vector4[] planeVecs = new Vector4[6], coatA = new Vector4[4], coatB = new Vector4[4], groundLevels = new Vector4[Stabby.Viewer.TerrainLook.GroundMips + 2], biomeColors = new Vector4[Stabby.Viewer.TerrainLook.PaletteMax], tones = new Vector4[Stabby.World.BiomeBorder.CellCodes];
        readonly Vector4[][] ground = { new Vector4[Stabby.World.SurfaceDetail.MaxGround], new Vector4[Stabby.World.SurfaceDetail.MaxGround], new Vector4[Stabby.World.SurfaceDetail.MaxGround], new Vector4[Stabby.World.SurfaceDetail.MaxGround], new Vector4[5], new Vector4[5] };
        readonly Vector4[] kinds = new Vector4[Stabby.World.SurfaceDetail.MaxGround];
        readonly List<Vector4> arrayTmp = new List<Vector4>(4);
        readonly uint[] reset = new uint[16], readback = new uint[16];
        readonly MaterialPropertyBlock[] lodBlocks = new MaterialPropertyBlock[3];
        readonly int[] layout = new int[4];

        protected override void OnCreate()
        {
            if (World.Name != GameSettings.ViewClient) Enabled = false;
        }

        protected override void OnUpdate()
        {
            if (hooked) return;
            var lib = World.GetExistingSystemManaged<ObjectColumnsSystem>()?.Library;
            terrain = World.GetExistingSystemManaged<TerrainViewSystem>();
            if (lib == null || terrain == null) return;
            scatter = Resources.Load<ComputeShader>("GrassScatter");
            var shader = Shader.Find("Stabby/GrassBlade");
            if (scatter == null || shader == null || !SystemInfo.supportsComputeShaders)
            {
                GameStatus.Lines["~grass view"] = "grass: shaders missing or compute unsupported";
                Enabled = false;
                return;
            }
            grass = lib.Foliage.Grass;
            var grounds = ContentFiles.Materials(ContentFiles.MaterialsPath).GroundTable();
            for (int i = 0; i < kinds.Length; i++)
            {
                var g = i < grounds.Count ? grounds[i].Ground : null;
                kinds[i] = g == null ? new Vector4(1, 1, 0, 0) : new Vector4(g.GrassHeight, g.GrassCover, g.Grows && g.Coat != Stabby.World.SurfaceDetail.Grass ? 1 : 0, 0);
                tallest = Mathf.Max(tallest, kinds[i].x);
            }
            kernel = scatter.FindKernel("Scatter");
            blades = new GraphicsBuffer(GraphicsBuffer.Target.Structured, grass.MaxBlades * LodTris.Length, 32) { name = "Grass blades" };
            counts = new GraphicsBuffer(GraphicsBuffer.Target.Raw | GraphicsBuffer.Target.CopySource, reset.Length, 4) { name = "Grass counts" };
            args = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments | GraphicsBuffer.Target.CopyDestination, reset.Length, 4) { name = "Grass args" };
            for (int i = 0; i < LodTris.Length; i++)
            {
                reset[i * 4] = (uint)(LodTris[i] * 3 * grass.Tuft[i]);
                lodBlocks[i] = new MaterialPropertyBlock();
                lodBlocks[i].SetInteger("_GrassBase", i * grass.MaxBlades);
                lodBlocks[i].SetInteger("_GrassTris", LodTris[i]);
            }
            counts.SetData(reset);
            Graphics.CopyBuffer(counts, args);
            material = new Material(shader) { name = "Grass blades" };
            material.SetBuffer(BladesId, blades);
            material.SetInteger("_GrassMax", grass.MaxBlades);
            material.SetVector("_GrassLook", new Vector4(grass.Bend, grass.TipLight, grass.Translucency, grass.SpreadM));
            cmd = new CommandBuffer { name = "Grass scatter" };
            pass = new GrassPass();
            live = this;
            RenderPipelineManager.beginCameraRendering += OnCamera;
            hooked = true;
        }

        void OnCamera(ScriptableRenderContext ctx, Camera cam)
        {
            if (Paused || cam.cameraType != CameraType.Game) return;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data == null || data.scriptableRenderer == null) return;
            for (int i = 0; i < TextureIds.Length; i++) if (Shader.GetGlobalTexture(TextureIds[i]) == null) return;
            Vector3 eye = cam.transform.position;
            var view = DetailView.Refresh(cam);
            float ppm = Mathf.Min(view.PixelsPerMetre, Detail.MaxZoom * Detail.ReferencePixelsPerMetre), q = view.Quality;
            float reachM = grass.ReachAt(grass.ReachPixels / q, ppm), nearM = grass.ReachAt(grass.NearPixels / q, ppm);
            float lod1M = grass.ReachAt(grass.Lod1Pixels / q, ppm), lod2M = grass.ReachAt(grass.Lod2Pixels / q, ppm);
            float clumpFullM = Detail.Reach(grass.ClumpM, 2f * grass.ClumpPixels / q, ppm), clumpZeroM = Detail.Reach(grass.ClumpM, grass.ClumpPixels / q, ppm);
            Shader.SetGlobalVector(GrassFarId, new Vector4(reachM, grass.TipLight / 3f, 0.5f * (grass.HeightMinM + grass.HeightMaxM), 0));
            terrain.NearMeshes(eye, reachM + grass.HeightMaxM * tallest, near);
            if (near.Count != lastNear)
            {
                lastNear = near.Count;
                GameStatus.Lines["~grass view"] = $"grass: {lastNear} near terrain meshes scattered per camera, {grass.MaxBlades} blade slots per LOD";
            }
            stamp++;
            float fpScale = 2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, cam.pixelHeight);
            var rot = cam.transform.rotation;
            var eyeKey = new Vector4(eye.x, eye.y, eye.z, fpScale * cam.aspect);
            var lookKey = new Vector4(rot.x, rot.y, rot.z, rot.w + 4f * Shader.GetGlobalFloat(DetailOffId) + 16f * reachM);
            int meshKey = near.Count;
            foreach (var mesh in near) meshKey = (meshKey * 31 + mesh.GetHashCode()) * 31 + (int)mesh.GetIndexCount(0);
            if (scattered && !Rescatter && eyeKey == lastEye && lookKey == lastLook && meshKey == lastMeshes)
            {
                foreach (var mesh in near) if (cache.TryGetValue(mesh, out var seen)) seen.Seen = stamp;
                Sweep();
                pass.Setup(material, args, lodBlocks);
                data.scriptableRenderer.EnqueuePass(pass);
                return;
            }
            lastEye = eyeKey;
            lastLook = lookKey;
            lastMeshes = meshKey;
            scattered = true;
            cmd.Clear();
            cmd.SetBufferData(counts, reset);
            for (int i = 0; i < TextureIds.Length; i++) cmd.SetComputeTextureParam(scatter, kernel, TextureIds[i], Shader.GetGlobalTexture(TextureIds[i]));
            for (int i = 0; i < VectorIds.Length; i++) cmd.SetComputeVectorParam(scatter, VectorIds[i], Shader.GetGlobalVector(VectorIds[i]));
            var contact = Shader.GetGlobalTexture(ContactId);
            cmd.SetComputeTextureParam(scatter, kernel, ContactId, contact != null ? contact : Texture2D.blackTexture);
            cmd.SetComputeVectorParam(scatter, ContactUVId, contact != null ? Shader.GetGlobalVector(ContactUVId) : Vector4.zero);
            CopyArray(CoatAId, coatA);
            CopyArray(CoatBId, coatB);
            cmd.SetComputeVectorArrayParam(scatter, CoatAId, coatA);
            cmd.SetComputeVectorArrayParam(scatter, CoatBId, coatB);
            CopyArray(BiomeColorsId, biomeColors);
            cmd.SetComputeVectorArrayParam(scatter, BiomeColorsId, biomeColors);
            CopyArray(TonesId, tones);
            cmd.SetComputeVectorArrayParam(scatter, TonesId, tones);
            CopyArray(GroundLvId, groundLevels);
            cmd.SetComputeVectorArrayParam(scatter, GroundLvId, groundLevels);
            for (int g = 0; g < GroundIds.Length; g++)
            {
                CopyArray(GroundIds[g], ground[g]);
                cmd.SetComputeVectorArrayParam(scatter, GroundIds[g], ground[g]);
            }
            cmd.SetComputeFloatParam(scatter, DetailOffId, Shader.GetGlobalFloat(DetailOffId));
            cmd.SetComputeFloatParam(scatter, PaveFadeId, Shader.GetGlobalFloat(PaveFadeId));
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            for (int i = 0; i < 6; i++) planeVecs[i] = new Vector4(planes[i].normal.x, planes[i].normal.y, planes[i].normal.z, planes[i].distance);
            cmd.SetComputeVectorArrayParam(scatter, PlanesId, planeVecs);
            cmd.SetComputeVectorParam(scatter, EyeId, new Vector4(eye.x, eye.y, eye.z, fpScale));
            cmd.SetComputeVectorParam(scatter, GrassAId, new Vector3(grass.PerM2, nearM, reachM));
            cmd.SetComputeVectorParam(scatter, GrassBId, new Vector4(grass.HeightMinM, grass.HeightMaxM, grass.WidthM, grass.CoatMin));
            cmd.SetComputeVectorParam(scatter, GrassCId, new Vector4(tallest, grass.MaxBlades, grass.Bend, lod2M));
            cmd.SetComputeVectorParam(scatter, GrassDId, new Vector4(grass.ThinPow, grass.Widen, grass.WidthMaxM, lod1M));
            cmd.SetComputeVectorParam(scatter, GrassEId, new Vector4(grass.Clump, clumpFullM, clumpZeroM, 1f / grass.ClumpM));
            cmd.SetComputeVectorArrayParam(scatter, GrassKindId, kinds);
            cmd.SetComputeBufferParam(scatter, kernel, ArgsId, counts);
            cmd.SetComputeBufferParam(scatter, kernel, BladesId, blades);
            material.SetVector(NearId, new Vector4(nearM, 0.5f * grass.ThinPow, 0, 0));
            lodBlocks[0].SetVector(SpanId, new Vector4(nearM, lod1M, grass.Tuft[0], grass.Tuft[1]));
            lodBlocks[1].SetVector(SpanId, new Vector4(lod1M, lod2M, grass.Tuft[1], grass.Tuft[2]));
            lodBlocks[2].SetVector(SpanId, new Vector4(lod2M, reachM, grass.Tuft[2], grass.Tuft[2]));
            offered = 0;
            foreach (var mesh in near)
            {
                var box = mesh.bounds;
                box.Expand(3.6f * grass.HeightMaxM * tallest);
                if (!GeometryUtility.TestPlanesAABB(planes, box))
                {
                    if (cache.TryGetValue(mesh, out var kept)) kept.Seen = stamp;
                    continue;
                }
                var mb = Buffers(mesh);
                if (mb == null) continue;
                mb.Seen = stamp;
                cmd.SetComputeBufferParam(scatter, kernel, VertsId, mb.Verts);
                cmd.SetComputeBufferParam(scatter, kernel, IndicesId, mb.Indices);
                layout[0] = mesh.GetVertexBufferStride(0);
                layout[1] = mesh.GetVertexAttributeOffset(VertexAttribute.TexCoord3) + 4 | mesh.GetVertexAttributeOffset(VertexAttribute.TexCoord0) + 4 << 16;
                layout[2] = mesh.GetVertexAttributeOffset(VertexAttribute.TexCoord2) | mesh.GetVertexAttributeOffset(VertexAttribute.TexCoord5) << 16;
                int tris = (int)(mesh.GetIndexCount(0) / 3);
                layout[3] = tris;
                offered += tris;
                cmd.SetComputeIntParams(scatter, LayoutId, layout);
                cmd.DispatchCompute(scatter, kernel, (tris + 63) / 64, 1, 1);
            }
            cmd.CopyBuffer(counts, args);
            ctx.ExecuteCommandBuffer(cmd);
            cmd.Clear();
            Sweep();
            pass.Setup(material, args, lodBlocks);
            data.scriptableRenderer.EnqueuePass(pass);
        }

        public static string Counts()
        {
            if (live == null || live.counts == null) return "grass: no blades";
            live.counts.GetData(live.readback);
            var t = live.grass.Tuft;
            uint a = live.readback[1], b = live.readback[5], c = live.readback[9];
            return $"grass blades {a * t[0] + b * t[1] + c * t[2]} (tufts LOD0 {a}, LOD1 {b}, LOD2 {c}, {live.grass.MaxBlades} slots each), refused {live.readback[12]} {live.readback[13]} {live.readback[14]}, {live.offered} triangles offered";
        }

        void CopyArray(int id, Vector4[] into)
        {
            Shader.GetGlobalVectorArray(id, arrayTmp);
            for (int i = 0; i < into.Length; i++) into[i] = i < arrayTmp.Count ? arrayTmp[i] : Vector4.zero;
        }

        MeshBuffers Buffers(Mesh mesh)
        {
            if (cache.TryGetValue(mesh, out var mb)) return mb;
            if (mesh.indexFormat != IndexFormat.UInt32) return null;
            if (!mesh.isReadable && ((mesh.vertexBufferTarget & GraphicsBuffer.Target.Raw) == 0 || (mesh.indexBufferTarget & GraphicsBuffer.Target.Raw) == 0)) return null;
            if ((mesh.vertexBufferTarget & GraphicsBuffer.Target.Raw) == 0) mesh.vertexBufferTarget |= GraphicsBuffer.Target.Raw;
            if ((mesh.indexBufferTarget & GraphicsBuffer.Target.Raw) == 0) mesh.indexBufferTarget |= GraphicsBuffer.Target.Raw;
            mb = new MeshBuffers { Verts = mesh.GetVertexBuffer(0), Indices = mesh.GetIndexBuffer() };
            cache[mesh] = mb;
            return mb;
        }

        void Sweep()
        {
            stale.Clear();
            foreach (var kv in cache)
                if (kv.Key == null || stamp - kv.Value.Seen > 240) stale.Add(kv.Key);
            foreach (var m in stale)
            {
                var mb = cache[m];
                mb.Verts?.Dispose();
                mb.Indices?.Dispose();
                cache.Remove(m);
            }
        }

        protected override void OnDestroy()
        {
            if (hooked) RenderPipelineManager.beginCameraRendering -= OnCamera;
            if (live == this) live = null;
            foreach (var mb in cache.Values)
            {
                mb.Verts?.Dispose();
                mb.Indices?.Dispose();
            }
            cache.Clear();
            blades?.Dispose();
            counts?.Dispose();
            args?.Dispose();
            cmd?.Release();
            if (material != null) Object.Destroy(material);
        }
    }
}
