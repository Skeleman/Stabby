using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float StepGrade = 0.18f, StepRiseMin = 0.15f, StepRiseMax = 0.25f, StepLiftMax = 0.08f, StepGapM = 0.04f, StepSampleM = 0.5f, StepWalkM = 0.1f, StepEndM = 0.6f, StepCover = 0.8f, StepLevelUp = 0.15f, StepLevelDown = 0.05f;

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
                int d = GradeStepDef();
                float span = WorldChunks.Size * cm;
                if (d >= 0)
                    for (int k = 0; k < segs.Length; k++)
                        if (Steppable(segs[k]))
                            GradeSteps(segs, k, null, o =>
                            {
                                o.Def = d;
                                if (o.X < 0 || o.Z < 0 || o.X >= worldM || o.Z >= worldM) return;
                                int c = Math.Min(across - 1, (int)(o.Z / span)) * across + Math.Min(across - 1, (int)(o.X / span));
                                (lists[c] ?? (lists[c] = new List<ObjectInstance>())).Add(o);
                            });
                var bins = new ObjectInstance[across * across][];
                for (int c = 0; c < lists.Length; c++) if (lists[c] != null) bins[c] = lists[c].ToArray();
                stepBins = bins;
            }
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
            float h = GroundAt(detail, cm, x, z);
            if (pieces == null) return h;
            float sink = 0;
            foreach (var p in pieces) sink = Math.Max(sink, p.Groove(x, z));
            return h - sink;
        }

        void GradeSteps(RoadSegment[] segs, int k, List<GradeStep> rows, Action<ObjectInstance> put)
        {
            var s = segs[k];
            float ax = s.X0, az = s.Z0, bx = s.X1, bz = s.Z1;
            if (GroundAt(detail, cm, bx, bz) < GroundAt(detail, cm, ax, az)) { ax = s.X1; az = s.Z1; bx = s.X0; bz = s.Z0; }
            float dx = bx - ax, dz = bz - az, len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len < 2 * StepEndM + StepSampleM) return;
            float ux = dx / len, uz = dz / len, px = -uz, pz = ux;
            var pieces = IsTrail(s) ? TrailPiecesOf(segs, k) : null;
            int n = (int)Math.Ceiling(len / StepSampleM);
            var g = new float[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float t = Math.Min(len, i * StepSampleM);
                g[i] = PathGround(pieces, ax + ux * t, az + uz * t);
            }
            float At(float t)
            {
                float f = Math.Max(0f, Math.Min(n, t / StepSampleM));
                int i = Math.Min(n - 1, (int)f);
                return g[i] + (g[i + 1] - g[i]) * (f - i);
            }
            var rng = new Rng(Rng.Mix(stepStream ^ ((ulong)(k + 1) * 0x9E3779B97F4A7C15UL)));
            float half = s.HalfWidth * StepCover, ts = StepEndM, hs = At(ts), last = float.NaN;
            float rise = rng.Range(StepRiseMin, StepRiseMax);
            int deep = rng.Range(0, Structures.StepDepths);
            for (float t = ts + StepWalkM; t < len - StepEndM; t += StepWalkM)
            {
                float ground = At(t), allow = hs + StepGrade * (t - ts);
                if (ground < allow) { hs = ground; ts = t; continue; }
                if (ground - allow < rise || t - ts < StepGapM) continue;
                float depth = Structures.StepDepth[deep];
                float back = At(t + depth), top = Math.Min(ground + rise, back + StepLiftMax);
                float sx = ax + ux * t, sz = az + uz * t;
                rows?.Add(new GradeStep { X = sx, Z = sz, Top = top, Rise = top - ground, Depth = depth, Spacing = float.IsNaN(last) ? 0 : t - last });
                Row(pieces, sx, sz, ux, uz, px, pz, half, depth, deep, top, top - back, ref rng, put);
                last = t;
                ts = t + depth;
                hs = top;
                t = ts;
                rise = rng.Range(StepRiseMin, StepRiseMax);
                deep = rng.Range(0, Structures.StepDepths);
            }
        }

        void Row(FeatureEdit[] pieces, float sx, float sz, float ux, float uz, float px, float pz, float half, float depth, int deep, float level, float lift, ref Rng rng, Action<ObjectInstance> put)
        {
            float x = -half;
            while (x < half - 0.1f)
            {
                int wide = rng.Range(0, Structures.StepWidths);
                float w = Math.Min(Structures.StepWidth[wide], half - x), size = rng.Range(0.9f, 1.1f), shift = rng.Range(-0.04f, 0.04f), turn = rng.Range(-0.08f, 0.08f), sink = rng.Range(0f, 0.03f);
                float mid = x + 0.5f * w;
                x += w + rng.Range(0.01f, 0.05f);
                if (put == null) continue;
                float cx = sx + px * mid + ux * shift, cz = sz + pz * mid + uz * shift;
                float local = PathGround(pieces, cx + ux * depth, cz + uz * depth) + lift;
                if (local - level > StepLevelDown) continue;
                float top = Math.Min(local + StepLevelUp, level) - sink;
                put(Placed(cx, top, cz, ux, uz, turn, size, deep * Structures.StepWidths + wide));
            }
            for (int side = -1; side <= 1; side += 2)
            {
                int v = Structures.StepSlabs + rng.Range(0, Structures.StepVariants - Structures.StepSlabs);
                float off = side * (half + rng.Range(0.12f, 0.25f)), along = rng.Range(0.05f, 0.25f) * depth, size = rng.Range(0.8f, 1.25f), turn = rng.Range(-0.5f, 0.5f);
                if (put == null) continue;
                float cx = sx + px * off + ux * along, cz = sz + pz * off + uz * along;
                put(Placed(cx, PathGround(pieces, cx, cz), cz, ux, uz, turn, size, v));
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
