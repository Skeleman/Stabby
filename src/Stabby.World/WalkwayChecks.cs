using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class WorldChecks
    {
        public const float WalkHoleM = 0.3f, WalkEndStepM = ObjectField.StepRiseMax + 0.02f, WalkBuriedM = 0.02f, WalkGradeMost = 0.65f, WalkEndProbeM = 0.5f, WalkCrossStepM = 0.1f, WalkCrossNearM = 0.45f, WalkCrossFallM = 0.4f, WalkCrookedMost = 0.06f, WalkEndLaneM = 0.2f, WalkEndOutM = 0.1f, WalkSeamM = 0.05f, WalkEndJumpM = 0.15f, WalkPlankLapM = 0.004f, WalkPlankRiseM = 0.03f, WalkRailCrossM = 0.04f, WalkRailNearM = 0.15f, WalkRailOutM = 0.15f, WalkRailLowM = 0.8f, WalkRailLeastM = 0.25f, WalkApproachM = 1.5f, WalkApproachWide = 1.732f;
        const int WalkCrossSteps = 120, WalkEndLanes = 3, WalkSeamLanes = 16, WalkApproaches = 4;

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

        public static string WalkwayFault(ObjectField field, ObjectField.WalkRun run, ObjectInstance[] whole)
        {
            var pieces = Array.FindAll(whole, o => o.Variant < Structures.WalkRailAt);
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
            string rail = WalkRails(whole, run.Path);
            if (rail != null) return rail;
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
            return WalkOver(field, whole, run.Path);
        }

        public static string WalkOver(ObjectField field, ObjectInstance[] whole, ObjectField.WalkPoint[] path)
        {
            var columns = new List<ObjectColumn>();
            foreach (var o in whole) field.ColumnsOf(o, columns);
            var solid = ColumnRegions.Whole(columns);
            return WalkCross(field, solid, path, false) ?? WalkCross(field, solid, path, true);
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

        static List<float[]> WalkPlankQuads(ObjectInstance[] pieces)
        {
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
            return planks;
        }

        public static void WalkPlanks(ObjectInstance[] pieces, out float overlap, out float rise, out float ox, out float oz, out float rx, out float rz)
        {
            overlap = rise = ox = oz = rx = rz = 0f;
            var planks = WalkPlankQuads(pieces);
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

        struct WalkLog
        {
            public int Piece;
            public float Ax, Ay, Az, Bx, By, Bz, High;
        }

        static string WalkRails(ObjectInstance[] pieces, ObjectField.WalkPoint[] path)
        {
            var logs = WalkLogs(pieces);
            return WalkRailCross(logs) ?? WalkRailOff(pieces, logs) ?? WalkApproach(pieces, logs, path[0]) ?? WalkApproach(pieces, logs, path[path.Length - 1]) ?? WalkRailGap(pieces, logs, path);
        }

        static List<WalkLog> WalkLogs(ObjectInstance[] pieces)
        {
            var planks = WalkPlankQuads(pieces);
            var logs = new List<WalkLog>();
            for (int i = 0; i < pieces.Length; i++)
                foreach (var p in Structures.Layout(ObjectPart.Walkway, ObjectMeshes.Key("trail-walkway", 0, pieces[i].Variant)).Pieces)
                {
                    if (p.Lo > 0 || p.R != Structures.RoundLog) continue;
                    var log = new WalkLog { Piece = i };
                    float x = 0.5f * p.Sx * p.C, z = 0.5f * p.Sx * p.S, y = Structures.WalkKitM * (p.Y + 0.5f * p.Sy);
                    ObjectField.WalkSpot(pieces[i], Structures.WalkKitM * (p.X - x), y, Structures.WalkKitM * (p.Z - z), out log.Ax, out log.Ay, out log.Az);
                    ObjectField.WalkSpot(pieces[i], Structures.WalkKitM * (p.X + x), y, Structures.WalkKitM * (p.Z + z), out log.Bx, out log.By, out log.Bz);
                    WalkDeckOff(planks, log, 0.5f, out log.High);
                    if (log.High > WalkRailLeastM) logs.Add(log);
                }
            return logs;
        }

        static float WalkDeckOff(List<float[]> planks, in WalkLog log, float t, out float high)
        {
            float x = log.Ax + (log.Bx - log.Ax) * t, z = log.Az + (log.Bz - log.Az) * t, y = log.Ay + (log.By - log.Ay) * t, best = float.MaxValue, near = float.MaxValue;
            high = 0f;
            foreach (var q in planks)
            {
                float off = Math.Max(0f, Outside(q, x, z));
                if (off > best) continue;
                float up = y - Level(q, x, z), far = Math.Abs(up);
                if (off == best && far >= near) continue;
                (best, near, high) = (off, far, up);
            }
            return best;
        }

        static string WalkRailCross(List<WalkLog> logs)
        {
            for (int i = 0; i < logs.Count; i++)
                for (int j = i + 1; j < logs.Count; j++)
                {
                    if (logs[i].Piece == logs[j].Piece) continue;
                    float past = WalkPast(logs[i], logs[j], out float x, out float z);
                    if (past > WalkRailCrossM) return $"has railings that cross by {past:F2} m at {x:F1},{z:F1}";
                }
            return null;
        }

        static string WalkRailOff(ObjectInstance[] pieces, List<WalkLog> logs)
        {
            var planks = WalkPlankQuads(pieces);
            foreach (var log in logs)
            {
                float x = 0.5f * (log.Ax + log.Bx), z = 0.5f * (log.Az + log.Bz), high = log.High;
                for (int k = 0; k <= 2; k++)
                {
                    float past = WalkDeckOff(planks, log, 0.5f * k, out _);
                    if (past > WalkRailOutM) return $"has a railing {past:F2} m past its deck at {x:F1},{z:F1}";
                }
                foreach (var o in logs)
                    if (Math.Abs(o.High - log.High) < Structures.WalkRailM && ObjectField.PointSegment2(x, z, o.Ax, o.Az, o.Bx, o.Bz) < WalkRailNearM * WalkRailNearM) high = Math.Max(high, o.High);
                if (high < WalkRailLowM) return $"has a railing only {high:F2} m high at {x:F1},{z:F1}";
            }
            return null;
        }

        public static float WalkRailPast(ObjectInstance[] pieces)
        {
            var planks = WalkPlankQuads(pieces);
            float most = 0f;
            foreach (var log in WalkLogs(pieces))
                for (int k = 0; k <= 2; k++) most = Math.Max(most, WalkDeckOff(planks, log, 0.5f * k, out _));
            return most;
        }

        static string WalkRailGap(ObjectInstance[] pieces, List<WalkLog> logs, ObjectField.WalkPoint[] path)
        {
            int ends = 0, loose = 0;
            float x = 0f, z = 0f;
            for (int i = 1; i < path.Length; i++) if (!path[i].Ladder && (i == 1 || path[i - 1].Ladder)) ends += 4;
            for (int i = 0; i < 2 * logs.Count; i++)
            {
                var (ax, ay, az) = End(i);
                bool met = false;
                for (int j = 0; j < 2 * logs.Count && !met; j++)
                {
                    if (j / 2 == i / 2) continue;
                    var (bx, by, bz) = End(j);
                    met = (ax - bx) * (ax - bx) + (ay - by) * (ay - by) + (az - bz) * (az - bz) < WalkRailNearM * WalkRailNearM;
                }
                if (met) continue;
                loose++;
                (x, z) = (ax, az);
            }
            int least = ends;
            foreach (var o in pieces) if (WalkBareLanding(pieces, o, path)) least -= 4;
            return loose > ends || loose < least || loose % 4 != 0 ? $"has {loose} loose railing ends of {ends} at {x:F1},{z:F1}" : null;

            (float x, float y, float z) End(int i) => (i & 1) == 0 ? (logs[i / 2].Ax, logs[i / 2].Ay, logs[i / 2].Az) : (logs[i / 2].Bx, logs[i / 2].By, logs[i / 2].Bz);
        }

        static bool WalkBareLanding(ObjectInstance[] pieces, in ObjectInstance o, ObjectField.WalkPoint[] path)
        {
            if (Structures.WalkHoldOf(o.Variant) < 0 || Structures.WalkLengthM(o.Variant) * o.Size / Structures.WalkKitM >= ObjectField.WalkRailBareM) return false;
            bool trail = false;
            for (int side = -1; side <= 1; side += 2)
            {
                ObjectField.WalkSpot(o, 0, 0, side * 0.5f * Structures.WalkLengthM(o.Variant), out float x, out float y, out float z);
                trail |= Near(path[0]) || Near(path[path.Length - 1]);
                foreach (var q in pieces)
                {
                    if (Structures.WalkHoldOf(q.Variant) < 0 || q.X == o.X && q.Y == o.Y && q.Z == o.Z) continue;
                    for (int end = -1; end <= 1; end += 2)
                    {
                        ObjectField.WalkSpot(q, 0, 0, end * 0.5f * Structures.WalkLengthM(q.Variant), out float qx, out float qy, out float qz);
                        if ((qx - x) * (qx - x) + (qy - y) * (qy - y) + (qz - z) * (qz - z) < WalkRailNearM * WalkRailNearM) return false;
                    }
                }
                bool Near(in ObjectField.WalkPoint p) => (p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y) + (p.Z - z) * (p.Z - z) < WalkEndProbeM * WalkEndProbeM;
            }
            return trail;
        }

        static float WalkPast(in WalkLog a, in WalkLog b, out float x, out float z)
        {
            x = z = 0f;
            float ax = a.Bx - a.Ax, az = a.Bz - a.Az, bx = b.Bx - b.Ax, bz = b.Bz - b.Az, det = ax * bz - az * bx, la = (float)Math.Sqrt(ax * ax + az * az), lb = (float)Math.Sqrt(bx * bx + bz * bz);
            if (Math.Abs(det) < 1e-6f) return 0f;
            float dx = b.Ax - a.Ax, dz = b.Az - a.Az, t = (dx * bz - dz * bx) / det, u = (dx * az - dz * ax) / det;
            if (t < 0f || t > 1f || u < 0f || u > 1f || Math.Abs(a.Ay + (a.By - a.Ay) * t - b.Ay - (b.By - b.Ay) * u) > WalkRailNearM) return 0f;
            (x, z) = (a.Ax + ax * t, a.Az + az * t);
            return Math.Min(Math.Min(t, 1f - t) * la, Math.Min(u, 1f - u) * lb) * Math.Abs(det) / (la * lb);
        }

        static string WalkApproach(ObjectInstance[] pieces, List<WalkLog> logs, ObjectField.WalkPoint end)
        {
            float best = float.MaxValue, ex = 0f, ey = 0f, ez = 0f, hx = 0f, hz = 0f;
            for (int i = 0; i < pieces.Length; i++)
            {
                if (Structures.WalkHoldOf(pieces[i].Variant) < 0) continue;
                for (int side = -1; side <= 1; side += 2)
                {
                    ObjectField.WalkSpot(pieces[i], 0, 0, side * 0.5f * Structures.WalkLengthM(pieces[i].Variant), out float x, out float y, out float z);
                    float d = (x - end.X) * (x - end.X) + (z - end.Z) * (z - end.Z);
                    if (d >= best || Math.Abs(y - end.Y) > 1f) continue;
                    ObjectField.WalkHeading(pieces[i], side > 0, out hx, out hz);
                    (best, ex, ey, ez, hx, hz) = (d, x, y, z, side * hx, side * hz);
                }
            }
            if (best > WalkEndProbeM * WalkEndProbeM) return null;
            for (int k = -WalkApproaches; k <= WalkApproaches; k++)
            {
                float off = WalkApproachWide * k / WalkApproaches, l = (float)Math.Sqrt(1f + off * off), dx = (hx - hz * off) / l, dz = (hz + hx * off) / l;
                for (float t = 0f; t <= WalkApproachM; t += WalkCrossStepM)
                    foreach (var log in logs)
                        if (Math.Abs(log.Ay - ey) < Walk.Height && ObjectField.PointSegment2(ex + dx * t, ez + dz * t, log.Ax, log.Az, log.Bx, log.Bz) < Walk.Radius * Walk.Radius) return $"has a railing in the way of a walker at its end {ex:F1},{ez:F1}";
            }
            return null;
        }

        public static float WalkBuried(ObjectField field, in ObjectInstance o, float half, out float x, out float z)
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
