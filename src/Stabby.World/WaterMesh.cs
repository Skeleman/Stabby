using System;

namespace Stabby.World
{
    public struct WaterVec
    {
        public float X, Y, Z, W;

        public WaterVec(float x, float y, float z, float w) { X = x; Y = y; Z = z; W = w; }

        public static WaterVec operator *(WaterVec v, float k) => new WaterVec(v.X * k, v.Y * k, v.Z * k, v.W * k);
    }

    public struct WaterVertex
    {
        public float X, Y, Z, R, G, B, A, U, V;
        public WaterVec Reach, Fall, Tint, Curt;
    }

    public struct WaterFoot
    {
        public WaterFall Fall;
        public float Shift, Along, Amount;
    }

    public interface ISheetSink
    {
        int Vertices { get; }
        void Add(in WaterVertex v);
        void Triangle(int a, int b, int c, bool over);
    }

    public interface IWaterSink : ISheetSink
    {
        void Foot(in WaterFoot f);
    }

    public struct MistPuff
    {
        public float X, Y, Z, DirX, DirZ, Flow, Phase, Radius, Drop;
        public int Kind, Liquid;
    }

    public interface IMistSink
    {
        void Puff(in MistPuff p);
    }

    public struct WaterScale
    {
        public float RowM, PxPerM, RiverPx, CurtainPx, LipPx, MistPx;

        public static WaterScale Full => new WaterScale { PxPerM = float.PositiveInfinity };

        public bool Shows(float sizeM, float pixels) => sizeM * PxPerM >= pixels || float.IsPositiveInfinity(PxPerM);
    }

    public readonly struct WaterBox
    {
        public readonly float X0, Z0, X1, Z1;

        WaterBox(float x0, float z0, float x1, float z1) { X0 = x0; Z0 = z0; X1 = x1; Z1 = z1; }

        public static WaterBox All => new WaterBox(float.NegativeInfinity, float.NegativeInfinity, float.PositiveInfinity, float.PositiveInfinity);

        public static WaterBox Of(float x0, float z0, float size, float worldM) => new WaterBox(
            x0 <= 0 ? float.NegativeInfinity : x0, z0 <= 0 ? float.NegativeInfinity : z0,
            x0 + size >= worldM ? float.PositiveInfinity : x0 + size, z0 + size >= worldM ? float.PositiveInfinity : z0 + size);

        public bool Holds(float x, float z) => x >= X0 && x < X1 && z >= Z0 && z < Z1;

        public bool Touches(float x0, float z0, float x1, float z1) => x1 >= X0 && x0 < X1 && z1 >= Z0 && z0 < Z1;
    }

    public struct WaterWalk
    {
        int at;
        WaterSpan span;

        public WaterWalk(int first) { at = first; span = default; }

        public int Id<TWater>(TWater w, int piece) where TWater : struct, IWaterCells
        {
            if (span.Count == 0) span = w.Span(at);
            while (piece >= span.Knot + span.Count) span = w.Span(++at);
            return span.First + piece - span.Knot;
        }

        public RiverPiece Piece<T, TWater>(T g, TWater w, int piece) where T : struct, ICountedCells where TWater : struct, IWaterCells => At(g, w, Id(w, piece));

        public static RiverPiece At<T, TWater>(T g, TWater w, int id) where T : struct, ICountedCells where TWater : struct, IWaterCells => id < g.PieceCount ? g.Piece(id) : w.LakePiece(id - g.PieceCount);
    }

    struct WaterKnot
    {
        public float X, Z, S, W, D, Along, Slope, Current;
        public WaterMix Mix;
    }

    struct WaterPool
    {
        public float X, Y, Z, Until;
        public bool Any;

        public WaterVec At(float s) => !Any ? new WaterVec(WaterMesh.NoPoolX, 0, 0, 0) : s <= Until ? new WaterVec(X, Y, Z, 0) : new WaterVec(WaterMesh.NoPoolX, Y, 0, 0);

        public float Widen(float s, float half) => Any && s <= Until && Z > 0 ? Math.Max(half, Z * (1 - WaterMesh.Unit((s - X) / (WaterMesh.PoolSpread * Z)))) : half;
    }

    struct WaterRow
    {
        public float X, Y, Z, DirX, DirZ, Half, Slope, Fade;
        public WaterVec Reach, Tint;
    }

    struct WaterFan
    {
        int l, r, m, i, prev;
        bool down, over;

        public WaterFan(int left, int right, int count, bool down, bool over)
        {
            l = left; r = right; m = count / 2; i = 0; prev = 0;
            this.down = down;
            this.over = over;
        }

        public void Add<TSink>(ref TSink sink, int v) where TSink : struct, ISheetSink
        {
            if (m == 0) return;
            if (i > 0)
            {
                int apex = i - 1 < m ? l : r;
                if (down) sink.Triangle(apex, prev, v, over);
                else sink.Triangle(prev, apex, v, over);
            }
            if (i == m)
            {
                if (down) sink.Triangle(l, v, r, over);
                else sink.Triangle(v, l, r, over);
            }
            prev = v;
            i++;
        }
    }

