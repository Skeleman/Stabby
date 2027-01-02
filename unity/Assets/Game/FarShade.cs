using Stabby.Viewer;
using Stabby.World;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Stabby.Game
{
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public unsafe partial class FarShadeSystem : SystemBase
    {
        public const int Across = 1024, Lead = 256;
        public const float BiasM = 3f, SoftM = 6f, MinTan = 0.01f, MinGapS = 1f, TurnDeg = 0.125f;

        sealed class Layer
        {
            public readonly int MapId, PlaceId, AxesId, LookId;
            public readonly string Name;
            public Texture2D Texture;
            public NativeArray<float> Tops;
            public int Builds, BuiltForest = -2;
            public float BuiltRange, BuiltAt = float.NegativeInfinity;
            public float2 BuiltCentre;
            public Vector3 BuiltSun;
            public Vector4 Place, Axes, Look;

            public Layer(string name, string suffix)
            {
                Name = name;
                MapId = Shader.PropertyToID("_StabbyFarShade" + suffix);
                PlaceId = Shader.PropertyToID("_StabbyFarShadeA" + suffix);
                AxesId = Shader.PropertyToID("_StabbyFarShadeU" + suffix);
                LookId = Shader.PropertyToID("_StabbyFarShadeB" + suffix);
            }

            public void Off()
            {
                Look.w = 0;
                Shader.SetGlobalVector(LookId, Look);
            }

            public void Dispose()
            {
                Shader.SetGlobalVector(LookId, Vector4.zero);
                if (Tops.IsCreated) Tops.Dispose();
                if (Texture != null) Object.Destroy(Texture);
            }
        }

        readonly Layer[] layers = { new Layer("FarShade", ""), new Layer("FarReach", "2") };
        int* forest;
        float* forestTable;
        int4 forestTiles;
        int forestN;
        ulong forestPin, tablePin;
        Light light;
        JobHandle job;
        Layer running;
        int forestBuild = -1;
        float broadM, needleM;
        readonly Stopwatch clock = new Stopwatch();

        protected override void OnCreate()
        {
            RequireForUpdate<Ground>();
            if (World.Name != GameSettings.ViewClient || !ShadowViewSystem.FarShade) Enabled = false;
        }

        protected override void OnDestroy()
        {
            job.Complete();
            foreach (var l in layers) l.Dispose();
            Release();
        }

        void Release()
        {
            if (forest == null) return;
            UnsafeUtility.ReleaseGCObject(forestPin);
            UnsafeUtility.ReleaseGCObject(tablePin);
        }

        ObjectLibrary Library => World.GetExistingSystemManaged<ObjectColumnsSystem>()?.Library;

        bool ForestDue => TerrainLook.Canopy != null && forestBuild != TerrainLook.ForestBuilds && Library != null;

        static float Flat(Vector3 sun) => math.length(new float2(sun.x, sun.z));

        static bool Casts(Vector3 sun) => sun.y < 0 && Flat(sun) >= 1e-4f;

        static float RangeOf(int layer) => layer == 0 ? ShadowViewSystem.FarRange : ShadowViewSystem.ReachRange;

        bool Due(Layer l, float range, Vector3 sun, float3 p) => l.Texture == null || l.Look.w <= 0 || l.BuiltForest != forestBuild
            || math.any(math.abs(p.xz - l.BuiltCentre) > range / 16) || math.abs(range - l.BuiltRange) > l.BuiltRange * 0.05f
            || Vector3.Angle(sun, l.BuiltSun) >= TurnDeg;

        public bool Settled(Camera cam)
        {
            if (!Enabled || light == null) return true;
            if (running != null) return false;
            Vector3 sun = light.transform.forward;
            bool casts = Casts(sun);
            if (casts && ForestDue) return false;
            for (int i = 0; i < layers.Length; i++)
            {
                float range = casts ? RangeOf(i) : 0;
                if (range > 0 ? Due(layers[i], range, sun, cam.transform.position) : layers[i].Look.w > 0) return false;
            }
            return true;
        }

        void Forest()
        {
            if (!ForestDue) return;
            Library.CanopyHeights(out broadM, out needleM);
            Release();
            var canopy = TerrainLook.Canopy;
            forest = (int*)UnsafeUtility.PinGCArrayAndGetDataAddress(canopy.Atlas, out forestPin);
            forestTable = (float*)UnsafeUtility.PinGCArrayAndGetDataAddress(canopy.Tiles.Table, out tablePin);
            forestTiles = new int4(canopy.Tiles.Tile, canopy.Tiles.Across, canopy.Tiles.Per, canopy.Tiles.Side);
            forestN = canopy.Tiles.N;
            forestBuild = TerrainLook.ForestBuilds;
        }

        protected override void OnUpdate()
        {
            if (running != null)
            {
                if (!job.IsCompleted) return;
                job.Complete();
                var l = running;
                running = null;
                if (l.Texture == null)
                {
                    l.Texture = new Texture2D(Across, Across, TextureFormat.RFloat, false, true) { name = l.Name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                    Shader.SetGlobalTexture(l.MapId, l.Texture);
                }
                l.Texture.SetPixelData(l.Tops, 0);
                l.Texture.Apply(false, false);
                Shader.SetGlobalVector(l.PlaceId, l.Place);
                Shader.SetGlobalVector(l.AxesId, l.Axes);
                Shader.SetGlobalVector(l.LookId, l.Look);
                GameStatus.Lines[World.Name + "~" + l.Name.ToLowerInvariant()] = $"{World.Name}: {l.Name} build {++l.Builds}: {Across}x{Across} over {2 * l.BuiltRange:F0} m, canopy {broadM:F0}/{needleM:F0} m, in {clock.Elapsed.TotalMilliseconds:F1} ms";
                return;
            }
            var cam = Camera.main;
            if (light == null) light = RenderSettings.sun != null ? RenderSettings.sun : System.Array.Find(Object.FindObjectsByType<Light>(), l => l.type == LightType.Directional);
            if (cam == null || light == null) return;
            Vector3 sun = light.transform.forward;
            if (!Casts(sun))
            {
                foreach (var l in layers) l.Off();
                return;
            }
            Forest();
            float3 p = cam.transform.position;
            float now = UnityEngine.Time.realtimeSinceStartup;
            for (int i = 0; i < layers.Length; i++)
            {
                var l = layers[i];
                float range = RangeOf(i);
                if (range <= 0)
                {
                    if (l.Look.w > 0) l.Off();
                    continue;
                }
                if (!Due(l, range, sun, p) || (l.Texture != null && now - l.BuiltAt < MinGapS)) continue;
                Build(l, range, sun, p);
                return;
            }
        }

        void Build(Layer l, float range, Vector3 sun, float3 p)
        {
            float flat = Flat(sun);
            if (!l.Tops.IsCreated) l.Tops = new NativeArray<float>(Across * Across, Allocator.Persistent);
            float2 u = new float2(sun.x, sun.z) / flat, v = new float2(-u.y, u.x);
            float tan = math.max(-sun.y / flat, MinTan), cell = 2 * range / Across;
            l.BuiltCentre = p.xz;
            l.BuiltRange = range;
            l.BuiltSun = sun;
            l.BuiltAt = UnityEngine.Time.realtimeSinceStartup;
            l.Place = new Vector4(p.x, p.z, 1f / (Across * cell), 0);
            l.Axes = new Vector4(u.x, u.y, v.x, v.y);
            l.Look = new Vector4(1f / (SoftM + cell * tan), BiasM + 0.5f * cell * tan, 0, 1);
            job = new FarShadeJob
            {
                Ground = SystemAPI.GetSingleton<Ground>(),
                Forest = forest,
                ForestTable = forestTable,
                ForestTiles = forestTiles,
                ForestN = forestN,
                ForestInv = TerrainLook.ForestCellM > 0 ? 1f / TerrainLook.ForestCellM : 0,
                BroadM = broadM,
                NeedleM = needleM,
                Centre = p.xz,
                U = u,
                V = v,
                Cell = cell,
                Drop = cell * tan,
                Tops = l.Tops,
            }.Schedule(Across, 8);
            l.BuiltForest = forestBuild;
            clock.Restart();
            running = l;
        }
    }

    [BurstCompile]
    unsafe struct FarShadeJob : IJobParallelFor
    {
        public Ground Ground;
        [NativeDisableUnsafePtrRestriction] public int* Forest;
        [NativeDisableUnsafePtrRestriction] public float* ForestTable;
        public int4 ForestTiles;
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
            float2 t = p * ForestInv;
            float k = ForestTable[TerrainLook.CoverTile(ref t.x, ref t.y, ForestN, ForestTiles.x, ForestTiles.y)];
            int4 cover = (int)-k;
            float4 part = 0.25f;
            if (k >= 0.5f)
            {
                int at = TerrainLook.CoverTexel(k, t.x, t.y, ForestTiles.x, ForestTiles.z, ForestTiles.w, out float tx, out float ty), up = at + ForestTiles.w;
                cover = new int4(Forest[at], Forest[at + 1], Forest[up], Forest[up + 1]);
                part = new float4(1 - tx, tx, 1 - tx, tx) * new float4(1 - ty, 1 - ty, ty, ty);
            }
            float b = math.dot(cover & 255, part), e = math.dot(cover >> 8 & 255, part);
            return h + (b * BroadM + e * NeedleM) / math.max(b + e, 127.5f);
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
