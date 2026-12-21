using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public struct LoneAnchor
    {
        public ulong Id;
        public int Def, Chunk;
    }

    public sealed partial class ObjectField
    {
        LoneAnchor[] loneAnchors;

        public bool IsLoneKind(int d)
        {
            if (d < 0) return false;
            var pl = lib.Objects[d].Placement;
            return d == BridgeDef() || d == TollDef() || d == BarrierDef() || pl.Discovery == LoneInn || IsMineKind(pl.Cave);
        }

        int ChunkAt(float x, float z)
        {
            float span = WorldChunks.Size * cm;
            return Math.Min(across - 1, (int)(z / span)) * across + Math.Min(across - 1, (int)(x / span));
        }

        public LoneAnchor[] LoneAnchors()
        {
            var found = loneAnchors;
            if (found != null) return found;
            var list = new List<LoneAnchor>();
            void Add(ulong id, int d, float x, float z) => list.Add(new LoneAnchor { Id = id, Def = d, Chunk = ChunkAt(x, z) });
            void AddBins(ObjectInstance[][] bins)
            {
                if (bins == null) return;
                for (int c = 0; c < bins.Length; c++)
                    if (bins[c] != null)
                        foreach (var o in bins[c]) list.Add(new LoneAnchor { Id = o.Id, Def = o.Def, Chunk = c });
            }
            if (BridgeDef() >= 0) AddBins(BridgeBins());
            TollHouses();
            AddBins(tollBins);
            var sites = builder.Finds();
            var next = new int[lib.Objects.Count];
            foreach (var o in sites)
                if (lib.Objects[o.Def].Placement.Discovery == LoneInn) Add(LoneId(o.Def, next[o.Def]++, 0), o.Def, o.X, o.Z);
            for (int d = 0; d < lib.Objects.Count; d++)
            {
                if (!IsMineKind(lib.Objects[d].Placement.Cave)) continue;
                int def = d;
                MineSpots(lib.Objects[d].Placement.Cave, (c, x, z, mine, item) => Add(LoneId(def, mine, item), def, x, z));
            }
            var all = list.ToArray();
            if (TollDef() >= 0 && tolls == null) return all;
            return loneAnchors = all;
        }

        ulong LoneId(int d, int site, int item) => ObjectIds.Lone(site, lib.Objects[d].Key, item);

        public string AnchorFault()
        {
            var seen = new Dictionary<ulong, string>();
            string town = TownAnchors.Fault(TownPlans(), lib, seen);
            if (town != null) return town;
            foreach (var a in LoneAnchors())
            {
                string what = $"lone {lib.Objects[a.Def].Id} in chunk {a.Chunk}";
                if (!ObjectIds.IsLone(a.Id)) return $"{what} holds no lone anchor ({a.Id:x}); its site or item overflows";
                if (ObjectIds.District(a.Id) != -1 || ObjectIds.Slot(a.Id) != 0) return $"{what} anchor {a.Id:x} names a district or slot";
                if (lib.DefOf(a.Id) != a.Def) return $"{what} anchor {a.Id:x} decodes to key {ObjectIds.Key(a.Id)}, not {lib.Objects[a.Def].Key}";
                if (seen.TryGetValue(a.Id, out var had)) return $"{what} and {had} share anchor {a.Id:x}";
                seen[a.Id] = what;
                if (ChunkOf(a.Id) != a.Chunk) return $"{what} anchor {a.Id:x} resolves to chunk {ChunkOf(a.Id)}";
            }
            return null;
        }
    }
}
