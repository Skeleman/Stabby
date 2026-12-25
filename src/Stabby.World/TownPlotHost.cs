using System;
using System.Collections.Generic;

namespace Stabby.World
{
    sealed class StreetHost : PlotHost
    {
        public const float ReachM = 24f;
        readonly TownStreetPlan p;
        readonly StreetIndex index;
        readonly float gapM;

        public StreetHost(TownStreetPlan p, StreetIndex index, TownDef t)
        {
            this.p = p;
            this.index = index;
            gapM = t.GapM;
            LaneWidthM = t.LaneWidthM;
        }

        public override float InsideGap(float x, float z)
        {
            int c = p.CellAt(x, z);
            return c >= 0 && p.Extent[c] ? float.MaxValue : -1f;
        }

        public override bool AtNode(float x, float z) => false;
        public override float SquareGap(float x, float z) => float.MaxValue;
        public override float GateGap(float x, float z) => float.MaxValue;
        public override float LaneGap(float x, float z, out float qx, out float qz) => index.Gap(x, z, ReachM, out qx, out qz);
        internal override float GapM(ObjectLibrary lib) => gapM;
        internal override bool Boxed => true;
        public StreetHost Bare(TownDef t) => new StreetHost(p, index, t);
    }

    public sealed partial class ObjectField
    {
        public static ObjectField WithoutTowns(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, ObjectLibrary lib, ObjectInstance[] found, FieldCaches c) =>
            new ObjectField(w, detail, Array.FindAll(edits, e => e.Shape != FeatureEdit.Pad && e.Shape != FeatureEdit.Trail), lib, found).Adopt(new FieldCaches
            {
                BogPools = c.BogPools, QuicksandPools = c.QuicksandPools, OasisPools = c.OasisPools, Roads = Array.Empty<RoadSegment>(), Sites = c.Sites, SiteChunks = c.SiteChunks,
                Plans = Array.Empty<TownPlan>(), Towns = c.Towns, HotX = c.HotX, HotZ = c.HotZ, HotR = c.HotR,
            });

