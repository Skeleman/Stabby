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
        public const byte Pool = 0, Plume = 1, Lake = 2, River = 3;
        public int Key, Index;
        public byte Kind, Opaque, Tinted;

        public bool Home => Kind < Lake;

        public int CompareTo(WaterItem o) => Key != o.Key ? Key.CompareTo(o.Key) : Kind != o.Kind ? Kind.CompareTo(o.Kind) : Index.CompareTo(o.Index);

        public static int First(ref BlobArray<WaterItem> items, int key)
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

        public static bool HomeAt(ref BlobArray<WaterItem> items, int key)
        {
            int k = First(ref items, key);
            return k < items.Length && items[k].Key == key && items[k].Home;
        }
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
        const float SteamRadius = 0.55f, SteamRise = 2.2f, ColumnRadius = 0.9f, PlumeDrift = 1.5f, ShoreOvershoot = 0.25f, OpaqueLiquid = 0.5f, BodyPad = 2f;
        public const float ColumnPerRadius = 14f, MistPad = 40f;
        const int SteamPuffs = 2, FumarolePuffs = 6, JetPuffs = 7, ColumnSteamPuffs = 3, SheetPiece = 0, SteamPiece = 1, LakePiece = 2, RiverPiece = 3, CurtainPiece = 4, MistPiece = 5, WaterKinds = 6, WaterSpareBatch = 16, WaterBuildsKept = 2, VentPuff = 3, ColumnPuff = 4;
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
        static readonly VertexAttributeDescriptor[] RiverLayout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float16, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float16, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord3, VertexAttributeFormat.Float16, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord4, VertexAttributeFormat.Float16, 4),
        };
        const int SheetFloats = 14, SteamFloats = 13, RiverFloats = 18, SheetLayoutCount = 7, SteamLayoutCount = 4;
        static readonly string[] PieceNames = { "Pool sheets", "Spring steam", "Lakes", "Rivers", "Rivers", "Fall mist" };

        static bool Liquid(int kind) => kind != SteamPiece && kind != MistPiece;
        static bool Shades(int kind) => kind == SteamPiece || kind == MistPiece || kind == CurtainPiece;

        sealed class WaterBuild : IDisposable
        {
            public readonly MeshPack Pack = new MeshPack();
            public readonly int SheetAttr, SteamAttr, RiverAttr;
            public NativeArray<Bounds> Boxes = new NativeArray<Bounds>(WaterKinds, Allocator.Persistent);

            public WaterBuild()
            {
                SheetAttr = Pack.Layout(SheetLayout);
                SteamAttr = Pack.Layout(SteamLayout);
                RiverAttr = Pack.Layout(RiverLayout);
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
            public WaterParts Water;
            public PoolRecord[] Pools;
            public ObjectInstance[] Discoveries;
            public ObjectLibrary Library;
            public TerrainViewDef View;
            public bool Steam;
        }

        readonly Dictionary<(int Key, int Kind), WaterHeld> waterHeld = new Dictionary<(int, int), WaterHeld>();
        readonly List<WaterBuild> waterFree = new List<WaterBuild>();
        readonly List<Entity>[] waterSpare = { new List<Entity>(), new List<Entity>(), new List<Entity>(), new List<Entity>(), new List<Entity>(), new List<Entity>() };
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
                float size = TerrainSelectJob.OffscreenScale * p.Radius * (p.Column ? ColumnPerRadius : SteamRadius);
                int level = view.HomeLevel(size, p.Column ? view.ColumnFadePixels : view.SteamFadePixels, TerrainTree.Root);
                items.Add(new WaterItem { Key = Key(p.At.x, p.At.z, level), Index = plumes.Count, Kind = WaterItem.Plume });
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
            Bodies(items, world, detail, from.Water, offset, dim);
            items.Sort();
            var stored = blob.Allocate(ref root.WaterItems, items.Count);
            for (int i = 0; i < items.Count; i++) stored[i] = items[i];
            var steam = blob.Allocate(ref root.WaterPlumes, plumes.Count);
            for (int i = 0; i < plumes.Count; i++) steam[i] = plumes[i];
        }

        static void Bodies(List<WaterItem> items, GeneratedWorld world, TerrainDetail detail, WaterParts parts, int[] offset, int[] dim)
        {
            const byte lake = 1, river = 2;
            var mark = new byte[offset[TerrainTree.Levels]];
            float size = NearField.NodeSize(0), cm = world.Config.CellMeters;
            int d = dim[0], n = world.Config.Size;
            int At(float m) => math.clamp((int)math.floor(m / size), 0, d - 1);

            var g = detail.Cells;
            var w = new WaterArrays(parts, detail.Arrays);
            for (int r = 0; r < w.RunCount; r++)
            {
                var run = w.Run(r);
                var walk = new WaterWalk(w.Line(run.Line).Span);
                for (int k = run.Knot; k < run.Knot + run.Count; k++)
                {
                    var p = walk.Piece(g, w, k);
                    mark[At(p.Az) * d + At(p.Ax)] |= river;
                }
            }
            for (int b = 0; b < w.BrookCount; b++)
            {
                var brook = w.Brook(b);
                if (brook.Count == 0) continue;
                var row = w.BrookRow(brook.First);
                mark[At(row.Z) * d + At(row.X)] |= river;
            }
            var lakes = new WorldLakes(world);
            for (int id = 0; id < w.LakeCount; id++)
            {
                var box = w.Lake(id);
                int i0 = math.max(0, (int)(box.X0 / cm)), i1 = math.min(n - 1, (int)(box.X1 / cm)), j0 = math.max(0, (int)(box.Z0 / cm)), j1 = math.min(n - 1, (int)(box.Z1 / cm));
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        if (lakes.LakeOf(j * n + i) != id) continue;
                        int x0 = At((i - 1.5f) * cm), x1 = At((i + 1.5f) * cm), z1 = At((j + 1.5f) * cm);
                        for (int z = At((j - 1.5f) * cm); z <= z1; z++)
                            for (int x = x0; x <= x1; x++) mark[z * d + x] |= lake;
                    }
            }
            for (int l = 0; l < TerrainTree.Root; l++)
                for (int z = 0; z < dim[l]; z++)
                    for (int x = 0; x < dim[l]; x++) mark[offset[l + 1] + z / 2 * dim[l + 1] + x / 2] |= mark[offset[l] + z * dim[l] + x];
            for (int key = 0; key < mark.Length; key++)
            {
                if ((mark[key] & lake) != 0) items.Add(new WaterItem { Key = key, Kind = WaterItem.Lake });
                if ((mark[key] & river) != 0) items.Add(new WaterItem { Key = key, Kind = WaterItem.River });
            }
        }

        WaterBuild ScheduleWater(int key, ref JobHandle handle)
        {
            ref var items = ref look.Value.WaterItems;
            int plain = tree.Plain(key), first = WaterItem.First(ref items, plain), kinds = 0, k = first;
            for (; k < items.Length && items[k].Key == plain; k++) kinds |= 1 << items[k].Kind;
            const int bodies = 1 << WaterItem.Lake | 1 << WaterItem.River;
            if (key != plain) kinds &= bodies;
            if (kinds == 0) return null;
            WaterBuild b;
            if (waterFree.Count == 0) b = new WaterBuild();
            else
            {
                b = waterFree[waterFree.Count - 1];
                waterFree.RemoveAt(waterFree.Count - 1);
            }
            var pack = b.Pack;
            JobHandle h = default;
            for (k = first; (kinds & 1 << WaterItem.Pool) != 0 && k < items.Length && items[k].Key == key && items[k].Kind == WaterItem.Pool; k++)
                h = new PoolSheetJob { Ground = ground, Look = look, Item = items[k], Vertices = pack.Vertices, Indices = pack.Wide }.Schedule(h);
            if ((kinds & ~bodies) != 0) h = new WaterPiecesJob { Look = look, Key = key, First = k, SheetAttr = b.SheetAttr, SteamAttr = b.SteamAttr, Vertices = pack.Vertices, Indices = pack.Wide, Pieces = pack.Pieces, Boxes = b.Boxes }.Schedule(h);
            if ((kinds & bodies) != 0)
            {
                int l = tree.Level(key);
                float step = TerrainTree.Step(l), size = TerrainTree.Size(l);
                float2 at = (float2)tree.Cell(key, l) * size;
                h = new WaterBodyJob
                {
                    Ground = ground, Lake = (kinds & 1 << WaterItem.Lake) != 0, River = (kinds & 1 << WaterItem.River) != 0, Mist = hasMist, At = at, Size = size, Quad = 2 * step, WorldM = tree.Top,
                    Scale = new WaterScale { RowM = l > 0 ? 0.5f * step : 0, PxPerM = l > 0 ? quads.QuadPixels / step : float.PositiveInfinity, RiverPx = quads.RiverPixels, CurtainPx = quads.CurtainFadePixels, LipPx = quads.LipPixels, MistPx = quads.MistFadePixels },
                    SheetAttr = b.SheetAttr, SteamAttr = b.SteamAttr, RiverAttr = b.RiverAttr, Vertices = pack.Vertices, Indices = pack.Wide, Pieces = pack.Pieces, Boxes = b.Boxes,
                }.Schedule(h);
            }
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
            var nd = nodes[key];
            for (int i = 0; i < b.Pack.Count; i++)
            {
                var p = b.Pack.Pieces[i];
                var box = b.Boxes[i];
                var mesh = waterPool.Fill(b.Pack, p, box, PieceNames[p.Id]);
                var id = graphics.RegisterMesh(mesh);
                var e = WaterEntity(p.Id, id);
                Queue(new TerrainWrite { Entity = e, Kind = 2, Mesh = new MaterialMeshInfo(Liquid(p.Id) ? waterMaterial : mistMaterial, id), Box = new AABB { Center = box.center, Extents = box.extents } });
                if (p.Id < LakePiece) Show(e, true);
                else if (p.Id == LakePiece) nd.Lake = e;
                else if (p.Id == MistPiece) nd.Mist = e;
                else nd.River = e;
                waterHeld[(key, p.Id)] = new WaterHeld { Entity = e, Id = id, Mesh = mesh, Bytes = MeshPool.Cost(p) };
                waterBytes += MeshPool.Cost(p);
                waterBuilt++;
            }
            nodes[key] = nd;
        }

        void RecycleWater(WaterBuild b)
        {
            if (b == null) return;
            if (waterFree.Count >= WaterBuildsKept) { b.Dispose(); return; }
            b.Pack.Vertices.Clear();
            b.Pack.Wide.Clear();
            b.Pack.Pieces.Clear();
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
                    var proto = waterPrototypes[kind] = Spawn(id, default, Liquid(kind) ? waterMaterial : mistMaterial, Shades(kind) ? ShadowCastingMode.On : ShadowCastingMode.Off);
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
                if (Indices.Length > 0)
                    AddPiece(Vertices, Pieces, Boxes, new MeshPiece { Id = SheetPiece, VertexCount = Vertices.Length / SheetFloats, Floats = SheetFloats, IndexCount = Indices.Length, Attr = SheetAttr, AttrCount = SheetLayoutCount, Wide = true }, 0);
                int v0 = Vertices.Length, i0 = Indices.Length;
                float pad = MistPad;
                ref var look = ref Look.Value;
                for (int k = First; k < look.WaterItems.Length && look.WaterItems[k].Key == Key && look.WaterItems[k].Kind == WaterItem.Plume; k++)
                {
                    var p = look.WaterPlumes[look.WaterItems[k].Index];
                    float seed = Repeat(p.At.x * 0.0137f + p.At.z * 0.0291f), height = p.Radius * (p.Column ? ColumnPerRadius : SteamRise);
                    pad = math.max(pad, PlumeDrift * height);
                    if (p.Column)
                        for (int m = 0; m < JetPuffs + ColumnSteamPuffs; m++)
                            AddPuff(Vertices, Indices, v0, p.At, new float4(p.Duration / p.Interval, p.Offset / p.Interval, m < JetPuffs ? 0 : 1, Repeat(seed + (m < JetPuffs ? (float)m / JetPuffs : m * WaterMesh.MistPhase))), new float2(ColumnRadius * p.Radius, height), ColumnPuff, p.Interval);
                    else
                        for (int m = 0; m < p.Puffs; m++)
                            AddPuff(Vertices, Indices, v0, p.At, new float4(1, 0.5f, p.Strength, Repeat(seed + m * WaterMesh.MistPhase)), new float2(SteamRadius * p.Radius, height), VentPuff, 0);
                }
                if (Indices.Length > i0)
                    AddPiece(Vertices, Pieces, Boxes, new MeshPiece { Id = SteamPiece, Vertex = v0, VertexCount = (Vertices.Length - v0) / SteamFloats, Floats = SteamFloats, Index = i0, IndexCount = Indices.Length - i0, Attr = SteamAttr, AttrCount = SteamLayoutCount, Wide = true }, pad);
            }

            static float Repeat(float t) => math.clamp(t - math.floor(t), 0f, 1f);
        }

        static void AddPiece(NativeList<float> vertices, NativeList<MeshPiece> pieces, NativeArray<Bounds> boxes, MeshPiece piece, float pad)
        {
            var box = MeshFillJob.Box(vertices.AsArray(), piece);
            box.Expand(2 * pad);
            boxes[pieces.Length] = box;
            pieces.Add(piece);
        }

        static void AddPuff(NativeList<float> vertices, NativeList<int> indices, int v0, float3 at, float4 colour, float2 size, float kind, float last)
        {
            int q = (vertices.Length - v0) / SteamFloats;
            for (int c = 0; c < 4; c++)
            {
                vertices.Add(at.x); vertices.Add(at.y); vertices.Add(at.z);
                vertices.Add(colour.x); vertices.Add(colour.y); vertices.Add(colour.z); vertices.Add(colour.w);
                vertices.Add(size.x); vertices.Add(size.y);
                vertices.Add((c & 1) * 2 - 1); vertices.Add((c >> 1) * 2 - 1); vertices.Add(kind); vertices.Add(last);
            }
            indices.Add(q); indices.Add(q + 2); indices.Add(q + 1);
            indices.Add(q + 1); indices.Add(q + 2); indices.Add(q + 3);
        }

        static void Halves(NativeArray<uint> w, int o, float4 v)
        {
            var h = math.f32tof16(v);
            w[o] = h.x | h.y << 16;
            w[o + 1] = h.z | h.w << 16;
        }

        struct BodySink : IWaterSink, IMistSink
        {
            public NativeList<float> Out;
            public NativeList<int> Indices, Over;
            public NativeList<WaterFoot> Feet;
            const uint FullHalf = 0x3c00;
            public int V0, Floats;
            public bool Curtains;

            public int Vertices => (Out.Length - V0) / Floats;

            public void Add(in WaterVertex v)
            {
                int o = Out.Length;
                Out.ResizeUninitialized(o + Floats);
                var w = Out.AsArray().Reinterpret<uint>();
                w[o] = math.asuint(v.X);
                w[o + 1] = math.asuint(v.Y);
                w[o + 2] = math.asuint(v.Z);
                Halves(w, o + 3, new float4(v.R, v.G, v.B, v.A));
                w[o + 5] = math.f32tof16(v.U) | math.f32tof16(v.V) << 16;
                if (Floats == RiverFloats)
                {
                    Words(w, o + 6, v.Reach);
                    Words(w, o + 10, v.Fall);
                }
                else
                {
                    Halves(w, o + 6, Of(v.Reach));
                    Halves(w, o + 8, Of(v.Fall));
                }
                Halves(w, o + Floats - 4, Of(v.Tint));
                Halves(w, o + Floats - 2, Of(v.Curt));
                Curtains |= v.Curt.X > 0.5f;
            }

            static float4 Of(WaterVec v) => new float4(v.X, v.Y, v.Z, v.W);

            static void Words(NativeArray<uint> w, int o, WaterVec v)
            {
                var u = math.asuint(Of(v));
                for (int k = 0; k < 4; k++) w[o + k] = u[k];
            }

            bool Faded(int v)
            {
                int o = V0 + (v + 1) * Floats;
                return (math.asuint(Out[o - 2]) & 0xffff) == 0 && math.asuint(Out[o - 1]) >> 16 == FullHalf;
            }

            public void Triangle(int a, int b, int c, bool over)
            {
                if (!over && Floats == RiverFloats && Faded(a) && Faded(b) && Faded(c)) return;
                var to = over ? Over : Indices;
                to.Add(a);
                to.Add(b);
                to.Add(c);
            }

            public void Foot(in WaterFoot f) => Feet.Add(f);

            public void Puff(in MistPuff p) =>
                AddPuff(Out, Indices, V0, new float3(p.X, p.Y, p.Z), new float4(p.DirX * 0.5f + 0.5f, p.DirZ * 0.5f + 0.5f, p.Flow, p.Phase), new float2(p.Radius, p.Drop), p.Kind, p.Liquid);
        }

        [BurstCompile]
        struct WaterBodyJob : IJob
        {
            [ReadOnly] public Ground Ground;
            public bool Lake, River, Mist;
            public float2 At;
            public float Size, Quad, WorldM;
            public WaterScale Scale;
            public int SheetAttr, SteamAttr, RiverAttr;
            public NativeList<float> Vertices;
            public NativeList<int> Indices;
            public NativeList<MeshPiece> Pieces;
            public NativeArray<Bounds> Boxes;

            public void Execute()
            {
                var cells = Ground.Cells;
                var sink = new BodySink { Out = Vertices, Indices = Indices, Over = new NativeList<int>(256, Allocator.Temp), Feet = new NativeList<WaterFoot>(8, Allocator.Temp) };
                if (Lake)
                {
                    int i0 = Start(ref sink, SheetFloats);
                    LakeSheet.Sheet(new GroundLakes<Ground.NearCells, Ground.NearCells>(cells, cells), At.x, At.y, Quad, (int)math.round(Size / Quad), ref sink);
                    End(sink, i0, LakePiece, SheetAttr, SheetLayoutCount, BodyPad);
                }
                if (!River) return;
                int r0 = Start(ref sink, RiverFloats);
                var box = WaterBox.Of(At.x, At.y, Size, WorldM);
                WaterMesh.Rivers(cells, cells, box, Scale, ref sink);
                WaterMesh.Brooks(cells, cells, box, Scale, ref sink);
                Indices.AddRange(sink.Over.AsArray());
                End(sink, r0, sink.Curtains ? CurtainPiece : RiverPiece, RiverAttr, SheetLayoutCount, BodyPad);
                if (!Mist || sink.Feet.Length == 0) return;
                int m0 = Start(ref sink, SteamFloats);
                for (int k = 0; k < sink.Feet.Length; k++) WaterMesh.Mist(sink.Feet[k], ref sink);
                End(sink, m0, MistPiece, SteamAttr, SteamLayoutCount, MistPad);
            }

            int Start(ref BodySink sink, int floats)
            {
                sink.V0 = Vertices.Length;
                sink.Floats = floats;
                return Indices.Length;
            }

            void End(in BodySink sink, int i0, int id, int attr, int attrs, float pad)
            {
                if (Indices.Length == i0) return;
                AddPiece(Vertices, Pieces, Boxes, new MeshPiece { Id = id, Vertex = sink.V0, VertexCount = sink.Vertices, Floats = sink.Floats, Index = i0, IndexCount = Indices.Length - i0, Attr = attr, AttrCount = attrs, Wide = true }, pad);
            }
        }
    }
}
