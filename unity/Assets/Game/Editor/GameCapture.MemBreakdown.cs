using System.Collections.Generic;
using System.Linq;
using Stabby.World;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Profiling;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const double MemMb = 1024.0 * 1024.0;
        static bool MemBreakdownOn => System.Environment.GetEnvironmentVariable("STABBY_MEM_BREAKDOWN") == "1";

        static string MemCounters()
        {
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            var parts = new List<string>();
            foreach (var h in handles)
            {
                var d = ProfilerRecorderHandle.GetDescription(h);
                if (d.Category != ProfilerCategory.Memory || d.UnitType != ProfilerMarkerDataUnit.Bytes) continue;
                using var r = ProfilerRecorder.StartNew(d.Category, d.Name);
                if (r.CurrentValue > 0) parts.Add($"{d.Name}={r.CurrentValue / MemMb:F0}");
            }
            return string.Join(", ", parts.OrderBy(p => p));
        }

        static void MemBaseline() => Debug.Log($"[mem] baseline: managed {Profiler.GetMonoUsedSizeLong() / MemMb:F0} MB; counters MB: {MemCounters()}");

        static long GroundBlobBytes(BlobAssetReference<GroundData> b)
        {
            if (!b.IsCreated) return 0;
            ref var g = ref b.Value;
            return 4L * (g.Height.Length + g.Amp.Length + g.Offset.Length + g.Band.Length + g.PieceStart.Length + g.PieceItems.Length + g.Relief.Length + g.LakeLevel.Length + g.EditStart.Length + g.EditItems.Length)
                + 2L * g.Dune.Length + 8L * g.CaveLight.Length + (long)g.Pieces.Length * UnsafeUtility.SizeOf<RiverPiece>()
                + (long)g.DuneSpecs.Length * UnsafeUtility.SizeOf<DuneSpec>() + (long)g.Edits.Length * UnsafeUtility.SizeOf<FeatureEdit>()
                + (long)g.Roads.Length * UnsafeUtility.SizeOf<RoadSegment>();
        }

        static string MemBreakdown(string at)
        {
            double total = RecorderMb("Total Used Memory"), gcUsed = RecorderMb("GC Used Memory"), gfx = RecorderMb("Gfx Used Memory");
            double managed = Profiler.GetMonoUsedSizeLong() / MemMb;
            long tGpu = 0, tPool = 0, tCpu = 0, tPending = 0, tPack = 0, oGpu = 0, oCpu = 0, chunks = 0, egGpu = 0, ground = 0;
            int built = 0, pooled = 0, worlds = 0;
            var blobs = new List<BlobAssetReference<GroundData>>();
            var perWorld = new List<string>();
            foreach (var w in Unity.Entities.World.All)
            {
                if (!w.IsCreated) continue;
                worlds++;
                var tv = w.GetExistingSystemManaged<TerrainViewSystem>();
                if (tv != null)
                {
                    tGpu += tv.GpuBytes(out long pb, out int bm, out int pm);
                    tPool += pb; built += bm; pooled += pm;
                    tCpu += tv.CpuBytes(out long pend, out long pack);
                    tPending += pend; tPack += pack;
                }
                var ov = w.GetExistingSystemManaged<ObjectViewSystem>();
                if (ov?.Instances != null) { oGpu += ov.Instances.GpuBytes; oCpu += ov.Instances.CpuBytes; }
                var eg = w.GetExistingSystemManaged<Unity.Rendering.EntitiesGraphicsSystem>();
                if (eg != null) egGpu += eg.Stats.BytesGPUMemoryUsed;
                var em = w.EntityManager;
                using (var all = em.GetAllChunks(Allocator.Temp))
                {
                    chunks += all.Length;
                    if (all.Length > 0) perWorld.Add($"{w.Name} {all.Length}");
                }
                using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Ground>());
                if (q.CalculateEntityCount() == 1)
                {
                    var b = q.GetSingleton<Ground>().Blob;
                    if (b.IsCreated && !blobs.Contains(b)) { blobs.Add(b); ground += GroundBlobBytes(b); }
                }
            }
            double ecs = chunks * 16384.0 / MemMb;
            double caches = ResidentCacheMb(out string cacheDetail);
            double parts = ObjectViewSystem.PartBytes / MemMb;
            var tex = Resources.FindObjectsOfTypeAll<Texture>();
            var texByType = tex.GroupBy(t => t.GetType().Name).Select(g => (g.Key, n: g.Count(), mb: g.Sum(t => Profiler.GetRuntimeMemorySizeLong(t)) / MemMb)).OrderByDescending(g => g.mb).ToList();
            var texTop = tex.Select(t => (t, mb: Profiler.GetRuntimeMemorySizeLong(t) / MemMb)).OrderByDescending(x => x.mb).Take(14)
                .Select(x => $"{x.t.GetType().Name}:{(string.IsNullOrEmpty(x.t.name) ? "?" : x.t.name)} {x.t.width}x{x.t.height} {x.mb:F1}");
            var meshesAll = Resources.FindObjectsOfTypeAll<Mesh>();
            var meshByName = meshesAll.GroupBy(m => m.name == "Terrain" ? "Terrain" : "other").Select(g => (g.Key, n: g.Count(), mb: g.Sum(m => Profiler.GetRuntimeMemorySizeLong(m)) / MemMb)).ToList();
            var meshTop = meshesAll.Where(m => m.name != "Terrain").Select(m => (m, mb: Profiler.GetRuntimeMemorySizeLong(m) / MemMb)).OrderByDescending(x => x.mb).Take(8)
                .Select(x => $"{(string.IsNullOrEmpty(x.m.name) ? "?" : x.m.name)} {x.mb:F1}");
            double texMb = texByType.Sum(g => g.mb);
            double ownedCpu = (tCpu + oCpu + ground) / MemMb + ecs + caches + parts;
            double ownedGpu = (tGpu + oGpu + egGpu) / MemMb;
            var lines = new List<string>
            {
                $"mem {at}: total_used {total:F0} MB = gc_used {gcUsed:F0} (mono used {managed:F0}) + gfx_used {gfx:F0} + rest {total - gcUsed - gfx:F0}",
                $"mem {at} owned gpu: terrain meshes {tGpu / MemMb:F1} MB ({built} built, {pooled} pooled = {tPool / MemMb:F1} MB), object instance buffers {oGpu / MemMb:F1}, entities graphics buffer {egGpu / MemMb:F1}; sum {ownedGpu:F1} MB, gfx_used not owned {gfx - ownedGpu:F0} MB",
                $"mem {at} owned cpu: terrain {tCpu / MemMb:F1} MB (pending/buffers {tPending / MemMb:F1}, water/spring packs {tPack / MemMb:F1}, node sets {(tCpu - tPending - tPack) / MemMb:F1}), object instance arrays {oCpu / MemMb:F1}, object parts {parts:F1}, ecs chunks {ecs:F1} ({chunks} x 16 KB in {worlds} worlds: {string.Join(", ", perWorld)}), resident caches {caches:F1} ({cacheDetail}), ground blobs {ground / MemMb:F1} ({blobs.Count}); sum {ownedCpu:F1} MB",
                $"mem {at} textures {texMb:F0} MB: {string.Join(", ", texByType.Select(g => $"{g.Key} {g.n} {g.mb:F0}"))}; top: {string.Join("; ", texTop)}",
                $"mem {at} meshes: {string.Join(", ", meshByName.Select(g => $"{g.Key} {g.n} {g.mb:F0} MB"))}; top other: {string.Join("; ", meshTop)}",
                $"mem {at} remainder: total_used {total:F0} - gc_used {gcUsed:F0} - gfx_used {gfx:F0} - owned cpu {ownedCpu:F0} = {total - gcUsed - gfx - ownedCpu:F0} MB",
                $"mem {at} counters MB: {MemCounters()}",
            };
            foreach (var l in lines) Debug.Log("[mem] " + l);
            return string.Join("\n", lines) + "\n" + ManagedBreakdown(at);
        }
    }
}
