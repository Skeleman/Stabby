using System;
using System.Collections.Generic;
using System.Linq;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float StepGrade = 0.18f, StepRiseMin = 0.15f, StepRiseMax = 0.25f, StepLiftMax = 0.08f, StepGapM = 0.04f, StepSampleM = 0.5f, StepWalkM = 0.1f, StepEndM = 0.6f, StepAcrossM = 0.3f, StepStoneM = 0.25f, StepHangM = 0.65f, StepTreadMax = 1.2f, StepGradeMin = StepRiseMin / StepTreadMax, StepRunGapM = StepRiseMax / StepGradeMin, StepStairGrade = 0.4f, StepPadInM = 0.18f, StepBatterM = 0.25f, StepPadSideM = 0.45f, StepRowFitM = 0.06f, StepSinkMax = 0.025f, StepDropMin = 0.12f, StepDropMax = 0.2f, StepGuessM = 0.5f * (StepRiseMax - StepRiseMin + StepSinkMax) + 1e-3f;
        const int StepRunMin = 2;
        const float StepTreadLeastM = 0.02f;
        const int StepRowMax = 16, StepStairDeep = 1;

        public struct GradeStep
        {
            public float X, Z, Top, Rise, Depth, Spacing;
        }

        int gradeStepDef = -2;
        ObjectInstance[][] stepBins;

        public int GradeStepDef()
        {
            int d = gradeStepDef;
            if (d != -2) return d;
            return gradeStepDef = lib.Objects.FindIndex(o => o.Parts.Count > 0 && o.Parts[0].Shape == ObjectPart.GradeStep);
        }

        public static bool Steppable(in RoadSegment s) => s.Kind == RoadSegment.Dirt && s.Steps == 0;

        bool OnStreetBed(RoadSegment[] segs, float x, float z)
        {
            foreach (int q in BenchesNear(x, z, 0f))
                if (benches[q].PadGap(x, z, out _) <= 0f && segs[(int)benches[q].P - 1].Kind == RoadSegment.Lane && !AcrossRoad(benches[q], segs[(int)benches[q].P - 1])) return true;
            return false;
        }

        bool StreetSteps(RoadSegment[] segs, int k, bool benched) => benched && segs[k].Kind == RoadSegment.Lane && segs[k].Steps == 0 && steepBeds[k].Any(e => !AcrossRoad(e, segs[k]));

        bool StepsOn(RoadSegment[] segs, int k, bool benched = true) => Steppable(segs[k]) || StreetSteps(segs, k, benched);

        void EmitGradeSteps(int d, int chunk, List<ObjectInstance> list, ref int ordinal)
        {
            BuildGradeSteps();
            var bin = stepBins[chunk];
            if (bin == null) return;
            foreach (var m in bin)
            {
                var o = m;
                o.Id = ObjectIds.Make(chunk, lib.Objects[d].Key, ordinal++);
                list.Add(o);
            }
        }

        void BuildGradeSteps()
        {
            var segs = Roads();
            if (stepBins != null) return;
            Fallbacks.Begin(Fallbacks.PlanWaitTicks);
            lock (roadLock)
            {
                Fallbacks.End(Fallbacks.PlanWaitTicks);
                if (stepBins != null) return;
                Fallbacks.Begin(Fallbacks.StepTicks);
                GenerationOnly.Ran("ObjectField.BuildGradeSteps");
                var lists = new List<ObjectInstance>[across * across];
                int d = GradeStepDef();
                float span = ChunkMeters;
                if (d >= 0)
                {
                    landforms ??= Array.FindAll(solid, x => Landforms.Of(x.Shape));
                    var found = new List<ObjectInstance>[segs.Length];
                    Workers.For(0, segs.Length, k =>
                    {
                        if (!StepsOn(segs, k)) return;
                        var own = new List<ObjectInstance>();
                        GradeSteps(segs, k, null, null, own.Add);
                        found[k] = own;
                    });
                    foreach (var own in found)
                        if (own != null)
                            foreach (var o0 in own)
                            {
                                var o = o0;
                                o.Def = d;
                                if (o.X < 0 || o.Z < 0 || o.X >= worldM || o.Z >= worldM) continue;
                                int c = Math.Min(across - 1, (int)(o.Z / span)) * across + Math.Min(across - 1, (int)(o.X / span));
                                (lists[c] ?? (lists[c] = new List<ObjectInstance>())).Add(o);
                            }
                }
                var bins = new ObjectInstance[across * across][];
                for (int c = 0; c < lists.Length; c++) if (lists[c] != null) bins[c] = lists[c].ToArray();
                stepBins = bins;
                Fallbacks.End(Fallbacks.StepTicks);
            }
        }

        public bool OnPad(in ObjectInstance o) => o.Def == GradeStepDef() || o.Def == WalkwayDef() || PlotUnder(o, out _);

        bool PlotUnder(in ObjectInstance o, out float top)
        {
            top = 0f;
            bool stair = o.Def == StairDef(), goods = IsGoods(o.Def);
            if (!OnPad(o.Def) && !stair) return false;
            foreach (int id in EditBins.Ids(o.X, o.Z, o.X, o.Z))
            {
                ref var e = ref EditBins.Edits[id];
                if ((e.HousePlot || stair && e.Tilled || goods && e.Bank) && e.Under(o.X, o.Z) && e.PadGap(o.X, o.Z, out top) <= 0f) return true;
            }
            return false;
        }

        public float ContactField(in ObjectInstance o)
        {
            if (o.Def == WalkwayDef()) return WalkContact(o);
            if (o.Def != GradeStepDef()) return PlotUnder(o, out float plot) ? plot : GroundAt(o.X, o.Z);
            bool slab = o.Variant < Structures.StepSlabs;
            float want = o.Y + 0.5f * (slab ? StepSinkMax - StepRiseMin - StepRiseMax : StepDropMin + StepDropMax);
            float foot = want, best = slab ? StepPadInM : 0.5f * StepRiseMin;
            foreach (int id in EditBins.Ids(o.X, o.Z, o.X, o.Z))
            {
                ref var e = ref EditBins.Edits[id];
                if (!e.Tread || e.PadGap(o.X, o.Z, out float top) > StepPadInM || Math.Abs(top - want) >= 0.5f * StepRiseMin) continue;
                float ex = e.Bx - e.Ax, ez = e.Bz - e.Az;
                float off = slab ? Math.Abs((o.X - e.Bx) * ex + (o.Z - e.Bz) * ez) / (float)Math.Sqrt(ex * ex + ez * ez) : Math.Abs(top - want);
                if (off >= best) continue;
                best = off;
                foot = top;
            }
            return foot;
        }

        public List<GradeStep> GradeStepsOf(int k)
        {
            var segs = Roads();
            var rows = new List<GradeStep>();
            if (StepsOn(segs, k)) GradeSteps(segs, k, rows, null, null);
            return rows;
        }

        public FeatureEdit[] TreadEdits() => Treads(true);

        FeatureEdit[] Treads(bool benched)
        {
            var segs = Roads();
            var list = new List<FeatureEdit>();
            if (GradeStepDef() < 0) return list.ToArray();
            landforms ??= Array.FindAll(solid, x => Landforms.Of(x.Shape));
            var own = new List<FeatureEdit>[segs.Length];
            Workers.For(0, segs.Length, k => { if (StepsOn(segs, k, benched)) GradeSteps(segs, k, null, own[k] = new List<FeatureEdit>(), null, benched); });
            foreach (var of in own) if (of != null) list.AddRange(of);
            return list.ToArray();
        }

        readonly System.Collections.Concurrent.ConcurrentDictionary<int, FeatureEdit[]> treadsOf = new System.Collections.Concurrent.ConcurrentDictionary<int, FeatureEdit[]>(), plainTreadsOf = new System.Collections.Concurrent.ConcurrentDictionary<int, FeatureEdit[]>();

        public bool OnStep(float x, float z, float r)
        {
            foreach (int id in EditBins.Ids(x - r, z - r, x + r, z + r))
            {
                ref var e = ref EditBins.Edits[id];
                if (e.Tread && e.PadGap(x, z, out _) < r) return true;
            }
            return false;
        }

        public bool OnTread(float x, float z, float r) => AnyTread(x, z, r, true);

        bool AnyTread(float x, float z, float r, bool benched)
        {
            if (GradeStepDef() < 0) return false;
            var segs = builder.Roads();
            var cache = benched ? treadsOf : plainTreadsOf;
            float reach = r + Math.Max(RoadHalfM, TunnelHalfM) + RoadClearM + TreadSearchM;
            foreach (int si in RoadsNear(x, z, reach))
            {
                if (!StepsOn(segs, si, benched)) continue;
                var box = RoadBox(segs[si]);
                if (box.X0 > x + reach || box.X1 < x - reach || box.Z0 > z + reach || box.Z1 < z - reach) continue;
                var treads = cache.GetOrAdd(si, q =>
                {
                    var list = new List<FeatureEdit>();
                    GradeSteps(segs, q, null, list, null, benched);
                    return list.ToArray();
                });
                foreach (var t in treads)
                    if (benched ? x + r >= t.MinX && x - r <= t.MaxX && z + r >= t.MinZ && z - r <= t.MaxZ : t.Under(x, z)) return true;
            }
            return false;
        }

        const float TreadSearchM = 8f;

        internal static float SegDist(in RoadSegment u, float x, float z)
        {
            float ex = u.X1 - u.X0, ez = u.Z1 - u.Z0, l2 = ex * ex + ez * ez;
            float f = l2 > 0 ? Math.Max(0f, Math.Min(1f, ((x - u.X0) * ex + (z - u.Z0) * ez) / l2)) : 0f;
            float qx = u.X0 + ex * f - x, qz = u.Z0 + ez * f - z;
            return (float)Math.Sqrt(qx * qx + qz * qz);
        }

        float PathGround(FeatureEdit[] pieces, float x, float z, bool benched)
        {
            float h = GroundAt(detail, cm, x, z);
            if (benched) h = BenchGround(x, z, h);
            if (pieces == null) return h;
            float sink = 0;
            foreach (var p in pieces) sink = Math.Max(sink, p.Groove(x, z));
            return h - sink;
        }

        FeatureEdit[] landforms;

        float Deepest(in FeatureEdit e)
        {
            float most = 0f;
            for (float z = e.MinZ; z <= e.MaxZ; z += FeatureEdit.PadStepM)
                for (float x = e.MinX; x <= e.MaxX; x += FeatureEdit.PadStepM)
                    if (e.PadGap(x, z, out _) <= e.T) most = Math.Max(most, Math.Abs(GroundAt(detail, cm, x, z) - e.Ay));
            return most;
        }

        FeatureEdit[] housePlots;

        float PlotRoom(in FeatureEdit e)
        {
            var plots = housePlots;
            if (plots == null)
            {
                var all = new List<FeatureEdit>();
                foreach (var p in builder.Plans())
                    foreach (var q in p.Plots)
                        if (q.HousePlot) all.Add(q);
                housePlots = plots = all.ToArray();
            }
            float room = e.T;
            foreach (var q in plots)
                if (e.MaxX > q.MinX && e.MinX < q.MaxX && e.MaxZ > q.MinZ && e.MinZ < q.MaxZ && Math.Abs(e.Ay - q.Ay) > WorldChecks.PadFlatM) room = Math.Min(room, RectGap(e, q));
            return room;
        }

        float BankRoom(in FeatureEdit e)
        {
            float room = e.T, mx = 0.5f * (e.Ax + e.Bx), mz = 0.5f * (e.Az + e.Bz);
            if (benches.Length == 0) return room;
            for (float z = e.MinZ; z <= e.MaxZ; z += FeatureEdit.PadStepM)
                for (float x = e.MinX; x <= e.MaxX; x += FeatureEdit.PadStepM)
                {
                    float p = e.PadGap(x, z, out _);
                    if (p <= 0f || p >= room) continue;
                    float raw = GroundAt(detail, cm, x, z);
                    foreach (int q in BenchesNear(x, z, 0f))
                    {
                        float own = BenchTo(benches[q], x, z, raw);
                        if ((own > raw || benches[q].PadGap(x, z, out _) <= 0f) && own - e.Lay(x, z, own) > StepRiseMax) room = Math.Min(room, p);
                    }
                }
            foreach (var o in builder.Tolls())
            {
                float reach = footprint[o.Def] * o.Size + PadCapM + room + e.W;
                if ((o.X - mx) * (o.X - mx) + (o.Z - mz) * (o.Z - mz) > reach * reach || !TollPlot(o, out var plot)) continue;
                foreach (var (x, z) in PadRim(plot))
                {
                    float p = e.PadGap(x, z, out _);
                    if (p <= 0f || p >= room) continue;
                    plot.PadGap(x, z, out float own);
                    if (own - e.Lay(x, z, own) > WorldChecks.PadFlatM) room = p;
                }
            }
            return room;
        }

        float StepEnd(RoadSegment[] segs, int k, float x, float z, float reach, bool benched)
        {
            int on = -1;
            foreach (int q in RoadsNear(x, z, SameSpotM))
            {
                if (q == k || q == on || SegDist(segs[q], x, z) > SameSpotM) continue;
                if (on >= 0 || !StepsOn(segs, q, benched) && !(StreetSteps(segs, k, benched) && segs[q].Kind == RoadSegment.Lane) || !EndsAt(segs[q], x, z)) return StepEndM;
                on = q;
            }
            if (on < 0) return StepEndM;
            var (ax, az) = Toward(segs[k], x, z);
            var (bx, bz) = Toward(segs[on], x, z);
            float cos = -ax * bx - az * bz;
            return cos <= 0f ? StepEndM : Math.Min(StepEndM, reach * (float)Math.Sqrt(Math.Max(0f, (1f - cos) / (1f + cos))) + StepGapM);
        }

        static bool EndsAt(in RoadSegment s, float x, float z) => Math.Min((s.X0 - x) * (s.X0 - x) + (s.Z0 - z) * (s.Z0 - z), (s.X1 - x) * (s.X1 - x) + (s.Z1 - z) * (s.Z1 - z)) < SameSpotM * SameSpotM;

        static (float x, float z) Toward(in RoadSegment s, float x, float z)
        {
            float dx = s.X1 - s.X0, dz = s.Z1 - s.Z0, len = (float)Math.Sqrt(dx * dx + dz * dz);
            return (x - s.X0) * dx + (z - s.Z0) * dz < 0.5f * len * len ? (dx / len, dz / len) : (-dx / len, -dz / len);
        }

        void GradeSteps(RoadSegment[] segs, int k, List<GradeStep> rows, List<FeatureEdit> treads, Action<ObjectInstance> put, bool benched = true)
        {
            StepsUp(segs, k, false, rows, treads, put, benched);
            if (StreetSteps(segs, k, benched)) StepsUp(segs, k, true, rows, treads, put, benched);
        }

        void StepsUp(RoadSegment[] segs, int k, bool back, List<GradeStep> rows, List<FeatureEdit> treads, Action<ObjectInstance> put, bool benched)
        {
            var s = segs[k];
            float ax = s.X0, az = s.Z0, bx = s.X1, bz = s.Z1;
            if (GroundAt(detail, cm, bx, bz) < GroundAt(detail, cm, ax, az) != back) { ax = s.X1; az = s.Z1; bx = s.X0; bz = s.Z0; }
            float dx = bx - ax, dz = bz - az, len = (float)Math.Sqrt(dx * dx + dz * dz);
            float half = s.HalfWidth, reach = half + StepStoneM, held = StreetSteps(segs, k, benched) ? half : reach, head = StepEnd(segs, k, ax, az, reach, benched), tail = StepEnd(segs, k, bx, bz, reach, benched);
            if (len < head + tail + StepSampleM) return;
            float ux = dx / len, uz = dz / len, px = -uz, pz = ux;
            var pieces = IsTrail(s) ? TrailPiecesOf(segs, k) : null;
            int n = (int)Math.Ceiling(len / StepSampleM), m = Math.Max(2, (int)Math.Ceiling(reach / StepAcrossM));
            var g = new float[n + 1];
            var low = new float[n + 1];
            bool street = StreetSteps(segs, k, benched);
            var seams = street ? steepBeds[k].Where(e => e.PadSeam && !AcrossRoad(e, s)).ToArray() : Array.Empty<FeatureEdit>();
            bool Bedded(float t) => street && OnStreetBed(segs, ax + ux * t, az + uz * t);
            bool RunOutAt(float t) => benched && (OnRunOut(segs, ax + ux * t, az + uz * t, Bedded(t) ? StepWalkM : RunOutClearM) || OnWalkLine(ax + ux * t, az + uz * t) || OnWalkway(ax + ux * t, az + uz * t, RunOutClearM));
            for (int i = 0; i <= n; i++)
            {
                float t = Math.Min(len, i * StepSampleM), cx = ax + ux * t, cz = az + uz * t, hi = float.MinValue, lo = float.MaxValue;
                for (int j = -m; j <= m; j++)
                {
                    float o = reach * j / m, h = PathGround(pieces, cx + px * o, cz + pz * o, benched);
                    if (Math.Abs(o) <= held + 1e-3f) lo = Math.Min(lo, h);
                    if (Math.Abs(o) <= half + 1e-3f) hi = Math.Max(hi, h);
                }
                g[i] = hi;
                low[i] = lo;
            }
            float At(float[] a, float t)
            {
                float f = Math.Max(0f, Math.Min(n, t / StepSampleM));
                int i = Math.Min(n - 1, (int)f);
                return a[i] + (a[i + 1] - a[i]) * (f - i);
            }
            var rng = new Rng(Rng.Mix(stepStream ^ ((ulong)(back ? ~k : k + 1) * 0x9E3779B97F4A7C15UL)));
            float ts = head, level = At(g, ts), last = float.NaN, headTop = 0f, headEnd = 0f;
            float rise = rng.Range(StepRiseMin, StepRiseMax);
            int deep = rng.Range(0, Structures.StepDepths);
            var run = new List<(GradeStep step, float t, int deep, Rng at)>();
            bool TreadPad(float a, float b, float y, out FeatureEdit e)
            {
                a = Math.Max(0f, a);
                b = Math.Min(len, b);
                while (a < b && RunOutAt(a)) a += StepWalkM;
                while (a < b && RunOutAt(b)) b -= StepWalkM;
                e = default;
                if (b - a < StepTreadLeastM) return false;
                e = new FeatureEdit
                {
                    Kind = FeatureEdit.Carve, Shape = FeatureEdit.Pad, R = 0.5f, Ay = y, By = y, T = StepBatterM, W = half + StepPadSideM, F = FeatureEdit.PadTread << 8,
                    Ax = ax + ux * a, Az = az + uz * a, Bx = ax + ux * b, Bz = az + uz * b,
                };
                if (Bedded(0.5f * (a + b)))
                {
                    (e.W, e.T) = (half + LaneBenchEdgeM - StepWalkM, StepWalkM);
                    e.H = Deepest(e) + FeatureEdit.PadSlackM;
                    return true;
                }
                e.H = Deepest(e) + FeatureEdit.PadSlackM;
                e.T = Math.Max(StepBatterM, e.H);
                e.H = Deepest(e) + FeatureEdit.PadSlackM;
                float room = benched ? BankRoom(e) : e.T, plot = benched ? PlotRoom(e) : e.T;
                if (Math.Min(room, plot) < e.T)
                {
                    e.T = Math.Min(Math.Max(StepBatterM, room), Math.Max(StepWalkM, plot));
                    e.H = Deepest(e) + FeatureEdit.PadSlackM;
                }
                return true;
            }
            float TopEnd(int i) => i + 1 < run.Count ? run[i + 1].t : 2 * run[i].t - run[i - 1].t;
            bool BankTooSteep()
            {
                int i = run.Count - 1;
                float end = Math.Min(len, TopEnd(i));
                if (!TreadPad(run[i].t + StepPadInM, end, run[i].step.Top, out var e)) return false;
                for (int side = -1; side <= 1; side++)
                    for (float t = run[i].t; t < end + e.T; t += StepWalkM)
                    {
                        float x = ax + ux * t + px * side * half, z = az + uz * t + pz * side * half, u = x + ux * WorldChecks.WalkStride, v = z + uz * WorldChecks.WalkStride, h = PathGround(null, x, z, benched), up = PathGround(null, u, v, benched);
                        if (up - h <= BedStepMost && e.Lay(u, v, up) - e.Lay(x, z, h) > BedStepMost) return true;
                    }
                return false;
            }
            bool Beside(in FeatureEdit q, float a, float b, out float from, out float to, out float side, out float outer)
            {
                float ta = (q.Ax - ax) * ux + (q.Az - az) * uz, tb = (q.Bx - ax) * ux + (q.Bz - az) * uz, oa = (q.Ax - ax) * px + (q.Az - az) * pz, ob = (q.Bx - ax) * px + (q.Bz - az) * pz;
                (from, to, side, outer) = (Math.Max(a, Math.Min(ta, tb)), Math.Min(b, Math.Max(ta, tb)), Math.Sign(oa + ob), 0f);
                if (to - from < StepTreadLeastM) return false;
                float mid = (0.5f * (from + to) - ta) / (tb - ta);
                if (Math.Abs(q.Ay + (q.By - q.Ay) * mid - At(g, 0.5f * (from + to))) > EdgeRule.TinyM) return false;
                outer = side * (oa + (ob - oa) * mid) - 0.5f * Math.Abs((ob - oa) / (tb - ta)) * (to - from) + q.W - FeatureEdit.PadEdgeM;
                return true;
            }
            void Tread(float a, float b, float y)
            {
                if (!TreadPad(a, b, y, out var e) || !Lay(e) || seams.Length == 0) return;
                (a, b) = ((e.Ax - ax) * ux + (e.Az - az) * uz, (e.Bx - ax) * ux + (e.Bz - az) * uz);
                if (!Bedded(0.5f * (a + b))) return;
                float inner = e.W;
                foreach (var q in seams)
                {
                    if (!Beside(q, a, b, out float from, out float to, out float side, out float outer) || outer - StepWalkM <= inner) continue;
                    float off = side * 0.5f * (inner + outer - StepWalkM);
                    (e.Ax, e.Az, e.Bx, e.Bz) = (ax + ux * from + px * off, az + uz * from + pz * off, ax + ux * to + px * off, az + uz * to + pz * off);
                    (e.W, e.H) = (0.5f * (outer - StepWalkM - inner), 0f);
                    e.H = Deepest(e) + FeatureEdit.PadSlackM;
                    Lay(e);
                }
            }
            bool Lay(FeatureEdit e)
            {
                if (e.MinX < cm || e.MinZ < cm || e.MaxX > worldM - 2 * cm || e.MaxZ > worldM - 2 * cm) return false;
                foreach (var o in landforms ??= Array.FindAll(solid, x => Landforms.Of(x.Shape)))
                    if (e.MinX < o.MaxX && e.MaxX > o.MinX && e.MinY < o.MaxY && e.MaxY > o.MinY && e.MinZ < o.MaxZ && e.MaxZ > o.MinZ) return false;
                float clear = TunnelStubM + TunnelCoverM + e.W + e.T;
                foreach (var u in segs)
                    if (u.Kind == RoadSegment.Tunnel && (SegDist(u, e.Ax, e.Az) < clear || SegDist(u, e.Bx, e.Bz) < clear)) return false;
                treads.Add(e);
                e.Kind = FeatureEdit.Add;
                treads.Add(e);
                return true;
            }
            (float left, float right) Ends(float t, float depth)
            {
                float left = half, right = half;
                foreach (var q in seams)
                {
                    if (!Beside(q, t, t + depth, out float from, out float to, out float side, out float outer) || to - from < 0.5f * depth || !Bedded(0.5f * (from + to))) continue;
                    if (side > 0f) right = Math.Max(right, outer - LaneBenchEdgeM);
                    else left = Math.Max(left, outer - LaneBenchEdgeM);
                }
                return (left, right);
            }
            float Landing()
            {
                float floor = run[0].step.Top - run[0].step.Rise, foot = Math.Max(headEnd, Math.Min(run[0].t - (run[1].t - run[0].t) + StepPadInM, run[0].t - Walk.Radius - StepWalkM));
                while (foot < run[0].t && (RunOutAt(foot) || floor - At(low, foot - WorldChecks.WalkStride) > BedStepMost)) foot += StepWalkM;
                return foot;
            }
            bool FootTooHigh()
            {
                float t = run[0].t - Walk.Radius, x = ax + ux * t, z = az + uz * t, h = PathGround(pieces, x, z, benched);
                if (Landing() <= t) return false;
                if (benched)
                    foreach (int q in BenchesNear(x, z, 0f)) h = benches[q].Lay(x, z, h);
                return run[0].step.Top - (headEnd > 0f && t < headEnd ? headTop : h) > Walk.ObjectStep;
            }
            bool Flush()
            {
                while (run.Count >= StepRunMin && BankTooSteep()) run.RemoveAt(run.Count - 1);
                while (run.Count >= StepRunMin && FootTooHigh()) run.RemoveAt(0);
                bool laid = run.Count >= StepRunMin;
                if (laid)
                {
                    float foot = Landing();
                    headTop = run[run.Count - 1].step.Top;
                    headEnd = TopEnd(run.Count - 1);
                    foreach (var (step, t, d, at) in run)
                    {
                        var r = step;
                        r.Spacing = float.IsNaN(last) ? 0 : t - last;
                        rows?.Add(r);
                        var draw = at;
                        var (left, right) = Ends(t, r.Depth);
                        float off = 0.5f * (right - left);
                        Row(pieces, r.X + px * off, r.Z + pz * off, ux, uz, px, pz, 0.5f * (left + right), r.Depth, d, r.Top, ref draw, put);
                        last = t;
                    }
                    if (treads != null)
                    {
                        int c = run.Count;
                        Tread(foot, run[0].t, run[0].step.Top - run[0].step.Rise);
                        for (int i = 0; i < c; i++)
                            Tread(run[i].t + StepPadInM, TopEnd(i), run[i].step.Top);
                    }
                }
                run.Clear();
                return laid;
            }
            for (float t = ts + StepWalkM; t < len - tail; t += StepWalkM)
            {
                float ground = At(g, t);
                if (RunOutAt(t)) { Flush(); level = ground; ts = t; continue; }
                if (ground < level)
                {
                    if (run.Count == 0) { level = ground; ts = t; continue; }
                    if (ground < level - StepRiseMin) { Flush(); level = ground; ts = t; continue; }
                }
                if (t - ts < StepGapM - 1e-4f) continue;
                float t0 = Math.Max(0f, t - StepTreadMax), t1 = Math.Min(len, t + StepTreadMax), grade = (At(g, t1) - At(g, t0)) / Math.Max(StepWalkM, t1 - t0);
                bool stair = grade >= StepStairGrade;
                if (!stair && ground - level < 0.5f * rise && !(t - ts >= StepTreadMax && ground - level >= 0.5f * StepRiseMin)) continue;
                if (ground - level > StepRiseMax + 0.5f * rise)
                {
                    level = ground;
                    if (Flush())
                    {
                        t = Math.Min(t, headEnd);
                        level = Math.Min(At(g, t), headTop + Walk.ObjectStep - StepRiseMax - StepSinkMax);
                    }
                    ts = t;
                    continue;
                }
                if (grade < StepGradeMin) { Flush(); level = ground; ts = t; continue; }
                if (stair)
                {
                    deep = grade * (Structures.StepDepth[StepStairDeep] + StepGapM) > StepRiseMax ? 0 : StepStairDeep;
                    rise = Math.Max(StepRiseMin, Math.Min(StepRiseMax, grade * (Structures.StepDepth[deep] + StepGapM)));
                }
                else rise = Math.Max(StepRiseMin, Math.Min(rise, 2f * (ground - level)));
                float depth = Structures.StepDepth[deep], top = level + rise;
                if (top - Math.Min(At(low, t), At(low, t + depth)) > StepHangM) { Flush(); level = ground; ts = t; continue; }
                float sx = ax + ux * t, sz = az + uz * t;
                if (InOasis(sx, sz, reach)) { Flush(); level = ground; ts = t; continue; }
                if (run.Count > 0 && t - run[run.Count - 1].t > StepRunGapM) Flush();
                run.Add((new GradeStep { X = sx, Z = sz, Top = top, Rise = rise, Depth = depth }, t, deep, rng));
                Row(pieces, sx, sz, ux, uz, px, pz, half, depth, deep, top, ref rng, null);
                ts = t + depth;
                level = top;
                t = ts + StepGapM - StepWalkM;
                rise = rng.Range(StepRiseMin, StepRiseMax);
                deep = rng.Range(0, Structures.StepDepths);
            }
            Flush();
        }

        void Row(FeatureEdit[] pieces, float sx, float sz, float ux, float uz, float px, float pz, float half, float depth, int deep, float level, ref Rng rng, Action<ObjectInstance> put)
        {
            Span<int> picks = stackalloc int[StepRowMax];
            float span = 2 * half, sum = 0;
            int count = 0;
            while (sum < span - 0.3f && count < StepRowMax)
            {
                picks[count] = rng.Range(0, Structures.StepWidths);
                sum += Structures.StepWidth[picks[count++]];
            }
            if (sum > span - StepRowFitM)
            {
                sum -= Structures.StepWidth[picks[--count]];
                while (count < StepRowMax)
                {
                    int fit = -1;
                    for (int k = Structures.StepWidths - 1; k >= 0 && fit < 0; k--)
                        if (sum + Structures.StepWidth[k] <= span - StepRowFitM) fit = k;
                    if (fit < 0 && count > 0) break;
                    fit = Math.Max(0, fit);
                    picks[count++] = fit;
                    sum += Structures.StepWidth[fit];
                }
            }
            float gap = (span - sum) / count, x = -half + 0.5f * gap;
            for (int i = 0; i < count; i++)
            {
                int wide = picks[i];
                float w = Structures.StepWidth[wide], size = rng.Range(0.97f, 1.03f), shift = rng.Range(-0.03f, 0.03f), turn = rng.Range(-0.04f, 0.04f), sink = rng.Range(0f, StepSinkMax);
                float mid = x + 0.5f * w;
                x += w + gap;
                if (put == null) continue;
                float cx = sx + px * mid + ux * shift, cz = sz + pz * mid + uz * shift;
                put(Placed(cx, level - sink, cz, ux, uz, turn, size, deep * Structures.StepWidths + wide));
            }
            for (int side = -1; side <= 1; side += 2)
            {
                int v = Structures.StepSlabs + rng.Range(0, Structures.StepVariants - Structures.StepSlabs);
                float off = side * (half + rng.Range(0.04f, 0.12f)), along = rng.Range(0.25f, 0.75f) * depth, size = rng.Range(0.65f, 0.85f), turn = rng.Range(-0.5f, 0.5f), drop = rng.Range(StepDropMin, StepDropMax);
                if (put == null) continue;
                float cx = sx + px * off + ux * along, cz = sz + pz * off + uz * along;
                put(Placed(cx, level - drop, cz, ux, uz, turn, size, v));
            }
        }

        static ObjectInstance Placed(float x, float y, float z, float ux, float uz, float turn, float size, int variant)
        {
            float c = (float)Math.Sqrt(Math.Max(0f, 1 - turn * turn));
            float vx = ux * c + uz * turn, vz = uz * c - ux * turn;
            float qw = (float)Math.Sqrt(Math.Max(0f, 0.5f * (1 + vz))), qy = (float)Math.Sqrt(Math.Max(0f, 0.5f * (1 - vz)));
            if (vx < 0) qy = -qy;
            return new ObjectInstance { Variant = variant, X = x, Y = y, Z = z, Qy = qy, Qw = qw, Size = size };
        }
    }
}
