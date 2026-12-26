using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float GardenStepM = 1.6f, GardenThinM = 4f, GardenDeepM = 9f, GardenHalfM = 16f, GardenLeastM = 8f, GardenReachM = 25f, GardenBankM = 2f * PadWallM, GardenGapM = 3f * PadWallM, GardenRoadM = 1.5f;
        public const float GardenSlopeMax = 0.45f, GardenFillShare = 0.15f, GardenDropM = 0.6f, GardenOverM = 4f, CropRowM = 1.5f, CropGapM = 1.2f, CropEdgeM = 0.8f, CropPathM = 1.1f, FieldRimM = 1.3f;
        public const int GardenBanks = 2, GardenBanksTier = 2, GardenStrips = 5, GardenTries = 24, HillFieldTries = 400;
        const float GardenGridM = 2f, GardenRoomM = 2.6f, CropMissShare = 0.08f, CropShrubShare = 0.75f;

        ObjectInstance[][] cropChunks;
        bool[] cropDefs;
        readonly object cropLock = new object();

        public bool IsField(TownPlan plan, in FeatureEdit plot)
        {
            foreach (var m in plan.Members)
                if (IsTownWall(m.Def) && plot.PadGap(m.X, m.Z, out _) <= 0f) return true;
            return false;
        }

        struct GardenGround
        {
            public int Across;
            public float X0, Z0;
            public float[] Height, Room;

            int At(float x, float z, out float fx, out float fz)
            {
                float gx = Math.Max(0f, Math.Min(Across - 1.001f, (x - X0) / GardenGridM)), gz = Math.Max(0f, Math.Min(Across - 1.001f, (z - Z0) / GardenGridM));
                int ix = (int)gx, iz = (int)gz;
                fx = gx - ix;
                fz = gz - iz;
                return iz * Across + ix;
            }

            public float HeightAt(float x, float z)
            {
                int i = At(x, z, out float fx, out float fz);
                float a = Height[i] + fx * (Height[i + 1] - Height[i]), b = Height[i + Across] + fx * (Height[i + Across + 1] - Height[i + Across]);
                return a + fz * (b - a);
            }

            public bool Fall(float x, float z, out float vx, out float vz, out float slope)
            {
                const float probe = 6f;
                float gx = (HeightAt(x + probe, z) - HeightAt(x - probe, z)) / (2f * probe), gz = (HeightAt(x, z + probe) - HeightAt(x, z - probe)) / (2f * probe);
                slope = (float)Math.Sqrt(gx * gx + gz * gz);
                vx = slope > 1e-4f ? -gx / slope : 0f;
                vz = slope > 1e-4f ? -gz / slope : 0f;
                return slope > 1e-4f;
            }

            public float RoomAt(float x, float z)
            {
                if (x < X0 || z < Z0 || x > X0 + (Across - 1) * GardenGridM || z > Z0 + (Across - 1) * GardenGridM) return float.MinValue;
                int i = At(x, z, out _, out _);
                return Math.Min(Math.Min(Room[i], Room[i + 1]), Math.Min(Room[i + Across], Room[i + Across + 1]));
            }
        }

        bool GardenSlopes(TownPlan plan)
        {
            const float step = 10f;
            int half = (int)Math.Ceiling((plan.Radius + GardenReachM) / step), steep = 0;
            for (int j = -half; j <= half; j++)
                for (int i = -half; i <= half; i++)
                    if (SlopeAt(plan.X + i * step, plan.Z + j * step) >= TerraceFrom && ++steep >= 6) return true;
            return false;
        }

        GardenGround GardenGroundOf(TownPlan plan)
        {
            float reach = plan.Radius + GardenReachM, lane = 0.5f * plan.LaneWidthM + PadRoadM + PlotEdgeM;
            int half = (int)Math.Ceiling(reach / GardenGridM), across = 2 * half + 1;
            var g = new GardenGround { Across = across, X0 = plan.X - half * GardenGridM, Z0 = plan.Z - half * GardenGridM, Height = new float[across * across], Room = new float[across * across] };
            var laid = new List<FeatureEdit>(plan.Plots);
            laid.AddRange(plan.Terraces);
            var taken = new List<(float x, float z, float r)>(plan.Approaches);
            taken.AddRange(OasisKeeps());
            foreach (var m in Concat(plan.Members, plan.Works))
            {
                float r = footprint[m.Def] * m.Size;
                taken.Add((m.X, m.Z, r + PadWallM));
                if (!Plotted(m.Def)) continue;
                DoorSpot(m, out float dx, out float dz);
                taken.Add((dx, dz, DoorSetM));
            }
            for (int j = 0; j < across; j++)
                for (int i = 0; i < across; i++)
                {
                    float x = g.X0 + i * GardenGridM, z = g.Z0 + j * GardenGridM, ox = x - plan.X, oz = z - plan.Z;
                    g.Height[j * across + i] = GroundAt(detail, cm, x, z);
                    float room = reach - (float)Math.Sqrt(ox * ox + oz * oz);
                    if (plan.WallM > 0f) room = Math.Min(room, Math.Abs(plan.InsideGap(x, z)) - PlotEdgeM);
                    room = Math.Min(room, Math.Min(Math.Min(plan.LaneGap(x, z, out _, out _), plan.GateGap(x, z)) - lane, plan.SquareGap(x, z)));
                    foreach (var (tx, tz, tr) in taken)
                    {
                        float ax = tx - x, az = tz - z, far = Math.Max(0f, room) + tr;
                        if (ax * ax + az * az < far * far) room = Math.Min(room, (float)Math.Sqrt(ax * ax + az * az) - tr);
                    }
                    foreach (var plot in laid) room = Math.Min(room, plot.PadGap(x, z, out _) - plot.T);
                    g.Room[j * across + i] = room;
                }
            return g;
        }

        void TownGardens(TownPlan plan)
        {
            if (plan.Fields.Count > 0)
            {
                var kept = plan.Fields.ToArray();
                for (int i = 0; i < kept.Length; i++)
                    foreach (var plot in plan.Plots) kept[i].T = Math.Min(kept[i].T, RectGap(kept[i], plot, kept[i].T));
                AddPlots(plan, Array.FindAll(kept, f => f.T >= PadWallM));
            }
            if (!GardenSlopes(plan)) return;
            var rng = new Rng(Rng.Mix(Rng.Stream(w.Config.Seed, "town-gardens").NextU64() ^ ((ulong)(plan.Landmark + 1) * 0x9E3779B97F4A7C15UL)));
            var g = GardenGroundOf(plan);
            int want = GardenBanks + GardenBanksTier * plan.Tier;
            for (int b = 0; b < want; b++)
            {
                List<FeatureEdit> best = null;
                float top = 0f;
                for (int k = 0; k < GardenTries; k++)
                {
                    float span = (g.Across - 1) * GardenGridM, x = g.X0 + rng.NextFloat() * span, z = g.Z0 + rng.NextFloat() * span;
                    var bank = GardenBank(g, x, z);
                    if (bank.Count < 2) continue;
                    float area = 0f;
                    foreach (var e in bank) area += e.W * PadLong(e);
                    if (area > top) { top = area; best = bank; }
                }
                if (best == null) continue;
                best.RemoveAll(e => !PlotStands(e));
                if (best.Count < 2) continue;
                AddPlots(plan, best.ToArray());
                for (int j = 0; j < g.Across; j++)
                    for (int i = 0; i < g.Across; i++)
                        foreach (var e in best)
                            g.Room[j * g.Across + i] = Math.Min(g.Room[j * g.Across + i], e.PadGap(g.X0 + i * GardenGridM, g.Z0 + j * GardenGridM, out _) - e.T);
            }
        }

        void AddPlots(TownPlan plan, FeatureEdit[] more)
        {
            int had = plan.Plots.Length;
            Array.Resize(ref plan.Plots, had + more.Length);
            Array.Resize(ref plan.PlotDistricts, had + more.Length);
            for (int i = 0; i < more.Length; i++)
            {
                plan.Plots[had + i] = more[i];
                plan.PlotDistricts[had + i] = DistrictAt(plan, 0.5f * (more[i].Ax + more[i].Bx), 0.5f * (more[i].Az + more[i].Bz), TownSite.Lane);
            }
        }

        static float PadLong(in FeatureEdit e) => (float)Math.Sqrt((e.Bx - e.Ax) * (e.Bx - e.Ax) + (e.Bz - e.Az) * (e.Bz - e.Az));

        static List<FeatureEdit> GardenBank(in GardenGround g, float x, float z)
        {
            var bank = new List<FeatureEdit>();
            if (g.RoomAt(x, z) < GardenRoomM) return bank;
            if (!g.Fall(x, z, out float vx, out float vz, out float slope) || slope < TerraceFrom || slope > GardenSlopeMax) return bank;
            float depth = Math.Max(GardenThinM, Math.Min(GardenDeepM, GardenStepM / slope)), step = depth + GardenGapM;
            if (!GardenStrip(g, x, z, vx, vz, depth, -GardenHalfM, GardenHalfM, out var first, out float lo0, out float hi0)) return bank;
            bank.Add(first);
            for (int way = 1; way >= -1; way -= 2)
            {
                float lo = lo0, hi = hi0, level = first.Ay;
                for (int k = 1; k < GardenStrips && bank.Count < GardenStrips; k++)
                {
                    float mid = 0.5f * (lo + hi), cx = x + vx * way * k * step, cz = z + vz * way * k * step;
                    if (!GardenStrip(g, cx - vz * mid, cz + vx * mid, vx, vz, depth, lo - mid - GardenOverM, hi - mid + GardenOverM, out var next, out float a, out float b)) break;
                    float drop = (level - next.Ay) * way;
                    if (drop < GardenDropM || drop > 2f * PadCapM) break;
                    lo = mid + a;
                    hi = mid + b;
                    level = next.Ay;
                    if (way > 0) bank.Add(next);
                    else bank.Insert(0, next);
                }
            }
            return bank;
        }

        static bool GardenStrip(in GardenGround g, float x, float z, float vx, float vz, float depth, float from, float to, out FeatureEdit plot, out float lo, out float hi)
        {
            plot = default;
            float ux = -vz, uz = vx, half = 0.5f * depth;
            float level = (g.HeightAt(x, z) + g.HeightAt(x + 2f * ux, z + 2f * uz) + g.HeightAt(x - 2f * ux, z - 2f * uz)) / 3f;
            level += GardenFillShare * Math.Abs(g.HeightAt(x - half * vx, z - half * vz) - g.HeightAt(x + half * vx, z + half * vz));
            lo = 0f;
            hi = 0f;
            if (!Row(g, 0f)) return false;
            while (hi + GardenGridM <= Math.Min(to, GardenHalfM) && Row(g, hi + GardenGridM)) hi += GardenGridM;
            while (lo - GardenGridM >= Math.Max(from, -GardenHalfM) && Row(g, lo - GardenGridM)) lo -= GardenGridM;
            if (hi - lo < GardenLeastM) return false;
            plot = new FeatureEdit
            {
                Kind = FeatureEdit.Carve, Shape = FeatureEdit.Pad, R = 0.5f, T = GardenBankM, W = half, F = FeatureEdit.PadTilled,
                Ax = x + ux * lo, Az = z + uz * lo, Bx = x + ux * hi, Bz = z + uz * hi, Ay = level, By = level,
            };
            return true;

            bool Row(in GardenGround on, float u)
            {
                for (int k = -2; k <= 2; k++)
                {
                    float px = x + ux * u + vx * half * 0.5f * k, pz = z + uz * u + vz * half * 0.5f * k;
                    if (on.RoomAt(px, pz) < GardenRoomM || Math.Abs(on.HeightAt(px, pz) - level) > PadCapM - PlotCapSlackM) return false;
                }
                return true;
            }
        }

        void HillFields(TownPlan plan, int d, int want)
        {
            var rng = new Rng(Rng.Mix(Rng.Stream(w.Config.Seed, "town-fields").NextU64() ^ ((ulong)(plan.Landmark + 1) * 0x9E3779B97F4A7C15UL)));
            float size = lib.Objects[d].Placement.SizeMinM, len = (Structures.WallSpan - Structures.WallOverlap) * size, hu = 1.5f * len, rim = TownWallHalf(d, size) + PadApronM;
            for (int f = 0, rows = 2; f < want; f++)
            {
                var g = GardenGroundOf(plan);
                float hn = 0.5f * rows * len;
                var spots = new List<(float far, float x, float z, float nx, float nz)>();
                for (int k = 0; k < HillFieldTries; k++)
                {
                    float x = plan.X + rng.Range(-1f, 1f) * plan.Radius, z = plan.Z + rng.Range(-1f, 1f) * plan.Radius;
                    if (g.RoomAt(x, z) < GardenRoomM || !g.Fall(x, z, out float nx, out float nz, out _)) continue;
                    float far = plan.LaneGap(x, z, out float qx, out float qz), lo = float.MaxValue, hi = float.MinValue;
                    if ((x - qx) * nx + (z - qz) * nz < 0f) { nx = -nx; nz = -nz; }
                    bool ok = true;
                    for (int j = -2; j <= 2 && ok; j++)
                        for (int i = -3; i <= 3 && ok; i++)
                        {
                            float u = (hu + rim) * i / 3f, v = (hn + rim) * j / 2f, px = x + nz * u + nx * v, pz = z - nx * u + nz * v, y = g.HeightAt(px, pz);
                            lo = Math.Min(lo, y);
                            hi = Math.Max(hi, y);
                            ok = g.RoomAt(px, pz) >= PlotEdgeM && plan.Inside(px, pz, GardenRoomM) && hi - lo <= 2f * (PadCapM - PlotCapSlackM);
                        }
                    if (ok) spots.Add((far, x, z, nx, nz));
                }
                spots.Sort((a, b) => a.far != b.far ? a.far.CompareTo(b.far) : a.x != b.x ? a.x.CompareTo(b.x) : a.z.CompareTo(b.z));
                bool laid = false;
                foreach (var (_, x, z, nx, nz) in spots)
                    if (laid = LevelField(plan, d, size, x, z, nz, -nx, nx, nz, len, 3, rows)) break;
                foreach (var (_, x, z, nx, nz) in spots)
                    if (laid || (laid = FenceField(plan, d, size, x, z, nz, -nx, nx, nz, len, hu, rows))) break;
                if (!laid && rows-- > 1) f--;
                else if (!laid) return;
            }
        }

        bool LevelField(TownPlan plan, int d, float size, float cx, float cz, float dx, float dz, float nx, float nz, float len, int cols, int rows, PlotHost streets = null)
        {
            float hn = 0.5f * rows * len, hu = 0.5f * cols * len, rim = TownWallHalf(d, size) + PadApronM, half = hu + rim, lo = float.MaxValue, hi = float.MinValue;
            var plot = new FeatureEdit
            {
                Kind = FeatureEdit.Carve, Shape = FeatureEdit.Pad, R = 0.5f, T = PadBatterM, W = hn + rim, F = FeatureEdit.PadTilled,
                Ax = cx - dx * half, Az = cz - dz * half, Bx = cx + dx * half, Bz = cz + dz * half,
            };
            float reach = PadReach(plot) + plot.T;
            foreach (var m in plan.Members)
            {
                float r = footprint[m.Def] * m.Size, mx = m.X - cx, mz = m.Z - cz;
                if (mx * mx + mz * mz < (reach + r) * (reach + r)) plot.T = Math.Min(plot.T, plot.PadGap(m.X, m.Z, out _) - r);
            }
            if (plot.T < PadWallM) return false;
            foreach (var e in plan.Terraces) plot.T = Math.Min(plot.T, RectGap(plot, e, plot.T));
            foreach (var (ax, az, ar) in plan.Approaches) plot.T = Math.Min(plot.T, plot.PadGap(ax, az, out _) - ar);
            if (plot.T < PadWallM) return false;
            plot.T = Math.Min(plot.T, LaneRoom(streets ?? plan, plot));
            if (plot.T < PadWallM) return false;
            for (int j = -4; j <= 4; j++)
                for (int i = -4; i <= 4; i++)
                {
                    float y = GroundAt(detail, cm, cx + dx * half * 0.25f * i + nx * plot.W * 0.25f * j, cz + dz * half * 0.25f * i + nz * plot.W * 0.25f * j);
                    lo = Math.Min(lo, y);
                    hi = Math.Max(hi, y);
                }
            if (hi - lo > 2f * (PadCapM - PlotCapSlackM)) return false;
            plot.Ay = plot.By = 0.5f * (lo + hi);
            if (!PlotStands(plot)) return false;
            int per = Math.Max(1, lib.Objects[d].Variants / Structures.Styles), style = TownStyle(plan);
            var pieces = new List<ObjectInstance>();
            void Piece(float u, float v, bool across)
            {
                float x = cx + dx * u + nx * v, z = cz + dz * u + nz * v;
                var o = new ObjectInstance { Def = d, X = x, Z = z, Size = size, Y = plot.Ay - lib.Objects[d].Placement.Sink * size };
                Facing(across ? -nz : -dz, across ? nx : dx, out float qa, out float qb);
                Yaw(qa, qb, false, ref o);
                o.Variant = style + Structures.Styles * (int)(Rng.Mix(key[d] ^ ((ulong)(uint)(int)Math.Floor(x * 4) << 32) ^ (uint)(int)Math.Floor(z * 4)) % (ulong)per);
                pieces.Add(o);
            }
            for (int k = 0; k < cols; k++) Piece((k - 0.5f * (cols - 1)) * len, hn, false);
            for (int k = 0; k < cols; k++)
                if (k != cols / 2) Piece((k - 0.5f * (cols - 1)) * len, -hn, false);
            for (int k = -1; k <= 1; k += 2)
                for (int j = 0; j < rows; j++) Piece(k * hu, (j + 0.5f) * len - hn, true);
            if (pieces.Exists(o => NearKeep(o))) return false;
            plan.Members.AddRange(pieces);
            plan.Terraces.Add(plot);
            plan.Fields.Add(plot);
            return true;
        }

        IEnumerable<(FeatureEdit plot, float x, float z)> GardenStairs(TownPlan plan)
        {
            var beds = Array.FindAll(plan.Plots, p => p.Tilled);
            foreach (var a in beds)
            {
                if (IsField(plan, a))
                {
                    float far = float.MaxValue, bx = 0f, bz = 0f;
                    for (int side = 0; side < 2; side++)
                    {
                        var s = PadSide.Of(a, side);
                        float x = s.X(s.Reach - PlotEdgeM, 0f), z = s.Z(s.Reach - PlotEdgeM, 0f), gap = plan.LaneGap(x, z, out _, out _);
                        if (gap < far) { far = gap; bx = x; bz = z; }
                    }
                    yield return (a, bx, bz);
                    continue;
                }
                foreach (var b in beds)
                {
                    float drop = a.Ay - b.Ay;
                    if (drop < GardenDropM - 0.2f || drop > 2f * PadCapM || RectGap(a, b, 2f * GardenGapM) > 2f * GardenGapM) continue;
                    float mx = 0.5f * (b.Ax + b.Bx), mz = 0.5f * (b.Az + b.Bz);
                    var s = PadSide.Of(a, NearestSide(a, mx, mz));
                    if (s.Side > 1) continue;
                    float ta = (b.Ax - s.Cx) * s.Tx + (b.Az - s.Cz) * s.Tz, tb = (b.Bx - s.Cx) * s.Tx + (b.Bz - s.Cz) * s.Tz;
                    float lo = Math.Max(s.Lo, Math.Min(ta, tb)), hi = Math.Min(s.Hi, Math.Max(ta, tb));
                    if (hi - lo < DoorFlightM) continue;
                    float t = 0.5f * (lo + hi);
                    yield return (a, s.X(s.Reach - PlotEdgeM, t), s.Z(s.Reach - PlotEdgeM, t));
                }
            }
        }

        public bool IsCrop(int d)
        {
            if (cropDefs == null)
            {
                var found = new bool[lib.Objects.Count];
                for (int i = 0; i < found.Length; i++)
                    found[i] = lib.Objects[i].Parts.Count > 0 && lib.Objects[i].Parts[0].Shape is ObjectPart.Shrub or ObjectPart.Wildflowers && lib.Objects[i].Placement.PerHectare > 0f;
                cropDefs = found;
            }
            return cropDefs[d];
        }

        ObjectInstance[][] Crops()
        {
            var found = cropChunks;
            if (found != null) return found;
            var plans = TownPlans();
            lock (cropLock)
            {
                if (cropChunks != null) return cropChunks;
                var all = new List<ObjectInstance>();
                ulong root = Rng.Stream(w.Config.Seed, "town-crops").NextU64();
                foreach (var plan in plans)
                {
                    var rng = new Rng(Rng.Mix(root ^ ((ulong)(plan.Landmark + 1) * 0x9E3779B97F4A7C15UL)));
                    var stairs = new List<(FeatureEdit plot, float x, float z)>(GardenStairs(plan));
                    var grown = new List<int>();
                    foreach (var plot in plan.Plots)
                        if (plot.Tilled) CropsAt(0.5f * (plot.Ax + plot.Bx), 0.5f * (plot.Az + plot.Bz), grown);
                    foreach (var plot in plan.Plots)
                        if (plot.Tilled) Sow(plan, plot, stairs, grown, ref rng, all);
                }
                return cropChunks = ByChunk(all);
            }
        }

        void CropsAt(float x, float z, List<int> into)
        {
            for (int d = 0; d < lib.Objects.Count; d++)
                if (IsCrop(d) && Density(d, x, z) > 0f && !into.Contains(d)) into.Add(d);
        }

        void Sow(TownPlan plan, in FeatureEdit plot, List<(FeatureEdit plot, float x, float z)> stairs, List<int> grown, ref Rng rng, List<ObjectInstance> into)
        {
            float cx = 0.5f * (plot.Ax + plot.Bx), cz = 0.5f * (plot.Az + plot.Bz), len = PadLong(plot), ux = (plot.Bx - plot.Ax) / len, uz = (plot.Bz - plot.Az) / len;
            var fits = new List<int>();
            CropsAt(cx, cz, fits);
            if (fits.Count == 0) fits = grown;
            bool shrubs = rng.NextFloat() < CropShrubShare;
            float pick = rng.NextFloat();
            var tall = fits.FindAll(d => lib.Objects[d].Parts[0].Shape == ObjectPart.Shrub);
            if (shrubs && tall.Count > 0) fits = tall;
            if (fits.Count == 0 || !OnPlot(cx, cz, out float top)) return;
            int def = fits[(int)(pick * fits.Count)];
            var pl = lib.Objects[def].Placement;
            float rim = CropEdgeM + (IsField(plan, plot) ? FieldRimM : 0f), hu = 0.5f * len - rim, hv = plot.W - rim;
            int rows = (int)(2f * hv / CropRowM), along = (int)(2f * hu / CropGapM);
            for (int j = 0; j <= rows; j++)
                for (int i = 0; i <= along; i++)
                {
                    float u = (i - 0.5f * along) * CropGapM + rng.Range(-0.15f, 0.15f), v = (j - 0.5f * rows) * CropRowM + rng.Range(-0.1f, 0.1f);
                    float grow = rng.NextFloat(), miss = rng.NextFloat(), qa = rng.Range(-1f, 1f), qb = rng.Range(-1f, 1f);
                    int variant = (int)(rng.NextU32() % (uint)lib.Objects[def].Variants);
                    if (miss < CropMissShare) continue;
                    float x = cx + ux * u - uz * v, z = cz + uz * u + ux * v;
                    bool path = false;
                    foreach (var (_, sx, sz) in stairs)
                        path |= plot.PadGap(sx, sz, out _) < GardenGapM + PlotEdgeM + 0.5f && Math.Abs((sx - x) * ux + (sz - z) * uz) < CropPathM;
                    if (path) continue;
                    float size = pl.SizeMinM + (pl.SizeMaxM - pl.SizeMinM) * 0.3f * grow;
                    float y = GroundAt(detail, cm, x, z);
                    if (OnRoad(x, z, footprint[def] * size) || !Ashore(Cell(x), Cell(z), y, false) || !Rooted(def, x, z, y)) continue;
                    int home = BiomeBorder.At(w, x, z);
                    if (home < 0 || (pl.Biomes.Count > 0 && !pl.Biomes.Contains(w.BiomeIds[home]))) continue;
                    var o = new ObjectInstance { Def = def, Variant = variant, X = x, Z = z, Y = top - pl.Sink * size, Size = size };
                    Yaw(qa, qb, false, ref o);
                    into.Add(o);
                }
        }

        public bool IsSown(in ObjectInstance o)
        {
            if (!IsCrop(o.Def)) return false;
            float span = ChunkMeters;
            var bin = Crops()[Math.Min(across - 1, (int)(o.Z / span)) * across + Math.Min(across - 1, (int)(o.X / span))];
            if (bin == null) return false;
            foreach (var m in bin)
                if (m.Def == o.Def && Math.Abs(m.X - o.X) < 0.01f && Math.Abs(m.Z - o.Z) < 0.01f) return true;
            return false;
        }

        void EmitCrops(int d, int chunk, float x0, float z0, float sx, float sz, List<ObjectInstance> list, ref int ordinal)
        {
            var bin = Crops()[chunk];
            if (bin == null) return;
            foreach (var m in bin)
            {
                if (m.Def != d || m.X < x0 || m.Z < z0 || m.X >= x0 + sx || m.Z >= z0 + sz) continue;
                var o = m;
                o.Id = ObjectIds.Make(chunk, lib.Objects[d].Key, ordinal++);
                list.Add(o);
            }
        }
    }
}