    public static class WaterMesh
    {
        const int TurnReach = 6, PlungeReach = 16, KnotsBefore = PlungeReach + WaterQuery.SlopeReach, KnotsAfter = WaterQuery.SlopeReach, MaxKnots = KnotsBefore + WaterRun.MaxPieces + KnotsAfter + 1;
        const float MinHalfM = 6f, MouthStepM = 4f, FallSink = 0.5f, LipBlend = 1.2f, FallRowPx = 1f;
        const int RowsMin = 7, RowsMax = 24, ColsMin = 2, ColsMax = 9, FootBendRows = 4, MaxOffsets = RowsMax * ColsMax;
        const float RowStep = 2f, ColStep = 4f, HugClear = 0.4f, HugRamp = 2f, HugClearPerM = 0.04f, HugUnder = 0.3f, HugReach = 2f, HugReachPerM = 0.6f, HugStep = 0.5f, HugSteps = 12f, HugGap = 0.3f, HugBank = 0.3f;
        const float FootBendPerDrop = 0.25f, FootBendMin = 0.3f, FootBendMax = 1.5f, FootFade = 1f;
        const int MistMax = 6, SprayMax = 12, MistPuffs = 3;
        const float MistPerWidth = 7f, MistPerHeight = 10f, MistPerFlow = 0.5f, MistPerDrop = 0.25f, MistBase = 0.3f, MistMin = 0.5f, MistCap = 9f, MistCapPerDrop = 0.5f, MistCapPerWidth = 0.25f, MistFlowBase = 0.4f, MistJitter = 0.35f, MistSpread = 0.8f, MistAhead = 0.3f, MistWidest = 1.35f;
        const float SprayPerDrop = 0.1f, SprayBase = 0.15f, SprayMin = 0.25f, SprayCap = 4f, SprayStep = 3f, SpraySpread = 0.95f, SprayAhead = 0.2f;
        const float Edge = 0.999f;
        public const float MistPhase = 0.618034f;
        internal const float NoPoolX = -1e5f, PoolSpread = 2f;

        internal static float Unit(float v) => v < 0 ? 0 : v > 1 ? 1 : v;
        static float Lerp(float a, float b, float t) => a + (b - a) * t;
        static float Length(float x, float z) => (float)Math.Sqrt(x * x + z * z);
        static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
        static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;
        static int Round(float v) => (int)Math.Floor(v + 0.5f);
        static float Repeat(float v) => v - (float)Math.Floor(v);

        public static int CurtainRows(float height) => Clamp(Round(height / RowStep), RowsMin, RowsMax);

        public static int CurtainCols(float width) => Clamp(Round(width / ColStep) + 1, ColsMin, ColsMax);

        public static WaterFall Part<TWater>(TWater w, in WaterFall f, int i) where TWater : struct, IWaterCells
        {
            var p = f;
            if (f.RunCount == 0) return p;
            p.U0 = w.FallRun(f.Runs + 2 * i);
            p.U1 = w.FallRun(f.Runs + 2 * i + 1);
            return p;
        }

        public static void Offsets<T>(T g, in WaterFall f, bool hug, Span<float> off, Span<float> tmp) where T : struct, INearCells
        {
            float h = f.Drop + FallSink, half = 0.5f * f.Width;
            int rows = CurtainRows(h), cols = CurtainCols(f.RunWidth);
            for (int j = 0; j < rows; j++)
            {
                float u = j / (rows - 1f), y = u * u * h;
                for (int c = 0; c < cols; c++)
                {
                    float side = f.SideAt(c, cols), sc = side * half, a = f.Bow * side * side, from = j > 0 ? off[(j - 1) * cols + c] : 0;
                    float start = Math.Max(Hydrology.FallThrow(y), from);
                    off[j * cols + c] = hug && y > 0 ? Hug(g, f, f.LipX + f.DirZ * sc + f.DirX * a, f.LipZ - f.DirX * sc + f.DirZ * a, y, start) : start;
                }
            }
            Swell(off, tmp, rows, cols, cols, 1);
            Swell(off, tmp, cols, rows, 1, cols);
            for (int c = 0; c < cols; c++) off[c] = 0;
        }

        static float Hug<T>(T g, in WaterFall f, float x, float z, float y, float start) where T : struct, INearCells
        {
            float floor = Math.Max(f.LipY - y - HugClear * Unit(y / HugRamp) - HugClearPerM * y, f.BaseY - HugUnder);
            float ground = NearField.Sample(g, x + f.DirX * start, z + f.DirZ * start);
            if (ground <= floor || ground > f.LipY + HugBank) return start;
            float far = Hydrology.FallThrow(y) + HugReachPerM * y + HugReach, step = Math.Max(HugStep, (far - start) / HugSteps), prev = start;
            for (float t = start + step; t <= far + 1e-3f; t += step)
            {
                if (NearField.Sample(g, x + f.DirX * t, z + f.DirZ * t) > floor) { prev = t; continue; }
                float lo = prev, hi = t;
                for (int k = 0; k < 4; k++)
                {
                    float mid = 0.5f * (lo + hi);
                    if (NearField.Sample(g, x + f.DirX * mid, z + f.DirZ * mid) > floor) lo = mid;
                    else hi = mid;
                }
                return hi + HugGap;
            }
            return start;
        }

