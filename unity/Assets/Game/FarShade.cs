using Stabby.Viewer;
using Stabby.World;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Stabby.Game
{
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class FarShadeSystem : SystemBase
    {
        public const int Across = 1024, Lead = 256;
        public const float BiasM = 3f, SoftM = 6f, MinTan = 0.01f, MinGapS = 1f;
        static readonly int MapId = Shader.PropertyToID("_StabbyFarShade"), PlaceId = Shader.PropertyToID("_StabbyFarShadeA"), AxesId = Shader.PropertyToID("_StabbyFarShadeU"), LookId = Shader.PropertyToID("_StabbyFarShadeB");

        Texture2D texture;
        NativeArray<float> tops;
        NativeArray<byte> forest;
        Light light;
        JobHandle job;
        bool running;
        int builds, forestBuild = -1, builtForest = -2;
        float broadM, needleM, builtRange, builtAt = float.NegativeInfinity;
        float2 builtCentre;
        Vector3 builtSun;
        Vector4 place, axes, look;
        readonly Stopwatch clock = new Stopwatch();

        protected override void OnCreate()
        {
            RequireForUpdate<Ground>();
            if (World.Name != GameSettings.ViewClient || !ShadowViewSystem.FarShade) Enabled = false;
        }

        protected override void OnDestroy()
        {
            job.Complete();
            Shader.SetGlobalVector(LookId, Vector4.zero);
            if (tops.IsCreated) tops.Dispose();
            if (forest.IsCreated) forest.Dispose();
            if (texture != null) Object.Destroy(texture);
        }

        void Forest()
        {
            if (forestBuild == TerrainLook.ForestBuilds || TerrainLook.Forest == null) return;
            var lib = World.GetExistingSystemManaged<ObjectColumnsSystem>()?.Library;
            if (lib == null) return;
            float bw = 0, bh = 0, nw = 0, nh = 0;
            foreach (var d in lib.Objects)
                foreach (var p in d.Parts)
                {
                    if (p.Shape != ObjectPart.Broadleaf && p.Shape != ObjectPart.Conifer) continue;
                    float w = d.Placement.PerHectare, h = 0.5f * (d.Placement.SizeMinM + d.Placement.SizeMaxM);
                    if (p.Shape == ObjectPart.Broadleaf) { bw += w; bh += w * h; } else { nw += w; nh += w * h; }
                    break;
                }
            broadM = bw > 0 ? bh / bw : 0;
            needleM = nw > 0 ? nh / nw : 0;
            if (forest.IsCreated) forest.Dispose();
            forest = new NativeArray<byte>(TerrainLook.Forest, Allocator.Persistent);
            forestBuild = TerrainLook.ForestBuilds;
        }

        protected override void OnUpdate()
        {
            if (running)
            {
                if (!job.IsCompleted) return;
                job.Complete();
                running = false;
                if (texture == null)
                {
                    texture = new Texture2D(Across, Across, TextureFormat.RFloat, false, true) { name = "FarShade", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                    Shader.SetGlobalTexture(MapId, texture);
                }
                texture.SetPixelData(tops, 0);
                texture.Apply(false, false);
                Shader.SetGlobalVector(PlaceId, place);
                Shader.SetGlobalVector(AxesId, axes);
                Shader.SetGlobalVector(LookId, look);
                GameStatus.Lines[World.Name + "~farshade"] = $"{World.Name}: far shade build {++builds}: {Across}x{Across} over {2 * builtRange:F0} m, canopy {broadM:F0}/{needleM:F0} m, in {clock.Elapsed.TotalMilliseconds:F1} ms";
                return;
            }
            float range = ShadowViewSystem.FarRange;
            var cam = Camera.main;
            if (light == null) light = RenderSettings.sun != null ? RenderSettings.sun : System.Array.Find(Object.FindObjectsByType<Light>(), l => l.type == LightType.Directional);
            if (range <= 0 || cam == null || light == null) return;
            Vector3 sun = light.transform.forward;
            float flat = math.length(new float2(sun.x, sun.z));
            if (sun.y >= 0 || flat < 1e-4f)
            {
                look.w = 0;
                Shader.SetGlobalVector(LookId, look);
                return;
            }
            Forest();
            float3 p = cam.transform.position;
            bool moved = math.any(math.abs(p.xz - builtCentre) > range / 16) || math.abs(range - builtRange) > builtRange * 0.05f;
            bool turned = Vector3.Angle(sun, builtSun) >= DayNightSystem.SunQuantDeg * 0.5f;
            if (texture != null && !moved && !turned && forestBuild == builtForest) return;
            if (texture != null && UnityEngine.Time.realtimeSinceStartup - builtAt < MinGapS) return;
            if (!tops.IsCreated) tops = new NativeArray<float>(Across * Across, Allocator.Persistent);
            if (!forest.IsCreated) forest = new NativeArray<byte>(4, Allocator.Persistent);
            float2 u = new float2(sun.x, sun.z) / flat, v = new float2(-u.y, u.x);
            float tan = math.max(-sun.y / flat, MinTan), cell = 2 * range / Across;
            builtCentre = p.xz;
            builtRange = range;
            builtSun = sun;
            builtAt = UnityEngine.Time.realtimeSinceStartup;
            place = new Vector4(p.x, p.z, 1f / (Across * cell), 0);
            axes = new Vector4(u.x, u.y, v.x, v.y);
            look = new Vector4(1f / (SoftM + cell * tan), BiasM + 0.5f * cell * tan, 0, 1);
            job = new FarShadeJob
            {
                Ground = SystemAPI.GetSingleton<Ground>(),
                Forest = forest,
                ForestN = forest.Length > 4 ? TerrainLook.ForestN : 0,
                ForestInv = TerrainLook.ForestCellM > 0 ? 1f / TerrainLook.ForestCellM : 0,
                BroadM = broadM,
                NeedleM = needleM,
                Centre = p.xz,
                U = u,
                V = v,
                Cell = cell,
                Drop = cell * tan,
                Tops = tops,
            }.Schedule(Across, 8);
            builtForest = forestBuild;
            clock.Restart();
            running = true;
        }
    }

    [BurstCompile]
    struct FarShadeJob : IJobParallelFor
    {
        public Ground Ground;
        [ReadOnly] public NativeArray<byte> Forest;
        public int ForestN;
        public float ForestInv, BroadM, NeedleM, Cell, Drop;
        public float2 Centre, U, V;
        [NativeDisableParallelForRestriction] public NativeArray<float> Tops;

        float Occluder(float2 p)
        {
            ref var g = ref Ground.Blob.Value;
            int n = g.N;
            float2 q = math.clamp(p / g.CellMeters, 0, n - 1.001f);
            int2 c = (int2)q;
            float2 f = q - c;
            int i = c.y * n + c.x;
            float h = math.lerp(math.lerp(g.Height[i], g.Height[i + 1], f.x), math.lerp(g.Height[i + n], g.Height[i + n + 1], f.x), f.y);
            h = math.max(0, h);
            if (ForestN <= 0) return h;
            int2 t = math.clamp((int2)math.round(p * ForestInv), 0, ForestN - 1);
            int k = (t.y * ForestN + t.x) * 4;
            float b = Forest[k], e = Forest[k + 1], cover = (b + e) / 255f;
            return cover <= 0 ? h : h + (b * BroadM + e * NeedleM) / (b + e) * math.saturate(cover * 2);
        }

        public void Execute(int row)
        {
            const int n = FarShadeSystem.Across;
            float2 start = Centre + (row + 0.5f - 0.5f * n) * Cell * V;
            float top = -1e4f;
            for (int a = -FarShadeSystem.Lead; a < n; a++)
            {
                if (a >= 0) Tops[row * n + a] = top;
                top = math.max(top, Occluder(start + (a + 0.5f - 0.5f * n) * Cell * U)) - Drop;
            }
        }
    }
}
