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
        public const float BlockLipM = 40f, BlockFlat = 0.5f;
        public const float BlockSinkShare = 0.2f, BlockWearShare = 0.4f, BlockTouchShare = 0.2f, BlockStandShare = 1.5f, FaceEpsM = 0.01f, BlockSeated = 2, BlockSliver = 5f, BlockThinM = 0.3f;
        public const float BlockTangentM = 6f;
        public const float BlockCapM = 2f, BlockLoose = 2f;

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
            for (int v = 0; v < m; v++) rest = Math.Max(rest, High(d, p.Cx + vx[v], p.Cz + vz[v]) - vy[v]);
            p.Cy = Math.Min(rest, High(d, px, pz) - under) - BlockSinkShare * (y1 - y0);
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
