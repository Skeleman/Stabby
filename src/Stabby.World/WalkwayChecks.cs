using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class WorldChecks
    {
        public const float WalkHoleM = 0.3f, WalkEndStepM = ObjectField.StepRiseMax + 0.02f, WalkBuriedM = 0.02f, WalkGradeMost = 0.65f, WalkEndProbeM = 0.5f, WalkCrossStepM = 0.1f, WalkCrossNearM = 0.45f, WalkCrossFallM = 0.4f, WalkCrookedMost = 0.06f, WalkEndLaneM = 0.2f, WalkEndOutM = 0.1f, WalkSeamM = 0.05f, WalkEndJumpM = 0.15f, WalkPlankLapM = 0.004f, WalkPlankRiseM = 0.03f;
        const int WalkCrossSteps = 120, WalkEndLanes = 3, WalkSeamLanes = 16;

        public static void CheckWalkways(ObjectField field, List<string> e)
        {
            var runs = field.WalkRunsLaid;
            if (runs == null) return;
            for (int i = 0; i < runs.Count; i++)
            {
                string f = WalkwayFault(field, runs[i], field.WalkwayPieces(i));
                if (f != null) e.Add($"walkway at {runs[i].X[0]:F0},{runs[i].Z[0]:F0} {f}");
            }
        }

        public static string WalkwayFault(ObjectField field, ObjectField.WalkRun run, ObjectInstance[] pieces)
        {
            if (run.Path == null) return pieces.Length == 0 ? null : "is built where none was planned";
            if (run.Len > ObjectField.WalkMostM) return $"spans {run.Len:F1} m";
            var ends = new List<(float x, float y, float z)>();
            foreach (var o in pieces)
            {
                int rise = Structures.WalkLadderRise(o.Variant);
                float half = 0.5f * Structures.WalkLengthM(o.Variant), from = rise > 0 ? 0 : -half, to = rise > 0 ? rise / Structures.WalkLadderLean : half;
                if (rise * o.Size / Structures.WalkKitM > ObjectField.WalkLadderMostM) return $"has a ladder of {rise * o.Size / Structures.WalkKitM:F1} m";
                ObjectField.WalkSpot(o, 0, 0, from, out float ax, out float ay, out float az);
                ObjectField.WalkSpot(o, 0, rise, to, out float bx, out float by, out float bz);
                ends.Add((ax, ay, az));
                ends.Add((bx, by, bz));
                if (rise > 0) continue;
                float flat = (float)Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
                if (Math.Abs(by - ay) > WalkGradeMost * flat) return $"climbs {Math.Abs(by - ay) / flat:F2} at {o.X:F1},{o.Z:F1}";
                int hold = Structures.WalkHoldOf(o.Variant);
                if (hold == Structures.WalkLegs ? float.IsNaN(field.WalkLegFoot(o)) : !field.WalkBeamHeld(o)) return $"holds no rock at {o.X:F1},{o.Z:F1}";
                if (hold == Structures.WalkStrut && float.IsNaN(field.WalkStrutFoot(o))) return $"has a prop off the rock at {o.X:F1},{o.Z:F1}";
                float over = WalkBuried(field, o, half, out float wx, out float wz);
                if (over > WalkBuriedM) return $"lies {over:F2} m under rock at {wx:F1},{wz:F1}";
            }
            string crooked = WalkCrooked(pieces, ends);
            if (crooked != null) return crooked;
            foreach (var end in new[] { run.Path[0], run.Path[run.Path.Length - 1] })
            {
                float jump = WalkEndJump(field, pieces, end, out float ex, out float ez);
                if (jump > WalkEndJumpM) return $"ends with a ledge of {jump:F2} m at {ex:F1},{ez:F1}";
            }
            WalkPlanks(pieces, out float overlap, out float proud, out float ox, out float oz, out float rx, out float rz);
            if (overlap > WalkPlankLapM) return $"overlaps its planks by {overlap:F3} m at {ox:F1},{oz:F1}";
            if (proud > WalkPlankRiseM) return $"has a plank {proud:F3} m above the next at {rx:F1},{rz:F1}";
            string open = WalkEnd(field, ends, run.Path[0]) ?? WalkEnd(field, ends, run.Path[run.Path.Length - 1]);
            if (open != null) return open;
            var linked = new bool[pieces.Length];
            var next = new Stack<int>();
            next.Push(0);
            linked[0] = true;
            while (next.Count > 0)
            {
                int a = next.Pop();
                for (int b = 0; b < pieces.Length; b++)
                {
                    if (linked[b] || !(Joined(ends[2 * a], ends[2 * b]) || Joined(ends[2 * a], ends[2 * b + 1]) || Joined(ends[2 * a + 1], ends[2 * b]) || Joined(ends[2 * a + 1], ends[2 * b + 1]))) continue;
                    linked[b] = true;
                    next.Push(b);
                }
            }
            int loose = Array.IndexOf(linked, false);
            if (loose >= 0) return $"has a hole at {pieces[loose].X:F1},{pieces[loose].Z:F1}";
            var columns = new List<ObjectColumn>();
            foreach (var o in pieces) field.ColumnsOf(o, columns);
            var solid = ColumnRegions.Whole(columns);
            return WalkCross(field, solid, run.Path, false) ?? WalkCross(field, solid, run.Path, true);
        }

        static string WalkCrooked(ObjectInstance[] pieces, List<(float x, float y, float z)> ends)
        {
            for (int a = 0; a < 2 * pieces.Length; a++)
                for (int b = a - a % 2 + 2; b < 2 * pieces.Length; b++)
                {
                    if (Structures.WalkHoldOf(pieces[a / 2].Variant) < 0 || Structures.WalkHoldOf(pieces[b / 2].Variant) < 0 || !Joined(ends[a], ends[b])) continue;
                    ObjectField.WalkHeading(pieces[a / 2], a % 2 > 0, out float ax, out float az);
                    ObjectField.WalkHeading(pieces[b / 2], b % 2 > 0, out float bx, out float bz);
                    float off = Math.Abs(ax * bz - az * bx);
                    if (off > WalkCrookedMost) return $"turns {off:F2} between two pieces at {ends[a].x:F1},{ends[a].z:F1}";
                }
            return null;
        }

        static string WalkCross(ObjectField field, ColumnRegions solid, ObjectField.WalkPoint[] path, bool back)
        {
            var ground = new DetailGround { Detail = field.GroundDetail };
            var from = path[back ? path.Length - 1 : 0];
            float x = from.X, y = from.Y, z = from.Z;
            for (int k = 0; k < path.Length; k++)
            {
                int at = back ? path.Length - 1 - k : k;
                var to = path[at];
                float near = float.MaxValue;
                for (int n = 0; n < WalkCrossSteps && near > WalkCrossNearM; n++)
                {
                    float dx = to.X - x, dz = to.Z - z, l = (float)Math.Sqrt(dx * dx + dz * dz), step = Math.Min(1f, WalkCrossStepM / Math.Max(l, 1e-6f));
                    near = l;
                    Walk.Step(ground, field.EditBins.Cell(x, z), solid, Features.LatticeStepM, ref x, ref y, ref z, dx * step, dz * step, WalkCrossFallM);
                }
                if (near > WalkCrossNearM) return $"stops a walker going {(back ? "back" : "over")} at {x:F1},{y:F1},{z:F1}";
                float rise = to.Ladder || at + 1 < path.Length && path[at + 1].Ladder ? ObjectField.WalkLadderMostM : Walk.StepUp;
                if (Math.Abs(y - to.Y) > rise) return $"drops a walker going {(back ? "back" : "over")} {to.Y - y:F1} m at {x:F1},{z:F1}";
            }
            return null;
        }

        static bool Joined((float x, float y, float z) a, (float x, float y, float z) b) => (a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z) <= WalkHoleM * WalkHoleM && Math.Abs(a.y - b.y) <= ObjectField.StepRiseMax;

        public static float WalkEndJump(ObjectField field, ObjectInstance[] pieces, ObjectField.WalkPoint end, out float wx, out float wz)
        {
            float best = float.MaxValue, most = 0f;
            int at = -1, way = 0;
            wx = end.X;
            wz = end.Z;
            for (int i = 0; i < pieces.Length; i++)
            {
                int up = Structures.WalkLadderRise(pieces[i].Variant);
                for (int side = -1; side <= 1; side += 2)
                {
                    float along = up == 0 ? side * 0.5f * Structures.WalkLengthM(pieces[i].Variant) : side < 0 ? 0f : up / Structures.WalkLadderLean;
                    ObjectField.WalkSpot(pieces[i], 0, 0, along, out float x, out _, out float z);
                    float d = (x - end.X) * (x - end.X) + (z - end.Z) * (z - end.Z);
                    if (d < best) (best, at, way) = (d, i, side);
                }
            }
            if (at < 0 || best > WalkEndProbeM * WalkEndProbeM || Structures.WalkHoldOf(pieces[at].Variant) < 0) return 0f;
            float left = 0f, right = 0f, half = 0.5f * Structures.WalkLengthM(pieces[at].Variant), fan = Structures.WalkFan(pieces[at].Variant);
            for (int k = 0, on = 3; k < 2 * WalkEndLanes + 2; k++)
            {
                int hand = k & 1;
                if ((on >> hand & 1) == 0) continue;
                float lane = WalkEndLaneM * (hand == 0 ? k >> 1 : -(k >> 1)), edge = way * half * (1f + fan * lane);
                ObjectField.WalkSpot(pieces[at], lane, 0, edge, out float x, out float y, out float z);
                ObjectField.WalkSpot(pieces[at], lane, 0, edge + way * WalkEndOutM, out float ox, out _, out float oz);
                float rock = field.WalkRock(ox, oz), jump = Math.Abs(Math.Max(y, field.WalkRock(x, z)) - rock);
                if (k > 1 && Math.Abs(rock - (hand == 0 ? right : left)) > WalkEndStepM) { on &= ~(1 << hand); continue; }
                if (hand == 0) right = rock; else left = rock;
                if (jump > most) (most, wx, wz) = (jump, x, z);
            }
            return most;
        }

        public static void WalkPlanks(ObjectInstance[] pieces, out float overlap, out float rise, out float ox, out float oz, out float rx, out float rz)
        {
            overlap = rise = ox = oz = rx = rz = 0f;
            var planks = new List<float[]>();
            foreach (var o in pieces)
            {
                if (Structures.WalkHoldOf(o.Variant) < 0) continue;
                foreach (var p in Structures.Layout(ObjectPart.Walkway, ObjectMeshes.Key("trail-walkway", 0, o.Variant)).Pieces)
                {
                    if (p.Lo > 0 || p.M != Structures.Plank) continue;
                    var q = new float[12];
                    for (int c = 0; c < 4; c++)
                    {
                        float ux = c == 0 || c == 3 ? -1f : 1f, uz = c < 2 ? -1f : 1f, x = 0.5f * ux * p.Sx, z = 0.5f * uz * (p.Sz + p.F * x);
                        ObjectField.WalkSpot(o, Structures.WalkKitM * (p.X + p.C * x - p.S * z), Structures.WalkKitM * (p.Y + p.Sy), Structures.WalkKitM * (p.Z + p.S * x + p.C * z), out q[3 * c], out q[3 * c + 1], out q[3 * c + 2]);
                    }
                    planks.Add(q);
                }
            }
            for (int i = 0; i < planks.Count; i++)
                for (int j = 0; j < planks.Count; j++)
                {
                    var (a, b) = (planks[i], planks[j]);
                    if (i == j || Math.Abs(a[0] - b[0]) + Math.Abs(a[2] - b[2]) > 2f * Structures.WalkKitM) continue;
                    if (j > i)
                    {
                        float deep = Math.Min(Sunk(a, b), Sunk(b, a));
                        if (deep > overlap) (overlap, ox, oz) = (deep, a[0], a[2]);
                    }
                    for (int k = 0; k <= WalkSeamLanes; k++)
                        for (int side = 0; side < 2; side++)
                        {
                            float t = (float)k / WalkSeamLanes;
                            int p = side == 0 ? 0 : 9, q = side == 0 ? 3 : 6;
                            float x = a[p] + (a[q] - a[p]) * t, y = a[p + 1] + (a[q + 1] - a[p + 1]) * t, z = a[p + 2] + (a[q + 2] - a[p + 2]) * t;
                            if (Outside(b, x, z) > WalkSeamM) continue;
                            float step = Math.Abs(y - Level(b, x, z));
                            if (step > rise) (rise, rx, rz) = (step, x, z);
                        }
                }

            static float Outside(float[] b, float x, float z)
            {
                float most = float.MinValue;
                for (int c = 0; c < 4; c++)
                {
                    int p = 3 * c, q = 3 * ((c + 1) % 4);
                    float ex = b[q] - b[p], ez = b[q + 2] - b[p + 2];
                    most = Math.Max(most, ((x - b[p]) * ez - (z - b[p + 2]) * ex) / (float)Math.Sqrt(ex * ex + ez * ez));
                }
                return most;
            }

            static float Sunk(float[] a, float[] b)
            {
                float least = float.MaxValue;
                for (int c = 0; c < 4; c++)
                {
                    int p = 3 * c, q = 3 * ((c + 1) % 4);
                    float ex = b[q] - b[p], ez = b[q + 2] - b[p + 2], l = (float)Math.Sqrt(ex * ex + ez * ez), near = float.MaxValue;
                    for (int v = 0; v < 12; v += 3) near = Math.Min(near, ((a[v] - b[p]) * ez - (a[v + 2] - b[p + 2]) * ex) / l);
                    least = Math.Min(least, -near);
                }
                return least;
            }

            static float Level(float[] b, float x, float z)
            {
                float u = 0.5f, v = 0.5f;
                for (int n = 0; n < 4; n++)
                {
                    float px = At(b, 0, u, v) - x, pz = At(b, 2, u, v) - z, ux = At(b, 0, 1f, v) - At(b, 0, 0f, v), uz = At(b, 2, 1f, v) - At(b, 2, 0f, v), vx = At(b, 0, u, 1f) - At(b, 0, u, 0f), vz = At(b, 2, u, 1f) - At(b, 2, u, 0f), det = ux * vz - uz * vx;
                    (u, v) = (u - (px * vz - pz * vx) / det, v - (pz * ux - px * uz) / det);
                }
                return At(b, 1, u, v);
            }

            static float At(float[] b, int k, float u, float v) => (b[k] + (b[3 + k] - b[k]) * u) * (1f - v) + (b[9 + k] + (b[6 + k] - b[9 + k]) * u) * v;
        }

        static float WalkBuried(ObjectField field, in ObjectInstance o, float half, out float x, out float z)
        {
            float most = float.MinValue;
            x = z = 0f;
            for (int k = -2; k <= 2; k++)
                for (int side = -2; side <= 2; side++)
                {
                    ObjectField.WalkSpot(o, 0.25f * side, 0, 0.5f * k * half, out float wx, out float wy, out float wz);
                    float over = field.WalkRock(wx, wz) - wy;
                    if (over > most) (most, x, z) = (over, wx, wz);
                }
            return most;
        }

        static string WalkEnd(ObjectField field, List<(float x, float y, float z)> ends, ObjectField.WalkPoint end)
        {
            float best = float.MaxValue;
            var at = ends[0];
            foreach (var q in ends)
            {
                float d = (q.x - end.X) * (q.x - end.X) + (q.z - end.Z) * (q.z - end.Z);
                if (d < best) (best, at) = (d, q);
            }
            if (best > WalkEndProbeM * WalkEndProbeM) return $"stops short of its trail at {end.X:F1},{end.Z:F1}";
            float step = at.y - field.WalkRock(at.x, at.z);
            return Math.Abs(step) <= WalkEndStepM ? null : $"meets its trail with a step of {step:F2} m at {at.x:F1},{at.z:F1}";
        }
    }
}
