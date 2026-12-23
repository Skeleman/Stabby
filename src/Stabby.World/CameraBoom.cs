using System;

namespace Stabby.World
{
    public static class CameraBoom
    {
        public const float ObjectRadius = 0.35f, SlopeDriftPerM = 0.5f;

        struct Slopes
        {
            public Lie Near, Far;
            public float U, L, X, Z, Dx, Dz;
            public ReliefTile Tile;
        }

        public static float Clear<TG, TC, TE, TO>(TG g, TC edits, TO o, float s, float px, float py, float pz, float bx, float by, float bz, float boom, float min, float margin, int samples)
            where TG : struct, IGroundHeight where TC : IEditCells<TE> where TE : struct, IEditList where TO : struct, IColumnTable
        {
            var slope = new Slopes { Near = new Lie(float.NaN, 0f, 0f), X = px, Z = pz, Dx = bx * boom, Dz = bz * boom };
            float prevT = 0, prevC = Clearance<TG, TC, TE>(g, edits, s, px, py, pz, 0f, margin, ref slope);
            if (prevC <= 0) return min;
            for (int k = 1; k <= samples; k++)
            {
                float t = boom * k / samples;
                float x = px + bx * t, y = py + by * t, z = pz + bz * t;
                float c = Clearance<TG, TC, TE>(g, edits, s, x, y, z, t / boom, margin, ref slope);
                if (c <= 0) return Math.Max(min, prevT + (t - prevT) * prevC / (prevC - c));
                if (t >= min && Obstacles.Top(o, x, z, ObjectRadius, y - margin, y + margin) > float.NegativeInfinity) return Math.Max(min, prevT);
                prevT = t;
                prevC = c;
            }
            return boom;
        }

        static float Clearance<TG, TC, TE>(TG g, TC edits, float s, float x, float y, float z, float u, float margin, ref Slopes slope) where TG : struct, IGroundHeight where TC : IEditCells<TE> where TE : struct, IEditList
        {
            var e = edits.Cell(x, z);
            float h = g.HeightAt(x, z);
            if (Walk.Relieved(g, x, z, h, ref slope.Tile)) return -Walk.Density(e, slope.Tile, Walk.Over(e, new Walk.Column { X = x, Z = z, H = h, Relieved = true, Slope = slope.Tile.Lie }), y) - margin;
            for (int q = 0; q < e.Count; q++)
            {
                var f = e.At(q);
                if (x >= f.MinX && x <= f.MaxX && z >= f.MinZ && z <= f.MaxZ)
                {
                    if (float.IsNaN(slope.Near.L))
                    {
                        slope.Near = Walk.SlopeAt(g, slope.X, slope.Z, s);
                        slope.Far = Walk.SlopeAt(g, slope.X + slope.Dx, slope.Z + slope.Dz, s);
                        slope.L = (float)Math.Sqrt(slope.Dx * slope.Dx + slope.Dz * slope.Dz);
                    }
                    var mid = Lie.Mix(slope.Near, slope.Far, slope.U < 1f ? (u - slope.U) / (1f - slope.U) : 0f);
                    float drift = SlopeDriftPerM * slope.L * Math.Min(u - slope.U, 1f - u);
                    var col = new Walk.Column { X = x, Z = z, H = h, Edited = true, Slope = new Lie(Math.Max(1f, Math.Min(slope.Near.L, slope.Far.L) - drift), mid.X, mid.Z) };
                    float flat = Walk.Density(e, slope.Tile, col, y);
                    col.Slope = new Lie(Math.Max(slope.Near.L, slope.Far.L) + drift, mid.X, mid.Z);
                    if (u > slope.U && u < 1f && Math.Max(flat, Walk.Density(e, slope.Tile, col, y)) + margin >= 0)
                    {
                        col.Slope = slope.Near = Walk.SlopeAt(g, x, z, s);
                        slope.U = u;
                    }
                    else col.Slope = mid;
                    return -Walk.Density(e, slope.Tile, col, y) - margin;
                }
            }
            return y - h - margin;
        }
    }
}
