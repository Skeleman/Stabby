using System;

namespace Stabby.World
{
    public static class CameraBoom
    {
        public const float ObjectRadius = 0.35f, SlopeDriftPerM = 0.5f, RockNear = 0.2f, TorNear = 0.16f, BodySlack = 0.1f;

        struct Slopes
        {
            public float Near, Far, U, L, X, Z, Dx, Dz;
        }

        public static float Clear<TG, TC, TE, TO>(TG g, TC edits, TO o, float s, float px, float py, float pz, float bx, float by, float bz, float boom, float min, float margin, int samples)
            where TG : struct, IGroundHeight where TC : IEditCells<TE> where TE : struct, IEditList where TO : struct, IColumnTable
        {
            var slope = new Slopes { Near = float.NaN, X = px, Z = pz, Dx = bx * boom, Dz = bz * boom };
            float prevT = 0, prevC = Clearance<TG, TC, TE>(g, edits, s, px, py, pz, 0f, margin, ref slope);
            float held = prevC <= 0 ? 0f : -1f;
            for (int k = 1; k <= samples; k++)
            {
                float t = boom * k / samples;
                float x = px + bx * t, y = py + by * t, z = pz + bz * t;
                float c = Clearance<TG, TC, TE>(g, edits, s, x, y, z, t / boom, margin, ref slope);
                if (held < 0 && c <= 0)
                {
                    held = prevT + (t - prevT) * prevC / (prevC - c);
                    if (held >= min) return held;
                }
                if (held >= 0)
                {
                    if (c + margin <= RockNear) return held;
                    if (t >= min) return min;
                    continue;
                }
                if (t >= min && Obstacles.Top(o, x, z, ObjectRadius, y - margin, y + margin) > float.NegativeInfinity) return Math.Max(min, prevT);
                prevT = t;
                prevC = c;
            }
            return boom;
        }

        static float Clearance<TG, TC, TE>(TG g, TC edits, float s, float x, float y, float z, float u, float margin, ref Slopes slope) where TG : struct, IGroundHeight where TC : IEditCells<TE> where TE : struct, IEditList
        {
            var e = edits.Cell(x, z);
            for (int q = 0; q < e.Count; q++)
            {
                var f = e.At(q);
                if (x >= f.MinX && x <= f.MaxX && z >= f.MinZ && z <= f.MaxZ)
                {
                    if (float.IsNaN(slope.Near))
                    {
                        slope.Near = Walk.SlopeAt(g, slope.X, slope.Z, s);
                        slope.Far = Walk.SlopeAt(g, slope.X + slope.Dx, slope.Z + slope.Dz, s);
                        slope.L = (float)Math.Sqrt(slope.Dx * slope.Dx + slope.Dz * slope.Dz);
                    }
                    float drift = SlopeDriftPerM * slope.L * Math.Min(u - slope.U, 1f - u);
                    var col = new Walk.Column { X = x, Z = z, H = g.HeightAt(x, z), Edited = true, Slope = Math.Max(1f, Math.Min(slope.Near, slope.Far) - drift) };
                    float flat = Walk.Density(e, col, y);
                    col.Slope = Math.Max(slope.Near, slope.Far) + drift;
                    if (u > slope.U && u < 1f && Math.Max(flat, Walk.Density(e, col, y)) + margin >= 0)
                    {
                        col.Slope = slope.Near = Walk.SlopeAt(g, x, z, s);
                        slope.U = u;
                    }
                    else col.Slope = slope.Near + (slope.Far - slope.Near) * (u - slope.U) / (1f - slope.U);
                    return Math.Min(-Walk.Density(e, col, y) - margin, TorGap(e, x, y, z, margin) - TorNear);
                }
            }
            return Math.Min(y - g.HeightAt(x, z) - margin, TorGap(e, x, y, z, margin) - TorNear);
        }

        static float TorGap<TE>(TE e, float x, float y, float z, float reach) where TE : struct, IEditList
        {
            float gap = float.MaxValue;
            for (int q = 0; q < e.Count; q++)
            {
                var f = e.At(q);
                if (f.Shape == FeatureEdit.Tor && x >= f.MinX - reach && x <= f.MaxX + reach && y >= f.MinY - reach && y <= f.MaxY + reach && z >= f.MinZ - reach && z <= f.MaxZ + reach) gap = Math.Min(gap, f.TorGap(x, y, z));
            }
            return gap;
        }

        public static bool HidesBody(bool hidden, float x, float y, float z, float radius, float height, float near)
        {
            float dy = y - Math.Max(radius, Math.Min(height - radius, y));
            return (float)Math.Sqrt(x * x + dy * dy + z * z) - radius < near + (hidden ? BodySlack : 0f);
        }
    }
}
