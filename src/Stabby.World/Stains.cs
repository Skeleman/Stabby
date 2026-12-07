using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const int StainStride = 12;

        readonly object stainLock = new object();
        float[] stains;

        public float[] Stains()
        {
            lock (stainLock)
            {
                if (stains != null) return stains;
                var mats = Materials;
                var rows = new List<float[]>();
                if (mats != null && mats.Stains.Count > 0)
                {
                    var rng = Rng.Stream(w.Config.Seed, "stains");
                    var springs = new Dictionary<long, List<FeatureEdit>>();
                    foreach (var e in edits)
                    {
                        if (e.Shape != FeatureEdit.Spring) continue;
                        long key = SpringKey(e.Ax, e.Az);
                        if (!springs.TryGetValue(key, out var at)) springs[key] = at = new List<FeatureEdit>();
                        at.Add(e);
                    }
                    foreach (var p in VentPools())
                    {
                        if (p.Kind == MudPot || p.Outlet < 0 || p.Def < 0) continue;
                        foreach (var id in lib.Objects[p.Def].Placement.Stains)
                        {
                            int type = mats.Stain(id);
                            if (type < 0) continue;
                            var t = mats.Stains[type];
                            if (t.Shape != StainDef.Fan && t.Shape != StainDef.Streak) continue;
                            float ox = p.NodeX(p.Outlet % p.Nx), oz = p.NodeZ(p.Outlet / p.Nx), dx = ox - p.X, dz = oz - p.Z;
                            float r0 = (float)Math.Sqrt(dx * dx + dz * dz);
                            if (r0 < 1e-3f) continue;
                            float ext = 0, holeR = 0, soft = 0;
                            if (springs.TryGetValue(SpringKey(p.X, p.Z), out var near))
                            foreach (var e in near)
                            {
                                if (e.Ax != p.X || e.Az != p.Z) continue;
                                if (e.Crusts) ext = Math.Max(ext, e.CrustExtent);
                                else if (e.Kind == FeatureEdit.Carve && e.W + e.R > holeR) { holeR = e.W + e.R; soft = e.R; }
                            }
                            float len = ext > 0 ? Math.Min(t.RadiusM, Math.Max(ext - r0, 1f)) : t.RadiusM;
                            rows.Add(new[] { ox, oz, dx / r0, dz / r0, len, r0, t.Strength, type, holeR, soft, rng.NextFloat(), rng.NextFloat() });
                        }
                    }
                    foreach (var o in Discoveries())
                        foreach (var id in lib.Objects[o.Def].Placement.Stains)
                        {
                            int type = mats.Stain(id);
                            if (type < 0) continue;
                            var t = mats.Stains[type];
                            if (t.Shape != StainDef.Radial && t.Shape != StainDef.Ring) continue;
                            rows.Add(new[] { o.X, o.Z, 1f, 0f, t.RadiusM, 0f, t.Strength, type, 0f, 0f, rng.NextFloat(), rng.NextFloat() });
                        }
                }
                float span = WorldChunks.Size * cm;
                var keys = new long[rows.Count];
                var order = new int[rows.Count];
                for (int i = 0; i < rows.Count; i++)
                {
                    int cx = Math.Max(0, Math.Min(across - 1, (int)Math.Floor(rows[i][0] / span)));
                    int cz = Math.Max(0, Math.Min(across - 1, (int)Math.Floor(rows[i][1] / span)));
                    keys[i] = ((long)(cz * across + cx) << 32) | (uint)i;
                    order[i] = i;
                }
                Array.Sort(keys, order);
                var flat = new float[rows.Count * StainStride];
                for (int i = 0; i < order.Length; i++) rows[order[i]].CopyTo(flat, i * StainStride);
                return stains = flat;
            }
        }

        static long SpringKey(float x, float z) => (long)BitConverter.SingleToInt32Bits(x) << 32 | (uint)BitConverter.SingleToInt32Bits(z);

        public static float StainReach(float[] s, int at) => s[at + 5] + 1.6f * s[at + 4];
    }
}
