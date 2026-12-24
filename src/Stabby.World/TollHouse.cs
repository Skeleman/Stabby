using System;
using System.Collections.Generic;
using System.Threading;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const float TollM = 7f, TollU = 1 / TollM, TollFootM = 0.4f, TollPlateM = 2.5f, BarrierM = 8f, BarrierU = 1 / BarrierM, BarrierPostM = 2.4f;
        static readonly float[] TollSeat = { 0, 0, -0.35f, -0.24f, 0.35f, -0.24f, -0.35f, 0.3f, 0.35f, 0.3f, 0, -0.24f, 0, 0.3f, -0.35f, 0.03f, 0.35f, 0.03f };
        static readonly float[] BarrierSeat = { 0.3f, 0, 0, 0, -0.3f, 0 };

        static void TollHouse(StructureLayout l, ulong key, in Frame f)
        {
            int style = Deck("toll-house", key, Styles), start = l.Pieces.Count;
            var r = Rng.Stream(key, "toll-house");
            float hx = r.Range(2.0f, 2.25f), hz = r.Range(1.3f, 1.45f), rr = r.Range(0.55f, 0.7f) * StylePitch(style), sc = r.NextFloat() < 0.5f ? -1 : 1;
            var h = f.Child(0, 0, 0, -1, 0);
            l.DoorX = 0;
            l.DoorZ = f.U * hz;
            Lodge(l, key, h, style, hx, hz, rr, sc, TollFootM, TollPlateM);
            var ir = h.Child(0, 0.25f, 0, 1, 0, 0, 0);
            Box(l, key, ir, sc * (hx - 0.5f), 0, 0.2f, 0.18f, 0.72f, 0.18f, Timber, GV, 0, 0);
            Box(l, key, ir, sc * (hx - 0.5f), 0.72f, 0.2f, 0.7f, 0.06f, 1.1f, Plank, GX, 0, 0);
            Barrel(l, r.NextU64(), ir.Child(-sc * (hx - 0.6f), 0, hz - 0.6f));
            Box(l, key, f, -sc * 1.1f, 0, hz + 0.4f, 1.3f, 0.45f, 0.35f, Plank, GX, 0, 1);
            Restyle(l, start, style);
            LodgeCols(l, h, hx, hz, TollFootM, TollPlateM);
        }

        static void BarrierPole(StructureLayout l, ulong key, in Frame f)
        {
            var r = Rng.Stream(key, "barrier-pole");
            float lean = r.Range(-0.01f, 0.01f), p = BarrierPostM;
            Box(l, key, f, p, -0.3f, 0, 0.5f, 0.45f, 0.5f, Stone, GV, 0, 2);
            Box(l, key, f, p, -0.4f, 0, 0.2f, 1.4f, 0.2f, Timber, GV, 0, 2, 1, 0, lean);
            for (int k = -1; k <= 1; k += 2)
                Box(l, key, f, p, 0.9f, k * 0.11f, 0.2f, 0.3f, 0.05f, Timber, GV, 0, 1);
            Box(l, key, f, p, 1.03f, 0, 0.05f, 0.05f, 0.32f, Iron, GZ, 0, 0);
            Log(l, key, f, 0.3f, 1.0f, 0, 2 * p + 1.0f, 0.13f, 1, 0, Timber, 0, 2);
            Box(l, key, f, p + 0.55f, 0.85f, 0, 0.35f, 0.35f, 0.3f, Stone, GV, 0, 1);
            Box(l, key, f, -p, -0.3f, 0, 0.14f, 1.25f, 0.14f, Timber, GV, 0, 2);
            for (int k = -1; k <= 1; k += 2)
                Box(l, key, f, -p, 0.85f, k * 0.09f, 0.14f, 0.2f, 0.04f, Timber, GV, 0, 1);
            for (int k = 0; k < 4; k++)
                Box(l, key, f, p - 1.0f - 1.2f * k, 0.99f, 0, 0.35f, 0.15f, 0.15f, Cloth, GX, 0, 0);
            Col(l, f, p, 0, 0.3f, -0.4f, 1.1f);
            Col(l, f, -p, 0, 0.1f, -0.3f, 0.95f);
            Touch(l, f, p, -0.3f, 0, 0.3f);
            Touch(l, f, -p, -0.3f, 0, 0.1f);
        }
    }

    public sealed partial class ObjectField
    {
        public const float TollReachM = 800f, TollFromM = 4f, TollToM = 24f, TollStepM = 2f, TollVergeM = 0.1f, TollFlushM = 0.75f, TollGateM = 3.6f, BarrierVergeM = 0.4f, TollSlackM = 1.5f, TollCellM = 64f, TollNearM = 32f;

        int tollDef = -2, barrierDef = -2;
        ObjectInstance[] tolls, barriers;
        ObjectInstance[][] tollBins;
        HashSet<long> tollCells;
        readonly object tollLock = new object();

        public int TollDef()
        {
            if (tollDef == -2) tollDef = lib.Objects.FindIndex(o => o.Id == "toll-house");
            return tollDef;
        }

        public int BarrierDef()
        {
            if (barrierDef == -2) barrierDef = lib.Objects.FindIndex(o => o.Id == "barrier-pole");
            return barrierDef;
        }

        public float TollFront()
        {
            int d = TollDef();
            var seat = d < 0 ? null : seats[d];
            float b = 0;
            if (seat != null) for (int k = 1; k < seat.Length; k += 2) b = Math.Max(b, seat[k]);
            return d < 0 ? 0 : b * lib.Objects[d].Placement.SizeMinM;
        }

        public float TollOffset() => RoadHalfM + PadRoadM + PadWallM + TollVergeM + PadApronM + TollFront();

        public ObjectInstance[] TollBarriers()
        {
            TollHouses();
            return barriers ?? Array.Empty<ObjectInstance>();
        }

        public ObjectInstance[] TollHouses()
        {
            var found = tolls;
            if (found != null) return found;
            int d = TollDef();
            if (d < 0 || drafting.Value || Monitor.IsEntered(roadLock) || Monitor.IsEntered(townLock) || Monitor.IsEntered(discoveryLock)) return Array.Empty<ObjectInstance>();
            var segs = Roads();
            var plans = TownPlans();
            var sites = Discoveries();
            lock (tollLock)
            {
                if (tolls != null) return tolls;
                var ends = new List<(float x, float z, float ux, float uz)>();
                var heads = new List<(float x0, float z0, float x1, float z1)>();
                foreach (var s in segs)
                {
                    if (s.Kind != RoadSegment.Bridge || BridgeFault(s.X0, s.Z0, s.X1, s.Z1, out _, out _, out _) != null) continue;
                    heads.Add((s.X0, s.Z0, s.X1, s.Z1));
                }
                foreach (var h in heads)
                {
                    float dx = h.x1 - h.x0, dz = h.z1 - h.z0, len = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (len < 1e-3f) continue;
                    if (!Joined(heads, h.x0, h.z0, h)) ends.Add((h.x0, h.z0, -dx / len, -dz / len));
                    if (!Joined(heads, h.x1, h.z1, h)) ends.Add((h.x1, h.z1, dx / len, dz / len));
                }
                var pl = lib.Objects[d].Placement;
                float size = pl.SizeMinM, r = footprint[d] * size, off = TollOffset(), front = TollFront();
                var used = new bool[ends.Count];
                var list = new List<ObjectInstance>();
                var gates = new List<ObjectInstance>();
                foreach (var p in plans)
                {
                    if (p.Resource != TownPlan.River) continue;
                    var order = new List<int>();
                    for (int k = 0; k < ends.Count; k++)
                    {
                        float ex = ends[k].x - p.X, ez = ends[k].z - p.Z;
                        if (!used[k] && (float)Math.Sqrt(ex * ex + ez * ez) - p.Radius <= TollReachM) order.Add(k);
                    }
                    order.Sort((a, b) => Gap2(ends[a], p).CompareTo(Gap2(ends[b], p)));
                    foreach (int k in order)
                    {
                        if (!TollAt(d, ends[k], size, r, off, front, TownStyle(p), sites, list, out var o)) continue;
                        if (!BarrierAt(o, ends[k], segs, out var g)) continue;
                        used[k] = true;
                        o.Id = LoneId(d, list.Count, 0);
                        g.Id = LoneId(g.Def, list.Count, 0);
                        list.Add(o);
                        gates.Add(g);
                        break;
                    }
                }
                IndexTolls(list.ToArray(), gates.ToArray());
                return tolls;
            }
        }

        void IndexTolls(ObjectInstance[] houses, ObjectInstance[] gates)
        {
            int d = TollDef();
            var bins = new ObjectInstance[across * across][];
            var cells = new HashSet<long>();
            float span = ChunkMeters, reach = d < 0 ? TollNearM : footprint[d] * lib.Objects[d].Placement.SizeMinM + TollNearM;
            foreach (var part in new[] { houses, gates })
                foreach (var o in part)
                {
                    int c = Math.Min(across - 1, (int)(o.Z / span)) * across + Math.Min(across - 1, (int)(o.X / span));
                    var bin = bins[c] ?? Array.Empty<ObjectInstance>();
                    Array.Resize(ref bin, bin.Length + 1);
                    bin[bin.Length - 1] = o;
                    bins[c] = bin;
                    for (long cz = (long)Math.Floor((o.Z - reach) / TollCellM); cz <= (long)Math.Floor((o.Z + reach) / TollCellM); cz++)
                        for (long cx = (long)Math.Floor((o.X - reach) / TollCellM); cx <= (long)Math.Floor((o.X + reach) / TollCellM); cx++)
                            cells.Add(cz << 32 | (cx & 0xffffffffL));
                }
            tollBins = bins;
            tollCells = cells;
            barriers = gates;
            Volatile.Write(ref tolls, houses);
        }

        static readonly float[] GateSteps = { 1, 0, 2, 0.5f, 1.5f, 3 };

        bool BarrierAt(ObjectInstance hut, (float x, float z, float ux, float uz) e, RoadSegment[] segs, out ObjectInstance o)
        {
            o = default;
            int d = BarrierDef();
            if (d < 0 || RoadSide(hut.X, hut.Z, out float qx, out float qz) == float.MaxValue) return false;
            float tx = e.x - qx, tz = e.z - qz, tl = (float)Math.Sqrt(tx * tx + tz * tz);
            if (tl > 1e-3f) { tx /= tl; tz /= tl; } else { tx = 0; tz = 0; }
            var pl = lib.Objects[d].Placement;
            foreach (float step in GateSteps)
            {
                float px = qx + tx * TollGateM * step, pz = qz + tz * TollGateM * step;
                int k = NearestRoad(segs, px, pz);
                if (k < 0 || segs[k].Kind == RoadSegment.Bridge || RoadSide(px, pz, out float bx, out float bz) == float.MaxValue) continue;
                var s = segs[k];
                float sx = s.X1 - s.X0, sz = s.Z1 - s.Z0, sl = (float)Math.Sqrt(sx * sx + sz * sz);
                if (sl < 1e-3f) continue;
                float nx = -sz / sl, nz = sx / sl;
                if (nx * (hut.X - bx) + nz * (hut.Z - bz) < 0) { nx = -nx; nz = -nz; }
                float post = s.HalfWidth + BarrierVergeM;
                float sa = RoadSide(bx + nx * post, bz + nz * post, out _, out _), sb = RoadSide(bx - nx * post, bz - nz * post, out _, out _);
                if (sa < s.HalfWidth || sb < s.HalfWidth || sa > s.HalfWidth + 1 || sb > s.HalfWidth + 1) continue;
                float size = Structures.BarrierM * post / Structures.BarrierPostM;
                Facing(-nz, nx, out float qa, out float qb);
                if (InTownGround(bx, bz, footprint[d] * size, true)) continue;
                o = new ObjectInstance { Def = d, Size = size, X = bx, Z = bz, Qw = qa, Qy = qb };
                if (SeatOn(ref o) && !NearLake((int)(bx / cm + 0.5f), (int)(bz / cm + 0.5f))) return true;
            }
            return false;
        }

        static int NearestRoad(RoadSegment[] segs, float x, float z)
        {
            int best = -1;
            float gap = float.MaxValue;
            for (int k = 0; k < segs.Length; k++)
            {
                if (segs[k].Kind == RoadSegment.Tunnel) continue;
                float g = Volcanoes.SegmentGap(x, z, segs[k].X0, segs[k].Z0, segs[k].X1, segs[k].Z1);
                if (g < gap) { gap = g; best = k; }
            }
            return best;
        }

        bool TollPlot(ObjectInstance o, out FeatureEdit plot)
        {
            if (!SeatPlot(o, out plot, true)) return false;
            if (RoadSide(o.X, o.Z, out float qx, out float qz) == float.MaxValue) return true;
            float top = Math.Max(plot.Ay - TollFlushM, Math.Min(plot.Ay + TollFlushM, GroundAt(detail, cm, qx, qz)));
            plot.Ay = plot.By = top;
            return true;
        }

        static bool Joined(List<(float x0, float z0, float x1, float z1)> heads, float x, float z, (float x0, float z0, float x1, float z1) self)
        {
            foreach (var h in heads)
            {
                if (h.Equals(self)) continue;
                if (Math.Abs(h.x0 - x) + Math.Abs(h.z0 - z) < 0.5f || Math.Abs(h.x1 - x) + Math.Abs(h.z1 - z) < 0.5f) return true;
            }
            return false;
        }

        static float Gap2((float x, float z, float ux, float uz) e, TownPlan p) => (e.x - p.X) * (e.x - p.X) + (e.z - p.Z) * (e.z - p.Z);

        bool TollAt(int d, (float x, float z, float ux, float uz) e, float size, float r, float off, float front, int style, ObjectInstance[] sites, List<ObjectInstance> placed, out ObjectInstance o)
        {
            o = default;
            var pl = lib.Objects[d].Placement;
            for (float t = TollFromM; t <= TollToM; t += TollStepM)
                for (int side = -1; side <= 1; side += 2)
                {
                    if (RoadSide(e.x + e.ux * t, e.z + e.uz * t, out float rx, out float rz) == float.MaxValue) continue;
                    if (RoadSide(e.x + e.ux * (t + TollStepM), e.z + e.uz * (t + TollStepM), out float nx, out float nz) == float.MaxValue) continue;
                    float tx = nx - rx, tz = nz - rz, tl = (float)Math.Sqrt(tx * tx + tz * tz);
                    if (tl < 1e-3f) { tx = e.ux; tz = e.uz; } else { tx /= tl; tz /= tl; }
                    float x = rx - tz * side * off, z = rz + tx * side * off;
                    float g = RoadSide(x, z, out float qx, out float qz);
                    if (g == float.MaxValue || g > off + TollSlackM || x < 0 || z < 0 || x >= worldM || z >= worldM) continue;
                    if (OnRoad(x, z, front) || InTownGround(x, z, r, true) || InCrater(x, z, r)) continue;
                    int gx = Cell(x), gz = Cell(z);
                    float y = GroundAt(detail, cm, x, z);
                    if (!Clear(gx, gz, x, y, z, r, false)) continue;
                    float s = SlopeStepM;
                    float gxs = (GroundAt(detail, cm, x + s, z) - GroundAt(detail, cm, x - s, z)) / (2 * s);
                    float gzs = (GroundAt(detail, cm, x, z + s) - GroundAt(detail, cm, x, z - s)) / (2 * s);
                    if (Math.Sqrt(gxs * gxs + gzs * gzs) > pl.SlopeMax) continue;
                    if (Crowded(x, z, r, sites, placed)) continue;
                    Facing(qx - x, qz - z, out float qa, out float qb);
                    var c = new ObjectInstance { Def = d, Variant = style, Size = size, X = x, Y = y, Z = z, Qw = qa, Qy = qb };
                    if (!TollPlot(c, out var plot)) continue;
                    PlotRange(null, plot, c, out float least, out float most);
                    if (plot.Ay < least || plot.Ay > most + DoorSunkM || OnTreads(plot) || !LevelPlot(plot, RoadHalfM + PadRoadM, style, solid, null)) continue;
                    c.Y = plot.Ay - pl.Sink * size;
                    o = c;
                    return true;
                }
            return false;
        }

        bool Crowded(float x, float z, float r, ObjectInstance[] sites, List<ObjectInstance> placed)
        {
            if (siteList != null)
                foreach (var s in siteList)
                    if (Near(s, x, z, SiteDisc(s) + r)) return true;
            foreach (var s in sites)
                if (Near(s, x, z, footprint[s.Def] * s.Size + r)) return true;
            foreach (var s in placed)
                if (Near(s, x, z, footprint[s.Def] * s.Size + r)) return true;
            return false;
        }

        static bool Near(ObjectInstance s, float x, float z, float reach) => (s.X - x) * (s.X - x) + (s.Z - z) * (s.Z - z) < reach * reach;

        void EmitTolls(int d, int chunk, List<ObjectInstance> list, ref int ordinal)
        {
            TollHouses();
            var bin = tollBins?[chunk];
            if (bin == null) return;
            float sink = lib.Objects[d].Placement.Sink;
            foreach (var m in bin)
            {
                if (m.Def != d) continue;
                var o = m;
                ulong scatter = ObjectIds.Make(chunk, lib.Objects[d].Key, ordinal++);
                if (o.Id == 0) o.Id = scatter;
                if (d == TollDef() && OnPlot(o.X, o.Z, out float top)) o.Y = top - sink * o.Size;
                list.Add(o);
            }
        }

        public bool NearToll(float x, float z, float r)
        {
            var all = builder.Tolls();
            if (all.Length == 0) return false;
            if (r <= TollNearM && !tollCells.Contains((long)Math.Floor(z / TollCellM) << 32 | ((long)Math.Floor(x / TollCellM) & 0xffffffffL))) return false;
            foreach (var o in all)
                if (Near(o, x, z, footprint[o.Def] * o.Size + r)) return true;
            foreach (var o in barriers ?? Array.Empty<ObjectInstance>())
                if (Near(o, x, z, footprint[o.Def] * o.Size + r)) return true;
            return false;
        }
    }
}
