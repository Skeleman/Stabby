using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const int VolcanoPool = -6;
        readonly object volcanoPoolLock = new object();
        LiquidPool[] volcanoPools;
        VolcanoSketch[] volcanoOwners;

        List<VolcanoSketch> Cones => w.Cones ?? w.Sketch?.Volcanoes;

        List<MesaSketch> MesaShapes => w.MesaShapes ?? w.Sketch?.Mesas;

        List<MoraineSketch> MoraineShapes => w.MoraineShapes ?? w.Sketch?.Moraines;

        public LiquidPool[] VolcanoPools()
        {
            lock (volcanoPoolLock)
            {
                if (volcanoPools == null) BuildVolcanoPools();
                return volcanoPools;
            }
        }

        public VolcanoSketch VolcanoOf(LiquidPool p)
        {
            var pools = VolcanoPools();
            for (int k = 0; k < pools.Length; k++) if (pools[k] == p) return volcanoOwners[k];
            return null;
        }

        void BuildVolcanoPools()
        {
            var list = new List<LiquidPool>();
            var owners = new List<VolcanoSketch>();
            var cones = Cones;
            if (cones != null)
            {
                int water = w.Materials == null ? 0 : Math.Max(0, w.Materials.Liquid("water")), lava = w.Materials == null ? 0 : Math.Max(0, w.Materials.Liquid("lava"));
                var found = new List<(VolcanoSketch v, FeatureEdit e)>();
                foreach (var v in cones)
                    foreach (var e in edits)
                    {
                        if (!Volcanoes.IsCrater(v, e)) continue;
                        found.Add((v, e));
                        break;
                    }
                var built = new LiquidPool[found.Count];
                Workers.For(0, found.Count, k =>
                {
                    var (v, e) = found[k];
                    float bottom = e.Ay - e.H - e.R, top = e.Ay + e.H + e.R;
                    built[k] = Pool(VolcanoPool, v.Active ? lava : water, v.X, v.Z, Volcanoes.CarveRadius(v) + Volcanoes.RingPadM, Math.Min(v.RimLow - Volcanoes.TopPadM, bottom + v.Fill * (top - Volcanoes.TopPadM - bottom)), bottom - PoolPadM, top + PoolPadM);
                });
                for (int k = 0; k < found.Count; k++)
                {
                    var p = built[k];
                    if (!p.Leaks && p.WetCount > 0 && p.Level - p.Floor >= PoolMinDepthM) { list.Add(p); owners.Add(found[k].v); }
                }
            }
            volcanoOwners = owners.ToArray();
            volcanoPools = list.ToArray();
        }

        public bool InCrater(float x, float z, float pad)
        {
            var cones = Cones;
            if (cones == null) return false;
            foreach (var v in cones)
            {
                float gap = v.Rc * (1f + Volcanoes.CraterNoise) + pad;
                if ((v.X - x) * (v.X - x) + (v.Z - z) * (v.Z - z) < gap * gap) return true;
            }
            return false;
        }
    }
}
