using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.NetCode;
using Stabby.World;

namespace Stabby.Game
{
    public struct GoInGameRpc : IRpcCommand { }

    public struct WorldInfoRpc : IRpcCommand
    {
        public ulong Seed;
        public int Version, Size, Chunks;
    }

    public struct ChunkSumRpc : IRpcCommand
    {
        public int Index;
        public ulong Sum;
    }

    public struct ChunkRequestRpc : IRpcCommand
    {
        public int Index;
    }

    public struct ChunkPieceRpc : IRpcCommand
    {
        public int Index, Piece, Pieces;
        [GhostFixedListCapacity(Capacity = 1024)] public FixedList4096Bytes<byte> Bytes;
    }

    public struct PlayerInput : IInputComponentData
    {
        public float2 Dir;
        public bool Sprint;
        public InputEvent Jump;
    }

    public struct PlayerMotion : IComponentData
    {
        [GhostField(Quantization = 1000)] public float VelY;
        [GhostField] public bool Airborne;
    }

    public struct Player : IComponentData { }

    public struct GroundData
    {
        public int N, EditAcross;
        public uint Seed, GullySeed, RockSeed, CragSeed, RiverSeed, PartingSeed;
        public float JointAx, JointAz, JointBx, JointBz;
        public float CellMeters, Top;
        public BlobArray<float> Height, Amp, Offset, Layer;
        public BlobArray<byte> Hard, Bare;
        public BlobArray<int> PieceSlot, PieceBase, PieceEnd, PieceItems;
        public BlobArray<ulong> PieceBits;
        public BlobArray<RiverPiece> Pieces;
        public BlobArray<ushort> Dune;
        public BlobArray<DuneSpec> DuneSpecs;
        public BlobArray<uint> Relief;
        public BlobArray<int> LakeSlot, LakeBase;
        public BlobArray<ulong> LakeBits;
        public BlobArray<float> LakeLevel;
        public BlobArray<FeatureEdit> Edits;
        public BlobArray<int> EditStart, EditItems;
        public BlobArray<float2> CaveLight;
        public BlobArray<RoadSegment> Roads;
        public BlobArray<ushort> RockBody;
        public BlobArray<byte> RockFormation;
        public BlobArray<float> RockFractures;
        public ReliefWorld Rock;
        public bool Walls;
    }

    public struct Ground : IComponentData, IGroundHeight, IEditCells<GroundEdits>
    {
        public BlobAssetReference<GroundData> Blob;

        public float Top => Blob.Value.Top;

        public float WalkStep => Features.LatticeStepM;

        public GroundEdits Edits => new GroundEdits { Blob = Blob };

        public GroundEdits EditsNear(float x, float z, float reach)
        {
            ref var g = ref Blob.Value;
            if (reach > EditGrid.PadM) return Edits;
            int c = EditGrid.CellOf(z, g.EditAcross) * g.EditAcross + EditGrid.CellOf(x, g.EditAcross);
            return new GroundEdits { Blob = Blob, Cell = true, Start = g.EditStart[c], N = g.EditStart[c + 1] - g.EditStart[c] };
        }

        public GroundEdits Cell(float x, float z) => EditsNear(x, z, 0);

        public NearCells Cells => new NearCells { Blob = Blob };

        public float HeightAt(float x, float z) => math.max(0, NearField.Sample(Cells, x, z));

        public float Surface(float x, float z) => NearField.Sample(Cells, x, z);

        public bool Relief(float x, float z, ref ReliefTile tile) => Blob.Value.Walls && Cells.Wall(x, z, ref tile);

        public bool Rock(float x, float z, ref ReliefTile tile) => Blob.Value.Walls && Cells.Rock(x, z, ref tile);

        public void Range(float x0, float z0, float x1, float z1, out float lo, out float hi) => NearField.Range(Cells, x0, z0, x1, z1, out lo, out hi);

