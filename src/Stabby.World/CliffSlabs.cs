using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float CliffGradMin = 0.3f, CliffAmpMin = 0.06f, CliffJitter = 0.3f, CliffGapShare = 0.8f, CliffBandM = 28f, CliffBandShare = 0.4f;

        void EmitCliff(int d, int chunk, float x0, float z0, float sx, float sz, List<ObjectInstance> list, ref int ordinal)
        {
            var def = lib.Objects[d];
            var pl = def.Placement;
            int ga = Math.Max(0, (int)(x0 / cm) - 1), gb = Math.Min(n, (int)Math.Ceiling((x0 + sx) / cm) + 1);
            int ha = Math.Max(0, (int)(z0 / cm) - 1), hb = Math.Min(n, (int)Math.Ceiling((z0 + sz) / cm) + 1);
            float per = pl.PerSteepHectare * cm * cm / 1e4f, s = SlopeStepM;
            for (int gz = ha; gz < hb; gz++)
                for (int gx = ga; gx < gb; gx++)
                {
                    int i = gz * n + gx;
                    float hx = detail.Height(gz * n + Math.Min(n - 1, gx + 1)) - detail.Height(gz * n + Math.Max(0, gx - 1));
                    float hz = detail.Height(Math.Min(n - 1, gz + 1) * n + gx) - detail.Height(Math.Max(0, gz - 1) * n + gx);
                    float grad = (float)Math.Sqrt(hx * hx + hz * hz) / (2 * cm);
                    if (grad < CliffGradMin && detail.Amplitude(i) / cm < CliffAmpMin) continue;
                    var rng = new Rng(Rng.Mix(cliffStream ^ key[d] ^ (ulong)(i + 1) * 0x9E3779B97F4A7C15UL));
                    int count = (int)per + (rng.NextFloat() < per - (int)per ? 1 : 0);
                    for (int m = 0; m < count; m++)
                    {
                        float x = (gx - 0.5f + rng.NextFloat()) * cm, z = (gz - 0.5f + rng.NextFloat()) * cm;
                        float size = pl.SizeMinM + (pl.SizeMaxM - pl.SizeMinM) * rng.NextFloat();
                        int variant = (int)(rng.NextU32() % (uint)def.Variants);
                        float j = rng.Range(-CliffJitter, CliffJitter), thin = rng.NextFloat();
                        if (x < x0 || z < z0 || x >= x0 + sx || z >= z0 + sz) continue;
                        float band = GroundAt(detail, cm, x, z) / CliffBandM + 0.35f * (float)Math.Sin(0.011f * x + 0.007f * z);
                        if (band - (float)Math.Floor(band) >= CliffBandShare) continue;
                        float gxs = GroundAt(detail, cm, x + s, z) - GroundAt(detail, cm, x - s, z);
                        float gzs = GroundAt(detail, cm, x, z + s) - GroundAt(detail, cm, x, z - s);
                        float gl = (float)Math.Sqrt(gxs * gxs + gzs * gzs);
                        if (gl < pl.SlopeMin * 2 * s || thin >= Density(d, x, z)) continue;
                        float ux = gxs / gl - j * gzs / gl, uz = gzs / gl + j * gxs / gl, ul = (float)Math.Sqrt(ux * ux + uz * uz);
                        ux /= ul; uz /= ul;
                        float qa = 1 + uz, qb = ux;
                        if (qa < 1e-3f) { qa = 0; qb = 1; }
                        if (!Accept(d, x, z, size, qa, qb, out var o, variant: variant)) continue;
                        if (CliffFault(detail, cm, lib, o) != null) continue;
                        o.Id = ObjectIds.Make(chunk, d, ordinal++);
                        list.Add(o);
                    }
                }
        }

        public static string CliffFault(TerrainDetail detail, float cellMeters, ObjectLibrary lib, ObjectInstance o)
        {
            var p = lib.Objects[o.Def].Parts[0];
            float hx = 0.5f * p.ScaleX * o.Size, hz = 0.5f * p.ScaleZ * o.Size;
            float allow = CliffGapShare * ObjectMeshes.CliffBury * p.ScaleY * o.Size;
            Rotate(o, 0, 1, 0, out _, out float ny, out _);
            if (ny <= 0.05f) return "faces down";
            for (int a = -1; a <= 1; a++)
                for (int b = -1; b <= 1; b++)
                {
                    Rotate(o, a * hx, 0, b * hz, out float rx, out float ry, out float rz);
                    float gap = (o.Y + ry - GroundAt(detail, cellMeters, o.X + rx, o.Z + rz)) * ny;
                    if (gap > allow) return b > 0 && a == 0 ? "pokes past the rim" : "not buried";
                }
            return null;
        }
    }
}
