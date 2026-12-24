using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const int CavePool = -2;
        readonly object cavePoolLock = new object();
        LiquidPool[] cavePools;

        public LiquidPool[] CavePools()
        {
            lock (cavePoolLock) return cavePools ??= BuildCavePools();
        }

        LiquidPool[] BuildCavePools()
        {
            var rooms = new List<FeatureEdit>();
            foreach (int k in caveCarves)
                if ((FeatureEdit.IsRoom(solid[k].Shape) || solid[k].Shape == FeatureEdit.Cave) && !solid[k].Link) rooms.Add(solid[k]);
            var list = new List<LiquidPool>();
            if (rooms.Count == 0) return list.ToArray();
            int water = w.Materials == null ? 0 : Math.Max(0, w.Materials.Liquid("water")), lava = w.Materials == null ? 0 : Math.Max(0, w.Materials.Liquid("lava"));
            foreach (var e in edits)
            {
                if (!Underground.PoolBasin(rooms, e)) continue;
                var p = Pool(CavePool, e.Obsidian ? lava : water, e.Ax, e.Az, Underground.BasinReach(e), Underground.BasinLevel(e), e.Ay - e.H - e.R - Underground.PoolSealM, Underground.BasinTop(e));
                p.Owner = CarveKey(e);
                if (!p.Leaks && p.WetCount > 0 && p.Level - p.Floor >= PoolMinDepthM) list.Add(p);
            }
            foreach (var e in edits)
            {
                if (!CaveBrooks.PlungeShaft(e)) continue;
                var p = Pool(CavePool, water, e.Bx, e.Bz, CaveBrooks.PlungeHoleM, e.By, e.By - CaveBrooks.PlungeHoleM - Underground.PoolSealM, e.By + Underground.PoolTopM);
                p.Owner = CarveKey(e);
                p.Part = 1;
                if (!p.Leaks && p.WetCount > 0 && p.Level - p.Floor >= PoolMinDepthM) list.Add(p);
            }
            return list.ToArray();
        }

        public bool LavaPool(LiquidPool p) => p.Kind == CavePool && w.Materials != null && p.Liquid == w.Materials.Liquid("lava");
    }
}
