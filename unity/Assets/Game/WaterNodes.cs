using System;
using System.Collections.Generic;
using Stabby.Viewer;
using Stabby.World;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Entities.Graphics;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stabby.Game
{
    public struct WaterItem : IComparable<WaterItem>
    {
        public int Key, Index;
        public byte Plume, Opaque, Tinted;

        public int CompareTo(WaterItem o) => Key != o.Key ? Key.CompareTo(o.Key) : Plume != o.Plume ? Plume.CompareTo(o.Plume) : Index.CompareTo(o.Index);
    }

    public struct WaterPlume
    {
        public float3 At;
        public float Radius, Interval, Duration, Offset;
        public short Puffs, Strength;

        public bool Column => Interval > 0;
    }

    struct SurfaceHeight : IGroundHeight
    {
        public Ground Ground;

        public float HeightAt(float x, float z) => Ground.Surface(x, z);
    }

    struct LatticeHeights : IGroundHeight
    {
        [ReadOnly] public NativeArray<float> Heights;
        public PoolLattice Lattice;

        public float HeightAt(float x, float z) => Heights[Lattice.HeightNode(x, z)];
    }

    partial class TerrainViewSystem
    {
        const float SteamRadius = 0.55f, SteamRise = 2.2f, ColumnRadius = 0.9f, PlumeDrift = 1.5f, ShoreOvershoot = 0.25f, OpaqueLiquid = 0.5f;
        const int SteamPuffs = 2, FumarolePuffs = 6, JetPuffs = 7, ColumnSteamPuffs = 3, SheetPiece = 0, SteamPiece = 1, WaterKinds = 2, WaterSpareBatch = 16, WaterBuildsKept = 2, VentPuff = 3, ColumnPuff = 4;
        static readonly VertexAttributeDescriptor[] SheetLayout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float16, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float16, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float16, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float16, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord3, VertexAttributeFormat.Float16, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord4, VertexAttributeFormat.Float16, 4),
        };
        static readonly VertexAttributeDescriptor[] SteamLayout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
        };
        const int SheetFloats = 14, SteamFloats = 13;

        sealed class WaterBuild : IDisposable
        {
            public readonly MeshPack Pack = new MeshPack();
            public readonly int SheetAttr, SteamAttr;
            public NativeArray<Bounds> Boxes = new NativeArray<Bounds>(WaterKinds, Allocator.Persistent);

            public WaterBuild()
            {
                SheetAttr = Pack.Layout(SheetLayout);
                SteamAttr = Pack.Layout(SteamLayout);
            }

            public void Dispose()
            {
                Pack.Dispose();
                Boxes.Dispose();
            }
        }

        struct WaterHeld
        {
            public Entity Entity;
            public BatchMeshID Id;
            public Mesh Mesh;
            public long Bytes;
        }

        struct WaterSources
        {
            public PoolRecord[] Pools;
            public ObjectInstance[] Discoveries;
            public ObjectLibrary Library;
            public TerrainViewDef View;
            public bool Steam;
        }

        readonly Dictionary<(int Key, int Kind), WaterHeld> waterHeld = new Dictionary<(int, int), WaterHeld>();
        readonly List<WaterBuild> waterFree = new List<WaterBuild>();
        readonly List<Entity>[] waterSpare = { new List<Entity>(), new List<Entity>() };
        readonly Entity[] waterPrototypes = new Entity[WaterKinds];
        int waterBuilt, waterEvicted;
        long waterBytes;

        static void WaterItems(ref BlobBuilder blob, ref TerrainLookData root, GeneratedWorld world, TerrainDetail detail, in WaterSources from, int[] offset, int[] dim)
        {
            var items = new List<WaterItem>();
            var plumes = new List<WaterPlume>();
            var view = from.View;

            int Key(float x, float z, int level)
            {
                float size = NearField.NodeSize(level);
                int d = dim[level];
                return offset[level] + math.clamp((int)math.floor(z / size), 0, d - 1) * d + math.clamp((int)math.floor(x / size), 0, d - 1);
            }

            void Plume(WaterPlume p)
            {
                float size = TerrainSelectJob.OffscreenScale * p.Radius * (p.Column ? WaterGeometry.ColumnPerRadius : SteamRadius);
                int level = view.HomeLevel(size, p.Column ? view.ColumnFadePixels : view.SteamFadePixels, TerrainTree.Root);
                items.Add(new WaterItem { Key = Key(p.At.x, p.At.z, level), Index = plumes.Count, Plume = 1 });
                plumes.Add(p);
            }

            for (int i = 0; i < from.Pools.Length; i++)
            {
                var p = from.Pools[i];
                if (!p.Dry)
                {
                    var liquid = world.Materials?.Liquids[p.Liquid];
                    items.Add(new WaterItem
                    {
                        Key = Key(p.X, p.Z, view.HomeLevel(2 * p.Edge, view.QuadPixels, TerrainTree.Root)), Index = i,
                        Opaque = (byte)(liquid != null && liquid.Opacity > OpaqueLiquid ? 1 : 0), Tinted = (byte)(p.Liquid != 0 && liquid != null && liquid.GroundTint > 0 ? 1 : 0),
                    });
                }
                if (!from.Steam || p.Steam <= 0) continue;
                var at = new float3(p.X, p.Level, p.Z);
                Plume(new WaterPlume { At = at, Radius = p.Steam, Puffs = (short)(p.Kind == ObjectField.MudPot ? 1 : SteamPuffs) });
                if (p.Kind != ObjectField.Geyser) continue;
                Structures.GeyserCycle(p.Owner, out float interval, out float duration, out float start);
                Plume(new WaterPlume { At = at, Radius = p.Steam, Interval = interval, Duration = duration, Offset = start });
            }
            var vents = new List<float>();
            if (from.Steam && from.Discoveries != null)
                foreach (var o in from.Discoveries)
                {
                    if (from.Library.Objects[o.Def].Placement.Discovery != ObjectField.FumaroleField) continue;
                    ObjectField.FumaroleVentsAt(from.Library, detail, world.Config.CellMeters, o, vents);
                    for (int k = 0; k < vents.Count; k += Structures.FumaroleVentStride)
                        Plume(new WaterPlume { At = new float3(vents[k], vents[k + 1], vents[k + 2]), Radius = vents[k + 3], Puffs = FumarolePuffs, Strength = 1 });
                }
            items.Sort();
            var stored = blob.Allocate(ref root.WaterItems, items.Count);
            for (int i = 0; i < items.Count; i++) stored[i] = items[i];
            var steam = blob.Allocate(ref root.WaterPlumes, plumes.Count);
            for (int i = 0; i < plumes.Count; i++) steam[i] = plumes[i];
        }

        static int WaterFirst(ref BlobArray<WaterItem> items, int key)
        {
            int lo = 0, hi = items.Length;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (items[mid].Key < key) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }

        WaterBuild ScheduleWater(int key, ref JobHandle handle)
        {
            ref var items = ref look.Value.WaterItems;
            int k = WaterFirst(ref items, key);
            if (k == items.Length || items[k].Key != key) return null;
            WaterBuild b;
            if (waterFree.Count == 0) b = new WaterBuild();
            else
            {
                b = waterFree[waterFree.Count - 1];
                waterFree.RemoveAt(waterFree.Count - 1);
            }
            var pack = b.Pack;
            JobHandle h = default;
            for (; k < items.Length && items[k].Key == key && items[k].Plume == 0; k++)
                h = new PoolSheetJob { Ground = ground, Look = look, Item = items[k], Vertices = pack.Vertices, Indices = pack.Wide }.Schedule(h);
            h = new WaterPiecesJob { Look = look, Key = key, First = k, SheetAttr = b.SheetAttr, SteamAttr = b.SteamAttr, Vertices = pack.Vertices, Indices = pack.Wide, Pieces = pack.Pieces, Boxes = b.Boxes }.Schedule(h);
            handle = JobHandle.CombineDependencies(handle, h);
            return b;
        }

        void WaterCost(WaterBuild b, out int vertices, out long bytes, out int made)
        {
            (vertices, bytes, made) = (0, 0, 0);
            if (b == null) return;
            foreach (var p in b.Pack.Pieces)
            {
                vertices += p.VertexCount;
                bytes += MeshPool.Cost(p);
                if (!waterPool.Fits(b.Pack, p)) made++;
            }
        }

        void ApplyWater(int key, WaterBuild b)
        {
            if (b == null) return;
            EvictWater(key);
            for (int i = 0; i < b.Pack.Count; i++)
            {
                var p = b.Pack.Pieces[i];
                var box = b.Boxes[i];
                var mesh = waterPool.Fill(b.Pack, p, box, p.Id == SheetPiece ? "Pool sheets" : "Spring steam");
                var id = graphics.RegisterMesh(mesh);
                var e = WaterEntity(p.Id, id);
                Queue(new TerrainWrite { Entity = e, Kind = 2, Mesh = new MaterialMeshInfo(p.Id == SheetPiece ? waterMaterial : mistMaterial, id), Box = new AABB { Center = box.center, Extents = box.extents } });
                Show(e, true);
                waterHeld[(key, p.Id)] = new WaterHeld { Entity = e, Id = id, Mesh = mesh, Bytes = MeshPool.Cost(p) };
                waterBytes += MeshPool.Cost(p);
                waterBuilt++;
            }
        }

        void RecycleWater(WaterBuild b)
        {
            if (b == null) return;
            if (waterFree.Count >= WaterBuildsKept) { b.Dispose(); return; }
            b.Pack.Vertices.Clear();
            b.Pack.Wide.Clear();
            waterFree.Add(b);
        }

        Entity WaterEntity(int kind, BatchMeshID id)
        {
            var free = waterSpare[kind];
            if (free.Count == 0)
            {
                var em = EntityManager;
                if (waterPrototypes[kind] == Entity.Null)
                {
                    var proto = waterPrototypes[kind] = Spawn(id, default, kind == SheetPiece ? waterMaterial : mistMaterial, kind == SheetPiece ? ShadowCastingMode.Off : ShadowCastingMode.On);
                    em.AddComponent<Prefab>(proto);
                    em.SetComponentEnabled<MaterialMeshInfo>(proto, false);
                }
                using var made = em.Instantiate(waterPrototypes[kind], WaterSpareBatch, Allocator.Temp);
                foreach (var m in made) free.Add(m);
            }
            var e = free[free.Count - 1];
            free.RemoveAt(free.Count - 1);
            return e;
        }

        void EvictWater(int key)
        {
            for (int kind = 0; kind < WaterKinds; kind++)
            {
                if (!waterHeld.TryGetValue((key, kind), out var held)) continue;
                waterHeld.Remove((key, kind));
                Show(held.Entity, false);
                waterSpare[kind].Add(held.Entity);
                graphics.UnregisterMesh(held.Id);
                waterPool.Return(held.Mesh);
                waterBytes -= held.Bytes;
                waterEvicted++;
            }
        }

        string WaterStatus() => $"water nodes: {waterBuilt} pieces built, {waterEvicted} evicted, {waterHeld.Count} held ({waterBytes >> 10} KB), meshes {waterPool.Made} made {waterPool.Reused} reused, index {(look.IsCreated ? look.Value.WaterItems.Length : 0)} items";

        void DisposeWater()
        {
            foreach (var p in pending) p.Water?.Dispose();
            foreach (var b in waterFree) b.Dispose();
            waterFree.Clear();
            waterHeld.Clear();
        }

        [BurstCompile]
        struct PoolSheetJob : IJob
        {
            [ReadOnly] public Ground Ground;
            [ReadOnly] public BlobAssetReference<TerrainLookData> Look;
            public WaterItem Item;
            public NativeList<float> Vertices;
            public NativeList<int> Indices;

            public void Execute()
            {
                ref var g = ref Ground.Blob.Value;
                var p = g.Pools[Item.Index];
                var at = new PoolLattice(p.X, p.Z, p.Reach);
                int nx = at.Nx, nz = at.Nz, n = at.Count;
                var heights = new NativeArray<float>(at.WideNx * at.WideNz, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                at.Heights(new SurfaceHeight { Ground = Ground }, heights.AsSpan());
                var bed = new NativeArray<float>(n, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                at.Surface(new LatticeHeights { Heights = heights, Lattice = at }, new RowEdits { Items = Shapes(ref g, at) }, p.Top, p.Bottom, bed.AsSpan());
                var wet = new NativeArray<bool>(n, Allocator.Temp);
                var stack = new NativeArray<int>(n, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                at.Flood(bed.AsReadOnlySpan(), at.Deep(bed.AsReadOnlySpan(), p.X, p.Z, p.Reach, p.Level), p.Level, wet.AsSpan(), stack.AsSpan(), out _, out _);
                var index = stack;
                for (int k = 0; k < n; k++) index[k] = -1;
                for (int j = 0; j + 1 < nz; j++)
                    for (int i = 0; i + 1 < nx; i++)
                    {
                        int k = j * nx + i;
                        if (!wet[k] && !wet[k + 1] && !wet[k + nx] && !wet[k + nx + 1]) continue;
                        int v00 = Node(p, at, bed, wet, index, g.CellMeters, i, j), v01 = Node(p, at, bed, wet, index, g.CellMeters, i, j + 1);
                        int v10 = Node(p, at, bed, wet, index, g.CellMeters, i + 1, j), v11 = Node(p, at, bed, wet, index, g.CellMeters, i + 1, j + 1);
                        Indices.Add(v00); Indices.Add(v01); Indices.Add(v10);
                        Indices.Add(v10); Indices.Add(v01); Indices.Add(v11);
                    }
            }

            static NativeArray<FeatureEdit> Shapes(ref GroundData g, in PoolLattice at)
            {
                const float pad = ObjectField.PoolSlopeM;
                var ids = new NativeList<int>(32, Allocator.Temp);
                int across = g.EditAcross, x0 = EditGrid.CellOf(at.NodeX(0) - pad, across), x1 = EditGrid.CellOf(at.NodeX(at.Nx - 1) + pad, across);
                int z0 = EditGrid.CellOf(at.NodeZ(0) - pad, across), z1 = EditGrid.CellOf(at.NodeZ(at.Nz - 1) + pad, across);
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                        for (int k = g.EditStart[z * across + x]; k < g.EditStart[z * across + x + 1]; k++) ids.Add(g.EditItems[k]);
                ids.Sort();
                var shapes = new NativeList<FeatureEdit>(ids.Length, Allocator.Temp);
                for (int k = 0; k < ids.Length; k++)
                {
                    if (k > 0 && ids[k] == ids[k - 1]) continue;
                    ref var e = ref g.Edits[ids[k]];
                    if (PoolLattice.Shapes(e) && at.Touches(e)) shapes.Add(e);
                }
                return shapes.AsArray();
            }

            int Node(in PoolRecord p, in PoolLattice at, NativeArray<float> bed, NativeArray<bool> wet, NativeArray<int> index, float cellM, int i, int j)
            {
                int k = j * at.Nx + i;
                if (index[k] >= 0) return index[k];
                float x = at.NodeX(i), z = at.NodeZ(j), rim = 0;
                if (!wet[k])
                {
                    float sx = 0, sz = 0, dry = bed[k];
                    int count = 0;
                    for (int nj = math.max(0, j - 1); nj <= math.min(at.Nz - 1, j + 1); nj++)
                        for (int ni = math.max(0, i - 1); ni <= math.min(at.Nx - 1, i + 1); ni++)
                        {
                            int m = nj * at.Nx + ni;
                            if (!wet[m]) continue;
                            float deep = bed[m], t = dry >= p.Level && dry > deep ? math.min(1f, (p.Level - deep) / (dry - deep) + ShoreOvershoot) : 0.5f, wx = at.NodeX(ni), wz = at.NodeZ(nj);
                            sx += wx + (x - wx) * t;
                            sz += wz + (z - wz) * t;
                            count++;
                        }
                    if (count > 0) { x = sx / count; z = sz / count; }
                    rim = Item.Opaque;
                }
                var tint = Item.Tinted == 0 ? Vector3.zero : GroundColor(Look, cellM, x, z, p.Level);
                int o = Vertices.Length;
                Vertices.ResizeUninitialized(o + SheetFloats);
                var w = Vertices.AsArray().Reinterpret<uint>();
                w[o] = math.asuint(x);
                w[o + 1] = math.asuint(p.Level);
                w[o + 2] = math.asuint(z);
                Halves(w, o + 3, new float4(0.5f, 0.5f, 0, LiquidCodes.Pool));
                w[o + 5] = 0;
                Halves(w, o + 6, new float4(rim, 0, 0, p.Liquid));
                Halves(w, o + 8, new float4(0, 1 + math.max(0, p.Level - bed[k]), 0, 0));
                Halves(w, o + 10, new float4(tint, 0));
                Halves(w, o + 12, 0);
                return index[k] = o / SheetFloats;
            }

            static void Halves(NativeArray<uint> w, int o, float4 v)
            {
                var h = math.f32tof16(v);
                w[o] = h.x | h.y << 16;
                w[o + 1] = h.z | h.w << 16;
            }
        }

        [BurstCompile]
        struct WaterPiecesJob : IJob
        {
            [ReadOnly] public BlobAssetReference<TerrainLookData> Look;
            public int Key, First, SheetAttr, SteamAttr;
            public NativeList<float> Vertices;
            public NativeList<int> Indices;
            public NativeList<MeshPiece> Pieces;
            public NativeArray<Bounds> Boxes;

            public void Execute()
            {
                Pieces.Clear();
                if (Indices.Length > 0)
                    Add(new MeshPiece { Id = SheetPiece, VertexCount = Vertices.Length / SheetFloats, Floats = SheetFloats, IndexCount = Indices.Length, Attr = SheetAttr, AttrCount = SteamAttr - SheetAttr, Wide = true }, 0);
                int v0 = Vertices.Length, i0 = Indices.Length;
                float pad = WaterGeometry.MistPad;
                ref var look = ref Look.Value;
                for (int k = First; k < look.WaterItems.Length && look.WaterItems[k].Key == Key; k++)
                {
                    var p = look.WaterPlumes[look.WaterItems[k].Index];
                    float seed = Repeat(p.At.x * 0.0137f + p.At.z * 0.0291f), height = p.Radius * (p.Column ? WaterGeometry.ColumnPerRadius : SteamRise);
                    pad = math.max(pad, PlumeDrift * height);
                    if (p.Column)
                        for (int m = 0; m < JetPuffs + ColumnSteamPuffs; m++)
                            Puff(v0, p.At, new float4(p.Duration / p.Interval, p.Offset / p.Interval, m < JetPuffs ? 0 : 1, Repeat(seed + (m < JetPuffs ? (float)m / JetPuffs : m * WaterGeometry.MistPhase))), new float2(ColumnRadius * p.Radius, height), ColumnPuff, p.Interval);
                    else
                        for (int m = 0; m < p.Puffs; m++)
                            Puff(v0, p.At, new float4(1, 0.5f, p.Strength, Repeat(seed + m * WaterGeometry.MistPhase)), new float2(SteamRadius * p.Radius, height), VentPuff, 0);
                }
                if (Indices.Length > i0)
                    Add(new MeshPiece { Id = SteamPiece, Vertex = v0, VertexCount = (Vertices.Length - v0) / SteamFloats, Floats = SteamFloats, Index = i0, IndexCount = Indices.Length - i0, Attr = SteamAttr, AttrCount = 4, Wide = true }, pad);
            }

            void Add(MeshPiece piece, float pad)
            {
                var box = MeshFillJob.Box(Vertices.AsArray(), piece);
                box.Expand(2 * pad);
                Boxes[Pieces.Length] = box;
                Pieces.Add(piece);
            }

            static float Repeat(float t) => math.clamp(t - math.floor(t), 0f, 1f);

            void Puff(int v0, float3 at, float4 colour, float2 size, float kind, float interval)
            {
                int q = (Vertices.Length - v0) / SteamFloats;
                for (int c = 0; c < 4; c++)
                {
                    Vertices.Add(at.x); Vertices.Add(at.y); Vertices.Add(at.z);
                    Vertices.Add(colour.x); Vertices.Add(colour.y); Vertices.Add(colour.z); Vertices.Add(colour.w);
                    Vertices.Add(size.x); Vertices.Add(size.y);
                    Vertices.Add((c & 1) * 2 - 1); Vertices.Add((c >> 1) * 2 - 1); Vertices.Add(kind); Vertices.Add(interval);
                }
                Indices.Add(q); Indices.Add(q + 2); Indices.Add(q + 1);
                Indices.Add(q + 1); Indices.Add(q + 2); Indices.Add(q + 3);
            }
        }
    }
}
