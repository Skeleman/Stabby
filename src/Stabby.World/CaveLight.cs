using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static class CaveLight
    {
        public const float Unlit = 1e6f, SkyFall = 0.7f;

        public static bool Lit(in FeatureEdit e) => e.CaveCarve || e.VaultCarve;

        public static float Fall(in FeatureEdit e) => SkyFall * (e.VaultCarve ? e.R + e.H / Features.CaveHollow : e.R);

        public static float[] Distances(FeatureEdit[] edits, CaveGraph[] caves, ObjectLibrary lib, ObjectInstance[] found)
        {
            var keys = new Dictionary<long, int>();
            var ends = new int[2 * edits.Length];
            var vaults = new List<int>();
            for (int i = 0; i < edits.Length; i++)
            {
                var e = edits[i];
                if (e.VaultCarve) vaults.Add(i);
                if (!e.CaveCarve) { ends[2 * i] = ends[2 * i + 1] = -1; continue; }
                ends[2 * i] = Node(keys, e.Ax, e.Az);
                ends[2 * i + 1] = Node(keys, e.Bx, e.Bz);
            }
            int n = keys.Count + 2 * vaults.Count;
            for (int k = 0; k < vaults.Count; k++)
            {
                ends[2 * vaults[k]] = keys.Count + 2 * k;
                ends[2 * vaults[k] + 1] = keys.Count + 2 * k + 1;
            }
            var links = new List<KeyValuePair<int, float>>[n];
            for (int k = 0; k < n; k++) links[k] = new List<KeyValuePair<int, float>>();
            for (int i = 0; i < edits.Length; i++)
            {
                int a = ends[2 * i], b = ends[2 * i + 1];
                if (a < 0 || a == b) continue;
                var e = edits[i];
                float dx = e.Bx - e.Ax, dy = e.By - e.Ay, dz = e.Bz - e.Az, len = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                links[a].Add(new KeyValuePair<int, float>(b, len));
                links[b].Add(new KeyValuePair<int, float>(a, len));
            }
            var dist = new float[n];
            for (int k = 0; k < n; k++) dist[k] = Unlit;
            var open = new SortedSet<(float, int)>();
            if (caves != null)
                foreach (var g in caves)
                    if (!DungeonLinks.IsLink(g))
                        foreach (var node in g.Nodes)
                            if (node.Entrance && keys.TryGetValue(Key(node.X, node.Z), out int s) && dist[s] > 0)
                            {
                                dist[s] = 0;
                                open.Add((0f, s));
                            }
            if (vaults.Count > 0) Join(edits, vaults.ToArray(), ends, keys, caves, lib, found, links, dist, open);
            while (open.Count > 0)
            {
                var top = open.Min;
                open.Remove(top);
                int u = top.Item2;
                foreach (var l in links[u])
                {
                    float d = dist[u] + l.Value;
                    if (d >= dist[l.Key]) continue;
                    if (dist[l.Key] < Unlit) open.Remove((dist[l.Key], l.Key));
                    dist[l.Key] = d;
                    open.Add((d, l.Key));
                }
            }
            var result = new float[2 * edits.Length];
            for (int i = 0; i < edits.Length; i++)
            {
                if (ends[2 * i] < 0) continue;
                result[2 * i] = dist[ends[2 * i]];
                result[2 * i + 1] = dist[ends[2 * i + 1]];
            }
            return result;
        }

        static void Join(FeatureEdit[] edits, int[] ids, int[] ends, Dictionary<long, int> keys, CaveGraph[] caves, ObjectLibrary lib, ObjectInstance[] found, List<KeyValuePair<int, float>>[] links, float[] dist, SortedSet<(float, int)> open)
        {
            var lows = new float[ids.Length];
            float span = 0f;
            for (int k = 0; k < ids.Length; k++)
            {
                ref var e = ref edits[ids[k]];
                lows[k] = e.MinX;
                span = Math.Max(span, e.MaxX - e.MinX);
            }
            Array.Sort(lows, ids);
            for (int a = 0; a < ids.Length; a++)
            {
                ref var e = ref edits[ids[a]];
                float top = e.MaxX;
                for (int b = a + 1; b < ids.Length && lows[b] <= top; b++)
                {
                    ref var f = ref edits[ids[b]];
                    if (!Touch(ref e, ref f)) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int p = ends[2 * ids[a] + (k & 1)], q = ends[2 * ids[b] + (k >> 1)];
                        float len = k < 2 ? Away(ref e, k & 1, f.Ax, f.Ay, f.Az) : Away(ref e, k & 1, f.Bx, f.By, f.Bz);
                        links[p].Add(new KeyValuePair<int, float>(q, len));
                        links[q].Add(new KeyValuePair<int, float>(p, len));
                    }
                }
            }
            if (found != null)
                foreach (var o in found)
                {
                    if (!ObjectField.IsDungeon(lib, o)) continue;
                    ObjectField.EntranceOf(o, out float x, out float y, out float z);
                    int v = Holds(edits, ids, lows, span, x, y, z);
                    if (v < 0) continue;
                    int s = ends[2 * v + (Away(ref edits[v], 0, x, y, z) <= Away(ref edits[v], 1, x, y, z) ? 0 : 1)];
                    dist[s] = 0;
                    open.Add((0f, s));
                }
            if (caves == null) return;
            foreach (var g in caves)
            {
                if (!DungeonLinks.IsLink(g)) continue;
                foreach (var node in g.Nodes)
                {
                    if (!node.Entrance || !keys.TryGetValue(Key(node.X, node.Z), out int s)) continue;
                    int v = Holds(edits, ids, lows, span, node.X - DungeonLinks.AheadM * node.Hx, node.Y, node.Z - DungeonLinks.AheadM * node.Hz);
                    if (v < 0) continue;
                    for (int side = 0; side < 2; side++) links[s].Add(new KeyValuePair<int, float>(ends[2 * v + side], Away(ref edits[v], side, node.X, node.Y, node.Z)));
                }
            }
        }

        static float Away(ref FeatureEdit e, int side, float x, float y, float z)
        {
            float dx = (side == 0 ? e.Ax : e.Bx) - x, dy = (side == 0 ? e.Ay : e.By) - y, dz = (side == 0 ? e.Az : e.Bz) - z;
            return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        static void Frame(ref FeatureEdit e, out float x, out float z, out float ux, out float uz, out float along, out float across)
        {
            float ex = e.Bx - e.Ax, ez = e.Bz - e.Az, len = (float)Math.Sqrt(ex * ex + ez * ez);
            x = 0.5f * (e.Ax + e.Bx);
            z = 0.5f * (e.Az + e.Bz);
            ux = len > 0 ? ex / len : 1f;
            uz = len > 0 ? ez / len : 0f;
            along = 0.5f * len + e.HoleR;
            across = e.W + e.HoleR;
        }

        static bool Touch(ref FeatureEdit e, ref FeatureEdit f)
        {
            if (Math.Abs(0.5f * (e.Ay + e.By) - 0.5f * (f.Ay + f.By)) >= e.H + e.HoleR + f.H + f.HoleR) return false;
            Frame(ref e, out float ex, out float ez, out float eux, out float euz, out float ea, out float eb);
            Frame(ref f, out float fx, out float fz, out float fux, out float fuz, out float fa, out float fb);
            float dx = fx - ex, dz = fz - ez, c = Math.Abs(eux * fux + euz * fuz), s = Math.Abs(eux * fuz - euz * fux);
            return Math.Abs(dx * eux + dz * euz) < ea + fa * c + fb * s && Math.Abs(dz * eux - dx * euz) < eb + fa * s + fb * c
                && Math.Abs(dx * fux + dz * fuz) < fa + ea * c + eb * s && Math.Abs(dz * fux - dx * fuz) < fb + ea * s + eb * c;
        }

        static int Holds(FeatureEdit[] edits, int[] ids, float[] lows, float span, float x, float y, float z)
        {
            int at = Array.BinarySearch(lows, x), best = -1;
            if (at < 0) at = ~at - 1;
            while (at + 1 < lows.Length && lows[at + 1] <= x) at++;
            float gap = float.MaxValue;
            for (int k = at; k >= 0 && lows[k] >= x - span; k--)
            {
                ref var e = ref edits[ids[k]];
                float d = e.SlabGap(x, y, z);
                if (d >= e.R || d >= gap) continue;
                gap = d;
                best = ids[k];
            }
            return best;
        }

        static long Key(float x, float z) => ((long)Math.Round(x * 16f) << 32) ^ (uint)(int)Math.Round(z * 16f);

        static int Node(Dictionary<long, int> keys, float x, float z)
        {
            long k = Key(x, z);
            if (!keys.TryGetValue(k, out int i)) keys[k] = i = keys.Count;
            return i;
        }
    }
}