        public struct NearCells : ICountedCells
        {
            public BlobAssetReference<GroundData> Blob;
            public int N => Blob.Value.N;
            public float CellMeters => Blob.Value.CellMeters;
            public uint Seed => Blob.Value.Seed;
            public uint GullySeed => Blob.Value.GullySeed;
            public uint RockSeed => Blob.Value.RockSeed;
            public uint CragSeed => Blob.Value.CragSeed;
            public uint RiverSeed => Blob.Value.RiverSeed;
            public uint PartingSeed => Blob.Value.PartingSeed;
            public float Layering(float z) { ref var l = ref Blob.Value.Layer; return l[math.clamp((int)(z / NearArrays.LayerStepM), 0, l.Length - 1)]; }
            public float JointAx => Blob.Value.JointAx;
            public float JointAz => Blob.Value.JointAz;
            public float JointBx => Blob.Value.JointBx;
            public float JointBz => Blob.Value.JointBz;
            public float Height(int i) => Blob.Value.Height[i];
            public float Amp(int i) => Blob.Value.Amp[i];
            public float Offset(int i) => Blob.Value.Offset[i];
            public float Hard(int i) => Blob.Value.Hard.Length == 0 ? NearField.NoHard : Blob.Value.Hard[i] * (1f / 255f);
            public float Bare(int i) => Blob.Value.Bare.Length == 0 ? 0 : Blob.Value.Bare[i] * (1f / 255f);
            public int PieceSlot(int bin) => Blob.Value.PieceSlot[bin];
            public ulong PieceBits(int word) => Blob.Value.PieceBits[word];
            public int PieceBase(int word) => Blob.Value.PieceBase[word];
            public int PieceEnd(int k) => Blob.Value.PieceEnd[k];
            public int PieceAt(int k) => Blob.Value.PieceItems[k];
            public RiverPiece Piece(int p) => Blob.Value.Pieces[p];
            public int Dune(int i) => Blob.Value.Dune.Length == 0 ? 0 : Blob.Value.Dune[i];
            public DuneSpec DuneRegion(int r) => Blob.Value.DuneSpecs[r];
            public uint Relief(int i) => Blob.Value.Relief.Length == 0 ? 0u : Blob.Value.Relief[i];
            public int LakeBins => Blob.Value.LakeSlot.Length;
            public int LakeSlot(int bin) => Blob.Value.LakeSlot[bin];
            public ulong LakeBits(int word) => Blob.Value.LakeBits[word];
            public int LakeBase(int word) => Blob.Value.LakeBase[word];
            public float LakeValue(int k) => Blob.Value.LakeLevel[k];
            public int PieceCount => Blob.Value.Pieces.Length;
            public int DuneCount => Blob.Value.Dune.Length;

            public unsafe bool Wall(float x, float z, ref ReliefTile tile)
            {
                ref var g = ref Blob.Value;
                return g.RockBody.Length > 0 && RockRelief.Under(new NearColumns<NearCells> { Cells = this, StepM = NearField.NodeStep(0) }, NearField.NodeStep(0), x, z, g.Rock,
                    new ReadOnlySpan<ushort>(g.RockBody.GetUnsafePtr(), g.RockBody.Length), new ReadOnlySpan<byte>(g.RockFormation.GetUnsafePtr(), g.RockFormation.Length),
                    new ReadOnlySpan<float>(g.Offset.GetUnsafePtr(), g.Offset.Length), new ReadOnlySpan<float>(g.RockFractures.GetUnsafePtr(), g.RockFractures.Length), ref tile);
            }

            public unsafe bool Rock(float x, float z, ref ReliefTile tile)
            {
                ref var g = ref Blob.Value;
                return g.RockBody.Length > 0 && RockRelief.Read(new NearColumns<NearCells> { Cells = this, StepM = NearField.NodeStep(0) }, NearField.NodeStep(0), x, z, g.Rock,
                    new ReadOnlySpan<ushort>(g.RockBody.GetUnsafePtr(), g.RockBody.Length), new ReadOnlySpan<byte>(g.RockFormation.GetUnsafePtr(), g.RockFormation.Length),
                    new ReadOnlySpan<float>(g.Offset.GetUnsafePtr(), g.Offset.Length), new ReadOnlySpan<float>(g.RockFractures.GetUnsafePtr(), g.RockFractures.Length), ref tile);
            }
        }

