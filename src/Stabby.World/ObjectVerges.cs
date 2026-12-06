using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float VergeM = 3f;

        void EmitVerge(int d, int chunk, float x0, float z0, float sx, float sz, SiteIndex near, List<ObjectInstance> list, ref int ordinal)
        {
            var def = lib.Objects[d];
            var pl = def.Placement;
            var segs = Roads();
            float reach = RoadHalfM + RoadClearM + VergeM + footprint[d] * pl.SizeMaxM;
            int a = Math.Max(0, (int)Math.Floor((x0 - reach) / cm)), b = Math.Min(n - 1, (int)Math.Ceiling((x0 + sx + reach) / cm));
            int c = Math.Max(0, (int)Math.Floor((z0 - reach) / cm)), e = Math.Min(n - 1, (int)Math.Ceiling((z0 + sz + reach) / cm));
            var seen = new HashSet<int>();
            for (int gz = c; gz <= e; gz++)
                for (int gx = a; gx <= b; gx++)
                {
                    int i = gz * n + gx;
                    for (int k = roadStart[i]; k < roadStart[i + 1]; k++)
                    {
                        int si = roadItems[k];
                        var s = segs[si];
                        if (s.Kind == RoadSegment.Stairs || !IsTrail(s) || !seen.Add(si)) continue;
                        float lo = Math.Min(s.X0, s.X1) - reach, hi = Math.Max(s.X0, s.X1) + reach, lz = Math.Min(s.Z0, s.Z1) - reach, hz = Math.Max(s.Z0, s.Z1) + reach;
                        if (hi < x0 || lo >= x0 + sx || hz < z0 || lz >= z0 + sz) continue;
                        float dx = s.X1 - s.X0, dz = s.Z1 - s.Z0, len = (float)Math.Sqrt(dx * dx + dz * dz);
                        if (len < 1e-3f) continue;
                        float ux = dx / len, uz = dz / len;
                        var rng = new Rng(Rng.Mix(vergeStream ^ key[d] ^ (ulong)(si + 1) * 0x9E3779B97F4A7C15UL));
                        float expected = pl.Verge * peak[d] * len / 100f;
                        int count = (int)expected + (rng.NextFloat() < expected - (int)expected ? 1 : 0);
                        for (int m = 0; m < count; m++)
                        {
                            float t = rng.NextFloat(), side = rng.NextFloat() < 0.5f ? -1f : 1f, out0 = rng.NextFloat(), grow = rng.NextFloat(), keepRoll = rng.NextFloat(), qa = rng.Range(-1f, 1f), qb = rng.Range(-1f, 1f);
                            int variant = (int)(rng.NextU32() % (uint)def.Variants);
                            float size = pl.SizeMinM + (pl.SizeMaxM - pl.SizeMinM) * grow * grow;
                            if (pl.EditMinSizeM > 0 && size >= pl.EditMinSizeM) continue;
                            float off = side * (s.HalfWidth + RoadClearM + footprint[d] * size + out0 * out0 * VergeM);
                            float px = s.X0 + dx * t - uz * off, pz = s.Z0 + dz * t + ux * off;
                            if (px < x0 || pz < z0 || px >= x0 + sx || pz >= z0 + sz) continue;
                            float keep = Density(d, px, pz) / peak[d];
                            if (keep < 1f && keepRoll >= keep) continue;
                            if (Cleared(near, px, pz, footprint[d] * size)) continue;
                            if (!Accept(d, px, pz, size, qa, qb, out var o, variant: variant)) continue;
                            o.Id = ObjectIds.Make(chunk, d, ordinal++);
                            list.Add(o);
                        }
                    }
                }
        }
    }
}
