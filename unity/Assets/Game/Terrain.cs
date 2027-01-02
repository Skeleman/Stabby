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
        public BlobArray<float> BeachTable, BeachAtlas;
        public BlobArray<float> CoverTable;
        public BlobArray<byte> CoverAtlas;
        public int CoverTile, CoverAcross, CoverPer, CoverSide, BeachPer, BeachSide;
        public BlobArray<WaterItem> WaterItems;
        public BlobArray<float> GroundTable;
        public BlobArray<byte> GroundAtlas, GroundRest;
        public BlobArray<float4> GroundTone;
        public int GroundPer, GroundSide;
        public BlobArray<WaterPlume> WaterPlumes;

        public float Bare(float gx, float gy)
        {
            float k = CoverTable[TerrainLook.CoverTile(ref gx, ref gy, N, CoverTile, CoverAcross)];
            if (k < 0.5f) return k < -0.5f ? 0 : 1;
            int a = TerrainLook.CoverTexel(k, gx, gy, CoverTile, CoverPer, CoverSide, out float tx, out float ty);
            return TerrainLook.BareAt(CoverAtlas[a], CoverAtlas[a + 1], CoverAtlas[a + CoverSide], CoverAtlas[a + CoverSide + 1], tx, ty);
        }

        public float Beach(float gx, float gy)
        {
            float k = BeachTable[TerrainLook.CoverTile(ref gx, ref gy, N, CoverTile, CoverAcross)];
            if (k < 0.5f) return -k;
            int a = TerrainLook.CoverTexel(k, gx, gy, CoverTile, BeachPer, BeachSide, out float tx, out float ty);
            return TerrainLook.Bilinear(BeachAtlas[a], BeachAtlas[a + 1], BeachAtlas[a + BeachSide], BeachAtlas[a + BeachSide + 1], tx, ty);
        }

        public int RestIn(int2 lo, int2 hi)
        {
            int most = 0;
            for (int q = lo.y / CoverTile; q <= hi.y / CoverTile; q++)
                for (int p = lo.x / CoverTile; p <= hi.x / CoverTile; p++)
                {
                    float k = GroundTable[q * CoverAcross + p];
                    if (k < 0.5f) { most = math.max(most, GroundRest[(int)-k]); continue; }
                    int slot = (int)k - 1, at = (slot / GroundPer * GroundSide + slot % GroundPer) * (CoverTile + 1);
                    int2 tile = new int2(p, q) * CoverTile, from = math.max(lo - tile, 0), to = math.min(hi - tile, CoverTile - 1);
                    for (int y = from.y; y <= to.y; y++)
                        for (int x = from.x; x <= to.x; x++) most = math.max(most, GroundRest[GroundAtlas[at + y * GroundSide + x]]);
                }
            return most;
        }

        public float4 ToneAt(float gx, float gy)
        {
            int cx = math.clamp((int)gx, 0, N - 2), cy = math.clamp((int)gy, 0, N - 2), p = cx / CoverTile, q = cy / CoverTile;
            float k = GroundTable[q * CoverAcross + p];
            if (k < 0.5f) return GroundTone[(int)-k];
            int slot = (int)k - 1, a = (slot / GroundPer * GroundSide + slot % GroundPer) * (CoverTile + 1) + (cy - q * CoverTile) * GroundSide + cx - p * CoverTile;
            float tx = math.saturate(gx - cx), ty = math.saturate(gy - cy);
            return math.lerp(math.lerp(GroundTone[GroundAtlas[a]], GroundTone[GroundAtlas[a + 1]], tx), math.lerp(GroundTone[GroundAtlas[a + GroundSide]], GroundTone[GroundAtlas[a + GroundSide + 1]], tx), ty);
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
        public float Tc;
        public bool Near;
        [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<float> Heights;

        public void Execute(int k)
        {
            for (int i = 0; i < Res; i++) Heights[k * Res + i] = ViewBake.FieldHeight(Cells, i, k, Tc, Near);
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
                else if (w.Kind == 3) Meshes[w.Entity] = w.Mesh;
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
        public int Built, Pending, Drawn, Stitch, StitchSeen, Vertices, Cast, Tier, Wet, Once;
        public float MorphEnd;
        public Entity Entity, Caster, Second, Third, Lake, River, Mist;
        public int Parts;
        public BatchMeshID Mesh;
        public AABB Box;

        public const int Waters = 3, MaxParts = 3;
        public int PartCount => math.countbits(Parts);
        public Entity Part(int slot) => slot == 0 ? Entity : slot == 1 ? Second : Third;
        public int Kind(int slot)
        {
            int bits = Parts;
            for (; slot > 0; slot--) bits &= bits - 1;
            return math.tzcnt(bits);
        }
        public Entity Water(int k) => k == 0 ? Lake : k == 1 ? River : Mist;
        public bool HasWater => Lake != Entity.Null || River != Entity.Null || Mist != Entity.Null;
        public MaterialMeshInfo Dress(int slot, BatchMaterialID material) => new MaterialMeshInfo(material, Mesh, (ushort)(Kind(slot) + 1));
    }

    struct TerrainDress
    {
        public BatchMaterialID Near, Bare, Rockless, Once, OnceBare, OnceRockless, Far, FarBare, FarRockless;

        public TerrainDress(BatchMaterialID all) => Near = Bare = Rockless = Once = OnceBare = OnceRockless = Far = FarBare = FarRockless = all;

        public BatchMaterialID Pick(bool far, bool once, int part) =>
            far ? part == 1 ? FarBare : part == 2 ? FarRockless : Far
            : once ? part == 1 ? OnceBare : part == 2 ? OnceRockless : Once
            : part == 1 ? Bare : part == 2 ? Rockless : Near;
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
        [ReadOnly] public NativeHashSet<int> Fine;
        public float Top, Deep;

        public static float Step(int l) => l < 0 ? 0.5f * NearField.NodeStep(0) : NearField.NodeStep(l);
        public static float Size(int l) => NearField.NodeSize(math.max(l, 0));
        int First(int l) => Offset[l < 0 ? Levels : l];
        int Side(int l) => Dim[math.max(l, 0)];
        public int Plain(int key) => key < Offset[Levels] ? key : key - Offset[Levels];
        public int Key(int l, int ix, int iz) => First(l) + iz * Side(l) + ix;
        public bool Sunk(int key) => Range[Plain(key)].y < Deep;

        public int Level(int key)
        {
            if (key >= Offset[Levels]) return -1;
            int l = 0;
            while (l < Root && key >= Offset[l + 1]) l++;
            return l;
        }

        public int2 Cell(int key, int l)
        {
            int r = key - First(l);
            return new int2(r % Side(l), r / Side(l));
        }

        public int Child(int key, int q)
        {
            int l = Level(key);
            if (l <= 0) return l == 0 && q == 0 && Fine.Contains(key) ? Offset[Levels] + key : -1;
            var c = Cell(key, l) * 2 + new int2(q & 1, q >> 1);
            return c.x >= Dim[l - 1] || c.y >= Dim[l - 1] ? -1 : Key(l - 1, c.x, c.y);
        }

        public int Parent(int key)
        {
            int l = Level(key);
            if (l == Root) return -1;
            if (l < 0) return Plain(key);
            var c = Cell(key, l) / 2;
            return Key(l + 1, c.x, c.y);
        }

        public int At(float x, float z, int l) => x < 0 || z < 0 || x >= Top || z >= Top ? -1 : Key(l, (int)(x / Size(l)), (int)(z / Size(l)));

        public AABB Box(int key)
        {
            key = Plain(key);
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
            b.Min.xz -= 2 * Step(Level(Plain(key)));
            return b;
        }

        public float SeamReach(int key) => LodStitch.BorderReachCells * 2 * Step(Level(Plain(key)));

        public float Distance(int key, float3 eye)
        {
            var b = Box(key);
            return math.max(1f, math.distance(eye, math.clamp(eye, b.Min, b.Max)));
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
        public NativeArray<int> Ints, Seen;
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
                LodStitch.Nearest(Coarse, Near, Seen.AsSpan(), StepM, ci, cj, ck, made.Cell, ref made.Point);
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
        public NativeArray<StitchPoint> Far;
        NativeArray<int> corners, ints;
        NativeArray<float> floats;

        public int VertexCount => Verts.Length;
        public int Shapes => Far.IsCreated ? 2 : 1;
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
            At = new NativeArray<float3>(Shapes * Verts.Length, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            Normals = new NativeArray<float3>(Shapes * Verts.Length, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            for (int v = 0; v < Verts.Length; v++) { At[v] = Verts[v].Pos; Normals[v] = Verts[v].Normal; }
            for (int v = 0; v < Far.Length; v++) { var p = Far[v]; At[Verts.Length + v] = new float3(p.X, p.Y, p.Z); Normals[Verts.Length + v] = new float3(p.NX, p.NY, p.NZ); }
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
        public bool Smooth, Tile;

        public bool Fine => Level < 0;
        public int Cells => (Fine ? 2 : 1) * (Tile ? TerrainTree.Quads / NearField.FineTiles : TerrainTree.Quads);
        public float StepM => TerrainTree.Step(Level);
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
                TileBounds = new NativeArray<float3>(3, Allocator.Persistent),
            };
            for (int p = 0; p < w; p++) b.Rows[p] = new UnsafeList<int>(TerrainTree.Indices / w, Allocator.Persistent);
            return b;
        }

        public static JobHandle Schedule(TerrainChunk c, BlobAssetReference<TerrainLookData> look, int rows, int threads, TerrainBuild b, NativeList<TerrainVertex> verts, NativeList<int> tris, NativeArray<float3> bounds, JobHandle after = default)
        {
            int slabCount = (c.Cells + rows) / rows, batch = (slabCount + threads - 1) / threads;
            var layout = new TerrainLayoutJob { Chunk = c, Rows = rows, Edits = b.Edits, Light = b.Light, Cells = b.Cells, Ints = b.Ints, Floats = b.Floats, Nodes = b.Nodes, Slabs = b.Slabs, Verts = verts, Tris = tris }.Schedule(after);
            var ranges = new TerrainRangeJob { Slabs = b.Slabs.AsDeferredJobArray(), Edits = new RowEdits { Items = b.Edits.AsDeferredJobArray() }, Chunk = c.Nets, Rows = rows, Ints = b.Ints, Floats = b.Floats }.Schedule(b.Slabs, batch, layout);
            var reach = new TerrainReachJob { Chunk = c.Nets, Edits = b.Edits, Ints = b.Ints, Floats = b.Floats, Nodes = b.Nodes, Verts = verts, Tris = tris }.Schedule(ranges);
            var nodes = new TerrainLatticeJob { Slabs = b.Slabs.AsDeferredJobArray(), Edits = new RowEdits { Items = b.Edits.AsDeferredJobArray() }, Chunk = c.Nets, Rows = rows, Ints = b.Ints, Floats = b.Floats, Nodes = b.Nodes.AsDeferredJobArray() }.Schedule(b.Slabs, batch, reach);
            var spans = new TerrainSpanJob { Chunk = c.Nets, Edits = b.Edits, Ints = b.Ints, Verts = verts }.Schedule(nodes);
            var slabs = new TerrainRowsJob
            {
                Columns = c.Read(b.Cells), Edits = new RowEdits { Items = b.Edits.AsDeferredJobArray() }, Chunk = c.Nets, Rows = rows,
                Ints = b.Ints, Floats = b.Floats, Nodes = b.Nodes.AsDeferredJobArray(), Verts = verts.AsDeferredJobArray(), Tris = b.Rows, Slabs = b.Slabs.AsDeferredJobArray(),
            }.Schedule(b.Slabs, batch, spans);
            return new TerrainMeshJob { Chunk = c, Look = look, Edits = b.Edits, Light = b.Light, Ints = b.Ints, Nodes = b.Nodes.AsDeferredJobArray(), Slabs = b.Slabs, Rows = b.Rows, Cells = b.Cells, Verts = verts, Tris = tris, Bounds = bounds }.Schedule(slabs);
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
    struct TerrainPartJob : IJob
    {
        public const int NoRock = 1 << 30;
        [ReadOnly] public NativeList<TerrainVertex> Verts;
        public NativeList<int> Tris;
        public NativeArray<float3> Bounds;

        public void Execute()
        {
            var raw = Verts.AsArray().Reinterpret<byte>(UnsafeUtility.SizeOf<TerrainVertex>());
            int size = UnsafeUtility.SizeOf<TerrainPacked>(), n = 0;
            var open = new NativeList<int>(Tris.Length, Allocator.Temp);
            var clear = new NativeList<int>(Tris.Length, Allocator.Temp);
            for (int t = 0; t < Tris.Length; t += 3)
            {
                bool rock = (Tris[t] & NoRock) == 0, road = false;
                Tris[t] &= ~NoRock;
                for (int k = 0; k < 3 && !road; k++) road = raw.ReinterpretLoad<TerrainPacked>(Tris[t + k] * size).Cover.y < -1;
                for (int k = 0; k < 3; k++)
                    if (!rock) clear.Add(Tris[t + k]);
                    else if (road) Tris[n++] = Tris[t + k];
                    else open.Add(Tris[t + k]);
            }
            Bounds[2] = new float3(n, open.Length, clear.Length);
            for (int t = 0; t < open.Length; t++) Tris[n++] = open[t];
            for (int t = 0; t < clear.Length; t++) Tris[n++] = clear[t];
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
            int c = Verts.Length, n = From.Length, size = UnsafeUtility.SizeOf<TerrainPacked>();
            Verts.ResizeUninitialized(c + n);
            int vs = UnsafeUtility.SizeOf<TerrainVertex>();
            NativeArray<byte>.Copy(From.AsArray().Reinterpret<byte>(vs), 0, Verts.AsArray().Reinterpret<byte>(vs), c * size, n * size);
            for (int t = 0; t < FromTris.Length; t++) Tris.Add(FromTris[t] + c);
            Bounds[0] = math.min(Bounds[0], FromBounds[0]);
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

        public void Execute()
        {
            ref var g = ref Chunk.Ground.Blob.Value;
            var chunk = Chunk.Nets;
            int m = chunk.Cells, w = m + 1;
            float s = chunk.StepM, x0m = chunk.X0 * s, z0m = chunk.Z0 * s, x1m = x0m + m * s, z1m = z0m + m * s;
            Edits.Clear();
            Light.Clear();
            Slabs.Clear();
            for (int f = 0; f < g.Edits.Length; f++)
            {
                ref var e = ref g.Edits[f];
                if (e.MeshedIn(s, x0m, z0m, x1m, z1m)) { Edits.Add(e.AtStep(s)); Light.Add(g.CaveLight[f]); }
            }
            var cached = Chunk.Read(Cells);
            cached.Fill(Cells);
            var sink = new TerrainSink { Verts = Verts, Tris = Tris, Ints = Ints, Floats = Floats, Nodes = Nodes };
            if (Edits.Length == 0) { SurfaceNets.Heightfield(cached, chunk, ref sink); return; }
            SurfaceNets.LayoutColumns(cached, chunk, ref sink);
            Slabs.ResizeUninitialized((w + Rows - 1) / Rows);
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
                if (e.Shape != FeatureEdit.Trail && p.x >= e.MinX && p.x <= e.MaxX && p.z >= e.MinZ && p.z <= e.MaxZ)
                {
                    if (e.Shape == FeatureEdit.Scar)
                    {
                        if (earth || !e.ScarDepth(p.x, p.z, out float depth)) continue;
                        return depth > 0 ? math.clamp(Lattice(columns, step, p.x, p.z) - p.y, 0, math.min(depth, OpenCover)) : 0;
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

        const float OpenCover = 6f;

        static float Lift(float cover) => cover < 0 ? math.smoothstep(0.3f, 0.9f, -cover) : math.smoothstep(2f, OpenCover, cover);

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

        static bool OnTread(NativeEdits treads, float3 p)
        {
            for (int q = 0; q < treads.Count; q++)
            {
                ref var e = ref treads.Ref(q);
                if (e.PadGap(p.x, p.z, out _) < e.T) return true;
            }
            return false;
        }

        static float Fray(float3 p, int kind) => RoadFadeM * (0.5f + 0.5f * noise.snoise(new float2(p.x, p.z) * 0.35f + kind * new float2(37.3f, 71.9f)));

        static float Road(NativeList<RoadSegment> roads, NativeEdits treads, float3 p, float up, out int code, out float2 off)
        {
            code = 0;
            off = 0;
            if (roads.Length == 0) return 0;
            float2 course = 0;
            float road = 0, stair = 0, near = float.MaxValue, best = float.MaxValue, widest = 0, edge = Fray(p, 0), laneFray = Fray(p, LaneCode), squareFray = Fray(p, SquareCode);
            for (int q = 0; q < roads.Length; q++)
            {
                var s = roads[q];
                float d = s.Distance(p.x, p.z) - s.HalfWidth + edge, w = 1 - math.smoothstep(-RoadFadeM, RoadFadeM, d);
                bool st = s.Steps != 0;
                int kind = ObjectField.RoadClass(s);
                float meet = st || kind < LaneCode ? d : d - (kind == LaneCode ? laneFray : squareFray);
                if (s.Kind > RoadSegment.Bridge)
                {
                    w = math.min(w, 1 - stair);
                    d = math.max(d, -RoadSegment.GroundLapM);
                    meet = math.max(meet, -RoadSegment.GroundLapM);
                }
                if (st) stair = math.max(stair, w);
                else road = math.max(road, w);
                float2 a = new float2(s.X0, s.Z0), ab = new float2(s.X1, s.Z1) - a, v = p.xz - a;
                float sq = math.dot(ab, ab);
                if (s.Kind == RoadSegment.Lane && !st && sq > 1e-6f && (d < 0 ? s.HalfWidth > widest : widest == 0 && d < best))
                {
                    if (d < 0) widest = s.HalfWidth;
                    best = d;
                    float2 side = new float2(-ab.y, ab.x) / math.sqrt(sq);
                    float lat = math.dot(v, side);
                    course = side * (math.abs(lat) < CourseLeastM ? CourseLeastM : lat);
                }
                if (meet >= near) continue;
                near = meet;
                code = kind;
                off = v - ab * math.saturate(math.dot(v, ab) / math.max(sq, 1e-6f));
            }
            if (code == LaneCode && best < float.MaxValue) off = course;
            float len = math.length(off);
            if (len > 64f) off *= 64f / len;
            bool step = road > 0 && OnTread(treads, p);
            float least = step ? StairUp : RoadUp;
            road *= math.smoothstep(least, least + 0.15f, up);
            stair *= math.smoothstep(StairUp, StairUp + 0.15f, up);
            code = stair > road ? StairsCode : step ? code + TreadCode : code;
            return math.max(road, stair);
        }

        const float CourseLeastM = 0.01f;
        const int LaneCode = 2, SquareCode = 3, TilledCode = 4, StairsCode = 5, TreadCode = 8;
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

        public const int Uncovered = 255, SnowCover = 254;
        const int TellLevel = 3;
        const float NoShare = 0.04f, NoCrag = 0.88f, HoldSlack = 0.05f;

        public static float RockNeed(float share, float lie, int rest, bool earth) =>
            rest == SnowCover ? 2 : share <= NoShare ? earth ? -1 : NoCrag : rest > 200 ? 2 : rest * 0.005f + (TerrainLook.CoverHeld + HoldSlack - TerrainLook.CoverLie * lie) / TerrainLook.CoverSlope;

        static float2 Slope(NativeArray<float> h, int w, float tm, float2 at)
        {
            int2 c = math.clamp((int2)math.floor(at), 1, w - 3);
            float2 f = math.saturate(at - c);
            float2 S(int i, int k) => new float2(h[k * w + i + 1] - h[k * w + i - 1], h[(k + 1) * w + i] - h[(k - 1) * w + i]) / (2 * tm);
            return math.lerp(math.lerp(S(c.x, c.y), S(c.x + 1, c.y), f.x), math.lerp(S(c.x, c.y + 1), S(c.x + 1, c.y + 1), f.x), f.y);
        }

        static float Lie(NativeArray<float> h, int w, float tm, float2 at)
        {
            float Bend(float d) => (Slope(h, w, tm, at + new float2(d, 0)).x - Slope(h, w, tm, at - new float2(d, 0)).x + Slope(h, w, tm, at + new float2(0, d)).y - Slope(h, w, tm, at - new float2(0, d)).y) / (2 * d * tm);
            return math.clamp(6 * Bend(1.5f) + 14 * Bend(7.5f), -0.4f, 0.4f);
        }

        static int CellAt(NetsChunk chunk, int i, int j, int k, float s2, CachedColumns coarse, NativeEdits near, ref EditRow reach, ref int band, NativeArray<int> seen, NativeList<StitchCell> cells, NativeHashMap<int3, int> ids)
        {
            var key = new int3(LodStitch.CellOf(chunk.X0 + i), j >> 1, LodStitch.CellOf(chunk.Z0 + k));
            if (ids.TryGetValue(key, out int id)) return id;
            var made = new StitchCell();
            if (key.z != band) LodStitch.Row(near, ref reach, s2, band = key.z);
            made.Cell = LodStitch.Cell(coarse, near, reach, s2, key.x, key.y, key.z, out made.Point);
            if (LodStitch.OnBorder(chunk, key.x, key.z)) LodStitch.Nearest(coarse, near, seen.AsSpan(), s2, key.x, key.y, key.z, made.Cell, ref made.Point);
            id = cells.Length;
            cells.Add(made);
            ids.Add(key, id);
            return id;
        }

        static int2 Edge(int a, int b) => new int2(math.min(a, b), math.max(a, b));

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
            bool stitch = Chunk.Tile ? Chunk.Fine : Chunk.Level < TerrainTree.Root;
            var coarse = new CachedColumns(new GroundColumns { Ground = Chunk.Ground, StepM = 2 * s, Top = g.Top, Smooth = Chunk.Smooth }, chunk.X0 / 2 - 3, chunk.Z0 / 2 - 3, stitch ? m / 2 + 8 : 0);
            var near = new NativeEdits { Items = new NativeList<FeatureEdit>(Allocator.Temp) };
            var nearLight = new NativeList<float2>(Allocator.Temp);
            for (int f = 0; stitch && f < g.Edits.Length; f++)
            {
                ref var e = ref g.Edits[f];
                if (e.MeshedIn(2 * s, x0m - m * s, z0m - m * s, x1m + m * s, z1m + m * s)) { near.Items.Add(e.AtStep(2 * s)); nearLight.Add(g.CaveLight[f]); }
            }
            int room = math.min(near.Count, EditRow.Most), band = int.MinValue;
            Span<int> pick = stackalloc int[room];
            Span<float> minX = stackalloc float[room], maxX = stackalloc float[room];
            var reach = new EditRow { Pick = pick, MinX = minX, MaxX = maxX };
            var cells = new NativeList<StitchCell>(stitch ? Verts.Length / 4 + 16 : 1, Allocator.Temp);
            var cellIds = new NativeHashMap<int3, int>(cells.Capacity, Allocator.Temp);
            var seen = new NativeArray<int>(stitch ? LodStitch.SeenInts : 1, Allocator.Temp);
            if (Edits.Length > 0)
            {
                var simp = new SimplifySink { Verts = Verts, Tris = Tris };
                if (stitch)
                {
                    simp.Far = new NativeArray<StitchPoint>(Verts.Length, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                    var asked = new NativeArray<bool>(Verts.Length, Allocator.Temp);
                    for (int t = 0; t < Tris.Length; t += 3)
                        if (math.min(Verts[Tris[t]].Normal.y, math.min(Verts[Tris[t + 1]].Normal.y, Verts[Tris[t + 2]].Normal.y)) <= Simplify.GroundNy) asked[Tris[t]] = asked[Tris[t + 1]] = asked[Tris[t + 2]] = true;
                    for (int k = 0; k < w; k++)
                        for (int i = 0; i < w; i++)
                        {
                            int col = 3 * (k * w + i);
                            for (int v = Ints[col + 2], j = Ints[col], e = v + Ints[col + 1] - j; v < e; v++, j++)
                            {
                                float3 pos = Verts[v].Pos, up = Verts[v].Normal;
                                var at = new StitchPoint { X = pos.x, Y = pos.y, Z = pos.z, NX = up.x, NY = up.y, NZ = up.z };
                                if (asked[v])
                                {
                                    var cell = cells[CellAt(chunk, i, j, k, 2 * s, coarse, near, ref reach, ref band, seen, cells, cellIds)];
                                    if (LodStitch.OnEdge(i, k, m) || LodStitch.Hits(cell.Cell, cell.Point, 2 * s, j, pos.y)) at = cell.Point;
                                }
                                simp.Far[v] = at;
                            }
                        }
                }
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
            var treads = new NativeEdits { Items = new NativeList<FeatureEdit>(Allocator.Temp) };
            for (int f = 0; f < Edits.Length; f++)
                if (Edits[f].Tread && Edits[f].Kind == FeatureEdit.Carve) treads.Items.Add(Edits[f]);
            var roads = new NativeList<RoadSegment>(Allocator.Temp);
            for (int f = 0; f < g.Roads.Length; f++)
            {
                var r = g.Roads[f];
                if (r.Kind == RoadSegment.Tunnel || r.Kind == RoadSegment.Bridge) continue;
                float pad = r.HalfWidth + 2 * RoadFadeM;
                if (math.max(r.X0, r.X1) + pad <= x0m || math.min(r.X0, r.X1) - pad >= x1m || math.max(r.Z0, r.Z1) + pad <= z0m || math.min(r.Z0, r.Z1) - pad >= z1m) continue;
                roads.Add(r);
            }

            int per = Chunk.Tile ? NearField.FineTiles : 1;
            bool nx0 = Chunk.Ix % per == 0, nx1 = (Chunk.Ix + 1) % per == 0, nz0 = Chunk.Iz % per == 0, nz1 = (Chunk.Iz + 1) % per == 0;
            float ts = NearField.FineTileSize;
            var fines = new NativeList<FeatureEdit>(Allocator.Temp);
            for (int f = 0; Chunk.Fine && f < g.Edits.Length; f++)
                if (g.Edits[f].FineIn(x0m - ts, z0m - ts, x1m + ts, z1m + ts)) fines.Add(g.Edits[f]);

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
            for (int r = 0; r < ringCount; r++)
                for (int u = Ints[3 * ring[r] + 2], e = u + Ints[3 * ring[r] + 1] - Ints[3 * ring[r]]; u < e; u++)
                    if (used[u] >= 0) onRim[used[u]] = 1;
            var rimEdges = new NativeHashSet<int2>(2 * ringCount, Allocator.Temp);
            for (int t = 0; t + 2 < Tris.Length; t += 3)
                for (int q = 0; q < 3; q++)
                {
                    int a = Tris[t + q], b = Tris[t + (q + 1) % 3];
                    if (onRim[a] != 0 && onRim[b] != 0) rimEdges.Add(Edge(a, b));
                }

            var cellOf = new NativeList<int>(stitch ? kept : 1, Allocator.Temp);
            for (int v = 0; stitch && v < kept; v++)
            {
                int i = meta[v].x, j = meta[v].y, k = meta[v].z;
                int bx = i == 0 && nx0 ? 1 : i == m && nx1 ? 2 : 0, bz = k == 0 && nz0 ? 4 : k == m && nz1 ? 8 : 0;
                int bits = bx != 0 && bz != 0 ? 16 << ((bx == 2 ? 1 : 0) + (bz == 8 ? 2 : 0)) : bx | bz;
                var p = Verts[v];
                int id = CellAt(chunk, i, j, k, 2 * s, coarse, near, ref reach, ref band, seen, cells, cellIds);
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
            var seam = new TerrainSeam { Ints = Ints, Seen = seen, Nodes = Nodes, Coarse = coarse, Near = near, Cells = cells, Ids = cellIds, CellOf = cellOf, Tris = Tris, Verts = Verts, StepM = 2 * s };
            for (int q = 0; stitch && q < 4 * runs; q++)
            {
                int side = q & 3, start = (q >> 2) * run;
                float across = (side & 1) * m * s, along = (2 * start + run) * s;
                if (Chunk.Fine && TilesFine(fines, ts, x0m + (side < 2 ? across : along), z0m + (side < 2 ? along : across))) continue;
                seam.Bits = Chunk.Fine ? 0 : (1 << side) + TerrainTree.SeamBit;
                LodStitch.Close(ref seam, chunk, side, start, start + run, coarse, near);
            }

            float3 lo = float.MaxValue, hi = float.MinValue;
            bool tell = Chunk.Level <= TellLevel;
            int rest = tell ? look.RestIn(math.max((int2)((new float2(x0m, z0m) - SurfaceDetail.GroundWarpM) / cm), 0), math.min((int2)((new float2(x1m, z1m) + SurfaceDetail.GroundWarpM) / cm) + 1, n - 1)) : 0;
            float tc = ViewBake.FieldCells(g.N), tm = tc * cm;
            int res = ViewBake.FieldRes(g.N), fx = (int)math.floor(x0m / tm) - 9, fz = (int)math.floor(z0m / tm) - 9, fw = tell ? (int)math.ceil((x1m - x0m) / tm) + 20 : 0;
            var field = new NativeArray<float>(fw * fw, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            for (int k = 0; k < fw; k++)
                for (int i = 0; i < fw; i++) field[k * fw + i] = ViewBake.FieldHeight(Chunk.Ground.Cells, math.clamp(fx + i, 0, res - 1), math.clamp(fz + k, 0, res - 1), tc, true);
            var flat = new NativeArray<float>(Verts.Length, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            for (int v = 0; v < Verts.Length; v++)
            {
                var p = Verts[v];
                float gx = math.clamp(p.Pos.x / cm, 0, top), gy = math.clamp(p.Pos.z / cm, 0, top);
                int ax = math.min((int)gx, n - 2), ay = math.min((int)gy, n - 2), a = ay * n + ax;
                ref var offs = ref look.Offsets.Length != 0 ? ref look.Offsets : ref g.Offset;
                float off = TerrainLook.Bilinear(offs[a], offs[a + 1], offs[a + n], offs[a + n + 1], gx - ax, gy - ay);
                var col = TerrainLook.Shade(look.ColorAt(gx, gy), p.Pos.y, look.Beach(gx, gy), look.Bare(gx, gy));
                float cover = Cover(edits, cached, s, p.Pos, p.Normal.y, out float stone, out float boulderBase, out bool boulder, out bool earth, out float rock), lift = earth ? 0 : Lift(cover) * (1 - Sand(edits, p.Pos)), mix = Mix(col.w, lift, stone, rock);
                stone *= 1 - math.max(rock, 0);
                p.Color = new float4(col.xyz, 1 + stone);
                int code = 0;
                float2 lane = 0;
                float road = cover > 0.5f && !earth ? 0 : Road(roads, treads, p.Pos, p.Normal.y, out code, out lane);
                if (road <= 0.01f && beds.Length != 0)
                {
                    road = Tilled(beds, p.Pos, out lane);
                    code = TilledCode;
                }
                p.Lane = new half2(lane);
                p.Strata = new float4(off + stone * (boulderBase - p.Pos.y), mix, cover, road > 0.01f ? -1 - 2 * code - road : Sinter(edits, crusts, p.Pos, cover));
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
                    var sc = TerrainLook.Shade(look.ColorAt(sx, sz), p.Stitch.y, look.Beach(sx, sz), look.Bare(sx, sz));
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
                flat[v] = 2;
                if (tell)
                {
                    float2 at = p.Pos.xz / tm - new float2(fx, fz);
                    float lie = Lie(field, fw, tm, at), share = 1.6f * math.max(math.max(mix, p.StitchNormal.w), earth ? 0 : look.Bare(gx, gy) * math.saturate(p.Pos.y / 6)) - lie, lean = stitch ? math.min(p.Normal.y, p.StitchNormal.y) : p.Normal.y, up = earth ? lean : math.min(lean, math.rsqrt(1 + math.lengthsq(Slope(field, fw, tm, at))));
                    flat[v] = boulder ? 2 : RockNeed(share, lie, rest, earth);
                    if (up < flat[v]) flat[v] = 2;
                }
                lo = math.min(lo, p.Pos);
                hi = math.max(hi, p.Pos);
                if (v >= kept && p.Stitch.w >= TerrainTree.SeamBit) p.Pos = Verts[v - (v - kept) % 4].Pos;
                Verts[v] = p;
            }

            for (int t = 0; t < Tris.Length; t += 3)
            {
                int a = Tris[t], b = Tris[t + 1], c = Tris[t + 2];
                float need = math.max(flat[a], math.max(flat[b], flat[c]));
                float3 f = math.cross(Verts[b].Pos - Verts[a].Pos, Verts[c].Pos - Verts[a].Pos);
                if (need < 2 && math.abs(f.y) >= need * math.length(f)) Tris[t] = a | TerrainPartJob.NoRock;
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
                int a2 = first + r, b2 = first + (r + 1) % ringCount, via = b;
                if (!rimEdges.Contains(Edge(a, b)))
                {
                    if (math.abs(Verts[a].Pos.y - Verts[b].Pos.y) > s) continue;
                    for (int q = 0; q < 2; q++)
                        for (int c = 3 * ring[(r + q) % ringCount], v = Ints[c + 2], e = v + Ints[c + 1] - Ints[c]; v < e; v++)
                        {
                            int u = used[v];
                            if (u >= 0 && rimEdges.Contains(Edge(a, u)) && rimEdges.Contains(Edge(u, b)) && (via == b || Verts[u].Pos.y < Verts[via].Pos.y)) via = u;
                        }
                }
                int mark = math.max(flat[a], math.max(flat[b], flat[via])) < 2 ? TerrainPartJob.NoRock : 0;
                if (via != b) { Tris.Add(via | mark); Tris.Add(b); Tris.Add(b2); }
                Tris.Add(a | mark); Tris.Add(via); Tris.Add(a2);
                Tris.Add(via | mark); Tris.Add(b2); Tris.Add(a2);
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
        public NativeList<TerrainLeaf> Leaves, Homes;
        [ReadOnly] public BlobAssetReference<TerrainLookData> Look;
        public float3 Eye;
        public float Allowed;
        [ReadOnly] public NativeArray<float4> Planes;

        float SplitDistance(int key)
        {
            var b = Tree.Box(key);
            float d = math.max(1f, math.distance(Eye, math.clamp(Eye, b.Min, b.Max)));
            return Tree.Level(key) > 0 && Offscreen(b) ? d * OffscreenScale : d;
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
                if (Tree.Child(key, 0) < 0 || Tree.Sunk(key) || TerrainTree.Step(l) <= Allowed * SplitDistance(key)) continue;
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
                    float s = TerrainTree.Size(l), x0 = c.x * s - 0.5f, z0 = c.y * s - 0.5f, x1 = c.x * s + s + 0.5f, z1 = c.y * s + s + 0.5f, cx = c.x * s + 0.5f * s, cz = c.y * s + 0.5f * s;
                    changed |= Balance(x0, cz, l) | Balance(x1, cz, l) | Balance(cx, z0, l) | Balance(cx, z1, l);
                    changed |= Balance(x0, z0, l) | Balance(x1, z0, l) | Balance(x0, z1, l) | Balance(x1, z1, l);
                }
            }
            Leaves.Sort();
            if (!Look.IsCreated) return;
            Homes.Clear();
            foreach (int key in Split)
                if (WaterItem.HomeAt(ref Look.Value.WaterItems, key)) Homes.Add(Leaf(key));
            Homes.Sort();
        }

        TerrainLeaf Leaf(int key)
        {
            bool off = Offscreen(Tree.Box(key));
            return new TerrainLeaf { Key = key, Dist = Tree.Distance(key, Eye) * (off ? OffscreenOrder : 1f), Offscreen = off };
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
            while (Split.Contains(key)) key = Tree.At(x, z, --l);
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
                else Leaves.Add(Leaf(key));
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
            for (l = TerrainTree.Root; l >= -1; l--)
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
        [ReadOnly] public NativeHashSet<int> Drawn, Split;
        public NativeHashSet<int> Seen;
        public NativeList<TerrainWrite> Writes;
        public NativeList<int> Evicts;
        public NativeArray<int> Stats;
        public Detail.ShadowMap Map;
        public float3 Eye;
        public float2 Upsun;
        public float Reach, TanE, Allowed, Quality, PixelsPerMetre, OncePixels;
        public bool HideSunk;
        public int CastMask, FarLevel;
        public TerrainDress Looks;
        public float4x4 Sides;
        public const float MorphStart = 0.8f;
        public const int EvictBudget = 32, Version = 0, Sunk = 1, Vertices = 2, Casting = 3, CastVertices = 4, Shadows = 5, Hidden = 6, OnceSeen = 7, Flips = 8, Levels = 10, CastLevels = Levels + TerrainTree.Levels + 1, StatCount = CastLevels + TerrainTree.Levels;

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
                    if (Evicts.Length >= EvictBudget && (nd.Drawn != 0 || nd.Cast != 0 || nd.Wet != 0))
                    {
                        for (int k = 0; k < nd.PartCount && nd.Drawn != 0; k++) Show(nd.Part(k), 0);
                        if (nd.Cast != 0) Show(nd.Caster, 0);
                        Stats[Hidden] += nd.Drawn * nd.PartCount + nd.Cast;
                        nd.Drawn = 0;
                        nd.Cast = 0;
                        Stats[Hidden] += Wet(ref nd, false);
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
                    for (int k = 0; k < nd.PartCount; k++) Show(nd.Part(k), nd.Drawn);
                }
                Wet(ref nd, want && nd.HasWater);
                MinMaxAABB nb = Tree.Box(key);
                int level = Tree.Level(key);
                int cast = show && (CastMask >> math.max(level, 0) & 1) != 0 && CastsNear(nb, floor) && Resolved(nb, nd.Cast != 0) ? 1 : 0;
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
                    int mask = nd.Stitch;
                    if (mask < 0 || nd.StitchSeen != version)
                    {
                        mask = StitchMask(key, l);
                        nd.StitchSeen = version;
                    }
                    float end = l < TerrainTree.Root ? TerrainTree.Step(l + 1) / Allowed : 0;
                    if (mask != nd.Stitch || end != nd.MorphEnd)
                    {
                        var stitch = new float4(mask, MorphStart * end, end, TerrainTree.Step(l));
                        for (int k = 0; k < nd.PartCount; k++) Writes.Add(new TerrainWrite { Entity = nd.Part(k), Kind = 1, Value = stitch });
                        Writes.Add(new TerrainWrite { Entity = nd.Caster, Kind = 1, Value = stitch });
                        nd.Stitch = mask;
                        nd.MorphEnd = end;
                    }
                    bool far = l >= FarLevel, once = OncePixels > 0 && Detail.Once(TerrainTree.Step(l), Tree.Distance(key, Eye), PixelsPerMetre, OncePixels, nd.Once != 0);
                    if (once != (nd.Once != 0))
                    {
                        nd.Once = once ? 1 : 0;
                        if (!far)
                        {
                            Stats[Flips]++;
                            for (int k = 0; k < nd.PartCount; k++) Writes.Add(new TerrainWrite { Entity = nd.Part(k), Kind = 3, Value = nd.Once, Mesh = nd.Dress(k, Looks.Pick(false, once, nd.Kind(k))) });
                        }
                    }
                    if (OncePixels > 0 && (far || once) && InView(nb)) Stats[OnceSeen]++;
                }
                Nodes[key] = nd;
            }
        }

        bool InView(MinMaxAABB nb)
        {
            float slack = GroundOnce.MoveM + GroundOnce.Turn * math.length(math.max(math.abs(nb.Min - Eye), math.abs(nb.Max - Eye)));
            for (int k = 0; k < 4; k++)
            {
                float4 side = Sides[k];
                if (math.dot(side.xyz, math.select(nb.Min, nb.Max, side.xyz > 0)) + side.w < -slack) return false;
            }
            return true;
        }

        void Show(Entity e, int on) => Writes.Add(new TerrainWrite { Entity = e, Kind = 0, Value = on });

        int Wet(ref TerrainNode nd, bool on)
        {
            int wet = on ? 1 : 0, before = Writes.Length;
            if (nd.Wet == wet) return 0;
            nd.Wet = wet;
            for (int k = 0; k < TerrainNode.Waters; k++)
                if (nd.Water(k) != Entity.Null) Show(nd.Water(k), wet);
            return Writes.Length - before;
        }

        bool InTree(int key)
        {
            int parent = Tree.Parent(key);
            return parent < 0 || Split.Contains(parent);
        }

        int DrawnLevel(float x, float z, int none)
        {
            for (int l = TerrainTree.Root; l >= -1; l--)
            {
                int key = Tree.At(x, z, l);
                if (key < 0) return none;
                if (Drawn.Contains(key)) return l;
            }
            return none;
        }

        int StitchMask(int key, int l)
        {
            var c = Tree.Cell(key, l);
            float s = TerrainTree.Size(l), x0 = c.x * s, z0 = c.y * s, x1 = x0 + s, z1 = z0 + s, o = 0.5f;
            float xa = x0 + 0.25f * s, xb = x0 + 0.75f * s, za = z0 + 0.25f * s, zb = z0 + 0.75f * s;
            int mask = 0;
            mask |= Edge(x0 - o, za, x0 - o, zb, l, 1);
            mask |= Edge(x1 + o, za, x1 + o, zb, l, 2);
            mask |= Edge(xa, z0 - o, xb, z0 - o, l, 4);
            mask |= Edge(xa, z1 + o, xb, z1 + o, l, 8);
            for (int q = 0; q < 4; q++)
            {
                float xo = (q & 1) == 0 ? x0 - o : x1 + o, xi = (q & 1) == 0 ? x0 + o : x1 - o;
                float zo = (q & 2) == 0 ? z0 - o : z1 + o, zi = (q & 2) == 0 ? z0 + o : z1 - o;
                mask |= Edge(xo, zi, xi, zo, l, 16 << q) | Edge(xo, zo, xo, zo, l, 16 << q);
            }
            return mask;
        }

        int Edge(float xa, float za, float xb, float zb, int l, int bit)
        {
            int a = DrawnLevel(xa, za, l), b = DrawnLevel(xb, zb, l);
            return (a > l || b > l ? bit : 0) | (a < l || b < l ? bit << 8 : 0);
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
        readonly MeshPool waterPool = new MeshPool();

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
            public WaterBuild Water;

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
            public LoadTimes Times;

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

        Task<StaticPack> packing;
        StaticPack water;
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
        NativeHashSet<int> split, drawn, drawNext;
        NativeHashSet<int2> fineTiles;
        NativeList<TerrainLeaf> leaves, homes;
        readonly HashSet<int> eyeChain = new();
        NativeList<int> roots;
        NativeList<Entity> spare;
        Entity prototype, casterPrototype;
        const int SpareBatch = 64, SpareFill = 256;
        const int PoolReach = 2;
        const int PoolSlack = 16, PoolShare = 2;
        readonly List<Mesh>[] pool = Lists<Mesh>();
        readonly List<BatchMeshID>[] poolIds = Lists<BatchMeshID>();
        readonly int[] created = new int[TerrainTree.Tiers];
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;
        static readonly SubMeshDescriptor[] PartRanges = new SubMeshDescriptor[1 + TerrainNode.MaxParts];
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
        int shownDrawn, shownSunk, shownWanted, shownBehind, waterBehind, shownVertices, shownCasting, shownCast;
        readonly int[] shownLevels = new int[TerrainTree.Levels + 1], castLevels = new int[TerrainTree.Levels + 1];
        readonly Stopwatch frame = new Stopwatch(), since = new Stopwatch();
        EntitiesGraphicsSystem graphics;
        TerrainDress looks;
        BatchMaterialID material, waterMaterial, seaMaterial, mistMaterial;
        readonly Material[] groundMats = new Material[9];
        int farLevel = TerrainTree.Levels, farWant = TerrainTree.Levels;
        Ground ground;
        int frameVertices, built, evicted, generation, poolMisses, oddBuilt;
        bool ready, rootsReady, rootsMarked, builtSmooth;
        float worstMs, worstLoadMs, worstLodsMs, worstCollectMs;
        string loadPart = "";
        LoadTimes readyTimes;
        double partUpload, partCollect, partRoots, partStatics, partClock, partLods, lodRequests, lodDraw, lodNodes, lodApply, lodEvictMs;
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
                Budget();
                double tc = frame.Elapsed.TotalMilliseconds;
                Roots();
                double tr = frame.Elapsed.TotalMilliseconds;
                Statics();
                double tw = frame.Elapsed.TotalMilliseconds;
                Clock();
                double ts = frame.Elapsed.TotalMilliseconds;
                lodRequests = lodDraw = lodNodes = 0;
                Lods();
                double lm = frame.Elapsed.TotalMilliseconds - ts + lodApply;
                loadPart = null;
                (partUpload, partCollect, partRoots, partStatics, partClock, partLods) = (tu, tc - tu, tr - tc, tw - tr, ts - tw, lm);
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

        string Status() => $"terrain nodes {shownDrawn} drawn, {shownSunk} sunk hidden, {shownWanted} wanted, {shownBehind} behind, {built} built, {built - evicted} live, {shownVertices} drawn vertices, {shownCasting} casting ({shownCast} vertices), from 0.5 m by level {string.Join("/", shownLevels)}, casting by level {string.Join("/", castLevels)}, balance jumps {JumpNow} now, {JumpFrames} frames max {JumpMax}, held {HeldNow} now, {HeldFrames} frames max {HeldMax}, {WantsRequested} wants";

        string Parts() => loadPart ?? $"upload {partUpload:F1}, collect {partCollect:F1}, roots {partRoots:F1}, statics {partStatics:F1}, clock {partClock:F1}, lods {partLods:F1} ms ({LodParts()}), {frameVertices} vertices";

        string LodParts() => $"requests {lodRequests:F1}, draw {lodDraw:F1}, nodes {lodNodes:F1}, apply {lodApply:F1} [evict {lodEvicts} {lodEvictMs:F1} ms, {lodDeferred} deferred, shadow {lodShadows}], {GroundOnce.Status()}";

        static readonly int MistPxId = Shader.PropertyToID("_StabbyMistPx"), ColumnPxId = Shader.PropertyToID("_StabbyColumnPx"), ClockId = Shader.PropertyToID("_StabbyClock");
        static readonly int ShadowPxId = Shader.PropertyToID("_StabbyShadowPx"), ShadowEyeId = Shader.PropertyToID("_StabbyShadowEye"), EyeId = Shader.PropertyToID("_StabbyEye");
        static readonly int CurtainPxId = Shader.PropertyToID("_StabbyCurtainPx"), SwellPxId = Shader.PropertyToID("_StabbySwellPx"), StonePxId = Shader.PropertyToID("_StabbyStonePx");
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
            quads.StoneWindow(view.Quality, out float stonePlain, out float stoneFull);
            Shader.SetGlobalVector(StonePxId, new Vector4(stonePlain, stoneFull, view.PixelsPerMetre, 0));
            viewPpm = view.PixelsPerMetre;
            viewQuality = view.Quality;
            Shader.SetGlobalVector(ShadowPxId, new Vector4(viewPpm, 0, 0, SprayShadows ? 1 : 0));
            Shader.SetGlobalVector(ShadowEyeId, cam.transform.position);
            FarTier();
            return quads.Allowed(view.PixelsPerMetre, view.Quality);
        }

        void DropMaterials()
        {
            GroundOnce.Release();
            foreach (var mat in groundMats) if (mat != null) UnityEngine.Object.Destroy(mat);
        }

        void FarTier()
        {
            Vector4 sd = Shader.GetGlobalVector(DetailId), su = Shader.GetGlobalVector(SurfaceId);
            float b = sd.x > 0 ? sd.x : 2.857f, a = sd.y > 0 ? sd.y : 2.7f;
            float coarse = su.x > 0 ? Stabby.Viewer.TerrainLook.NearScale * a * a / (b * su.x) : float.MaxValue;
            int far = TerrainTree.Levels;
            if (looks.Far != material)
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
                Dress(kv.Key, nd);
            }
        }

        BatchMaterialID GroundMaterial(Material scene, int slot, string name, string tier, string part)
        {
            var mat = new Material(scene) { name = name };
            if (tier != null) mat.EnableKeyword(tier);
            if (part != null) mat.EnableKeyword(part);
            groundMats[slot] = mat;
            return graphics.RegisterMaterial(mat);
        }

        int buildBudget = 1, buildThreads = 1;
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
            looks = new TerrainDress(material);
            if (scene != null && scene.TerrainMaterial != null)
            {
                DropMaterials();
                const string Far = "STABBY_TERRAIN_FAR", Bare = "STABBY_TERRAIN_BARE", Rockless = "STABBY_TERRAIN_ROCKLESS";
                var mat = scene.TerrainMaterial;
                looks = new TerrainDress
                {
                    Near = GroundMaterial(mat, 0, "TerrainNear", null, null), Bare = GroundMaterial(mat, 1, "TerrainBare", null, Bare), Rockless = GroundMaterial(mat, 2, "TerrainRockless", null, Rockless),
                    Once = GroundMaterial(mat, 3, "TerrainOnce", null, null), OnceBare = GroundMaterial(mat, 4, "TerrainOnceBare", null, Bare), OnceRockless = GroundMaterial(mat, 5, "TerrainOnceRockless", null, Rockless),
                    Far = GroundMaterial(mat, 6, "TerrainFar", Far, null), FarBare = GroundMaterial(mat, 7, "TerrainFarBare", Far, Bare), FarRockless = GroundMaterial(mat, 8, "TerrainFarRockless", Far, Rockless),
                };
                material = looks.Near;
                GroundOnce.Use(groundMats.AsSpan(0, 3), groundMats.AsSpan(3));
            }
            waterMaterial = scene != null && scene.WaterMaterial != null ? graphics.RegisterMaterial(scene.WaterMaterial) : material;
            seaMaterial = scene != null && scene.WaterMaterial != null ? graphics.RegisterMaterial(new Material(scene.WaterMaterial) { name = "WaterSea", renderQueue = scene.WaterMaterial.renderQueue - 1 }) : material;
            hasMist = scene != null && scene.MistMaterial != null;
            if (hasMist) mistMaterial = graphics.RegisterMaterial(scene.MistMaterial);
            var sm = seaMaterial;
            bool lean = waterMaterial != material;
            since.Restart();
            began = UnityEngine.Time.realtimeSinceStartup;
            GameStatus.Mark("terrain");
            if (fieldScheduled) JobPoll.Teardown(fieldHandle);
            if (fieldHeights.IsCreated) fieldHeights.Dispose();
            int n = world.Config.Size, res = ViewBake.FieldRes(n);
            fieldHeights = new NativeArray<float>(res * res, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            fieldHandle = new TerrainFieldJob { Cells = ground.Cells, Res = res, Tc = ViewBake.FieldCells(n), Near = parts.View == null, Heights = fieldHeights }.Schedule(res, 4);
            fieldScheduled = true;
            JobHandle.ScheduleBatchedJobs();
            var sources = new WaterSources { Pools = parts.Pools, Discoveries = parts.Discoveries, Library = map.Objects, View = quads, Steam = hasMist, Water = parts.Water };
            preparing = Workers.Run("terrain", () => Prepare(world, parts.Detail, defs, materials, parts.Edits, parts.View, sources));
            packing = Workers.Run("water", () => Sea(world, sm, lean));
        }

        static StaticPack Sea(GeneratedWorld world, BatchMaterialID material, bool lean)
        {
            var t = new LoadTimes();
            var pack = Pack(sp => sp.Add(WaterGeometry.Sea(world.Config.Size, world.Config.CellMeters), material, 0, false, lean));
            t.Mark("sea");
            pack.Times = t;
            return pack;
        }

        static Prepared Prepare(GeneratedWorld world, TerrainDetail detail, IReadOnlyList<BiomeDef> defs, string materials, FeatureEdit[] edits, ViewBake stored, WaterSources sources)
        {
            int n = world.Config.Size;
            var t = new LoadTimes();
            var p = new Prepared { Times = t };
            var lib = ContentFiles.Materials(materials);
            t.Mark("materials");
            bool same = SameOffsets(world.Materials, lib);
            var view = stored ?? ViewBake.Rebuilt(world, detail, edits);
            t.Mark(view == stored ? "view" : "view rebuilt");
            p.Strata = TerrainLook.Strata(world, lib, view, detail.Arrays?.Bare, same ? detail.Offsets : null, edits, detail.Arrays?.RockBlocks, detail.Arrays?.Wall);
            t.Mark(p.Strata.NoiseRead ? "strata" : "strata, noise computed");
            var strataOffsets = p.Strata.Offsets;
            var cover = p.Strata.Cover;
            var plumeTiles = new TileAtlas(n, world.Config.CellMeters, view.PlumeTable);
            var plume = view.Plume;
            var heights = view.Field;
            var heightTiles = heights == null ? null : ViewBake.FieldTiles(world.Config, view.FieldTable);
            p.Field = h => TerrainLook.Field(h, heightTiles, heights, world, defs, lib, strataOffsets, cover, plumeTiles, plume);
            ViewBake.NodeLayout(world.Config, out p.Offset, out p.Dim);
            p.Range = new float2[p.Offset[TerrainTree.Levels]];
            view.Tree(p.Offset, p.Dim, MemoryMarshal.Cast<float2, float>(p.Range));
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
            var shore = p.Strata.Beach;
            var bt = p.Look.Allocate(ref root.BeachTable, shore.Tiles.Table.Length);
            for (int i = 0; i < bt.Length; i++) bt[i] = shore.Tiles.Table[i];
            var ba = p.Look.Allocate(ref root.BeachAtlas, shore.Atlas.Length);
            for (int i = 0; i < ba.Length; i++) ba[i] = shore.Atlas[i];
            root.BeachPer = shore.Tiles.Per;
            root.BeachSide = shore.Tiles.Side;
            var ct = p.Look.Allocate(ref root.CoverTable, cover.Table.Length);
            for (int i = 0; i < ct.Length; i++) ct[i] = cover.Table[i];
            var ca = p.Look.Allocate(ref root.CoverAtlas, cover.Atlas.Length);
            for (int i = 0; i < ca.Length; i++) ca[i] = cover.Atlas[i];
            root.CoverTile = cover.Tile;
            root.CoverAcross = cover.Across;
            root.CoverPer = cover.Per;
            root.CoverSide = cover.Side;
            var kinds = lib.GroundTable();
            var rests = p.Look.Allocate(ref root.GroundRest, 256);
            var tones = p.Look.Allocate(ref root.GroundTone, 256);
            for (int k = 0; k < 256; k++)
            {
                int kind = SurfaceDetail.GroundKind((byte)k);
                var gr = kind < kinds.Count ? kinds[kind].Ground : null;
                rests[k] = (byte)(gr == null || gr.BiomeTone || gr.Coverage < 1 && gr.Under == null ? TerrainMeshJob.Uncovered : gr.Coat == SurfaceDetail.Snow ? TerrainMeshJob.SnowCover : math.min((int)math.ceil(gr.Repose * 200), 200));
                tones[k] = gr == null || gr.BiomeTone ? 0 : new float4(TerrainLook.GroundTone(kinds[kind], kinds), 1);
            }
            var ground = p.Strata.Ground;
            var tiles = ground.Levels[0];
            var gt = p.Look.Allocate(ref root.GroundTable, tiles.Table.Length);
            for (int i = 0; i < gt.Length; i++) gt[i] = tiles.Table[i];
            var ga = p.Look.Allocate(ref root.GroundAtlas, tiles.Side * tiles.Side);
            for (int i = 0; i < ga.Length; i++) ga[i] = ground.Atlas[i / tiles.Side * ground.Width + i % tiles.Side];
            root.GroundPer = tiles.Per;
            root.GroundSide = tiles.Side;
            WaterItems(ref p.Look, ref root, world, detail, sources, p.Offset, p.Dim);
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
                Fine = new NativeHashSet<int>(64, Allocator.Persistent),
                Top = ground.Blob.Value.Top,
                Deep = prepared.Deep,
            };
            nodes = new NativeHashMap<int, TerrainNode>(1024, Allocator.Persistent);
            split = new NativeHashSet<int>(1024, Allocator.Persistent);
            drawn = new NativeHashSet<int>(1024, Allocator.Persistent);
            drawNext = new NativeHashSet<int>(1024, Allocator.Persistent);
            fineTiles = new NativeHashSet<int2>(256, Allocator.Persistent);
            drawnSeen = new NativeHashSet<int>(1024, Allocator.Persistent);
            nodeWrites = new NativeList<TerrainWrite>(256, Allocator.Persistent);
            nodeEvicts = new NativeList<int>(64, Allocator.Persistent);
            nodeStats = new NativeArray<int>(TerrainNodesJob.StatCount, Allocator.Persistent);
            drawStats = new NativeArray<int>(TerrainDrawJob.StatCount, Allocator.Persistent);
            drawWants = new NativeList<int>(16, Allocator.Persistent);
            leaves = new NativeList<TerrainLeaf>(1024, Allocator.Persistent);
            homes = new NativeList<TerrainLeaf>(64, Allocator.Persistent);
            planes = new NativeArray<float4>(6, Allocator.Persistent);
            roots = new NativeList<int>(16, Allocator.Persistent);
            spare = new NativeList<Entity>(SpareBatch, Allocator.Persistent);
            int d = tree.Dim[TerrainTree.Root];
            for (int iz = 0; iz < d; iz++)
                for (int ix = 0; ix < d; ix++) roots.Add(tree.Key(TerrainTree.Root, ix, iz));
            FineNodes();
            builtSmooth = SmoothOnly;
            while (spare.Length < (1 + TerrainNode.MaxParts) * SpareFill)
            {
                do Spare();
                while (spare.Length < (1 + TerrainNode.MaxParts) * SpareFill && frame.Elapsed.TotalMilliseconds < ApplyMs);
                yield return $"pool {spare.Length}";
            }
            readyTimes.Mark("pool");
            while (!JobPoll.Done(fieldHandle)) yield return "field heights";
            fieldScheduled = false;
            var heights = fieldHeights;
            var make = prepared.Field;
            fieldHeights = default;
            prepared.Field = null;
            fielding = Workers.Run("terrain field", () => make(heights));
            look = lookReady;
            readyTimes.Mark("heights");
        }

        void FineNodes()
        {
            tree.Fine.Clear();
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
                        tree.Fine.Add(k);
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

        TerrainNode Node(int key) => nodes.TryGetValue(key, out var v) ? v : new TerrainNode { Entity = Entity.Null };

        void Budget()
        {
            int most = GameWorkers.InFlight(startupDone || GameStatus.TerrainBuilt && GameStatus.TerrainNearBehind == 0, 1f, 0.45f);
            buildThreads = math.max(1, GameWorkers.Count / most);
            buildBudget = math.clamp(GameWorkers.Share(pending.Count * buildThreads) / buildThreads, 1, most);
            GameWorkers.Cut(buildBudget < most && pending.Count >= buildBudget);
        }

        void Roots()
        {
            int missing = 0;
            for (int r = 0; r < roots.Length; r++)
            {
                var nd = Node(roots[r]);
                if (nd.Built != 0) continue;
                missing++;
                if (nd.Pending == 0 && pending.Count < buildBudget) Request(roots[r]);
            }
            rootsReady = missing == 0;
            if (!rootsReady) GameStatus.TerrainBehind = GameStatus.TerrainNearBehind = missing;
        }

        void Reset()
        {
            generation++;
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
            var nd = Node(key);
            int l = tree.Level(key);
            var c = tree.Cell(key, l);
            long a0 = GC.GetAllocatedBytesForCurrentThread();
            var b = Lease(l < 0);
            b.Key = key;
            b.Generation = generation;
            b.VertCap = b.Verts.Capacity;
            b.TriCap = b.Tris.Capacity;
            b.BuildBytes = b.Build.Bytes;
            var chunk = new TerrainChunk { Ground = ground, Ix = c.x, Iz = c.y, Level = l, Smooth = builtSmooth };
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
                    tile.Level = fineTiles.Contains(new int2(tile.Ix, tile.Iz)) ? -1 : 0;
                    h = TerrainBuild.Schedule(tile, look, SlabRows, buildThreads, b.Build, b.Build.TileVerts, b.Build.TileTris, b.Build.TileBounds, h);
                    h = new TerrainAppendJob { First = q == 0, From = b.Build.TileVerts, FromTris = b.Build.TileTris, FromBounds = b.Build.TileBounds, Verts = b.Verts, Tris = b.Tris, Bounds = b.Bounds }.Schedule(h);
                }
                b.Handle = h;
            }
            else b.Handle = TerrainBuild.Schedule(chunk, look, SlabRows, buildThreads, b.Build, b.Verts, b.Tris, b.Bounds);
            b.Handle = new TerrainPartJob { Verts = b.Verts, Tris = b.Tris, Bounds = b.Bounds }.Schedule(b.Handle);
            b.Water = ScheduleWater(key, ref b.Handle);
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
                Bounds = new NativeArray<float3>(3, Allocator.Persistent),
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
            WaterCost(p.Water, out int wv, out long wb, out int wm);
            if (tier < 0) return Spend(nv + wv, 2 * MeshBytes(nv, ni) + wb, 1 + wm);
            TerrainTree.Capacity(tier, out int v, out int i);
            int made = pool[tier].Count == 0 ? 1 : 0;
            return Spend(nv + wv, MeshBytes(nv, ni) + made * MeshBytes(v, i) + wb, made + wm);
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
                if (!stale) { Apply(p); ApplyWater(p.Key, p.Water); ChunksApplied++; }
                RecycleWater(p.Water);
                p.Water = null;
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

        void Apply(Pending p)
        {
            var nd = Node(p.Key);
            int l = tree.Level(p.Key);
            var c = tree.Cell(p.Key, l);
            float3 lo = p.Bounds[0], hi = p.Bounds[1];
            int nv = p.Verts.Length, ni = p.Tris.Length;
            int tier = PickTier(nv, ni);
            Mesh mesh;
            if (tier >= 0)
            {
                var meshesFree = pool[tier];
                var idsFree = poolIds[tier];
                if (meshesFree.Count == 0) { poolMisses++; Pool(tier); }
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
            }
            var b = new Bounds((lo + hi) * 0.5f, hi - lo);
            var gb = Buffers(mesh);
            gb.Verts.SetData(p.Verts.AsArray().Reinterpret<byte>(UnsafeUtility.SizeOf<TerrainVertex>()).GetSubArray(0, nv * UnsafeUtility.SizeOf<TerrainPacked>()).Reinterpret<TerrainPacked>(1), 0, 0, nv);
            gb.Indices.SetData(p.Tris.AsArray(), 0, 0, ni);
            Refilled(p.Key, mesh, ni);
            PartRanges[0] = new SubMeshDescriptor(0, ni) { bounds = b, vertexCount = nv };
            nd.Parts = 0;
            for (int k = 0, at = 0; k < TerrainNode.MaxParts; k++)
            {
                int count = (int)p.Bounds[2][k];
                PartRanges[k + 1] = new SubMeshDescriptor(at, count) { bounds = b, vertexCount = nv };
                nd.Parts |= count > 0 ? 1 << k : 0;
                at += count;
            }
            mesh.SetSubMeshes(PartRanges, Quiet);
            mesh.bounds = b;
            nd.Vertices = nv;
            nd.Tier = tier;
            if (p.Verts.Length > 30000) UnityEngine.Debug.LogWarning($"terrain big node L{l} {c} {p.Verts.Length} verts {p.Tris.Length / 3} tris y {lo.y}..{hi.y}");
            meshes[p.Key] = mesh;
            if (tier < 0) nd.Mesh = graphics.RegisterMesh(mesh);
            built++;
            nd.Pending = 0;
            nd.Built = 1;
            nd.Wet = 0;
            nd.Lake = nd.River = nd.Mist = Entity.Null;
            drawSteady = false;
            MinMaxAABB box = tree.Bounds(p.Key);
            float3 reach = new float3(1f, 0f, 1f) * tree.SeamReach(p.Key) + 0.01f;
            if (math.any(lo < box.Min - reach) || math.any(hi > box.Max + reach)) UnityEngine.Debug.LogWarning($"terrain node L{l} {c} mesh {lo}..{hi} outside bounds {box.Min}..{box.Max}");
            box.Min = math.min(box.Min, lo);
            box.Max = math.max(box.Max, hi);
            nd.Box = box;
            Take(ref nd, box);
            Dress(p.Key, nd);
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
            mesh.SetSubMeshes(new SubMeshDescriptor[1 + TerrainNode.MaxParts], Quiet);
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
        }

        string PoolStatus()
        {
            long free = 0, live = 0;
            for (int k = 0; k < created.Length; k++)
            {
                TerrainTree.Capacity(k, out int v, out int i);
                free += pool[k].Count * MeshBytes(v, i);
                live += (created[k] - pool[k].Count) * MeshBytes(v, i);
            }
            return $"terrain mesh pool created {string.Join("/", created)}, spare {string.Join("/", Array.ConvertAll(pool, p => p.Count))}, {free >> 20} MB spare, {live >> 20} MB live, {poolMisses} misses, {MeshesDestroyed} destroyed, {oddBuilt} oversize";
        }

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

        void Take(ref TerrainNode nd, AABB box)
        {
            if (spare.Length == 0) Spare();
            int n = spare.Length;
            nd.Third = spare[n - 4];
            nd.Second = spare[n - 3];
            nd.Entity = spare[n - 2];
            nd.Caster = spare[n - 1];
            spare.ResizeUninitialized(n - 4);
            Queue(new TerrainWrite { Entity = nd.Caster, Kind = 2, Mesh = new MaterialMeshInfo(material, nd.Mesh), Box = box });
        }

        void Dress(int key, in TerrainNode nd)
        {
            for (int k = 0; k < nd.PartCount; k++)
                Queue(new TerrainWrite { Entity = nd.Part(k), Kind = 2, Mesh = nd.Dress(k, looks.Pick(tree.Level(key) >= farLevel, nd.Once != 0, nd.Kind(k))), Box = nd.Box });
        }

        void Spare()
        {
            var em = EntityManager;
            if (prototype == Entity.Null)
            {
                prototype = Prototype(ShadowCastingMode.Off);
                casterPrototype = Prototype(ShadowCastingMode.ShadowsOnly);
            }
            using var made = em.Instantiate(prototype, TerrainNode.MaxParts * SpareBatch, Allocator.Temp);
            using var casters = em.Instantiate(casterPrototype, SpareBatch, Allocator.Temp);
            for (int i = 0; i < SpareBatch; i++)
            {
                for (int k = 0; k < TerrainNode.MaxParts; k++) spare.Add(made[TerrainNode.MaxParts * i + k]);
                spare.Add(casters[i]);
            }
        }

        Entity Prototype(ShadowCastingMode shadows)
        {
            var em = EntityManager;
            if (poolIds[0].Count == 0) Pool(0);
            var e = Spawn(poolIds[0][0], default, material, shadows);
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
            var tone = look.ToneAt(x / cm, z / cm);
            var col = tone.xyz + (1 - tone.w) * TerrainLook.Shade(look.ColorAt(gx, gy), h, look.Beach(gx, gy), 0).xyz;
            return new Vector3(col.x, col.y, col.z);
        }

        static StaticPack Pack(Action<StaticPack> fill)
        {
            var sp = new StaticPack();
            try
            {
                fill(sp);
                sp.Flush();
                sp.Batch = new MeshBatch(sp.Pack);
            }
            catch
            {
                sp.Dispose();
                throw;
            }
            return sp;
        }

        bool PumpStatics(StaticPack sp)
        {
            if (!sp.Batch.Pump(pumped, pumpedIds)) return sp.Batch.Done;
            var em = EntityManager;
            var protos = new Entity[pumped.Count];
            var infos = new MaterialMeshInfo[pumped.Count];
            var boxes = new AABB[pumped.Count];
            for (int i = 0; i < pumped.Count; i++)
            {
                var mesh = pumped[i];
                var kind = sp.Kinds[pumpedIds[i]];
                var id = graphics.RegisterMesh(mesh);
                statics.Add(mesh);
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
                        Queue(new TerrainWrite { Entity = made[k++], Kind = 2, Mesh = infos[i], Box = boxes[i] });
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
            if (startupDone && pending.Count < buildBudget) RequestEyeCover(eye);
            for (int k = 0; k < drawWants.Length && pending.Count < buildBudget; k++)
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
                if (nd.Built != 0) continue;
                behind++;
                if (!leaves[k].Offscreen) viewBehind++;
                if (tree.Distance(key, eye) <= NearGroundM) nearBehind++;
                if (nd.Pending == 0 && pending.Count < buildBudget) Request(key);
            }
            if (behind == 0) startupDone = true;
            int homesBehind = 0;
            for (int k = 0; k < homes.Length; k++)
            {
                var nd = Node(homes[k].Key);
                if (nd.Built != 0) continue;
                if (!homes[k].Offscreen) homesBehind++;
                if (nd.Pending == 0 && pending.Count < buildBudget) Request(homes[k].Key);
            }
            if (pending.Count < buildBudget)
                foreach (int key in split)
                {
                    if (pending.Count >= buildBudget) break;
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
                Tree = tree, Nodes = nodes, Drawn = drawNext, Split = split, Seen = drawnSeen, Writes = nodeWrites, Evicts = nodeEvicts, Stats = nodeStats,
                Map = ShadowViewSystem.Map, Eye = eye, Upsun = upsun, Reach = reach, TanE = tanE, Allowed = allowed, Quality = viewQuality, HideSunk = HideSunk, CastMask = CastMask,
                PixelsPerMetre = viewPpm, OncePixels = GroundOnce.Limit(quads.GroundOncePixels), FarLevel = farWant, Looks = looks, Sides = GroundOnce.Look(cam, frustum),
            };
            Expect(job);
            nodesHandle = job.Schedule(walked);
            nodesScheduled = true;
            (lodRequests, lodDraw, lodNodes) = (t1 - t0, t2 - t1, frame.Elapsed.TotalMilliseconds - t2);
            GameStatus.TerrainBehind = behind + homesBehind;
            GameStatus.TerrainViewBehind = viewBehind + homesBehind;
            GameStatus.TerrainNearBehind = nearBehind;
            (shownWanted, shownBehind, waterBehind) = (leaves.Length, behind, homesBehind);
            if (!GameStatus.Live.ContainsKey("terrain")) GameStatus.Live["terrain"] = Status;
            if (!GameStatus.Live.ContainsKey("terrain~pool")) GameStatus.Live["terrain~pool"] = PoolStatus;
            if (!GameStatus.Live.ContainsKey("terrain~water")) GameStatus.Live["terrain~water"] = WaterStatus;
            ScheduleLods(cam);
        }

        void RequestEyeCover(float3 eye)
        {
            eyeChain.Clear();
            float r = 0.5f * TerrainTree.Size(0);
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    for (int l = TerrainTree.Root; l >= 0; l--)
                    {
                        int key = tree.At(eye.x + dx * r, eye.z + dz * r, l);
                        if (key < 0 || !split.Contains(key)) break;
                        eyeChain.Add(key);
                    }
            if (eyeChain.Count == 0) return;
            for (int k = 0; k < leaves.Length && pending.Count < buildBudget; k++)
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
        partial void Refilled(int key, Mesh mesh, int indices);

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
                if (nd.Drawn == 0 && nd.Cast == 0 && nd.Wet == 0) continue;
                for (int k = 0; k < nd.PartCount && nd.Drawn != 0; k++) Show(nd.Part(k), false);
                if (nd.Cast != 0) Show(nd.Caster, false);
                for (int k = 0; k < TerrainNode.Waters && nd.Wet != 0; k++)
                    if (nd.Water(k) != Entity.Null) Show(nd.Water(k), false);
                nd.Drawn = 0;
                nd.Cast = 0;
                nd.Wet = 0;
                nodes[key] = nd;
            }
            int sunk = nodeStats[TerrainNodesJob.Sunk], jumps = drawStats[TerrainDrawJob.Jumps], held = drawStats[TerrainDrawJob.Held];
            (JumpFrames, JumpMax, JumpNow, HeldFrames, HeldMax, HeldNow) = (JumpFrames + (jumps > 0 ? 1 : 0), math.max(JumpMax, jumps), jumps, HeldFrames + (held > 0 ? 1 : 0), math.max(HeldMax, held), held);
            (drawSteady, drawVersion) = (nodeStats[TerrainNodesJob.Version] == drawVersion, nodeStats[TerrainNodesJob.Version]);
            GroundOnce.Seen(nodeStats[TerrainNodesJob.OnceSeen], nodeStats[TerrainNodesJob.Flips]);
            (lodEvicts, lodDeferred, lodShadows) = (evicts, nodeEvicts.Length - evicts, nodeStats[TerrainNodesJob.Shadows]);
            (shownDrawn, shownSunk, shownVertices, shownCasting, shownCast) = (drawn.Count - sunk, sunk, nodeStats[TerrainNodesJob.Vertices], nodeStats[TerrainNodesJob.Casting], nodeStats[TerrainNodesJob.CastVertices]);
            for (int l = 0; l < shownLevels.Length; l++) (shownLevels[l], castLevels[l]) = (nodeStats[TerrainNodesJob.Levels + l - 1], nodeStats[TerrainNodesJob.CastLevels + l - 1]);
            double t1 = frame.Elapsed.TotalMilliseconds;
            (lodEvictMs, lodApply) = (t1 - te, t1 - t0);
        }

        bool LodCurrent(Camera cam) => selected && math.distancesq(cam.transform.position, lodEye) < 0.0001f && math.abs(math.dot(((quaternion)cam.transform.rotation).value, lodTurn.value)) > 0.999999f && cam.fieldOfView == lodFov;

        public bool Settled(Camera cam) => upload == null && fielding == null && rootsReady && !lodScheduled && LodCurrent(cam) && shownBehind == 0 && waterBehind == 0 && drawSteady;

        void ScheduleLods(Camera cam)
        {
            if (LodCurrent(cam)) return;
            lodEye = cam.transform.position;
            lodTurn = cam.transform.rotation;
            lodFov = cam.fieldOfView;
            float allowed = Allowed(cam);
            GeometryUtility.CalculateFrustumPlanes(cam, frustum);
            for (int p = 0; p < 6; p++) planes[p] = new float4(frustum[p].normal, frustum[p].distance);
            lodHandle = new TerrainSelectJob { Tree = tree, Split = split, Leaves = leaves, Homes = homes, Look = look, Eye = lodEye, Allowed = allowed, Planes = planes }.Schedule(nodesHandle);
            lodScheduled = true;
            drawSteady = false;
        }

        public void NearMeshes(float3 eye, float reach, List<Mesh> into)
        {
            into.Clear();
            if (!ready || !drawn.IsCreated) return;
            foreach (int key in drawn)
                if (tree.Level(key) <= 0 && tree.Distance(key, eye) < reach && meshes.TryGetValue(key, out var m)) into.Add(m);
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
                AABB want = nd.Box;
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
                for (int k = 0; k < nd.PartCount; k++) Show(nd.Part(k), false);
                if (nd.Cast != 0) Show(nd.Caster, false);
                spare.Add(nd.Third);
                spare.Add(nd.Second);
                spare.Add(nd.Entity);
                spare.Add(nd.Caster);
            }
            if (nd.Tier < 0 || pool[nd.Tier].Count >= PoolSlack + (created[nd.Tier] - pool[nd.Tier].Count) / PoolShare)
            {
                graphics.UnregisterMesh(nd.Mesh);
                Release(meshes[key]);
                MeshesDestroyed++;
                if (nd.Tier >= 0) created[nd.Tier]--;
            }
            else
            {
                pool[nd.Tier].Add(meshes[key]);
                poolIds[nd.Tier].Add(nd.Mesh);
            }
            meshes.Remove(key);
            EvictWater(key);
            evicted++;
            if (nd.Pending != 0) nodes[key] = new TerrainNode { Pending = 1, Entity = Entity.Null };
            else nodes.Remove(key);
        }

        protected override void OnDestroy()
        {
            RenderPipelineManager.beginCameraRendering -= Eye;
            if (GameStatus.Live.Remove("terrain")) GameStatus.Lines["terrain"] = Status();
            if (GameStatus.Live.Remove("terrain~pool")) GameStatus.Lines["terrain~pool"] = PoolStatus();
            if (GameStatus.Live.Remove("terrain~water")) GameStatus.Lines["terrain~water"] = WaterStatus();
            if (lodScheduled) JobPoll.Teardown(lodHandle);
            if (nodesScheduled) JobPoll.Teardown(nodesHandle);
            if (writes.IsCreated) writes.Dispose();
            foreach (var p in pending)
            {
                JobPoll.Teardown(p.Handle);
                p.Dispose();
            }
            DisposeWater();
            waterPool.Dispose();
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
            foreach (var free in pool)
                foreach (var mesh in free) Release(mesh);
            Owned.Release(packing, sp => sp.Dispose());
            water?.Dispose();
            foreach (var mesh in statics) UnityEngine.Object.Destroy(mesh);
            DropMaterials();
            if (tree.Offset.IsCreated) { tree.Offset.Dispose(); tree.Dim.Dispose(); tree.Range.Dispose(); tree.Fine.Dispose(); }
            if (nodes.IsCreated) nodes.Dispose();
            if (split.IsCreated) split.Dispose();
            if (spare.IsCreated) spare.Dispose();
            if (drawn.IsCreated) drawn.Dispose();
            if (drawNext.IsCreated) drawNext.Dispose();
            if (fineTiles.IsCreated) fineTiles.Dispose();
            if (drawnSeen.IsCreated) drawnSeen.Dispose();
            if (nodeWrites.IsCreated) nodeWrites.Dispose();
            if (nodeEvicts.IsCreated) nodeEvicts.Dispose();
            if (nodeStats.IsCreated) nodeStats.Dispose();
            if (drawStats.IsCreated) drawStats.Dispose();
            if (drawWants.IsCreated) drawWants.Dispose();
            if (leaves.IsCreated) leaves.Dispose();
            if (homes.IsCreated) homes.Dispose();
            if (planes.IsCreated) planes.Dispose();
            if (roots.IsCreated) roots.Dispose();
            if (look.IsCreated) look.Dispose();
            else if (lookReady.IsCreated) lookReady.Dispose();
        }
    }
}
