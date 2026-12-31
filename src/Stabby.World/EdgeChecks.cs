using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class WorldChecks
    {
        public const float EdgeSlackM = ObjectField.WallBankM, EdgeSinkM = ObjectField.WallNearM, EdgeNearM = 0.45f, EdgeLineM = 0.05f, EdgeJoinM = 0.25f;

        public static string EdgeFault(EditGrid grid, ObjectField field)
        {
            foreach (var fault in EdgeFaults(grid, field)) return fault;
            return null;
        }

        public static IEnumerable<string> EdgeFaults(EditGrid grid, ObjectField field)
        {
            var pads = field.EdgePads;
            var ground = new DetailGround { Detail = field.GroundDetail };
            var near = new Dictionary<(int, int), List<ObjectInstance>>();
            var byPad = new Dictionary<int, List<ObjectInstance>>();
            foreach (var p in field.EdgeWalls)
            {
                var o = p.Piece;
                if (o.Variant == ObjectField.PadSpoilVariant)
                {
                    if (field.OnStep(o.X, o.Z, ObjectField.PadSpoilReach * o.Size - 0.02f)) yield return $"soil heap at {o.X:F0},{o.Z:F0} lies on a road step";
                    continue;
                }
                if (!byPad.TryGetValue(p.Pad, out var l)) byPad[p.Pad] = l = new List<ObjectInstance>();
                l.Add(o);
                int reach = (int)Math.Ceiling(0.5f * ObjectField.WallWidth(o) + EdgeNearM), gx = (int)Math.Floor(o.X), gz = (int)Math.Floor(o.Z);
                for (int z = gz - reach; z <= gz + reach; z++)
                    for (int x = gx - reach; x <= gx + reach; x++)
                    {
                        if (!near.TryGetValue((x, z), out var held)) near[(x, z)] = held = new List<ObjectInstance>();
                        held.Add(o);
                    }
                for (int k = -2; k <= 2; k++)
                {
                    ObjectField.Rotate(o, 0.25f * k * ObjectField.WallWidth(o), 0, 0.05f, out float dx, out _, out float dz);
                    if (field.EdgeCrossed(pads[p.Pad], o.X + dx, o.Z + dz, 0f)) yield return $"retaining wall at {o.X:F0},{o.Z:F0} stands in a road";
                }
                if (Fronts(field, pads[p.Pad], p.Side, o)) { yield return $"retaining wall at {o.X:F0},{o.Z:F0} stands in front of a cut"; continue; }
                if (OffLine(pads[p.Pad], p.Side, o)) yield return $"retaining wall at {o.X:F0},{o.Z:F0} leaves the line of its bed";
                if (Clear(field, pads[p.Pad], p.Side, o)) yield return $"retaining wall at {o.X:F0},{o.Z:F0} stands clear of its bed";
                if (Idle(field, pads[p.Pad], o)) yield return $"retaining wall at {o.X:F0},{o.Z:F0} holds back nothing";
                if (Banked(field, pads[p.Pad], p.Side, o)) yield return $"retaining wall at {o.X:F0},{o.Z:F0} stands behind the bank of its bed";
                if (Coarse(field, pads[p.Pad], o)) yield return $"ground at {o.X:F0},{o.Z:F0} is meshed too coarsely to end behind its retaining wall";
            }
            foreach (var fault in BrokenEnds(field, near)) yield return fault;
            var open = new Dictionary<int, List<ObjectField.EdgeFlight>>();
            foreach (var f in field.EdgeFlights)
            {
                if (!open.TryGetValue(f.Pad, out var l)) open[f.Pad] = l = new List<ObjectField.EdgeFlight>();
                l.Add(f);
                var s = PadSide.Of(pads[f.Pad], f.Side);
                if (!byPad.TryGetValue(f.Pad, out var walls)) continue;
                foreach (var o in walls)
                {
                    float t = (o.X - s.Cx) * s.Tx + (o.Z - s.Cz) * s.Tz, off = (o.X - s.Cx) * s.Ox + (o.Z - s.Cz) * s.Oz;
                    if (Math.Abs(off - s.Reach - FeatureEdit.PadSteepM) < 0.3f && Math.Abs(t - f.T) < 0.5f * (ObjectField.DoorFlightM + ObjectField.WallWidth(o)) - 0.25f) yield return $"retaining wall at {o.X:F0},{o.Z:F0} blocks a door flight";
                }
            }
            var fronts = new HashSet<(int, int, float)>(field.PadDoors(false));
            foreach (var (q, side, t) in field.PadDoors(true))
            {
                var s = PadSide.Of(pads[q], side);
                float off = s.Reach + FeatureEdit.PadSteepM + ObjectField.PadWallProbeM, x = s.X(off, t), z = s.Z(off, t), rise = field.EdgeGround(x, z) - s.Top(pads[q], x, z);
                if (Math.Abs(rise) < EdgeRule.WorkM || rise > 0f && !fronts.Contains((q, side, t))) continue;
                if (rise < 0f && open.TryGetValue(q, out var flights) && flights.Exists(f => f.Side == side && Math.Abs(f.T - t) < 0.1f)) continue;
                yield return $"door at {x:F1},{z:F1} faces a {(rise < 0f ? "drop" : "bank")} of {Math.Abs(rise):F2} m without steps";
            }
            for (int q = 0; q < pads.Length; q++)
            {
                var e = pads[q];
                if (e.Tread || e.PadFills == 0) continue;
                open.TryGetValue(q, out var flights);
                for (int side = 0; side < 4; side++)
                {
                    var s = PadSide.Of(e, side);
                    if (!s.Fill) continue;
                    float foot = s.Reach + FeatureEdit.PadSteepM, probe = foot + ObjectField.PadWallProbeM;
                    for (float t = s.Lo + 0.5f * ObjectField.EdgeStepM; t < s.Hi; t += ObjectField.EdgeStepM)
                    {
                        float x = s.X(probe, t), z = s.Z(probe, t), top = s.Top(e, x, z);
                        float y = Walk.Surface(ground, grid.Cell(x, z), Features.LatticeStepM, x, z, top + 1f, top - e.H - 1f);
                        if (top - y <= EdgeRule.WorkM + EdgeSlackM) continue;
                        float fx = s.X(foot, t), fz = s.Z(foot, t);
                        if (near.TryGetValue(((int)Math.Floor(fx), (int)Math.Floor(fz)), out var held) && Held(held, fx, fz, top - field.RunOutFall(e, s, t), y)) continue;
                        if (flights != null && flights.Exists(f => f.Side == side && Math.Abs(f.T - t) <= 0.5f * ObjectField.DoorFlightM + 0.25f)) continue;
                        if (Open(field, e, q, s, foot, t, top)) continue;
                        yield return $"fill edge at {x:F1},{z:F1} drops {top - y:F2} m without a retaining wall";
                    }
                }
            }
            foreach (var fault in CutFaults(grid, field)) yield return fault;
            foreach (var fault in PavedCuts(grid, field)) yield return fault;
        }

        static bool Coarse(ObjectField field, in FeatureEdit e, in ObjectInstance o)
        {
            if (e.Fine || !Structures.PadCoped(o.Variant)) return false;
            e.PadGap(o.X, o.Z, out float top);
            return top - field.GroundAt(o.X, o.Z) > EdgeRule.WorkM + EdgeSlackM;
        }

        static IEnumerable<string> PavedCuts(EditGrid grid, ObjectField field)
        {
            var pads = field.EdgePads;
            var ground = new DetailGround { Detail = field.GroundDetail };
            foreach (var plan in field.TownPlans())
                for (int q = 0; q < pads.Length && plan.Grounds != null; q++)
                {
                    var e = pads[q];
                    if (e.Tread || e.PadCuts == 0) continue;
                    var over = Array.FindAll(plan.Grounds, g => g.HalfWidth != ObjectField.LinkHalfM && Math.Max(g.X0, g.X1) + g.HalfWidth > e.MinX && Math.Min(g.X0, g.X1) - g.HalfWidth < e.MaxX && Math.Max(g.Z0, g.Z1) + g.HalfWidth > e.MinZ && Math.Min(g.Z0, g.Z1) - g.HalfWidth < e.MaxZ);
                    if (over.Length == 0) continue;
                    for (int side = 0; side < 4; side++)
                    {
                        var s = PadSide.Of(e, side);
                        if (!s.Cut) continue;
                        for (float t = s.Lo + 0.5f * ObjectField.EdgeStepM; t < s.Hi; t += ObjectField.EdgeStepM)
                            for (float off = s.Reach; off < s.Reach + e.PadFaceRun; off += 0.5f * ObjectField.PaveProbeM)
                            {
                                float mid = off + 0.5f * ObjectField.PaveProbeM, x = s.X(mid, t), z = s.Z(mid, t);
                                if (!Array.Exists(over, g => g.Distance(x, z) < g.HalfWidth - 0.5f * RoadSegment.GroundLapM)) continue;
                                float low = Drawn(off, out float lowWas), high = Drawn(off + ObjectField.PaveProbeM, out float highWas);
                                if (!ObjectField.OnCut(high, highWas, low, lowWas, EdgeRule.WorkM)) continue;
                                yield return $"paving at {x:F1},{z:F1} climbs a cut face of {high - low:F2} m";
                                break;

                                float Drawn(float o, out float was)
                                {
                                    float px = s.X(o, t), pz = s.Z(o, t);
                                    was = ground.HeightAt(px, pz);
                                    return Walk.Surface(ground, grid.Cell(px, pz), Features.LatticeStepM, px, pz, was + 1f, was - e.H - 1f);
                                }
                            }
                    }
                }
        }

        static IEnumerable<string> BrokenEnds(ObjectField field, Dictionary<(int, int), List<ObjectInstance>> near)
        {
            foreach (var p in field.EdgeWalls)
            {
                var o = p.Piece;
                if (!Structures.PadCoped(o.Variant)) continue;
                for (int end = -1; end <= 1; end += 2)
                {
                    ObjectField.Rotate(o, 0.5f * end * ObjectField.WallWidth(o), 0, 0, out float dx, out float dy, out float dz);
                    float x = o.X + dx, z = o.Z + dz, flat = (float)Math.Sqrt(dx * dx + dz * dz);
                    float inward = end * ObjectField.WallInM / flat;
                    if (field.WallRests(x, z, dx / flat, dz / flat, o.Y + dy - EdgeRule.TinyM - EdgeSinkM) || Meets(x, z, b => Joins(b, x, o.Y + dy, z)) || field.WallBarred(p.Pad, x, z, dx / flat, dz / flat, -end * dz / flat, end * dx / flat, EdgeNearM) || Meets(o.X - dx, o.Z - dz, b => Turns(b, dx / flat, dz / flat) && Joins(b, o.X - dx, o.Y - dy, o.Z - dz)) && field.WallRests(x + inward * dz, z - inward * dx, dx / flat, dz / flat, o.Y + dy - EdgeRule.TinyM - EdgeSinkM)) continue;
                    yield return $"retaining wall at {x:F1},{z:F1} breaks off without an end";
                }

                bool Meets(float x, float z, Predicate<ObjectInstance> joins) => near.TryGetValue(((int)Math.Floor(x), (int)Math.Floor(z)), out var held) && held.Exists(b => !b.Equals(o) && joins(b));
            }
        }

        static bool Turns(in ObjectInstance o, float dx, float dz)
        {
            ObjectField.Rotate(o, 1, 0, 0, out float ux, out _, out float uz);
            return Math.Abs(ux * dx + uz * dz) < 0.5f && Structures.PadCoped(o.Variant);
        }

        static bool Joins(in ObjectInstance o, float x, float y, float z)
        {
            if (!Structures.PadCoped(o.Variant)) return false;
            ObjectField.Rotate(o, 1, 0, 0, out float ux, out float uy, out float uz);
            float dx = x - o.X, dz = z - o.Z, flat = ux * ux + uz * uz, half = 0.5f * ObjectField.WallWidth(o), t = Math.Max(-half, Math.Min(half, (dx * ux + dz * uz) / flat));
            dx -= t * ux;
            dz -= t * uz;
            return dx * dx + dz * dz <= EdgeJoinM * EdgeJoinM && o.Y + t * uy >= y - EdgeRule.WorkM - EdgeSlackM;
        }

        static IEnumerable<string> CutFaults(EditGrid grid, ObjectField field)
        {
            var pads = field.EdgePads;
            var ground = new DetailGround { Detail = field.GroundDetail };
            for (int q = 0; q < pads.Length; q++)
            {
                var e = pads[q];
                if (e.Tread) continue;
                for (int side = 0; side < 4; side++)
                {
                    var s = PadSide.Of(e, side);
                    float probe = s.Reach + ObjectField.PadProbeM;
                    for (float t = s.Lo + 0.5f * ObjectField.EdgeStepM; t < s.Hi; t += ObjectField.EdgeStepM)
                    {
                        float x = s.X(probe, t), z = s.Z(probe, t), top = s.Top(e, x, z), rise = field.GroundAt(x, z) - top;
                        if (rise <= EdgeRule.WorkM + EdgeSlackM) continue;
                        if (!s.Cut && (field.EdgeCovered(q, x, z, top) || field.EdgeCrossed(e, x, z, ObjectField.EdgeGapM)) || Faced(grid, field, ground, e, s, t, rise)) continue;
                        yield return $"cut edge at {x:F1},{z:F1} rises {rise:F2} m with an untreated face";
                    }
                }
            }
        }

        static bool Faced(EditGrid grid, ObjectField field, DetailGround ground, in FeatureEdit e, in PadSide s, float t, float rise)
        {
            for (int k = 1; k <= 3; k++)
            {
                float off = s.Reach + 0.25f * k * e.PadFaceRun, x = s.X(off, t), z = s.Z(off, t), was = field.GroundAt(x, z), bare = 0f;
                var cell = grid.Cell(x, z);
                float cover = was - Walk.Surface(ground, cell, Features.LatticeStepM, x, z, was + 1f, was - rise - 1f);
                if (cover <= FeatureEdit.PadScarFullM) continue;
                for (int i = 0; i < cell.Count; i++)
                {
                    var c = cell.At(i);
                    float scar = c.PadScar(x, z, cover, out _);
                    bare = Math.Max(bare, c.Tilled && scar >= 0f ? 1f : scar);
                }
                if (bare < 1f - EdgeSinkM) return false;
            }
            return true;
        }

        static bool Fronts(ObjectField field, in FeatureEdit e, int side, in ObjectInstance o)
        {
            var s = PadSide.Of(e, side);
            float t = (o.X - s.Cx) * s.Tx + (o.Z - s.Cz) * s.Tz, top = s.Top(e, o.X, o.Z);
            if (o.Y <= top + EdgeSlackM) return false;
            float back = s.Reach + e.PadFaceRun;
            return field.EdgeGround(s.X(back, t), s.Z(back, t)) - top > EdgeRule.WorkM;
        }

        static bool OffLine(in FeatureEdit e, int side, in ObjectInstance o)
        {
            var s = PadSide.Of(e, side);
            ObjectField.Rotate(o, 0.5f * ObjectField.WallWidth(o), 0, 0, out float dx, out float dy, out float dz);
            float t = (o.X - s.Cx) * s.Tx + (o.Z - s.Cz) * s.Tz, run = dx * s.Tx + dz * s.Tz;
            return Math.Abs(s.Line(e, t + run) - s.Line(e, t - run) - 2f * dy) > EdgeLineM;
        }

        static bool Clear(ObjectField field, in FeatureEdit e, int side, in ObjectInstance o)
        {
            var s = PadSide.Of(e, side);
            ObjectField.Rotate(o, 0.5f * ObjectField.WallWidth(o), 0, 0, out float dx, out _, out float dz);
            return o.Y > s.Line(e, (o.X - s.Cx) * s.Tx + (o.Z - s.Cz) * s.Tz) - ObjectField.EdgeIdleM && field.WallClear(e, s, o.X - dx, o.Z - dz, o.X + dx, o.Z + dz);
        }

        static bool Banked(ObjectField field, in FeatureEdit e, int side, in ObjectInstance o)
        {
            ObjectField.Rotate(o, 0.5f * ObjectField.WallWidth(o), 0, 0, out float dx, out _, out float dz);
            return field.WallBanked(e, PadSide.Of(e, side), o.X - dx, o.Z - dz, o.X + dx, o.Z + dz);
        }

        static bool Idle(ObjectField field, in FeatureEdit e, in ObjectInstance o)
        {
            e.PadGap(o.X, o.Z, out float top);
            if (o.Y < top - ObjectField.EdgeIdleM) return false;
            for (int k = -1; k <= 1; k++)
            {
                ObjectField.Rotate(o, 0.4f * k * ObjectField.WallWidth(o), 0, 0, out float dx, out _, out float dz);
                for (int a = 0; a < 16; a++)
                {
                    float r = ObjectField.EdgeSetM + (a < 8 ? ObjectField.EdgeStepM : ObjectField.PadWallProbeM + ObjectField.FootStepM);
                    if (top - field.EdgeGround(o.X + dx + r * ObjectField.FootX[a & 7], o.Z + dz + r * ObjectField.FootX[(a + 2) & 7]) > EdgeSinkM) return false;
                }
            }
            return true;
        }

        static bool Open(ObjectField field, in FeatureEdit e, int q, in PadSide s, float foot, float t, float top)
        {
            for (int k = -2; k <= 2; k++)
            {
                float u = t + 0.5f * k * ObjectField.EdgeStepM, x = s.X(foot, u), z = s.Z(foot, u);
                if (Math.Abs(k) < 2 && field.EdgeCovered(q, x, z, top) || field.EdgeCrossed(e, x, z, ObjectField.EdgeGapM + 0.1f) || field.BedGap(e, s, u - 0.5f * ObjectField.EdgeStepM, u + 0.5f * ObjectField.EdgeStepM, ObjectField.EdgeBackM) > EdgeRule.TinyM) return true;
            }
            return false;
        }

        static bool Held(List<ObjectInstance> walls, float x, float z, float top, float ground)
        {
            float hi = float.MinValue, lo = float.MaxValue;
            foreach (var o in walls)
            {
                float dx = x - o.X, dz = z - o.Z, half = 0.5f * ObjectField.WallWidth(o) + 0.1f;
                if (dx * dx + dz * dz > half * half + EdgeNearM * EdgeNearM) continue;
                ObjectField.Rotate(o, 1, 0, 0, out float ux, out float uy, out float uz);
                float across = -dx * uz + dz * ux, along = dx * ux + dz * uz, flat = (float)Math.Sqrt(Math.Max(1e-6f, ux * ux + uz * uz));
                if (Math.Abs(across / flat) > EdgeNearM || Math.Abs(along / flat) > half) continue;
                float y = o.Y + along / (flat * flat) * uy;
                hi = Math.Max(hi, y);
                lo = Math.Min(lo, y - o.Size);
            }
            return hi >= top - EdgeSlackM && lo <= ground - EdgeSinkM;
        }
    }
}