        public static GroundParts Fill(GeneratedWorld w)
        {
            var g = w.Bake?.Ground;
            TerrainDetail detail;
            ObjectField live = null;
            bool rebuilt = !(g != null && g.Key == Stabby.Viewer.ContentFiles.BakeKey());
            if (!rebuilt) detail = new TerrainDetail(w, g.Detail);
            else
            {
                if (g != null) UnityEngine.Debug.LogWarning($"ground bake rejected: map key {g.Key:x16}, game key {Stabby.Viewer.ContentFiles.BakeKey():x16}; rebuilding the ground at load");
                g = GroundBake.Run(w, 0, false, out detail, out live);
            }
            var edits = g.Edits;
            var roads = g.Roads;
            var c = detail.Cells;
            int n = c.N, nn = n * n;
            var b = new BlobBuilder(Allocator.Persistent);
            ref var root = ref b.ConstructRoot<GroundData>();
            root.N = n;
            root.Seed = c.Seed;
            root.GullySeed = c.GullySeed;
            root.RockSeed = c.RockSeed;
            root.CragSeed = c.CragSeed;
            root.RiverSeed = c.RiverSeed;
            root.PartingSeed = c.PartingSeed;
            root.JointAx = c.JointAx;
            root.JointAz = c.JointAz;
            root.JointBx = c.JointBx;
            root.JointBz = c.JointBz;
            root.CellMeters = c.CellMeters;
            root.Top = (n - 1) * c.CellMeters;
            var h = b.Allocate(ref root.Height, nn);
            var a = b.Allocate(ref root.Amp, nn);
            var o = b.Allocate(ref root.Offset, nn);
            for (int i = 0; i < nn; i++) { h[i] = c.Height(i); a[i] = c.Amp(i); o[i] = c.Offset(i); }
            var layer = b.Allocate(ref root.Layer, c.LayerCount);
            for (int k = 0; k < c.LayerCount; k++) layer[k] = c.LayerAt(k);
            var hard = b.Allocate(ref root.Hard, c.HardCount);
            for (int i = 0; i < c.HardCount; i++) hard[i] = c.HardByte(i);
            var bare = b.Allocate(ref root.Bare, c.BareCount);
            for (int i = 0; i < c.BareCount; i++) bare[i] = c.BareByte(i);
            var pieceSlot = b.Allocate(ref root.PieceSlot, c.PieceBins);
            for (int i = 0; i < c.PieceBins; i++) pieceSlot[i] = c.PieceSlot(i);
            var pieceBits = b.Allocate(ref root.PieceBits, c.PieceWords);
            var pieceBase = b.Allocate(ref root.PieceBase, c.PieceWords);
            for (int k = 0; k < c.PieceWords; k++) { pieceBits[k] = c.PieceBits(k); pieceBase[k] = c.PieceBase(k); }
            var pieceEnd = b.Allocate(ref root.PieceEnd, c.PieceCells);
            for (int k = 0; k < c.PieceCells; k++) pieceEnd[k] = c.PieceEnd(k);
            var items = b.Allocate(ref root.PieceItems, c.IndexLength);
            for (int k = 0; k < c.IndexLength; k++) items[k] = c.PieceAt(k);
            var pieces = b.Allocate(ref root.Pieces, c.PieceCount);
            for (int p = 0; p < c.PieceCount; p++) pieces[p] = c.Piece(p);
            var dune = b.Allocate(ref root.Dune, c.DuneCount);
            for (int i = 0; i < c.DuneCount; i++) dune[i] = (ushort)c.Dune(i);
            var specs = b.Allocate(ref root.DuneSpecs, c.SpecCount);
            for (int r = 0; r < c.SpecCount; r++) specs[r] = c.DuneRegion(r);
            var relief = b.Allocate(ref root.Relief, c.ReliefCount);
            for (int i = 0; i < c.ReliefCount; i++) relief[i] = c.Relief(i);
            var lakeSlot = b.Allocate(ref root.LakeSlot, c.LakeBins);
            for (int i = 0; i < c.LakeBins; i++) lakeSlot[i] = c.LakeSlot(i);
            var lakeBits = b.Allocate(ref root.LakeBits, c.LakeWords);
            var lakeBase = b.Allocate(ref root.LakeBase, c.LakeWords);
            for (int k = 0; k < c.LakeWords; k++) { lakeBits[k] = c.LakeBits(k); lakeBase[k] = c.LakeBase(k); }
            var lake = b.Allocate(ref root.LakeLevel, c.LakeCount);
            for (int k = 0; k < c.LakeCount; k++) lake[k] = c.LakeValue(k);
            var e = b.Allocate(ref root.Edits, edits.Length);
            for (int i = 0; i < edits.Length; i++) e[i] = edits[i];
            EditGrid.Build(edits, n * c.CellMeters, out root.EditAcross, out var cellStart, out var cellItems);
            var es = b.Allocate(ref root.EditStart, cellStart.Length);
            for (int i = 0; i < cellStart.Length; i++) es[i] = cellStart[i];
            var ei = b.Allocate(ref root.EditItems, cellItems.Length);
            for (int i = 0; i < cellItems.Length; i++) ei[i] = cellItems[i];
            var dark = CaveLight.Distances(edits, g.Caves);
            var cl = b.Allocate(ref root.CaveLight, edits.Length);
            for (int i = 0; i < edits.Length; i++) cl[i] = new float2(dark[2 * i], dark[2 * i + 1]);
            var rs = b.Allocate(ref root.Roads, roads.Length);
            for (int i = 0; i < roads.Length; i++) rs[i] = roads[i];
            var rd = g.Detail;
            int side = rd.RockBody == null ? 0 : (int)math.round(math.sqrt(rd.RockBody.Length));
            var rb = b.Allocate(ref root.RockBody, side * side);
            var rf = b.Allocate(ref root.RockFormation, side * side);
            for (int i = 0; i < side * side; i++) { rb[i] = rd.RockBody[i]; rf[i] = rd.RockFormation[i]; }
            var fractures = RockDescriptor.Fractures(w.Materials?.Geology);
            var rt = b.Allocate(ref root.RockFractures, fractures.Length);
            for (int i = 0; i < fractures.Length; i++) rt[i] = fractures[i];
            root.Rock = ReliefWorld.Of(w.Config, w.Materials?.Geology, side);
            root.Walls = ReliefSwitch.StepM > 0f;
            return new GroundParts { Detail = detail, Edits = edits, Discoveries = g.Discoveries, Roads = roads, Brooks = g.Brooks, Caves = g.Caves, Field = g.Field, Live = live, Blob = b, Rebuilt = rebuilt };
        }