        static void Swell(Span<float> a, Span<float> tmp, int lines, int len, int lineStride, int step)
        {
            for (int l = 0; l < lines; l++)
            {
                int o = l * lineStride;
                for (int i = 0; i < len; i++)
                {
                    float m = a[o + i * step];
                    if (i > 0) m = Math.Max(m, a[o + (i - 1) * step]);
                    if (i < len - 1) m = Math.Max(m, a[o + (i + 1) * step]);
                    tmp[o + i * step] = m;
                }
                for (int i = 0; i < len; i++)
                {
                    float p = tmp[o + Math.Max(i - 1, 0) * step], q = tmp[o + Math.Min(i + 1, len - 1) * step];
                    a[o + i * step] = 0.25f * (p + 2 * tmp[o + i * step] + q);
                }
            }
        }

        static float FootBend(float drop) => Math.Min(Clamp(FootBendPerDrop * drop, FootBendMin, FootBendMax), 0.5f * drop);

        static int FootRowOf(float y, float h, int rows) => Clamp((int)Math.Ceiling(Math.Sqrt(y / h) * (rows - 1)), 1, rows - 1);

        static float FootRowT(float y, float h, int rows, int j)
        {
            float y0 = (j - 1f) * (j - 1f) / ((rows - 1f) * (rows - 1f)) * h, y1 = (float)j * j / ((rows - 1f) * (rows - 1f)) * h;
            return Unit((y - y0) / Math.Max(y1 - y0, 1e-4f));
        }

        static void Throws(in WaterFall f, Span<float> off, out float shift, out float lean, out float reach)
        {
            float h = f.Drop + FallSink, far = float.MinValue, sum = 0;
            int rows = CurtainRows(h), cols = CurtainCols(f.RunWidth), jd = FootRowOf(f.Drop, h, rows);
            float t = FootRowT(f.Drop, h, rows, jd);
            for (int c = 0; c < cols; c++)
            {
                float side = f.SideAt(c, cols);
                far = Math.Max(far, f.Bow * side * side + Lerp(off[(jd - 1) * cols + c], off[jd * cols + c], t));
                sum += off[(rows - 1) * cols + c];
            }
            lean = Clamp(f.Room - far, 0, FootBend(f.Drop));
            reach = far + lean;
            shift = Math.Max(0, sum / cols - Hydrology.FallThrow(h));
        }

        static WaterVertex VertexOf(in WaterFall f, float slope, WaterVec reach, WaterVec tint) =>
            new WaterVertex { R = f.DirX * 0.5f + 0.5f, G = f.DirZ * 0.5f + 0.5f, B = slope, Reach = reach, Tint = tint };

        static void Curtain<TSink>(ref TSink sink, in WaterFall f, Span<float> off, float slope, WaterVec reach, WaterVec tint, WaterVec old, WaterVec pool, float footSlope, ref WaterFan lip, ref WaterFan foot) where TSink : struct, IWaterSink
        {
            float h = f.Drop + FallSink, half = 0.5f * f.Width, blend = Math.Min(LipBlend, 0.5f * f.Drop);
            int rows = CurtainRows(h), cols = CurtainCols(f.RunWidth), prev = sink.Vertices;
            var v = VertexOf(f, slope, reach, tint);
            v.Fall = old;
            v.Curt = new WaterVec(0, 0, h, f.Discharge);
            v.V = half;
            for (int c = 0; c < cols; c++)
            {
                float side = f.SideAt(c, cols);
                v.X = f.LipX + f.DirZ * half * side;
                v.Y = f.LipY;
                v.Z = f.LipZ - f.DirX * half * side;
                v.U = side;
                sink.Add(v);
                lip.Add(ref sink, prev + c);
            }
            v.Fall = new WaterVec(old.X, old.Y, old.Z, 1);
            if (f.Bow > 0) prev = Band(ref sink, f, v, prev, 0, h, 0, off, 0, 0, 0, slope, slope, false, 1, 0);
            Throws(f, off, out _, out float lean, out _);
            float ext = FootBend(f.Drop), yb = f.Drop - ext;
            for (int j = 1; j < rows; j++)
            {
                float u = j / (rows - 1f), y = u * u * h;
                if (y > yb - 0.05f * ext) break;
                prev = Band(ref sink, f, v, prev, y, h, blend, off, j * cols, j * cols, 0, slope, 1, true, 1, 0);
            }
            v.Fall = pool;
            for (int s = 0; s <= FootBendRows; s++)
            {
                float q = s / (float)FootBendRows, y = yb + ext * q;
                int j = FootRowOf(y, h, rows);
                prev = Band(ref sink, f, v, prev, y, h, blend, off, (j - 1) * cols, j * cols, FootRowT(y, h, rows, j), footSlope, footSlope, true, Unit((1 - q) / FootFade), lean * (1 - (float)Math.Sqrt(Math.Max(0, 1 - q * q))));
            }
            for (int c = 0; c < cols; c++) foot.Add(ref sink, prev + c);
        }

