using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        const float RimInM = 0.02f;

        internal FeatureEdit[] LayPads(FeatureEdit[] beds, FeatureEdit[] plots)
        {
            var laid = InOrder(Features.Concat(beds, plots), beds.Length / 2);
            IndexBenches(Array.FindAll(laid, e => e.PadRoad && e.Kind == FeatureEdit.Carve));
            return laid;
        }

        public FeatureEdit[] InOrder(FeatureEdit[] laid, int settled)
        {
            int count = laid.Length / 2, cells = EditGrid.CellsAcross(worldM);
            if (count < 2) return laid;
            MetreBins.Build(count, q => new MetreBox { X0 = laid[2 * q].MinX, Z0 = laid[2 * q].MinZ, X1 = laid[2 * q].MaxX, Z1 = laid[2 * q].MaxZ }, cells, out var start, out var items);
            var turns = new List<(int first, int then, bool held)>[count];
            Workers.For(0, count, i =>
            {
                var e = laid[2 * i];
                var seen = new HashSet<int>();
                foreach (int j in new BinIds(start, items, cells, e.MinX, e.MinZ, e.MaxX, e.MaxZ))
                {
                    if (j <= i || !seen.Add(j)) continue;
                    var f = laid[2 * j];
                    if (e.MinX > f.MaxX || f.MinX > e.MaxX || e.MinZ > f.MaxZ || f.MinZ > e.MaxZ) continue;
                    bool held = j < settled || Overlap(e, f) || Overlap(f, e);
                    if (held) (turns[i] ??= new List<(int, int, bool)>()).Add((i, j, true));
                    else if (Spoils(f, e)) (turns[i] ??= new List<(int, int, bool)>()).Add(Spoils(e, f) && !Above(e, f) ? (i, j, false) : (j, i, false));
                    else if (Spoils(e, f)) (turns[i] ??= new List<(int, int, bool)>()).Add((i, j, false));
                }
            });
            var next = new List<(int then, bool held)>[count];
            int[] held = new int[count], eased = new int[count];
            foreach (var list in turns)
                if (list != null)
                    foreach (var t in list)
                    {
                        (next[t.first] ??= new List<(int, bool)>()).Add((t.then, t.held));
                        if (t.held) held[t.then]++; else eased[t.then]++;
                    }
            MinHeap ready = new MinHeap(), able = new MinHeap();
            for (int i = 0; i < count; i++) Offer(i);
            var done = new bool[count];
            var result = new FeatureEdit[laid.Length];
            for (int k = 0; k < count;)
            {
                int i = ready.Count > 0 ? ready.Pop(out _) : able.Pop(out _);
                if (done[i]) continue;
                done[i] = true;
                result[2 * k] = laid[2 * i];
                result[2 * k++ + 1] = laid[2 * i + 1];
                if (next[i] == null) continue;
                foreach (var (then, kept) in next[i])
                {
                    if (kept) held[then]--; else eased[then]--;
                    if (!done[then]) Offer(then);
                }
            }
            return result;

            void Offer(int i)
            {
                if (held[i] > 0) return;
                (eased[i] > 0 ? able : ready).Push(0f, i);
            }
        }

        static bool Overlap(in FeatureEdit e, in FeatureEdit f)
        {
            foreach (var (x, z, _) in Rim(e, Math.Min(Walk.Radius, 0.5f * e.W))) if (f.PadGap(x, z, out _) <= 0f) return true;
            return false;
        }

        static bool Above(in FeatureEdit e, in FeatureEdit f)
        {
            e.PadGap(0.5f * (f.Ax + f.Bx), 0.5f * (f.Az + f.Bz), out float top);
            f.PadGap(0.5f * (e.Ax + e.Bx), 0.5f * (e.Az + e.Bz), out float other);
            return top > other;
        }

        static bool Spoils(FeatureEdit later, in FeatureEdit e)
        {
            var fill = later;
            fill.Kind = FeatureEdit.Add;
            foreach (var (x, z, top) in Rim(e, RimInM)) if (Math.Abs(fill.Lay(x, z, later.CutTo(x, z, top)) - top) > EdgeRule.TinyM) return true;
            return false;
        }

        static IEnumerable<(float x, float z, float top)> Rim(FeatureEdit e, float inM)
        {
            for (int side = 0; side < 4; side++)
            {
                var s = PadSide.Of(e, side);
                float lo = s.Lo + Math.Min(inM, 0.5f * (s.Hi - s.Lo)), hi = s.Hi - Math.Min(inM, 0.5f * (s.Hi - s.Lo)), reach = Math.Max(0f, s.Reach - inM);
                int n = Math.Max(1, (int)Math.Ceiling((hi - lo) / EdgeStepM));
                for (int k = 0; k <= n; k++)
                {
                    float t = lo + (hi - lo) * k / n, x = s.X(reach, t), z = s.Z(reach, t);
                    yield return (x, z, s.Top(e, x, z));
                }
            }
        }
    }
}
