using System;

namespace Stabby.World
{
    public interface IFaceMesh
    {
        int CornerCount { get; }
        float X(int v);
        float Y(int v);
        float Z(int v);
        int Corner(int k);
        void SetCorner(int k, int v);
    }

    public interface ISimplifyMesh : IFaceMesh
    {
        int VertexCount { get; }
        int Shapes { get; }
        float NX(int v);
        float NY(int v);
        float NZ(int v);
        void Truncate(int corners);
        void Begin(int ints, int floats);
        int GetInt(int k);
        void SetInt(int k, int v);
        float GetFloat(int k);
        void SetFloat(int k, float v);
    }

    public static class Simplify
    {
        public const float FaceToleranceM = 0.2f;
        public const float GroundNy = 0.6f;
        const float SliverShare = 0.03f, SliverGain = 2f;
        const int Passes = 10, Link = 32;
        const float FlipDot = 0.3f, FaceDot = 0.9f, BendDot = 0.97f, BladeDot = 0.5f, FarFlat = 1e-4f;

        public static void Slivers<T>(ref T m) where T : struct, IFaceMesh
        {
            for (int k = 0; k + 5 < m.CornerCount; k += 3)
            {
                int a = m.Corner(k), p = m.Corner(k + 1), q = m.Corner(k + 2), u = m.Corner(k + 3), v = m.Corner(k + 4), w = m.Corner(k + 5);
                bool low = u == q && v == p;
                if (!low && !(u == p && w == q)) continue;
                int c = low ? w : v;
                float one = Share(m, a, p, q, out float ax, out float ay, out float az), two = Share(m, q, p, c, out float bx, out float by, out float bz);
                float now = Math.Min(one, two);
                if (now < SliverShare)
                {
                    float then = Math.Min(Share(m, a, p, c, out float cx, out float cy, out float cz), Share(m, a, c, q, out float dx, out float dy, out float dz));
                    if (one < two) { ax = bx; ay = by; az = bz; }
                    if (then > SliverGain * now && ax * cx + ay * cy + az * cz > 0 && ax * dx + ay * dy + az * dz > 0)
                    {
                        m.SetCorner(k + 1, low ? p : c);
                        m.SetCorner(k + 2, low ? c : q);
                        m.SetCorner(k + 3, a);
                        m.SetCorner(k + 4, low ? c : p);
                        m.SetCorner(k + 5, low ? q : c);
                    }
                }
                k += 3;
            }
        }

        static float Share<T>(in T m, int a, int b, int c, out float nx, out float ny, out float nz) where T : struct, IFaceMesh
        {
            float x = m.X(a), y = m.Y(a), z = m.Z(a);
            float ux = m.X(b) - x, uy = m.Y(b) - y, uz = m.Z(b) - z, wx = m.X(c) - x, wy = m.Y(c) - y, wz = m.Z(c) - z, ex = wx - ux, ey = wy - uy, ez = wz - uz;
            nx = uy * wz - uz * wy;
            ny = uz * wx - ux * wz;
            nz = ux * wy - uy * wx;
            float longest = Math.Max(ux * ux + uy * uy + uz * uz, Math.Max(wx * wx + wy * wy + wz * wz, ex * ex + ey * ey + ez * ez));
            return longest > 0 ? (float)Math.Sqrt(nx * nx + ny * ny + nz * nz) / longest : 0;
        }

