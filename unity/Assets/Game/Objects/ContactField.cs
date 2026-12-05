using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Stabby.World;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using UnityEngine;

namespace Stabby.Game
{
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class ContactFieldSystem : SystemBase
    {
        public const int Res = 1024;
        public const float RebuildShare = 0.15f;

        sealed class Layer
        {
            public readonly string Name, Line;
            public readonly int TextureId, UVId;
            public NativeArray<byte> Data;
            public NativeReference<int> Columns;
            public ContactWindow Window, Next;
            public Texture2D Texture;
            public Vector2 Center = new Vector2(float.MaxValue, float.MaxValue);
            public int Builds;
            public bool Queued;

            public Layer(string name, string line, string texture, string uv)
            {
                Name = name;
                Line = line;
                TextureId = Shader.PropertyToID(texture);
                UVId = Shader.PropertyToID(uv);
                Data = new NativeArray<byte>(Res * Res * 4, Allocator.Persistent);
                Columns = new NativeReference<int>(Allocator.Persistent);
            }

            public float Span => Res * Window.TexelM;
            public long Bytes => Data.Length + (Texture != null ? UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(Texture) : 0);

            public void Queue(ContactWindow w, Vector2 at)
            {
                Next = w;
                Center = at;
                Queued = true;
            }

            public double Upload()
            {
                var sw = Stopwatch.StartNew();
                if (Texture == null)
                {
                    Texture = new Texture2D(Res, Res, TextureFormat.RGBA32, false, true) { name = Name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                    Shader.SetGlobalTexture(TextureId, Texture);
                }
                Texture.LoadRawTextureData(Data);
                Texture.Apply(false, false);
                Shader.SetGlobalVector(UVId, new Vector4(1f / Span, -Window.X0 / Span, -Window.Z0 / Span, 1));
                Queued = false;
                Builds++;
                return sw.Elapsed.TotalMilliseconds;
            }

            public void Dispose()
            {
                Data.Dispose();
                Columns.Dispose();
                Shader.SetGlobalVector(UVId, Vector4.zero);
                if (Texture != null) UnityEngine.Object.Destroy(Texture);
            }
        }

        NativeHashMap<int, ContactChunk> chunks;
        NativeHashSet<ulong> gone;
        Layer coarse, fine;
        Task<List<(int chunk, ContactChunk table)>> converting;
        JobSlot splat;
        readonly List<int> missing = new List<int>(), evict = new List<int>();
        readonly Stopwatch clock = new Stopwatch();
        float radius;
        int removedSeen, across;
        long convertMs;
        readonly List<long> chunkMs = new List<long>();
        string firstLine;

        public bool Built => coarse.Builds > 0 && fine.Builds > 0 && !splat.Busy && converting == null;
        public ContactWindow Window => coarse.Window;
        public NativeArray<byte> Data => coarse.Data;
        public int Columns => coarse.Columns.Value;
        public ContactWindow FineWindow => fine.Window;
        public NativeArray<byte> FineData => fine.Data;
        public int FineColumns => fine.Columns.Value;
        public long Bytes => coarse.Bytes + fine.Bytes;
        public int Tables => chunks.IsCreated ? chunks.Count : 0;

        protected override void OnCreate()
        {
            chunks = new NativeHashMap<int, ContactChunk>(64, Allocator.Persistent);
            gone = new NativeHashSet<ulong>(64, Allocator.Persistent);
            coarse = new Layer("Contact", "ground contact", "_StabbyContact", "_StabbyContactUV");
            fine = new Layer("ContactFine", "fine contact", "_StabbyContactFine", "_StabbyContactFineUV");
        }

        protected override void OnDestroy()
        {
            splat.Finish();
            Owned.Release(converting, made => { foreach (var (_, t) in made) t.Dispose(); });
            foreach (var kv in chunks) kv.Value.Dispose();
            chunks.Dispose();
            gone.Dispose();
            coarse.Dispose();
            fine.Dispose();
        }

        protected override void OnUpdate()
        {
            if (splat.Busy)
            {
                if (!splat.Done) return;
                splat.Finish();
                Upload();
                return;
            }
            var columns = World.GetExistingSystemManaged<ObjectColumnsSystem>();
            var field = columns?.Field;
            if (converting != null)
            {
                if (!converting.IsCompleted) return;
                if (converting.IsFaulted) { GameStatus.Failure = converting.Exception.ToString(); converting = null; Enabled = false; return; }
                foreach (var (c, t) in converting.Result) chunks[c] = t;
                converting = null;
                convertMs = clock.ElapsedMilliseconds;
                Schedule();
                return;
            }
            var cam = Camera.main;
            if (field == null || cam == null) return;
            var view = DetailView.Refresh(cam);
            columns.Library.Terrain.ContactWindow(view.PixelsPerMetre, view.Quality, Res, out float r, out float texel);
            var tables = World.GetExistingSystemManaged<ClientObjectDeltaSystem>()?.Tables;
            int removedNow = tables?.RemovedOrder.Length ?? 0;
            var p = cam.transform.position;
            var at = new Vector2(p.x, p.z);
            float move = RebuildShare * radius;
            bool moved = (at - coarse.Center).sqrMagnitude >= move * move, rescaled = Mathf.Abs(r - radius) > RebuildShare * radius;
            if (!moved && !rescaled && removedNow == removedSeen)
            {
                float step = RebuildShare * 0.5f * fine.Span;
                if (fine.Builds == 0 || (at - fine.Center).sqrMagnitude < step * step) return;
                fine.Queue(ContactWindow.Around(field, Res, at.x, at.y, fine.Window.TexelM), at);
                clock.Restart();
                convertMs = 0;
                Schedule();
                return;
            }
            radius = r;
            for (int k = removedSeen; k < removedNow; k++) gone.Add(tables.RemovedOrder[k]);
            removedSeen = removedNow;
            across = field.ChunksAcross;
            var next = ContactWindow.Around(field, Res, at.x, at.y, texel);
            coarse.Queue(next, at);
            fine.Queue(ContactWindow.Around(field, Res, at.x, at.y, TerrainViewDef.ContactFineTexel(texel)), at);
            evict.Clear();
            foreach (var kv in chunks)
                if (!next.Holds(kv.Key, across)) evict.Add(kv.Key);
            foreach (int c in evict)
            {
                chunks[c].Dispose();
                chunks.Remove(c);
            }
            missing.Clear();
            for (int kz = next.Az; kz <= next.Bz; kz++)
                for (int kx = next.Ax; kx <= next.Bx; kx++)
                    if (!chunks.ContainsKey(kz * across + kx)) missing.Add(kz * across + kx);
            clock.Restart();
            if (missing.Count == 0)
            {
                convertMs = 0;
                Schedule();
                return;
            }
            converting = StartConvert(field, missing.ToArray(), across, chunkMs);
        }

        static async Task<List<(int chunk, ContactChunk table)>> StartConvert(ObjectField field, int[] list, int n, List<long> times)
        {
            var ms = new long[list.Length];
            var work = new Task<ContactChunk>[list.Length];
            for (int k = 0; k < list.Length; k++)
            {
                int i = k, c = list[k];
                work[k] = Task.Run(() =>
                {
                    var sw = Stopwatch.StartNew();
                    var t = ObjectChunks.Contacts(field, c % n, c / n);
                    ms[i] = sw.ElapsedMilliseconds;
                    return t;
                });
            }
            var tables = await Task.WhenAll(work).ConfigureAwait(false);
            var made = new List<(int chunk, ContactChunk table)>(list.Length);
            for (int k = 0; k < list.Length; k++) made.Add((list[k], tables[k]));
            times.Clear();
            times.AddRange(ms);
            return made;
        }

        public ContactSplatJob Job(ContactWindow w, NativeArray<byte> data, NativeReference<int> count) =>
            new ContactSplatJob { Chunks = chunks, Gone = gone, Data = data, Columns = count, Window = w, Across = across, Res = Res };

        JobHandle Stamp(Layer layer)
        {
            if (!layer.Queued) return default;
            layer.Window = layer.Next;
            return Job(layer.Window, layer.Data, layer.Columns).Schedule();
        }

        void Schedule() => splat.Start(JobHandle.CombineDependencies(Stamp(coarse), Stamp(fine)));

        void Upload()
        {
            long ms = clock.ElapsedMilliseconds;
            if (coarse.Builds == 0) firstLine = $"{World.Name}: first contact build at {UnityEngine.Time.realtimeSinceStartup:F1} s: {ms} ms, {convertMs} ms converting, per chunk {string.Join("/", chunkMs)} ms";
            GameStatus.Lines[World.Name + "~contact0"] = firstLine;
            Report(coarse, "~contact", ms);
            Report(fine, "~contactfine", ms);
        }

        void Report(Layer layer, string key, long ms)
        {
            if (!layer.Queued) return;
            double upload = layer.Upload();
            float span = layer.Span;
            var w = layer.Window;
            GameStatus.Lines[World.Name + key] = $"{World.Name}: {layer.Line} build {layer.Builds}: {layer.Columns.Value} columns, {span:F0} m window at {w.TexelM:F2} m texels around {w.X0 + 0.5f * span:F0},{w.Z0 + 0.5f * span:F0} in {ms} ms ({chunks.Count} chunk tables, {convertMs} ms converting), upload {upload:F1} ms, {layer.Bytes / 1048576.0:F1} MB";
        }
    }
}