        public static BlobAssetReference<GroundData> Create(EntityManager em, BlobAssetReference<GroundData> blob)
        {
            em.CreateSingleton(new Ground { Blob = blob });
            return blob;
        }
    }

    public struct BlobBake<T> where T : unmanaged
    {
        struct Job : IJob
        {
            public BlobBuilder Builder;
            public NativeReference<BlobAssetReference<T>> Out;

            public void Execute()
            {
                Out.Value = Builder.CreateBlobAssetReference<T>(Allocator.Persistent);
            }
        }

        NativeReference<BlobAssetReference<T>> result;
        BlobBuilder builder;
        JobHandle handle;

        public bool Started => result.IsCreated;
        public bool IsCompleted => handle.IsCompleted;

        public static BlobBake<T> Start(BlobBuilder builder)
        {
            var r = new NativeReference<BlobAssetReference<T>>(Allocator.Persistent);
            return new BlobBake<T> { result = r, builder = builder, handle = new Job { Builder = builder, Out = r }.Schedule() };
        }

        public BlobAssetReference<T> Take() => JobPoll.Done(handle) ? Collect() : default;

        BlobAssetReference<T> Collect()
        {
            var blob = result.Value;
            result.Dispose();
            var b = builder;
            Task.Run(() => b.Dispose());
            return blob;
        }