        static int Band<TSink>(ref TSink sink, in WaterFall f, WaterVertex v, int prev, float y, float h, float blend, Span<float> off, int o0, int o1, float t, float top, float flow, bool both, float foot, float ahead) where TSink : struct, ISheetSink
        {
            float half = 0.5f * f.Width, w = blend > 0 ? Unit(y / blend) : 0;
            int b = sink.Vertices, cols = CurtainCols(f.RunWidth);
            v.B = Lerp(top, flow, w);
            v.Curt = new WaterVec(w * foot, y / h, h, f.Discharge);
            v.V = Lerp(half, half * f.Span, w);
            v.Y = f.LipY - y;
            for (int c = 0; c < cols; c++)
            {
                float side = f.SideAt(c, cols), o = f.Bow * side * side + Lerp(off[o0 + c], off[o1 + c], t) + ahead;
                v.X = f.LipX + f.DirZ * half * side + f.DirX * o;
                v.Z = f.LipZ - f.DirX * half * side + f.DirZ * o;
                v.U = Lerp(side, 2f * c / (cols - 1) - 1, w);
                sink.Add(v);
                if (c == 0) continue;
                int e = b + c, a = prev + c;
                sink.Triangle(a - 1, e - 1, a, true);
                sink.Triangle(a, e - 1, e, true);
                if (!both) continue;
                sink.Triangle(a - 1, a, e - 1, true);
                sink.Triangle(a, e, e - 1, true);
            }
            return b;
        }

        static float SprayRadius(in WaterFall f, float scale) => Clamp(SprayPerDrop * f.Drop * scale + SprayBase, SprayMin, SprayCap);

        static float MistRadius(in WaterFall f, float scale) => Math.Min(Clamp(MistPerDrop * f.Drop * scale + MistBase, MistMin, MistCap), MistCapPerDrop * f.Drop + MistCapPerWidth * f.RunWidth);

        static bool Mists(in WaterScale m, in WaterFall f)
        {
            float scale = MistFlowBase + LiquidCodes.DischargeResponse(f.Discharge);
            return m.Shows(MistWidest * Math.Max(SprayRadius(f, scale), MistRadius(f, scale)), m.MistPx);
        }

        public static void Mist<TSink>(in WaterFoot at, ref TSink sink) where TSink : struct, IMistSink
        {
            var f = at.Fall;
            float flow = LiquidCodes.DischargeResponse(f.Discharge), seed = at.Along * 0.0137f + f.Mid * 0.37f, scale = MistFlowBase + flow;
            var p = new MistPuff { DirX = f.DirX, DirZ = f.DirZ, Flow = flow, Drop = f.Drop, Liquid = f.Liquid, Y = f.BaseY };
            p.Radius = SprayRadius(f, scale);
            int sprays = Clamp(Round((Round(f.RunWidth / SprayStep) + 1) * at.Amount), 2, SprayMax);
            for (int m = 0; m < sprays; m++)
            {
                p.Phase = Repeat(m * MistPhase + seed);
                Puff(ref sink, p, at, ((m + 0.5f) / sprays * 2 - 1) * SpraySpread * f.Span, SprayAhead * p.Radius);
            }
            p.Kind = 1;
            p.Radius = MistRadius(f, scale);
            int mists = Clamp(Round((f.RunWidth / MistPerWidth + f.Drop / MistPerHeight + MistPerFlow * (float)Math.Sqrt(f.Discharge)) * at.Amount), 1, MistMax);
            for (int m = 0; m < mists * MistPuffs; m++)
            {
                p.Phase = Repeat(m * MistPhase + seed + 0.29f);
                Puff(ref sink, p, at, ((m / MistPuffs + 0.5f) / mists * 2 - 1 + (p.Phase - 0.5f) * MistJitter * 2 / mists) * MistSpread * f.Span, MistAhead * p.Radius);
            }
        }

        static void Puff<TSink>(ref TSink sink, MistPuff p, in WaterFoot at, float mu, float ahead) where TSink : struct, IMistSink
        {
            var f = at.Fall;
            float u = f.Mid + mu, side = 0.5f * f.Width * u, fwd = f.Throw + at.Shift + f.Bow * u * u + ahead;
            p.X = f.LipX + f.DirZ * side + f.DirX * fwd;
            p.Z = f.LipZ - f.DirX * side + f.DirZ * fwd;
            sink.Puff(p);
        }

        public static void Rivers<T, TWater, TSink>(T g, TWater w, in WaterBox box, in WaterScale m, ref TSink sink) where T : struct, ICountedCells where TWater : struct, IWaterCells where TSink : struct, IWaterSink
        {
            Span<WaterKnot> knots = stackalloc WaterKnot[MaxKnots];
            Span<float> off = stackalloc float[MaxOffsets];
            Span<float> tmp = stackalloc float[MaxOffsets];
            int runs = w.RunCount;
            for (int r = 0; r < runs; r++)
            {
                var run = w.Run(r);
                if (!box.Touches(run.X0, run.Z0, run.X1, run.Z1)) continue;
                var line = w.Line(run.Line);
                int from = Math.Max(run.Knot - KnotsBefore, 0), end = run.Knot + run.Count;
                Load(g, w, run, line, r + 1 < runs && w.Run(r + 1).Line == run.Line ? w.Run(r + 1).Along : -1, from, knots);
                for (int k = run.Knot; k < end; k++)
                {
                    int k0 = k;
                    while (k < end && Owned(knots[k - from], knots[k + 1 - from], box, m)) k++;
                    if (k > k0) Section(g, w, run, line, m, k0, k, from, knots, off, tmp, ref sink);
                }
            }
        }

        static bool Owned(in WaterKnot a, in WaterKnot b, in WaterBox box, in WaterScale m) => box.Holds(a.X, a.Z) && m.Shows(2 * Math.Max(MinHalfM, Math.Max(a.W, b.W)), m.RiverPx);

