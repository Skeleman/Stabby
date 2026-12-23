using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Stabby.Viewer;
using Stabby.World;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Entities.Graphics;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Stabby.Game
{
    public struct TerrainLookData
    {
        public int N, M, Stride;
        public BlobArray<float3> Colors;
        public BlobArray<float> Offsets;
        public BlobArray<float> Beach;
        public BlobArray<float> CoverTable;
        public BlobArray<byte> CoverAtlas;
        public int CoverTile, CoverAcross, CoverPer, CoverSide;

        public float Bare(float gx, float gy)
        {
            float k = CoverTable[TerrainLook.CoverTile(ref gx, ref gy, N, CoverTile, CoverAcross)];
            if (k < 0.5f) return k < -0.5f ? 0 : 1;
            int a = TerrainLook.CoverTexel(k, gx, gy, CoverTile, CoverPer, CoverSide, out float tx, out float ty);
            return TerrainLook.BareAt(CoverAtlas[a], CoverAtlas[a + 1], CoverAtlas[a + CoverSide], CoverAtlas[a + CoverSide + 1], tx, ty);
        }

        public float3 ColorAt(float gx, float gy)
        {
            TerrainLook.NodeCell(gx, Stride, M, out int cx, out float tx);
            TerrainLook.NodeCell(gy, Stride, M, out int cy, out float ty);
            int k = cy * M + cx;
            return TerrainLook.Bilinear(Colors[k], Colors[k + 1], Colors[k + M], Colors[k + M + 1], tx, ty);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct TerrainVertex
    {
        public float3 Pos, Normal;
        public float4 Color;
        public float4 Strata;
        public float4 Stitch;
        public half4 StitchNormal, StitchColor;
        public half2 Dark, Lane;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct TerrainPacked
    {
        public float3 Pos;
        public float2 Strata;
        public uint Normal, StitchNormal;
        public half4 Cover;
        public uint2 Offset;
        public uint Mix;

        public static TerrainPacked Of(in TerrainVertex v, bool stitch)
        {
            float4 sn = stitch ? new float4(v.StitchNormal) : new float4(v.Normal, v.Strata.y);
            uint3 o = math.f32tof16(stitch ? v.Stitch.xyz - v.Pos : 0);
            uint w = (uint)math.clamp(math.round(v.Color.w * 127f), 0, 255) | (uint)math.clamp(math.round((stitch ? (float)v.StitchColor.w : v.Color.w) * 127f), 0, 255) << 8;
            return new TerrainPacked
            {
                Pos = v.Pos,
                Strata = new float2(v.Strata.x, v.Stitch.w),
                Normal = Oct(v.Normal),
                StitchNormal = Oct(sn.xyz),
                Cover = new half4(new float4(v.Strata.zw, v.Lane)),
                Offset = new uint2(o.x | o.y << 16, o.z | w << 16),
                Mix = Unorm8(new float4(v.Strata.y, sn.w, new float2(v.Dark))),
            };
        }

        public static uint Oct(float3 n)
        {
            float s = math.csum(math.abs(n));
            if (s <= 0) return 0;
            float2 p = n.xy / s;
            if (n.z < 0) p = (1 - math.abs(p.yx)) * math.select(new float2(-1), new float2(1), p >= 0);
            int2 q = (int2)math.round(math.clamp(p, -1, 1) * 32767);
            return (uint)(q.x & 0xffff) | ((uint)(q.y & 0xffff) << 16);
        }

        public static uint Unorm8(float4 c)
        {
            var q = (uint4)math.round(math.saturate(c) * 255);
            return q.x | q.y << 8 | q.z << 16 | q.w << 24;
        }
    }

    [MaterialProperty("_StitchMask")]
    public struct TerrainStitch : IComponentData
    {
        public float4 Value;
    }

    struct TerrainWrite
    {
        public Entity Entity;
        public int Kind;
        public float4 Value;
        public MaterialMeshInfo Mesh;
        public AABB Box;
    }

    [BurstCompile]
    struct TerrainFieldJob : IJobParallelFor
    {
        public Ground.NearCells Cells;
        public int Res;
        public float Tc, Cm;
        [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<float> Heights;

        public void Execute(int k)
        {
            for (int i = 0; i < Res; i++) Heights[k * Res + i] = NearField.Sample(Cells, i * Tc * Cm, k * Tc * Cm);
        }
    }

    [BurstCompile]
    struct TerrainWriteJob : IJob
    {
        [ReadOnly] public NativeList<TerrainWrite> Writes;
        public ComponentLookup<MaterialMeshInfo> Meshes;
        public ComponentLookup<RenderBounds> Bounds;
        public ComponentLookup<TerrainStitch> Stitch;

        public void Execute()
        {
            for (int i = 0; i < Writes.Length; i++)
            {
                var w = Writes[i];
                if (w.Kind == 0) Meshes.SetComponentEnabled(w.Entity, w.Value.x != 0);
                else if (w.Kind == 1) Stitch[w.Entity] = new TerrainStitch { Value = w.Value };
                else
                {
                    Meshes[w.Entity] = w.Mesh;
                    Bounds[w.Entity] = new RenderBounds { Value = w.Box };
                }
            }
        }
    }

    struct TerrainNode
    {
        public int Built, Pending, Drawn, Stitch, StitchSeen, Vertices, Cast, Tier;
        public float MorphEnd;
        public Entity Entity, Caster;
        public BatchMeshID Mesh;
    }

    struct TerrainLeaf : IComparable<TerrainLeaf>
    {
        public int Key;
        public float Dist;
        public bool Offscreen;
        public int CompareTo(TerrainLeaf o) => Dist.CompareTo(o.Dist);
    }

    struct TerrainTree
    {
        public const int Levels = NearField.NodeLevels, Root = Levels - 1, Quads = NearField.NodeQuads;
        public const int Vertices = (Quads + 1) * (Quads + 1) + 4 * Quads, Indices = Quads * Quads * 6 + 4 * Quads * 12;
        public const float VariantBit = 256f, SkirtBit = 4096f, GlassBit = 8192f, BoulderBit = 16384f, SeamBit = 32768f;
        public const int Tiers = 10;

        public static void Capacity(int tier, out int vertices, out int indices)
        {
            vertices = Vertices;
            indices = Indices;
            for (int k = 0; k < tier; k++)
            {
                vertices += vertices / 4;
                indices = (indices + indices / 4) / 3 * 3;
            }
        }

        public static int Tier(int vertices, int indices)
        {
            for (int k = 0; k < Tiers; k++)
            {
                Capacity(k, out int v, out int i);
                if (v >= vertices && i >= indices) return k;
            }
            return -1;
        }
        [ReadOnly] public NativeArray<int> Offset, Dim;
        [ReadOnly] public NativeArray<float2> Range;
        public float Top, Deep;

        public static float Step(int l) => NearField.NodeStep(l);
        public static float FineStep => 0.5f * NearField.NodeStep(0);
        public static float Size(int l) => NearField.NodeSize(l);
        public int Key(int l, int ix, int iz) => Offset[l] + iz * Dim[l] + ix;
        public bool Sunk(int key) => Range[key].y < Deep;

        public int Level(int key)
        {
            int l = 0;
            while (l < Root && key >= Offset[l + 1]) l++;
            return l;
        }

        public int2 Cell(int key, int l)
        {
            int r = key - Offset[l];
            return new int2(r % Dim[l], r / Dim[l]);
        }

        public int Child(int key, int q)
        {
            int l = Level(key);
            if (l == 0) return -1;
            var c = Cell(key, l) * 2 + new int2(q & 1, q >> 1);
            return c.x >= Dim[l - 1] || c.y >= Dim[l - 1] ? -1 : Key(l - 1, c.x, c.y);
        }

        public int Parent(int key)
        {
            int l = Level(key);
            if (l == Root) return -1;
            var c = Cell(key, l) / 2;
            return Key(l + 1, c.x, c.y);
        }

        public int At(float x, float z, int l) => x < 0 || z < 0 || x >= Top || z >= Top ? -1 : Key(l, (int)(x / Size(l)), (int)(z / Size(l)));

        public AABB Box(int key)
        {
            int l = Level(key);
            var c = Cell(key, l);
            float s = Size(l), lo = float.MaxValue, hi = float.MinValue;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = c.x + dx, z = c.y + dz;
                    if (x < 0 || z < 0 || x >= Dim[l] || z >= Dim[l]) continue;
                    var r = Range[Key(l, x, z)];
                    lo = math.min(lo, r.x);
                    hi = math.max(hi, r.y);
                }
            float skirt = Step(l) * 0.5f + 20f;
            return new MinMaxAABB { Min = new float3(c.x * s, lo - skirt - Step(l) - 1f, c.y * s), Max = new float3(c.x * s + s, hi + Step(l) + 1f, c.y * s + s) };
        }

        public AABB Bounds(int key)
        {
            MinMaxAABB b = Box(key);
            b.Min.xz -= 2 * Step(Level(key));
            return b;
        }

        public float Distance(int key, float3 eye)
        {
            var b = Box(key);
            return math.max(1f, math.distance(eye, math.clamp(eye, b.Min, b.Max)));
        }

        public int RingNodes(float allowed)
        {
            int total = 0, split = Dim[Root] * Dim[Root];
            for (int l = Root; l >= 0; l--)
            {
                int live = math.min(Dim[l] * Dim[l], l == Root ? split : 4 * split);
                total += live;
                float r = Step(l) / allowed / Size(l) + 0.5f * math.SQRT2;
                split = math.min(live, (int)math.ceil(math.PI * r * r));
            }
            return total;
        }
    }

    struct NativeEdits : IEditList
    {
        public NativeList<FeatureEdit> Items;
        public int Count => Items.Length;
        public FeatureEdit At(int k) => Items[k];
        public unsafe ref FeatureEdit Ref(int k) => ref UnsafeUtility.ArrayElementAsRef<FeatureEdit>(Items.GetUnsafeReadOnlyPtr(), k);
    }

    struct GroundColumns : IColumnField
    {
        public Ground Ground;
        public float StepM, Top;
        public bool Smooth;

        public float At(float x, float z)
        {
            x = math.clamp(x, 0, Top);
            z = math.clamp(z, 0, Top);
            return Smooth ? NearField.Smooth(Ground.Cells, x, z) : Ground.Surface(x, z);
        }

        public float Height(int i, int k) => At(i * StepM, k * StepM);
    }

    struct RowEdits : IEditList
    {
        [ReadOnly] public NativeArray<FeatureEdit> Items;
        public int Count => Items.Length;
        public FeatureEdit At(int k) => Items[k];
    }

    struct ReadColumns : IColumnField
    {
        public GroundColumns Columns;
        [ReadOnly] public NativeArray<float> Cells;
        public int I0, K0, W;

        public void Fill(NativeArray<float> cells)
        {
            for (int v = 0; v < W; v++)
                for (int u = 0; u < W; u++) cells[v * W + u] = Columns.Height(I0 + u, K0 + v);
        }

        public float At(float x, float z) => Columns.At(x, z);

        public float Height(int i, int k)
        {
            int u = i - I0, v = k - K0;
            if ((uint)u >= (uint)W || (uint)v >= (uint)W) return Columns.Height(i, k);
            return Cells[v * W + u];
        }
    }

    struct RowSink : INetsSink
    {
        [ReadOnly] public NativeArray<int> Ints;
        [ReadOnly] public NativeArray<float> Floats;
        [NativeDisableParallelForRestriction] public NativeArray<float> Nodes;
        [NativeDisableParallelForRestriction] public NativeArray<TerrainVertex> Verts;
        public UnsafeList<int> Tris;
        public int Cursor;

        public void Begin(int ints, int floats) { }
        public int GetInt(int k) => Ints[k];
        public void SetInt(int k, int v) { }
        public float GetFloat(int k) => Floats[k];
        public void SetFloat(int k, float v) { }
        public void BeginNodes(int count) { }
        public float GetNode(int k) => Nodes[k];
        public void SetNode(int k, float v) => Nodes[k] = v;

        public int AddVertex(float x, float y, float z, float nx, float ny, float nz)
        {
            Verts[Cursor] = new TerrainVertex { Pos = new float3(x, y, z), Normal = new float3(nx, ny, nz) };
            return Cursor++;
        }

        public void AddTriangle(int a, int b, int c)
        {
            Tris.Add(a); Tris.Add(b); Tris.Add(c);
        }
    }

    struct RangeSink : INetsSink
    {
        [NativeDisableParallelForRestriction] public NativeArray<int> Ints;
        [ReadOnly] public NativeArray<float> Floats;
        [NativeDisableParallelForRestriction] public NativeArray<float> Nodes;

        public void Begin(int ints, int floats) { }
        public int GetInt(int k) => Ints[k];
        public void SetInt(int k, int v) => Ints[k] = v;
        public float GetFloat(int k) => Floats[k];
        public void SetFloat(int k, float v) { }
        public void BeginNodes(int count) { }
        public float GetNode(int k) => Nodes[k];
        public void SetNode(int k, float v) => Nodes[k] = v;
        public int AddVertex(float x, float y, float z, float nx, float ny, float nz) => 0;
        public void AddTriangle(int a, int b, int c) { }
    }

    struct StitchCell
    {
        public int Cell;
        public StitchPoint Point;
        public bool Shaded;
        public half4 Normal, Color;
        public half Dark;
    }

    struct TerrainSeam : ISeam
    {
        public NativeArray<int> Ints;
        public NativeArray<float> Nodes;
        public CachedColumns Coarse;
        public NativeEdits Near;
        public NativeList<StitchCell> Cells;
        public NativeHashMap<int3, int> Ids;
        public NativeList<int> CellOf, Tris;
        public NativeList<TerrainVertex> Verts;
        public float StepM, Bits;

        public int GetInt(int k) => Ints[k];
        public float GetNode(int k) => Nodes[k];

        public int Corner(int ci, int cj, int ck)
        {
            var key = new int3(ci, cj, ck);
            if (!Ids.TryGetValue(key, out int id))
            {
                var made = new StitchCell();
                made.Cell = LodStitch.Cell(Coarse, Near, StepM, ci, cj, ck, out made.Point);
                LodStitch.Nearest(Coarse, Near, StepM, ci, cj, ck, made.Cell, ref made.Point);
                id = Cells.Length;
                Cells.Add(made);
                Ids.Add(key, id);
            }
            var t = Cells[id].Point;
            float3 p = new float3(t.X, t.Y, t.Z), n = new float3(t.NX, t.NY, t.NZ);
            CellOf.Add(id);
            Verts.Add(new TerrainVertex { Pos = p, Normal = n, Stitch = new float4(p, Bits), StitchNormal = new half4(new float4(n, 0)) });
            return Verts.Length - 1;
        }

        public void AddTriangle(int a, int b, int c)
        {
            float3 pa = Verts[a].Pos, pb = Verts[b].Pos, pc = Verts[c].Pos;
            if (pa.Equals(pb) || pb.Equals(pc) || pc.Equals(pa)) return;
            Tris.Add(a); Tris.Add(b); Tris.Add(c);
        }
    }

    struct SimplifySink : ISimplifyMesh
    {
        public NativeList<TerrainVertex> Verts;
        public NativeList<int> Tris;
        public NativeArray<float3> At, Normals;
        NativeArray<int> corners, ints;
        NativeArray<float> floats;

        public int VertexCount => Verts.Length;
        public int CornerCount => Tris.Length;
        public float X(int v) => At[v].x;
        public float Y(int v) => At[v].y;
        public float Z(int v) => At[v].z;
        public float NX(int v) => Normals[v].x;
        public float NY(int v) => Normals[v].y;
        public float NZ(int v) => Normals[v].z;
        public int Corner(int k) => corners[k];
        public void SetCorner(int k, int v) => corners[k] = v;
        public void Truncate(int corners) => Tris.Resize(corners, NativeArrayOptions.UninitializedMemory);
        public void Begin(int intCount, int floatCount)
        {
            corners = Tris.AsArray();
            ints = new NativeArray<int>(intCount, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            floats = new NativeArray<float>(floatCount, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            At = new NativeArray<float3>(Verts.Length, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            Normals = new NativeArray<float3>(Verts.Length, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            for (int v = 0; v < Verts.Length; v++) { At[v] = Verts[v].Pos; Normals[v] = Verts[v].Normal; }
        }
        public int GetInt(int k) => ints[k];
        public void SetInt(int k, int v) => ints[k] = v;
        public float GetFloat(int k) => floats[k];
        public void SetFloat(int k, float v) => floats[k] = v;
    }

    struct CachedColumns : IColumnField
    {
        public GroundColumns Columns;
        public NativeArray<float> Cells;
        public int I0, K0, W;

        public CachedColumns(GroundColumns columns, int i0, int k0, int w)
        {
            Columns = columns;
            I0 = i0;
            K0 = k0;
            W = w;
            Cells = new NativeArray<float>(w * w, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            for (int a = 0; a < Cells.Length; a++) Cells[a] = float.NaN;
        }

        public float At(float x, float z) => Columns.At(x, z);

        public float Height(int i, int k)
        {
            int u = i - I0, v = k - K0;
            if ((uint)u >= (uint)W || (uint)v >= (uint)W) return Columns.Height(i, k);
            int a = v * W + u;
            float h = Cells[a];
            if (math.isnan(h)) { h = Columns.Height(i, k); Cells[a] = h; }
            return h;
        }
    }

    struct TerrainSink : INetsSink
    {
        public NativeList<TerrainVertex> Verts;
        public NativeList<int> Tris;
        public NativeArray<int> Ints;
        public NativeArray<float> Floats;
        public NativeList<float> Nodes;

        public void Begin(int ints, int floats)
        {
            Verts.Clear();
            Tris.Clear();
        }

        public int GetInt(int k) => Ints[k];
        public void SetInt(int k, int v) => Ints[k] = v;
        public float GetFloat(int k) => Floats[k];
        public void SetFloat(int k, float v) => Floats[k] = v;
        public void BeginNodes(int count) => Nodes.ResizeUninitialized(count);
        public float GetNode(int k) => Nodes[k];
        public void SetNode(int k, float v) => Nodes[k] = v;

        public int AddVertex(float x, float y, float z, float nx, float ny, float nz)
        {
            Verts.Add(new TerrainVertex { Pos = new float3(x, y, z), Normal = new float3(nx, ny, nz) });
            return Verts.Length - 1;
        }

        public void AddTriangle(int a, int b, int c)
        {
            Tris.Add(a); Tris.Add(b); Tris.Add(c);
        }
    }

    struct TerrainChunk
    {
        public Ground Ground;
        public int Ix, Iz, Level;
        public bool Smooth, Fine, Tile;

        public int Cells => (Fine ? 2 : 1) * (Tile ? TerrainTree.Quads / NearField.FineTiles : TerrainTree.Quads);
        public float StepM => Fine ? TerrainTree.FineStep : TerrainTree.Step(Level);
        public NetsChunk Nets => new NetsChunk { X0 = Ix * Cells, Z0 = Iz * Cells, Cells = Cells, StepM = StepM };
        public int Window => Cells + 6;
        public GroundColumns Columns => new GroundColumns { Ground = Ground, StepM = StepM, Top = Ground.Blob.Value.Top, Smooth = Smooth };
        public ReadColumns Read(NativeArray<float> cells) => new ReadColumns { Columns = Columns, Cells = cells, I0 = Ix * Cells - 3, K0 = Iz * Cells - 3, W = Window };
    }

    struct TerrainBuild
    {
        public NativeList<FeatureEdit> Edits;
        public NativeList<float2> Light;
        public NativeArray<float> Cells, Floats;
        public NativeList<float> Nodes;
        public NativeArray<int> Ints;
        public NativeList<int> Slabs;
        public NativeArray<UnsafeList<int>> Rows;
        public NativeList<TerrainVertex> TileVerts;
        public NativeList<int> TileTris;
        public NativeArray<float3> TileBounds;

        public static int MaxCells => 2 * TerrainTree.Quads;

        public static bool Whole(NativeArray<float3> bounds) => !math.any(math.isnan(bounds[0]));

        public static TerrainBuild Make()
        {
            int m = MaxCells, w = m + 1, window = m + 6;
            var nets = new NetsChunk { Cells = m };
            var b = new TerrainBuild
            {
                Edits = new NativeList<FeatureEdit>(16, Allocator.Persistent),
                Light = new NativeList<float2>(16, Allocator.Persistent),
                Cells = new NativeArray<float>(window * window, Allocator.Persistent, NativeArrayOptions.UninitializedMemory),
                Floats = new NativeArray<float>(SurfaceNets.LayoutFloats(nets), Allocator.Persistent),
                Nodes = new NativeList<float>(256, Allocator.Persistent),
                Ints = new NativeArray<int>(SurfaceNets.LayoutInts(nets), Allocator.Persistent),
                Slabs = new NativeList<int>(w, Allocator.Persistent),
                Rows = new NativeArray<UnsafeList<int>>(w, Allocator.Persistent),
                TileVerts = new NativeList<TerrainVertex>(256, Allocator.Persistent),
                TileTris = new NativeList<int>(1024, Allocator.Persistent),
                TileBounds = new NativeArray<float3>(2, Allocator.Persistent),
            };
            for (int p = 0; p < w; p++) b.Rows[p] = new UnsafeList<int>(TerrainTree.Indices / w, Allocator.Persistent);
            return b;
        }

        public static JobHandle Schedule(TerrainChunk c, BlobAssetReference<TerrainLookData> look, int rows, int threads, TerrainBuild b, NativeList<TerrainVertex> verts, NativeList<int> tris, NativeArray<float3> bounds, JobHandle after = default)
        {
            int slabCount = (c.Cells + rows) / rows, batch = (slabCount + threads - 1) / threads;
            var layout = new TerrainLayoutJob { ReliefStepM = ReliefSwitch.StepM, Chunk = c, Rows = rows, Edits = b.Edits, Light = b.Light, Cells = b.Cells, Ints = b.Ints, Floats = b.Floats, Nodes = b.Nodes, Slabs = b.Slabs, Verts = verts, Tris = tris, Bounds = bounds }.Schedule(after);
            var ranges = new TerrainRangeJob { Slabs = b.Slabs.AsDeferredJobArray(), Edits = new RowEdits { Items = b.Edits.AsDeferredJobArray() }, Chunk = c.Nets, Rows = rows, Ints = b.Ints, Floats = b.Floats }.Schedule(b.Slabs, batch, layout);
            var reach = new TerrainReachJob { Chunk = c.Nets, Edits = b.Edits, Ints = b.Ints, Floats = b.Floats, Nodes = b.Nodes, Verts = verts, Tris = tris }.Schedule(ranges);
            var nodes = new TerrainLatticeJob { Slabs = b.Slabs.AsDeferredJobArray(), Edits = new RowEdits { Items = b.Edits.AsDeferredJobArray() }, Chunk = c.Nets, Rows = rows, Ints = b.Ints, Floats = b.Floats, Nodes = b.Nodes.AsDeferredJobArray() }.Schedule(b.Slabs, batch, reach);
            var spans = new TerrainSpanJob { Chunk = c.Nets, Edits = b.Edits, Ints = b.Ints, Verts = verts }.Schedule(nodes);
            var slabs = new TerrainRowsJob
            {
                Columns = c.Read(b.Cells), Edits = new RowEdits { Items = b.Edits.AsDeferredJobArray() }, Chunk = c.Nets, Rows = rows,
                Ints = b.Ints, Floats = b.Floats, Nodes = b.Nodes.AsDeferredJobArray(), Verts = verts.AsDeferredJobArray(), Tris = b.Rows, Slabs = b.Slabs.AsDeferredJobArray(),
            }.Schedule(b.Slabs, batch, spans);
            return new TerrainMeshJob { ReliefStepM = ReliefSwitch.StepM, Chunk = c, Look = look, Edits = b.Edits, Light = b.Light, Ints = b.Ints, Nodes = b.Nodes.AsDeferredJobArray(), Slabs = b.Slabs, Rows = b.Rows, Cells = b.Cells, Verts = verts, Tris = tris, Bounds = bounds }.Schedule(slabs);
        }

        public int RowCapacity
        {
            get
            {
                int n = 0;
                for (int p = 0; p < Rows.Length; p++) n += Rows[p].Capacity;
                return n;
            }
        }

        public long Bytes => Cells.Length * 4L + Floats.Length * 4L + Nodes.Capacity * 4L + Ints.Length * 4L + Slabs.Capacity * 4L + Rows.Length * (long)UnsafeUtility.SizeOf<UnsafeList<int>>()
            + RowCapacity * 4L + Edits.Capacity * (long)UnsafeUtility.SizeOf<FeatureEdit>() + Light.Capacity * 8L
            + TileVerts.Capacity * (long)UnsafeUtility.SizeOf<TerrainVertex>() + TileTris.Capacity * 4L + 24;

        public int Allocs => 11 + Rows.Length;

        public void Dispose()
        {
            for (int p = 0; p < Rows.Length; p++) Rows[p].Dispose();
            Rows.Dispose();
            Edits.Dispose();
            Light.Dispose();
            Cells.Dispose();
            Floats.Dispose();
            Nodes.Dispose();
            Ints.Dispose();
            Slabs.Dispose();
            TileVerts.Dispose();
            TileTris.Dispose();
            TileBounds.Dispose();
        }
    }

    [BurstCompile]
    struct TerrainAppendJob : IJob
    {
        public bool First;
        [ReadOnly] public NativeList<TerrainVertex> From;
        [ReadOnly] public NativeList<int> FromTris;
        [ReadOnly] public NativeArray<float3> FromBounds;
        public NativeList<TerrainVertex> Verts;
        public NativeList<int> Tris;
        public NativeArray<float3> Bounds;

        public void Execute()
        {
            if (First)
            {
                Verts.Clear();
                Tris.Clear();
                Bounds[0] = float.MaxValue;
                Bounds[1] = float.MinValue;
            }
            bool whole = TerrainBuild.Whole(FromBounds) && TerrainBuild.Whole(Bounds);
            int c = Verts.Length, n = From.Length, size = UnsafeUtility.SizeOf<TerrainPacked>();
            Verts.ResizeUninitialized(c + n);
            int vs = UnsafeUtility.SizeOf<TerrainVertex>();
            NativeArray<byte>.Copy(From.AsArray().Reinterpret<byte>(vs), 0, Verts.AsArray().Reinterpret<byte>(vs), c * size, n * size);
            for (int t = 0; t < FromTris.Length; t++) Tris.Add(FromTris[t] + c);
            Bounds[0] = whole ? math.min(Bounds[0], FromBounds[0]) : float.NaN;
            Bounds[1] = math.max(Bounds[1], FromBounds[1]);
        }
    }

    [BurstCompile]
    struct TerrainLayoutJob : IJob
    {
        public TerrainChunk Chunk;
        public int Rows;
        public NativeList<FeatureEdit> Edits;
        public NativeList<float2> Light;
        public NativeArray<float> Cells, Floats;
        public NativeList<float> Nodes;
        public NativeArray<int> Ints;
        public NativeList<int> Slabs;
        public NativeList<TerrainVertex> Verts;
        public NativeList<int> Tris;
        public NativeArray<float3> Bounds;
        public float ReliefStepM;

        public void Execute()
        {
            Bounds[0] = float.NaN;
            ref var g = ref Chunk.Ground.Blob.Value;
            var chunk = Chunk.Nets;
            int m = chunk.Cells, w = m + 1;
            float s = chunk.StepM, x0m = chunk.X0 * s, z0m = chunk.Z0 * s, x1m = x0m + m * s, z1m = z0m + m * s;
            Edits.Clear();
            Light.Clear();
            Slabs.Clear();
            var cached = Chunk.Read(Cells);
            cached.Fill(Cells);
            if (s <= ReliefStepM && g.RockBody.Length > 0) Relief(ref g, cached, chunk, false, Edits, Light);
            for (int f = 0; f < g.Edits.Length; f++)
            {
                ref var e = ref g.Edits[f];
                if (e.MeshedIn(s, x0m, z0m, x1m, z1m)) { Edits.Add(e.AtStep(s)); Light.Add(g.CaveLight[f]); }
            }
            var sink = new TerrainSink { Verts = Verts, Tris = Tris, Ints = Ints, Floats = Floats, Nodes = Nodes };
            if (Edits.Length == 0) { SurfaceNets.Heightfield(cached, chunk, ref sink); return; }
            SurfaceNets.LayoutColumns(cached, chunk, ref sink);
            Slabs.ResizeUninitialized((w + Rows - 1) / Rows);
        }

        public static unsafe void Relief<T>(ref GroundData g, T cols, NetsChunk chunk, bool coarser, NativeList<FeatureEdit> edits, NativeList<float2> light) where T : struct, IColumnField
        {
            int tiles = (int)math.ceil((chunk.Cells + 20) * chunk.StepM / g.Rock.TileM) + 2;
            var into = new NativeArray<FeatureEdit>(tiles * tiles, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            var body = new ReadOnlySpan<ushort>(g.RockBody.GetUnsafePtr(), g.RockBody.Length);
            var formation = new ReadOnlySpan<byte>(g.RockFormation.GetUnsafePtr(), g.RockFormation.Length);
            var offsets = new ReadOnlySpan<float>(g.Offset.GetUnsafePtr(), g.Offset.Length);
            var fractures = new ReadOnlySpan<float>(g.RockFractures.GetUnsafePtr(), g.RockFractures.Length);
            var span = new Span<FeatureEdit>(into.GetUnsafePtr(), into.Length);
            int n = coarser ? RockRelief.Coarser(cols, chunk, g.Rock, body, formation, offsets, fractures, span)
                : RockRelief.Chunk(cols, chunk.StepM, chunk.X0 - 1, chunk.Z0 - 1, chunk.Cells + 2, g.Rock, body, formation, offsets, fractures, span);
            for (int k = 0; k < n; k++) { edits.Add(into[k]); light.Add(default); }
            into.Dispose();
        }
    }

    [BurstCompile]
    struct TerrainRangeJob : IJobParallelForDefer
    {
        [ReadOnly] public NativeArray<int> Slabs;
        public RowEdits Edits;
        public NetsChunk Chunk;
        public int Rows;
        [NativeDisableParallelForRestriction] public NativeArray<int> Ints;
        [ReadOnly] public NativeArray<float> Floats;

        public void Execute(int p)
        {
            var sink = new RangeSink { Ints = Ints, Floats = Floats };
            SurfaceNets.Ranges(Edits, Chunk, ref sink, p * Rows, SurfaceNets.NodeRows(Chunk, Rows, p * Rows));
        }
    }

    [BurstCompile]
    struct TerrainReachJob : IJob
    {
        public NetsChunk Chunk;
        public NativeList<FeatureEdit> Edits;
        public NativeArray<int> Ints;
        public NativeArray<float> Floats;
        public NativeList<float> Nodes;
        public NativeList<TerrainVertex> Verts;
        public NativeList<int> Tris;

        public void Execute()
        {
            if (Edits.Length == 0) return;
            var sink = new TerrainSink { Verts = Verts, Tris = Tris, Ints = Ints, Floats = Floats, Nodes = Nodes };
            SurfaceNets.NodeSpans(new NativeEdits { Items = Edits }, Chunk, ref sink);
        }
    }

    [BurstCompile]
    struct TerrainSpanJob : IJob
    {
        public NetsChunk Chunk;
        public NativeList<FeatureEdit> Edits;
        public NativeArray<int> Ints;
        public NativeList<TerrainVertex> Verts;

        public void Execute()
        {
            if (Edits.Length == 0) return;
            var sink = new RangeSink { Ints = Ints };
            Verts.ResizeUninitialized(SurfaceNets.Spans(Chunk, ref sink));
        }
    }

    [BurstCompile]
    struct TerrainLatticeJob : IJobParallelForDefer
    {
        [ReadOnly] public NativeArray<int> Slabs;
        public RowEdits Edits;
        public NetsChunk Chunk;
        public int Rows;
        [NativeDisableParallelForRestriction] public NativeArray<int> Ints;
        [ReadOnly] public NativeArray<float> Floats;
        [NativeDisableParallelForRestriction] public NativeArray<float> Nodes;

        public void Execute(int p)
        {
            var sink = new RangeSink { Ints = Ints, Floats = Floats, Nodes = Nodes };
            SurfaceNets.Nodes(Edits, Chunk, ref sink, p * Rows, SurfaceNets.NodeRows(Chunk, Rows, p * Rows));
        }
    }

    [BurstCompile]
    struct TerrainRowsJob : IJobParallelForDefer
    {
        [ReadOnly] public NativeArray<int> Slabs;
        public ReadColumns Columns;
        public RowEdits Edits;
        public NetsChunk Chunk;
        public int Rows;
        [ReadOnly] public NativeArray<int> Ints;
        [ReadOnly] public NativeArray<float> Floats;
        [NativeDisableParallelForRestriction] public NativeArray<float> Nodes;
        [NativeDisableParallelForRestriction] public NativeArray<TerrainVertex> Verts;
        public NativeArray<UnsafeList<int>> Tris;

        public void Execute(int p)
        {
            int w = Chunk.Cells + 1, k0 = p * Rows, k1 = math.min(k0 + Rows, w);
            var tris = Tris[p];
            tris.Clear();
            var sink = new RowSink { Ints = Ints, Floats = Floats, Nodes = Nodes, Verts = Verts, Tris = tris, Cursor = Ints[3 * k0 * w + 2] };
            SurfaceNets.Vertices(Columns, Edits, Chunk, ref sink, true, k0, k1);
            SurfaceNets.Quads(Edits, Chunk, ref sink, true, k0, k1);
            Tris[p] = sink.Tris;
        }
    }

    [BurstCompile]
    struct TerrainMeshJob : IJob
    {
        public float ReliefStepM;
        public TerrainChunk Chunk;
        public BlobAssetReference<TerrainLookData> Look;
        [ReadOnly] public NativeList<FeatureEdit> Edits;
        [ReadOnly] public NativeList<float2> Light;
        [ReadOnly] public NativeArray<int> Ints;
        [ReadOnly] public NativeArray<float> Nodes;
        [ReadOnly] public NativeList<int> Slabs;
        [ReadOnly] public NativeArray<UnsafeList<int>> Rows;
        [ReadOnly] public NativeArray<float> Cells;
        public NativeList<TerrainVertex> Verts;
        public NativeList<int> Tris;
        public NativeArray<float3> Bounds;

        static float Lattice<T>(T columns, float step, float x, float z) where T : struct, IColumnField
        {
            float u = x / step, v = z / step;
            int i = (int)math.floor(u), k = (int)math.floor(v);
            return TerrainLook.Bilinear(columns.Height(i, k), columns.Height(i + 1, k), columns.Height(i, k + 1), columns.Height(i + 1, k + 1), u - i, v - k);
        }

        float Cover<T>(NativeEdits edits, T columns, float step, float3 p, float up, out float stone, out float boulderBase, out bool boulder, out bool earth, out float rock) where T : struct, IColumnField
        {
            float cut = 0, scar = 0;
            rock = -1;
            stone = 0;
            earth = false;
            boulderBase = 0;
            boulder = false;
            float cover = float.MaxValue;
            for (int q = 0; q < edits.Count; q++)
            {
                ref var e = ref edits.Ref(q);
                if (e.Shape != FeatureEdit.Trail && e.Shape != FeatureEdit.Panels && p.x >= e.MinX && p.x <= e.MaxX && p.z >= e.MinZ && p.z <= e.MaxZ)
                {
                    if (e.Shape == FeatureEdit.Slabs)
                    {
                        if (earth || !e.SlabDepth(p.x, p.z, out float depth)) continue;
                        return depth > 0 ? math.clamp(Lattice(columns, step, p.x, p.z) - p.y, 0, depth) : 0;
                    }
                    if (cover == float.MaxValue) cover = columns.At(p.x, p.z) - p.y;
                    if (e.Shape == FeatureEdit.Pad)
                    {
                        float bare = e.PadScar(p.x, p.z, cover, out float r);
                        if (bare < 0) continue;
                        earth = true;
                        cut = cover;
                        if (!e.Tilled) bare = math.max(bare, math.smoothstep(0.9f, 0.7f, up) * math.smoothstep(-0.4f, -0.1f, cover));
                        if (bare > scar || rock < 0) { scar = math.max(scar, bare); rock = r; }
                        continue;
                    }
                    if (earth) continue;
                    if (e.Shape == FeatureEdit.Boulder) { stone = Lift(math.min(cover, 0)); boulderBase = e.Ay - ObjectField.BoulderLift * e.R + e.Bed; boulder = true; }
                    else if (e.Shape == FeatureEdit.Cenote) { stone = e.CenoteScree(p.x, p.y, p.z); boulderBase = p.y; }
                    return cover;
                }
            }
            stone = scar;
            boulderBase = p.y;
            return cut;
        }


        static float Mix(float natural, float lift, float stone, float rock) =>
            rock < 0 ? math.max(natural, math.max(lift, stone)) : rock;

        static float Dark(NativeEdits edits, NativeList<float2> light, float3 p, float cover)
        {
            float inside = 0, lit = 0;
            for (int q = 0; q < edits.Count; q++)
            {
                ref var e = ref edits.Ref(q);
                if (CaveLight.Lit(e)) CaveDark.Add(e, light[q], p, ref inside, ref lit);
            }
            return CaveDark.Of(inside, lit, cover);
        }

        static float Lift(float cover) => cover < 0 ? math.smoothstep(0.3f, 0.9f, -cover) : math.smoothstep(2f, 6f, cover);

        const float SinterFadeM = 0.9f;

        static float Reach(in FeatureEdit e, float3 p)
        {
            float2 a = new float2(e.Ax, e.Az), ab = new float2(e.Bx, e.Bz) - a, ap = p.xz - a;
            float ll = math.dot(ab, ab);
            return math.length(ap - ab * (ll > 0 ? math.saturate(math.dot(ap, ab) / ll) : 0));
        }

        const float CaveClay = 0.72f, CaveCrust = 0.6f, MiteCrust = 0.8f, CaveWetReachM = 4f, CaveWetFullM = 1.5f, DripReachM = 1.5f, UndergroundM = 2f;

        static float Sinter(NativeEdits edits, NativeEdits crusts, float3 p, float cover)
        {
            float w = 0, clay = 0;
            for (int q = 0; q < crusts.Count; q++) w = math.max(w, crusts.Items[q].Crust(p.x, p.z));
            bool under = cover > UndergroundM;
            for (int q = 0; q < edits.Count; q++)
            {
                ref var e = ref edits.Ref(q);
                if (under && p.x >= e.MinX - CaveWetReachM && p.x <= e.MaxX + CaveWetReachM && p.z >= e.MinZ - CaveWetReachM && p.z <= e.MaxZ + CaveWetReachM && p.y <= e.MaxY + 1f)
                {
                    if (e.Shape == FeatureEdit.Spring && e.Kind == FeatureEdit.Carve && e.F > -0.5f)
                        clay = math.max(clay, CaveClay * (1 - math.smoothstep(CaveWetFullM, CaveWetReachM, Reach(e, p) - e.R - e.W + e.T * math.clamp(p.y - e.Ay + e.H, 0, 2 * e.H))));
                    else if (e.Shape == FeatureEdit.Speleothem)
                        w = math.max(w, (e.By > e.Ay ? MiteCrust : CaveCrust) * (1 - math.smoothstep(0, DripReachM + e.R, math.length(new float2(p.x - e.Ax, p.z - e.Az)) - e.R)));
                }
                if (e.Shape != FeatureEdit.Spring || e.Kind != FeatureEdit.Add || e.F < 0.5f || p.x < e.MinX || p.x > e.MaxX || p.z < e.MinZ || p.z > e.MaxZ) continue;
                float d = math.length(new float2(p.x - e.Ax, p.z - e.Az)) - e.W - e.R;
                clay = math.max(clay, 1 - math.smoothstep(-SinterFadeM, 0, d));
            }
            return w >= clay ? w : -clay;
        }

        static float Sand(NativeEdits edits, float3 p)
        {
            float sand = 0;
            for (int q = 0; q < edits.Count; q++)
            {
                ref var e = ref edits.Ref(q);
                if (e.Shape != FeatureEdit.SlotCanyon || p.x < e.MinX || p.x > e.MaxX || p.z < e.MinZ || p.z > e.MaxZ) continue;
                sand = math.max(sand, e.SlotSand(p.x, p.y, p.z));
            }
            return sand;
        }

        static float Peat(NativeEdits edits, float3 p)
        {
            float peat = 0;
            for (int q = 0; q < edits.Count; q++)
            {
                ref var e = ref edits.Ref(q);
                if (e.Shape != FeatureEdit.Spring || e.Kind != FeatureEdit.Carve || e.F > -0.5f || e.F <= -ObjectField.OasisTag || p.x < e.MinX || p.x > e.MaxX || p.z < e.MinZ || p.z > e.MaxZ) continue;
                float edge = ObjectField.BogMargin(-e.F), d = math.length(new float2(p.x - e.Ax, p.z - e.Az));
                d += ObjectField.BogPeatFadeM * (0.5f + 0.5f * noise.snoise(new float2(p.x, p.z) * 0.3f + e.S * 97f));
                peat = math.max(peat, 1 - math.smoothstep(edge - ObjectField.BogPeatFadeM, edge, d));
            }
            return peat;
        }

        static float Fertile(NativeEdits fertile, float3 p)
        {
            float g = 0;
            for (int q = 0; q < fertile.Count; q++) g = math.max(g, fertile.Items[q].Fertile(p.x, p.z));
            return g;
        }

        const float RoadFadeM = 0.8f, RoadUp = 0.6f, StairUp = 0.4f;

        static float Road(NativeList<RoadSegment> roads, float3 p, float up, out bool stairs, out int cls, out float2 off)
        {
            stairs = false;
            cls = 0;
            off = 0;
            if (roads.Length == 0 || up < StairUp) return 0;
            float road = 0, stair = 0, near = float.MaxValue, edge = RoadFadeM * (0.5f + 0.5f * noise.snoise(new float2(p.x, p.z) * 0.35f));
            for (int q = 0; q < roads.Length; q++)
            {
                var s = roads[q];
                float d = s.Distance(p.x, p.z) - s.HalfWidth + edge, w = 1 - math.smoothstep(-RoadFadeM, RoadFadeM, d);
                bool st = s.Steps != 0;
                if (st) stair = math.max(stair, w);
                else road = math.max(road, w);
                if (d >= near) continue;
                near = d;
                cls = st ? StairsCode : ObjectField.IsSquare(s) ? 3 : s.Kind == RoadSegment.Lane ? 2 : ObjectField.IsTrail(s) ? 0 : 1;
                float2 a = new float2(s.X0, s.Z0), ab = new float2(s.X1, s.Z1) - a, v = p.xz - a;
                float t = math.saturate(math.dot(v, ab) / math.max(math.dot(ab, ab), 1e-6f));
                off = v - ab * t;
            }
            float len = math.length(off);
            if (len > 64f) off *= 64f / len;
            road *= math.smoothstep(RoadUp, RoadUp + 0.15f, up);
            stair *= math.smoothstep(StairUp, StairUp + 0.15f, up);
            stairs = stair > road;
            return math.max(road, stair);
        }

        const int TilledCode = 4, StairsCode = 5;
        const float TilledFadeM = 0.25f;

        static float Tilled(NativeList<FeatureEdit> beds, float3 p, out float2 off)
        {
            float most = 0;
            off = 0;
            for (int q = 0; q < beds.Length; q++)
            {
                var e = beds[q];
                float2 ab = new float2(e.Bx - e.Ax, e.Bz - e.Az), v = p.xz - 0.5f * new float2(e.Ax + e.Bx, e.Az + e.Bz);
                float len = math.length(ab);
                float2 u = ab / len, side = new float2(-u.y, u.x);
                float across = math.dot(v, side), inside = math.min(0.5f * len - math.abs(math.dot(v, u)), e.W - math.abs(across));
                float w = math.smoothstep(-TilledFadeM, TilledFadeM, inside);
                if (w <= most) continue;
                most = w;
                off = side * across;
            }
            return most;
        }

        static float Ice(NativeEdits edits, NativeList<float2> light, float3 p, float cover, bool glass)
        {
            float inside = 0, lit = 0;
            for (int q = 0; q < edits.Count; q++)
            {
                ref var e = ref edits.Ref(q);
                if ((glass ? e.Obsidian : e.Ice) && e.CaveCarve) CaveDark.Add(e, light[q], p, ref inside, ref lit);
            }
            if (inside == 0) return 0;
            float warm = 0.5f + 0.5f * noise.snoise(p * 0.11f);
            return inside * math.smoothstep(0.5f, 3f, cover) * (1 - 0.85f * math.smoothstep(0.25f, 0.85f, lit + 0.25f * warm));
        }

        static bool TilesFine(NativeList<FeatureEdit> fines, float ts, float x, float z)
        {
            int xa = (int)math.floor(x / ts - 1e-3f), xb = (int)math.floor(x / ts + 1e-3f), za = (int)math.floor(z / ts - 1e-3f), zb = (int)math.floor(z / ts + 1e-3f);
            for (int tz = za; tz <= zb; tz++)
                for (int tx = xa; tx <= xb; tx++)
                {
                    bool any = false;
                    for (int q = 0; q < fines.Length && !any; q++) any = fines[q].FineIn(tx * ts, tz * ts, tx * ts + ts, tz * ts + ts);
                    if (!any) return false;
                }
            return true;
        }

        public void Execute()
        {
            ref var g = ref Chunk.Ground.Blob.Value;
            ref var look = ref Look.Value;
            var chunk = Chunk.Nets;
            int n = look.N, m = chunk.Cells, w = m + 1;
            float cm = g.CellMeters, top = n - 1, s = chunk.StepM;
            var columns = Chunk.Columns;
            var cached = Chunk.Read(Cells);
            var edits = new NativeEdits { Items = Edits };
            var light = Light;
            float x0m = chunk.X0 * s, z0m = chunk.Z0 * s, x1m = x0m + m * s, z1m = z0m + m * s;
            for (int p = 0; p < Slabs.Length; p++)
            {
                var row = Rows[p];
                for (int t = 0; t < row.Length; t++) Tris.Add(row[t]);
            }
            if (Edits.Length > 0)
            {
                var simp = new SimplifySink { Verts = Verts, Tris = Tris };
                Simplify.Faces(ref simp, Simplify.FaceToleranceM * s, x0m + 2 * s, z0m + 2 * s, x1m - s, z1m - s);
            }
            var crusts = new NativeEdits { Items = new NativeList<FeatureEdit>(Allocator.Temp) };
            for (int f = 0; f < g.Edits.Length; f++)
            {
                ref var e = ref g.Edits[f];
                if (!e.Crusts) continue;
                float ext = e.CrustExtent;
                if (e.Ax + ext > x0m && e.Ax - ext < x1m && e.Az + ext > z0m && e.Az - ext < z1m) crusts.Items.Add(e);
            }
            var fertile = new NativeEdits { Items = new NativeList<FeatureEdit>(Allocator.Temp) };
            for (int f = 0; f < g.Edits.Length; f++)
            {
                ref var e = ref g.Edits[f];
                if (!e.Oasis) continue;
                float ext = e.FertileExtent;
                if (e.Ax + ext > x0m && e.Ax - ext < x1m && e.Az + ext > z0m && e.Az - ext < z1m) fertile.Items.Add(e);
            }
            var beds = new NativeList<FeatureEdit>(Allocator.Temp);
            for (int f = 0; f < g.Edits.Length; f++)
            {
                ref var e = ref g.Edits[f];
                if (e.Tilled && e.Kind == FeatureEdit.Carve && e.MaxX > x0m - s && e.MinX < x1m + s && e.MaxZ > z0m - s && e.MinZ < z1m + s) beds.Add(e);
            }
            var roads = new NativeList<RoadSegment>(Allocator.Temp);
            for (int f = 0; f < g.Roads.Length; f++)
            {
                var r = g.Roads[f];
                if (r.Kind == RoadSegment.Tunnel || r.Kind == RoadSegment.Bridge) continue;
                float pad = r.HalfWidth + 2 * RoadFadeM;
                if (math.max(r.X0, r.X1) + pad > x0m && math.min(r.X0, r.X1) - pad < x1m && math.max(r.Z0, r.Z1) + pad > z0m && math.min(r.Z0, r.Z1) - pad < z1m) roads.Add(r);
            }

            bool stitch = Chunk.Tile ? Chunk.Fine : Chunk.Level < TerrainTree.Root;
            int per = Chunk.Tile ? NearField.FineTiles : 1;
            bool nx0 = Chunk.Ix % per == 0, nx1 = (Chunk.Ix + 1) % per == 0, nz0 = Chunk.Iz % per == 0, nz1 = (Chunk.Iz + 1) % per == 0;
            float ts = NearField.FineTileSize;
            var fines = new NativeList<FeatureEdit>(Allocator.Temp);
            for (int f = 0; Chunk.Fine && f < g.Edits.Length; f++)
                if (g.Edits[f].FineIn(x0m - ts, z0m - ts, x1m + ts, z1m + ts)) fines.Add(g.Edits[f]);
            var coarse = new CachedColumns(new GroundColumns { Ground = Chunk.Ground, StepM = 2 * s, Top = g.Top, Smooth = Chunk.Smooth }, chunk.X0 / 2 - 3, chunk.Z0 / 2 - 3, stitch ? m / 2 + 8 : 0);
            var near = new NativeEdits { Items = new NativeList<FeatureEdit>(Allocator.Temp) };
            var nearLight = new NativeList<float2>(Allocator.Temp);
            if (stitch && 2 * s <= ReliefStepM && g.RockBody.Length > 0) TerrainLayoutJob.Relief(ref g, coarse, chunk, true, near.Items, nearLight);
            for (int f = 0; stitch && f < g.Edits.Length; f++)
            {
                ref var e = ref g.Edits[f];
                if (e.MeshedIn(2 * s, x0m - m * s, z0m - m * s, x1m + m * s, z1m + m * s)) { near.Items.Add(e.AtStep(2 * s)); nearLight.Add(g.CaveLight[f]); }
            }

            int ringCount = 4 * m;
            var ring = new NativeArray<int>(ringCount, Allocator.Temp);
            int r0 = 0;
            for (int i = 0; i < m; i++) ring[r0++] = i;
            for (int k = 0; k < m; k++) ring[r0++] = k * w + m;
            for (int i = m; i > 0; i--) ring[r0++] = m * w + i;
            for (int k = m; k > 0; k--) ring[r0++] = k * w;
            var used = new NativeArray<int>(Verts.Length, Allocator.Temp);
            for (int t = 0; t < Tris.Length; t++) used[Tris[t]] = 1;
            var rim = new NativeArray<int>(ringCount, Allocator.Temp);
            float drop = s * 0.5f + 20f;
            var rimGap = new NativeArray<float>(ringCount, Allocator.Temp);
            for (int r = 0; r < ringCount; r++)
            {
                int c = 3 * ring[r], best = -1;
                float gap = float.MaxValue;
                for (int pass = 0; pass < 2 && best < 0; pass++)
                    for (int u = Ints[c + 2], e = u + Ints[c + 1] - Ints[c]; u < e; u++)
                    {
                        if (pass == 0 && used[u] == 0) continue;
                        var t = Verts[u].Pos;
                        float d = math.abs(columns.At(t.x, t.z) - t.y);
                        if (d < gap) { gap = d; best = u; }
                    }
                rim[r] = best;
                rimGap[r] = gap;
                used[best] = 1;
                var crest = Verts[best].Pos;
                for (int u = Ints[c + 2], e = u + Ints[c + 1] - Ints[c]; u < e; u++)
                    if (used[u] != 0 && Verts[u].Pos.y < crest.y && Verts[u].Pos.y > crest.y - drop) rimGap[r] = float.MaxValue;
            }

            var meta = new NativeList<int3>(Verts.Length / 4 + 16, Allocator.Temp);
            int kept = 0;
            for (int k = 0; k < w; k++)
                for (int i = 0; i < w; i++)
                {
                    int col = 3 * (k * w + i);
                    for (int v = Ints[col + 2], j = Ints[col], e = v + Ints[col + 1] - j; v < e; v++, j++)
                    {
                        if (used[v] == 0) { used[v] = -1; continue; }
                        used[v] = kept;
                        Verts[kept++] = Verts[v];
                        meta.Add(new int3(i, j, k));
                    }
                }
            Verts.Resize(kept, NativeArrayOptions.UninitializedMemory);
            for (int t = 0; t < Tris.Length; t++) Tris[t] = used[Tris[t]];
            for (int r = 0; r < ringCount; r++) rim[r] = used[rim[r]];
            var onRim = new NativeArray<byte>(kept, Allocator.Temp);
            for (int r = 0; r < ringCount; r++) onRim[rim[r]] = 1;
            var rimEdges = new NativeHashSet<int2>(2 * ringCount, Allocator.Temp);
            for (int t = 0; t + 2 < Tris.Length; t += 3)
                for (int q = 0; q < 3; q++)
                {
                    int a = Tris[t + q], b = Tris[t + (q + 1) % 3];
                    if (onRim[a] != 0 && onRim[b] != 0) rimEdges.Add(new int2(math.min(a, b), math.max(a, b)));
                }

            int room = math.min(near.Count, EditRow.Most), band = int.MinValue;
            Span<int> pick = stackalloc int[room];
            Span<float> minX = stackalloc float[room], maxX = stackalloc float[room];
            var reach = new EditRow { Pick = pick, MinX = minX, MaxX = maxX };
            var cells = new NativeList<StitchCell>(stitch ? kept / 2 + 16 : 1, Allocator.Temp);
            var cellIds = new NativeHashMap<int3, int>(cells.Capacity, Allocator.Temp);
            var cellOf = new NativeList<int>(stitch ? kept : 1, Allocator.Temp);
            for (int v = 0; stitch && v < kept; v++)
            {
                int i = meta[v].x, j = meta[v].y, k = meta[v].z;
                int bx = i == 0 && nx0 ? 1 : i == m && nx1 ? 2 : 0, bz = k == 0 && nz0 ? 4 : k == m && nz1 ? 8 : 0;
                int bits = bx != 0 && bz != 0 ? 16 << ((bx == 2 ? 1 : 0) + (bz == 8 ? 2 : 0)) : bx | bz;
                var p = Verts[v];
                var key = new int3(LodStitch.CellOf(chunk.X0 + i), j >> 1, LodStitch.CellOf(chunk.Z0 + k));
                if (!cellIds.TryGetValue(key, out int id))
                {
                    var made = new StitchCell();
                    if (key.z != band) LodStitch.Row(near, ref reach, 2 * s, band = key.z);
                    made.Cell = LodStitch.Cell(coarse, near, reach, 2 * s, key.x, key.y, key.z, out made.Point);
                    if (LodStitch.OnBorder(chunk, key.x, key.z)) LodStitch.Nearest(coarse, near, 2 * s, key.x, key.y, key.z, made.Cell, ref made.Point);
                    id = cells.Length;
                    cells.Add(made);
                    cellIds.Add(key, id);
                }
                var t = cells[id].Point;
                bool edge = LodStitch.OnEdge(i, k, m), hit = edge || LodStitch.Hits(cells[id].Cell, t, 2 * s, j, p.Pos.y);
                cellOf.Add(hit ? id : -1);
                float3 tp = hit ? new float3(t.X, t.Y, t.Z) : p.Pos, tn = hit ? new float3(t.NX, t.NY, t.NZ) : p.Normal;
                p.StitchNormal = new half4(new float4(tn, 0));
                p.Stitch = new float4(tp, bits);
                if (edge && Chunk.Fine && !TilesFine(fines, ts, x0m + i * s, z0m + k * s)) { p.Pos = tp; p.Normal = tn; }
                Verts[v] = p;
            }
            int runs = Chunk.Fine && !Chunk.Tile ? NearField.FineTiles : 1, run = m / 2 / runs;
            var seam = new TerrainSeam { Ints = Ints, Nodes = Nodes, Coarse = coarse, Near = near, Cells = cells, Ids = cellIds, CellOf = cellOf, Tris = Tris, Verts = Verts, StepM = 2 * s };
            for (int q = 0; stitch && q < 4 * runs; q++)
            {
                int side = q & 3, start = (q >> 2) * run;
                float across = (side & 1) * m * s, along = (2 * start + run) * s;
                if (Chunk.Fine && TilesFine(fines, ts, x0m + (side < 2 ? across : along), z0m + (side < 2 ? along : across))) continue;
                seam.Bits = Chunk.Fine ? 0 : (1 << side) + TerrainTree.SeamBit;
                LodStitch.Close(ref seam, chunk, side, start, start + run, coarse, near);
            }

            float3 lo = float.MaxValue, hi = float.MinValue;
            for (int v = 0; v < Verts.Length; v++)
            {
                var p = Verts[v];
                float gx = math.clamp(p.Pos.x / cm, 0, top), gy = math.clamp(p.Pos.z / cm, 0, top);
                int ax = math.min((int)gx, n - 2), ay = math.min((int)gy, n - 2), a = ay * n + ax;
                ref var offs = ref look.Offsets.Length != 0 ? ref look.Offsets : ref g.Offset;
                float off = TerrainLook.Bilinear(offs[a], offs[a + 1], offs[a + n], offs[a + n + 1], gx - ax, gy - ay);
                var col = TerrainLook.Shade(look.ColorAt(gx, gy), p.Pos.y, TerrainLook.Bilinear(look.Beach[a], look.Beach[a + 1], look.Beach[a + n], look.Beach[a + n + 1], gx - ax, gy - ay), look.Bare(gx, gy));
                float cover = Cover(edits, cached, s, p.Pos, p.Normal.y, out float stone, out float boulderBase, out bool boulder, out bool earth, out float rock), lift = earth ? 0 : Lift(cover) * (1 - Sand(edits, p.Pos)), mix = Mix(col.w, lift, stone, rock);
                stone *= 1 - math.max(rock, 0);
                p.Color = new float4(col.xyz, 1 + stone);
                bool stairs = false;
                int cls = 0;
                float2 lane = 0;
                float road = cover > 0.5f && !earth ? 0 : Road(roads, p.Pos, p.Normal.y, out stairs, out cls, out lane);
                if (road <= 0.01f && beds.Length != 0)
                {
                    road = Tilled(beds, p.Pos, out lane);
                    cls = TilledCode;
                    stairs = false;
                }
                p.Lane = new half2(lane);
                p.Strata = new float4(off + stone * (boulderBase - p.Pos.y), mix, cover, road > 0.01f ? -1 - 2 * (stairs ? StairsCode : cls == StairsCode ? 1 : cls) - road : Sinter(edits, crusts, p.Pos, cover));
                float peat = Peat(edits, p.Pos), ice = peat > 0 ? 0 : Ice(edits, light, p.Pos, cover, false), glass = peat > 0 || ice > 0.01f ? 0 : Ice(edits, light, p.Pos, cover, true), coat = math.max(ice, glass);
                float green = peat > 0 || coat > 0.01f ? 0 : Fertile(fertile, p.Pos);
                p.Stitch.w = math.floor(p.Stitch.w) + (boulder ? TerrainTree.BoulderBit : 0) + (earth ? TerrainTree.VariantBit * (SurfaceVariant.Cut + 1) : 0) + (glass > 0.01f || green > 0.01f ? TerrainTree.GlassBit : 0) + (coat > 0.01f ? 0.51f + 0.489f * coat : green > 0.01f ? 0.5f * green : 0.5f * peat);
                float dark = Dark(edits, light, p.Pos, cover);
                p.Dark = new half2(new float2(dark, dark));
                int cell = stitch ? cellOf[v] : -1;
                if (cell >= 0 && cells[cell].Shaded)
                {
                    var far = cells[cell];
                    p.StitchNormal = far.Normal;
                    p.StitchColor = far.Color;
                    p.Dark.y = far.Dark;
                }
                else if (stitch)
                {
                    float3 sn = new float4(p.StitchNormal).xyz;
                    float sx = math.clamp(p.Stitch.x / cm, 0, top), sz = math.clamp(p.Stitch.z / cm, 0, top);
                    int bx = math.min((int)sx, n - 2), bz = math.min((int)sz, n - 2), b = bz * n + bx;
                    var sc = TerrainLook.Shade(look.ColorAt(sx, sz), p.Stitch.y, TerrainLook.Bilinear(look.Beach[b], look.Beach[b + 1], look.Beach[b + n], look.Beach[b + n + 1], sx - bx, sz - bz), look.Bare(sx, sz));
                    float sCover = Cover(near, coarse, 2 * s, p.Stitch.xyz, sn.y, out float sStone, out _, out _, out bool sEarth, out float sRock), sLift = sEarth ? 0 : Lift(sCover) * (1 - Sand(near, p.Stitch.xyz));
                    p.StitchNormal = new half4(new float4(sn, Mix(sc.w, sLift, sStone, sRock)));
                    p.StitchColor = new half4(new float4(sc.xyz, 1 + sStone * (1 - math.max(sRock, 0))));
                    p.Dark.y = (half)Dark(near, nearLight, p.Stitch.xyz, sCover);
                    if (cell >= 0)
                    {
                        ref var made = ref cells.ElementAt(cell);
                        made.Shaded = true;
                        made.Normal = p.StitchNormal;
                        made.Color = p.StitchColor;
                        made.Dark = p.Dark.y;
                    }
                }
                lo = math.min(lo, p.Pos);
                hi = math.max(hi, p.Pos);
                if (v >= kept && p.Stitch.w >= TerrainTree.SeamBit) p.Pos = Verts[v - (v - kept) % 4].Pos;
                Verts[v] = p;
            }

            int first = Verts.Length;
            for (int r = 0; r < ringCount; r++)
            {
                var v = Verts[rim[r]];
                v.Pos.y -= drop;
                v.Stitch.y -= drop;
                v.Stitch.w += TerrainTree.SkirtBit;
                Verts.Add(v);
                lo = math.min(lo, v.Pos);
            }
            for (int r = 0; r < ringCount; r++)
            {
                if (math.max(rimGap[r], rimGap[(r + 1) % ringCount]) > drop) continue;
                int a = rim[r], b = rim[(r + 1) % ringCount];
                if (!rimEdges.Contains(new int2(math.min(a, b), math.max(a, b))) && math.abs(Verts[a].Pos.y - Verts[b].Pos.y) > s) continue;
                int a2 = first + r, b2 = first + (r + 1) % ringCount;
                Tris.Add(a); Tris.Add(b); Tris.Add(a2);
                Tris.Add(b); Tris.Add(b2); Tris.Add(a2);
            }
            Bounds[0] = lo;
            Bounds[1] = hi;
            var raw = Verts.AsArray().Reinterpret<byte>(UnsafeUtility.SizeOf<TerrainVertex>());
            int size = UnsafeUtility.SizeOf<TerrainPacked>();
            for (int v = 0; v < Verts.Length; v++) raw.ReinterpretStore(v * size, TerrainPacked.Of(Verts[v], stitch));
        }
    }

    [BurstCompile]
    struct TerrainSelectJob : IJob
    {
        public TerrainTree Tree;
        public NativeHashSet<int> Split;
        [ReadOnly] public NativeHashSet<int> Fine;
        public NativeList<TerrainLeaf> Leaves;
        public float3 Eye;
        public float Allowed;
        [ReadOnly] public NativeArray<float4> Planes;

        float SplitDistance(int key)
        {
            var b = Tree.Box(key);
            float d = math.max(1f, math.distance(Eye, math.clamp(Eye, b.Min, b.Max)));
            return Offscreen(b) ? d * OffscreenScale : d;
        }

        bool Offscreen(AABB b)
        {
            float3 c = 0.5f * (b.Min + b.Max), e = 0.5f * (b.Max - b.Min);
            for (int p = 0; p < Planes.Length; p++)
                if (math.dot(Planes[p].xyz, c) + math.dot(math.abs(Planes[p].xyz), e) + Planes[p].w < 0) return true;
            return false;
        }

        public const float OffscreenScale = 2f;
        public const float OffscreenOrder = 8f;

        public void Execute()
        {
            Split.Clear();
            var stack = new NativeList<int>(256, Allocator.Temp);
            PushRoots(ref stack);
            while (stack.Length > 0)
            {
                int key = stack[stack.Length - 1];
                stack.RemoveAt(stack.Length - 1);
                int l = Tree.Level(key);
                if (l == 0 || Tree.Sunk(key) || TerrainTree.Step(l) <= Allowed * SplitDistance(key)) continue;
                Split.Add(key);
                PushChildren(ref stack, key);
            }
            for (bool changed = true; changed;)
            {
                changed = false;
                Collect(ref stack);
                for (int k = 0; k < Leaves.Length; k++)
                {
                    int key = Leaves[k].Key, l = Tree.Level(key);
                    var c = Tree.Cell(key, l);
                    int lb = l == 0 && Fine.Contains(key) ? -1 : l;
                    float s = TerrainTree.Size(l), x0 = c.x * s - 0.5f, z0 = c.y * s - 0.5f, x1 = c.x * s + s + 0.5f, z1 = c.y * s + s + 0.5f, cx = c.x * s + 0.5f * s, cz = c.y * s + 0.5f * s;
                    changed |= Balance(x0, cz, lb) | Balance(x1, cz, lb) | Balance(cx, z0, lb) | Balance(cx, z1, lb);
                    changed |= Balance(x0, z0, lb) | Balance(x1, z0, lb) | Balance(x0, z1, lb) | Balance(x1, z1, lb);
                }
            }
            Leaves.Sort();
        }

        bool Balance(float x, float z, int l)
        {
            int nb = LeafAt(x, z, out int nl);
            if (nb < 0 || nl <= l + 1) return false;
            Split.Add(nb);
            return true;
        }

        int LeafAt(float x, float z, out int l)
        {
            l = TerrainTree.Root;
            int key = Tree.At(x, z, l);
            if (key < 0) return -1;
            while (l > 0 && Split.Contains(key)) key = Tree.At(x, z, --l);
            return key;
        }

        void PushRoots(ref NativeList<int> stack)
        {
            int d = Tree.Dim[TerrainTree.Root];
            for (int iz = 0; iz < d; iz++)
                for (int ix = 0; ix < d; ix++) stack.Add(Tree.Key(TerrainTree.Root, ix, iz));
        }

        void PushChildren(ref NativeList<int> stack, int key)
        {
            for (int q = 0; q < 4; q++)
            {
                int c = Tree.Child(key, q);
                if (c >= 0) stack.Add(c);
            }
        }

        void Collect(ref NativeList<int> stack)
        {
            Leaves.Clear();
            stack.Clear();
            PushRoots(ref stack);
            while (stack.Length > 0)
            {
                int key = stack[stack.Length - 1];
                stack.RemoveAt(stack.Length - 1);
                if (Split.Contains(key)) PushChildren(ref stack, key);
                else
                {
                    bool off = Offscreen(Tree.Box(key));
                    Leaves.Add(new TerrainLeaf { Key = key, Dist = Tree.Distance(key, Eye) * (off ? OffscreenOrder : 1f), Offscreen = off });
                }
            }
        }
    }

    [BurstCompile]
    struct TerrainDrawJob : IJob
    {
        public TerrainTree Tree;
        [ReadOnly] public NativeHashMap<int, TerrainNode> Nodes;
        [ReadOnly] public NativeHashSet<int> Split;
        [ReadOnly] public NativeList<int> Roots;
        public NativeHashSet<int> Drawn;
        public NativeList<int> Wants;
        public NativeArray<int> Stats;
        public bool Balanced;
        public const int Jumps = 0, Held = 1, StatCount = 2;

        public void Execute()
        {
            var held = new NativeHashSet<int>(64, Allocator.Temp);
            Wants.Clear();
            while (true)
            {
                Drawn.Clear();
                for (int r = 0; r < Roots.Length; r++) Draw(Roots[r], held);
                int count = held.Count, jumps = CountJumps(held);
                Stats[Jumps] = jumps;
                if (jumps == 0 || !Balanced || held.Count == count) break;
            }
            Stats[Held] = held.Count;
        }

        bool Built(int key) => Nodes.TryGetValue(key, out var v) && v.Built != 0;

        int CountJumps(NativeHashSet<int> held)
        {
            int jumps = 0;
            var keys = Drawn.ToNativeArray(Allocator.Temp);
            for (int k = 0; k < keys.Length; k++)
            {
                int key = keys[k], l = Tree.Level(key);
                if (l > TerrainTree.Root - 2) continue;
                var c = Tree.Cell(key, l);
                float s = TerrainTree.Size(l), x0 = c.x * s - 0.5f, z0 = c.y * s - 0.5f, x1 = c.x * s + s + 0.5f, z1 = c.y * s + s + 0.5f, cx = c.x * s + 0.5f * s, cz = c.y * s + 0.5f * s;
                if (Jump(held, key, l, x0, cz) || Jump(held, key, l, x1, cz) || Jump(held, key, l, cx, z0) || Jump(held, key, l, cx, z1)) jumps++;
            }
            return jumps;
        }

        bool Jump(NativeHashSet<int> held, int key, int l, float x, float z)
        {
            int nb = DrawnAt(x, z, out int nl);
            if (nb < 0 || nl <= l + 1) return false;
            if (!Balanced) return true;
            int toward = Tree.At(x, z, nl - 1);
            Want(toward);
            for (int q = 0; q < 4; q++) Want(Tree.Child(nb, q));
            int a = key;
            while (a >= 0 && Tree.Level(a) < nl - 1) a = Tree.Parent(a);
            while (a >= 0 && !Built(a)) a = Tree.Parent(a);
            if (a >= 0) held.Add(a);
            return true;
        }

        void Want(int key)
        {
            if (key < 0 || Built(key) || !Split.Contains(Tree.Parent(key)) || Coverable(key)) return;
            for (int i = 0; i < Wants.Length; i++) if (Wants[i] == key) return;
            Wants.Add(key);
        }

        int DrawnAt(float x, float z, out int l)
        {
            for (l = TerrainTree.Root; l >= 0; l--)
            {
                int key = Tree.At(x, z, l);
                if (key < 0) return -1;
                if (Drawn.Contains(key)) return key;
            }
            return -1;
        }

        bool Coverable(int key)
        {
            if (Built(key)) return true;
            if (!Split.Contains(key)) return false;
            for (int q = 0; q < 4; q++)
            {
                int c = Tree.Child(key, q);
                if (c >= 0 && !Coverable(c)) return false;
            }
            return true;
        }

        void Draw(int key, NativeHashSet<int> held)
        {
            if (Split.Contains(key) && !held.Contains(key))
            {
                bool all = true;
                for (int q = 0; q < 4 && all; q++)
                {
                    int c = Tree.Child(key, q);
                    all = c < 0 || Coverable(c);
                }
                if (all)
                {
                    for (int q = 0; q < 4; q++)
                    {
                        int c = Tree.Child(key, q);
                        if (c >= 0) Draw(c, held);
                    }
                    return;
                }
            }
            if (Built(key)) Drawn.Add(key);
        }
    }

    [BurstCompile]
    struct TerrainNodesJob : IJob
    {
        public TerrainTree Tree;
        public NativeHashMap<int, TerrainNode> Nodes;
        [ReadOnly] public NativeHashSet<int> Drawn, Split, Fine;
        public NativeHashSet<int> Seen;
        public NativeList<TerrainWrite> Writes;
        public NativeList<int> Evicts;
        public NativeArray<int> Stats;
        public Detail.ShadowMap Map;
        public float3 Eye;
        public float2 Upsun;
        public float Reach, TanE, Allowed, Quality;
        public bool HideSunk;
        public int CastMask;
        public const float MorphStart = 0.6f;
        public const int EvictBudget = 32, Version = 0, Sunk = 1, Vertices = 2, Casting = 3, CastVertices = 4, Shadows = 5, Hidden = 6, Levels = 7, CastLevels = Levels + TerrainTree.Levels, StatCount = CastLevels + TerrainTree.Levels;

        public void Execute()
        {
            bool changed = Drawn.Count != Seen.Count;
            if (!changed)
                foreach (int key in Drawn)
                    if (!Seen.Contains(key)) { changed = true; break; }
            if (changed)
            {
                Seen.Clear();
                foreach (int key in Drawn) Seen.Add(key);
                Stats[Version]++;
            }
            int version = Stats[Version];
            for (int k = Version + 1; k < StatCount; k++) Stats[k] = 0;
            Writes.Clear();
            Evicts.Clear();
            var keys = Nodes.GetKeyArray(Allocator.Temp);
            float floor = float.MaxValue;
            if (Reach > 0)
                for (int i = 0; i < keys.Length; i++)
                {
                    if (Nodes[keys[i]].Built == 0) continue;
                    MinMaxAABB fb = Tree.Box(keys[i]);
                    if (fb.Min.y < floor && math.length(math.max(0, math.max(fb.Min - Eye, Eye - fb.Max))) < Reach) floor = fb.Min.y;
                }
            for (int i = 0; i < keys.Length; i++)
            {
                int key = keys[i];
                var nd = Nodes[key];
                if (nd.Built == 0) continue;
                bool want = Drawn.Contains(key);
                if (!want && !InTree(key))
                {
                    if (Evicts.Length >= EvictBudget && (nd.Drawn != 0 || nd.Cast != 0))
                    {
                        if (nd.Drawn != 0) Show(nd.Entity, 0);
                        if (nd.Cast != 0) Show(nd.Caster, 0);
                        Stats[Hidden] += nd.Drawn + nd.Cast;
                        nd.Drawn = 0;
                        nd.Cast = 0;
                        Nodes[key] = nd;
                    }
                    Evicts.Add(key);
                    continue;
                }
                bool show = want && !(HideSunk && Tree.Sunk(key));
                Stats[Sunk] += want && !show ? 1 : 0;
                if (show != (nd.Drawn != 0))
                {
                    nd.Drawn = show ? 1 : 0;
                    Show(nd.Entity, nd.Drawn);
                }
                MinMaxAABB nb = Tree.Box(key);
                int level = Tree.Level(key);
                int cast = show && (CastMask >> level & 1) != 0 && CastsNear(nb, floor) && Resolved(nb, nd.Cast != 0) ? 1 : 0;
                if (cast != nd.Cast)
                {
                    Show(nd.Caster, cast);
                    Stats[Shadows]++;
                }
                nd.Cast = cast;
                Stats[Casting] += cast;
                Stats[CastVertices] += cast * nd.Vertices;
                Stats[CastLevels + level] += cast;
                if (show)
                {
                    int l = level;
                    Stats[Levels + l]++;
                    Stats[Vertices] += nd.Vertices;
                    bool thin = l == 0 && Fine.Contains(key);
                    int mask = nd.Stitch;
                    if (mask < 0 || nd.StitchSeen != version)
                    {
                        mask = StitchMask(key, l, thin);
                        nd.StitchSeen = version;
                    }
                    float end = thin ? TerrainTree.Step(0) / Allowed : l < TerrainTree.Root ? TerrainTree.Step(l + 1) / Allowed : 0;
                    if (mask != nd.Stitch || end != nd.MorphEnd)
                    {
                        var stitch = new float4(mask, MorphStart * end, end, thin ? TerrainTree.FineStep : TerrainTree.Step(l));
                        Writes.Add(new TerrainWrite { Entity = nd.Entity, Kind = 1, Value = stitch });
                        Writes.Add(new TerrainWrite { Entity = nd.Caster, Kind = 1, Value = stitch });
                        nd.Stitch = mask;
                        nd.MorphEnd = end;
                    }
                }
                Nodes[key] = nd;
            }
        }

        void Show(Entity e, int on) => Writes.Add(new TerrainWrite { Entity = e, Kind = 0, Value = on });

        bool InTree(int key)
        {
            int parent = Tree.Parent(key);
            return parent < 0 || Split.Contains(parent);
        }

        int DrawnLevel(float x, float z)
        {
            for (int l = TerrainTree.Root; l >= 0; l--)
            {
                int key = Tree.At(x, z, l);
                if (key < 0) return -1;
                if (Drawn.Contains(key)) return l;
            }
            return -1;
        }

        bool FineAt(float x, float z)
        {
            int k = Tree.At(x, z, 0);
            return k >= 0 && Fine.Contains(k);
        }

        int StitchMask(int key, int l, bool thin)
        {
            var c = Tree.Cell(key, l);
            float s = TerrainTree.Size(l), x0 = c.x * s, z0 = c.y * s, x1 = x0 + s, z1 = z0 + s, o = 0.5f;
            float xa = x0 + 0.25f * s, xb = x0 + 0.75f * s, za = z0 + 0.25f * s, zb = z0 + 0.75f * s;
            int mask = 0;
            mask |= Edge(x0 - o, za, x0 - o, zb, l, 1, thin);
            mask |= Edge(x1 + o, za, x1 + o, zb, l, 2, thin);
            mask |= Edge(xa, z0 - o, xb, z0 - o, l, 4, thin);
            mask |= Edge(xa, z1 + o, xb, z1 + o, l, 8, thin);
            for (int q = 0; q < 4; q++)
            {
                float xo = (q & 1) == 0 ? x0 - o : x1 + o, xi = (q & 1) == 0 ? x0 + o : x1 - o;
                float zo = (q & 2) == 0 ? z0 - o : z1 + o, zi = (q & 2) == 0 ? z0 + o : z1 - o;
                mask |= Edge(xo, zi, xi, zo, l, 16 << q, thin) | Edge(xo, zo, xo, zo, l, 16 << q, thin);
            }
            return mask;
        }

        int Edge(float xa, float za, float xb, float zb, int l, int bit, bool thin)
        {
            int a = DrawnLevel(xa, za), b = DrawnLevel(xb, zb), mask = 0;
            bool fa = a == 0 && FineAt(xa, za), fb = b == 0 && FineAt(xb, zb);
            if (a > l || b > l || thin && (a == 0 && !fa || b == 0 && !fb)) mask |= bit;
            if ((a >= 0 && a < l) || (b >= 0 && b < l) || l == 0 && !thin && (fa || fb)) mask |= bit << 8;
            return mask;
        }

        bool Resolved(MinMaxAABB nb, bool was)
        {
            float dist = math.length(math.max(0, math.max(nb.Min - Eye, Eye - nb.Max)));
            return Map.Holds(math.cmax(nb.Max - nb.Min), dist, Quality, was);
        }

        bool CastsNear(MinMaxAABB nb, float floor)
        {
            float run = (nb.Max.y - math.min(floor, nb.Min.y)) / TanE;
            int steps = (int)math.clamp(math.ceil(run / math.max(math.cmin((nb.Max - nb.Min).xz), 1e-3f)), 1, 16);
            for (int k = 0; k <= steps; k++)
            {
                float2 o = -Upsun * run * k / steps;
                float3 shift = new float3(o.x, 0, o.y);
                if (math.length(math.max(0, math.max(nb.Min + shift - Eye, Eye - nb.Max - shift))) < Reach) return true;
            }
            return false;
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [CreateAfter(typeof(ClientMapSystem))]
    public partial class TerrainViewSystem : SystemBase
    {
        TerrainViewDef quads = new TerrainViewDef();
        const int LakeCells = 32;
        const int LakeBatch = 256;
        const float SunkClarities = 10f;
        static readonly float NearGroundM = TerrainTree.Size(0);
        public float ApplyMs = 4f;
        public bool SmoothOnly;
        public static bool Casting = true, HideSunk = true, SprayShadows = true;
        public static int CastMask = -1;
        public static long ChunkBytes, NativeBytes;
        public static int ChunksApplied, NativeAllocs, MeshesMade, MeshesDestroyed;
        public static int JumpFrames, JumpMax, JumpNow, HeldFrames, HeldMax, HeldNow, WantsRequested;
        float viewPpm = 1000, viewQuality = 1;
        GeneratedWorld lakeWorld;
        float swellAmp, swellFinePx;
        int2[] swellCell;
        Entity[] swellEntity;
        Mesh[] swellMesh;
        BatchMeshID[] swellId;
        NativeList<LakeBlock> lakeBlocks;
        NativeList<int> swellFlips;
        JobHandle swellHandle;
        bool swellScheduled;
        Task<StaticPack> swelling;
        StaticPack swellPack;
        readonly List<(Mesh Mesh, BatchMeshID Id)> swellRetire = new List<(Mesh, BatchMeshID)>();
        readonly MeshPool swellPool = new MeshPool();
        int swellBehind, swellRebuilds;

        sealed class Prepared
        {
            public BlobBuilder Look;
            public StrataLook Strata;
            public Func<NativeArray<float>, FieldLook> Field;
            public int[] Offset, Dim;
            public float2[] Range;
            public float Deep;
            public LoadTimes Times;
        }

        struct Pending
        {
            public int Key, Generation;
            public JobHandle Handle;
            public NativeList<TerrainVertex> Verts;
            public NativeList<int> Tris;
            public NativeArray<float3> Bounds;
            public TerrainBuild Build;
            public int VertCap, TriCap;
            public long BuildBytes;

            public bool Big => Verts.Capacity > 4 * TerrainTree.Vertices;

            public void Trim()
            {
                Verts.Clear();
                Verts.Capacity = TerrainTree.Vertices;
                Tris.Clear();
                Tris.Capacity = TerrainTree.Indices;
                Build.TileVerts.Clear();
                Build.TileVerts.Capacity = 256;
                Build.TileTris.Clear();
                Build.TileTris.Capacity = 1024;
            }

            public void Dispose()
            {
                Verts.Dispose();
                Tris.Dispose();
                Bounds.Dispose();
                Build.Dispose();
            }
        }

        Task<Prepared> preparing;
        sealed class StaticPack : IDisposable
        {
            public readonly MeshPack Pack = new MeshPack();
            public readonly List<(BatchMaterialID Mat, float Pad, bool Cast)> Kinds = new List<(BatchMaterialID, float, bool)>();
            public MeshBatch Batch;
            public int Steam, Pools;
            public LoadTimes Times;
            public readonly Dictionary<int, int> Swells = new Dictionary<int, int>();
            public readonly List<(int2 Cell, bool Fine, float3 Lo, float3 Hi)> SwellBlocks = new List<(int2, bool, float3, float3)>();

            readonly List<(MeshParts, int, bool)> queued = new List<(MeshParts, int, bool)>();

            public void Add(MeshParts part, BatchMaterialID mat, float pad, bool cast, bool lean = false)
            {
                if (part == null) return;
                queued.Add((part, Kinds.Count, lean));
                Kinds.Add((mat, pad, cast));
            }

            public void Flush()
            {
                Pack.Add(queued);
                queued.Clear();
            }

            public void Dispose()
            {
                Batch?.Dispose();
                Pack.Dispose();
            }
        }

        Task<StaticPack> packing, steaming;
        StaticPack water, springs;
        bool steamDone;
        readonly Dictionary<(BatchMaterialID, bool), Entity> staticPrototypes = new Dictionary<(BatchMaterialID, bool), Entity>();
        readonly List<Mesh> pumped = new List<Mesh>();
        readonly List<int> pumpedIds = new List<int>();
        bool hasMist;
        Light sun;
        IEnumerator<string> loading;
        public bool Loading => loading != null || look.IsCreated;
        Prepared prepared;
        TerrainLook.FieldUpload upload;
        Task<FieldLook> fielding;
        NativeArray<float> fieldHeights;
        JobHandle fieldHandle;
        bool fieldScheduled;
        long fieldAt;
        const int UploadBytes = 2 << 20;
        BlobAssetReference<TerrainLookData> look, lookReady;
        BlobBake<TerrainLookData> lookBake;
        TerrainTree tree;
        NativeHashMap<int, TerrainNode> nodes;
        NativeHashSet<int> split, drawn, drawNext, fine;
        NativeHashSet<int2> fineTiles;
        NativeList<TerrainLeaf> leaves;
        readonly HashSet<int> eyeChain = new();
        NativeList<int> roots;
        NativeList<Entity> spare;
        Entity prototype, casterPrototype;
        const int SpareBatch = 64, SpareFill = 256;
        static readonly int[] PoolPerKilonode = { 69, 206, 111, 94, 94, 103, 129, 19, 15, 1 };
        readonly int[] poolTarget = new int[TerrainTree.Tiers];
        float poolAllowed;
        const int PoolReach = 2;
        const int PoolSlack = 16;
        NativeArray<int> zeros;
        readonly List<Mesh>[] pool = Lists<Mesh>();
        readonly List<BatchMeshID>[] poolIds = Lists<BatchMeshID>();
        readonly int[] created = new int[TerrainTree.Tiers];
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;
        NativeArray<float4> planes;
        readonly Plane[] frustum = new Plane[6];
        JobHandle lodHandle, nodesHandle;
        bool lodScheduled, selected, nodesScheduled, drawSteady;
        NativeHashSet<int> drawnSeen;
        NativeList<TerrainWrite> nodeWrites;
        NativeList<int> nodeEvicts;
        NativeArray<int> nodeStats, drawStats;
        NativeList<int> drawWants;
        int splitSeen, drawVersion;
        float3 lodEye;
        quaternion lodTurn;
        float lodFov = -1f;
        readonly Dictionary<int, Mesh> meshes = new Dictionary<int, Mesh>();
        readonly List<int> builtKeys = new List<int>();
        readonly List<Pending> pending = new List<Pending>(), buffers = new List<Pending>();
        readonly List<Mesh> statics = new List<Mesh>();
        int shownDrawn, shownSunk, shownWanted, shownBehind, shownVertices, shownCasting, shownCast;
        readonly int[] shownLevels = new int[TerrainTree.Levels], castLevels = new int[TerrainTree.Levels];
        readonly Stopwatch frame = new Stopwatch(), since = new Stopwatch();
        EntitiesGraphicsSystem graphics;
        BatchMaterialID material, farMaterial, waterMaterial, seaMaterial, mistMaterial;
        Material farMat;
        int farLevel = TerrainTree.Levels, farWant = TerrainTree.Levels;
        Ground ground;
        int frameVertices, built, evicted, generation, poolMisses, oddBuilt;
        readonly HashSet<int> aborted = new HashSet<int>();
        bool ready, rootsReady, rootsMarked, builtSmooth;
        float worstMs, worstLoadMs, worstLodsMs, worstCollectMs;
        string loadPart = "";
        LoadTimes readyTimes;
        double partUpload, partCollect, partRoots, partStatics, partSteam, partClock, partLods, lodRequests, lodDraw, lodNodes, lodApply, lodEvictMs;
        int lodEvicts, lodDeferred, lodShadows;

        NativeList<TerrainWrite> writes;
        ComponentLookup<MaterialMeshInfo> meshLookup;
        ComponentLookup<RenderBounds> boundsLookup;
        ComponentLookup<TerrainStitch> stitchLookup;

        protected override void OnCreate()
        {
            meshLookup = GetComponentLookup<MaterialMeshInfo>();
            boundsLookup = GetComponentLookup<RenderBounds>();
            stitchLookup = GetComponentLookup<TerrainStitch>();
            if (World.Name != GameSettings.ViewClient) Enabled = false;
            else RenderPipelineManager.beginCameraRendering += Eye;
        }

        static void Eye(ScriptableRenderContext ctx, Camera cam) => Shader.SetGlobalVector(EyeId, cam.transform.position);

        protected override void OnUpdate()
        {
            frame.Restart();
            frameVertices = 0;
            if (look.IsCreated)
            {
                if (nodesScheduled && !nodesHandle.IsCompleted) return;
                lodApply = lodEvictMs = 0;
                lodEvicts = lodDeferred = lodShadows = 0;
                if (nodesScheduled) ApplyNodes();
                if (SmoothOnly != builtSmooth) Reset();
                if (fielding != null && fielding.IsCompleted) TakeField();
                while (upload != null)
                {
                    if (upload.Step()) upload = null;
                    else if (ready || frame.Elapsed.TotalMilliseconds >= ApplyMs) break;
                }
                double tu = frame.Elapsed.TotalMilliseconds;
                Collect();
                TopUp();
                double tc = frame.Elapsed.TotalMilliseconds;
                Roots();
                double tr = frame.Elapsed.TotalMilliseconds;
                Statics();
                double tw = frame.Elapsed.TotalMilliseconds;
                Steam();
                double tm = frame.Elapsed.TotalMilliseconds;
                Clock();
                double ts = frame.Elapsed.TotalMilliseconds;
                lodRequests = lodDraw = lodNodes = 0;
                Lods();
                Swells();
                double lm = frame.Elapsed.TotalMilliseconds - ts + lodApply;
                loadPart = null;
                (partUpload, partCollect, partRoots, partStatics, partSteam, partClock, partLods) = (tu, tc - tu, tr - tc, tw - tr, tm - tw, ts - tm, lm);
                Flush();
                if (lm > worstLodsMs) { worstLodsMs = (float)lm; GameStatus.Lines["terrain~lods"] = $"terrain worst lods {lm:F1} ms ({stage}: {LodParts()})"; }
                if (tc - tu > worstCollectMs) { worstCollectMs = (float)(tc - tu); GameStatus.Lines["terrain~collect"] = $"terrain worst collect {tc - tu:F1} ms ({stage}, {frameVertices} vertices)"; }
            }
            else
            {
                loadPart = "load";
                if (loading == null && preparing != null && preparing.IsCompleted) loading = Load();
                if (loading != null)
                {
                    bool more = loading.MoveNext();
                    loadPart = more ? $"load {loading.Current}" : "load natives";
                    if (!more) loading = null;
                    float lt = (float)frame.Elapsed.TotalMilliseconds;
                    if (lt > worstLoadMs) { worstLoadMs = lt; GameStatus.Lines["terrain~load"] = $"terrain worst load step {lt:F1} ms ({loadPart})"; }
                }
                else if (preparing == null) Begin();
            }
            float ms = (float)frame.Elapsed.TotalMilliseconds;
            GameStatus.TerrainMs = ms;
            GameStatus.TerrainStage = stage;
            GameStatus.TerrainVertices = frameVertices;
            if (ms > worstMs) { worstMs = ms; GameStatus.Lines["terrain~"] = $"terrain worst update {worstMs:F1} ms ({stage}: {Parts()})"; }
        }

        string Status() => $"terrain nodes {shownDrawn} drawn, {shownSunk} sunk hidden, {shownWanted} wanted, {shownBehind} behind, {built} built, {built - evicted} live, {shownVertices} drawn vertices, {shownCasting} casting ({shownCast} vertices), by level {string.Join("/", shownLevels)}, casting by level {string.Join("/", castLevels)}, balance jumps {JumpNow} now, {JumpFrames} frames max {JumpMax}, held {HeldNow} now, {HeldFrames} frames max {HeldMax}, {WantsRequested} wants";

        string Parts() => loadPart ?? $"upload {partUpload:F1}, collect {partCollect:F1}, roots {partRoots:F1}, statics {partStatics:F1}, steam {partSteam:F1}, clock {partClock:F1}, lods {partLods:F1} ms ({LodParts()}), {frameVertices} vertices";

        string LodParts() => $"requests {lodRequests:F1}, draw {lodDraw:F1}, nodes {lodNodes:F1}, apply {lodApply:F1} [evict {lodEvicts} {lodEvictMs:F1} ms, {lodDeferred} deferred, shadow {lodShadows}]";

        static readonly int MistPxId = Shader.PropertyToID("_StabbyMistPx"), ColumnPxId = Shader.PropertyToID("_StabbyColumnPx"), ClockId = Shader.PropertyToID("_StabbyClock");
        static readonly int ShadowPxId = Shader.PropertyToID("_StabbyShadowPx"), ShadowEyeId = Shader.PropertyToID("_StabbyShadowEye"), EyeId = Shader.PropertyToID("_StabbyEye");
        static readonly int CurtainPxId = Shader.PropertyToID("_StabbyCurtainPx"), SwellPxId = Shader.PropertyToID("_StabbySwellPx");
        static readonly int FarTierId = Shader.PropertyToID("_StabbyFarTier"), SurfaceId = Shader.PropertyToID("_StabbySurface"), DetailId = Shader.PropertyToID("_StabbyDetail");
        const double ClockWrap = 86400;
        public static double? ClockOverride;

        void Clock()
        {
            Shader.SetGlobalFloat(ClockId, (float)((ClockOverride ?? DayNightSystem.Clock) % ClockWrap));
        }

        float Allowed(Camera cam)
        {
            var view = DetailView.Refresh(cam);
            quads.MistWindow(view.Quality, out float mistFade, out float mistFull);
            quads.SteamWindow(view.Quality, out float steamFade, out float steamFull);
            Shader.SetGlobalVector(MistPxId, new Vector4(mistFade, mistFull, steamFade, steamFull));
            quads.ColumnWindow(view.Quality, out float columnFade, out float columnFull);
            Shader.SetGlobalVector(ColumnPxId, new Vector4(columnFade, columnFull, 0, 0));
            Shader.SetGlobalVector(CurtainPxId, new Vector4(quads.CurtainFadePixels, quads.CurtainFullPixels, quads.LipPixels, 0));
            Shader.SetGlobalVector(SwellPxId, new Vector4(quads.SwellFadePixels, quads.SwellFullPixels, 0, 0));
            viewPpm = view.PixelsPerMetre;
            viewQuality = view.Quality;
            Shader.SetGlobalVector(ShadowPxId, new Vector4(viewPpm, 0, 0, SprayShadows ? 1 : 0));
            Shader.SetGlobalVector(ShadowEyeId, cam.transform.position);
            FarTier();
            return quads.Allowed(view.PixelsPerMetre, view.Quality);
        }

        void FarTier()
        {
            Vector4 sd = Shader.GetGlobalVector(DetailId), su = Shader.GetGlobalVector(SurfaceId);
            float b = sd.x > 0 ? sd.x : 2.857f, a = sd.y > 0 ? sd.y : 2.7f;
            float coarse = su.x > 0 ? a * a / (b * su.x) : float.MaxValue;
            int far = TerrainTree.Levels;
            if (farMaterial != material)
                for (int l = 0; l < TerrainTree.Levels; l++)
                    if (TerrainTree.Step(l) * viewQuality / quads.QuadPixels >= coarse) { far = l; break; }
            float end = far < TerrainTree.Levels ? TerrainTree.Step(far) * viewQuality / quads.QuadPixels : 0;
            Shader.SetGlobalVector(FarTierId, new Vector4(0.6f * end, end, 0, 0));
            farWant = far;
        }

        void Refar()
        {
            if (farWant == farLevel) return;
            farLevel = farWant;
            foreach (var kv in nodes)
            {
                var nd = kv.Value;
                if (nd.Built == 0 || nd.Entity == Entity.Null) continue;
                var info = new MaterialMeshInfo(Tier(kv.Key), nd.Mesh);
                Queue(new TerrainWrite { Entity = nd.Entity, Kind = 2, Mesh = info, Box = tree.Bounds(kv.Key) });
            }
        }

        BatchMaterialID Tier(int key) => tree.Level(key) >= farLevel ? farMaterial : material;

        int BuildBudget => WorkBudget.InFlight(startupDone || GameStatus.TerrainBuilt && GameStatus.TerrainNearBehind == 0, 1f, 0.45f);
        int BuildThreads => math.max(1, (WorkBudget.Workers - 1) / BuildBudget);
        bool startupDone;
        float began;
        const int SlabRows = 2;
        string stage => !look.IsCreated ? "load" : !ready ? "initial" : "lod";

        void Begin()
        {
            var map = World.GetExistingSystemManaged<ClientMapSystem>();
            if (map.Map == null || map.Parts == null || !SystemAPI.TryGetSingleton(out ground)) return;
            var world = map.Map;
            var parts = map.Parts;
            var defs = map.Defs;
            quads = map.Objects?.Terrain ?? quads;
            string materials = ContentFiles.MaterialsPath;
            graphics = World.GetExistingSystemManaged<EntitiesGraphicsSystem>();
            var scene = UnityEngine.Object.FindFirstObjectByType<GameScene>();
            material = graphics.RegisterMaterial(scene != null ? scene.TerrainMaterial : null);
            farMaterial = material;
            if (scene != null && scene.TerrainMaterial != null)
            {
                if (farMat != null) UnityEngine.Object.Destroy(farMat);
                farMat = new Material(scene.TerrainMaterial) { name = "TerrainFar" };
                farMat.EnableKeyword("STABBY_TERRAIN_FAR");
                farMaterial = graphics.RegisterMaterial(farMat);
            }
            waterMaterial = scene != null && scene.WaterMaterial != null ? graphics.RegisterMaterial(scene.WaterMaterial) : material;
            seaMaterial = scene != null && scene.WaterMaterial != null ? graphics.RegisterMaterial(new Material(scene.WaterMaterial) { name = "WaterSea", renderQueue = scene.WaterMaterial.renderQueue - 1 }) : material;
            hasMist = scene != null && scene.MistMaterial != null;
            if (hasMist) mistMaterial = graphics.RegisterMaterial(scene.MistMaterial);
            BatchMaterialID wm = waterMaterial, sm = seaMaterial, mm = mistMaterial;
            bool lean = wm != material, mist = hasMist;
            var cam = Camera.main;
            float3 eye = cam != null ? (float3)cam.transform.position : new float3(float.MaxValue);
            float ppm = cam != null ? viewPpm : Detail.ReferencePixelsPerMetre;
            lakeWorld = world;
            float amp = swellAmp = WaterSwell.PeakAmplitude(WaterSwell.Lake);
            float finePx = swellFinePx = quads.SwellFinePixels;
            since.Restart();
            began = UnityEngine.Time.realtimeSinceStartup;
            GameStatus.Mark("terrain");
            if (fieldScheduled) JobPoll.Teardown(fieldHandle);
            if (fieldHeights.IsCreated) fieldHeights.Dispose();
            int n = world.Config.Size, res = TerrainLook.FieldRes(n);
            fieldHeights = new NativeArray<float>(res * res, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            fieldHandle = new TerrainFieldJob { Cells = ground.Cells, Res = res, Tc = TerrainLook.FieldCells(n), Cm = world.Config.CellMeters, Heights = fieldHeights }.Schedule(res, 4);
            fieldScheduled = true;
            JobHandle.ScheduleBatchedJobs();
            preparing = Task.Run(() => Prepare(world, parts.Detail, defs, materials, parts.Edits));
            packing = Task.Run(() => Water(world, parts.Detail, parts.Brooks, wm, sm, mm, lean, mist, eye, ppm, amp, finePx));
        }

        static StaticPack Water(GeneratedWorld world, TerrainDetail detail, CaveBrook[] brooks, BatchMaterialID wm, BatchMaterialID sm, BatchMaterialID mm, bool lean, bool mist, float3 eye, float ppm, float amp, float finePx)
        {
            int n = world.Config.Size;
            var t = new LoadTimes();
            var mists = new List<MeshParts>();
            var blocks = new List<int2>();
            for (int cy = 0; cy < n; cy += LakeCells)
                for (int cx = 0; cx < n; cx += LakeCells)
                    if (HasLand(world, cx, cy)) blocks.Add(new int2(cx, cy));
            var pack = Pack(sp =>
            {
                List<MeshParts> rivers = null;
                MeshParts sea = null;
                Parallel.Invoke(() => Lakes(world, blocks, sp, wm, lean, eye, ppm, amp, finePx, t), () =>
                {
                    rivers = WaterGeometry.Rivers(world, detail, mists);
                    t.Mark("rivers");
                    rivers.AddRange(WaterGeometry.CaveBrooks(world, brooks, mists));
                    sea = WaterGeometry.Sea(n, world.Config.CellMeters);
                    if (!mist) mists.Clear();
                    t.Mark("brooks sea");
                });
                foreach (var part in rivers) sp.Add(part, wm, 0, Casts(part), lean);
                foreach (var part in mists) sp.Add(part, mm, WaterGeometry.MistPad, true);
                sp.Add(sea, sm, 0, Casts(sea), lean);
            });
            t.Mark("pack");
            pack.Times = t;
            return pack;
        }

        static void Lakes(GeneratedWorld world, List<int2> blocks, StaticPack sp, BatchMaterialID wm, bool lean, float3 eye, float ppm, float amp, float finePx, LoadTimes t)
        {
            for (int b0 = 0; b0 < blocks.Count; b0 += LakeBatch)
            {
                int b = b0;
                var lakes = new MeshParts[Math.Min(LakeBatch, blocks.Count - b)];
                var swells = new (bool Swelling, bool Fine, float3 Lo, float3 Hi)[lakes.Length];
                Parallel.For(0, lakes.Length, k =>
                {
                    lakes[k] = LakeBlockPart(world, blocks[b + k], eye, ppm, amp, finePx, out bool swelling, out bool fine, out float3 lo, out float3 hi);
                    swells[k] = (swelling, fine, lo, hi);
                });
                WaterGeometry.ShareLakeConstants(lakes);
                for (int k = 0; k < lakes.Length; k++)
                {
                    if (lakes[k] == null) continue;
                    if (swells[k].Swelling)
                    {
                        sp.Swells[sp.Kinds.Count] = sp.SwellBlocks.Count;
                        sp.SwellBlocks.Add((blocks[b + k], swells[k].Fine, swells[k].Lo, swells[k].Hi));
                    }
                    sp.Add(lakes[k], wm, 0, Casts(lakes[k]), lean);
                }
                sp.Flush();
            }
            t.Mark("lakes");
        }

        static Prepared Prepare(GeneratedWorld world, TerrainDetail detail, IReadOnlyList<BiomeDef> defs, string materials, FeatureEdit[] edits)
        {
            int n = world.Config.Size;
            var t = new LoadTimes();
            var p = new Prepared { Times = t };
            var lib = ContentFiles.Materials(materials);
            t.Mark("materials");
            bool same = SameOffsets(world.Materials, lib);
            p.Strata = TerrainLook.Strata(world, lib, defs, same ? detail.Offsets : null, edits, detail.Arrays?.RockBlocks, detail.Arrays?.Wall);
            t.Mark("strata");
            var strataOffsets = p.Strata.Offsets;
            var cover = p.Strata.Cover = TerrainLook.Cover(world, detail.Arrays?.Bare, p.Strata.WaterLevel);
            p.Field = h => TerrainLook.Field(h, world, defs, lib, strataOffsets, cover);
            Pyramid(world, detail, edits, p);
            t.Mark("pyramid");
            p.Look = new BlobBuilder(Allocator.Persistent);
            ref var root = ref p.Look.ConstructRoot<TerrainLookData>();
            root.N = n;
            root.M = world.Config.LookLayout.M;
            root.Stride = world.Config.LookStride;
            var colors = TerrainLook.BaseColors(world, defs);
            t.Mark("colors");
            var arr = p.Look.Allocate(ref root.Colors, colors.Length);
            for (int i = 0; i < arr.Length; i++) arr[i] = colors[i];
            p.Deep = lib.Water == null ? float.NegativeInfinity : -SunkClarities * math.max(lib.Water.ClarityM, lib.Water.ShoreM);
            var offs = p.Look.Allocate(ref root.Offsets, same ? 0 : p.Strata.Offsets.Length);
            for (int i = 0; i < offs.Length; i++) offs[i] = p.Strata.Offsets[i];
            var beach = p.Look.Allocate(ref root.Beach, p.Strata.Beach.Length);
            for (int i = 0; i < beach.Length; i++) beach[i] = p.Strata.Beach[i];
            var ct = p.Look.Allocate(ref root.CoverTable, cover.Table.Length);
            for (int i = 0; i < ct.Length; i++) ct[i] = cover.Table[i];
            var ca = p.Look.Allocate(ref root.CoverAtlas, cover.Atlas.Length);
            for (int i = 0; i < ca.Length; i++) ca[i] = cover.Atlas[i];
            root.CoverTile = cover.Tile;
            root.CoverAcross = cover.Across;
            root.CoverPer = cover.Per;
            root.CoverSide = cover.Side;
            t.Mark("blob");
            return p;
        }

        void TakeField()
        {
            var task = fielding;
            fielding = null;
            fieldAt = since.ElapsedMilliseconds;
            if (!task.IsCompletedSuccessfully) { UnityEngine.Debug.LogException(task.Exception); return; }
            upload = new TerrainLook.FieldUpload(task.Result, UploadBytes);
        }

        static bool SameOffsets(MaterialLibrary a, MaterialLibrary b) =>
            a != null && a.Strata.Count > 0 && a.OffsetAmplitudeM == b.OffsetAmplitudeM && a.OffsetWavelengthM == b.OffsetWavelengthM && a.TiltPerKm == b.TiltPerKm && a.FaultSpacingM == b.FaultSpacingM && a.FaultThrowM == b.FaultThrowM && a.FaultWanderM == b.FaultWanderM && a.FaultZoneM == b.FaultZoneM && a.BlockDipPerKm == b.BlockDipPerKm;

        static void Pyramid(GeneratedWorld world, TerrainDetail detail, FeatureEdit[] edits, Prepared p)
        {
            int n = world.Config.Size;
            float cm = world.Config.CellMeters, top = (n - 1) * cm;
            p.Offset = new int[TerrainTree.Levels + 1];
            p.Dim = new int[TerrainTree.Levels];
            for (int l = 0; l < TerrainTree.Levels; l++)
            {
                p.Dim[l] = math.max(1, (int)math.ceil(top / TerrainTree.Size(l)));
                p.Offset[l + 1] = p.Offset[l] + p.Dim[l] * p.Dim[l];
            }
            var range = p.Range = new float2[p.Offset[TerrainTree.Levels]];
            int d0 = p.Dim[0];
            float s0 = TerrainTree.Size(0);
            var cells = detail.Cells;
            Parallel.For(0, d0, iz =>
            {
                for (int ix = 0; ix < d0; ix++)
                {
                    float x0 = ix * s0, z0 = iz * s0, x1 = x0 + s0, z1 = z0 + s0;
                    NearField.Range(cells, x0, z0, x1, z1, out float lo, out float hi);
                    range[iz * d0 + ix] = new float2(lo, hi);
                }
            });
            foreach (var e in edits)
            {
                int ix0 = math.clamp((int)(e.MinX / s0), 0, d0 - 1), ix1 = math.clamp((int)(e.MaxX / s0), 0, d0 - 1);
                int iz0 = math.clamp((int)(e.MinZ / s0), 0, d0 - 1), iz1 = math.clamp((int)(e.MaxZ / s0), 0, d0 - 1);
                for (int iz = iz0; iz <= iz1; iz++)
                    for (int ix = ix0; ix <= ix1; ix++)
                    {
                        var r = range[iz * d0 + ix];
                        range[iz * d0 + ix] = new float2(math.min(r.x, e.MinY), math.max(r.y, e.MaxY));
                    }
            }
            for (int l = 1; l < TerrainTree.Levels; l++)
            {
                int d = p.Dim[l], dc = p.Dim[l - 1];
                for (int iz = 0; iz < d; iz++)
                    for (int ix = 0; ix < d; ix++)
                    {
                        float lo = float.MaxValue, hi = float.MinValue;
                        for (int q = 0; q < 4; q++)
                        {
                            int cx = 2 * ix + (q & 1), cz = 2 * iz + (q >> 1);
                            if (cx >= dc || cz >= dc) continue;
                            int c = p.Offset[l - 1] + cz * dc + cx;
                            lo = math.min(lo, range[c].x);
                            hi = math.max(hi, range[c].y);
                        }
                        int key = p.Offset[l] + iz * d + ix;
                        range[key] = new float2(lo, hi);
                    }
            }
        }

        static bool HasLand(GeneratedWorld w, int cx, int cy)
        {
            int n = w.Config.Size;
            for (int y = cy; y <= math.min(cy + LakeCells, n - 1); y++)
                for (int x = cx; x <= math.min(cx + LakeCells, n - 1); x++)
                    if (!w.Sea[y * n + x]) return true;
            return false;
        }

        void ReleaseDetail()
        {
            if (preparing != null || packing != null) return;
            var map = World.GetExistingSystemManaged<ClientMapSystem>();
            if (map?.Map != null && map.Parts != null) map.Parts.Release(map.Map, ground.Blob);
        }

        IEnumerator<string> Load()
        {
            var task = preparing;
            preparing = null;
            ReleaseDetail();
            if (!task.IsCompletedSuccessfully) { UnityEngine.Debug.LogException(task.Exception); yield break; }
            prepared = task.Result;
            GameStatus.Lines["terrain~prep"] = $"terrain prepared at {since.ElapsedMilliseconds} ms ({prepared.Times})";
            readyTimes = new LoadTimes();
            lookBake = BlobBake<TerrainLookData>.Start(prepared.Look);
            yield return "blob";
            foreach (string step in TerrainLook.StrataSteps(prepared.Strata)) yield return step;
            readyTimes.Mark("strata");
            while (!lookBake.IsCompleted) yield return "blob wait";
            readyTimes.Mark("blob");
            lookReady = lookBake.Take();
            Shader.SetGlobalFloat("_StabbyCellMeters", ground.Blob.Value.CellMeters);
            tree = new TerrainTree
            {
                Offset = new NativeArray<int>(prepared.Offset, Allocator.Persistent),
                Dim = new NativeArray<int>(prepared.Dim, Allocator.Persistent),
                Range = new NativeArray<float2>(prepared.Range, Allocator.Persistent),
                Top = ground.Blob.Value.Top,
                Deep = prepared.Deep,
            };
            nodes = new NativeHashMap<int, TerrainNode>(1024, Allocator.Persistent);
            split = new NativeHashSet<int>(1024, Allocator.Persistent);
            drawn = new NativeHashSet<int>(1024, Allocator.Persistent);
            drawNext = new NativeHashSet<int>(1024, Allocator.Persistent);
            fine = new NativeHashSet<int>(64, Allocator.Persistent);
            fineTiles = new NativeHashSet<int2>(256, Allocator.Persistent);
            drawnSeen = new NativeHashSet<int>(1024, Allocator.Persistent);
            nodeWrites = new NativeList<TerrainWrite>(256, Allocator.Persistent);
            nodeEvicts = new NativeList<int>(64, Allocator.Persistent);
            nodeStats = new NativeArray<int>(TerrainNodesJob.StatCount, Allocator.Persistent);
            drawStats = new NativeArray<int>(TerrainDrawJob.StatCount, Allocator.Persistent);
            drawWants = new NativeList<int>(16, Allocator.Persistent);
            leaves = new NativeList<TerrainLeaf>(1024, Allocator.Persistent);
            planes = new NativeArray<float4>(6, Allocator.Persistent);
            roots = new NativeList<int>(16, Allocator.Persistent);
            spare = new NativeList<Entity>(SpareBatch, Allocator.Persistent);
            int d = tree.Dim[TerrainTree.Root];
            for (int iz = 0; iz < d; iz++)
                for (int ix = 0; ix < d; ix++) roots.Add(tree.Key(TerrainTree.Root, ix, iz));
            FineNodes();
            builtSmooth = SmoothOnly;
            TerrainTree.Capacity(TerrainTree.Tiers - 1, out _, out int most);
            if (!zeros.IsCreated) zeros = new NativeArray<int>(most, Allocator.Persistent);
            PoolTarget(quads.Allowed(Detail.ReferencePixelsPerMetre, GameSettings.GraphicsQuality));
            while (Fill() >= 0 || spare.Length < 2 * SpareFill)
            {
                do
                {
                    int k = Fill();
                    if (k < 0) Spare();
                    else if (Afford(k)) Pool(k);
                    else break;
                }
                while ((Fill() >= 0 || spare.Length < 2 * SpareFill) && frame.Elapsed.TotalMilliseconds < ApplyMs);
                yield return $"pool {Fill()}/{spare.Length}";
            }
            readyTimes.Mark("pool");
            while (!JobPoll.Done(fieldHandle)) yield return "field heights";
            fieldScheduled = false;
            var heights = fieldHeights;
            var make = prepared.Field;
            fieldHeights = default;
            prepared.Field = null;
            fielding = GroundTasks.Start(() => make(heights));
            look = lookReady;
            readyTimes.Mark("heights");
        }

        void FineNodes()
        {
            fine.Clear();
            fineTiles.Clear();
            ref var edits = ref ground.Blob.Value.Edits;
            float ts = NearField.FineTileSize, pad = 2 * NearField.NodeStep(0);
            for (int f = 0; f < edits.Length; f++)
            {
                var e = edits[f];
                if (!e.Fine) continue;
                for (int iz = (int)math.floor((e.MinZ - pad) / ts); iz <= (int)math.floor((e.MaxZ + pad) / ts); iz++)
                    for (int ix = (int)math.floor((e.MinX - pad) / ts); ix <= (int)math.floor((e.MaxX + pad) / ts); ix++)
                    {
                        if (!e.FineIn(ix * ts, iz * ts, ix * ts + ts, iz * ts + ts)) continue;
                        int k = tree.At((ix + 0.5f) * ts, (iz + 0.5f) * ts, 0);
                        if (k < 0) continue;
                        fine.Add(k);
                        fineTiles.Add(new int2(ix, iz));
                    }
            }
        }

        bool AllTilesFine(int2 c)
        {
            int t = NearField.FineTiles;
            for (int q = 0; q < t * t; q++)
                if (!fineTiles.Contains(new int2(c.x * t + q % t, c.y * t + q / t))) return false;
            return true;
        }

        bool Fine(int key, int l) => l == 0 && fine.Contains(key);

        TerrainNode Node(int key) => nodes.TryGetValue(key, out var v) ? v : new TerrainNode { Entity = Entity.Null };

        void Roots()
        {
            int missing = 0;
            for (int r = 0; r < roots.Length; r++)
            {
                var nd = Node(roots[r]);
                if (nd.Built != 0 || aborted.Contains(roots[r])) continue;
                missing++;
                if (nd.Pending == 0 && pending.Count < BuildBudget) Request(roots[r]);
            }
            rootsReady = missing == 0;
            if (!rootsReady) GameStatus.TerrainBehind = GameStatus.TerrainNearBehind = missing;
        }

        void Reset()
        {
            generation++;
            aborted.Clear();
            builtSmooth = SmoothOnly;
            builtKeys.Clear();
            builtKeys.AddRange(meshes.Keys);
            foreach (int key in builtKeys) Evict(key);
            nodes.Clear();
            drawn.Clear();
            drawNext.Clear();
            rootsReady = false;
        }

        void Request(int key)
        {
            if (aborted.Contains(key)) return;
            var nd = Node(key);
            int l = tree.Level(key);
            var c = tree.Cell(key, l);
            long a0 = GC.GetAllocatedBytesForCurrentThread();
            bool fine = Fine(key, l);
            var b = Lease(fine);
            b.Key = key;
            b.Generation = generation;
            b.VertCap = b.Verts.Capacity;
            b.TriCap = b.Tris.Capacity;
            b.BuildBytes = b.Build.Bytes;
            var chunk = new TerrainChunk { Ground = ground, Ix = c.x, Iz = c.y, Level = l, Fine = fine, Smooth = builtSmooth };
            if (chunk.Fine && !AllTilesFine(c))
            {
                int t = NearField.FineTiles;
                JobHandle h = default;
                for (int q = 0; q < t * t; q++)
                {
                    var tile = chunk;
                    tile.Tile = true;
                    tile.Ix = c.x * t + q % t;
                    tile.Iz = c.y * t + q / t;
                    tile.Fine = fineTiles.Contains(new int2(tile.Ix, tile.Iz));
                    h = TerrainBuild.Schedule(tile, look, SlabRows, BuildThreads, b.Build, b.Build.TileVerts, b.Build.TileTris, b.Build.TileBounds, h);
                    h = new TerrainAppendJob { First = q == 0, From = b.Build.TileVerts, FromTris = b.Build.TileTris, FromBounds = b.Build.TileBounds, Verts = b.Verts, Tris = b.Tris, Bounds = b.Bounds }.Schedule(h);
                }
                b.Handle = h;
            }
            else b.Handle = TerrainBuild.Schedule(chunk, look, SlabRows, BuildThreads, b.Build, b.Verts, b.Tris, b.Bounds);
            pending.Add(b);
            nd.Pending = 1;
            nodes[key] = nd;
            ChunkBytes += GC.GetAllocatedBytesForCurrentThread() - a0;
        }

        Pending Lease(bool big)
        {
            int n = buffers.Count - 1;
            for (int k = n; k >= 0; k--)
                if (buffers[k].Big == big) { n = k; break; }
            if (n >= 0)
            {
                var b = buffers[n];
                buffers.RemoveAt(n);
                return b;
            }
            var build = TerrainBuild.Make();
            NativeAllocs += 3 + build.Allocs;
            NativeBytes += (long)TerrainTree.Vertices * UnsafeUtility.SizeOf<TerrainVertex>() + TerrainTree.Indices * 4L + 24 + build.Bytes;
            return new Pending
            {
                Verts = new NativeList<TerrainVertex>(TerrainTree.Vertices, Allocator.Persistent),
                Tris = new NativeList<int>(TerrainTree.Indices, Allocator.Persistent),
                Bounds = new NativeArray<float3>(2, Allocator.Persistent),
                Build = build,
            };
        }

        bool Spend(int vertices, long bytes, int made)
        {
            if (frameVertices > 0 && frame.Elapsed.TotalMilliseconds > ApplyMs) return false;
            if (!MeshBudget.Take(bytes, made)) return false;
            frameVertices += vertices;
            return true;
        }

        int PickTier(int nv, int ni)
        {
            int need = TerrainTree.Tier(nv, ni);
            for (int k = need; need >= 0 && k <= need + PoolReach && k < TerrainTree.Tiers; k++)
                if (pool[k].Count > 0) return k;
            return need;
        }

        static long MeshBytes(int vertices, int indices) => vertices * (long)UnsafeUtility.SizeOf<TerrainPacked>() + indices * 4L;

        bool Afford(Pending p)
        {
            int nv = p.Verts.Length, ni = p.Tris.Length, tier = PickTier(nv, ni);
            if (tier < 0) return Spend(nv, 2 * MeshBytes(nv, ni), 1);
            TerrainTree.Capacity(tier, out int v, out int i);
            int made = pool[tier].Count == 0 ? 1 : 0;
            return Spend(nv, MeshBytes(nv, i) + made * MeshBytes(v, i), made);
        }

        bool Afford(int tier)
        {
            TerrainTree.Capacity(tier, out int v, out int i);
            return MeshBudget.Take(MeshBytes(v, i), 1);
        }

        void Collect()
        {
            for (int k = 0; k < pending.Count; k++)
            {
                var p = pending[k];
                if (!p.Handle.IsCompleted) continue;
                bool stale = p.Generation != generation;
                JobPoll.Done(p.Handle);
                if (!stale && !Afford(p)) return;
                pending.RemoveAt(k--);
                if (p.Verts.Capacity > p.VertCap) { NativeAllocs++; NativeBytes += (long)p.Verts.Capacity * UnsafeUtility.SizeOf<TerrainVertex>(); }
                if (p.Tris.Capacity > p.TriCap) { NativeAllocs++; NativeBytes += p.Tris.Capacity * 4L; }
                long built = p.Build.Bytes;
                if (built > p.BuildBytes) { NativeAllocs++; NativeBytes += built - p.BuildBytes; }
                long a0 = GC.GetAllocatedBytesForCurrentThread();
                if (!stale && !TerrainBuild.Whole(p.Bounds)) Abandon(p);
                else if (!stale) { Apply(p); ChunksApplied++; }
                if (p.Big && BigBuffers() >= KeepBig) p.Trim();
                buffers.Add(p);
                ChunkBytes += GC.GetAllocatedBytesForCurrentThread() - a0;
            }
        }

        const int KeepBig = 2;

        int BigBuffers()
        {
            int n = 0;
            foreach (var b in buffers) if (b.Big) n++;
            return n;
        }

        void Abandon(Pending p)
        {
            int l = tree.Level(p.Key);
            if (aborted.Count == 0) UnityEngine.Debug.LogError($"terrain node L{l} {tree.Cell(p.Key, l)} mesh job aborted, its parent stays drawn");
            aborted.Add(p.Key);
            var nd = Node(p.Key);
            nd.Pending = 0;
            nodes[p.Key] = nd;
            PoolStatus();
        }

        void Apply(Pending p)
        {
            var nd = Node(p.Key);
            int l = tree.Level(p.Key);
            var c = tree.Cell(p.Key, l);
            float3 lo = p.Bounds[0], hi = p.Bounds[1];
            int nv = p.Verts.Length, ni = p.Tris.Length;
            int tier = PickTier(nv, ni), capacity = ni;
            Mesh mesh;
            if (tier >= 0)
            {
                var meshesFree = pool[tier];
                var idsFree = poolIds[tier];
                if (meshesFree.Count == 0) { poolMisses++; Pool(tier); }
                TerrainTree.Capacity(tier, out _, out capacity);
                int last = meshesFree.Count - 1;
                mesh = meshesFree[last];
                nd.Mesh = idsFree[last];
                meshesFree.RemoveAt(last);
                idsFree.RemoveAt(last);
            }
            else
            {
                mesh = NewMesh(nv, ni);
                oddBuilt++;
                PoolStatus();
            }
            var b = new Bounds((lo + hi) * 0.5f, hi - lo);
            var gb = Buffers(mesh);
            gb.Verts.SetData(p.Verts.AsArray().Reinterpret<byte>(UnsafeUtility.SizeOf<TerrainVertex>()).GetSubArray(0, nv * UnsafeUtility.SizeOf<TerrainPacked>()).Reinterpret<TerrainPacked>(1), 0, 0, nv);
            gb.Indices.SetData(p.Tris.AsArray(), 0, 0, ni);
            if (capacity > ni) gb.Indices.SetData(zeros, 0, ni, capacity - ni);
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, capacity) { bounds = b, vertexCount = nv }, Quiet);
            mesh.bounds = b;
            nd.Vertices = nv;
            nd.Tier = tier;
            if (p.Verts.Length > 30000) UnityEngine.Debug.LogWarning($"terrain big node L{l} {c} {p.Verts.Length} verts {p.Tris.Length / 3} tris y {lo.y}..{hi.y}");
            meshes[p.Key] = mesh;
            if (tier < 0) nd.Mesh = graphics.RegisterMesh(mesh);
            built++;
            nd.Pending = 0;
            nd.Built = 1;
            drawSteady = false;
            MinMaxAABB box = tree.Bounds(p.Key);
            if (math.any(lo < box.Min - 0.01f) || math.any(hi > box.Max + 0.01f)) UnityEngine.Debug.LogWarning($"terrain node L{l} {c} mesh {lo}..{hi} outside bounds {box.Min}..{box.Max}");
            nd.Entity = Take(nd.Mesh, box, Tier(p.Key), out nd.Caster);
            nd.Drawn = 0;
            nd.Stitch = -1;
            nodes[p.Key] = nd;
        }

        static Mesh NewMesh(int vertices, int indices)
        {
            var mesh = new Mesh { name = "Terrain" };
            MeshesMade++;
            mesh.vertexBufferTarget |= GraphicsBuffer.Target.Raw;
            mesh.indexBufferTarget |= GraphicsBuffer.Target.Raw;
            mesh.SetVertexBufferParams(vertices, Layout);
            mesh.SetIndexBufferParams(indices, IndexFormat.UInt32);
            mesh.subMeshCount = 1;
            mesh.UploadMeshData(true);
            return mesh;
        }

        struct MeshGpu { public GraphicsBuffer Verts, Indices; }

        readonly Dictionary<Mesh, MeshGpu> gpu = new Dictionary<Mesh, MeshGpu>();

        MeshGpu Buffers(Mesh mesh)
        {
            if (gpu.TryGetValue(mesh, out var g)) return g;
            g = new MeshGpu { Verts = mesh.GetVertexBuffer(0), Indices = mesh.GetIndexBuffer() };
            gpu[mesh] = g;
            return g;
        }

        void Release(Mesh mesh)
        {
            if (gpu.TryGetValue(mesh, out var g)) { g.Verts.Dispose(); g.Indices.Dispose(); gpu.Remove(mesh); }
            UnityEngine.Object.Destroy(mesh);
        }

        void Pool(int tier)
        {
            TerrainTree.Capacity(tier, out int v, out int i);
            var mesh = NewMesh(v, i);
            pool[tier].Add(mesh);
            poolIds[tier].Add(graphics.RegisterMesh(mesh));
            created[tier]++;
            PoolStatus();
        }

        void PoolTarget(float allowed)
        {
            if (allowed == poolAllowed) return;
            poolAllowed = allowed;
            int n = tree.RingNodes(allowed);
            for (int k = 0; k < poolTarget.Length; k++) poolTarget[k] = math.max(poolTarget[k], (n * PoolPerKilonode[k] + 999) / 1000);
        }

        int Fill()
        {
            for (int k = 0; k < poolTarget.Length; k++)
                if (created[k] < poolTarget[k]) return k;
            return -1;
        }

        void TopUp()
        {
            if (!ready) return;
            PoolTarget(quads.Allowed(viewPpm, viewQuality));
            int k = Fill();
            if (k < 0) return;
            if (frame.Elapsed.TotalMilliseconds > ApplyMs || !Afford(k)) return;
            TerrainTree.Capacity(k, out int v, out _);
            frameVertices += v;
            Pool(k);
        }

        void PoolStatus() => GameStatus.Lines["terrain~pool"] = $"terrain mesh pool created {string.Join("/", created)}, {poolMisses} misses, {oddBuilt} oversize, {aborted.Count} mesh jobs aborted";

        static List<T>[] Lists<T>()
        {
            var lists = new List<T>[TerrainTree.Tiers];
            for (int k = 0; k < lists.Length; k++) lists[k] = new List<T>();
            return lists;
        }

        static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.SNorm16, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float16, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord3, VertexAttributeFormat.UInt16, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord5, VertexAttributeFormat.UNorm8, 4),
        };

        Entity Spawn(BatchMeshID mesh, AABB box, BatchMaterialID mat, ShadowCastingMode shadows = ShadowCastingMode.Off)
        {
            var em = EntityManager;
            var e = em.CreateEntity();
            RenderMeshUtility.AddComponents(e, em, new RenderMeshDescription(shadows), new MaterialMeshInfo(mat, mesh));
            em.SetComponentData(e, new RenderBounds { Value = box });
            em.AddComponentData(e, new LocalToWorld { Value = float4x4.identity });
            return e;
        }

        Entity Take(BatchMeshID mesh, AABB box, BatchMaterialID mat, out Entity caster)
        {
            if (spare.Length == 0) Spare();
            int n = spare.Length;
            var e = spare[n - 2];
            caster = spare[n - 1];
            spare.ResizeUninitialized(n - 2);
            var info = new MaterialMeshInfo(material, mesh);
            Queue(new TerrainWrite { Entity = e, Kind = 2, Mesh = new MaterialMeshInfo(mat, mesh), Box = box });
            Queue(new TerrainWrite { Entity = caster, Kind = 2, Mesh = info, Box = box });
            return e;
        }

        void Spare()
        {
            var em = EntityManager;
            if (prototype == Entity.Null)
            {
                prototype = Prototype(ShadowCastingMode.Off);
                casterPrototype = Prototype(ShadowCastingMode.ShadowsOnly);
            }
            using var made = em.Instantiate(prototype, SpareBatch, Allocator.Temp);
            using var casters = em.Instantiate(casterPrototype, SpareBatch, Allocator.Temp);
            for (int i = 0; i < SpareBatch; i++)
            {
                spare.Add(made[i]);
                spare.Add(casters[i]);
            }
        }

        Entity Prototype(ShadowCastingMode shadows)
        {
            var em = EntityManager;
            var e = Spawn(poolIds[0].Count > 0 ? poolIds[0][0] : default, default, material, shadows);
            em.AddComponentData(e, new TerrainStitch());
            em.AddComponent<Prefab>(e);
            em.SetComponentEnabled<MaterialMeshInfo>(e, false);
            return e;
        }

        void Statics()
        {
            if (ready || !rootsReady || upload != null || fielding != null) return;
            if (water == null)
            {
                if (!rootsMarked) { rootsMarked = true; readyTimes.Mark("roots"); }
                if (packing == null || !packing.IsCompleted) return;
                if (packing.IsFaulted) { GameStatus.Failure = packing.Exception.ToString(); return; }
                water = packing.Result;
                packing = null;
                ReleaseDetail();
                readyTimes.Add("water", water.Times);
                SwellSetup(water);
            }
            if (!PumpStatics(water)) return;
            readyTimes.Mark("statics");
            water.Dispose();
            water = null;
            GameStatus.Lines["terrain~ready"] = $"terrain ready at {since.ElapsedMilliseconds} ms, began {began:F1} s since start (startup s: {GameStatus.Startup}), field at {fieldAt} ms ({readyTimes})";
            prepared = null;
            ready = true;
            GameStatus.TerrainBuilt = true;
        }

        static Vector3 GroundColor(BlobAssetReference<TerrainLookData> lk, float cm, float x, float z, float h)
        {
            ref var look = ref lk.Value;
            int n = look.N;
            float ns = cm * look.Stride;
            BiomeBorder.Warp(x / ns, z / ns, out float wx, out float wz);
            float top = n - 1, gx = math.clamp(x / cm + wx * look.Stride, 0, top), gy = math.clamp(z / cm + wz * look.Stride, 0, top);
            int ax = math.min((int)gx, n - 2), ay = math.min((int)gy, n - 2), a = ay * n + ax;
            var col = TerrainLook.Shade(look.ColorAt(gx, gy), h, TerrainLook.Bilinear(look.Beach[a], look.Beach[a + 1], look.Beach[a + n], look.Beach[a + n + 1], gx - ax, gy - ay), 0);
            return new Vector3(col.x, col.y, col.z);
        }

        void Steam()
        {
            if (!ready || steamDone) return;
            if (springs == null)
            {
                if (steaming == null)
                {
                    var field = World.GetExistingSystemManaged<ObjectColumnsSystem>()?.Field;
                    if (field == null) return;
                    bool mist = hasMist;
                    BatchMaterialID wm = waterMaterial, mm = mistMaterial;
                    bool lean = wm != material;
                    var lk = look;
                    float lcm = ground.Blob.Value.CellMeters;
                    steaming = GroundTasks.Start(() => Pack(sp =>
                    {
                        var l = new List<MeshParts>();
                        var w = new List<MeshParts>();
                        WaterGeometry.Springs(field, l, w, lk.IsCreated ? (x, z, h) => GroundColor(lk, lcm, x, z, h) : null);
                        if (!mist) l.Clear();
                        (sp.Steam, sp.Pools) = (l.Count, w.Count);
                        foreach (var part in l) sp.Add(part, mm, WaterGeometry.MistPad, true);
                        foreach (var part in w) sp.Add(part, wm, 0, Casts(part), lean);
                    }));
                    return;
                }
                if (!steaming.IsCompleted) return;
                if (steaming.IsFaulted) { GameStatus.Failure = steaming.Exception.ToString(); steaming = null; steamDone = true; return; }
                springs = steaming.Result;
                steaming = null;
            }
            if (!PumpStatics(springs)) return;
            GameStatus.Lines["terrain~steam"] = $"spring steam {springs.Steam} pieces, {springs.Pools} pool pieces";
            springs.Dispose();
            springs = null;
            steamDone = true;
        }

        static StaticPack Pack(Action<StaticPack> fill, MeshPool pool = null)
        {
            var sp = new StaticPack();
            try
            {
                fill(sp);
                sp.Flush();
                sp.Batch = new MeshBatch(sp.Pack, true, pool);
            }
            catch
            {
                sp.Dispose();
                throw;
            }
            return sp;
        }

        static bool Casts(MeshParts part)
        {
            if (part?.Uv4 == null) return false;
            for (int i = 0; i < part.Uv4.Length; i++)
                if (part.Uv4[i].x > 0.5f) return true;
            return false;
        }

        bool PumpStatics(StaticPack sp)
        {
            if (!sp.Batch.Pump(pumped, pumpedIds)) return sp.Batch.Done;
            var em = EntityManager;
            var protos = new Entity[pumped.Count];
            var infos = new MaterialMeshInfo[pumped.Count];
            var boxes = new AABB[pumped.Count];
            var blockOf = new int[pumped.Count];
            for (int i = 0; i < pumped.Count; i++)
            {
                var mesh = pumped[i];
                var kind = sp.Kinds[pumpedIds[i]];
                var id = graphics.RegisterMesh(mesh);
                blockOf[i] = -1;
                if (sp.Swells.TryGetValue(pumpedIds[i], out int sb))
                {
                    blockOf[i] = sb;
                    swellMesh[sb] = mesh;
                    swellId[sb] = id;
                    MeshesMade++;
                }
                else statics.Add(mesh);
                frameVertices += mesh.vertexCount;
                var key = (kind.Mat, kind.Cast);
                if (!staticPrototypes.TryGetValue(key, out var proto))
                {
                    proto = Spawn(id, default, kind.Mat, kind.Cast ? ShadowCastingMode.On : ShadowCastingMode.Off);
                    em.AddComponent<Prefab>(proto);
                    staticPrototypes[key] = proto;
                }
                var b = mesh.bounds;
                protos[i] = proto;
                infos[i] = new MaterialMeshInfo(kind.Mat, id);
                boxes[i] = new AABB { Center = b.center, Extents = (float3)b.extents + kind.Pad };
            }
            foreach (var proto in staticPrototypes.Values)
            {
                int n = 0;
                foreach (var e in protos) if (e == proto) n++;
                if (n == 0) continue;
                using var made = em.Instantiate(proto, n, Allocator.Temp);
                for (int i = 0, k = 0; i < protos.Length; i++)
                    if (protos[i] == proto)
                    {
                        if (blockOf[i] >= 0) swellEntity[blockOf[i]] = made[k];
                        Queue(new TerrainWrite { Entity = made[k++], Kind = 2, Mesh = infos[i], Box = boxes[i] });
                    }
            }
            return sp.Batch.Done;
        }

        NativeHashSet<int> Walked => nodesScheduled ? drawNext : drawn;

        void Lods()
        {
            var cam = Camera.main;
            if (cam == null || !rootsReady) return;
            if (lodScheduled)
            {
                if (!JobPoll.Done(lodHandle)) return;
                lodScheduled = false;
                selected = true;
                splitSeen = split.Count;
            }
            double t0 = frame.Elapsed.TotalMilliseconds;
            int behind = selected ? 0 : 1, viewBehind = behind, nearBehind = behind;
            float3 eye = cam.transform.position;
            if (startupDone && pending.Count < BuildBudget) RequestEyeCover(eye);
            for (int k = 0; k < drawWants.Length && pending.Count < BuildBudget; k++)
            {
                var nd = Node(drawWants[k]);
                if (nd.Built != 0 || nd.Pending != 0 || !split.Contains(tree.Parent(drawWants[k]))) continue;
                Request(drawWants[k]);
                WantsRequested++;
            }
            for (int k = 0; k < leaves.Length; k++)
            {
                int key = leaves[k].Key;
                var nd = Node(key);
                if (nd.Built != 0 || aborted.Contains(key)) continue;
                behind++;
                if (!leaves[k].Offscreen) viewBehind++;
                if (tree.Distance(key, eye) <= NearGroundM) nearBehind++;
                if (nd.Pending == 0 && pending.Count < BuildBudget) Request(key);
            }
            if (behind == 0) startupDone = true;
            if (pending.Count < BuildBudget)
                foreach (int key in split)
                {
                    if (pending.Count >= BuildBudget) break;
                    var nd = Node(key);
                    if (nd.Built == 0 && nd.Pending == 0) Request(key);
                }
            double t1 = frame.Elapsed.TotalMilliseconds;
            var walk = new TerrainDrawJob { Tree = tree, Nodes = nodes, Split = split, Roots = roots, Drawn = drawNext, Wants = drawWants, Stats = drawStats, Balanced = true };
            Expect(walk);
            var walked = walk.Schedule();
            double t2 = frame.Elapsed.TotalMilliseconds;
            float allowed = Allowed(cam);
            float reach = Casting && UniversalRenderPipeline.asset != null ? UniversalRenderPipeline.asset.shadowDistance : 0;
            if (sun == null) sun = RenderSettings.sun != null ? RenderSettings.sun : Array.Find(UnityEngine.Object.FindObjectsByType<Light>(), l => l.type == LightType.Directional);
            float3 sunDir = sun != null ? (float3)sun.transform.forward : new float3(0, -1, 0);
            float sunRun = math.length(sunDir.xz);
            float2 upsun = sunRun > 1e-4f ? -sunDir.xz / sunRun : float2.zero;
            float tanE = math.max(-sunDir.y / math.max(sunRun, 1e-4f), 0.2f);
            var job = new TerrainNodesJob
            {
                Tree = tree, Nodes = nodes, Drawn = drawNext, Split = split, Fine = fine, Seen = drawnSeen, Writes = nodeWrites, Evicts = nodeEvicts, Stats = nodeStats,
                Map = ShadowViewSystem.Map, Eye = eye, Upsun = upsun, Reach = reach, TanE = tanE, Allowed = allowed, Quality = viewQuality, HideSunk = HideSunk, CastMask = CastMask,
            };
            Expect(job);
            nodesHandle = job.Schedule(walked);
            nodesScheduled = true;
            (lodRequests, lodDraw, lodNodes) = (t1 - t0, t2 - t1, frame.Elapsed.TotalMilliseconds - t2);
            GameStatus.TerrainBehind = behind + swellBehind;
            GameStatus.TerrainViewBehind = viewBehind;
            GameStatus.TerrainNearBehind = nearBehind;
            (shownWanted, shownBehind) = (leaves.Length, behind);
            if (!GameStatus.Live.ContainsKey("terrain")) GameStatus.Live["terrain"] = Status;
            ScheduleLods(cam);
        }

        void RequestEyeCover(float3 eye)
        {
            eyeChain.Clear();
            float r = 0.5f * TerrainTree.Size(0);
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    for (int l = TerrainTree.Root; l > 0; l--)
                    {
                        int key = tree.At(eye.x + dx * r, eye.z + dz * r, l);
                        if (key < 0 || !split.Contains(key)) break;
                        eyeChain.Add(key);
                    }
            if (eyeChain.Count == 0) return;
            for (int k = 0; k < leaves.Length && pending.Count < BuildBudget; k++)
            {
                int key = leaves[k].Key;
                var nd = Node(key);
                if (nd.Built == 0 && nd.Pending == 0 && GatesEye(key)) Request(key);
            }
        }

        bool GatesEye(int key)
        {
            for (int p = tree.Parent(key); p >= 0; p = tree.Parent(p))
            {
                if (eyeChain.Contains(p)) return true;
                if (Node(p).Built != 0) return false;
            }
            return false;
        }

        partial void Expect(TerrainDrawJob walk);
        partial void Expect(TerrainNodesJob job);
        partial void Compare();

        void ApplyNodes()
        {
            double t0 = frame.Elapsed.TotalMilliseconds;
            JobPoll.Done(nodesHandle);
            nodesScheduled = false;
            Refar();
            (drawn, drawNext) = (drawNext, drawn);
            Compare();
            if (nodeWrites.Length > 0)
            {
                if (!writes.IsCreated) writes = new NativeList<TerrainWrite>(nodeWrites.Length, Allocator.TempJob);
                writes.AddRange(nodeWrites.AsArray());
            }
            double te = frame.Elapsed.TotalMilliseconds;
            int evicts = 0;
            for (int i = 0; i < nodeEvicts.Length && i < TerrainNodesJob.EvictBudget; i++)
            {
                int key = nodeEvicts[i];
                if (evicts == 0 || frame.Elapsed.TotalMilliseconds < ApplyMs)
                {
                    Evict(key);
                    evicts++;
                    continue;
                }
                var nd = nodes[key];
                if (nd.Drawn == 0 && nd.Cast == 0) continue;
                if (nd.Drawn != 0) Show(nd.Entity, false);
                if (nd.Cast != 0) Show(nd.Caster, false);
                nd.Drawn = 0;
                nd.Cast = 0;
                nodes[key] = nd;
            }
            int sunk = nodeStats[TerrainNodesJob.Sunk], jumps = drawStats[TerrainDrawJob.Jumps], held = drawStats[TerrainDrawJob.Held];
            (JumpFrames, JumpMax, JumpNow, HeldFrames, HeldMax, HeldNow) = (JumpFrames + (jumps > 0 ? 1 : 0), math.max(JumpMax, jumps), jumps, HeldFrames + (held > 0 ? 1 : 0), math.max(HeldMax, held), held);
            (drawSteady, drawVersion) = (nodeStats[TerrainNodesJob.Version] == drawVersion, nodeStats[TerrainNodesJob.Version]);
            (lodEvicts, lodDeferred, lodShadows) = (evicts, nodeEvicts.Length - evicts, nodeStats[TerrainNodesJob.Shadows]);
            (shownDrawn, shownSunk, shownVertices, shownCasting, shownCast) = (drawn.Count - sunk, sunk, nodeStats[TerrainNodesJob.Vertices], nodeStats[TerrainNodesJob.Casting], nodeStats[TerrainNodesJob.CastVertices]);
            for (int l = 0; l < shownLevels.Length; l++) (shownLevels[l], castLevels[l]) = (nodeStats[TerrainNodesJob.Levels + l], nodeStats[TerrainNodesJob.CastLevels + l]);
            double t1 = frame.Elapsed.TotalMilliseconds;
            (lodEvictMs, lodApply) = (t1 - te, t1 - t0);
        }

        bool LodCurrent(Camera cam) => selected && math.distancesq(cam.transform.position, lodEye) < 0.0001f && math.abs(math.dot(((quaternion)cam.transform.rotation).value, lodTurn.value)) > 0.999999f && cam.fieldOfView == lodFov;

        public bool Settled(Camera cam) => upload == null && fielding == null && rootsReady && !lodScheduled && LodCurrent(cam) && shownBehind == 0 && swellBehind == 0 && drawSteady;

        void ScheduleLods(Camera cam)
        {
            if (LodCurrent(cam)) return;
            lodEye = cam.transform.position;
            lodTurn = cam.transform.rotation;
            lodFov = cam.fieldOfView;
            float allowed = Allowed(cam);
            GeometryUtility.CalculateFrustumPlanes(cam, frustum);
            for (int p = 0; p < 6; p++) planes[p] = new float4(frustum[p].normal, frustum[p].distance);
            lodHandle = new TerrainSelectJob { Tree = tree, Split = split, Fine = fine, Leaves = leaves, Eye = lodEye, Allowed = allowed, Planes = planes }.Schedule(nodesHandle);
            lodScheduled = true;
            drawSteady = false;
        }

        public void NearMeshes(float3 eye, float reach, List<Mesh> into)
        {
            into.Clear();
            if (!ready || !drawn.IsCreated) return;
            foreach (int key in drawn)
                if (tree.Level(key) == 0 && tree.Distance(key, eye) < reach && meshes.TryGetValue(key, out var m)) into.Add(m);
        }

        public int[] Audit()
        {
            var r = new int[12];
            if (!ready || !drawn.IsCreated) return r;
            var em = EntityManager;
            em.CompleteAllTrackedJobs();
            nodesHandle.Complete();
            double area = 0, total = 0;
            for (int k = 0; k < roots.Length; k++) total += TerrainTree.Size(TerrainTree.Root) * (double)TerrainTree.Size(TerrainTree.Root);
            foreach (int key in Walked)
            {
                float s = TerrainTree.Size(tree.Level(key));
                area += s * (double)s;
                var nd = nodes[key];
                if (nd.Drawn == 0) continue;
                r[0]++;
                var e = nd.Entity;
                if (e == Entity.Null || !em.Exists(e) || !em.IsComponentEnabled<MaterialMeshInfo>(e)) { r[1]++; continue; }
                if (em.GetComponentData<MaterialMeshInfo>(e).MeshID != nd.Mesh) r[2]++;
                AABB want = tree.Bounds(key);
                var rb = em.GetComponentData<RenderBounds>(e).Value;
                if (math.any(math.abs(rb.Center - want.Center) > 0.01f) || math.any(math.abs(rb.Extents - want.Extents) > 0.01f)) r[3]++;
                if (em.HasComponent<WorldRenderBounds>(e))
                {
                    var wb = em.GetComponentData<WorldRenderBounds>(e).Value;
                    if (math.any(math.abs(wb.Center - want.Center) > 0.01f) || math.any(math.abs(wb.Extents - want.Extents) > 0.01f)) r[4]++;
                }
            }
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<TerrainStitch>(), ComponentType.ReadOnly<MaterialMeshInfo>());
            r[5] = q.CalculateEntityCount() - r[0] - shownCasting;
            r[6] = (int)math.max(0, total - area);
            (r[7], r[8], r[9], r[10], r[11]) = (splitSeen, shownWanted, Walked.Count, lodScheduled ? 1 : 0, rootsReady ? 1 : 0);
            return r;
        }

        public bool Seam(float3 eye, float near, float far, out float3 at, out float3 across)
        {
            at = across = default;
            if (!ready || !drawn.IsCreated) return false;
            nodesHandle.Complete();
            float best = 0;
            foreach (int key in Walked)
            {
                var nd = nodes[key];
                int l = tree.Level(key);
                if (nd.Drawn == 0 || l > 2 || (nd.Stitch & 15) == 0) continue;
                MinMaxAABB box = tree.Box(key);
                for (int e = 0; e < 4; e++)
                {
                    if ((nd.Stitch & (1 << e)) == 0) continue;
                    float3 n = e == 0 ? new float3(-1, 0, 0) : e == 1 ? new float3(1, 0, 0) : e == 2 ? new float3(0, 0, -1) : new float3(0, 0, 1);
                    float3 c = (box.Min + box.Max) * 0.5f;
                    float3 p = new float3(c.x + n.x * (box.Max.x - box.Min.x) * 0.5f, 0, c.z + n.z * (box.Max.z - box.Min.z) * 0.5f);
                    float d = math.distance(p.xz, eye.xz);
                    float relief = box.Max.y - box.Min.y;
                    if (d < near || d > far || relief <= best) continue;
                    best = relief;
                    at = p;
                    across = n;
                }
            }
            return best > 0;
        }

        void Show(Entity e, bool show) => Queue(new TerrainWrite { Entity = e, Kind = 0, Value = show ? 1 : 0 });

        void Queue(TerrainWrite w)
        {
            if (!writes.IsCreated) writes = new NativeList<TerrainWrite>(64, Allocator.TempJob);
            writes.Add(w);
        }

        void Flush()
        {
            if (!writes.IsCreated) return;
            meshLookup.Update(this);
            boundsLookup.Update(this);
            stitchLookup.Update(this);
            Dependency = new TerrainWriteJob { Writes = writes, Meshes = meshLookup, Bounds = boundsLookup, Stitch = stitchLookup }.Schedule(Dependency);
            writes.Dispose(Dependency);
            writes = default;
        }

        void Evict(int key)
        {
            var nd = nodes[key];
            if (nd.Entity != Entity.Null)
            {
                Show(nd.Entity, false);
                if (nd.Cast != 0) Show(nd.Caster, false);
                spare.Add(nd.Entity);
                spare.Add(nd.Caster);
            }
            if (nd.Tier < 0 || (created[nd.Tier] > poolTarget[nd.Tier] && pool[nd.Tier].Count >= PoolSlack))
            {
                graphics.UnregisterMesh(nd.Mesh);
                Release(meshes[key]);
                MeshesDestroyed++;
                if (nd.Tier >= 0) { created[nd.Tier]--; PoolStatus(); }
            }
            else
            {
                pool[nd.Tier].Add(meshes[key]);
                poolIds[nd.Tier].Add(nd.Mesh);
            }
            meshes.Remove(key);
            evicted++;
            if (nd.Pending != 0) nodes[key] = new TerrainNode { Pending = 1, Entity = Entity.Null };
            else nodes.Remove(key);
        }

        protected override void OnDestroy()
        {
            RenderPipelineManager.beginCameraRendering -= Eye;
            if (GameStatus.Live.Remove("terrain")) GameStatus.Lines["terrain"] = Status();
            if (lodScheduled) JobPoll.Teardown(lodHandle);
            if (nodesScheduled) JobPoll.Teardown(nodesHandle);
            if (swellScheduled) JobPoll.Teardown(swellHandle);
            Owned.Release(swelling, sp => sp.Dispose());
            swellPack?.Dispose();
            SwellTeardown();
            if (writes.IsCreated) writes.Dispose();
            foreach (var p in pending)
            {
                JobPoll.Teardown(p.Handle);
                p.Dispose();
            }
            pending.Clear();
            foreach (var b in buffers) b.Dispose();
            buffers.Clear();
            Owned.Release(preparing, p => p.Look.Dispose());
            if (fieldScheduled) JobPoll.Teardown(fieldHandle);
            if (fieldHeights.IsCreated) fieldHeights.Dispose();
            Owned.Release(fielding, f => f.Dispose());
            upload?.Dispose();
            lookBake.Release();
            foreach (var mesh in meshes.Values) Release(mesh);
            if (zeros.IsCreated) zeros.Dispose();
            foreach (var free in pool)
                foreach (var mesh in free) Release(mesh);
            Owned.Release(packing, sp => sp.Dispose());
            Owned.Release(steaming, sp => sp.Dispose());
            water?.Dispose();
            springs?.Dispose();
            foreach (var mesh in statics) UnityEngine.Object.Destroy(mesh);
            if (farMat != null) UnityEngine.Object.Destroy(farMat);
            if (tree.Offset.IsCreated) { tree.Offset.Dispose(); tree.Dim.Dispose(); tree.Range.Dispose(); }
            if (nodes.IsCreated) nodes.Dispose();
            if (split.IsCreated) split.Dispose();
            if (spare.IsCreated) spare.Dispose();
            if (drawn.IsCreated) drawn.Dispose();
            if (drawNext.IsCreated) drawNext.Dispose();
            if (fine.IsCreated) fine.Dispose();
            if (fineTiles.IsCreated) fineTiles.Dispose();
            if (drawnSeen.IsCreated) drawnSeen.Dispose();
            if (nodeWrites.IsCreated) nodeWrites.Dispose();
            if (nodeEvicts.IsCreated) nodeEvicts.Dispose();
            if (nodeStats.IsCreated) nodeStats.Dispose();
            if (drawStats.IsCreated) drawStats.Dispose();
            if (drawWants.IsCreated) drawWants.Dispose();
            if (leaves.IsCreated) leaves.Dispose();
            if (planes.IsCreated) planes.Dispose();
            if (roots.IsCreated) roots.Dispose();
            if (look.IsCreated) look.Dispose();
            else if (lookReady.IsCreated) lookReady.Dispose();
        }
    }
}
