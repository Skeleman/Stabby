using System;
using System.Collections.Generic;
using System.Threading;

namespace Stabby.World
{
    public sealed class FieldCaches
    {
        public float[] BogPools, QuicksandPools;
        public RoadSegment[] Roads;
        public ObjectInstance[] Sites;
        public int[] SiteChunks;
        public TownPlan[] Plans;
        public LandmarkSketch[] Towns;
        public float[] HotX, HotZ, HotR;
        public byte[] PlacedPack;
        public int[] PlacedAt, PlacedRaw, PlacedFine;
        public ulong[] PlacedSum;
    }

    public sealed partial class ObjectField
    {
        public FieldCaches CachesWithoutChunks()
        {
            var roads = Roads();
            var hot = Hotspots;
            return new FieldCaches
            {
                BogPools = BogPools(),
                QuicksandPools = QuicksandPools(),
                Roads = roads,
                Sites = siteList.ToArray(),
                SiteChunks = siteChunkOf,
                Plans = TownPlans(),
                Towns = Towns.ToArray(),
                HotX = hot.X.ToArray(),
                HotZ = hot.Z.ToArray(),
                HotR = hot.R.ToArray(),
            };
        }

        public FieldCaches Caches(int every = 1, float spawnX = float.NaN, float spawnZ = float.NaN)
        {
            Fallbacks.Enter("field caches/tables");
            var c = CachesWithoutChunks();
            Fallbacks.Leave("field caches/tables");
            int chunkCount = across * across, tiles = fineSubs * fineSubs;
            Fallbacks.Enter("field caches/fine tiles");
            var fine = SpawnFineTiles(every, spawnX, spawnZ);
            Fallbacks.Leave("field caches/fine tiles", fine.Length);
            Fallbacks.Enter("field caches/plans");
            EdgeWorks();
            BuildStairs();
            BuildGradeSteps();
            if (BridgeDef() >= 0) BridgeBins();
            Fallbacks.Leave("field caches/plans");
            int count = chunkCount + fine.Length;
            Fallbacks.Enter("field caches/chunks");
            var packs = new byte[count][];
            var raw = new int[count];
            var sums = new ulong[count];
            Workers.For(0, count, k =>
            {
                int c = k < chunkCount ? k : fine[k - chunkCount] / tiles;
                if (c % every != 0) { packs[k] = Array.Empty<byte>(); return; }
                Fallbacks.Begin(Fallbacks.PlaceTicks);
                var objs = k < chunkCount ? Chunk(c % across, c / across) : FineTile(c % across, c / across, fine[k - chunkCount] % tiles);
                Fallbacks.End(Fallbacks.PlaceTicks, Fallbacks.LongestTicks);
                Fallbacks.Begin(Fallbacks.PackTicks);
                packs[k] = PlacedPack.Pack(objs, c, keyOf, out raw[k], out sums[k]);
                Fallbacks.End(Fallbacks.PackTicks);
            });
            Fallbacks.Leave("field caches/chunks", count);
            Fallbacks.Enter("field caches/pack");
            var at = new int[count + 1];
            for (int k = 0; k < count; k++) at[k + 1] = at[k] + packs[k].Length;
            var all = new byte[at[count]];
            for (int k = 0; k < count; k++) packs[k].CopyTo(all, at[k]);
            c.PlacedPack = all;
            c.PlacedAt = at;
            c.PlacedRaw = raw;
            c.PlacedSum = sums;
            c.PlacedFine = fine;
            Fallbacks.Leave("field caches/pack", all.Length);
            return c;
        }

        public ObjectField Adopt(FieldCaches c)
        {
            if (c == null) return this;
            towns = new List<LandmarkSketch>(c.Towns);
            var hot = new Geothermal();
            hot.X.AddRange(c.HotX); hot.Z.AddRange(c.HotZ); hot.R.AddRange(c.HotR);
            hotspots = hot;
            float span = WorldChunks.Size * cm;
            var byChunk = new Dictionary<int, List<ObjectInstance>>();
            foreach (var p in c.Plans)
                foreach (var o in Concat(p.Members, p.Works))
                {
                    int k = Math.Min(across - 1, (int)(o.Z / span)) * across + Math.Min(across - 1, (int)(o.X / span));
                    if (!byChunk.TryGetValue(k, out var bin)) byChunk[k] = bin = new List<ObjectInstance>();
                    bin.Add(o);
                }
            townChunks = byChunk;
            anchorChunks = null;
            areaIndex = null;
            townPlans = c.Plans;
            lock (bogLock) bogPools = c.BogPools;
            if (c.QuicksandPools != null) lock (quicksandLock) quicksandPools = c.QuicksandPools;
            lock (roadLock)
            {
                IndexSites(new List<ObjectInstance>(c.Sites), c.SiteChunks);
                IndexRoads(c.Roads);
                roads = c.Roads;
            }
            if (c.PlacedPack != null && c.PlacedAt != null && c.PlacedRaw != null && c.PlacedSum != null && c.PlacedFine != null && c.PlacedAt.Length == chunks.Length + c.PlacedFine.Length + 1 && c.PlacedRaw.Length == chunks.Length + c.PlacedFine.Length && c.PlacedSum.Length == c.PlacedRaw.Length)
            {
                packRaw = c.PlacedRaw;
                packSum = c.PlacedSum;
                packAt = c.PlacedAt;
                packFine = c.PlacedFine;
                Volatile.Write(ref pack, c.PlacedPack);
            }
            return this;
        }
    }
}
