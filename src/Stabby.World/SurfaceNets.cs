using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public interface ISolidField
    {
        float Density(int i, int j, int k);
        bool Sharp(int i, int j, int k);
        bool Round(int i, int j, int k);
        bool Rough(int i, int j, int k);
        float Base(int i, int j, int k);
        float Ground(float x, float z);
        float Edit(float d, float x, float y, float z);
        int Gather(float x0, float x1, float y0, float y1, float z0, float z1, Span<NearEdit> near);
        float Edit(ReadOnlySpan<NearEdit> near, int count, float d, float x, float y, float z, ref EditEffect known);
        int Reach(ReadOnlySpan<NearEdit> near, int count, float x, float z, float lo, float hi, Span<EditAt> reach);
        float Edit(ReadOnlySpan<NearEdit> near, ReadOnlySpan<EditAt> reach, int count, float d, float x, float y, float z, ref EditEffect known);
    }

    public interface IColumnField
    {
        float Height(int i, int k);
        float At(float x, float z);
    }

    public interface INetsSink
    {
        void Begin(int ints, int floats);
        int GetInt(int k);
        void SetInt(int k, int v);
        float GetFloat(int k);
        void SetFloat(int k, float v);
        void BeginNodes(int count);
        float GetNode(int k);
        void SetNode(int k, float v);
        int AddVertex(float x, float y, float z, float nx, float ny, float nz);
        void AddTriangle(int a, int b, int c);
    }

    public struct HeightSolid<T> : ISolidField where T : struct, IColumnField
    {
        public T Columns;
        public float StepM;

        public float Density(int i, int j, int k) => Features.Level(Columns, Columns.Height(i, k) - j * StepM, i, k, StepM);
        public bool Sharp(int i, int j, int k) => false;
        public bool Round(int i, int j, int k) => false;
        public bool Rough(int i, int j, int k) => false;
        public float Base(int i, int j, int k) => Density(i, j, k);
        public float Ground(float x, float z) => Columns.At(x, z);
        public float Edit(float d, float x, float y, float z) => d;
        public int Gather(float x0, float x1, float y0, float y1, float z0, float z1, Span<NearEdit> near) => 0;
        public float Edit(ReadOnlySpan<NearEdit> near, int count, float d, float x, float y, float z, ref EditEffect known) => d;
        public int Reach(ReadOnlySpan<NearEdit> near, int count, float x, float z, float lo, float hi, Span<EditAt> reach) => 0;
        public float Edit(ReadOnlySpan<NearEdit> near, ReadOnlySpan<EditAt> reach, int count, float d, float x, float y, float z, ref EditEffect known) => d;
    }

    ref struct CellField<TField> where TField : struct, ISolidField
    {
        const int Unread = -2;
        public TField F;
        public float B0, B1, B2, B3, B4, B5, B6, B7, S;
        public int I, J, K, Near;
        public Span<NearEdit> Edits;
        public Span<EditAt> Column;
        public Span<EditEffect> Known;
        float standU, standW, lo, hi;
        int reached;

        public float At(float u, float v, float w) => At(u, v, w, false);

        public float Up(float v) => At(standU, v, standW, true);

        public void Stand(float u, float w, float from, float to)
        {
            standU = u;
            standW = w;
            lo = from;
            hi = to;
            reached = Unread;
        }

        float At(float u, float v, float w, bool column)
        {
            float d = Level(u, v, w), x = (I + u) * S, y = (J + v) * S, z = (K + w) * S;
            if (Near <= 0) return Near < 0 ? F.Edit(d, x, y, z) : d;
            ref var known = ref Known[EditEffect.Slot(x, y, z, Known.Length)];
            if (known.Knows(d, x, y, z)) return known.On(d);
            if (!column) return F.Edit(Edits, Near, d, x, y, z, ref known);
            if (reached == Unread) reached = F.Reach(Edits, Near, x, z, (J + lo) * S, (J + hi) * S, Column);
            return F.Edit(Edits, Column, reached, d, x, y, z, ref known);
        }

        float Level(float u, float v, float w)
        {
            float a = B0 + (B1 - B0) * u, b = B2 + (B3 - B2) * u, c = B4 + (B5 - B4) * u, d = B6 + (B7 - B6) * u;
            float lo = a + (b - a) * v, hi = c + (d - c) * v;
            return lo + (hi - lo) * w;
        }
    }

    struct Sym
    {
        public float A00, A01, A02, A11, A12, A22;
        public float V00, V01, V02, V10, V11, V12, V20, V21, V22;

        public void Rotate(int p, int r)
        {
            float apq = Get(p, r);
            if (!(Math.Abs(apq) > 1e-12f)) return;
            float theta = (Get(r, r) - Get(p, p)) / (2 * apq);
            float t = (theta >= 0 ? 1f : -1f) / (Math.Abs(theta) + (float)Math.Sqrt(theta * theta + 1));
            float c = 1f / (float)Math.Sqrt(t * t + 1), s = t * c;
            int o = 3 - p - r;
            float app = Get(p, p), arr = Get(r, r), aop = Get(o, p), aor = Get(o, r);
            Set(p, p, app - t * apq);
            Set(r, r, arr + t * apq);
            Set(p, r, 0);
            Set(o, p, c * aop - s * aor);
            Set(o, r, s * aop + c * aor);
            for (int k = 0; k < 3; k++)
            {
                float vp = GetV(k, p), vr = GetV(k, r);
                SetV(k, p, c * vp - s * vr);
                SetV(k, r, s * vp + c * vr);
            }
        }

        public void Solve(float cut, float r0, float r1, float r2, ref float x, ref float y, ref float z)
        {
            float p0 = (V00 * r0 + V10 * r1 + V20 * r2) * Inverse(A00, cut);
            float p1 = (V01 * r0 + V11 * r1 + V21 * r2) * Inverse(A11, cut);
            float p2 = (V02 * r0 + V12 * r1 + V22 * r2) * Inverse(A22, cut);
            x = x + V00 * p0 + V01 * p1 + V02 * p2;
            y = y + V10 * p0 + V11 * p1 + V12 * p2;
            z = z + V20 * p0 + V21 * p1 + V22 * p2;
        }

        static float Inverse(float a, float cut) => Math.Abs(a) > cut ? 1f / a : 0;

        float Get(int a, int b)
        {
            int k = a < b ? a * 3 + b : b * 3 + a;
            return k == 0 ? A00 : k == 1 ? A01 : k == 2 ? A02 : k == 4 ? A11 : k == 5 ? A12 : A22;
        }

        void Set(int a, int b, float v)
        {
            int k = a < b ? a * 3 + b : b * 3 + a;
            if (k == 0) A00 = v; else if (k == 1) A01 = v; else if (k == 2) A02 = v; else if (k == 4) A11 = v; else if (k == 5) A12 = v; else A22 = v;
        }

        float GetV(int a, int b)
        {
            int k = a * 3 + b;
            return k == 0 ? V00 : k == 1 ? V01 : k == 2 ? V02 : k == 3 ? V10 : k == 4 ? V11 : k == 5 ? V12 : k == 6 ? V20 : k == 7 ? V21 : V22;
        }

        void SetV(int a, int b, float v)
        {
            int k = a * 3 + b;
            if (k == 0) V00 = v; else if (k == 1) V01 = v; else if (k == 2) V02 = v; else if (k == 3) V10 = v; else if (k == 4) V11 = v; else if (k == 5) V12 = v; else if (k == 6) V20 = v; else if (k == 7) V21 = v; else V22 = v;
        }
    }

    struct Qef
    {
        public float A00, A01, A02, A11, A12, A22, B0, B1, B2, Sx, Sy, Sz, Nx, Ny, Nz;
        public int N;
    }

    public struct DetailColumns : IColumnField
    {
        public TerrainDetail Detail;
        public float StepM;

        public float Height(int i, int k)
        {
            Fallbacks.Add(Fallbacks.MeshPoints);
            return Detail.Sample(i * StepM, k * StepM);
        }

        public float At(float x, float z) => Detail.Sample(x, z);
    }

    public struct NetsBuffers : INetsSink, IFaceMesh
    {
        public List<float> Verts;
        public List<int> Tris;
        int[] ints;
        float[] floats, nodes;

        public void Begin(int ints, int floats)
        {
            Verts = new List<float>();
            Tris = new List<int>();
            this.ints = new int[ints];
            this.floats = new float[floats];
        }

        public int GetInt(int k) => ints[k];
        public void SetInt(int k, int v) => ints[k] = v;
        public float GetFloat(int k) => floats[k];
        public void SetFloat(int k, float v) => floats[k] = v;
        public void BeginNodes(int count) => nodes = new float[count];
        public float GetNode(int k) => nodes[k];
        public void SetNode(int k, float v) => nodes[k] = v;

        public int AddVertex(float x, float y, float z, float nx, float ny, float nz)
        {
            Verts.Add(x); Verts.Add(y); Verts.Add(z); Verts.Add(nx); Verts.Add(ny); Verts.Add(nz);
            return Verts.Count / 6 - 1;
        }

        public void AddTriangle(int a, int b, int c)
        {
            Tris.Add(a); Tris.Add(b); Tris.Add(c);
        }

        public int CornerCount => Tris.Count;
        public float X(int v) => Verts[6 * v];
        public float Y(int v) => Verts[6 * v + 1];
        public float Z(int v) => Verts[6 * v + 2];
        public int Corner(int k) => Tris[k];
        public void SetCorner(int k, int v) => Tris[k] = v;

        public bool SameSurfaceAs(NetsBuffers o)
        {
            var mine = Faces(this);
            var theirs = Faces(o);
            if (mine.Count != theirs.Count) return false;
            for (int k = 0; k < mine.Count; k++)
                if (mine[k] != theirs[k]) return false;
            return true;
        }

        public bool SameRimAs(NetsBuffers o, int cells)
        {
            int w = cells + 1;
            for (int k = 0; k < w; k++)
                for (int i = 0; i < w; i++)
                {
                    if (i != 0 && k != 0 && i != cells && k != cells) continue;
                    int col = 3 * (k * w + i), count = ints[col + 1] - ints[col];
                    if (count != o.ints[col + 1] - o.ints[col] || ints[col] != o.ints[col]) return false;
                    for (int q = 0; q < count * 6; q++)
                        if (BitConverter.SingleToInt32Bits(Verts[ints[col + 2] * 6 + q]) != BitConverter.SingleToInt32Bits(o.Verts[o.ints[col + 2] * 6 + q])) return false;
                }
            return true;
        }

        static List<string> Faces(NetsBuffers b)
        {
            var list = new List<string>(b.Tris.Count / 3);
            var v = new string[3];
            for (int t = 0; t < b.Tris.Count; t += 3)
            {
                for (int q = 0; q < 3; q++)
                {
                    int o = b.Tris[t + q] * 6;
                    v[q] = BitConverter.SingleToInt32Bits(b.Verts[o]).ToString("x8", System.Globalization.CultureInfo.InvariantCulture) + BitConverter.SingleToInt32Bits(b.Verts[o + 1]).ToString("x8", System.Globalization.CultureInfo.InvariantCulture) + BitConverter.SingleToInt32Bits(b.Verts[o + 2]).ToString("x8", System.Globalization.CultureInfo.InvariantCulture);
                }
                int m = string.CompareOrdinal(v[0], v[1]) <= 0 ? (string.CompareOrdinal(v[0], v[2]) <= 0 ? 0 : 2) : (string.CompareOrdinal(v[1], v[2]) <= 0 ? 1 : 2);
                list.Add(v[m] + v[(m + 1) % 3] + v[(m + 2) % 3]);
            }
            list.Sort(string.CompareOrdinal);
            return list;
        }

        public int ColumnStart(int col) => ints[3 * col];
        public int ColumnEnd(int col) => ints[3 * col + 1];
        public int ColumnBase(int col) => ints[3 * col + 2];

        public bool SameAs(NetsBuffers o)
        {
            if (Verts.Count != o.Verts.Count || Tris.Count != o.Tris.Count) return false;
            for (int k = 0; k < Verts.Count; k++)
                if (BitConverter.SingleToInt32Bits(Verts[k]) != BitConverter.SingleToInt32Bits(o.Verts[k])) return false;
            for (int k = 0; k < Tris.Count; k++)
                if (Tris[k] != o.Tris[k]) return false;
            return true;
        }
    }

    public struct NetsChunk
    {
        public int X0, Z0, Cells;
        public float StepM;
    }

    public static class SurfaceNets
    {
        public static void HeightRange<T>(T columns, NetsChunk c, out int jMin, out int jMax) where T : struct, IColumnField
        {
            float lo = float.MaxValue, hi = float.MinValue;
            for (int k = c.Z0 - 1; k <= c.Z0 + c.Cells; k++)
                for (int i = c.X0 - 1; i <= c.X0 + c.Cells; i++)
                {
                    float h = columns.Height(i, k);
                    lo = Math.Min(lo, h); hi = Math.Max(hi, h);
                }
            jMin = (int)Math.Floor(lo / c.StepM) - 2;
            jMax = (int)Math.Floor(hi / c.StepM) + 3;
        }

        public static void General<TField, TSink>(TField field, NetsChunk c, int jMin, int jMax, ref TSink sink)
            where TField : struct, ISolidField where TSink : struct, INetsSink
        {
            Span<EditEffect> known = stackalloc EditEffect[1];
            EditEffect.Forget(known);
            int w = c.Cells + 1, layers = jMax - jMin, bx = c.X0 - 1, bz = c.Z0 - 1, gl = layers + 1, gw = w + 1;
            sink.Begin(w * w * layers, 0);
            var g = new float[gw * gw * gl];
            for (int k = 0; k < gw; k++)
                for (int i = 0; i < gw; i++)
                    for (int j = 0; j < gl; j++)
                        g[(k * gw + i) * gl + j] = field.Density(bx + i, jMin + j, bz + k);
            for (int k = 0; k < w; k++)
                for (int i = 0; i < w; i++)
                {
                    int ci = bx + i, ck = bz + k, o = (k * gw + i) * gl, ox = o + gl, oz = o + gw * gl, oxz = oz + gl;
                    for (int j = jMin; j < jMax; j++)
                    {
                        int q = j - jMin;
                        sink.SetInt((k * w + i) * layers + q, Cell(ref sink, field, known, ci, j, ck, c.StepM, g[o + q], g[ox + q], g[o + q + 1], g[ox + q + 1], g[oz + q], g[oxz + q], g[oz + q + 1], g[oxz + q + 1]));
                    }
                }
            for (int k = 1; k < w; k++)
                for (int i = 1; i < w; i++)
                {
                    int o = (k * gw + i) * gl;
                    for (int j = jMin; j < jMax; j++)
                    {
                        int q = j - jMin;
                        bool p = g[o + q] > 0;
                        int a = (k * w + i) * layers + q, dz = w * layers;
                        bool mid = j > jMin && j < jMax - 1;
                        if (mid && p != g[o + gl + q] > 0) Quad(ref sink, p, a - 1 - dz, a - dz, a, a - 1);
                        if (p != g[o + q + 1] > 0) Quad(ref sink, p, a - dz - layers, a - layers, a, a - dz);
                        if (mid && p != g[o + gw * gl + q] > 0) Quad(ref sink, p, a - layers - 1, a - 1, a, a - layers);
                    }
                }
        }

        public static void Heightfield<TCols, TSink>(TCols columns, NetsChunk c, ref TSink sink)
            where TCols : struct, IColumnField where TSink : struct, INetsSink =>
            Edited(columns, default(NoEdits), c, ref sink);

        public static void Edited<TCols, TEdits, TSink>(TCols columns, TEdits edits, NetsChunk c, ref TSink sink)
            where TCols : struct, IColumnField where TEdits : struct, IEditList where TSink : struct, INetsSink =>
            Edited(columns, edits, c, ref sink, true);

        public static void Edited<TCols, TEdits, TSink>(TCols columns, TEdits edits, NetsChunk c, ref TSink sink, bool skip)
            where TCols : struct, IColumnField where TEdits : struct, IEditList where TSink : struct, INetsSink
        {
            int w = c.Cells + 1;
            Layout(columns, edits, c, ref sink);
            Vertices(columns, edits, c, ref sink, skip, 0, w);
            Quads(edits, c, ref sink, skip, 1, w);
        }

        public static void EditedRows<TCols, TEdits>(TCols columns, TEdits edits, NetsChunk c, ref NetsBuffers sink, int rows)
            where TCols : struct, IColumnField where TEdits : struct, IEditList
        {
            int w = c.Cells + 1, bands = (w + rows - 1) / rows;
            LayoutNodes(columns, edits, c, ref sink);
            var tris = new List<int>[bands];
            var shared = sink;
            Workers.For(0, bands, p =>
            {
                var band = shared;
                Nodes(edits, c, ref band, p * rows, NodeRows(c, rows, p * rows));
            });
            var verts = new float[6 * Spans(c, ref sink)];
            Workers.For(0, bands, p =>
            {
                int k0 = p * rows, k1 = Math.Min(k0 + rows, w);
                var band = new BandSink { Layout = shared, Verts = verts, Tris = new List<int>(), Cursor = shared.GetInt(3 * k0 * w + 2) };
                Vertices(columns, edits, c, ref band, true, k0, k1);
                Quads(edits, c, ref band, true, k0, k1);
                tris[p] = band.Tris;
            });
            sink.Verts.AddRange(verts);
            foreach (var t in tris) sink.Tris.AddRange(t);
            Simplify.Slivers(ref sink);
        }

        struct BandSink : INetsSink
        {
            public NetsBuffers Layout;
            public float[] Verts;
            public List<int> Tris;
            public int Cursor;
            public void Begin(int ints, int floats) { }
            public int GetInt(int k) => Layout.GetInt(k);
            public void BeginNodes(int count) { }
            public float GetNode(int k) => Layout.GetNode(k);
            public void SetNode(int k, float v) => Layout.SetNode(k, v);
            public void SetInt(int k, int v) { }
            public float GetFloat(int k) => Layout.GetFloat(k);
            public void SetFloat(int k, float v) { }

            public int AddVertex(float x, float y, float z, float nx, float ny, float nz)
            {
                int v = 6 * Cursor;
                Verts[v] = x; Verts[v + 1] = y; Verts[v + 2] = z; Verts[v + 3] = nx; Verts[v + 4] = ny; Verts[v + 5] = nz;
                return Cursor++;
            }

            public void AddTriangle(int a, int b, int c)
            {
                Tris.Add(a); Tris.Add(b); Tris.Add(c);
            }
        }

        const int NodeInts = 5;

        public static int NodeAt(NetsChunk c, int i, int k) => 3 * (c.Cells + 1) * (c.Cells + 1) + NodeInts * (k * (c.Cells + 2) + i);

        public static int LayoutInts(NetsChunk c) => 3 * (c.Cells + 1) * (c.Cells + 1) + NodeInts * (c.Cells + 2) * (c.Cells + 2);

        public static int LayoutFloats(NetsChunk c)
        {
            int hw = c.Cells + 2, rw = hw + 2;
            return rw * rw + hw * hw;
        }

        public static int Layout<TCols, TEdits, TSink>(TCols columns, TEdits edits, NetsChunk c, ref TSink sink)
            where TCols : struct, IColumnField where TEdits : struct, IEditList where TSink : struct, INetsSink
        {
            LayoutNodes(columns, edits, c, ref sink);
            Nodes(edits, c, ref sink, 0, c.Cells + 2);
            return Spans(c, ref sink);
        }

        static void LayoutNodes<TCols, TEdits, TSink>(TCols columns, TEdits edits, NetsChunk c, ref TSink sink)
            where TCols : struct, IColumnField where TEdits : struct, IEditList where TSink : struct, INetsSink
        {
            LayoutColumns(columns, c, ref sink);
            Ranges(edits, c, ref sink, 0, c.Cells + 2);
            NodeSpans(edits, c, ref sink);
        }

        public static void LayoutColumns<TCols, TSink>(TCols columns, NetsChunk c, ref TSink sink) where TCols : struct, IColumnField where TSink : struct, INetsSink
        {
            int hw = c.Cells + 2, rw = hw + 2, bx = c.X0 - 1, bz = c.Z0 - 1, sl = rw * rw;
            float s = c.StepM;
            sink.Begin(LayoutInts(c), LayoutFloats(c));
            for (int k = 0; k < rw; k++)
                for (int i = 0; i < rw; i++)
                    sink.SetFloat(k * rw + i, columns.Height(bx - 1 + i, bz - 1 + k));
            for (int k = 0; k < hw; k++)
                for (int i = 0; i < hw; i++)
                {
                    int r = (k + 1) * rw + i + 1;
                    sink.SetFloat(sl + k * hw + i, Features.Slope(sink.GetFloat(r + 1), sink.GetFloat(r - 1), sink.GetFloat(r + rw), sink.GetFloat(r - rw), s));
                }
        }

        public static void Ranges<TEdits, TSink>(TEdits edits, NetsChunk c, ref TSink sink, int k0, int k1) where TEdits : struct, IEditList where TSink : struct, INetsSink
        {
            int w = c.Cells + 1, hw = w + 1, rw = hw + 2, bx = c.X0 - 1, bz = c.Z0 - 1, nodes = 3 * w * w;
            float s = c.StepM;
            int room = Math.Min(edits.Count, EditRow.Most);
            Span<int> pick = stackalloc int[room];
            Span<float> minX = stackalloc float[room], maxX = stackalloc float[room];
            var row = new EditRow { Pick = pick, MinX = minX, MaxX = maxX };
            for (int k = k0; k < k1; k++)
            {
                row.Fill(edits, (bz + k) * s, (bz + k) * s, false);
                for (int i = 0; i < hw; i++)
                {
                    var near = new CellEdits<TEdits>(edits, row, (bx + i) * s, (bx + i) * s);
                    NodeRange(near, H(ref sink, rw, i, k), s, bx + i, bz + k, out int lo, out int hi);
                    sink.SetInt(nodes + NodeInts * (k * hw + i) + 3, lo);
                    sink.SetInt(nodes + NodeInts * (k * hw + i) + 4, hi);
                }
            }
        }

        static int Clip<TSink>(ref TSink sink, int w, int hw, int nodes, int i, int k, int j, int end, int next) where TSink : struct, INetsSink
        {
            int col = 3 * (k * w + i), n00 = nodes + NodeInts * (k * hw + i) + 3, n10 = n00 + NodeInts, n01 = n00 + NodeInts * hw, n11 = n01 + NodeInts;
            int first = Math.Min(Math.Min(sink.GetInt(n00), sink.GetInt(n10)), Math.Min(sink.GetInt(n01), sink.GetInt(n11))) - 1;
            int last = Math.Max(Math.Max(sink.GetInt(n00 + 1), sink.GetInt(n10 + 1)), Math.Max(sink.GetInt(n01 + 1), sink.GetInt(n11 + 1))) + 1;
            j = Math.Min(Math.Max(j, first), end);
            end = Math.Max(j, Math.Min(end, last));
            sink.SetInt(col, j);
            sink.SetInt(col + 1, end);
            sink.SetInt(col + 2, next);
            return next + end - j;
        }

        public static void NodeSpans<TEdits, TSink>(TEdits edits, NetsChunk c, ref TSink sink) where TEdits : struct, IEditList where TSink : struct, INetsSink
        {
            int w = c.Cells + 1, hw = w + 1, rw = hw + 2, bx = c.X0 - 1, bz = c.Z0 - 1, nodes = 3 * w * w, total = 0;
            float s = c.StepM;
            int room = Math.Min(edits.Count, EditRow.Most);
            Span<int> pick = stackalloc int[room];
            Span<float> minX = stackalloc float[room], maxX = stackalloc float[room];
            var row = new EditRow { Pick = pick, MinX = minX, MaxX = maxX };
            for (int k = 0; k < w; k++)
            {
                row.Fill(edits, (bz + k) * s, (bz + k + 1) * s, false);
                for (int i = 0; i < w; i++)
                {
                    Span(new CellEdits<TEdits>(edits, row, (bx + i) * s, (bx + i + 1) * s), H(ref sink, rw, i, k), H(ref sink, rw, i + 1, k), H(ref sink, rw, i, k + 1), H(ref sink, rw, i + 1, k + 1), s, bx + i, bz + k, out int j, out int end);
                    Clip(ref sink, w, hw, nodes, i, k, j, end, 0);
                }
            }
            for (int k = 0; k < hw; k++)
                for (int i = 0; i < hw; i++)
                {
                    int a = int.MaxValue, b = int.MinValue;
                    for (int ck = Math.Max(k - 1, 0); ck <= Math.Min(k, w - 1); ck++)
                        for (int ci = Math.Max(i - 1, 0); ci <= Math.Min(i, w - 1); ci++)
                        {
                            a = Math.Min(a, sink.GetInt(3 * (ck * w + ci)));
                            b = Math.Max(b, sink.GetInt(3 * (ck * w + ci) + 1));
                        }
                    int n = nodes + NodeInts * (k * hw + i);
                    sink.SetInt(n, a);
                    sink.SetInt(n + 1, b);
                    sink.SetInt(n + 2, total - a);
                    total += b - a + 1;
                }
            sink.BeginNodes(total);
        }

        public static void Nodes<TEdits, TSink>(TEdits edits, NetsChunk c, ref TSink sink, int k0, int k1)
            where TEdits : struct, IEditList where TSink : struct, INetsSink
        {
            int w = c.Cells + 1, hw = w + 1, rw = hw + 2, bx = c.X0 - 1, bz = c.Z0 - 1, sl = rw * rw, nodes = 3 * w * w;
            float s = c.StepM;
            const int b = Features.ColumnBlock;
            Span<float> d = stackalloc float[b], hole = stackalloc float[b], low = stackalloc float[b], kk = stackalloc float[b], cut = stackalloc float[b];
            int room = Math.Min(edits.Count, EditRow.Most);
            Span<int> pick = stackalloc int[room];
            Span<float> minX = stackalloc float[room], maxX = stackalloc float[room];
            var row = new EditRow { Pick = pick, MinX = minX, MaxX = maxX };
            for (int k = k0; k < k1; k++)
            {
                row.Fill(edits, (bz + k) * s, (bz + k) * s, false);
                for (int i = 0; i < hw; i++)
                {
                    var near = new CellEdits<TEdits>(edits, row, (bx + i) * s, (bx + i) * s);
                    int n = nodes + NodeInts * (k * hw + i), off = sink.GetInt(n + 2), start = sink.GetInt(n), end = sink.GetInt(n + 1);
                    float h = H(ref sink, rw, i, k), l = sink.GetFloat(sl + k * hw + i), x = (bx + i) * s, z = (bz + k) * s;
                    for (int j = start; j <= end; j += b)
                    {
                        int m = Math.Min(b, end - j + 1);
                        Features.EditColumn(near, h, l, x, z, s, j, m, d, hole, low, kk, cut);
                        for (int t = 0; t < m; t++) sink.SetNode(off + j + t, d[t]);
                    }
                    int lo = Math.Max(start, sink.GetInt(n + 3)), hi = Math.Min(end, sink.GetInt(n + 4));
                    while (lo <= hi && sink.GetNode(off + lo) > 0) lo++;
                    while (hi >= lo && !(sink.GetNode(off + hi) > 0)) hi--;
                    sink.SetInt(n + 3, lo);
                    sink.SetInt(n + 4, hi);
                }
            }
        }

        public static int Spans<TSink>(NetsChunk c, ref TSink sink) where TSink : struct, INetsSink
        {
            int w = c.Cells + 1, hw = w + 1, nodes = 3 * w * w, next = 0;
            for (int k = 0; k < w; k++)
                for (int i = 0; i < w; i++)
                {
                    int col = 3 * (k * w + i);
                    next = Clip(ref sink, w, hw, nodes, i, k, sink.GetInt(col), sink.GetInt(col + 1), next);
                }
            return next;
        }

        public static int NodeRows(NetsChunk c, int rows, int k0) => k0 + rows >= c.Cells + 1 ? c.Cells + 2 : k0 + rows;

        static float Node<TSink>(ref TSink sink, int n, int j) where TSink : struct, INetsSink => sink.GetNode(sink.GetInt(n + 2) + j);

        static bool Differs<TSink>(ref TSink sink, int n, int j, bool p) where TSink : struct, INetsSink =>
            j >= sink.GetInt(n) && j <= sink.GetInt(n + 1) && p != Node(ref sink, n, j) > 0;

        public static void Vertices<TCols, TEdits, TSink>(TCols columns, TEdits edits, NetsChunk c, ref TSink sink, bool skip, int k0, int k1)
            where TCols : struct, IColumnField where TEdits : struct, IEditList where TSink : struct, INetsSink
        {
            int w = c.Cells + 1, hw = w + 1, rw = hw + 2, bx = c.X0 - 1, bz = c.Z0 - 1, sl = rw * rw, nodes = 3 * w * w;
            float s = c.StepM;
            int room = Math.Min(edits.Count, EditRow.Most);
            Span<int> pick = stackalloc int[room];
            Span<float> minX = stackalloc float[room], maxX = stackalloc float[room];
            var row = new EditRow { Pick = pick, MinX = minX, MaxX = maxX };
            Span<EditEffect> known = stackalloc EditEffect[room > 0 ? EditEffect.Slots : 1];
            EditEffect.Forget(known);
            for (int k = k0; k < k1; k++)
            {
                row.Fill(edits, (bz + k - CellReach) * s, (bz + k + 1 + CellReach) * s, true);
                for (int i = 0; i < w; i++)
                {
                    var near = new CellEdits<TEdits>(edits, row, (bx + i - CellReach) * s, (bx + i + 1 + CellReach) * s);
                    var solid = new EditedSolid<TCols, CellEdits<TEdits>> { Columns = columns, Edits = near, StepM = s, Without = ~row.Shapes };
                    int ci = bx + i, ck = bz + k, col = 3 * (k * w + i);
                    float h00 = H(ref sink, rw, i, k), h10 = H(ref sink, rw, i + 1, k);
                    float h01 = H(ref sink, rw, i, k + 1), h11 = H(ref sink, rw, i + 1, k + 1);
                    float l00 = sink.GetFloat(sl + k * hw + i), l10 = sink.GetFloat(sl + k * hw + i + 1);
                    float l01 = sink.GetFloat(sl + (k + 1) * hw + i), l11 = sink.GetFloat(sl + (k + 1) * hw + i + 1);
                    int n00 = nodes + NodeInts * (k * hw + i), n10 = n00 + NodeInts, n01 = n00 + NodeInts * hw, n11 = n01 + NodeInts;
                    for (int j = sink.GetInt(col), end = sink.GetInt(col + 1); j < end; j++)
                    {
                        if (!skip) { Emit(ref sink, solid, near, known, ci, j, ck, s, h00, h10, h01, h11, l00, l10, l01, l11, true); continue; }
                        int v = Cell(ref sink, solid, known, ci, j, ck, s, Node(ref sink, n00, j), Node(ref sink, n10, j), Node(ref sink, n00, j + 1), Node(ref sink, n10, j + 1),
                            Node(ref sink, n01, j), Node(ref sink, n11, j), Node(ref sink, n01, j + 1), Node(ref sink, n11, j + 1));
                        if (v < 0) sink.AddVertex((ci + 0.5f) * s, (j + 0.5f) * s, (ck + 0.5f) * s, 0, 1, 0);
                    }
                }
            }
        }

        public static void Quads<TEdits, TSink>(TEdits edits, NetsChunk c, ref TSink sink, bool skip, int k0, int k1)
            where TEdits : struct, IEditList where TSink : struct, INetsSink
        {
            int w = c.Cells + 1, hw = w + 1, rw = hw + 2, bx = c.X0 - 1, bz = c.Z0 - 1, sl = rw * rw, nodes = 3 * w * w;
            float s = c.StepM;
            for (int k = Math.Max(k0, 1); k < k1; k++)
                for (int i = 1; i < w; i++)
                {
                    int ci = bx + i, ck = bz + k;
                    int col = 3 * (k * w + i), cx = col - 3, cz = col - 3 * w, cxz = cz - 3;
                    int jLo = Math.Min(Math.Min(sink.GetInt(col), sink.GetInt(cx)), Math.Min(sink.GetInt(cz), sink.GetInt(cxz)));
                    int jHi = Math.Max(Math.Max(sink.GetInt(col + 1), sink.GetInt(cx + 1)), Math.Max(sink.GetInt(cz + 1), sink.GetInt(cxz + 1)));
                    float h = H(ref sink, rw, i, k), hx = H(ref sink, rw, i + 1, k), hz = H(ref sink, rw, i, k + 1);
                    float l = sink.GetFloat(sl + k * hw + i), lx = sink.GetFloat(sl + k * hw + i + 1), lz = sink.GetFloat(sl + (k + 1) * hw + i);
                    float xa = ci * s, xb = (ci + 1) * s, za = ck * s, zb = (ck + 1) * s;
                    int n = nodes + NodeInts * (k * hw + i), nx = n + NodeInts, nz = n + NodeInts * hw;
                    for (int j = jLo; j < jHi; j++)
                    {
                        if (skip)
                        {
                            bool f = Node(ref sink, n, j) > 0;
                            if (Differs(ref sink, nx, j, f)) QuadAt(ref sink, f, cz, j - 1, cz, j, col, j, col, j - 1);
                            if (Differs(ref sink, n, j + 1, f)) QuadAt(ref sink, f, cxz, j, cx, j, col, j, cz, j);
                            if (Differs(ref sink, nz, j, f)) QuadAt(ref sink, f, cx, j - 1, col, j - 1, col, j, cx, j);
                            continue;
                        }
                        float yb = j * s, yt = (j + 1) * s;
                        bool p = Features.Edit(edits, Features.Level(h - yb, l), xa, yb, za) > 0;
                        if (p != Features.Edit(edits, Features.Level(hx - yb, lx), xb, yb, za) > 0) QuadAt(ref sink, p, cz, j - 1, cz, j, col, j, col, j - 1);
                        if (p != Features.Edit(edits, Features.Level(h - yt, l), xa, yt, za) > 0) QuadAt(ref sink, p, cxz, j, cx, j, col, j, cz, j);
                        if (p != Features.Edit(edits, Features.Level(hz - yb, lz), xa, yb, zb) > 0) QuadAt(ref sink, p, cx, j - 1, col, j - 1, col, j, cx, j);
                    }
                }
        }

        public static int CoarseVertex<TCols, TEdits>(TCols columns, TEdits edits, float s, int ci, int j, int ck, out float x, out float y, out float z)
            where TCols : struct, IColumnField where TEdits : struct, IEditList
            => CoarseVertex(columns, edits, s, ci, j, ck, out x, out y, out z, out _, out _, out _);

        public static int CoarseVertex<TCols, TEdits>(TCols columns, TEdits edits, float s, int ci, int j, int ck, out float x, out float y, out float z, out float nx, out float ny, out float nz)
            where TCols : struct, IColumnField where TEdits : struct, IEditList
            => CoarseVertex(columns, edits, s, ci, j, ck, int.MaxValue, out x, out y, out z, out nx, out ny, out nz);

        public static int CoarseVertex<TCols, TEdits>(TCols columns, TEdits edits, float s, int ci, int j, int ck, int reach, out float x, out float y, out float z, out float nx, out float ny, out float nz)
            where TCols : struct, IColumnField where TEdits : struct, IEditList
        {
            float h00 = columns.Height(ci, ck), h10 = columns.Height(ci + 1, ck), h01 = columns.Height(ci, ck + 1), h11 = columns.Height(ci + 1, ck + 1);
            float l00 = Features.Slope(h10, columns.Height(ci - 1, ck), h01, columns.Height(ci, ck - 1), s);
            float l10 = Features.Slope(columns.Height(ci + 2, ck), h00, h11, columns.Height(ci + 1, ck - 1), s);
            float l01 = Features.Slope(h11, columns.Height(ci - 1, ck + 1), columns.Height(ci, ck + 2), h00, s);
            float l11 = Features.Slope(columns.Height(ci + 2, ck + 1), h01, columns.Height(ci + 1, ck + 2), h10, s);
            Span(edits, h00, h10, h01, h11, s, ci, ck, out int start, out int end);
            j = Math.Max(start, Math.Min(end - 1, j));
            Span<EditEffect> known = stackalloc EditEffect[1];
            EditEffect.Forget(known);
            var sink = new PointSink();
            var solid = new EditedSolid<TCols, TEdits> { Columns = columns, Edits = edits, StepM = s };
            int cell = j;
            for (int d = 0; d < end - start; d++)
            {
                if (d > reach) { cell = int.MinValue / 2; break; }
                int a = j - d, b = j + d;
                if (a >= start && Emit(ref sink, solid, edits, known, ci, a, ck, s, h00, h10, h01, h11, l00, l10, l01, l11, false)) { cell = a; break; }
                if (d > 0 && b < end && Emit(ref sink, solid, edits, known, ci, b, ck, s, h00, h10, h01, h11, l00, l10, l01, l11, false)) { cell = b; break; }
                if (d == end - start - 1) Emit(ref sink, solid, edits, known, ci, j, ck, s, h00, h10, h01, h11, l00, l10, l01, l11, true);
            }
            x = sink.X; y = sink.Y; z = sink.Z;
            nx = sink.NX; ny = sink.NY; nz = sink.NZ;
            return cell;
        }

        public static bool CrossingVertex<TCols, TEdits>(TCols columns, TEdits edits, float s, int ci, int j, int ck, out float x, out float y, out float z, out float nx, out float ny, out float nz)
            where TCols : struct, IColumnField where TEdits : struct, IEditList
        {
            float h00 = columns.Height(ci, ck), h10 = columns.Height(ci + 1, ck), h01 = columns.Height(ci, ck + 1), h11 = columns.Height(ci + 1, ck + 1);
            float l00 = Features.Slope(h10, columns.Height(ci - 1, ck), h01, columns.Height(ci, ck - 1), s);
            float l10 = Features.Slope(columns.Height(ci + 2, ck), h00, h11, columns.Height(ci + 1, ck - 1), s);
            float l01 = Features.Slope(h11, columns.Height(ci - 1, ck + 1), columns.Height(ci, ck + 2), h00, s);
            float l11 = Features.Slope(columns.Height(ci + 2, ck + 1), h01, columns.Height(ci + 1, ck + 2), h10, s);
            Span<EditEffect> known = stackalloc EditEffect[1];
            EditEffect.Forget(known);
            var sink = new PointSink();
            bool hit = Emit(ref sink, new EditedSolid<TCols, TEdits> { Columns = columns, Edits = edits, StepM = s }, edits, known, ci, j, ck, s, h00, h10, h01, h11, l00, l10, l01, l11, false);
            x = sink.X; y = sink.Y; z = sink.Z;
            nx = sink.NX; ny = sink.NY; nz = sink.NZ;
            return hit;
        }

        struct PointSink : INetsSink
        {
            public float X, Y, Z, NX, NY, NZ;
            public void Begin(int ints, int floats) { }
            public int GetInt(int k) => 0;
            public void SetInt(int k, int v) { }
            public float GetFloat(int k) => 0;
            public void SetFloat(int k, float v) { }
            public void BeginNodes(int count) { }
            public float GetNode(int k) => 0;
            public void SetNode(int k, float v) { }
            public int AddVertex(float x, float y, float z, float nx, float ny, float nz) { X = x; Y = y; Z = z; NX = nx; NY = ny; NZ = nz; return 0; }
            public void AddTriangle(int a, int b, int c) { }
        }

        static void Span<TEdits>(TEdits edits, float h00, float h10, float h01, float h11, float s, int ci, int ck, out int j, out int end) where TEdits : struct, IEditList
        {
            float lo = Math.Min(Math.Min(h00, h10), Math.Min(h01, h11));
            j = (int)Math.Floor(lo / s) - 2;
            while (!AllInside(h00, h10, h01, h11, j - 1, s)) j--;
            while (AllInside(h00, h10, h01, h11, j, s)) j++;
            end = j;
            while (!AllOutside(h00, h10, h01, h11, end, s)) end++;
            Fallbacks.Add(Fallbacks.EditChecks, edits.Count);
            for (int q = 0, count = edits.Count; q < count; q++)
            {
                var e = edits.At(q);
                if (e.MaxX < ci * s || e.MinX > (ci + 1) * s || e.MaxZ < ck * s || e.MinZ > (ck + 1) * s) continue;
                j = Math.Min(j, (int)Math.Floor(e.MinY / s) - 1);
                end = Math.Max(end, (int)Math.Floor(e.MaxY / s) + 2);
            }
        }

        public static void NodeRange<TEdits>(TEdits edits, float h, float s, int ni, int nk, out int lo, out int hi) where TEdits : struct, IEditList
        {
            float x = ni * s, z = nk * s;
            int bottom = (int)Math.Floor(h / s) - 1, top = (int)Math.Ceiling(h / s) + 1, clear = int.MaxValue;
            bool raised = false;
            Fallbacks.Add(Fallbacks.EditChecks, edits.Count);
            for (int q = 0, count = edits.Count; q < count; q++)
            {
                var e = edits.At(q);
                if (e.MaxX < x || e.MinX > x || e.MaxZ < z || e.MinZ > z) continue;
                float yLo, yHi, open = float.MinValue;
                if (e.Shape == FeatureEdit.Scar) e.ScarSpan(x, z, out yLo, out yHi, out open);
                else e.Column(x, z, out yLo, out yHi);
                if (e.Kind == FeatureEdit.Add && e.Shape != FeatureEdit.Trail) { if (yHi > yLo) { top = Math.Max(top, (int)Math.Ceiling(yHi / s) + 1); raised = true; } }
                else if (yHi > yLo)
                {
                    bottom = Math.Min(bottom, (int)Math.Floor(yLo / s) - 1);
                    if (open > float.MinValue) clear = Math.Min(clear, (int)Math.Ceiling(open / s) + 1);
                }
            }
            if (!raised) top = Math.Max(bottom, Math.Min(top, clear));
            lo = bottom;
            hi = top;
        }

        static bool Emit<TSink, TCols, TEdits>(ref TSink sink, EditedSolid<TCols, TEdits> solid, TEdits edits, Span<EditEffect> known, int ci, int j, int ck, float s,
            float h00, float h10, float h01, float h11, float l00, float l10, float l01, float l11, bool fill)
            where TSink : struct, INetsSink where TCols : struct, IColumnField where TEdits : struct, IEditList
        {
            float xa = ci * s, xb = (ci + 1) * s, za = ck * s, zb = (ck + 1) * s;
            Span<float> d00 = stackalloc float[2], d10 = stackalloc float[2], d01 = stackalloc float[2], d11 = stackalloc float[2];
            Span<float> hole = stackalloc float[2], low = stackalloc float[2], k = stackalloc float[2], cut = stackalloc float[2];
            Features.EditColumn(edits, h00, l00, xa, za, s, j, 2, d00, hole, low, k, cut);
            Features.EditColumn(edits, h10, l10, xb, za, s, j, 2, d10, hole, low, k, cut);
            Features.EditColumn(edits, h01, l01, xa, zb, s, j, 2, d01, hole, low, k, cut);
            Features.EditColumn(edits, h11, l11, xb, zb, s, j, 2, d11, hole, low, k, cut);
            int v = Cell(ref sink, solid, known, ci, j, ck, s, d00[0], d10[0], d00[1], d10[1], d01[0], d11[0], d01[1], d11[1]);
            if (v < 0 && fill) sink.AddVertex((ci + 0.5f) * s, (j + 0.5f) * s, (ck + 0.5f) * s, 0, 1, 0);
            return v >= 0;
        }

        static float H<TSink>(ref TSink sink, int rw, int i, int k) where TSink : struct, INetsSink => sink.GetFloat((k + 1) * rw + i + 1);

        static bool AllInside(float a, float b, float c, float d, int j, float s)
        {
            float y = (j + 1) * s;
            return a - y > 0 && b - y > 0 && c - y > 0 && d - y > 0;
        }

        static bool AllOutside(float a, float b, float c, float d, int j, float s)
        {
            float y = j * s;
            return !(a - y > 0) && !(b - y > 0) && !(c - y > 0) && !(d - y > 0);
        }

        static void QuadAt<TSink>(ref TSink sink, bool solidLow, int c0, int j0, int c1, int j1, int c2, int j2, int c3, int j3) where TSink : struct, INetsSink
        {
            int a = Vertex(ref sink, c0, j0), b = Vertex(ref sink, c1, j1), c = Vertex(ref sink, c2, j2), d = Vertex(ref sink, c3, j3);
            if (solidLow) { sink.AddTriangle(a, b, d); sink.AddTriangle(d, b, c); }
            else { sink.AddTriangle(a, d, b); sink.AddTriangle(d, c, b); }
        }

        static int Vertex<TSink>(ref TSink sink, int col, int j) where TSink : struct, INetsSink =>
            sink.GetInt(col + 2) + j - sink.GetInt(col);

        static int Cell<TSink, TField>(ref TSink sink, TField field, Span<EditEffect> known, int ci, int j, int ck, float s, float d0, float d1, float d2, float d3, float d4, float d5, float d6, float d7)
            where TSink : struct, INetsSink where TField : struct, ISolidField
        {
            bool a0 = d0 > 0, any = a0 | d1 > 0 | d2 > 0 | d3 > 0 | d4 > 0 | d5 > 0 | d6 > 0 | d7 > 0;
            bool all = a0 & d1 > 0 & d2 > 0 & d3 > 0 & d4 > 0 & d5 > 0 & d6 > 0 & d7 > 0;
            if (!any || all) return -1;
            float sx = 0, sy = 0, sz = 0;
            int n = 0;
            Edge(d0, d1, 0, 0, 0, 0, ref sx, ref sy, ref sz, ref n);
            Edge(d2, d3, 0, 1, 0, 0, ref sx, ref sy, ref sz, ref n);
            Edge(d4, d5, 0, 0, 1, 0, ref sx, ref sy, ref sz, ref n);
            Edge(d6, d7, 0, 1, 1, 0, ref sx, ref sy, ref sz, ref n);
            Edge(d0, d2, 0, 0, 0, 1, ref sx, ref sy, ref sz, ref n);
            Edge(d1, d3, 1, 0, 0, 1, ref sx, ref sy, ref sz, ref n);
            Edge(d4, d6, 0, 0, 1, 1, ref sx, ref sy, ref sz, ref n);
            Edge(d5, d7, 1, 0, 1, 1, ref sx, ref sy, ref sz, ref n);
            Edge(d0, d4, 0, 0, 0, 2, ref sx, ref sy, ref sz, ref n);
            Edge(d1, d5, 1, 0, 0, 2, ref sx, ref sy, ref sz, ref n);
            Edge(d2, d6, 0, 1, 0, 2, ref sx, ref sy, ref sz, ref n);
            Edge(d3, d7, 1, 1, 0, 2, ref sx, ref sy, ref sz, ref n);
            float fx = sx / n, fy = sy / n, fz = sz / n;
            float gx, gy, gz, nx = 0, ny = 0, nz = 0, lit = 0;
            bool sharp = field.Sharp(ci, j, ck), round = !sharp && field.Round(ci, j, ck), rough = !sharp && !round && field.Rough(ci, j, ck), solid = sharp || round || rough;
            Span<NearEdit> near = solid ? stackalloc NearEdit[Features.NearMost] : default;
            Span<EditAt> column = solid ? stackalloc EditAt[Features.NearMost] : default;
            if (sharp)
            {
                var f = Corners(field, ci, j, ck, s, near, column, known);
                Sharpen(ref f, d0, d1, d2, d3, d4, d5, d6, d7, ref fx, ref fy, ref fz, out nx, out ny, out nz);
                lit = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
                if (lit > 0 && s > SettleStepM) { gx = nx; gy = ny; gz = nz; }
                else Gradient(ref f, fx, fy, fz, out gx, out gy, out gz);
            }
            else if (round)
            {
                var f = Corners(field, ci, j, ck, s, near, column, known);
                Project(ref f, ref fx, ref fy, ref fz);
                Gradient(ref f, fx, fy, fz, out gx, out gy, out gz);
            }
            else
            {
                float ux = 1 - fx, uy = 1 - fy, uz = 1 - fz;
                gx = uy * uz * (d1 - d0) + fy * uz * (d3 - d2) + uy * fz * (d5 - d4) + fy * fz * (d7 - d6);
                gy = ux * uz * (d2 - d0) + fx * uz * (d3 - d1) + ux * fz * (d6 - d4) + fx * fz * (d7 - d5);
                gz = ux * uy * (d4 - d0) + fx * uy * (d5 - d1) + ux * fy * (d6 - d2) + fx * fy * (d7 - d3);
                if (rough)
                {
                    var f = Corners(field, ci, j, ck, s, near, column, known);
                    Gradient(ref f, fx, fy, fz, out float ex, out float ey, out float ez);
                    if (ex * gx + ey * gy + ez * gz > CreaseCos * (float)Math.Sqrt((ex * ex + ey * ey + ez * ez) * (gx * gx + gy * gy + gz * gz))) Seat(f, gx, gy, gz, ref fx, ref fy, ref fz);
                    if (s >= NearField.NodeStep(0)) Gradient(ref f, fx, fy, fz, out gx, out gy, out gz);
                }
            }
            float len = (float)Math.Sqrt(gx * gx + gy * gy + gz * gz);
            if (s <= SettleStepM && gy < 0)
            {
                if (-gy < SettleWall * len) SettleAcross(field, ci, j, ck, s, gx, gy, gz, ref fx, fy, ref fz);
                else if (-gy < SettleGrade * len || Math.Max(Math.Abs(d0 - d1 - d4 + d5), Math.Abs(d2 - d3 - d6 + d7)) > SettleTwist * len)
                {
                    float px = (ci + fx) * s, py = (j + fy) * s, pz = (ck + fz) * s, up = field.Ground(px, pz) - py;
                    if (field.Edit(up, px, py, pz) == up) fy = Math.Max(-SettleOver, Math.Min(1 + SettleOver, fy + up / s));
                }
            }
            if (lit > 0) { gx = nx; gy = ny; gz = nz; len = lit; }
            float inv = len > 0 ? -1f / len : 0;
            return sink.AddVertex((ci + fx) * s, (j + fy) * s, (ck + fz) * s, gx * inv, gy * inv, gz * inv);
        }

        const float SettleStepM = 1f, SettleGrade = 0.9f, SettleTwist = 0.4f, SettleOver = 0.5f;
        const float SettleWall = 0.4f, SettleSlackM = 0.1f, SettleReachM = 0.25f;
        const float SeatReach = 0.2f;
        const int SettleTries = 3, SeatTries = 4;
        public const float CellReach = 2f * QefStep;
        const float CreaseCos = 0.7f;
        const float QefStep = 0.05f, QefDrop = 0.1f, QefSlack = 0.1f;
        const int RootSteps = 4;

        static void SettleAcross<TField>(TField field, int ci, int j, int ck, float s, float gx, float gy, float gz, ref float fx, float fy, ref float fz) where TField : struct, ISolidField
        {
            float flat = 1 / (float)Math.Sqrt(gx * gx + gz * gz), ux = gx * flat, uz = gz * flat;
            float x = (ci + fx) * s, y = (j + fy) * s, z = (ck + fz) * s, rise = field.Ground(x, z) - y;
            if (Math.Abs(rise) * -gy * flat <= SettleSlackM || field.Edit(rise, x, y, z) != rise) return;
            float near = 0, far = 0, a = rise, b = rise, step = rise > 0 ? -SettleReachM : SettleReachM;
            for (int t = 0; t < SettleTries && a * b > 0; t++)
            {
                near = far;
                a = b;
                far += step;
                b = field.Ground(x + ux * far, z + uz * far) - y;
            }
            if (a * b > 0 || a == b) return;
            float at = near + (far - near) * a / (a - b);
            fx = Clamp01(fx + ux * at / s);
            fz = Clamp01(fz + uz * at / s);
        }

        static void Seat<TField>(CellField<TField> f, float gx, float gy, float gz, ref float fx, ref float fy, ref float fz) where TField : struct, ISolidField
        {
            float len = (float)Math.Sqrt(gx * gx + gy * gy + gz * gz), off = f.At(fx, fy, fz);
            if (!(len > 0)) return;
            for (int t = 0; t < SeatTries && Math.Abs(off) > QefSlack * f.S; t++)
            {
                float step = Math.Max(-SeatReach, Math.Min(SeatReach, off / f.S)) / len;
                float x = Clamp01(fx - gx * step), y = Clamp01(fy - gy * step), z = Clamp01(fz - gz * step), next = f.At(x, y, z);
                if (Math.Abs(next) >= Math.Abs(off)) return;
                fx = x;
                fy = y;
                fz = z;
                off = next;
            }
        }

        static void Gradient<TField>(ref CellField<TField> f, float fx, float fy, float fz, out float gx, out float gy, out float gz) where TField : struct, ISolidField
        {
            float e = QefStep;
            gx = f.At(fx + e, fy, fz) - f.At(fx - e, fy, fz);
            f.Stand(fx, fz, fy - e, fy + e);
            gy = f.Up(fy + e) - f.Up(fy - e);
            gz = f.At(fx, fy, fz + e) - f.At(fx, fy, fz - e);
        }

        static CellField<TField> Corners<TField>(TField field, int ci, int j, int ck, float s, Span<NearEdit> near, Span<EditAt> column, Span<EditEffect> known) where TField : struct, ISolidField
            => new CellField<TField>
            {
                F = field, S = s, I = ci, J = j, K = ck,
                B0 = field.Base(ci, j, ck), B1 = field.Base(ci + 1, j, ck), B2 = field.Base(ci, j + 1, ck), B3 = field.Base(ci + 1, j + 1, ck),
                B4 = field.Base(ci, j, ck + 1), B5 = field.Base(ci + 1, j, ck + 1), B6 = field.Base(ci, j + 1, ck + 1), B7 = field.Base(ci + 1, j + 1, ck + 1),
                Edits = near, Column = column, Known = known,
                Near = near.Length == 0 ? -1 : field.Gather((ci - CellReach) * s, (ci + 1 + CellReach) * s, (j - CellReach) * s, (j + 1 + CellReach) * s, (ck - CellReach) * s, (ck + 1 + CellReach) * s, near),
            };

        static void Sharpen<TField>(ref CellField<TField> f, float d0, float d1, float d2, float d3, float d4, float d5, float d6, float d7, ref float fx, ref float fy, ref float fz, out float nx, out float ny, out float nz)
            where TField : struct, ISolidField
        {
            var q = new Qef();
            Hermite(ref f, ref q, d0, d1, 0, 0, 0, 0);
            Hermite(ref f, ref q, d2, d3, 0, 1, 0, 0);
            Hermite(ref f, ref q, d4, d5, 0, 0, 1, 0);
            Hermite(ref f, ref q, d6, d7, 0, 1, 1, 0);
            Hermite(ref f, ref q, d0, d2, 0, 0, 0, 1);
            Hermite(ref f, ref q, d1, d3, 1, 0, 0, 1);
            Hermite(ref f, ref q, d4, d6, 0, 0, 1, 1);
            Hermite(ref f, ref q, d5, d7, 1, 0, 1, 1);
            Hermite(ref f, ref q, d0, d4, 0, 0, 0, 2);
            Hermite(ref f, ref q, d1, d5, 1, 0, 0, 2);
            Hermite(ref f, ref q, d2, d6, 0, 1, 0, 2);
            Hermite(ref f, ref q, d3, d7, 1, 1, 0, 2);
            nx = 0; ny = 0; nz = 0;
            if (q.N == 0) return;
            fx = q.Sx / q.N; fy = q.Sy / q.N; fz = q.Sz / q.N;
            float r0 = q.B0 - (q.A00 * fx + q.A01 * fy + q.A02 * fz);
            float r1 = q.B1 - (q.A01 * fx + q.A11 * fy + q.A12 * fz);
            float r2 = q.B2 - (q.A02 * fx + q.A12 * fy + q.A22 * fz);
            var m = new Sym { A00 = q.A00, A01 = q.A01, A02 = q.A02, A11 = q.A11, A12 = q.A12, A22 = q.A22, V00 = 1, V11 = 1, V22 = 1 };
            for (int sweep = 0; sweep < 6; sweep++)
            {
                m.Rotate(0, 1); m.Rotate(0, 2); m.Rotate(1, 2);
            }
            float top = Math.Max(Math.Abs(m.A00), Math.Max(Math.Abs(m.A11), Math.Abs(m.A22))), cut = QefDrop * top;
            m.Solve(cut, q.Nx, q.Ny, q.Nz, ref nx, ref ny, ref nz);
            float qx = fx, qy = fy, qz = fz;
            m.Solve(cut, r0, r1, r2, ref qx, ref qy, ref qz);
            qx = Clamp01(qx);
            qy = Clamp01(qy);
            qz = Clamp01(qz);
            if (Math.Abs(f.At(qx, qy, qz)) > QefSlack * f.S)
            {
                float ux = fx, uy = fy, uz = fz;
                for (int it = 0; it < 8 && Math.Abs(f.At(ux, uy, uz)) > QefSlack * f.S; it++) Project(ref f, ref ux, ref uy, ref uz);
                if (Math.Abs(f.At(ux, uy, uz)) < Math.Abs(f.At(fx, fy, fz))) { fx = ux; fy = uy; fz = uz; }
                return;
            }
            fx = qx; fy = qy; fz = qz;
        }

        static void Project<TField>(ref CellField<TField> f, ref float fx, ref float fy, ref float fz) where TField : struct, ISolidField
        {
            Gradient(ref f, fx, fy, fz, out float gx, out float gy, out float gz);
            float g2 = gx * gx + gy * gy + gz * gz;
            if (!(g2 > 0)) return;
            float m = 2 * QefStep * f.At(fx, fy, fz) / g2;
            fx = Clamp01(fx - m * gx);
            fy = Clamp01(fy - m * gy);
            fz = Clamp01(fz - m * gz);
        }

        public static float FieldAt<TCols, TEdits>(TCols columns, TEdits edits, float s, float x, float y, float z)
            where TCols : struct, IColumnField where TEdits : struct, IEditList
        {
            int ci = (int)Math.Floor(x / s), j = (int)Math.Floor(y / s), ck = (int)Math.Floor(z / s);
            return Corners(new EditedSolid<TCols, TEdits> { Columns = columns, Edits = edits, StepM = s }, ci, j, ck, s, default, default, default).At(x / s - ci, y / s - j, z / s - ck);
        }

        public static bool SharpLight<TCols, TEdits>(TCols columns, TEdits edits, float s, int ci, int j, int ck, out float nx, out float ny, out float nz)
            where TCols : struct, IColumnField where TEdits : struct, IEditList
        {
            nx = 0; ny = 0; nz = 0;
            var field = new EditedSolid<TCols, TEdits> { Columns = columns, Edits = edits, StepM = s };
            if (s <= SettleStepM || !field.Sharp(ci, j, ck)) return false;
            Span<NearEdit> near = stackalloc NearEdit[Features.NearMost];
            Span<EditAt> column = stackalloc EditAt[Features.NearMost];
            Span<EditEffect> known = stackalloc EditEffect[1];
            EditEffect.Forget(known);
            var f = Corners(field, ci, j, ck, s, near, column, known);
            float fx = 0, fy = 0, fz = 0;
            Sharpen(ref f, field.Density(ci, j, ck), field.Density(ci + 1, j, ck), field.Density(ci, j + 1, ck), field.Density(ci + 1, j + 1, ck),
                field.Density(ci, j, ck + 1), field.Density(ci + 1, j, ck + 1), field.Density(ci, j + 1, ck + 1), field.Density(ci + 1, j + 1, ck + 1), ref fx, ref fy, ref fz, out nx, out ny, out nz);
            return nx * nx + ny * ny + nz * nz > 0;
        }

        static float Clamp01(float v) => v < 0 ? 0 : v > 1 ? 1 : v;

        static void Hermite<TField>(ref CellField<TField> f, ref Qef q, float da, float db, int ax, int ay, int az, int axis) where TField : struct, ISolidField
        {
            if (da > 0 == db > 0) return;
            float lo = 0, hi = 1, t = da / (da - db);
            if (axis == 1) f.Stand(ax, az, ay - QefStep, ay + 1 + QefStep);
            for (int it = 0; it < RootSteps; it++)
            {
                float dt = axis == 1 ? f.Up(ay + t) : f.At(axis == 0 ? ax + t : ax, ay, axis == 2 ? az + t : az);
                float w = hi - lo;
                if (dt > 0 == da > 0) { lo = t; da = dt; } else { hi = t; db = dt; }
                t = hi - lo > 0.5f * w ? 0.5f * (lo + hi) : lo + (hi - lo) * da / (da - db);
            }
            float px = axis == 0 ? ax + t : ax, py = axis == 1 ? ay + t : ay, pz = axis == 2 ? az + t : az, e = QefStep;
            q.Sx += px; q.Sy += py; q.Sz += pz;
            float gx = f.At(px + e, py, pz) - f.At(px - e, py, pz);
            if (axis != 1) f.Stand(px, pz, py - e, py + e);
            float gy = f.Up(py + e) - f.Up(py - e);
            float gz = f.At(px, py, pz + e) - f.At(px, py, pz - e);
            float len = (float)Math.Sqrt(gx * gx + gy * gy + gz * gz);
            if (!(len > 0)) return;
            gx /= len; gy /= len; gz /= len;
            float dot = gx * px + gy * py + gz * pz;
            q.A00 += gx * gx; q.A01 += gx * gy; q.A02 += gx * gz; q.A11 += gy * gy; q.A12 += gy * gz; q.A22 += gz * gz;
            q.B0 += gx * dot; q.B1 += gy * dot; q.B2 += gz * dot;
            q.Nx += gx; q.Ny += gy; q.Nz += gz;
            q.N++;
        }

        static void Edge(float da, float db, int ax, int ay, int az, int axis, ref float sx, ref float sy, ref float sz, ref int n)
        {
            if (da > 0 == db > 0) return;
            float t = da / (da - db);
            sx += axis == 0 ? ax + t : ax;
            sy += axis == 1 ? ay + t : ay;
            sz += axis == 2 ? az + t : az;
            n++;
        }

        static void Quad<TSink>(ref TSink sink, bool solidLow, int q0, int q1, int q2, int q3) where TSink : struct, INetsSink
        {
            int a = sink.GetInt(q0), b = sink.GetInt(q1), c = sink.GetInt(q2), d = sink.GetInt(q3);
            if (solidLow) { sink.AddTriangle(a, b, d); sink.AddTriangle(d, b, c); }
            else { sink.AddTriangle(a, d, b); sink.AddTriangle(d, c, b); }
        }
    }
}
