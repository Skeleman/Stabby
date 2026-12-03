using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class TownPlan
    {
        public const int Straight = 0, Bend = 1, Tee = 2, Fork = 3, Cross = 4, Layouts = 5;
        public int Town, Landmark, Layout;
        public float X, Z, Ux, Uz, Radius, PlazaM, LaneM, LaneWidthM;
        public float[] Lanes = Array.Empty<float>();
        public readonly List<ObjectInstance> Members = new List<ObjectInstance>();

        public float LaneGap(float x, float z, out float qx, out float qz)
        {
            float best = float.MaxValue;
            qx = X; qz = Z;
            for (int k = 0; k + 3 < Lanes.Length; k += 4)
            {
                float ax = Lanes[k], az = Lanes[k + 1], dx = Lanes[k + 2] - ax, dz = Lanes[k + 3] - az, l2 = dx * dx + dz * dz;
                float t = l2 > 1e-9f ? Math.Max(0f, Math.Min(1f, ((x - ax) * dx + (z - az) * dz) / l2)) : 0f;
                float px = ax + t * dx, pz = az + t * dz, d2 = (px - x) * (px - x) + (pz - z) * (pz - z);
                if (d2 < best) { best = d2; qx = px; qz = pz; }
            }
            return best == float.MaxValue ? float.MaxValue : (float)Math.Sqrt(best);
        }

        public bool StraightLanes()
        {
            for (int k = 0; k + 3 < Lanes.Length; k += 4)
                for (int e = 0; e < 4; e += 2)
                {
                    float dx = Lanes[k + e] - X, dz = Lanes[k + e + 1] - Z;
                    if (Math.Abs(dx * Uz - dz * Ux) > 0.5f) return false;
                }
            return true;
        }
    }

    public sealed partial class ObjectField
    {
        public const int TownTries = 256, TownRing = 8, TownMinMembers = 3, TownSpots = 8, TownGoodMembers = 7;
        public const float TownBendM = 0.12f, TownBendSpanM = 0.12f, TownKneeM = 0.55f, TownBranchM = 0.75f, TownForkAtM = 0.35f, TownForkM = 0.6f, TownPlazaLaneM = 0.6f, TownLaneSlack = 0.05f;
        public const float TownYardM = 8f, TownGapM = 1f, TownSetbackM = 1.5f, TownSlotM = 2f, TownJitterM = 0.8f, TownSpaceM = 400f;

        readonly object townLock = new object();
        TownPlan[] townPlans;
        Dictionary<int, List<ObjectInstance>> townChunks;
        bool[] townMember;

        public TownPlan[] TownPlans()
        {
            var found = townPlans;
            if (found != null) return found;
            lock (townLock)
            {
                if (townPlans != null) return townPlans;
                var plans = new List<TownPlan>();
                var byChunk = new Dictionary<int, List<ObjectInstance>>();
                float span = WorldChunks.Size * cm;
                if (lib.Towns.Count > 0)
                {
                    var marks = LandmarkTowns();
                    ulong root = Rng.Stream(w.Config.Seed, "towns").NextU64(), laneRoot = Rng.Stream(w.Config.Seed, "town-lanes").NextU64();
                    for (int k = 0; k < marks.Count; k++)
                    {
                        var plan = PlanTown(k, marks[k].X * cm, marks[k].Y * cm, new Rng(Rng.Mix(root ^ ((ulong)(k + 1) * 0x9E3779B97F4A7C15UL))), new Rng(Rng.Mix(laneRoot ^ ((ulong)(k + 1) * 0x9E3779B97F4A7C15UL))), plans);
                        if (plan == null) continue;
                        plans.Add(plan);
                        foreach (var o in plan.Members)
                        {
                            int c = Math.Min(across - 1, (int)(o.Z / span)) * across + Math.Min(across - 1, (int)(o.X / span));
                            if (!byChunk.TryGetValue(c, out var bin)) byChunk[c] = bin = new List<ObjectInstance>();
                            bin.Add(o);
                        }
                    }
                }
                townChunks = byChunk;
                return townPlans = plans.ToArray();
            }
        }

        List<LandmarkSketch> LandmarkTowns()
        {
            var list = new List<LandmarkSketch>();
            foreach (var l in Towns) if (l.Kind == "town") list.Add(l);
            return list;
        }

        public bool IsTownMember(int def) => townMember != null && townMember[def];

        void InitTowns()
        {
            townMember = new bool[lib.Objects.Count];
            foreach (var t in lib.Towns)
                foreach (var s in t.Sites)
                {
                    int d = lib.Objects.FindIndex(o => o.Id == s.ObjectId);
                    if (d >= 0) townMember[d] = true;
                }
        }

        static float TownRadius(TownDef t) => Math.Max(t.PlazaM, t.LaneM) + 0.5f * t.LaneWidthM + TownSetbackM + TownYardM;

        TownPlan PlanTown(int landmark, float lx, float lz, Rng rng, Rng lanes, List<TownPlan> placed)
        {
            int ti = (int)(rng.NextU32() % (uint)lib.Towns.Count);
            var t = lib.Towns[ti];
            float radius = TownRadius(t);
            bool bent = false;
            foreach (var p in placed) bent |= p.Layout != TownPlan.Straight;
            int layout = bent ? (int)(lanes.NextU32() % (uint)TownPlan.Layouts) : 1 + (int)(lanes.NextU32() % (uint)(TownPlan.Layouts - 1));
            var spots = new List<(float score, float x, float z)>();
            for (int k = 0; k <= TownTries; k++)
            {
                float ox = rng.Range(-1f, 1f), oz = rng.Range(-1f, 1f);
                if (k > 0 && ox * ox + oz * oz > 1) continue;
                float x = lx + (k == 0 ? 0 : ox * t.SeekM), z = lz + (k == 0 ? 0 : oz * t.SeekM);
                float score = TownScore(t, x, z, radius, placed);
                if (score < float.MaxValue) spots.Add((score, x, z));
            }
            spots.Sort((a, b) => a.score != b.score ? a.score.CompareTo(b.score) : a.x != b.x ? a.x.CompareTo(b.x) : a.z.CompareTo(b.z));
            TownPlan best = null;
            for (int k = 0; k < spots.Count && k < TownSpots; k++)
            {
                var plan = LayTown(ti, t, landmark, layout, spots[k].x, spots[k].z, radius, rng, lanes);
                if (plan.Members.Count >= TownMinMembers && (best == null || plan.Members.Count > best.Members.Count)) best = plan;
                if (best != null && best.Members.Count >= TownGoodMembers) break;
            }
            if (best != null) StyleTown(best);
            return best;
        }

        void StyleTown(TownPlan p)
        {
            int style = Structures.StyleTemperate;
            if (w.Biome != null && w.BiomeIds != null)
            {
                int b = w.Biome[Cell(p.Z) * n + Cell(p.X)];
                if (b >= 0 && b < w.BiomeIds.Length) style = Structures.StyleFor(w.BiomeIds[b]);
            }
            var roles = new List<int>();
            for (int r = 1; r < Structures.Roles; r++) roles.Add(r);
            var rng = Rng.Stream((ulong)p.Landmark ^ w.Config.Seed, "town-roles");
            for (int i = roles.Count - 1; i > 0; i--)
            {
                int j = (int)(rng.NextU32() % (uint)(i + 1));
                (roles[i], roles[j]) = (roles[j], roles[i]);
            }
            var hr = Rng.Stream((ulong)p.Landmark ^ w.Config.Seed, "town-house-styles");
            int next = 0, homes = 0, offset = (int)(hr.NextU32() % Structures.StyledHouses);
            for (int i = 0; i < p.Members.Count; i++)
            {
                var o = p.Members[i];
                var shape = lib.Objects[o.Def].Parts[0].Shape;
                if (shape == ObjectPart.House) o.Variant = Structures.HouseVariant(style, style == Structures.StyleTemperate ? o.Variant : offset + homes++);
                else if (shape == ObjectPart.TownBuilding)
                {
                    int role = next == 0 ? Structures.Smithy : roles[(next - 1) % roles.Count];
                    next++;
                    o.Variant = Structures.TownBuildingVariant(role, style);
                }
                else continue;
                p.Members[i] = o;
            }
        }

        float[] TownLanes(int layout, TownDef t, float bx, float bz, float ux, float uz, Rng rng)
        {
            float px = -uz, pz = ux, len = t.LaneM, y0 = GroundAt(detail, cm, bx, bz);
            var s = new List<float>();
            void Add(float ax, float az, float cx, float cz) { s.Add(ax); s.Add(az); s.Add(cx); s.Add(cz); }
            float Lean(float ox, float oz, float dx, float dz, float reach)
            {
                float y = GroundAt(detail, cm, ox, oz);
                return Math.Abs(GroundAt(detail, cm, ox + dx * reach, oz + dz * reach) - y) + rng.Range(0f, 1f);
            }
            float forkDir = layout == TownPlan.Fork ? (rng.NextU32() % 2 == 0 ? 1f : -1f) : 0f, at = TownForkAtM * len;
            float fx = bx + forkDir * ux * at, fz = bz + forkDir * uz * at;
            for (int dir = -1; dir <= 1; dir += 2)
            {
                float ex = bx + dir * ux * len, ez = bz + dir * uz * len;
                if (dir == forkDir) { Add(bx, bz, fx, fz); Add(fx, fz, ex, ez); continue; }
                if (layout != TownPlan.Bend) { Add(bx, bz, ex, ez); continue; }
                float ym = 0.5f * (y0 + GroundAt(detail, cm, ex, ez)), best = float.MaxValue, kx = ex, kz = ez;
                for (int side = -1; side <= 1; side += 2)
                {
                    float off = side * len * (TownBendM + rng.Range(0f, TownBendSpanM));
                    float qx = bx + dir * ux * TownKneeM * len + px * off, qz = bz + dir * uz * TownKneeM * len + pz * off;
                    float cost = Math.Abs(GroundAt(detail, cm, qx, qz) - ym) + rng.Range(0f, 1f);
                    if (cost < best) { best = cost; kx = qx; kz = qz; }
                }
                Add(bx, bz, kx, kz); Add(kx, kz, ex, ez);
            }
            if (layout == TownPlan.Tee || layout == TownPlan.Cross)
            {
                float reach = TownBranchM * len;
                int side = Lean(bx, bz, px, pz, reach) <= Lean(bx, bz, -px, -pz, reach) ? 1 : -1;
                Add(bx, bz, bx + side * px * reach, bz + side * pz * reach);
                if (layout == TownPlan.Cross) Add(bx, bz, bx - side * px * reach, bz - side * pz * reach);
            }
            else if (layout == TownPlan.Fork)
            {
                float dir = forkDir, reach = TownForkM * len, h = 0.70710678f;
                float ax = h * (dir * ux + px), az = h * (dir * uz + pz), cx = h * (dir * ux - px), cz = h * (dir * uz - pz);
                if (Lean(fx, fz, ax, az, reach) > Lean(fx, fz, cx, cz, reach)) { ax = cx; az = cz; }
                Add(fx, fz, fx + ax * reach, fz + az * reach);
            }
            return s.ToArray();
        }

        TownPlan LayTown(int ti, TownDef t, int landmark, int layout, float bx, float bz, float radius, Rng rng, Rng laneRng)
        {
            float ux = rng.Range(-1f, 1f), uz = rng.Range(-1f, 1f), ul = (float)Math.Sqrt(ux * ux + uz * uz);
            if (ul < 1e-3f) { ux = 1; uz = 0; ul = 1; }
            ux /= ul; uz /= ul;
            var plan = new TownPlan { Town = ti, Landmark = landmark, Layout = layout, X = bx, Z = bz, Ux = ux, Uz = uz, Radius = radius, PlazaM = t.PlazaM, LaneM = t.LaneM, LaneWidthM = t.LaneWidthM };
            plan.Lanes = TownLanes(layout, t, bx, bz, ux, uz, laneRng);
            float px = -uz, pz = ux;
            foreach (var s in t.Sites)
            {
                int d = lib.Objects.FindIndex(o => o.Id == s.ObjectId);
                int want = s.Min + (int)(rng.NextU32() % (uint)(s.Max - s.Min + 1));
                var pl = lib.Objects[d].Placement;
                if (s.Place == TownSite.Centre)
                {
                    float qa = rng.Range(-1f, 1f), qb = rng.Range(-1f, 1f);
                    if (want > 0) TryMember(plan, d, bx, bz, pl.SizeMinM, qa, qb);
                    continue;
                }
                var slots = new List<float>();
                float clear;
                if (s.Place == TownSite.Plaza)
                {
                    float r = footprint[d] * pl.SizeMaxM, ring = t.PlazaM + 0.6f * r, h = 0.70710678f;
                    clear = 0.5f * t.LaneWidthM + TownSetbackM + TownPlazaLaneM * r;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        for (int a = -1; a <= 1; a++) { slots.Add(bx + ux * a * 0.7f * r + px * side * ring); slots.Add(bz + uz * a * 0.7f * r + pz * side * ring); slots.Add(ux); slots.Add(uz); }
                        for (int a = -1; a <= 1; a += 2) { slots.Add(bx + h * ring * (ux * a + px * side)); slots.Add(bz + h * ring * (uz * a + pz * side)); slots.Add(ux); slots.Add(uz); }
                    }
                }
                else
                {
                    float step = footprint[d] * 2 * pl.SizeMaxM + TownSlotM, back = 0.5f * t.LaneWidthM + TownSetbackM + 0.32f * pl.SizeMaxM;
                    float near = t.PlazaM + 0.5f * step - TownLaneSlack;
                    clear = back - TownLaneSlack;
                    var lanes = plan.Lanes;
                    for (int g = 0; g + 3 < lanes.Length; g += 4)
                    {
                        float ax = lanes[g], az = lanes[g + 1], dx = lanes[g + 2] - ax, dz = lanes[g + 3] - az, sl = (float)Math.Sqrt(dx * dx + dz * dz);
                        if (sl < 1e-3f) continue;
                        dx /= sl; dz /= sl;
                        bool fromCentre = (ax - bx) * (ax - bx) + (az - bz) * (az - bz) < 1e-4f;
                        for (float a = (fromCentre ? t.PlazaM : 0f) + 0.5f * step; a <= sl; a += step)
                            for (int side = -1; side <= 1; side += 2)
                            {
                                float sx = ax + dx * a - dz * side * back, sz = az + dz * a + dx * side * back;
                                if ((sx - bx) * (sx - bx) + (sz - bz) * (sz - bz) < near * near) continue;
                                slots.Add(sx); slots.Add(sz); slots.Add(dx); slots.Add(dz);
                            }
                    }
                }
                for (int k = slots.Count / 4 - 1; k > 0; k--)
                {
                    int j = (int)(rng.NextU32() % (uint)(k + 1));
                    for (int c = 0; c < 4; c++) { float a0 = slots[4 * k + c]; slots[4 * k + c] = slots[4 * j + c]; slots[4 * j + c] = a0; }
                }
                int got = 0;
                for (int k = 0; k < slots.Count && got < want; k += 4)
                {
                    float along = rng.Range(-TownJitterM, TownJitterM), outward = rng.Range(0f, TownJitterM);
                    float size = rng.Range(pl.SizeMinM, pl.SizeMaxM);
                    float mx = slots[k] + slots[k + 2] * along, mz = slots[k + 1] + slots[k + 3] * along;
                    plan.LaneGap(mx, mz, out float lx, out float lz);
                    float fx = mx - lx, fz = mz - lz, fl = (float)Math.Sqrt(fx * fx + fz * fz);
                    if (s.Place != TownSite.Plaza && fl > 1e-4f) { mx += fx / fl * outward; mz += fz / fl * outward; }
                    if (plan.LaneGap(mx, mz, out lx, out lz) < clear) continue;
                    if (s.Place == TownSite.Plaza) { fx = bx - mx; fz = bz - mz; }
                    else { fx = lx - mx; fz = lz - mz; }
                    Facing(fx, fz, out float qa, out float qb);
                    if (TryMember(plan, d, mx, mz, size, qa, qb)) got++;
                }
            }
            return plan;
        }

        static void Facing(float fx, float fz, out float qa, out float qb)
        {
            float fl = (float)Math.Sqrt(fx * fx + fz * fz);
            if (fl < 1e-4f) { qa = 1; qb = 0; return; }
            float ux = fz / fl, uz = -fx / fl;
            qa = (float)Math.Sqrt(Math.Max(0, 0.5f * (1 + ux)));
            qb = (uz > 0 ? -1f : 1f) * (float)Math.Sqrt(Math.Max(0, 0.5f * (1 - ux)));
        }

        bool TryMember(TownPlan plan, int d, float x, float z, float size, float qa, float qb)
        {
            float r = footprint[d] * size;
            foreach (var m in plan.Members)
            {
                float dx = m.X - x, dz = m.Z - z, g = r + footprint[m.Def] * m.Size + TownGapM;
                if (dx * dx + dz * dz < g * g) return false;
            }
            if (!Accept(d, x, z, size, qa, qb, out var o, town: true)) return false; 
            int same = 0;
            foreach (var m in plan.Members) if (m.Def == d) same++;
            ulong start = Rng.Mix(key[d] ^ ((ulong)(uint)(int)Math.Floor(x * 4) << 32) ^ (uint)(int)Math.Floor(z * 4));
            if (same > 0) start = (ulong)plan.Members.Find(m => m.Def == d).Variant;
            o.Variant = (int)((start + 5UL * (ulong)same) % (ulong)lib.Objects[d].Variants);
            plan.Members.Add(o);
            return true;
        }

        float TownScore(TownDef t, float x, float z, float radius, List<TownPlan> placed)
        {
            if (x - radius < 0 || z - radius < 0 || x + radius >= worldM || z + radius >= worldM) return float.MaxValue;
            foreach (var p in placed)
            {
                float dx = p.X - x, dz = p.Z - z, g = p.Radius + radius + TownSpaceM;
                if (dx * dx + dz * dz < g * g) return float.MaxValue;
            }
            int b = w.Biome[Cell(z) * n + Cell(x)];
            if (b < 0 || !t.Biomes.Contains(w.BiomeIds[b])) return float.MaxValue;
            if (detail.DuneNear(x - radius, z - radius, x + radius, z + radius)) return float.MaxValue;
            float y0 = GroundAt(detail, cm, x, z), lo = y0, hi = y0;
            for (int ring = 1; ring <= 2; ring++)
                for (int k = 0; k < TownRing; k++)
                {
                    FanDir(k, 0.70710678f, out float ux, out float uz);
                    float rx = x + ux * radius * ring * 0.5f, rz = z + uz * radius * ring * 0.5f;
                    int i = Cell(rz) * n + Cell(rx);
                    if (w.Sea[i] || w.Water.LakeId[i] >= 0 || w.Biome[i] < 0 || !t.Biomes.Contains(w.BiomeIds[w.Biome[i]])) return float.MaxValue;
                    float g = GroundAt(detail, cm, rx, rz);
                    lo = Math.Min(lo, g); hi = Math.Max(hi, g);
                }
            if (hi - lo > t.ReliefM) return float.MaxValue;
            for (int p = 0; p < pax.Count; p++)
            {
                float d = Distance(p, x, z) - radius;
                if (d < phw[p] + RiverClearM || (d < 2 * phw[p] + BankReachM && lo < psurf[p] + ShoreClearM)) return float.MaxValue;
            }
            float water = TownWater(x, z, t.WaterM);
            if (water > t.WaterM) return float.MaxValue;
            foreach (var f in edits)
            {
                if (f.Shape == FeatureEdit.Boulder || f.Shape == FeatureEdit.Spring || f.Shape == FeatureEdit.Vault || f.Link) continue;
                float ext = f.Crusts ? f.CrustExtent : 0f;
                float cx = Math.Max(Math.Min(f.MinX, f.Ax - ext), Math.Min(x, Math.Max(f.MaxX, f.Ax + ext)));
                float cz = Math.Max(Math.Min(f.MinZ, f.Az - ext), Math.Min(z, Math.Max(f.MaxZ, f.Az + ext)));
                if ((cx - x) * (cx - x) + (cz - z) * (cz - z) < radius * radius) return float.MaxValue;
            }
            return hi - lo + 0.02f * water;
        }

        public float TownWater(float x, float z, float reach)
        {
            float best = float.MaxValue;
            for (int p = 0; p < pax.Count; p++)
            {
                float ax = Math.Min(pax[p], pbx[p]), bx = Math.Max(pax[p], pbx[p]), az = Math.Min(paz[p], pbz[p]), bz = Math.Max(paz[p], pbz[p]);
                if (x < ax - reach || x > bx + reach || z < az - reach || z > bz + reach) continue;
                best = Math.Min(best, Math.Max(0, Distance(p, x, z) - phw[p]));
            }
            int cells = (int)Math.Ceiling(reach / cm), gx = Cell(x), gz = Cell(z);
            for (int dz = -cells; dz <= cells; dz++)
                for (int dx = -cells; dx <= cells; dx++)
                {
                    int ax = gx + dx, az = gz + dz;
                    if (ax < 0 || az < 0 || ax >= n || az >= n || w.Water.LakeId[az * n + ax] < 0) continue;
                    best = Math.Min(best, (float)Math.Sqrt(dx * dx + dz * dz) * cm);
                }
            return best;
        }

        public bool InTownGround(float x, float z, float r, bool whole)
        {
            foreach (var p in TownPlans())
            {
                float dx = x - p.X, dz = z - p.Z;
                float reach = p.Radius + r;
                if (dx * dx + dz * dz >= reach * reach) continue;
                if (whole) return true;
                float pr = p.PlazaM + r;
                if (dx * dx + dz * dz < pr * pr) return true;
                if (p.LaneGap(x, z, out _, out _) < 0.5f * p.LaneWidthM + r) return true;
            }
            return false;
        }

        void EmitTown(int d, int chunk, List<ObjectInstance> list, ref int ordinal)
        {
            TownPlans();
            if (!townChunks.TryGetValue(chunk, out var bin)) return;
            foreach (var m in bin)
            {
                if (m.Def != d) continue;
                var o = m;
                o.Id = ObjectIds.Make(chunk, d, ordinal++);
                list.Add(o);
            }
        }
    }
}
