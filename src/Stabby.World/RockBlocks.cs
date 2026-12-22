using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public partial struct FeatureEdit
    {
        public const int BlockMost = 8, BlockOffsetMost = 127;
        public const float FloatMarginM = 3f;

        public static void FloatBox(in FeatureEdit br, float sm, out float x0, out float z0, out float x1, out float z1)
        {
            x0 = (float)Math.Floor(br.MinX - FloatMarginM);
            z0 = (float)Math.Floor(br.MinZ - FloatMarginM);
            x1 = x0 + ((int)((br.MaxX - br.MinX + 2 * FloatMarginM) / sm) + 1) * sm;
            z1 = z0 + ((int)((br.MaxZ - br.MinZ + 2 * FloatMarginM) / sm) + 1) * sm;
        }

        public static bool Floats(TerrainDetail detail, List<FeatureEdit> near, in FeatureEdit br, float sm, out float fx, out float fy, out float fz)
        {
            float m = FloatMarginM, x0 = (float)Math.Floor(br.MinX - m), y0 = br.Ay - m, z0 = (float)Math.Floor(br.MinZ - m);
            int nx = (int)((br.MaxX - br.MinX + 2 * m) / sm) + 1, ny = (int)((br.By - br.Ay + 2 * m) / sm) + 1, nz = (int)((br.MaxZ - br.MinZ + 2 * m) / sm) + 1;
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
            while (stack.Count > 0)
            {
                int c = stack.Pop(), i = c % nx, j = c / nx % ny, k = c / nx / ny;
                for (int d = 0; d < 6; d++)
                {
                    int ii = i + (d == 0 ? -1 : d == 1 ? 1 : 0), jj = j + (d == 2 ? -1 : d == 3 ? 1 : 0), kk = k + (d == 4 ? -1 : d == 5 ? 1 : 0);
                    if (ii < 0 || jj < 0 || kk < 0 || ii >= nx || jj >= ny || kk >= nz) continue;
                    int o = (kk * ny + jj) * nx + ii;
                    if (solid[o] && !seen[o]) { seen[o] = true; stack.Push(o); }
                }
            }
            for (int c = 0; c < solid.Length; c++)
                if (solid[c] && !seen[c])
                {
                    fx = x0 + c % nx * sm;
                    fy = y0 + c / nx % ny * sm;
                    fz = z0 + c / nx / ny * sm;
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

        public int BlockPlanes => (int)N;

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
            for (int k = 0; k < BlockPlanes; k++)
            {
                OctNormal(BlockCode(k), out float nx, out float ny, out float nz);
                float q = nx * px + ny * py + nz * pz - BlockOffset(k) + F;
                most = Math.Max(most, q);
                if (q > 0f) sum += q * q;
            }
            return (sum > 0f ? (float)Math.Sqrt(sum) : most) - F;
        }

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
        public const float BlockSmall = 0.08f, BlockBig = 0.52f, BlockLeanSpread = 0.21f, BlockShiftShare = 0.25f, BlockSkinM = 1f, BlockSinkShare = 0.2f, BlockRoundShare = 0.5f, BlockRoundMost = 0.45f, BlockAlong = 0.7f, BlockSide = 0.3f, BlockScreeM = 1f, BlockThinM = 0.3f;
        public const float BlockSiteLo = 0.3f, BlockSiteHi = 0.9f, BlockTangentM = 6f, BlockStepM = 0.5f, BlockRollShare = 1f, BlockFootClearM = 1f;
        public const float BlockCapM = 2f, BlockLoose = 2f;
        public const float BlockSteepRun = 1f;
        public const int BlockCascade = 4, BlockAcross = 6;

        struct Plane { public float X, Y, Z, O; }

        sealed class Poly
        {
            public readonly Plane[] P = new Plane[FeatureEdit.BlockMost];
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
            if (thin < BlockThinM) return false;
            if (Math.Max(x1 - x0, Math.Max(y1 - y0, z1 - z0)) > BlockLoose * loose)
            {
                Fallbacks.Add(Fallbacks.BlocksLoose, 1);
                return false;
            }
            float cx = poly.Cx + mx, cy = poly.Cy + my, cz = poly.Cz + mz;
            e = new FeatureEdit { Kind = kind, Shape = FeatureEdit.Block, R = 0.5f, P = cx, T = cy, D = cz, S = scale, N = n, F = Math.Min(round, BlockRoundMost * thin), W = thin, H = thin, Ax = cx + x0, Ay = cy + y0, Az = cz + z0, Bx = cx + x1, By = cy + y1, Bz = cz + z1 };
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

        internal static bool Blocky(FormationDef f) => f != null && f.Cycles == 0;

        static void Turn(ref float x, ref float z, float deg)
        {
            float t = FMath.Radians(deg), c = FMath.Cos(t), s = FMath.Sin(t), nx = x * c - z * s;
            z = z * c + x * s;
            x = nx;
        }

        static float Draw(float spacing, ref Rng r)
        {
            float u = r.NextFloat();
            return spacing * (BlockSmall + BlockBig * u * u * u);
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

        static List<List<FeatureEdit>> BlockWall(GeneratedWorld w, TerrainDetail detail, RockMass mass, Joints sets, Wall face, Rng r)
        {
            int last = face.X.Length - 1, mid = CellAt(w, face.X[last / 2], face.Z[last / 2]);
            float fwx = face.X[last] - face.X[0], fwz = face.Z[last] - face.Z[0], fwl = (float)Math.Sqrt(fwx * fwx + fwz * fwz);
            if (mid < 0 || !(fwl > 0f)) return null;
            var frame = new Frame { Mass = mass, Sets = sets, Body = mass.Blocks.Parent(mass.Block(mid)), Wx = fwx / fwl, Wz = fwz / fwl };
            float y0 = detail.Sample(face.X[last / 2], face.Z[last / 2]);
            frame.At(mid, y0, out var faceSet, out var endSet, out var bedSet);
            float wide = Wide(mass, mid), wear = w.Materials.RockMaterial(mass.RockAt(mid, y0)).EdgeWear;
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
            var made = new List<List<FeatureEdit>>();
            for (float at = r.NextFloat() * BlockSiteHi * bM; at < total; at += bM * r.Range(BlockSiteLo, BlockSiteHi))
            {
                Pos(at, out float px, out float pz);
                Pos(at - BlockTangentM, out float ax, out float az);
                Pos(at + BlockTangentM, out float bx, out float bz);
                float tx = bx - ax, tz = bz - az, tl = (float)Math.Sqrt(tx * tx + tz * tz);
                if (!(tl > 0f)) continue;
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
                bool wet = Wet(w, px, pz, hx, hz, s.Run, ref s.Foot);
                if (s.LipY - s.Foot < ThinM) continue;
                Pos(at - BlockCornerM, out float cx0, out float cz0);
                Pos(at + BlockCornerM, out float cx1, out float cz1);
                bool corner = (0.5f * (cx0 + cx1) - px) * hx + (0.5f * (cz0 + cz1) - pz) * hz < -BlockCornerInM;
                var fall = new List<FeatureEdit>();
                if (r.NextFloat() < (corner ? BlockCornerShare : BlockTopShare)) Cascade(w, s, faceSet, endSet, bedSet, aM, bM, cM, spread, wear, fall, ref r);
                if (fall.Count > 0) made.Add(fall);
                var notch = new List<FeatureEdit>();
                if (wet && r.NextFloat() < BlockWetShare) Notch(s, faceSet, endSet, bedSet, aM, bM, spread, notch, ref r);
                if (notch.Count > 0) made.Add(notch);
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

        static void Cascade(GeneratedWorld w, Site s, in JointSet faceSet, in JointSet endSet, in JointSet bedSet, float aM, float bM, float cM, float spread, float wear, List<FeatureEdit> made, ref Rng r)
        {
            float top = s.LipY, sTop = -s.Lip, odds = 1f;
            Plane cap = default, left = default, right = default;
            float capX = 0f, capY = 0f, capZ = 0f;
            for (int k = 0; k < BlockCascade; k++)
            {
                if (k > 0 && r.NextFloat() >= BlockDownShare * odds) return;
                odds *= BlockDownFade;
                float a = Draw(aM, ref r), b = Draw(bM, ref r), c = Math.Min(Draw(cM, ref r), top - s.Foot - BlockFootClearM);
                if (Math.Min(a, Math.Min(b, c)) < BlockScreeM) return;
                float bottom = top - c, sBot = s.FaceAt(bottom), sBack = Math.Min(sTop, sBot) - a, run = Math.Max(0f, sBot - sTop);
                if (k > 0 && run > c * BlockSteepRun) return;
                var poly = Sides(s, faceSet, endSet, spread, a, b, sBack, bottom + 0.5f * c, ref r);
                Plane ownLeft = poly.P[1], ownRight = poly.P[2];
                Bed(bedSet, spread, ref r, out float nx, out float ny, out float nz);
                float bx = s.Px + 0.5f * (sBack + sBot) * s.Hx, bz = s.Pz + 0.5f * (sBack + sBot) * s.Hz;
                poly.Add(nx, ny, nz, bx, bottom + Shift(c, spread, ref r), bz);
                var floor = poly.P[poly.N - 1];
                float fx = poly.Cx, fy = poly.Cy, fz = poly.Cz;
                Front(poly, s, sTop, sBot, top, bottom, Reach(a, b, spread), k == 0);
                if (k == 0) Top(poly, s, sBack, sTop, Reach(a, b, spread));
                else
                {
                    poly.Raw(-cap.X, -cap.Y, -cap.Z, -Moved(cap, poly, capX, capY, capZ) + BlockSkinM);
                    poly.Raw(left.X, left.Y, left.Z, Moved(left, poly, capX, capY, capZ));
                    poly.Raw(right.X, right.Y, right.Z, Moved(right, poly, capX, capY, capZ));
                }
                if (!Emit(poly, FeatureEdit.Carve, 0f, a + b + c + Math.Abs(sBot - sTop) + BlockCapM, out var scar)) return;
                made.Add(scar);
                Boulder(w, s, scar, wear, b, ref r, made);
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

        static void Notch(Site s, in JointSet faceSet, in JointSet endSet, in JointSet bedSet, float aM, float bM, float spread, List<FeatureEdit> made, ref Rng r)
        {
            float a = Draw(aM, ref r), b = Draw(bM, ref r), c = Math.Min(BlockWetM, Math.Max(BlockScreeM, Draw(aM, ref r))), bottom = s.Foot, top = bottom + c;
            float sTop = s.FaceAt(top), sBot = Math.Max(sTop, s.FaceAt(bottom + BlockStepM)), sBack = sTop - Math.Min(a, BlockWetM);
            var poly = Sides(s, faceSet, endSet, spread, sBot - sBack, b, sBack, bottom + 0.5f * c, ref r);
            Bed(bedSet, spread, ref r, out float nx, out float ny, out float nz);
            float bx = s.Px + 0.5f * (sBack + sBot) * s.Hx, bz = s.Pz + 0.5f * (sBack + sBot) * s.Hz;
            poly.Add(nx, ny, nz, bx, bottom, bz);
            poly.Add(-nx, -ny, -nz, bx, top, bz);
            Front(poly, s, sTop, sBot, top, bottom, Reach(a, b, spread), true);
            if (Emit(poly, FeatureEdit.Carve, 0f, a + b + c + Math.Abs(sBot - sTop) + BlockCapM, out var scar)) made.Add(scar);
        }

        static void Boulder(GeneratedWorld w, Site s, in FeatureEdit scar, float wear, float b, ref Rng r, List<FeatureEdit> made)
        {
            if (scar.W < BlockScreeM) return;
            float qw, qx, qy, qz, ql;
            do
            {
                qw = r.Range(-1f, 1f); qx = r.Range(-1f, 1f); qy = r.Range(-1f, 1f); qz = r.Range(-1f, 1f);
                ql = qw * qw + qx * qx + qy * qy + qz * qz;
            } while (ql < 0.05f || ql > 1f);
            ql = (float)Math.Sqrt(ql);
            qw /= ql; qx /= ql; qy /= ql; qz /= ql;
            float run = s.Run + r.Range(0f, BlockRollShare * scar.W), t = r.Range(-0.5f, 0.5f) * b;
            float x = s.Px + run * s.Hx + t * s.Tx, z = s.Pz + run * s.Hz + t * s.Tz;
            if (CellAt(w, x, z) < 0) return;
            var poly = new Poly { Cx = x, Cy = 0f, Cz = z };
            for (int k = 0; k < scar.BlockPlanes; k++)
            {
                FeatureEdit.OctNormal(scar.BlockCode(k), out float vx, out float vy, out float vz);
                float cx = qy * vz - qz * vy, cy = qz * vx - qx * vz, cz = qx * vy - qy * vx;
                cx *= 2f; cy *= 2f; cz *= 2f;
                float rx = vx + qw * cx + (qy * cz - qz * cy), ry = vy + qw * cy + (qz * cx - qx * cz), rz = vz + qw * cz + (qx * cy - qy * cx);
                poly.Raw(rx, ry, rz, scar.BlockOffset(k));
            }
            float[] px = new float[CornerMost], py = new float[CornerMost], pz = new float[CornerMost];
            int m = Corners(poly.P, poly.N, px, py, pz);
            if (m < 4) return;
            Box(px, py, pz, m, out _, out float lo, out _, out _, out float hi, out _);
            float rest = float.MinValue;
            for (int v = 0; v < m; v++) rest = Math.Max(rest, s.Detail.Sample(x + px[v], z + pz[v]) - py[v]);
            poly.Cy = rest - BlockSinkShare * (hi - lo);
            if (Emit(poly, FeatureEdit.Add, BlockRoundShare * wear * scar.W, float.MaxValue, out var rock)) made.Add(rock);
        }
    }
}
