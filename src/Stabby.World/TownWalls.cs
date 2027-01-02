using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public struct WallSurvey
    {
        public int Pieces, Tries, FromOutside, FromInside, Joints, Steps, Slits, Leaning, Small, Loose;
        public float Lowest, Highest, WorstStep;
        public string Fault;
    }

    public sealed partial class ObjectField
    {
        public const float WallStepM = 0.05f, WallSlitM = 0.03f, WallJoinM = 0.8f;
        static readonly float[] JumpRuns = { 0.6f, 1.8f, 3.2f, 4.6f, 6f, 7.5f };

        float FeetAt(float x, float z, bool beds) => !beds ? OasisFoot(x, z) : OnPlot(x, z, out float top) ? Math.Max(top, OasisFoot(x, z)) : BenchGround(x, z, OasisFoot(x, z));

        static List<(int a, int ea, int b, int eb)> WallJoints(List<ObjectInstance> walls)
        {
            var all = new List<(float far, int a, int ea, int b, int eb)>();
            var ends = new float[4 * walls.Count];
            for (int i = 0; i < walls.Count; i++) WallEnds(walls[i], out ends[4 * i], out ends[4 * i + 1], out ends[4 * i + 2], out ends[4 * i + 3]);
            float Off(int i, int e, int j) => (float)Math.Sqrt(PointSegment2(ends[4 * i + 2 * e], ends[4 * i + 2 * e + 1], ends[4 * j], ends[4 * j + 1], ends[4 * j + 2], ends[4 * j + 3]));
            for (int i = 0; i < walls.Count; i++)
                for (int j = i + 1; j < walls.Count; j++)
                {
                    float dx = walls[i].X - walls[j].X, dz = walls[i].Z - walls[j].Z, reach = 0.5f * (walls[i].Size + walls[j].Size) + 2f * WallJoinM;
                    if (dx * dx + dz * dz > reach * reach) continue;
                    for (int e = 0; e < 4; e++)
                    {
                        float far = Math.Max(Off(i, e & 1, j), Off(j, e >> 1, i));
                        float ux = ends[4 * i + 2 * (e & 1)] - walls[i].X, uz = ends[4 * i + 2 * (e & 1) + 1] - walls[i].Z, vx = ends[4 * j + 2 * (e >> 1)] - walls[j].X, vz = ends[4 * j + 2 * (e >> 1) + 1] - walls[j].Z;
                        if (far < WallJoinM && ux * vx + uz * vz < 0f) all.Add((far, i, e & 1, j, e >> 1));
                    }
                }
            all.Sort();
            var taken = new bool[2 * walls.Count];
            var joints = new List<(int, int, int, int)>();
            foreach (var (_, a, ea, b, eb) in all)
            {
                if (taken[2 * a + ea] || taken[2 * b + eb]) continue;
                taken[2 * a + ea] = taken[2 * b + eb] = true;
                joints.Add((a, ea, b, eb));
            }
            return joints;
        }

        float WallSlit(in ObjectInstance a, int ea, in ObjectInstance b, int eb)
        {
            float sa = ea == 0 ? -1f : 1f, sb = eb == 0 ? 1f : -1f, worst = 0f;
            Rotate(a, sa, 0f, 0f, out float ax, out _, out float az);
            Rotate(b, sb, 0f, 0f, out float bx, out _, out float bz);
            float al = (float)Math.Sqrt(ax * ax + az * az), bl = (float)Math.Sqrt(bx * bx + bz * bz);
            ax /= al; az /= al; bx /= bl; bz /= bl;
            float la = 0.5f * Structures.WallSpan * a.Size * al, lb = 0.5f * Structures.WallSpan * b.Size * bl, ha = TownWallHalf(a.Def, a.Size), hb = TownWallHalf(b.Def, b.Size), sin = ax * bz - az * bx;
            float gx = b.X - bx * lb - a.X - ax * la, gz = b.Z - bz * lb - a.Z - az * la;
            if (Math.Abs(sin) < 0.05f) return gx * ax + gz * az;
            for (int s = -1; s <= 1; s += 2)
            {
                if (Within(a, ax, az, la, -s * az * ha, s * ax * ha, b, bx, bz, lb, hb) || Within(b, -bx, -bz, lb, -s * bz * hb, s * bx * hb, a, ax, az, la, ha)) continue;
                float px = gx - s * bz * hb + s * az * ha, pz = gz + s * bx * hb - s * ax * ha;
                float t = (px * bz - pz * bx) / sin, u = (px * az - pz * ax) / sin;
                worst = Math.Max(worst, Math.Max(t, -u));
            }
            return worst;
        }

        bool WallShut(in ObjectInstance a, in ObjectInstance b)
        {
            var pair = new List<ObjectInstance> { a, b };
            foreach (var (i, ei, j, ej) in WallJoints(pair)) return WallSlit(pair[i], ei, pair[j], ej) <= WallSlitM;
            return false;
        }

        struct RunUp
        {
            public float X, Z, Dx, Dz, Open, Over;
            public bool Outside;
        }

        static readonly float[] FanCos = { 1f, 0.9659258f, 0.8660254f, 0.7071068f, 0.5f, 0.2588190f }, FanSin = { 0f, 0.2588190f, 0.5f, 0.7071068f, 0.8660254f, 0.9659258f };

        static float RiseAfter(float run)
        {
            float t = run / Walk.SprintSpeed;
            return t < Walk.JumpSpeed / Walk.Gravity ? Walk.JumpRise : Walk.JumpSpeed * t - 0.5f * Walk.Gravity * t * t;
        }

        void RunUps(Func<float, float, float> feet, ColumnRegions props, int d, float x, float z, float ox, float oz, float beside, float reach, List<RunUp> runs)
        {
            runs.Clear();
            float slope = lib.Objects[d].Placement.SlopeMax;
            for (int side = -1; side <= 1; side += 2)
            {
                float nx = side * ox, nz = side * oz, fx = x + beside * nx, fz = z + beside * nz, foot = feet(fx, fz), on = foot;
                bool stands = Stands(props, fx, fz, ref on);
                for (int k = 1 - FanCos.Length; k < FanCos.Length; k++)
                {
                    float cos = FanCos[Math.Abs(k)], sin = k < 0 ? -FanSin[-k] : FanSin[k];
                    var run = new RunUp { X = fx, Z = fz, Dx = cos * nx - sin * nz, Dz = cos * nz + sin * nx, Open = reach, Over = (stands ? on : foot) + Walk.JumpRise, Outside = side > 0 };
                    bool clear = stands;
                    for (float r = RunStepM; r <= reach; r += RunStepM)
                    {
                        float px = fx + r * run.Dx, pz = fz + r * run.Dz, y = feet(px, pz), up = y;
                        if (y - foot > Walk.StepUp + slope * r) { run.Open = r - RunStepM; break; }
                        bool stood = Stands(props, px, pz, ref up);
                        clear = clear && stood;
                        run.Over = Math.Max(run.Over, Math.Max(clear ? up : y, RockTop(px, pz)) + RiseAfter(r));
                        if (stood && !clear && up > y) run.Over = Math.Max(run.Over, Vault(props, run, r, up));
                    }
                    runs.Add(run);
                }
            }
        }

        float RockTop(float x, float z)
        {
            var bins = FootBins;
            float hi = float.MinValue, lo = float.MaxValue;
            foreach (int id in bins.Ids(x, z, x, z))
            {
                ref var e = ref bins.Edits[id];
                if (e.Kind != FeatureEdit.Add || x < e.MinX || x > e.MaxX || z < e.MinZ || z > e.MaxZ) continue;
                hi = Math.Max(hi, e.MaxY);
                lo = Math.Min(lo, e.MinY);
            }
            return hi < lo ? hi : Walk.Surface(new DetailGround { Detail = detail }, bins.Cell(x, z), Features.LatticeStepM, x, z, hi + Walk.Probe, lo);
        }

        static float Vault(ColumnRegions props, in RunUp way, float run, float y)
        {
            const float dt = RunStepM / Walk.SprintSpeed;
            float up = Walk.JumpSpeed;
            for (float r = run - RunStepM; r > 0f; r -= RunStepM)
            {
                y += (up - 0.5f * Walk.Gravity * dt) * dt;
                up -= Walk.Gravity * dt;
                float top = Obstacles.Top(props, way.X + r * way.Dx, way.Z + r * way.Dz, Walk.Radius - Walk.Skin, y + 1e-3f, y + Walk.Height);
                if (top <= y) continue;
                if (top > y + Walk.ObjectStep) return float.MinValue;
                y = top;
                up = Math.Max(0f, up);
            }
            return y + (up > 0f ? 0.5f * up * up / Walk.Gravity : 0f);
        }

        static bool Within(in ObjectInstance a, float ax, float az, float la, float sx, float sz, in ObjectInstance b, float bx, float bz, float lb, float hb)
        {
            float px = a.X + ax * la + sx - b.X, pz = a.Z + az * la + sz - b.Z;
            return Math.Abs(px * bx + pz * bz) <= lb + WallSlitM && Math.Abs(px * bz - pz * bx) <= hb + WallSlitM;
        }

        static List<ObjectColumn> Beside(List<ObjectColumn> all, in ObjectInstance o, float reach)
        {
            var near = new List<ObjectColumn>();
            reach += 0.5f * o.Size;
            foreach (var c in all) if ((c.X - o.X) * (c.X - o.X) + (c.Z - o.Z) * (c.Z - o.Z) < reach * reach) near.Add(c);
            return near;
        }

        List<ObjectColumn> PropsOf(TownPlan plan, PartShapes shapes, int wall)
        {
            var props = new List<ObjectColumn>();
            foreach (var o in plan.Members) if (o.Def != wall) AddColumns(lib, shapes, o, props);
            foreach (var o in plan.Works) if (!IsTownGate(o.Def)) AddColumns(lib, shapes, o, props);
            return props;
        }

        static float LowTop(List<ObjectColumn> near, float x, float z)
        {
            float low = float.MaxValue;
            foreach (var c in near) if ((c.X - x) * (c.X - x) + (c.Z - z) * (c.Z - z) < LowTopM * LowTopM) low = Math.Min(low, c.Top);
            return low < float.MaxValue ? low : float.MinValue;
        }

        static bool Stands(ColumnRegions cols, float x, float z, ref float y)
        {
            float most = y + Walk.JumpRise + Walk.ObjectStep;
            for (float top; (top = Obstacles.Top(cols, x, z, Walk.Radius - Walk.Skin, y + 1e-3f, y + Walk.Height)) > y;)
            {
                if (top > most) return false;
                y = top;
            }
            return true;
        }

        bool JumpsWall(List<ObjectInstance> walls, ColumnRegions cols, in RunUp way, float nx, float nz, float beside, float run, float stand)
        {
            const float dt = 1f / 60f;
            var ground = new DetailGround { Detail = detail };
            float ix = -way.Dx, iz = -way.Dz, px = way.X - run * ix, pz = way.Z - run * iz, py = stand, up = Walk.JumpSpeed, cos = ix * nx + iz * nz;
            bool airborne = true;
            for (int k = (int)Math.Ceiling((run + beside / cos) / (Walk.SprintSpeed * dt)) + JumpSpareSteps; k > 0; k--)
            {
                float air = py, fall = Walk.FallSpeed * dt;
                if (airborne)
                {
                    air = py + (up - 0.5f * Walk.Gravity * dt) * dt;
                    up -= Walk.Gravity * dt;
                    fall = Math.Max(0f, py - air);
                    py = Math.Max(py, air);
                }
                Walk.Step(ground, EditBins.Cell(px, pz), cols, Features.LatticeStepM, ref px, ref py, ref pz, Walk.SprintSpeed * dt * ix, Walk.SprintSpeed * dt * iz, fall);
                if (airborne && up <= 0f && py > air + 1e-4f) airborne = false;
                if ((px - way.X) * nx + (pz - way.Z) * nz > beside)
                {
                    float cx = px, cz = pz;
                    return walls.Exists(m => WallCovers(m, cx, cz));
                }
            }
            return false;
        }

        public WallSurvey SurveyWall(TownPlan plan)
        {
            var got = new WallSurvey { Lowest = float.MaxValue };
            int d = townWall[plan.Town];
            if (plan.GateM <= 0f || d < 0)
            {
                if (plan.WallAsked) got.Fault = "asks for a wall and has none";
                return got;
            }
            var walls = plan.Members.FindAll(m => m.Def == d);
            var shapes = PartShapes.Of(lib);
            var list = new List<ObjectColumn>();
            var props = PropsOf(plan, shapes, d);
            var tops = new float[2 * walls.Count];
            string fault = null;
            void Say(string what, float x, float z) => fault ??= $"has a wall {what} at {x:F0},{z:F0}";
            got.Pieces = walls.Count;
            var pl = lib.Objects[d].Placement;
            for (int i = 0; i < walls.Count; i++)
            {
                var o = walls[i];
                int from = list.Count;
                AddColumns(lib, shapes, o, list);
                WallEnds(o, out float ax, out float az, out float bx, out float bz);
                for (int e = 0; e < 2; e++)
                {
                    float ex = e == 0 ? ax : bx, ez = e == 0 ? az : bz, near = float.MaxValue;
                    for (int k = from; k < list.Count; k++)
                    {
                        float far = (list[k].X - ex) * (list[k].X - ex) + (list[k].Z - ez) * (list[k].Z - ez);
                        if (far < near) { near = far; tops[2 * i + e] = list[k].Top; }
                    }
                }
                if (o.Size < pl.SizeMinM - 1e-3f) { got.Small++; Say($"piece of {o.Size:F2} m, below the least {pl.SizeMinM} m", o.X, o.Z); }
                if (Math.Abs(o.Qx) + Math.Abs(o.Qz) > 0.01f) { got.Leaning++; Say("piece that leans", o.X, o.Z); }
                float loose = WallLoose(o);
                if (loose > 0f) { got.Loose++; Say($"foot {loose:F2} m above the ground", o.X, o.Z); }
            }
            var gates = GatesOf(plan);
            foreach (var g in gates) AddColumns(lib, shapes, g, list);
            foreach (var (a, ea, b, eb) in WallJoints(walls))
            {
                got.Joints++;
                float slit = WallSlit(walls[a], ea, walls[b], eb);
                if (slit > WallSlitM) { got.Slits++; Say($"slit of {slit:F2} m", walls[a].X, walls[a].Z); }
                JointAt(walls[a], ea, walls[b], eb, out float jx, out float jz);
                float step = Math.Abs(TopAt(walls[a], tops[2 * a], tops[2 * a + 1], jx, jz) - TopAt(walls[b], tops[2 * b], tops[2 * b + 1], jx, jz));
                got.WorstStep = Math.Max(got.WorstStep, step);
                if (step > WallStepM) { got.Steps++; Say($"top step of {step:F2} m", walls[a].X, walls[a].Z); }
            }
            var runs = new List<RunUp>();
            for (int at = 0; at < walls.Count; at++)
            {
                var o = walls[at];
                Rotate(o, 1f, 0f, 0f, out float ux, out _, out float uz);
                float ul = (float)Math.Sqrt(ux * ux + uz * uz), half = 0.5f * Structures.WallSpan * o.Size * ul, thick = TownWallHalf(d, o.Size) + Walk.Radius + 0.05f;
                ux /= ul; uz /= ul;
                var near = Beside(list, o, JumpRuns[JumpRuns.Length - 1] + 2.5f);
                var beside = Beside(props, o, JumpRuns[JumpRuns.Length - 1] + 2.5f);
                beside.AddRange(near);
                var cols = ColumnRegions.Whole(beside);
                var feet = FeetNear(plan, o.X, o.Z, half + thick + JumpRuns[JumpRuns.Length - 1], true);
                float ix = -uz, iz = ux;
                if (ix * (plan.X - o.X) + iz * (plan.Z - o.Z) < 0f) { ix = -ix; iz = -iz; }
                bool ledges = gates.Exists(g => (g.X - o.X) * (g.X - o.X) + (g.Z - o.Z) * (g.Z - o.Z) < GateRelayM * GateRelayM);
                int n = Math.Max(1, (int)(2f * half));
                for (int s = 0; s < n; s++)
                {
                    float t = half * ((2f * s + 1f) / n - 1f), x = o.X + ux * t, z = o.Z + uz * t;
                    bool outside = false, inside = false;
                    float low = LowTop(near, x, z) - Walk.ObjectStep - 0.5f * WallNeedStepM;
                    RunUps(feet, cols, d, x, z, -ix, -iz, thick, JumpRuns[JumpRuns.Length - 1], runs);
                    foreach (var way in runs)
                    {
                        if (!ledges && low > way.Over || (way.Outside ? outside : inside)) continue;
                        float into = way.Outside ? 1f : -1f, over = float.MinValue, from = 0f;
                        bool clear = true;
                        foreach (float run in JumpRuns)
                        {
                            if (run > way.Open) break;
                            for (; from <= run; from += RunStepM)
                            {
                                float fx = way.X + from * way.Dx, fz = way.Z + from * way.Dz, y = feet(fx, fz), up = y;
                                clear = clear && Stands(cols, fx, fz, ref up);
                                over = Math.Max(over, Math.Max(clear ? up : y, RockTop(fx, fz)) + RiseAfter(from));
                            }
                            float px = way.X + run * way.Dx, pz = way.Z + run * way.Dz, stand = feet(px, pz);
                            if (!Stands(cols, px, pz, ref stand)) continue;
                            if (low > (clear ? Math.Max(over, stand + RiseAfter(run)) : way.Over) || !JumpsWall(walls, cols, way, into * ix, into * iz, thick, run, stand)) continue;
                            outside |= way.Outside;
                            inside |= !way.Outside;
                            break;
                        }
                    }
                    got.Tries++;
                    float high = TopAt(o, tops[2 * at], tops[2 * at + 1], x, z) - Math.Max(feet(x + ix * thick, z + iz * thick), feet(x - ix * thick, z - iz * thick));
                    got.Lowest = Math.Min(got.Lowest, high);
                    got.Highest = Math.Max(got.Highest, high);
                    if (outside) { got.FromOutside++; Say("a jump from outside clears", x, z); }
                    if (inside) { got.FromInside++; Say("a jump from inside clears", x, z); }
                }
            }
            float least = lib.Towns[plan.Town].WallHeightM - WallStepM;
            if (got.Lowest < least) fault ??= $"has a wall that stands {got.Lowest:F2} m high, below the {least:F2} m it needs";
            got.Fault = fault;
            return got;
        }

        static void JointAt(in ObjectInstance a, int ea, in ObjectInstance b, int eb, out float x, out float z)
        {
            WallEnds(a, out float ax, out float az, out float bx, out float bz);
            x = ea == 0 ? ax : bx;
            z = ea == 0 ? az : bz;
            WallEnds(b, out ax, out az, out bx, out bz);
            x = 0.5f * (x + (eb == 0 ? ax : bx));
            z = 0.5f * (z + (eb == 0 ? az : bz));
        }

        static float TopAt(in ObjectInstance o, float t0, float t1, float x, float z)
        {
            WallEnds(o, out float ax, out float az, out float bx, out float bz);
            float dx = bx - ax, dz = bz - az;
            return t0 + (t1 - t0) * ((x - ax) * dx + (z - az) * dz) / (dx * dx + dz * dz);
        }

        public float WallLoose(in ObjectInstance o, bool beds = true)
        {
            float half = 0.5f * Structures.WallSpan * o.Size, thick = TownWallHalf(o.Def, o.Size), grade = Structures.TownWallGrade(o.Variant), foot = -Structures.RingDeep * lib.Objects[o.Def].Parts[0].ScaleY * o.Size, worst = float.MinValue;
            for (int s = -10; s <= 10; s++)
                for (int side = -1; side <= 1; side += 2)
                {
                    float u = 0.1f * s * half;
                    Rotate(o, u, foot + grade * u, side * thick, out float x, out float y, out float z);
                    worst = Math.Max(worst, o.Y + y - FeetAt(o.X + x, o.Z + z, beds));
                }
            return worst;
        }

        const float WallEaseM = 0.6f, WallMarginM = 0.15f, WallReachM = 10f, WallNeedStepM = 0.5f, LowTopM = 1.5f, RunStepM = 0.25f, WallBinM = 0.01f, WallKinkM3 = 0.02f, WallDipM2 = 10f, WallCloseM = 0.5f * WallStepM;
        const int JumpSpareSteps = 20;

        public void WallsOnBeds()
        {
            if (benches.Length == 0) return;
            foreach (var plan in LaidTowns()) WallTops(plan, true);
            townChunks = BinTowns(townPlans);
        }

        public void WallTops(TownPlan plan, bool beds = false) => WallTops(plan, beds, null);

        void WallTops(TownPlan plan, bool beds, Dictionary<(float, float, float, float, float), float[][]> known)
        {
            int d = townWall[plan.Town];
            if (plan.GateM <= 0f || d < 0) return;
            var at = new List<int>();
            for (int i = 0; i < plan.Members.Count; i++) if (plan.Members[i].Def == d) at.Add(i);
            var walls = plan.Members.FindAll(m => m.Def == d).ConvertAll(WallFront);
            var link = new int[2 * walls.Count];
            Array.Fill(link, -1);
            foreach (var (a, ea, b, eb) in WallJoints(walls)) { link[2 * a + ea] = 2 * b + eb; link[2 * b + eb] = 2 * a + ea; }
            var done = new bool[walls.Count];
            var props = PropsOf(plan, shapes, d);
            for (int pass = 0; pass < 2; pass++)
                for (int end = 0; end < link.Length; end++)
                {
                    if (done[end >> 1] || (pass == 0 && link[end] >= 0)) continue;
                    var chain = new List<int>();
                    for (int e = end; e >= 0 && !done[e >> 1]; e = link[e ^ 1]) { done[e >> 1] = true; chain.Add(e); }
                    WallChain(plan, walls, chain, props, beds, known);
                }
            for (int i = 0; i < at.Count; i++) plan.Members[at[i]] = walls[i];
        }

        bool WallHangs(in ObjectInstance o) => o.Y > FeetAt(o.X, o.Z, false) + WallStepM || WallLoose(o, false) > 0f;

        List<int> WallsSlit(List<ObjectInstance> laid)
        {
            var slit = new List<int>();
            foreach (var (a, ea, b, eb) in WallJoints(laid)) if (WallSlit(laid[a], ea, laid[b], eb) > WallSlitM) slit.Add(a);
            return slit;
        }

        List<int> WallsHung(TownPlan plan, int d, int from, Dictionary<(float, float, float, float, float), float[][]> known = null)
        {
            var hung = new List<int>();
            for (int grow = 1; grow >= 0; grow--)
            {
                var laid = plan.Members.GetRange(from, plan.Members.Count - from);
                hung.Clear();
                WallTops(plan, false, known);
                for (int i = 0; i < laid.Count; i++) if (WallHangs(plan.Members[from + i])) hung.Add(i);
                plan.Members.RemoveRange(from, laid.Count);
                plan.Members.AddRange(laid);
                if (hung.Count == 0) break;
                for (int i = 0; i < hung.Count * grow; i++)
                {
                    var o = laid[hung[i]];
                    Rotate(o, 1f, 0f, 0f, out float ux, out _, out float uz);
                    float ul = (float)Math.Sqrt(ux * ux + uz * uz);
                    if (!TryWall(plan, d, o.X, o.Z, lib.Objects[d].Placement.SizeMaxM, ux / ul, uz / ul)) continue;
                    plan.Members[from + hung[i]] = plan.Members[plan.Members.Count - 1];
                    plan.Members.RemoveAt(plan.Members.Count - 1);
                }
            }
            return hung;
        }

        float WallNeed(TownPlan plan, int d, float x, float z, float nx, float nz, float beside, Func<float, float, float> feet, ColumnRegions props, List<RunUp> runs)
        {
            float need = Math.Max(feet(x, z), Math.Max(feet(x + beside * nx, z + beside * nz), feet(x - beside * nx, z - beside * nz))) + lib.Towns[plan.Town].WallHeightM;
            RunUps(feet, props, d, x, z, nx, nz, beside, WallReachM, runs);
            foreach (var run in runs) need = Math.Max(need, run.Over + Walk.ObjectStep + WallMarginM);
            return need;
        }

        Func<float, float, float> FeetNear(TownPlan plan, float x, float z, float reach, bool beds)
        {
            var pads = new List<FeatureEdit>();
            foreach (var f in plan.Plots)
                if (!f.Tread && f.MinX < x + reach && f.MaxX > x - reach && f.MinZ < z + reach && f.MaxZ > z - reach) pads.Add(f);
            return (px, pz) =>
            {
                float y = OasisFoot(px, pz);
                foreach (var f in pads)
                    if (f.Under(px, pz) && f.PadGap(px, pz, out float top) <= 0f) return Math.Max(top, y);
                if (!beds) return y;
                float bed = BenchGround(px, pz, y);
                return bed == y || OnPlot(px, pz, out _) ? y : bed;
            };
        }

        void WallChain(TownPlan plan, List<ObjectInstance> walls, List<int> chain, List<ObjectColumn> props, bool beds, Dictionary<(float, float, float, float, float), float[][]> known)
        {
            int m = chain.Count;
            var from = new float[m];
            var to = new float[m];
            var top = new float[m + 1];
            var full = new float[m];
            var ends = new float[2 * m];
            var high = new float[m + 1];
            var grades = new int[m];
            var needs = new float[2][][] { new float[m][], new float[m][] };
            Array.Fill(top, float.MinValue);
            void Axis(int k, out float x, out float z, out float dx, out float dz, out float len)
            {
                WallEnds(walls[chain[k] >> 1], out float ax, out float az, out float bx, out float bz);
                if ((chain[k] & 1) == 1) (ax, az, bx, bz) = (bx, bz, ax, az);
                x = ax; z = az; dx = bx - ax; dz = bz - az;
                len = (float)Math.Sqrt(dx * dx + dz * dz);
                dx /= len; dz /= len;
            }
            for (int k = 0; k < m; k++)
            {
                Axis(k, out float x, out float z, out float dx, out float dz, out float len);
                to[k] = full[k] = len;
                if (k == 0) continue;
                JointAt(walls[chain[k - 1] >> 1], ~chain[k - 1] & 1, walls[chain[k] >> 1], chain[k] & 1, out float jx, out float jz);
                from[k] = (jx - x) * dx + (jz - z) * dz;
                Axis(k - 1, out x, out z, out dx, out dz, out _);
                to[k - 1] = (jx - x) * dx + (jz - z) * dz;
            }
            const float grade = Structures.TownWallGradeStep;
            var none = ColumnRegions.Whole(new List<ObjectColumn>());
            Workers.For(0, m, k =>
            {
                Axis(k, out float x, out float z, out float dx, out float dz, out float len);
                if (known != null && known.TryGetValue((x, z, dx, dz, len), out var had)) { needs[0][k] = had[0]; needs[1][k] = had[1]; return; }
                int d = walls[chain[k] >> 1].Def;
                float beside = TownWallHalf(d, walls[chain[k] >> 1].Size) + Walk.Radius + WallStepM;
                var ground = FeetNear(plan, x + dx * 0.5f * len, z + dz * 0.5f * len, 0.5f * len + beside + WallReachM, beds);
                var by = Beside(props, walls[chain[k] >> 1], beside + WallReachM + Walk.Radius);
                var near = ColumnRegions.Whole(by);
                var runs = new List<RunUp>();
                var feet = new List<float>();
                int read = 0;
                float First(float px, float pz)
                {
                    float y = ground(px, pz);
                    if (by.Count > 0) feet.Add(y);
                    return y;
                }
                float Again(float px, float pz) => feet[read++];
                for (int with = 0; with < 2; with++)
                {
                    if (with == 1 && by.Count == 0) { needs[1][k] = needs[0][k]; break; }
                    var need = needs[with][k] = new float[Math.Max(1, (int)Math.Ceiling(len / WallNeedStepM)) + 1];
                    for (int s = 0; s < need.Length; s++)
                    {
                        float u = len * s / (need.Length - 1);
                        need[s] = WallNeed(plan, d, x + dx * u, z + dz * u, -dz, dx, beside, with == 0 ? First : (Func<float, float, float>)Again, with == 0 ? none : near, runs);
                    }
                }
            });
            for (int k = 0; known != null && k < m; k++)
            {
                Axis(k, out float x, out float z, out float dx, out float dz, out float len);
                known[(x, z, dx, dz, len)] = new[] { needs[0][k], needs[1][k] };
            }
            Raise(needs[0]);
            Fit(0, m);
            var bare = (float[])ends.Clone();
            Raise(needs[1]);
            float Dip(float[] end, int k) => Math.Max(0f, Math.Max(end[2 * k] - high[k] + grade * grades[k] * from[k], end[2 * k + 1] - high[k] - grade * grades[k] * (full[k] - from[k])));
            bool Worse(int k) => k >= 0 && k < m && Dip(ends, k) > Dip(bare, k) + 1e-3f;
            bool Short(int k) => high[k] < top[k] - 1e-3f || Worse(k - 1) || Worse(k);
            for (int k = 0; k <= m; k++)
            {
                if (!Short(k)) continue;
                int a = Math.Max(0, k - 1), b = k;
                for (int j = b + 1; j <= Math.Min(m, b + 2); j++) if (Short(j)) b = j;
                b = Math.Min(m, b + 1);
                bool closed = false;
                for (int grow = 0; !closed; grow++)
                    for (int left = 0; left <= grow && !closed; left++)
                    {
                        int low = Math.Max(0, a - left);
                        k = Math.Min(m, b + grow - left);
                        closed = Fit(low, k) || low == 0 && k == m;
                    }
            }
            for (int k = 0; k < m; k++) WallStand(plan, walls, chain[k], grades[k], high[k] - grade * grades[k] * from[k]);

            void Raise(float[][] needs)
            {
                for (int k = 0; k < m; k++)
                {
                    Axis(k, out float x, out float z, out float dx, out float dz, out float len);
                    int n = needs[k].Length - 1;
                    for (int q = 0; q <= n; q++)
                    {
                        int s = q == 0 ? 0 : q == 1 ? n : q - 1;
                        float u = len * s / n, f = Math.Max(0f, Math.Min(1f, (u - from[k]) / (to[k] - from[k]))), need = needs[k][s];
                        if (q < 2) ends[2 * k + q] = need;
                        if (s == 0) top[k] = Math.Max(top[k], need);
                        if (s == n) top[k + 1] = Math.Max(top[k + 1], need);
                        float more = need - top[k] - (top[k + 1] - top[k]) * f;
                        if (more <= 0f) continue;
                        if (f > 0f) top[k + 1] += more;
                        if (f < 1f) top[k] += more;
                    }
                    for (int e = 0; e < 2; e++)
                        if (e == 0 ? k == 0 : k == m - 1)
                            foreach (var g in plan.Works)
                            {
                                if (!IsTownGate(g.Def)) continue;
                                GateIn(g, x + dx * len * e, z + dz * len * e, out float lx, out float lz);
                                if (Math.Abs(lx) <= Structures.GateHalfM + Structures.GatePierM && Math.Abs(lz) <= 0.5f * Structures.GateDeepM) top[k + e] = Math.Max(top[k + e], g.Y + lib.Towns[plan.Town].WallHeightM);
                            }
                }
                const float most = grade * (Structures.TownWallGrades - 1);
                for (int k = 0; k < m; k++) top[k + 1] = Math.Max(top[k + 1], top[k] - most * (to[k] - from[k]));
                for (int k = m - 1; k >= 0; k--) top[k] = Math.Max(top[k], top[k + 1] - most * (to[k] - from[k]));
            }

            bool Fit(int a, int b)
            {
                const int slopes = 2 * Structures.TownWallGrades - 1, bins = (int)(WallEaseM / WallBinM) + 1, states = slopes * bins;
                var cost = new float[(b - a + 1) * states];
                var at = new float[cost.Length];
                var back = new int[cost.Length];
                Array.Fill(cost, float.MaxValue);
                if (a == 0) for (int s = 0; s < states; s++) { cost[s] = 0f; at[s] = top[0] + s % bins * WallBinM; }
                else
                {
                    int s = (grades[a - 1] + Structures.TownWallGrades - 1) * bins;
                    (cost[s], at[s]) = (0f, high[a]);
                }
                for (int k = a; k < b; k++)
                {
                    int shifts = (a > 0 || b < m) && k + 1 < b ? 1 : 0;
                    for (int s = 0; s < states; s++)
                    {
                        int now = (k - a) * states + s;
                        if (cost[now] == float.MaxValue) continue;
                        for (int g = 0; g < slopes; g++)
                        {
                            float len = to[k] - from[k], slope = grade * (g + 1 - Structures.TownWallGrades), y = at[now] + slope * len, over = y - top[k + 1];
                            if (over < -1e-3f || over > WallEaseM) continue;
                            float dip = Math.Max(0f, Math.Max(ends[2 * k] - at[now] + slope * from[k], ends[2 * k + 1] - y - slope * (full[k] - to[k])));
                            float sum = cost[now] + len * over * over + WallDipM2 * dip + (k > 0 ? WallKinkM3 * (g - s / bins) * (g - s / bins) : 0f);
                            for (int j = -shifts; j <= shifts; j++)
                            {
                                float start = over + j * WallCloseM, with = sum + WallDipM2 * WallCloseM * Math.Abs(j);
                                if (start < -1e-3f || start > WallEaseM) continue;
                                int next = (k + 1 - a) * states + g * bins + Math.Max(0, Math.Min(bins - 1, (int)(start / WallBinM)));
                                if (with < cost[next]) (cost[next], at[next], back[next]) = (with, top[k + 1] + start, now);
                            }
                        }
                    }
                }
                int end = -1, last = (b - a) * states;
                float best = float.MaxValue;
                for (int s = 0; s < states; s++)
                {
                    if (cost[last + s] == float.MaxValue) continue;
                    float sum = cost[last + s], off = b < m ? Math.Abs(at[last + s] - high[b]) : 0f;
                    int bend = b < m ? grades[b] + Structures.TownWallGrades - 1 - s / bins : 0;
                    if (off > WallCloseM) continue;
                    sum += WallDipM2 * off + WallKinkM3 * bend * bend;
                    if (sum < best) (best, end) = (sum, last + s);
                }
                if (end < 0) return false;
                if (b == m) high[m] = at[end];
                for (int k = b - 1; k >= a; k--)
                {
                    grades[k] = (end - (k + 1 - a) * states) / bins + 1 - Structures.TownWallGrades;
                    end = back[end];
                    high[k] = at[end];
                }
                return true;
            }
        }

        static ObjectInstance WallFront(ObjectInstance o)
        {
            if (Math.Abs(o.Qy) > Math.Abs(o.Qw) || o.Qw == -o.Qy) (o.Qw, o.Qy) = (-o.Qy, o.Qw);
            if (o.Qw < 0f) (o.Qw, o.Qy) = (-o.Qw, -o.Qy);
            return o;
        }

        void WallStand(TownPlan plan, List<ObjectInstance> walls, int end, int grade, float y)
        {
            var o = walls[end >> 1];
            int along = (end & 1) == 0 ? grade : -grade;
            if (along < 0 || (along == 0 && (Rng.Mix(TownStreets.Key(w, plan.Landmark) ^ (ulong)((end >> 1) + 1) * 0x9E3779B97F4A7C15UL) & 1UL) == 1UL)) (o.Qw, o.Qy) = (-o.Qy, o.Qw);
            o.Variant = o.Variant % Structures.Styles + Structures.Styles * Math.Abs(grade);
            o.Y = y + Structures.TownWallGradeStep * grade * 0.5f * Structures.WallSpan * o.Size - Structures.RingTop * lib.Objects[o.Def].Parts[0].ScaleY * o.Size;
            walls[end >> 1] = o;
        }

        public string WallFault(TownPlan plan) => SurveyWall(plan).Fault;
    }
}
