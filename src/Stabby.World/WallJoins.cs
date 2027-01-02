using System;
using System.Collections.Generic;

namespace Stabby.World
{
    readonly struct WallBox
    {
        public const float SetM = 0.04f, ShutM = 0.02f;
        public readonly float X0, Y0, Z0, Ux, Uz, Long, Rise, Deep, Lap;

        public WallBox(float x0, float y0, float z0, float x1, float y1, float z1, float deep, float lap)
        {
            float dx = x1 - x0, dz = z1 - z0;
            Long = (float)Math.Sqrt(dx * dx + dz * dz);
            (X0, Y0, Z0, Ux, Uz, Rise, Deep, Lap) = (x0, y0, z0, dx / Long, dz / Long, y1 - y0, deep, lap);
        }

        public float Top(float x, float z) => Y0 + Rise * Math.Clamp(Along(x, z) / Long, 0f, 1f);

        public WallBox Part(int k, int n)
        {
            var (at, to) = (At(Long * k / n, 0f), At(Long * (k + 1) / n, 0f));
            return new WallBox(at.x, Y0 + Rise * k / n, at.z, to.x, Y0 + Rise * (k + 1) / n, to.z, Deep, Lap);
        }

        float Along(float x, float z) => (x - X0) * Ux + (z - Z0) * Uz;

        float Ahead(float x, float z) => (z - Z0) * Ux - (x - X0) * Uz;

        (float x, float z) At(float u, float v) => (X0 + u * Ux - v * Uz, Z0 + u * Uz + v * Ux);

        public (float x, float z) Onto(float x, float z) => At(Math.Clamp(Along(x, z), 0f, Long), 0f);

        (float x, float z) Corner(int k, float set) => At((k & 2) == 0 ? 0f : Long + Lap, k == 1 || k == 2 ? -Deep : -set);

        (float x, float z) Near((float x, float z) p, float set) => At(Math.Clamp(Along(p.x, p.z), 0f, Long + Lap), Math.Clamp(Ahead(p.x, p.z), -Deep, -set));

        public float Reach(int end, in WallBox to)
        {
            for (int k = 0; k < 6; k++)
            {
                var (x, z) = At(end == 0 ? 0f : Long, k % 3 == 0 ? -SetM : -0.5f * (k % 3) * Deep);
                float way = end == 0 ? -1f : 1f, slack = k < 3 ? 0f : ShutM, from = 0f, until = float.MaxValue;
                Slab(to.Along(x, z), way * (Ux * to.Ux + Uz * to.Uz), -slack, to.Long + slack, ref from, ref until);
                Slab(to.Ahead(x, z), way * (Uz * to.Ux - Ux * to.Uz), -to.Deep, -SetM, ref from, ref until);
                if (from < until && (from > 0f || until > ShutM)) return Math.Min(from + ShutM, until);
            }
            return float.MaxValue;
        }

        public float Cross(int end, in WallBox to)
        {
            var (x, z) = At(end == 0 ? 0f : Long, 0f);
            float way = (end == 0 ? -1f : 1f) * (Uz * to.Ux - Ux * to.Uz);
            return Math.Abs(way) < 1e-4f ? float.MaxValue : -to.Ahead(x, z) / way;
        }

        public float Twice(in WallBox to, out float x, out float z)
        {
            float own = Beside(to, out x, out z), other = to.Beside(this, out float ox, out float oz);
            if (other <= own) return own;
            (x, z) = (ox, oz);
            return other;
        }

        float Beside(in WallBox to, out float x, out float z)
        {
            float from = Math.Max(0f, Along(to.X0, to.Z0)), until = Math.Min(Long, Along(to.X0 + to.Long * to.Ux, to.Z0 + to.Long * to.Uz));
            (x, z) = At(0.5f * (from + until), 0f);
            return Ux * to.Ux + Uz * to.Uz > ObjectField.WallAlike && Math.Abs(to.Ahead(x, z)) <= ObjectField.WallOverM && Math.Abs(Top(x, z) - to.Top(x, z)) <= ObjectField.WallPlainM ? until - from : 0f;
        }

        public bool Twin(in WallBox to)
        {
            const float least = ObjectField.WallLegM + ObjectField.WallNearM;
            int parts = Math.Max(1, (int)Math.Ceiling(Long / ObjectField.WallCellM));
            float on = 0f;
            for (int k = 0; k < parts && on <= least; k++) on = Part(k, parts).Twice(to, out _, out _) is var by && by > 0f ? on + by : 0f;
            return on > least || Twice(to, out _, out _) > least;
        }

        static void Slab(float at, float way, float lo, float hi, ref float from, ref float until)
        {
            if (Math.Abs(way) < 1e-4f)
            {
                if (at < lo || at > hi) until = -1f;
                return;
            }
            float a = (lo - at) / way, b = (hi - at) / way;
            from = Math.Max(from, Math.Min(a, b));
            until = Math.Min(until, Math.Max(a, b));
        }

        public static float Gap(in WallBox a, in WallBox b, float set, out (float x, float z) pa, out (float x, float z) pb)
        {
            float best = float.MaxValue;
            pa = pb = default;
            for (int k = 0; k < 4; k++)
            {
                var c = a.Corner(k, set);
                var n = b.Near(c, set);
                float d = Away(c, n);
                if (d < best) (best, pa, pb) = (d, c, n);
                c = b.Corner(k, set);
                n = a.Near(c, set);
                d = Away(c, n);
                if (d < best) (best, pa, pb) = (d, n, c);
            }
            for (int i = 0; i < 4 && best > 0f; i++)
                for (int j = 0; j < 4; j++)
                {
                    (float x, float z) p = a.Corner(i, set), q = a.Corner((i + 1) & 3, set), r = b.Corner(j, set), s = b.Corner((j + 1) & 3, set);
                    float rs = Turn(p, q, r), ss = Turn(p, q, s), ps = Turn(r, s, p), qs = Turn(r, s, q);
                    if (rs * ss >= 0f || ps * qs >= 0f) continue;
                    pa = pb = (p.x + (q.x - p.x) * ps / (ps - qs), p.z + (q.z - p.z) * ps / (ps - qs));
                    return 0f;
                }
            return best;

            static float Turn((float x, float z) a, (float x, float z) b, (float x, float z) c) => (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x);
        }

        static float Away((float x, float z) a, (float x, float z) b) => (float)Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z));
    }

    public sealed partial class ObjectField
    {
        const float JoinBinM = 1.5f, JoinEachM = 0.5f, JoinSlideM = 2f * WallBox.SetM - WallBox.ShutM, WallEndM = 2f * WallNearM;
        const int WallHalves = 5;

        sealed class WallSet
        {
            public readonly WallLine[] Parts = new WallLine[3];
            public int Run;

            public WallLine Main => Parts[0];
        }

        static WallBox BoxOf(WallLine r, float lap = 0f) => new WallBox(r.X0, r.Y0, r.Z0, r.X1, r.Y1, r.Z1, Structures.PadTooth(r.Style), lap);

        void JoinWalls(List<WallSet> sets)
        {
            var bins = new Dictionary<(int, int), List<(int set, int part)>>();
            var pairs = new SortedSet<(int, int, int, int)>();
            for (int i = 0; i < sets.Count; i++)
            {
                sets[i].Run = i;
                for (int k = 0; k < 3; k++)
                {
                    if (!(sets[i].Parts[k] is WallLine r)) continue;
                    int steps = Math.Max(1, (int)Math.Ceiling(r.Len / JoinEachM));
                    for (int c = 0; c <= steps; c++)
                    {
                        float x = r.X0 + (r.X1 - r.X0) * c / steps, z = r.Z0 + (r.Z1 - r.Z0) * c / steps, reach = 0.5f * (WorldChecks.WallWalkM + JoinEachM + EdgeRule.TinyM);
                        for (int bz = (int)Math.Floor((z - reach) / JoinBinM); bz <= (int)Math.Floor((z + reach) / JoinBinM); bz++)
                            for (int bx = (int)Math.Floor((x - reach) / JoinBinM); bx <= (int)Math.Floor((x + reach) / JoinBinM); bx++)
                            {
                                if (!bins.TryGetValue((bx, bz), out var l)) bins[(bx, bz)] = l = new List<(int, int)>();
                                if (l.Contains((i, k))) continue;
                                foreach (var (j, n) in l) if (j != i) pairs.Add((j, n, i, k));
                                l.Add((i, k));
                            }
                    }
                }
            }
            var (near, open) = (new List<(float gap, int i, int k, int j, int n, float x, float z)>(), new List<(float gap, int i, int k, int j, int n, float x, float z)>());
            foreach (var (i, k, j, n) in pairs)
            {
                var (a, b) = (BoxOf(sets[i].Parts[k]), BoxOf(sets[j].Parts[n]));
                float gap = WallBox.Gap(a, b, 0f, out var p, out var q);
                if (Touch(sets[i].Parts[k], sets[j].Parts[n])) Tie(i, j);
                else if (gap < WorldChecks.WallWalkM)
                {
                    near.Add((gap, i, k, j, n, 0.5f * (p.x + q.x), 0.5f * (p.z + q.z)));
                    if (Slot(a, b, gap, p, q)) open.Add(near[near.Count - 1]);
                }
            }
            near.Sort();
            Shut();
            foreach (var (i, k, j, n) in pairs)
                if (Run(i) != Run(j) && sets[i].Parts[k] is WallLine a && sets[j].Parts[n] is WallLine b && SlotBy(BoxOf(a, Structures.PadLap), BoxOf(b, Structures.PadLap), EdgeRule.TinyM - WallNearM, out float gap, out var p, out var q))
                    open.Add((gap, i, k, j, n, 0.5f * (p.x + q.x), 0.5f * (p.z + q.z)));
            Shut();
            foreach (var s in near) Tried(s);

            void Shut()
            {
                open.Sort();
                foreach (var o in open)
                {
                    bool shut = Tried(o);
                    for (int k = 0; k < near.Count && !shut; k++)
                    {
                        var s = near[k];
                        shut = Math.Abs(s.x - o.x) < WorldChecks.WallWalkM && Math.Abs(s.z - o.z) < WorldChecks.WallWalkM && (Run(s.i) == Run(o.i) && Run(s.j) == Run(o.j) || Run(s.i) == Run(o.j) && Run(s.j) == Run(o.i)) && Tried(s);
                    }
                    shut = shut || Apart(o.i, o.j);
                    for (float by = JoinSlideM; by <= EdgeRule.TinyM && !shut; by += JoinSlideM) shut = Back(o.i, o.j, o.x, o.z, by) || Back(o.j, o.i, o.x, o.z, by);
                }
                open.Clear();
            }

            bool Apart(int i, int j)
            {
                foreach (var a in sets[i].Parts)
                    foreach (var b in sets[j].Parts)
                        if (a != null && b != null && SlotBy(BoxOf(a, Structures.PadLap), BoxOf(b, Structures.PadLap), EdgeRule.TinyM, out _, out _, out _)) return false;
                return true;
            }

            bool Back(int i, int j, float x, float z, float by)
            {
                var s = sets[i];
                var main = s.Main;
                int end = (x - main.X0) * (x - main.X0) + (z - main.Z0) * (z - main.Z0) < (x - main.X1) * (x - main.X1) + (z - main.Z1) * (z - main.Z1) ? 0 : 1;
                var leg = s.Parts[end + 1];
                if (leg == null || main.Len - by < WallCellM) return false;
                (s.Parts[0], s.Parts[end + 1]) = Slid(main, leg, end, -by);
                bool keeps = Apart(i, j);
                foreach (var (a, k, b, n) in pairs)
                {
                    if (!keeps || a != i && b != i) continue;
                    var (own, to) = a == i ? (k, sets[b].Parts[n]) : (n, sets[a].Parts[k]);
                    keeps = own != 0 && own != end + 1 || !Touch(own == 0 ? main : leg, to) || Touch(s.Parts[own], to);
                }
                if (!keeps) (s.Parts[0], s.Parts[end + 1]) = (main, leg);
                return keeps;
            }

            bool Tried((float gap, int i, int k, int j, int n, float x, float z) s)
            {
                if (Run(s.i) == Run(s.j)) return true;
                if (!(sets[s.i].Parts[s.k] is WallLine a && sets[s.j].Parts[s.n] is WallLine b && Join(sets[s.i], s.k, a, sets[s.j], s.n, b))) return false;
                Tie(s.i, s.j);
                return true;
            }

            int Run(int i)
            {
                while (sets[i].Run != i) i = sets[i].Run;
                return i;
            }

            void Tie(int i, int j) => sets[Run(i)].Run = Run(j);
        }

        static bool Touch(WallLine a, WallLine b) => a != null && b != null && WallBox.Gap(BoxOf(a), BoxOf(b), WallBox.SetM, out _, out _) <= WallBox.ShutM;

        bool Slot(in WallBox a, in WallBox b, float gap, (float x, float z) p, (float x, float z) q)
        {
            float top = Math.Min(a.Top(p.x, p.z), b.Top(q.x, q.z));
            bool low = gap <= EdgeRule.TinyM;
            for (int k = 1; k <= 3 && !low; k++)
            {
                float x = p.x + 0.25f * k * (q.x - p.x), z = p.z + 0.25f * k * (q.z - p.z);
                low = top - EdgeGround(x, z) > EdgeRule.TinyM - WallNearM;
            }
            return low;
        }

        bool SlotBy(in WallBox a, in WallBox b, float than, out float gap, out (float x, float z) p, out (float x, float z) q)
        {
            (gap, p, q) = (WorldChecks.WallWalkM, default, default);
            int parts = Math.Max(1, (int)Math.Ceiling(a.Long / JoinEachM)), others = Math.Max(1, (int)Math.Ceiling(b.Long / JoinEachM));
            for (int i = 0; i < parts; i++)
            {
                var one = a.Part(i, parts);
                if (WallBox.Gap(one, b, 0f, out _, out _) >= gap) continue;
                for (int j = 0; j < others; j++)
                {
                    var two = b.Part(j, others);
                    float by = WallBox.Gap(one, two, 0f, out var at, out var to);
                    if (by < gap && SlotDeep(one, two, at, to) > than) (gap, p, q) = (by, at, to);
                }
            }
            return gap < WorldChecks.WallWalkM;
        }

        float SlotDeep(in WallBox a, in WallBox b, (float x, float z) p, (float x, float z) q)
        {
            float most = float.MinValue;
            for (int k = 1; k <= 3; k++) most = Math.Max(most, EdgeGround(p.x + 0.25f * k * (q.x - p.x), p.z + 0.25f * k * (q.z - p.z)));
            return Math.Min(a.Top(p.x, p.z), b.Top(q.x, q.z)) - most;
        }

        static (WallLine main, WallLine leg) Slid(WallLine main, WallLine leg, int end, float by)
        {
            var (to, moved) = (main.Span(0f, 1f, main.End0, main.End1), leg.Span(0f, 1f, leg.End0, leg.End1));
            to.Move(end, by);
            float dx = end == 0 ? to.X0 - main.X0 : to.X1 - main.X1, dy = end == 0 ? to.Y0 - main.Y0 : to.Y1 - main.Y1, dz = end == 0 ? to.Z0 - main.Z0 : to.Z1 - main.Z1;
            (moved.X0, moved.Y0, moved.Z0, moved.X1, moved.Y1, moved.Z1) = (leg.X0 + dx, leg.Y0 + dy, leg.Z0 + dz, leg.X1 + dx, leg.Y1 + dy, leg.Z1 + dz);
            return (to, moved);
        }

        sealed class WallTip
        {
            public WallLine Line;
            public int End;
            public float Spent;
            public bool High;
            public Action<float> Move;
            public Action<WallLine> Bend;
        }

        List<WallTip> Tips(WallSet s, int part, bool high)
        {
            var tips = new List<WallTip>();
            for (int end = 0; end < 2; end++)
            {
                if (part > 0 && part != end + 1) continue;
                var main = s.Main;
                var leg = s.Parts[end + 1];
                int e = end;
                if (leg == null)
                {
                    tips.Add(new WallTip { Line = main, End = e, High = high, Move = by => main.Move(e, by), Bend = to => s.Parts[0] = to });
                    continue;
                }
                tips.Add(new WallTip { Line = leg, End = e, High = high, Move = by => leg.Move(e, by) });
                var whole = main.Span(0f, 1f, main.End0, main.End1);
                if (end == 1) whole.Move(1, Structures.PadTooth(main.Style) - WallNearM);
                tips.Add(new WallTip { Line = whole, End = e, High = high, Move = by =>
                {
                    whole.Move(e, by);
                    (s.Parts[0], s.Parts[e + 1]) = (whole, null);
                }, Bend = to => (s.Parts[0], s.Parts[e + 1]) = (to, null) });
                for (float slide = JoinSlideM; slide <= WallStretchM && Runs(main, end, slide, slide - JoinSlideM); slide += JoinSlideM)
                {
                    var (longer, moved) = Slid(main, leg, end, slide);
                    tips.Add(new WallTip { Line = moved, End = e, Spent = slide, High = high, Move = by =>
                    {
                        moved.Move(e, by);
                        (s.Parts[0], s.Parts[e + 1]) = (longer, moved);
                    } });
                }
            }
            return tips;
        }

        bool Join(WallSet i, int k, WallLine a, WallSet j, int n, WallLine b)
        {
            float least = float.MaxValue, ya = Math.Max(a.Y0, a.Y1), yb = Math.Max(b.Y0, b.Y1);
            Action run = null;
            var (ours, others) = (Tips(i, k, ya > yb + WallPlainM), Tips(j, n, yb > ya + WallPlainM));
            foreach (var t in ours) Meets(t, j);
            foreach (var t in others) Meets(t, i);
            foreach (var t in ours)
                foreach (var o in others)
                {
                    if (t.Spent + o.Spent > 0f) continue;
                    Crosses(t, o);
                    Crosses(o, t);
                }
            run?.Invoke();
            return run != null;

            void Meets(WallTip t, WallSet to)
            {
                float by = float.MaxValue;
                foreach (var p in to.Parts) if (p != null) by = t.Spent > 0f && Touch(t.Line, p) ? 0f : Math.Min(by, BoxOf(t.Line).Reach(t.End, BoxOf(p)));
                Take(t, by, null, 0f);
                foreach (var p in to.Parts) if (p != null && t.Bend != null) Bends(t, p);
            }

            void Bends(WallTip t, WallLine to)
            {
                var (r, (ux, uz), (vx, vz)) = (t.Line.Span(0f, 1f, t.Line.End0, t.Line.End1), Way(t.Line), Way(to));
                float ex = t.End == 0 ? r.X0 : r.X1, ez = t.End == 0 ? r.Z0 : r.Z1;
                var (x, z) = BoxOf(to).Onto(ex, ez);
                float by = (float)Math.Sqrt((x - ex) * (x - ex) + (z - ez) * (z - ez)), cost = by + (t.High ? WallStretchM : 0f);
                if (t.End == 0) (r.X0, r.Y0, r.Z0) = (x, Along(t.Line, x, z), z);
                else (r.X1, r.Y1, r.Z1) = (x, Along(t.Line, x, z), z);
                if (by > WallOverM || cost >= least || ux * vx + uz * vz <= WallAlike || r.Len < WallCellM || !Touch(r, to) || !Beds(r)) return;
                least = cost;
                run = () => t.Bend(r);
            }

            void Crosses(WallTip t, WallTip first)
            {
                float on = BoxOf(first.Line).Cross(first.End, BoxOf(t.Line));
                for (int side = 0; side < 2; side++, on += Structures.PadTooth(t.Line.Style))
                {
                    if (!(on > 0f && on <= WallStretchM)) continue;
                    var ahead = first.Line.Span(0f, 1f, first.Line.End0, first.Line.End1);
                    ahead.Move(first.End, on);
                    Take(t, BoxOf(t.Line).Reach(t.End, BoxOf(ahead)), first, on);
                }
            }

            void Take(WallTip t, float by, WallTip first, float on)
            {
                float cost = by + on + t.Spent + (t.High || first != null ? WallStretchM : 0f);
                if (by > WallStretchM || cost >= least || !Runs(t.Line, t.End, by) || t.Spent > 0f && !Beds(t.Line) || first != null && !Runs(first.Line, first.End, on)) return;
                least = cost;
                run = () =>
                {
                    first?.Move(on);
                    t.Move(by);
                };
            }
        }

        bool Beds(WallLine r) => !WallClear(edgePads[r.Pad], r.S, r.X0, r.Z0, r.X1, r.Z1) && !WallBanked(edgePads[r.Pad], r.S, r.X0, r.Z0, r.X1, r.Z1);

        bool Backs(WallLine r, int end, float by, float from = 0f, float spare = 0f)
        {
            if (by <= from) return true;
            (float dx, float dz) = Way(r);
            if (end == 0) (dx, dz) = (-dx, -dz);
            float x = end == 0 ? r.X0 : r.X1, y = end == 0 ? r.Y0 : r.Y1, z = end == 0 ? r.Z0 : r.Z1, climb = (end == 0 ? r.Y0 - r.Y1 : r.Y1 - r.Y0) / r.Len;
            int cells = (int)Math.Ceiling((by - from) / WallNearM);
            float beside = WorldChecks.WallBehindM[2f * r.S.Reach + FeatureEdit.PadSteepM - EdgeSetM >= WorldChecks.WallBehindM[1] ? 1 : 0];
            foreach (float deep in WorldChecks.WallBehindM)
            {
                float was = from - WallEndM;
                bool held = Own(was, deep, out _);
                for (int k = 0; k <= cells; k++)
                {
                    float on = from - WallEndM + (by - from) * k / cells;
                    bool own = Own(on, deep, out float bed);
                    if (own != held)
                    {
                        float at = Edge(own ? on : was, own ? was : on, deep);
                        Own(at, deep, out float last);
                        if (Low(at, deep, last)) return false;
                    }
                    if (own ? Low(on, deep, bed) : by > EdgeRule.TinyM && on > 0f && deep == beside && Low(on, deep, float.MaxValue)) return false;
                    (was, held) = (on, own);
                }
            }
            return true;

            bool Own(float on, float deep, out float bed)
            {
                float px = x + on * dx - deep * r.S.Ox, pz = z + on * dz - deep * r.S.Oz;
                return edgePads[r.Pad].PadGap(px, pz, out bed) <= FeatureEdit.PadSteepM && (px - r.S.Cx) * r.S.Ox + (pz - r.S.Cz) * r.S.Oz >= -r.S.Reach;
            }

            float Edge(float inside, float outside, float deep)
            {
                for (int k = 0; k < WallHalves; k++)
                {
                    float mid = 0.5f * (inside + outside);
                    if (Own(mid, deep, out _)) inside = mid;
                    else outside = mid;
                }
                return inside;
            }

            bool Low(float on, float deep, float bed) => Math.Min(bed, y + on * climb) - EdgeGround(x + on * dx - deep * r.S.Ox, z + on * dz - deep * r.S.Oz) > EdgeRule.RockShowM - spare;
        }

        bool Runs(WallLine r, int end, float by, float from = 0f)
        {
            if (by > (end == 0 ? r.Room0 : r.Room1)) return false;
            if (by <= JoinSlideM) return Backs(r, end, by, from);
            (float dx, float dz) = Way(r);
            if (end == 0) (dx, dz) = (-dx, -dz);
            float x = end == 0 ? r.X0 : r.X1, z = end == 0 ? r.Z0 : r.Z1;
            for (int k = 1; k <= 2; k++)
                if (EdgeCrossed(edgePads[r.Pad], x + 0.5f * k * by * dx + WallNearM * r.S.Ox, z + 0.5f * k * by * dz + WallNearM * r.S.Oz, 0f)) return false;
            return !WallClear(edgePads[r.Pad], r.S, x, z, x + by * dx, z + by * dz) && !WallBanked(edgePads[r.Pad], r.S, x, z, x + by * dx, z + by * dz) && Backs(r, end, by, from);
        }
    }
}
