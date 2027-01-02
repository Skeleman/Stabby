using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        internal const float EdgePartM = 6f, EdgeInM = 0.15f, EdgeLapM = 0.4f, EdgeLeastM = 2f, EdgeWallM = 0.7f, LinkHalfM = 2.4f, LandingStepM = 4f, GoodsRimM = 0.45f, GoodsReachM = 1.6f, GoodsTurn = 0.3f, BankLapM = 0.1f, EdgeLeanM = 1.5f;
        const int GoodsTries = 48;

        List<FeatureEdit> Waterside(TownStreetPlan p, TownPlan plan, List<RoadSegment> strips)
        {
            var pads = new List<FeatureEdit>();
            var front = lib.Towns[plan.Town].Waterfront;
            if (front == null) return pads;
            var chains = WaterChains(p);
            int landing = -1;
            float gap = 0f, past = 0f;
            RoadSegment link = default;
            if (townQuay >= 0 && LandingAt(p, plan, chains, out landing, out gap, out var quay, out link))
            {
                plan.Works.Add(quay);
                strips.Add(link);
                past = LinkEdge(p, plan, chains[landing], gap, 1f, front.EdgeM, link);
                gap = LinkEdge(p, plan, chains[landing], gap, -1f, front.EdgeM, link);
            }
            var others = NearEdits(p);
            for (int k = 0; k < chains.Count && front.EdgeM > 0f; k++)
            {
                var line = chains[k];
                float whole = line.LengthM;
                if (k != landing) EdgeRun(p, plan, line, 0f, whole, front.EdgeM, null, 0, others, pads, strips);
                else
                {
                    EdgeRun(p, plan, line, 0f, gap, front.EdgeM, link, 1, others, pads, strips);
                    EdgeRun(p, plan, line, past, whole, front.EdgeM, link, -1, others, pads, strips);
                }
            }
            LayGoods(p, plan, pads, landing >= 0 ? link : (RoadSegment?)null);
            return pads;
        }

        const int BankProbes = 4, BankPasses = 64;
        const float BankOffM = 0.1f, BankRestM = 0.001f;

        public bool BanksOnBeds()
        {
            if (benches.Length == 0) return false;
            bool moved = false;
            foreach (var plan in LaidTowns())
            {
                var banks = new List<int>();
                var street = new List<float[]>();
                for (int i = 0; i < plan.Plots.Length; i++)
                {
                    if (!plan.Plots[i].Bank || plan.Plots[i].T <= PadWallM) continue;
                    plan.Plots[i] = BankOnBed(plan, plan.Plots[i], out var beside);
                    banks.Add(i);
                    street.Add(beside);
                }
                JoinBanks(plan.Plots, banks, street);
                moved |= banks.Count > 0;
            }
            return moved;
        }

        static void JoinBanks(FeatureEdit[] plots, List<int> banks, List<float[]> street)
        {
            var meets = new List<(int a, int b, float s, float t)>();
            for (int i = 0; i < banks.Count; i++)
                for (int j = 0; j < i; j++)
                {
                    FeatureEdit a = plots[banks[i]], b = plots[banks[j]];
                    if (RectGap(a, b, 0f) > 0f) continue;
                    foreach (var (x, z) in Common(a, b)) meets.Add((banks[i], banks[j], Share(a, x, z), Share(b, x, z)));
                }
            float most = float.MaxValue;
            for (int pass = 0; pass < BankPasses && most > BankRestM; pass++)
            {
                most = 0f;
                for (int i = 0; i < banks.Count; i++)
                    for (int k = 0; k <= BankProbes; k++) Hold(ref plots[banks[i]], (float)k / BankProbes, street[i][k], BankOffM);
                foreach (var (a, b, s, t) in meets)
                {
                    float off = Top(plots[a], s) - Top(plots[b], t), mid = 0.5f * (Top(plots[a], s) + Top(plots[b], t));
                    if (Math.Abs(off) <= PadMinM) continue;
                    Hold(ref plots[a], s, mid, 0.5f * PadMinM);
                    Hold(ref plots[b], t, mid, 0.5f * PadMinM);
                }
            }
            Fallbacks.Add(Fallbacks.BanksApart, most > BankRestM);

            void Hold(ref FeatureEdit e, float t, float level, float slack)
            {
                float off = Top(e, t) - level, past = Math.Abs(off) - slack;
                if (past <= 0f) return;
                most = Math.Max(most, past);
                float move = Math.Sign(off) * past / ((1f - t) * (1f - t) + t * t);
                e.Ay -= move * (1f - t);
                e.By -= move * t;
            }

            static float Top(in FeatureEdit e, float t) => e.Ay + (e.By - e.Ay) * t;

            static float Share(in FeatureEdit e, float x, float z)
            {
                float ex = e.Bx - e.Ax, ez = e.Bz - e.Az;
                return Math.Max(0f, Math.Min(1f, ((x - e.Ax) * ex + (z - e.Az) * ez) / (ex * ex + ez * ez)));
            }
        }

        FeatureEdit BankOnBed(TownPlan plan, FeatureEdit bank, out float[] street)
        {
            BankSide(plan, bank, out float nx, out float nz);
            float near = float.MaxValue, far = 0f;
            for (int k = 0; k <= BankProbes; k++)
            {
                float t = (float)k / BankProbes, gap = plan.LaneGap(bank.Ax + (bank.Bx - bank.Ax) * t - nx * bank.W, bank.Az + (bank.Bz - bank.Az) * t - nz * bank.W, out _, out _);
                near = Math.Min(near, gap); far = Math.Max(far, gap);
            }
            float shift = 0.5f * Math.Max(0f, Math.Min(far, near + EdgeLeanM) - (0.5f * plan.LaneWidthM + LaneBenchEdgeM - BankLapM));
            bank.Ax -= nx * shift; bank.Az -= nz * shift; bank.Bx -= nx * shift; bank.Bz -= nz * shift;
            bank.W += shift;
            bank.T = PadWallM;
            street = new float[BankProbes + 1];
            for (int k = 0; k <= BankProbes; k++)
            {
                float t = (float)k / BankProbes, x = bank.Ax + (bank.Bx - bank.Ax) * t - nx * bank.W, z = bank.Az + (bank.Bz - bank.Az) * t - nz * bank.W;
                plan.LaneGap(x, z, out float qx, out float qz);
                street[k] = OnBench(qx, qz, 0f) ? BenchGround(qx, qz) : GroundAt(detail, cm, x, z);
            }
            float over = 0f, under = 0f;
            for (int k = 1; k < BankProbes; k++)
            {
                float off = street[k] - (street[0] + (street[BankProbes] - street[0]) * k / BankProbes);
                over = Math.Max(over, off); under = Math.Min(under, off);
            }
            bank.Ay = street[0] + 0.5f * (over + under);
            bank.By = street[BankProbes] + 0.5f * (over + under);
            return bank;
        }

        internal static void BankSide(TownPlan plan, in FeatureEdit e, out float nx, out float nz)
        {
            float ux = e.Bx - e.Ax, uz = e.Bz - e.Az, len = (float)Math.Sqrt(ux * ux + uz * uz), mx = 0.5f * (e.Ax + e.Bx), mz = 0.5f * (e.Az + e.Bz);
            nx = -uz / len; nz = ux / len;
            if (plan.LaneGap(mx + nx * e.W, mz + nz * e.W, out _, out _) < plan.LaneGap(mx - nx * e.W, mz - nz * e.W, out _, out _)) { nx = -nx; nz = -nz; }
        }

        internal static bool Shoves(FeatureEdit pad, float x, float z) => pad.Under(x, z) && pad.PadGap(x, z, out _) > 0f;

        public bool IsGoods(int def) => townGoods[def];

        void LayGoods(TownStreetPlan p, TownPlan plan, List<FeatureEdit> pads, RoadSegment? link)
        {
            var t = lib.Towns[plan.Town];
            var goods = t.Waterfront.Goods;
            if (goods.Count == 0) return;
            var rng = new Rng(Rng.Mix(Rng.Stream(w.Config.Seed, "town-goods").NextU64() ^ ((ulong)(plan.Landmark + 1) * 0x9E3779B97F4A7C15UL)));
            var host = new StreetHost(p, new StreetIndex(p, plan.Lanes), t);
            host.Members.AddRange(plan.Members);
            float walk = 0.5f * plan.LaneWidthM + t.SetbackM, next = t.Waterfront.GoodsM * rng.Range(0.3f, 1f);
            foreach (var e in pads)
            {
                float ux = e.Bx - e.Ax, uz = e.Bz - e.Az, len = (float)Math.Sqrt(ux * ux + uz * uz);
                ux /= len; uz /= len;
                BankSide(plan, e, out float nx, out float nz);
                for (; next < len; next += t.Waterfront.GoodsM * rng.Range(0.4f, 1.7f))
                    foreach (var s in goods)
                    {
                        int d = lib.Objects.FindIndex(o => o.Id == s.ObjectId);
                        for (int left = rng.Range(s.Min, s.Max + 1); left > 0; left--) Drop(d, e, next, len);
                    }
                next -= len;

                void Drop(int d, FeatureEdit pad, float at, float whole)
                {
                    float size = lib.Objects[d].Placement.SizeMinM, r = footprint[d] * size, turn = rng.Range(-GoodsTurn, GoodsTurn);
                    int variant = rng.Range(0, lib.Objects[d].Variants);
                    var spots = new (float off, float u, float v)[GoodsTries];
                    for (int k = 0; k < GoodsTries; k++)
                    {
                        float u = rng.Range(-GoodsReachM, GoodsReachM), v = rng.Range(0f, GoodsReachM);
                        spots[k] = (u * u + v * v, u, v);
                    }
                    Array.Sort(spots);
                    Facing(-nx + turn * ux, -nz + turn * uz, out float qa, out float qb);
                    foreach (var (_, u, v) in spots)
                    {
                        float along = at + u, off = pad.W - GoodsRimM - r - v;
                        float x = pad.Ax + ux * along + nx * off, z = pad.Az + uz * along + nz * off;
                        if (!Stands(x, z, r) || !TryMember(host, d, x, z, size, qa, qb, variant, true)) continue;
                        plan.Members.Add(host.Members[host.Members.Count - 1]);
                        return;
                    }
                }
            }

            bool Stands(float x, float z, float r)
            {
                if (plan.LaneGap(x, z, out _, out _) < walk + r || link is RoadSegment way && way.Distance(x, z) < LinkHalfM + r) return false;
                if (pads.Exists(e => Shoves(e, x, z)) || Array.Exists(plan.Plots, e => Shoves(e, x, z))) return false;
                for (int k = 0; k < 4; k++)
                {
                    float px = x + (k == 0 ? r : k == 1 ? -r : 0f), pz = z + (k == 2 ? r : k == 3 ? -r : 0f);
                    if (!pads.Exists(e => e.PadGap(px, pz, out _) <= 0f)) return false;
                }
                return true;
            }
        }

        static float EdgeClearM(TownPlan plan) => Math.Max(RoadHalfM, 0.5f * plan.LaneWidthM) + PadRoadM;

        static float LinkEdge(TownStreetPlan p, TownPlan plan, WaterChain line, float s, float way, float depthM, in RoadSegment link)
        {
            float whole = line.LengthM, reach = EdgeClearM(plan) + PadWallM + EdgeInM + depthM;
            for (; s > 0f && s < whole; s += 0.5f * way)
            {
                line.At(s - 0.5f, out float ax, out float az);
                line.At(s + 0.5f, out float bx, out float bz);
                line.At(s, out float x, out float z);
                float ux = bx - ax, uz = bz - az, l = Math.Max(1e-3f, (float)Math.Sqrt(ux * ux + uz * uz)), side = WaterSide(p, x, z, ux / l, uz / l);
                bool clear = true;
                for (float off = 0f; off <= reach && clear; off += 0.5f) clear = link.Distance(x - side * uz / l * off, z + side * ux / l * off) >= LinkHalfM + PadBatterM;
                if (clear) break;
            }
            return Math.Max(0f, Math.Min(whole, s));
        }

        sealed class WaterChain
        {
            public readonly List<float> Pts = new List<float>();
            public int Count => Pts.Count / 2;

            public float LengthM
            {
                get
                {
                    float sum = 0f;
                    for (int i = 1; i < Count; i++) sum += Leg(i);
                    return sum;
                }
            }

            float Leg(int i)
            {
                float dx = Pts[2 * i] - Pts[2 * i - 2], dz = Pts[2 * i + 1] - Pts[2 * i - 1];
                return (float)Math.Sqrt(dx * dx + dz * dz);
            }

            public void At(float s, out float x, out float z)
            {
                x = Pts[0]; z = Pts[1];
                for (int i = 1; i < Count; i++)
                {
                    float l = Leg(i), t = l > 0f ? Math.Max(0f, Math.Min(1f, s / l)) : 0f;
                    x = Pts[2 * i - 2] + (Pts[2 * i] - Pts[2 * i - 2]) * t;
                    z = Pts[2 * i - 1] + (Pts[2 * i + 1] - Pts[2 * i - 1]) * t;
                    if (s <= l) return;
                    s -= l;
                }
            }

            public void Turn()
            {
                for (int a = 0, b = Count - 1; a < b; a++, b--)
                {
                    (Pts[2 * a], Pts[2 * b]) = (Pts[2 * b], Pts[2 * a]);
                    (Pts[2 * a + 1], Pts[2 * b + 1]) = (Pts[2 * b + 1], Pts[2 * a + 1]);
                }
            }

            public bool Take(WaterChain o)
            {
                bool Meets(int i, int j) => Pts[2 * i] == o.Pts[2 * j] && Pts[2 * i + 1] == o.Pts[2 * j + 1];
                int a = Count - 1, b = o.Count - 1;
                if (Meets(0, 0) || Meets(0, b)) { Turn(); }
                if (Meets(a, b)) o.Turn();
                if (!Meets(a, 0)) return false;
                Pts.AddRange(o.Pts.GetRange(2, o.Pts.Count - 2));
                return true;
            }
        }

        static List<WaterChain> WaterChains(TownStreetPlan p)
        {
            var chains = new List<WaterChain>();
            for (int s = 0; s < p.Streets; s++)
                for (int a = p.StreetStart[s], b; a < p.StreetStart[s + 1] - 1; a = b + 1)
                {
                    b = a;
                    while (b < p.StreetStart[s + 1] - 1 && p.SegClass[b] == StreetClass.Waterside) b++;
                    if (b == a) continue;
                    var line = new WaterChain();
                    for (int i = a; i <= b; i++) { line.Pts.Add(p.Points[2 * i]); line.Pts.Add(p.Points[2 * i + 1]); }
                    chains.Add(line);
                }
            for (int i = 0; i < chains.Count; i++)
                for (int j = i + 1; j < chains.Count; j++)
                {
                    if (!chains[i].Take(chains[j])) continue;
                    chains.RemoveAt(j);
                    j = i;
                }
            return chains;
        }

        static float WaterSide(TownStreetPlan p, float x, float z, float ux, float uz)
        {
            for (float d = p.CellM; d <= 2f * TownStreets.SideCapM; d += 0.5f * p.CellM)
                for (int side = -1; side <= 1; side += 2)
                {
                    int c = p.CellAt(x - side * uz * d, z + side * ux * d);
                    if (c >= 0 && (p.Kind[c] == TownStreetPlan.Wet || p.Kind[c] == TownStreetPlan.River)) return side;
                }
            return 0f;
        }

        bool LandingAt(TownStreetPlan p, TownPlan plan, List<WaterChain> chains, out int chain, out float at, out ObjectInstance quay, out RoadSegment link)
        {
            chain = -1; at = 0f; quay = default; link = default;
            var spots = new List<(float d2, int k, float s)>();
            for (int k = 0; k < chains.Count; k++)
                for (float s = LandingStepM, whole = chains[k].LengthM; s < whole; s += LandingStepM)
                {
                    chains[k].At(s, out float x, out float z);
                    spots.Add(((x - p.X) * (x - p.X) + (z - p.Z) * (z - p.Z), k, s));
                }
            spots.Sort();
            var none = new List<TownPlan>();
            foreach (var (_, k, s) in spots)
            {
                chains[k].At(s - 0.5f * LandingStepM, out float ax, out float az);
                chains[k].At(s + 0.5f * LandingStepM, out float bx, out float bz);
                chains[k].At(s, out float x, out float z);
                float ux = bx - ax, uz = bz - az, l = (float)Math.Sqrt(ux * ux + uz * uz);
                if (l < 1e-3f) continue;
                ux /= l; uz /= l;
                float side = WaterSide(p, x, z, ux, uz), nx = -side * uz, nz = side * ux;
                if (side == 0f || !QuayLanding(x, z, nx, nz, out float px, out float pz) || (px - x) * nx + (pz - z) * nz < Structures.QuayLandM || !QuayFits(plan, none, px, pz, nx, nz, out quay)) continue;
                chain = k; at = s;
                link = new RoadSegment { X0 = x, Z0 = z, X1 = px - nx * (Structures.QuayLandM - 2f * RoadSegment.GroundLapM), Z1 = pz - nz * (Structures.QuayLandM - 2f * RoadSegment.GroundLapM), HalfWidth = LinkHalfM, Kind = RoadSegment.Yard };
                return true;
            }
            return false;
        }

        void EdgeRun(TownStreetPlan p, TownPlan plan, WaterChain line, float from, float to, float depthM, RoadSegment? link, int linked, FeatureEdit[] others, List<FeatureEdit> pads, List<RoadSegment> strips)
        {
            if (to - from < EdgeLeastM) return;
            int n = Math.Max(1, (int)Math.Ceiling((to - from) / EdgePartM));
            float half = 0.5f * plan.LaneWidthM, clear = EdgeClearM(plan), inner = clear + PadWallM + EdgeInM;
            float[] x = new float[n + 1], z = new float[n + 1], ux = new float[n], uz = new float[n], len = new float[n], y = new float[n + 1], deep = new float[n], lean = new float[n];
            for (int k = 0; k <= n; k++) line.At(from + (to - from) * k / n, out x[k], out z[k]);
            for (int k = 0; k < n; k++)
            {
                ux[k] = x[k + 1] - x[k]; uz[k] = z[k + 1] - z[k];
                len[k] = Math.Max(1e-3f, (float)Math.Sqrt(ux[k] * ux[k] + uz[k] * uz[k]));
                ux[k] /= len[k]; uz[k] /= len[k];
            }
            float side = 0f;
            for (int k = 0; k < n && side == 0f; k++) side = WaterSide(p, 0.5f * (x[k] + x[k + 1]), 0.5f * (z[k] + z[k + 1]), ux[k], uz[k]);
            if (side == 0f) return;
            for (int k = 0; k <= n; k++)
            {
                int a = Math.Max(0, k - 1), b = Math.Min(n - 1, k);
                float nx = -side * (uz[a] + uz[b]), nz = side * (ux[a] + ux[b]), l = Math.Max(1e-3f, (float)Math.Sqrt(nx * nx + nz * nz));
                y[k] = GroundAt(detail, cm, x[k] + nx / l * inner, z[k] + nz / l * inner);
            }
            float Bend(int a, int b) => a < 0 || b >= n ? 0f : side * (uz[a] * ux[b] - ux[a] * uz[b]);
            FeatureEdit Part(int k, float depth)
            {
                float lead = EdgeLap(Bend(k - 1, k)), tail = EdgeLap(Bend(k, k + 1)), off = inner + lean[k] + 0.5f * depth, nx = -side * uz[k] * off, nz = side * ux[k] * off, rise = (y[k + 1] - y[k]) / len[k];
                if (k == 0) lead = 0f;
                if (k == n - 1) tail = 0f;
                return new FeatureEdit
                {
                    Kind = FeatureEdit.Carve, Shape = FeatureEdit.Pad, R = 0.5f, T = PadBatterM, W = 0.5f * depth, F = FeatureEdit.PadBank,
                    Ax = x[k] - ux[k] * lead + nx, Az = z[k] - uz[k] * lead + nz, Ay = y[k] - rise * lead,
                    Bx = x[k + 1] + ux[k] * tail + nx, Bz = z[k + 1] + uz[k] * tail + nz, By = y[k + 1] + rise * tail,
                };
                float EdgeLap(float bend) => EdgeLapM + 0.5f * Math.Max(0f, bend) * (inner + lean[k] + depth);
            }
            float Drop(in FeatureEdit pad)
            {
                var s = PadSide.Of(pad, side > 0f ? 1 : 0);
                float px = s.X(s.Reach + PadProbeM, 0f), pz = s.Z(s.Reach + PadProbeM, 0f);
                return s.Top(pad, px, pz) - GroundAt(detail, cm, px, pz);
            }
            bool Stands(FeatureEdit pad)
            {
                foreach (var (rx, rz) in PadRim(pad)) if (plan.LaneGap(rx, rz, out _, out _) < clear + PadWallM) return false;
                foreach (var e in plan.Plots) if (RectGap(pad, e, e.T) < e.T) return false;
                return LevelPlot(pad, clear, TownStyle(plan), others, null, plan);
            }
            bool Fronts(int k) => plan.LaneGap(0.5f * (x[k] + x[k + 1]), 0.5f * (z[k] + z[k + 1]), out _, out _) < half;
            void Lean(int k)
            {
                for (; lean[k] < EdgeLeanM; lean[k] += EdgeInM)
                {
                    float gap = float.MaxValue;
                    foreach (var (rx, rz) in PadRim(Part(k, Math.Min(depthM, EdgeLeastM)))) gap = Math.Min(gap, plan.LaneGap(rx, rz, out _, out _));
                    if (gap >= clear + PadWallM) return;
                }
            }
            for (int k = 0; k < n; k++) Lean(k);
            for (int k = 0; k < n; k++)
                for (float depth = Math.Min(depthM, EdgeLeastM); Fronts(k) && depth <= depthM; depth += 0.5f)
                {
                    var pad = Part(k, depth);
                    if (!Stands(pad)) break;
                    deep[k] = depth;
                    if (Drop(pad) >= EdgeWallM) break;
                }
            for (int pass = 0; pass < n; pass++)
                for (int k = 0; k < n; k++)
                    for (int o = k - 1; o <= k + 1; o += 2)
                        if (o >= 0 && o < n && deep[o] > 0f && deep[k] > deep[o] + 0.5f) deep[k] = deep[o] + 0.5f;
            for (int k = 0; k < n; k++)
            {
                if (deep[k] == 0f) continue;
                var pad = Part(k, deep[k]);
                if (!Stands(pad)) continue;
                pad.F = FeatureEdit.PadBank | PadWork(pad, (gx, gz) => GroundAt(detail, cm, gx, gz));
                pads.Add(pad);
                float outer = inner + lean[k] + deep[k], lap = half - 2f * RoadSegment.GroundLapM, wide = 0.5f * (outer - lap), off = lap + wide, nx = -side * uz[k] * off, nz = side * ux[k] * off;
                float cutA = (k > 0 ? deep[k - 1] > 0f : linked < 0) ? 0f : wide, cutB = (k < n - 1 ? deep[k + 1] > 0f : linked > 0) ? 0f : wide;
                if (cutA + cutB > 0.9f * len[k]) cutA = cutB = 0.45f * len[k] * Math.Sign(cutA + cutB);
                if (linked < 0 && k == 0) cutA = -Reach(x[k] + nx, z[k] + nz, -1f);
                if (linked > 0 && k == n - 1) cutB = -Reach(x[k + 1] + nx, z[k + 1] + nz, 1f);
                strips.Add(new RoadSegment
                {
                    X0 = x[k] + ux[k] * cutA + nx, Z0 = z[k] + uz[k] * cutA + nz, X1 = x[k + 1] - ux[k] * cutB + nx, Z1 = z[k + 1] - uz[k] * cutB + nz, HalfWidth = wide, Kind = RoadSegment.Yard,
                });
                float Reach(float ex, float ez, float way)
                {
                    float d = 0f;
                    while (d < depthM && link is RoadSegment quay && quay.Distance(ex + way * ux[k] * d, ez + way * uz[k] * d) > LinkHalfM) d += 0.5f;
                    return d;
                }
            }
        }
    }
}
