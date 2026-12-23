using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class RockSlabs
    {
        public const float CrackTurnDeg = 9f, CrackTurnSpread = 24f, CrackCutLo = 0.3f, CrackCutHi = 0.7f, CellSmall = 0.08f, CellBig = 0.4f, CellSliver = 3.5f, CellLeastM = 0.9f, CellProbeM = 0.3f, CellSkinM = 0.4f, CellRoughShare = 0.09f, CellRoughMost = 0.32f;
        public const float FallHold = 0.5f, FallClamp = 0.9f, FallDepthM = 0.12f, FallLeastM3 = 2f, FallTail = 0.75f, FallHighShare = 0.12f, FallPick = 7f, FallWetM = 5f, FallFlake = 0.3f, FallEdge = 0.6f, FallSoft = 0.15f, FallTiltDeg = 22f;
        public const int CrackDepth = 14, ClusterDepth = 3, CrackTries = 16, FallMost = 400;
        const ulong CrackSalt = 0x9FB21C651E98DF25UL;

        sealed class CrackCell
        {
            public Poly Poly;
            public ulong Key;
            public int Depth, Event = -1;
            public float Fine = 1f, Volume, Rock, Noise, Score;
            public bool Split, Known, Scored;
            public Plane Cut;
            public CrackCell Below, Above, Parent;
            public CellFace[] Faces;

            public bool Gone => Event >= 0;
        }

        struct CellFace
        {
            public Plane P;
            public float Area;
            public CrackCell[] Next;
        }

        sealed class CrackNet
        {
            const int CrackCorners = 96;
            readonly TerrainDetail detail;
            readonly JointSet a, b, bed;
            readonly ulong key;
            readonly float level;
            public readonly float Rough;
            readonly Dictionary<(int, int, int), CrackCell> tiles = new Dictionary<(int, int, int), CrackCell>();
            readonly float[] vx = new float[CrackCorners], vy = new float[CrackCorners], vz = new float[CrackCorners];

            public CrackNet(TerrainDetail detail, JointSet a, JointSet b, JointSet bed, ulong key, float level)
            {
                this.detail = detail;
                this.a = a;
                this.b = b;
                this.bed = bed;
                this.key = key;
                this.level = level;
                Rough = Rng.Mix(key ^ 4) >> 40;
            }

            CrackCell Tile(float x, float y, float z)
            {
                float u = (-a.Z * x + a.X * z + a.Lean * y) / a.SpacingM, v = (-b.Z * x + b.X * z + b.Lean * y) / b.SpacingM, t = (y + level - bed.SlopeX * x - bed.SlopeZ * z) / bed.SpacingM;
                int i = RockRelief.Group(u, key ^ RockRelief.AKey, out _), j = RockRelief.Group(v, key ^ RockRelief.BKey, out _);
                ulong flat = key ^ RockRelief.CKey ^ Rng.Mix((ulong)(uint)i << 32 | (uint)j);
                int k = RockRelief.Group(t, flat, out _);
                if (tiles.TryGetValue((i, j, k), out var cell)) return cell;
                var p = new Poly { Cx = x, Cy = y, Cz = z };
                for (int s = 0; s <= 1; s++)
                {
                    float sign = 2f * s - 1f;
                    float ea = RockRelief.Edge(key ^ RockRelief.AKey, (i + s) * RockRelief.GroupMost, 0) - u, eb = RockRelief.Edge(key ^ RockRelief.BKey, (j + s) * RockRelief.GroupMost, 0) - v, ec = RockRelief.Edge(flat, (k + s) * RockRelief.GroupMost, 0) - t;
                    Side(p, -a.Z, a.Lean, a.X, ea * a.SpacingM, sign);
                    Side(p, -b.Z, b.Lean, b.X, eb * b.SpacingM, sign);
                    Side(p, -bed.SlopeX, 1f, -bed.SlopeZ, ec * bed.SpacingM, sign);
                }
                cell = new CrackCell { Poly = p, Key = Rng.Mix(flat ^ (ulong)(uint)k * 0x9E3779B97F4A7C15UL ^ CrackSalt) };
                tiles[(i, j, k)] = cell;
                return cell;
            }

            static void Side(Poly p, float nx, float ny, float nz, float at, float sign)
            {
                float l = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
                p.Raw(sign * nx / l, sign * ny / l, sign * nz / l, sign * at / l);
            }

            public CrackCell At(float x, float y, float z)
            {
                var c = Tile(x, y, z);
                while (Divide(c)) c = c.Cut.X * (x - c.Poly.Cx) + c.Cut.Y * (y - c.Poly.Cy) + c.Cut.Z * (z - c.Poly.Cz) <= c.Cut.O ? c.Below : c.Above;
                return c;
            }

            bool Divide(CrackCell c)
            {
                if (c.Split) return c.Below != null;
                c.Split = true;
                if (c.Depth >= CrackDepth) return false;
                var r = new Rng(c.Key);
                if (c.Depth == ClusterDepth)
                {
                    float u = r.NextFloat();
                    c.Fine = CellSmall + CellBig * u * u;
                }
                if (!Cut(c.Poly, c.Depth < ClusterDepth ? 0f : c.Fine * r.Range(0.7f, 1.4f), ref r, out var one, out var two, out c.Cut)) return false;
                c.Below = new CrackCell { Poly = one, Key = Rng.Mix(c.Key ^ 1), Depth = c.Depth + 1, Fine = c.Fine, Parent = c };
                c.Above = new CrackCell { Poly = two, Key = Rng.Mix(c.Key ^ 2), Depth = c.Depth + 1, Fine = c.Fine, Parent = c };
                return true;
            }

            public bool Cut(Poly p, float stop, ref Rng r, out Poly one, out Poly two, out Plane cut)
            {
                one = two = null;
                cut = default;
                int m = Corners(p.P, p.N, vx, vy, vz);
                if (m < 4) return false;
                var axis = new Plane[3];
                var size = new float[3];
                float most = 0f;
                for (int s = 0; s < 3; s++)
                {
                    var j = s == 0 ? a : s == 1 ? b : bed;
                    var n = s == 2 ? new Plane { X = -j.SlopeX, Y = 1f, Z = -j.SlopeZ } : new Plane { X = -j.Z, Y = j.Lean, Z = j.X };
                    float l = (float)Math.Sqrt(n.X * n.X + n.Y * n.Y + n.Z * n.Z);
                    axis[s] = new Plane { X = n.X / l, Y = n.Y / l, Z = n.Z / l };
                    Width(axis[s].X, axis[s].Y, axis[s].Z, vx, vy, vz, m, out float lo, out float hi);
                    size[s] = (hi - lo) / j.SpacingM;
                    most = Math.Max(most, size[s]);
                }
                if (most <= stop) return false;
                for (int t = 0; t < CrackTries; t++)
                {
                    int s = 0;
                    float best = -1f;
                    for (int q = 0; q < 3; q++)
                    {
                        float v = size[q] * r.Range(0.6f, 1.4f);
                        if (v > best) { best = v; s = q; }
                    }
                    float spread = s == 0 ? a.Spread : s == 1 ? b.Spread : bed.Spread;
                    var n = Lean(axis[s], axis[(s + 1) % 3], axis[(s + 2) % 3], (CrackTurnDeg + CrackTurnSpread * spread) * (1f - t / (float)CrackTries), ref r);
                    Width(n.X, n.Y, n.Z, vx, vy, vz, m, out float lo, out float hi);
                    n.O = lo + r.Range(CrackCutLo, CrackCutHi) * (hi - lo);
                    one = p.Copy();
                    one.Raw(n.X, n.Y, n.Z, n.O);
                    two = p.Copy();
                    two.Raw(-n.X, -n.Y, -n.Z, -n.O);
                    if (!Sound(one) || !Sound(two)) continue;
                    cut = n;
                    return true;
                }
                return false;
            }

            static Plane Lean(Plane n, Plane u, Plane v, float deg, ref Rng r)
            {
                float t = FMath.Radians(deg), k = FMath.Sin(t) / FMath.Cos(t), p = k * r.Range(-1f, 1f), q = k * r.Range(-1f, 1f);
                float x = n.X + p * u.X + q * v.X, y = n.Y + p * u.Y + q * v.Y, z = n.Z + p * u.Z + q * v.Z, l = (float)Math.Sqrt(x * x + y * y + z * z);
                return new Plane { X = x / l, Y = y / l, Z = z / l };
            }

            static bool Sound(Poly p)
            {
                float[] x = new float[CrackCorners], y = new float[CrackCorners], z = new float[CrackCorners];
                if (Trim(p, x, y, z) < 4 || p.N < 4 || p.N > FeatureEdit.BlockMost) return false;
                return Centre(p.Copy(), x, y, z, out _, out float diag, out float thin) && thin >= CellLeastM && diag <= CellSliver * thin;
            }

            bool Solid(float x, float y, float z) => detail.Sample(x, z) > y;

            public void Know(CrackCell c)
            {
                if (c.Known) return;
                c.Known = true;
                var p = c.Poly;
                float[] x = new float[CrackCorners], y = new float[CrackCorners], z = new float[CrackCorners];
                int m = Corners(p.P, p.N, x, y, z);
                float mx = 0f, my = 0f, mz = 0f;
                for (int v = 0; v < m; v++) { mx += x[v] / m; my += y[v] / m; mz += z[v] / m; }
                int solid = Solid(p.Cx + mx, p.Cy + my, p.Cz + mz) ? 1 : 0;
                for (int v = 0; v < m; v++)
                    if (Solid(p.Cx + mx + 0.6f * (x[v] - mx), p.Cy + my + 0.6f * (y[v] - my), p.Cz + mz + 0.6f * (z[v] - mz))) solid++;
                c.Rock = solid / (float)(m + 1);
                c.Noise = new Rng(Rng.Mix(c.Key ^ 3)).NextFloat();
                c.Faces = new CellFace[p.N];
                for (int k = 0; k < p.N; k++)
                {
                    var f = p.P[k];
                    var on = new List<int>();
                    float cx = 0f, cy = 0f, cz = 0f;
                    for (int v = 0; v < m; v++)
                        if (Math.Abs(f.X * x[v] + f.Y * y[v] + f.Z * z[v] - f.O) < 3f * FaceEpsM) { on.Add(v); cx += x[v]; cy += y[v]; cz += z[v]; }
                    c.Faces[k] = new CellFace { P = f, Area = Area(f, x, y, z, m), Next = new CrackCell[on.Count == 0 ? 0 : 2 * on.Count + 1] };
                    if (on.Count == 0) continue;
                    cx /= on.Count; cy /= on.Count; cz /= on.Count;
                    c.Volume += c.Faces[k].Area * Math.Max(0f, f.O - f.X * mx - f.Y * my - f.Z * mz) / 3f;
                    var next = c.Faces[k].Next;
                    for (int q = 0; q < next.Length; q++)
                    {
                        int v = on[Math.Max(0, q - 1) / 2];
                        float w = q == 0 ? 0f : (q & 1) == 1 ? 0.45f : 0.85f;
                        float px = p.Cx + cx + w * (x[v] - cx) + CellProbeM * f.X, py = p.Cy + cy + w * (y[v] - cy) + CellProbeM * f.Y, pz = p.Cz + cz + w * (z[v] - cz) + CellProbeM * f.Z;
                        if (Solid(px, py, pz)) next[q] = At(px, py, pz);
                    }
                }
                c.Volume *= c.Rock;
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

        static float Held(in CellFace f)
        {
            int held = 0;
            foreach (var q in f.Next) if (q != null && !q.Gone) held++;
            return f.Next.Length == 0 ? 0f : held / (float)f.Next.Length;
        }

        static void Stand(CrackCell c, out float under, out float clamp, out int free)
        {
            float us = 0f, ua = 0f, cs = 0f, ca = 0f;
            free = 0;
            foreach (var f in c.Faces)
            {
                float held = Held(f);
                if (f.P.Y < -FallHold) { us += held * f.Area * -f.P.Y; ua += f.Area * -f.P.Y; continue; }
                if (f.P.Y > FallHold) continue;
                cs += held * f.Area;
                ca += f.Area;
                if (held < 0.35f) free++;
            }
            under = ua > 0f ? us / ua : 0f;
            clamp = ca > 0f ? cs / ca : 0f;
        }

        static bool Capped(CrackCell c)
        {
            foreach (var f in c.Faces) if (f.P.Y > FallHold && Held(f) < FallHold) return false;
            return true;
        }

        struct WallSpot
        {
            public float X, Z, Hx, Hz, Foot, Wet;
        }

        sealed class FallEvent
        {
            public readonly List<CrackCell> Cells = new List<CrackCell>();
            public float Volume, X, Z;
        }

        public static List<List<FeatureEdit>> FallsOf(GeneratedWorld w, TerrainDetail detail, List<FeatureEdit> taken, Action<string> say)
        {
            var mass = RockMass.Of(w);
            var sets = new Joints(w.Config.Seed);
            ulong root = Rng.Stream(w.Config.Seed, "rock-blocks").NextU64();
            var made = new List<List<FeatureEdit>>();
            foreach (var wall in Walls(w, detail, mass, taken))
                made.AddRange(FallWall(w, detail, mass, sets, wall, WallFormation(w, detail, mass, wall), Rng.Mix(root + (ulong)wall.Cell), say));
            return made;
        }

        static List<List<FeatureEdit>> FallWall(GeneratedWorld w, TerrainDetail detail, RockMass mass, Joints sets, Wall wall, FormationDef formation, ulong key, Action<string> say)
        {
            var made = new List<List<FeatureEdit>>();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int last = wall.X.Length - 1, mid = CellAt(w, wall.X[last / 2], wall.Z[last / 2]);
            if (mid < 0 || formation == null) return made;
            int body = mass.Blocks.Parent(mass.Block(mid));
            sets.Body(body, formation, 1f, 0f, out var a, out var b, out var bed);
            if (bed.SpacingM <= 0f) bed.SpacingM = Math.Max(a.SpacingM, b.SpacingM);
            var net = new CrackNet(detail, a, b, bed, Rng.Mix((ulong)(uint)body * 0x100000001UL ^ sets.BodySeed), detail.Offsets == null ? 0f : detail.Offsets[mid]);
            var live = new List<CrackCell>();
            var spot = new Dictionary<CrackCell, WallSpot>();
            float area = 0f, high = 0f, level = 0f;
            const float alongM = 1f;
            for (int q = 0; q < last; q++)
            {
                float ex = wall.X[q + 1] - wall.X[q], ez = wall.Z[q + 1] - wall.Z[q], el = (float)Math.Sqrt(ex * ex + ez * ez);
                for (float t = 0f; t < el; t += alongM)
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
                    area += alongM * (top - foot);
                    high = Math.Max(high, top - foot);
                    level = 0.5f * (top + foot);
                    var here = new WallSpot { X = x + run * hx, Z = z + run * hz, Hx = hx, Hz = hz, Foot = foot, Wet = wet ? wetFoot : float.MinValue };
                    float over = top;
                    for (float s = -back; s <= run; s += 0.5f)
                    {
                        float px = x + s * hx, pz = z + s * hz, y = detail.Sample(px, pz);
                        for (float up = y; up <= Math.Max(y, over); up += alongM)
                        {
                            var c = net.At(px - 0.5f * hx, up - 0.5f, pz - 0.5f * hz);
                            if (spot.ContainsKey(c)) continue;
                            live.Add(c);
                            spot[c] = here;
                        }
                        over = y;
                    }
                }
            }
            if (live.Count == 0) return made;
            int skin = live.Count;
            long found = clock.ElapsedMilliseconds;
            float hardRef = Math.Max(1e-3f, mass.Hardness(mid, level));
            var r = new Rng(key);
            float goal = area * FallDepthM * formation.Weathering, gone = 0f;
            var falls = new List<FallEvent>();
            var check = new Queue<CrackCell>();

            float Score(CrackCell c)
            {
                if (c.Gone) return -1f;
                if (c.Scored) return c.Score;
                net.Know(c);
                c.Scored = true;
                c.Score = -1f;
                if (c.Rock <= 0f) return -1f;
                Stand(c, out float under, out float clamp, out int free);
                if (free == 0) return -1f;
                var at = spot[c];
                int cell = CellAt(w, c.Poly.Cx, c.Poly.Cz);
                float soft = cell < 0 ? 0f : Math.Max(0f, Math.Min(1f, 1f - mass.Hardness(cell, c.Poly.Cy) / hardRef));
                float damp = Math.Max(0f, 1f - Math.Abs(c.Poly.Cy - at.Wet) / FallWetM);
                float slide = Math.Max(0f, -bed.SlopeX * at.Hx - bed.SlopeZ * at.Hz);
                if (free < 2 && under > FallEdge && soft < FallSoft && damp <= 0f && Capped(c)) return -1f;
                return c.Score = 1.1f * (1f - under) + 0.45f * (1f - clamp) + 0.18f * Math.Min(3, free) + 0.7f * soft + 0.5f * damp + 0.5f * slide + 0.35f * (1f - c.Fine) + 0.7f * c.Noise;
            }

            void Drop(CrackCell c, FallEvent e)
            {
                c.Event = falls.Count;
                e.Cells.Add(c);
                e.Volume += c.Volume;
                foreach (var f in c.Faces)
                    foreach (var n in f.Next)
                    {
                        if (n == null || n.Gone) continue;
                        n.Scored = false;
                        if (!spot.ContainsKey(n)) { live.Add(n); spot[n] = spot[c]; }
                        check.Enqueue(n);
                    }
            }

            while (falls.Count < FallMost && gone < goal)
            {
                var score = new float[live.Count];
                float top = 0f;
                for (int k = 0; k < live.Count; k++) top = Math.Max(top, score[k] = Score(live[k]));
                if (top <= 0f) break;
                double sum = 0;
                for (int k = 0; k < score.Length; k++) if (score[k] > 0f) sum += FMath.Exp(FallPick * (score[k] - top));
                double roll = r.NextFloat() * sum;
                int at = 0;
                for (int k = 0; k < score.Length; k++)
                {
                    if (score[k] <= 0f) continue;
                    at = k;
                    if ((roll -= FMath.Exp(FallPick * (score[k] - top))) <= 0) break;
                }
                var seed = live[at];
                var e = new FallEvent { X = spot[seed].X, Z = spot[seed].Z };
                float tall = FallHighShare * high, want = Math.Min(tall * tall * tall, FallLeastM3 * (float)FMath.Pow(Math.Max(1e-4f, r.NextFloat()), -1f / FallTail));
                check.Clear();
                Drop(seed, e);
                while (e.Volume < want)
                {
                    CrackCell best = null;
                    float bestScore = 0f;
                    foreach (var c in e.Cells)
                        foreach (var f in c.Faces)
                            foreach (var n in f.Next)
                            {
                                if (n == null || n.Gone) continue;
                                float v = Score(n) + 0.5f * f.P.Y;
                                if (v > bestScore) { bestScore = v; best = n; }
                            }
                    if (best == null) break;
                    Drop(best, e);
                }
                for (int fell = 0; check.Count > 0 && fell < FallMost;)
                {
                    var c = check.Dequeue();
                    if (c.Gone) continue;
                    net.Know(c);
                    Stand(c, out float under, out float clamp, out int free);
                    if (free == 0 || under + FallClamp * clamp * clamp >= FallHold && c.Rock >= FallFlake) continue;
                    Drop(c, e);
                    fell++;
                }
                gone += e.Volume;
                falls.Add(e);
            }
            long fallen = clock.ElapsedMilliseconds;
            var laid = new List<FeatureEdit>();
            float wear = BlockWearShare * formation.Weathering / (1f + formation.Weathering);
            int scars = 0;
            for (int k = 0; k < falls.Count; k++)
            {
                var group = new List<FeatureEdit>();
                float age = 1f - k / (float)falls.Count;
                Scars(net, falls[k], k, wear * (0.25f + 0.75f * age), group);
                scars += group.Count;
                foreach (var c in falls[k].Cells) Shed(w, detail, net, c, falls[k], spot[c].Foot, wear * (0.5f + 0.5f * age), ref r, laid, group);
                if (group.Count > 0) made.Add(group);
            }
            say?.Invoke(FormattableString.Invariant($"wall {formation.Id} high {high:F0} m area {area:F0} m2: {skin} skin cells, {falls.Count} falls, {gone:F0} m3 of {goal:F0}, {scars} scars, {laid.Count} rocks; spacing {a.SpacingM:F1}/{b.SpacingM:F1}/{bed.SpacingM:F1}; ms {found}/{fallen}/{clock.ElapsedMilliseconds}"));
            return made;
        }

        static void Scars(CrackNet net, FallEvent e, int id, float round, List<FeatureEdit> into)
        {
            var left = new HashSet<CrackCell>(e.Cells);
            for (bool more = true; more;)
            {
                more = false;
                foreach (var c in new List<CrackCell>(left))
                {
                    var up = c.Parent;
                    if (up == null || !left.Contains(up.Below) || !left.Contains(up.Above) || !Emit(up.Poly.Copy(), FeatureEdit.Carve, 0f, float.MaxValue, out _)) continue;
                    left.Remove(up.Below);
                    left.Remove(up.Above);
                    left.Add(up);
                    up.Event = id;
                    more = true;
                }
            }
            foreach (var c in e.Cells)
                for (var q = c; q != null; q = q.Parent)
                {
                    if (!left.Remove(q)) continue;
                    net.Know(q);
                    var p = q.Poly.Copy();
                    for (int k = 0; k < p.N; k++)
                        if (Held(q.Faces[k]) <= 0f) p.P[k].O += CellSkinM;
                    if (!Emit(p, FeatureEdit.Carve, BlockInsideShare * round, float.MaxValue, out var scar)) break;
                    scar.R += BlockLipShare * round * scar.W;
                    scar.Coarse = scar.By - scar.Ay;
                    scar.Bed = Math.Min(CellRoughMost, CellRoughShare * scar.W);
                    scar.Above = net.Rough;
                    into.Add(scar);
                    break;
                }
        }

        static void Shed(GeneratedWorld w, TerrainDetail d, CrackNet net, CrackCell c, FallEvent e, float foot, float round, ref Rng r, List<FeatureEdit> laid, List<FeatureEdit> into)
        {
            var p = c.Poly.Copy();
            float[] vx = new float[2 * CornerMost], vy = new float[2 * CornerMost], vz = new float[2 * CornerMost];
            if (c.Rock < 0.99f)
            {
                Slope(d, p.Cx, p.Cz, 2f, out float gx, out float gz);
                p.Add(-gx, 1f, -gz, p.Cx, d.Sample(p.Cx, p.Cz), p.Cz);
                if (Trim(p, vx, vy, vz) < 4 || p.N > FeatureEdit.BlockMost) return;
            }
            if (!Centre(p, vx, vy, vz, out float size, out _, out float thin) || thin < CellLeastM) return;
            var pieces = new List<Poly> { p };
            int cuts = 0;
            for (float need = BlockBreak * size; p.Cy - foot > need; need *= 2f) cuts++;
            for (int k = 0; k < cuts; k++)
            {
                int big = r.Range(0, pieces.Count);
                if (!net.Cut(pieces[big], 0f, ref r, out var one, out var two, out _)) continue;
                pieces[big] = one;
                pieces.Add(two);
            }
            float wide = (float)FMath.Pow(Math.Max(1f, e.Volume), 1f / 3f);
            foreach (var piece in pieces)
            {
                if (!Centre(piece, vx, vy, vz, out _, out float diag, out thin) || thin < CellLeastM) continue;
                float x = e.X + wide * (r.NextFloat() + r.NextFloat() - 1f) * 1.5f, z = e.Z + wide * (r.NextFloat() + r.NextFloat() - 1f) * 1.5f;
                float yaw = r.Range(0f, 360f), az = r.Range(0f, 360f), lean = FallTiltDeg * r.Range(-1f, 1f);
                int face = net.Pick(piece, r.NextFloat());
                if (!Settle(w, d, x, z, 0.5f * diag, w.Config.ReposeSlope, laid, (px, pz) => Place(piece, d, px, pz, yaw, az, lean, round, face), out var rock)) continue;
                rock.Bed = Math.Min(CellRoughMost, CellRoughShare * rock.W);
                rock.Above = net.Rough;
                laid.Add(rock);
                into.Add(rock);
            }
        }
    }
}
