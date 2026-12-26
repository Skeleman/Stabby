using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float StairRiseM = 0.2f, StairGoingM = 0.3f, StairEdgeM = 0.05f, StairScanM = 0.5f;

        int stairDef = -2;
        ObjectInstance[][] stairBins, stairWallBins;

        public int StairDef()
        {
            int d = stairDef;
            if (d != -2) return d;
            return stairDef = lib.Objects.FindIndex(o => o.Parts.Count > 0 && o.Parts[0].Shape == ObjectPart.RoadStair);
        }

        public static bool IsStepped(in RoadSegment s) => s.Steps != 0;

        void EmitStairs(int d, int chunk, List<ObjectInstance> list, ref int ordinal)
        {
            BuildStairs();
            EdgeWorks();
            foreach (var bin in new[] { stairBins[chunk], flightBins[chunk] })
                if (bin != null)
                    foreach (var m in bin)
                    {
                        var o = m;
                        o.Id = ObjectIds.Make(chunk, lib.Objects[d].Key, ordinal++);
                        list.Add(o);
                    }
        }

        ObjectInstance[] StairWalls(int chunk)
        {
            BuildStairs();
            return stairWallBins[chunk];
        }

        void BuildStairs()
        {
            var segs = Roads();
            if (stairBins != null) return;
            Fallbacks.Begin(Fallbacks.PlanWaitTicks);
            lock (roadLock)
            {
                Fallbacks.End(Fallbacks.PlanWaitTicks);
                if (stairBins != null) return;
                Fallbacks.Begin(Fallbacks.StairTicks);
                var treads = new List<ObjectInstance>[across * across];
                var walls = new List<ObjectInstance>[across * across];
                int d = StairDef(), wall = PadWorkDef();
                float span = ChunkMeters;
                void Put(List<ObjectInstance>[] lists, ObjectInstance o)
                {
                    if (o.X < 0 || o.Z < 0 || o.X >= worldM || o.Z >= worldM) return;
                    int c = Math.Min(across - 1, (int)(o.Z / span)) * across + Math.Min(across - 1, (int)(o.X / span));
                    (lists[c] ?? (lists[c] = new List<ObjectInstance>())).Add(o);
                }
                if (d >= 0)
                    for (int k = 0; k < segs.Length; k++)
                        if (IsStepped(segs[k])) Stair(segs, k, d, wall, o => Put(treads, o), o => Put(walls, o));
                var wallBins = new ObjectInstance[across * across][];
                var treadBins = new ObjectInstance[across * across][];
                for (int c = 0; c < treads.Length; c++)
                {
                    if (treads[c] != null) treadBins[c] = treads[c].ToArray();
                    if (walls[c] != null) wallBins[c] = walls[c].ToArray();
                }
                stairWallBins = wallBins;
                stairBins = treadBins;
                Fallbacks.End(Fallbacks.StairTicks);
            }
        }

        public struct StairRun
        {
            public float Ax, Az, Ux, Uz, Length, Going, Width;
            public float[] Tops;
        }

        public StairRun StairOf(in RoadSegment s)
        {
            float ax = s.X0, az = s.Z0, bx = s.X1, bz = s.Z1;
            float h0 = GroundAt(detail, cm, ax, az), h1 = GroundAt(detail, cm, bx, bz);
            if (h1 < h0) { ax = s.X1; az = s.Z1; bx = s.X0; bz = s.Z0; }
            float dx = bx - ax, dz = bz - az, len = (float)Math.Sqrt(dx * dx + dz * dz), width = 2 * s.HalfWidth;
            var run = new StairRun { Ax = ax, Az = az, Length = len, Width = width };
            if (len < StairGoingM) return run;
            run.Ux = dx / len; run.Uz = dz / len;
            int n = Math.Max(1, (int)Math.Ceiling(Math.Abs(h1 - h0) / StairRiseM));
            n = Math.Min(n, Math.Max(1, (int)(len / StairGoingM)));
            n = Math.Max(n, (int)Math.Ceiling(len / TreadWidth(width, 1)));
            float g = len / n, px = -run.Uz, pz = run.Ux, prev = float.NegativeInfinity;
            int along = Math.Max(2, (int)Math.Ceiling(g / StairScanM)), side = Math.Max(1, (int)Math.Ceiling(s.HalfWidth / StairScanM));
            run.Going = g;
            run.Tops = new float[n];
            for (int i = 0; i < n; i++)
            {
                float top = prev;
                for (int a = 0; a <= along; a++)
                {
                    float t = (i + (float)a / along) * g;
                    for (int b = -side; b <= side; b++)
                    {
                        float off = b * s.HalfWidth / side;
                        top = Math.Max(top, GroundAt(detail, cm, ax + run.Ux * t + px * off, az + run.Uz * t + pz * off));
                    }
                }
                run.Tops[i] = prev = top;
            }
            return run;
        }

        static float TreadWidth(float width, int step)
        {
            int across = Math.Max(1, (int)Math.Ceiling(width / (2f * RoadHalfM) - 1e-4f));
            return across == 1 ? width : width / (across + (step & 1));
        }

        void Stair(RoadSegment[] segs, int k, int d, int wall, Action<ObjectInstance> tread, Action<ObjectInstance> work)
        {
            var s = segs[k];
            var run = StairOf(s);
            if (run.Tops == null) return;
            int n = run.Tops.Length;
            float g = run.Going, ux = run.Ux, uz = run.Uz;
            int style = StairStyle(run);
            int depth = Structures.StairDepths - 1;
            for (int c = 0; c < Structures.StairDepths; c++) if (Structures.StairDepth[c] * TreadWidth(run.Width, 1) >= g) { depth = c; break; }
            float qw = (float)Math.Sqrt(Math.Max(0f, 0.5f * (1 + uz))), qy = (float)Math.Sqrt(Math.Max(0f, 0.5f * (1 - uz)));
            if (ux < 0) qy = -qy;
            for (int i = 0; i < n; i++)
            {
                float wide = TreadWidth(run.Width, i);
                for (float off = 0.5f * (wide - run.Width); off < 0.5f * run.Width; off += wide)
                    tread(new ObjectInstance { Def = d, Variant = style * Structures.StairDepths + depth, Size = wide, X = run.Ax + ux * i * g - uz * off, Y = run.Tops[i], Z = run.Az + uz * i * g + ux * off, Qy = qy, Qw = qw });
            }
            if (wall < 0) return;
            for (int side = -1; side <= 1; side += 2) StairSide(segs, k, run, s.HalfWidth, side, wall, Math.Min(PadSpoilVariant - 1, style), work);
        }

        public const float StairWallGapM = 0.07f;
        const int StairWallBridge = 2;

        int StairStyle(in StairRun run) => Math.Max(0, Math.Min(Structures.Styles - 1, StyleAt(run.Ax + run.Ux * 0.5f * run.Length, run.Az + run.Uz * 0.5f * run.Length)));

        public List<ObjectInstance> StairWallsOf(int k)
        {
            var segs = Roads();
            var list = new List<ObjectInstance>();
            var run = StairOf(segs[k]);
            int wall = PadWorkDef();
            if (run.Tops == null || wall < 0) return list;
            for (int side = -1; side <= 1; side += 2) StairSide(segs, k, run, segs[k].HalfWidth, side, wall, Math.Min(PadSpoilVariant - 1, StairStyle(run)), list.Add);
            return list;
        }

        float Bank(in StairRun run, float ox, float oz, float off, float t) => GroundAt(detail, cm, run.Ax + run.Ux * t + ox * off, run.Az + run.Uz * t + oz * off);

        void StairSide(RoadSegment[] segs, int k, in StairRun run, float half, int side, int wall, int variant, Action<ObjectInstance> work)
        {
            int n = run.Tops.Length;
            float g = run.Going, ox = -side * run.Uz, oz = side * run.Ux, steep = FeatureEdit.PadSteepM, probe = half + PadWallProbeM;
            var kind = new int[n];
            var joint = new bool[n];
            for (int i = 0; i < n; i++)
            {
                float hi = float.NegativeInfinity, lo = float.PositiveInfinity;
                for (int a = 0; a < 3; a++)
                {
                    float t = i * g + (a == 0 ? StairEdgeM : a == 1 ? 0.5f * g : g - StairEdgeM);
                    float h0 = Bank(run, ox, oz, half, t), h1 = Bank(run, ox, oz, probe, t);
                    hi = Math.Max(hi, Math.Max(h0, h1));
                    lo = Math.Min(lo, Math.Min(h0, h1));
                }
                float cut = hi - run.Tops[i], fill = run.Tops[i] - lo;
                joint[i] = Junction(segs, k, run, ox, oz, half + steep, i * g, (i + 1) * g);
                kind[i] = joint[i] ? 0 : cut > steep && cut >= fill ? 1 : fill > steep ? 2 : 0;
            }
            for (int i = 1; i < n; i++)
            {
                if (kind[i] != 0 || kind[i - 1] == 0) continue;
                int j = i;
                while (j < n && kind[j] == 0 && !joint[j]) j++;
                if (j < n && j - i <= StairWallBridge && kind[j] == kind[i - 1])
                    for (int m = i; m < j; m++) kind[m] = kind[j];
                i = j;
            }
            for (int i = 0; i < n;)
            {
                if (kind[i] == 0) { i++; continue; }
                int j = i + 1;
                while (j < n && kind[j] == kind[i]) j++;
                StairSpan(run, half, ox, oz, kind[i] == 1, i * g, j * g, wall, variant, work);
                i = j;
            }
        }

        static float StepAt(in StairRun run, float t, bool below)
        {
            int n = run.Tops.Length;
            int i = below ? (int)Math.Ceiling(t / run.Going - 1e-4f) - 1 : (int)Math.Floor(t / run.Going + 1e-4f);
            return run.Tops[Math.Max(0, Math.Min(n - 1, i))];
        }

        float SpanTop(in StairRun run, float half, float ox, float oz, bool cut, float t) =>
            cut ? Math.Max(Bank(run, ox, oz, half, t), Bank(run, ox, oz, half + PadWallProbeM, t)) : StepAt(run, t, true);

        float SpanFloor(in StairRun run, float half, float ox, float oz, bool cut, float t) =>
            cut ? StepAt(run, t, true) : Math.Min(Bank(run, ox, oz, half, t), Bank(run, ox, oz, half + PadWallProbeM, t));

        void StairSpan(in StairRun run, float half, float ox, float oz, bool cut, float t0, float t1, int wall, int variant, Action<ObjectInstance> work)
        {
            float g = run.Going, len = t1 - t0, step = 0.25f * g, need = 0;
            for (float t = t0; t <= t1 + 1e-4f; t += step)
                need = Math.Max(need, SpanTop(run, half, ox, oz, cut, t) - SpanFloor(run, half, ox, oz, cut, t));
            need += PadWallBuryM;
            int count = Math.Max(1, (int)(len / (PadWallWide * need)));
            var knot = new float[count + 1];
            var size = new float[count];
            for (; ; count--)
            {
                float piece = len / count;
                for (int j = 0; j <= count; j++) knot[j] = SpanTop(run, half, ox, oz, cut, t0 + j * piece);
                for (int p = 0; p < count; p++)
                {
                    float ta = t0 + p * piece, worst = 0;
                    if (cut)
                        for (float t = ta + step; t < ta + piece; t += step)
                            worst = Math.Max(worst, SpanTop(run, half, ox, oz, true, t) - Lerp(knot[p], knot[p + 1], (t - ta) / piece));
                    else
                        for (int i = (int)Math.Floor(ta / g) + 1; i * g < ta + piece; i++)
                            worst = Math.Max(worst, Lerp(knot[p], knot[p + 1], (i * g - ta) / piece) - run.Tops[i - 1]);
                    float shift = cut ? worst : -worst;
                    knot[p] += shift;
                    knot[p + 1] += shift;
                }
                bool fits = true;
                for (int p = 0; p < count; p++)
                {
                    float ta = t0 + p * piece, deep = 0;
                    for (float t = ta; t <= ta + piece + 1e-4f; t += step)
                        deep = Math.Max(deep, Lerp(knot[p], knot[p + 1], (t - ta) / piece) - SpanFloor(run, half, ox, oz, cut, t));
                    float rise = knot[p + 1] - knot[p], chord = (float)Math.Sqrt(piece * piece + rise * rise);
                    size[p] = chord / PadWallWide;
                    float want = (deep + PadWallBuryM) * chord / piece;
                    if (size[p] < want) { if (count > 1) fits = false; else size[p] = want; }
                }
                if (fits) break;
            }
            float fx = cut ? -ox : ox, fz = cut ? -oz : oz, at = half + StairWallGapM, span = len / count;
            float b = (float)Math.Sqrt(Math.Max(0f, 0.5f * (1 + fz))), a = (float)Math.Sqrt(Math.Max(0f, 0.5f * (1 - fz)));
            if (fx < 0) a = -a;
            float sigma = fz * run.Ux - fx * run.Uz >= 0 ? 1 : -1;
            for (int p = 0; p < count; p++)
            {
                float tm = t0 + (p + 0.5f) * span, roll = 0.5f * sigma * (float)Math.Atan2(knot[p + 1] - knot[p], span);
                float c = (float)Math.Sin(roll), d = (float)Math.Cos(roll);
                work(new ObjectInstance { Def = wall, Variant = variant, Size = size[p], X = run.Ax + run.Ux * tm + ox * at, Y = 0.5f * (knot[p] + knot[p + 1]), Z = run.Az + run.Uz * tm + oz * at, Qx = a * c, Qy = a * d, Qz = b * c, Qw = b * d });
            }
        }

        static float Lerp(float a, float b, float f) => a + (b - a) * f;

        bool Junction(RoadSegment[] segs, int k, in StairRun run, float ox, float oz, float off, float t0, float t1)
        {
            for (int a = 0; a <= 2; a++)
            {
                float t = t0 + (t1 - t0) * a / 2f, x = run.Ax + run.Ux * t + ox * off, z = run.Az + run.Uz * t + oz * off;
                int gx = (int)Math.Floor(x / cm), gz = (int)Math.Floor(z / cm);
                if (gx < 0 || gz < 0 || gx >= n || gz >= n) return true;
                foreach (int j in RoadsNear(x, z, 0f))
                {
                    if (j == k) continue;
                    var o = segs[j];
                    if (PointSegment2(x, z, o.X0, o.Z0, o.X1, o.Z1) < o.HalfWidth * o.HalfWidth) return true;
                }
            }
            return false;
        }
    }
}
