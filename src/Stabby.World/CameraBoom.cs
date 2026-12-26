using System;

namespace Stabby.World
{
    public static class CameraBoom
    {
        public const float ObjectRadius = 0.35f, TubeRadius = Walk.Radius, SlopeDriftPerM = 0.5f, RockNear = 0.2f, EyeGap = 0.2f, BodySlack = 0.1f, NearPadM = 1f + FeatureEdit.FlankPadM;
        const float WallReachM = 8f, FloorReachM = 4f, RoofGap = 0.2f, RoomStepM = 0.1f, RoomSpanM = 1.5f;
        const int OpenRays = 6;
        public const int MaxSamples = 64;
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
                if (c.Slope.L > RockRelief.GateLo) return -d - margin;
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
                    return -Walk.Density(e, tile, col, y) - margin;
                }
            }
            return y - h - margin;
        }

        public static float Eye<TG, TC, TE, TO>(TG g, TC edits, TO o, float s, float px, float py, float pz, float bx, float by, float bz, float boom, float min, float margin, int samples)
            where TG : struct, IGroundHeight where TC : IEditCells<TE> where TE : struct, IEditList where TO : struct, IColumnTable
        {
            var tiles = new ReliefTiles();
            return Eye<TG, TC, TE, TO>(g, edits, o, ref tiles, s, px, py, pz, bx, by, bz, boom, min, margin, samples);
        }

        public static float Eye<TG, TC, TE, TO>(TG g, TC edits, TO o, ref ReliefTiles tiles, float s, float px, float py, float pz, float bx, float by, float bz, float boom, float min, float margin, int samples)
            where TG : struct, IGroundHeight where TC : IEditCells<TE> where TE : struct, IEditList where TO : struct, IColumnTable
        {
            float b = Clear<TG, TC, TE, TO>(g, edits, o, ref tiles, s, px, py, pz, bx, by, bz, boom, min, margin, samples);
            var path = new Path { Px = px, Py = py, Pz = pz, Bx = bx, By = by, Bz = bz, End = b, N = Math.Max(1, Math.Min(MaxSamples, (int)Math.Ceiling(b / boom * samples))) };
            path.Dt = b / path.N;
            if (new NearEdits<TE>(edits.Cell(px, pz), path, 1f).N == 0 && new NearEdits<TE>(edits.Cell(px + bx * b, pz + bz * b), path, 1f).N == 0) return b;
            Span<float> gap = stackalloc float[MaxSamples + 1];
            gap.Fill(float.MaxValue);
            Drawn<TG, TC, TE>(g, edits, NearField.NodeStep(0), false, ref path, gap);
            Drawn<TG, TC, TE>(g, edits, 0.5f * NearField.NodeStep(0), true, ref path, gap);
            int best = 0;
            for (int k = path.N; k >= 0; k--)
            {
                float t = k * path.Dt;
                if (t > path.End) continue;
                if (gap[k] >= EyeGap)
                {
                    if (k == path.N) return b;
                    float next = t + path.Dt > path.End ? -gap[k + 1] : gap[k + 1];
                    return t + path.Dt * Math.Max(0f, Math.Min(1f, (gap[k] - EyeGap) / (gap[k] - next)));
                }
                if (gap[k] > gap[best] || best * path.Dt > path.End) best = k;
            }
            return best * path.Dt;
        }

        struct Path
        {
            public float Px, Py, Pz, Bx, By, Bz, End, Dt;
            public int N;

            public bool Meets(float x0, float y0, float z0, float x1, float y1, float z1)
            {
                float a = 0, b = N * Dt;
                return Slab(Px, Bx, x0, x1, ref a, ref b) && Slab(Py, By, y0, y1, ref a, ref b) && Slab(Pz, Bz, z0, z1, ref a, ref b);
            }

            static bool Slab(float p, float d, float lo, float hi, ref float a, ref float b)
            {
                lo -= EyeGap; hi += EyeGap;
                if (Math.Abs(d) < 1e-6f) return p >= lo && p <= hi;
                float u = (lo - p) / d, v = (hi - p) / d;
                a = Math.Max(a, Math.Min(u, v));
                b = Math.Min(b, Math.Max(u, v));
                return a <= b;
            }
        }

        struct Stencil<TG> : IColumnField where TG : struct, IGroundHeight
        {
            public TG Ground;
            public int I, K;
            public float H10, H20, H01, H11, H21, H31, H02, H12, H22, H32, H13, H23;

            public float Height(int i, int k)
            {
                switch ((k - K) * 4 + i - I)
                {
                    case 1: return H10;
                    case 2: return H20;
                    case 4: return H01;
                    case 5: return H11;
                    case 6: return H21;
                    case 7: return H31;
                    case 8: return H02;
                    case 9: return H12;
                    case 10: return H22;
                    case 11: return H32;
                    case 13: return H13;
                    default: return H23;
                }
            }

            public float At(float x, float z) => Ground.HeightAt(x, z);
        }

        struct NearEdits<TE> : IEditList where TE : struct, IEditList
        {
            const int Most = 8;
            public TE Edits;
            public float StepM;
            public ulong Ids;
            public int N;

            public NearEdits(TE edits, Path path, float s)
            {
                Edits = edits;
                StepM = s;
                Ids = 0;
                N = 0;
                float pad = NearPadM;
                for (int q = 0; q < edits.Count; q++)
                {
                    var f = edits.At(q);
                    if (!path.Meets(f.MinX - pad, f.MinY - pad, f.MinZ - pad, f.MaxX + pad, f.MaxY + pad, f.MaxZ + pad)) continue;
                    if (N == Most || q > byte.MaxValue) { N = -1; break; }
                    Ids |= (ulong)q << 8 * N++;
                }
            }

            public int Count => N < 0 ? Edits.Count : N;
            public FeatureEdit At(int k) => Edits.At(N < 0 ? k : (int)(Ids >> 8 * k & byte.MaxValue)).AtStep(StepM);
        }

        struct Point
        {
            public float X, Y, Z;
            public static Point operator -(Point a, Point b) => new Point { X = a.X - b.X, Y = a.Y - b.Y, Z = a.Z - b.Z };
            public static Point operator +(Point a, Point b) => new Point { X = a.X + b.X, Y = a.Y + b.Y, Z = a.Z + b.Z };
            public static Point operator *(Point a, float s) => new Point { X = a.X * s, Y = a.Y * s, Z = a.Z * s };
            public static float Dot(Point a, Point b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
            public static Point Cross(Point a, Point b) => new Point { X = a.Y * b.Z - a.Z * b.Y, Y = a.Z * b.X - a.X * b.Z, Z = a.X * b.Y - a.Y * b.X };
        }

        ref struct Net<TG, TC, TE> where TG : struct, IGroundHeight where TC : IEditCells<TE> where TE : struct, IEditList
        {
            public TG Ground;
            public TC Edits;
            public Path Path;
            public float S;
            public int I0, J0, K0, Ni, Nj, CellX, CellZ;
            public Span<float> Nodes, Heights;
            public Span<Point> Points;
            public NearEdits<TE> Near;

            void Pick(float x, float z)
            {
                int cx = (int)Math.Floor(x / EditGrid.CellM), cz = (int)Math.Floor(z / EditGrid.CellM);
                if (cx == CellX && cz == CellZ) return;
                CellX = cx;
                CellZ = cz;
                Near = new NearEdits<TE>(Edits.Cell(x, z), Path, S);
            }

            float Height(int i, int k)
            {
                ref float h = ref Heights[(k + 1) * (Ni + 2) + i + 1];
                if (float.IsNaN(h)) h = Ground.HeightAt((I0 + i) * S, (K0 + k) * S);
                return h;
            }

            public bool Solid(int i, int j, int k)
            {
                ref float d = ref Nodes[(k * Nj + j) * Ni + i];
                if (float.IsNaN(d))
                {
                    float x = (I0 + i) * S, y = (J0 + j) * S, z = (K0 + k) * S;
                    Pick(x, z);
                    d = Features.Edit(Near, Features.Level(Height(i, k) - y, Features.Slope(Height(i + 1, k), Height(i - 1, k), Height(i, k + 1), Height(i, k - 1), S)), x, y, z);
                }
                return d > 0;
            }

            public Point Vertex(int i, int j, int k)
            {
                ref Point p = ref Points[(k * Nj + j) * Ni + i];
                if (!float.IsNaN(p.X)) return p;
                Pick((I0 + i + 0.5f) * S, (K0 + k + 0.5f) * S);
                var columns = new Stencil<TG>
                {
                    Ground = Ground, I = I0 + i - 1, K = K0 + k - 1, H10 = Height(i, k - 1), H20 = Height(i + 1, k - 1), H01 = Height(i - 1, k), H11 = Height(i, k), H21 = Height(i + 1, k), H31 = Height(i + 2, k),
                    H02 = Height(i - 1, k + 1), H12 = Height(i, k + 1), H22 = Height(i + 1, k + 1), H32 = Height(i + 2, k + 1), H13 = Height(i, k + 2), H23 = Height(i + 1, k + 2),
                };
                SurfaceNets.CrossingVertex(columns, Near, S, I0 + i, J0 + j, K0 + k, out p.X, out p.Y, out p.Z, out _, out _, out _);
                return p;
            }
        }

        static void Drawn<TG, TC, TE>(TG g, TC edits, float s, bool fine, ref Path path, Span<float> gap) where TG : struct, IGroundHeight where TC : IEditCells<TE> where TE : struct, IEditList
        {
            float len = path.N * path.Dt, ex = path.Px + path.Bx * len, ey = path.Py + path.By * len, ez = path.Pz + path.Bz * len;
            int i0 = Low(path.Px, ex, s), j0 = Low(path.Py, ey, s), k0 = Low(path.Pz, ez, s), ni = High(path.Px, ex, s) - i0, nj = High(path.Py, ey, s) - j0, nk = High(path.Pz, ez, s) - k0;
            Span<float> nodes = stackalloc float[ni * nj * nk], heights = stackalloc float[(ni + 2) * (nk + 2)];
            Span<Point> points = stackalloc Point[ni * nj * nk];
            nodes.Fill(float.NaN);
            heights.Fill(float.NaN);
            points.Fill(new Point { X = float.NaN });
            var net = new Net<TG, TC, TE> { Ground = g, Edits = edits, Path = path, S = s, I0 = i0, J0 = j0, K0 = k0, Ni = ni, Nj = nj, CellX = int.MinValue, Nodes = nodes, Heights = heights, Points = points };
            int tileX = int.MinValue, tileZ = 0;
            bool drawn = false;
            for (int k = 1; k < nk - 1; k++)
                for (int j = 1; j < nj - 1; j++)
                    for (int i = 1; i < ni - 1; i++)
                        for (int axis = 0; axis < 3; axis++)
                        {
                            int di = axis == 0 ? 1 : 0, dj = axis == 1 ? 1 : 0, dk = axis == 2 ? 1 : 0;
                            float x = (i0 + i) * s, y = (j0 + j) * s, z = (k0 + k) * s;
                            if (!path.Meets(x - (1 - di) * s, y - (1 - dj) * s, z - (1 - dk) * s, x + s, y + s, z + s)) continue;
                            int tx = (int)Math.Floor((x + 0.5f * di * s) / NearField.FineTileSize), tz = (int)Math.Floor((z + 0.5f * dk * s) / NearField.FineTileSize);
                            if (tx != tileX || tz != tileZ)
                            {
                                tileX = tx;
                                tileZ = tz;
                                drawn = Fine<TC, TE>(edits, tx, tz) == fine;
                            }
                            if (!drawn || net.Solid(i, j, k) == net.Solid(i + di, j + dj, k + dk)) continue;
                            int ui = 1 - di, uj = di, vj = dk, vk = 1 - dk;
                            Point b = net.Vertex(i - ui, j - uj, k), d = net.Vertex(i, j - vj, k - vk);
                            Triangle(net.Vertex(i - ui, j - uj - vj, k - vk), b, d, ref path, gap);
                            Triangle(net.Vertex(i, j, k), b, d, ref path, gap);
                        }
        }

        static int Low(float a, float b, float s) => (int)Math.Floor((Math.Min(a, b) - EyeGap) / s) - 1;

        static int High(float a, float b, float s) => (int)Math.Floor((Math.Max(a, b) + EyeGap) / s) + 3;

        static bool Fine<TC, TE>(TC edits, int tx, int tz) where TC : IEditCells<TE> where TE : struct, IEditList
        {
            float ts = NearField.FineTileSize, x0 = tx * ts, z0 = tz * ts;
            var e = edits.Cell(x0 + 0.5f * ts, z0 + 0.5f * ts);
            for (int q = 0; q < e.Count; q++) if (e.At(q).FineIn(x0, z0, x0 + ts, z0 + ts)) return true;
            return false;
        }

        static void Triangle(Point a, Point b, Point c, ref Path path, Span<float> gap)
        {
            Point o = new Point { X = path.Px, Y = path.Py, Z = path.Pz }, dir = new Point { X = path.Bx, Y = path.By, Z = path.Bz }, ab = b - a, ac = c - a;
            Point p = Point.Cross(dir, ac), r = Point.Cross(o - a, ab);
            float det = Point.Dot(ab, p);
            if (Math.Abs(det) > 1e-9f)
            {
                float u = Point.Dot(o - a, p) / det, v = Point.Dot(dir, r) / det, t = Point.Dot(ac, r) / det;
                if (u >= 0 && v >= 0 && u + v <= 1 && t >= 0) path.End = Math.Min(path.End, t);
            }
            for (int k = 0; k <= path.N; k++) gap[k] = Math.Min(gap[k], Distance(o + dir * (k * path.Dt), a, ab, ac));
        }

        static float Distance(Point p, Point a, Point ab, Point ac)
        {
            Point ap = p - a;
            float d1 = Point.Dot(ab, ap), d2 = Point.Dot(ac, ap), l = Point.Dot(ab, ab), m = Point.Dot(ab, ac), n = Point.Dot(ac, ac), det = l * n - m * m;
            float u = det > 0 ? (n * d1 - m * d2) / det : -1f, v = det > 0 ? (l * d2 - m * d1) / det : -1f;
            if (u >= 0 && v >= 0 && u + v <= 1) return Length(ap - ab * u - ac * v);
            Point bp = ap - ab, bc = ac - ab;
            float best = Length(ap - ab * Share(d1, l));
            best = Math.Min(best, Length(ap - ac * Share(d2, n)));
            return Math.Min(best, Length(bp - bc * Share(Point.Dot(bc, bp), Point.Dot(bc, bc))));
        }

        static float Share(float d, float l) => l > 0 ? Math.Max(0f, Math.Min(1f, d / l)) : 0f;

        static float Length(Point p) => (float)Math.Sqrt(Point.Dot(p, p));

        public static float Lift<TO>(TO o, float x, float y, float z, float lift, float by, float least) where TO : struct, IColumnTable
            => Room(o, x, y + lift, z, out float roof) ? Math.Max(0f, Math.Min(lift, roof - RoofGap - y - Math.Max(0f, by) * least)) : lift;

        public static float Inside<TO>(TO o, float px, float py, float pz, float bx, float by, float bz, float b, float margin) where TO : struct, IColumnTable
        {
            bool home = Room(o, px, py, pz, out float roof);
            if (home)
            {
                if (by > 0f) b = Math.Max(0f, Math.Min(b, (roof - RoofGap - py) / by));
                int n = (int)Math.Ceiling(b / RoomStepM);
                for (int k = 1; k <= n; k++)
                {
                    float t = b * k / n, y = py + by * t;
                    if (!(Obstacles.Top(o, px + bx * t, pz + bz * t, ObjectRadius, y - margin, y + margin) > float.NegativeInfinity)) continue;
                    b = b * (k - 1) / n;
                    break;
                }
            }
            float end = b + ObjectRadius, lo = 0f, hi = Math.Min(end, RoomSpanM);
            while (Same(hi))
            {
                if (hi >= end) return b;
                lo = hi;
                hi = Math.Min(end, hi + RoomSpanM);
            }
            for (int k = 0; k < 6; k++)
            {
                float mid = 0.5f * (lo + hi);
                if (Same(mid)) lo = mid;
                else hi = mid;
            }
            return Math.Max(0f, lo - ObjectRadius);

            bool Same(float t) => Room(o, px + bx * t, py, pz + bz * t, out float over) == home && !(home && by > 0f && py + by * Math.Min(t, b) > over - RoofGap);
        }

        static bool Room<TO>(TO o, float x, float y, float z, out float roof) where TO : struct, IColumnTable
        {
            roof = float.NegativeInfinity;
            var floor = new Floors { X = x, Y = y, Z = z, Best = float.NegativeInfinity };
            Obstacles.Near(o, x, z, ObjectRadius, ref floor, default);
            if (floor.Best < y - FloorReachM) return false;
            Span<float> tops = stackalloc float[2 * Walls.Rays];
            tops.Slice(0, Walls.Rays).Fill(float.NegativeInfinity);
            tops.Slice(Walls.Rays).Fill(float.PositiveInfinity);
            var under = new Lowest { X = x, Z = z, Top = floor.Best, Best = floor.Best };
            Obstacles.Near(o, x, z, ObjectRadius, ref under, default);
            var walls = new Walls { X = x, Z = z, Floor = floor.Best, Head = Math.Min(under.Best + Walk.Height, y) };
            Obstacles.Near(o, x, z, WallReachM, ref walls, tops);
            int open = 0;
            for (int i = 0; i < Walls.Rays; i++)
            {
                if (tops[i] == float.NegativeInfinity) open++;
                for (int k = i; k > 0 && tops[k] < tops[k - 1]; k--) (tops[k - 1], tops[k]) = (tops[k], tops[k - 1]);
            }
            if (open > OpenRays) return false;
            roof = tops[open + (Walls.Rays - open) / 8];
            return true;
        }

        struct Floors : IColumnVisitor
        {
            public float X, Y, Z, Best;

            public void Visit(in ObjectColumn c, Span<float> _)
            {
                float dx = c.X - X, dz = c.Z - Z, reach = ObjectRadius + c.R;
                if (c.Top <= Y && c.Top > Best && dx * dx + dz * dz < reach * reach) Best = c.Top;
            }
        }

        struct Lowest : IColumnVisitor
        {
            public float X, Z, Top, Best;

            public void Visit(in ObjectColumn c, Span<float> _)
            {
                float dx = c.X - X, dz = c.Z - Z, reach = ObjectRadius + c.R;
                if (c.Top < Best && c.Top >= Top - Walk.StepUp && dx * dx + dz * dz < reach * reach) Best = c.Top;
            }
        }

        struct Walls : IColumnVisitor
        {
            public const int Rays = 16;
            const float TurnC = 0.92387953f, TurnS = 0.38268343f;
            public float X, Z, Floor, Head;

            public void Visit(in ObjectColumn c, Span<float> tops)
            {
                float dx = c.X - X, dz = c.Z - Z, reach = WallReachM + c.R;
                if (c.Top < Head || c.Bottom > Floor || dx * dx + dz * dz > reach * reach) return;
                for (int k = 0; k < Rays; k++)
                {
                    if (dx > 0f && Math.Abs(dz) < c.R && dx - c.R < tops[Rays + k]) (tops[k], tops[Rays + k]) = (c.Top, dx - c.R);
                    (dx, dz) = (dx * TurnC - dz * TurnS, dx * TurnS + dz * TurnC);
                }
            }
        }

        public static bool HidesBody(bool hidden, float x, float y, float z, float radius, float height, float near)
        {
            float dy = y - Math.Max(radius, Math.Min(height - radius, y));
            return (float)Math.Sqrt(x * x + dy * dy + z * z) - radius < near + (hidden ? BodySlack : 0f);
        }
    }
}
