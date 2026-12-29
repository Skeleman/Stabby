using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static class RockFalls
    {
        public const float WallDropM = 30f, MostDropM = 300f, FootJumpM = 40f, NodeDropM = 25f, LineShare = 0.7f, KeepSlope = 1.6f, ClearM = 14f, FootDropM = 200f, TierGapM = 10f, NearM = 150f, SeenM = 24f, MinLineM = 16f, MaxLineM = 480f, FootSlope = 0.8f, FootStepM = 2f, OutMaxM = 46f, ThickM = 40f, WetFootM = 1.2f, WetRiseM = 3f, WetNearM = 24f, ApronM = 24f, RadiusM = 2f, RimReachM = 40f;
        public const float AreaPerFallM2 = 1120f, SideWide = 3f, SideMostM = 90f, FitShrink = 0.8f, RunSteep = 5f, CalmShare = 0.5f, BusyShare = 2.8f, OldShare = 0.25f, OldLoM = 17f, OldDeepLo = 0.07f, OldDeepHi = 0.15f, OldLeft = 0.2f, ActWideM = 130f, ActFineM = 37f, WideLoM = 7f, WideHiM = 46f, WideTail = 1.6f, WideHigh = 0.6f, DeepLo = 0.2f, DeepHi = 0.52f, DeepLeastM = 1.2f, DeepMostM = 11f, RunLo = 0.7f, RunHi = 2.5f, RunMost = 3f, ThroughShare = 0.15f, FootSpan = 0.75f, FootBase = 0.6f, FootLowCost = 0.35f, FootDrawCost = 0.25f;
        public const float GradeLo = 0.6f, GradeHi = 1.7f, SlopeAlong = 0.3f, MostLean = 0.9f, JointPull = 0.5f, JointNear = 0.6f, TurnM = 0.22f, FindM = 60f, SpreadMostM = 60f, LeastM3 = 8f, LeastFill = 0.06f, TopShare = 0.95f, RimSlackM = 2f;
        public const float FaceLoM = 16f, FaceHiM = 36f, FaceDeepLoM = 1.4f, FaceDeepHiM = 2.8f, FaceStepM = 20f, FaceTierM = 45f, FacePlainM = 6f, FaceRamp = 2f;
        public const int TraceSteps = 150, OtherRock = 3, LoopSteps = 8, FootTries = 5, FitTries = 3, WideSamples = 10;

        public static void Place(GeneratedWorld w, TerrainDetail detail, RockMass mass, List<FeatureEdit> list)
        {
            if (w.Sea == null || w.Water == null) return;
            var walls = Walls(w, detail, mass, list);
            var made = new List<FeatureEdit>[walls.Count];
            ulong root = Rng.Stream(w.Config.Seed, "rock-falls").NextU64();
            var sets = new Joints(w.Config.Seed);
            Workers.For(0, made.Length, k => made[k] = Add(w, detail, mass, sets, walls[k], new Rng(Rng.Mix(root + (ulong)walls[k].Cell))));
            var forms = list.FindAll(e => Landforms.Of(e.Shape) || e.CaveCarve);
            var slots = list.FindAll(e => e.Shape == FeatureEdit.SlotCanyon);
            var caves = list.FindAll(e => e.CaveCarve);
            var held = list.FindAll(e => e.Shape == FeatureEdit.Overhang && Features.Overlaps(e, caves, 0));
            var keep = new List<FeatureEdit>[made.Length];
            Workers.For(0, made.Length, k => keep[k] = made[k].FindAll(s => !forms.Exists(f => s.ScarMeets(f)) && !held.Exists(h => s.ScarMeets(h)) && !SlotCanyons.Crosses(slots, new List<FeatureEdit> { s })));
            var all = new List<FeatureEdit>();
            foreach (var m in keep) all.AddRange(m);
            list.RemoveAll(e => e.Shape == FeatureEdit.Overhang && Features.Overlaps(e, all, 0) && all.Exists(s => s.ScarMeets(e)));
            list.AddRange(all);
            float fallen = 0f;
            foreach (var s in all) fallen += s.F;
            w.RockFalls = all.Count;
            w.RockFallM3 = (int)Math.Min(int.MaxValue / 2, fallen);
        }

        static List<FeatureEdit> Add(GeneratedWorld w, TerrainDetail detail, RockMass mass, Joints sets, Wall wall, Rng r)
        {
            var made = new List<FeatureEdit>();
            uint act = r.NextU32() | 1u;
            float along = 0f;
            for (int k = 0; k + 1 < wall.X.Length; k++)
            {
                float ex = wall.X[k + 1] - wall.X[k], ez = wall.Z[k + 1] - wall.Z[k], len = (float)Math.Sqrt(ex * ex + ez * ez);
                if (!Face(w, detail, wall.X[k] + 0.5f * ex, wall.Z[k] + 0.5f * ez, out float hx, out float hz, out float foot, out float rim)) { along += len; continue; }
                float busy = 2f * FeatureEdit.Value(act, (along + 0.5f * len) / ActWideM, 0.5f, 0.5f) * FeatureEdit.Value(act, (along + 0.5f * len) / ActFineM, 7.5f, 0.5f);
                int count = (int)(len * (rim - foot) / AreaPerFallM2 * (CalmShare + (BusyShare - CalmShare) * busy) + r.NextFloat());
                for (int c = 0; c < count; c++)
                {
                    float t = r.NextFloat();
                    if (Fall(w, detail, mass, sets, wall.X[k] + t * ex, wall.Z[k] + t * ez, foot, rim, false, ref r, out var scar)) made.Add(scar);
                }
                along += len;
            }
            Weather(w, detail, mass, sets, wall, made, ref r);
            return made;
        }

        static void Weather(GeneratedWorld w, TerrainDetail detail, RockMass mass, Joints sets, Wall wall, List<FeatureEdit> made, ref Rng r)
        {
            int falls = made.Count;
            float next = r.NextFloat() * FaceStepM, along = 0f;
            for (int k = 0; k + 1 < wall.X.Length; k++)
            {
                float ex = wall.X[k + 1] - wall.X[k], ez = wall.Z[k + 1] - wall.Z[k], len = (float)Math.Sqrt(ex * ex + ez * ez);
                for (; next < along + len; next += FaceStepM * r.Range(0.7f, 1.3f))
                {
                    float t = (next - along) / len, x = wall.X[k] + t * ex, z = wall.Z[k] + t * ez;
                    if (!Face(w, detail, x, z, out _, out _, out float foot, out float rim)) continue;
                    for (float y = foot + 1f + r.NextFloat() * 0.5f * FaceTierM; y < rim - 0.5f * NodeDropM; y += FaceTierM * r.Range(0.7f, 1.3f))
                    {
                        float px = x, pz = z, high = Math.Min(rim, y + FaceTierM);
                        if (!Find(detail, ref px, ref pz, 0.5f * (y + high)) || Covered(made, falls, px, pz, ex / len, ez / len, y, high)) continue;
                        if (Fall(w, detail, mass, sets, px, pz, y, rim, true, ref r, out var scar)) made.Add(scar);
                    }
                }
                along += len;
            }
        }

        static bool Covered(List<FeatureEdit> made, int count, float x, float z, float ux, float uz, float lo, float hi)
        {
            for (int k = 0; k < count; k++)
            {
                var e = made[k];
                if (e.MinY > lo + 0.6f * (hi - lo) || e.MaxY < lo + 0.4f * (hi - lo)) continue;
                for (int at = -1; at <= 1; at++)
                    if (e.ScarNear(x + at * FacePlainM * ux, z + at * FacePlainM * uz, 0f, 0f)) return true;
            }
            return false;
        }

        static bool Face(GeneratedWorld w, TerrainDetail detail, float x, float z, out float hx, out float hz, out float foot, out float rim)
        {
            hx = hz = foot = rim = 0f;
            float s = Slope(detail, x, z, w.Config.CellMeters, out float gx, out float gz);
            if (s <= 0f) return false;
            hx = -gx / s;
            hz = -gz / s;
            Foot(detail, x, z, hx, hz, out float run, out foot);
            Wet(w, x, z, hx, hz, run, ref foot);
            rim = Rim(detail, x, z, hx, hz, FeatureEdit.ScarDeepM + RadiusM);
            return rim - foot >= 0.5f * NodeDropM;
        }

        static bool Fall(GeneratedWorld w, TerrainDetail detail, RockMass mass, Joints sets, float x, float z, float foot, float rim, bool face, ref Rng r, out FeatureEdit scar)
        {
            scar = default;
            bool old = face || r.NextFloat() < OldShare;
            float tall = rim - foot, wide = face ? r.Range(FaceLoM, FaceHiM) : Math.Min(Math.Min(WideHiM, WideHigh * tall), (old ? OldLoM : WideLoM) * (float)FMath.Pow(1f - 0.999f * r.NextFloat(), -1f / WideTail));
            int cell = CellAt(w, x, z);
            float y = foot, best = float.MaxValue;
            for (int k = 0; k < FootTries && !face; k++)
            {
                float u = r.NextFloat(), at = foot + 1f + u * (FootBase + (FootSpan - FootBase) * u) * tall, cost = cell < 0 ? 0f : mass.Hardness(cell, at) + FootLowCost * u + FootDrawCost * r.NextFloat();
                if (cost < best) { best = cost; y = at; }
            }
            if (cell < 0 || !Find(detail, ref x, ref z, y)) return false;
            float steep = Slope(detail, x, z, Math.Max(3f, Math.Min(15f, 0.5f * wide)), out float gx, out float gz);
            if (steep <= 0f || 1f / steep > MostLean) return false;
            float hx = -gx / steep, hz = -gz / steep, lean = 1f / steep;
            sets.Body(mass.Blocks.Parent(mass.Block(cell)), out float ax, out float az, out float bx, out float bz, out _, out _);
            float da = hx * ax + hz * az, db = hx * bx + hz * bz;
            if (Math.Abs(db) > Math.Abs(da)) { ax = bx; az = bz; da = db; }
            if (Math.Abs(da) > JointNear)
            {
                float pull = JointPull * r.NextFloat();
                hx += pull * (Math.Sign(da) * ax - hx);
                hz += pull * (Math.Sign(da) * az - hz);
            }
            float turn = r.Range(-TurnM, TurnM), tx = hx - turn * hz, tz = hz + turn * hx, tl = (float)Math.Sqrt(tx * tx + tz * tz);
            hx = tx / tl;
            hz = tz / tl;
            var rock = w.Materials.RockMaterial(mass.RockAt(cell, y));
            float bed = Math.Max(0.8f, Math.Min(1.3f, (float)Math.Sqrt(rock.BedM / 12f)));
            float deepShare = (face ? r.Range(FaceDeepLoM, FaceDeepHiM) / wide : old ? r.Range(OldDeepLo, OldDeepHi) : r.Range(DeepLo, DeepHi)) * bed, runShare = face ? 1.5f * tall / wide : old || r.NextFloat() < ThroughShare ? RunMost : r.Range(RunLo, RunHi), slant = r.Range(-SlopeAlong, SlopeAlong) * 0.5f, size = r.Range(0.7f, 1.4f), grade = r.Range(GradeLo, GradeHi) * (face ? FaceRamp : 1f), blend = r.NextFloat();
            Blocks(mass.KindAt(cell, y), out float across, out float high);
            bool fits = false;
            for (int k = 0; k < FitTries && !fits; k++, wide *= FitShrink)
            {
                float deep = Math.Max(face ? FaceDeepLoM * 0.5f : DeepLeastM, Math.Min(DeepMostM, wide * deepShare)), run = Math.Min(1.5f * (rim - y), wide * runShare), open = 0f;
                for (int pass = 0; pass < 2; pass++)
                {
                    float top = Math.Min(run, TopShare * (rim - y)), ux = x, uz = z;
                    if (top <= 0f || !Find(detail, ref ux, ref uz, y + top)) return false;
                    lean = Math.Min(MostLean, ((x - ux) * hx + (z - uz) * hz) / top);
                    open = lean - FeatureEdit.ScarLeastLean;
                    if (open * run >= deep) break;
                    run = Math.Max(run, Math.Min(Math.Min(1.5f * (rim - y), RunSteep * wide), deep / Math.Max(open, 1e-3f)));
                }
                deep = Math.Min(deep, open * run);
                if (deep < (face ? 0.5f * FaceDeepLoM : DeepLeastM)) return false;
                scar = new FeatureEdit
                {
                    Kind = FeatureEdit.Carve, Shape = FeatureEdit.Scar, R = RadiusM, S = blend,
                    Ax = x + 0.5f * wide * hz, Az = z - 0.5f * wide * hx, Ay = y - slant * wide, Bx = x - 0.5f * wide * hz, Bz = z + 0.5f * wide * hx, By = y + slant * wide,
                    W = deep, H = lean, T = lean - deep / run, Coarse = grade,
                    Above = across * size, Bed = high * size,
                };
                fits = Fit(w, detail, foot, rim, wide, ref scar);
            }
            if (!fits) return false;
            if (old) scar.F *= OldLeft;
            return true;
        }

        static void Blocks(byte kind, out float across, out float high)
        {
            switch ((RockKind)kind)
            {
                case RockKind.Granite: across = 11f; high = 8f; break;
                case RockKind.Limestone: across = 4f; high = 2.4f; break;
                case RockKind.Sandstone: across = 5f; high = 2.2f; break;
                case RockKind.Shale: across = 2.4f; high = 1.6f; break;
                default: across = 2.2f; high = 3.6f; break;
            }
        }

        static bool Find(TerrainDetail detail, ref float x, ref float z, float y)
        {
            float was = detail.Sample(x, z);
            for (float s = 0f; s < FindM; s += 1f)
            {
                float g = Slope(detail, x, z, 2f, out float gx, out float gz), way = was > y ? -1f : 1f;
                if (g < 0.1f) return false;
                float nx = x + way * gx / g, nz = z + way * gz / g, now = detail.Sample(nx, nz);
                if (was > y != now > y)
                {
                    float t = (y - was) / (now - was);
                    x += t * (nx - x);
                    z += t * (nz - z);
                    return true;
                }
                x = nx;
                z = nz;
                was = now;
            }
            return false;
        }

        static bool Fit(GeneratedWorld w, TerrainDetail detail, float foot, float rim, float wide, ref FeatureEdit scar)
        {
            float g = Math.Max(1f, wide / WideSamples), side = Math.Min(SideMostM, SideWide * wide + 8f), back = Math.Min(SpreadMostM, scar.W + (rim - Math.Min(scar.Ay, scar.By)) * scar.H + 0.5f * wide + 6f);
            scar.N = side + g;
            scar.Step = back + g;
            float ux = (scar.Bx - scar.Ax) / wide, uz = (scar.Bz - scar.Az) / wide, mx = 0.5f * (scar.Ax + scar.Bx), mz = 0.5f * (scar.Az + scar.Bz);
            float most = 0f, inward = 0f, low = float.MaxValue, high = float.MinValue, m3 = 0f, over = scar.ScarNoise + 0.625f * scar.R, rise = scar.ScarRise, turn = scar.ScarTurn;
            int nu = (int)((0.5f * wide + side) / g), nq = (int)(back / g);
            var plan = scar.ScarPlanOf();
            for (int end = -1; end <= 1; end += 2)
                for (int i = -nu; i <= nu; i++)
                {
                    float u = i * g, q = end * nq * g, x = mx + u * ux - q * uz, z = mz + u * uz + q * ux;
                    var c = plan.At(x, z);
                    if (c.Ok && c.Level(over, -rise, -turn) is var edge && edge < float.MaxValue && edge < detail.Smooth(x, z) + NearField.OutcropMaxM && edge < detail.Sample(x, z)) return false;
                }
            for (int j = -nq; j <= nq; j++)
                for (int i = -nu; i <= nu; i++)
                {
                    float u = i * g, q = j * g, x = mx + u * ux - q * uz, z = mz + u * uz + q * ux;
                    var c = plan.At(x, z);
                    if (!c.Ok) continue;
                    float lo = c.Level(over, -rise, -turn);
                    if (lo == float.MaxValue) continue;
                    if (lo >= detail.Smooth(x, z) + NearField.OutcropMaxM) continue;
                    float ground = detail.Sample(x, z);
                    if (lo >= ground) continue;
                    if (Math.Abs(i) == nu || Math.Abs(j) == nq) return false;
                    int at = CellAt(w, x, z);
                    if (at < 0 || w.Sea[at] || w.Water.Lake(at) >= 0 || w.Water.River(at)) return false;
                    float floor = c.Level(0f);
                    if (floor < ground) m3 += g * g * (ground - floor);
                    most = Math.Max(most, Math.Abs(u));
                    inward = Math.Max(inward, Math.Abs(q));
                    low = Math.Min(low, lo);
                    high = Math.Max(high, ground);
                }
            if (m3 < Math.Max(LeastM3, LeastFill * wide * wide * scar.W) || low < 1f) return false;
            scar.N = Math.Max(0f, most - 0.5f * wide) + 1.5f * g;
            scar.Step = inward + 1.5f * g;
            scar.D = high + RimSlackM * (1f + 2f * g);
            scar.F = m3;
            scar.P = low;
            return true;
        }

        static float Lerp(float a, float b, float t) => a + (b - a) * t;

        sealed class Wall
        {
            public float[] X, Z;
            public int Cell;
        }

        static float Slope(TerrainDetail d, float x, float z, float r, out float gx, out float gz)
        {
            gx = (d.Sample(x + r, z) - d.Sample(x - r, z)) / (2f * r);
            gz = (d.Sample(x, z + r) - d.Sample(x, z - r)) / (2f * r);
            return (float)Math.Sqrt(gx * gx + gz * gz);
        }

        static int CellAt(GeneratedWorld w, float x, float z)
        {
            int n = w.Config.Size, i = (int)Math.Round(x / w.Config.CellMeters), j = (int)Math.Round(z / w.Config.CellMeters);
            return i >= 0 && j >= 0 && i < n && j < n ? j * n + i : -1;
        }

        static bool Wet(GeneratedWorld w, float x, float z, float hx, float hz, float run, ref float foot)
        {
            bool wet = false;
            for (float far = run; far <= run + WetNearM; far += 0.5f * WetNearM)
            {
                int i = CellAt(w, x + far * hx, z + far * hz);
                if (i < 0 || !w.Sea[i] && w.Water.Lake(i) < 0 && !w.Water.River(i)) continue;
                float level = w.Water.Surface(i, w.Sea[i], w.HeightOf(i));
                if (level < foot - WetRiseM) continue;
                foot = Math.Max(foot, level + WetFootM);
                wet = true;
            }
            foot = Math.Max(foot, WetFootM);
            return wet;
        }

        static void Foot(TerrainDetail d, float x, float z, float hx, float hz, out float run, out float foot)
        {
            run = 0f;
            foot = d.Sample(x, z);
            float start = foot;
            for (float s = FootStepM; s <= OutMaxM; s += FootStepM)
            {
                float y = d.Sample(x + s * hx, z + s * hz), far = d.Sample(x + (s + 3f * FootStepM) * hx, z + (s + 3f * FootStepM) * hz);
                run = s;
                foot = y;
                if (start - y > FootDropM) return;
                if (s >= 3f * FootStepM && y - far < FootSlope * 3f * FootStepM) return;
            }
        }

        static float Rim(TerrainDetail d, float x, float z, float hx, float hz, float reach)
        {
            float top = d.Sample(x, z);
            for (float s = FootStepM; s <= reach; s += FootStepM) top = Math.Max(top, d.Sample(x - s * hx, z - s * hz));
            return top;
        }

        struct Node
        {
            public float X, Z, Hx, Hz, Out, Foot, Rim;
            public byte Rock;
            public bool Good;

            public bool Meets(in Node o)
            {
                float dx = o.X - X, dz = o.Z - Z;
                return dx * dx + dz * dz < ClearM * ClearM && Hx * o.Hx + Hz * o.Hz > 0f && o.Foot - Rim < TierGapM && Foot - o.Rim < TierGapM;
            }
        }

        static List<Wall> Walls(GeneratedWorld w, TerrainDetail detail, RockMass mass, List<FeatureEdit> taken)
        {
            int n = w.Config.Size, m = Features.EdgeCells + (int)Math.Ceiling(OutMaxM / w.Config.CellMeters) + 1, reach = (int)Math.Ceiling(OutMaxM / w.Config.CellMeters);
            float cm = w.Config.CellMeters;
            var rows = new List<(float Drop, int Cell)>[n];
            Workers.For(m, n - m, y =>
            {
                rows[y] = new List<(float, int)>();
                for (int x = m; x < n - m; x++)
                {
                    int i = y * n + x;
                    float gx = (w.Height[i + 1] - w.Height[i - 1]) / (2f * cm), gz = (w.Height[i + n] - w.Height[i - n]) / (2f * cm), g = (float)Math.Sqrt(gx * gx + gz * gz);
                    if (g < KeepSlope || !Features.Dry(w, i)) continue;
                    int ox = (int)Math.Round(x - reach * gx / g), oz = (int)Math.Round(y - reach * gz / g), rx = (int)Math.Round(x + 2f * gx / g), rz = (int)Math.Round(y + 2f * gz / g);
                    float drop = w.Height[rz * n + rx] - Math.Max(0f, w.Height[oz * n + ox]);
                    if (drop >= WallDropM) rows[y].Add((drop, i));
                }
            });
            var seeds = new List<(float Drop, int Cell)>();
            for (int y = m; y < n - m; y++) seeds.AddRange(rows[y]);
            seeds.Sort((a, b) => a.Drop != b.Drop ? b.Drop.CompareTo(a.Drop) : a.Cell.CompareTo(b.Cell));
            var busy = new Dictionary<int, (float Lo, float Hi)>();
            foreach (var e in taken)
            {
                if (e.Shape == FeatureEdit.Overhang) continue;
                int x0 = Math.Max(0, (int)((e.MinX - ClearM) / cm)), x1 = Math.Min(n - 1, (int)((e.MaxX + ClearM) / cm) + 1), z0 = Math.Max(0, (int)((e.MinZ - ClearM) / cm)), z1 = Math.Min(n - 1, (int)((e.MaxZ + ClearM) / cm) + 1);
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                        busy[z * n + x] = busy.TryGetValue(z * n + x, out var v) ? (Math.Min(v.Lo, e.MinY), Math.Max(v.Hi, e.MaxY)) : (e.MinY, e.MaxY);
            }
            var seen = new bool[n * n];
            var near = new Dictionary<(int, int), List<Node>>();
            var walls = new List<Wall>();
            foreach (var s in seeds)
                if (!seen[s.Cell]) Trace(w, detail, mass, s.Cell, busy, seen, near, walls);
            return walls;
        }

        static Node At(GeneratedWorld w, TerrainDetail detail, RockMass mass, float x, float z, Dictionary<int, (float Lo, float Hi)> busy, Dictionary<(int, int), List<Node>> near)
        {
            var p = new Node { X = x, Z = z };
            int cell = CellAt(w, x, z);
            if (cell < 0 || Slope(detail, x, z, w.Config.CellMeters, out float sx, out float sz) is var sl && sl <= 0f) return p;
            p.Hx = -sx / sl;
            p.Hz = -sz / sl;
            Foot(detail, x, z, p.Hx, p.Hz, out p.Out, out p.Foot);
            Wet(w, x, z, p.Hx, p.Hz, p.Out, ref p.Foot);
            p.Rim = Rim(detail, x, z, p.Hx, p.Hz, FeatureEdit.ScarDeepM + RadiusM);
            p.Rock = mass.KindAt(cell, 0.5f * (p.Foot + p.Rim));
            if (p.Rim - p.Foot < NodeDropM || p.Rim - p.Foot > MostDropM || w.Sketch?.Landmark != null && w.Sketch.Landmark[cell]) return p;
            float front = p.Out + ApronM;
            for (int a = 0; a <= 12; a++)
            {
                float far = Lerp(-RimReachM, front, a / 12f);
                int i = CellAt(w, x + far * p.Hx, z + far * p.Hz);
                if (i < 0 || busy.TryGetValue(i, out var v) && v.Lo < p.Rim + ThickM && v.Hi > p.Foot - ClearM) return p;
            }
            int gx = (int)(x / NearM), gz = (int)(z / NearM);
            for (int j = gz - 1; j <= gz + 1; j++)
                for (int i = gx - 1; i <= gx + 1; i++)
                    if (near.TryGetValue((i, j), out var list))
                        foreach (var o in list) if (p.Meets(o)) return p;
            p.Good = true;
            return p;
        }

        static void Trace(GeneratedWorld w, TerrainDetail detail, RockMass mass, int cell, Dictionary<int, (float Lo, float Hi)> busy, bool[] seen, Dictionary<(int, int), List<Node>> near, List<Wall> walls)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters, x = cell % n * cm, z = cell / n * cm;
            seen[cell] = true;
            if (Slope(detail, x, z, cm, out float gx, out float gz) is var g && g <= 0f) return;
            Foot(detail, x, z, -gx / g, -gz / g, out _, out float foot);
            float level = foot + LineShare * (Rim(detail, x, z, -gx / g, -gz / g, FeatureEdit.ScarDeepM + RadiusM) - foot);
            if (!Cliffs.OnContour(detail, level, ref x, ref z, gx / g, gz / g, KeepSlope)) return;
            bool Keep(int i) => Features.Dry(w, i);
            var back = Cliffs.Trace(w, detail, level, x, z, -1f, TraceSteps, KeepSlope, Keep);
            var on = Cliffs.Trace(w, detail, level, x, z, 1f, TraceSteps, KeepSlope, Keep);
            var line = new List<Node>();
            for (int k = back.Count - 2; k >= 0; k -= 2) line.Add(At(w, detail, mass, back[k], back[k + 1], busy, near));
            line.Add(At(w, detail, mass, x, z, busy, near));
            for (int k = 0; k < on.Count; k += 2) line.Add(At(w, detail, mass, on[k], on[k + 1], busy, near));
            int wide = (int)(SeenM / cm);
            foreach (var p in line)
            {
                int i = (int)Math.Round(p.X / cm), j = (int)Math.Round(p.Z / cm);
                for (int b = Math.Max(0, j - wide); b <= Math.Min(n - 1, j + wide); b++)
                    for (int a = Math.Max(0, i - wide); a <= Math.Min(n - 1, i + wide); a++) seen[b * n + a] = true;
            }
            for (int from = 0; from < line.Count;)
            {
                if (!line[from].Good) { from++; continue; }
                int to = from, other = 0;
                for (; to + 1 < line.Count && line[to + 1].Good; to++)
                {
                    Node last = line[to], next = line[to + 1], first = line[from];
                    if (Math.Abs(next.Foot - last.Foot) > FootJumpM || Math.Abs(next.Foot - first.Foot) > FootJumpM || (to - from) * Cliffs.StepM >= MaxLineM) break;
                    other = next.Rock == first.Rock ? 0 : other + 1;
                    if (other >= OtherRock) { to -= other - 1; break; }
                    bool loop = false;
                    for (int k = from; k < to - LoopSteps && !loop; k++) loop = next.Meets(line[k]);
                    if (loop) break;
                }
                if ((to - from) * Cliffs.StepM >= MinLineM)
                {
                    var wall = new Wall { X = new float[to - from + 1], Z = new float[to - from + 1], Cell = CellAt(w, line[from].X, line[from].Z) };
                    for (int k = from; k <= to; k++) { wall.X[k - from] = line[k].X; wall.Z[k - from] = line[k].Z; }
                    walls.Add(wall);
                    for (int k = from; k <= to; k++)
                    {
                        var key = ((int)(line[k].X / NearM), (int)(line[k].Z / NearM));
                        if (!near.TryGetValue(key, out var list)) near[key] = list = new List<Node>();
                        list.Add(line[k]);
                    }
                    for (int k = to + 1; k < line.Count; k++)
                    {
                        var p = line[k];
                        for (int q = from; q <= to && p.Good && k - q > LoopSteps; q++) if (p.Meets(line[q])) p.Good = false;
                        line[k] = p;
                    }
                }
                from = Math.Max(from + 1, to);
            }
        }
    }
}
