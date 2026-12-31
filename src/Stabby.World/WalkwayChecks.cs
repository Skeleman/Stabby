using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class WorldChecks
    {
        public const float WalkHoleM = 0.3f, WalkEndStepM = ObjectField.StepRiseMax + 0.02f, WalkBuriedM = 0.02f, WalkGradeMost = 0.65f, WalkEndProbeM = 0.5f, WalkCrossStepM = 0.1f, WalkCrossNearM = 0.45f, WalkCrossFallM = 0.4f, WalkCrookedMost = 0.06f;
        const int WalkCrossSteps = 120;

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
            string crooked = WalkCrooked(pieces, ends);
            if (crooked != null) return crooked;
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
