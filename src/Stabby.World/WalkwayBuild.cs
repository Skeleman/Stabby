using System;
using System.Collections.Generic;
using System.Threading;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        const float WalkCellM = 1f, WalkShortest = 0.8f, WalkEndLapM = 0.15f, WalkLandFitM = 0.5f, WalkLineM = 0.3f, WalkSeekM = 0.1f, WalkFootM = 0.02f, WalkInRockM = 0.1f, WalkAlternateM = 0.008f, WalkBareBeamM = 0.35f, WalkFlatM = 0.125f, WalkPoor = 20f;
        const int WalkSmooth = 1, WalkRaises = 4, WalkMoreCells = 2;

        int walkwayDef = -2;
        int[][] walkNear;
        ObjectInstance[][] walkBins, walkPieces;
        readonly System.Collections.Concurrent.ConcurrentDictionary<int, ObjectInstance[]> bakedWalks = new System.Collections.Concurrent.ConcurrentDictionary<int, ObjectInstance[]>();

        public int WalkwayDef()
        {
            int d = walkwayDef;
            if (d != -2) return d;
            return walkwayDef = lib.Objects.FindIndex(o => o.Parts.Count > 0 && o.Parts[0].Shape == ObjectPart.Walkway);
        }

        public ObjectInstance[] WalkwayPieces(int run)
        {
            BuildWalkways();
            return walkPieces[run];
        }

        void LayWalks(List<WalkRun> runs)
        {
            walkRuns = runs;
            var near = new List<int>[across * across];
            for (int i = 0; i < runs.Count; i++)
            {
                if (runs[i].Path == null) continue;
                int last = -1;
                foreach (var p in runs[i].Path)
                {
                    int c = ChunkAt(p.X, p.Z);
                    if (c != last && !(near[last = c] ??= new List<int>()).Contains(i)) near[c].Add(i);
                }
            }
            walkNear = Array.ConvertAll(near, x => x?.ToArray());
        }

        bool WalkWithin(float x, float z, float r, bool line)
        {
            if (walkNear == null) return false;
            float span = ChunkMeters;
            int x0 = Math.Max(0, (int)((x - r) / span)), x1 = Math.Min(across - 1, (int)((x + r) / span)), z0 = Math.Max(0, (int)((z - r) / span)), z1 = Math.Min(across - 1, (int)((z + r) / span));
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    var runs = walkNear[cz * across + cx];
                    if (runs == null) continue;
                    foreach (int i in runs)
                    {
                        var run = walkRuns[i];
                        if (line) { for (int k = 1; k < run.X.Length; k++) if (PointSegment2(x, z, run.X[k - 1], run.Z[k - 1], run.X[k], run.Z[k]) < r * r) return true; }
                        else for (int k = 1; k < run.Path.Length; k++) if (PointSegment2(x, z, run.Path[k - 1].X, run.Path[k - 1].Z, run.Path[k].X, run.Path[k].Z) < r * r) return true;
                    }
                }
            return false;
        }

        bool OnWalkLine(float x, float z) => WalkWithin(x, z, WalkLineM, true);

        public bool OnWalkway(float x, float z, float r) => walkNear == null ? OnBakedWalkway(x, z, r + WalkLeanWide) : WalkWithin(x, z, r + WalkLeanWide, false);

        bool OnBakedWalkway(float x, float z, float r)
        {
            int d = WalkwayDef();
            if (d < 0 || Volatile.Read(ref pack) == null || !ByTrail(x, z, r + WalkAsideM + Structures.WalkKitM)) return false;
            float span = ChunkMeters, near = r + Structures.WalkKitM;
            int x0 = Math.Max(0, (int)((x - near) / span)), x1 = Math.Min(across - 1, (int)((x + near) / span)), z0 = Math.Max(0, (int)((z - near) / span)), z1 = Math.Min(across - 1, (int)((z + near) / span));
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                    foreach (var o in BakedWalks(cx, cz, d))
                    {
                        int rise = Structures.WalkLadderRise(o.Variant);
                        float half = 0.5f * Structures.WalkLengthM(o.Variant);
                        WalkSpot(o, 0, 0, rise > 0 ? 0 : -half, out float ax, out _, out float az);
                        WalkSpot(o, 0, rise, rise > 0 ? rise / Structures.WalkLadderLean : half, out float bx, out _, out float bz);
                        if (PointSegment2(x, z, ax, az, bx, bz) < r * r) return true;
                    }
            return false;
        }

        ObjectInstance[] BakedWalks(int cx, int cz, int d)
        {
            int c = cz * across + cx;
            return bakedWalks.TryGetValue(c, out var at) ? at : bakedWalks.GetOrAdd(c, HasBake(cx, cz) ? ChunkOf(cx, cz, d) : Array.Empty<ObjectInstance>());
        }

        bool ByTrail(float x, float z, float r)
        {
            var segs = builder.Roads();
            foreach (int k in RoadsNear(x, z, r))
                if (IsTrail(segs[k]) && PointSegment2(x, z, segs[k].X0, segs[k].Z0, segs[k].X1, segs[k].Z1) < r * r) return true;
            return false;
        }

        void EmitWalkways(int d, int chunk, List<ObjectInstance> list, ref int ordinal)
        {
            BuildWalkways();
            var bin = walkBins[chunk];
            if (bin == null) return;
            foreach (var m in bin)
            {
                var o = m;
                o.Id = ObjectIds.Make(chunk, lib.Objects[d].Key, ordinal++);
                list.Add(o);
            }
        }

        void BuildWalkways()
        {
            Roads();
            if (walkBins != null) return;
            Fallbacks.Begin(Fallbacks.PlanWaitTicks);
            lock (roadLock)
            {
                Fallbacks.End(Fallbacks.PlanWaitTicks);
                if (walkBins != null) return;
                Fallbacks.Begin(Fallbacks.WalkTicks);
                GenerationOnly.Ran("ObjectField.BuildWalkways");
                int d = WalkwayDef(), count = d < 0 || walkRuns == null ? 0 : walkRuns.Count;
                var own = new ObjectInstance[count][];
                Workers.For(0, count, i => own[i] = walkRuns[i].Path == null ? Array.Empty<ObjectInstance>() : WalkBuild(walkRuns[i], d));
                var lists = new List<ObjectInstance>[across * across];
                foreach (var of in own)
                    foreach (var o in of) (lists[ChunkAt(o.X, o.Z)] ??= new List<ObjectInstance>()).Add(o);
                walkPieces = own;
                walkBins = Array.ConvertAll(lists, x => x?.ToArray());
                Fallbacks.End(Fallbacks.WalkTicks);
            }
        }

        internal float WalkRock(float x, float z) => WorldChecks.SurfaceAt(this, new DetailGround { Detail = detail }, EditBins.Cell(x, z), x, z);

        float WalkLand(float x, float z, float y) => Math.Max(y - WalkLandFitM, Math.Min(y + WalkLandFitM, WalkRock(x, z) + WalkLiftM));

        float WalkDrop(float x, float y, float z, float dx, float dz, float tall)
        {
            float most = Math.Min(tall + WalkLandFitM, WalkLadderMostM);
            for (float t = Math.Max(WalkFootM, tall - WalkLandFitM); t < most; t += WalkFootM)
                if (WalkRock(x - dx * t / Structures.WalkLadderLean, z - dz * t / Structures.WalkLadderLean) + WalkLiftM >= y - t) return t;
            return most;
        }

        ObjectInstance[] WalkBuild(WalkRun run, int d)
        {
            var list = new List<ObjectInstance>();
            var path = run.Path;
            var rng = new Rng(Rng.Mix(walkStream ^ Rng.Mix(((ulong)(uint)(int)(run.X[0] * 4f) << 32) | (uint)(int)(run.Z[0] * 4f))));
            var top = new float[path.Length];
            for (int i = 0; i < path.Length; i++) top[i] = path[i].Y;
            foreach (int i in new[] { 0, path.Length - 1 }) top[i] = WalkLand(path[i].X, path[i].Z, top[i]);
            for (int a = 0; a < path.Length;)
            {
                int b = a;
                while (b + 1 < path.Length && !path[b + 1].Ladder) b++;
                if (b > a) WalkDeck(path, a, b, top, ref rng, list);
                a = b + 1;
            }
            for (int i = 1; i < path.Length; i++)
            {
                if (!path[i].Ladder) continue;
                int foot = top[i] > top[i - 1] ? i - 1 : i, head = foot == i ? i - 1 : i;
                float dx = path[head].X - path[foot].X, dz = path[head].Z - path[foot].Z, l = (float)Math.Sqrt(dx * dx + dz * dz), tall = top[head] - top[foot];
                if (foot == 0 || foot == path.Length - 1) tall = WalkDrop(path[head].X, top[head], path[head].Z, dx / l, dz / l, tall);
                float back = tall / Structures.WalkLadderLean;
                int rise = Math.Max(1, Math.Min(Structures.WalkLadderRises, (int)Math.Round(tall)));
                list.Add(Placed(path[head].X - dx / l * back, top[head] - tall, path[head].Z - dz / l * back, dx / l, dz / l, 0f, Structures.WalkKitM * tall / rise, Structures.WalkLadderVariant(rise, rng.Range(0, Structures.WalkLadderLooks))));
            }
            for (int i = 0; i < list.Count; i++)
            {
                var o = list[i];
                o.Def = d;
                list[i] = o;
            }
            return list.ToArray();
        }

        void WalkDeck(WalkPoint[] path, int a, int b, float[] top, ref Rng rng, List<ObjectInstance> list)
        {
            int m = b - a + 1;
            var px = new List<float>(); var pz = new List<float>(); var py = new List<float>();
            for (int i = a; i <= b; i++) { px.Add(path[i].X); pz.Add(path[i].Z); py.Add(top[i]); }
            float[] meetX = px.ToArray(), meetZ = pz.ToArray();
            for (int pass = 0; pass < WalkSmooth; pass++)
                for (int odd = 1; odd <= 2; odd++)
                    for (int i = odd; i < m - 1; i += 2) Ease(i);
            bool open0 = a == 0, open1 = b == path.Length - 1;
            float len = 0f;
            for (int i = 1; i < m; i++) len += Flat(px, pz, i);
            float more = Math.Max(WalkEndLapM, (WalkShortest * WalkCellM - len) / (open0 && open1 ? 2f : 1f));
            if (open0) { var (hx, hz) = Heading(0, 1); px.Insert(0, px[0] - hx * more); pz.Insert(0, pz[0] - hz * more); py.Insert(0, WalkLand(px[0], pz[0], py[0])); len += more; }
            if (open1) { int e = px.Count - 1; var (hx, hz) = Heading(e, -1); px.Add(px[e] - hx * more); pz.Add(pz[e] - hz * more); py.Add(WalkLand(px[e + 1], pz[e + 1], py[e])); len += more; }
            int least = Math.Max(1, (int)Math.Round(len / WalkCellM)), cells = 0;
            float[] x = null, y = null, z = null, tx = null, tz = null;
            int[] bends = null;
            var cuts = new List<int>();
            float poor = float.MaxValue;
            for (int count = least; count <= least + WalkMoreCells && poor > WalkPoor; count++)
            {
                var was = (cells, x, y, z, tx, tz, bends);
                Grid(count);
                Aside(0);
                Aside(cells);
                float now = WalkLine(px, pz, meetX, meetZ, x, y, z, bends, tx, tz);
                if (now < poor) poor = now;
                else (cells, x, y, z, tx, tz, bends) = was;
            }
            cuts.Clear();
            for (int c = 0; c <= cells; c++) cuts.Add(c);
            Clear();
            Join();
            Clear();
            top[a] = y[0];
            top[b] = y[cells];
            var holds = new (int near, int far)[cuts.Count];
            var tilt = new (float yaw, float lift)[cuts.Count];
            int lead = 0;
            for (int i = 1; i < cuts.Count; i++)
            {
                int p = cuts[i - 1], q = cuts[i];
                tilt[i] = (rng.Range(-0.012f, 0.012f), ((i & 1) == 0 ? WalkAlternateM : 0f) + rng.Range(-0.004f, 0.004f));
                var at = Span(p, q, false, 0, 0, tilt[i].yaw, tilt[i].lift);
                var turned = Span(p, q, true, 0, 0, tilt[i].yaw, tilt[i].lift);
                holds[i] = (WalkHold(at), WalkHold(turned));
                lead += Math.Sign(holds[i].far - holds[i].near);
            }
            for (int i = 1; i < cuts.Count; i++)
            {
                bool turn = lead < 0;
                int hold = turn ? holds[i].far : holds[i].near, other = turn ? holds[i].near : holds[i].far;
                if (hold == Structures.WalkHolds) (turn, hold) = (!turn, other);
                if (hold == Structures.WalkHolds) { Fallbacks.Add(Fallbacks.WalkLoose); hold = Structures.WalkBeam; }
                list.Add(Span(cuts[i - 1], cuts[i], turn, hold, rng.Range(0, Structures.WalkLongLooks), tilt[i].yaw, tilt[i].lift));
            }

            void Grid(int count)
            {
                cells = count;
                x = new float[cells + 1]; y = new float[cells + 1]; z = new float[cells + 1]; tx = new float[cells + 1]; tz = new float[cells + 1];
                bends = new int[cells + 1];
                float gone = 0f;
                for (int i = 1, c = 0; i < px.Count; i++)
                {
                    float l = Flat(px, pz, i);
                    for (; c <= cells && (c * len / cells <= gone + l || i == px.Count - 1); c++)
                    {
                        float t = l > 0f ? Math.Min(1f, (c * len / cells - gone) / l) : 0f;
                        (x[c], z[c], y[c]) = (px[i - 1] + (px[i] - px[i - 1]) * t, pz[i - 1] + (pz[i] - pz[i - 1]) * t, py[i - 1] + (py[i] - py[i - 1]) * t);
                    }
                    gone += l;
                }
            }

            (float x, float z) Heading(int from, int step)
            {
                int to = from + step;
                float dx, dz, l;
                do
                {
                    (dx, dz) = (px[to] - px[from], pz[to] - pz[from]);
                    l = (float)Math.Sqrt(dx * dx + dz * dz);
                    to += step;
                }
                while (l < WalkHeadingM && to >= 0 && to < px.Count);
                return (dx / l, dz / l);
            }

            void Ease(int i)
            {
                float ex = 0.25f * (px[i - 1] + 2f * px[i] + px[i + 1]), ez = 0.25f * (pz[i - 1] + 2f * pz[i] + pz[i + 1]), ey = 0.25f * (py[i - 1] + 2f * py[i] + py[i + 1]);
                float over = Beside(ex, ey, ez);
                if (over <= 0f || over <= Beside(px[i], py[i], pz[i])) (px[i], py[i], pz[i]) = (ex, ey, ez);
                float Beside(float ax, float ay, float az) => Math.Max(WalkOver(px[i - 1], py[i - 1], pz[i - 1], ax, ay, az), WalkOver(ax, ay, az, px[i + 1], py[i + 1], pz[i + 1]));
            }

            void Clear()
            {
                for (int pass = 0; pass < WalkRaises; pass++)
                {
                    for (int i = 1; i < cuts.Count; i++)
                    {
                        float over = WalkOver(x[cuts[i - 1]], y[cuts[i - 1]], z[cuts[i - 1]], x[cuts[i]], y[cuts[i]], z[cuts[i]]);
                        if (over <= 0f) continue;
                        Raise(cuts[i - 1], over);
                        Raise(cuts[i], over);
                    }
                    for (int i = 1; i < cuts.Count; i++) Raise(cuts[i], y[cuts[i - 1]] - Most(i) - y[cuts[i]]);
                    for (int i = cuts.Count - 1; i > 0; i--) Raise(cuts[i - 1], y[cuts[i]] - Most(i) - y[cuts[i - 1]]);
                }
            }

            float Most(int i)
            {
                float dx = x[cuts[i]] - x[cuts[i - 1]], dz = z[cuts[i]] - z[cuts[i - 1]];
                return WalkSteepest * (float)Math.Sqrt(dx * dx + dz * dz);
            }

            void Raise(int c, float by)
            {
                if (by <= 0f) return;
                y[c] += open0 && c == 0 || open1 && c == cells ? Math.Min(by, Math.Max(0f, WalkRock(x[c], z[c]) + WalkLandM - y[c])) : by;
            }

            void Aside(int c)
            {
                int p = Math.Max(0, c - 1), q = Math.Min(cells, c + 1);
                float ax = x[c], az = z[c], dx = x[q] - x[p], dz = z[q] - z[p], l = (float)Math.Sqrt(dx * dx + dz * dz), over = Beside(ax, az);
                bool end = open0 && c == 0 || open1 && c == cells;
                for (int k = 2; k < 2 * (end ? WalkEndAsides : WalkAsides) + 2 && over > WalkEvenM; k++)
                {
                    float off = ((k & 1) == 0 ? WalkAsideStepM : -WalkAsideStepM) * (k >> 1) / l, nx = ax - dz * off, nz = az + dx * off;
                    if (end && Math.Abs(WalkRock(nx, nz) - y[c]) > WalkLandM) continue;
                    float left = Beside(nx, nz);
                    if (left < over) (over, x[c], z[c]) = (left, nx, nz);
                }
                float Beside(float sx, float sz) => Math.Max(p == c ? 0f : WalkOver(x[p], y[p], z[p], sx, y[c], sz), q == c ? 0f : WalkOver(sx, y[c], sz, x[q], y[q], z[q]));
            }

            void Join()
            {
                var cost = new int[cells + 1];
                var wide = new int[cells + 1];
                for (int q = 1; q <= cells; q++)
                {
                    cost[q] = int.MaxValue;
                    for (int n = Math.Min(2, q); n > 0; n--)
                    {
                        if (n > 1 && !Straight(q - n)) continue;
                        int c = cost[q - n] + 1 + (Held(q - n, q) ? 0 : cells + 1);
                        if (c < cost[q]) (cost[q], wide[q]) = (c, n);
                    }
                }
                cuts.Clear();
                for (int q = cells; q > 0; q -= wide[q]) cuts.Add(q);
                cuts.Add(0);
                cuts.Reverse();
            }

            bool Straight(int c)
            {
                if (c + 2 > cells) return false;
                return bends[c + 1] == 0 && bends[c + 2] == 0 && Math.Abs(y[c + 2] - 2f * y[c + 1] + y[c]) < WalkFlatM;
            }

            bool Held(int p, int q) => WalkHold(Span(p, q, false, 0, 0, 0f, 0f)) < Structures.WalkHolds || WalkHold(Span(p, q, true, 0, 0, 0f, 0f)) < Structures.WalkHolds;

            ObjectInstance Span(int p, int q, bool turn, int hold, int look, float yaw, float lift)
            {
                int bend = Math.Abs(q - p) > 1 ? 0 : turn ? -bends[q] : bends[q];
                if (turn) (p, q) = (q, p);
                float dx = x[q] - x[p], dz = z[q] - z[p], dy = y[q] - y[p], l = (float)Math.Sqrt(dx * dx + dz * dz), full = (float)Math.Sqrt(l * l + dy * dy);
                int n = Math.Abs(q - p);
                var o = Placed(0.5f * (x[p] + x[q]), 0.5f * (y[p] + y[q]) + lift, 0.5f * (z[p] + z[q]), dx / l, dz / l, yaw, Structures.WalkKitM * full / (n * WalkCellM), Structures.WalkVariant(n > 1, look, bend, dy / l, hold));
                float cp = (float)Math.Sqrt(0.5f * (1f + l / full)), sp = (float)Math.Sqrt(Math.Max(0f, 0.5f * (1f - l / full)));
                if (dy > 0f) sp = -sp;
                (o.Qx, o.Qy, o.Qz, o.Qw) = (o.Qw * sp, o.Qy * cp, -o.Qy * sp, o.Qw * cp);
                return o;
            }
        }

        static float Flat(List<float> x, List<float> z, int i) => (float)Math.Sqrt((x[i] - x[i - 1]) * (x[i] - x[i - 1]) + (z[i] - z[i - 1]) * (z[i] - z[i - 1]));

        float WalkOver(float ax, float ay, float az, float bx, float by, float bz)
        {
            float dx = bx - ax, dz = bz - az, l = (float)Math.Sqrt(dx * dx + dz * dz), px = dz / l, pz = -dx / l, over = 0f;
            int n = Math.Max(1, (int)Math.Ceiling(l / WalkSideM));
            for (int k = 0; k <= n; k++)
                for (int side = -3; side <= 3; side++)
                {
                    float t = (float)k / n, o = side * WalkHalfM / 3f;
                    over = Math.Max(over, WalkRock(ax + dx * t + px * o, az + dz * t + pz * o) + WalkClearM - ay - (by - ay) * t);
                }
            return over;
        }

        public static void WalkSpot(in ObjectInstance o, float x, float y, float z, out float wx, out float wy, out float wz)
        {
            float s = o.Size / Structures.WalkKitM;
            Rotate(o, x * s, y * s, z * s, out wx, out wy, out wz);
            wx += o.X; wy += o.Y; wz += o.Z;
        }

        public static void WalkHeading(in ObjectInstance o, bool far, out float x, out float z)
        {
            float c = 1f, s = 0f;
            Structures.WalkTurn(far ? Structures.WalkBendOf(o.Variant) : -Structures.WalkBendOf(o.Variant), ref c, ref s);
            Rotate(o, -s, 0f, c, out x, out _, out z);
            float l = (float)Math.Sqrt(x * x + z * z);
            (x, z) = (x / l, z / l);
        }

        public bool WalkBeamHeld(in ObjectInstance o, float reach = Structures.WalkBeamInM)
        {
            for (float x = WalkHalfM; x <= reach; x += WalkSeekM)
            {
                WalkSpot(o, -x, -Structures.WalkBeamDownM, 0f, out float wx, out float wy, out float wz);
                if (WalkRock(wx, wz) >= wy + WalkHoldM) return true;
            }
            return false;
        }

        public float WalkStrutFoot(in ObjectInstance o)
        {
            float s = o.Size / Structures.WalkKitM;
            for (float t = 0.15f; t <= 1f; t += 0.05f)
            {
                WalkSpot(o, Structures.WalkStrutX - t * (Structures.WalkStrutX + Structures.WalkStrutInM), 0f, 0f, out float wx, out float wy, out float wz);
                float y = wy - s * (Structures.WalkStrutTopM + t * Structures.WalkStrutTallM);
                if (WalkRock(wx, wz) >= y + WalkInRockM) return y;
            }
            return float.NaN;
        }

        public float WalkLegFoot(in ObjectInstance o)
        {
            float low = float.MaxValue, s = o.Size / Structures.WalkKitM;
            for (int side = -1; side <= 1; side += 2)
            {
                WalkSpot(o, side * Structures.WalkLegX, 0f, 0f, out float wx, out float wy, out float wz);
                float rock = WalkRock(wx, wz);
                if (rock < wy - s * Structures.WalkPropM + WalkInRockM) return float.NaN;
                low = Math.Min(low, rock);
            }
            return low;
        }

        int WalkHold(in ObjectInstance o)
        {
            if (!WalkBeamHeld(o, Structures.WalkRockX + WalkBareBeamM))
            {
                if (!float.IsNaN(WalkLegFoot(o))) return Structures.WalkLegs;
                if (!WalkBeamHeld(o)) return Structures.WalkHolds;
            }
            return float.IsNaN(WalkStrutFoot(o)) ? Structures.WalkBeam : Structures.WalkStrut;
        }

        float WalkContact(in ObjectInstance o)
        {
            int hold = Structures.WalkHoldOf(o.Variant);
            if (hold < 0) return o.Y;
            float foot = hold == Structures.WalkStrut ? WalkStrutFoot(o) : hold == Structures.WalkLegs ? WalkLegFoot(o) : float.NaN;
            return float.IsNaN(foot) ? o.Y - Structures.WalkPropM : foot;
        }
    }
}
