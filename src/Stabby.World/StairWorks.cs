using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float StairRiseM = 0.2f, StairGoingM = 0.3f, StairEdgeM = 0.05f;

        int stairDef = -2;
        ObjectInstance[][] stairBins, stairWallBins;

        public int StairDef()
        {
            int d = stairDef;
            if (d != -2) return d;
            return stairDef = lib.Objects.FindIndex(o => o.Parts.Count > 0 && o.Parts[0].Shape == ObjectPart.RoadStair);
        }

        public static bool IsStepped(in RoadSegment s) => s.Kind == RoadSegment.Stairs || s.Steps != 0;

        void EmitStairs(int d, int chunk, List<ObjectInstance> list, ref int ordinal)
        {
            BuildStairs();
            var bin = stairBins[chunk];
            if (bin == null) return;
            foreach (var m in bin)
            {
                var o = m;
                o.Id = ObjectIds.Make(chunk, d, ordinal++);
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
            lock (roadLock)
            {
                if (stairBins != null) return;
                var treads = new List<ObjectInstance>[across * across];
                var walls = new List<ObjectInstance>[across * across];
                int d = StairDef(), wall = PadWorkDef();
                float span = WorldChunks.Size * cm;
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
            n = Math.Max(n, (int)Math.Ceiling(len / width));
            float g = len / n, px = -run.Uz, pz = run.Ux, prev = float.NegativeInfinity;
            run.Going = g;
            run.Tops = new float[n];
            for (int i = 0; i < n; i++)
            {
                float top = prev;
                for (int a = 0; a < 3; a++)
                {
                    float t = i * g + (a == 0 ? StairEdgeM : a == 1 ? 0.5f * g : g - StairEdgeM);
                    for (int b = -1; b <= 1; b++)
                    {
                        float off = b * (s.HalfWidth - StairEdgeM);
                        top = Math.Max(top, GroundAt(detail, cm, ax + run.Ux * t + px * off, az + run.Uz * t + pz * off));
                    }
                }
                run.Tops[i] = prev = top;
            }
            return run;
        }

        void Stair(RoadSegment[] segs, int k, int d, int wall, Action<ObjectInstance> tread, Action<ObjectInstance> work)
        {
            var s = segs[k];
            var run = StairOf(s);
            if (run.Tops == null) return;
            int n = run.Tops.Length;
            float g = run.Going, ux = run.Ux, uz = run.Uz, px = -uz, pz = ux;
            int style = Math.Max(0, Math.Min(Structures.Styles - 1, StyleAt(run.Ax + ux * 0.5f * run.Length, run.Az + uz * 0.5f * run.Length)));
            int depth = Structures.StairDepths - 1;
            for (int c = 0; c < Structures.StairDepths; c++) if (Structures.StairDepth[c] * run.Width >= g) { depth = c; break; }
            float qw = (float)Math.Sqrt(Math.Max(0f, 0.5f * (1 + uz))), qy = (float)Math.Sqrt(Math.Max(0f, 0.5f * (1 - uz)));
            if (ux < 0) qy = -qy;
            for (int i = 0; i < n; i++)
                tread(new ObjectInstance { Def = d, Variant = style * Structures.StairDepths + depth, Size = run.Width, X = run.Ax + ux * i * g, Y = run.Tops[i], Z = run.Az + uz * i * g, Qy = qy, Qw = qw });
            if (wall < 0) return;
            float steep = FeatureEdit.PadSteepM, edge = s.HalfWidth, probe = edge + PadWallProbeM;
            for (int side = -1; side <= 1; side += 2)
            {
                float ox = side * px, oz = side * pz, cut = 0, fill = 0;
                for (int i = 0; i < n; i++)
                {
                    float t = (i + 0.5f) * g, bank = GroundAt(detail, cm, run.Ax + ux * t + ox * probe, run.Az + uz * t + oz * probe);
                    cut = Math.Max(cut, bank - run.Tops[i]);
                    fill = Math.Max(fill, run.Tops[i] - bank);
                }
                bool faceIn = cut > steep;
                if (!faceIn && fill <= steep) continue;
                float deep = faceIn ? cut : fill, target = deep + PadWallBuryM;
                int count = Math.Max(1, (int)(run.Length / (PadWallWide * target)));
                float piece = run.Length / count, fx = faceIn ? -ox : ox, fz = faceIn ? -oz : oz;
                float th = (float)Math.Sqrt(Math.Max(0f, 0.5f * (1 + fz))), ty = (float)Math.Sqrt(Math.Max(0f, 0.5f * (1 - fz)));
                if (fx < 0) ty = -ty;
                for (int p = 0; p < count; p++)
                {
                    float t0 = p * piece, t1 = t0 + piece, tm = 0.5f * (t0 + t1);
                    if (Junction(segs, k, run, ox, oz, edge + steep, t0, t1)) continue;
                    float top = float.NegativeInfinity, floor = float.PositiveInfinity;
                    for (int a = 0; a <= 4; a++)
                    {
                        float t = t0 + piece * a / 4f, bank = GroundAt(detail, cm, run.Ax + ux * t + ox * probe, run.Az + uz * t + oz * probe);
                        float step = run.Tops[Math.Min(n - 1, (int)(t / g))];
                        top = Math.Max(top, faceIn ? bank : step);
                        floor = Math.Min(floor, faceIn ? step : bank);
                    }
                    if (top - floor <= steep) continue;
                    float size = Math.Max(top - floor + PadWallBuryM, piece / PadWallWide);
                    work(new ObjectInstance { Def = wall, Variant = Math.Min(PadSpoilVariant - 1, style), Size = size, X = run.Ax + ux * tm + ox * edge, Y = top, Z = run.Az + uz * tm + oz * edge, Qy = ty, Qw = th });
                }
            }
        }

        bool Junction(RoadSegment[] segs, int k, in StairRun run, float ox, float oz, float off, float t0, float t1)
        {
            for (int a = 0; a <= 2; a++)
            {
                float t = t0 + (t1 - t0) * a / 2f, x = run.Ax + run.Ux * t + ox * off, z = run.Az + run.Uz * t + oz * off;
                int gx = (int)Math.Floor(x / cm), gz = (int)Math.Floor(z / cm);
                if (gx < 0 || gz < 0 || gx >= n || gz >= n) return true;
                int i = gz * n + gx;
                for (int j = roadStart[i]; j < roadStart[i + 1]; j++)
                {
                    if (roadItems[j] == k) continue;
                    var o = segs[roadItems[j]];
                    if (PointSegment2(x, z, o.X0, o.Z0, o.X1, o.Z1) < o.HalfWidth * o.HalfWidth) return true;
                }
            }
            return false;
        }
    }
}
