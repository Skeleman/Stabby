using System;

namespace Stabby.World
{
    public static class CameraBoom
    {
        public const float ObjectRadius = 0.35f, SlopeDriftPerM = 0.5f, RockNear = 0.2f, TorNear = 0.16f, BodySlack = 0.1f;
        const float WallStep = 1f;

        struct Slopes
        {
            public Lie Near, Far, WallNear, WallFar;
            public float U, WallU, L, X, Z, Dx, Dz;
            public bool Rock;
        }

        public static float Clear<TG, TC, TE, TO>(TG g, TC edits, TO o, float s, float px, float py, float pz, float bx, float by, float bz, float boom, float min, float margin, int samples)
            where TG : struct, IGroundHeight where TC : IEditCells<TE> where TE : struct, IEditList where TO : struct, IColumnTable
        {
            var tiles = new ReliefTiles();
            return Clear<TG, TC, TE, TO>(g, edits, o, ref tiles, s, px, py, pz, bx, by, bz, boom, min, margin, samples);
        }

        public static float Clear<TG, TC, TE, TO>(TG g, TC edits, TO o, ref ReliefTiles tiles, float s, float px, float py, float pz, float bx, float by, float bz, float boom, float min, float margin, int samples)
            where TG : struct, IGroundHeight where TC : IEditCells<TE> where TE : struct, IEditList where TO : struct, IColumnTable
        {
            var slope = new Slopes { Near = new Lie(float.NaN, 0f, 0f), WallNear = new Lie(float.NaN, 0f, 0f), X = px, Z = pz, Dx = bx * boom, Dz = bz * boom, L = boom * (float)Math.Sqrt(bx * bx + bz * bz) };
            float prevT = 0, prevC = Clearance<TG, TC, TE>(g, edits, ref tiles, s, px, py, pz, 0f, margin, ref slope);
            float held = prevC <= 0 ? 0f : -1f, first = prevC, exactU = 0f;
            for (int k = 1; k <= samples; k++)
            {
                float t = boom * k / samples;
                float x = px + bx * t, y = py + by * t, z = pz + bz * t;
                float c = Clearance<TG, TC, TE>(g, edits, ref tiles, s, x, y, z, t / boom, margin, ref slope);
                if (held < 0 && c <= 0)
                {
                    float hitT = t, hitC = c;
                    for (int j = k - 1; slope.Rock && exactU < prevT / boom; j--)
                    {
                        prevT = boom * j / samples;
                        x = px + bx * prevT;
                        z = pz + bz * prevT;
                        prevC = first;
                        if (j > 0)
                        {
                            Exact(g, x, z, prevT / boom, ref slope);
                            prevC = Clearance<TG, TC, TE>(g, edits, ref tiles, s, x, py + by * prevT, z, prevT / boom, margin, ref slope);
                        }
                        if (prevC > 0) break;
                        hitT = prevT;
                        hitC = prevC;
                    }
                    held = prevT + (hitT - prevT) * prevC / (prevC - hitC);
                    x = px + bx * held;
                    z = pz + bz * held;
                    if (slope.Rock && Walk.Solid(g, edits.Cell(x, z), ref tiles, s, x, py + by * held, z) >= 0f) held = prevT;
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
                exactU = slope.WallU;
            }
            return boom;
        }

        static Lie Exact<TG>(TG g, float x, float z, float u, ref Slopes slope) where TG : struct, IGroundHeight
        {
            slope.WallU = u;
            return slope.WallNear = Walk.SlopeAt(g, x, z, WallStep);
        }

        static bool Wall<TG>(TG g, ref ReliefTile tile, float x, float z, float above, float u, ref Slopes slope, out Lie lie, out float drift) where TG : struct, IGroundHeight
        {
            if (float.IsNaN(slope.WallNear.L))
            {
                slope.WallNear = Walk.SlopeAt(g, slope.X, slope.Z, WallStep);
                slope.WallFar = Walk.SlopeAt(g, slope.X + slope.Dx, slope.Z + slope.Dz, WallStep);
            }
            lie = Lie.Mix(slope.WallNear, slope.WallFar, slope.WallU < 1f ? (u - slope.WallU) / (1f - slope.WallU) : 0f);
            drift = SlopeDriftPerM * slope.L * Math.Min(u - slope.WallU, 1f - u);
            if (lie.L + drift <= RockRelief.GateLo || !g.Rock(x, z, ref tile)) return false;
            if (drift > 0f && lie.L <= RockRelief.GateLo)
            {
                if (Math.Abs(above) > RockRelief.Reach(tile.Edit, lie.L + drift)) return false;
                lie = Exact(g, x, z, u, ref slope);
                drift = 0f;
            }
            return lie.L > RockRelief.GateLo;
        }

        static float Clearance<TG, TC, TE>(TG g, TC edits, ref ReliefTiles tiles, float s, float x, float y, float z, float u, float margin, ref Slopes slope) where TG : struct, IGroundHeight where TC : IEditCells<TE> where TE : struct, IEditList
        {
            var e = edits.Cell(x, z);
            float h = g.HeightAt(x, z);
            ref var tile = ref ReliefTiles.At(ref tiles, x, z);
            if (h > 0f && Wall(g, ref tile, x, z, y - h, u, ref slope, out var lie, out float off))
            {
                slope.Rock = true;
                var c = Walk.Over(e, new Walk.Column { X = x, Z = z, H = h, Relieved = true, Slope = lie });
                float d = Walk.Density(e, tile, c, y);
                if (off > 0f && d + Math.Max(0f, Math.Max(Features.Level(h - y, Math.Max(1f, lie.L - off)), Features.Level(h - y, lie.L + off)) - Features.Level(h - y, lie.L)) + margin >= 0f)
                {
                    c.Slope = Exact(g, x, z, u, ref slope);
                    d = Walk.Density(e, tile, c, y);
                }
                if (c.Slope.L > RockRelief.GateLo) return Math.Min(-d - margin, TorGap(e, x, y, z, margin) - TorNear);
            }
            for (int q = 0; q < e.Count; q++)
            {
                var f = e.At(q);
                if (x >= f.MinX && x <= f.MaxX && z >= f.MinZ && z <= f.MaxZ)
                {
                    if (float.IsNaN(slope.Near.L))
                    {
                        slope.Near = Walk.SlopeAt(g, slope.X, slope.Z, s);
                        slope.Far = Walk.SlopeAt(g, slope.X + slope.Dx, slope.Z + slope.Dz, s);
                    }
                    var mid = Lie.Mix(slope.Near, slope.Far, slope.U < 1f ? (u - slope.U) / (1f - slope.U) : 0f);
                    float drift = SlopeDriftPerM * slope.L * Math.Min(u - slope.U, 1f - u);
                    var col = new Walk.Column { X = x, Z = z, H = h, Edited = true, Slope = new Lie(Math.Max(1f, Math.Min(slope.Near.L, slope.Far.L) - drift), mid.X, mid.Z) };
                    float flat = Walk.Density(e, tile, col, y);
                    col.Slope = new Lie(Math.Max(slope.Near.L, slope.Far.L) + drift, mid.X, mid.Z);
                    if (u > slope.U && u < 1f && Math.Max(flat, Walk.Density(e, tile, col, y)) + margin >= 0)
                    {
                        col.Slope = slope.Near = Walk.SlopeAt(g, x, z, s);
                        slope.U = u;
                    }
                    else col.Slope = mid;
                    return Math.Min(-Walk.Density(e, tile, col, y) - margin, TorGap(e, x, y, z, margin) - TorNear);
                }
            }
            return Math.Min(y - h - margin, TorGap(e, x, y, z, margin) - TorNear);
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