        public static void Faces<T>(ref T m, float tolerance, float x0, float z0, float x1, float z1) where T : struct, ISimplifyMesh
        {
            int nv = m.VertexCount, nt = m.CornerCount / 3, few = nt, far = m.Shapes > 1 ? nv : 0;
            int locked = 0, stamp = nv, start = 2 * nv, adj = 3 * nv + 1, link = adj + 3 * nt, act = link + 2 * Link;
            m.Begin(act + nt, 11 * (nv + far));
            for (int v = 0; v < nv; v++)
            {
                float x = m.X(v), z = m.Z(v);
                bool edge = x < x0 || x > x1 || z < z0 || z > z1;
                m.SetInt(locked + v, edge || m.NY(v) > GroundNy ? 1 : 0);
                m.SetInt(stamp + v, -1);
            }
            for (int k = 0; k < 11 * (nv + far); k++) m.SetFloat(k, 0);
            Slivers(ref m);
            float ox = 0, oy = 0, oz = 0;
            if (nv > 0) { ox = m.X(0); oy = m.Y(0); oz = m.Z(0); }
            for (int t = 0; t < nt; t++)
            {
                AddPlane(ref m, t, 0, locked, ox, oy, oz);
                if (far > 0) AddPlane(ref m, t, far, locked, ox, oy, oz);
            }
            int live = Active(ref m, nv, nt, locked, stamp, act);
            float tol2 = tolerance * tolerance;
            for (int pass = 0; pass < Passes; pass++)
            {
                Adjacency(ref m, nv, act, live, start, adj);
                int done = 0;
                for (int r = 0; r < live; r++)
                    for (int e = 0; e < 3; e++)
                    {
                        int t = m.GetInt(act + r);
                        int a = m.Corner(3 * t);
                        if (a < 0) break;
                        int v = m.Corner(3 * t + e), u = m.Corner(3 * t + (e + 1) % 3);
                        if (m.GetInt(locked + v) != 0) continue;
                        int sv = m.GetInt(stamp + v), su = m.GetInt(stamp + u);
                        if (sv == pass || su == pass || pass > 0 && sv < pass - 1 && su < pass - 1) continue;
                        if (m.NX(v) * m.NX(u) + m.NY(v) * m.NY(u) + m.NZ(v) * m.NZ(u) < BendDot) continue;
                        if (Error(ref m, v, m.X(u) - ox, m.Y(u) - oy, m.Z(u) - oz) > tol2) continue;
                        bool same = far == 0 || m.X(v + far) == m.X(u + far) && m.Y(v + far) == m.Y(u + far) && m.Z(v + far) == m.Z(u + far);
                        if (!same && Error(ref m, v + far, m.X(u + far) - ox, m.Y(u + far) - oy, m.Z(u + far) - oz) > tol2) continue;
                        if (!Safe(ref m, v, u, same ? 0 : far, start, adj, link)) continue;
                        Collapse(ref m, v, u, far, start, adj, stamp, pass);
                        done++;
                    }
                if (done * 100 < few) break;
                int left = 0;
                for (int r = 0; r < live; r++)
                {
                    int t = m.GetInt(act + r);
                    if (m.Corner(3 * t) >= 0) m.SetInt(act + left++, t);
                }
                live = left;
            }
            int kept = 0;
            for (int t = 0; t < nt; t++)
            {
                if (m.Corner(3 * t) < 0) continue;
                if (kept != t) for (int q = 0; q < 3; q++) m.SetCorner(3 * kept + q, m.Corner(3 * t + q));
                kept++;
            }
            m.Truncate(3 * kept);
        }

        static int Active<T>(ref T m, int nv, int nt, int locked, int near, int act) where T : struct, ISimplifyMesh
        {
            for (int t = 0; t < nt; t++)
            {
                int a = m.Corner(3 * t), b = m.Corner(3 * t + 1), c = m.Corner(3 * t + 2);
                if (m.GetInt(locked + a) != 0 && m.GetInt(locked + b) != 0 && m.GetInt(locked + c) != 0) continue;
                m.SetInt(near + a, 0);
                m.SetInt(near + b, 0);
                m.SetInt(near + c, 0);
            }
            int live = 0;
            for (int t = 0; t < nt; t++)
                if (m.GetInt(near + m.Corner(3 * t)) == 0 || m.GetInt(near + m.Corner(3 * t + 1)) == 0 || m.GetInt(near + m.Corner(3 * t + 2)) == 0) m.SetInt(act + live++, t);
            for (int v = 0; v < nv; v++) m.SetInt(near + v, -1);
            return live;
        }

        static void AddPlane<T>(ref T m, int t, int far, int locked, float ox, float oy, float oz) where T : struct, ISimplifyMesh
        {
            int a = m.Corner(3 * t), b = m.Corner(3 * t + 1), c = m.Corner(3 * t + 2);
            if (m.GetInt(locked + a) != 0 && m.GetInt(locked + b) != 0 && m.GetInt(locked + c) != 0) return;
            float ax = m.X(a + far), ay = m.Y(a + far), az = m.Z(a + far);
            float ux = m.X(b + far) - ax, uy = m.Y(b + far) - ay, uz = m.Z(b + far) - az, vx = m.X(c + far) - ax, vy = m.Y(c + far) - ay, vz = m.Z(c + far) - az;
            float nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
            float len = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
            if (len < 1e-12f) return;
            float w = 0.5f * len;
            nx /= len; ny /= len; nz /= len;
            float d = -(nx * (ax - ox) + ny * (ay - oy) + nz * (az - oz));
            for (int q = 0; q < 3; q++)
            {
                int o = 11 * (m.Corner(3 * t + q) + far);
                if (m.GetInt(locked + m.Corner(3 * t + q)) != 0) continue;
                Add(ref m, o, w * nx * nx); Add(ref m, o + 1, w * nx * ny); Add(ref m, o + 2, w * nx * nz); Add(ref m, o + 3, w * nx * d);
                Add(ref m, o + 4, w * ny * ny); Add(ref m, o + 5, w * ny * nz); Add(ref m, o + 6, w * ny * d);
                Add(ref m, o + 7, w * nz * nz); Add(ref m, o + 8, w * nz * d); Add(ref m, o + 9, w * d * d); Add(ref m, o + 10, w);
            }
        }

