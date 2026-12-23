using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class RockSlabs
    {
        public const float CrackTurnDeg = 5f, CrackTurnSpread = 14f, CrackCutLo = 0.3f, CrackCutHi = 0.7f, CellSliver = 3.5f, CellLeastM = 0.9f, CellRoughShare = 0.09f, CellRoughMost = 0.32f;
        public const float FallAsked = 0.25f, FallDepthM = 0.03f, FallCellShare = 0.004f, FallTail = 0.8f, FallHighShare = 0.14f, FallPick = 6f, FallWetM = 5f, FallTiltDeg = 22f, FallSpotM = 1.5f, FallLineM = 3f, FallSkinM = 1.5f, FallSkinShare = 0.4f, FallLipM = 5f, FallCornerM = 8f, FallDropM = 4f, FallSoftShare = 0.85f, FallNamed = 0.3f, FallSliding = 0.08f, FallFinM = 3.5f, FallRoofM = 2f, FallRoughMost = 0.45f;
        public const float RockLeastM3 = 1.2f, RockTail = 0.9f, RockMostM3 = 45f, RunWide = 0.9f, RunOut = 1.5f, RunOutM = 3f, RunRiseM = 2f;
        public const int CrackTries = 16, FallTries = 60, FallBlank = 24, FallFound = 4, FallMisses = 60, RockMost = 60, RunTries = 10;

        [Flags]
        public enum FallCause { None = 0, Lip = 1, Corner = 2, Undercut = 4, Water = 8, Support = 16, Bulge = 32, Foot = 64 }

        sealed class CrackSets
        {
            const int CrackCorners = 120;
            readonly ulong key;
            readonly float level;
            readonly Plane[] raw = new Plane[3];
            public readonly Plane[] Axis = new Plane[3];
            public readonly float[] SpacingM = new float[3], Spread = new float[3], Length = new float[3];
            public readonly float Rough;
            readonly float[] vx = new float[CrackCorners], vy = new float[CrackCorners], vz = new float[CrackCorners];

            public CrackSets(Joints sets, int body, FormationDef f, float level)
            {
                this.level = level;
                key = Rng.Mix((ulong)(uint)body * 0x100000001UL ^ sets.BodySeed);
                Rough = Rng.Mix(key ^ 4) >> 40;
                int steep = 0;
                for (int k = 0; k < f.Fractures.Count; k++)
                {
                    var j = sets.Set(body, f.Fractures[k], k);
                    int s = f.Fractures[k].Gentle ? 2 : Math.Min(1, steep++);
                    raw[s] = s == 2 ? new Plane { X = -j.SlopeX, Y = 1f, Z = -j.SlopeZ } : new Plane { X = -j.Z, Y = j.Lean, Z = j.X };
                    SpacingM[s] = j.SpacingM;
                    Spread[s] = j.Spread;
                }
                for (int s = 0; s < 3; s++)
                {
                    var n = raw[s];
                    float l = Length[s] = (float)Math.Sqrt(n.X * n.X + n.Y * n.Y + n.Z * n.Z);
                    Axis[s] = new Plane { X = n.X / l, Y = n.Y / l, Z = n.Z / l };
                }
            }

            public void Cracks(int s, float x, float y, float z, float reach, List<(float At, ulong Key)> into)
            {
                into.Clear();
                float Flat(int q) => (raw[q].X * x + raw[q].Y * y + raw[q].Z * z + (q == 2 ? level : 0f)) / SpacingM[q];
                float a = Flat(0), b = Flat(1), up = Flat(2);
                RockRelief.Bend(key, Spread[0], Spread[1], up, ref a, ref b);
                int i = RockRelief.Group(a, key ^ RockRelief.AKey, out _);
                ulong keyB = RockRelief.Within(key, i);
                int j = RockRelief.Group(b, keyB, out _);
                ulong flat = key ^ RockRelief.CKey ^ Rng.Mix((ulong)(uint)i << 32 | (uint)j), own = s == 0 ? key ^ RockRelief.AKey : s == 1 ? keyB : flat;
                float u = s == 0 ? a : s == 1 ? b : up;
                int other = s == 2 ? 0 : RockRelief.Layer(up, flat, RockRelief.ShutBase + RockRelief.ShutSpread * Spread[2]);
                for (int k = (int)Math.Floor(u) - 1; k <= (int)Math.Floor(u) + 2; k++)
                {
                    float at = (RockRelief.Edge(own, k, other) - u) * SpacingM[s] / Length[s];
                    if (Math.Abs(at) <= reach) into.Add((at, Rng.Mix(own ^ (ulong)(uint)k * 0x9E3779B97F4A7C15UL)));
                }
            }

            public Plane Turned(int s, ref Rng r) => Lean(Axis[s], Axis[(s + 1) % 3], Axis[(s + 2) % 3], CrackTurnDeg + CrackTurnSpread * Spread[s], ref r);

            public bool Cut(Poly p, ref Rng r, out Poly one, out Poly two)
            {
                one = two = null;
                int m = Corners(p.P, p.N, vx, vy, vz);
                if (m < 4) return false;
                float most = Math.Max(CellSliver, Sliver(p.Copy()));
                for (int t = 0; t < CrackTries; t++)
                {
                    int s = 0;
                    float best = -1f;
                    for (int q = 0; q < 3; q++)
                    {
                        Width(Axis[q].X, Axis[q].Y, Axis[q].Z, vx, vy, vz, m, out float a, out float b);
                        float v = (b - a) * r.Range(0.6f, 1.4f);
                        if (v > best) { best = v; s = q; }
                    }
                    var n = Lean(Axis[s], Axis[(s + 1) % 3], Axis[(s + 2) % 3], 2f * CrackTurnDeg + CrackTurnSpread * Spread[s], ref r);
                    Width(n.X, n.Y, n.Z, vx, vy, vz, m, out float lo, out float hi);
                    n.O = lo + r.Range(CrackCutLo, CrackCutHi) * (hi - lo);
                    one = p.Copy();
                    one.Raw(n.X, n.Y, n.Z, n.O);
                    two = p.Copy();
                    two.Raw(-n.X, -n.Y, -n.Z, -n.O);
                    if (Sliver(one) <= most && Sliver(two) <= most && Math.Max(Sliver(one), Sliver(two)) < float.MaxValue) return true;
                }
                return false;
            }

            static Plane Lean(Plane n, Plane u, Plane v, float deg, ref Rng r)
            {
                float t = FMath.Radians(deg), k = FMath.Sin(t) / FMath.Cos(t);
                return Unit(n, u, v, k * r.Range(-1f, 1f), k * r.Range(-1f, 1f));
            }

            public static Plane Unit(Plane n, Plane u, Plane v, float p, float q)
            {
                float x = n.X + p * u.X + q * v.X, y = n.Y + p * u.Y + q * v.Y, z = n.Z + p * u.Z + q * v.Z, l = (float)Math.Sqrt(x * x + y * y + z * z);
                return new Plane { X = x / l, Y = y / l, Z = z / l };
            }

            static float Sliver(Poly p)
            {
                float[] x = new float[CrackCorners], y = new float[CrackCorners], z = new float[CrackCorners];
                if (Trim(p, x, y, z) < 4 || p.N < 4 || p.N > FeatureEdit.BlockMost) return float.MaxValue;
                return Centre(p.Copy(), x, y, z, out _, out float diag, out float thin) && thin >= CellLeastM ? diag / thin : float.MaxValue;
            }

            public float Volume(Poly p)
            {
                int m = Corners(p.P, p.N, vx, vy, vz);
                if (m < 4) return 0f;
                float mx = 0f, my = 0f, mz = 0f, sum = 0f;
                for (int v = 0; v < m; v++) { mx += vx[v] / m; my += vy[v] / m; mz += vz[v] / m; }
                for (int k = 0; k < p.N; k++) sum += Area(p.P[k], vx, vy, vz, m) * Math.Max(0f, p.P[k].O - p.P[k].X * mx - p.P[k].Y * my - p.P[k].Z * mz) / 3f;
                return sum;
            }

            public int Pick(Poly p, float roll)
            {
                int m = Corners(p.P, p.N, vx, vy, vz);
                float sum = 0f;
                for (int k = 0; k < p.N; k++) sum += Area(p.P[k], vx, vy, vz, m);
                roll *= sum;
                for (int k = 0; k < p.N; k++)
                    if ((roll -= Area(p.P[k], vx, vy, vz, m)) <= 0f) return k;
                return p.N - 1;
            }
        }

        sealed class FallSpot
        {
            public float X, Y, Z, Hx, Hz, Top, Foot, FootX, FootZ, Wet, Score;
            public FallCause Cause;
            public bool Gone, Tried;
        }

        sealed class Bite
        {
            public Poly Poly;
            public FeatureEdit Scar;
            public FallCause Cause;
            public Plane Out;
            public FallSpot At;
            public float Volume, Fit;

            public bool Holds(float x, float y, float z, float slack) => Scar.Curved ? Scar.BlockSdf(x, y, z) <= slack : Within(Poly, x - Poly.Cx, y - Poly.Cy, z - Poly.Cz, slack);
        }

        public static List<List<FeatureEdit>> FallsOf(GeneratedWorld w, TerrainDetail detail, List<FeatureEdit> taken, Action<string> say)
        {
            var mass = RockMass.Of(w);
            var sets = new Joints(w.Config.Seed);
            ulong root = Rng.Stream(w.Config.Seed, "rock-blocks").NextU64();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var walls = Walls(w, detail, mass, taken);
            long traced = clock.ElapsedMilliseconds;
            var made = new List<List<FeatureEdit>>[walls.Count];
            var said = new string[walls.Count];
            var took = new long[walls.Count][];
            System.Threading.Tasks.Parallel.For(0, walls.Count, k => made[k] = FallWall(w, detail, mass, sets, walls[k], WallFormation(w, detail, mass, walls[k]), Rng.Mix(root + (ulong)walls[k].Cell), took[k] = new long[4], out said[k]));
            var all = new List<List<FeatureEdit>>();
            foreach (var m in made) all.AddRange(m);
            if (say == null) return all;
            if (walls.Count <= 4) foreach (var t in said) if (t != null) say(t);
            int scars = 0, rocks = 0;
            var sum = new long[4];
            foreach (var t in took) for (int k = 0; k < sum.Length; k++) sum[k] += t[k];
            say(FormattableString.Invariant($"summed over walls: spots {sum[0]} ms, falls {sum[1]} ms, rubble {sum[2]} ms, {sum[3]} misses"));
            foreach (var g in all) foreach (var e in g) if (e.Kind == FeatureEdit.Carve) scars++; else rocks++;
            say(FormattableString.Invariant($"{walls.Count} walls, {all.Count} falls, {scars} scars, {rocks} rocks; trace {traced} ms, falls {clock.ElapsedMilliseconds - traced} ms on {Environment.ProcessorCount} cores"));
            return all;
        }

        static List<FallSpot> Spots(GeneratedWorld w, TerrainDetail detail, RockMass mass, Wall wall, out float area, out float high)
        {
            var spots = new List<FallSpot>();
            area = high = 0f;
            for (int q = 0; q < wall.X.Length - 1; q++)
            {
                float ex = wall.X[q + 1] - wall.X[q], ez = wall.Z[q + 1] - wall.Z[q], el = (float)Math.Sqrt(ex * ex + ez * ez);
                for (float t = 0f; t < el; t += FallLineM)
                {
                    float x = wall.X[q] + t / el * ex, z = wall.Z[q] + t / el * ez, sl = Slope(detail, x, z, BlockTangentM, out float gx, out float gz);
                    if (sl < 0.5f) continue;
                    float hx = -gx / sl, hz = -gz / sl;
                    Foot(detail, x, z, hx, hz, out float run, out float foot);
                    float wetFoot = foot, top = detail.Sample(x, z), back = 0f;
                    bool wet = Wet(w, x, z, hx, hz, run, ref wetFoot);
                    for (; back < BlockLipM; back += 1f)
                    {
                        float h = detail.Sample(x - (back + 1f) * hx, z - (back + 1f) * hz);
                        if (h - top < BlockFlat) break;
                        top = h;
                    }
                    if (top - foot < ThinM) continue;
                    area += FallLineM * (top - foot);
                    high = Math.Max(high, top - foot);
                    float was = top;
                    for (float s = -back; s <= run; s += 1f)
                    {
                        float px = x + s * hx, pz = z + s * hz, y = detail.Sample(px, pz);
                        if (was - y < FallSpotM && s > -back) continue;
                        int parts = Math.Max(1, (int)((was - y) / FallSpotM));
                        for (int k = 1; k <= parts; k++)
                            spots.Add(new FallSpot { X = px - 0.5f * (1f - k / (float)parts) * hx, Y = was + (y - was) * k / parts, Z = pz - 0.5f * (1f - k / (float)parts) * hz, Hx = hx, Hz = hz, Top = top, Foot = foot, FootX = x + run * hx, FootZ = z + run * hz, Wet = wet ? wetFoot : float.MinValue });
                        was = y;
                    }
                }
            }
            return spots;
        }

        static void Reason(GeneratedWorld w, TerrainDetail d, RockMass mass, FallSpot p, bool sheets, ref Rng r)
        {
            if (Slope(d, p.X, p.Z, 2f, out _, out _) < 1f) return;
            float lip = Math.Max(0f, 1f - (p.Top - p.Y) / FallLipM), tx = -p.Hz * FallCornerM, tz = p.Hx * FallCornerM;
            float ix = p.X - 0.5f * p.Hx, iz = p.Z - 0.5f * p.Hz, corner = Math.Max(0f, Math.Min(1f, (p.Y - 0.5f * (d.Sample(ix + tx, iz + tz) + d.Sample(ix - tx, iz - tz))) / (3f * FallDropM)));
            int cell = CellAt(w, p.X, p.Z);
            float hard = cell < 0 ? 0f : mass.Bulk(cell, p.Y + 4f), under = hard <= 0f ? 0f : Math.Max(0f, Math.Min(1f, 2f * (1f - mass.Bulk(cell, p.Y - 4f) / hard)));
            float damp = Math.Max(0f, 1f - Math.Abs(p.Y - p.Wet) / FallWetM);
            if (lip > FallNamed) p.Cause |= FallCause.Lip;
            if (corner > FallNamed) p.Cause |= FallCause.Corner;
            if (under > FallNamed) p.Cause |= FallCause.Undercut;
            if (damp > FallNamed) p.Cause |= FallCause.Water;
            p.Score = 0.6f * lip + 0.8f * corner + 0.9f * under + 0.6f * damp + 0.7f * r.NextFloat();
            if (!sheets) return;
            float bulge = Math.Max(0f, Math.Min(1f, Bulge(d, p) / SheetBulgeM)), low = Math.Max(0f, 1f - (p.Y - p.Foot) / FallLipM);
            if (bulge > FallNamed) p.Cause |= FallCause.Bulge;
            if (low > FallNamed) p.Cause |= FallCause.Foot;
            p.Score += 0.8f * bulge + 0.6f * low;
        }

        static List<List<FeatureEdit>> FallWall(GeneratedWorld w, TerrainDetail detail, RockMass mass, Joints sets, Wall wall, FormationDef formation, ulong key, long[] took, out string said)
        {
            said = null;
            var made = new List<List<FeatureEdit>>();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int last = wall.X.Length - 1, mid = CellAt(w, wall.X[last / 2], wall.Z[last / 2]);
            if (mid < 0 || formation == null) return made;
            var net = new CrackSets(sets, mass.Blocks.Parent(mass.Block(mid)), formation, detail.Offsets == null ? 0f : detail.Offsets[mid]);
            var spots = Spots(w, detail, mass, wall, out float area, out float high);
            if (spots.Count == 0) return made;
            var r = new Rng(key);
            foreach (var p in spots) if (r.NextFloat() < FallAsked) Reason(w, detail, mass, p, formation.SheetM > 0f, ref r);
            long found = clock.ElapsedMilliseconds;
            float goal = area * FallDepthM * formation.Weathering, gone = 0f, tall = FallHighShare * high;
            var bites = new List<Bite>();
            var weight = new double[spots.Count];
            float pad = 1f + Math.Min(RockRelief.PanelHi, RockRelief.PanelShare * Math.Min(net.SpacingM[0], Math.Min(net.SpacingM[1], net.SpacingM[2])));
            int missed = 0;
            while (missed < FallMisses && gone < goal)
            {
                float top = float.MinValue;
                foreach (var p in spots) if (!p.Gone && !p.Tried && p.Cause != FallCause.None) top = Math.Max(top, p.Score);
                if (top == float.MinValue) break;
                double sum = 0;
                for (int k = 0; k < spots.Count; k++) sum += weight[k] = spots[k].Gone || spots[k].Tried || spots[k].Cause == FallCause.None ? 0 : FMath.Exp(FallPick * (spots[k].Score - top));
                double roll = r.NextFloat() * sum;
                int at = 0;
                for (int k = 0; k < weight.Length; k++)
                {
                    if (weight[k] <= 0) continue;
                    at = k;
                    if ((roll -= weight[k]) <= 0) break;
                }
                float want = Math.Min(Math.Min(tall * tall * tall, 0.4f * goal), FallCellShare * net.SpacingM[0] * net.SpacingM[1] * net.SpacingM[2] * (float)FMath.Pow(Math.Max(1e-4f, r.NextFloat()), -1f / FallTail));
                Bite bite = null;
                if (formation.SheetM > 0f) bite = Sheeted(w, detail, mass, bites, spots, spots[at], formation, pad, SheetGoalShare * goal, net.Rough, ref r);
                if (bite == null && (formation.SheetM <= 0f || (spots[at].Cause & (FallCause.Lip | FallCause.Corner)) != 0)) bite = Bitten(w, detail, mass, net, bites, spots, spots[at], want, formation, pad, ref r);
                spots[at].Tried = true;
                if (bite == null) { missed++; continue; }
                gone += bite.Volume;
                bites.Add(bite);
                float size = (float)FMath.Pow(bite.Volume, 1f / 3f);
                foreach (var p in spots)
                {
                    if (bite.Holds(p.X, p.Y, p.Z, 0f)) p.Gone = true;
                    else if (p.Y > bite.Poly.Cy && bite.Holds(p.X, p.Y, p.Z, 0.4f * size)) { p.Cause |= FallCause.Support; p.Score += 0.6f; }
                }
            }
            long fallen = clock.ElapsedMilliseconds;
            took[0] = found;
            took[1] = fallen - found;
            took[3] = missed;
            var laid = new RockPile();
            float wear = formation.Weathering / (1f + formation.Weathering);
            var why = new int[7];
            var scars = new List<FeatureEdit>();
            for (int k = 0; k < bites.Count; k++)
            {
                var group = new List<FeatureEdit>();
                var b = bites[k];
                float age = 1f - k / (float)bites.Count, node = NearField.NodeStep(0);
                for (int c = 0; c < why.Length; c++) if (((int)b.Cause >> c & 1) != 0) why[c]++;
                var scar = b.Scar;
                scar.F = Math.Min(0.3f * scar.W, node * (0.5f + wear * age));
                scar.R = node * (0.5f + wear * age);
                scar.Coarse = scar.By - scar.Ay;
                scar.Bed = Math.Min(FallRoughMost, CellRoughShare * scar.W);
                scar.Above = net.Rough;
                group.Add(scar);
                scars.Add(scar);
                Shed(w, detail, net, b, BlockWearShare * wear * (0.5f + 0.5f * age), ref r, laid, group);
                made.Add(group);
            }
            int shards = 0;
            for (int k = 0; k < bites.Count; k++) shards += Unhung(w, detail, net, bites[k], scars, BlockWearShare * wear, ref r, laid, made[k]);
            took[2] = clock.ElapsedMilliseconds - fallen;
            said = FormattableString.Invariant($"wall {formation.Id} high {high:F0} m area {area:F0} m2: {bites.Count} falls (lip {why[0]}, corner {why[1]}, undercut {why[2]}, water {why[3]}, support {why[4]}, bulge {why[5]}, foot {why[6]}), {shards} shards, {gone:F0} m3 of {goal:F0} = {100f * gone / area:F1} cm off the face, {laid.Count} rocks; ms spots {found}, falls {fallen - found}, rubble {took[2]}");
            return made;
        }

        static bool Within(Poly p, float dx, float dy, float dz, float slack)
        {
            for (int k = 0; k < p.N; k++) if (p.P[k].X * dx + p.P[k].Y * dy + p.P[k].Z * dz > p.P[k].O + slack) return false;
            return true;
        }

        static Bite Bitten(GeneratedWorld w, TerrainDetail d, RockMass mass, CrackSets net, List<Bite> bites, List<FallSpot> spots, FallSpot at, float want, FormationDef formation, float pad, ref Rng r)
        {
            float size = 1.5f * (float)FMath.Pow(want, 1f / 3f), slope = Slope(d, at.X, at.Z, Math.Max(2f, 0.4f * size), out float gx, out float gz), l = (float)Math.Sqrt(1f + slope * slope);
            if (slope < 1f) return null;
            var o = new Plane { X = -gx / l, Y = 1f / l, Z = -gz / l };
            var along = new Plane { X = -gz / slope, Z = gx / slope };
            bool bedded = formation.Cycles > 0;
            var cracks = new[] { new List<(float At, ulong Key)>(), new List<(float At, ulong Key)>(), new List<(float At, ulong Key)>() };
            for (int s = 0; s < 3; s++) net.Cracks(s, at.X, at.Y, at.Z, size, cracks[s]);
            var near = new List<FallSpot>();
            foreach (var q in spots)
                if (Math.Abs(q.X - at.X) < 2.5f * size && Math.Abs(q.Y - at.Y) < 2.5f * size && Math.Abs(q.Z - at.Z) < 2.5f * size) near.Add(q);
            float[] vx = new float[400], vy = new float[400], vz = new float[400];
            Bite best = null;
            int fits = 0;
            for (int t = 0; t < (fits == 0 ? FallBlank : FallTries) && fits < FallFound; t++)
            {
                var p = new Poly { Cx = at.X, Cy = at.Y, Cz = at.Z };
                int real = 0;
                void Side(int s, float to, ref Rng rr)
                {
                    float sign = s == 2 && bedded ? -1f : rr.NextFloat() < 0.5f ? 1f : -1f, far = size * rr.Range(0.2f, 0.75f);
                    var a = net.Axis[s];
                    float face = a.X * o.X + a.Y * o.Y + a.Z * o.Z;
                    if (sign * face > 0.15f) sign = -sign;
                    if (to != 0f) sign = to;
                    Plane n;
                    int pick = cracks[s].Count == 0 ? -1 : rr.Range(0, cracks[s].Count);
                    if (pick >= 0 && cracks[s][pick].At * sign > 0.1f * size)
                    {
                        var own = new Rng(cracks[s][pick].Key);
                        n = net.Turned(s, ref own);
                        far = cracks[s][pick].At * sign;
                        real++;
                    }
                    else n = net.Turned(s, ref rr);
                    p.Raw(sign * n.X, sign * n.Y, sign * n.Z, far);
                }
                bool open = at.Top - at.Y < size;
                for (int s = 0; s < 3; s++) Side(s, 0f, ref r);
                if (open) p.Raw(0f, 1f, 0f, at.Top - at.Y + 1.5f);
                Plane gap = default;
                while (p.N < FeatureEdit.BlockMost - 1 && Loose(p, o, 1.6f * size, vx, vy, vz, out gap))
                {
                    int shutBy = 0;
                    float most = -1f, to = 1f;
                    for (int s = 0; s < 3; s++)
                    {
                        float g = net.Axis[s].X * gap.X + net.Axis[s].Y * gap.Y + net.Axis[s].Z * gap.Z, v = Math.Abs(g) * r.Range(0.6f, 1.4f);
                        if (v <= most || bedded && s == 2 && g > 0f || (g < 0f ? -1f : 1f) * (net.Axis[s].X * o.X + net.Axis[s].Y * o.Y + net.Axis[s].Z * o.Z) > 0.3f) continue;
                        most = v;
                        shutBy = s;
                        to = g < 0f ? -1f : 1f;
                    }
                    Side(shutBy, to, ref r);
                }
                if (p.N >= FeatureEdit.BlockMost || Loose(p, o, 1.6f * size, vx, vy, vz, out _)) continue;
                if (!Slides(p, o, along)) continue;
                float front = 0f;
                foreach (var q in near)
                    if (Within(p, q.X - at.X, q.Y - at.Y, q.Z - at.Z, 1f)) front = Math.Max(front, o.X * (q.X - at.X) + o.Y * (q.Y - at.Y) + o.Z * (q.Z - at.Z));
                if (front > 0.8f * size) continue;
                p.Raw(o.X, o.Y, o.Z, front + pad);
                int m = Trim(p, vx, vy, vz);
                if (m < 4 || p.N < 4) continue;
                bool shut = true;
                for (int v = 0; v < m && shut; v++)
                    if (o.X * vx[v] + o.Y * vy[v] + o.Z * vz[v] < -0.15f * size && d.Sample(at.X + vx[v], at.Z + vz[v]) < at.Y + vy[v] - 0.5f && at.Y + vy[v] < at.Top - 1f) shut = false;
                if (!shut) continue;
                if (Fins(null, p, near)) continue;
                if (Skims(p, o, near)) continue;
                Box(vx, vy, vz, m, out float x0, out float y0, out float z0, out float x1, out float y1, out float z1);
                if (Bridged(p, d, at, x0, z0, x1, z1)) continue;
                const int n1 = 8;
                int inside = 0;
                float lx = 0f, ly = float.MaxValue, lz = 0f, hx = 0f, hy = float.MinValue, hz = 0f;
                for (int a = 0; a < n1; a++)
                    for (int b = 0; b < n1; b++)
                    {
                        float x = x0 + (a + 0.5f) / n1 * (x1 - x0), z = z0 + (b + 0.5f) / n1 * (z1 - z0), g = d.Sample(at.X + x, at.Z + z) - at.Y;
                        for (int c = 0; c < n1; c++)
                        {
                            float y = y0 + (c + 0.5f) / n1 * (y1 - y0);
                            if (y >= g || !Within(p, x, y, z, 0f)) continue;
                            inside++;
                            if (y < ly) { lx = x; ly = y; lz = z; }
                            if (y > hy) { hx = x; hy = y; hz = z; }
                        }
                    }
                float volume = inside * (x1 - x0) * (y1 - y0) * (z1 - z0) / (n1 * n1 * n1);
                if (volume < want / 3f) continue;
                if (volume > 2.5f * want) continue;
                float fit = 0.3f * real + 0.4f * r.NextFloat() - (float)Math.Abs(FMath.Log(volume / want));
                if (best != null && fit <= best.Fit || at.Y + hy > at.Top - FallLipM && at.Y + hy < Math.Min(at.Top, d.Sample(at.X + hx, at.Z + hz)) - 1.5f) continue;
                var cause = Why(w, d, mass, bites, at, at.X + lx, at.Y + ly, at.Z + lz, at.X + hx, at.Y + hy, at.Z + hz);
                if (cause == FallCause.None) continue;
                if (!Emit(p.Copy(), FeatureEdit.Carve, 0f, float.MaxValue, out var scar)) continue;
                fits++;
                best = new Bite { Poly = p, Scar = scar, Cause = cause, Out = o, At = at, Volume = volume, Fit = fit };
            }
            return best;
        }

        static FallCause Why(GeneratedWorld w, TerrainDetail d, RockMass mass, List<Bite> bites, FallSpot at, float lx, float ly, float lz, float hx, float hy, float hz)
        {
            var cause = FallCause.None;
            float tx = -at.Hz * FallCornerM, tz = at.Hx * FallCornerM;
            int cell = CellAt(w, lx, lz);
            if (Math.Max(at.Top, d.Sample(hx - FallLipM * at.Hx, hz - FallLipM * at.Hz)) - hy < FallLipM) cause |= FallCause.Lip;
            if (d.Sample(hx, hz) - 0.5f * (d.Sample(hx + tx, hz + tz) + d.Sample(hx - tx, hz - tz)) > FallDropM) cause |= FallCause.Corner;
            if (cell >= 0 && mass.Bulk(cell, ly - 1f) < FallSoftShare * mass.Bulk(cell, ly + 8f)) cause |= FallCause.Undercut;
            if (Math.Abs(ly - at.Wet) < FallWetM) cause |= FallCause.Water;
            foreach (var b in bites) if (b.Holds(lx, ly - 1f, lz, 0f)) { cause |= FallCause.Support; break; }
            return cause;
        }

        static bool Spans(Poly p, float x, float z, out float lo, out float hi)
        {
            lo = -1e6f;
            hi = 1e6f;
            for (int k = 0; k < p.N && lo < hi; k++)
            {
                float ny = p.P[k].Y, o = p.P[k].O - p.P[k].X * x - p.P[k].Z * z;
                if (ny > 1e-4f) hi = Math.Min(hi, o / ny); else if (ny < -1e-4f) lo = Math.Max(lo, o / ny); else if (o < 0f) hi = lo;
            }
            return lo < hi;
        }

        static bool Bridged(Poly p, TerrainDetail d, FallSpot at, float x0, float z0, float x1, float z1)
        {
            int through = 0;
            for (float z = z0; z <= z1; z += 1f)
                for (float x = x0; x <= x1; x += 1f)
                {
                    if (!Spans(p, x, z, out float lo, out float hi)) continue;
                    float g = d.Sample(at.X + x, at.Z + z) - at.Y;
                    if (lo >= g || hi >= g - 0.3f) continue;
                    for (float s = 1f; Spans(p, x - s * at.Hx, z - s * at.Hz, out _, out hi); s += 1f)
                        if (hi > d.Sample(at.X + x - s * at.Hx, at.Z + z - s * at.Hz) - at.Y - FallRoofM) { through++; break; }
                    if (through > 1) return true;
                }
            return false;
        }

        static bool Loose(Poly p, in Plane o, float far, float[] vx, float[] vy, float[] vz, out Plane open)
        {
            open = default;
            var q = new Plane[p.N + 7];
            Array.Copy(p.P, q, p.N);
            int n = p.N;
            q[n++] = new Plane { X = 1f, O = far };
            q[n++] = new Plane { X = -1f, O = far };
            q[n++] = new Plane { Y = 1f, O = far };
            q[n++] = new Plane { Y = -1f, O = far };
            q[n++] = new Plane { Z = 1f, O = far };
            q[n++] = new Plane { Z = -1f, O = far };
            q[n++] = new Plane { X = o.X, Y = o.Y, Z = o.Z, O = 1f };
            int m = Corners(q, n, vx, vy, vz);
            for (int v = 0; v < m; v++)
                if (Math.Max(Math.Abs(vx[v]), Math.Max(Math.Abs(vy[v]), Math.Abs(vz[v]))) > far - 0.01f)
                {
                    open = new Plane { X = vx[v], Y = vy[v], Z = vz[v] };
                    return true;
                }
            return m < 4;
        }

        static bool Slides(Poly p, in Plane o, in Plane along)
        {
            float l = 1f / (float)Math.Sqrt(o.X * o.X + o.Z * o.Z);
            for (int a = 0; a <= 4; a++)
                for (int b = -2; b <= 2; b++)
                {
                    float x = l * o.X + 0.35f * b * along.X, y = -0.3f * a, z = l * o.Z + 0.35f * b * along.Z;
                    bool free = true;
                    for (int k = 0; k < p.N && free; k++) free = p.P[k].X * x + p.P[k].Y * y + p.P[k].Z * z <= FallSliding || p.P[k].Y > 0.99f;
                    if (free) return true;
                }
            return false;
        }

        static bool Skims(Poly p, in Plane o, List<FallSpot> near)
        {
            int all = 0, thin = 0;
            foreach (var q in near)
            {
                float x = q.X - p.Cx, y = q.Y - p.Cy, z = q.Z - p.Cz, deep = float.MaxValue;
                if (!Within(p, x, y, z, 0f)) continue;
                for (int k = 0; k < p.N; k++)
                {
                    float into = -(p.P[k].X * o.X + p.P[k].Y * o.Y + p.P[k].Z * o.Z);
                    if (into > 1e-3f) deep = Math.Min(deep, (p.P[k].O - p.P[k].X * x - p.P[k].Y * y - p.P[k].Z * z) / into);
                }
                all++;
                if (deep < FallSkinM) thin++;
            }
            return thin > FallSkinShare * all;
        }

        static bool Fins(Bite b, Poly p, List<FallSpot> near)
        {
            bool Held(FallSpot q, float slack) => b != null ? b.Holds(q.X, q.Y, q.Z, slack) : Within(p, q.X - p.Cx, q.Y - p.Cy, q.Z - p.Cz, slack);
            int thin = 0, joined = 0;
            foreach (var q in near)
            {
                if (q.Gone) { if (Held(q, 0f)) joined++; continue; }
                if (!Held(q, FallFinM) || Held(q, 0f)) continue;
                foreach (var g in near)
                {
                    if (!g.Gone) continue;
                    float x = g.X - q.X, y = g.Y - q.Y, z = g.Z - q.Z;
                    if (x * x + y * y + z * z < FallFinM * FallFinM) { thin++; break; }
                }
            }
            return thin > 1 + joined / 2;
        }

        sealed class RockPile
        {
            const float TileM = 8f;
            readonly Dictionary<(int, int), List<FeatureEdit>> tiles = new Dictionary<(int, int), List<FeatureEdit>>();
            public int Count;

            public bool Hits(in FeatureEdit p)
            {
                float fx = BlockTouchShare * (p.Bx - p.Ax), fz = BlockTouchShare * (p.Bz - p.Az);
                for (int j = (int)Math.Floor(p.Az / TileM); j <= (int)Math.Floor(p.Bz / TileM); j++)
                    for (int i = (int)Math.Floor(p.Ax / TileM); i <= (int)Math.Floor(p.Bx / TileM); i++)
                        if (tiles.TryGetValue((i, j), out var list))
                            foreach (var q in list)
                            {
                                float gx = BlockTouchShare * (q.Bx - q.Ax), gz = BlockTouchShare * (q.Bz - q.Az);
                                if (q.Ax + gx < p.Bx - fx && p.Ax + fx < q.Bx - gx && q.Az + gz < p.Bz - fz && p.Az + fz < q.Bz - gz) return true;
                            }
                return false;
            }

            public void Add(in FeatureEdit p)
            {
                Count++;
                for (int j = (int)Math.Floor(p.Az / TileM); j <= (int)Math.Floor(p.Bz / TileM); j++)
                    for (int i = (int)Math.Floor(p.Ax / TileM); i <= (int)Math.Floor(p.Bx / TileM); i++)
                    {
                        if (!tiles.TryGetValue((i, j), out var list)) tiles[(i, j)] = list = new List<FeatureEdit>();
                        list.Add(p);
                    }
            }
        }

        static void Shed(GeneratedWorld w, TerrainDetail d, CrackSets net, Bite b, float round, ref Rng r, RockPile laid, List<FeatureEdit> into)
        {
            float[] vx = new float[2 * CornerMost], vy = new float[2 * CornerMost], vz = new float[2 * CornerMost];
            var p = b.Poly.Copy();
            for (int k = 0; k < p.N; k++)
                if (p.P[k].X * b.Out.X + p.P[k].Y * b.Out.Y + p.P[k].Z * b.Out.Z > 0.999f) p.P[k].O = Math.Min(p.P[k].O, 0.3f);
                else if (p.P[k].Y > 0.999f) p.P[k].O = Math.Max(0.5f, p.P[k].O - 1.5f);
            if (Trim(p, vx, vy, vz) < 4) return;
            var pieces = new List<Poly>();
            var open = new Stack<Poly>();
            open.Push(p);
            float shatter = 1f + Math.Max(0f, b.At.Y - b.At.Foot) / 40f;
            while (open.Count > 0 && pieces.Count + open.Count < RockMost)
            {
                var q = open.Pop();
                float limit = Math.Min(RockMostM3, RockLeastM3 * (float)FMath.Pow(Math.Max(1e-3f, r.NextFloat()), -1f / RockTail)) / shatter;
                if (net.Volume(q) > Math.Max(RockLeastM3, limit) && net.Cut(q, ref r, out var one, out var two)) { open.Push(one); open.Push(two); }
                else pieces.Add(q);
            }
            pieces.AddRange(open);
            float wide = (float)FMath.Pow(Math.Max(1f, b.Volume), 1f / 3f), reach = RunOut * wide + RunOutM, hx = b.At.Hx, hz = b.At.Hz;
            foreach (var piece in pieces)
            {
                if (piece.N > FeatureEdit.BlockMost || !Centre(piece, vx, vy, vz, out _, out float diag, out float thin) || thin < CellLeastM || diag > BlockSliver * thin) continue;
                float yaw = r.Range(0f, 360f), az = r.Range(0f, 360f), lean = FallTiltDeg * r.Range(-1f, 1f), roll = Math.Min(1f, 0.5f + 0.15f * diag);
                int face = net.Pick(piece, r.NextFloat());
                for (int t = 0; t < RunTries; t++)
                {
                    float side = wide * RunWide * (r.NextFloat() + r.NextFloat() - 1f) * (1f + 0.15f * t), far = reach * roll * r.NextFloat() * r.NextFloat() * (1f + 0.1f * t);
                    if (far > reach) far = reach;
                    float x = b.At.FootX + far * hx - side * hz, z = b.At.FootZ + far * hz + side * hx;
                    if (d.Sample(x, z) > b.At.Foot + RunRiseM) continue;
                    if (!Gentle(d, x, z, 0.5f * diag, w.Config.ReposeSlope)) continue;
                    if (!(Place(piece, d, x, z, yaw, az, lean, round, face) is FeatureEdit rock)) continue;
                    if (laid.Hits(rock)) continue;
                    if (Rests(d, rock, w.Config.ReposeSlope) != RestOk) continue;
                    if (FeatureEdit.Floats(d, new List<FeatureEdit> { rock }, rock, NearField.NodeStep(0), out _, out _, out _)) continue;
                    rock.Bed = Math.Min(CellRoughMost, CellRoughShare * rock.W);
                    rock.Above = net.Rough;
                    laid.Add(rock);
                    into.Add(rock);
                    break;
                }
            }
        }
    }
}
