using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class WorldChecks
    {
        public const float WallHollowM = EdgeRule.RockShowM;
        public const float WallWalkM = 2f * Walk.Radius;
        const float WallAlongside = 0.8f, WallEachM = 0.25f;
        static readonly float[] WallOnM = { 0.4f, 0.75f, 1.25f };
        internal static readonly float[] WallBehindM = { 0.35f, 0.6f, 0.9f };

        static IEnumerable<string> ShortWalls(ObjectField field, Dictionary<(int, int), List<ObjectInstance>> near, Dictionary<int, List<ObjectField.EdgeFlight>> open)
        {
            foreach (var p in field.EdgeWalls)
            {
                var o = p.Piece;
                if (!Structures.PadCoped(o.Variant)) continue;
                for (int end = -1; end <= 1; end += 2)
                {
                    ObjectField.Rotate(o, 0.5f * end * ObjectField.WallWidth(o), 0, 0, out float dx, out float dy, out float dz);
                    float flat = (float)Math.Sqrt(dx * dx + dz * dz), wx = dx / flat, wz = dz / flat, ox = -end * wz, oz = end * wx, x = o.X + dx, y = o.Y + dy, z = o.Z + dz;
                    if (y - field.EdgeGround(x + ObjectField.WallFrontM * ox, z + ObjectField.WallFrontM * oz) <= EdgeRule.WorkM) continue;
                    float bank = 0f;
                    foreach (float r in WallOnM) bank = Math.Max(bank, BankOn(x + r * wx, y, z + r * wz, ox, oz));
                    if (bank > 0f) yield return $"retaining wall at {x:F1},{z:F1} stops while its bank goes on {bank:F2} m tall";
                }
            }

            float BankOn(float x, float y, float z, float ox, float oz)
            {
                float most = 0f;
                foreach (int q in field.EdgePadsAt(x, z))
                {
                    var e = field.EdgePads[q];
                    if (e.Tread) continue;
                    for (int side = 0; side < 4; side++)
                    {
                        var s = PadSide.Of(e, side);
                        float t = (x - s.Cx) * s.Tx + (z - s.Cz) * s.Tz, foot = s.Reach + FeatureEdit.PadSteepM, off = (x - s.Cx) * s.Ox + (z - s.Cz) * s.Oz - foot + ObjectField.EdgeSetM, top = s.Line(e, t);
                        if (s.Ox * ox + s.Oz * oz < WallAlongside || t < s.Lo || t > s.Hi || Math.Abs(off) > EdgeNearM || Math.Abs(top - y) > EdgeRule.WorkM) continue;
                        float px = s.X(foot + ObjectField.PadWallProbeM, t), pz = s.Z(foot + ObjectField.PadWallProbeM, t), low = field.EdgeGround(px, pz), drop = top - low, fx = s.X(foot, t), fz = s.Z(foot, t);
                        if (drop <= Math.Max(most, EdgeRule.WorkM)) continue;
                        if (near.TryGetValue(((int)Math.Floor(fx), (int)Math.Floor(fz)), out var held) && Held(held, fx, fz, top - Math.Max(EdgeRule.RockShowM, field.RunOutFall(e, s, t)), low)) continue;
                        if (open.TryGetValue(q, out var flights) && flights.Exists(f => f.Side == s.Side && Math.Abs(f.T - t) <= 0.5f * ObjectField.DoorFlightM + 0.25f)) continue;
                        if (!field.EdgeOpen(e, q, s, foot, t, top) && !field.OnWalkway(fx, fz, 0f)) most = drop;
                    }
                }
                return most;
            }
        }

        static IEnumerable<string> Hollows(EditGrid grid, ObjectField field)
        {
            var ground = new DetailGround { Detail = field.GroundDetail };
            foreach (var p in field.EdgeWalls)
            {
                var o = p.Piece;
                if (!Structures.PadCoped(o.Variant)) continue;
                var e = field.EdgePads[p.Pad];
                var s = PadSide.Of(e, p.Side);
                ObjectField.Rotate(o, 1, 0, 0, out float ux, out float uy, out float uz);
                float flat = (float)Math.Sqrt(ux * ux + uz * uz), ox = -uz / flat, oz = ux / flat, worst = 0f, wx = 0f, wz = 0f;
                int n = Math.Max(1, (int)Math.Round(ObjectField.WallWidth(o) / WallEachM));
                for (int k = 0; k < n; k++)
                    foreach (float r in WallBehindM)
                    {
                        float t = ((k + 0.5f) / n - 0.5f) * ObjectField.WallWidth(o), x = o.X + t * ux - r * ox, z = o.Z + t * uz - r * oz;
                        if (e.PadGap(x, z, out float bed) > FeatureEdit.PadSteepM || (x - s.Cx) * s.Ox + (z - s.Cz) * s.Oz < -s.Reach) continue;
                        float top = Math.Min(bed, o.Y + t * uy), low = top - Walk.Surface(ground, grid.Cell(x, z), Features.LatticeStepM, x, z, top + 1f, top - e.H - 1f);
                        if (low > worst) (worst, wx, wz) = (low, x, z);
                    }
                if (worst > WallHollowM) yield return $"ground at {wx:F1},{wz:F1} lies {worst:F2} m below the top of the retaining wall before it";
            }
        }

        static IEnumerable<string> Slots(EditGrid grid, ObjectField field)
        {
            var ground = new DetailGround { Detail = field.GroundDetail };
            var all = new List<WallBox>();
            var bins = new Dictionary<(int, int), List<int>>();
            var pairs = new HashSet<(int, int)>();
            foreach (var p in field.EdgeWalls)
            {
                var o = p.Piece;
                if (!Structures.PadCoped(o.Variant)) continue;
                ObjectField.Rotate(o, 0.5f * ObjectField.WallWidth(o), 0, 0, out float dx, out float dy, out float dz);
                float half = (float)Math.Sqrt(dx * dx + dz * dz), reach = half + WallWalkM;
                var w = new WallBox(o.X - dx, o.Y - dy, o.Z - dz, o.X + dx, o.Y + dy, o.Z + dz, Structures.PadTooth(o.Variant / Structures.PadPieces), Structures.PadLap);
                for (int z = (int)Math.Floor(o.Z - reach); z <= (int)Math.Floor(o.Z + reach); z++)
                    for (int x = (int)Math.Floor(o.X - reach); x <= (int)Math.Floor(o.X + reach); x++)
                    {
                        if (!bins.TryGetValue((x, z), out var l)) bins[(x, z)] = l = new List<int>();
                        foreach (int k in l) pairs.Add((k, all.Count));
                        l.Add(all.Count);
                    }
                all.Add(w);
            }
            foreach (var (i, j) in pairs)
                if (all[i].Twice(all[j], out float x, out float z) is var twice && twice > ObjectField.WallLegM + ObjectField.WallNearM) yield return $"two retaining walls stand in one place for {twice:F2} m at {x:F1},{z:F1}";
            var run = new int[all.Count];
            for (int i = 0; i < run.Length; i++) run[i] = i;
            foreach (var (i, j) in pairs)
                if (Run(i) != Run(j) && WallBox.Gap(all[i], all[j], WallBox.SetM, out _, out _) <= WallBox.ShutM) run[Run(i)] = Run(j);
            var found = new SortedDictionary<(int, int), (float gap, float drop, float x, float z)>();
            foreach (var (i, j) in pairs)
            {
                int a = Math.Min(Run(i), Run(j)), b = Math.Max(Run(i), Run(j));
                if (a == b) continue;
                float gap = WallBox.Gap(all[i], all[j], 0f, out var p, out var q), top = Math.Min(all[i].Top(p.x, p.z), all[j].Top(q.x, q.z)), most = float.MinValue;
                if (gap >= WallWalkM - WallBox.ShutM || found.TryGetValue((a, b), out var was) && was.gap <= gap) continue;
                for (int k = 1; k <= 3; k++)
                {
                    float x = p.x + 0.25f * k * (q.x - p.x), z = p.z + 0.25f * k * (q.z - p.z);
                    most = Math.Max(most, Walk.Surface(ground, grid.Cell(x, z), Features.LatticeStepM, x, z, top + 1f, top - WallWalkM));
                }
                if (top - most > EdgeRule.TinyM) found[(a, b)] = (gap, top - most, 0.5f * (p.x + q.x), 0.5f * (p.z + q.z));
            }
            foreach (var s in found.Values) yield return $"open slot {s.gap:F2} m wide and {s.drop:F2} m deep between two retaining walls at {s.x:F1},{s.z:F1}";

            int Run(int i)
            {
                while (run[i] != i) i = run[i] = run[run[i]];
                return i;
            }
        }
    }
}
