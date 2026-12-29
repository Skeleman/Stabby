using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float WorkStepM = 8f, WorkReachM = 150f, MillSetM = 3.4f, MillInsetM = 1f, MillLiftM = 0.6f, MillDipM = 1.5f, MillClearM = 7f;
        public const float QuayStepM = 4f, QuayBackM = 1f, QuayMinY = 0.6f, QuayMaxY = 3f, QuayHalfM = 3.5f, QuayClearM = 0.2f, QuayDepthM = 0.5f;
        public const int QuayRays = 16, QuaySide = 3;
        public const float QuaySideM = 16f, QuayWalkM = 48f, QuayTurnRad = 0.3927f;
        public const int QuayTurns = 2;
        public const float LighthouseShoreM = 24f, LighthouseLinkM = 60f, LighthouseHeadM = 40f, ShoreStepM = 2f;

        public const float WindmillRingM = 6f, WindmillOutM = 48f, WindmillFootM = 1.5f, WindmillPadM = 3.6f;
        public const float GinRingM = 4f, GinInM = 10f, GinOutM = 24f, GinFootM = 0.5f, GinPadM = 9.4f;

        int townMill = -1, townQuay = -1, townWindmill = -1, townGin = -1;

        public int TownMill => townMill;
        public int TownQuay => townQuay;
        public int TownWindmill => townWindmill;
        public int TownGin => townGin;

        void InitTownWorks()
        {
            townMill = lib.Objects.FindIndex(o => o.Id == "water-mill");
            townQuay = lib.Objects.FindIndex(o => o.Id == "quay");
            townWindmill = lib.Objects.FindIndex(o => o.Id == "windmill");
            townGin = lib.Objects.FindIndex(o => o.Id == "animal-gin");
            if (townMill >= 0) townMember[townMill] = true;
            if (townQuay >= 0) townMember[townQuay] = true;
            if (townWindmill >= 0) townMember[townWindmill] = true;
            if (townGin >= 0) townMember[townGin] = true;
            int row = lib.Objects.FindIndex(o => o.Id == "row-house");
            if (row >= 0) townMember[row] = true;
        }

        public static string WorkFor(int resource, bool adobe)
        {
            switch (resource)
            {
                case TownPlan.River: return "water-mill";
                case TownPlan.Coast: return "quay";
                case TownPlan.Pass:
                case TownPlan.Height: return null;
                default: return adobe ? "animal-gin" : resource == TownPlan.Farm ? "windmill" : null;
            }
        }

        void TownWorks(TownPlan plan, List<TownPlan> built)
        {
            switch (WorkFor(plan.Resource, TownStyle(plan) == Structures.StyleAdobe))
            {
                case "water-mill":
                    if (townMill >= 0 && TownMillAt(plan, out var mill)) plan.Works.Add(mill);
                    break;
                case "quay":
                    if (townQuay >= 0 && !plan.Works.Exists(o => o.Def == townQuay) && TownQuayAt(plan, built, out var quay)) plan.Works.Add(quay);
                    int terraces = plan.Terraces.Count;
                    if (TownLighthouseAt(plan, out int reserve, out var light)) {
                        MoveLandmark(plan, reserve, light);
                        AddPlots(plan, plan.Terraces.GetRange(terraces, plan.Terraces.Count - terraces).ToArray());
                        EndLanes(plan);
                        if (plan.GateM == 0f) { Outline(plan); Surround(plan); }
                    }
                    break;
                case "animal-gin":
                    if (townGin >= 0 && TownRiseAt(plan, townGin, 0.5f * plan.LaneWidthM + GinInM, plan.Radius + GinOutM, GinRingM, GinPadM, GinFootM, false, out var gin)) plan.Works.Add(gin);
                    break;
                case "windmill":
                    if (townWindmill >= 0 && TownRiseAt(plan, townWindmill, plan.Radius + WindmillRingM, plan.Radius + WindmillOutM, WindmillRingM, WindmillPadM, WindmillFootM, true, out var windmill)) plan.Works.Add(windmill);
                    break;
            }
        }

        bool TownRiseAt(TownPlan plan, int d, float from, float to, float step, float pad, float foot, bool exposed, out ObjectInstance work)
        {
            work = default;
            var spots = new List<(float score, int k, float x, float z, float y)>();
            float y0 = GroundAt(detail, cm, plan.X, plan.Z);
            for (float t = from; t <= to; t += step)
                for (int j = 0; j < 16; j++)
                {
                    float x = plan.X + Structures.Cos16(j) * t, z = plan.Z + Structures.Sin16(j) * t;
                    if (x < pad || z < pad || x >= worldM - pad || z >= worldM - pad) continue;
                    int i = Cell(z) * n + Cell(x);
                    if (w.Sea[i] || w.Water.Lake(i) >= 0 || RiverUnder(x, z, pad, out _, out _)) continue;
                    float y = float.MinValue, low = float.MaxValue;
                    for (int k = 0; k < 16; k++)
                        for (float s = 0.5f; s <= 1f; s += 0.5f)
                        {
                            float g = GroundAt(detail, cm, x + Structures.Cos16(k) * pad * s, z + Structures.Sin16(k) * pad * s);
                            y = Math.Max(y, g);
                            low = Math.Min(low, g);
                        }
                    if (low < y - foot) continue;
                    float score = exposed ? y - y0 + Prominence(x, z, y) : -t;
                    spots.Add((score, spots.Count, x, z, y));
                }
            spots.Sort((a, b) => a.score != b.score ? b.score.CompareTo(a.score) : a.k.CompareTo(b.k));
            foreach (var (_, _, x, z, y) in spots)
            {
                if (plan.LaneGap(x, z, out _, out _) < 0.5f * plan.LaneWidthM + pad || plan.GateGap(x, z) < 0.5f * plan.LaneWidthM + pad) continue;
                if (!WorkClear(plan, x, z, pad)) continue;
                work = WorkInstance(d, plan, x, y, z, plan.X - x, plan.Z - z);
                if (!NearKeep(work) && SeatOn(ref work)) return true;
            }
            work = default;
            return false;
        }

        bool WorkClear(TownPlan plan, float x, float z, float r)
        {
            foreach (var m in plan.Members)
            {
                float dx = m.X - x, dz = m.Z - z, g = r + footprint[m.Def] * m.Size;
                if (dx * dx + dz * dz < g * g) return false;
            }
            foreach (var (ox, oz, keep) in OasisKeeps())
                if ((ox - x) * (ox - x) + (oz - z) * (oz - z) < (keep + r) * (keep + r)) return false;
            return PlotsClear(plan, x, z, r);
        }

        static bool PlotsClear(TownPlan plan, float x, float z, float r)
        {
            foreach (var q in plan.Plots)
                if (q.PadGap(x, z, out _) < r + q.T + PadClearM) return false;
            return true;
        }

        bool QuayClear(TownPlan plan, List<TownPlan> built, float px, float pz, float ux, float uz)
        {
            foreach (var m in plan.Members)
            {
                float dx = m.X - px, dz = m.Z - pz, a = Math.Max(-Structures.QuayLandM, Math.Min(Structures.QuayLengthM, dx * ux + dz * uz));
                float ex = dx - ux * a, ez = dz - uz * a, g = QuayHalfM + footprint[m.Def] * m.Size;
                if (ex * ex + ez * ez < g * g) return false;
            }
            for (float a = -Structures.QuayLandM; a <= Structures.QuayLengthM; a += QuayStepM)
            {
                float x = px + ux * a, z = pz + uz * a;
                if (!PlotsClear(plan, x, z, QuayHalfM)) return false;
                foreach (var other in built)
                    if (OnTownGround(other, x, z, QuayHalfM, false)) return false;
            }
            return true;
        }

        ObjectInstance WorkInstance(int d, TownPlan plan, float x, float y, float z, float fx, float fz)
        {
            Facing(fx, fz, out float qa, out float qb);
            float size = lib.Objects[d].Placement.SizeMinM;
            return new ObjectInstance { Def = d, Variant = TownStyle(plan), X = x, Y = y - lib.Objects[d].Placement.Sink * size, Z = z, Size = size, Qw = qa, Qy = qb };
        }

        bool Millable(int p) => Rivers.Half[p] > MillInsetM + 0.5f;

        bool TownMillAt(TownPlan plan, out ObjectInstance mill)
        {
            mill = default;
            var spots = new List<(float d2, float wx, float wz, float ux, float uz)>();
            for (int p = 0; p < Rivers.Count; p++)
            {
                if (Rivers.Distance(p, plan.X, plan.Z) - Rivers.Half[p] >= TownRiverM + WorkReachM || !Millable(p)) continue;
                float ex = Rivers.Bx[p] - Rivers.Ax[p], ez = Rivers.Bz[p] - Rivers.Az[p], len = (float)Math.Sqrt(ex * ex + ez * ez);
                if (len < 1e-3f) continue;
                float tx = ex / len, tz = ez / len;
                int steps = Math.Max(1, (int)(len / WorkStepM));
                for (int s = 0; s <= steps; s++)
                {
                    float cx = Rivers.Ax[p] + ex * s / steps, cz = Rivers.Az[p] + ez * s / steps;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float ux = -side * tz, uz = side * tx, inset = Rivers.Half[p] - MillInsetM;
                        float wx = cx + ux * inset, wz = cz + uz * inset, bx = wx + ux * MillSetM, bz = wz + uz * MillSetM;
                        float d2 = (bx - plan.X) * (bx - plan.X) + (bz - plan.Z) * (bz - plan.Z);
                        spots.Add((d2, wx, wz, ux, uz));
                    }
                }
            }
            spots.Sort((a, b) => a.d2.CompareTo(b.d2));
            foreach (var (_, wx, wz, ux, uz) in spots)
            {
                float bx = wx + ux * MillSetM, bz = wz + uz * MillSetM;
                if (bx < 0 || bz < 0 || bx >= worldM || bz >= worldM) continue;
                if (!RiverUnder(wx, wz, 0, out float surf, out _)) continue;
                int i = Cell(bz) * n + Cell(bx);
                if (w.Sea[i] || w.Water.Lake(i) >= 0 || RiverUnder(bx, bz, 0, out _, out _)) continue;
                float y = Math.Max(GroundAt(detail, cm, bx, bz), surf + MillLiftM);
                if (y - surf > MillDipM) continue;
                float wheel = Structures.MillWheelZ(2.45f);
                if (!RiverUnder(bx - ux * wheel, bz - uz * wheel, 0, out float under, out _) || y - under > MillDipM) continue;
                bool fits = true;
                for (int k = 0; k < 4 && fits; k++)
                {
                    float a = (k & 1) == 0 ? -3.3f : 3.3f, b = (k & 2) == 0 ? -2.6f : 2.6f;
                    float px = bx - uz * a + ux * b, pz = bz + ux * a + uz * b;
                    float g = GroundAt(detail, cm, px, pz);
                        fits = g >= y - Structures.MillFootM && g <= y + 0.4f && (b < 0 || !RiverUnder(px, pz, 0, out _, out _));
                }
                if (!fits) continue;
                if (!WorkClear(plan, bx, bz, MillClearM)) continue;
                mill = WorkInstance(townMill, plan, bx, y, bz, -ux, -uz);
                if (!NearKeep(mill)) return true;
            }
            return false;
        }

        float SeaRay(float x, float z, int k)
        {
            float ux = Structures.Cos16(k), uz = Structures.Sin16(k);
            for (float t = QuayStepM; t <= TownCoastM + WorkReachM; t += QuayStepM)
            {
                float sx = x + ux * t, sz = z + uz * t;
                if (sx < 0 || sz < 0 || sx >= worldM || sz >= worldM) break;
                if (w.Sea[Cell(sz) * n + Cell(sx)]) return t;
            }
            return -1;
        }

        bool TownQuayAt(TownPlan plan, List<TownPlan> built, out ObjectInstance quay)
        {
            quay = default;
            float best = float.MaxValue;
            bool found = false;
            for (int k = 0; k < QuayRays; k++)
            {
                float ux = Structures.Cos16(k), uz = Structures.Sin16(k), hit = SeaRay(plan.X, plan.Z, k);
                if (hit < 0) continue;
                for (int j = -QuaySide; j <= QuaySide; j++)
                {
                    float ox = plan.X + ux * hit - uz * j * QuaySideM, oz = plan.Z + uz * hit + ux * j * QuaySideM;
                    if (!QuayLanding(ox, oz, ux, uz, out float px, out float pz)) continue;
                    float d2 = (px - plan.X) * (px - plan.X) + (pz - plan.Z) * (pz - plan.Z);
                    if (d2 < best && QuayFits(plan, built, px, pz, ux, uz, out var q)) { quay = q; best = d2; found = true; }
                }
            }
            if (found) return true;
            foreach (var (_, sx, sz, nx, nz) in QuayShores(plan))
                for (int k = 0; k <= 2 * QuayTurns; k++)
                {
                    float a = (k + 1) / 2 * (k % 2 == 0 ? -QuayTurnRad : QuayTurnRad), c = (float)Math.Cos(a), si = (float)Math.Sin(a);
                    float ux = nx * c - nz * si, uz = nx * si + nz * c;
                    if (QuayLanding(sx, sz, ux, uz, out float px, out float pz) && QuayFits(plan, built, px, pz, ux, uz, out quay)) return true;
                }
            return false;
        }

        bool TownLighthouseAt(TownPlan plan, out int reserve, out ObjectInstance light)
        {
            light = default;
            var t = lib.Towns[plan.Town];
            int d = LandmarkDef(t);
            reserve = plan.Members.FindIndex(m => m.Def == d);
            if (reserve < 0) return false;
            int qi = plan.Works.FindIndex(o => o.Def == townQuay);
            float big = footprint[d] * lib.Objects[d].Placement.SizeMaxM;
            var spots = new List<(float score, int k, float x, float z, float ux, float uz)>();
            foreach (var (_, sx, sz, nx, nz) in ShoreCells(plan, float.MaxValue, false))
                for (int j = -1; j <= 1; j++)
                {
                    float ox = sx - nz * j * cm / 3, oz = sz + nx * j * cm / 3, dry = float.NaN;
                    for (float a = -cm; a <= cm; a += ShoreStepM)
                    {
                        float x = ox + nx * a, z = oz + nz * a;
                        if (x < 0 || z < 0 || x >= worldM || z >= worldM || SeaWater(x, z, 0)) break;
                        if (GroundAt(detail, cm, x, z) >= ShoreClearM && !w.Sea[Cell(z) * n + Cell(x)]) dry = a;
                    }
                    if (float.IsNaN(dry)) continue;
                    for (float back = 0.5f * big; back <= LighthouseShoreM; back += ShoreStepM)
                    {
                        float px = ox + nx * (dry - back), pz = oz + nz * (dry - back);
                        if (px < big || pz < big || px >= worldM - big || pz >= worldM - big) continue;
                        float link = plan.LaneGap(px, pz, out _, out _);
                        if (qi >= 0) link = Math.Min(link, (float)Math.Sqrt((px - plan.Works[qi].X) * (px - plan.Works[qi].X) + (pz - plan.Works[qi].Z) * (pz - plan.Works[qi].Z)));
                        if (link > LighthouseLinkM) continue;
                        int sea = 0;
                        for (int k = 0; k < 16; k++) if (SeaWater(px + Structures.Cos16(k) * LighthouseHeadM, pz + Structures.Sin16(k) * LighthouseHeadM, 0)) sea++;
                        spots.Add((sea - link / LighthouseLinkM, spots.Count, px, pz, nx, nz));
                    }
                }
            spots.Sort((a, b) => a.score != b.score ? b.score.CompareTo(a.score) : a.k.CompareTo(b.k));
            float clear = 0.5f * t.LaneWidthM + t.SetbackM;
            int variant = Structures.LandmarkVariant(Structures.Lighthouse, TownStyle(plan));
            for (float fit = lib.Objects[d].Placement.SizeMaxM; fit >= lib.Objects[d].Placement.SizeMinM; fit -= TownLandmarkStepM)
                foreach (var (_, _, x, z, ux, uz) in spots)
                {
                    float r = footprint[d] * fit;
                    if (GroundAt(detail, cm, x, z) < ShoreClearM || ShoreGap(x, z, LighthouseShoreM) > LighthouseShoreM) continue;
                    if (plan.LaneGap(x, z, out _, out _) < clear + r || plan.GateGap(x, z) < clear + r) continue;
                    if (WorkUnder(plan, townQuay, x, z, r + PadApronM + PadBatterM) || !WorkClear(plan, x, z, r)) continue;
                    Facing(ux, uz, out float qa, out float qb);
                    if (Accept(d, x, z, fit, qa, qb, out light, town: true, terraced: true, variant: variant) && Terrace(plan, light)) return true;
                }
            return false;
        }

        static void MoveLandmark(TownPlan plan, int reserve, ObjectInstance light)
        {
            var mark = plan.Members[reserve];
            int plot = Array.FindIndex(plan.Plots, q => q.PadGap(mark.X, mark.Z, out _) <= 0f);
            if (plot >= 0)
            {
                plan.Plots = Without(plan.Plots, plot);
                plan.PlotDistricts = Without(plan.PlotDistricts, plot);
                plan.PlotOrdinals = Without(plan.PlotOrdinals, plot);
            }
            plan.Members.RemoveAt(reserve);
            plan.MemberDistricts = Without(plan.MemberDistricts, reserve);
            plan.MemberPlots = Without(plan.MemberPlots, reserve);
            plan.Works.Add(light);
        }

        static T[] Without<T>(T[] from, int at)
        {
            var rest = new T[from.Length - 1];
            Array.Copy(from, rest, at);
            Array.Copy(from, at + 1, rest, at, rest.Length - at);
            return rest;
        }

        public List<(float d2, float x, float z, float ux, float uz)> QuayShores(TownPlan plan) => ShoreCells(plan, QuayMaxY, true);

        List<(float d2, float x, float z, float ux, float uz)> ShoreCells(TownPlan plan, float maxY, bool landward)
        {
            var shores = new List<(float d2, float x, float z, float ux, float uz)>();
            float reach = TownCoastM + WorkReachM;
            int r = (int)(reach / cm) + 1, cx = Cell(plan.X), cz = Cell(plan.Z);
            for (int j = Math.Max(1, cz - r); j <= Math.Min(n - 2, cz + r); j++)
                for (int i = Math.Max(1, cx - r); i <= Math.Min(n - 2, cx + r); i++)
                {
                    int c = j * n + i;
                    if (w.Sea[c] || w.Water.Lake(c) >= 0) continue;
                    float x = i * cm, z = j * cm, d2 = (x - plan.X) * (x - plan.X) + (z - plan.Z) * (z - plan.Z);
                    if (d2 > reach * reach || GroundAt(detail, cm, x, z) > maxY) continue;
                    float ux = 0, uz = 0;
                    for (int b = -1; b <= 1; b++)
                        for (int a = -1; a <= 1; a++)
                            if (w.Sea[(j + b) * n + i + a]) { ux += a; uz += b; }
                    float l = (float)Math.Sqrt(ux * ux + uz * uz);
                    if (l == 0) continue;
                    ux /= l; uz /= l;
                    if (!landward || (GroundAt(detail, cm, x - ux * Structures.QuayLandM, z - uz * Structures.QuayLandM) <= QuayMaxY && !RiverUnder(x, z, 0, out _, out _))) shores.Add((d2, x, z, ux, uz));
                }
            shores.Sort((a, b) => a.d2.CompareTo(b.d2));
            return shores;
        }

        bool QuayLanding(float ox, float oz, float ux, float uz, out float px, out float pz)
        {
            px = pz = 0;
            bool land = false;
            float best = float.MaxValue, lx = 0, lz = 0;
            for (float t = -QuayWalkM; t <= QuayWalkM && t < best; t += QuayBackM)
            {
                float x = ox + ux * t, z = oz + uz * t;
                if (x < 0 || z < 0 || x >= worldM || z >= worldM) return false;
                bool wet = w.Sea[Cell(z) * n + Cell(x)] || GroundAt(detail, cm, x, z) < 0.1f;
                if (wet && land) { px = lx; pz = lz; best = Math.Abs(t); }
                land = !wet;
                lx = x; lz = z;
            }
            return best < float.MaxValue;
        }

        bool QuayFits(TownPlan plan, List<TownPlan> built, float px, float pz, float ux, float uz, out ObjectInstance quay)
        {
            quay = default;
            int i = Cell(pz) * n + Cell(px);
            if (w.Water.Lake(i) >= 0 || RiverUnder(px, pz, 0, out _, out _)) return false;
            float lx = px - ux * Structures.QuayLandM, lz = pz - uz * Structures.QuayLandM, lg = GroundAt(detail, cm, lx, lz);
            float y = Math.Max(Math.Max(GroundAt(detail, cm, px, pz), lg - 0.3f), QuayMinY);
            if (y > QuayMaxY || lg < y - 2f) return false;
            for (float z = 2; z <= Structures.QuayLengthM; z += 2)
            {
                float x = px + ux * z, zz = pz + uz * z;
                if (x < 0 || zz < 0 || x >= worldM || zz >= worldM) return false;
                float g = GroundAt(detail, cm, x, zz);
                if (g > y - QuayClearM || g < y - Structures.QuayStoneM) return false;
            }
            float tx = px + ux * Structures.QuayLengthM, tz = pz + uz * Structures.QuayLengthM;
            if (!SeaWater(tx, tz)) return false;
            if (!QuayClear(plan, built, px, pz, ux, uz)) return false;
            quay = WorkInstance(townQuay, plan, px, y, pz, ux, uz);
            return !NearKeep(quay);
        }

        public bool SeaWater(float x, float z) => SeaWater(x, z, QuayDepthM);

        bool SeaWater(float x, float z, float depth)
        {
            if (x < 0 || z < 0 || x >= worldM || z >= worldM || GroundAt(detail, cm, x, z) > -depth) return false;
            int cx = Cell(x), cz = Cell(z);
            if (w.Water.Lake(cz * n + cx) >= 0) return false;
            for (int j = Math.Max(0, cz - 1); j <= Math.Min(n - 1, cz + 1); j++)
                for (int i = Math.Max(0, cx - 1); i <= Math.Min(n - 1, cx + 1); i++)
                    if (w.Sea[j * n + i]) return true;
            return false;
        }

        public float ShoreGap(float x, float z, float reach)
        {
            float best = float.MaxValue;
            for (int k = 0; k < 16; k++)
                for (float t = 0; t <= reach && t < best; t += ShoreStepM)
                    if (SeaWater(x + Structures.Cos16(k) * t, z + Structures.Sin16(k) * t, 0)) { best = t; break; }
            return best;
        }

        public bool RiverSurface(float x, float z, out float surf) => RiverUnder(x, z, 0, out surf, out _);

        internal static IEnumerable<ObjectInstance> Concat(List<ObjectInstance> a, List<ObjectInstance> b)
        {
            foreach (var o in a) yield return o;
            foreach (var o in b) yield return o;
        }

        public static bool WorkUnder(TownPlan p, int quay, float x, float z, float r)
        {
            foreach (var o in p.Works)
            {
                float dx = x - o.X, dz = z - o.Z;
                if (o.Def != quay)
                {
                    float g = MillClearM / Structures.WaterMillM * o.Size + r;
                    if (dx * dx + dz * dz < g * g) return true;
                    continue;
                }
                float fx = 2 * o.Qw * o.Qy, fz = 1 - 2 * o.Qy * o.Qy;
                float a = Math.Max(-Structures.QuayLandM, Math.Min(Structures.QuayLengthM, dx * fx + dz * fz));
                float ex = dx - fx * a, ez = dz - fz * a, h = QuayHalfM + r;
                if (ex * ex + ez * ez < h * h) return true;
            }
            return false;
        }
    }
}
