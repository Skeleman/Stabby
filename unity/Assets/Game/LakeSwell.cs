using System.Collections.Generic;
using System.Threading.Tasks;
using Stabby.Viewer;
using Stabby.World;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stabby.Game
{
    struct LakeBlock
    {
        public float3 Lo, Hi;
        public bool Fine;
    }

    [BurstCompile]
    struct LakeSwellJob : IJob
    {
        public NativeList<LakeBlock> Blocks;
        public NativeList<int> Flips;
        public float3 Eye;
        public float Ppm, Amp, FinePixels;
        public int Most;

        public void Execute()
        {
            Flips.Clear();
            for (int pass = 0; pass < 2; pass++)
                for (int b = 0; b < Blocks.Length && Flips.Length < Most; b++)
                {
                    var k = Blocks[b];
                    if (k.Fine != (pass == 1)) continue;
                    float d = math.distance(Eye, math.clamp(Eye, k.Lo, k.Hi));
                    bool f = Detail.Holds(Detail.ScreenSize(Amp, d, Ppm), FinePixels, k.Fine);
                    if (f == k.Fine) continue;
                    k.Fine = f;
                    Blocks[b] = k;
                    Flips.Add(b);
                }
        }
    }

    public partial class TerrainViewSystem
    {
        const int SwellFlipsPerRound = 8;

        static MeshParts LakeBlockPart(GeneratedWorld world, int2 cell, float3 eye, float ppm, float amp, float finePx, out bool swelling, out bool fine, out float3 lo, out float3 hi)
        {
            var part = WaterGeometry.Lakes(world, cell.x, cell.y, LakeCells, true, 1);
            swelling = fine = false;
            lo = hi = 0;
            if (part == null) return null;
            lo = new float3(float.MaxValue);
            hi = new float3(float.MinValue);
            for (int i = 0; i < part.Verts.Length; i++)
            {
                lo = math.min(lo, part.Verts[i]);
                hi = math.max(hi, part.Verts[i]);
                swelling |= part.Uv2[i].z > 0;
            }
            if (!swelling) return part;
            fine = Detail.ScreenSize(amp, math.distance(eye, math.clamp(eye, lo, hi)), ppm) > finePx;
            return fine ? WaterGeometry.Lakes(world, cell.x, cell.y, LakeCells, true, WaterQuery.LakeSwellSplit) : part;
        }

        void SwellSetup(StaticPack sp)
        {
            int n = sp.SwellBlocks.Count;
            swellCell = new int2[n];
            swellEntity = new Entity[n];
            swellMesh = new Mesh[n];
            swellId = new BatchMeshID[n];
            lakeBlocks = new NativeList<LakeBlock>(n, Allocator.Persistent);
            swellFlips = new NativeList<int>(SwellFlipsPerRound, Allocator.Persistent);
            for (int b = 0; b < n; b++)
            {
                var s = sp.SwellBlocks[b];
                swellCell[b] = s.Cell;
                lakeBlocks.Add(new LakeBlock { Lo = s.Lo, Hi = s.Hi, Fine = s.Fine });
            }
        }

        void Swells()
        {
            swellBehind = 0;
            if (!ready || swellEntity == null || swellEntity.Length == 0) return;
            foreach (var r in swellRetire)
            {
                graphics.UnregisterMesh(r.Id);
                if (!swellPool.Return(r.Mesh)) UnityEngine.Object.Destroy(r.Mesh);
                MeshesDestroyed++;
            }
            swellRetire.Clear();
            if (swellPack == null && swelling != null)
            {
                swellBehind = 1;
                if (!swelling.IsCompleted) return;
                if (swelling.IsFaulted) { GameStatus.Failure = swelling.Exception.ToString(); swelling = null; return; }
                swellPack = swelling.Result;
                swelling = null;
            }
            if (swellPack != null)
            {
                swellBehind = 1;
                PumpSwells();
                return;
            }
            var cam = Camera.main;
            if (cam == null) return;
            if (swellScheduled)
            {
                swellBehind = 1;
                if (!JobPoll.Done(swellHandle)) return;
                swellScheduled = false;
                if (swellFlips.Length > 0) { Rebuild(); return; }
                swellBehind = 0;
            }
            swellHandle = new LakeSwellJob
            {
                Blocks = lakeBlocks, Flips = swellFlips, Eye = cam.transform.position, Ppm = viewPpm, Amp = swellAmp, FinePixels = swellFinePx, Most = SwellFlipsPerRound,
            }.Schedule();
            swellScheduled = true;
        }

        void Rebuild()
        {
            int n = swellFlips.Length;
            var blocks = new int[n];
            var cells = new int2[n];
            var fines = new bool[n];
            for (int k = 0; k < n; k++)
            {
                int b = swellFlips[k];
                blocks[k] = b;
                cells[k] = swellCell[b];
                fines[k] = lakeBlocks[b].Fine;
            }
            var world = lakeWorld;
            BatchMaterialID wm = waterMaterial;
            var pool = swellPool;
            bool lean = wm != material;
            swellBehind = 1;
            swelling = GroundTasks.Start(() => Pack(sp =>
            {
                var parts = new MeshParts[n];
                for (int k = 0; k < n; k++) parts[k] = WaterGeometry.Lakes(world, cells[k].x, cells[k].y, LakeCells, true, fines[k] ? WaterQuery.LakeSwellSplit : 1);
                WaterGeometry.ShareLakeConstants(parts);
                for (int k = 0; k < n; k++)
                {
                    if (parts[k] == null) continue;
                    sp.Swells[sp.Kinds.Count] = blocks[k];
                    sp.Add(parts[k], wm, 0, Casts(parts[k]), lean);
                }
            }, pool));
        }

        void PumpSwells()
        {
            var sp = swellPack;
            if (sp.Batch.Pump(pumped, pumpedIds))
                for (int i = 0; i < pumped.Count; i++)
                {
                    var mesh = pumped[i];
                    int b = sp.Swells[pumpedIds[i]];
                    var kind = sp.Kinds[pumpedIds[i]];
                    var id = graphics.RegisterMesh(mesh);
                    MeshesMade++;
                    frameVertices += mesh.vertexCount;
                    if (swellMesh[b] != null) swellRetire.Add((swellMesh[b], swellId[b]));
                    swellMesh[b] = mesh;
                    swellId[b] = id;
                    var box = mesh.bounds;
                    Queue(new TerrainWrite { Entity = swellEntity[b], Kind = 2, Mesh = new MaterialMeshInfo(kind.Mat, id), Box = new AABB { Center = box.center, Extents = (float3)box.extents + kind.Pad } });
                }
            if (!sp.Batch.Done) return;
            sp.Dispose();
            swellPack = null;
            swellRebuilds++;
            int fine = 0;
            for (int b = 0; b < lakeBlocks.Length; b++) if (lakeBlocks[b].Fine) fine++;
            GameStatus.Lines["terrain~swell"] = $"lake swell blocks {fine} fine, {lakeBlocks.Length - fine} coarse, {swellRebuilds} rebuilds, pooled meshes {swellPool.Made} made {swellPool.Reused} reused";
        }

        void SwellTeardown()
        {
            if (lakeBlocks.IsCreated) lakeBlocks.Dispose();
            if (swellFlips.IsCreated) swellFlips.Dispose();
            if (swellMesh != null)
                foreach (var mesh in swellMesh)
                    if (mesh != null && !swellPool.Owns(mesh)) UnityEngine.Object.Destroy(mesh);
            foreach (var r in swellRetire)
                if (!swellPool.Owns(r.Mesh)) UnityEngine.Object.Destroy(r.Mesh);
            swellRetire.Clear();
            swellPool.Dispose();
        }
    }
}
