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
            var lane = new List<(int d, float weight)>();
            var landmark = new List<(int d, float weight)>();
            foreach (var s in t.Sites)
            {
                int d = lib.Objects.FindIndex(o => o.Id == s.ObjectId);
                if (d < 0 || !Plotted(d) || (s.Place != TownSite.Lane && s.Place != TownSite.Landmark)) continue;
                (s.Place == TownSite.Lane ? lane : landmark).Add((d, 0.5f * (s.Min + s.Max)));
            }
            var pads = new List<FeatureEdit>();
            float clear = Math.Max(RoadHalfM, 0.5f * t.LaneWidthM) + PadRoadM;
            int style = StyleAt(p.X, p.Z);
            plots.Buildings.Clear();
            plots.PadFails = plots.Dropped = plots.Narrow = plots.Padded = plots.Levelled = plots.Walled = 0;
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
                int Rank(int i) => plots.Plots[i].Landmark ? 0 : plots.Plots[i].Corner ? 1 : 2;
                order.Sort((u, v) => Rank(u) != Rank(v) ? Rank(u).CompareTo(Rank(v)) : plots.Plots[u].Key != plots.Plots[v].Key ? plots.Plots[u].Key.CompareTo(plots.Plots[v].Key) : u.CompareTo(v));
                var seated = new List<int>();
                var failed = new List<int>();
                FeatureEdit[] stand;
                int first = pads.Count;
                for (int next = 0; ;)
                {
                    for (; next < order.Count && (seated.Count < block.Lots || plots.Plots[order[next]].Landmark); next++)
                    {
                        ref var q = ref plots.Plots[order[next]];
                        q.Reason = SeatOn(p, plots, host, t, ref q, q.Landmark ? landmark : lane);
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
                    if (failed.Count == 0) break;
                    foreach (int i in failed)
                    {
                        float x = plots.Plots[i].Bx, z = plots.Plots[i].Bz;
                        host.Members.RemoveAll(o => o.X == x && o.Z == z);
                        host.Terraces.RemoveAll(e => e.PadGap(x, z, out _) <= 0f);
                        plots.Plots[i].Reason = TownPlot.NoPad;
                        plots.PadFails++;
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
            var lanes = new List<float>();
            for (int k = 0; k < p.Streets; k++)
                for (int i = p.StreetStart[k]; i + 1 < p.StreetStart[k + 1]; i++)
                    for (int j = 0; j < 4; j++) lanes.Add(p.Points[2 * i + j]);
            var plan = new TownPlan { Town = town, Tier = t.Tier, Landmark = landmark, X = p.X, Z = p.Z, Ux = 1f, LaneWidthM = t.LaneWidthM, PlazaM = 0.5f * t.LaneWidthM, Lanes = lanes.ToArray(), Edge = new float[TownPlan.Rays] };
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
            return plan;
        }

        public void Settle(TownPlan plan, TownPlotPlan plots)
        {
            plan.Members.AddRange(plots.Buildings);
            plan.Plots = new FeatureEdit[plots.Pads.Length / 2];
            for (int k = 0; k < plan.Plots.Length; k++) plan.Plots[k] = plots.Pads[2 * k];
            plan.People = TownPeople(plan.Landmark, plan.X, plan.Z);
            SiteQuality(plan.X, plan.Z, 0, out plan.Resource, out plan.MineX, out plan.MineZ);
            StyleTown(plan);
            RankPeoples(new List<TownPlan> { plan });
            TownAnchors.Assign(plan, lib);
        }

        public float LeastFrontage(TownDef t)
        {
            float least = float.MaxValue;
            foreach (var s in t.Sites)
            {
                int d = lib.Objects.FindIndex(o => o.Id == s.ObjectId);
                if (d >= 0 && Plotted(d) && s.Place == TownSite.Lane) least = Math.Min(least, 2f * footprint[d] * lib.Objects[d].Placement.SizeMinM + t.GapM);
            }
            return least;
        }

        byte SeatOn(TownStreetPlan p, TownPlotPlan plots, StreetHost host, TownDef t, ref TownPlot q, List<(int d, float weight)> kit)
        {
            float half = 0.5f * t.LaneWidthM, all = 0f, big = 0f;
            var fits = new List<(int d, float weight, float size)>();
            bool shallow = false;
            foreach (var (d, weight) in kit)
            {
                var place = lib.Objects[d].Placement;
                float size = Math.Min(place.SizeMaxM, (q.Frontage - t.GapM) / (2f * footprint[d]));
                if (size < place.SizeMinM) continue;
                if (RowBack(t, size) - half + footprint[d] * size > q.Depth) { shallow = true; continue; }
                fits.Add((d, weight, size));
                big = Math.Max(big, footprint[d] * size);
            }
            if (fits.Count == 0 && !shallow) plots.Narrow++;
            if (fits.Count == 0) return shallow ? TownPlot.Shallow : TownPlot.NoFit;
            if (q.Corner) fits.RemoveAll(f => footprint[f.d] * f.size < big);
            foreach (var f in fits) all += f.weight;
            float roll = new Rng(TownPlots.Child(q.Key, 0)).Range(0f, all);
            var pick = fits[fits.Count - 1];
            foreach (var f in fits)
            {
                if (roll < f.weight) { pick = f; break; }
                roll -= f.weight;
            }
            float back = RowBack(t, pick.size) - half, r = footprint[pick.d] * pick.size, slopeMax = lib.Objects[pick.d].Placement.SlopeMax;
            Facing(-q.Nx, -q.Nz, out float qa, out float qb);
            bool set = false, alone = false;
            for (float step = 0f; !set && step <= 3f * TerraceBackM; step += TerraceBackM)
            {
                float x = q.X + q.Nx * (back + step), z = q.Z + q.Nz * (back + step);
                if (step > 0f && back + step + r > q.Depth) break;
                TownPlots.Ground(p, x, z, r, out bool wet, out bool cliff);
                if (step == 0f && (wet || cliff)) return wet ? TownPlot.Water : TownPlot.Slope;
                if (wet || cliff) break;
                set = TryMember(host, pick.d, x, z, pick.size, qa, qb);
                if (!set) alone |= TryMember(host.Bare(t), pick.d, x, z, pick.size, qa, qb);
                if (SlopeAt(x, z) <= slopeMax) break;
            }
            if (!set) return alone ? TownPlot.NoFit : TownPlot.NoPad;
            var o = host.Members[host.Members.Count - 1];
            q.Bx = o.X; q.Bz = o.Z; q.Br = footprint[o.Def] * o.Size;
            return TownPlot.Built;
        }
    }
}
