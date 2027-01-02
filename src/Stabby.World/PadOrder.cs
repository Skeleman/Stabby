using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        const float RimInM = 0.02f;
        const int OrderNear = 0, OrderEased = 1, OrderNeeded = 2, OrderLevel = 3, OrderHeld = 4;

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
            var turns = new List<(int first, int then, int need)>[count];
            Workers.For(0, count, i =>
            {
                var e = laid[2 * i];
                var seen = new HashSet<int>();
                foreach (int j in new BinIds(start, items, cells, e.MinX, e.MinZ, e.MaxX, e.MaxZ))
                {
                    if (j <= i || !seen.Add(j)) continue;
                    var f = laid[2 * j];
                    if (e.MinX > f.MaxX || f.MinX > e.MaxX || e.MinZ > f.MaxZ || f.MinZ > e.MaxZ) continue;
                    int need = OrderHeld;
                    bool turned = false;
                    if (j >= settled && !InOneRow(e, f) && !Overlap(e, f) && !Overlap(f, e))
                    {
                        int back = Spoils(f, e);
                        need = Spoils(e, f);
                        turned = back > need || back == need && need == OrderNeeded && Above(e, f);
                        need = Math.Max(back, need);
                    }
                    (turns[i] ??= new List<(int, int, int)>()).Add(turned ? (j, i, need) : (i, j, need));
                }
            });
            var ranks = new PadRanks(count);
            for (int need = OrderHeld; need >= OrderNear; need--)
                foreach (var list in turns)
                    if (list != null)
                        foreach (var t in list)
                            if (t.need == need) ranks.Put(t.first, t.then);
            var result = new FeatureEdit[laid.Length];
            for (int i = 0; i < count; i++) (result[2 * ranks.At[i]], result[2 * ranks.At[i] + 1]) = (laid[2 * i], laid[2 * i + 1]);
            return result;
        }

        sealed class PadRanks
        {
            public readonly int[] At;
            readonly List<int>[] next, prior;
            readonly bool[] seen;
            readonly List<int> early = new List<int>(), late = new List<int>();

            public PadRanks(int count)
            {
                (At, next, prior, seen) = (new int[count], new List<int>[count], new List<int>[count], new bool[count]);
                for (int i = 0; i < count; i++) At[i] = i;
            }

            public void Put(int first, int then)
            {
                if (At[first] > At[then])
                {
                    Gather(next, then, late, At[then], At[first]);
                    bool loops = seen[first];
                    if (!loops) Gather(prior, first, early, At[then], At[first]);
                    else early.Clear();
                    foreach (int i in late) seen[i] = false;
                    foreach (int i in early) seen[i] = false;
                    if (loops) return;
                    early.Sort((a, b) => At[a].CompareTo(At[b]));
                    late.Sort((a, b) => At[a].CompareTo(At[b]));
                    early.AddRange(late);
                    var places = early.ConvertAll(i => At[i]);
                    places.Sort();
                    for (int k = 0; k < places.Count; k++) At[early[k]] = places[k];
                }
                (next[first] ??= new List<int>()).Add(then);
                (prior[then] ??= new List<int>()).Add(first);
            }

            void Gather(List<int>[] links, int from, List<int> into, int low, int high)
            {
                into.Clear();
                into.Add(from);
                seen[from] = true;
                for (int k = 0; k < into.Count; k++)
                    if (links[into[k]] is { } list)
                        foreach (int i in list)
                            if (!seen[i] && At[i] >= low && At[i] <= high)
                            {
                                seen[i] = true;
                                into.Add(i);
                            }
            }
        }

        static bool Overlap(in FeatureEdit e, in FeatureEdit f)
        {
            foreach (var (x, z, _, _) in Rim(e, Math.Min(Walk.Radius, 0.5f * e.W))) if (f.PadGap(x, z, out _) <= 0f) return true;
            return false;
        }

        static bool Above(in FeatureEdit e, in FeatureEdit f)
        {
            e.PadGap(0.5f * (f.Ax + f.Bx), 0.5f * (f.Az + f.Bz), out float top);
            f.PadGap(0.5f * (e.Ax + e.Bx), 0.5f * (e.Az + e.Bz), out float other);
            return top > other;
        }

        static int Spoils(FeatureEdit later, in FeatureEdit e)
        {
            var fill = later;
            fill.Kind = FeatureEdit.Add;
            float most = e.PadRoad ? EdgeRule.TinyM : WorldChecks.PadFlatM;
            int need = OrderNear;
            foreach (var (x, z, top, read) in Rim(e, RimInM))
            {
                float off = Math.Abs(fill.Lay(x, z, later.CutTo(x, z, top)) - top);
                need = Math.Max(need, off <= FeatureEdit.PadEdgeM ? OrderNear : off <= most ? OrderEased : e.PadRoad || !read ? OrderNeeded : OrderLevel);
            }
            return need;
        }

        static IEnumerable<(float x, float z, float top, bool read)> Rim(FeatureEdit e, float inM)
        {
            for (int side = 0; side < 4; side++)
            {
                var s = PadSide.Of(e, side);
                float lo = s.Lo + Math.Min(inM, 0.5f * (s.Hi - s.Lo)), hi = s.Hi - Math.Min(inM, 0.5f * (s.Hi - s.Lo)), reach = Math.Max(0f, s.Reach - inM);
                int n = Math.Max(1, (int)Math.Ceiling((hi - lo) / EdgeStepM));
                for (int k = 0; k <= n; k++)
                {
                    float t = lo + (hi - lo) * k / n, x = s.X(reach, t), z = s.Z(reach, t);
                    yield return (x, z, s.Top(e, x, z), Math.Min(Math.Min(t - lo, hi - t), Math.Abs(t - 0.5f * (lo + hi))) <= CaveBrooks.FineStepM);
                }
            }
        }
    }
}
