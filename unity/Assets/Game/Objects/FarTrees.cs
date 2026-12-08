using System;
using System.Collections.Generic;
using System.Diagnostics;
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
        public const int Cap = 262144, Steps = 4096, UploadWords = 65536, StartWords = 1 << 20;
        public const float SizeLo = 0.125f, SizeHi = 1.5f;

        sealed class Plan
        {
            public int Count;
            public float MaxSizeM, Pixels, Grow;
            public TerrainViewDef Terrain;
            public Vector4[] Defs, Meshes;
            public int[] DefIndex, Species;
            public float[] Base;
        }

        sealed class Records
        {
            public int Chunk, Count, Clamped;
            public uint[] Words;
            public float YMin, YMax, RatioMin, RatioMax, BuildMs;
        }

        struct Resident
        {
            public int Base, Words, Count;
            public float YMin, YMax;
        }

        struct ChunkRef
        {
            public uint Base, Count;
            public float X, Z;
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

        static readonly int[] TextureIds = { Shader.PropertyToID("_StabbyBed"), Shader.PropertyToID("_StabbySlope") };
        static readonly int FieldUVId = Shader.PropertyToID("_StabbyFieldUV"), RecordsId = Shader.PropertyToID("_FarRecords"), ChunksId = Shader.PropertyToID("_FarChunks"),
            DefsId = Shader.PropertyToID("_FarDefs"), MeshesId = Shader.PropertyToID("_FarMeshes"), OutId = Shader.PropertyToID("_FarOut"), ArgsId = Shader.PropertyToID("_FarArgs"),
            PlanesId = Shader.PropertyToID("_Planes"), EyeId = Shader.PropertyToID("_FarEye"), AId = Shader.PropertyToID("_FarA"), BId = Shader.PropertyToID("_FarB"), GroundId = Shader.PropertyToID("_FarGround"),
            TreesId = Shader.PropertyToID("_FarTrees");
        static readonly int SrcId = Shader.PropertyToID("_Src"), DstId = Shader.PropertyToID("_Dst"), SrcAtId = Shader.PropertyToID("_SrcAt"),
            DstAtId = Shader.PropertyToID("_DstAt"), CountId = Shader.PropertyToID("_Count"), StrideId = Shader.PropertyToID("_Stride");
        static readonly uint[] Reset = { 6, 0, 0, 0 };

        public static bool Paused, FullGround;
        static FarTreeSystem live;

        Task<Plan> building;
        Plan plan;
        ObjectField field;
        ComputeShader scatter, copier;
        int kernel, clampKernel, farPass = -1, across, inFlight, capacity;
        float chunkM, wantReach = -1, lastReach;
        Vector3 wantEye, lastEye;
        bool seen;
        Material material;
        float[] nearReach;
        Vector4[] defs;
        GraphicsBuffer defBuf, meshBuf, chunkBuf, records, trees, counts, args;
        CommandBuffer cmd;
        FarPass pass;
        MaterialPropertyBlock block;
        ChunkRef[] refs;
        readonly Dictionary<int, Task<Records>> pending = new Dictionary<int, Task<Records>>();
        readonly Dictionary<int, Resident> resident = new Dictionary<int, Resident>();
        readonly HashSet<int> wanted = new HashSet<int>(), failed = new HashSet<int>();
        readonly List<int> want = new List<int>(), done = new List<int>(), drop = new List<int>();
        readonly Queue<Records> ready = new Queue<Records>();
        readonly List<int2> free = new List<int2>();
        readonly Plane[] planes = new Plane[6];
        readonly Vector4[] planeVecs = new Vector4[6];
        readonly uint[] readback = new uint[4];
        readonly Stopwatch clock = Stopwatch.StartNew();
        bool hooked, dirty = true;
        long records5;
        int clamped, uploadFrames;
        float ratioMin = float.MaxValue, ratioMax, firstReadyS = -1, startS = -1, uploadMaxMs;
        double uploadMs, buildMs;
        int built;

        protected override void OnCreate()
        {
            if (World.Name != GameSettings.ViewClient || Environment.GetEnvironmentVariable("STABBY_FAR_TREES") == "0") Enabled = false;
        }

        protected override void OnUpdate()
        {
            if (!hooked)
            {
                Start();
                return;
            }
            Stream();
        }

        void Start()
        {
            if (building == null)
            {
                var columns = World.GetExistingSystemManaged<ObjectColumnsSystem>();
                var map = World.GetExistingSystemManaged<ClientMapSystem>()?.Map;
                var view = World.GetExistingSystemManaged<ObjectViewSystem>();
                if (columns?.Library == null || columns.Field == null || map == null || view == null) return;
                if (!view.FarTreeSource(out material, out var src)) return;
                scatter = Resources.Load<ComputeShader>("FarTrees");
                farPass = material.FindPass("FarTrees");
                if (scatter == null || Resources.Load<ComputeShader>("InstanceCopy") == null || farPass < 0 || !SystemInfo.supportsComputeShaders)
                {
                    GameStatus.Lines["~far trees"] = "far trees: compute or pass missing";
                    Enabled = false;
                    return;
                }
                var lib = columns.Library;
                field = columns.Field;
                nearReach = src.Reach;
                int[] slots = (int[])src.Slots.Clone();
                var centers = (Vector4[])src.Centers.Clone();
                var colors = src.Colors.ToArray();
                var leaves = src.Leaves.ToArray();
                var first = src.FirstMesh;
                building = Task.Run(() => Species(lib, slots, centers, colors, leaves, first));
                return;
            }
            if (!building.IsCompleted) return;
            if (building.IsFaulted || building.Result == null)
            {
                GameStatus.Lines["~far trees"] = "far trees: no tree species";
                Enabled = false;
                return;
            }
            plan = building.Result;
            across = field.ChunksAcross;
            chunkM = field.ChunkMeters;
            inFlight = Math.Max(4, Environment.ProcessorCount);
            Upload();
            startS = (float)clock.Elapsed.TotalSeconds;
            live = this;
            RenderPipelineManager.beginCameraRendering += OnCamera;
            hooked = true;
        }

        void Upload()
        {
            defs = plan.Defs;
            defBuf = new GraphicsBuffer(GraphicsBuffer.Target.Structured, plan.Count, 64) { name = "Far tree defs" };
            meshBuf = new GraphicsBuffer(GraphicsBuffer.Target.Structured, plan.Meshes.Length / 3, 48) { name = "Far tree meshes" };
            meshBuf.SetData(plan.Meshes);
            refs = new ChunkRef[across * across];
            chunkBuf = new GraphicsBuffer(GraphicsBuffer.Target.Structured, refs.Length, 16) { name = "Far tree chunks" };
            trees = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Cap, 80) { name = "Far trees" };
            counts = new GraphicsBuffer(GraphicsBuffer.Target.Raw | GraphicsBuffer.Target.CopySource, 4, 4) { name = "Far tree counts" };
            args = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments | GraphicsBuffer.Target.CopyDestination, 4, 4) { name = "Far tree args" };
            counts.SetData(Reset);
            Graphics.CopyBuffer(counts, args);
            kernel = scatter.FindKernel("FarScatter");
            clampKernel = scatter.FindKernel("Clamp");
            copier = Resources.Load<ComputeShader>("InstanceCopy");
            block = new MaterialPropertyBlock();
            block.SetBuffer(TreesId, trees);
            cmd = new CommandBuffer { name = "Far tree scatter" };
            pass = new FarPass();
            Grow(StartWords);
        }

        void Stream()
        {
            if (!seen) return;
            float move = chunkM * 0.125f;
            if (wantReach < 0 || (lastEye - wantEye).sqrMagnitude > move * move || Mathf.Abs(lastReach - wantReach) > wantReach * 0.05f)
            {
                wantEye = lastEye;
                wantReach = lastReach;
                want.Clear();
                ObjectRegions.Near(across, chunkM, wantEye.x, wantEye.z, wantReach, want);
                var eye = wantEye;
                want.Sort((a, b) => ObjectRegions.Distance(across, chunkM, a, eye.x, eye.z).CompareTo(ObjectRegions.Distance(across, chunkM, b, eye.x, eye.z)));
                wanted.Clear();
                foreach (int c in want) wanted.Add(c);
                float keep = ObjectRegions.FreeReach(wantReach);
                drop.Clear();
                foreach (var kv in resident)
                    if (ObjectRegions.Distance(across, chunkM, kv.Key, eye.x, eye.z) > keep) drop.Add(kv.Key);
                foreach (int c in drop)
                {
                    var r = resident[c];
                    Free(r.Base, r.Words);
                    records5 -= r.Count;
                    resident.Remove(c);
                }
            }
            done.Clear();
            foreach (var kv in pending)
                if (kv.Value.IsCompleted) done.Add(kv.Key);
            foreach (int c in done)
            {
                var t = pending[c];
                if (!t.IsCompleted) continue;
                pending.Remove(c);
                if (t.IsFaulted || t.Result == null) { failed.Add(c); GameStatus.Lines["~far trees"] = $"far trees: chunk {c} failed"; continue; }
                buildMs += t.Result.BuildMs;
                built++;
                if (wanted.Contains(c)) ready.Enqueue(t.Result);
            }
            for (int i = 0; i < want.Count && pending.Count < inFlight; i++)
            {
                int c = want[i];
                if (resident.ContainsKey(c) || pending.ContainsKey(c) || failed.Contains(c) || Queued(c)) continue;
                var f = field;
                var p = plan;
                int n = across;
                float m = chunkM;
                pending[c] = Task.Run(() => Build(f, p, c, n, m));
            }
            if (ready.Count > 0)
            {
                long t0 = clock.ElapsedTicks;
                int words = 0;
                while (ready.Count > 0 && (words == 0 || words + ready.Peek().Words.Length <= UploadWords))
                {
                    var r = ready.Dequeue();
                    if (!wanted.Contains(r.Chunk) || resident.ContainsKey(r.Chunk)) continue;
                    words += r.Words.Length;
                    Place(r);
                }
                float ms = (float)((clock.ElapsedTicks - t0) * 1000.0 / Stopwatch.Frequency);
                uploadMs += ms;
                uploadFrames++;
                uploadMaxMs = Mathf.Max(uploadMaxMs, ms);
            }
            if (firstReadyS < 0 && Settled) firstReadyS = (float)clock.Elapsed.TotalSeconds;
        }

        bool Queued(int c)
        {
            foreach (var r in ready) if (r.Chunk == c) return true;
            return false;
        }

        void Place(Records r)
        {
            int at = Alloc(r.Words.Length);
            if (at < 0)
            {
                Grow(r.Words.Length);
                at = Alloc(r.Words.Length);
            }
            if (r.Words.Length > 0) records.SetData(r.Words, 0, at, r.Words.Length);
            resident[r.Chunk] = new Resident { Base = at, Words = r.Words.Length, Count = r.Count, YMin = r.YMin, YMax = r.YMax };
            records5 += r.Count;
            clamped += r.Clamped;
            if (r.Count > 0)
            {
                ratioMin = Mathf.Min(ratioMin, r.RatioMin);
                ratioMax = Mathf.Max(ratioMax, r.RatioMax);
            }
        }

        int Alloc(int words)
        {
            if (words == 0) return 0;
            for (int i = 0; i < free.Count; i++)
            {
                var f = free[i];
                if (f.y < words) continue;
                if (f.y == words) free.RemoveAt(i);
                else free[i] = new int2(f.x + words, f.y - words);
                return f.x;
            }
            return -1;
        }

        void Free(int at, int words)
        {
            if (words == 0) return;
            int i = 0;
            while (i < free.Count && free[i].x < at) i++;
            free.Insert(i, new int2(at, words));
            if (i + 1 < free.Count && free[i].x + free[i].y == free[i + 1].x)
            {
                free[i] = new int2(free[i].x, free[i].y + free[i + 1].y);
                free.RemoveAt(i + 1);
            }
            if (i > 0 && free[i - 1].x + free[i - 1].y == free[i].x)
            {
                free[i - 1] = new int2(free[i - 1].x, free[i - 1].y + free[i].y);
                free.RemoveAt(i);
            }
        }

        void Grow(int need)
        {
            int size = (Math.Max(capacity * 2, capacity + need) + 3) & ~3;
            var next = new GraphicsBuffer(GraphicsBuffer.Target.Raw, size, 4) { name = "Far tree records" };
            if (records != null)
            {
                int n = capacity / 4, groups = Math.Min(Math.Max((n + 255) / 256, 1), 4096);
                cmd.SetComputeBufferParam(copier, 0, SrcId, records);
                cmd.SetComputeBufferParam(copier, 0, DstId, next);
                cmd.SetComputeIntParam(copier, SrcAtId, 0);
                cmd.SetComputeIntParam(copier, DstAtId, 0);
                cmd.SetComputeIntParam(copier, CountId, n);
                cmd.SetComputeIntParam(copier, StrideId, groups * 256);
                cmd.DispatchCompute(copier, 0, groups, 1, 1);
                Graphics.ExecuteCommandBuffer(cmd);
                cmd.Clear();
                records.Dispose();
            }
            Free(capacity, size - capacity);
            capacity = size;
            records = next;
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
            lastEye = eye;
            lastReach = reach;
            seen = true;
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            int n = 0;
            uint most = 0;
            foreach (var kv in resident)
            {
                var r = kv.Value;
                if (r.Count == 0 || ObjectRegions.Distance(across, chunkM, kv.Key, eye.x, eye.z) > reach) continue;
                float x0 = kv.Key % across * chunkM, z0 = kv.Key / across * chunkM;
                var box = new Bounds();
                box.SetMinMax(new Vector3(x0 - plan.MaxSizeM, r.YMin - plan.MaxSizeM, z0 - plan.MaxSizeM), new Vector3(x0 + chunkM + plan.MaxSizeM, r.YMax + 2 * plan.MaxSizeM, z0 + chunkM + plan.MaxSizeM));
                if (!GeometryUtility.TestPlanesAABB(planes, box)) continue;
                refs[n++] = new ChunkRef { Base = (uint)r.Base, Count = (uint)r.Count, X = x0, Z = z0 };
                most = Math.Max(most, (uint)r.Count);
            }
            if (n == 0) return;
            for (int k = 0; k < plan.Count; k++)
            {
                float rr = nearReach[plan.DefIndex[k]];
                if (defs[k * 4 + 2].w != rr) { defs[k * 4 + 2].w = rr; dirty = true; }
            }
            if (dirty) { cmd.SetBufferData(defBuf, defs); dirty = false; }
            cmd.SetBufferData(chunkBuf, refs, 0, 0, n);
            cmd.SetBufferData(counts, Reset);
            for (int i = 0; i < TextureIds.Length; i++) cmd.SetComputeTextureParam(scatter, kernel, TextureIds[i], Shader.GetGlobalTexture(TextureIds[i]));
            cmd.SetComputeVectorParam(scatter, FieldUVId, Shader.GetGlobalVector(FieldUVId));
            for (int i = 0; i < 6; i++) planeVecs[i] = new Vector4(planes[i].normal.x, planes[i].normal.y, planes[i].normal.z, planes[i].distance);
            cmd.SetComputeVectorArrayParam(scatter, PlanesId, planeVecs);
            cmd.SetComputeBufferParam(scatter, kernel, RecordsId, records);
            cmd.SetComputeBufferParam(scatter, kernel, ChunksId, chunkBuf);
            cmd.SetComputeBufferParam(scatter, kernel, DefsId, defBuf);
            cmd.SetComputeBufferParam(scatter, kernel, MeshesId, meshBuf);
            cmd.SetComputeBufferParam(scatter, kernel, OutId, trees);
            cmd.SetComputeBufferParam(scatter, kernel, ArgsId, counts);
            cmd.SetComputeBufferParam(scatter, clampKernel, ArgsId, counts);
            cmd.SetComputeVectorParam(scatter, EyeId, new Vector4(eye.x, eye.y, eye.z, ppm));
            cmd.SetComputeVectorParam(scatter, AId, new Vector4(chunkM / Steps, plan.Grow, reach, q));
            cmd.SetComputeVectorParam(scatter, BId, new Vector4(SizeLo, (SizeHi - SizeLo) / 255f, pixels, Cap));
            cmd.SetComputeVectorParam(scatter, GroundId, new Vector4(FullGround ? 0 : plan.Terrain.Allowed(ppm, q), TerrainTree.Root, TerrainTree.Quads, 0));
            cmd.DispatchCompute(scatter, kernel, (int)((most + 63) / 64), n, 1);
            cmd.DispatchCompute(scatter, clampKernel, 1, 1, 1);
            cmd.CopyBuffer(counts, args);
            ctx.ExecuteCommandBuffer(cmd);
            cmd.Clear();
            pass.Setup(material, farPass, args, block);
            data.scriptableRenderer.EnqueuePass(pass);
        }

        public static bool Ready => live != null;

        public static ObjectField Field => live?.field;

        public static bool IsTree(int def) => live != null && def >= 0 && def < live.plan.Species.Length && live.plan.Species[def] >= 0;

        public static float SizeOf(int def, float size)
        {
            var p = live.plan;
            float b = p.Base[p.Species[def]];
            int q = Math.Min(255, Math.Max(0, (int)Math.Round((size / b - SizeLo) / (SizeHi - SizeLo) * 255)));
            return b * (SizeLo + (SizeHi - SizeLo) / 255f * q);
        }

        public static bool Settled
        {
            get
            {
                var s = live;
                if (s == null || !s.seen || s.wantReach < 0 || s.pending.Count > 0 || s.ready.Count > 0) return false;
                foreach (int c in s.want) if (!s.resident.ContainsKey(c) && !s.failed.Contains(c)) return false;
                return true;
            }
        }

        public static string Counts()
        {
            if (live == null || live.counts == null) return "far trees: none";
            live.counts.GetData(live.readback);
            return $"far trees {live.readback[1]} of {Cap}";
        }

        public static string Stats()
        {
            var s = live;
            if (s == null) return "far trees: none";
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0} chunks, {1} records, {2:F2} MB records, {3:F2} MB buffer, size ratio {4:F3}..{5:F3} ({6} clamped to {7}..{8}), upload {9:F3} ms mean {10:F3} ms max over {11} frames, first ready {12:F1} s ({13:F1} s after streaming began, {14} in flight, build {15:F1} ms mean per chunk)",
                s.resident.Count, s.records5, s.records5 * 5 / 1048576.0, s.capacity * 4 / 1048576.0, s.ratioMin, s.ratioMax, s.clamped, SizeLo, SizeHi,
                s.uploadFrames > 0 ? s.uploadMs / s.uploadFrames : 0, s.uploadMaxMs, s.uploadFrames, s.firstReadyS, s.firstReadyS - s.startS, s.inFlight, s.built > 0 ? s.buildMs / s.built : 0);
        }

        static Records Build(ObjectField field, Plan plan, int c, int across, float chunkM)
        {
            long t0 = Stopwatch.GetTimestamp();
            int cx = c % across, cz = c / across;
            var objs = field.Stored(cx, cz);
            float x0 = cx * chunkM, z0 = cz * chunkM, step = chunkM / Steps;
            var r = new Records { Chunk = c, YMin = float.MaxValue, YMax = float.MinValue, RatioMin = float.MaxValue };
            var xz = new List<uint>();
            var sizes = new List<byte>();
            foreach (var o in objs)
            {
                if (o.Def < 0 || o.Def >= plan.Species.Length) continue;
                int k = plan.Species[o.Def];
                if (k < 0) continue;
                uint qx = (uint)Math.Min(Steps - 1, Math.Max(0, (int)Math.Round((o.X - x0) / step)));
                uint qz = (uint)Math.Min(Steps - 1, Math.Max(0, (int)Math.Round((o.Z - z0) / step)));
                xz.Add(qx | qz << 12 | (uint)k << 24);
                float ratio = o.Size / plan.Base[k];
                r.RatioMin = Math.Min(r.RatioMin, ratio);
                r.RatioMax = Math.Max(r.RatioMax, ratio);
                if (ratio < SizeLo || ratio > SizeHi) r.Clamped++;
                sizes.Add((byte)Math.Min(255, Math.Max(0, (int)Math.Round((ratio - SizeLo) / (SizeHi - SizeLo) * 255))));
                r.YMin = Math.Min(r.YMin, o.Y);
                r.YMax = Math.Max(r.YMax, o.Y);
            }
            int n = xz.Count;
            r.Count = n;
            r.Words = new uint[n + (n + 3) / 4];
            for (int i = 0; i < n; i++)
            {
                r.Words[i] = xz[i];
                r.Words[n + (i >> 2)] |= (uint)sizes[i] << ((i & 3) * 8);
            }
            r.BuildMs = (float)((Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency);
            return r;
        }

        static Plan Species(ObjectLibrary lib, int[] slots, Vector4[] centers, float4[] colors, float4[] leaves, int[][] first)
        {
            var chosen = new List<int>();
            var species = new int[lib.Objects.Count];
            for (int d = 0; d < lib.Objects.Count; d++)
            {
                species[d] = -1;
                var def = lib.Objects[d];
                if (!lib.DrawsFar(def)) continue;
                bool baked = false;
                for (int v = 0; v < def.Variants; v++) baked |= slots[first[d][0] + v] >= 0;
                if (!baked || chosen.Count >= 256) continue;
                species[d] = chosen.Count;
                chosen.Add(d);
            }
            int count = chosen.Count;
            if (count == 0) return null;
            var defs = new Vector4[count * 4];
            var bases = new float[count];
            var meshes = new List<Vector4>();
            float maxSize = 0;
            for (int k = 0; k < count; k++)
            {
                var def = lib.Objects[chosen[k]];
                var pl = def.Placement;
                var part = def.Parts[0];
                bases[k] = pl.SizeMaxM;
                defs[k * 4] = new Vector4(pl.Sink, def.FootprintRadius(), lib.HandoffPixels(def), def.Variants);
                defs[k * 4 + 1] = new Vector4(part.ScaleX, part.ScaleY, part.ScaleZ, meshes.Count / 3);
                defs[k * 4 + 2] = new Vector4(part.OffsetX, part.OffsetY, part.OffsetZ, 0);
                defs[k * 4 + 3] = new Vector4(pl.SizeMaxM, 1 - pl.AlignToSlope, 0, 0);
                maxSize = Math.Max(maxSize, pl.SizeMaxM * SizeHi * Math.Max(part.ScaleX, Math.Max(part.ScaleY, part.ScaleZ)));
                int fallback = first[chosen[k]][0];
                for (int v = 0; v < def.Variants; v++) if (slots[first[chosen[k]][0] + v] >= 0) { fallback = first[chosen[k]][0] + v; break; }
                for (int v = 0; v < def.Variants; v++)
                {
                    int mesh = first[chosen[k]][0] + v;
                    if (slots[mesh] < 0) mesh = fallback;
                    var l = leaves[mesh];
                    meshes.Add(centers[mesh]);
                    meshes.Add(colors[mesh]);
                    meshes.Add(new Vector4(l.x, l.y, l.z, slots[mesh]));
                }
            }
            return new Plan { Count = count, MaxSizeM = maxSize, Pixels = lib.Terrain.FarTreePixels, Grow = lib.Terrain.FarGrowPixels, Terrain = lib.Terrain, Defs = defs, Meshes = meshes.ToArray(), DefIndex = chosen.ToArray(), Species = species, Base = bases };
        }

        protected override void OnDestroy()
        {
            if (hooked) RenderPipelineManager.beginCameraRendering -= OnCamera;
            if (live == this) live = null;
            if (building != null) Owned.Release(building, _ => { });
            foreach (var t in pending.Values) Owned.Release(t, _ => { });
            defBuf?.Dispose();
            meshBuf?.Dispose();
            chunkBuf?.Dispose();
            records?.Dispose();
            trees?.Dispose();
            counts?.Dispose();
            args?.Dispose();
            cmd?.Release();
        }
    }
}
