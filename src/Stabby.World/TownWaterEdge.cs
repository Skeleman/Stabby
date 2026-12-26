using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        const float EdgePartM = 6f, EdgeInM = 0.15f, EdgeLapM = 0.4f, EdgeLeastM = 2f, EdgeWallM = 0.7f, LinkHalfM = 2.4f, LandingStepM = 4f;

        List<FeatureEdit> Waterside(TownStreetPlan p, TownPlan plan, List<RoadSegment> strips)
        {
            var pads = new List<FeatureEdit>();
            var front = lib.Towns[plan.Town].Waterfront;
            if (front == null) return pads;
            var chains = WaterChains(p);
            int landing = -1;
            float gap = 0f, past = 0f;
            if (townQuay >= 0 && LandingAt(p, plan, chains, out landing, out gap, out var quay, out var link))
            {
                plan.Works.Add(quay);
                strips.Add(link);
                past = LinkEdge(p, plan, chains[landing], gap, 1f, front.EdgeM, link);
                gap = LinkEdge(p, plan, chains[landing], gap, -1f, front.EdgeM, link);
            }
            var others = Array.FindAll(edits, e => e.Shape != FeatureEdit.Pad && e.Shape != FeatureEdit.Trail);
            for (int k = 0; k < chains.Count && front.EdgeM > 0f; k++)
            {
                var line = chains[k];
                float whole = line.LengthM;
                if (k != landing) EdgeRun(p, plan, line, 0f, whole, front.EdgeM, others, pads, strips);
                else
                {
                    EdgeRun(p, plan, line, 0f, gap, front.EdgeM, others, pads, strips);
                    EdgeRun(p, plan, line, past, whole, front.EdgeM, others, pads, strips);
                }
            }
            return pads;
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
                link = new RoadSegment { X0 = x, Z0 = z, X1 = px - nx * Structures.QuayLandM, Z1 = pz - nz * Structures.QuayLandM, HalfWidth = LinkHalfM, Kind = RoadSegment.Yard };
                return true;
            }
            return false;
        }

        void EdgeRun(TownStreetPlan p, TownPlan plan, WaterChain line, float from, float to, float depthM, FeatureEdit[] others, List<FeatureEdit> pads, List<RoadSegment> strips)
        {
            if (to - from < EdgeLeastM) return;
            int n = Math.Max(1, (int)Math.Ceiling((to - from) / EdgePartM));
            float half = 0.5f * plan.LaneWidthM, clear = EdgeClearM(plan), inner = clear + PadWallM + EdgeInM;
            float[] x = new float[n + 1], z = new float[n + 1], ux = new float[n], uz = new float[n], len = new float[n], y = new float[n + 1], deep = new float[n];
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
                float lead = EdgeLap(Bend(k - 1, k)), tail = EdgeLap(Bend(k, k + 1)), off = inner + 0.5f * depth, nx = -side * uz[k] * off, nz = side * ux[k] * off, rise = (y[k + 1] - y[k]) / len[k];
                if (k == 0) lead = 0f;
                if (k == n - 1) tail = 0f;
                return new FeatureEdit
                {
                    Kind = FeatureEdit.Carve, Shape = FeatureEdit.Pad, R = 0.5f, T = PadBatterM, W = 0.5f * depth, F = FeatureEdit.PadBank,
                    Ax = x[k] - ux[k] * lead + nx, Az = z[k] - uz[k] * lead + nz, Ay = y[k] - rise * lead,
                    Bx = x[k + 1] + ux[k] * tail + nx, Bz = z[k + 1] + uz[k] * tail + nz, By = y[k + 1] + rise * tail,
                };
                float EdgeLap(float bend) => EdgeLapM + 0.5f * Math.Max(0f, bend) * (inner + depth);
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
                return LevelPlot(pad, clear, TownStyle(plan), others, null);
            }
            for (int k = 0; k < n; k++)
                for (float depth = Math.Min(depthM, EdgeLeastM); depth <= depthM; depth += 0.5f)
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
                float outer = inner + deep[k], wide = 0.5f * (outer - half), off = half + wide, nx = -side * uz[k] * off, nz = side * ux[k] * off;
                float cutA = k > 0 && deep[k - 1] > 0f ? 0f : wide, cutB = k < n - 1 && deep[k + 1] > 0f ? 0f : wide;
                if (cutA + cutB > 0.9f * len[k]) cutA = cutB = 0.45f * len[k] * Math.Sign(cutA + cutB);
                strips.Add(new RoadSegment
                {
                    X0 = x[k] + ux[k] * cutA + nx, Z0 = z[k] + uz[k] * cutA + nz, X1 = x[k + 1] - ux[k] * cutB + nx, Z1 = z[k + 1] - uz[k] * cutB + nz, HalfWidth = wide, Kind = RoadSegment.Yard,
                });
            }
        }
    }
}
