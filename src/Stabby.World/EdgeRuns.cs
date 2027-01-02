using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float WallFrontM = EdgeSetM + PadWallProbeM, WallRestM = 0.3f, WallLeastM = 0.45f;
        public const float WallNearM = 0.05f, WallBankM = 0.15f, WallInM = 0.15f;
        internal const float WallLegM = 0.25f, WallCellM = 0.25f, WallPlainM = 0.14f, WallOverM = 0.2f, WallAlike = 0.95f;
        const float WallIdleM = 1.5f, WallMeetM = 1.2f, WallStretchM = 1f, WallStraight = 0.14f, WallAsideM = 0.7f, WallJogM = 0.05f, WallSpareM = 0.002f, WallBack = -0.35f, WallLevelM = 0.08f, WallBend = 0.03f, WallClimbM = 3f, WallEarM = 0.3f, WallKink = 0.3f, WallRunM = 2f, WallPullM = 0.4f, WallBareM = 0.25f, WallNubM = 0.6f, WallLoneM = 1.2f, WallBackM = 0.3f, WallSinkM = 0.19f;
        const int EndFree = 0, EndDoor = 1, EndStep = 2, EndShut = 3, EndOver = 4;

        const float WallUnitM = 0.05f, WallFit = 0.05f;
        const int WallLong = 30;

        static readonly int[] WallUnits = { WallLong, 20, 10, 6, 5 };
        static readonly int[][] WallCuts = WallCutsOf();

        static int[][] WallCutsOf()
        {
            var cuts = new int[2 * WallLong][];
            cuts[0] = Array.Empty<int>();
            for (int n = 1; n < cuts.Length; n++)
                foreach (int u in WallUnits)
                {
                    if (u > n || cuts[n - u] == null || cuts[n] != null && cuts[n].Length <= cuts[n - u].Length + 1) continue;
                    cuts[n] = new int[cuts[n - u].Length + 1];
                    cuts[n][0] = u;
                    cuts[n - u].CopyTo(cuts[n], 1);
                }
            return cuts;
        }

        static int WallUnitsOf(float units)
        {
            int best = 0;
            float least = float.MaxValue;
            for (int n = Math.Max(5, (int)(units * (1f - WallFit)) - 2); n <= Math.Max(6f, units * (1f + WallFit) + 2f); n++)
            {
                int longs = Math.Max(0, n / WallLong - 1);
                var cuts = WallCuts[n - longs * WallLong];
                float off = Math.Abs(n - units) / units, cost = cuts == null ? float.MaxValue : off > WallFit ? 100f + off : longs + cuts.Length + off;
                if (cost < least) (best, least) = (n, cost);
            }
            return best;
        }

        sealed class WallLine
        {
            public int Pad, Style;
            public bool Low;
            public PadSide S;
            public float X0, Y0, Z0, X1, Y1, Z1;
            public int End0, End1;
            public float Leg0 = WallLegM, Leg1 = WallLegM, Jog0 = WallLegM, Jog1 = WallLegM, Room0 = WallRunM, Room1 = WallRunM;

            public float Len => (float)Math.Sqrt((X1 - X0) * (X1 - X0) + (Z1 - Z0) * (Z1 - Z0));

            public void Move(int end, float by)
            {
                float k = by / Len, x = k * (X1 - X0), y = k * (Y1 - Y0), z = k * (Z1 - Z0);
                if (end == 0) (X0, Y0, Z0) = (X0 - x, Y0 - y, Z0 - z);
                else (X1, Y1, Z1) = (X1 + x, Y1 + y, Z1 + z);
            }

            public void Shut(int end)
            {
                if (end == 0) End0 = EndShut;
                else End1 = EndShut;
            }

            public WallLine Span(float a, float b, int end0, int end1)
            {
                var r = (WallLine)MemberwiseClone();
                (r.X0, r.Y0, r.Z0, r.End0) = (X0 + (X1 - X0) * a, Y0 + (Y1 - Y0) * a, Z0 + (Z1 - Z0) * a, end0);
                (r.X1, r.Y1, r.Z1, r.End1) = (X0 + (X1 - X0) * b, Y0 + (Y1 - Y0) * b, Z0 + (Z1 - Z0) * b, end1);
                return r;
            }
        }

        struct EdgeMeet
        {
            public int A, B;
            public float X, Z, Away, Turn, Aside;
            public int Butt, Stub, Abut;
        }

        public static float WallWidth(in ObjectInstance o) => Structures.PadWide(o.Variant) * o.Size;

        public bool WallRests(float x, float z, float dx, float dz, float y) => EdgeGround(x + WallRestM * dx, z + WallRestM * dz) >= y;

        public bool WallBarred(int pad, float x, float z, float dx, float dz, float ox, float oz, float deep, float clear = 0f)
        {
            for (int k = 0; k <= 4; k++) if (EdgeCrossed(edgePads[pad], x + 0.05f * dx - 0.25f * k * deep * ox, z + 0.05f * dz - 0.25f * k * deep * oz, clear)) return true;
            return false;
        }

        public bool WallBanked(FeatureEdit e, in PadSide s, float x0, float z0, float x1, float z1)
        {
            if (!s.Fill) return false;
            e.Kind = FeatureEdit.Add;
            for (int k = 0; k <= 2; k++)
            {
                float t = 0.1f + 0.4f * k, x = x0 + t * (x1 - x0) + WallNearM * s.Ox, z = z0 + t * (z1 - z0) + WallNearM * s.Oz;
                if (e.Lay(x, z, float.MinValue) > EdgeGround(x + FeatureEdit.PadSteepM * s.Ox, z + FeatureEdit.PadSteepM * s.Oz) + WallBankM) return true;
            }
            return false;
        }

        public bool WallFronts(in FeatureEdit e, in PadSide s, float x, float y, float z)
        {
            float t = (x - s.Cx) * s.Tx + (z - s.Cz) * s.Tz, top = s.Top(e, x, z), back = s.Reach + e.PadFaceRun;
            return y > top + WallBankM && EdgeGround(s.X(back, t), s.Z(back, t)) - top > EdgeRule.WorkM;
        }

        public bool EdgeOpen(in FeatureEdit e, int q, in PadSide s, float foot, float t, float top)
        {
            for (int k = -2; k <= 2; k++)
            {
                float u = t + 0.5f * k * EdgeStepM, x = s.X(foot, u), z = s.Z(foot, u);
                if (Math.Abs(k) < 2 && EdgeCovered(q, x, z, top) || EdgeCrossed(e, x, z, EdgeGapM + 0.1f) || BedGap(e, s, u - 0.5f * EdgeStepM, u + 0.5f * EdgeStepM, EdgeBackM) > EdgeRule.TinyM) return true;
            }
            return false;
        }

        public bool WallClear(in FeatureEdit e, in PadSide s, float x0, float z0, float x1, float z1)
        {
            float t0 = (x0 - s.Cx) * s.Tx + (z0 - s.Cz) * s.Tz, t1 = (x1 - s.Cx) * s.Tx + (z1 - s.Cz) * s.Tz, off = (0.5f * (x0 + x1) - s.Cx) * s.Ox + (0.5f * (z0 + z1) - s.Cz) * s.Oz;
            return BedGap(e, s, Math.Min(t0, t1), Math.Max(t0, t1), s.Reach + EdgeSetM - off) > EdgeRule.TinyM + WallNearM;
        }

        void EdgeRunsOf(FeatureEdit e, int q, PadSide s, float a, float b, int endA, int endB, List<(float a, float b)> gaps, bool around, List<WallLine> runs)
        {
            for (int end = 0; end < 2; end++)
            {
                float mark = end == 0 ? s.Lo + RunOutWallM : s.Hi - RunOutWallM;
                if (mark - a < RunOutEdgeM || b - mark < RunOutEdgeM || !RunsOutAt(e, s, end == 1)) continue;
                EdgeRunsOf(e, q, s, a, mark, endA, EndFree, gaps, around, runs);
                EdgeRunsOf(e, q, s, mark, b, EndFree, endB, gaps, around, runs);
                return;
            }
            float foot = s.Reach + FeatureEdit.PadSteepM, fall = Math.Max(RunOutFall(e, s, 0.5f * (a + b)), around && (Decked(a, WalkLeanWide) || Decked(0.5f * (a + b), WalkLeanWide) || Decked(b, WalkLeanWide)) ? WalkUnderM : 0f);
            int cells = Math.Max(1, (int)Math.Ceiling((b - a) / WallCellM)), from = -1, last = -1;
            float cell = (b - a) / cells;
            for (int i = 0; i <= cells; i++)
            {
                float t = a + i * cell;
                bool bed = i < cells && !(around && Decked(t + 0.5f * cell, WalkHalfM)) && BedGap(e, s, t, t + cell, EdgeBackM) <= EdgeRule.TinyM, holds = bed && Holds(s, foot, t, t + cell, Math.Max(s.Line(e, t), s.Line(e, t + cell)) - fall);
                if (from >= 0 && (!bed || !holds && ((i - last) * cell > WallIdleM || Level(t + 0.5f * cell))))
                {
                    Add(from, last + 1);
                    from = -1;
                }
                if (!holds) continue;
                if (from < 0) from = i;
                last = i;
            }

            bool Level(float t) => PadLevel(q, s.X(foot + PadWallProbeM, t), s.Z(foot + PadWallProbeM, t), s.Line(e, t) - fall - EdgeRule.TinyM);

            bool Decked(float t, float r) => WalkWithin(s.X(foot - EdgeSetM, t), s.Z(foot - EdgeSetM, t), r, false);

            bool Crossed(float t) => EdgeCrossed(e, s.X(foot - EdgeSetM, t), s.Z(foot - EdgeSetM, t), 0f);

            void Add(int i, int j)
            {
                float ta = a + i * cell, tb = a + j * cell, line = foot - EdgeSetM;
                if (tb - ta < (e.PadSeam ? WallCellM : WallLeastM)) return;
                int ea = i == 0 ? endA : EndFree, eb = j == cells ? endB : EndFree;
                if (ea == EndFree && Crossed(ta - WallNearM)) ta += WallNearM;
                if (eb == EndFree && Crossed(tb + WallNearM)) tb -= WallNearM;
                float ra = WallRunM, rb = WallRunM;
                foreach (var (from, to) in gaps)
                {
                    if (to <= ta + WallCellM) ra = Math.Min(ra, Math.Max(0f, ta - to));
                    if (from >= tb - WallCellM) rb = Math.Min(rb, Math.Max(0f, from - tb));
                }
                if (s.Oz * s.Tx - s.Ox * s.Tz < 0f) (ta, tb, ea, eb, ra, rb) = (tb, ta, eb, ea, rb, ra);
                runs.Add(new WallLine
                {
                    Pad = q, Style = Math.Max(0, Math.Min(Structures.Styles - 1, e.PadStyle)), S = s, End0 = ea, End1 = eb, Room0 = ra, Room1 = rb,
                    X0 = s.X(line, ta), Y0 = s.Line(e, ta) - fall, Z0 = s.Z(line, ta), X1 = s.X(line, tb), Y1 = s.Line(e, tb) - fall, Z1 = s.Z(line, tb),
                });
            }
        }

        bool WallBacked(in PadSide s, float x, float y, float z) => WallSag(s, x, y, z) <= 0f;

        float WallSag(in PadSide s, float x, float y, float z, bool worn = false)
        {
            float low = y;
            for (int k = 1; k <= 3; k++)
            {
                float px = x - k * WallBackM * s.Ox, pz = z - k * WallBackM * s.Oz;
                low = Math.Min(low, EdgeGround(px, pz) - (worn ? Worn(px, pz) : 0f));
            }
            return Math.Max(0f, y - low - EdgeRule.RockShowM);
        }

        bool WallBedded(in FeatureEdit e, in PadSide s, float x, float y, float z, bool low) => low ? WallBacked(s, x, y + WallNearM, z) : WallBacked(s, x, y, z) || Math.Max(y, s.Top(e, x, z)) - EdgeGround(x + WallFrontM * s.Ox, z + WallFrontM * s.Oz) > EdgeRule.WorkM - WallNearM;

        bool Finish(WallLine r, int end)
        {
            int kind = end == 0 ? r.End0 : r.End1;
            if (kind == EndShut || kind == EndOver) return true;
            (float dx, float dz) = Way(r);
            if (end == 0) (dx, dz) = (-dx, -dz);
            float x = end == 0 ? r.X0 : r.X1, z = end == 0 ? r.Z0 : r.Z1, y = end == 0 ? r.Y0 : r.Y1, climb = (end == 0 ? r.Y0 - r.Y1 : r.Y1 - r.Y0) / r.Len, deep = (end == 0 ? r.Leg0 : r.Leg1) + Structures.PadTooth(r.Style), room = Math.Min(WallRunM, end == 0 ? r.Room0 : r.Room1);
            if (kind == EndFree && WallBarred(r.Pad, x, z, dx, dz, r.S.Ox, r.S.Oz, deep, WallSpareM) && !WallBarred(r.Pad, x, z, dx, dz, r.S.Ox, r.S.Oz, deep))
            {
                deep -= WallNearM;
                if (end == 0) r.Leg0 -= WallNearM;
                else r.Leg1 -= WallNearM;
            }
            for (float by = 0f; kind == EndFree && by <= room; by += 0.25f * WallCellM)
            {
                if (EdgeCrossed(edgePads[r.Pad], x + by * dx + 0.05f * r.S.Ox, z + by * dz + 0.05f * r.S.Oz, 0f)) break;
                if (by > 0f && y + by * climb - EdgeGround(x + by * dx - EdgeSetM * r.S.Ox, z + by * dz - EdgeSetM * r.S.Oz) > EdgeRule.TinyM || !Backs(r, end, by)) break;
                if (by > 0f && !r.S.Fill && !WallBedded(edgePads[r.Pad], r.S, x + by * dx, y + by * climb, z + by * dz, r.Low)) break;
                if (by > 0f && WallFronts(edgePads[r.Pad], r.S, x + by * dx, y + by * climb, z + by * dz)) break;
                if (!WallRests(x + by * dx, z + by * dz, dx, dz, y + by * climb - WallSinkM)) continue;
                r.Move(end, by);
                if (end == 0) r.Room0 -= by;
                else r.Room1 -= by;
                r.Shut(end);
                return true;
            }
            var beside = Beside(r, dx, dz);
            float onto = beside.Reach + FeatureEdit.PadSteepM - EdgeSetM - (x - beside.Cx) * beside.Ox - (z - beside.Cz) * beside.Oz;
            if (beside.Fill && onto > 0f && onto <= WallPullM + EdgeSetM && Legs(-onto)) return true;
            if (kind == EndFree && !Backed(0f))
                for (float by = 0.25f * WallCellM; by <= WallPullM && !(by > WallBareM && Drops(by)); by += 0.25f * WallCellM) if (Backed(by) && Legs(by)) return true;
            for (float by = 0f; by <= (kind == EndStep ? 0.5f * WallCellM : WallPullM) && !(by > WallBareM && Drops(by)); by += 0.25f * WallCellM)
            {
                if (Legs(by)) return true;
                if (by < 0.5f * WallCellM && !Kept() || kind != EndFree || !WallBarred(r.Pad, x, z, dx, dz, r.S.Ox, r.S.Oz, deep)) continue;
                r.Shut(end);
                return true;
            }
            r.Shut(end);
            return false;

            bool Kept() => Drops(0.5f * WallCellM, 0f) && !EdgeCrossed(edgePads[r.Pad], x + WallNearM * dx, z + WallNearM * dz, 0f);

            bool Drops(float by, float over = WallBankM)
            {
                var e = edgePads[r.Pad];
                float foot = r.S.Reach + FeatureEdit.PadSteepM, probe = foot + PadWallProbeM, t0 = (x - r.S.Cx) * r.S.Tx + (z - r.S.Cz) * r.S.Tz, way = dx * r.S.Tx + dz * r.S.Tz;
                for (int k = 0; k <= 2; k++)
                {
                    float t = t0 - 0.5f * k * by * way, px = r.S.X(probe, t), pz = r.S.Z(probe, t), top = r.S.Top(e, px, pz);
                    if (top - EdgeGround(px, pz) > EdgeRule.WorkM + over && !EdgeOpen(e, r.Pad, r.S, foot, t, top)) return true;
                }
                return false;
            }

            bool Backed(float by)
            {
                for (float on = by + WallNearM; on < by + EdgeRule.TinyM + 0.5f * WallNearM; on += WallNearM)
                    if (!WallBacked(r.S, x - on * dx, y - by * climb + WallNearM, z - on * dz)) return false;
                var near = r.Span(0f, 1f, r.End0, r.End1);
                near.Move(end, -by);
                var leg = Leg(near, end);
                return leg == null || Backs(leg, 1, 0f, Math.Min(-WallNearM, 2f * WallEndM - leg.Len), WallNearM);
            }

            bool Legs(float by)
            {
                float ex = x - by * dx, ez = z - by * dz, from = end == 0 ? Structures.PadTooth(r.Style) : 0f, to = from + (end == 0 ? r.Leg0 : r.Leg1);
                if (r.Len - by < WallCellM || WallBarred(r.Pad, ex, ez, dx, dz, r.S.Ox, r.S.Oz, deep, WallSpareM) || !WallRests(ex - deep * r.S.Ox - WallInM * dx, ez - deep * r.S.Oz - WallInM * dz, -r.S.Ox, -r.S.Oz, y - by * climb - WallSinkM)) return false;
                if (WallBanked(edgePads[r.Pad], beside, ex, ez, ex - deep * r.S.Ox, ez - deep * r.S.Oz) || WallBanked(edgePads[r.Pad], beside, ex - from * r.S.Ox, ez - from * r.S.Oz, ex - to * r.S.Ox, ez - to * r.S.Oz) || WallClear(edgePads[r.Pad], beside, ex, ez, ex - deep * r.S.Ox, ez - deep * r.S.Oz)) return false;
                r.Move(end, -by);
                return true;
            }
        }

        static List<WallLine> WallOnce(List<WallLine> runs, bool met)
        {
            var order = new int[runs.Count];
            var lens = new float[runs.Count];
            for (int i = 0; i < order.Length; i++) (order[i], lens[i]) = (i, runs[i].Len);
            Array.Sort(order, (a, b) => runs[a].Low != runs[b].Low ? runs[a].Low.CompareTo(runs[b].Low) : lens[a] != lens[b] ? lens[b].CompareTo(lens[a]) : a.CompareTo(b));
            var laid = new Dictionary<(int, int), List<WallLine>>();
            var twins = new Dictionary<WallLine, bool>();
            var once = new List<WallLine>();
            foreach (int i in order)
            {
                var r = runs[i];
                twins.Clear();
                int cells = Math.Max(1, (int)Math.Ceiling(lens[i] / WallCellM)), from = -1, first = once.Count;
                for (int c = 0; c <= cells; c++)
                {
                    bool bare = c < cells && !Over(r, (c + 0.5f) / cells);
                    if (bare && from < 0) from = c;
                    if (bare || from < 0) continue;
                    if ((c - from) * lens[i] / cells >= (met ? Math.Min(WallCellM, lens[i]) : WallCellM)) once.Add(r.Span((float)from / cells, (float)c / cells, from == 0 ? r.End0 : EndOver, c == cells ? r.End1 : EndOver));
                    from = -1;
                }
                for (int k = first; k < once.Count; k++)
                {
                    var o = once[k];
                    int steps = Math.Max(1, (int)Math.Ceiling(o.Len / WallMeetM));
                    (int, int) was = (int.MinValue, 0);
                    for (int c = 0; c <= steps; c++)
                    {
                        var at = (WallBin(o.X0 + (o.X1 - o.X0) * c / steps), WallBin(o.Z0 + (o.Z1 - o.Z0) * c / steps));
                        if (at == was) continue;
                        if (!laid.TryGetValue(at, out var l)) laid[at] = l = new List<WallLine>();
                        l.Add(o);
                        was = at;
                    }
                }
            }
            return once;

            bool Over(WallLine r, float t)
            {
                float x = r.X0 + (r.X1 - r.X0) * t, y = r.Y0 + (r.Y1 - r.Y0) * t, z = r.Z0 + (r.Z1 - r.Z0) * t;
                (float rx, float rz) = Way(r);
                for (int bz = WallBin(z) - 1; bz <= WallBin(z) + 1; bz++)
                    for (int bx = WallBin(x) - 1; bx <= WallBin(x) + 1; bx++)
                    {
                        if (!laid.TryGetValue((bx, bz), out var l)) continue;
                        foreach (var o in l)
                        {
                            if (met && !Twin(o)) continue;
                            (float ox, float oz) = Way(o);
                            float dx = x - o.X0, dz = z - o.Z0, along = dx * ox + dz * oz;
                            if (rx * ox + rz * oz > WallAlike && along >= 0f && along <= o.Len && Math.Abs(dx * oz - dz * ox) <= WallOverM && Along(o, x, z) >= y - WallPlainM) return true;
                        }
                    }
                return false;

                bool Twin(WallLine o)
                {
                    if (!twins.TryGetValue(o, out bool twin)) twins[o] = twin = BoxOf(r).Twin(BoxOf(o));
                    return twin;
                }
            }
        }

        List<EdgeMeet> WallMeets(List<WallLine> runs, out HashSet<int> spare)
        {
            spare = new HashSet<int>();
            var starts = new Dictionary<(int, int), List<int>>();
            for (int i = 0; i < runs.Count; i++)
            {
                if (runs[i].End0 != EndFree && runs[i].End0 != EndOver) continue;
                var at = (WallBin(runs[i].X0), WallBin(runs[i].Z0));
                if (!starts.TryGetValue(at, out var l)) starts[at] = l = new List<int>();
                l.Add(i);
            }
            var all = new List<EdgeMeet>();
            for (int i = 0; i < runs.Count; i++)
            {
                if (runs[i].End1 != EndFree && runs[i].End1 != EndOver) continue;
                int bx = WallBin(runs[i].X1), bz = WallBin(runs[i].Z1);
                for (int z = bz - 1; z <= bz + 1; z++)
                    for (int x = bx - 1; x <= bx + 1; x++)
                        if (starts.TryGetValue((x, z), out var l))
                            foreach (int j in l) if (j != i && Meet(runs[i], runs[j], i, j, out var m)) all.Add(m);
            }
            all.Sort((a, b) => a.Away != b.Away ? a.Away.CompareTo(b.Away) : a.A != b.A ? a.A.CompareTo(b.A) : a.B.CompareTo(b.B));
            var kept = new List<EdgeMeet>();
            var ends = new HashSet<int>();
            foreach (var m in all)
            {
                if (m.Stub != 1 && ends.Contains(2 * m.A + 1) || m.Stub != 2 && ends.Contains(2 * m.B)) continue;
                if (m.Stub != 1) ends.Add(2 * m.A + 1);
                if (m.Stub != 2) ends.Add(2 * m.B);
                kept.Add(m);
            }
            var next = new Dictionary<int, int>();
            foreach (var m in kept) if (m.Stub == 0) next[m.A] = m.B;
            var level = new Dictionary<(int, int), bool>();
            foreach (var m in all) level[(m.A, m.B)] = m.Turn == 0f && m.Aside == 0f && Math.Abs(runs[m.A].Y1 - runs[m.B].Y0) <= WallPlainM;
            foreach (var ((a, b), one) in level)
                if (edgePads[runs[b].Pad].PadSeam && next.TryGetValue(a, out int c) && level.TryGetValue((b, c), out bool two) && (one || two) && !ends.Contains(2 * b) && !ends.Contains(2 * b + 1)) spare.Add(b);
            foreach (var m in all)
            {
                bool a = ends.Contains(2 * m.A + 1), b = ends.Contains(2 * m.B);
                float over = runs[m.A].Y1 - runs[m.B].Y0, gx = runs[m.B].X0 - runs[m.A].X1, gz = runs[m.B].Z0 - runs[m.A].Z1;
                if (a == b || m.Turn != 0f || m.Aside != 0f || gx * gx + gz * gz > WallLegM * WallLegM || (a ? -over : over) > WallPlainM || spare.Contains(m.A) || spare.Contains(m.B)) continue;
                ends.Add(a ? 2 * m.B : 2 * m.A + 1);
                kept.Add(new EdgeMeet { A = m.A, B = m.B, Abut = a ? 2 : 1 });
            }
            return kept;
        }

        static int WallBin(float v) => (int)Math.Floor(v / WallMeetM);

        bool Meet(WallLine a, WallLine b, int i, int j, out EdgeMeet m)
        {
            m = default;
            float gx = b.X0 - a.X1, gz = b.Z0 - a.Z1, away = gx * gx + gz * gz;
            if (away > WallMeetM * WallMeetM || Math.Abs(b.Y0 - a.Y1) > WallClimbM) return false;
            float la = a.Len, lb = b.Len, ax = (a.X1 - a.X0) / la, az = (a.Z1 - a.Z0) / la, bx = (b.X1 - b.X0) / lb, bz = (b.Z1 - b.Z0) / lb;
            float turn = ax * bz - az * bx, cos = ax * bx + az * bz, u, v;
            if (cos < WallBack && turn < 0f) return false;
            float gap = gx * ax + gz * az;
            bool straight = Math.Abs(turn) < WallStraight || Math.Abs(turn) < WallKink && Math.Max((gx * bz - gz * bx) / turn, (ax * gz - az * gx) / turn) > WallStretchM;
            if (straight)
            {
                if (cos < 0f || Math.Abs(gx * az - gz * ax) > WallAsideM) return false;
                u = v = 0.5f * gap;
                if (gap > 0f && Math.Abs(b.Y0 - a.Y1) > WallPlainM) (u, v) = a.Y1 > b.Y0 == Banked(a.Y1 > b.Y0 ? a : b, a.Y1 > b.Y0 ? 1 : 0, gap) ? (gap, 0f) : (0f, gap);
                float aside = gz * ax - gx * az;
                if (gap > 0f && Math.Abs(aside) > WallJogM) (u, v) = aside < 0f ? (0f, gap) : (gap, 0f);
                float both = Math.Abs(aside) > WallJogM ? 0f : Math.Max(0f, aside);
                (m.X, m.Z, m.Aside) = (a.X1 + u * ax - both * az, a.Z1 + u * az + both * ax, aside - both > WallJogM || aside < -WallJogM ? aside : 0f);
            }
            else
            {
                u = (gx * bz - gz * bx) / turn;
                v = (ax * gz - az * gx) / turn;
                (m.X, m.Z, m.Turn) = (a.X1 + u * ax, a.Z1 + u * az, -turn);
                float ear = -WallEarM / Math.Abs(turn);
                m.Butt = turn < 0f && Math.Min(u, v) < ear ? u < v ? 1 : 2 : 0;
            }
            if (cos < WallBack && Math.Max(Math.Abs(u), Math.Abs(v)) > WallPullM) return false;
            if (u > WallStretchM || v > WallStretchM || u < 0f && la + u < Least(a) || v < 0f && lb + v < Least(b)) return false;
            (m.A, m.B, m.Away) = (i, j, !edgePads[a.Pad].PadSeam && !edgePads[b.Pad].PadSeam ? away : away + WallMeetM * WallMeetM);
            float ox = -az - bz, oz = ax + bx, ol = (float)Math.Sqrt(ox * ox + oz * oz), y = Math.Min(a.Y1, b.Y0);
            ox /= ol;
            oz /= ol;
            if (Math.Max(u, v) > EdgeRule.TinyM && y - EdgeGround(m.X - WallRestM * ox, m.Z - WallRestM * oz) > 2f * EdgeRule.TinyM) return false;
            if (u > 0f && WallClear(edgePads[a.Pad], a.S, a.X1, a.Z1, a.X1 + u * ax, a.Z1 + u * az) || v > 0f && WallClear(edgePads[b.Pad], b.S, b.X0 - v * bx, b.Z0 - v * bz, b.X0, b.Z0)) return false;
            if (u > EdgeRule.TinyM && Fronted(a, 1, u) || v > EdgeRule.TinyM && Fronted(b, 0, v)) return false;
            if (!straight && (u > EdgeRule.TinyM && !Backs(a, 1, u) || v > EdgeRule.TinyM && !Backs(b, 0, v)) && !Stubs(a, b, u, v, ref m)) return false;
            if (!straight && m.Stub == 0 && (u > EdgeRule.TinyM && !Banked(a, 1, u) || v > EdgeRule.TinyM && !Banked(b, 0, v))) m.Away += 2f * WallMeetM * WallMeetM;
            return u <= 0f && v <= 0f || !Barred(a, a.X1, a.Z1, m) && !Barred(b, b.X0, b.Z0, m);
        }

        float Least(in WallLine r) => edgePads[r.Pad].PadSeam ? WallCellM : WallLeastM;

        bool Banked(WallLine r, int end, float by)
        {
            (float dx, float dz) = Way(r);
            for (int k = 1; k <= 2; k++)
            {
                float on = (end == 0 ? -0.5f : 0.5f) * k * Math.Max(0f, by - WallNearM), x = (end == 0 ? r.X0 : r.X1) + on * dx, z = (end == 0 ? r.Z0 : r.Z1) + on * dz;
                if (EdgeGround(x - WallBackM * r.S.Ox, z - WallBackM * r.S.Oz) < (end == 0 ? r.Y0 : r.Y1) - WallPlainM) return false;
            }
            return true;
        }

        bool Fronted(WallLine r, int end, float by)
        {
            (float dx, float dz) = Way(r);
            float sign = end == 0 ? -1f : 1f, x = end == 0 ? r.X0 : r.X1, z = end == 0 ? r.Z0 : r.Z1, top = (end == 0 ? r.Y0 : r.Y1) - EdgeRule.TinyM;
            bool Level(float on, float off) => PadLevel(r.Pad, x + sign * on * dx + off * r.S.Ox, z + sign * on * dz + off * r.S.Oz, top);
            return Level(0.5f * by, WallFrontM) || Level(by - WallNearM, WallNearM);
        }

        bool Stubs(WallLine a, WallLine b, float u, float v, ref EdgeMeet m)
        {
            if (m.Turn >= 0f || m.Butt != 0 || Math.Abs(a.Y1 - b.Y0) <= WallPlainM) return false;
            bool first = a.Y1 > b.Y0;
            var high = (first ? a : b).Span(0f, 1f, EndShut, EndShut);
            float over = first ? u : v, on = first ? v : u;
            high.Y0 = high.Y1 = first ? b.Y0 : a.Y1;
            if (over <= EdgeRule.TinyM || !Backs(high, first ? 1 : 0, over) || on > EdgeRule.TinyM && !Backs(first ? b : a, first ? 0 : 1, on)) return false;
            m.Stub = first ? 1 : 2;
            m.Away += 2f * WallMeetM * WallMeetM;
            return true;
        }

        WallLine Stub(WallLine high, WallLine low, ref EdgeMeet m)
        {
            (float dx, float dz) = Way(high);
            (float lx, float lz) = Way(low);
            float ox = -dz, oz = dx, tail = Structures.PadTooth(low.Style) + WallNearM, back = WallNearM / (lx * ox + lz * oz);
            m.X -= back * lx;
            m.Z -= back * lz;
            var s = PadSide.Of(edgePads[low.Pad], 0);
            for (int side = 1; side < 4; side++)
            {
                var o = PadSide.Of(edgePads[low.Pad], side);
                if (o.Ox * ox + o.Oz * oz > s.Ox * ox + s.Oz * oz) s = o;
            }
            float x = (m.Stub == 1 ? high.X1 - tail * dx : high.X0 + tail * dx) - WallNearM * ox, z = (m.Stub == 1 ? high.Z1 - tail * dz : high.Z0 + tail * dz) - WallNearM * oz, y = Along(low, m.X, m.Z);
            var c = new WallLine { Pad = low.Pad, Style = low.Style, Low = low.Low, S = s, X0 = x, Y0 = y, Z0 = z, X1 = x, Y1 = y, Z1 = z, End0 = EndShut, End1 = EndShut, Room0 = 0f, Room1 = 0f };
            if (m.Stub == 1) (c.X1, c.Z1) = (m.X, m.Z);
            else (c.X0, c.Z0) = (m.X, m.Z);
            return c;
        }

        bool Barred(WallLine r, float x, float z, in EdgeMeet m)
        {
            for (int k = 1; k <= 2; k++)
                if (EdgeCrossed(edgePads[r.Pad], x + 0.5f * k * (m.X - x) + 0.05f * r.S.Ox, z + 0.5f * k * (m.Z - z) + 0.05f * r.S.Oz, 0f)) return true;
            return false;
        }

        float Sunk(WallLine r)
        {
            if (!edgePads[r.Pad].PadSeam) return 0f;
            float sag = 0f, inset = Math.Min(0.5f, WallInM / r.Len);
            for (int end = 0; end < 2; end++)
            {
                float at = end == 0 ? inset : 1f - inset;
                sag = Math.Max(sag, WallSag(r.S, r.X0 + at * (r.X1 - r.X0), r.Y0 + at * (r.Y1 - r.Y0) + WallNearM, r.Z0 + at * (r.Z1 - r.Z0), true));
            }
            return sag <= EdgeRule.TinyM ? sag : 0f;
        }

        void LayRuns(List<WallLine> runs, int wall, ulong seed, List<EdgeWall> walls)
        {
            runs = HeldRuns(WallOnce(runs, false));
            List<EdgeMeet> meets;
            while (true)
            {
                meets = WallMeets(runs, out var bare);
                bare.UnionWith(Bare(runs, meets));
                if (bare.Count == 0) break;
                var left = new List<WallLine>();
                for (int i = 0; i < runs.Count; i++) if (!bare.Contains(i)) left.Add(runs[i]);
                runs = left;
            }
            var held = new List<WallLine>();
            foreach (var meet in meets)
            {
                var m = meet;
                WallLine a = runs[m.A], b = runs[m.B];
                if (m.Abut != 0)
                {
                    (float dx, float dz) = Way(m.Abut == 1 ? a : b);
                    float on = (b.X0 - a.X1) * dx + (b.Z0 - a.Z1) * dz;
                    if (m.Abut == 1) a.Move(1, on);
                    else b.Move(0, on);
                    if (m.Abut == 1) a.End1 = EndShut;
                    else b.End0 = EndShut;
                    continue;
                }
                if (m.Stub == 1) held.Add(a = Stub(a, b, ref m));
                else if (m.Stub == 2) held.Add(b = Stub(b, a, ref m));
                float ya = Along(a, m.X, m.Z), yb = Along(b, m.X, m.Z), tooth = Structures.PadTooth(Math.Abs(a.Y1 - b.Y0) > WallLevelM || a.Style == b.Style ? a.Style : Math.Min(a.Style, b.Style));
                if (m.Aside != 0f)
                {
                    a.Move(1, (m.X - a.X1) * (a.X1 - a.X0) / a.Len + (m.Z - a.Z1) * (a.Z1 - a.Z0) / a.Len);
                    b.Move(0, (b.X0 - m.X) * (b.X1 - b.X0) / b.Len + (b.Z0 - m.Z) * (b.Z1 - b.Z0) / b.Len);
                    a.Leg1 = b.Leg0 = Math.Max(WallLegM, Math.Abs(m.Aside));
                    if (m.Aside < 0f) a.Jog1 = Math.Min(WallLegM, 0.5f * Math.Abs(m.Aside));
                    else b.Jog0 = Math.Min(WallLegM, 0.5f * Math.Abs(m.Aside));
                    a.End1 = m.Aside < 0f || ya > yb + WallPlainM ? EndStep : EndShut;
                    b.End0 = m.Aside > 0f || yb > ya + WallPlainM ? EndStep : EndShut;
                    continue;
                }
                if (m.Butt != 0)
                {
                    if (m.Butt == 1) (b.X0, b.Z0, b.Y0, b.End0) = (m.X, m.Z, yb, EndShut);
                    else (a.X1, a.Z1, a.Y1, a.End1) = (m.X, m.Z, ya, EndShut);
                    continue;
                }
                if (m.Turn == 0f) (a.Leg1, b.Leg0) = (WallLegM + 2f * Out(a, a.X1, a.Z1), WallLegM + 2f * Out(b, b.X0, b.Z0));
                (a.X1, a.Z1, a.Y1) = (m.X, m.Z, ya);
                (b.X0, b.Z0, b.Y0) = (m.X, m.Z, yb);
                bool step = Math.Abs(ya - yb) > Math.Min(WallLevelM, WallBend * Math.Min(a.Len, b.Len));
                if (step)
                {
                    a.End1 = ya > yb + WallPlainM ? EndStep : EndShut;
                    b.End0 = yb > ya + WallPlainM ? EndStep : EndShut;
                }
                else
                {
                    a.Y1 = b.Y0 = 0.5f * (ya + yb);
                    a.End1 = b.End0 = EndShut;
                }
                if (m.Turn < 0f) b.Move(0, -m.Turn * tooth);
                else if (!step || ya < yb) a.Move(1, -m.Turn * tooth);
                else if (m.Turn == 0f) b.Move(0, tooth);

                float Out(WallLine r, float x, float z)
                {
                    (float dx, float dz) = Way(r);
                    return Math.Max(0f, (m.Z - z) * dx - (m.X - x) * dz);
                }
            }
            held.AddRange(runs);
            foreach (var r in held) for (int end = 0; end < 2; end++) Finish(r, end);
            var sets = new List<WallSet>();
            foreach (var r in WallOnce(held, true))
            {
                WallLine left = Leg(r, 0), right = Leg(r, 1);
                if (right != null) r.Move(1, WallNearM - Structures.PadTooth(r.Style));
                var set = new WallSet();
                (set.Parts[0], set.Parts[1], set.Parts[2]) = (r, left, right);
                sets.Add(set);
            }
            JoinWalls(sets);
            foreach (var set in sets)
            {
                int first = walls.Count;
                float sag = Sunk(set.Main);
                foreach (var part in set.Parts)
                {
                    if (part == null) continue;
                    part.Y0 -= sag;
                    part.Y1 -= sag;
                    var one = new EdgeWall { Pad = part.Pad, Side = part.S.Side };
                    LayWall(part.X0, part.Y0, part.Z0, part.X1, part.Y1, part.Z1, wall, part.Style, seed, (x, z) => EdgeFoot(part.Pad, x, z), o => { one.Piece = o; walls.Add(one); });
                }
                var laid = walls.GetRange(first, walls.Count - first);
                walls.RemoveRange(first, laid.Count);
                walls.AddRange(laid.FindAll(o => Structures.PadCoped(o.Piece.Variant)));
                walls.AddRange(laid.FindAll(o => !Structures.PadCoped(o.Piece.Variant)));
            }
        }

        HashSet<int> Bare(List<WallLine> runs, List<EdgeMeet> meets)
        {
            var ends = new HashSet<int>();
            var mate = new Dictionary<int, (int by, int end, bool line, float gain)>();
            foreach (var m in meets)
            {
                if (m.Abut != 0)
                {
                    int end = m.Abut == 1 ? 2 * m.A + 1 : 2 * m.B;
                    ends.Add(end);
                    mate[end] = m.Abut == 1 ? (m.B, 0, true, 0f) : (m.A, 1, true, 0f);
                    continue;
                }
                if (m.Stub != 1) ends.Add(2 * m.A + 1);
                if (m.Stub != 2) ends.Add(2 * m.B);
                if (m.Stub != 0) continue;
                (float ax, float az) = Way(runs[m.A]);
                (float bx, float bz) = Way(runs[m.B]);
                mate[2 * m.A + 1] = (m.B, 0, m.Turn == 0f, m.Butt == 1 ? 0f : (m.X - runs[m.A].X1) * ax + (m.Z - runs[m.A].Z1) * az);
                mate[2 * m.B] = (m.A, 1, m.Turn == 0f, m.Butt == 2 ? 0f : (runs[m.B].X0 - m.X) * bx + (runs[m.B].Z0 - m.Z) * bz);
            }
            var bare = new HashSet<int>();
            for (int i = 0; i < runs.Count; i++)
            {
                if (runs[i].Len < WallLoneM && !edgePads[runs[i].Pad].PadSeam && !ends.Contains(2 * i) && !ends.Contains(2 * i + 1) && Open(runs[i], 0f) && Open(runs[i], 0.5f) && Open(runs[i], 1f)) bare.Add(i);
                for (int end = 0; end < 2 && (runs[i].Len < WallNubM || edgePads[runs[i].Pad].PadSeam); end++)
                    if (!ends.Contains(2 * i + end) && !Finish(runs[i].Span(0f, 1f, runs[i].End0, runs[i].End1), end)) bare.Add(i);
            }
            var nubs = new HashSet<int>();
            for (int i = 0; i < runs.Count; i++) if (runs[i].Len < WallLeastM && !bare.Contains(i)) nubs.Add(i);
            while (nubs.RemoveWhere(i => (Held(2 * i) || Held(2 * i + 1) || runs[i].Len + Gain(2 * i) + Gain(2 * i + 1) >= WallLeastM) && !Crossed(runs[i], runs[i].X0, runs[i].Z0) && !Crossed(runs[i], runs[i].X1, runs[i].Z1)) > 0) { }
            bare.UnionWith(nubs);
            return bare;

            float Gain(int end) => mate.TryGetValue(end, out var m) && !bare.Contains(m.by) && !nubs.Contains(m.by) ? m.gain : 0f;

            bool Held(int end) => mate.TryGetValue(end, out var m) && !bare.Contains(m.by) && !nubs.Contains(m.by) && (m.line || !Finish(runs[m.by].Span(0f, 1f, runs[m.by].End0, runs[m.by].End1), m.end));

            bool Crossed(WallLine r, float x, float z)
            {
                (float dx, float dz) = Way(r);
                return WallBarred(r.Pad, x, z, 0f, 0f, -dz, dx, Structures.PadTooth(r.Style), WallNearM);
            }

            bool Open(WallLine r, float at)
            {
                var e = edgePads[r.Pad];
                float t = (r.X0 + at * (r.X1 - r.X0) - r.S.Cx) * r.S.Tx + (r.Z0 + at * (r.Z1 - r.Z0) - r.S.Cz) * r.S.Tz;
                return EdgeOpen(e, r.Pad, r.S, r.S.Reach + FeatureEdit.PadSteepM, t, r.S.Line(e, t));
            }
        }

        float Climb(WallLine leg)
        {
            var e = edgePads[leg.Pad];
            float ta = (leg.X0 - leg.S.Cx) * leg.S.Tx + (leg.Z0 - leg.S.Cz) * leg.S.Tz, tb = (leg.X1 - leg.S.Cx) * leg.S.Tx + (leg.Z1 - leg.S.Cz) * leg.S.Tz;
            return leg.S.Line(e, ta) - leg.S.Line(e, tb);
        }

        static (float x, float z) Way(WallLine r) => ((r.X1 - r.X0) / r.Len, (r.Z1 - r.Z0) / r.Len);

        static float Along(WallLine r, float x, float z)
        {
            float dx = r.X1 - r.X0, dz = r.Z1 - r.Z0;
            return r.Y0 + (r.Y1 - r.Y0) * ((x - r.X0) * dx + (z - r.Z0) * dz) / (dx * dx + dz * dz);
        }

        PadSide Beside(WallLine r, float dx, float dz)
        {
            int side = r.S.Side < 2 ? 2 : 0;
            var s = PadSide.Of(edgePads[r.Pad], side);
            return s.Ox * dx + s.Oz * dz < 0f ? PadSide.Of(edgePads[r.Pad], side + 1) : s;
        }

        WallLine Leg(WallLine r, int end)
        {
            (float dx, float dz) = Way(r);
            float ox = -dz, oz = dx, x = end == 0 ? r.X0 : r.X1, y = end == 0 ? r.Y0 : r.Y1, z = end == 0 ? r.Z0 : r.Z1, jog = end == 0 ? r.Jog0 : r.Jog1, from = end == 0 ? Structures.PadTooth(r.Style) : 0f, to = from + (end == 0 ? r.Leg0 : r.Leg1);
            int kind = end == 0 ? r.End0 : r.End1;
            if (end == 0) (dx, dz, from, to) = (-dx, -dz, to, from);
            if (kind == EndShut || kind == EndOver || (kind == EndStep || WallRests(x, z, dx, dz, y - WallSinkM)) && EdgeGround(x + WallFrontM * dx - jog * r.S.Ox, z + WallFrontM * dz - jog * r.S.Oz) > y + EdgeRule.TinyM) return null;
            var leg = new WallLine { Pad = r.Pad, Style = r.Style, S = Beside(r, dx, dz), X0 = x - from * ox, Y0 = y, Z0 = z - from * oz, X1 = x - to * ox, Y1 = y, Z1 = z - to * oz };
            if (end == 0) leg.Y0 += Climb(leg);
            else leg.Y1 -= Climb(leg);
            return leg;
        }

        static void LayWall(float x0, float y0, float z0, float x1, float y1, float z1, int wall, int style, ulong seed, Func<float, float, float> foot, Action<ObjectInstance> emit)
        {
            float hx = x1 - x0, hz = z1 - z0, rise = y1 - y0, flat = (float)Math.Sqrt(hx * hx + hz * hz), chord = (float)Math.Sqrt(flat * flat + rise * rise);
            if (flat < 0.1f) return;
            float ux = hx / flat, uz = hz / flat, ox = -uz, oz = ux, cp = flat / chord, sp = rise / chord;
            float qb = (float)Math.Sqrt(Math.Max(0f, 0.5f * (1f + oz))), qa = (float)Math.Sqrt(Math.Max(0f, 0.5f * (1f - oz))), d = (float)Math.Sqrt(0.5f * (1f + cp)), c = 0.5f * sp / d;
            if (ox < 0f) qa = -qa;
            var rng = new Rng(Rng.Mix(seed ^ PadSide.Place(x0, z0)));
            float Deep(float a, float b)
            {
                int n = Math.Max(1, (int)Math.Ceiling((b - a) / WallCellM));
                float deep = 0f;
                for (int i = 0; i <= n; i++)
                {
                    float t = a + (b - a) * i / n;
                    deep = Math.Max(deep, y0 + rise * t / flat - foot(x0 + ux * t + WallFrontM * ox, z0 + uz * t + WallFrontM * oz));
                }
                return deep + PadWallBuryM;
            }
            int left = WallUnitsOf(chord / WallUnitM);
            float most = Deep(0f, flat) / (EdgeTiers * cp);
            if (chord / (WallUnitM * left) < most) left = WallUnitsOf(chord / (WallUnitM * most) * (1f - WallFit));
            float size = chord / (WallUnitM * left), at = 0f;
            while (left > 0)
            {
                foreach (int cut in left < WallCuts.Length ? WallCuts[left] : new[] { WallLong })
                {
                    int length = cut == WallLong ? (int)(rng.NextU32() & 1) : cut == 20 ? 2 : cut == 10 ? 3 : 10 - cut;
                    float wide = WallUnitM * cut * size * cp, mid = at + 0.5f * wide, deep = Deep(at - WallCellM, at + wide + WallCellM);
                    for (int k = 0; k < EdgeTiers && (k == 0 || size + (k - 1) * size / cp < deep); k++)
                        emit(new ObjectInstance { Def = wall, Variant = Structures.PadPiece(style, k == 0, length), Size = size, X = x0 + ux * mid, Y = y0 + rise * mid / flat - k * size / cp, Z = z0 + uz * mid, Qx = qa * c, Qy = qa * d, Qz = qb * c, Qw = qb * d });
                    at += wide;
                    left -= cut;
                }
            }
        }
    }
}
