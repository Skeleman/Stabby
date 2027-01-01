using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const float LeastPixels = 2f;
        const int EveryFace = 63;
        const float FitTouch = 1e-4f, RoundOff = 0.2f, BlockOff = 0.16f, LogRadius = 0.91f;

        struct PieceFit
        {
            public bool Gone, Rod, Box, Disc, Coarse;
            public int Faces, Stride;
        }

        public static float LeastSize(float pixels) => pixels > 0 ? LeastPixels / pixels : 0;

        static PieceFit[] Fit(List<StructurePiece> all, int tier, float least, int shape)
        {
            int n = all.Count;
            var fits = new PieceFit[n];
            var lo = new float[n * 3];
            var hi = new float[n * 3];
            var thin = new float[n];
            var middle = new float[n];
            var area = new float[n];
            var near = new List<int>();
            for (int k = 0; k < n; k++)
            {
                var p = all[k];
                fits[k].Faces = EveryFace;
                if (tier < p.Lo || tier > p.Hi) { fits[k].Gone = true; continue; }
                float a = Math.Min(p.Sx, Math.Min(p.Sy, p.Sz)), c = Math.Max(p.Sx, Math.Max(p.Sy, p.Sz)), b = p.Sx + p.Sy + p.Sz - a - c;
                thin[k] = a; middle[k] = b; area[k] = b * c;
                fits[k].Gone = c < least;
                fits[k].Box = p.R == 0 && (CutStone(p, shape) ? p.Q >= Sawn && p.M == 0 || BlockOff * 0.5f * (p.Sx + p.Sy + p.Sz) < least : p.M > 0 && p.M != Soil || p.Coursed) && (p.Coursed || p.Unit <= 0 || ArrisR(p) < least);
                fits[k].Rod = b < least && (p.R == 0 || p.R == RoundLog || p.R == RoundStem);
                fits[k].Coarse = p.R > 0 && RoundOff * RoundRadius(p) < least;
                fits[k].Stride = ArchStride(p, least);
                for (int i = 0; i < 3; i++) { lo[3 * k + i] = float.MaxValue; hi[3 * k + i] = float.MinValue; }
                for (int c8 = 0; c8 < 8; c8++)
                {
                    Place(p, (c8 & 1) * 2 - 1, (c8 & 2) - 1, (c8 >> 2) * 2 - 1, out float x, out float y, out float z);
                    lo[3 * k] = Math.Min(lo[3 * k], x); hi[3 * k] = Math.Max(hi[3 * k], x);
                    lo[3 * k + 1] = Math.Min(lo[3 * k + 1], y); hi[3 * k + 1] = Math.Max(hi[3 * k + 1], y);
                    lo[3 * k + 2] = Math.Min(lo[3 * k + 2], z); hi[3 * k + 2] = Math.Max(hi[3 * k + 2], z);
                }
            }
            for (int k = 0; k < n; k++)
            {
                bool disc = (all[k].R == RoundLog || all[k].R == RoundPane || all[k].R == RoundPane + HalfRound) && all[k].Sx < least && !fits[k].Rod;
                if (fits[k].Gone || !(disc || fits[k].Box || fits[k].Rod && all[k].R == 0)) continue;
                near.Clear();
                for (int q = 0; q < n; q++)
                {
                    if (q == k || fits[q].Gone || all[q].R != 0 || thin[q] < least && (middle[q] < least || area[q] <= area[k])) continue;
                    bool apart = false;
                    for (int i = 0; i < 3; i++) apart |= lo[3 * q + i] > hi[3 * k + i] + least || hi[3 * q + i] < lo[3 * k + i] - least;
                    if (!apart) near.Add(q);
                }
                FitFaces(all, fits, near, k, least, disc);
            }
            return fits;
        }

        static bool CutStone(in StructurePiece p, int shape) => p.R == 0 && p.Q >= Faceted && (p.M == 0 || shape == ObjectPart.TownWall) && !p.Coursed;

        static void Place(in StructurePiece p, float ux, float uy, float uz, out float px, out float py, out float pz)
        {
            float y = 0.5f * (uy + 1) * p.Sy, dy = y - 0.5f * p.Sy, x = 0.5f * ux * p.Sx + p.L * dy, z = 0.5f * uz * (p.Sz - 2 * p.T * dy + 0.5f * p.F * ux * p.Sx) + p.B * dy;
            px = p.X + p.C * x - p.S * z; py = p.Y + y; pz = p.Z + p.S * x + p.C * z;
        }

        static float Outside(in StructurePiece p, float px, float py, float pz)
        {
            float y = py - p.Y, dx = px - p.X, dz = pz - p.Z, dy = y - 0.5f * p.Sy;
            float x = p.C * dx + p.S * dz - p.L * dy, z = p.C * dz - p.S * dx - p.B * dy;
            return Math.Max(Math.Max(-y, y - p.Sy), Math.Max(Math.Abs(x) - 0.5f * p.Sx, Math.Abs(z) - 0.5f * (p.Sz - 2 * p.T * dy + p.F * x)));
        }

        static void FitFaces(List<StructurePiece> all, PieceFit[] fits, List<int> near, int k, float least, bool disc)
        {
            var p = all[k];
            Span<float> extent = stackalloc float[] { p.Sx, p.Sy, p.Sz };
            Span<float> off = stackalloc float[6];
            int broad = p.Sx <= p.Sy && p.Sx <= p.Sz ? 0 : p.Sy <= p.Sz ? 1 : 2, flat = 0, faces = 0;
            float best = FitTouch, longest = 0;
            for (int ax = 0; ax < (disc ? 1 : 3); ax++)
            {
                if (extent[ax] >= least || !Touches(all, near, p, 2 * ax, least, out float ahead) || !Touches(all, near, p, 2 * ax + 1, least, out float back)) continue;
                flat |= 3 << (2 * ax);
                off[2 * ax] = ahead; off[2 * ax + 1] = back;
                if (Math.Abs(ahead - back) > 0.5f * extent[ax] || ahead > FitTouch != back > FitTouch) faces |= 1 << (ahead > back ? 2 * ax : 2 * ax + 1);
                else if (ax == broad && ahead > FitTouch) faces |= 3 << (2 * ax);
            }
            if (disc && flat == 0) return;
            for (int f = 0; f < 6; f++) if ((faces >> f & 1) != 0) best = Math.Max(best, off[f]);
            for (int f = 0; f < 6 && !disc; f++)
                if ((flat >> f & 1) != 0 ? off[f] > best : flat == 0 || !Touches(all, near, p, f, least, out float rim) || rim > best) faces |= 1 << f;
            for (int f = 0; f < 6; f++)
            {
                if ((faces >> f & 1) == 0) continue;
                FaceSize(p, f, out float u, out float v);
                if (Math.Min(u, v) < FitTouch || Hidden(all, fits, near, p, f, least)) faces &= ~(1 << f);
                else longest = Math.Max(longest, Math.Max(u, v));
            }
            fits[k].Faces = faces;
            fits[k].Gone = longest < least;
            fits[k].Disc = disc;
            if (flat != 0) { fits[k].Rod = false; fits[k].Box = !disc; }
            if (fits[k].Rod) fits[k].Box = false;
        }

        static void FaceAt(int f, float u, float v, out float x, out float y, out float z)
        {
            float sg = (f & 1) == 0 ? 1 : -1;
            int ax = f >> 1;
            x = ax == 0 ? sg : ax == 1 ? v : u;
            y = ax == 1 ? sg : ax == 2 ? v : u;
            z = ax == 2 ? sg : ax == 0 ? v : u;
        }

        static float Apart(in StructurePiece p, int f, float u0, float v0, float u1, float v1)
        {
            FaceAt(f, u0, v0, out float x, out float y, out float z);
            Place(p, x, y, z, out float ax, out float ay, out float az);
            FaceAt(f, u1, v1, out x, out y, out z);
            Place(p, x, y, z, out float bx, out float by, out float bz);
            return (float)Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by) + (az - bz) * (az - bz));
        }

        static void FaceSize(in StructurePiece p, int f, out float u, out float v)
        {
            u = Math.Max(Apart(p, f, -1, -1, 1, -1), Apart(p, f, -1, 1, 1, 1));
            v = Math.Max(Apart(p, f, -1, -1, -1, 1), Apart(p, f, 1, -1, 1, 1));
        }

        static float Clearance(List<StructurePiece> all, List<int> near, in StructurePiece p, int f, float u, float v)
        {
            FaceAt(f, u, v, out float x, out float y, out float z);
            Place(p, x, y, z, out float px, out float py, out float pz);
            float d = float.MaxValue;
            foreach (int q in near) d = Math.Min(d, Outside(all[q], px, py, pz));
            return d;
        }

        static bool Touches(List<StructurePiece> all, List<int> near, in StructurePiece p, int f, float least, out float middle)
        {
            middle = 0;
            if (near.Count == 0) return false;
            FaceSize(p, f, out float u, out float v);
            int nu = 1 + (int)Math.Ceiling(u / least), nv = 1 + (int)Math.Ceiling(v / least);
            var cells = new float[nu * nv];
            for (int i = 0; i <= nu; i++)
                for (int j = 0; j <= nv; j++)
                {
                    if (Clearance(all, near, p, f, 2f * i / nu - 1, 2f * j / nv - 1) >= least) return false;
                    if (i < nu && j < nv) cells[i * nv + j] = Clearance(all, near, p, f, (2f * i + 1) / nu - 1, (2f * j + 1) / nv - 1);
                }
            Array.Sort(cells);
            middle = cells[cells.Length / 2];
            return true;
        }

        static bool Hidden(List<StructurePiece> all, PieceFit[] fits, List<int> near, in StructurePiece p, int f, float least)
        {
            if (near.Count == 0) return false;
            FaceSize(p, f, out float u, out float v);
            float out1 = 1 + 4 * FitTouch / Math.Max((f >> 1) == 0 ? p.Sx : (f >> 1) == 1 ? p.Sy : p.Sz, FitTouch);
            int nu = 1 + (int)Math.Ceiling(u / least), nv = 1 + (int)Math.Ceiling(v / least);
            for (int i = 0; i <= nu; i++)
                for (int j = 0; j <= nv; j++)
                {
                    FaceAt(f, (1 - FitTouch) * (2f * i / nu - 1), (1 - FitTouch) * (2f * j / nv - 1), out float x, out float y, out float z);
                    if ((f >> 1) == 0) x *= out1; else if ((f >> 1) == 1) y *= out1; else z *= out1;
                    Place(p, x, y, z, out float px, out float py, out float pz);
                    bool covered = false;
                    foreach (int q in near)
                        if (fits[q].Box && Outside(all[q], px, py, pz) < -0.5f * FitTouch) { covered = true; break; }
                    if (!covered) return false;
                }
            return true;
        }

        static float[] RodMesh(in StructurePiece p, out int[] idx, out float[] lift)
        {
            int c = p.Sx >= p.Sy && p.Sx >= p.Sz ? 0 : p.Sy >= p.Sz ? 1 : 2, a = (c + 1) % 3, b = (c + 2) % 3;
            float[] ca = c == 0 ? new[] { 1.4f, -1f, -1f } : new[] { -1.2f, 1.2f, 0f }, cb = c == 0 ? new[] { 0f, 1.2f, -1.2f } : new[] { -1f, -1f, 1.4f };
            var u = new float[18];
            lift = p.R > 0 ? new[] { 8f, 8f, 8f, 8f, 8f, 8f } : null;
            idx = new int[18];
            for (int k = 0; k < 3; k++)
            {
                for (int e = 0; e < 2; e++) { int o = 3 * (2 * k + e); u[o + c] = 2 * e - 1; u[o + a] = ca[k]; u[o + b] = cb[k]; }
                int i = 2 * k, j = 2 * ((k + 1) % 3), t = 6 * k;
                idx[t] = i; idx[t + 1] = j; idx[t + 2] = j + 1; idx[t + 3] = i; idx[t + 4] = j + 1; idx[t + 5] = i + 1;
            }
            return u;
        }

        static float[] DiscMesh(in StructurePiece p, int faces, int stride, out int[] idx, out float[] lift)
        {
            bool half = p.R == RoundPane + HalfRound, log = p.R == RoundLog;
            int n = (half ? 16 : 32) / stride + (half ? 1 : 0), cap = log ? n + 1 : n, tris = log ? n : n - 2, sides = (faces & 1) + (faces >> 1 & 1), at = 0, ix = 0;
            var u = new float[3 * cap * sides];
            lift = log ? new float[cap * sides] : null;
            idx = new int[3 * tris * sides];
            for (int f = 0; f < 2; f++)
            {
                if ((faces >> f & 1) == 0) continue;
                int first = at;
                float x = f == 0 ? 1 : -1, r = log ? LogRadius : 1;
                if (log) { u[3 * at] = x; lift[at++] = 4; }
                for (int i = 0; i < n; i++)
                {
                    RoundDir(i * stride, 32, out float c, out float s);
                    u[3 * at] = x; u[3 * at + 1] = half ? 2 * s - 1 : r * s; u[3 * at + 2] = r * c;
                    if (log) lift[at] = 7;
                    at++;
                }
                for (int i = 0; i < tris; i++)
                {
                    int a = first + 1 + i, b = log ? first + 1 + (i + 1) % n : a + 1;
                    idx[ix++] = first; idx[ix++] = f == 0 ? b : a; idx[ix++] = f == 0 ? a : b;
                }
            }
            return u;
        }

        static float RoundRadius(in StructurePiece p) => p.R >= RoundPane + HalfRound ? Math.Max(p.Sy, 0.5f * p.Sz) : p.R == RoundStem || p.R == RoundSnag || p.R == RoundDome ? 0.5f * Math.Max(p.Sx, p.Sz) : 0.5f * Math.Max(p.Sy, p.Sz);

        static int ArchStride(in StructurePiece p, float least)
        {
            float off = 2 * RoundRadius(p) / least;
            return off * (1 - Cos16(2)) < 1 ? 4 : off * (1 - Cos16(1)) < 1 ? 2 : 1;
        }

        static float[] PlainBox(in StructurePiece p, StructurePiece[] all, int tier, out float[] lit)
        {
            lit = null;
            float r = p.R != 0 || p.Coursed || p.Unit <= 0 || p.M == 0 ? 0 : ArrisR(p);
            if (r <= 0 || !Eased(p, all, tier, r, out bool nx, out bool px, out bool nz, out bool pz, out bool top)) return UnitBox;
            float fi = Stucco(p) ? 0 : 2 * FlushInsetM * p.Unit;
            var u = (float[])UnitBox.Clone();
            lit = new float[u.Length];
            for (int v = 0; v < u.Length; v += 3)
            {
                int ax = v / 24;
                for (int k = 0; k < 3; k++)
                {
                    bool eased = k == 0 ? (u[v] < 0 ? nx : px) : k == 1 ? u[v + 1] > 0 && top : u[v + 2] < 0 ? nz : pz;
                    float sg = Math.Sign(u[v + k]), size = k == 0 ? p.Sx : k == 1 ? p.Sy : p.Sz;
                    if (eased) u[v + k] -= sg * fi / size;
                    lit[v + k] = eased && k != ax ? u[v + k] - sg * 2 * r / size : u[v + k];
                }
            }
            return u;
        }
    }
}