        static void Load<T, TWater>(T g, TWater w, in WaterRun run, in WaterLine line, float nextAlong, int from, Span<WaterKnot> knots) where T : struct, ICountedCells where TWater : struct, IWaterCells
        {
            int last = line.Knots - 1, to = Math.Min(run.Knot + run.Count + KnotsAfter, last), end = run.Knot + run.Count;
            var walk = new WaterWalk(line.Span);
            for (int k = from; k <= to; k++)
            {
                int id = walk.Id(w, Math.Min(k, last - 1));
                var p = WaterWalk.At(g, w, id);
                var q = new WaterKnot { Mix = WaterMix.Unpack(w.Tint(id)) };
                if (k < last) { q.X = p.Ax; q.Z = p.Az; q.S = p.Sa; q.W = p.Wa; q.D = p.Da; }
                else { q.X = p.Bx; q.Z = p.Bz; q.S = p.Sb; q.W = p.Wb; q.D = p.Db; }
                knots[k - from] = q;
            }
            knots[run.Knot - from].Along = run.Along;
            for (int k = run.Knot + 1; k <= to; k++)
            {
                ref var q = ref knots[k - from];
                var p = knots[k - 1 - from];
                q.Along = k == end && nextAlong >= 0 ? nextAlong : p.Along + Length(q.X - p.X, q.Z - p.Z);
            }
            for (int k = Math.Max(run.Knot - PlungeReach, 0); k <= end; k++)
            {
                var u = knots[Math.Max(k - WaterQuery.SlopeReach, 0) - from];
                var d = knots[Math.Min(k + WaterQuery.SlopeReach, last) - from];
                ref var q = ref knots[k - from];
                float dist = Length(d.X - u.X, d.Z - u.Z), slope = dist > 0 ? (u.S - d.S) / dist : 0;
                q.Slope = Unit(Math.Max(0, slope) / LiquidCodes.SlopeRange);
                q.Current = WaterQuery.Current(q.D, slope);
            }
        }

        static WaterVec TintOf(WaterMix m, float current) => new WaterVec(m.A, m.B, m.C, current);

        static float FadeAt(in WaterLine line, float s) => !line.Mouth ? 0 : line.FadeTo > line.FadeFrom ? Grid.Smoothstep(0, 1, (s - line.FadeFrom) / (line.FadeTo - line.FadeFrom)) : 1;

        static WaterRow RowOf(in WaterLine line, int k, int from, Span<WaterKnot> knots, in WaterPool pool)
        {
            int last = line.Knots - 1;
            var q = knots[k - from];
            var row = new WaterRow { X = q.X, Z = q.Z, Y = WaterQuery.RiverTop(q.S), Slope = q.Slope, Half = pool.Widen(q.Along, Math.Max(q.W, MinHalfM)) + line.Pad * FadeAt(line, q.Along), Fade = FadeAt(line, q.Along), Tint = TintOf(q.Mix, q.Current) };
            for (int j = 1; j <= WaterQuery.SlopeReach; j++)
            {
                var a = knots[Math.Max(k - j, 0) - from];
                var z = knots[Math.Min(k + j, last) - from];
                float dx = z.X - a.X, dz = z.Z - a.Z, len = Length(dx, dz);
                if (len >= 1e-5f) { row.DirX = dx / len; row.DirZ = dz / len; }
                if (len >= q.W) break;
            }
            var i0 = knots[Math.Max(k - TurnReach, 0) - from];
            var i1 = knots[Math.Min(k + TurnReach, last) - from];
            float ix = q.X - i0.X, iz = q.Z - i0.Z, ox = i1.X - q.X, oz = i1.Z - q.Z, li = Length(ix, iz), lo = Length(ox, oz);
            float bend = li * lo > 0 ? (ix * oz - iz * ox) / (li * lo) / (0.5f * (li + lo)) : 0, plunge = 0;
            for (int j = Math.Max(k - PlungeReach, 0); j <= k; j++) plunge = Math.Max(plunge, knots[j - from].Slope * (1 - (k - j) / (float)(PlungeReach + 1)));
            row.Reach = new WaterVec(Clamp(bend * row.Half * 3, -1, 1), plunge, q.Along, line.Liquid);
            return row;
        }

        static WaterPool PoolOf<T, TWater>(T g, TWater w, in WaterFall f, bool hug, Span<float> off, Span<float> tmp) where T : struct, ICountedCells where TWater : struct, IWaterCells
        {
            float shove = 0, reach = 0;
            for (int i = 0; i < f.Parts; i++)
            {
                var part = Part(w, f, i);
                Offsets(g, part, hug, off, tmp);
                Throws(part, off, out float shift, out _, out float far);
                shove = Math.Max(shove, shift);
                reach = Math.Max(reach, far);
            }
            return new WaterPool { Any = true, X = f.Along + Math.Max(f.Throw + shove, reach), Y = f.Drop, Z = f.PoolRadius, Until = PoolEnd(f) };
        }

        static float PoolEnd(in WaterFall f)
        {
            float h = f.Drop + FallSink;
            return f.Along + Hydrology.FallThrow(h) + HugReachPerM * h + HugReach + HugGap + f.Bow + FootBendMax + PoolSpread * f.PoolRadius;
        }

