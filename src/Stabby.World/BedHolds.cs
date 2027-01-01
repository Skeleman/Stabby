using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        const float HoldAlong = 0.5f;

        void HoldWalls(RoadSegment[] segs, List<BenchPiece> pieces, List<BenchNode> nodes, FeatureEdit[] near)
        {
            var at = new List<BenchPad>[nodes.Count];
            var known = new Dictionary<(BenchPad, int, int), float>();
            for (int v = 0; v < nodes.Count; v++)
            {
                at[v] = new List<BenchPad>();
                if (nodes[v].Landing) at[v].Add(nodes[v].Pad);
                foreach (var a in nodes[v].Arms) if (pieces[a.piece].Want) at[v].Add(pieces[a.piece].Pad);
            }
            for (bool more = true; more;)
            {
                more = false;
                for (int v = 0; v < nodes.Count; v++)
                    foreach (var from in at[v])
                        for (int side = 0; side < 2; side++)
                            if (Walled(from, side) && Drop(from, side, v) > EdgeRule.RockShowM)
                                foreach (var to in at[v])
                                    if (to != from) more |= Hold(PadSide.Of(from.Plot, side), to, v);
            }
            Workers.For(0, pieces.Count, i => { if (pieces[i].Want) Refit(ref pieces[i].Pad); });
            Workers.For(0, nodes.Count, i => { if (nodes[i].Landing) Refit(ref nodes[i].Pad); });

            static bool Walled(BenchPad pad, int side) => ((pad.Edits[0].PadFills | pad.Hold) & 1 << side) != 0;

            bool Hold(PadSide wall, BenchPad pad, int v)
            {
                bool held = false;
                for (int side = 0; side < 2; side++)
                {
                    var s = PadSide.Of(pad.Plot, side);
                    if (s.Ox * wall.Ox + s.Oz * wall.Oz < HoldAlong || Walled(pad, side) || Drop(pad, side, v) <= EdgeRule.RockShowM) continue;
                    pad.Hold |= 1 << side;
                    held = true;
                }
                return held;
            }

            float Drop(BenchPad pad, int side, int v)
            {
                if (known.TryGetValue((pad, side, v), out float most)) return most;
                var s = PadSide.Of(pad.Plot, side);
                bool far = (nodes[v].X - s.Cx) * s.Tx + (nodes[v].Z - s.Cz) * s.Tz > 0f;
                float mid = 0.5f * (s.Lo + s.Hi), lo = far ? mid : s.Lo, hi = far ? s.Hi : mid;
                int n = Math.Max(1, (int)Math.Ceiling((hi - lo) / EdgeStepM));
                for (int k = 0; k <= n; k++)
                {
                    float t = lo + (hi - lo) * k / n, x = s.X(s.Reach + PadProbeM, t), z = s.Z(s.Reach + PadProbeM, t);
                    most = Math.Max(most, s.Top(pad.Plot, x, z) - GroundAt(x, z));
                }
                return known[(pad, side, v)] = most;
            }

            void Refit(ref BenchPad pad)
            {
                if (pad.Hold == 0) return;
                BenchPad held = null;
                Fit(segs, pad.Plot, ref held, near, BenchBank, pad.Hold);
                if (held.Why == null) pad = held;
            }
        }

        static void LetGo(List<BenchPiece> pieces, List<BenchNode> nodes)
        {
            foreach (var p in pieces) if (p.Pad != null && p.Pad.Hold != 0) p.Pad = null;
            foreach (var v in nodes) if (v.Pad != null && v.Pad.Hold != 0) v.Pad = null;
        }

        static List<WallLine> HeldRuns(List<WallLine> runs)
        {
            var ends = new Dictionary<(int, int), List<WallLine>>();
            var next = new Stack<WallLine>();
            var kept = new HashSet<WallLine>();
            foreach (var r in runs)
            {
                if (!r.Low) { kept.Add(r); next.Push(r); continue; }
                foreach (var at in new[] { (WallBin(r.X0), WallBin(r.Z0)), (WallBin(r.X1), WallBin(r.Z1)) })
                {
                    if (!ends.TryGetValue(at, out var l)) ends[at] = l = new List<WallLine>();
                    l.Add(r);
                }
            }
            while (next.Count > 0)
            {
                var r = next.Pop();
                Reach(r.X0, r.Y0, r.Z0, false, Way(r), r.Pad, r.Style);
                Reach(r.X1, r.Y1, r.Z1, true, Way(r), r.Pad, r.Style);
            }
            return runs.FindAll(kept.Contains);

            void Reach(float x, float y, float z, bool far, (float x, float z) way, int pad, int style)
            {
                for (int bz = WallBin(z) - 1; bz <= WallBin(z) + 1; bz++)
                    for (int bx = WallBin(x) - 1; bx <= WallBin(x) + 1; bx++)
                    {
                        if (!ends.TryGetValue((bx, bz), out var l)) continue;
                        foreach (var o in l)
                        {
                            float dx = (far ? o.X0 : o.X1) - x, dy = (far ? o.Y0 : o.Y1) - y, dz = (far ? o.Z0 : o.Z1) - z;
                            var on = Way(o);
                            if (dx * dx + dz * dz > WallMeetM * WallMeetM || Math.Abs(dy) > EdgeRule.WorkM || on.x * way.x + on.z * way.z < HoldAlong && o.Pad != pad || !kept.Add(o)) continue;
                            if (!o.S.Fill) o.Style = style;
                            next.Push(o);
                        }
                    }
            }
        }
    }
}