        static void Add<T>(ref T m, int k, float v) where T : struct, ISimplifyMesh => m.SetFloat(k, m.GetFloat(k) + v);

        static float Error<T>(ref T m, int v, float x, float y, float z) where T : struct, ISimplifyMesh
        {
            int o = 11 * v;
            float w = m.GetFloat(o + 10);
            if (w <= 0) return float.MaxValue;
            float e = m.GetFloat(o) * x * x + 2 * m.GetFloat(o + 1) * x * y + 2 * m.GetFloat(o + 2) * x * z + 2 * m.GetFloat(o + 3) * x
                + m.GetFloat(o + 4) * y * y + 2 * m.GetFloat(o + 5) * y * z + 2 * m.GetFloat(o + 6) * y
                + m.GetFloat(o + 7) * z * z + 2 * m.GetFloat(o + 8) * z + m.GetFloat(o + 9);
            return e / w;
        }

        static void Adjacency<T>(ref T m, int nv, int act, int live, int start, int adj) where T : struct, ISimplifyMesh
        {
            for (int v = 0; v <= nv; v++) m.SetInt(start + v, 0);
            for (int r = 0; r < live; r++)
            {
                int t = m.GetInt(act + r);
                for (int q = 0; q < 3; q++) { int k = start + m.Corner(3 * t + q) + 1; m.SetInt(k, m.GetInt(k) + 1); }
            }
            for (int v = 0; v < nv; v++) m.SetInt(start + v + 1, m.GetInt(start + v + 1) + m.GetInt(start + v));
            for (int r = 0; r < live; r++)
            {
                int t = m.GetInt(act + r);
                for (int q = 0; q < 3; q++)
                {
                    int k = start + m.Corner(3 * t + q), at = m.GetInt(k);
                    m.SetInt(adj + at, t);
                    m.SetInt(k, at + 1);
                }
            }
            for (int v = nv; v > 0; v--) m.SetInt(start + v, m.GetInt(start + v - 1));
            m.SetInt(start, 0);
        }

        static bool Safe<T>(ref T m, int v, int u, int far, int start, int adj, int link) where T : struct, ISimplifyMesh
        {
            int nv = 0, shared = 0;
            for (int s = m.GetInt(start + v), e = m.GetInt(start + v + 1); s < e; s++)
            {
                int t = m.GetInt(adj + s);
                if (m.Corner(3 * t) < 0) continue;
                bool hasU = false;
                for (int q = 0; q < 3; q++) hasU |= m.Corner(3 * t + q) == u;
                for (int q = 0; q < 3; q++)
                {
                    int c = m.Corner(3 * t + q);
                    if (c == v || c == u) continue;
                    bool seen = false;
                    for (int r = 0; r < nv; r++) seen |= m.GetInt(link + r) == c;
                    if (!seen) { if (nv == Link) { Fallbacks.Add(Fallbacks.SimplifyLinkFull); return false; } m.SetInt(link + nv++, c); }
                }
                if (hasU) continue;
                if (!Keeps(ref m, t, v, u, 0) || far > 0 && !Keeps(ref m, t, v, u, far)) return false;
            }
            int nu = 0;
            for (int s = m.GetInt(start + u), e = m.GetInt(start + u + 1); s < e; s++)
            {
                int t = m.GetInt(adj + s);
                if (m.Corner(3 * t) < 0) continue;
                for (int q = 0; q < 3; q++)
                {
                    int c = m.Corner(3 * t + q);
                    if (c == v || c == u) continue;
                    bool seen = false;
                    for (int r = 0; r < nu; r++) seen |= m.GetInt(link + Link + r) == c;
                    if (seen) continue;
                    if (nu == Link) { Fallbacks.Add(Fallbacks.SimplifyLinkFull); return false; }
                    m.SetInt(link + Link + nu++, c);
                    for (int r = 0; r < nv; r++) if (m.GetInt(link + r) == c) { shared++; break; }
                }
            }
            return shared == 2;
        }