        static void Section<T, TWater, TSink>(T g, TWater w, in WaterRun run, in WaterLine line, in WaterScale m, int k0, int k1, int from, Span<WaterKnot> knots, Span<float> off, Span<float> tmp, ref TSink sink) where T : struct, ICountedCells where TWater : struct, IWaterCells where TSink : struct, IWaterSink
        {
            int at = run.Fall, falls = line.Fall + line.Falls, last = line.Knots - 1, joint = -1;
            while (at < falls && w.Fall(at).Knot < k0) at++;
            var pool = default(WaterPool);
            float s1 = knots[k1 - from].Along;
            if (at > line.Fall)
            {
                var f = w.Fall(at - 1);
                if (knots[k0 - from].Along <= PoolEnd(f)) pool = PoolOf(g, w, f, true, off, tmp);
                else pool = new WaterPool { Any = true, Y = f.Drop, Until = float.MinValue };
            }
            var row = default(WaterRow);
            for (int k = k0; k <= k1; k++)
            {
                var q = knots[k - from];
                row = RowOf(line, k, from, knots, pool);
                var fall = at < falls ? w.Fall(at) : default;
                bool here = at < falls && fall.Knot == k, soon = at < falls && fall.Knot == k + 1 && m.Shows(fall.Drop, FallRowPx);
                bool keep = k == k0 || k == k1 || m.RowM <= 0 || here && m.Shows(fall.Drop, FallRowPx) || soon || line.Sea && q.Along > line.FadeFrom || Math.Floor(q.Along / m.RowM) != Math.Floor(knots[k - 1 - from].Along / m.RowM);
                if (here)
                {
                    var before = pool;
                    bool hug = k == k0 || m.Shows(fall.Drop, m.CurtainPx) || s1 <= PoolEnd(fall);
                    pool = PoolOf(g, w, fall, hug, off, tmp);
                    if (k > k0 && m.Shows(fall.Drop, m.LipPx)) joint = Fall(g, w, line, m, fall, row, knots[k - 1 - from], q, before, pool, hug, joint, off, tmp, ref sink);
                    at++;
                }
                if (keep) joint = Pair(g, w, line, row, pool, joint, ref sink);
            }
            if (k1 != last || line.End <= line.Total) return;
            var end = knots[last - from];
            float reach = line.End - line.Total;
            int steps = Math.Max(2, (int)Math.Ceiling(reach / Math.Max(MouthStepM, m.RowM)));
            row.Half = Math.Max(end.W, MinHalfM) + line.Pad;
            row.Slope = 0;
            for (int i = 1; i <= steps; i++)
            {
                float along = reach * i / steps;
                row.X = end.X + row.DirX * along;
                row.Z = end.Z + row.DirZ * along;
                row.Reach = new WaterVec(0, 0, end.Along + along, line.Liquid);
                row.Fade = FadeAt(line, end.Along + along);
                joint = Pair(g, w, line, row, pool, joint, ref sink);
            }
        }

        static int Pair<T, TWater, TSink>(T g, TWater w, in WaterLine line, in WaterRow row, in WaterPool pool, int joint, ref TSink sink) where T : struct, ICountedCells where TWater : struct, IWaterCells where TSink : struct, IWaterSink =>
            Pair(g, w, line, row, line.Sea ? row.Y : Lerp(row.Y, line.MouthY + WaterQuery.RiverLift, row.Fade), row.Tint * (1 - row.Fade), pool, joint, ref sink);

        static int Pair<T, TWater, TSink>(T g, TWater w, in WaterLine line, in WaterRow row, float y, WaterVec tint, in WaterPool pool, int joint, ref TSink sink) where T : struct, ICountedCells where TWater : struct, IWaterCells where TSink : struct, IWaterSink
        {
            int at = sink.Vertices;
            for (int side = -1; side <= 1; side += 2)
            {
                var v = new WaterVertex { X = row.X + side * row.DirZ * row.Half, Y = y, Z = row.Z - side * row.DirX * row.Half, R = row.DirX * 0.5f + 0.5f, G = row.DirZ * 0.5f + 0.5f, B = row.Slope, U = side, V = row.Half };
                v.Reach = row.Reach;
                v.Fall = pool.At(row.Reach.Z);
                v.Tint = tint;
                v.Curt.W = line.Sea ? -row.Fade : row.Fade;
                if (line.NearSea && (!line.Sea || row.Fade <= 0)) Wash(g, w, ref v);
                sink.Add(v);
            }
            if (joint < 0) return at;
            sink.Triangle(joint, at, joint + 1, false);
            sink.Triangle(joint + 1, at, at + 1, false);
            return at;
        }

