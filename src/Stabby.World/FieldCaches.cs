using System;
using System.Collections.Generic;
using System.Threading;

namespace Stabby.World
{
    public sealed class FieldCaches
    {
        public float[] BogPools, QuicksandPools, OasisPools;
        public RoadSegment[] Roads;
        public ObjectInstance[] Sites, Tolls, Barriers;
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
                OasisPools = OasisPools(),
                Roads = roads,
                Sites = siteList.ToArray(),
                SiteChunks = siteChunkOf,
                Plans = TownPlans(),
                Towns = Towns.ToArray(),
                HotX = hot.X.ToArray(),
                HotZ = hot.Z.ToArray(),
                HotR = hot.R.ToArray(),
                Tolls = TollHouses(),
                Barriers = TollBarriers(),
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
            townChunks = BinTowns(c.Plans);
            anchorChunks = null;
            areaIndex = null;
            foreach (var p in c.Plans) p.Square = Array.Find(c.Roads, r => IsSquare(r) && r.Distance(p.X, p.Z) < p.Radius);
            townPlans = c.Plans;
            lock (bogLock) bogPools = c.BogPools;
            if (c.QuicksandPools != null) lock (quicksandLock) quicksandPools = c.QuicksandPools;
            if (c.OasisPools != null) lock (oasisLock) oasisPools = c.OasisPools;
            lock (roadLock)
            {
                IndexSites(new List<ObjectInstance>(c.Sites), c.SiteChunks);
                IndexRoads(c.Roads);
                roads = c.Roads;
            }
            if (c.Tolls != null) lock (tollLock) IndexTolls(c.Tolls, c.Barriers);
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
