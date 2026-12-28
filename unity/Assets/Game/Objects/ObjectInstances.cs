using System;
using System.Collections.Generic;
using Stabby.World;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stabby.Game
{
    public sealed unsafe partial class ObjectInstances : IDisposable
    {
        public const int Page = 16;
        const int ShadowBit = 1 << 30, CastBits = 22, Casts = 4, Coarser = 1 << 24, SpanMask = (1 << CastBits) - 1, Masks = 64, MergeGap = 8, FirstCapacity = 8192;
        const int DirtyFade = 1, DirtyAdd = 2, DirtyKill = 4, DirtyLeaf = 8, DirtyImp = 16, DirtyThin = 32, DirtyCmd = 64;
        const int MeshFoliage = 1, MeshStructure = 2, MeshShadow = 4;
        const int Header = 16, Floats = 38, FarLeft = 1, NearLeft = 2;

        public struct Slot
        {
            public float3 Pos;
            public float Radius;
            public int Def, Mesh;
            public byte Alive, Foliage;
            public Detail.Decision Decision;
        }

        struct Op
        {
            public int Slot, Part, Kill;
            public ObjectSpawn S;
        }

        sealed class Tile
        {
            public readonly List<int> Pages = new List<int>(2);
            public int Count;
        }

        static readonly int[] PropIds =
        {
            Shader.PropertyToID("unity_ObjectToWorld"), Shader.PropertyToID("unity_WorldToObject"), Shader.PropertyToID("_BaseColor"),
            Shader.PropertyToID("_Fade"), Shader.PropertyToID("_Leaf"), Shader.PropertyToID("_Imp"), Shader.PropertyToID("_Thin"),
        };
        static readonly int[] PropFloats = { 12, 12, 4, 4, 4, 1, 1 };
        static readonly int SrcId = Shader.PropertyToID("_Src"), DstId = Shader.PropertyToID("_Dst"), SrcAtId = Shader.PropertyToID("_SrcAt"),
            DstAtId = Shader.PropertyToID("_DstAt"), CountId = Shader.PropertyToID("_Count"), StrideId = Shader.PropertyToID("_Stride");

        readonly BatchRendererGroup brg;
        readonly int spans;
        NativeArray<BatchMeshID> meshIds;
        NativeArray<BatchMaterialID> mats;
        NativeArray<byte> meshInfo, spanGroup, spanMat;
        readonly NativeArray<ObjectDefPart> defParts;
        readonly NativeArray<float4> colors, leaves;
        readonly NativeArray<bool> shadows;
        readonly NativeArray<AABB> bounds;
        readonly NativeArray<ObjectDefLod> defs;
        readonly NativeArray<int> lodSlots;

        int capacity, pages, pubPages;
        GraphicsBuffer buffer;
        BatchID batch;
        NativeArray<float> o2w, w2o, color, fade, leaf, imp, thin;
        NativeArray<Slot> slots;
        NativeArray<int> cmd, pubCmd;
        NativeArray<float4> sphere, pubSphere, pageCam, pageSphere, pubPage;
        NativeArray<byte> pageDirty, pending;
        NativeList<Op> ops, running;
        NativeList<int3> runs;
        NativeReference<int> cursor, left;
        readonly ComputeShader copier;
        JobHandle chain, publish, cullDeps;
        int* counts;
        int* stats;
        readonly Dictionary<long, Tile> owned = new Dictionary<long, Tile>();
        readonly Stack<int> free = new Stack<int>();
        DetailView last;

        public int Live { get; private set; }
        public int Draws { get; private set; }
        public int Visible { get; private set; }
        public long UploadBytes { get; private set; }
        public long PeakUploadBytes { get; private set; }
        public bool Backlog { get; private set; }
        public bool Whole { get; private set; }
        public float3 ShownAt { get; private set; }

        public static bool Supported => BatchRendererGroup.BufferTarget == BatchBufferTarget.RawBuffer;

        public ObjectInstances(Mesh[] meshes, Material[] materials, bool[] shadowMesh, bool[] foliageMesh, bool[] structureMesh, bool foliageOn,
            NativeArray<ObjectDefPart> defParts, NativeArray<float4> colors, NativeArray<float4> leaves, NativeArray<bool> shadows,
            NativeArray<AABB> bounds, NativeArray<ObjectDefLod> defs, NativeArray<int> lodSlots)
        {
            this.defParts = defParts;
            this.colors = colors;
            this.leaves = leaves;
            this.shadows = shadows;
            this.bounds = bounds;
            this.defs = defs;
            this.lodSlots = lodSlots;
            brg = new BatchRendererGroup(Cull, IntPtr.Zero);
            brg.SetGlobalBounds(new Bounds(Vector3.zero, new Vector3(1e6f, 1e6f, 1e6f)));
            spans = meshes.Length;
            int meshCount = shadowMesh.Length;
            mats = new NativeArray<BatchMaterialID>(3, Allocator.Persistent);
            for (int i = 0; i < 3; i++) mats[i] = materials[i] != null ? brg.RegisterMaterial(materials[i]) : BatchMaterialID.Null;
            meshInfo = new NativeArray<byte>(meshCount, Allocator.Persistent);
            for (int m = 0; m < meshCount; m++)
                meshInfo[m] = (byte)((foliageOn && foliageMesh[m] ? MeshFoliage : 0) | (structureMesh[m] ? MeshStructure : 0) | (shadowMesh[m] ? MeshShadow : 0));
            meshIds = new NativeArray<BatchMeshID>(spans, Allocator.Persistent);
            spanGroup = new NativeArray<byte>(spans, Allocator.Persistent);
            spanMat = new NativeArray<byte>(spans, Allocator.Persistent);
            for (int s = 0; s < spans; s++)
            {
                int info = meshInfo[s / ObjectViewSystem.Stride];
                int mat = (info & MeshFoliage) != 0 ? 2 : (info & MeshStructure) != 0 ? 1 : 0;
                spanMat[s] = (byte)mat;
                spanGroup[s] = (byte)(((info & MeshShadow) != 0 ? 1 : 0) | ((info & MeshFoliage) != 0 ? 2 : 0));
                meshIds[s] = meshes[s] != null && mats[mat] != BatchMaterialID.Null ? brg.RegisterMesh(meshes[s]) : BatchMeshID.Null;
            }
            counts = (int*)UnsafeUtility.Malloc((long)spans * Masks * sizeof(int), 16, Allocator.Persistent);
            UnsafeUtility.MemClear(counts, (long)spans * Masks * sizeof(int));
            stats = (int*)UnsafeUtility.Malloc(4 * sizeof(int), 16, Allocator.Persistent);
            UnsafeUtility.MemClear(stats, 4 * sizeof(int));
            ops = new NativeList<Op>(1024, Allocator.Persistent);
            running = new NativeList<Op>(1024, Allocator.Persistent);
            runs = new NativeList<int3>(256, Allocator.Persistent);
            cursor = new NativeReference<int>(Allocator.Persistent);
            left = new NativeReference<int>(Allocator.Persistent);
            copier = SystemInfo.supportsComputeShaders ? Resources.Load<ComputeShader>("InstanceCopy") : null;
            Grow(FirstCapacity);
        }

        public int Count(long key) => owned.TryGetValue(key, out var t) ? t.Count : 0;

        public void Add(long key, in ObjectSpawn s, int part)
        {
            if (!owned.TryGetValue(key, out var t)) owned[key] = t = new Tile();
            int at = t.Count % Page;
            if (at == 0) t.Pages.Add(free.Count > 0 ? free.Pop() : pages++);
            ops.Add(new Op { Slot = t.Pages[t.Pages.Count - 1] * Page + at, Part = part, S = s });
            t.Count++;
            Live++;
        }

        public int Kill(long key)
        {
            if (!owned.TryGetValue(key, out var t)) return 0;
            foreach (int p in t.Pages)
            {
                ops.Add(new Op { Slot = p, Kill = 1 });
                free.Push(p);
            }
            owned.Remove(key);
            Live -= t.Count;
            return t.Count;
        }

        public void Update(in DetailView view, float near)
        {
            Whole = false;
            if (!JobPoll.Done(chain) || !JobPoll.Done(cullDeps)) return;
            if (stats[2] > 0)
            {
                Draws = stats[0];
                Visible = stats[1];
                UnsafeUtility.MemClear(stats, 4 * sizeof(int));
            }
            Backlog = left.Value == NearLeft;
            if (view.PixelsPerMetre <= 0) return;
            long bytes = 0;
            if (pages * Page > capacity)
            {
                int c = capacity;
                while (c < pages * Page) c *= 2;
                bytes = Grow(c);
            }
            bytes += Upload();
            UploadBytes = bytes;
            PeakUploadBytes = math.max(PeakUploadBytes, bytes);
            bool full = !ObjectLodSystem.Same(view, last);
            Whole = !full && left.Value == 0 && ops.Length == 0;
            ShownAt = last.Camera;
            var swap = ops;
            ops = running;
            running = swap;
            ops.Clear();
            last = view;
            pubPages = pages;
            publish = new PublishJob
            {
                Runs = runs, Cmd = cmd, Sphere = sphere, PageSphere = pageSphere, PubCmd = pubCmd, PubSphere = pubSphere, PubPage = pubPage,
            }.Schedule();
            var h = new ApplyJob
            {
                Ops = running, DefParts = defParts, Colors = colors, Leaves = leaves, Bounds = bounds, MeshInfo = meshInfo,
                Slots = slots, Cmd = cmd, Sphere = sphere, PageDirty = pageDirty, O2W = o2w, W2O = w2o, Color = color, Fade = fade, Leaf = leaf, Imp = imp, Thin = thin,
            }.Schedule(publish);
            h = new LodJob
            {
                View = view, Full = full, Defs = defs, Shadows = shadows, LodSlots = lodSlots, MeshIds = meshIds,
                Slots = slots, Cmd = cmd, PageDirty = pageDirty, PageCam = pageCam, Fade = fade, Leaf = leaf, Imp = imp, Thin = thin,
            }.Schedule(pages, 8, h);
            chain = new RunsJob
            {
                Pages = pages, Slots = slots, Sphere = sphere, PageDirty = pageDirty, Pending = pending, PageSphere = pageSphere, Runs = runs, Cursor = cursor, Left = left, Near = new float4(view.Camera, near),
            }.Schedule(h);
        }

        long Upload()
        {
            long bytes = 0;
            for (int i = 0; i < runs.Length; i++)
            {
                var r = runs[i];
                int s0 = r.x * Page, n = (r.y - r.x) * Page;
                bool add = (r.z & DirtyAdd) != 0;
                if (add)
                {
                    bytes += Put(o2w, 0, s0, n) + Put(w2o, 1, s0, n) + Put(color, 2, s0, n);
                }
                if (add || (r.z & DirtyFade) != 0) bytes += Put(fade, 3, s0, n);
                if (add || (r.z & DirtyLeaf) != 0) bytes += Put(leaf, 4, s0, n);
                if (add || (r.z & DirtyImp) != 0) bytes += Put(imp, 5, s0, n);
                if (add || (r.z & DirtyThin) != 0) bytes += Put(thin, 6, s0, n);
            }
            return bytes;
        }

        static int Base(int region, int cap)
        {
            int at = Header;
            for (int i = 0; i < region; i++) at += PropFloats[i] * cap;
            return at;
        }

        long Put(NativeArray<float> src, int region, int s0, int n)
        {
            int k = PropFloats[region];
            buffer.SetData(src, s0 * k, Base(region, capacity) + s0 * k, n * k);
            return (long)n * k * 4;
        }

        static void Resize<T>(ref NativeArray<T> a, int length, int keep) where T : struct
        {
            var b = new NativeArray<T>(length, Allocator.Persistent);
            if (a.IsCreated)
            {
                NativeArray<T>.Copy(a, 0, b, 0, math.min(keep, a.Length));
                a.Dispose();
            }
            a = b;
        }

        long Grow(int c)
        {
            int old = capacity;
            capacity = c;
            Resize(ref o2w, c * 12, old * 12);
            Resize(ref w2o, c * 12, old * 12);
            Resize(ref color, c * 4, old * 4);
            Resize(ref fade, c * 4, old * 4);
            Resize(ref leaf, c * 4, old * 4);
            Resize(ref imp, c, old);
            Resize(ref thin, c, old);
            Resize(ref slots, c, old);
            Resize(ref cmd, c, old);
            Resize(ref pubCmd, c, old);
            Resize(ref sphere, c, old);
            Resize(ref pubSphere, c, old);
            Resize(ref pageCam, c / Page, old / Page);
            Resize(ref pageSphere, c / Page, old / Page);
            Resize(ref pubPage, c / Page, old / Page);
            Resize(ref pageDirty, c / Page, old / Page);
            Resize(ref pending, c / Page, old / Page);
            for (int p = old / Page; p < c / Page; p++) pageSphere[p] = pubPage[p] = new float4(0, 0, 0, -1);
            var next = new GraphicsBuffer(GraphicsBuffer.Target.Raw, Header + Floats * c, 4);
            next.SetData(new float[Header], 0, 0, Header);
            long bytes = Header * 4;
            bool copy = buffer != null && copier != null;
            if (copy)
                for (int i = 0; i < PropFloats.Length; i++) Copy(next, Base(i, old), Base(i, c), PropFloats[i] * old);
            if (buffer != null)
            {
                brg.RemoveBatch(batch);
                buffer.Release();
            }
            buffer = next;
            if (!copy && old > 0)
            {
                bytes += Put(o2w, 0, 0, c) + Put(w2o, 1, 0, c) + Put(color, 2, 0, c) + Put(fade, 3, 0, c) + Put(leaf, 4, 0, c) + Put(imp, 5, 0, c) + Put(thin, 6, 0, c);
                pubCmd.CopyFrom(cmd);
                pubSphere.CopyFrom(sphere);
                pubPage.CopyFrom(pageSphere);
                UnsafeUtility.MemClear(pending.GetUnsafePtr(), pending.Length);
            }
            var meta = new NativeArray<MetadataValue>(PropIds.Length, Allocator.Temp);
            for (int i = 0; i < PropIds.Length; i++) meta[i] = new MetadataValue { NameID = PropIds[i], Value = 0x80000000u | (uint)(Base(i, c) * 4) };
            batch = brg.AddBatch(meta, buffer.bufferHandle);
            meta.Dispose();
            return bytes;
        }

        void Copy(GraphicsBuffer dst, int from, int to, int floats)
        {
            int n = floats / 4, groups = math.clamp((n + 255) / 256, 1, 4096);
            copier.SetBuffer(0, SrcId, buffer);
            copier.SetBuffer(0, DstId, dst);
            copier.SetInt(SrcAtId, from / 4);
            copier.SetInt(DstAtId, to / 4);
            copier.SetInt(CountId, n);
            copier.SetInt(StrideId, groups * 256);
            copier.Dispatch(0, groups, 1, 1);
        }

        public static bool CastTiers = true;

        static int CastTier(int cmd, int cascade, int camera) =>
            Detail.ShadowGeometry(camera, cmd >> (CastBits + 2 * math.min(cascade, Casts - 1)) & 3);

        static int Drawn(int cmd, int left, bool own, out int span, out bool coarser)
        {
            span = (cmd & SpanMask) - 1;
            coarser = false;
            if (!own) return left;
            int camera = span % ObjectViewSystem.Stride, tier = CastTier(cmd, math.tzcnt(left), camera), mask = 0;
            for (int k = 0; left >> k != 0; k++)
                if ((left >> k & 1) != 0 && CastTier(cmd, k, camera) == tier) mask |= 1 << k;
            span += tier - camera;
            coarser = tier != camera;
            return mask;
        }

        partial void Tally(ref JobHandle h, NativeArray<byte> vis, NativeArray<byte> any, uint layers, bool light, in LODParameters lod);

        partial void DropTally();

        public static bool CastReach = true;
        public static bool Drawing = true;

        JobHandle Cull(BatchRendererGroup group, BatchCullingContext ctx, BatchCullingOutput output, IntPtr user)
        {
            bool light = ctx.viewType == BatchCullingViewType.Light, sun = light && ctx.projectionType == BatchCullingProjectionType.Orthographic;
            if (pubPages == 0 || (!light && ctx.viewType != BatchCullingViewType.Camera)) return default;
            int splits = math.min(ctx.cullingSplits.Length, 6);
            var planes = new NativeArray<float4>(ctx.cullingPlanes.Length, Allocator.TempJob);
            for (int i = 0; i < planes.Length; i++)
            {
                var p = ctx.cullingPlanes[i];
                planes[i] = new float4(p.normal.x, p.normal.y, p.normal.z, p.distance);
            }
            var split = new NativeArray<int2>(splits, Allocator.TempJob);
            for (int i = 0; i < splits; i++) split[i] = new int2(ctx.cullingSplits[i].cullingPlaneOffset, ctx.cullingSplits[i].cullingPlaneCount);
            bool round = sun && CastReach;
            for (int i = 0; i < splits; i++) round &= ctx.cullingSplits[i].sphereRadius > 0;
            var spheres = new NativeArray<float4>(round ? splits : 0, Allocator.TempJob);
            for (int i = 0; i < spheres.Length; i++) spheres[i] = new float4(ctx.cullingSplits[i].sphereCenter, ctx.cullingSplits[i].sphereRadius);
            var vis = new NativeArray<byte>(pubPages * Page, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var any = new NativeArray<byte>(pubPages, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var h = new VisJob { Light = light, Planes = planes, Splits = split, Spheres = spheres, Core = spheres.Length > 0 ? ctx.cullingSplits[0].cascadeBlendCullingFactor : 1f, Sun = ((float4)ctx.localToWorldMatrix.GetColumn(2)).xyz,
                Frustum = new int2(ctx.receiverPlaneOffset, ctx.receiverPlaneCount), PubCmd = pubCmd, PubSphere = pubSphere, PubPage = pubPage, Vis = vis, Any = any }
                .Schedule(pubPages, 16, publish);
            uint layers = Drawing ? ctx.cullingLayerMask : 0;
            h = new EmitJob
            {
                Vis = vis, Any = any, PubCmd = pubCmd, SpanGroup = spanGroup, SpanMat = spanMat, MeshIds = meshIds, Mats = mats, Batch = batch,
                AllowFlat = (layers & 1u) != 0, AllowFoliage = (layers & (1u << ObjectViewSystem.FoliageLayer)) != 0, Light = light, Own = sun && CastTiers,
                Counts = counts, Stats = stats, Out = (BatchCullingOutputDrawCommands*)output.drawCommands.GetUnsafePtr(),
            }.Schedule(JobHandle.CombineDependencies(h, cullDeps));
            if (sun || !light) Tally(ref h, vis, any, layers, light, ctx.lodParameters);
            planes.Dispose(h);
            split.Dispose(h);
            spheres.Dispose(h);
            vis.Dispose(h);
            any.Dispose(h);
            cullDeps = h;
            return h;
        }

        public void Dispose()
        {
            JobPoll.Teardown(chain);
            JobPoll.Teardown(cullDeps);
            DropTally();
            brg.Dispose();
            buffer?.Release();
            buffer = null;
            foreach (var a in new[] { o2w, w2o, color, fade, leaf, imp, thin }) a.Dispose();
            slots.Dispose();
            cmd.Dispose();
            pubCmd.Dispose();
            sphere.Dispose();
            pubSphere.Dispose();
            pageCam.Dispose();
            pageSphere.Dispose();
            pubPage.Dispose();
            pageDirty.Dispose();
            pending.Dispose();
            cursor.Dispose();
            left.Dispose();
            ops.Dispose();
            running.Dispose();
            runs.Dispose();
            meshIds.Dispose();
            mats.Dispose();
            meshInfo.Dispose();
            spanGroup.Dispose();
            spanMat.Dispose();
            UnsafeUtility.Free(counts, Allocator.Persistent);
            UnsafeUtility.Free(stats, Allocator.Persistent);
        }

        static void Put3x4(NativeArray<float> a, int s, in float4x4 m)
        {
            int o = s * 12;
            a[o] = m.c0.x; a[o + 1] = m.c0.y; a[o + 2] = m.c0.z;
            a[o + 3] = m.c1.x; a[o + 4] = m.c1.y; a[o + 5] = m.c1.z;
            a[o + 6] = m.c2.x; a[o + 7] = m.c2.y; a[o + 8] = m.c2.z;
            a[o + 9] = m.c3.x; a[o + 10] = m.c3.y; a[o + 11] = m.c3.z;
        }

        static void Put4(NativeArray<float> a, int s, float4 v)
        {
            int o = s * 4;
            a[o] = v.x; a[o + 1] = v.y; a[o + 2] = v.z; a[o + 3] = v.w;
        }

        [BurstCompile]
        struct PublishJob : IJob
        {
            [ReadOnly] public NativeList<int3> Runs;
            [ReadOnly] public NativeArray<int> Cmd;
            [ReadOnly] public NativeArray<float4> Sphere, PageSphere;
            public NativeArray<int> PubCmd;
            public NativeArray<float4> PubSphere, PubPage;

            public void Execute()
            {
                for (int i = 0; i < Runs.Length; i++)
                {
                    var r = Runs[i];
                    int s0 = r.x * Page, n = (r.y - r.x) * Page;
                    NativeArray<int>.Copy(Cmd, s0, PubCmd, s0, n);
                    NativeArray<float4>.Copy(Sphere, s0, PubSphere, s0, n);
                    NativeArray<float4>.Copy(PageSphere, r.x, PubPage, r.x, r.y - r.x);
                }
            }
        }

        [BurstCompile]
        struct ApplyJob : IJob
        {
            [ReadOnly] public NativeList<Op> Ops;
            [ReadOnly] public NativeArray<ObjectDefPart> DefParts;
            [ReadOnly] public NativeArray<float4> Colors, Leaves;
            [ReadOnly] public NativeArray<AABB> Bounds;
            [ReadOnly] public NativeArray<byte> MeshInfo;
            public NativeArray<Slot> Slots;
            public NativeArray<int> Cmd;
            public NativeArray<float4> Sphere;
            public NativeArray<byte> PageDirty;
            public NativeArray<float> O2W, W2O, Color, Fade, Leaf, Imp, Thin;

            public void Execute()
            {
                for (int i = 0; i < Ops.Length; i++)
                {
                    var op = Ops[i];
                    if (op.Kill != 0)
                    {
                        for (int k = 0; k < Page; k++)
                        {
                            int x = op.Slot * Page + k;
                            var sl = Slots[x];
                            sl.Alive = 0;
                            Slots[x] = sl;
                            Cmd[x] = 0;
                        }
                        PageDirty[op.Slot] |= DirtyKill;
                        continue;
                    }
                    var s = op.S;
                    var dp = DefParts[op.Part];
                    int mesh = dp.Mesh + s.Variant, info = MeshInfo[mesh];
                    bool shadow = (info & MeshShadow) != 0, foliage = (info & MeshFoliage) != 0;
                    var c = Colors[mesh];
                    var scale = dp.Scale * s.Size;
                    float ground = dp.Ground == ObjectViewSystem.GroundDungeon ? s.P.y + Structures.DungeonFloorY : dp.Ground == ObjectViewSystem.GroundField ? s.Field : s.Ground;
                    var ltw = math.mul(float4x4.TRS(s.P, s.Q, new float3(1)), float4x4.TRS(dp.Offset * s.Size, quaternion.identity, scale));
                    int at = op.Slot;
                    Put3x4(O2W, at, ltw);
                    Put3x4(W2O, at, math.inverse(ltw));
                    Put4(Color, at, new float4(c.xyz * (0.86f + 0.28f * math.frac(s.Variant * 0.618034f + s.Size * 3.7f + s.P.x * 0.013f)), (info & MeshStructure) != 0 ? ObjectViewSystem.SiteAlpha(c.w, s.Site) : c.w));
                    Put4(Fade, at, new float4(1, ObjectFade.Pack(shadow ? 1 : 0, s.Road), ground, ObjectFade.Contact(s.Contact, ltw, Bounds[mesh], ground)));
                    if (foliage)
                    {
                        var l = Leaves[mesh];
                        float leafTint = 0.88f + 0.24f * math.frac(s.Variant * 0.381966f + s.P.z * 0.0171f + s.Size * 1.3f);
                        float hue = 2f * math.frac(s.Variant * 0.7548777f + s.P.x * 0.0093f + s.P.z * 0.0061f) - 1f;
                        Put4(Leaf, at, new float4(l.xyz * leafTint * (1f + hue * new float3(0.16f, 0.06f, -0.13f)), l.w));
                    }
                    else Put4(Leaf, at, new float4(0.2f, 0.3f, 0.1f, 2));
                    Imp[at] = 0;
                    Thin[at] = 0;
                    var b = Bounds[mesh];
                    float colScale = math.sqrt(math.cmax(new float3(math.lengthsq(ltw.c0.xyz), math.lengthsq(ltw.c1.xyz), math.lengthsq(ltw.c2.xyz))));
                    Sphere[at] = new float4(math.transform(ltw, b.Center), math.length(b.Extents) * colScale);
                    Slots[at] = new Slot { Pos = ltw.c3.xyz, Radius = 0.5f * dp.Longest * s.Size, Def = s.Def, Mesh = mesh, Alive = 1, Foliage = (byte)(foliage ? 1 : 0) };
                    Cmd[at] = 0;
                    PageDirty[at / Page] |= DirtyAdd;
                }
            }
        }

        [BurstCompile]
        struct LodJob : IJobParallelFor
        {
            public DetailView View;
            public bool Full;
            [ReadOnly] public NativeArray<ObjectDefLod> Defs;
            [ReadOnly] public NativeArray<bool> Shadows;
            [ReadOnly] public NativeArray<int> LodSlots;
            [ReadOnly] public NativeArray<BatchMeshID> MeshIds;
            [NativeDisableParallelForRestriction] public NativeArray<Slot> Slots;
            [NativeDisableParallelForRestriction] public NativeArray<int> Cmd;
            public NativeArray<byte> PageDirty;
            public NativeArray<float4> PageCam;
            [NativeDisableParallelForRestriction] public NativeArray<float> Fade, Leaf, Imp, Thin;

            int TexelTiers(in Slot sl, int was)
            {
                int bits = 0;
                var def = Defs[sl.Def];
                var t = def.Rule.Geometry.Scaled(View.Quality);
                for (int k = 1; k < Casts; k++)
                {
                    int at = CastBits + 2 * k;
                    int tier = math.min(Detail.TexelGeometry(2f * sl.Radius, k, t, View.Shadows, (was & ShadowBit) != 0 ? was >> at & 3 : -1), def.Lods - 1);
                    while (tier > 0 && MeshIds[sl.Mesh * ObjectViewSystem.Stride + tier] == BatchMeshID.Null) tier--;
                    bits |= tier << at;
                }
                return bits;
            }

            public void Execute(int p)
            {
                int dirty = PageDirty[p];
                var cam = PageCam[p];
                if (!Full && (dirty & DirtyAdd) == 0 && cam.w > 0 && math.distance(View.Camera, cam.xyz) < cam.w) return;
                float slack = Detail.Never;
                int changed = 0;
                bool any = false;
                for (int k = 0; k < Page; k++)
                {
                    int s = p * Page + k;
                    var sl = Slots[s];
                    if (sl.Alive == 0) continue;
                    any = true;
                    bool foliage = sl.Foliage != 0, cast = Shadows[sl.Mesh];
                    var r = ObjectLodEval.Evaluate(View, Defs[sl.Def], cast, LodSlots[sl.Mesh], foliage, foliage, sl.Radius, sl.Pos, sl.Decision);
                    if (r.Decision.Bits != sl.Decision.Bits)
                    {
                        sl.Decision = r.Decision;
                        Slots[s] = sl;
                    }
                    int c = 0;
                    if (r.On)
                    {
                        int span = sl.Mesh * ObjectViewSystem.Stride + r.Offset;
                        if (MeshIds[span] != BatchMeshID.Null) c = (span + 1) | (r.Shadow >= 0.5f && cast ? ShadowBit | TexelTiers(sl, Cmd[s]) : 0);
                        int f = s * 4;
                        float y = ObjectFade.Pack(r.Shadow, ObjectFade.Road(Fade[f + 1]));
                        if (Fade[f] != r.Fade || Fade[f + 1] != y) { Fade[f] = r.Fade; Fade[f + 1] = y; changed |= DirtyFade; }
                        if (foliage && Leaf[f + 3] != r.Wind) { Leaf[f + 3] = r.Wind; changed |= DirtyLeaf; }
                        if (r.HasImp && Imp[s] != r.Imp) { Imp[s] = r.Imp; changed |= DirtyImp; }
                        if (r.HasThin && Thin[s] != r.Thin) { Thin[s] = r.Thin; changed |= DirtyThin; }
                    }
                    if (c != Cmd[s]) { Cmd[s] = c; changed |= DirtyCmd; }
                    slack = math.min(slack, r.Slack);
                }
                if (!any) return;
                if (changed != 0) PageDirty[p] = (byte)(dirty | changed);
                PageCam[p] = new float4(View.Camera, slack);
            }
        }

        [BurstCompile]
        struct RunsJob : IJob
        {
            public int Pages;
            public float4 Near;
            [ReadOnly] public NativeArray<Slot> Slots;
            [ReadOnly] public NativeArray<float4> Sphere;
            public NativeArray<byte> PageDirty, Pending;
            public NativeArray<float4> PageSphere;
            public NativeList<int3> Runs;
            public NativeReference<int> Cursor, Left;

            static int Cost(int flags) => Page * 4 * ((flags & DirtyAdd) != 0 ? Floats : 4 * math.countbits(flags & (DirtyFade | DirtyLeaf)) + math.countbits(flags & (DirtyImp | DirtyThin)));

            public void Execute()
            {
                Runs.Clear();
                for (int p = 0; p < Pages; p++)
                {
                    int d = PageDirty[p];
                    if (d == 0) continue;
                    PageDirty[p] = 0;
                    if ((d & (DirtyAdd | DirtyKill)) != 0) PageSphere[p] = Bound(p);
                    Pending[p] = (byte)(Pending[p] | d);
                }
                var budget = new FrameBudget(FrameBudget.InstanceUploadBytes);
                int start = -1, end = -1, flags = 0, from = Pages > 0 ? Cursor.Value % Pages : 0, stop = -1;
                bool full = false;
                for (int p = 0; p < Pages && !full; p++)
                    if (Pending[p] != 0 && IsNear(p) && !Take(p, 0, ref budget, ref start, ref end, ref flags)) full = true;
                if (start >= 0) Runs.Add(new int3(start, end, flags));
                start = -1;
                for (int i = 0; i < Pages && !full; i++)
                {
                    int p = from + i < Pages ? from + i : from + i - Pages;
                    if (Pending[p] == 0) continue;
                    if (!Take(p, MergeGap, ref budget, ref start, ref end, ref flags)) { stop = p; break; }
                }
                if (start >= 0) Runs.Add(new int3(start, end, flags));
                if (stop >= 0) Cursor.Value = stop;
                Left.Value = full ? NearLeft : stop >= 0 ? FarLeft : 0;
            }

            bool Take(int p, int gap, ref FrameBudget budget, ref int start, ref int end, ref int flags)
            {
                int d = Pending[p];
                if (start >= 0 && (p < end || p - end > gap))
                {
                    Runs.Add(new int3(start, end, flags));
                    start = -1;
                }
                int cost = start < 0 ? Cost(d) : Cost(flags | d) * (p + 1 - start) - Cost(flags) * (end - start);
                if (!budget.Take(cost)) return false;
                Pending[p] = 0;
                if (start < 0) { start = p; flags = 0; }
                end = p + 1;
                flags |= d;
                return true;
            }

            bool IsNear(int p)
            {
                float4 s = PageSphere[p];
                return s.w >= 0f && math.distance(s.xyz, Near.xyz) - s.w < Near.w;
            }

            float4 Bound(int p)
            {
                float3 lo = float.MaxValue, hi = float.MinValue;
                bool any = false;
                for (int k = 0; k < Page; k++)
                {
                    int s = p * Page + k;
                    if (Slots[s].Alive == 0) continue;
                    var b = Sphere[s];
                    lo = math.min(lo, b.xyz - b.w);
                    hi = math.max(hi, b.xyz + b.w);
                    any = true;
                }
                if (!any) return new float4(0, 0, 0, -1);
                float3 c = 0.5f * (lo + hi);
                float r = 0;
                for (int k = 0; k < Page; k++)
                {
                    int s = p * Page + k;
                    if (Slots[s].Alive == 0) continue;
                    var b = Sphere[s];
                    r = math.max(r, math.distance(c, b.xyz) + b.w);
                }
                return new float4(c, r);
            }
        }

        [BurstCompile]
        struct VisJob : IJobParallelFor
        {
            public bool Light;
            [ReadOnly] public NativeArray<float4> Planes;
            [ReadOnly] public NativeArray<float4> Spheres;
            [ReadOnly] public NativeArray<int2> Splits;
            public float3 Sun;
            public float Core;
            public int2 Frustum;
            [ReadOnly] public NativeArray<int> PubCmd;
            [ReadOnly] public NativeArray<float4> PubSphere, PubPage;
            [NativeDisableParallelForRestriction] public NativeArray<byte> Vis;
            public NativeArray<byte> Any;

            int Mask(float4 b, int within)
            {
                int mask = 0;
                for (int k = 0; k < Splits.Length; k++)
                {
                    if ((within & (1 << k)) == 0) continue;
                    var sp = Splits[k];
                    bool inside = true;
                    for (int i = sp.x; i < sp.x + sp.y; i++)
                    {
                        var pl = Planes[i];
                        if (math.dot(pl.xyz, b.xyz) + pl.w < -b.w) { inside = false; break; }
                    }
                    if (inside) mask |= 1 << k;
                }
                return mask;
            }

            int Reached(float4 b, int mask)
            {
                for (int k = 0; k < Spheres.Length; k++)
                {
                    if ((mask & (1 << k)) == 0) continue;
                    var sp = Spheres[k];
                    float3 d = b.xyz - sp.xyz;
                    float along = math.dot(d, Sun), reach = sp.w + b.w, left = reach * reach - (math.lengthsq(d) - along * along);
                    if (left < 0 || along > 0 && along * along > left) mask &= ~(1 << k);
                }
                return mask;
            }

            float Length(float4 b)
            {
                float best = 1e15f;
                for (int i = Frustum.x; i < Frustum.x + Frustum.y; i++)
                {
                    var pl = Planes[i];
                    float down = -math.dot(pl.xyz, Sun);
                    if (down > 1e-5f) best = math.min(best, (math.dot(pl.xyz, b.xyz) + pl.w + b.w * math.sqrt(math.max(1 - down * down, 0))) / down);
                }
                return math.max(best, 0);
            }

            int Covered(float4 b, int mask)
            {
                if ((mask & (mask - 1)) == 0) return mask;
                float3 end = b.xyz + Sun * Length(b);
                for (int k = 0; k < Spheres.Length; k++)
                {
                    if ((mask & (1 << k)) == 0) continue;
                    var sp = Spheres[k];
                    float room = sp.w * Core - b.w;
                    if (room > 0 && math.max(math.distancesq(b.xyz, sp.xyz), math.distancesq(end, sp.xyz)) < room * room) return mask & ((2 << k) - 1);
                }
                return mask;
            }

            public void Execute(int p)
            {
                var ps = PubPage[p];
                int pm = ps.w < 0 ? 0 : Reached(ps, Mask(ps, (1 << Splits.Length) - 1));
                int seen = 0;
                for (int k = 0; k < Page; k++)
                {
                    int s = p * Page + k;
                    int c = PubCmd[s], m = 0;
                    if (pm != 0 && c != 0 && (!Light || (c & ShadowBit) != 0)) m = Covered(PubSphere[s], Reached(PubSphere[s], Mask(PubSphere[s], pm)));
                    Vis[s] = (byte)m;
                    seen |= m;
                }
                Any[p] = (byte)(seen != 0 ? 1 : 0);
            }
        }

        [BurstCompile]
        struct EmitJob : IJob
        {
            [ReadOnly] public NativeArray<byte> Vis, Any;
            [ReadOnly] public NativeArray<int> PubCmd;
            [ReadOnly] public NativeArray<byte> SpanGroup, SpanMat;
            [ReadOnly] public NativeArray<BatchMeshID> MeshIds;
            [ReadOnly] public NativeArray<BatchMaterialID> Mats;
            public BatchID Batch;
            public bool AllowFlat, AllowFoliage, Light, Own;
            [NativeDisableUnsafePtrRestriction] public int* Counts;
            [NativeDisableUnsafePtrRestriction] public int* Stats;
            [NativeDisableUnsafePtrRestriction] public BatchCullingOutputDrawCommands* Out;

            bool Key(int s, ref int left, out int key, out int span, out bool coarser)
            {
                key = span = 0;
                coarser = false;
                if (left == 0) return false;
                int v = Drawn(PubCmd[s], left, Own, out span, out coarser);
                left &= ~v;
                bool foliage = (SpanGroup[span] & 2) != 0;
                if (foliage ? !AllowFoliage : !AllowFlat) return false;
                key = span * Masks + v;
                return true;
            }

            public void Execute()
            {
                var touched = new NativeList<long>(256, Allocator.Temp);
                int total = 0;
                for (int s = 0; s < Vis.Length; s++)
                {
                    if ((s & (Page - 1)) == 0 && Any[s / Page] == 0) { s += Page - 1; continue; }
                    int left = Vis[s];
                    while (Key(s, ref left, out int key, out int span, out _))
                    {
                        if (Counts[key]++ == 0) touched.Add(((long)SpanGroup[span] << 48) | ((long)SpanMat[span] << 40) | (uint)key);
                        total++;
                    }
                }
                var o = new BatchCullingOutputDrawCommands();
                if (touched.Length > 0)
                {
                    touched.Sort();
                    int n = touched.Length;
                    o.drawCommands = (BatchDrawCommand*)UnsafeUtility.Malloc(UnsafeUtility.SizeOf<BatchDrawCommand>() * n, UnsafeUtility.AlignOf<BatchDrawCommand>(), Allocator.TempJob);
                    o.visibleInstances = (int*)UnsafeUtility.Malloc(sizeof(int) * total, UnsafeUtility.AlignOf<int>(), Allocator.TempJob);
                    o.drawRanges = (BatchDrawRange*)UnsafeUtility.Malloc(UnsafeUtility.SizeOf<BatchDrawRange>() * 4, UnsafeUtility.AlignOf<BatchDrawRange>(), Allocator.TempJob);
                    int offset = 0, ranges = 0, lastGroup = -1;
                    for (int i = 0; i < n; i++)
                    {
                        int key = (int)(touched[i] & 0xFFFFFFFF), span = key / Masks, group = SpanGroup[span];
                        if (group != lastGroup)
                        {
                            o.drawRanges[ranges++] = new BatchDrawRange
                            {
                                drawCommandsType = BatchDrawCommandType.Direct, drawCommandsBegin = (uint)i, drawCommandsCount = 0,
                                filterSettings = new BatchFilterSettings
                                {
                                    renderingLayerMask = 1, layer = (byte)((group & 2) != 0 ? ObjectViewSystem.FoliageLayer : 0), motionMode = MotionVectorGenerationMode.ForceNoMotion,
                                    shadowCastingMode = (group & 1) != 0 ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = true, staticShadowCaster = false, allDepthSorted = false,
                                },
                            };
                            lastGroup = group;
                        }
                        o.drawRanges[ranges - 1].drawCommandsCount++;
                        int count = Counts[key];
                        o.drawCommands[i] = new BatchDrawCommand
                        {
                            visibleOffset = (uint)offset, visibleCount = (uint)count, batchID = Batch, materialID = Mats[SpanMat[span]], meshID = MeshIds[span],
                            submeshIndex = 0, splitVisibilityMask = (ushort)(key % Masks), flags = Own ? BatchDrawCommandFlags.LODCrossFadeValuePacked : BatchDrawCommandFlags.None, sortingPosition = 0,
                        };
                        Counts[key] = offset;
                        offset += count;
                    }
                    for (int s = 0; s < Vis.Length; s++)
                    {
                        if ((s & (Page - 1)) == 0 && Any[s / Page] == 0) { s += Page - 1; continue; }
                        int left = Vis[s];
                        while (Key(s, ref left, out int key, out _, out bool coarser)) o.visibleInstances[Counts[key]++] = coarser ? s | Coarser : s;
                    }
                    for (int i = 0; i < n; i++) Counts[(int)(touched[i] & 0xFFFFFFFF)] = 0;
                    o.drawCommandCount = n;
                    o.visibleInstanceCount = total;
                    o.drawRangeCount = ranges;
                }
                *Out = o;
                if (!Light && (AllowFlat || AllowFoliage))
                {
                    Stats[0] = math.max(Stats[0], touched.Length);
                    Stats[1] = math.max(Stats[1], total);
                    Stats[2]++;
                }
            }
        }
    }
}