        public void Release()
        {
            if (!result.IsCreated) return;
            JobPoll.Teardown(handle);
            var blob = Collect();
            if (blob.IsCreated) blob.Dispose();
        }
    }

    public sealed class GroundParts
    {
        public TerrainDetail Detail;
        public FeatureEdit[] Edits;
        public ObjectInstance[] Discoveries;
        public RoadSegment[] Roads;
        public CaveBrook[] Brooks;
        public CaveGraph[] Caves;
        public FieldCaches Field;
        public ObjectField Live;
        public bool Rebuilt;

        public ObjectField Objects(GeneratedWorld w, ObjectLibrary lib) => Live != null ? Live.Fresh(Edits, Discoveries) : new ObjectField(w, Detail, Edits, lib, Discoveries).Adopt(Field);
        public BlobBuilder Blob;

        public void Release(GeneratedWorld w, BlobAssetReference<GroundData> ground)
        {
            if (Detail.Released || !ground.IsCreated) return;
            Detail.Release(w, new Ground.NearCells { Blob = ground });
        }

        public static void Dispose(GroundParts parts, BlobAssetReference<GroundData> ground)
        {
            if (!ground.IsCreated) return;
            if (parts != null && parts.Detail.Released) GroundTasks.Retire(ground);
            else ground.Dispose();
        }
    }

    public static class GroundTasks
    {
        static int busy;
        static readonly ConcurrentQueue<BlobAssetReference<GroundData>> retired = new ConcurrentQueue<BlobAssetReference<GroundData>>();

        public static Task Start(Action f) { Interlocked.Increment(ref busy); return Task.Run(() => { try { f(); } finally { Interlocked.Decrement(ref busy); } }); }

        public static Task<T> Start<T>(Func<T> f) { Interlocked.Increment(ref busy); return Task.Run(() => { try { return f(); } finally { Interlocked.Decrement(ref busy); } }); }

        public static Task<T> Start<T>(Func<Task<T>> f) { Interlocked.Increment(ref busy); return Task.Run(async () => { try { return await f(); } finally { Interlocked.Decrement(ref busy); } }); }

        public static void Retire(BlobAssetReference<GroundData> blob)
        {
            retired.Enqueue(blob);
            Flush();
        }

        public static void Flush()
        {
            if (Volatile.Read(ref busy) > 0) return;
            while (retired.TryDequeue(out var b)) if (b.IsCreated) b.Dispose();
        }
    }

    public static class Owned
    {
        public static void Release<T>(Task<T> task, Action<T> dispose)
        {
            if (task == null) return;
            task.ContinueWith(t => { if (t.IsCompletedSuccessfully) dispose(t.Result); }, TaskContinuationOptions.ExecuteSynchronously);
        }
    }

    public struct GroundEdits : IEditList
    {
        public BlobAssetReference<GroundData> Blob;
        public bool Cell;
        public int Start, N;
        public int Count => Cell ? N : Blob.Value.Edits.Length;
        public FeatureEdit At(int k) => Cell ? Blob.Value.Edits[Blob.Value.EditItems[Start + k]] : Blob.Value.Edits[k];
    }

    public struct SpawnPoint : IComponentData
    {
        public float2 XZ;
    }

    public struct PlayerSpawned : IComponentData { }

    public struct PlayerPrefab : IComponentData
    {
        public Entity Value;
    }
}
