using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float StepGrade = 0.18f, StepRiseMin = 0.15f, StepRiseMax = 0.25f, StepLiftMax = 0.08f, StepGapM = 0.04f, StepSampleM = 0.5f, StepWalkM = 0.1f, StepEndM = 0.6f, StepAcrossM = 0.3f, StepStoneM = 0.25f, StepHangM = 0.65f, StepTreadMax = 1.2f, StepGradeMin = StepRiseMin / StepTreadMax, StepRunGapM = StepRiseMax / StepGradeMin;
        const int StepRunMin = 2;
        const int StepRowMax = 16;

        public struct GradeStep
        {
            public float X, Z, Top, Rise, Depth, Spacing;
        }

        int gradeStepDef = -2;
        ObjectInstance[][] stepBins;
        Dictionary<ulong, float> stepFeet;

        public int GradeStepDef()
        {
            int d = gradeStepDef;
            if (d != -2) return d;
            return gradeStepDef = lib.Objects.FindIndex(o => o.Parts.Count > 0 && o.Parts[0].Shape == ObjectPart.GradeStep);
        }

        public static bool Steppable(in RoadSegment s) => s.Kind == RoadSegment.Dirt && s.Steps == 0;

        void EmitGradeSteps(int d, int chunk, List<ObjectInstance> list, ref int ordinal)
        {
            BuildGradeSteps();
            var bin = stepBins[chunk];
            if (bin == null) return;
            foreach (var m in bin)
            {
                var o = m;
                o.Id = ObjectIds.Make(chunk, d, ordinal++);
                list.Add(o);
            }
        }

        void BuildGradeSteps()
        {
            var segs = Roads();
            if (stepBins != null) return;
            lock (roadLock)
            {
                if (stepBins != null) return;
                var lists = new List<ObjectInstance>[across * across];
                var feet = new Dictionary<ulong, float>();
                int d = GradeStepDef();
                float span = WorldChunks.Size * cm;
                if (d >= 0)
                    for (int k = 0; k < segs.Length; k++)
                        if (Steppable(segs[k]))
                            GradeSteps(segs, k, null, (o, foot) =>
                            {
                                o.Def = d;
                                if (o.X < 0 || o.Z < 0 || o.X >= worldM || o.Z >= worldM) return;
                                feet[StepKey(o.X, o.Z)] = foot;
                                int c = Math.Min(across - 1, (int)(o.Z / span)) * across + Math.Min(across - 1, (int)(o.X / span));
                                (lists[c] ?? (lists[c] = new List<ObjectInstance>())).Add(o);
                            });
                var bins = new ObjectInstance[across * across][];
                for (int c = 0; c < lists.Length; c++) if (lists[c] != null) bins[c] = lists[c].ToArray();
                stepFeet = feet;
                stepBins = bins;
            }
        }

        static ulong StepKey(float x, float z) => ((ulong)(uint)BitConverter.SingleToInt32Bits(x) << 32) | (uint)BitConverter.SingleToInt32Bits(z);

        public float ContactField(in ObjectInstance o)
        {
            if (o.Def == GradeStepDef())
            {
                BuildGradeSteps();
                if (stepFeet.TryGetValue(StepKey(o.X, o.Z), out float foot)) return foot;
            }
            return GroundAt(o.X, o.Z);
        }

        public List<GradeStep> GradeStepsOf(int k)
        {
            var segs = Roads();
            var rows = new List<GradeStep>();
            if (Steppable(segs[k])) GradeSteps(segs, k, rows, null);
            return rows;
        }

        float PathGround(FeatureEdit[] pieces, float x, float z)
        {
            float h = BenchGround(x, z, GroundAt(detail, cm, x, z));
            if (pieces == null) return h;
            float sink = 0;
            foreach (var p in pieces) sink = Math.Max(sink, p.Groove(x, z));
            return h - sink;
        }

        void GradeSteps(RoadSegment[] segs, int k, List<GradeStep> rows, Action<ObjectInstance, float> put)
        {
            var s = segs[k];
            float ax = s.X0, az = s.Z0, bx = s.X1, bz = s.Z1;
            if (GroundAt(detail, cm, bx, bz) < GroundAt(detail, cm, ax, az)) { ax = s.X1; az = s.Z1; bx = s.X0; bz = s.Z0; }
            float dx = bx - ax, dz = bz - az, len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len < 2 * StepEndM + StepSampleM) return;
            float ux = dx / len, uz = dz / len, px = -uz, pz = ux;
            var pieces = IsTrail(s) ? TrailPiecesOf(segs, k) : null;
            float half = s.HalfWidth, reach = half + StepStoneM;
            int n = (int)Math.Ceiling(len / StepSampleM), m = Math.Max(2, (int)Math.Ceiling(reach / StepAcrossM));
            var g = new float[n + 1];
            var low = new float[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float t = Math.Min(len, i * StepSampleM), cx = ax + ux * t, cz = az + uz * t;
                float mid = PathGround(pieces, cx, cz), hi = mid, lo = mid;
                for (int j = -m; j <= m; j++)
                {
                    float o = reach * j / m, h = PathGround(pieces, cx + px * o, cz + pz * o);
                    lo = Math.Min(lo, h);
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
            var rng = new Rng(Rng.Mix(stepStream ^ ((ulong)(k + 1) * 0x9E3779B97F4A7C15UL)));
            float ts = StepEndM, hs = At(g, ts), last = float.NaN;
            float rise = rng.Range(StepRiseMin, StepRiseMax);
            int deep = rng.Range(0, Structures.StepDepths);
            var run = new List<(GradeStep step, float t, int deep, Rng at)>();
            void Flush()
            {
                if (run.Count >= StepRunMin)
                    foreach (var (step, t, d, at) in run)
                    {
                        var r = step;
                        r.Spacing = float.IsNaN(last) ? 0 : t - last;
                        rows?.Add(r);
                        var draw = at;
                        Row(pieces, r.X, r.Z, ux, uz, px, pz, half, r.Depth, d, r.Top, ref draw, put);
                        last = t;
                    }
                run.Clear();
            }
            for (float t = ts + StepWalkM; t < len - StepEndM; t += StepWalkM)
            {
                float ground = At(g, t), allow = hs + StepGrade * (t - ts);
                if (ground < allow) { hs = ground; ts = t; continue; }
                if (ground - allow < rise || t - ts < StepGapM) continue;
                float depth = Structures.StepDepth[deep];
                float back = At(g, t + depth), top = Math.Max(ground + StepRiseMin, Math.Min(ground + rise, back + StepLiftMax));
                if (top - Math.Min(At(low, t), At(low, t + depth)) > StepHangM) { Flush(); hs = ground; ts = t; continue; }
                float t0 = Math.Max(0f, t - StepTreadMax), t1 = Math.Min(len, t + StepTreadMax);
                if (At(g, t1) - At(g, t0) < StepGradeMin * (t1 - t0)) { Flush(); hs = ground; ts = t; continue; }
                if (run.Count > 0 && t - run[run.Count - 1].t > StepRunGapM) Flush();
                float sx = ax + ux * t, sz = az + uz * t;
                run.Add((new GradeStep { X = sx, Z = sz, Top = top, Rise = top - ground, Depth = depth }, t, deep, rng));
                Row(pieces, sx, sz, ux, uz, px, pz, half, depth, deep, top, ref rng, null);
                ts = t + depth;
                hs = top;
                t = ts;
                rise = rng.Range(StepRiseMin, StepRiseMax);
                deep = rng.Range(0, Structures.StepDepths);
            }
            Flush();
        }

        void Row(FeatureEdit[] pieces, float sx, float sz, float ux, float uz, float px, float pz, float half, float depth, int deep, float level, ref Rng rng, Action<ObjectInstance, float> put)
        {
            Span<int> picks = stackalloc int[StepRowMax];
            float span = 2 * half, sum = 0;
            int count = 0;
            while (sum < span - 0.3f && count < StepRowMax)
            {
                picks[count] = rng.Range(0, Structures.StepWidths);
                sum += Structures.StepWidth[picks[count++]];
            }
            if (count > 1 && sum - span > span - (sum - Structures.StepWidth[picks[count - 1]])) sum -= Structures.StepWidth[picks[--count]];
            float gap = (span - sum) / count, x = -half + 0.5f * gap;
            for (int i = 0; i < count; i++)
            {
                int wide = picks[i];
                float w = Structures.StepWidth[wide], size = rng.Range(0.97f, 1.03f), shift = rng.Range(-0.03f, 0.03f), turn = rng.Range(-0.04f, 0.04f), sink = rng.Range(0f, 0.025f);
                float mid = x + 0.5f * w;
                x += w + gap;
                if (put == null) continue;
                float cx = sx + px * mid + ux * shift, cz = sz + pz * mid + uz * shift;
                put(Placed(cx, level - sink, cz, ux, uz, turn, size, deep * Structures.StepWidths + wide), PathGround(pieces, cx, cz));
            }
            for (int side = -1; side <= 1; side += 2)
            {
                int v = Structures.StepSlabs + rng.Range(0, Structures.StepVariants - Structures.StepSlabs);
                float off = side * (half + rng.Range(0.04f, 0.12f)), along = rng.Range(0.25f, 0.75f) * depth, size = rng.Range(0.8f, 1f), turn = rng.Range(-0.5f, 0.5f), drop = rng.Range(0.08f, 0.16f);
                if (put == null) continue;
                float cx = sx + px * off + ux * along, cz = sz + pz * off + uz * along;
                put(Placed(cx, level - drop, cz, ux, uz, turn, size, v), PathGround(pieces, cx, cz));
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