        static int Fall<T, TWater, TSink>(T g, TWater w, in WaterLine line, in WaterScale m, in WaterFall f, in WaterRow row, in WaterKnot a, in WaterKnot b, in WaterPool before, in WaterPool pool, bool hug, int joint, Span<float> off, Span<float> tmp, ref TSink sink) where T : struct, ICountedCells where TWater : struct, IWaterCells where TSink : struct, IWaterSink
        {
            float seg = Length(b.X - a.X, b.Z - a.Z), t = Math.Min(f.LipT + (pool.X - f.Along + WaterParts.FootGap) / Math.Max(seg, 1e-3f), WaterParts.FootMax);
            var under = row;
            under.X = Lerp(a.X, b.X, t);
            under.Z = Lerp(a.Z, b.Z, t);
            under.DirX = f.DirX;
            under.DirZ = f.DirZ;
            under.Half = Lerp(0.5f * f.Width, row.Half, (t - f.LipT) / (1 - f.LipT));
            under.Reach.Z = b.Along - seg * (1 - t);
            under.Fade = FadeAt(line, a.Along);
            int next = Pair(g, w, line, under, f.BaseY, TintOf(WaterMix.Lerp(a.Mix, b.Mix, t), b.Current), pool, -1, ref sink);

            var tint = TintOf(WaterMix.Lerp(a.Mix, b.Mix, f.LipT), b.Current);
            var reach = new WaterVec(row.Reach.X, row.Reach.Y, f.Along, line.Liquid);
            int parts = f.Parts, points = 0;
            float u0 = Part(w, f, 0).U0, u1 = Part(w, f, parts - 1).U1;
            bool left = u0 > -Edge, right = u1 < Edge;
            for (int i = 0; i < parts; i++) points += CurtainCols(Part(w, f, i).RunWidth);
            var lip = new WaterFan(joint, joint + 1, points + (left ? 1 : 0) + (right ? 1 : 0), true, true);
            var foot = new WaterFan(next, next + 1, points, false, false);
            var old = before.At(f.Along);
            if (left) Side(g, w, line, f, -1, a.Slope, reach, tint, old, ref lip, ref sink);
            for (int i = 0; i < parts; i++)
            {
                var part = Part(w, f, i);
                if (parts > 1) Offsets(g, part, hug, off, tmp);
                Curtain(ref sink, part, off, a.Slope, reach, tint, old, new WaterVec(pool.X, pool.Y, pool.Z, 1), b.Slope, ref lip, ref foot);
                Splash(m, part, off, 0, f.Along, line.Spray, ref sink);
            }
            if (right) Side(g, w, line, f, 1, a.Slope, reach, tint, old, ref lip, ref sink);
            return next;
        }

        static void Side<T, TWater, TSink>(T g, TWater w, in WaterLine line, in WaterFall f, float u, float slope, WaterVec reach, WaterVec tint, WaterVec old, ref WaterFan lip, ref TSink sink) where T : struct, ICountedCells where TWater : struct, IWaterCells where TSink : struct, IWaterSink
        {
            float half = 0.5f * f.Width;
            var v = VertexOf(f, slope, reach, tint);
            v.X = f.LipX + f.DirZ * half * u;
            v.Y = f.LipY;
            v.Z = f.LipZ - f.DirX * half * u;
            v.U = u;
            v.V = half;
            v.Fall = old;
            if (line.NearSea) Wash(g, w, ref v);
            lip.Add(ref sink, sink.Vertices);
            sink.Add(v);
        }

        static void Splash<TSink>(in WaterScale m, in WaterFall f, Span<float> off, float back, float along, float amount, ref TSink sink) where TSink : struct, IWaterSink
        {
            if (amount <= 0 || !Mists(m, f)) return;
            Throws(f, off, out float shift, out _, out _);
            sink.Foot(new WaterFoot { Fall = f, Shift = shift - back, Along = along, Amount = amount });
        }

        static void Wash<T, TWater>(T g, TWater w, ref WaterVertex v) where T : struct, ICountedCells where TWater : struct, IWaterCells
        {
            int n = g.N;
            float cm = g.CellMeters, x = Clamp(v.X / cm, 0, n - 1), z = Clamp(v.Z / cm, 0, n - 1);
            int i = Math.Min((int)x, n - 2), k = Math.Min((int)z, n - 2), at = k * n + i;
            float fx = x - i, fz = z - k;
            float sea = Lerp(Lerp(SeaAt(w, at), SeaAt(w, at + 1), fx), Lerp(SeaAt(w, at + n), SeaAt(w, at + n + 1), fx), fz);
            if (sea <= v.Curt.W) return;
            v.Curt.W = sea;
            v.Tint *= 1 - sea;
        }

        static float SeaAt<TWater>(TWater w, int cell) where TWater : struct, IWaterCells
        {
            int lo = 0, hi = w.SeaCount;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (w.SeaCell(mid) < cell) lo = mid + 1;
                else hi = mid;
            }
            return lo < w.SeaCount && w.SeaCell(lo) == cell ? 1 : 0;
        }

        public static void Brooks<T, TWater, TSink>(T g, TWater w, in WaterBox box, in WaterScale m, ref TSink sink) where T : struct, ICountedCells where TWater : struct, IWaterCells where TSink : struct, IWaterSink
        {
            Span<float> off = stackalloc float[MaxOffsets];
            Span<float> tmp = stackalloc float[MaxOffsets];
            for (int b = 0; b < w.BrookCount; b++)
            {
                var k = w.Brook(b);
                if (k.Count == 0) continue;
                var head = w.BrookRow(k.First);
                if (box.Holds(head.X, head.Z) && m.Shows(2 * k.Half, m.RiverPx)) Brook(g, w, k, m, off, tmp, ref sink);
            }
        }

