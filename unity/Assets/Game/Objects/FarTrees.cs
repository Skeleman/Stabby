using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Stabby.World;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Stabby.Game
{
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class FarTreeSystem : SystemBase
    {
        public const int Cap = 262144;
        const float TexelM = 10f;

        sealed class Plan
        {
            public int Res, Count;
            public float SpacingM, WorldM, MaxSizeM, Pixels;
            public byte[] Grid;
            public float[] Cum;
            public Vector4[] Defs, Meshes;
            public int[] DefIndex;
        }

        sealed class FarPass : ScriptableRenderPass
        {
            sealed class Data
            {
                public Material Material;
                public GraphicsBuffer Args;
                public MaterialPropertyBlock Block;
                public int Pass;
            }

            Material material;
            GraphicsBuffer args;
            MaterialPropertyBlock block;
            int index;

            public FarPass() { renderPassEvent = RenderPassEvent.AfterRenderingOpaques; }

            public void Setup(Material m, int p, GraphicsBuffer a, MaterialPropertyBlock b)
            {
                material = m;
                index = p;
                args = a;
                block = b;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var res = frame.Get<UniversalResourceData>();
                using var builder = graph.AddRasterRenderPass<Data>("Stabby Far Trees", out var data);
                data.Material = material;
                data.Args = args;
                data.Block = block;
                data.Pass = index;
                builder.SetRenderAttachment(res.activeColorTexture, 0, AccessFlags.Write);
                builder.SetRenderAttachmentDepth(res.activeDepthTexture, AccessFlags.Write);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (Data d, RasterGraphContext ctx) =>
                {
                    ctx.cmd.DrawProceduralIndirect(Matrix4x4.identity, d.Material, d.Pass, MeshTopology.Triangles, d.Args, 0, d.Block);
                });
            }
        }

        static readonly int[] TextureIds = { Shader.PropertyToID("_StabbyBed"), Shader.PropertyToID("_StabbySlope"), Shader.PropertyToID("_StabbyWaterLevel") };
        static readonly int[] VectorIds = { Shader.PropertyToID("_StabbyFieldUV"), Shader.PropertyToID("_StabbyCoatUV") };
        static readonly int GridId = Shader.PropertyToID("_FarGrid"), DefsId = Shader.PropertyToID("_FarDefs"), MeshesId = Shader.PropertyToID("_FarMeshes"),
            CumId = Shader.PropertyToID("_FarCum"), OutId = Shader.PropertyToID("_FarOut"), ArgsId = Shader.PropertyToID("_FarArgs"), PlanesId = Shader.PropertyToID("_Planes"),
            EyeId = Shader.PropertyToID("_FarEye"), AId = Shader.PropertyToID("_FarA"), BId = Shader.PropertyToID("_FarB"), CellsId = Shader.PropertyToID("_FarCells"),
            TreesId = Shader.PropertyToID("_FarTrees");
        static readonly uint[] Reset = { 6, 0, 0, 0 };

        public static bool Paused;
        static FarTreeSystem live;

        Task<Plan> building;
        Plan plan;
        ComputeShader scatter;
        int kernel, clampKernel, farPass = -1;
        Material material;
        float[] nearReach;
        Vector4[] defs;
        GraphicsBuffer defBuf, meshBuf, cumBuf, trees, counts, args;
        Texture2D grid;
        CommandBuffer cmd;
        FarPass pass;
        MaterialPropertyBlock block;
        readonly Plane[] planes = new Plane[6];
        readonly Vector4[] planeVecs = new Vector4[6];
        readonly Vector3[] corners = new Vector3[4];
        readonly int[] cells = new int[4];
        readonly uint[] readback = new uint[4];
        bool hooked, dirty = true;

        protected override void OnCreate()
        {
            if (World.Name != GameSettings.ViewClient || Environment.GetEnvironmentVariable("STABBY_FAR_TREES") == "0") Enabled = false;
        }

        protected override void OnUpdate()
        {
            if (hooked) return;
            if (building == null)
            {
                var columns = World.GetExistingSystemManaged<ObjectColumnsSystem>();
                var map = World.GetExistingSystemManaged<ClientMapSystem>()?.Map;
                var view = World.GetExistingSystemManaged<ObjectViewSystem>();
                if (columns?.Library == null || columns.Field == null || map == null || view == null) return;
                if (!view.FarTreeSource(out material, out var src)) return;
                scatter = Resources.Load<ComputeShader>("FarTrees");
                farPass = material.FindPass("FarTrees");
                if (scatter == null || farPass < 0 || !SystemInfo.supportsComputeShaders)
                {
                    GameStatus.Lines["~far trees"] = "far trees: compute or pass missing";
                    Enabled = false;
                    return;
                }
                var lib = columns.Library;
                var field = columns.Field;
                nearReach = src.Reach;
                int[] slots = (int[])src.Slots.Clone();
                var centers = (Vector4[])src.Centers.Clone();
                var colors = src.Colors.ToArray();
                var leaves = src.Leaves.ToArray();
                var first = src.FirstMesh;
                building = Task.Run(() => Build(lib, field, map, slots, centers, colors, leaves, first));
                return;
            }
            if (!building.IsCompleted) return;
            if (building.IsFaulted || building.Result == null)
            {
                GameStatus.Lines["~far trees"] = "far trees: no forest data";
                Enabled = false;
                return;
            }
            plan = building.Result;
            Upload();
            live = this;
            RenderPipelineManager.beginCameraRendering += OnCamera;
            hooked = true;
            GameStatus.Lines["~far trees"] = $"far trees: {plan.Count} species, {plan.SpacingM:F1} m grid, {plan.Res}^2 forest map";
        }

        void Upload()
        {
            grid = new Texture2D(plan.Res, plan.Res, TextureFormat.R8, false, true) { name = "Far tree forest", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            grid.SetPixelData(plan.Grid, 0);
            grid.Apply(false, true);
            defs = plan.Defs;
            defBuf = new GraphicsBuffer(GraphicsBuffer.Target.Structured, plan.Count, 64) { name = "Far tree defs" };
            meshBuf = new GraphicsBuffer(GraphicsBuffer.Target.Structured, plan.Meshes.Length / 3, 48) { name = "Far tree meshes" };
            meshBuf.SetData(plan.Meshes);
            cumBuf = new GraphicsBuffer(GraphicsBuffer.Target.Structured, plan.Cum.Length, 4) { name = "Far tree palette" };
            cumBuf.SetData(plan.Cum);
            trees = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Cap, 80) { name = "Far trees" };
            counts = new GraphicsBuffer(GraphicsBuffer.Target.Raw | GraphicsBuffer.Target.CopySource, 4, 4) { name = "Far tree counts" };
            args = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments | GraphicsBuffer.Target.CopyDestination, 4, 4) { name = "Far tree args" };
            counts.SetData(Reset);
            Graphics.CopyBuffer(counts, args);
            kernel = scatter.FindKernel("FarScatter");
            clampKernel = scatter.FindKernel("Clamp");
            block = new MaterialPropertyBlock();
            block.SetBuffer(TreesId, trees);
            cmd = new CommandBuffer { name = "Far tree scatter" };
            pass = new FarPass();
        }

        void OnCamera(ScriptableRenderContext ctx, Camera cam)
        {
            if (Paused || cam.cameraType != CameraType.Game) return;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data == null || data.scriptableRenderer == null) return;
            for (int i = 0; i < TextureIds.Length; i++) if (Shader.GetGlobalTexture(TextureIds[i]) == null) return;
            var view = DetailView.Refresh(cam);
            float ppm = view.PixelsPerMetre, q = Mathf.Max(view.Quality, 0.1f);
            float pixels = plan.Pixels;
            float reach = Mathf.Min(Detail.Reach(plan.MaxSizeM, pixels / q, ppm), cam.farClipPlane);
            Vector3 eye = cam.transform.position;
            float minX = eye.x, maxX = eye.x, minZ = eye.z, maxZ = eye.z;
            cam.CalculateFrustumCorners(new Rect(0, 0, 1, 1), reach, Camera.MonoOrStereoscopicEye.Mono, corners);
            for (int i = 0; i < 4; i++)
            {
                var c = eye + cam.transform.TransformVector(corners[i]);
                minX = Mathf.Min(minX, c.x); maxX = Mathf.Max(maxX, c.x);
                minZ = Mathf.Min(minZ, c.z); maxZ = Mathf.Max(maxZ, c.z);
            }
            float s = plan.SpacingM;
            cells[0] = Mathf.Max(0, Mathf.FloorToInt(Mathf.Max(minX, eye.x - reach) / s));
            cells[1] = Mathf.Max(0, Mathf.FloorToInt(Mathf.Max(minZ, eye.z - reach) / s));
            int x1 = Mathf.Min(Mathf.CeilToInt(plan.WorldM / s), Mathf.CeilToInt(Mathf.Min(maxX, eye.x + reach) / s));
            int z1 = Mathf.Min(Mathf.CeilToInt(plan.WorldM / s), Mathf.CeilToInt(Mathf.Min(maxZ, eye.z + reach) / s));
            cells[2] = x1 - cells[0];
            cells[3] = z1 - cells[1];
            if (cells[2] <= 0 || cells[3] <= 0) return;
            for (int k = 0; k < plan.Count; k++)
            {
                float r = nearReach[plan.DefIndex[k]];
                if (defs[k * 4 + 3].w != r) { defs[k * 4 + 3].w = r; dirty = true; }
            }
            if (dirty) { cmd.SetBufferData(defBuf, defs); dirty = false; }
            cmd.SetBufferData(counts, Reset);
            for (int i = 0; i < TextureIds.Length; i++) cmd.SetComputeTextureParam(scatter, kernel, TextureIds[i], Shader.GetGlobalTexture(TextureIds[i]));
            for (int i = 0; i < VectorIds.Length; i++) cmd.SetComputeVectorParam(scatter, VectorIds[i], Shader.GetGlobalVector(VectorIds[i]));
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            for (int i = 0; i < 6; i++) planeVecs[i] = new Vector4(planes[i].normal.x, planes[i].normal.y, planes[i].normal.z, planes[i].distance);
            cmd.SetComputeVectorArrayParam(scatter, PlanesId, planeVecs);
            cmd.SetComputeTextureParam(scatter, kernel, GridId, grid);
            cmd.SetComputeBufferParam(scatter, kernel, DefsId, defBuf);
            cmd.SetComputeBufferParam(scatter, kernel, MeshesId, meshBuf);
            cmd.SetComputeBufferParam(scatter, kernel, CumId, cumBuf);
            cmd.SetComputeBufferParam(scatter, kernel, OutId, trees);
            cmd.SetComputeBufferParam(scatter, kernel, ArgsId, counts);
            cmd.SetComputeBufferParam(scatter, clampKernel, ArgsId, counts);
            cmd.SetComputeVectorParam(scatter, EyeId, new Vector4(eye.x, eye.y, eye.z, ppm));
            cmd.SetComputeVectorParam(scatter, AId, new Vector4(s, plan.WorldM, reach, q));
            cmd.SetComputeVectorParam(scatter, BId, new Vector4(plan.WorldM / plan.Res, plan.Count, pixels, Cap));
            cmd.SetComputeIntParams(scatter, CellsId, cells);
            cmd.DispatchCompute(scatter, kernel, (cells[2] + 7) / 8, (cells[3] + 7) / 8, 1);
            cmd.DispatchCompute(scatter, clampKernel, 1, 1, 1);
            cmd.CopyBuffer(counts, args);
            ctx.ExecuteCommandBuffer(cmd);
            cmd.Clear();
            pass.Setup(material, farPass, args, block);
            data.scriptableRenderer.EnqueuePass(pass);
        }

        public static bool Ready => live != null;

        public static bool Forest(float x, float z)
        {
            var p = live?.plan;
            if (p == null) return false;
            int tx = (int)(x / p.WorldM * p.Res), tz = (int)(z / p.WorldM * p.Res);
            return tx >= 0 && tz >= 0 && tx < p.Res && tz < p.Res && p.Grid[tz * p.Res + tx] != 0;
        }

        public static string Counts()
        {
            if (live == null || live.counts == null) return "far trees: none";
            live.counts.GetData(live.readback);
            return $"far trees {live.readback[1]} of {Cap}";
        }

        static Plan Build(ObjectLibrary lib, ObjectField field, GeneratedWorld w, int[] slots, Vector4[] centers, float4[] colors, float4[] leaves, int[][] first)
        {
            var chosen = new List<int>();
            for (int d = 0; d < lib.Objects.Count; d++)
            {
                var def = lib.Objects[d];
                var pl = def.Placement;
                if (pl.PerHectare <= 0 || def.Parts.Count != 1 || pl.PatchM > 0 || pl.RainMinMm > 0 || !string.IsNullOrEmpty(pl.Oasis) || !string.IsNullOrEmpty(pl.Bank) || pl.Cave != 0 || !string.IsNullOrEmpty(pl.Liquid)) continue;
                int shape = def.Parts[0].Shape;
                if (shape != ObjectPart.Broadleaf && shape != ObjectPart.Conifer && shape != ObjectPart.DatePalm) continue;
                bool baked = false;
                for (int v = 0; v < def.Variants; v++) baked |= slots[first[d][0] + v] >= 0;
                if (baked) chosen.Add(d);
            }
            var zones = w.Zones;
            int count = chosen.Count;
            if (count == 0 || zones == null) return null;
            var perM2 = new float[zones.Length * count];
            float maxSum = 0;
            for (int z = 0; z < zones.Length; z++)
            {
                float sum = 0;
                for (int k = 0; k < count; k++)
                {
                    var pl = lib.Objects[chosen[k]].Placement;
                    sum += perM2[z * count + k] = pl.PerHectare * pl.ScaleIn(zones[z]) / 10000f;
                }
                maxSum = Math.Max(maxSum, sum);
            }
            if (maxSum <= 0) return null;
            float s = Math.Min(12f, Math.Max(2f, (float)Math.Sqrt(0.9f / maxSum))), area = s * s;
            var palette = new List<float>();
            for (int k = 0; k < count; k++) palette.Add(0f);
            var seen = new Dictionary<string, int>();
            var zoneEntry = new byte[zones.Length];
            for (int z = 0; z < zones.Length; z++)
            {
                var row = new float[count];
                float c = 0;
                for (int k = 0; k < count; k++) row[k] = c = Math.Min(1f, c + perM2[z * count + k] * area);
                if (c <= 0) continue;
                string key = string.Join(",", row);
                if (!seen.TryGetValue(key, out int e))
                {
                    e = seen.Count + 1;
                    if (e > 255) e = 255;
                    else { seen[key] = e; palette.AddRange(row); }
                }
                zoneEntry[z] = (byte)e;
            }
            float worldM = w.Config.Size * w.Config.CellMeters;
            int res = (int)Math.Ceiling(worldM / TexelM);
            float texel = worldM / res;
            var cells = new byte[res * res];
            Parallel.For(0, res, y =>
            {
                for (int x = 0; x < res; x++)
                {
                    float wx = (x + 0.5f) * texel, wz = (y + 0.5f) * texel;
                    int zone = BiomeBorder.Zone(w, wx, wz);
                    byte e = zone >= 0 && zone < zones.Length ? zoneEntry[zone] : (byte)0;
                    if (e != 0 && (field.InTownGround(wx, wz, 0.5f * texel, false, true) || field.OnRoad(wx, wz, 0.25f * texel))) e = 0;
                    cells[y * res + x] = e;
                }
            });
            var defs = new Vector4[count * 4];
            var meshes = new List<Vector4>();
            float maxSize = 0;
            for (int k = 0; k < count; k++)
            {
                var def = lib.Objects[chosen[k]];
                var pl = def.Placement;
                var part = def.Parts[0];
                defs[k * 4] = new Vector4(pl.SlopeMin, pl.SlopeMax, pl.SizeMinM, pl.SizeMaxM);
                defs[k * 4 + 1] = new Vector4(pl.Sink, def.FootprintRadius(), lib.KindOf(def).Rule().Geometry.Far, def.Variants);
                defs[k * 4 + 2] = new Vector4(part.ScaleX, part.ScaleY, part.ScaleZ, meshes.Count / 3);
                defs[k * 4 + 3] = new Vector4(part.OffsetX, part.OffsetY, part.OffsetZ, 0);
                maxSize = Math.Max(maxSize, pl.SizeMaxM * Math.Max(part.ScaleX, Math.Max(part.ScaleY, part.ScaleZ)));
                for (int v = 0; v < def.Variants; v++)
                {
                    int mesh = first[chosen[k]][0] + v;
                    var l = leaves[mesh];
                    meshes.Add(centers[mesh]);
                    meshes.Add(colors[mesh]);
                    meshes.Add(new Vector4(l.x, l.y, l.z, slots[mesh]));
                }
            }
            return new Plan { Res = res, Count = count, SpacingM = s, WorldM = worldM, MaxSizeM = maxSize, Pixels = lib.Terrain.FarTreePixels, Grid = cells, Cum = palette.ToArray(), Defs = defs, Meshes = meshes.ToArray(), DefIndex = chosen.ToArray() };
        }

        protected override void OnDestroy()
        {
            if (hooked) RenderPipelineManager.beginCameraRendering -= OnCamera;
            if (live == this) live = null;
            if (building != null) Owned.Release(building, _ => { });
            defBuf?.Dispose();
            meshBuf?.Dispose();
            cumBuf?.Dispose();
            trees?.Dispose();
            counts?.Dispose();
            args?.Dispose();
            cmd?.Release();
            if (grid != null) UnityEngine.Object.Destroy(grid);
        }
    }
}
