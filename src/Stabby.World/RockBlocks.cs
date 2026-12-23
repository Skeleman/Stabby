using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public partial struct FeatureEdit
    {
        public const int BlockMost = 8, BlockOffsetMost = 127;
        public const float FloatMarginM = 3f, BlockRoughM = 3.1f;

        public static void FloatBox(in FeatureEdit br, float sm, out float x0, out float z0, out float x1, out float z1)
        {
            x0 = (float)Math.Floor(br.MinX - FloatMarginM);
            z0 = (float)Math.Floor(br.MinZ - FloatMarginM);
            x1 = x0 + ((int)((br.MaxX - br.MinX + 2 * FloatMarginM) / sm) + 1) * sm;
            z1 = z0 + ((int)((br.MaxZ - br.MinZ + 2 * FloatMarginM) / sm) + 1) * sm;
        }

        public static bool Floats(TerrainDetail detail, List<FeatureEdit> near, in FeatureEdit br, float sm, out float fx, out float fy, out float fz) => Floats(detail, near, br, sm, out fx, out fy, out fz, out _, out _, out _, out _);

        public static bool Floats(TerrainDetail detail, List<FeatureEdit> near, in FeatureEdit br, float sm, out float fx, out float fy, out float fz, out float tx, out float ty, out float tz, out int nodes)
        {
            tx = ty = tz = 0f;
            nodes = 0;
            float m = FloatMarginM, x0 = (float)Math.Floor(br.MinX - m), y0 = (float)Math.Floor((br.Ay - m) / sm) * sm, z0 = (float)Math.Floor(br.MinZ - m);
            int nx = (int)((br.MaxX - br.MinX + 2 * m) / sm) + 1, ny = (int)((br.By + m - y0) / sm) + 1, nz = (int)((br.MaxZ - br.MinZ + 2 * m) / sm) + 1;
            float x1 = x0 + nx * sm, z1 = z0 + nz * sm;
            var meshed = new List<FeatureEdit>();
            foreach (var q in near) if (q.MeshedIn(sm, x0, z0, x1, z1)) meshed.Add(q.AtStep(sm));
            var list = new EditArray { Items = meshed.ToArray() };
            var solid = new bool[nx * ny * nz];
            for (int k = 0; k < nz; k++)
                for (int i = 0; i < nx; i++)
                {
                    float x = x0 + i * sm, z = z0 + k * sm, g = detail.Sample(x, z);
                    for (int j = 0; j < ny; j++) solid[(k * ny + j) * nx + i] = Features.Edit(list, g - (y0 + j * sm), x, y0 + j * sm, z, true) > 0;
                }
            var seen = new bool[solid.Length];
            var stack = new Stack<int>();
            for (int c = 0; c < solid.Length; c++)
            {
                int i = c % nx, j = c / nx % ny, k = c / nx / ny;
                if (solid[c] && (i == 0 || j == 0 || k == 0 || i == nx - 1 || j == ny - 1 || k == nz - 1)) { seen[c] = true; stack.Push(c); }
            }
            int il = nx, jl = ny, kl = nz, ih = -1, jh = -1, kh = -1;
            bool piece = false;
            int count = 0;
            void Spread()
            {
                while (stack.Count > 0)
                {
                    int c = stack.Pop(), i = c % nx, j = c / nx % ny, k = c / nx / ny;
                    if (piece) (il, jl, kl, ih, jh, kh) = (Math.Min(il, i), Math.Min(jl, j), Math.Min(kl, k), Math.Max(ih, i), Math.Max(jh, j), Math.Max(kh, k));
                    for (int d = 0; d < 6; d++)
                    {
                        int ii = i + (d == 0 ? -1 : d == 1 ? 1 : 0), jj = j + (d == 2 ? -1 : d == 3 ? 1 : 0), kk = k + (d == 4 ? -1 : d == 5 ? 1 : 0);
                        if (ii < 0 || jj < 0 || kk < 0 || ii >= nx || jj >= ny || kk >= nz) continue;
                        int o = (kk * ny + jj) * nx + ii;
                        if (solid[o] && !seen[o]) { seen[o] = true; stack.Push(o); }
                    }
                    if (piece) count++;
                }
            }
            Spread();
            for (int c = 0; c < solid.Length; c++)
                if (solid[c] && !seen[c])
                {
                    piece = true;
                    seen[c] = true;
                    stack.Push(c);
                    Spread();
                    fx = x0 + il * sm;
                    fy = y0 + jl * sm;
                    fz = z0 + kl * sm;
                    tx = x0 + ih * sm;
                    ty = y0 + jh * sm;
                    tz = z0 + kh * sm;
                    nodes = count;
                    return true;
                }
            fx = fy = fz = 0f;
            return false;
        }

        static int OctByte(float v) => Math.Max(0, Math.Min(255, (int)Math.Round((v * 0.5f + 0.5f) * 255f)));

        static float OctUnit(int b) => b / 255f * 2f - 1f;

        static float Sign1(float v) => v < 0f ? -1f : 1f;

        public static int OctCode(float x, float y, float z)
        {
            float l = Math.Abs(x) + Math.Abs(y) + Math.Abs(z), u = x / l, v = z / l;
            if (y < 0f)
            {
                float a = (1f - Math.Abs(v)) * Sign1(u), b = (1f - Math.Abs(u)) * Sign1(v);
                u = a;
                v = b;
            }
            return OctByte(u) | OctByte(v) << 8;
        }

        public static void OctNormal(int code, out float x, out float y, out float z)
        {
            float u = OctUnit(code & 255), v = OctUnit(code >> 8 & 255);
            y = 1f - Math.Abs(u) - Math.Abs(v);
            if (y < 0f)
            {
                float a = (1f - Math.Abs(v)) * Sign1(u), b = (1f - Math.Abs(u)) * Sign1(v);
                u = a;
                v = b;
            }
            float l = (float)Math.Sqrt(u * u + y * y + v * v);
            x = u / l;
            y /= l;
            z = v / l;
        }

        public const int BlockCurved = 16, SheetPlanes = 6;
        const float CurveSteps = 8000f, SheetUneven = 0.15f;

        public int BlockPlanes => (int)N & BlockCurved - 1;

        public bool Curved => Shape == Block && (int)N >= BlockCurved;

        public void SetCurve(float uu, float uv, float vv, float arch)
        {
            ulong all = Curve(uu) | Curve(uv) << 12 | Curve(vv) << 24 | Curve(arch) << 36;
            TopHi = TopHi & 0xFFFFFFFFUL | (all & 0xFFFFFFFFUL) << 32;
            BackLo = BackLo & 0xFFFFFFFFFFFFUL | all >> 32 << 48;
            N = SheetPlanes + BlockCurved;
        }

        static ulong Curve(float v) => (ulong)(Math.Max(-2047, Math.Min(2047, (int)Math.Round(v * CurveSteps))) + 2048);

        float CurveAt(int k) => ((int)((TopHi >> 32 | BackLo >> 48 << 32) >> 12 * k & 4095UL) - 2048) / CurveSteps;

        public static void Along(float nx, float nz, out float ax, out float az)
        {
            float l = Math.Max(1e-4f, (float)Math.Sqrt(nx * nx + nz * nz));
            ax = -nz / l;
            az = nx / l;
        }

        public int BlockCode(int k) => (int)((k < 4 ? TopLo >> (16 * k) : TopHi >> (16 * (k - 4))) & 0xFFFF);

        public float BlockOffset(int k) => (sbyte)(byte)(BackLo >> (8 * k) & 255) * S;

        public void SetBlockPlane(int k, int code, int offset)
        {
            if (k < 4) TopLo = TopLo & ~(0xFFFFUL << (16 * k)) | (ulong)code << (16 * k);
            else TopHi = TopHi & ~(0xFFFFUL << (16 * (k - 4))) | (ulong)code << (16 * (k - 4));
            BackLo = BackLo & ~(255UL << (8 * k)) | (ulong)(byte)(sbyte)offset << (8 * k);
        }

        public float BlockSdf(float x, float y, float z)
        {
            float px = x - P, py = y - T, pz = z - D, most = float.MinValue, sum = 0f;
            bool curved = Curved;
            float u = 0f;
            for (int k = 0; k < BlockPlanes; k++)
            {
                OctNormal(BlockCode(k), out float nx, out float ny, out float nz);
                float q = nx * px + ny * py + nz * pz - BlockOffset(k) + F;
                if (curved && k == 0)
                {
                    Along(-nx, -nz, out float ax, out float az);
                    u = ax * px + az * pz;
                    float v = az * ny * px + (ax * nz - az * nx) * py - ax * ny * pz;
                    q += CurveAt(0) * u * u + CurveAt(1) * u * v + CurveAt(2) * v * v;
                }
                else if (curved && k == 1) q += CurveAt(3) * u * u;
                if (curved && k != 0 && k != 2) q += SheetUneven * BlockOffset(k) * (1f + Value((uint)Above ^ (uint)k, 3f * x / BlockOffset(k), 3f * y / BlockOffset(k), 3f * z / BlockOffset(k)));
                most = Math.Max(most, q);
                if (q > 0f) sum += q * q;
            }
            float d = (sum > 0f ? (float)Math.Sqrt(sum) : most) - F;
            return Bed > 0f && d < 1f && d > -1f ? d + Bed * BlockRough((uint)Above, x, y, z) : d;
        }

        static float BlockRough(uint key, float x, float y, float z) => 1.4f * Value(key, x / BlockRoughM, y / BlockRoughM, z / BlockRoughM) + 0.6f * Value(key ^ 0x7137449Bu, 2.7f * x / BlockRoughM, 2.7f * y / BlockRoughM, 2.7f * z / BlockRoughM) - 1f;

        bool BlockReach(float x, float y, float z, out float dist)
        {
            float s = BlockSdf(x, y, z);
            dist = Kind == Add ? R + s : s + R - 1.25f * R * Blend;
            return s < R;
        }
    }

    public static partial class RockSlabs
    {
        public const float BlockLipM = 40f, BlockFlat = 0.5f, BlockTopShare = 0.5f, BlockCornerShare = 0.9f, BlockCornerM = 12f, BlockCornerInM = 1f, BlockDownShare = 0.45f, BlockDownFade = 0.7f, BlockWetShare = 0.7f, BlockWetM = 3f;
        public const float BlockSmall = 0.08f, BlockBig = 0.52f, BlockLeanSpread = 0.21f, BlockShiftShare = 0.25f, BlockSkinM = 1f, BlockSinkShare = 0.2f, BlockWearShare = 0.4f, BlockInsideShare = 0.25f, BlockLipShare = 2f, BlockAspect = 2.5f, BlockBreak = 3f, BlockCutLo = 0.2f, BlockCutHi = 0.4f, BlockTouchShare = 0.2f, BlockWalkM = 300f, BlockTiltDeg = 8f, BlockStandShare = 1.5f, FaceEpsM = 0.01f, BlockSeated = 2, BlockSliver = 5f, BlockIdleM = 12f, BlockAlong = 0.7f, BlockSide = 0.3f, BlockScreeM = 1f, BlockThinM = 0.3f;
        public const float BlockSiteLo = 0.3f, BlockSiteHi = 0.9f, BlockTangentM = 6f, BlockStepM = 0.5f, BlockRollShare = 1f, BlockFootClearM = 1f;
        public const float BlockCapM = 2f, BlockLoose = 2f;
        public const float BlockSteepRun = 1f, BlockFaceShare = 0.6f, BlockFaceLo = 0.2f, BlockFaceHi = 0.8f, BlockFaceSmall = 0.5f, BlockFaceGapLo = 3f, BlockFaceGapHi = 8f, BlockDaylight = 3f, BlockDaylightLo = 0.2f, BlockSoftLo = 0.25f, BlockSoftHi = 2f;
        public const int BlockCascade = 4, BlockAcross = 6;
        const ulong BlockFaceKey = 0x9E3779B97F4A7C15UL;

        struct Plane { public float X, Y, Z, O; }

        sealed class Poly
        {
            public readonly Plane[] P = new Plane[FeatureEdit.BlockMost + 1];
            public int N;
            public float Cx, Cy, Cz;

            public void Add(float nx, float ny, float nz, float px, float py, float pz)
            {
                float l = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
                nx /= l;
                ny /= l;
                nz /= l;
                P[N++] = new Plane { X = nx, Y = ny, Z = nz, O = nx * (px - Cx) + ny * (py - Cy) + nz * (pz - Cz) };
            }

            public void Raw(float nx, float ny, float nz, float o) => P[N++] = new Plane { X = nx, Y = ny, Z = nz, O = o };

            public Poly Copy()
            {
                var c = new Poly { N = N, Cx = Cx, Cy = Cy, Cz = Cz };
                Array.Copy(P, c.P, N);
                return c;
            }
        }

        static int Corners(Plane[] p, int n, float[] vx, float[] vy, float[] vz)
        {
            int m = 0;
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                    for (int k = j + 1; k < n; k++)
                    {
                        Plane a = p[i], b = p[j], c = p[k];
                        float bcx = b.Y * c.Z - b.Z * c.Y, bcy = b.Z * c.X - b.X * c.Z, bcz = b.X * c.Y - b.Y * c.X;
                        float det = a.X * bcx + a.Y * bcy + a.Z * bcz;
                        if (Math.Abs(det) < 1e-4f) continue;
                        float cax = c.Y * a.Z - c.Z * a.Y, cay = c.Z * a.X - c.X * a.Z, caz = c.X * a.Y - c.Y * a.X;
                        float abx = a.Y * b.Z - a.Z * b.Y, aby = a.Z * b.X - a.X * b.Z, abz = a.X * b.Y - a.Y * b.X;
                        float x = (a.O * bcx + b.O * cax + c.O * abx) / det, y = (a.O * bcy + b.O * cay + c.O * aby) / det, z = (a.O * bcz + b.O * caz + c.O * abz) / det;
                        bool inside = true;
                        for (int q = 0; q < n && inside; q++) inside = p[q].X * x + p[q].Y * y + p[q].Z * z - p[q].O <= 1e-3f;
                        if (!inside) continue;
                        vx[m] = x;
                        vy[m] = y;
                        vz[m] = z;
                        m++;
                    }
            return m;
        }

        const int CornerMost = 56;

        static int Trim(Poly p, float[] vx, float[] vy, float[] vz)
        {
            int m = Corners(p.P, p.N, vx, vy, vz), n = 0;
            for (int k = 0; k < p.N; k++)
            {
                int on = 0;
                for (int v = 0; v < m && on < 3; v++)
                    if (p.P[k].X * vx[v] + p.P[k].Y * vy[v] + p.P[k].Z * vz[v] - p.P[k].O > -1e-3f) on++;
                if (on >= 3) p.P[n++] = p.P[k];
            }
            p.N = n;
            return m;
        }

        static bool Emit(Poly poly, int kind, float round, float loose, out FeatureEdit e)
        {
            e = default;
            int n = poly.N;
            var q = new Plane[n];
            var codes = new int[n];
            for (int k = 0; k < n; k++)
            {
                var s = poly.P[k];
                codes[k] = FeatureEdit.OctCode(s.X, s.Y, s.Z);
                FeatureEdit.OctNormal(codes[k], out q[k].X, out q[k].Y, out q[k].Z);
                q[k].O = s.O;
            }
            float[] vx = new float[CornerMost], vy = new float[CornerMost], vz = new float[CornerMost];
            int m = Corners(q, n, vx, vy, vz);
            if (m < 4) return false;
            Box(vx, vy, vz, m, out float x0, out float y0, out float z0, out float x1, out float y1, out float z1);
            float mx = 0.5f * (x0 + x1), my = 0.5f * (y0 + y1), mz = 0.5f * (z0 + z1), most = 0f;
            for (int k = 0; k < n; k++)
            {
                q[k].O -= q[k].X * mx + q[k].Y * my + q[k].Z * mz;
                most = Math.Max(most, Math.Abs(q[k].O));
            }
            if (!(most > 0f)) return false;
            float scale = most / FeatureEdit.BlockOffsetMost;
            var offs = new int[n];
            for (int k = 0; k < n; k++)
            {
                offs[k] = Math.Max(-FeatureEdit.BlockOffsetMost, Math.Min(FeatureEdit.BlockOffsetMost, (int)Math.Round(q[k].O / scale)));
                q[k].O = offs[k] * scale;
            }
            m = Corners(q, n, vx, vy, vz);
            if (m < 4) return false;
            Box(vx, vy, vz, m, out x0, out y0, out z0, out x1, out y1, out z1);
            float thin = float.MaxValue;
            for (int k = 0; k < n; k++)
            {
                float lo = float.MaxValue, hi = float.MinValue;
                for (int v = 0; v < m; v++)
                {
                    float d = q[k].X * vx[v] + q[k].Y * vy[v] + q[k].Z * vz[v];
                    lo = Math.Min(lo, d);
                    hi = Math.Max(hi, d);
                }
                thin = Math.Min(thin, hi - lo);
            }
            float span = 0f;
            for (int u = 0; u < m; u++)
                for (int v = u + 1; v < m; v++) span = Math.Max(span, (vx[u] - vx[v]) * (vx[u] - vx[v]) + (vy[u] - vy[v]) * (vy[u] - vy[v]) + (vz[u] - vz[v]) * (vz[u] - vz[v]));
            if (thin < BlockThinM || (float)Math.Sqrt(span) > BlockSliver * thin) return false;
            if (Math.Max(x1 - x0, Math.Max(y1 - y0, z1 - z0)) > BlockLoose * loose)
            {
                Fallbacks.Add(Fallbacks.BlocksLoose, 1);
                return false;
            }
            float cx = poly.Cx + mx, cy = poly.Cy + my, cz = poly.Cz + mz;
            e = new FeatureEdit { Kind = kind, Shape = FeatureEdit.Block, R = 0.5f, P = cx, T = cy, D = cz, S = scale, N = n, F = round * thin, W = thin, H = thin, Ax = cx + x0, Ay = cy + y0, Az = cz + z0, Bx = cx + x1, By = cy + y1, Bz = cz + z1 };
            for (int k = 0; k < n; k++) e.SetBlockPlane(k, codes[k], offs[k]);
            return true;
        }

        static bool Scar(Poly poly, float round, float size, out FeatureEdit e)
        {
            if (!Emit(poly, FeatureEdit.Carve, BlockInsideShare * round, size + BlockCapM, out e)) return false;
            e.R += BlockLipShare * round * e.W;
            e.Coarse = size;
            return true;
        }

        static void Box(float[] vx, float[] vy, float[] vz, int m, out float x0, out float y0, out float z0, out float x1, out float y1, out float z1)
        {
            x0 = y0 = z0 = float.MaxValue;
            x1 = y1 = z1 = float.MinValue;
            for (int v = 0; v < m; v++)
            {
                x0 = Math.Min(x0, vx[v]); x1 = Math.Max(x1, vx[v]);
                y0 = Math.Min(y0, vy[v]); y1 = Math.Max(y1, vy[v]);
                z0 = Math.Min(z0, vz[v]); z1 = Math.Max(z1, vz[v]);
            }
        }

        public static bool Gentle(TerrainDetail d, float x, float z, float half, float repose)
        {
            Slope(d, x, z, Math.Max(1f, half), out float gx, out float gz);
            return gx * gx + gz * gz <= repose * repose;
        }

        public const int RestOk = 0, RestStands = 1, RestSteep = 2, RestHovers = 3;

        public static int Rests(TerrainDetail d, in FeatureEdit b, float repose)
        {
            int n = b.BlockPlanes;
            var q = new Plane[n];
            for (int k = 0; k < n; k++)
            {
                FeatureEdit.OctNormal(b.BlockCode(k), out q[k].X, out q[k].Y, out q[k].Z);
                q[k].O = b.BlockOffset(k);
            }
            float[] vx = new float[CornerMost], vy = new float[CornerMost], vz = new float[CornerMost];
            int m = Corners(q, n, vx, vy, vz);
            float wx = b.Bx - b.Ax, wz = b.Bz - b.Az;
            if (b.By - b.Ay > BlockStandShare * Math.Max(wx, wz)) return RestStands;
            if (!Gentle(d, 0.5f * (b.Ax + b.Bx), 0.5f * (b.Az + b.Bz), 0.5f * Math.Max(wx, wz), repose)) return RestSteep;
            int seated = 0;
            for (int v = 0; v < m; v++) if (b.T + vy[v] < d.Sample(b.P + vx[v], b.D + vz[v]) - b.F) seated++;
            return seated >= BlockSeated ? RestOk : RestHovers;
        }

        public static void Shape(in FeatureEdit b, TerrainDetail ground, out float thin, out float span, out float low, out float high, out float rise)
        {
            int n = b.BlockPlanes;
            var q = new Plane[n];
            for (int k = 0; k < n; k++)
            {
                FeatureEdit.OctNormal(b.BlockCode(k), out q[k].X, out q[k].Y, out q[k].Z);
                q[k].O = b.BlockOffset(k);
            }
            float[] vx = new float[CornerMost], vy = new float[CornerMost], vz = new float[CornerMost];
            int m = Corners(q, n, vx, vy, vz);
            thin = float.MaxValue;
            span = 0f;
            low = float.MaxValue;
            high = float.MinValue;
            rise = float.MinValue;
            for (int k = 0; k < n; k++)
            {
                float lo = float.MaxValue, hi = float.MinValue;
                for (int v = 0; v < m; v++)
                {
                    float d = q[k].X * vx[v] + q[k].Y * vy[v] + q[k].Z * vz[v];
                    lo = Math.Min(lo, d);
                    hi = Math.Max(hi, d);
                }
                thin = Math.Min(thin, hi - lo);
            }
            for (int u = 0; u < m; u++)
            {
                low = Math.Min(low, b.T + vy[u]);
                high = Math.Max(high, b.T + vy[u]);
                rise = Math.Max(rise, b.T + vy[u] - ground.Sample(b.P + vx[u], b.D + vz[u]));
                for (int v = u + 1; v < m; v++) span = Math.Max(span, (vx[u] - vx[v]) * (vx[u] - vx[v]) + (vy[u] - vy[v]) * (vy[u] - vy[v]) + (vz[u] - vz[v]) * (vz[u] - vz[v]));
            }
            span = (float)Math.Sqrt(span);
        }


        static void Turn(ref float x, ref float z, float deg)
        {
            float t = FMath.Radians(deg), c = FMath.Cos(t), s = FMath.Sin(t), nx = x * c - z * s;
            z = z * c + x * s;
            x = nx;
        }

        static float Draw(float spacing, ref Rng r) => Draw(spacing, BlockSmall, ref r);

        static float Draw(float spacing, float small, ref Rng r)
        {
            float u = r.NextFloat();
            return spacing * (small + BlockBig * u * u * u);
        }

        sealed class Site
        {
            public TerrainDetail Detail;
            public float Px, Pz, Hx, Hz, Tx, Tz, Lip, LipY, Run, Foot;

            public float Height(float s, float t) => Detail.Sample(Px + s * Hx + t * Tx, Pz + s * Hz + t * Tz);

            public float FaceAt(float y)
            {
                for (float s = -Lip; s <= Run; s += BlockStepM)
                    if (Height(s, 0f) < y) return s;
                return Run;
            }
        }

        static void Steep(in JointSet j, float spread, float hx, float hz, float sign, ref Rng r, out float nx, out float ny, out float nz)
        {
            float mx = -j.Z, mz = j.X, lean = j.Lean;
            if ((mx * hx + mz * hz) * sign < 0f) { mx = -mx; mz = -mz; lean = -lean; }
            float along = Math.Abs(mx * hx + mz * hz);
            if (along < BlockAlong)
            {
                float pull = 2f * (BlockAlong - along);
                mx += pull * hx * sign;
                mz += pull * hz * sign;
                float l = (float)Math.Sqrt(mx * mx + mz * mz);
                mx /= l;
                mz /= l;
            }
            Turn(ref mx, ref mz, spread * Stabby.World.Joints.StrikeSpreadDeg * r.Range(-1f, 1f));
            nx = mx;
            ny = lean + spread * BlockLeanSpread * r.Range(-1f, 1f);
            nz = mz;
        }

        static void Bed(in JointSet j, float spread, ref Rng r, out float nx, out float ny, out float nz)
        {
            nx = j.SlopeX + spread * BlockLeanSpread * r.Range(-1f, 1f);
            ny = -1f;
            nz = j.SlopeZ + spread * BlockLeanSpread * r.Range(-1f, 1f);
        }

        static float Reach(float a, float b, float spread) => 0.5f * b + BlockShiftShare * spread * b + 0.5f * a + 1f;

        static float Shift(float dim, float spread, ref Rng r) => BlockShiftShare * spread * dim * r.Range(-1f, 1f);

        static void Front(Poly poly, Site s, float sTop, float sBot, float top, float bottom, float half, bool cap)
        {
            float c = top - bottom, run = Math.Max(0f, sBot - sTop), l = (float)Math.Sqrt(c * c + run * run);
            float nx = s.Hx * c / l, ny = run / l, nz = s.Hz * c / l, most = float.MinValue;
            for (float a = sTop - BlockStepM * 4f; a <= sBot + 2f; a += BlockStepM)
                for (int k = -BlockAcross; k <= BlockAcross; k++)
                {
                    float t = k * half / BlockAcross, h = s.Height(a, t);
                    if (h < bottom) continue;
                    float x = s.Px + a * s.Hx + t * s.Tx, z = s.Pz + a * s.Hz + t * s.Tz, y = Math.Min(h, top);
                    most = Math.Max(most, nx * (x - poly.Cx) + ny * (y - poly.Cy) + nz * (z - poly.Cz));
                }
            if (most == float.MinValue) most = nx * (s.Px + sTop * s.Hx - poly.Cx) + ny * (top - poly.Cy) + nz * (s.Pz + sTop * s.Hz - poly.Cz);
            poly.Raw(nx, ny, nz, most + BlockSkinM);
            if (cap) poly.Raw(s.Hx, 0f, s.Hz, s.Hx * (s.Px - poly.Cx) + s.Hz * (s.Pz - poly.Cz) + sBot + BlockCapM);
        }

        static void Top(Poly poly, Site s, float sBack, float sTop, float half)
        {
            float mid = 0.5f * (sBack + sTop), gx = (s.Height(mid - 1f, 0f) - s.Height(mid + 1f, 0f)) * 0.5f, gt = (s.Height(mid, half) - s.Height(mid, -half)) / Math.Max(1f, 2f * half);
            float nx = gx * s.Hx - gt * s.Tx, nz = gx * s.Hz - gt * s.Tz, ny = 1f, l = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz), most = float.MinValue;
            nx /= l;
            ny /= l;
            nz /= l;
            for (float a = sBack - 1f; a <= sTop + 2f; a += BlockStepM)
                for (int k = -BlockAcross; k <= BlockAcross; k++)
                {
                    float t = k * half / BlockAcross, x = s.Px + a * s.Hx + t * s.Tx, z = s.Pz + a * s.Hz + t * s.Tz, y = s.Height(a, t);
                    most = Math.Max(most, nx * (x - poly.Cx) + ny * (y - poly.Cy) + nz * (z - poly.Cz));
                }
            poly.Raw(nx, ny, nz, most + BlockSkinM);
        }

        static List<List<FeatureEdit>> BlockWall(GeneratedWorld w, TerrainDetail detail, RockMass mass, Joints sets, Wall face, float weathering, ulong key)
        {
            var r = new Rng(key);
            ulong site = 0;
            int last = face.X.Length - 1, mid = CellAt(w, face.X[last / 2], face.Z[last / 2]);
            float fwx = face.X[last] - face.X[0], fwz = face.Z[last] - face.Z[0], fwl = (float)Math.Sqrt(fwx * fwx + fwz * fwz);
            if (mid < 0 || !(fwl > 0f)) return null;
            var frame = new Frame { Mass = mass, Sets = sets, Body = mass.Blocks.Parent(mass.Block(mid)), Wx = fwx / fwl, Wz = fwz / fwl };
            float y0 = detail.Sample(face.X[last / 2], face.Z[last / 2]);
            frame.At(mid, y0, out var faceSet, out var endSet, out var bedSet);
            float hardRef = mass.Hardness(mid, y0), wide = Wide(mass, mid), wear = BlockWearShare * weathering / (1f + weathering);
            float aM = faceSet.SpacingM * wide, bM = endSet.SpacingM * wide, cM = (bedSet.SpacingM > 0f ? bedSet.SpacingM : faceSet.SpacingM) * wide;
            float spread = Math.Max(faceSet.Spread, Math.Max(endSet.Spread, bedSet.Spread));
            var along = new float[face.X.Length];
            for (int k = 1; k <= last; k++)
            {
                float dx = face.X[k] - face.X[k - 1], dz = face.Z[k] - face.Z[k - 1];
                along[k] = along[k - 1] + (float)Math.Sqrt(dx * dx + dz * dz);
            }
            float total = along[last];
            void Pos(float at, out float x, out float z)
            {
                at = Math.Max(0f, Math.Min(total, at));
                int k = Array.BinarySearch(along, at);
                if (k < 0) k = ~k;
                k = Math.Max(1, Math.Min(last, k));
                float span = along[k] - along[k - 1], u = span > 0f ? (at - along[k - 1]) / span : 0f;
                x = face.X[k - 1] + u * (face.X[k] - face.X[k - 1]);
                z = face.Z[k - 1] + u * (face.Z[k] - face.Z[k - 1]);
            }
            Site Make(float at, out bool wet, out bool corner)
            {
                wet = corner = false;
                Pos(at, out float px, out float pz);
                Pos(at - BlockTangentM, out float ax, out float az);
                Pos(at + BlockTangentM, out float bx, out float bz);
                float tx = bx - ax, tz = bz - az, tl = (float)Math.Sqrt(tx * tx + tz * tz);
                if (!(tl > 0f)) return null;
                tx /= tl;
                tz /= tl;
                float hx = tz, hz = -tx;
                if (detail.Sample(px + 3f * hx, pz + 3f * hz) > detail.Sample(px - 3f * hx, pz - 3f * hz)) { hx = -hx; hz = -hz; }
                var s = new Site { Detail = detail, Px = px, Pz = pz, Hx = hx, Hz = hz, Tx = -hz, Tz = hx };
                float prev = s.Height(0f, 0f);
                s.Lip = BlockLipM;
                for (float d = 1f; d <= BlockLipM; d += 1f)
                {
                    float h = s.Height(-d, 0f);
                    if (h - prev < BlockFlat) { s.Lip = d - 1f; break; }
                    prev = h;
                }
                s.LipY = s.Height(-s.Lip, 0f);
                Foot(detail, px, pz, hx, hz, out s.Run, out s.Foot);
                wet = Wet(w, px, pz, hx, hz, s.Run, ref s.Foot);
                if (s.LipY - s.Foot < ThinM) return null;
                Pos(at - BlockCornerM, out float cx0, out float cz0);
                Pos(at + BlockCornerM, out float cx1, out float cz1);
                corner = (0.5f * (cx0 + cx1) - px) * hx + (0.5f * (cz0 + cz1) - pz) * hz < -BlockCornerInM;
                return s;
            }
            var made = new List<List<FeatureEdit>>();
            for (float at = r.NextFloat() * BlockSiteHi * bM; at < total; at += bM * r.Range(BlockSiteLo, BlockSiteHi))
            {
                var s = Make(at, out bool wet, out bool corner);
                if (s == null) continue;
                float round = wear * new Rng(Rng.Mix(key + ++site)).NextFloat();
                var fall = new List<FeatureEdit>();
                if (r.NextFloat() < (corner ? BlockCornerShare : BlockTopShare)) Cascade(w, s, faceSet, endSet, bedSet, aM, bM, cM, spread, round, s.LipY, false, BlockSmall, fall, ref r);
                if (fall.Count > 0) made.Add(fall);
                var notch = new List<FeatureEdit>();
                if (wet && r.NextFloat() < BlockWetShare) Notch(s, faceSet, endSet, bedSet, aM, bM, spread, round, notch, ref r);
                if (notch.Count > 0) made.Add(notch);
            }
            var fr = new Rng(Rng.Mix(key ^ BlockFaceKey));
            for (float at = fr.NextFloat() * BlockFaceGapHi * bM; at < total; at += bM * fr.Range(BlockFaceGapLo, BlockFaceGapHi))
            {
                var s = Make(at, out _, out _);
                if (s == null) continue;
                int cell = CellAt(w, s.Px, s.Pz);
                if (cell < 0) continue;
                float day = Math.Max(BlockDaylightLo, Math.Min(1f, -BlockDaylight * (bedSet.SlopeX * s.Hx + bedSet.SlopeZ * s.Hz)));
                float y = s.Foot + ThinM + (s.LipY - s.Foot - ThinM) * fr.Range(BlockFaceLo, BlockFaceHi);
                float soft = Math.Max(BlockSoftLo, Math.Min(BlockSoftHi, 2f - mass.Hardness(cell, y) / Math.Max(hardRef, BlockThinM)));
                if (fr.NextFloat() >= BlockFaceShare * day * soft) continue;
                var rel = new List<FeatureEdit>();
                Cascade(w, s, faceSet, endSet, bedSet, aM, bM, cM, spread, wear * fr.NextFloat(), y, true, BlockFaceSmall, rel, ref fr);
                if (rel.Count > 0) made.Add(rel);
            }
            return made.Count == 0 ? null : made;
        }

        static Poly Sides(Site s, in JointSet faceSet, in JointSet endSet, float spread, float a, float b, float sBack, float cy, ref Rng r)
        {
            float lx = s.Px + sBack * s.Hx, lz = s.Pz + sBack * s.Hz;
            var poly = new Poly { Cx = lx + 0.5f * a * s.Hx, Cy = cy, Cz = lz + 0.5f * a * s.Hz };
            Steep(faceSet, spread, s.Hx, s.Hz, -1f, ref r, out float nx, out float ny, out float nz);
            float sh = Shift(a, spread, ref r);
            poly.Add(nx, ny, nz, lx - sh * s.Hx, cy, lz - sh * s.Hz);
            for (int side = -1; side <= 1; side += 2)
            {
                var end = endSet;
                if (Math.Abs(-end.Z * s.Tx + end.X * s.Tz) < BlockSide) end = new JointSet { X = s.Hx, Z = s.Hz, Lean = endSet.Lean };
                Steep(end, spread, s.Tx, s.Tz, side, ref r, out nx, out ny, out nz);
                float t = side * (0.5f * b + Shift(b, spread, ref r));
                poly.Add(nx, ny, nz, poly.Cx + t * s.Tx, cy, poly.Cz + t * s.Tz);
            }
            return poly;
        }

        static void Cascade(GeneratedWorld w, Site s, in JointSet faceSet, in JointSet endSet, in JointSet bedSet, float aM, float bM, float cM, float spread, float round, float start, bool roof, float small, List<FeatureEdit> made, ref Rng r)
        {
            float top = start, sTop = roof ? s.FaceAt(start) : -s.Lip, odds = 1f;
            Plane cap = default, left = default, right = default;
            float capX = 0f, capY = 0f, capZ = 0f;
            for (int k = 0; k < BlockCascade; k++)
            {
                if (k > 0 && r.NextFloat() >= BlockDownShare * odds) return;
                odds *= BlockDownFade;
                float a = Draw(aM, small, ref r), b = Draw(bM, small, ref r), c = Math.Min(Draw(cM, small, ref r), top - s.Foot - BlockFootClearM), most = BlockAspect * Math.Min(a, Math.Min(b, c));
                if (most < BlockAspect * BlockScreeM) return;
                a = Math.Min(a, most);
                b = Math.Min(b, most);
                c = Math.Min(c, most);
                a = Math.Min(a, Math.Min(b, c));
                float bottom = top - c, sBot = s.FaceAt(bottom), sBack = Math.Min(sTop, sBot) - a, run = Math.Max(0f, sBot - sTop);
                if (k > 0 && run > c * BlockSteepRun) return;
                var poly = Sides(s, faceSet, endSet, spread, a, b, sBack, bottom + 0.5f * c, ref r);
                Plane ownLeft = poly.P[1], ownRight = poly.P[2];
                Bed(bedSet, spread, ref r, out float nx, out float ny, out float nz);
                float bx = s.Px + 0.5f * (sBack + sBot) * s.Hx, bz = s.Pz + 0.5f * (sBack + sBot) * s.Hz;
                poly.Add(nx, ny, nz, bx, bottom + Shift(c, spread, ref r), bz);
                var floor = poly.P[poly.N - 1];
                float fx = poly.Cx, fy = poly.Cy, fz = poly.Cz;
                var block = poly.Copy();
                Steep(faceSet, spread, s.Hx, s.Hz, 1f, ref r, out nx, out ny, out nz);
                float lx = s.Px + (sBack + a + Shift(a, spread, ref r)) * s.Hx, lz = s.Pz + (sBack + a) * s.Hz;
                block.Add(nx, ny, nz, lx, block.Cy, lz);
                if (k == 0)
                {
                    Bed(bedSet, spread, ref r, out nx, out ny, out nz);
                    block.Add(-nx, -ny, -nz, bx, top + Shift(c, spread, ref r), bz);
                }
                else block.Raw(-cap.X, -cap.Y, -cap.Z, -Moved(cap, block, capX, capY, capZ));
                Front(poly, s, sTop, sBot, top, bottom, Reach(a, b, spread), k == 0);
                if (k == 0 && !roof) Top(poly, s, sBack, sTop, Reach(a, b, spread));
                else if (k == 0)
                {
                    Bed(bedSet, spread, ref r, out nx, out ny, out nz);
                    poly.Add(-nx, -ny, -nz, bx, top + Shift(c, spread, ref r), bz);
                }
                else
                {
                    poly.Raw(-cap.X, -cap.Y, -cap.Z, -Moved(cap, poly, capX, capY, capZ) + BlockSkinM);
                    poly.Raw(left.X, left.Y, left.Z, Moved(left, poly, capX, capY, capZ));
                    poly.Raw(right.X, right.Y, right.Z, Moved(right, poly, capX, capY, capZ));
                }
                if (!Scar(poly, round, a + b + c, out var scar)) return;
                made.Add(scar);
                Fallen(w, s, block, faceSet, endSet, bedSet, spread, round, b, ref r, made);
                cap = floor;
                left = ownLeft;
                right = ownRight;
                capX = fx;
                capY = fy;
                capZ = fz;
                top = bottom;
                sTop = sBot;
            }
        }

        static float Moved(in Plane p, Poly poly, float x, float y, float z) => p.O - p.X * (poly.Cx - x) - p.Y * (poly.Cy - y) - p.Z * (poly.Cz - z);

        static void Notch(Site s, in JointSet faceSet, in JointSet endSet, in JointSet bedSet, float aM, float bM, float spread, float round, List<FeatureEdit> made, ref Rng r)
        {
            float a = Draw(aM, ref r), b = Draw(bM, ref r), c = Math.Min(BlockWetM, Math.Max(BlockScreeM, Draw(aM, ref r))), bottom = s.Foot, top = bottom + c;
            float sTop = s.FaceAt(top), sBot = Math.Max(sTop, s.FaceAt(bottom + BlockStepM)), sBack = sTop - Math.Min(a, BlockWetM);
            var poly = Sides(s, faceSet, endSet, spread, sBot - sBack, b, sBack, bottom + 0.5f * c, ref r);
            Bed(bedSet, spread, ref r, out float nx, out float ny, out float nz);
            float bx = s.Px + 0.5f * (sBack + sBot) * s.Hx, bz = s.Pz + 0.5f * (sBack + sBot) * s.Hz;
            poly.Add(nx, ny, nz, bx, bottom, bz);
            poly.Add(-nx, -ny, -nz, bx, top, bz);
            Front(poly, s, sTop, sBot, top, bottom, Reach(a, b, spread), true);
            if (Scar(poly, round, a + b + c, out var scar)) made.Add(scar);
        }

        static bool Centre(Poly p, float[] vx, float[] vy, float[] vz, out float size, out float diag, out float thin)
        {
            size = diag = thin = 0f;
            int m = Corners(p.P, p.N, vx, vy, vz);
            if (m < 4) return false;
            Box(vx, vy, vz, m, out float x0, out float y0, out float z0, out float x1, out float y1, out float z1);
            float mx = 0.5f * (x0 + x1), my = 0.5f * (y0 + y1), mz = 0.5f * (z0 + z1);
            p.Cx += mx;
            p.Cy += my;
            p.Cz += mz;
            for (int k = 0; k < p.N; k++) p.P[k].O -= p.P[k].X * mx + p.P[k].Y * my + p.P[k].Z * mz;
            for (int v = 0; v < m; v++)
            {
                vx[v] -= mx;
                vy[v] -= my;
                vz[v] -= mz;
            }
            size = Math.Max(x1 - x0, Math.Max(y1 - y0, z1 - z0));
            for (int u = 0; u < m; u++)
                for (int v = u + 1; v < m; v++) diag = Math.Max(diag, (vx[u] - vx[v]) * (vx[u] - vx[v]) + (vy[u] - vy[v]) * (vy[u] - vy[v]) + (vz[u] - vz[v]) * (vz[u] - vz[v]));
            diag = (float)Math.Sqrt(diag);
            thin = float.MaxValue;
            for (int k = 0; k < p.N; k++)
            {
                Width(p.P[k].X, p.P[k].Y, p.P[k].Z, vx, vy, vz, m, out float lo, out float hi);
                thin = Math.Min(thin, hi - lo);
            }
            return true;
        }

        static void Width(float nx, float ny, float nz, float[] vx, float[] vy, float[] vz, int m, out float lo, out float hi)
        {
            lo = float.MaxValue;
            hi = float.MinValue;
            for (int v = 0; v < m; v++)
            {
                float d = nx * vx[v] + ny * vy[v] + nz * vz[v];
                lo = Math.Min(lo, d);
                hi = Math.Max(hi, d);
            }
        }

        static readonly (float X, float Z)[] Around = { (1f, 0f), (0.7071f, 0.7071f), (0.7071f, -0.7071f), (0f, 1f), (0f, -1f), (-0.7071f, 0.7071f), (-0.7071f, -0.7071f), (-1f, 0f) };

        static bool Settle(GeneratedWorld w, TerrainDetail d, float x, float z, float half, float repose, List<FeatureEdit> laid, Func<float, float, FeatureEdit?> place, out FeatureEdit e)
        {
            e = default;
            float h = Math.Max(1f, half), step = 2f * BlockStepM, low = float.MaxValue, idle = 0f, cm = w.Config.CellMeters;
            var down = w.Water?.Receiver;
            int jumps = 0;
            bool Fits(float px, float pz, bool clear, out FeatureEdit f, out int hit)
            {
                hit = -1;
                f = default;
                if (!(place(px, pz) is FeatureEdit p)) return false;
                float fx = BlockTouchShare * (p.Bx - p.Ax), fz = BlockTouchShare * (p.Bz - p.Az);
                hit = laid.FindIndex(q => q.Ax + BlockTouchShare * (q.Bx - q.Ax) < p.Bx - fx && p.Ax + fx < q.Bx - BlockTouchShare * (q.Bx - q.Ax) && q.Az + BlockTouchShare * (q.Bz - q.Az) < p.Bz - fz && p.Az + fz < q.Bz - BlockTouchShare * (q.Bz - q.Az));
                if (clear && hit >= 0 || Rests(d, p, repose) != RestOk || FeatureEdit.Floats(d, new List<FeatureEdit> { p }, p, NearField.NodeStep(0), out _, out _, out _)) return false;
                f = p;
                return true;
            }
            for (float went = 0f; went < BlockWalkM; went += step)
            {
                int c = CellAt(w, x, z);
                if (c < 0) return false;
                float l = Slope(d, x, z, h, out float gx, out float gz), g = d.Sample(x, z);
                if (l <= repose && Fits(x, z, false, out var f, out int hit))
                {
                    if (hit < 0)
                    {
                        e = f;
                        return true;
                    }
                    var q = laid[hit];
                    float qx = 0.5f * (q.Ax + q.Bx), qz = 0.5f * (q.Az + q.Bz), ax = x - qx, az = z - qz, al = (float)Math.Sqrt(ax * ax + az * az), reach = (1f - BlockTouchShare) * (0.5f * Math.Max(q.Bx - q.Ax, q.Bz - q.Az) + half);
                    if (al < 1e-4f)
                    {
                        ax = 1f;
                        az = 0f;
                        al = 1f;
                    }
                    for (int k = 0; k < Around.Length; k++)
                    {
                        float bx = Around[k].X * ax / al - Around[k].Z * az / al, bz = Around[k].X * az / al + Around[k].Z * ax / al, px = qx + reach * bx, pz = qz + reach * bz;
                        if (Slope(d, px, pz, h, out _, out _) <= repose && Fits(px, pz, true, out var b, out _))
                        {
                            e = b;
                            return true;
                        }
                    }
                    x += step * ax / al;
                    z += step * az / al;
                    continue;
                }
                if (g < low - BlockStepM)
                {
                    low = g;
                    idle = 0f;
                }
                else idle += step;
                if (l < 1e-4f || idle > BlockIdleM)
                {
                    int n = w.Config.Size;
                    if (down != null && (down[c] == c || w.Sea[down[c]])) return false;
                    if (down == null || jumps++ > n) break;
                    x = down[c] % n * cm;
                    z = down[c] / n * cm;
                    went = 0f;
                    idle = 0f;
                    low = float.MaxValue;
                    continue;
                }
                x -= step * gx / l;
                z -= step * gz / l;
            }
            Fallbacks.Add(Fallbacks.BlocksPerched, 1);
            return false;
        }

        static void Fallen(GeneratedWorld w, Site s, Poly block, in JointSet faceSet, in JointSet endSet, in JointSet bedSet, float spread, float round, float b, ref Rng r, List<FeatureEdit> made)
        {
            float[] vx = new float[CornerMost], vy = new float[CornerMost], vz = new float[CornerMost];
            if (!Centre(block, vx, vy, vz, out float size, out float diag, out float thin) || thin < BlockScreeM || diag > BlockSliver * thin) return;
            int m = Corners(block.P, block.N, vx, vy, vz);
            float t = r.Range(-0.5f, 0.5f) * b, x = s.Px + s.Run * s.Hx + t * s.Tx, z = s.Pz + s.Run * s.Hz + t * s.Tz, repose = w.Config.ReposeSlope;
            float yaw = r.Range(0f, 360f), az = r.Range(0f, 360f), lean = BlockTiltDeg * r.Range(-1f, 1f);
            var d = s.Detail;
            var laid = new List<FeatureEdit>();
            if (!Settle(w, d, x, z, 0.5f * diag, repose, laid, (px, pz) => Place(block, d, px, pz, yaw, az, lean, round), out var whole)) return;
            float drop = block.Cy - d.Sample(0.5f * (whole.Ax + whole.Bx), 0.5f * (whole.Az + whole.Bz));
            int cuts = 0;
            for (float need = BlockBreak * size; drop > need; need *= 2f) cuts++;
            if (cuts == 0)
            {
                made.Add(whole);
                return;
            }
            var pieces = new List<Poly> { block };
            for (int c = 0; c < cuts; c++)
            {
                int big = 0;
                float most = 0f;
                for (int k = 0; k < pieces.Count; k++)
                    if (Centre(pieces[k].Copy(), vx, vy, vz, out float ks, out float kd, out float kt) && ks * kd * kt > most)
                    {
                        most = ks * kd * kt;
                        big = k;
                    }
                var p = pieces[big];
                if (p.N >= FeatureEdit.BlockMost)
                {
                    Fallbacks.Add(Fallbacks.BlocksFull, cuts - c);
                    break;
                }
                int pm = Corners(p.P, p.N, vx, vy, vz);
                float nx = 0f, ny = 0f, nz = 0f, lo = 0f, hi = 0f;
                for (int set = 0; set < 3; set++)
                {
                    float gx, gy, gz;
                    if (set == 2) Bed(bedSet, spread, ref r, out gx, out gy, out gz);
                    else Steep(set == 0 ? faceSet : endSet, spread, set == 0 ? s.Hx : s.Tx, set == 0 ? s.Hz : s.Tz, 1f, ref r, out gx, out gy, out gz);
                    float l = (float)Math.Sqrt(gx * gx + gy * gy + gz * gz);
                    Width(gx / l, gy / l, gz / l, vx, vy, vz, pm, out float alo, out float ahi);
                    if (ahi - alo <= hi - lo) continue;
                    nx = gx / l;
                    ny = gy / l;
                    nz = gz / l;
                    lo = alo;
                    hi = ahi;
                }
                float u = r.Range(BlockCutLo, BlockCutHi), o = lo + (r.NextFloat() < 0.5f ? u : 1f - u) * (hi - lo);
                var one = p.Copy();
                one.Raw(nx, ny, nz, o);
                var two = p.Copy();
                two.Raw(-nx, -ny, -nz, -o);
                if (Trim(one, vx, vy, vz) < 4 || Trim(two, vx, vy, vz) < 4) break;
                pieces[big] = one;
                pieces.Add(two);
            }
            var sized = new List<(float Volume, float Diag, Poly Poly)>();
            foreach (var p in pieces)
                if (Centre(p, vx, vy, vz, out float ps, out float pd, out float pt) && pt >= BlockScreeM && pd <= BlockSliver * pt) sized.Add((ps * pd * pt, pd, p));
            sized.Sort((p, q) => q.Volume.CompareTo(p.Volume));
            float rx = 0.5f * (whole.Ax + whole.Bx), rz = 0.5f * (whole.Az + whole.Bz);
            for (int i = 0; i < sized.Count; i++)
            {
                var p = sized[i].Poly;
                float jx = rx + r.Range(-0.5f, 0.5f) * sized[i].Diag * s.Tx, jz = rz + r.Range(-0.5f, 0.5f) * sized[i].Diag * s.Tz;
                float py = r.Range(0f, 360f), pa = r.Range(0f, 360f), pl = BlockTiltDeg * r.Range(-1f, 1f);
                if (Settle(w, d, jx, jz, 0.5f * sized[i].Diag, repose, laid, (px, pz) => Place(p, d, px, pz, py, pa, pl, round), out var rock))
                {
                    made.Add(rock);
                    laid.Add(rock);
                }
            }
        }

        static FeatureEdit? Place(Poly src, TerrainDetail d, float px, float pz, float yaw, float az, float lean, float round, int face = -1)
        {
            var p = src.Copy();
            float[] vx = new float[CornerMost], vy = new float[CornerMost], vz = new float[CornerMost];
            float half = 0f;
            int m = Corners(p.P, p.N, vx, vy, vz);
            for (int v = 0; v < m; v++) half = Math.Max(half, (float)Math.Sqrt(vx[v] * vx[v] + vy[v] * vy[v] + vz[v] * vz[v]));
            Slope(d, px, pz, Math.Max(1f, half), out float gx, out float gz);
            int flat = Lay(p, vx, vy, vz, gx, gz, yaw, az, lean, face);
            m = Corners(p.P, p.N, vx, vy, vz);
            if (m < 4) return null;
            Box(vx, vy, vz, m, out float x0, out float y0, out float z0, out float x1, out float y1, out float z1);
            float mx = 0.5f * (x0 + x1), mz = 0.5f * (z0 + z1), rest = float.MinValue, under = (p.P[flat].O - p.P[flat].X * mx - p.P[flat].Z * mz) / p.P[flat].Y;
            p.Cx = px - mx;
            p.Cz = pz - mz;
            for (int v = 0; v < m; v++) rest = Math.Max(rest, d.Sample(p.Cx + vx[v], p.Cz + vz[v]) - vy[v]);
            p.Cy = Math.Min(rest, d.Sample(px, pz) - under) - BlockSinkShare * (y1 - y0);
            return Emit(p, FeatureEdit.Add, round, float.MaxValue, out var e) ? e : (FeatureEdit?)null;
        }

        static float Area(in Plane f, float[] vx, float[] vy, float[] vz, int m)
        {
            float ax = Math.Abs(f.X) < 0.9f ? 1f : 0f, ay = 1f - ax, ux = f.Y * 0f - f.Z * ay, uy = f.Z * ax, uz = f.X * ay - f.Y * ax, ul = (float)Math.Sqrt(ux * ux + uy * uy + uz * uz);
            ux /= ul;
            uy /= ul;
            uz /= ul;
            float wx = f.Y * uz - f.Z * uy, wy = f.Z * ux - f.X * uz, wz = f.X * uy - f.Y * ux;
            var pts = new List<(float A, float U, float W)>();
            float cu = 0f, cw = 0f;
            for (int v = 0; v < m; v++)
                if (Math.Abs(f.X * vx[v] + f.Y * vy[v] + f.Z * vz[v] - f.O) < FaceEpsM)
                {
                    float u = ux * vx[v] + uy * vy[v] + uz * vz[v], w = wx * vx[v] + wy * vy[v] + wz * vz[v];
                    pts.Add((0f, u, w));
                    cu += u;
                    cw += w;
                }
            if (pts.Count < 3) return 0f;
            cu /= pts.Count;
            cw /= pts.Count;
            for (int i = 0; i < pts.Count; i++) pts[i] = (Turn(pts[i].U - cu, pts[i].W - cw), pts[i].U, pts[i].W);
            pts.Sort((a, b) => a.A.CompareTo(b.A));
            float area = 0f;
            for (int i = 0; i < pts.Count; i++)
            {
                var a = pts[i];
                var b = pts[(i + 1) % pts.Count];
                area += a.U * b.W - b.U * a.W;
            }
            return 0.5f * Math.Abs(area);
        }

        static float Turn(float x, float y)
        {
            float p = y / (Math.Abs(x) + Math.Abs(y) + 1e-12f);
            return x < 0f ? 2f - p : y < 0f ? 4f + p : p;
        }

        static int Lay(Poly p, float[] vx, float[] vy, float[] vz, float gx, float gz, float yawDeg, float az, float leanDeg, int face)
        {
            int m = Corners(p.P, p.N, vx, vy, vz), flat = Math.Max(0, face);
            float most = 0f;
            for (int k = 0; k < p.N && face < 0; k++)
            {
                float a = Area(p.P[k], vx, vy, vz, m);
                if (a > most) { most = a; flat = k; }
            }
            float ux = gx, uy = -1f, uz = gz, ul = (float)Math.Sqrt(ux * ux + uy * uy + uz * uz);
            ux /= ul;
            uy /= ul;
            uz /= ul;
            Arc(p.P[flat].X, p.P[flat].Y, p.P[flat].Z, ux, uy, uz, out var q);
            float tilt = FMath.Radians(az);
            q = Mul(Axis(FMath.Cos(tilt), 0f, FMath.Sin(tilt), leanDeg), Mul(Axis(-ux, -uy, -uz, yawDeg), q));
            for (int k = 0; k < p.N; k++) Rot(q, ref p.P[k].X, ref p.P[k].Y, ref p.P[k].Z);
            return flat;
        }

        struct Quat { public float W, X, Y, Z; }

        static Quat Axis(float x, float y, float z, float deg)
        {
            float h = 0.5f * FMath.Radians(deg), s = FMath.Sin(h), l = (float)Math.Sqrt(x * x + y * y + z * z);
            return new Quat { W = FMath.Cos(h), X = s * x / l, Y = s * y / l, Z = s * z / l };
        }

        static Quat Mul(Quat a, Quat b) => new Quat
        {
            W = a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z,
            X = a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
            Y = a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
            Z = a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W
        };

        static void Arc(float ax, float ay, float az, float bx, float by, float bz, out Quat q)
        {
            float d = ax * bx + ay * by + az * bz;
            if (d < -0.9999f)
            {
                float px = Math.Abs(ax) < 0.9f ? 1f : 0f, pz = 1f - px, cx = ay * pz, cy = az * px - ax * pz, cz = -ay * px, cl = (float)Math.Sqrt(cx * cx + cy * cy + cz * cz);
                q = new Quat { W = 0f, X = cx / cl, Y = cy / cl, Z = cz / cl };
                return;
            }
            float qx = ay * bz - az * by, qy = az * bx - ax * bz, qz = ax * by - ay * bx, qw = 1f + d, l = (float)Math.Sqrt(qw * qw + qx * qx + qy * qy + qz * qz);
            q = new Quat { W = qw / l, X = qx / l, Y = qy / l, Z = qz / l };
        }

        static void Rot(Quat q, ref float x, ref float y, ref float z)
        {
            float cx = 2f * (q.Y * z - q.Z * y), cy = 2f * (q.Z * x - q.X * z), cz = 2f * (q.X * y - q.Y * x);
            float rx = x + q.W * cx + (q.Y * cz - q.Z * cy), ry = y + q.W * cy + (q.Z * cx - q.X * cz), rz = z + q.W * cz + (q.X * cy - q.Y * cx);
            x = rx;
            y = ry;
            z = rz;
        }
    }
}