        public void SeatPlots(TownStreetPlan p, TownPlotPlan plots, TownDef t)
        {
            var index = new StreetIndex(p);
            var others = Array.FindAll(edits, e => e.Shape != FeatureEdit.Pad && e.Shape != FeatureEdit.Trail);
            var pads = new List<FeatureEdit>();
            float clear = Math.Max(RoadHalfM, 0.5f * t.LaneWidthM) + PadRoadM;
            int style = StyleAt(p.X, p.Z);
            plots.Buildings.Clear();
            plots.PadFails = plots.Dropped = plots.Padded = plots.Levelled = plots.Walled = 0;
            for (int b = 0; b < plots.Blocks.Length; b++)
            {
                var block = plots.Blocks[b];
                var host = new StreetHost(p, index, t);
                var order = new List<int>();
                for (int i = block.First; i < block.First + block.Count; i++)
                {
                    plots.Plots[i].Building = plots.Plots[i].Pad = -1;
                    plots.Plots[i].Level = false;
                    if (plots.Plots[i].Reason == TownPlot.Spare) order.Add(i);
                }
                float Out(int i) => (plots.Plots[i].X - p.X) * (plots.Plots[i].X - p.X) + (plots.Plots[i].Z - p.Z) * (plots.Plots[i].Z - p.Z);
                order.Sort((u, v) => plots.Plots[u].Order != plots.Plots[v].Order ? plots.Plots[u].Order.CompareTo(plots.Plots[v].Order) : Out(u) != Out(v) ? Out(u).CompareTo(Out(v)) : u.CompareTo(v));
                var seated = new List<int>();
                var failed = new List<int>();
                FeatureEdit[] stand;
                int first = pads.Count;
                for (int next = 0; ;)
                {
                    for (; next < order.Count && (seated.Count < block.Lots || plots.Plots[order[next]].Landmark); next++)
                    {
                        ref var q = ref plots.Plots[order[next]];
                        q.Reason = SeatOn(p, host, t, ref q);
                        if (q.Reason == TownPlot.Built) seated.Add(order[next]);
                    }
                    stand = BuildingPlots(host);
                    if (DropUnplotted(host, stand))
                    {
                        for (int k = seated.Count - 1; k >= 0; k--)
                        {
                            var q = plots.Plots[seated[k]];
                            if (host.Members.Exists(o => o.X == q.Bx && o.Z == q.Bz)) continue;
                            host.Terraces.RemoveAll(e => e.PadGap(q.Bx, q.Bz, out _) <= 0f);
                            plots.Plots[seated[k]].Reason = TownPlot.NoPad;
                            plots.Plots[seated[k]].Pad = -1;
                            plots.Dropped++;
                            seated.RemoveAt(k);
                        }
                        continue;
                    }
                    pads.RemoveRange(first, pads.Count - first);
                    failed.Clear();
                    foreach (int i in seated)
                    {
                        ref var q = ref plots.Plots[i];
                        float x = q.Bx, z = q.Bz;
                        int at = Array.FindIndex(stand, e => !e.Tread && e.Under(x, z) && e.PadGap(x, z, out _) <= 0f);
                        q.Pad = -1;
                        if (at < 0) continue;
                        if (LevelPlot(stand[at], clear, style, others, pads)) q.Pad = pads.Count - 2;
                        else failed.Add(i);
                    }
                    int twin = failed.Count == 0 ? TownPlots.Twins(plots.Plots, seated) : -1;
                    if (twin >= 0) failed.Add(twin);
                    if (failed.Count == 0) break;
                    foreach (int i in failed)
                    {
                        float x = plots.Plots[i].Bx, z = plots.Plots[i].Bz;
                        host.Members.RemoveAll(o => o.X == x && o.Z == z);
                        host.Terraces.RemoveAll(e => e.PadGap(x, z, out _) <= 0f);
                        plots.Plots[i].Reason = twin < 0 ? TownPlot.NoPad : TownPlot.NoFit;
                        plots.Plots[i].Pad = -1;
                        if (twin < 0) plots.PadFails++;
                        seated.Remove(i);
                    }
                }
                foreach (int i in seated)
                {
                    ref var q = ref plots.Plots[i];
                    float x = q.Bx, z = q.Bz;
                    q.Building = plots.Buildings.Count;
                    var held = host.Members.Find(o => o.X == x && o.Z == z);
                    plots.Buildings.Add(held);
                    q.Level = q.Pad < 0 && SeatedLevel(held);
                    if (q.Pad < 0) continue;
                    plots.Padded++;
                    var pad = pads[q.Pad];
                    float moved = 0f;
                    for (int k = 0; k < 12; k++)
                    {
                        var s = PadSide.Of(pad, k / 3);
                        float px = s.X(s.Reach, s.Lo + 0.5f * (k % 3) * (s.Hi - s.Lo)), pz = s.Z(s.Reach, s.Lo + 0.5f * (k % 3) * (s.Hi - s.Lo));
                        moved = Math.Max(moved, Math.Abs(GroundAt(detail, cm, px, pz) - s.Top(pad, px, pz)));
                    }
                    if (pad.PadCuts != 0 || pad.PadFills != 0) plots.Walled++;
                    else if (moved > EdgeRule.TinyM) plots.Levelled++;
                }
            }
            plots.Pads = pads.ToArray();
        }

        public static TownPlan StreetTown(TownStreetPlan p, ObjectLibrary lib, int town, int landmark)
        {
            var t = lib.Towns[town];
            var plan = new TownPlan { Town = town, Tier = t.Tier, Landmark = landmark, X = p.X, Z = p.Z, Ux = 1f, LaneWidthM = t.LaneWidthM, PlazaM = 0.5f * t.LaneWidthM, Fronted = true, Edge = new float[TownPlan.Rays] };
            for (int k = 0; k < TownPlan.Rays; k++)
                for (float d = p.CellM; d < p.Side * p.CellM; d += p.CellM)
                {
                    plan.Ray(k, d, out float x, out float z);
                    int c = p.CellAt(x, z);
                    if (c >= 0 && p.Extent[c]) plan.Edge[k] = d;
                }
            for (int c = 0; c < p.Extent.Length; c++)
            {
                if (!p.Extent[c]) continue;
                float dx = p.OriginX + (c % p.Side + 0.5f) * p.CellM - p.X, dz = p.OriginZ + (c / p.Side + 0.5f) * p.CellM - p.Z;
                plan.Radius = Math.Max(plan.Radius, (float)Math.Sqrt(dx * dx + dz * dz) + p.CellM);
            }
            plan.WallM = plan.Radius;
            plan.Lanes = JoinedLanes(p, plan.Radius);
            return plan;
        }