        static void Brook<T, TWater, TSink>(T g, TWater w, in WaterBrook b, in WaterScale m, Span<float> off, Span<float> tmp, ref TSink sink) where T : struct, ICountedCells where TWater : struct, IWaterCells where TSink : struct, IWaterSink
        {
            int cut = b.Fall > 0 ? b.Fall : b.Count, joint = -1;
            float s = 0;
            var none = new WaterVec(NoPoolX, 0, 0, 0);
            var last = default(WaterVertex);
            for (int k = 0; k < b.Count; k++)
            {
                var row = w.BrookRow(b.First + k);
                var a = w.BrookRow(b.First + Math.Max(k - 1, k < cut ? 0 : cut));
                var z = w.BrookRow(b.First + Math.Min(k + 1, (k < cut ? cut : b.Count) - 1));
                float dx = z.X - a.X, dz = z.Z - a.Z, dist = Length(dx, dz), slope = dist > 0 ? (a.Y - z.Y) / dist : 0;
                if (dist >= 1e-5f) { dx /= dist; dz /= dist; } else { dx = 0; dz = 0; }
                var tint = new WaterVec(0, 0, 0, WaterQuery.Current(CaveBrooks.DepthM, slope));
                if (k == 0 && b.Inflow) Pour(g, b, row, m, tint, off, tmp, ref sink);
                if (k > 0)
                {
                    var p = w.BrookRow(b.First + k - 1);
                    if (k == b.Fall) { Drop(g, w, b, p, row, last, m, joint, off, tmp, ref sink); return; }
                    s += Length(row.X - p.X, row.Z - p.Z);
                }
                var v = new WaterVertex { R = dx * 0.5f + 0.5f, G = dz * 0.5f + 0.5f, B = Unit(slope / LiquidCodes.SlopeRange), V = row.Half, Reach = new WaterVec(0, 0, s, b.Liquid), Fall = none, Tint = tint };
                int at = sink.Vertices;
                for (int side = -1; side <= 1; side++)
                {
                    v.X = row.X + side * dz * row.Half;
                    v.Z = row.Z - side * dx * row.Half;
                    v.Y = side < 0 ? row.Left : side > 0 ? row.Right : row.Y;
                    v.U = side;
                    sink.Add(v);
                }
                last = v;
                if (joint >= 0)
                {
                    sink.Triangle(at - 3, at, at - 2, false);
                    sink.Triangle(at - 2, at, at + 1, false);
                    sink.Triangle(at - 2, at + 1, at - 1, false);
                    sink.Triangle(at - 1, at + 1, at + 2, false);
                }
                joint = at;
            }
        }

        static void Pour<T, TSink>(T g, in WaterBrook b, in WaterBrookRow to, in WaterScale m, WaterVec tint, Span<float> off, Span<float> tmp, ref TSink sink) where T : struct, ICountedCells where TSink : struct, IWaterSink
        {
            float dx = to.X - b.HeadX, dz = to.Z - b.HeadZ, len = Length(dx, dz);
            var f = new WaterFall { LipX = b.LipX, LipY = b.LipY, LipZ = b.LipZ, BaseY = b.HeadLevel, Width = CaveBrooks.InflowWidthM, PoolRadius = b.HeadReach, DirX = len >= 1e-5f ? dx / len : 0, DirZ = len >= 1e-5f ? dz / len : 0 };
            Free(g, ref f, b.Liquid, off, tmp);
            var lip = default(WaterFan);
            var foot = default(WaterFan);
            var none = new WaterVec(NoPoolX, 0, 0, 0);
            Curtain(ref sink, f, off, 1, new WaterVec(0, 0, 0, b.Liquid), tint, none, new WaterVec(0, f.Drop, f.PoolRadius, 1), 0, ref lip, ref foot);
            Splash(m, f, off, f.Throw, 0, b.Spray, ref sink);
        }

        static void Drop<T, TWater, TSink>(T g, TWater w, in WaterBrook b, in WaterBrookRow top, in WaterBrookRow low, in WaterVertex edge, in WaterScale m, int joint, Span<float> off, Span<float> tmp, ref TSink sink) where T : struct, ICountedCells where TWater : struct, IWaterCells where TSink : struct, IWaterSink
        {
            float dx = low.X - top.X, dz = low.Z - top.Z, len = Length(dx, dz);
            var f = new WaterFall { LipX = top.X, LipY = top.Y, LipZ = top.Z, BaseY = low.Y, Width = 2 * top.Half, PoolRadius = b.PoolR, Along = edge.Reach.Z, DirX = len >= 1e-5f ? dx / len : 0, DirZ = len >= 1e-5f ? dz / len : 0 };
            Free(g, ref f, b.Liquid, off, tmp);
            Throws(f, off, out float shift, out _, out float reach);
            var lip = new WaterFan(joint, joint + 2, CurtainCols(f.RunWidth), true, true);
            var foot = default(WaterFan);
            var none = new WaterVec(NoPoolX, 0, 0, 0);
            Curtain(ref sink, f, off, 1, new WaterVec(0, 0, f.Along, b.Liquid), edge.Tint, none, new WaterVec(f.Along + Math.Max(f.Throw + shift, reach), f.Drop, f.PoolRadius, 1), 0, ref lip, ref foot);
            Splash(m, f, off, 0, f.Along, b.Spray, ref sink);
        }

        static void Free<T>(T g, ref WaterFall f, int liquid, Span<float> off, Span<float> tmp) where T : struct, ICountedCells
        {
            f.U0 = -1;
            f.U1 = 1;
            f.Room = float.MaxValue;
            f.Liquid = liquid;
            f.Discharge = f.Width * CaveBrooks.DepthM;
            Offsets(g, f, false, off, tmp);
        }
    }
}
