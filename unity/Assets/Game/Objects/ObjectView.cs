using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Stabby.World;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stabby.Game
{
    [MaterialProperty("_BaseColor")]
    public struct ObjectColor : IComponentData { public float4 Value; }

    [MaterialProperty("_Fade")]
    public struct ObjectFade : IComponentData
    {
        public float4 Value;

        public static float Pack(float shadow, float road) => shadow + 2f * road;

        public static float Road(float packed) => math.floor(0.5f * packed);

        public static float Contact(float size, in float4x4 ltw, in AABB b, float ground)
        {
            if (size <= 0) return size;
            float top = math.transform(ltw, b.Center).y + math.dot(math.abs(new float3(ltw.c0.y, ltw.c1.y, ltw.c2.y)), b.Extents);
            return math.clamp(top - ground, math.min(ShownLeastM, size), size);
        }

        const float ShownLeastM = 0.1f;
    }

    [MaterialProperty("_Leaf")]
    public struct ObjectLeaf : IComponentData { public float4 Value; }

    [MaterialProperty("_Imp")]
    public struct ObjectImp : IComponentData { public float Value; }

    [MaterialProperty("_Thin")]
    public struct ObjectThin : IComponentData { public float Value; }

    public struct ObjectLod : IComponentData
    {
        public int Mesh, Def;
        public float Radius;
    }

    public struct ObjectLodState : IComponentData { public Detail.Decision Decision; }

    public struct ObjectLodChunk : IComponentData
    {
        public float3 Camera;
        public float Slack;
    }

    public struct ObjectDefLod
    {
        public int Lods;
        public Detail.Rule Rule;
        public float Impostor;
        public float2 Thin;
    }

    public struct ObjectLodTables : IComponentData
    {
        public NativeArray<ObjectDefLod> Defs;
        public NativeArray<BatchMeshID> Ids;
        public NativeArray<int> Slots;
        public NativeArray<bool> Shadows;
    }

    public struct ObjectSpawn
    {
        public ulong Id;
        public float3 P;
        public quaternion Q;
        public float Size, Contact, Ground, Field;
        public ushort Def, Variant;
        public byte Site, Road;
    }

    public struct ObjectDefPart
    {
        public float3 Offset, Scale;
        public float Longest;
        public int Mesh, Ground;
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class ObjectViewSystem : SystemBase
    {
        public const int Lods = MeshBake.Lods, Stride = Lods + 2, SpawnBudget = 8000, ImpGrid = 6, ImpAtlas = 4096;
        internal const int GroundContact = 0, GroundDungeon = 1, GroundField = 2, SiteLevel = 64, JoinedCode = 128;
        public const float DespawnReach = 1f / (1f - Detail.Hysteresis), UnloadReach = 1.5f;

        public static float SiteAlpha(float a, int code) => code > 0 && a < 0.5f ? a - 4 * code : a;

        public static float3 Toned(float4 c, int variant, float size, float x) => c.w <= -4 * JoinedCode + 0.5f ? c.xyz : c.xyz * (0.86f + 0.28f * math.frac(variant * 0.618034f + size * 3.7f + x * 0.013f));

        struct MeshSpan
        {
            public int Vertex, VertexCount, Index, IndexCount, Uvs;
            public bool Wide;
        }

        sealed class MeshSet
        {
            public NativeList<float> Vertices;
            public NativeList<ushort> Narrow;
            public NativeList<int> Wide;
            public MeshSpan[] Spans;
            public AABB[] Bounds;
            public Vector4[] Centers;
            public float[] Pixels;
            public int[] Slots;
            public int SlotCount;
            public PackedPart[] Parts;
            public MeshPack Pack;
            public readonly ConcurrentQueue<MeshPack> Packs = new ConcurrentQueue<MeshPack>();

            public void Fresh(int floats, int narrow, int wide)
            {
                Vertices = new NativeList<float>(floats, Allocator.Persistent);
                Narrow = new NativeList<ushort>(narrow, Allocator.Persistent);
                Wide = new NativeList<int>(wide, Allocator.Persistent);
            }

            public void DisposeLists()
            {
                if (Vertices.IsCreated) Vertices.Dispose();
                if (Narrow.IsCreated) Narrow.Dispose();
                if (Wide.IsCreated) Wide.Dispose();
                Vertices = default; Narrow = default; Wide = default;
            }

            public void Dispose()
            {
                Pack?.Dispose();
                Pack = null;
                while (Packs.TryDequeue(out var p)) p.Dispose();
                DisposeLists();
            }
        }

        struct ChunkParts
        {
            public int Chunk;
            public float Base, Ms;
            public FineEye At;
            public NativeArray<long> Keys;
            public NativeArray<int2> Ranges;
            public NativeArray<ObjectSpawn> Objects;
            public NativeArray<uint> Parts;
            public List<LightEmitter> Lights;

            public void Dispose()
            {
                Keys.Dispose();
                Ranges.Dispose();
                Objects.Dispose();
                Parts.Dispose();
            }
        }

        ObjectField field;
        BlobAssetReference<GroundData> groundBlob;
        ObjectLibrary lib;
        float cm, worldM, span;
        int across;
        int[][] meshBase;
        int[] partBase;
        NativeArray<ObjectDefPart> defPartsNative;
        ObjectDefPart[] defPartTable;
        float[] reach, baseReach, tile;
        ObjectClasses classes;
        int farBlocked;
        float reachQuality;
        Task<MeshSet> meshTask;
        MeshSet meshSet;
        List<int> meshShapes;
        bool anyFoliage;
        Mesh[] meshes;
        BatchMeshID[] meshIds;
        MeshBatch meshBatch;
        bool meshesDone;
        const double LoadSlice = 0.025;
        readonly List<Mesh> pumped = new List<Mesh>();
        readonly List<int> pumpedIds = new List<int>();
        public const int FoliageLayer = 8;
        Material material, foliageMaterial, structureMaterial;
        BatchMaterialID materialId, foliageMaterialId, structureMaterialId;
        Entity castPrefab, flatPrefab, castFoliagePrefab, flatFoliagePrefab;
        bool[] foliageMesh, shadowMesh, structureMesh;
        NativeArray<float4> colorNative, leafNative;
        NativeArray<bool> shadowNative;
        Task<(SurfaceBake.Pixels Pixels, string How)> atlasTask;
        Texture2D atlas;
        RenderTexture impA, impB;
        int impCols, impCell;
        float impNeed;
        readonly List<Task<ChunkParts>> chunkTasks = new List<Task<ChunkParts>>();
        NativeArray<bool> collectingChunk;
        NativeArray<float> heldBase, baseReachNative;
        float[] blockedSince;
        NativeArray<FineEye> fineAt;
        NativeList<SortKey> pickBest, pickShrink;
        NativeList<int> unloads;
        JobHandle chunkScan;
        int[] blockedFrame;
        float3 lastPos;
        bool settled;
        int recollects;
        float firstMaxMs, recollectMaxMs, partsWaitMax;
        static int Collectors => GameWorkers.InFlight(GameStatus.WorldReady, GameStatus.TerrainBuilt ? 0.5f : 0.25f, 0.25f);
        NativeArray<ObjectDefLod> defLods;
        NativeArray<BatchMeshID> meshIdsNative;
        NativeArray<AABB> boundsNative;
        NativeArray<int> slotsNative;
        NativeList<SpawnWrite> writes;
        readonly int[] groupCounts = new int[4], groupAt = new int[4];
        readonly NativeArray<Entity>[] groupMade = new NativeArray<Entity>[4];
        readonly Entity[] groupPrefabs = new Entity[4];
        readonly List<long> pickKeys = new List<long>();
        readonly List<int3> pickRanges = new List<int3>();
        NativeArray<bool> loaded;
        NativeArray<ObjectSpawn>[] chunkObjects;
        NativeArray<uint>[] chunkParts;
        NativeArray<long>[] chunkKeys;
        NativeArray<int2>[] chunkRanges;
        List<Entity>[] chunkLights;
        NativeParallelHashSet<long> spawned;
        NativeParallelMultiHashMap<long, Entity> tileEntities;
        NativeArray<float> tileNative, reachNative;
        NativeList<long> doomedKeys, wantKeys;
        JobHandle scan;
        bool scanned;
        float3 scanAt;
        int liveEntities, chunksLoaded, chunksHeld, chunksUnloaded, partsHeld, objectsHeld, peakParts, peakChunks;
        int[] liveByDef;
        ObjectKind[] kinds;
        Detail.Rule[] rules;
        float worstUpdate;
        static readonly Unity.Profiling.ProfilerMarker LoadMarker = new Unity.Profiling.ProfilerMarker("ObjectView.LoadChunks"), DespawnMarker = new Unity.Profiling.ProfilerMarker("ObjectView.Despawn"), SpawnMarker = new Unity.Profiling.ProfilerMarker("ObjectView.Spawn"), RegisterMarker = new Unity.Profiling.ProfilerMarker("ObjectView.Register"), InstancesMarker = new Unity.Profiling.ProfilerMarker("ObjectView.Instances"), ViewMarker = new Unity.Profiling.ProfilerMarker("ObjectView.Refresh");

        public static int Pending { get; private set; } = 1;
        public static int PendingWhy { get; private set; }
        int why;
        static float3 readyAt, settledAt;
        static int readyFrame = -1, settledFrame = -1;
        public static bool ReadyAround(float3 p, float within) => readyFrame >= UnityEngine.Time.frameCount - 2 && math.distance(readyAt, p) <= within;
        public static bool SettledAround(float3 p, float within) => ReadyAround(p, within) && settledFrame >= UnityEngine.Time.frameCount - 2 && math.distance(settledAt, p) <= within;
        public static int LiveEntities { get; private set; }
        public static int LiveInstances { get; private set; }
        public static int LiveObjects => LiveEntities + LiveInstances;
        public static int InstanceDraws { get; private set; }
        public static int InstancesVisible { get; private set; }
        public static long InstanceUploadPeak { get; private set; }
        ObjectInstances instances;
        public static int PartsHeld { get; private set; }
        public static int ObjectsHeld { get; private set; }
        public static long PartBytes => (long)PartsHeld * sizeof(uint) + (long)ObjectsHeld * Unity.Collections.LowLevel.Unsafe.UnsafeUtility.SizeOf<ObjectSpawn>();
        public static int Recollects { get; private set; }
        public static float FirstCollectMaxMs { get; private set; }
        public static float RecollectMaxMs { get; private set; }
        public static float PartsWaitMaxMs { get; private set; }
        public static int ChunksHeld { get; private set; }
        public static int ChunksUnloaded { get; private set; }
        public static float LastMs { get; private set; }
        public static float LastDespawnMs { get; private set; }
        public static float LastSpawnMs { get; private set; }
        public static int LastDespawned { get; private set; }
        static int[] liveByDefShared;
        static ObjectLibrary libShared;

        public static string PerDef()
        {
            if (libShared == null || liveByDefShared == null) return "";
            var sb = new System.Text.StringBuilder();
            for (int d = 0; d < liveByDefShared.Length; d++) sb.Append(d == 0 ? "" : ", ").Append(libShared.Objects[d].Id).Append(' ').Append(liveByDefShared[d]);
            return sb.ToString();
        }

        protected override void OnCreate()
        {
            if (World.Name != GameSettings.ViewClient) { Enabled = false; return; }
            Pending = 1;
            readyFrame = -1;
            spawned = new NativeParallelHashSet<long>(1024, Allocator.Persistent);
            tileEntities = new NativeParallelMultiHashMap<long, Entity>(4096, Allocator.Persistent);
        }

        protected override void OnDestroy()
        {
            if (GameStatus.Live.Remove("~objects view")) GameStatus.Lines["~objects view"] = Status();
            if (chunkParts != null) foreach (var a in chunkParts) if (a.IsCreated) a.Dispose();
            if (chunkObjects != null) foreach (var a in chunkObjects) if (a.IsCreated) a.Dispose();
            if (chunkKeys != null) foreach (var a in chunkKeys) if (a.IsCreated) a.Dispose();
            if (chunkRanges != null) foreach (var a in chunkRanges) if (a.IsCreated) a.Dispose();
            if (chunkLights != null) foreach (var a in chunkLights) DestroyLights(a);
            foreach (var t in chunkTasks) Owned.Release(t, r => r.Dispose());
            meshBatch?.Dispose();
            if (meshSet != null) { meshSet.Pack?.Dispose(); meshSet.Pack = null; }
            if (meshTask != null) Owned.Release(meshTask, r => r.Dispose());
            else meshSet?.Dispose();
            EntityManager.CompleteAllTrackedJobs();
            JobPoll.Teardown(scan);
            JobPoll.Teardown(chunkScan);
            instances?.Dispose();
            instances = null;
            if (tileNative.IsCreated) tileNative.Dispose();
            if (reachNative.IsCreated) reachNative.Dispose();
            if (doomedKeys.IsCreated) doomedKeys.Dispose();
            if (wantKeys.IsCreated) wantKeys.Dispose();
            if (defLods.IsCreated) defLods.Dispose();
            if (meshIdsNative.IsCreated) meshIdsNative.Dispose();
            if (boundsNative.IsCreated) boundsNative.Dispose();
            if (slotsNative.IsCreated) slotsNative.Dispose();
            if (colorNative.IsCreated) colorNative.Dispose();
            if (leafNative.IsCreated) leafNative.Dispose();
            if (shadowNative.IsCreated) shadowNative.Dispose();
            if (defPartsNative.IsCreated) defPartsNative.Dispose();
            if (spawned.IsCreated) spawned.Dispose();
            if (tileEntities.IsCreated) tileEntities.Dispose();
            DisposeHidden();
            if (loaded.IsCreated) loaded.Dispose();
            if (collectingChunk.IsCreated) collectingChunk.Dispose();
            if (heldBase.IsCreated) heldBase.Dispose();
            if (fineAt.IsCreated) fineAt.Dispose();
            if (baseReachNative.IsCreated) baseReachNative.Dispose();
            if (pickBest.IsCreated) pickBest.Dispose();
            if (pickShrink.IsCreated) pickShrink.Dispose();
            if (unloads.IsCreated) unloads.Dispose();
            if (meshes != null) foreach (var m in meshes) if (m != null) UnityEngine.Object.Destroy(m);
            if (material != null) UnityEngine.Object.Destroy(material);
            if (structureMaterial != null) UnityEngine.Object.Destroy(structureMaterial);
            if (foliageMaterial != null) UnityEngine.Object.Destroy(foliageMaterial);
            Owned.Release(atlasTask, leaves => leaves.Pixels.Free());
            if (atlas != null) UnityEngine.Object.Destroy(atlas);
            Drop(impA);
            Drop(impB);
        }

        public const float GlowBase = 0.05f, GlowSpan = 0.2f, GlowPatternStep = 0.22f, IceBase = 0.48f, IceSpan = 0.015f, OwnStone = 0.0125f, OwnStoneKeepHue = 0.019f, OwnStoneRust = 0.022f;

        static float4 ColorBase(ObjectPart part)
        {
            if (part.Translucency > 0f) return new float4(Decode(part.Color), IceBase + IceSpan * part.Translucency);
            if (part.Glow > 0f) return new float4(Decode(part.Color), GlowBase + GlowSpan * part.Glow + GlowPatternStep * part.GlowPattern);
            if (ObjectPart.IsStone(part.Shape)) return part.Own || part.KeepHue || part.Rust ? new float4(Decode(part.Color), part.Rust ? OwnStoneRust : part.KeepHue ? OwnStoneKeepHue : OwnStone - (part.Joined ? 4 * JoinedCode : 0)) : new float4(1, 1, 1, part.Joined ? -4 * JoinedCode : 0);
            return new float4(Decode(part.Color), part.Shape);
        }

        static float4 LeafBase(ObjectPart part) => ObjectPart.IsFoliage(part.Shape) ? new float4(Decode(part.LeafColor), 2) : float4.zero;

        static float3 Decode(uint rgb)
        {
            var c = new float3((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255) / 255f;
            return math.select(math.pow((c + 0.055f) / 1.055f, 2.4f), c / 12.92f, c <= 0.04045f);
        }

        bool Prepare()
        {
            var cols = World.GetExistingSystemManaged<ObjectColumnsSystem>();
            var client = World.GetExistingSystemManaged<ClientMapSystem>();
            var map = client?.Map;
            if (cols?.Field == null || map == null || client.Parts == null || !SystemAPI.TryGetSingleton<Ground>(out var ground)) return false;
            field = cols.Field;
            groundBlob = ground.Blob;
            lib = field.Library;
            cm = map.Config.CellMeters;
            worldM = map.Config.Size * cm;
            span = field.ChunkMeters;
            across = field.ChunksAcross;
            loaded = new NativeArray<bool>(across * across, Allocator.Persistent);
            chunkObjects = new NativeArray<ObjectSpawn>[across * across];
            chunkParts = new NativeArray<uint>[across * across];
            chunkKeys = new NativeArray<long>[across * across];
            chunkRanges = new NativeArray<int2>[across * across];
            chunkLights = new List<Entity>[across * across];
            collectingChunk = new NativeArray<bool>(across * across, Allocator.Persistent);
            heldBase = new NativeArray<float>(across * across, Allocator.Persistent);
            fineAt = new NativeArray<FineEye>(across * across, Allocator.Persistent);
            pickBest = new NativeList<SortKey>(64, Allocator.Persistent);
            pickShrink = new NativeList<SortKey>(64, Allocator.Persistent);
            unloads = new NativeList<int>(16, Allocator.Persistent);
            blockedSince = new float[across * across];
            blockedFrame = new int[across * across];
            for (int i = 0; i < blockedSince.Length; i++) blockedSince[i] = -1f;
            float minTile = field.SpawnTileLeast;
            int defs = lib.Objects.Count, count = 0;
            meshBase = new int[defs][];
            partBase = new int[defs];
            var defParts = new List<ObjectDefPart>();
            classes = field.Classes;
            baseReach = classes.Reach;
            reach = new float[classes.Count];
            tile = new float[classes.Count];
            liveByDef = new int[defs];
            kinds = new ObjectKind[defs];
            rules = new Detail.Rule[defs];
            var shapes = meshShapes;
            var colorBase = new List<float4>();
            var leafBase = new List<float4>();
            var shadows = new List<bool>();
            for (int d = 0; d < defs; d++)
            {
                var def = lib.Objects[d];
                var kind = lib.KindOf(def);
                meshBase[d] = new int[def.Meshes];
                partBase[d] = defParts.Count;
                for (int p = 0; p < def.Meshes; p++)
                {
                    meshBase[d][p] = count;
                    var dp = def.Parts[p % def.Parts.Count];
                    defParts.Add(new ObjectDefPart
                    {
                        Offset = new float3(dp.OffsetX, dp.OffsetY, dp.OffsetZ), Scale = new float3(dp.ScaleX, dp.ScaleY, dp.ScaleZ), Longest = dp.Longest, Mesh = count,
                        Ground = dp.Shape == ObjectPart.Dungeon ? GroundDungeon : ObjectPart.IsStructure(dp.Shape) && !ObjectField.IsCave(def) ? GroundField : GroundContact,
                    });
                    for (int v = 0; v < def.Variants; v++)
                    {
                        colorBase.Add(ColorBase(dp)); leafBase.Add(LeafBase(dp)); shadows.Add(lib.PartShadows(def, dp));
                        count++;
                    }
                }
                kinds[d] = kind;
                rules[d] = kind.Rule();
            }
            for (int k = 0; k < classes.Count; k++)
            {
                reach[k] = baseReach[k] * GameSettings.GraphicsScale;
                tile[k] = field.SpawnTile(classes.Def[k], reach[k], minTile);
            }
            tileNative = new NativeArray<float>(tile, Allocator.Persistent);
            baseReachNative = new NativeArray<float>(baseReach, Allocator.Persistent);
            reachNative = new NativeArray<float>(reach, Allocator.Persistent);
            doomedKeys = new NativeList<long>(256, Allocator.Persistent);
            wantKeys = new NativeList<long>(256, Allocator.Persistent);
            foliageMesh = new bool[shapes.Count];
            structureMesh = new bool[shapes.Count];
            shadowMesh = shadows.ToArray();
            colorNative = new NativeArray<float4>(colorBase.ToArray(), Allocator.Persistent);
            leafNative = new NativeArray<float4>(leafBase.ToArray(), Allocator.Persistent);
            shadowNative = new NativeArray<bool>(shadowMesh, Allocator.Persistent);
            defPartTable = defParts.ToArray();
            defPartsNative = new NativeArray<ObjectDefPart>(defPartTable, Allocator.Persistent);
            if (count != shapes.Count) throw new InvalidOperationException($"object library changed between mesh start ({shapes.Count} parts) and placement ({count} parts)");
            for (int k = 0; k < shapes.Count; k++) { foliageMesh[k] = ObjectPart.IsFoliage(shapes[k]); structureMesh[k] = ObjectPart.IsStructure(shapes[k]); }
            int spans = shapes.Count * Stride;
            meshes = new Mesh[spans];
            meshIds = new BatchMeshID[spans];
            return true;
        }

        bool StartMeshes()
        {
            var lib = World.GetExistingSystemManaged<ObjectColumnsSystem>()?.Library;
            if (lib == null) return false;
            var parts = MeshBake.Parts(lib);
            var impostors = new List<float>(parts.Count);
            foreach (var def in lib.Objects)
            {
                var kind = lib.KindOf(def);
                foreach (var part in def.Parts)
                    for (int v = 0; v < def.Variants; v++) impostors.Add(ObjectPart.IsFoliage(part.Shape) ? kind.ImpostorPixels : 0f);
                for (int v = 0; def.Lined && v < def.Variants; v++) impostors.Add(0f);
            }
            meshShapes = parts.ConvertAll(p => p.part.Shape);
            anyFoliage = meshShapes.Exists(ObjectPart.IsFoliage);
            var set = meshSet = new MeshSet { Spans = new MeshSpan[parts.Count * Stride], Bounds = new AABB[parts.Count], Centers = new Vector4[parts.Count], Pixels = new float[parts.Count], Slots = new int[parts.Count] };
            meshTask = Workers.Run("object meshes", () => BuildMeshes(set, parts, impostors));
            if (anyFoliage) atlasTask = Workers.Run("leaf atlas", SurfaceBake.ReadLeaves);
            return true;
        }

        static readonly VertexAttributeDescriptor[][] Layouts =
        {
            new[] { new VertexAttributeDescriptor(VertexAttribute.Position), new VertexAttributeDescriptor(VertexAttribute.Normal) },
            new[] { new VertexAttributeDescriptor(VertexAttribute.Position), new VertexAttributeDescriptor(VertexAttribute.Normal), new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4) },
            new[]
            {
                new VertexAttributeDescriptor(VertexAttribute.Position), new VertexAttributeDescriptor(VertexAttribute.Normal), new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float16, 4),
            },
        };
        static readonly int[] Quad = { 0, 1, 2, 0, 2, 3 };

        static float Halves(float a, float b) => math.asfloat(math.f32tof16(a) | math.f32tof16(b) << 16);

        static Task<MeshSet> BuildBatch(MeshSet set, List<(ObjectPart part, ulong key)> parts, List<float> impostors, int from, ulong? code) => Workers.Run("object batch", () =>
        {
            int most = GameWorkers.InFlight(GameStatus.WorldReady, GameWorkers.Count <= 7 ? 0.5f : 1f, 0.25f);
            using var bake = Stabby.Viewer.MapFile.OpenMeshBake(code);
            return Batch(set, MeshBake.Held(bake, parts, most), impostors, from, bake) ?? Batch(set, MeshBake.Held(null, parts, most), impostors, from, null);
        });

        static MeshSet Batch(MeshSet set, PackedPart[] held, List<float> impostors, int from, MeshBake bake)
        {
            int floats = 0, narrow = 0, wide = 0;
            void Room(int vertices, int uvs, int indices)
            {
                floats += vertices * MeshBake.Floats(uvs);
                if (vertices > 65535) wide += indices;
                else narrow += indices;
            }
            for (int k = 0; k < held.Length; k++)
            {
                foreach (var l in held[k].Lods) Room(l.Vertices, l.Uvs, l.Indices);
                if (impostors[from + k] <= 0) continue;
                var last = held[k].Lods[Lods - 1];
                Room(4, 2, Quad.Length);
                Room(last.Vertices + 4, 2, last.Indices + Quad.Length);
            }
            var into = new MeshSet { Spans = set.Spans, Bounds = set.Bounds, Centers = set.Centers, Slots = set.Slots, Parts = held };
            into.Fresh(floats, narrow, wide);
            try
            {
                for (int k = 0; k < held.Length; k++)
                {
                    var row = held[k];
                    for (int l = 0; l < Lods; l++)
                    {
                        var lod = row.Lods[l];
                        int at = (from + k) * Stride + l;
                        Begin(into, at, into.Vertices.Length, lod.Vertices, lod.Uvs);
                        var vertices = Grown(into.Vertices, lod.Vertices * lod.Floats);
                        var indices = lod.Wide ? Grown(into.Wide, lod.Indices) : Grown(into.Narrow, lod.Indices);
                        End(into, at);
                        if (MeshBake.Read(bake, row, l, vertices, indices)) continue;
                        into.DisposeLists();
                        return null;
                    }
                    into.Bounds[from + k] = new AABB { Center = new float3(row.X, row.Y, row.Z), Extents = new float3(row.HalfX, row.HalfY, row.HalfZ) * (row.Lods[0].Uvs == 2 ? 1.12f : 1f) };
                    into.Slots[from + k] = -1;
                }
            }
            catch
            {
                into.DisposeLists();
                throw;
            }
            return into;
        }

        static Span<byte> Grown<T>(NativeList<T> list, int by) where T : unmanaged
        {
            int start = list.Length;
            list.ResizeUninitialized(start + by);
            return MemoryMarshal.AsBytes(list.AsArray().AsSpan().Slice(start));
        }

        static async Task<MeshSet> BuildMeshes(MeshSet set, List<(ObjectPart part, ulong key)> parts, List<float> impostors)
        {
            const int batch = 128;
            int count = parts.Count, batches = (count + batch - 1) / batch, next = 0, most = 1;
            var pending = new Task<MeshSet>[batches];
            var clock = System.Diagnostics.Stopwatch.StartNew();
            double waited = 0;
            var code = Stabby.Viewer.MapFile.MeshCodeKey();
            var held = new List<PackedPart>(count);
            void Fill(int from)
            {
                int ahead = GameWorkers.InFlight(GameStatus.WorldReady, 0.17f, 0.01f);
                most = Math.Max(most, ahead);
                for (; next < batches && next - from < ahead; next++) pending[next] = BuildBatch(set, parts.GetRange(next * batch, Math.Min(batch, count - next * batch)), impostors, next * batch, code);
            }
            for (int i = 0; i < set.Spans.Length; i++) set.Spans[i].Uvs = -1;
            Fill(0);
            try
            {
                for (int b = 0; b < batches; b++)
                {
                    double w0 = clock.Elapsed.TotalSeconds;
                    var built = await pending[b];
                    waited += clock.Elapsed.TotalSeconds - w0;
                    pending[b] = null;
                    Fill(b + 1);
                    set.Vertices = built.Vertices; set.Narrow = built.Narrow; set.Wide = built.Wide;
                    int b0 = held.Count;
                    held.AddRange(built.Parts);
                    for (int k = b0; k < held.Count; k++) if (impostors[k] > 0 && set.Spans[k * Stride].Uvs > 0) Impostor(set, k, held[k], impostors[k]);
                    set.Packs.Enqueue(Pack(set, b0 * Stride, held.Count * Stride));
                }
                int rebuilt = held.FindAll(p => p.Built).Count;
                Debug.Log($"object meshes built: {count} parts in {batches} batches, {clock.Elapsed.TotalSeconds:F1} s ({waited:F1} s waiting on batches), {rebuilt} rebuilt, up to {most} batches ahead, {Environment.ProcessorCount} cores");
                if (rebuilt > 0) Stabby.Viewer.MapFile.SaveMeshBake(code, held);
            }
            catch
            {
                set.DisposeLists();
                while (set.Packs.TryDequeue(out var p)) p.Dispose();
                foreach (var t in pending) Owned.Release(t, x => x.DisposeLists());
                throw;
            }
            return set;
        }

        static void Begin(MeshSet set, int at, int start, int vc, int uvs)
        {
            ref var s = ref set.Spans[at];
            s.Vertex = start; s.VertexCount = vc; s.Uvs = uvs; s.Wide = vc > 65535;
            s.Index = s.Wide ? set.Wide.Length : set.Narrow.Length;
        }

        static void Push(MeshSet set, int at, int i)
        {
            if (set.Spans[at].Wide) set.Wide.Add(i);
            else set.Narrow.Add((ushort)i);
        }

        static void End(MeshSet set, int at)
        {
            ref var s = ref set.Spans[at];
            s.IndexCount = (s.Wide ? set.Wide.Length : set.Narrow.Length) - s.Index;
        }

        static void Impostor(MeshSet set, int k, PackedPart row, float pixels)
        {
            var c = new Vector3(row.X, row.Y, row.Z);
            float s = 2f * row.Reach * 1.02f;
            int slot = set.SlotCount++;
            set.Slots[k] = slot;
            set.Pixels[k] = pixels * s;
            var center = new Vector4(c.x, c.y, c.z, s);
            set.Centers[k] = center;
            var b = set.Bounds[k];
            b.Extents = math.max(b.Extents, new float3(0.5f * s, 0.5f * s, 0.5f * s));
            b.Center = c;
            set.Bounds[k] = b;
            int f = MeshBake.Floats(2), at = k * Stride + Lods, quad = set.Vertices.Length;
            set.Vertices.ResizeUninitialized(quad + 4 * f);
            var dst = set.Vertices.AsArray();
            for (int v = 0; v < 4; v++)
            {
                float x = v == 0 || v == 3 ? -1 : 1, y = v < 2 ? -1 : 1;
                var qp = c + new Vector3(x * 0.5f * s, y * 0.5f * s, 0);
                int o = quad + v * f;
                dst[o] = qp.x; dst[o + 1] = qp.y; dst[o + 2] = qp.z;
                dst[o + 3] = 0; dst[o + 4] = 0; dst[o + 5] = 1;
                dst[o + 6] = x; dst[o + 7] = y; dst[o + 8] = slot; dst[o + 9] = 2;
                for (int e = 0; e < 4; e++) dst[o + 10 + e] = center[e];
                dst[o + 14] = Halves(qp.x, qp.y); dst[o + 15] = Halves(qp.z, 1);
            }
            Begin(set, at, quad, 4, 2);
            foreach (var i in Quad) Push(set, at, i);
            End(set, at);
            var l2 = set.Spans[k * Stride + Lods - 1];
            if (l2.Uvs != 2) throw new InvalidOperationException("impostor blend needs both uv sets at the last lod");
            int blend = set.Vertices.Length, vc = l2.VertexCount;
            set.Vertices.ResizeUninitialized(blend + (vc + 4) * f);
            dst = set.Vertices.AsArray();
            NativeArray<float>.Copy(dst, l2.Vertex, dst, blend, vc * f);
            NativeArray<float>.Copy(dst, quad, dst, blend + vc * f, 4 * f);
            Begin(set, at + 1, blend, vc + 4, 2);
            for (int i = 0; i < l2.IndexCount; i++) Push(set, at + 1, l2.Wide ? set.Wide[l2.Index + i] : set.Narrow[l2.Index + i]);
            foreach (var i in Quad) Push(set, at + 1, vc + i);
            End(set, at + 1);
        }

        static MeshPack Pack(MeshSet set, int from, int to)
        {
            var pack = new MeshPack(set.Vertices, set.Narrow, set.Wide);
            set.Vertices = default; set.Narrow = default; set.Wide = default;
            var attr = new int[Layouts.Length];
            for (int u = 0; u < Layouts.Length; u++) attr[u] = pack.Layout(Layouts[u]);
            for (int i = from; i < to; i++)
            {
                var s = set.Spans[i];
                if (s.Uvs < 0 || s.VertexCount == 0) continue;
                pack.Add("Object " + i, new MeshPiece
                {
                    Id = i, Vertex = s.Vertex, VertexCount = s.VertexCount, Floats = MeshBake.Floats(s.Uvs), Index = s.Index, IndexCount = s.IndexCount, Attr = attr[s.Uvs], AttrCount = Layouts[s.Uvs].Length, Wide = s.Wide,
                });
            }
            return pack;
        }

        void SizeImpostors(Camera cam, in DetailView view)
        {
            if (impNeed <= 0) return;
            float rendered = Detail.RenderedPixels(DetailView.Lines(cam), GraphicsSwitches.RenderScale, view.Quality);
            int cell = math.min(ImpAtlas / impCols, Detail.ImpostorCell(impNeed, rendered));
            if (cell != impCell) Bake(cell, rendered);
        }

        void Bake(int cell, float rendered)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            int frames = ImpGrid * ImpGrid, cols = impCols, size = cols * cell;
            float fill = (cell - (float)Detail.ImpostorGutter) / cell;
            Drop(impA);
            Drop(impB);
            impCell = cell;
            impA = Target(size, "Stabby impostor albedo");
            impB = Target(size, "Stabby impostor normal");
            var depth = new RenderTexture(size, size, 24, RenderTextureFormat.Depth) { name = "Stabby impostor depth" };
            depth.Create();
            using var cmd = new CommandBuffer { name = "Stabby impostor bake" };
            cmd.SetRenderTarget(new RenderTargetIdentifier[] { impA, impB }, depth.depthBuffer);
            cmd.ClearRenderTarget(true, true, Color.clear);
            cmd.SetGlobalVector("_StabbyBakeGrid", new Vector4(cols, fill, ImpGrid, 0));
            int pass = foliageMaterial.FindPass("Bake");
            for (int k = 0; k < meshSet.Slots.Length; k++)
            {
                if (meshSet.Slots[k] < 0) continue;
                cmd.SetGlobalVector("_StabbyBakeCenter", meshSet.Centers[k]);
                for (int f = 0; f < frames; f++)
                {
                    int at = meshSet.Slots[k] * frames + f;
                    cmd.SetGlobalVector("_StabbyBakeFrame", new Vector4(f % ImpGrid, f / ImpGrid, at % cols, at / cols));
                    cmd.DrawMesh(meshes[k * Stride], Matrix4x4.identity, foliageMaterial, 0, pass);
                }
            }
            cmd.GenerateMips(impA);
            cmd.GenerateMips(impB);
            Graphics.ExecuteCommandBuffer(cmd);
            CountBake(cell, rendered, depth, Since(t0));
            Drop(depth);
            foliageMaterial.SetTexture("_ImpA", impA);
            foliageMaterial.SetTexture("_ImpB", impB);
            foliageMaterial.SetVector("_ImpGrid", new Vector4(cols, fill, ImpGrid, 0));
        }

        static void Drop(RenderTexture rt)
        {
            if (rt == null) return;
            rt.Release();
            UnityEngine.Object.Destroy(rt);
        }

        static RenderTexture Target(int size, string name)
        {
            var rt = new RenderTexture(new RenderTextureDescriptor(size, size, UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm, 0) { useMipMap = true, autoGenerateMips = false })
            {
                name = name, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp,
            };
            rt.Create();
            return rt;
        }

        bool Register()
        {
            if (meshesDone) return true;
            var graphics = World.GetExistingSystemManaged<EntitiesGraphicsSystem>();
            bool loading = !GameStatus.WorldReady;
            double until = UnityEngine.Time.realtimeSinceStartupAsDouble + LoadSlice;
            while (true)
            {
                if (meshBatch == null)
                {
                    if (!meshSet.Packs.TryDequeue(out var pack))
                    {
                        if (meshTask == null) break;
                        if (!meshTask.IsCompleted) { PendingWhy = 512; return false; }
                        if (meshTask.IsFaulted) { GameStatus.Failure = meshTask.Exception.ToString(); meshTask = null; return false; }
                        meshTask = null;
                        continue;
                    }
                    meshSet.Pack = pack;
                    meshBatch = new MeshBatch(pack);
                }
                if (meshBatch.Pump(pumped, pumpedIds, loading))
                    for (int i = 0; i < pumped.Count; i++)
                    {
                        meshes[pumpedIds[i]] = pumped[i];
                        meshIds[pumpedIds[i]] = graphics.RegisterMesh(pumped[i]);
                    }
                if (!meshBatch.Done)
                {
                    if (loading && !meshBatch.Blocked && UnityEngine.Time.realtimeSinceStartupAsDouble < until) continue;
                    PendingWhy = 2048;
                    return false;
                }
                meshBatch.Dispose();
                meshBatch = null;
                meshSet.Pack.Dispose();
                meshSet.Pack = null;
            }
            if (atlasTask != null)
            {
                if (!atlasTask.IsCompleted) { PendingWhy = 1024; return false; }
                if (atlasTask.IsFaulted) { GameStatus.Failure = atlasTask.Exception.ToString(); atlasTask = null; return false; }
                atlas = SurfaceBake.UploadLeaves(atlasTask.Result);
                atlasTask = null;
            }
            meshesDone = true;
            meshSet.Dispose();
            meshIdsNative = new NativeArray<BatchMeshID>(meshIds, Allocator.Persistent);
            boundsNative = new NativeArray<AABB>(meshSet.Bounds, Allocator.Persistent);
            slotsNative = new NativeArray<int>(meshSet.Slots, Allocator.Persistent);
            defLods = new NativeArray<ObjectDefLod>(kinds.Length, Allocator.Persistent);
            for (int d = 0; d < kinds.Length; d++)
            {
                var kind = kinds[d];
                defLods[d] = new ObjectDefLod { Lods = math.clamp(kind.Lods, 1, Lods), Rule = rules[d], Impostor = kind.ImpostorPixels, Thin = kind.ThinPixels != null && kind.ThinPixels.Length >= 2 ? new float2(kind.ThinPixels[0], kind.ThinPixels[1]) : 0 };
            }
            EntityManager.AddComponentData(EntityManager.CreateEntity(), new ObjectLodTables { Defs = defLods, Ids = meshIdsNative, Slots = slotsNative, Shadows = shadowNative });
            castPrefab = Prefab(ShadowCastingMode.On, materialId, false);
            flatPrefab = Prefab(ShadowCastingMode.Off, materialId, false);
            if (atlas != null)
            {
                foliageMaterial = new Material(Shader.Find("Stabby/Foliage")) { name = "Stabby foliage", enableInstancing = true };
                foliageMaterial.SetTexture("_LeafAtlas", atlas);
                impCols = (int)math.ceil(math.sqrt(meshSet.SlotCount * ImpGrid * ImpGrid));
                for (int k = 0; k < meshSet.Slots.Length; k++) if (meshSet.Slots[k] >= 0) impNeed = math.max(impNeed, meshSet.Pixels[k]);
                foliageMaterialId = graphics.RegisterMaterial(foliageMaterial);
                castFoliagePrefab = Prefab(ShadowCastingMode.On, foliageMaterialId, true);
                flatFoliagePrefab = Prefab(ShadowCastingMode.Off, foliageMaterialId, true);
            }
            HideKinds();
            if (ObjectInstances.Supported)
                instances = new ObjectInstances(ShownMeshes(), new[] { material, structureMaterial, foliageMaterial }, shadowMesh, foliageMesh, structureMesh, foliageMaterial != null,
                    defPartsNative, colorNative, leafNative, shadowNative, boundsNative, defLods, slotsNative);
            return true;
        }

        bool Instanced(long key) => instances != null && !lib.IsInteractive(classes.Def[(int)(key >> 40)]);

        Entity Prefab(ShadowCastingMode shadows, BatchMaterialID mat, bool foliage)
        {
            var e = EntityManager.CreateEntity();
            RenderMeshUtility.AddComponents(e, EntityManager, new RenderMeshDescription(shadows, true, MotionVectorGenerationMode.ForceNoMotion, foliage ? FoliageLayer : 0), new MaterialMeshInfo(mat, meshIds[0]));
            if (foliage) EntityManager.AddComponentData(e, new ObjectLeaf { Value = new float4(0.2f, 0.3f, 0.1f, 2) });
            if (foliage) EntityManager.AddComponentData(e, new ObjectImp());
            if (foliage) EntityManager.AddComponentData(e, new ObjectThin());
            EntityManager.AddComponentData(e, new ObjectColor { Value = new float4(1, 1, 1, 0) });
            EntityManager.AddComponentData(e, new ObjectFade { Value = new float4(1, ObjectFade.Pack(1, 0), 0, 0) });
            EntityManager.AddComponentData(e, new ObjectLod());
            EntityManager.AddComponentData(e, new ObjectLodState());
            EntityManager.AddChunkComponentData<ObjectLodChunk>(e);
            EntityManager.AddComponent<Prefab>(e);
            return e;
        }

        static long Key(int sizeClass, int tx, int tz) => ((long)sizeClass << 40) | ((long)tx << 20) | (long)tz;

        long KeyOf(ObjectInstance o)
        {
            int k = classes.Of(o.Def, o.Size);
            return Key(k, (int)(o.X / tile[k]), (int)(o.Z / tile[k]));
        }

        [System.ThreadStatic] static List<StructureLight> anchorScratch;

        ChunkParts Collect(int c, float minBase, bool lights, FineEye at)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            var placed = ListPool.Rent<ObjectInstance>();
            try
            {
                var r = Collect(c, placed, minBase, lights, at);
                r.Ms = Since(t0);
                r.At = at;
                return r;
            }
            finally { ListPool.Return(placed); }
        }

        static int impSlots, impCapped, impPixels, impBakes;
        static long impBytes, impDepth;
        static float impMs;

        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        void CountBake(int cell, float rendered, RenderTexture depth, float ms)
        {
            impSlots = meshSet.SlotCount;
            impPixels = cell;
            impCapped = 0;
            for (int k = 0; k < meshSet.Slots.Length; k++) if (meshSet.Slots[k] >= 0 && Detail.ImpostorCell(meshSet.Pixels[k], rendered) > cell) impCapped++;
            impBytes = UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(impA) + UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(impB);
            impDepth = UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(depth);
            impBakes++;
            impMs = ms;
        }

        static int roadsLooked, roadsSkipped, roadsCoded;

        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        static void CountRoads(int looked, int skipped, int coded)
        {
            System.Threading.Interlocked.Add(ref roadsLooked, looked);
            System.Threading.Interlocked.Add(ref roadsSkipped, skipped);
            System.Threading.Interlocked.Add(ref roadsCoded, coded);
        }

        [ThreadStatic] static SortKey[] orderScratch;

        EntityArchetype lightArchetype;

        ChunkParts Collect(int c, List<ObjectInstance> placed, float minBase, bool lights, FineEye eye)
        {
            int cx = c % across, cz = c / across;
            field.PlaceInto(cx, cz, placed, minBase, eye.X, eye.Z, field.FineLimit(eye, field.FineReach));
            var emitters = lights ? LightsIn(placed) : null;
            int kept = 0;
            for (int i = 0; i < placed.Count; i++)
            {
                var o = placed[i];
                int k = classes.Of(o.Def, o.Size);
                if (baseReach[k] < minBase) continue;
                if (field.Fine(o.Def))
                {
                    float t = tile[k];
                    if (!field.FineHeld(eye, k, math.floor(o.X / t) * t, math.floor(o.Z / t) * t, t)) continue;
                }
                placed[kept++] = o;
            }
            placed.RemoveRange(kept, placed.Count - kept);
            int n = 0;
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            for (int i = 0; i < placed.Count; i++)
            {
                var o = placed[i];
                n += lib.Objects[o.Def].Meshes;
                float reach = 2f * math.max(field.Footprint(o.Def) * o.Size, ObjectField.RoadToneM);
                x0 = math.min(x0, o.X - reach);
                z0 = math.min(z0, o.Z - reach);
                x1 = math.max(x1, o.X + reach);
                z1 = math.max(z1, o.Z + reach);
            }
            bool roads = placed.Count > 0 && field.RoadsIn(x0, z0, x1, z1);
            int coded = 0;
            var order = orderScratch == null || orderScratch.Length < n ? (orderScratch = new SortKey[math.max(n, 1024)]) : orderScratch;
            var objects = new NativeArray<ObjectSpawn>(placed.Count, Allocator.Persistent);
            var parts = new NativeArray<uint>(n, Allocator.Persistent);
            for (int i = 0, at = 0; i < placed.Count; i++)
            {
                var o = placed[i];
                var def = lib.Objects[o.Def];
                ObjectField.ContactEnds(lib, o, out float floorY, out float ceilY);
                bool onField = false;
                for (int p = 0; p < def.Parts.Count; p++) onField |= defPartTable[partBase[o.Def] + p].Ground == GroundField;
                byte road = roads ? (byte)field.RoadCode(o.X, o.Z, field.Footprint(o.Def) * o.Size) : (byte)0;
                if (road != 0) coded++;
                objects[i] = new ObjectSpawn
                {
                    Id = o.Id, P = new float3(o.X, o.Y, o.Z), Q = new quaternion(o.Qx, o.Qy, o.Qz, o.Qw), Size = o.Size, Def = (ushort)o.Def, Variant = (ushort)o.Variant, Road = road,
                    Contact = !float.IsNaN(floorY) && !float.IsNaN(ceilY) ? floorY - ceilY : o.Size, Ground = float.IsNaN(floorY) ? ceilY : floorY, Field = onField ? field.ContactField(o) : 0f, Site = onField ? (byte)(field.WeatherAt(o.X, o.Z) | (field.OnPad(o) ? SiteLevel : 0)) : (byte)0,
                };
                long key = KeyOf(o);
                for (int p = 0; p < def.Meshes; p++) order[at++] = new SortKey { Key = key, Item = (i << 8) | p };
            }
            CountRoads(roads ? placed.Count : 0, roads ? 0 : placed.Count, coded);
            Array.Sort(order, 0, n);
            int distinct = 0;
            for (int i = 0; i < n; i++) if (i == 0 || order[i].Key != order[i - 1].Key) distinct++;
            var keys = new NativeArray<long>(distinct, Allocator.Persistent);
            var spans = new NativeArray<int2>(distinct, Allocator.Persistent);
            for (int i = 0, d = -1; i < n; i++)
            {
                if (i == 0 || order[i].Key != order[i - 1].Key) { d++; keys[d] = order[i].Key; spans[d] = new int2(i, 0); }
                spans[d] += new int2(0, 1);
                parts[i] = (uint)order[i].Item;
            }
            return new ChunkParts { Chunk = c, Base = minBase, Keys = keys, Ranges = spans, Objects = objects, Parts = parts, Lights = emitters };
        }

        const string IndoorLight = "candle";

        List<LightEmitter> LightsIn(List<ObjectInstance> placed)
        {
            List<LightEmitter> lights = null;
            var anchors = anchorScratch ??= new List<StructureLight>();
            float2 lo = float.MaxValue, hi = float.MinValue;
            foreach (var o in placed)
            {
                anchors.Clear();
                field.LightsOf(o, anchors);
                for (int k = 0; k < anchors.Count; k++)
                {
                    var a = anchors[k];
                    var light = a.Shape < 0 ? lib.Objects[o.Def].Light : lib.EmitterFor(a.Shape)?.Light;
                    var kind = light == null ? null : lib.LightNamed(a.Indoor != 0 ? IndoorLight : light.Category);
                    if (kind == null) continue;
                    if (a.Drape != 0) a.Y += field.GroundAt(a.X, a.Z) - o.Y;
                    var e = LightEmitter.Of(kind, new float3(a.X, a.Y, a.Z), Decode(light.Color), light.RangeM, light.Intensity);
                    if (light.Importance > 0 && a.Indoor == 0) e.Importance = light.Importance;
                    e.Indoor = a.Indoor != 0;
                    e.Flicker = light.Flicker;
                    e.FlickerHz = light.FlickerHz;
                    e.Sky = light.Daylight;
                    e.Coreless = !light.Core;
                    e.ConeDeg = light.ConeDeg;
                    e.Phase = ((o.Id + (ulong)k) * 0x9E3779B97F4A7C15UL >> 40) / 16777216f;
                    if (a.Shape >= 0) Flame(ref e, a, o);
                    if (e.Indoor) Room(ref e, o);
                    (lights ??= new List<LightEmitter>()).Add(e);
                    if (!e.Flame) continue;
                    lo = math.min(lo, e.Position.xz);
                    hi = math.max(hi, e.Position.xz);
                }
            }
            if (lo.x <= hi.x) Shade(lights, lo - ShelterSystem.RoofReachM, hi + ShelterSystem.RoofReachM);
            return lights;
        }

        const float PitWide = 0.5f, TorchWide = 0.24f, PitDropM = 0.3f, TorchDropM = 0.07f, HearthDropM = 0.43f, BeaconDropM = 0.35f, HearthReachM = 0.75f, HearthOut = 0.12f;

        void Flame(ref LightEmitter e, in StructureLight a, in ObjectInstance o)
        {
            bool pit = a.Shape == ObjectPart.FirePit, beacon = a.Shape == ObjectPart.BeaconFire;
            if (!pit && !beacon && a.Shape != ObjectPart.WallTorch && a.Shape != ObjectPart.HandTorch) return;
            e.FlameWide = (half)(pit || beacon ? PitWide : TorchWide);
            var off = new float3(0f, pit ? e.Indoor ? -HearthDropM : -PitDropM : beacon ? -BeaconDropM : -TorchDropM, 0f);
            if (pit && e.Indoor)
            {
                var def = lib.Objects[o.Def];
                float best = HearthReachM * HearthReachM;
                for (int p = 0; p < def.Parts.Count; p++)
                {
                    var part = def.Parts[p];
                    var t = Structures.Template(part.Shape, ObjectMeshes.Key(def.Id, p, o.Variant));
                    if (t == null) continue;
                    foreach (var s in t.Slots)
                    {
                        if (s.Role != Structures.SlotHearth) continue;
                        var at = new float3(part.OffsetX + NoiseTextures.FromHalf(s.X) * part.ScaleX, 0f, part.OffsetZ + NoiseTextures.FromHalf(s.Z) * part.ScaleZ);
                        float2 d = new float2(o.X, o.Z) + math.rotate(new quaternion(o.Qx, o.Qy, o.Qz, o.Qw), o.Size * at).xz - e.Position.xz;
                        if (math.lengthsq(d) >= best) continue;
                        best = math.lengthsq(d);
                        off.xz = (1f - HearthOut) * d;
                    }
                }
            }
            e.FlameOff = (half3)off;
        }

        readonly object roomGate = new object();
        RoomLight[] rooms;
        int[] roomStarts, roomFirst;

        void Room(ref LightEmitter e, in ObjectInstance o)
        {
            lock (roomGate)
                if (rooms == null)
                {
                    roomFirst = new int[lib.Objects.Count];
                    for (int d = 1; d < roomFirst.Length; d++) roomFirst[d] = roomFirst[d - 1] + math.max(1, lib.Objects[d - 1].Variants);
                    rooms = Daylight.Templates(lib.Objects, field.Shapes, out roomStarts, out _);
                }
            int key = roomFirst[o.Def] + o.Variant;
            for (int k = roomStarts[key]; k < roomStarts[key + 1]; k++)
            {
                var r = Daylight.Place(rooms[k], o);
                r.Into(e.Position.x, e.Position.y, e.Position.z, out float u, out float v, out float w);
                if (math.abs(u) > r.Hx || math.abs(v) > r.Hy || math.abs(w) > r.Hz) continue;
                e.RoomOff = (half3)(new float3(r.X, r.Y, r.Z) - e.Position);
                e.RoomHalf = (half3)(r.Scale * new float3(r.Hx, r.Hy, r.Hz));
                e.RoomCos = (half)r.Cos;
                e.RoomSin = (half)r.Sin;
                var doors = Daylight.Doors(lib.Objects[o.Def], o.Variant, k - roomStarts[key], rooms[k], u, v, w);
                if (doors.Count > 0) e.DoorA = Door(doors[0], r.Scale);
                if (doors.Count > 1) e.DoorB = Door(doors[1], r.Scale);
                return;
            }
        }

        static half4 Door(in RoomDoor d, float scale) => (half4)(scale * new float4(d.X, d.Z, d.Top, d.HalfW));

        void Shade(List<LightEmitter> lights, float2 lo, float2 hi)
        {
            var near = ListPool.Rent<ObjectInstance>();
            var roofs = ListPool.Rent<Roof>();
            try
            {
                field.RoofsNear(lo.x, lo.y, hi.x, hi.y, near, roofs);
                for (int i = 0; i < lights.Count; i++)
                {
                    var e = lights[i];
                    if (!e.Flame) continue;
                    e.Dark = CaveDark.At(field.EditBins, groundBlob, field.GroundDetail.Sample(e.Position.x, e.Position.z), roofs, e.Position);
                    lights[i] = e;
                }
            }
            finally
            {
                ListPool.Return(near);
                ListPool.Return(roofs);
            }
        }

        void DestroyLights(List<Entity> lights)
        {
            if (lights == null || lights.Count == 0) return;
            var doomed = new NativeList<Entity>(lights.Count, Allocator.Temp);
            foreach (var e in lights) if (EntityManager.Exists(e)) doomed.Add(e);
            if (doomed.Length > 0) EntityManager.DestroyEntity(doomed.AsArray());
            doomed.Dispose();
        }

        struct SortKey : IComparable<SortKey>
        {
            public long Key;
            public int Item;
            public int CompareTo(SortKey o) => Key != o.Key ? Key.CompareTo(o.Key) : Item.CompareTo(o.Item);
        }

        static float RectDistance(float3 cam, float x0, float z0, float size)
        {
            float dx = math.max(0, math.max(x0 - cam.x, cam.x - (x0 + size)));
            float dz = math.max(0, math.max(z0 - cam.z, cam.z - (z0 + size)));
            return math.sqrt(dx * dx + dz * dz);
        }

        void LoadChunks(float3 cam, float maxReach)
        {
            for (int t = chunkTasks.Count - 1; t >= 0; t--)
            {
                var task = chunkTasks[t];
                if (!task.IsCompleted) continue;
                chunkTasks.RemoveAt(t);
                if (task.IsFaulted) { GameStatus.Failure = task.Exception.ToString(); continue; }
                var r = task.Result;
                collectingChunk[r.Chunk] = false;
                bool again = loaded[r.Chunk];
                if (again) recollectMaxMs = math.max(recollectMaxMs, r.Ms);
                else firstMaxMs = math.max(firstMaxMs, r.Ms);
                if (blockedSince[r.Chunk] >= 0f)
                {
                    if (blockedFrame[r.Chunk] >= UnityEngine.Time.frameCount - 1) partsWaitMax = math.max(partsWaitMax, (UnityEngine.Time.realtimeSinceStartup - blockedSince[r.Chunk]) * 1000f);
                    blockedSince[r.Chunk] = -1f;
                }
                if (again)
                {
                    DropParts(r.Chunk);
                    recollects++;
                }
                chunkParts[r.Chunk] = r.Parts;
                chunkObjects[r.Chunk] = r.Objects;
                chunkKeys[r.Chunk] = r.Keys;
                chunkRanges[r.Chunk] = r.Ranges;
                heldBase[r.Chunk] = r.Base;
                fineAt[r.Chunk] = r.At;
                partsHeld += r.Parts.Length;
                objectsHeld += r.Objects.Length;
                peakParts = math.max(peakParts, partsHeld);
                if (again) continue;
                loaded[r.Chunk] = true;
                if (r.Lights != null)
                {
                    var made = new List<Entity>(r.Lights.Count);
                    if (!lightArchetype.Valid) lightArchetype = EntityManager.CreateArchetype(typeof(LightEmitter));
                    var batch = EntityManager.CreateEntity(lightArchetype, r.Lights.Count, Allocator.Temp);
                    for (int i = 0; i < batch.Length; i++)
                    {
                        EntityManager.SetComponentData(batch[i], r.Lights[i]);
                        made.Add(batch[i]);
                    }
                    batch.Dispose();
                    chunkLights[r.Chunk] = made;
                }
                chunksLoaded++;
                chunksHeld++;
                peakChunks = math.max(peakChunks, chunksHeld);
            }
            float q = math.max(reachQuality, 1e-3f), ring = maxReach + span;
            foreach (int c in unloads)
            {
                if (!loaded[c] || collectingChunk[c]) continue;
                DropParts(c);
                DestroyLights(chunkLights[c]);
                chunkLights[c] = null;
                loaded[c] = false;
                chunksHeld--;
                chunksUnloaded++;
            }
            unloads.Clear();
            int free = Collectors - chunkTasks.Count;
            bool unserved = pickBest.Length > math.max(0, free);
            if (free > 0)
            {
                for (int i = 0; i < free; i++)
                {
                    int pick = i < pickBest.Length ? pickBest[i].Item : i - pickBest.Length < pickShrink.Length ? pickShrink[i - pickBest.Length].Item : -1;
                    if (pick < 0) break;
                    if (collectingChunk[pick]) continue;
                    collectingChunk[pick] = true;
                    float minBase = Need(RectDistance(cam, (pick % across) * span, (pick / across) * span, span), q);
                    chunkTasks.Add(StartCollect(pick, minBase, !loaded[pick], new FineEye(cam.x, cam.z, q)));
                }
            }
            pickBest.Clear();
            pickShrink.Clear();
            why = (chunkTasks.Count > 0 ? 1 : 0) | (unserved ? 2 : 0);
            Pending = 0;
            scanQ = q;
            scanRing = ring;
            TrimField(cam, ring * UnloadReach, (field.FineReach * q + field.FineSlack) * UnloadReach);
        }

        Task<int> trimTask;
        float2 trimAt = new float2(float.MaxValue);
        public static int Trimmed;

        void TrimField(float3 cam, float chunkKeep, float fineKeep)
        {
            if (trimTask != null)
            {
                if (!trimTask.IsCompleted) return;
                if (trimTask.IsFaulted) GameStatus.Failure = trimTask.Exception.ToString();
                else Trimmed += trimTask.Result;
                trimTask = null;
            }
            if (math.distance(cam.xz, trimAt) < math.max(0.25f * fineKeep, 1f)) return;
            trimAt = cam.xz;
            var f = field;
            float x = cam.x, z = cam.z;
            trimTask = Workers.Run("object trim", () => f.Trim(x, z, chunkKeep, fineKeep));
        }

        const float ShrinkAt = 2f;

        float scanQ, scanRing;

        JobHandle ScanChunks(float3 cam) => new ChunkScanJob
        {
            Cam = cam, Q = scanQ, Ring = scanRing, Span = span, Across = across, FineReach = field.FineReach,
            Loaded = loaded, Collecting = collectingChunk, FineAt = fineAt, BaseReach = baseReachNative, Held = heldBase, Best = pickBest, Shrink = pickShrink, Unload = unloads,
        }.Schedule();

        [BurstCompile]
        struct ChunkScanJob : IJob
        {
            public float3 Cam;
            public float Q, Ring, Span, FineReach;
            public int Across;
            [ReadOnly] public NativeArray<bool> Loaded, Collecting;
            [ReadOnly] public NativeArray<FineEye> FineAt;
            [ReadOnly] public NativeArray<float> BaseReach;
            public NativeArray<float> Held;
            public NativeList<SortKey> Best, Shrink;
            public NativeList<int> Unload;

            public void Execute()
            {
                for (int c = 0; c < Loaded.Length; c++)
                {
                    if (Collecting[c]) continue;
                    float d = RectDistance(Cam, (c % Across) * Span, (c / Across) * Span, Span);
                    var key = new SortKey { Key = math.asint(d), Item = c };
                    if (!Loaded[c])
                    {
                        if (d < Ring) Best.Add(key);
                        continue;
                    }
                    if (d > Ring * UnloadReach) { Unload.Add(c); continue; }
                    float want = math.max(0f, d - Span) / (Q * UnloadReach), held = Held[c];
                    bool grows = math.max(0f, d - Span) / Q < held;
                    if ((grows || want > held * ShrinkAt) && Same(held, want)) held = Held[c] = want;
                    grows = math.max(0f, d - Span) / Q < held;
                    bool stale = held <= FineReach && FineAt[c].Stale(new FineEye(Cam.x, Cam.z, Q), FineReach);
                    if (grows || stale) { if (d < Ring) Best.Add(key); }
                    else if (want > held * ShrinkAt) Shrink.Add(key);
                }
                Best.Sort();
                Shrink.Sort();
            }

            bool Same(float a, float b)
            {
                float lo = math.min(a, b), hi = math.max(a, b);
                for (int i = 0; i < BaseReach.Length; i++) if (BaseReach[i] >= lo && BaseReach[i] < hi) return false;
                return true;
            }
        }

        float Need(float dist, float q) => math.max(0f, dist - span) / (q * UnloadReach);

        void DropParts(int c)
        {
            partsHeld -= chunkParts[c].Length;
            objectsHeld -= chunkObjects[c].Length;
            chunkParts[c].Dispose();
            chunkObjects[c].Dispose();
            chunkKeys[c].Dispose();
            chunkRanges[c].Dispose();
        }

        Task<ChunkParts> StartCollect(int c, float minBase, bool lights, FineEye at) => Workers.Run("object chunk", () => Collect(c, minBase, lights, at));

        public const float StreamMs = 2.5f;

        static float Since(long t0) => (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000f / System.Diagnostics.Stopwatch.Frequency;

        void Despawn(ref FrameBudget budget, long t0)
        {
            var doomed = new NativeList<Entity>(Allocator.Temp);
            foreach (long key in doomedKeys)
            {
                if (!spawned.Contains(key)) continue;
                int d = classes.Def[(int)(key >> 40)];
                if ((budget.Spent > 0 && Since(t0) > StreamMs) || !budget.TakeEntities(tileEntities.CountValuesForKey(key) + (instances?.Count(key) ?? 0))) { Pending = 1; why |= 4; break; }
                int count = doomed.Length;
                if (tileEntities.TryGetFirstValue(key, out var e, out var it))
                    do doomed.Add(e); while (tileEntities.TryGetNextValue(out e, ref it));
                count = doomed.Length - count;
                tileEntities.Remove(key);
                spawned.Remove(key);
                liveByDef[d] -= count + (instances?.Kill(key) ?? 0);
            }
            if (doomed.Length > 0) EntityManager.DestroyEntity(doomed.AsArray());
            liveEntities -= doomed.Length;
            doomed.Dispose();
        }

        int Spawn(ref FrameBudget budget, long t0)
        {
            int waiting = 0, frame = UnityEngine.Time.frameCount;
            farBlocked = 0;
            float nearReady = field.FineReach * math.max(reachQuality, 1e-3f) + field.FineSlack;
            float now = UnityEngine.Time.realtimeSinceStartup;
            bool watch = settled && !GameStatus.AfterTool;
            writes = new NativeList<SpawnWrite>(256, Allocator.TempJob);
            for (int i = 0; i < wantKeys.Length; i++)
            {
                long key = wantKeys[i];
                if (spawned.Contains(key)) continue;
                int k = (int)(key >> 40), tx = (int)((key >> 20) & 0xFFFFF), tz = (int)(key & 0xFFFFF);
                float t = tile[k];
                int c = math.min(across - 1, (int)((tz + 0.5f) * t / span)) * across + math.min(across - 1, (int)((tx + 0.5f) * t / span));
                if (!loaded[c] || baseReach[k] < heldBase[c] || field.Fine(classes.Def[k]) && !field.FineHeld(fineAt[c], k, tx * t, tz * t, t))
                {
                    waiting++;
                    why |= 8;
                    if (RectDistance(lastPos, tx * t, tz * t, t) > nearReady) farBlocked++;
                    if (watch && blockedFrame[c] != frame)
                    {
                        if (blockedSince[c] < 0f || blockedFrame[c] < frame - 1) blockedSince[c] = now;
                        blockedFrame[c] = frame;
                    }
                    continue;
                }
                int at = chunkKeys[c].BinarySearch(key);
                if (at < 0) { spawned.Add(key); continue; }
                var range = new int3(chunkRanges[c][at], c);
                if (pickKeys.Count > 0 && Since(t0) > StreamMs) { waiting++; why |= 32; continue; }
                if (!budget.TakeEntities(range.y)) { waiting++; why |= 16; continue; }
                pickKeys.Add(key);
                pickRanges.Add(range);
            }
            if (pickKeys.Count > 0) SpawnPicked();
            if (writes.Length > 0)
                Dependency = new SpawnJob
                {
                    Writes = writes.AsArray(), Ids = meshIdsNative, Bounds = boundsNative, DefParts = defPartsNative, ColorBase = colorNative, LeafBase = leafNative, Shadows = shadowNative,
                    Material = materialId, Foliage = foliageMaterialId, Structure = structureMaterialId,
                    Ltw = GetComponentLookup<LocalToWorld>(), Rb = GetComponentLookup<RenderBounds>(), Mmi = GetComponentLookup<MaterialMeshInfo>(),
                    Color = GetComponentLookup<ObjectColor>(), Fade = GetComponentLookup<ObjectFade>(), Leaf = GetComponentLookup<ObjectLeaf>(), Lod = GetComponentLookup<ObjectLod>(), State = GetComponentLookup<ObjectLodState>(),
                }.Schedule(writes.Length, 64, Dependency);
            writes.Dispose(Dependency);
            return waiting;
        }

        void SpawnPicked()
        {
            var counts = groupCounts;
            System.Array.Clear(counts, 0, 4);
            System.Array.Clear(groupAt, 0, 4);
            for (int t = 0; t < pickKeys.Count; t++)
            {
                var range = pickRanges[t];
                if (Instanced(pickKeys[t])) continue;
                var objects = chunkObjects[range.z];
                var parts = chunkParts[range.z];
                for (int k = 0; k < range.y; k++)
                {
                    uint item = parts[range.x + k];
                    var o = objects[(int)(item >> 8)];
                    if (!Hidden(o.Id) && !KindHidden(o.Def)) counts[Group(meshBase[o.Def][(int)(item & 255)] + o.Variant)]++;
                }
            }
            var prefabs = groupPrefabs;
            prefabs[0] = flatPrefab; prefabs[1] = castPrefab; prefabs[2] = flatFoliagePrefab; prefabs[3] = castFoliagePrefab;
            var made = groupMade;
            for (int g = 0; g < 4; g++) made[g] = EntityManager.Instantiate(prefabs[g], counts[g], Allocator.Temp);
            var at = groupAt;
            for (int t = 0; t < pickKeys.Count; t++)
            {
                long key = pickKeys[t];
                var range = pickRanges[t];
                var objects = chunkObjects[range.z];
                var parts = chunkParts[range.z];
                int shown = 0;
                if (Instanced(key))
                {
                    for (int k = 0; k < range.y; k++)
                    {
                        uint item = parts[range.x + k];
                        var s = objects[(int)(item >> 8)];
                        if (Hidden(s.Id)) continue;
                        instances.Add(key, s, partBase[s.Def] + (int)(item & 255));
                        liveByDef[s.Def]++;
                    }
                    spawned.Add(key);
                    continue;
                }
                for (int k = 0; k < range.y; k++)
                {
                    uint item = parts[range.x + k];
                    var s = objects[(int)(item >> 8)];
                    if (Hidden(s.Id) || KindHidden(s.Def)) continue;
                    shown++;
                    int p = (int)(item & 255);
                    int mesh = meshBase[s.Def][p] + s.Variant, group = Group(mesh);
                    var e = made[group][at[group]++];
                    writes.Add(new SpawnWrite { E = e, S = s, Part = partBase[s.Def] + p, Foliage = group >= 2, Structure = structureMesh[mesh] });
                    tileEntities.Add(key, e);
                    liveByDef[s.Def]++;
                }
                spawned.Add(key);
                liveEntities += shown;
            }
            foreach (var arr in made) arr.Dispose();
            pickKeys.Clear();
            pickRanges.Clear();
        }

        JobHandle Scan(float3 cam) => new ScanJob
        {
            Cam = cam, WorldM = worldM, Despawn = DespawnReach, Tile = tileNative, Reach = reachNative, Spawned = spawned, Doomed = doomedKeys, Want = wantKeys,
        }.Schedule();

        [BurstCompile]
        struct ScanJob : IJob
        {
            public float3 Cam;
            public float WorldM, Despawn;
            [ReadOnly] public NativeArray<float> Tile, Reach;
            [ReadOnly] public NativeParallelHashSet<long> Spawned;
            public NativeList<long> Doomed, Want;

            public void Execute()
            {
                Doomed.Clear();
                Want.Clear();
                foreach (long key in Spawned)
                {
                    int d = (int)(key >> 40), tx = (int)((key >> 20) & 0xFFFFF), tz = (int)(key & 0xFFFFF);
                    if (RectDistance(Cam, tx * Tile[d], tz * Tile[d], Tile[d]) > Reach[d] * Despawn) Doomed.Add(key);
                }
                for (int d = 0; d < Tile.Length; d++)
                {
                    float t = Tile[d], r = Reach[d];
                    int tiles = (int)math.ceil(WorldM / t);
                    int x0 = math.max(0, (int)((Cam.x - r) / t)), x1 = math.min(tiles - 1, (int)((Cam.x + r) / t));
                    int z0 = math.max(0, (int)((Cam.z - r) / t)), z1 = math.min(tiles - 1, (int)((Cam.z + r) / t));
                    for (int tz = z0; tz <= z1; tz++)
                        for (int tx = x0; tx <= x1; tx++)
                        {
                            if (RectDistance(Cam, tx * t, tz * t, t) > r) continue;
                            long key = Key(d, tx, tz);
                            if (!Spawned.Contains(key)) Want.Add(key);
                        }
                }
                Want.Sort(new NearFirst { Cam = Cam, Tile = Tile });
            }
        }

        struct NearFirst : IComparer<long>
        {
            public float3 Cam;
            [ReadOnly] public NativeArray<float> Tile;

            float Distance(long key)
            {
                int d = (int)(key >> 40), tx = (int)((key >> 20) & 0xFFFFF), tz = (int)(key & 0xFFFFF);
                return RectDistance(Cam, tx * Tile[d], tz * Tile[d], Tile[d]);
            }

            public int Compare(long a, long b)
            {
                int c = Distance(a).CompareTo(Distance(b));
                return c != 0 ? c : a.CompareTo(b);
            }
        }

        struct SpawnWrite
        {
            public Entity E;
            public ObjectSpawn S;
            public int Part;
            public bool Foliage, Structure;
        }

        [BurstCompile]
        struct SpawnJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<SpawnWrite> Writes;
            [ReadOnly] public NativeArray<BatchMeshID> Ids;
            [ReadOnly] public NativeArray<AABB> Bounds;
            [ReadOnly] public NativeArray<ObjectDefPart> DefParts;
            [ReadOnly] public NativeArray<float4> ColorBase, LeafBase;
            [ReadOnly] public NativeArray<bool> Shadows;
            public BatchMaterialID Material, Foliage, Structure;
            [NativeDisableParallelForRestriction] public ComponentLookup<LocalToWorld> Ltw;
            [NativeDisableParallelForRestriction] public ComponentLookup<RenderBounds> Rb;
            [NativeDisableParallelForRestriction] public ComponentLookup<MaterialMeshInfo> Mmi;
            [NativeDisableParallelForRestriction] public ComponentLookup<ObjectColor> Color;
            [NativeDisableParallelForRestriction] public ComponentLookup<ObjectFade> Fade;
            [NativeDisableParallelForRestriction] public ComponentLookup<ObjectLeaf> Leaf;
            [NativeDisableParallelForRestriction] public ComponentLookup<ObjectLod> Lod;
            [NativeDisableParallelForRestriction] public ComponentLookup<ObjectLodState> State;

            public void Execute(int i)
            {
                var w = Writes[i];
                var s = w.S;
                var dp = DefParts[w.Part];
                int mesh = dp.Mesh + s.Variant, m = mesh * Stride;
                bool shadow = Shadows[mesh];
                var c = ColorBase[mesh];
                var scale = dp.Scale * s.Size;
                float ground = dp.Ground == GroundDungeon ? s.P.y + Structures.DungeonFloorY : dp.Ground == GroundField ? s.Field : s.Ground;
                var ltw = math.mul(float4x4.TRS(s.P, s.Q, new float3(1)), float4x4.TRS(dp.Offset * s.Size, quaternion.identity, scale));
                Ltw[w.E] = new LocalToWorld { Value = ltw };
                Rb[w.E] = new RenderBounds { Value = Bounds[mesh] };
                Mmi[w.E] = new MaterialMeshInfo(w.Foliage ? Foliage : w.Structure ? Structure : Material, Ids[m]);
                Color[w.E] = new ObjectColor { Value = new float4(Toned(c, s.Variant, s.Size, s.P.x), w.Structure ? SiteAlpha(c.w, s.Site) : c.w) };
                Fade[w.E] = new ObjectFade { Value = new float4(1, ObjectFade.Pack(shadow ? 1 : 0, s.Road), ground, ObjectFade.Contact(s.Contact, ltw, Bounds[mesh], ground)) };
                if (w.Foliage)
                {
                    var l = LeafBase[mesh];
                    float leafTint = 0.88f + 0.24f * math.frac(s.Variant * 0.381966f + s.P.z * 0.0171f + s.Size * 1.3f);
                    float hue = 2f * math.frac(s.Variant * 0.7548777f + s.P.x * 0.0093f + s.P.z * 0.0061f) - 1f;
                    Leaf[w.E] = new ObjectLeaf { Value = new float4(l.xyz * leafTint * (1f + hue * new float3(0.16f, 0.06f, -0.13f)), l.w) };
                }
                Lod[w.E] = new ObjectLod { Mesh = mesh, Def = s.Def, Radius = 0.5f * dp.Longest * s.Size };
                State[w.E] = default;
            }
        }

        int Group(int mesh) => (shadowMesh[mesh] ? 1 : 0) + (foliageMaterial != null && foliageMesh[mesh] ? 2 : 0);

        bool Warm()
        {
            if (material == null)
            {
                material = new Material(Shader.Find("Stabby/Object")) { name = "Stabby objects", enableInstancing = true };
                if (GraphicsSwitches.ObjectsLast)
                {
                    material.renderQueue = (int)RenderQueue.AlphaTest;
                    Debug.Log("Objects draw after the ground");
                }
                structureMaterial = new Material(material) { name = "Stabby structures" };
                structureMaterial.SetFloat("_ShadowCull", (float)CullMode.Off);
                structureMaterial.SetFloat("_ShadowNormal", 0f);
                structureMaterial.SetFloat("_ShadowDepth", 0.5f);
                return false;
            }
            if (materialId == BatchMaterialID.Null)
            {
                var graphics = World.GetExistingSystemManaged<EntitiesGraphicsSystem>();
                materialId = graphics.RegisterMaterial(material);
                structureMaterialId = graphics.RegisterMaterial(structureMaterial);
                return false;
            }
            return true;
        }

        protected override void OnUpdate()
        {
            if (!JobPoll.Done(scan) || !JobPoll.Done(chunkScan)) { PendingWhy |= 64; return; }
            DespawnHidden();
            if (meshShapes == null && !StartMeshes()) { PendingWhy = 128; return; }
            if (!Warm()) { PendingWhy = 128; return; }
            if (field == null && !Prepare()) { PendingWhy = 128; return; }
            using (RegisterMarker.Auto()) if (!Register()) return;
            var cam = Camera.main;
            if (cam == null) return;
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            DetailView view;
            using (ViewMarker.Auto()) view = DetailView.Refresh(cam);
            float3 pos = view.Camera;
            if (view.Quality != reachQuality)
            {
                reachQuality = view.Quality;
                for (int d = 0; d < reach.Length; d++) reachNative[d] = reach[d] = baseReach[d] * reachQuality;
                scanned = false;
            }
            float maxReach = 0;
            foreach (float r in reach) maxReach = math.max(maxReach, r);
            if (!scanned) { Pending = 1; PendingWhy = 256; scanAt = pos; scan = Scan(pos); scanned = true; return; }
            if (math.distance(pos, lastPos) > span) settled = false;
            lastPos = pos;
            using (LoadMarker.Auto()) LoadChunks(pos, maxReach);
            long tDespawn = System.Diagnostics.Stopwatch.GetTimestamp();
            int liveBefore = liveEntities;
            var budget = new FrameBudget(SpawnBudget);
            using (DespawnMarker.Auto()) Despawn(ref budget, t0);
            LastDespawnMs = Since(tDespawn);
            LastDespawned = liveBefore - liveEntities;
            long tSpawn = System.Diagnostics.Stopwatch.GetTimestamp();
            int waiting;
            using (SpawnMarker.Auto()) waiting = Spawn(ref budget, t0);
            LastSpawnMs = Since(tSpawn);
            if (waiting > farBlocked) Pending = 1;
            if (instances != null)
            {
                using (InstancesMarker.Auto()) instances.Update(view, field.FineReach * math.max(reachQuality, 1e-3f) + field.FineSlack);
                LiveInstances = instances.Live;
                InstanceDraws = instances.Draws;
                InstancesVisible = instances.Visible;
                InstanceUploadPeak = instances.PeakUploadBytes;
                if (instances.Backlog) { Pending = 1; why |= 4096; }
            }
            if (waiting == 0 && GameStatus.TerrainBuilt) settled = true;
            if (Pending == 0) { readyAt = scanAt; readyFrame = UnityEngine.Time.frameCount; }
            if (waiting == 0 && (instances == null || instances.Whole)) { settledAt = instances?.ShownAt ?? scanAt; settledFrame = UnityEngine.Time.frameCount; }
            PendingWhy = why;
            scanAt = pos;
            scan = Scan(pos);
            if (scanRing > 0) chunkScan = ScanChunks(pos);
            scanned = true;
            LiveEntities = liveEntities;
            PartsHeld = partsHeld;
            ObjectsHeld = objectsHeld;
            Recollects = recollects;
            FirstCollectMaxMs = firstMaxMs;
            RecollectMaxMs = recollectMaxMs;
            PartsWaitMaxMs = partsWaitMax;
            ChunksHeld = chunksHeld;
            ChunksUnloaded = chunksUnloaded;
            liveByDefShared = liveByDef;
            libShared = lib;
            LastMs = Since(t0);
            if (GameStatus.TerrainBuilt && !GameStatus.AfterTool) worstUpdate = math.max(worstUpdate, LastMs);
            SizeImpostors(cam, view);
            if (!GameStatus.Live.ContainsKey("~objects view")) GameStatus.Live["~objects view"] = Status;
        }

        string Status() => $"objects: {liveEntities} entities, {instances?.Live ?? 0} instances in {spawned.Count()} tiles, {meshes.Length} meshes; chunks {chunksHeld} held (peak {peakChunks}), {chunksLoaded} loaded, {chunksUnloaded} unloaded; parts {partsHeld} held (peak {peakParts}) in {objectsHeld} objects, {PartBytes / (1024 * 1024)} MB, {recollects} re-collects, slowest first collect {firstMaxMs:F0} ms, slowest re-collect {recollectMaxMs:F0} ms, worst wait for parts in view {partsWaitMax:F0} ms; worst view update after terrain built {worstUpdate:F1} ms; road codes {roadsLooked} looked up, {roadsSkipped} skipped, {roadsCoded} on a road; impostors {impSlots} with {ImpGrid * ImpGrid} views of {impPixels} px each, {impCapped} of them capped by the {ImpAtlas} px atlas, {impBytes / 1048576f:F1} MB and {impDepth / 1048576f:F1} MB of depth while baking, {impBakes} bakes, last {impMs:F1} ms";
    }

    [BurstCompile]
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(ObjectViewSystem))]
    public partial struct ObjectLodSystem : ISystem
    {
        EntityQuery query;
        ComponentTypeHandle<LocalToWorld> ltw;
        ComponentTypeHandle<ObjectLod> lod;
        ComponentTypeHandle<ObjectLodChunk> cache;
        ComponentTypeHandle<ObjectLodState> stateRead, stateWrite;
        ComponentTypeHandle<MaterialMeshInfo> mmiRead, mmiWrite;
        ComponentTypeHandle<ObjectFade> fadeRead, fadeWrite;
        ComponentTypeHandle<ObjectLeaf> leafRead, leafWrite;
        ComponentTypeHandle<ObjectImp> impRead, impWrite;
        ComponentTypeHandle<ObjectThin> thinRead, thinWrite;
        DetailView last;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            query = new EntityQueryBuilder(Allocator.Temp).WithAll<LocalToWorld, ObjectLod, ObjectFade>().WithAllRW<ObjectLodState>().WithAllChunkComponentRW<ObjectLodChunk>().WithNone<Prefab>().WithOptions(EntityQueryOptions.IncludePrefab).Build(ref state);
            state.RequireForUpdate(query);
            state.RequireForUpdate<ObjectLodTables>();
            ltw = state.GetComponentTypeHandle<LocalToWorld>(true);
            lod = state.GetComponentTypeHandle<ObjectLod>(true);
            cache = state.GetComponentTypeHandle<ObjectLodChunk>();
            stateRead = state.GetComponentTypeHandle<ObjectLodState>(true);
            stateWrite = state.GetComponentTypeHandle<ObjectLodState>();
            mmiRead = state.GetComponentTypeHandle<MaterialMeshInfo>(true);
            mmiWrite = state.GetComponentTypeHandle<MaterialMeshInfo>();
            fadeRead = state.GetComponentTypeHandle<ObjectFade>(true);
            fadeWrite = state.GetComponentTypeHandle<ObjectFade>();
            leafRead = state.GetComponentTypeHandle<ObjectLeaf>(true);
            leafWrite = state.GetComponentTypeHandle<ObjectLeaf>();
            impRead = state.GetComponentTypeHandle<ObjectImp>(true);
            impWrite = state.GetComponentTypeHandle<ObjectImp>();
            thinRead = state.GetComponentTypeHandle<ObjectThin>(true);
            thinWrite = state.GetComponentTypeHandle<ObjectThin>();
        }

        internal static bool Same(in DetailView a, in DetailView b)
        {
            var x = a.Shadows;
            var y = b.Shadows;
            return a.PixelsPerMetre == b.PixelsPerMetre && a.Quality == b.Quality && a.Impostor == b.Impostor && a.SmallShadow == b.SmallShadow
                && x.Count == y.Count && x.Range == y.Range && x.Far0 == y.Far0 && x.Far1 == y.Far1 && x.Far2 == y.Far2
                && x.Texel0 == y.Texel0 && x.Texel1 == y.Texel1 && x.Texel2 == y.Texel2 && x.Texel3 == y.Texel3 && x.Texels == y.Texels;
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var view = DetailView.Current;
            if (view.PixelsPerMetre <= 0) return;
            bool full = !Same(view, last);
            last = view;
            ltw.Update(ref state);
            lod.Update(ref state);
            cache.Update(ref state);
            stateRead.Update(ref state);
            stateWrite.Update(ref state);
            mmiRead.Update(ref state);
            mmiWrite.Update(ref state);
            fadeRead.Update(ref state);
            fadeWrite.Update(ref state);
            leafRead.Update(ref state);
            leafWrite.Update(ref state);
            impRead.Update(ref state);
            impWrite.Update(ref state);
            thinRead.Update(ref state);
            thinWrite.Update(ref state);
            var t = SystemAPI.GetSingleton<ObjectLodTables>();
            state.Dependency = new LodJob
            {
                View = view, Full = full, Since = state.LastSystemVersion, Defs = t.Defs, Ids = t.Ids, Slots = t.Slots, Shadows = t.Shadows,
                Ltw = ltw, Lod = lod, Cache = cache, StateRead = stateRead, State = stateWrite, MmiRead = mmiRead, Mmi = mmiWrite,
                FadeRead = fadeRead, Fade = fadeWrite, LeafRead = leafRead, Leaf = leafWrite, ImpRead = impRead, Imp = impWrite, ThinRead = thinRead, Thin = thinWrite,
            }.ScheduleParallel(query, state.Dependency);
        }

        [BurstCompile]
        struct LodJob : IJobChunk
        {
            public DetailView View;
            public bool Full;
            public uint Since;
            [ReadOnly] public NativeArray<ObjectDefLod> Defs;
            [ReadOnly] public NativeArray<BatchMeshID> Ids;
            [ReadOnly] public NativeArray<int> Slots;
            [ReadOnly] public NativeArray<bool> Shadows;
            [ReadOnly] public ComponentTypeHandle<LocalToWorld> Ltw;
            [ReadOnly] public ComponentTypeHandle<ObjectLod> Lod;
            public ComponentTypeHandle<ObjectLodChunk> Cache;
            [ReadOnly, NativeDisableContainerSafetyRestriction] public ComponentTypeHandle<ObjectLodState> StateRead;
            public ComponentTypeHandle<ObjectLodState> State;
            [ReadOnly, NativeDisableContainerSafetyRestriction] public ComponentTypeHandle<MaterialMeshInfo> MmiRead;
            public ComponentTypeHandle<MaterialMeshInfo> Mmi;
            [ReadOnly, NativeDisableContainerSafetyRestriction] public ComponentTypeHandle<ObjectFade> FadeRead;
            public ComponentTypeHandle<ObjectFade> Fade;
            [ReadOnly, NativeDisableContainerSafetyRestriction] public ComponentTypeHandle<ObjectLeaf> LeafRead;
            public ComponentTypeHandle<ObjectLeaf> Leaf;
            [ReadOnly, NativeDisableContainerSafetyRestriction] public ComponentTypeHandle<ObjectImp> ImpRead;
            public ComponentTypeHandle<ObjectImp> Imp;
            [ReadOnly, NativeDisableContainerSafetyRestriction] public ComponentTypeHandle<ObjectThin> ThinRead;
            public ComponentTypeHandle<ObjectThin> Thin;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                var c = chunk.GetChunkComponentData(ref Cache);
                if (!Full && c.Slack > 0 && math.distance(View.Camera, c.Camera) < c.Slack && !chunk.DidOrderChange(Since)
                    && !chunk.DidChange(ref Ltw, Since) && !chunk.DidChange(ref Lod, Since)) return;
                var ltws = chunk.GetNativeArray(ref Ltw);
                var lods = chunk.GetNativeArray(ref Lod);
                var states = chunk.GetNativeArray(ref StateRead);
                var meshes = chunk.GetNativeArray(ref MmiRead);
                var fades = chunk.GetNativeArray(ref FadeRead);
                bool foliage = chunk.Has(ref LeafRead), hasImp = chunk.Has(ref ImpRead), hasThin = chunk.Has(ref ThinRead);
                var leaves = foliage ? chunk.GetNativeArray(ref LeafRead) : default;
                var imps = hasImp ? chunk.GetNativeArray(ref ImpRead) : default;
                var thins = hasThin ? chunk.GetNativeArray(ref ThinRead) : default;
                NativeArray<ObjectLodState> stateOut = default;
                NativeArray<MaterialMeshInfo> meshOut = default;
                NativeArray<ObjectFade> fadeOut = default;
                NativeArray<ObjectLeaf> leafOut = default;
                NativeArray<ObjectImp> impOut = default;
                NativeArray<ObjectThin> thinOut = default;
                float slack = Detail.Never;
                for (int i = 0; i < chunk.Count; i++)
                {
                    var o = lods[i];
                    var k = Defs[o.Def];
                    int m = o.Mesh * ObjectViewSystem.Stride;
                    var prev = states[i].Decision;
                    var r = ObjectLodEval.Evaluate(View, k, Shadows[o.Mesh], Slots[o.Mesh], foliage, hasThin, o.Radius, ltws[i].Value.c3.xyz, prev);
                    if (r.Decision.Bits != prev.Bits)
                    {
                        if (!stateOut.IsCreated) stateOut = chunk.GetNativeArray(ref State);
                        stateOut[i] = new ObjectLodState { Decision = r.Decision };
                    }
                    r.On &= Ids[m + r.Offset] != BatchMeshID.Null;
                    if (chunk.IsComponentEnabled(ref MmiRead, i) != r.On) chunk.SetComponentEnabled(ref Mmi, i, r.On);
                    if (r.On)
                    {
                        var id = Ids[m + r.Offset];
                        if (r.HasImp && imps[i].Value != r.Imp)
                        {
                            if (!impOut.IsCreated) impOut = chunk.GetNativeArray(ref Imp);
                            impOut[i] = new ObjectImp { Value = r.Imp };
                        }
                        if (r.HasThin && thins[i].Value != r.Thin)
                        {
                            if (!thinOut.IsCreated) thinOut = chunk.GetNativeArray(ref Thin);
                            thinOut[i] = new ObjectThin { Value = r.Thin };
                        }
                        if (meshes[i].MeshID.value != id.value)
                        {
                            if (!meshOut.IsCreated) meshOut = chunk.GetNativeArray(ref Mmi);
                            var mm = meshes[i];
                            mm.MeshID = id;
                            meshOut[i] = mm;
                        }
                        var old = fades[i].Value;
                        var f = new float4(r.Fade, ObjectFade.Pack(r.Shadow, ObjectFade.Road(old.y)), old.z, old.w);
                        if (math.any(old != f))
                        {
                            if (!fadeOut.IsCreated) fadeOut = chunk.GetNativeArray(ref Fade);
                            fadeOut[i] = new ObjectFade { Value = f };
                        }
                        if (foliage)
                        {
                            var lv = leaves[i].Value;
                            if (lv.w != r.Wind)
                            {
                                lv.w = r.Wind;
                                if (!leafOut.IsCreated) leafOut = chunk.GetNativeArray(ref Leaf);
                                leafOut[i] = new ObjectLeaf { Value = lv };
                            }
                        }
                    }
                    slack = math.min(slack, r.Slack);
                }
                chunk.SetChunkComponentData(ref Cache, new ObjectLodChunk { Camera = View.Camera, Slack = slack });
            }
        }
    }

    public struct ObjectLodOut
    {
        public Detail.Decision Decision;
        public bool On, HasImp, HasThin;
        public int Offset;
        public float Imp, Thin, Fade, Shadow, Wind, Slack;
    }

    public static class ObjectLodEval
    {
        public static ObjectLodOut Evaluate(in DetailView view, in ObjectDefLod k, bool cast, int slot, bool foliage, bool hasThin, float radius, float3 pos, Detail.Decision prev)
        {
            var r = new ObjectLodOut();
            var rule = k.Rule;
            if (!cast) rule.ShadowCascadePixels = rule.ShadowPixels = Detail.Never;
            float q = view.Quality, qc = math.max(q, 0.1f);
            float impostor = foliage && k.Impostor > 0 && slot >= 0 ? k.Impostor : 0;
            float2 thinPx = foliage ? k.Thin : 0;
            float size = 2f * radius, dist = math.distance(pos, view.Camera);
            float px = Detail.ScreenSize(size, dist, view.PixelsPerMetre);
            var d = Detail.Decide(rule, size, dist, view.PixelsPerMetre, q, view.Shadows, prev);
            r.Decision = d;
            var t = rule.Geometry.Scaled(q);
            r.On = px >= t.Far;
            float pxSlack = Detail.PixelSlack(rule, px, q);
            if (r.On)
            {
                int tier = math.min(d.Geometry, 2);
                r.Offset = tier == 0 ? 0 : math.min(tier, k.Lods - 1);
                if (impostor > 0)
                {
                    float b = 0;
                    if (tier == 2)
                    {
                        float ip = impostor * view.Impostor / qc;
                        float y = (1f - Detail.Crossfade(px, ip, 1.5f * ip)) * 16f;
                        b = math.round(y) / 16f;
                        var g = Detail.FadeSlack.Start;
                        g.Add(px, ip, 1.5f * ip);
                        pxSlack = math.min(pxSlack, g.Pixels(y));
                    }
                    if (b >= 1) r.Offset = ObjectViewSystem.Lods;
                    else if (b > 0) r.Offset = ObjectViewSystem.Lods + 1;
                    r.HasImp = true;
                    r.Imp = b;
                }
                if (thinPx.x > 0 && hasThin)
                {
                    float th = 0;
                    if (tier < 2)
                    {
                        float top = (tier == 0 ? thinPx.x : thinPx.y) / qc, from = tier == 0 ? t.Near : t.Mid;
                        float y = (1f - Detail.Crossfade(px, from, top)) * 16f;
                        th = math.round(y) / 16f;
                        var g = Detail.FadeSlack.Start;
                        g.Add(px, from, top);
                        pxSlack = math.min(pxSlack, g.Pixels(y));
                    }
                    r.HasThin = true;
                    r.Thin = th;
                }
                r.Shadow = radius < view.SmallShadow ? 0f : d.Shadow == Detail.ShadowCascade ? 1f : d.Shadow == Detail.ShadowLow ? 0.75f : 0f;
                float fy = Detail.Crossfade(px, t.Far, 1.5f * t.Far) * 16f;
                var fs = Detail.FadeSlack.Start;
                fs.Add(px, t.Far, 1.5f * t.Far);
                pxSlack = math.min(pxSlack, fs.Pixels(fy));
                r.Fade = math.round(fy) / 16f;
                if (foliage)
                {
                    var a = rule.Animation.Scaled(q);
                    var g = Detail.FadeSlack.Start;
                    float sway = 0, flutter = 0;
                    if (d.Animation <= Detail.AnimSway) { sway = Detail.Crossfade(px, a.Far, 1.5f * a.Far); g.Add(px, a.Far, 1.5f * a.Far); }
                    if (d.Animation == Detail.AnimFull) { flutter = Detail.Crossfade(px, a.Near, 1.5f * a.Near); g.Add(px, a.Near, 1.5f * a.Near); }
                    float wy = (sway + flutter) * 16f;
                    pxSlack = math.min(pxSlack, g.Pixels(wy));
                    r.Wind = math.round(wy) / 16f;
                }
            }
            float metres = math.min(Detail.Metres(pxSlack, px, dist), Detail.MapSlack(rule, size, dist, q, view.Shadows));
            r.Slack = Detail.Margin(metres, dist);
            return r;
        }
    }
}