        static float[] JoinedLanes(TownStreetPlan p, float radiusM)
        {
            var lanes = new List<float>();
            var reached = new HashSet<(float x, float z)> { (p.X, p.Z) };
            var left = new List<(int a, int b)>();
            bool Inside(int i) => (p.Points[2 * i] - p.X) * (p.Points[2 * i] - p.X) + (p.Points[2 * i + 1] - p.Z) * (p.Points[2 * i + 1] - p.Z) <= radiusM * radiusM;
            for (int k = 0; k < p.Streets; k++)
                for (int a = p.StreetStart[k], b; a < p.StreetStart[k + 1]; a = b + 1)
                {
                    b = a;
                    if (!Inside(a)) continue;
                    while (b + 1 < p.StreetStart[k + 1] && Inside(b + 1)) b++;
                    if (b > a) left.Add((a, b));
                }
            void Piece(int a, int b)
            {
                lanes.Add(p.Points[2 * a]); lanes.Add(p.Points[2 * a + 1]); lanes.Add(p.Points[2 * b]); lanes.Add(p.Points[2 * b + 1]);
                reached.Add((p.Points[2 * a], p.Points[2 * a + 1])); reached.Add((p.Points[2 * b], p.Points[2 * b + 1]));
            }
            for (bool all = false; left.Count > 0;)
            {
                int had = left.Count;
                left.RemoveAll(s =>
                {
                    int at = s.a;
                    while (at <= s.b && !reached.Contains((p.Points[2 * at], p.Points[2 * at + 1]))) at++;
                    if (at > s.b && !all) return false;
                    if (at > s.b) at = s.a;
                    for (int i = at; i < s.b; i++) Piece(i, i + 1);
                    for (int i = at; i > s.a; i--) Piece(i, i - 1);
                    return true;
                });
                all = left.Count == had;
            }
            return lanes.ToArray();
        }

        public float[] StreetKeeps(TownDef t)
        {
            var o = new List<float>();
            foreach (var (site, r) in Keeps()) { o.Add(site.X); o.Add(site.Z); o.Add(r + 0.5f * t.LaneWidthM + FootClearM + TownStreets.CellM); }
            return o.ToArray();
        }

        public void Settle(TownPlan plan, TownPlotPlan plots)
        {
            plan.Members.AddRange(plots.Buildings);
            plan.Plots = new FeatureEdit[plots.Pads.Length / 2];
            for (int k = 0; k < plan.Plots.Length; k++) plan.Plots[k] = plots.Pads[2 * k];
            plan.People = TownPeople(plan.Landmark, plan.X, plan.Z);
            SiteQuality(plan.X, plan.Z, 0, out plan.Resource, out plan.MineX, out plan.MineZ);
            RankPeoples(new List<TownPlan> { plan });
            TownAnchors.Assign(plan, lib);
        }

        byte SeatOn(TownStreetPlan p, StreetHost host, TownDef t, ref TownPlot q)
        {
            var h = q.House;
            float r = footprint[h.Def] * h.Size, slopeMax = lib.Objects[h.Def].Placement.SlopeMax, back = Math.Max(h.BackM, h.StandBackM);
            Facing(-q.Nx, -q.Nz, out float qa, out float qb);
            bool set = false, alone = false;
            for (float step = 0f; !set && step <= 3f * TerraceBackM; step += TerraceBackM)
            {
                float x = q.X + q.Ux * q.Shift + q.Nx * (q.Off + step), z = q.Z + q.Uz * q.Shift + q.Nz * (q.Off + step);
                if (step > 0f && q.Off + step + back > q.Depth) break;
                TownPlots.Ground(p, x, z, r, out bool wet, out bool cliff);
                if (step == 0f && (wet || cliff)) return wet ? TownPlot.Water : TownPlot.Slope;
                if (wet || cliff) break;
                set = TryMember(host, h.Def, x, z, h.Size, qa, qb, h.Variant);
                if (!set) alone |= TryMember(host.Bare(t), h.Def, x, z, h.Size, qa, qb, h.Variant);
                if (SlopeAt(x, z) <= slopeMax) break;
            }
            if (!set) return alone ? TownPlot.NoFit : TownPlot.NoPad;
            var o = host.Members[host.Members.Count - 1];
            q.Bx = o.X; q.Bz = o.Z; q.Br = footprint[o.Def] * o.Size;
            return TownPlot.Built;
        }
    }
}
