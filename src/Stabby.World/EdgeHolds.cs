using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public partial struct FeatureEdit
    {
        public const int PadHeld = 1 << 19;

        public bool Held => Shape == Pad && ((int)F & PadHeld) != 0;
    }

    public sealed partial class ObjectField
    {
        const int HoldGrow = 3, HoldTurn = 2;
        public const float HoldLevelGrade = 0.5f;
        const float HoldProbeM = 0.04f, HoldStepM = 0.125f, HoldLapM = 0.05f, HoldTakenM = 0.1f, HoldBulgeM = 0.12f, HoldRunOnM = 1f, HoldRoadM = 0.2f, HoldBinM = 4f, HoldSliverM = 0.04f;

        public bool HoldsCuts(in FeatureEdit e) => HoldsCuts(e, builder.Roads());

        static bool HoldsCuts(in FeatureEdit e, RoadSegment[] segs) => !e.Tread && !e.Footing && (!e.PadRoad || HoldsCuts(segs[(int)e.P - 1]));

        static bool HoldsCuts(in RoadSegment s) => s.Kind == RoadSegment.Lane || s.Kind == RoadSegment.Yard;

        public bool OpenEnded(in FeatureEdit e) => e.PadRoad && !IsSquare(builder.Roads()[(int)e.P - 1]);

        public static float HoldLine(in FeatureEdit e, in PadSide s) => (s.Cut ? s.Reach + e.PadFaceRun - FeatureEdit.PadFaceGapM : HoldBack(e, s)) - EdgeSetM;

        public static float HoldBack(in FeatureEdit e, in PadSide s) => s.Reach + Math.Min(e.T, FeatureEdit.PadSteepM + FeatureEdit.PadFaceGapM) + HoldProbeM;

        public bool HoldTaken(int own, float x, float z, float within)
        {
            foreach (int q in edgeBins[Bin(z, edgeAcross) * edgeAcross + Bin(x, edgeAcross)] ?? Array.Empty<int>())
                if (q != own && !edgePads[q].Tread && edgePads[q].PadGap(x, z, out _) <= within) return true;
            return false;
        }

        public static bool OnFlight(List<EdgeFlight> flights, float x, float z, float within)
        {
            float reach = 0.5f * DoorFlightM + within;
            foreach (var f in flights)
                foreach (var t in f.Treads)
                    if ((t.X - x) * (t.X - x) + (t.Z - z) * (t.Z - z) < reach * reach) return true;
            return false;
        }

        public static bool WallHeld(List<ObjectInstance> walls, float x, float z, float top, float ground, float sure = 0f)
        {
            float hi = float.MinValue, lo = float.MaxValue;
            foreach (var o in walls)
            {
                float dx = x - o.X, dz = z - o.Z, half = 0.5f * PadWallWide * o.Size + 0.1f - sure;
                if (dx * dx + dz * dz > half * half + EdgeNearM * EdgeNearM) continue;
                Rotate(o, 1, 0, 0, out float ux, out float uy, out float uz);
                float across = -dx * uz + dz * ux, along = dx * ux + dz * uz, flat = (float)Math.Sqrt(Math.Max(1e-6f, ux * ux + uz * uz));
                if (Math.Abs(across / flat) > EdgeNearM - sure || Math.Abs(along / flat) > half) continue;
                float y = o.Y + along / (flat * flat) * uy;
                hi = Math.Max(hi, y);
                lo = Math.Min(lo, y - o.Size);
            }
            return hi >= top && lo <= ground;
        }

        sealed class HeldWalls
        {
            readonly Dictionary<(int, int), List<ObjectInstance>> bins = new Dictionary<(int, int), List<ObjectInstance>>();
            int taken;

            public void Take(List<EdgeWall> walls)
            {
                for (; taken < walls.Count; taken++)
                {
                    var o = walls[taken].Piece;
                    float r = 0.5f * PadWallWide * o.Size + 0.1f + EdgeNearM;
                    for (int z = At(o.Z - r); z <= At(o.Z + r); z++)
                        for (int x = At(o.X - r); x <= At(o.X + r); x++)
                        {
                            if (!bins.TryGetValue((x, z), out var l)) bins[(x, z)] = l = new List<ObjectInstance>();
                            l.Add(o);
                        }
                }
            }

            static int At(float m) => (int)Math.Floor(m / HoldBinM);

            public bool Holds(float x, float z, float top, float ground) => bins.TryGetValue((At(x), At(z)), out var l) && WallHeld(l, x, z, top, ground, HoldStepM);
        }

        void EdgeHold(in FeatureEdit e, int q, in PadSide s, int wall, List<(float x, float z)> doors, ref Rng rng, List<EdgeWall> walls, HeldWalls held, List<EdgeFlight> flights)
        {
            float line = HoldLine(e, s), back = HoldBack(e, s), past = line - s.Reach;
            bool cutLo = (e.PadCuts & (s.Side < 2 ? 4 : 1)) != 0, cutHi = (e.PadCuts & (s.Side < 2 ? 8 : 2)) != 0;
            float lo = s.Lo - (cutLo ? Math.Max(0f, past) : HoldRunOnM), hi = s.Hi + (cutHi ? Math.Max(0f, past) : HoldRunOnM);
            int n = Math.Max(1, (int)Math.Ceiling((hi - lo) / HoldStepM));
            float step = (hi - lo) / n;
            var hill = new float[n + 1];
            var bed = new float[n + 1];
            var stands = new bool[n + 1];
            var free = new bool[n + 1];
            var clear = new bool[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float t = lo + i * step, least = t < s.Lo - past || t > s.Hi + past ? EdgeRule.WorkM : EdgeRule.TinyM, x = s.X(back, t), z = s.Z(back, t), fx = s.X(line, t), fz = s.Z(line, t);
                hill[i] = EdgeGround(x, z);
                bed[i] = s.Top(e, x, z);
                if (t < s.Lo || t > s.Hi) bed[i] = Math.Max(bed[i] - EdgeRule.WorkM, EdgeGround(s.X(line - EdgeSetM, t), s.Z(line - EdgeSetM, t)));
                float rise = hill[i] - bed[i];
                if (rise > least) hill[i] = Math.Min(hill[i], Math.Max(EdgeGround(s.X(back, t - HoldSliverM), s.Z(back, t - HoldSliverM)), EdgeGround(s.X(back, t + HoldSliverM), s.Z(back, t + HoldSliverM))));
                rise = hill[i] - bed[i];
                if ((t < s.Lo || t > s.Hi) && hill[i] <= s.Top(e, x, z) + EdgeRule.TinyM) rise = 0f;
                clear[i] = !EdgeCrossed(e, fx, fz, HoldRoadM) && !HoldTaken(q, fx, fz, HoldTakenM) && !OnFlight(flights, fx, fz, HoldLapM);
                free[i] = clear[i] && rise > least && !(rise <= EdgeRule.WorkM && AtDoor(e, s, t, doors));
                stands[i] = free[i] && !held.Holds(fx, fz, hill[i] + HoldLapM, bed[i] - 2f * HoldLapM) && !held.Holds(x, z, hill[i] + HoldLapM, bed[i] - 2f * HoldLapM);
            }
            int done = -1;
            for (int i = 0; i <= n;)
            {
                if (!stands[i]) { i++; continue; }
                int j = i;
                bool high = false;
                for (; j <= n && stands[j]; j++) high |= hill[j] - bed[j] > EdgeRule.WorkM;
                if (high)
                {
                    int a = i, b = j - 1;
                    for (int k = 0; k < HoldGrow && (b - a) * step < EdgePieceMinM * PadWallWide; k++)
                    {
                        if (a > done + 1 && free[a - 1]) a--;
                        if (b < n && free[b + 1]) b++;
                    }
                    if (hill[a] - bed[a] > EdgeRule.WorkM)
                        for (int k = 0; k < HoldTurn && a > done + 1 && clear[a - 1] && !free[a - 1]; k++) hill[--a] = hill[a + 1];
                    if (hill[b] - bed[b] > EdgeRule.WorkM)
                        for (int k = 0; k < HoldTurn && b < n && clear[b + 1] && !free[b + 1]; k++) hill[++b] = hill[b - 1];
                    done = b;
                    if (b > a) HoldRun(e, q, s, line, lo, step, hill, bed, a, b, wall, ref rng, walls);
                }
                i = Math.Max(j, done + 1);
            }
        }

        static bool AtDoor(in FeatureEdit e, in PadSide s, float t, List<(float x, float z)> doors)
        {
            if (doors != null)
                foreach (var d in doors)
                    if (NearestSide(e, d.x, d.z) == s.Side && Math.Abs((d.x - s.Cx) * s.Tx + (d.z - s.Cz) * s.Tz - t) < 0.5f * DoorFlightM) return true;
            return false;
        }

        void HoldRun(in FeatureEdit e, int q, in PadSide s, float line, float lo, float step, float[] hill, float[] bed, int a, int b, int wall, ref Rng rng, List<EdgeWall> walls)
        {
            float ya = Crest(hill, a, a, b), yb = Crest(hill, b, a, b), span = (b - a) * step, low = float.MaxValue, high = float.MinValue, bulge = 0f;
            for (int i = a; i <= b; i++)
            {
                low = Math.Min(low, bed[i]);
                high = Math.Max(high, hill[i]);
                bulge = Math.Max(bulge, hill[i] - ya - (yb - ya) * (i - a) / (b - a));
            }
            bool steep = Math.Abs(yb - ya) > HoldLevelGrade * span;
            float deep = Math.Max(ya, yb) - low + PadWallBuryM;
            float mt = lo + 0.5f * (a + b) * step, half = 0.5f * PadWallWide * Math.Max(WallLeast(deep + 0.5f * Math.Abs(yb - ya)), span / PadWallWide);
            bool meets = MeetsRoad(e, s, line, mt, half);
            if (b - a > 1 && (meets || steep && span > EdgeStubM * PadWallWide || span > 1.25f * PadWallWide * Math.Max(EdgePieceMinM, Math.Min(EdgePieceMaxM, deep)) || bulge > HoldBulgeM))
            {
                int mid = Math.Max(a + 1, Math.Min(b - 1, a + (int)Math.Round((b - a) * rng.Range(0.4f, 0.6f))));
                HoldRun(e, q, s, line, lo, step, hill, bed, a, mid, wall, ref rng, walls);
                HoldRun(e, q, s, line, lo, step, hill, bed, mid, b, wall, ref rng, walls);
                return;
            }
            if (meets) return;
            if (steep) ya = yb = high + HoldLapM;
            var faced = s;
            (faced.Ox, faced.Oz) = (-s.Ox, -s.Oz);
            StackWall(walls, q, s.Side, faced, -line, mt, ya, yb, span, deep, Math.Max(0, Math.Min(PadSpoilVariant - 1, e.PadStyle)), wall);
        }

        bool MeetsRoad(in FeatureEdit e, in PadSide s, float line, float mt, float half)
        {
            for (int k = -2; k <= 2; k++)
                for (int lean = 0; lean < 2; lean++)
                {
                    float t = mt + 0.5f * k * half, at = line - lean * EdgeLeanM;
                    if (EdgeCrossed(e, s.X(at, t), s.Z(at, t), 2f * HoldLapM)) return true;
                }
            return false;
        }

        static float Crest(float[] hill, int i, int a, int b)
        {
            int near = (int)Math.Round(0.25f / HoldStepM);
            float top = float.MinValue;
            for (int k = Math.Max(a, i - near); k <= Math.Min(b, i + near); k++) top = Math.Max(top, hill[k]);
            return top + HoldLapM;
        }

        static void StackWall(List<EdgeWall> walls, int q, int side, in PadSide s, float line, float mt, float ya, float yb, float span, float deep, int variant, int wall)
        {
            float rise = yb - ya, chord = (float)Math.Sqrt(span * span + rise * rise);
            deep += 0.5f * Math.Abs(rise);
            float size = Math.Max(WallLeast(deep), chord / PadWallWide);
            StackWall(walls, new EdgeWall { Pad = q, Side = side, Cut = true, Piece = new ObjectInstance { Def = wall, Variant = variant } }, s, line, mt, 0.5f * (ya + yb), rise, span, size, deep, 0);
        }

        static float WallLeast(float deep) => Math.Max(EdgeStubM, deep / (1f + (EdgeTiers - 1) * EdgeTierLap));

        static void StackWall(List<EdgeWall> walls, EdgeWall one, in PadSide s, float line, float mt, float y, float rise, float span, float size, float deep, int corner)
        {
            float chord = (float)Math.Sqrt(rise * rise + span * span), d = (float)Math.Sqrt(0.5f * (1f + span / chord)), c = (s.Oz * s.Tx - s.Ox * s.Tz >= 0 ? 0.5f : -0.5f) * rise / (chord * d);
            float qb = (float)Math.Sqrt(Math.Max(0f, 0.5f * (1 + s.Oz))), qa = (float)Math.Sqrt(Math.Max(0f, 0.5f * (1 - s.Oz)));
            if (s.Ox < 0) qa = -qa;
            for (int k = 0; k < EdgeTiers && (k == 0 || size * (1f + (k - 1) * EdgeTierLap) < deep); k++)
            {
                float lean = EdgeLean(size, k), at = line + lean, wide = corner == 0 ? 0f : lean, mk = mt - 0.5f * corner * wide;
                one.Piece = new ObjectInstance { Def = one.Piece.Def, Variant = one.Piece.Variant, Size = size + wide / PadWallWide, X = s.X(at, mk), Y = y - EdgeTierLap * size * k, Z = s.Z(at, mk), Qx = qa * c, Qy = qa * d, Qz = qb * c, Qw = qb * d };
                walls.Add(one);
            }
        }
    }
}