        static bool Keeps<T>(ref T m, int t, int v, int u, int far) where T : struct, ISimplifyMesh
        {
            float ox = 0, oy = 0, oz = 0, px = 0, py = 0, pz = 0;
            Normal(ref m, t, v, v, far, ref ox, ref oy, ref oz);
            Normal(ref m, t, v, u, far, ref px, ref py, ref pz);
            float lo = (float)Math.Sqrt(ox * ox + oy * oy + oz * oz), lp = (float)Math.Sqrt(px * px + py * py + pz * pz);
            if (far > 0 && lp < FarFlat) return true;
            if (far > 0 && lo < FarFlat) return Facing(ref m, t, v, u, far, px, py, pz, lp) >= FaceDot;
            if (lp < 1e-6f * (lo + 1e-6f)) return false;
            if (ox * px + oy * py + oz * pz <= FlipDot * lo * lp) return false;
            float now = Facing(ref m, t, v, u, far, px, py, pz, lp);
            if (now >= FaceDot) return true;
            return lp <= lo && now >= Facing(ref m, t, v, v, far, ox, oy, oz, lo) && (Rock(ref m, t, v, u, far, px, py, pz, lp) >= BladeDot || Rock(ref m, t, v, v, far, ox, oy, oz, lo) < BladeDot);
        }

        static float Rock<T>(ref T m, int t, int v, int u, int far, float nx, float ny, float nz, float len) where T : struct, ISimplifyMesh
        {
            float rx = 0, ry = 0, rz = 0;
            for (int q = 0; q < 3; q++)
            {
                int c = m.Corner(3 * t + q);
                if (c == v) c = u;
                rx += m.NX(c + far); ry += m.NY(c + far); rz += m.NZ(c + far);
            }
            float lr = (float)Math.Sqrt(rx * rx + ry * ry + rz * rz);
            return lr < 1e-6f ? 0 : (nx * rx + ny * ry + nz * rz) / (len * lr);
        }

        static float Facing<T>(ref T m, int t, int v, int u, int far, float nx, float ny, float nz, float len) where T : struct, ISimplifyMesh
        {
            float least = 1;
            for (int q = 0; q < 3; q++)
            {
                int c = m.Corner(3 * t + q);
                if (c == v) c = u;
                least = Math.Min(least, (nx * m.NX(c + far) + ny * m.NY(c + far) + nz * m.NZ(c + far)) / len);
            }
            return least;
        }

        static void Normal<T>(ref T m, int t, int v, int u, int far, ref float nx, ref float ny, ref float nz) where T : struct, ISimplifyMesh
        {
            int a = m.Corner(3 * t), b = m.Corner(3 * t + 1), c = m.Corner(3 * t + 2);
            if (a == v) a = u;
            if (b == v) b = u;
            if (c == v) c = u;
            float ux = m.X(b + far) - m.X(a + far), uy = m.Y(b + far) - m.Y(a + far), uz = m.Z(b + far) - m.Z(a + far), vx = m.X(c + far) - m.X(a + far), vy = m.Y(c + far) - m.Y(a + far), vz = m.Z(c + far) - m.Z(a + far);
            nx = uy * vz - uz * vy; ny = uz * vx - ux * vz; nz = ux * vy - uy * vx;
        }

        static void Collapse<T>(ref T m, int v, int u, int far, int start, int adj, int stamp, int pass) where T : struct, ISimplifyMesh
        {
            for (int s = m.GetInt(start + v), e = m.GetInt(start + v + 1); s < e; s++)
            {
                int t = m.GetInt(adj + s);
                if (m.Corner(3 * t) < 0) continue;
                bool hasU = false;
                for (int q = 0; q < 3; q++)
                {
                    int c = m.Corner(3 * t + q);
                    hasU |= c == u;
                    m.SetInt(stamp + c, pass);
                }
                if (hasU) { m.SetCorner(3 * t, -1); continue; }
                for (int q = 0; q < 3; q++) if (m.Corner(3 * t + q) == v) m.SetCorner(3 * t + q, u);
            }
            for (int q = 0; q < 11; q++) Add(ref m, 11 * u + q, m.GetFloat(11 * v + q));
            for (int q = 0; far > 0 && q < 11; q++) Add(ref m, 11 * (u + far) + q, m.GetFloat(11 * (v + far) + q));
        }
    }
}
