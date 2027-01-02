using System;
using System.Collections.Generic;
using System.Threading;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        const float WalkCellM = 1f, WalkCellLeastM = 0.5f, WalkShortest = 0.8f, WalkEndLapM = 0.15f, WalkLandFitM = 0.5f, WalkLineM = 0.3f, WalkSeekM = 0.1f, WalkFootM = 0.02f, WalkInRockM = 0.1f, WalkToeM = 0.01f, WalkToeLaneM = 0.66f, WalkToeStepM = 0.1f, WalkToeFarM = 0.45f, WalkToeOffCost = 0.1f, WalkToeClimb = 0.45f, WalkToeCutFromM = 2.5f, WalkToeShareLeast = 0.25f, WalkBareBeamM = 0.35f, WalkFlatM = 0.125f, WalkPoor = 20f, WalkTiltCost = 0.02f, WalkBendSteep = 0.285f, WalkElbowSteep = 0.025f, WalkToeJumpM = 0.11f, WalkToeCliffM = 1.25f * StepRiseMax, WalkToeJumpCost = 10f, WalkRailAtM = 0.65f, WalkRailX = 0.8f, WalkRailStepM = 0.05f, WalkRailOpenM = 0.45f, WalkRailShutM = 0.15f, WalkRailShortM = 0.55f, WalkRailLongM = 1.62f, WalkRailFitCost = 20f, WalkRailOffCost = 200f, WalkRailOffM = 0.15f;
        public const float WalkRailBareM = WalkRailOpenM + WalkRailShutM + WalkRailShortM;
        const int WalkSmooth = 1, WalkRaises = 4, WalkSettles = 6, WalkMoreCells = 2, WalkToeLanes = 6, WalkToeAsides = 4, WalkToeTries = 12;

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
                        if (o.Variant >= Structures.WalkRailAt) continue;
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
            List<ObjectInstance> list = new List<ObjectInstance>(), rails = new List<ObjectInstance>();
            var path = run.Path;
            var rng = new Rng(Rng.Mix(walkStream ^ Rng.Mix(((ulong)(uint)(int)(run.X[0] * 4f) << 32) | (uint)(int)(run.Z[0] * 4f))));
            var top = new float[path.Length];
            for (int i = 0; i < path.Length; i++) top[i] = path[i].Y;
            foreach (int i in new[] { 0, path.Length - 1 }) top[i] = WalkLand(path[i].X, path[i].Z, top[i]);
            var decks = new List<(int a, int b)>();
            for (int a = 0; a < path.Length;)
            {
                int b = a;
                while (b + 1 < path.Length && !path[b + 1].Ladder) b++;
                decks.Add((a, b));
                a = b + 1;
            }
            decks.Sort((p, q) => path[p.a].Y != path[q.a].Y ? path[q.a].Y.CompareTo(path[p.a].Y) : p.a.CompareTo(q.a));
            foreach (var (a, b) in decks)
            {
                if (a > 0) top[a] = Math.Max(top[a], top[a - 1] - WalkLadderMostM + WalkFootM);
                if (b + 1 < path.Length) top[b] = Math.Max(top[b], top[b + 1] - WalkLadderMostM + WalkFootM);
                if (b > a) WalkDeck(path, a, b, top, ref rng, list, rails);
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
            list.AddRange(rails);
            for (int i = 0; i < list.Count; i++)
            {
                var o = list[i];
                o.Def = d;
                list[i] = o;
            }
            return list.ToArray();
        }

        void WalkDeck(WalkPoint[] path, int a, int b, float[] top, ref Rng rng, List<ObjectInstance> list, List<ObjectInstance> rails)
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
            float cut = len > WalkToeCutFromM ? WalkToeFarM : 0f;
            int cells = 0, tilt0 = 0, tilt1 = 0, hand = 1;
            float[] x = null, y = null, z = null, tx = null, tz = null, rest = null;
            int[] bends = null;
            var cuts = new List<int>();
            var spans = new List<(ObjectInstance o, bool turn)>();
            var spent = new List<(float x, float z)>();
            var (wayX, wayY, wayZ) = (px, py, pz);
            float wrong = float.MaxValue, ledge = 0f;
            (ObjectInstance[] deck, ObjectInstance[] sides, int loose, Rng rng) best = default;
            for (int tries = 0; tries < (open0 || open1 ? WalkToeTries : 1) && wrong > 0f; tries++)
            {
                (px, py, pz) = (new List<float>(wayX), new List<float>(wayY), new List<float>(wayZ));
                if (open0) Foot(0, 1);
                if (open1) Foot(px.Count - 1, -1);
                len = 0f;
                for (int i = 1; i < px.Count; i++) len += Flat(px, pz, i);
                int least = WalkCells(len);
                float near = float.MaxValue, far = float.MaxValue;
                for (int count = least; count <= least + WalkMoreCells && (count == least || len >= count * WalkCellLeastM) && wrong > 0f; count++)
                {
                    float poor = Line(count);
                    Rest();
                    Clear();
                    Settle();
                    Join();
                    Clear();
                    Settle();
                    var draw = rng;
                    int loose = Span(ref draw);
                    var deck = spans.ConvertAll(s => s.o).ToArray();
                    var sides = new List<ObjectInstance>();
                    float bare = Rail(ref draw, sides) || len < WalkRailBareM ? 0f : 1f;
                    float from = open0 ? Ledge(deck, 0) : 0f, to = open1 ? Ledge(deck, cells) : 0f;
                    (near, far) = (Math.Min(near, from), Math.Min(far, to));
                    float now = Over(Math.Max(from, to), WalkToeJumpM) + Over(poor, WalkPoor) + Unfit(deck, sides) + bare;
                    if (now < wrong && Stops(deck, sides)) now++;
                    if (now >= wrong) continue;
                    (wrong, ledge, best) = (now, Math.Max(from, to), (deck, sides.ToArray(), loose, draw));
                    (top[a], top[b]) = (y[0], y[cells]);
                }
                bool other = near <= WalkToeJumpM && far <= WalkToeJumpM;
                if (open0 && (other || near > WalkToeJumpM)) spent.Add((x[0], z[0]));
                if (open1 && (other || far > WalkToeJumpM)) spent.Add((x[cells], z[cells]));
            }
            Fallbacks.Add(Fallbacks.WalkLedges, ledge > WalkToeJumpM);
            Fallbacks.Add(Fallbacks.WalkLoose, best.loose);
            rng = best.rng;
            list.AddRange(best.deck);
            rails.AddRange(best.sides);

            float Over(float had, float most) => Math.Max(0f, had / most - 1f);

            float Ledge(ObjectInstance[] deck, int c) => Math.Max(WorldChecks.WalkEndJump(this, deck, new WalkPoint { X = x[c], Y = y[c], Z = z[c] }, out _, out _), WorldChecks.WalkEndJump(this, deck, path[c == 0 ? 0 : path.Length - 1], out _, out _));

            float Unfit(ObjectInstance[] deck, List<ObjectInstance> sides)
            {
                WorldChecks.WalkPlanks(deck, out float lap, out float rise, out _, out _, out _, out _);
                sides.InsertRange(0, deck);
                float past = WorldChecks.WalkRailPast(sides.ToArray());
                sides.RemoveRange(0, deck.Length);
                float under = 0f;
                foreach (var o in deck) under = Math.Max(under, WorldChecks.WalkBuried(this, o, 0.5f * Structures.WalkLengthM(o.Variant), out _, out _));
                return Over(lap, WorldChecks.WalkPlankLapM) + Over(rise, WorldChecks.WalkPlankRiseM) + Over(past, WorldChecks.WalkRailOutM) + Over(under, WorldChecks.WalkBuriedM);
            }

            bool Stops(ObjectInstance[] deck, List<ObjectInstance> sides)
            {
                var whole = new List<ObjectInstance>(deck);
                whole.AddRange(sides);
                var way = new WalkPoint[m];
                Array.Copy(path, a, way, 0, m);
                return WorldChecks.WalkOver(this, whole.ConvertAll(o => { o.Def = WalkwayDef(); return o; }).ToArray(), way) != null;
            }

            int Span(ref Rng draw)
            {
                var holds = new (int near, int far)[cuts.Count];
                int lead = 0, loose = 0;
                for (int i = 1; i < cuts.Count; i++)
                {
                    int p = cuts[i - 1], q = cuts[i];
                    holds[i] = (WalkHold(Piece(p, q, false, 0, 0)), WalkHold(Piece(p, q, true, 0, 0)));
                    lead += Math.Sign(holds[i].far - holds[i].near);
                }
                spans.Clear();
                for (int i = 1; i < cuts.Count; i++)
                {
                    bool turn = lead < 0;
                    int hold = turn ? holds[i].far : holds[i].near, other = turn ? holds[i].near : holds[i].far;
                    if (hold == Structures.WalkHolds) (turn, hold) = (!turn, other);
                    if (hold == Structures.WalkHolds) { loose++; hold = Structures.WalkBeam; }
                    spans.Add((Piece(cuts[i - 1], cuts[i], turn, hold, draw.Range(0, Structures.WalkLongLooks)), turn));
                }
                hand = lead < 0 ? -1 : 1;
                return loose;
            }

            bool Rail(ref Rng draw, List<ObjectInstance> sides)
            {
                float trim0 = open0 ? WalkRailOpenM : WalkRailShutM, trim1 = open1 ? WalkRailOpenM : WalkRailShutM;
                return WalkRailings(Side(hand), trim0, trim1, hand, ref draw, sides) || WalkRailings(Side(-hand), trim0, trim1, -hand, ref draw, sides);
            }

            List<WalkPoint> Side(int to)
            {
                var side = new List<WalkPoint>();
                foreach (var (o, turn) in spans)
                {
                    float at = (turn ? -to : to) * Math.Min(WalkRailX, WalkRailAtM * Structures.WalkKitM / o.Size), along = Structures.WalkLengthM(o.Variant) * (1f + Structures.WalkFan(o.Variant) * at);
                    int parts = Math.Max(1, (int)Math.Ceiling(along / WalkRailStepM));
                    for (int k = side.Count == 0 ? 0 : 1; k <= parts; k++)
                    {
                        float u = (float)k / parts - 0.5f;
                        WalkPoint p = default;
                        WalkSpot(o, at, 0, (turn ? -u : u) * along, out p.X, out p.Y, out p.Z);
                        side.Add(p);
                    }
                }
                return side;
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

            float Line(int count)
            {
                Grid(count);
                Aside(0);
                Aside(cells);
                return WalkLine(px, pz, meetX, meetZ, x, y, z, bends, tx, tz, open0, open1);
            }

            void Whole()
            {
                cuts.Clear();
                for (int c = 0; c <= cells; c++) cuts.Add(c);
            }

            void Foot(int e, int step)
            {
                var (hx, hz) = Heading(e, step);
                var toe = Toe(px[e], py[e], pz[e], hx, hz, more, cut, spent, (ax, az) => Ahead(e, step, ax, az));
                (px[e], py[e], pz[e]) = (toe.x, toe.y, toe.z);
                int next = Next(e, step, toe.x, toe.z);
                foreach (var way in new[] { px, py, pz }) way.RemoveRange(Math.Min(e, next) + 1, Math.Abs(next - e) - 1);
            }

            int Next(int e, int step, float ax, float az)
            {
                int to = e + step;
                while (to + step >= 0 && to + step < px.Count && Sq(px[to] - ax) + Sq(pz[to] - az) < WalkShortest * WalkShortest) to += step;
                return to;
            }

            (float x, float y, float z) Ahead(int e, int step, float ax, float az)
            {
                int to = Next(e, step, ax, az);
                float ay = py[e], l = (float)Math.Sqrt(Sq(px[to] - ax) + Sq(pz[to] - az)), all = l;
                for (int i = to + step; i >= 0 && i < px.Count; i += step) all += Flat(px, pz, step > 0 ? i : i + 1);
                float left = all / WalkCells(all);
                for (; left > l && to + step >= 0 && to + step < px.Count; to += step)
                {
                    left -= l;
                    (ax, ay, az, l) = (px[to], py[to], pz[to], Flat(px, pz, step > 0 ? to + 1 : to));
                }
                float t = Math.Min(1f, left / l);
                return (ax + (px[to] - ax) * t, ay + (py[to] - ay) * t, az + (pz[to] - az) * t);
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
                        if (Open(cuts[i - 1]) || Open(cuts[i]))
                        {
                            if (Open(cuts[i - 1])) Raise(cuts[i], Needs(cuts[i - 1], cuts[i]) - y[cuts[i]]);
                            if (Open(cuts[i])) Raise(cuts[i - 1], Needs(cuts[i], cuts[i - 1]) - y[cuts[i - 1]]);
                            continue;
                        }
                        Lift(cuts[i - 1], cuts[i]);
                    }
                    for (int i = 1; i < cuts.Count; i++) Raise(cuts[i], y[cuts[i - 1]] - Most(i) - y[cuts[i]]);
                    for (int i = cuts.Count - 1; i > 0; i--) Raise(cuts[i - 1], y[cuts[i]] - Most(i) - y[cuts[i - 1]]);
                }
            }

            void Settle()
            {
                for (int pass = 0; pass < WalkSettles; pass++)
                    for (int k = 0; k < cuts.Count; k++)
                    {
                        int i = (pass & 1) == 0 ? k : cuts.Count - 1 - k, c = cuts[i];
                        float need = rest[c];
                        if (i > 0) need = Math.Max(need, Math.Max(y[cuts[i - 1]] - Most(i), Open(c) ? need : Needs(cuts[i - 1], c)));
                        if (i + 1 < cuts.Count) need = Math.Max(need, Math.Max(y[cuts[i + 1]] - Most(i + 1), Open(c) ? need : Needs(cuts[i + 1], c)));
                        y[c] = Math.Min(y[c], need);
                    }
            }

            float Needs(int p, int q)
            {
                float dx = x[q] - x[p], dz = z[q] - z[p], l = (float)Math.Sqrt(dx * dx + dz * dz), nx = dz / l, nz = -dx / l, need = float.MinValue, tilt = !Open(p) ? 0f : Structures.WalkTilt * (p == 0 ? tilt0 : tilt1), from = Open(p) ? WalkToeShareLeast : 0f;
                int n = Math.Max(1, (int)Math.Ceiling((1f - from) * l / WalkSideM));
                for (int k = Open(p) ? 0 : 1; k <= n; k++)
                    for (int side = -3; side <= 3; side++)
                    {
                        float t = from + (1f - from) * k / n, o = side * WalkHalfM / 3f;
                        need = Math.Max(need, y[p] + (WalkRock(x[p] + dx * t + nx * o, z[p] + dz * t + nz * o) + WalkClearM * (Open(p) ? t : 1f) - tilt * o * (1f - t) - y[p]) / t);
                    }
                return need;
            }

            void Lift(int p, int q)
            {
                float dx = x[q] - x[p], dz = z[q] - z[p], l = (float)Math.Sqrt(dx * dx + dz * dz), nx = dz / l, nz = -dx / l, a = 0f, b = 0f;
                int n = Math.Max(1, (int)Math.Ceiling(l / WalkSideM));
                for (int k = 0; k <= n; k++)
                    for (int side = -3; side <= 3; side++)
                    {
                        float t = (float)k / n, o = side * WalkHalfM / 3f, over = WalkRock(x[p] + dx * t + nx * o, z[p] + dz * t + nz * o) + WalkClearM - y[p] - (y[q] - y[p]) * t, whole = (1f - t) * (1f - t) + t * t;
                        a = Math.Max(a, over * (1f - t) / whole);
                        b = Math.Max(b, over * t / whole);
                    }
                Raise(p, a);
                Raise(q, b);
            }

            bool Open(int c) => open0 && c == 0 || open1 && c == cells;

            void Rest()
            {
                if (open0) (y[0], tilt0) = Meets(0, 1);
                if (open1) (y[cells], tilt1) = Meets(cells, cells - 1);
                Whole();
                for (int c = 1; c < cells; c++) y[c] = Math.Min(y[c], y[c - 1] + Most(c));
                for (int c = cells - 1; c > 0; c--) y[c] = Math.Min(y[c], y[c + 1] + Most(c + 1));
                rest = (float[])y.Clone();
            }

            (float y, int tilt) Meets(int c, int next)
            {
                float dx = x[next] - x[c], dz = z[next] - z[c], l = (float)Math.Sqrt(dx * dx + dz * dz);
                var at = Seat(WalkRock, x[c], z[c], dx / l, dz / l, (float)Math.Sqrt(l * l + Sq(y[next] - y[c])), cells > 1);
                return (at.top, at.tilt);
            }

            float Most(int i)
            {
                float steep = cuts[i] - cuts[i - 1] > 1 || bends[cuts[i]] == 0 ? WalkSteepest : Math.Abs(bends[cuts[i]]) == 1 ? WalkBendSteep : WalkElbowSteep;
                float dx = x[cuts[i]] - x[cuts[i - 1]], dz = z[cuts[i]] - z[cuts[i - 1]];
                return steep * (float)Math.Sqrt(dx * dx + dz * dz);
            }

            void Raise(int c, float by)
            {
                if (by <= 0f) return;
                y[c] += Open(c) ? Math.Min(by, Math.Max(0f, WalkRock(x[c], z[c]) + WalkLandM - y[c])) : by;
            }

            void Aside(int c)
            {
                int p = Math.Max(0, c - 1), q = Math.Min(cells, c + 1);
                float ax = x[c], az = z[c], dx = x[q] - x[p], dz = z[q] - z[p], l = (float)Math.Sqrt(dx * dx + dz * dz), over = Beside(ax, az);
                if (Open(c)) return;
                for (int k = 2; k < 2 * WalkAsides + 2 && over > WalkEvenM; k++)
                {
                    float off = ((k & 1) == 0 ? WalkAsideStepM : -WalkAsideStepM) * (k >> 1) / l, nx = ax - dz * off, nz = az + dx * off;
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
                if (c + 2 > cells || c == 0 && tilt0 != 0 || c + 2 == cells && tilt1 != 0) return false;
                return bends[c + 1] == 0 && bends[c + 2] == 0 && Math.Abs(y[c + 2] - 2f * y[c + 1] + y[c]) < WalkFlatM;
            }

            bool Held(int p, int q) => WalkHold(Piece(p, q, false, 0, 0)) < Structures.WalkHolds || WalkHold(Piece(p, q, true, 0, 0)) < Structures.WalkHolds;

            ObjectInstance Piece(int p, int q, bool turn, int hold, int look)
            {
                int bend = Math.Abs(q - p) > 1 ? 0 : turn ? -bends[q] : bends[q], tilt = q == cells && tilt1 != 0 ? -tilt1 : p == 0 ? tilt0 : 0;
                bool far = (q == cells && tilt1 != 0) != turn;
                if (turn) tilt = -tilt;
                if (turn) (p, q) = (q, p);
                float dx = x[q] - x[p], dz = z[q] - z[p], dy = y[q] - y[p], l = (float)Math.Sqrt(dx * dx + dz * dz), full = (float)Math.Sqrt(l * l + dy * dy);
                int n = Math.Abs(q - p);
                return Pitched(0.5f * (x[p] + x[q]), 0.5f * (y[p] + y[q]), 0.5f * (z[p] + z[q]), dx, dy, dz, Structures.WalkKitM * full / (n * WalkCellM), tilt == 0 ? Structures.WalkVariant(n > 1, look, bend, dy / l, hold) : Structures.WalkTwistVariant(far, tilt, hold));
            }
        }

        static bool WalkRailings(List<WalkPoint> side, float trim0, float trim1, int hand, ref Rng rng, List<ObjectInstance> rails)
        {
            int from = 0, to = side.Count - 1;
            from = Trim(from, 1, trim0);
            to = Trim(to, -1, trim1);
            var cost = new float[side.Count];
            var back = new int[side.Count];
            for (int q = from + 1; q <= to; q++)
            {
                cost[q] = float.MaxValue;
                for (int p = q - 1; p >= from; p--)
                {
                    float l = Gap(p, q);
                    if (l > WalkRailLongM) break;
                    if (l < WalkRailShortM || cost[p] == float.MaxValue) continue;
                    float fit = l / Structures.WalkRailLengthM(Structures.WalkRailVariant(l)) - 1f, off = 0f;
                    for (int k = p + 1; k < q; k++)
                    {
                        float along = ((side[k].X - side[p].X) * (side[q].X - side[p].X) + (side[k].Y - side[p].Y) * (side[q].Y - side[p].Y) + (side[k].Z - side[p].Z) * (side[q].Z - side[p].Z)) / l;
                        off = Math.Max(off, Sq(Gap(p, k)) - along * along);
                    }
                    if (off > WalkRailOffM * WalkRailOffM) continue;
                    float c = cost[p] + 1f + WalkRailFitCost * fit * fit + WalkRailOffCost * off;
                    if (c < cost[q]) (cost[q], back[q]) = (c, p);
                }
            }
            if (to <= from || cost[to] == float.MaxValue) return false;
            for (int q = to, next = to; ; next = q, q = back[q])
            {
                int a = q > from ? back[q] : from, b = q > from ? q : next;
                float dx = side[b].X - side[a].X, dy = side[b].Y - side[a].Y, dz = side[b].Z - side[a].Z, l = (float)Math.Sqrt(dx * dx + dz * dz), full = Gap(a, b);
                rails.Add(Placed(side[q].X + hand * dz / l * Structures.WalkPostOutM, side[q].Y, side[q].Z - hand * dx / l * Structures.WalkPostOutM, dx / l, dz / l, 0f, Structures.WalkKitM, Structures.WalkPostAt + rng.Range(0, Structures.WalkPosts)));
                if (q == from) return true;
                int v = Structures.WalkRailVariant(full), way = rng.NextFloat() < 0.5f ? -1 : 1;
                for (int k = 0; k < 2; k++)
                    rails.Add(Pitched(0.5f * (side[a].X + side[b].X), 0.5f * (side[a].Y + side[b].Y) + (k == 0 ? Structures.WalkRailTopM : Structures.WalkRailLowM), 0.5f * (side[a].Z + side[b].Z), way * dx, way * dy, way * dz, Structures.WalkKitM * full / Structures.WalkRailLengthM(v), v));
            }

            int Trim(int at, int step, float left)
            {
                for (; at + step >= 0 && at + step < side.Count; at += step)
                {
                    float gap = Gap(at, at + step);
                    if (gap > left)
                    {
                        float t = left / gap;
                        var (p, q) = (side[at], side[at + step]);
                        side[at] = new WalkPoint { X = p.X + (q.X - p.X) * t, Y = p.Y + (q.Y - p.Y) * t, Z = p.Z + (q.Z - p.Z) * t };
                        return at;
                    }
                    left -= gap;
                }
                return at;
            }

            float Gap(int p, int q) => (float)Math.Sqrt(Sq(side[q].X - side[p].X) + Sq(side[q].Y - side[p].Y) + Sq(side[q].Z - side[p].Z));
        }

        static ObjectInstance Pitched(float x, float y, float z, float dx, float dy, float dz, float size, int variant)
        {
            float l = (float)Math.Sqrt(dx * dx + dz * dz), full = (float)Math.Sqrt(l * l + dy * dy);
            var o = Placed(x, y, z, dx / l, dz / l, 0f, size, variant);
            float cp = (float)Math.Sqrt(0.5f * (1f + l / full)), sp = (float)Math.Sqrt(Math.Max(0f, 0.5f * (1f - l / full)));
            if (dy > 0f) sp = -sp;
            (o.Qx, o.Qy, o.Qz, o.Qw) = (o.Qw * sp, o.Qy * cp, -o.Qy * sp, o.Qw * cp);
            return o;
        }

        static (float top, int tilt, float jump) Seat(Func<float, float, float> ground, float x, float z, float dx, float dz, float len, bool twist)
        {
            var rock = new float[2 * WalkToeLanes + 1];
            var past = new float[2 * WalkToeLanes + 1];
            float scale = len / WalkCellM, apart = scale * WalkToeLaneM / WalkToeLanes, back = scale * WalkToeStepM;
            for (int k = -WalkToeLanes; k <= WalkToeLanes; k++)
            {
                float o = k * apart;
                rock[k + WalkToeLanes] = ground(x + dz * o, z - dx * o);
                past[k + WalkToeLanes] = ground(x - dx * back + dz * o, z - dz * back - dx * o);
            }
            float best = float.MaxValue;
            (float, int, float) at = default;
            for (int n = 0; n < (twist ? 3 : 1); n++)
            {
                int tilt = n == 2 ? -1 : n;
                float lean = tilt * Structures.WalkTilt * apart, top = float.MinValue, jump = 0f;
                for (int k = 1 - WalkToeLanes; k < WalkToeLanes; k++) top = Math.Max(top, rock[k + WalkToeLanes] + WalkToeM - lean * k);
                for (int hand = -1; hand <= 1; hand += 2)
                    for (int lane = 0; lane <= WalkToeLanes; lane += 2)
                    {
                        int at0 = WalkToeLanes + hand * lane;
                        if (lane > 2 && Math.Abs(past[at0] - past[at0 - 2 * hand]) > WalkToeCliffM) break;
                        jump = Math.Max(jump, Math.Abs(Math.Max(top + lean * hand * lane, rock[at0]) - past[at0]));
                        if (lane <= 2) jump = Math.Max(jump, Math.Abs(top + lean * hand * lane - rock[at0]));
                    }
                if (jump + n * WalkTiltCost < best) (best, at) = (jump + n * WalkTiltCost, (top, tilt, jump));
            }
            return at;
        }

        (float x, float y, float z) Toe(float x, float y, float z, float dx, float dz, float more, float cut, List<(float x, float z)> spent, Func<float, float, (float x, float y, float z)> next)
        {
            float best = float.MaxValue, far = Math.Max(more, WalkToeFarM);
            var at = (x, y, z);
            int from = -(int)((more + cut) / WalkToeStepM), to = (int)((far - more) / WalkToeStepM);
            for (int k = from; k <= to; k++)
                for (int side = -WalkToeAsides; side <= WalkToeAsides; side++)
                {
                    float back = more + k * WalkToeStepM, off = side * WalkToeStepM;
                    if (side != 0 && back * back + off * off > WalkToeFarM * WalkToeFarM) continue;
                    float tx = x - dx * back + dz * off, tz = z - dz * back - dx * off, climb = 0f;
                    if (spent.Exists(s => Sq(s.x - tx) + Sq(s.z - tz) < Sq(0.5f * WalkToeStepM))) continue;
                    var (nx, ny, nz) = next(tx, tz);
                    float l = (float)Math.Sqrt(Sq(nx - tx) + Sq(nz - tz));
                    (nx, nz) = ((nx - tx) / l, (nz - tz) / l);
                    var (top, tilt, ledge) = Seat(WalkRock, tx, tz, nx, nz, (float)Math.Sqrt(l * l + Sq(ny - y)), true);
                    for (float t = WalkSideM; t <= WalkCellM; t += WalkSideM)
                        for (int lane = -3; lane <= 3; lane++)
                        {
                            float o = lane * WalkHalfM / 3f;
                            climb = Math.Max(climb, (WalkRock(tx + nx * t + nz * o, tz + nz * t - nx * o) - top - tilt * Structures.WalkTilt * o * (1f - t / WalkCellM)) / t + WalkClearM);
                        }
                    float jump = Math.Max(ledge + Math.Max(0f, climb - WalkSteepest) * WalkCellM, Math.Abs(top - y) - WalkLandM);
                    float cost = jump + WalkToeJumpCost * Math.Max(0f, jump - WalkToeJumpM) + Math.Max(0f, climb - WalkToeClimb) + WalkToeOffCost * (Math.Abs(off) + Math.Abs(back - more));
                    if (cost < best) (best, at) = (cost, (tx, top, tz));
                }
            return at;
        }

        static int WalkCells(float len) => Math.Max(1, (int)Math.Round(len / WalkCellM));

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
            Structures.WalkTwist(o.Variant, out float lean, out float twist);
            Rotate(o, x * s, (y + (lean + twist * z / (1f + Structures.WalkFan(o.Variant) * x)) * x) * s, z * s, out wx, out wy, out wz);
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
            if (hold < 0 && o.Variant < Structures.WalkRailAt) return o.Y;
            float foot = hold == Structures.WalkStrut ? WalkStrutFoot(o) : hold == Structures.WalkLegs ? WalkLegFoot(o) : float.NaN;
            return float.IsNaN(foot) ? o.Y - Structures.WalkPropM : foot;
        }
    }
}
