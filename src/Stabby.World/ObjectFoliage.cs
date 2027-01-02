using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class ObjectFoliage
    {
        public const int CellsAcross = LeafCells.Across;
        public const int BroadLeaves = LeafCells.BroadLeaves, Needles = LeafCells.Needles, ShrubLeaves = LeafCells.ShrubLeaves, Reeds = LeafCells.Reeds, Fronds = LeafCells.Fronds, Blooms = LeafCells.Blooms;
        public const float TrunkRadius = 0.022f, TipRadius = 0.07f, TipDroop = 0.05f, Sink = 0.02f;
        static readonly float[] SideCos = { -0.5f, 0f, 0.30901699f, 0.5f, 0.6234898f, 0.70710678f };
        static readonly float[] SideSin = { 0.8660254f, 1f, 0.95105652f, 0.8660254f, 0.7818315f, 0.70710678f };

        public struct V
        {
            public float X, Y, Z;
            public V(float x, float y, float z) { X = x; Y = y; Z = z; }
            public static V operator +(V a, V b) => new V(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
            public static V operator -(V a, V b) => new V(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
            public static V operator -(V a) => new V(-a.X, -a.Y, -a.Z);
            public static V operator *(V a, float s) => new V(a.X * s, a.Y * s, a.Z * s);
            public static float Dot(V a, V b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
            public static V Cross(V a, V b) => new V(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
            public float Length => (float)Math.Sqrt(X * X + Y * Y + Z * Z);
            public V Norm() { float l = Length; return l > 1e-6f ? this * (1f / l) : new V(0, 1, 0); }
            public float Flat => (float)Math.Sqrt(X * X + Z * Z);
        }

        sealed class Limb
        {
            public readonly List<V> P = new List<V>();
            public readonly List<float> R = new List<float>();
            public float Bend0, Bend1, Phase;
            public int Depth;
            public bool Bare, Point, Blunt, Strand, Root;
            public V Axis, Stem;
            public float Join, Wrap;
            public TreeHull Hull;
            public TreeBlade Blade;
            public float Order;
            public bool Fin;

            public V Joined(V p, V n, float t)
            {
                if (t >= Join) return n;
                var side = p - Axis;
                side = side - Stem * V.Dot(side, Stem);
                return side.Length < 1e-5f ? n : (n * (t / Join) + side.Norm() * (1f - t / Join)).Norm();
            }

            public float Leafy = 1, From;
            public float Bend(float t) => Bend0 + (Bend1 - Bend0) * t * (float)Math.Sqrt(t);
            public V At(float t, out V dir)
            {
                float f = t * (P.Count - 1);
                int i = Math.Min(P.Count - 2, (int)f);
                dir = (P[i + 1] - P[i]).Norm();
                return P[i] + (P[i + 1] - P[i]) * (f - i);
            }
            public float Radius(float t)
            {
                float f = t * (R.Count - 1);
                int i = Math.Min(R.Count - 2, (int)f);
                return R[i] + (R[i + 1] - R[i]) * (f - i);
            }
            public Limb Every(int step)
            {
                var l = new Limb { Bend0 = Bend0, Bend1 = Bend1, Phase = Phase, Depth = Depth, Point = Point, Blunt = Blunt, From = From, Axis = Axis, Stem = Stem, Join = Join, Wrap = Wrap };
                int n = Math.Max(2, (P.Count - 1 + step - 1) / step + 1);
                for (int i = 0; i < n; i++)
                {
                    float t = Blunt && n > 2 && i == n - 2 ? (P.Count - 2f) / (P.Count - 1f) : i / (n - 1f);
                    l.P.Add(At(t, out _));
                    l.R.Add(Radius(t));
                }
                return l;
            }
            public float Length()
            {
                float l = 0;
                for (int i = 1; i < P.Count; i++) l += (P[i] - P[i - 1]).Length;
                return l;
            }
        }

        static readonly TreeLeaves ShrubLeafing = new TreeLeaves
        {
            Cell = ShrubLeaves, Card = 0.24f, Width = 1f, Along = 0.45f, Lift = 0.3f, Jitter = 0.55f, From = 0.3f, AoLow = 0.16f,
            Cards = new[] { 150, 56, 18 }, Sides = new[] { new[] { 5, 3 }, new[] { 3, 0 }, new[] { 0, 0 } },
        };

        sealed class Out
        {
            public readonly List<float> P = new List<float>(), N = new List<float>(), U = new List<float>(), W = new List<float>(), X = new List<float>();
            public readonly List<int> I = new List<int>();
            public int Count => P.Count / 3;
            public bool Pin;
            public V At;
            public float Thin = 1;
            [ThreadStatic] static Out shared;

            public static Out Shared()
            {
                var o = shared ??= new Out();
                o.P.Clear(); o.N.Clear(); o.U.Clear(); o.W.Clear(); o.X.Clear(); o.I.Clear();
                o.Pin = false;
                return o;
            }

            public void Add(V p, V n, float u, float v, float ao, float leaf, float bend, float flutter, float phase, float flutterPhase)
            {
                P.Add(p.X); P.Add(p.Y); P.Add(p.Z);
                N.Add(n.X); N.Add(n.Y); N.Add(n.Z);
                U.Add(u); U.Add(v); U.Add(ao); U.Add(leaf);
                W.Add(bend); W.Add(flutter); W.Add(phase); W.Add(flutterPhase);
                var q = Pin ? At : p;
                X.Add(q.X); X.Add(q.Y); X.Add(q.Z); X.Add(Pin ? Thin : 1f);
            }

            public void Tri(int a, int b, int c) { I.Add(a); I.Add(b); I.Add(c); }

            public ObjectMesh Finish(float scale)
            {
                var pos = P.ToArray();
                for (int i = 0; i < pos.Length; i++) pos[i] *= scale;
                var uv = U.ToArray();
                for (int i = 0; i < uv.Length; i += 4) if (uv[i + 3] < 0.5f) { uv[i] *= scale; uv[i + 1] *= scale; }
                var pivots = X.ToArray();
                for (int i = 0; i < pivots.Length; i += 4) { pivots[i] *= scale; pivots[i + 1] *= scale; pivots[i + 2] *= scale; }
                return new ObjectMesh { Positions = pos, Normals = N.ToArray(), Indices = I.ToArray(), Uvs = uv, Winds = W.ToArray(), Pivots = pivots };
            }
        }

        static V Unit(ref Rng rng)
        {
            while (true)
            {
                var v = new V(rng.Range(-1f, 1f), rng.Range(-1f, 1f), rng.Range(-1f, 1f));
                float l = V.Dot(v, v);
                if (l > 1e-4f && l <= 1f) return v * (1f / (float)Math.Sqrt(l));
            }
        }

        static V Flat(ref Rng rng)
        {
            var u = Unit(ref rng);
            return new V(u.X, 0, u.Z).Norm();
        }

        static V Side(V d)
        {
            var a = Math.Abs(d.Y) < 0.9f ? new V(0, 1, 0) : new V(1, 0, 0);
            return V.Cross(d, a).Norm();
        }

        static V Around(V a, float f)
        {
            var up = new V(0, 1, 0);
            float x = f * 4f;
            int q = ((int)x % 4 + 4) % 4;
            float r = x - (float)Math.Floor(x);
            var d = (a * (1 - r) + V.Cross(up, a) * r).Norm();
            for (int i = 0; i < q; i++) d = V.Cross(up, d);
            return d;
        }

        static void Tube(Out o, Limb l, int sides, bool dark)
        {
            if (sides < 3) return;
            int s = Math.Min(8, sides) - 3;
            float cs = SideCos[s], sn = SideSin[s];
            int rings = l.P.Count, first = o.Count;
            var a = Side((l.P[1] - l.P[0]).Norm());
            int body = l.Point ? rings - 1 : rings;
            float along = 0;
            for (int r = 0; r < body; r++)
            {
                var d = r == 0 ? (l.P[1] - l.P[0]).Norm() : r == rings - 1 ? (l.P[r] - l.P[r - 1]).Norm() : (l.P[r + 1] - l.P[r - 1]).Norm();
                a = (a - d * V.Dot(a, d)).Norm();
                var b = V.Cross(d, a);
                if (r > 0) along += (l.P[r] - l.P[r - 1]).Length;
                float t = r / (float)(rings - 1), rad = l.R[r], c = 1, si = 0;
                float bend = l.Bend(t), ao = !dark || l.Depth == 0 ? 0.35f + 0.5f * t : 0.15f + 0.3f * t;
                if (t < l.From) ao += (0.85f - ao) * (1f - t / l.From);
                for (int k = 0; k <= sides; k++)
                {
                    var n = a * c + b * si;
                    o.Add(l.P[r] + n * rad, l.Joined(l.P[r] + n * rad, n, t), k / (float)sides * 6.2831853f * (l.Wrap > 0 ? l.Wrap : rad), along, ao, dark ? 0.25f : 0, bend, 0, l.Phase, 0);
                    float nc = c * cs - si * sn;
                    si = c * sn + si * cs;
                    c = nc;
                }
            }
            int ring = sides + 1;
            for (int r = 0; r + 1 < body; r++)
                for (int k = 0; k < sides; k++)
                {
                    int i0 = first + r * ring + k, i1 = i0 + 1, j0 = i0 + ring, j1 = j0 + 1;
                    o.Tri(i0, j0, j1);
                    o.Tri(i0, j1, i1);
                }
            if (!l.Point) return;
            var tip = (l.P[rings - 1] - l.P[rings - 2]).Norm();
            int apex = o.Count, last = first + (body - 1) * ring;
            along += (l.P[rings - 1] - l.P[rings - 2]).Length;
            o.Add(l.P[rings - 1], tip, 0, along, !dark || l.Depth == 0 ? 0.85f : 0.45f, dark ? 0.25f : 0, l.Bend(1), 0, l.Phase, 0);
            for (int k = 0; k < sides; k++) o.Tri(last + k, apex, last + k + 1);
        }

        static void Hull(Out o, Limb l, int lod, int cell)
        {
            float wide = l.Hull.Width[lod];
            int rings = l.Hull.Rings, sides = l.Hull.Sides, first = o.Count;
            o.Pin = true;
            o.Thin = lod + 1 < Levels ? l.Hull.Width[lod + 1] / wide : 1f;
            float cs = SideCos[sides - 3], sn = SideSin[sides - 3];
            var (u, v) = Solid(cell);
            var a = Side((l.P[l.P.Count - 1] - l.P[0]).Norm());
            for (int r = 0; r < rings; r++)
            {
                float t = r / (rings - 1f), rad = l.Radius(t) * wide * (r == 0 ? 0.35f : 1f), c = 1, si = 0;
                var at = l.At(t, out var d);
                a = (a - d * V.Dot(a, d)).Norm();
                var b = V.Cross(d, a);
                float ao = l.Hull.Ao * (0.7f + 0.3f * t), bend = l.Bend(t);
                int around = r == rings - 1 ? 1 : sides;
                o.At = at;
                for (int k = 0; k < around; k++)
                {
                    var n = a * c + b * si;
                    o.Add(at + n * rad, around == 1 ? d : n, u, v, ao, 1f, bend, 0, l.Phase, 0);
                    float nc = c * cs - si * sn;
                    si = c * sn + si * cs;
                    c = nc;
                }
            }
            o.Pin = false;
            for (int r = 0; r + 1 < rings; r++)
                for (int k = 0; k < sides; k++)
                {
                    int i0 = first + r * sides + k, i1 = first + r * sides + (k + 1) % sides;
                    if (r + 2 == rings) { o.Tri(i0, first + (rings - 1) * sides, i1); continue; }
                    o.Tri(i0, i0 + sides, i1 + sides);
                    o.Tri(i0, i1 + sides, i1);
                }
        }

        static void Blade(Out o, Limb l, int lod, float grow, float aoLow)
        {
            var b = l.Blade;
            int rows = b.Rows[lod], across = b.Fold > 0 ? 3 : 2, first = o.Count;
            float du = 1f / CellsAcross, e = 0.004f;
            float u0 = (b.Cell % CellsAcross) * du + e, v0 = (b.Cell / CellsAcross) * du + e, span = du - 2 * e;
            float half = 0.5f * b.Width * l.Length() * grow, tag = 1f + 0.18f * (2f * l.Phase - 1f);
            var run = l.P[l.P.Count - 1] - l.P[0];
            var side = (Side(run.Norm()) + new V(0, 0.5f * l.Phase - 0.25f, 0)).Norm();
            for (int k = 0; k <= rows; k++)
            {
                float s = k / (float)rows, t = b.From + (1f - b.From) * s;
                var at = l.At(t, out var dir);
                var over = V.Cross(side, dir).Norm();
                if (over.Y < 0) over = -over;
                var n = (over * 0.75f + new V(0, 0.25f, 0)).Norm();
                float under = dir.Y < 0 ? 1f + 0.5f * dir.Y : 1f;
                float ao = (aoLow + (1f - aoLow) * (float)Math.Sqrt(s)) * under, bend = l.Bend(t), flutter = 0.1f + 0.9f * s;
                for (int c = 0; c < across; c++)
                {
                    float x = 2f * c / (across - 1f) - 1f;
                    var p = at + side * (x * half * (float)Math.Sqrt(1f - b.Fold * b.Fold)) + over * (Math.Abs(x) * half * b.Fold);
                    o.Add(p, (n - side * (x * b.Fold)).Norm(), u0 + span * (0.5f + 0.5f * x), v0 + span * s, ao, tag, bend, flutter, l.Phase, l.Order);
                }
            }
            for (int k = 0; k < rows; k++)
                for (int c = 0; c + 1 < across; c++)
                {
                    int a = first + k * across + c;
                    o.Tri(a, a + 1, a + across + 1);
                    o.Tri(a, a + across + 1, a + across);
                }
        }

        static void Fin(Out o, Limb l, int lod)
        {
            int runs = l.P.Count - 1 - lod, first = o.Count;
            for (int k = 0; k <= runs; k++)
            {
                float t = k / (float)runs;
                var at = l.At(t, out var dir);
                var side = new V(-dir.Z, 0, dir.X).Norm();
                var foot = new V(at.X, Math.Min(at.Y, l.P[l.P.Count - 1].Y), at.Z);
                float half = l.Radius(t), x = (at - l.P[0]).Flat;
                for (int s = -1; s <= 1; s += 2)
                {
                    o.Add(at, (side * s + new V(0, 0.5f, 0)).Norm(), x, at.Y, 0.9f, 0, l.Bend(t), 0, l.Phase, 0);
                    o.Add(foot + side * (s * half), side * s, x, foot.Y, 0.35f, 0, 0, 0, l.Phase, 0);
                }
            }
            for (int k = 0; k < runs; k++)
            {
                int a = first + 4 * k;
                o.Tri(a, a + 1, a + 5);
                o.Tri(a, a + 5, a + 4);
                o.Tri(a + 2, a + 7, a + 3);
                o.Tri(a + 2, a + 6, a + 7);
            }
        }

        static void Card(Out o, V at, V up, V face, float size, float width, int cell, bool flip, V center, float crownH, float crownV, float bend, float phase, float flutterPhase, float aoLow, V wobble, float fold = 0f)
        {
            var right = V.Cross(up, face).Norm() * (0.5f * size * width);
            var lift = up * size;
            var foot = at - up * (0.12f * size);
            float du = 1f / CellsAcross, e = 0.004f;
            float u0 = (cell % CellsAcross) * du + e, u1 = u0 + du - 2 * e;
            float v0 = (cell / CellsAcross) * du + e, v1 = v0 + du - 2 * e;
            if (flip) { float tmp = u0; u0 = u1; u1 = tmp; }
            int first = o.Count;
            float cluster = phase * 7.13f, tag = 1f + 0.3f * (0.75f * (2f * (cluster - (float)Math.Floor(cluster)) - 1f) + 0.25f * (2f * flutterPhase - 1f));
            int across = fold > 0 ? 3 : 2, corners = 2 * across;
            var back = face * ((V.Dot(face, at - center) < 0 ? 0.5f : -0.5f) * size * width * fold);
            if (fold > 0) right = right * (float)Math.Sqrt(1f - fold * fold);
            for (int k = 0; k < corners; k++)
            {
                bool low = k < across;
                int c = low ? k : corners - 1 - k;
                var p = c == 0 ? foot - right : c == across - 1 ? foot + right : foot;
                if (!low) p = p + lift;
                if (fold > 0 && c != 1) p = p + back;
                var radial = (p - center).Norm();
                var f = V.Dot(face, radial) < 0 ? -face : face;
                var n = (f * 0.35f + radial * 0.65f + wobble).Norm();
                var d = p - center;
                float h = d.Flat / Math.Max(1e-3f, crownH), y = d.Y / Math.Max(1e-3f, crownV);
                float depth = Math.Min(1f, h * h + y * y), lit = 0.7f + 0.3f * Math.Max(0f, Math.Min(1f, 0.5f + 0.5f * y));
                o.Add(p, n, c == 0 ? u0 : c == across - 1 ? u1 : 0.5f * (u0 + u1), low ? v0 : v1, aoLow + (1f - aoLow) * depth * lit, tag, bend, low ? 0.15f : 1f, phase, flutterPhase);
            }
            for (int c = 0; c + 1 < across; c++)
            {
                int far = first + corners - 1 - c;
                o.Tri(first + c, first + c + 1, far - 1);
                o.Tri(first + c, far - 1, far);
            }
        }

        public static ObjectMesh Reed(ulong key, int lod) => Grown(ObjectPart.Reed, key, 0, lod, false, (l, grow, keep) => Reed(key, l, grow));

        static ObjectMesh Reed(ulong key, int lod, float grow)
        {
            int[] counts = { 9, 6, 3 }, rows = { 3, 2, 1 };
            lod = Math.Max(0, Math.Min(counts.Length - 1, lod));
            var rng = new Rng(Rng.Mix(key ^ 0x4F1BBCDCBFA53E0BUL));
            var o = Out.Shared();
            float du = 1f / CellsAcross, e = 0.004f;
            float u0 = (Reeds % CellsAcross) * du + e, v0 = (Reeds / CellsAcross) * du + e, span = du - 2 * e;
            int r = rows[lod];
            for (int c = 0; c < counts[0]; c++)
            {
                var face = Flat(ref rng);
                var lean = Flat(ref rng) * rng.Range(0.04f, 0.2f);
                var foot = new V(rng.Range(-0.14f, 0.14f), 0, rng.Range(-0.14f, 0.14f));
                float h = rng.Range(0.7f, 1f), width = rng.Range(0.42f, 0.6f) * grow, phase = rng.NextFloat(), flutterPhase = rng.NextFloat();
                bool flip = rng.NextFloat() < 0.5f;
                if (c >= counts[lod]) continue;
                var right = new V(-face.Z, 0, face.X) * (0.5f * width * h);
                var outward = new V(foot.X, 0, foot.Z).Length > 1e-3f ? new V(foot.X, 0, foot.Z).Norm() : face;
                float tag = 1f + 0.15f * (2f * phase - 1f);
                int first = o.Count;
                for (int k = 0; k <= r; k++)
                {
                    float y = k / (float)r;
                    var mid = foot + new V(0, h * y, 0) + lean * (h * y * y);
                    var n = (face * 0.4f + outward * 0.45f + new V(0, 0.35f + 0.3f * y, 0)).Norm();
                    float v = v0 + span * y, ao = 0.3f + 0.7f * y, bend = y * y, flutter = 0.15f + 0.85f * y;
                    o.Add(mid - right, n, flip ? u0 + span : u0, v, ao, tag, bend, flutter, phase, flutterPhase);
                    o.Add(mid + right, n, flip ? u0 : u0 + span, v, ao, tag, bend, flutter, phase, flutterPhase);
                }
                for (int k = 0; k < r; k++)
                {
                    int a = first + 2 * k;
                    o.Tri(a, a + 1, a + 3);
                    o.Tri(a, a + 3, a + 2);
                }
            }
            return o.Finish(1f);
        }

        public static ObjectMesh Fern(ulong key, int lod) => Grown(ObjectPart.Fern, key, 0, lod, false, (l, grow, keep) => Fern(key, l, grow));

        static ObjectMesh Fern(ulong key, int lod, float grow)
        {
            int[] counts = { 16, 10, 5 }, rows = { 8, 4, 2 };
            lod = Math.Max(0, Math.Min(counts.Length - 1, lod));
            var rng = new Rng(Rng.Mix(key ^ 0x2545F4914F6CDD1DUL));
            var o = Out.Shared();
            float du = 1f / CellsAcross, e = 0.004f;
            float u0 = (Fronds % CellsAcross) * du + e, v0 = (Fronds / CellsAcross) * du + e, span = du - 2 * e;
            int r = rows[lod];
            float turn = rng.NextFloat();
            for (int c = 0; c < counts[0]; c++)
            {
                var outward = Around(new V(1, 0, 0), turn + (c + rng.Range(-0.35f, 0.35f)) / counts[0]);
                bool inner = c % 3 == 0;
                float len = rng.Range(0.72f, 1f) * (inner ? 0.7f : 1f), rise = rng.Range(1.3f, 1.75f) * (inner ? 1.35f : 1f), droop = rng.Range(0.2f, 0.42f) * (inner ? 0.5f : 1f);
                float width = rng.Range(0.2f, 0.26f) * grow, tilt = rng.Range(-0.3f, 0.3f), phase = rng.NextFloat(), flutterPhase = rng.NextFloat();
                bool flip = rng.NextFloat() < 0.5f;
                if (c >= counts[lod]) continue;
                var side = new V(-outward.Z, tilt, outward.X).Norm();
                var foot = outward * 0.03f;
                float tag = 1f + 0.18f * (2f * phase - 1f);
                int first = o.Count;
                for (int k = 0; k <= r; k++)
                {
                    float s = k / (float)r;
                    var mid = foot + outward * (len * (0.12f + 0.88f * s) * s) + new V(0, len * (rise * s - (rise * 0.5f + droop) * s * s), 0);
                    var tangent = (outward * (len * (0.12f + 1.76f * s)) + new V(0, len * (rise - 2f * (rise * 0.5f + droop) * s), 0)).Norm();
                    var n = (V.Cross(side, tangent).Norm() * 0.7f + outward * 0.2f + new V(0, 0.3f, 0)).Norm();
                    if (n.Y < 0) n = -n;
                    float taper = (float)Math.Sqrt(Math.Min(1f, s / 0.14f + 0.12f)) * (float)FMath.Pow(1f - 0.94f * s, 0.85f);
                    float half = 0.5f * width * len * taper;
                    float under = tangent.Y < 0 ? 1f + 0.9f * tangent.Y : 1f;
                    float v = v0 + span * s, ao = (0.2f + 0.8f * (float)Math.Sqrt(s)) * under, bend = s * s, flutter = 0.1f + 0.9f * s;
                    o.Add(mid - side * half, n, flip ? u0 + span : u0, v, ao, tag, bend, flutter, phase, flutterPhase);
                    o.Add(mid + side * half, n, flip ? u0 : u0 + span, v, ao, tag, bend, flutter, phase, flutterPhase);
                }
                for (int k = 0; k < r; k++)
                {
                    int a = first + 2 * k;
                    o.Tri(a, a + 1, a + 3);
                    o.Tri(a, a + 3, a + 2);
                }
            }
            return o.Finish(1f);
        }

        public static ObjectMesh Wildflowers(ulong key, int lod) => Grown(ObjectPart.Wildflowers, key, 0, lod, false, (l, grow, keep) => Wildflowers(key, l, grow));

        static ObjectMesh Wildflowers(ulong key, int lod, float grow)
        {
            int[] counts = { 9, 5, 3 }, rows = { 3, 2, 1 };
            lod = Math.Max(0, Math.Min(counts.Length - 1, lod));
            var rng = new Rng(Rng.Mix(key ^ 0x9FB21C651E98DF25UL));
            var o = Out.Shared();
            float du = 1f / CellsAcross, e = 0.004f;
            float u0 = (Blooms % CellsAcross) * du + e, v0 = (Blooms / CellsAcross) * du + e, span = du - 2 * e;
            int r = rows[lod];
            float turn = rng.NextFloat();
            for (int c = 0; c < counts[0]; c++)
            {
                var face = Around(new V(1, 0, 0), turn + (c + rng.Range(-0.3f, 0.3f)) / counts[0]);
                var lean = Flat(ref rng) * rng.Range(0.03f, 0.14f);
                var foot = new V(rng.Range(-0.3f, 0.3f), 0, rng.Range(-0.3f, 0.3f));
                float h = rng.Range(0.72f, 1f), width = rng.Range(0.75f, 1f) * grow, phase = rng.NextFloat(), flutterPhase = rng.NextFloat();
                bool flip = rng.NextFloat() < 0.5f;
                if (c >= counts[lod]) continue;
                var right = new V(-face.Z, 0, face.X) * (0.5f * width * h);
                float tag = 1f + 0.12f * (2f * phase - 1f);
                int first = o.Count;
                for (int k = 0; k <= r; k++)
                {
                    float y = k / (float)r;
                    var mid = foot + new V(0, h * y, 0) + lean * (h * y * y);
                    var n = (face * 0.35f + new V(0, 0.5f + 0.3f * y, 0)).Norm();
                    float v = v0 + span * y, ao = 0.3f + 0.7f * y, bend = y * y, flutter = 0.2f + 0.8f * y;
                    o.Add(mid - right, n, flip ? u0 + span : u0, v, ao, tag, bend, flutter, phase, flutterPhase);
                    o.Add(mid + right, n, flip ? u0 : u0 + span, v, ao, tag, bend, flutter, phase, flutterPhase);
                }
                for (int k = 0; k < r; k++)
                {
                    int a = first + 2 * k;
                    o.Tri(a, a + 1, a + 3);
                    o.Tri(a, a + 3, a + 2);
                }
            }
            return o.Finish(1f);
        }

        static Limb Grow(ref Rng rng, V start, V dir, float length, int points, float r0, float r1, float curl, V pull, float bend0, float bend1, float phase, int depth)
        {
            var l = new Limb { Bend0 = bend0, Bend1 = bend1, Phase = phase, Depth = depth };
            var p = start;
            var d = dir.Norm();
            float step = length / (points - 1);
            for (int i = 0; i < points; i++)
            {
                l.P.Add(p);
                l.R.Add(r0 + (r1 - r0) * (i / (float)(points - 1)));
                d = (d + pull * (step * 1.2f) + Unit(ref rng) * curl).Norm();
                p = p + d * step;
            }
            return l;
        }

        static Limb Tip(Limb l)
        {
            int n = l.P.Count;
            float r0 = l.R[0], drop = TipDroop * l.Length();
            for (int i = 1; i < n; i++)
            {
                float u = i / (float)(n - 1), e = 1 - u;
                l.R[i] = i == n - 1 ? 0 : r0 * (TipRadius + (1 - TipRadius) * (float)Math.Sqrt(e * Math.Sqrt(e)));
                l.P[i] = l.P[i] - new V(0, drop * u * u, 0);
            }
            l.Point = true;
            return l;
        }

        static void Twigs(ref Rng rng, List<Limb> limbs, Limb parent, int count, float tMin, float tMax, float lenMin, float lenMax, float spread, V pull, float tipBend, bool point = true)
        {
            for (int k = 0; k < count; k++)
            {
                float t = rng.Range(tMin, tMax);
                var at = parent.At(t, out var pd);
                var side = V.Cross(pd, Unit(ref rng)).Norm();
                var d = (pd * (1 - spread) + side * spread).Norm();
                var twig = Grow(ref rng, at, d, rng.Range(lenMin, lenMax), 3, parent.Radius(t) * 0.65f, 0.0025f, 0.15f, pull, parent.Bend(t), tipBend, parent.Phase, parent.Depth + 1);
                limbs.Add(point ? Tip(twig) : twig);
            }
        }

        public static ObjectMesh Shrub(ulong key, int lod, bool thin = true) => Grown(ObjectPart.Shrub, key, 0, lod, thin, (l, grow, keep) => Shrub(key, l, grow, keep));

        static ObjectMesh Shrub(ulong key, int lod, float grow, float keep)
        {
            var rng = new Rng(Rng.Mix(key ^ 0x6C8E9CF570932BD5UL));
            var limbs = new List<Limb>();
            int stems = rng.Range(6, 10);
            float spread = rng.Range(0.55f, 0.9f);
            for (int s = 0; s < stems; s++)
            {
                var u = Unit(ref rng);
                var d = new V(u.X * spread, Math.Abs(u.Y) * 0.5f + 0.55f, u.Z * spread);
                var start = new V(rng.Range(-0.05f, 0.05f), 0, rng.Range(-0.05f, 0.05f));
                float reach = rng.Range(0.6f, 1f);
                reach = s == 0 ? 1f : 0.35f + 1.1f * (reach - 0.6f) * (reach - 0.6f) / 0.4f + 0.2f * (s & 1);
                var stem = Tip(Grow(ref rng, start, d, reach, 5, 0.022f, 0.006f, 0.2f, new V(0, 0.15f, 0), 0, 1, rng.NextFloat(), 0));
                limbs.Add(stem);
                Twigs(ref rng, limbs, stem, rng.Range(2, 4), 0.35f, 0.8f, 0.22f, 0.4f, 0.6f, new V(0, 0.2f, 0), 1.25f);
            }
            var dead = new Rng(Rng.Mix(key ^ 0x7F4A7C15F39CC060UL));
            int bare = dead.Range(2, 5), live = limbs.Count;
            for (int k = 0; k < bare; k++)
            {
                var stem = limbs[dead.Range(0, live)];
                float t = dead.Range(0.25f, 0.6f);
                var at = stem.At(t, out var sd);
                var d = (sd + V.Cross(sd, Unit(ref dead)).Norm() * 0.6f + new V(0, 0.45f, 0)).Norm();
                var twig = Grow(ref dead, at, d, dead.Range(0.22f, 0.4f), 4, stem.Radius(t) * 0.5f, 0.002f, 0.25f, new V(0, -0.05f, 0), stem.Bend(t), 0.9f, stem.Phase, stem.Depth + 1);
                twig.Bare = true;
                limbs.Insert(0, twig);
            }
            return Leaves(key, lod, limbs, ShrubLeafing, false, false, grow, keep);
        }

        public static ObjectMesh Tree(int shape, ulong key, int lod, TreeForm tree, bool thin = true) => Grown(shape, key, tree.Print(), lod, thin, (l, grow, keep) => Tree(key, l, tree, grow, keep));

        static ObjectMesh Tree(ulong key, int lod, TreeForm tree, float grow, float keep)
        {
            var limbs = new List<Limb>();
            if (tree.Stems != null) Stems(key, limbs, tree, tree.Stems);
            else Stem(key, limbs, tree);
            if (tree.Strands != null) Strands(key, limbs, tree.Strands);
            if (tree.Wind != null) Blow(key, limbs, tree.Wind);
            if (tree.Canopy != null) Press(limbs, tree.Canopy);
            return Leaves(key, lod, limbs, tree.Leaves, true, tree.Bark == TreeForm.FlakyBark, grow, keep);
        }

        static void Stem(ulong key, List<Limb> limbs, TreeForm tree)
        {
            var trunk = tree.Leaders != null ? Leaders(key, limbs, tree, tree.Leaders) : tree.Scaffolds != null ? Scaffolds(key, limbs, tree, tree.Scaffolds) : tree.Whorls != null ? Whorls(key, limbs, tree, tree.Whorls) : Rosette(key, limbs, tree, tree.Rosette);
            Flare(limbs, key, trunk, tree.Roots);
        }

        static void Stems(ulong key, List<Limb> limbs, TreeForm tree, TreeStems h)
        {
            var rng = Rng.Stream(key, "tree-stems");
            int count = h.Count.Pick(ref rng);
            var spin = Flat(ref rng);
            for (int s = 0; s < count; s++)
            {
                int first = limbs.Count;
                Stem(s == 0 ? key : Rng.Mix(key ^ (0xC2B2AE3D27D4EB4FUL + (ulong)s)), limbs, tree);
                if (count == 1) return;
                var side = Around(spin, (s + rng.Range(-0.25f, 0.25f)) / count);
                float size = h.Size.Pick(ref rng), apart = h.Apart.Pick(ref rng), lean = h.Lean.Pick(ref rng);
                if (s == 0) size = 1f;
                for (int i = first; i < limbs.Count; i++)
                    for (int k = 0; k < limbs[i].P.Count; k++)
                    {
                        var p = limbs[i].P[k] * size;
                        limbs[i].P[k] = p + side * (apart + lean * Math.Max(0f, p.Y)) + new V(0, p.Y < 0 ? -apart : 0, 0);
                        limbs[i].R[k] *= size;
                    }
            }
        }

        static void Strands(ulong key, List<Limb> limbs, TreeStrands h)
        {
            var rng = Rng.Stream(key, "tree-strands");
            var from = new List<Limb>();
            var ends = new List<float>();
            float total = 0;
            foreach (var l in limbs)
                if (l.Depth > 0 && !l.Bare) { from.Add(l); ends.Add(total += l.Length()); }
            int count = from.Count == 0 ? 0 : h.Count.Pick(ref rng);
            for (int k = 0, i = 0; k < count; k++)
            {
                float pick = total * (k + rng.NextFloat()) / count;
                while (i < from.Count - 1 && pick > ends[i]) i++;
                float t = rng.Range(h.From, 1f);
                var at = from[i].At(t, out var dir);
                var outward = at.Flat > 0.03f ? new V(at.X, 0, at.Z).Norm() : Flat(ref rng);
                float len = Math.Min(h.Length.Pick(ref rng), at.Y - h.Least);
                var d = (dir * 0.6f + outward * h.Out.Pick(ref rng) + new V(0, 0.15f, 0)).Norm();
                if (len < 0.3f * h.Length.Lo) continue;
                var strand = Tip(Grow(ref rng, at, d, len, 7, h.Foot, 0.001f, 0.06f, new V(0, -h.Fall, 0), from[i].Bend(t), 1.3f, rng.NextFloat(), 3));
                strand.Leafy = h.Leafy;
                strand.Strand = true;
                limbs.Add(strand);
            }
        }

        static void Blow(ulong key, List<Limb> limbs, TreeWind h)
        {
            var rng = Rng.Stream(key, "tree-wind");
            float lean = h.Lean.Pick(ref rng), sweep = h.Sweep.Pick(ref rng);
            foreach (var l in limbs)
                for (int k = 0; k < l.P.Count; k++)
                {
                    var p = l.P[k];
                    float y = Math.Max(0f, p.Y);
                    l.P[k] = p + new V(lean * y * (0.4f + 0.6f * y) + sweep * p.Flat * Math.Min(1f, 8f * y), 0, 0);
                }
        }

        static void Press(List<Limb> limbs, TreeCanopy h)
        {
            foreach (var l in limbs)
                for (int k = 0; k < l.P.Count; k++)
                {
                    float over = l.P[k].Y - h.Level;
                    if (over > 0) l.P[k] = l.P[k] - new V(0, over * (1f - h.Press), 0);
                }
        }

        static float Filled(TreeForm tree, bool last) => tree.Canopy == null ? 0f : last ? 0.8f : 0.5f;

        static float Ended(TreeForm tree, float t, bool last) => tree.Canopy != null && last ? 0.98f : t;

        static float Leafed(TreeForm tree, float t) => tree.Canopy != null ? tree.Canopy.Bare + (1f - tree.Canopy.Bare) * t : t;

        static V Heavy(ref Rng form, TreeForm tree)
        {
            var d = Flat(ref form);
            return tree.Wind != null ? new V(1, 0, 0) : d;
        }

        static Limb Trunk(ref Rng rng, ref Rng form, List<Limb> limbs, TreeTrunk t)
        {
            var trunk = Grow(ref rng, new V(0, 0, 0), new V(0, 1, 0), t.Length.Pick(ref rng) * t.Vary.Pick(ref form), t.Points, t.Foot, t.Top, t.Curl.Pick(ref form), new V(0, t.Pull, 0), 0, t.Sway, rng.NextFloat(), 0);
            for (int i = 0; t.Profile != null && i < trunk.R.Count; i++) trunk.R[i] *= t.Profile.At(i / (trunk.R.Count - 1f));
            if (t.Profile != null) trunk.Wrap = t.Foot;
            limbs.Add(trunk);
            return trunk;
        }

        static Limb Leaders(ulong key, List<Limb> limbs, TreeForm tree, TreeLeaders h)
        {
            var rng = new Rng(Rng.Mix(key ^ 0x9B05688C2B3E6C1FUL));
            var form = new Rng(Rng.Mix(key ^ 0x2545F4914F6CDD1DUL));
            var heavy = Heavy(ref form, tree);
            float lean = h.Lean.Pick(ref form), widen = h.Widen.Pick(ref form), gappy = h.Gaps.Pick(ref form);
            var trunk = Trunk(ref rng, ref form, limbs, tree.Trunk);
            var top = tree.Canopy != null ? trunk.At(1f - tree.Canopy.Sunk, out _) : trunk.P[trunk.P.Count - 1];
            int leaders = h.Count.Pick(ref rng) + (form.NextFloat() < h.Extra ? 1 : 0);
            var spin = Flat(ref rng);
            for (int k = 0; k < leaders; k++)
            {
                var side = Around(spin, (k + rng.Range(-0.15f, 0.15f) + form.Range(-0.2f, 0.2f)) / leaders);
                float pull = V.Dot(side, heavy), reachK = 1f + lean * pull * form.Range(0.6f, 1.4f);
                var d = (new V(0, 1, 0) + side * (h.Out.Pick(ref rng) * widen * (1f + 0.35f * lean * pull))).Norm();
                float way = h.Split != null ? Math.Max(0.1f, tree.Canopy.Level - top.Y) / d.Y : 1f;
                var leader = Tip(Grow(ref rng, top, d, h.Length.Pick(ref rng) * way * (h.Split != null ? 1f : reachK) * h.Vary.Pick(ref form), 5, h.Foot, 0.004f, (0.08f + 0.06f * form.NextFloat()) * h.Twist, new V(0, h.Pull, 0), tree.Trunk.Sway, 0.35f, rng.NextFloat(), 1));
                limbs.Add(leader);
                int branches = h.Clusters.Pick(ref rng);
                for (int b = 0; b < branches; b++)
                {
                    float t = Leafed(tree, 0.12f + 0.85f * (b + rng.NextFloat()) / branches);
                    Cluster(ref rng, ref form, limbs, leader, t, t, heavy, lean, gappy, h.Size, new V(0, 0, 0), 2, Filled(tree, b + 1 == branches));
                }
                Twigs(ref rng, limbs, leader, 4, Leafed(tree, 0.3f), 0.95f, 0.06f, 0.1f, 0.8f, new V(0, 0.1f, 0), 0.9f);
                leader.Leafy = tree.Canopy != null ? tree.Canopy.Tips : 0.15f;
                leader.From = Leafed(tree, 0f);
                if (h.Split != null) Split(ref rng, ref form, limbs, tree, h, leader, heavy, lean, gappy);
            }
            for (int b = 0; b < h.Low; b++)
            {
                float t = rng.Range(0.6f, 0.9f);
                var at = trunk.At(t, out _);
                var bd = (Flat(ref rng) + new V(0, 0.3f, 0)).Norm();
                var low = Tip(Grow(ref rng, at, bd, rng.Range(0.18f, 0.26f), 4, TrunkRadius * 0.45f, 0.003f, 0.1f, new V(0, -0.1f, 0), 0.02f, 0.8f, rng.NextFloat(), 2));
                limbs.Add(low);
                Twigs(ref rng, limbs, low, 2, 0.5f, 0.9f, 0.07f, 0.11f, 0.7f, new V(0, 0.1f, 0), 1.1f);
            }
            return trunk;
        }

        static void Split(ref Rng rng, ref Rng form, List<Limb> limbs, TreeForm tree, TreeLeaders h, Limb leader, V heavy, float lean, float gappy)
        {
            int arms = h.Split.Count.Pick(ref form);
            float turn = form.NextFloat() < 0.5f ? -1f : 1f;
            for (int a = 0; a < arms; a++, turn = -turn)
            {
                float t = h.Split.At.Pick(ref form);
                var at = leader.At(t, out var along);
                var side = Around(new V(along.X, 0, along.Z).Norm(), turn * (h.Split.Fan.Lo + (h.Split.Fan.Hi - h.Split.Fan.Lo) * (a + form.NextFloat()) / arms));
                var d = (side + new V(0, h.Split.Rise.Pick(ref form), 0)).Norm();
                var arm = Tip(Grow(ref rng, at, d, h.Split.Length.Pick(ref form), 5, leader.Radius(t) * 0.8f, 0.003f, 0.08f * h.Twist, new V(0, h.Pull, 0), leader.Bend(t), 0.5f, rng.NextFloat(), 1));
                arm.Leafy = leader.Leafy;
                arm.From = h.Split.Bare;
                limbs.Add(arm);
                int branches = h.Split.Clusters.Pick(ref rng);
                for (int b = 0; b < branches; b++)
                {
                    float ct = h.Split.Bare + (1f - h.Split.Bare) * (b + rng.NextFloat()) / branches;
                    Cluster(ref rng, ref form, limbs, arm, ct, ct, heavy, lean, gappy, h.Size, new V(0, 0, 0), 2, Filled(tree, b + 1 == branches));
                }
            }
        }

        static Limb Rosette(ulong key, List<Limb> limbs, TreeForm tree, TreeRosette h)
        {
            var rng = Rng.Stream(key, "tree-rosette");
            var form = Rng.Stream(key, "rosette-form");
            var trunk = Trunk(ref rng, ref form, limbs, tree.Trunk);
            var top = trunk.P[trunk.P.Count - 1] - new V(0, h.Sunk, 0);
            int count = h.Count.Pick(ref form);
            float turn = form.NextFloat();
            for (int k = 0; k < count; k++)
            {
                var side = Around(new V(1, 0, 0), turn + 0.381966f * k + form.Range(-0.05f, 0.05f));
                var d = (side + new V(0, h.Rise.Pick(ref form), 0)).Norm();
                var leaf = Tip(Grow(ref rng, top + side * h.Apart.Pick(ref form), d, h.Length.Pick(ref form), h.Points, h.Foot * form.Range(0.8f, 1.2f), h.Foot * 0.2f, h.Curl, new V(0, h.Pull.Pick(ref form), 0), trunk.Bend(1f), h.Blade != null ? 1f : 0f, rng.NextFloat(), 1));
                leaf.Blade = h.Blade;
                leaf.Order = k / (float)count;
                leaf.Bare = h.Blade != null;
                limbs.Add(leaf);
            }
            return trunk;
        }

        static void Blunt(Limb l, float share)
        {
            int n = l.P.Count;
            l.Blunt = true;
            l.P[n - 2] = l.P[n - 2] + (l.P[n - 1] - l.P[n - 2]) * share;
        }

        static void Arm(ref Rng rng, List<Limb> limbs, TreeScaffolds h, Limb from, float t, V d, float length, int forks)
        {
            var at = from.At(t, out _);
            var arm = Grow(ref rng, at, d, length, h.Arms.Points, from.Radius(t) * h.Arms.Thick, from.Radius(t) * h.Arms.Thick, 0.02f, new V(0, h.Arms.Turn, 0), from.Bend(t), from.Bend(1f), from.Phase, 1);
            for (int i = 0; i < arm.R.Count; i++) arm.R[i] *= h.Arms.Profile.At(i / (arm.R.Count - 1f));
            arm.Point = true;
            Blunt(arm, h.Arms.Blunt);
            arm.Wrap = from.Wrap;
            limbs.Add(arm);
            for (int f = 0; f < forks; f++)
                Arm(ref rng, limbs, h, arm, rng.Range(0.35f, 0.6f), (Flat(ref rng) + new V(0, h.Rise.Pick(ref rng), 0)).Norm(), length * rng.Range(0.4f, 0.65f), 0);
        }

        static void Stilts(ulong key, List<Limb> limbs, Limb trunk, TreeStilts h)
        {
            const int knots = 6;
            var rng = Rng.Stream(key, "tree-stilts");
            int count = h.Count.Pick(ref rng);
            float turn = rng.NextFloat(), tall = trunk.P[trunk.P.Count - 1].Y;
            for (int k = 0; k < count; k++)
            {
                float high = h.From.Lo + (h.From.Hi - h.From.Lo) * (k + rng.NextFloat()) / count;
                var at = trunk.At(Math.Min(1f, high / tall), out _);
                var side = Around(new V(1, 0, 0), turn + 0.381966f * k + rng.Range(-0.05f, 0.05f));
                float reach = h.Reach.Pick(ref rng) * (0.5f + 0.5f * high / h.From.Hi);
                int legs = rng.NextFloat() < h.Fork ? 2 : 1;
                for (int l = 0; l < legs; l++)
                {
                    var stilt = new Limb { Phase = trunk.Phase, Depth = 1, Bare = true, Leafy = 0 };
                    float wander = rng.Range(-0.2f, 0.2f), far = reach * (l == 0 ? 1f : rng.Range(1.3f, 1.6f)), from = l == 0 ? 0f : 0.3f;
                    var across = new V(-side.Z, 0, side.X);
                    for (int i = 0; i <= knots; i++)
                    {
                        float q = i / (float)knots, hump = 4f * q * (1f - q), sunk = Sink * 1.5f;
                        stilt.P.Add(new V(at.X, 0, at.Z) * (1f - q) + side * (far * (1f - (1f - q) * (1f - q))) + across * (reach * wander * hump) + new V(0, (at.Y + sunk) * (1f - q * q) - sunk + h.Arch * reach * hump, 0));
                        stilt.R.Add(h.Thick * (1f - 0.35f * q) * (l == 0 ? 1f : 0.75f));
                    }
                    limbs.Add(stilt);
                }
            }
        }

        static void Fins(ulong key, List<Limb> limbs, float r, Limb trunk, TreeFins h)
        {
            const int knots = 5;
            var rng = Rng.Stream(key, "tree-fins");
            int count = h.Count.Pick(ref rng);
            float turn = rng.NextFloat();
            for (int k = 0; k < count; k++)
            {
                var side = Around(new V(1, 0, 0), turn + (k + rng.Range(-0.25f, 0.25f)) / count);
                var across = new V(-side.Z, 0, side.X) * (h.Curve * rng.Range(-1f, 1f));
                float high = h.Height.Pick(ref rng), reach = h.Reach.Pick(ref rng);
                var fin = new Limb { Phase = trunk.Phase, Depth = 0, Bare = true, Root = true, Fin = true, Leafy = 0 };
                for (int i = 0; i <= knots; i++)
                {
                    float q = i / (float)knots, x = 0.5f * r + (0.5f * r + reach) * q;
                    fin.P.Add((side + across * (q * q)) * x + new V(0, (high + 2f * Sink) * (1f - q) * (1f - q) * (1f - 0.25f * q) - 2f * Sink, 0));
                    fin.R.Add(h.Thick * (1f - 0.6f * q));
                }
                limbs.Add(fin);
            }
        }

        static void Cluster(ref Rng rng, ref Rng form, List<Limb> limbs, Limb parent, float t, float rise, V heavy, float lean, float gappy, float size, V centre, int depth, float least = 0f)
        {
            var at = parent.At(t, out _);
            var outward = new V(at.X - centre.X, 0, at.Z - centre.Z);
            outward = outward.Flat > 0.02f * size ? outward.Norm() : Flat(ref rng);
            var bd = (outward + Flat(ref rng) * 0.7f + new V(0, rng.Range(-0.1f, 0.8f) + 0.6f * rise, 0)).Norm();
            float fill = Math.Max(least, form.NextFloat()), heft = 1f + lean * V.Dot(outward, heavy);
            bool bare = fill < gappy;
            float len = rng.Range(0.18f, 0.3f) * size * (1.2f - 0.6f * rise) * heft * form.Range(0.65f, 1.35f) * (bare ? 1.15f : 1f);
            var branch = Tip(Grow(ref rng, at, bd, len, 4, parent.Radius(t) * 0.7f, 0.003f * size, 0.12f, new V(0, -0.15f, 0), parent.Bend(t), 0.85f, rng.NextFloat(), depth));
            limbs.Add(branch);
            int first = limbs.Count;
            Twigs(ref rng, limbs, branch, 5, 0.15f, 0.95f, 0.06f * size, 0.12f * size, 0.75f, new V(0, 0.1f, 0), 1.1f);
            float leafy = bare ? 0 : 0.25f + 1.6f * (fill - gappy) * (fill - gappy) / ((1 - gappy) * (1 - gappy)) * heft;
            branch.Bare = bare;
            branch.Leafy = leafy * 0.3f;
            for (int q = first; q < limbs.Count; q++)
            {
                limbs[q].Bare = bare;
                limbs[q].Leafy = leafy;
            }
        }

        static void Flare(List<Limb> limbs, ulong key, Limb trunk, TreeRoots roots)
        {
            var rng = Rng.Stream(key, "tree-flare");
            float r = trunk.R[0];
            if (roots.Swell != null)
                for (int i = 0; i < trunk.P.Count; i++)
                {
                    float u = Math.Max(0f, 1f - trunk.P[i].Y / roots.Swell.Height);
                    trunk.R[i] *= 1f + roots.Swell.Gain * u * u;
                }
            int n = roots.Count.Pick(ref rng);
            var spin = Flat(ref rng);
            for (int k = 0; k < n; k++)
            {
                var side = Around(spin, (k + rng.Range(-0.3f, 0.3f)) / n);
                float rise = r * roots.Spread * roots.Rise.Pick(ref rng), reach = r * roots.Spread * roots.Reach.Pick(ref rng);
                float inner = roots.Folds != null ? roots.Folds.Inner : 0.45f, keep = roots.Folds != null ? roots.Folds.Keep : 0.18f;
                var start = side * (inner * r) + new V(0, rise, 0);
                var end = side * (r + reach) + new V(0, -Sink * rng.Range(1.2f, 2f), 0);
                var d = end - start;
                var root = Grow(ref rng, start, d, d.Length, roots.Folds != null ? 6 : 4, r * rng.Range(0.5f, 0.65f) * (roots.Folds != null ? roots.Folds.Thick / 0.575f : 1f), r * 0.12f, 0.05f, new V(0, -0.5f, 0), 0, 0.02f, trunk.Phase, 0);
                for (int i = 1; i < root.R.Count; i++)
                {
                    float u = i / (float)(root.R.Count - 1);
                    root.R[i] = root.R[0] * (keep + (1 - keep) * (1 - u) * (1 - u));
                }
                if (roots.Folds != null)
                {
                    root.R[0] *= 0.35f;
                    root.R[1] *= 0.8f;
                    root.Axis = trunk.P[0];
                    root.Stem = new V(0, 1, 0);
                    root.Join = roots.Folds.Join;
                }
                root.Bare = root.Root = true;
                root.Leafy = 0;
                limbs.Add(root);
            }
            if (roots.Stilts != null) Stilts(key, limbs, trunk, roots.Stilts);
            if (roots.Fins != null) Fins(key, limbs, r, trunk, roots.Fins);
            trunk.P.Insert(0, trunk.P[0] - new V(0, Sink, 0));
            trunk.R.Insert(0, trunk.R[0] * 1.2f);
            trunk.R[1] *= 1.12f;
        }

        static Limb Scaffolds(ulong key, List<Limb> limbs, TreeForm tree, TreeScaffolds h)
        {
            var rng = Rng.Stream(key, "canopy-tree");
            var form = Rng.Stream(key, "canopy-form");
            var heavy = Heavy(ref form, tree);
            float lean = h.Lean.Pick(ref form), gappy = h.Gaps.Pick(ref form), wide = h.Wide.Pick(ref form);
            var trunk = Trunk(ref rng, ref form, limbs, tree.Trunk);
            trunk.Point = h.Shoulder != null || h.Arms != null;
            if (h.Arms != null) Blunt(trunk, h.Arms.Blunt);
            int scaffolds = h.Count.Pick(ref rng);
            var spin = Flat(ref rng);
            var centre = new V(0, 0, 0);
            for (int k = 0; k < scaffolds; k++)
            {
                float t = h.From + (h.Shoulder != null ? h.Shoulder.Span : h.Arms != null ? Math.Min(h.Arms.Span, 1f - h.From) : 1f - h.From) * (k + rng.NextFloat()) / scaffolds;
                var at = trunk.At(t, out var along);
                var side = Around(spin, (k + rng.Range(-0.2f, 0.2f)) / scaffolds);
                float pull = V.Dot(side, heavy), reachK = 1f + lean * pull;
                var d = (new V(0, h.Rise.Pick(ref rng) + 0.4f * (t - h.From), 0) + side * (wide * (1f + 0.3f * lean * pull))).Norm();
                float len = h.Length.Pick(ref rng) * reachK * wide;
                if (h.Arms != null)
                {
                    Arm(ref rng, limbs, h, trunk, t, d, len, h.Forks.Pick(ref rng));
                    continue;
                }
                float r0 = trunk.Radius(t) * rng.Range(0.6f, 0.75f);
                int points = 6;
                var reach = new V(0, 0.3f, 0);
                var axis = at;
                if (h.Shoulder != null)
                {
                    at = at + side * (trunk.Radius(t) * h.Shoulder.Out);
                    r0 *= h.Shoulder.Thick / 0.675f;
                    reach = reach + d * h.Shoulder.Turn;
                    points = 9;
                    d = along;
                }
                var limb = Tip(Grow(ref rng, at, d, len, points, r0, 0.004f, 0.09f, reach, trunk.Bend(t), 0.4f, rng.NextFloat(), 1));
                limb.Leafy = tree.Canopy != null ? tree.Canopy.Tips : 0.08f;
                if (h.Shoulder != null)
                {
                    limb.R[0] *= 0.35f;
                    limb.R[1] *= 0.85f;
                    limb.Wrap = limb.R[2];
                    limb.Axis = axis;
                    limb.Stem = along;
                    limb.Join = h.Shoulder.Join;
                }
                limb.From = Leafed(tree, 0f);
                limbs.Add(limb);
                int forks = h.Forks.Pick(ref rng);
                for (int f = 0; f < forks; f++)
                {
                    float tf = rng.Range(0.3f, 0.6f);
                    var fa = limb.At(tf, out var ld);
                    var fd = (ld + Side(ld) * rng.Range(-0.9f, 0.9f) + new V(0, rng.Range(0.1f, 0.5f), 0)).Norm();
                    var fork = Tip(Grow(ref rng, fa, fd, len * (1f - tf) * rng.Range(0.8f, 1.15f), 5, limb.Radius(tf) * 0.7f, 0.003f, 0.11f, new V(0, 0.15f, 0), limb.Bend(tf), 0.6f, rng.NextFloat(), 2));
                    fork.Leafy = limb.Leafy;
                    fork.From = Leafed(tree, 0f);
                    limbs.Add(fork);
                    int fc = h.ForkClusters.Pick(ref rng);
                    for (int c = 0; c < fc; c++)
                    {
                        float ct = Ended(tree, Leafed(tree, 0.2f + 0.8f * (c + rng.NextFloat()) / fc), c + 1 == fc);
                        Cluster(ref rng, ref form, limbs, fork, ct, 0.5f + 0.5f * ct, heavy, lean, gappy, h.Size, centre, 3, Filled(tree, c + 1 == fc));
                    }
                }
                int clusters = h.Clusters.Pick(ref rng);
                for (int c = 0; c < clusters; c++)
                {
                    float ct = Ended(tree, Leafed(tree, 0.3f + 0.7f * (c + rng.NextFloat()) / clusters), c + 1 == clusters);
                    Cluster(ref rng, ref form, limbs, limb, ct, 0.4f + 0.6f * ct, heavy, lean, gappy, h.Size, centre, 2, Filled(tree, c + 1 == clusters));
                }
            }
            if (form.NextFloat() < h.Crest)
            {
                var top = trunk.P[trunk.P.Count - 1];
                var leader = Tip(Grow(ref rng, top, (new V(0, 1, 0) + heavy * 0.2f).Norm(), rng.Range(0.3f, 0.42f), 5, TrunkRadius * 0.6f, 0.003f, 0.08f, new V(0, 0.3f, 0), trunk.Bend(1), 0.4f, rng.NextFloat(), 1));
                leader.Leafy = 0.08f;
                limbs.Add(leader);
                int lc = h.ForkClusters.Pick(ref rng);
                for (int c = 0; c < lc; c++)
                {
                    float ct = 0.3f + 0.7f * (c + rng.NextFloat()) / lc;
                    Cluster(ref rng, ref form, limbs, leader, ct, 0.6f + 0.4f * ct, heavy, lean, gappy, h.Size, centre, 2);
                }
            }
            for (int b = 0; b < h.Stubs; b++)
            {
                float t = form.Range(0.45f, 0.85f);
                var at = trunk.At(t, out _);
                var stub = Grow(ref form, at, (Flat(ref form) + new V(0, form.Range(-0.2f, 0.4f), 0)).Norm(), form.Range(0.02f, 0.06f), 3, TrunkRadius * 0.3f, TrunkRadius * 0.12f, 0.2f, new V(0, -0.2f, 0), trunk.Bend(t), 0.1f, trunk.Phase, 1);
                stub.Bare = true;
                limbs.Add(stub);
            }
            return trunk;
        }

        static float Outline(TreeWhorls h, float crown, float start, float t)
        {
            const float end = 1.02f;
            float span = end - start, u = (t - start) / span;
            int k = 0;
            while (k < h.Heights.Length - 2 && u >= h.Heights[k + 1]) k++;
            float u0 = h.Heights[k], u1 = h.Heights[k + 1], lo = end - span * (1 - u0), hi = end - span * (1 - u1);
            return (crown * h.Widths[k] * (hi - t) + crown * h.Widths[k + 1] * (t - lo)) / (span * (u1 - u0));
        }

        static Limb Whorls(ulong key, List<Limb> limbs, TreeForm tree, TreeWhorls h)
        {
            var rng = new Rng(Rng.Mix(key ^ 0xD1B54A32D192ED03UL));
            var form = new Rng(Rng.Mix(key ^ 0x9E6C63D0676A9A99UL));
            var heavy = Heavy(ref form, tree);
            float lean = h.Lean.Pick(ref form), gappy = h.Gaps.Pick(ref form), sag = h.Sag.Pick(ref form);
            var trunk = Trunk(ref rng, ref form, limbs, tree.Trunk);
            float crown = h.Crown.Pick(ref rng) * h.Vary.Pick(ref form), start = h.Start.Pick(ref rng);
            float dead = start + h.Dead.Pick(ref form), topCut = form.NextFloat() < 0.3f ? form.Range(0.88f, 0.94f) : 0.97f;
            int whorls = h.Count.Pick(ref rng);
            if (h.Bole != null)
            {
                start = h.Bole.From + h.Bole.Gain * (start - h.Start.Lo);
                dead = start + h.Bole.Dead * (dead - start);
            }
            var spin = Flat(ref rng);
            for (int w = 0; w < whorls; w++)
            {
                float t = start + (0.97f - start) * (w + rng.Range(-0.25f, 0.25f) + form.Range(-0.2f, 0.2f)) / (whorls - 1);
                t = Math.Max(start, Math.Min(topCut, t));
                var at = trunk.At(t, out _);
                float tier = h.Tier.Pick(ref form), skip = form.NextFloat();
                float reach = (Outline(h, crown, start, t) + 0.015f) * tier;
                int count = h.Each.Pick(ref rng);
                spin = Around(spin, rng.Range(0.1f, 0.4f));
                bool deadWhorl = t < dead;
                float alive = deadWhorl ? form.Range(2f, 4.5f) / count : 1f;
                for (int k = 0; k < count; k++)
                {
                    var dir = Around(spin, (k + rng.Range(-0.2f, 0.2f)) / count);
                    if (deadWhorl && form.NextFloat() > alive) continue;
                    float droop = 0.35f + 0.25f * t;
                    float fill = form.NextFloat(), heft = 1f + lean * V.Dot(dir, heavy), lift = h.Rise.Pick(ref form) + h.RiseUp * t;
                    bool bare = deadWhorl || fill < gappy || skip < h.Skip;
                    bool stub = bare && form.NextFloat() < 0.35f;
                    float len = bare ? reach * (stub ? form.Range(0.05f, 0.1f) : form.Range(0.25f, 0.45f)) : reach * rng.Range(0.85f, 1.1f) * heft * form.Range(0.75f, 1.2f);
                    var bd = (dir + new V(0, bare ? -form.Range(0.2f, 0.55f) : lift - h.Dip * (1 - t), 0)).Norm();
                    var pull = new V(0, bare ? -form.Range(0.8f, 1.6f) : droop - (0.6f + 0.5f * (1 - t)) * sag, 0);
                    float r0 = h.Foot * (0.15f + 0.4f * (1 - t)) * (bare ? 0.5f : 1f);
                    var branch = bare
                        ? Grow(ref form, at, bd, len, stub ? 3 : 6, r0, 0.0012f, form.Range(0.25f, 0.45f), pull, trunk.Bend(t), 0.3f, trunk.Phase, 1)
                        : Tip(Grow(ref rng, at, bd, len, 4, r0, 0.002f, 0.06f, pull, trunk.Bend(t), 0.8f, rng.NextFloat(), 1));
                    limbs.Add(branch);
                    int first = limbs.Count;
                    if (bare) { if (!stub && form.NextFloat() < 0.6f) Twigs(ref form, limbs, branch, 1, 0.4f, 0.8f, len * 0.2f, len * 0.35f, 0.9f, new V(0, -0.6f, 0), 0.3f, false); }
                    else if (reach > 0.05f) Twigs(ref rng, limbs, branch, 3, 0.3f, 0.9f, len * 0.3f, len * 0.5f, 0.85f, new V(0, -0.9f * sag, 0), 1f);
                    float low = Math.Min(1f, (t - dead) / 0.25f), leafy = bare ? 0 : (0.45f + 0.9f * (fill - gappy) / (1 - gappy) * heft) * (0.55f + 0.45f * Math.Max(0f, low));
                    branch.Bare = bare;
                    branch.Leafy = leafy;
                    for (int q = first; q < limbs.Count; q++)
                    {
                        limbs[q].Bare = bare;
                        limbs[q].Leafy = leafy;
                    }
                }
            }
            var crest = trunk.At(topCut - 0.06f, out var up);
            var tip = Tip(Grow(ref form, crest, (up + heavy * form.Range(0.05f, 0.3f)).Norm(), 1.03f - topCut + form.Range(0.02f, 0.08f) + (h.Spire != null ? h.Spire.Rise : 0f), 4, 0.004f, 0.002f, 0.1f, new V(0, 0.3f, 0), trunk.Bend(topCut), 0.5f, trunk.Phase, 1));
            tip.Leafy = h.Spire != null ? h.Spire.Leafy : 0.6f;
            limbs.Add(tip);
            if (h.Hull != null)
            {
                const int knots = 12;
                var hull = new Limb { Bend0 = trunk.Bend(start), Bend1 = trunk.Bend(1f), Phase = trunk.Phase, Depth = 3, Bare = true, Hull = h.Hull };
                for (int i = 0; i <= knots; i++)
                {
                    float t = start + (h.Hull.Top - start) * i / knots, past = Math.Max(0f, t - 1f);
                    hull.P.Add(trunk.At(Math.Min(1f, t), out var on) + on * past);
                    hull.R.Add(i == knots ? 0f : Math.Max(0f, Outline(h, crown, start, t)));
                }
                limbs.Add(hull);
            }
            if (h.Bole != null)
            {
                var prune = Rng.Stream(key, "tall-stubs");
                int stubs = h.Bole.Stubs.Pick(ref prune);
                for (int k = 0; k < stubs; k++)
                {
                    float t = prune.Range(0.08f, start);
                    var at = trunk.At(t, out _);
                    var stub = Grow(ref prune, at, (Flat(ref prune) + new V(0, -prune.Range(0.1f, 0.5f), 0)).Norm(), prune.Range(0.008f, 0.03f), 3, TrunkRadius * 0.2f, TrunkRadius * 0.06f, 0.2f, new V(0, -0.3f, 0), trunk.Bend(t), 0.05f, trunk.Phase, 1);
                    stub.Bare = true;
                    limbs.Add(stub);
                }
            }
            return trunk;
        }

        public static ObjectMesh DatePalm(ulong key, int lod) => Grown(ObjectPart.DatePalm, key, 0, lod, false, (l, grow, keep) => DatePalm(key, l, grow));

        static ObjectMesh DatePalm(ulong key, int lod, float grow)
        {
            int[] pairs = { 14, 8, 4 }, trunkSides = { 7, 5, 4 }, ribSides = { 3, 0, 0 };
            lod = Math.Max(0, Math.Min(pairs.Length - 1, lod));
            var rng = new Rng(Rng.Mix(key ^ 0x8A5CD789635D2DFFUL));
            var form = new Rng(Rng.Mix(key ^ 0x121FD2155C472F96UL));
            var heavy = Flat(ref form);
            float lean = form.Range(0.1f, 0.45f), rise = form.Range(0.5f, 0.9f);
            var trunk = Grow(ref rng, new V(0, 0, 0), (new V(0, 1, 0) + heavy * lean).Norm(), 1f, 22, TrunkRadius * 1.3f, TrunkRadius * 0.85f, 0.015f, new V(0, rise, 0), 0, 0.2f, rng.NextFloat(), 0);
            for (int i = 0; i < trunk.R.Count; i++) trunk.R[i] *= (i & 1) == 0 ? 1.06f : 0.92f;
            trunk.R[0] *= 1.25f;
            var top = trunk.P[trunk.P.Count - 1];
            var limbs = new List<Limb> { trunk };
            var fronds = new List<Limb>();
            int count = rng.Range(14, 21), dead = form.Range(3, 7);
            var spin = Flat(ref rng);
            float scaleLen = form.Range(0.85f, 1.15f);
            for (int k = 0; k < count; k++)
            {
                var side = Around(spin, (k + rng.Range(-0.3f, 0.3f)) / count);
                float age = rng.NextFloat(), len = rng.Range(0.3f, 0.4f) * scaleLen;
                var d = (side + new V(0, 1.1f - 1.3f * age, 0)).Norm();
                var frond = Tip(Grow(ref rng, top, d, len, 6, TrunkRadius * 0.3f, 0.002f, 0.05f, new V(0, -0.6f - 0.8f * age, 0), trunk.Bend(1), 0.6f + 0.4f * age, rng.NextFloat(), 1));
                frond.Leafy = 0;
                limbs.Add(frond);
                fronds.Add(frond);
            }
            for (int k = 0; k < dead; k++)
            {
                var side = Around(spin, (k + form.Range(0f, 0.8f)) / dead);
                var at = trunk.At(form.Range(0.93f, 0.99f), out _);
                var d = (side * form.Range(0.3f, 0.6f) + new V(0, -1, 0)).Norm();
                var husk = Tip(Grow(ref form, at, d, form.Range(0.12f, 0.2f), 4, TrunkRadius * 0.35f, 0.002f, 0.08f, new V(0, -0.5f, 0), trunk.Bend(1), 0.5f, form.NextFloat(), 1));
                husk.Bare = true;
                limbs.Add(husk);
            }
            float crownH = 0, crownV = 0;
            foreach (var f in fronds)
                foreach (var p in f.P)
                {
                    var d = p - top;
                    crownH = Math.Max(crownH, d.Flat);
                    crownV = Math.Max(crownV, Math.Abs(d.Y));
                }
            var o = Out.Shared();
            foreach (var l in limbs) Tube(o, l, l.Depth == 0 ? trunkSides[lod] : ribSides[lod], false);
            var nrm = new Rng(Rng.Mix(key ^ 0x2F7B6E1D93C4A580UL));
            var upY = new V(0, 1, 0);
            for (int f = 0; f < fronds.Count; f++)
            {
                var l = fronds[f];
                float len = l.Length(), phase = l.Phase;
                var wobble = Unit(ref nrm) * 0.25f;
                int n = pairs[lod];
                for (int i = 0; i < n; i++)
                {
                    float t = 0.12f + 0.86f * (i + 0.5f) / n, shape = 0.3f + 2.8f * t * (1 - t);
                    var at = l.At(t, out var dir);
                    var across = V.Cross(dir, upY).Norm();
                    float jig = phase * 13.7f + i * 0.618f;
                    jig -= (float)Math.Floor(jig);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        var up = (across * s + dir * 0.55f + new V(0, -0.25f - 0.3f * t, 0)).Norm();
                        var face = V.Cross(up, dir).Norm();
                        float size = len * 0.32f * shape * (0.85f + 0.3f * jig) * grow;
                        Card(o, at, up, face, size, 0.35f * grow, Reeds, s > 0, top, crownH + 0.05f, crownV + 0.05f, l.Bend(t), phase, jig, 0.3f, wobble);
                    }
                }
            }
            float maxY = 0;
            foreach (var l in limbs) foreach (var p in l.P) maxY = Math.Max(maxY, p.Y);
            return o.Finish(1f / Math.Max(0.5f, maxY + 0.05f));
        }

        static ObjectMesh Leaves(ulong key, int lod, List<Limb> limbs, TreeLeaves st, bool tree, bool dark, float grow, float keep)
        {
            lod = Math.Max(0, Math.Min(st.Cards.Length - 1, lod));
            int least = tree ? 1 : 0;
            var weights = new float[limbs.Count];
            float total = 0, strung = 0, maxY = 0, maxR = 0;
            V center = default;
            int samples = 0;
            for (int i = 0; i < limbs.Count; i++)
            {
                float room = limbs[i].Blade != null ? 0.5f * limbs[i].Blade.Width * limbs[i].Length() : 0f;
                foreach (var p in limbs[i].P)
                {
                    maxY = Math.Max(maxY, p.Y);
                    maxR = Math.Max(maxR, p.Flat + room);
                }
                if (limbs[i].Depth < least || limbs[i].Bare) continue;
                weights[i] = limbs[i].Leafy * limbs[i].Length() * (limbs[i].Depth == 0 ? 0.7f : tree && limbs[i].Depth == 1 ? 0.6f : 1f);
                total += weights[i];
                if (limbs[i].Strand) strung += weights[i];
                foreach (var p in limbs[i].P) { center = center + p; samples++; }
            }
            center = center * (1f / Math.Max(1, samples));
            float crownH = 0, crownV = 0;
            for (int i = 0; i < limbs.Count; i++)
                if (limbs[i].Depth >= least && !limbs[i].Bare)
                    foreach (var p in limbs[i].P)
                    {
                        var d = p - center;
                        crownH = Math.Max(crownH, d.Flat);
                        crownV = Math.Max(crownV, Math.Abs(d.Y));
                    }
            crownH += 0.5f * st.Card;
            crownV += 0.5f * st.Card;
            var o = Out.Shared();
            var sides = st.Sides[lod];
            int step = st.Tubes != null ? st.Tubes.Step[lod] : 1;
            bool rooted = st.Tubes == null || st.Tubes.Roots[lod] > 0;
            foreach (var l in limbs)
            {
                if (l.Hull != null) Hull(o, l, lod, st.CellAt(Levels - 1));
                else if (l.Fin) Fin(o, l, lod);
                else if (l.Blade != null && l.Order >= l.Blade.Keep[lod]) continue;
                else if (rooted || !l.Root) Tube(o, step > 1 ? l.Every(step) : l, sides[Math.Min(sides.Length - 1, l.Depth)], dark);
                if (l.Blade != null) Blade(o, l, lod, grow, st.AoLow);
            }
            var rng = new Rng(Rng.Mix(key ^ 0x3C6EF372FE94F82BUL));
            var nrm = new Rng(Rng.Mix(key ^ 0x5851F42D4C957F2DUL));
            var clump = new V[limbs.Count];
            for (int i = 0; i < limbs.Count; i++) clump[i] = Unit(ref nrm) * 0.3f;
            int here = st.Cards[lod], next = lod + 1 < st.Cards.Length ? st.Cards[lod + 1] : here;
            uint laid = 0;
            o.Pin = true;
            for (int c = 0; c < st.Cards[0]; c++)
            {
                float pick = rng.NextFloat() * total;
                int li = 0;
                while (li < limbs.Count - 1 && (weights[li] <= 0 || pick > weights[li])) { pick -= weights[li]; li++; }
                var l = limbs[li];
                float from = Math.Max(st.From, l.From);
                float t = from + (1f - from) * (tree ? rng.NextFloat() : (float)Math.Sqrt(rng.NextFloat()));
                if (l.Strand)
                {
                    pick = strung * (++laid * 2654435769u / 4294967296f);
                    for (int i = 0; i < limbs.Count; i++)
                    {
                        if (!limbs[i].Strand) continue;
                        li = i;
                        if (pick <= weights[i]) break;
                        pick -= weights[i];
                    }
                    l = limbs[li];
                    from = Math.Max(st.From, l.From);
                    t = from + (1f - from) * Math.Min(1f, pick / weights[li]);
                }
                var at = l.At(t, out var dir);
                var outward = new V(at.X - center.X, (at.Y - center.Y) * 0.5f, at.Z - center.Z).Norm();
                var up = (dir * st.Along + outward * (1f - st.Along) + new V(0, st.Lift, 0) + Unit(ref rng) * st.Jitter).Norm();
                var face = V.Cross(up, Unit(ref rng)).Norm();
                float size = st.Card * rng.Range(0.8f, 1.2f) * grow, width = st.Width * rng.Range(0.85f, 1.1f);
                bool flip = rng.NextFloat() < 0.5f;
                float phase = rng.NextFloat();
                if (c >= here) continue;
                if (st.Taper != null) size *= st.Taper.At(at.Y / maxY);
                o.At = at;
                o.Thin = c < next ? keep : (c - next) / (float)(here - next);
                Card(o, at, up, face, size, width, st.CellAt(lod), flip, center, crownH, crownV, l.Bend(t), l.Phase, phase, st.AoLow, clump[li] + Unit(ref nrm) * 0.18f, st.Fold != null ? st.Fold.Back : 0f);
            }
            o.Pin = false;
            float scale = Math.Min(1f / (maxY + 1.2f * st.Card), 0.5f / (maxR + 1.2f * st.Card));
            return o.Finish(scale);
        }
    }
}
