using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class TownStreets
    {
        sealed partial class Site
        {
            const int Loop = -2;

            readonly List<float> walk = new List<float>();

            public void Rings(float[] levels)
            {
                if (!live || levels == null) return;
                var filled = new List<bool>();
                foreach (float level in levels)
                {
                    cross.Clear(); filled.Clear();
                    for (int s = 0; s < mains; s++)
                    {
                        int a = starts[s], b = End(s) - 1;
                        float inner = joinV[s] < 0 ? 0f : Val(t0, pass, pts[2 * b], pts[2 * b + 1]);
                        if (!(inner < level)) continue;
                        for (int v = b - 1; v >= a; v--)
                        {
                            if (!(Val(t0, pass, pts[2 * v], pts[2 * v + 1]) >= level)) continue;
                            cross.Add(v); filled.Add(false);
                            break;
                        }
                    }
                    for (int k = 0; k < cross.Count; k++) Arc(level, k, 1f, filled);
                    for (int k = 0; k < cross.Count; k++)
                        if (!filled[k]) Arc(level, k, -1f, filled);
                }
            }

            bool March(float[] f, bool[] open, float level, float sense, ref float x, ref float z, ref float hx, ref float hz)
            {
                if (!Gradient(f, open, x, z, out float dx, out float dz, out _)) return false;
                float g = (float)Math.Sqrt(dx * dx + dz * dz);
                if (g < 1e-4f) return false;
                hx = -dz / g * sense; hz = dx / g * sense;
                float nx = x + hx * StepM, nz = z + hz * StepM;
                if (Gradient(f, open, nx, nz, out float ux, out float uz, out float nv))
                {
                    float g2 = ux * ux + uz * uz;
                    if (g2 > 1e-8f)
                    {
                        float pull = (level - nv) / g2, sx = ux * pull, sz = uz * pull, sl = (float)Math.Sqrt(sx * sx + sz * sz);
                        if (sl > 1f) { sx /= sl; sz /= sl; }
                        nx += sx; nz += sz;
                    }
                }
                int c = CellAt(nx, nz);
                if (c < 0 || kind[c] != TownStreetPlan.Land || !pass[c] || bare != null && bare(nx, nz)) return false;
                x = nx; z = nz;
                return true;
            }

            void Arc(float level, int k0, float sense, List<bool> filled)
            {
                int v0 = cross[k0], joined = -1, hit = -1, step = 0;
                float x = pts[2 * v0], z = pts[2 * v0 + 1], run = 0f, hx = 0f, hz = 0f;
                bool open = false;
                leg.Clear(); leg.Add(x); leg.Add(z);
                for (; step < MaxSteps; step++)
                {
                    float px = x, pz = z;
                    if (!March(t0, pass, level, sense, ref x, ref z, ref hx, ref hz)) { open = true; break; }
                    run += (float)Math.Sqrt((x - px) * (x - px) + (z - pz) * (z - pz));
                    if (run > 6f)
                    {
                        for (int k = 0; k < cross.Count && hit < 0; k++)
                        {
                            if (k == k0 && run < 40f) continue;
                            float ax = pts[2 * cross[k]] - x, az = pts[2 * cross[k] + 1] - z;
                            if (ax * ax + az * az <= 16f && Clear(x, z, pts[2 * cross[k]], pts[2 * cross[k] + 1])) hit = k;
                        }
                        joined = hit >= 0 ? cross[hit] : Nearest(x, z, SnapM, -1);
                        if (joined == v0 && run < 40f) joined = -1;
                        if (joined >= 0)
                        {
                            leg.Add(pts[2 * joined]); leg.Add(pts[2 * joined + 1]);
                            break;
                        }
                    }
                    leg.Add(x); leg.Add(z);
                }
                if (step >= MaxSteps)
                {
                    Fallbacks.Add(Fallbacks.StreetTries);
                    return;
                }
                int from = 0;
                Unloop(leg, ref from);
                int met = Stop(leg, 0, 1, -1);
                if (met >= 0)
                {
                    joined = met;
                    hit = cross.IndexOf(met);
                    open = false;
                }
                if (Length(leg) < ShortM || Steep(leg)) return;
                if (hit >= 0) filled[hit] = true;
                Commit(leg, -1, StreetClass.Ring, joined);
                if (!open) return;
                for (int m = 1; m <= 3 * (int)CellM; m++)
                {
                    int c = CellAt(x + hx * m, z + hz * m);
                    if (c < 0 || kind[c] != TownStreetPlan.Land) break;
                    stub.Add(c);
                }
            }

            void Stamp(int s, bool[] into, int q)
            {
                int last = End(s);
                for (int v = starts[s]; v < last; v++)
                {
                    float x = pts[2 * v], z = pts[2 * v + 1], dx = 0f, dz = 0f;
                    int parts = 1;
                    if (v + 1 < last)
                    {
                        dx = pts[2 * v + 2] - x; dz = pts[2 * v + 3] - z;
                        parts = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(dx * dx + dz * dz)));
                    }
                    for (int k = 0; k < parts; k++)
                    {
                        int c = CellAt(x + dx * k / parts, z + dz * k / parts);
                        if (c >= 0 && (q < 0 || quarter[c] == q)) into[c] = true;
                    }
                }
            }

            public void Quarters()
            {
                if (!live) return;
                for (int s = 0; s < starts.Count; s++) Stamp(s, mask, -1);
                foreach (int c in stub) mask[c] = true;
                var sizes = new List<int>();
                for (int c = 0; c < n; c++)
                {
                    if (quarter[c] != -1 || !extent[c] || kind[c] != TownStreetPlan.Land || mask[c]) continue;
                    touched.Clear(); touched.Add(c);
                    quarter[c] = -2;
                    for (int i = 0; i < touched.Count; i++)
                        for (int k = 0; k < 8; k += 2)
                        {
                            int nb = touched[i] + ring[k];
                            if (quarter[nb] != -1 || !extent[nb] || kind[nb] != TownStreetPlan.Land || mask[nb]) continue;
                            quarter[nb] = -2; touched.Add(nb);
                        }
                    short id = -3;
                    if (touched.Count >= QuarterSliver)
                    {
                        id = (short)sizes.Count;
                        sizes.Add(touched.Count);
                    }
                    foreach (int at in touched) quarter[at] = id;
                }
                int found = sizes.Count;
                var keep = new short[found];
                Fallbacks.Add(Fallbacks.TownQuarters, Math.Max(0, found - MaxQuarters));
                if (found > MaxQuarters)
                {
                    var order = new int[found];
                    for (int i = 0; i < found; i++) { order[i] = i; keep[i] = -1; }
                    Array.Sort(order, (p, q) => sizes[p] != sizes[q] ? sizes[q].CompareTo(sizes[p]) : p.CompareTo(q));
                    for (int i = 0; i < MaxQuarters; i++) keep[order[i]] = 0;
                }
                short ordinal = 0;
                for (int i = 0; i < found; i++) keep[i] = keep[i] < 0 ? (short)-1 : ordinal++;
                quarters = ordinal;
                for (int c = 0; c < n; c++) quarter[c] = quarter[c] < 0 ? (short)-1 : keep[quarter[c]];
                touched.Clear();
            }

            public void Blocks(int reroll)
            {
                if (quarters == 0) return;
                depth = new float[quarters];
                var first = new int[quarters + 1];
                for (int c = 0; c < n; c++)
                    if (quarter[c] >= 0) first[quarter[c] + 1]++;
                for (int q = 0; q < quarters; q++) first[q + 1] += first[q];
                var cells = new int[first[quarters]];
                var fill = new int[quarters];
                for (int c = 0; c < n; c++)
                    if (quarter[c] >= 0) cells[first[quarter[c]] + fill[quarter[c]]++] = c;
                bytes += 4L * cells.Length;
                Array.Clear(seen, 0, n);
                for (int q = 0; q < quarters; q++)
                {
                    ulong qkey = Rng.Mix(quarterKey ^ ((ulong)(q + 1) * 0x9E3779B97F4A7C15UL));
                    if (q == reroll) qkey = Rng.Mix(qkey);
                    var draw = new Rng(qkey);
                    depth[q] = draw.Range(DepthLoM, DepthHiM);
                    Carve(q, cells, first[q], first[q + 1], draw.Range(LongLoM, LongHiM), qkey);
                }
            }

            bool Divide(int q, int p, bool across)
            {
                int before = starts.Count;
                if (!(across ? Across(q, p) : Cut(q, p))) return false;
                cut[p] = true;
                for (int s = before; s < starts.Count; s++)
                {
                    Stamp(s, cut, q);
                    for (int v = starts[s]; v < End(s); v++) Sow(d, ddx, ddz, inq, true, v, 0f);
                }
                Relax(d, ddx, ddz, inq, true, Inf, null);
                return true;
            }

            float Far(int from, out int far)
            {
                e[from] = 0f; ex[from] = 0f; ez[from] = 0f;
                heap.Push(0f, from);
                Relax(e, ex, ez, seen, true, Inf, null);
                far = from;
                float best = 0f;
                foreach (int c in part)
                    if (e[c] > best && !float.IsPositiveInfinity(e[c])) { best = e[c]; far = c; }
                return best;
            }

            int Middle(float longM, float at)
            {
                foreach (int c in part) seen[c] = true;
                Far(part[0], out int end);
                foreach (int c in part) e[c] = Inf;
                float len = Far(end, out _), deep = 0f;
                int p = -1;
                if (len + CellM > longM)
                    foreach (int c in part)
                    {
                        if (Math.Abs(e[c] - at * len) > CellM || !(d[c] > deep)) continue;
                        deep = d[c]; p = c;
                    }
                foreach (int c in part) { e[c] = Inf; seen[c] = false; }
                return p;
            }

            void Carve(int q, int[] cells, int a, int b, float longM, ulong qkey)
            {
                float cap = depth[q];
                int cutCap = MinCuts + (b - a) / CutCells;
                for (int k = a; k < b; k++)
                {
                    int c = cells[k], ci = c % side, cj = c / side;
                    float x = Px(c), z = Pz(c), bd = Inf, bx = 0f, bz = 0f;
                    inq[c] = true;
                    d[c] = Inf;
                    for (int j = cj - 1; j <= cj + 1; j++)
                        for (int i = ci - 1; i <= ci + 1; i++)
                            for (int v = head[j * side + i]; v >= 0; v = next[v])
                            {
                                if (pown[v] != -1 && pown[v] != q) continue;
                                float dx = pts[2 * v] - x, dz = pts[2 * v + 1] - z, dd = dx * dx + dz * dz;
                                if (dd < bd) { bd = dd; bx = dx; bz = dz; }
                            }
                    if (float.IsPositiveInfinity(bd)) continue;
                    float len = (float)Math.Sqrt(bd);
                    d[c] = len;
                    if (len > 1e-4f) { ddx[c] = bx / len; ddz[c] = bz / len; }
                    heap.Push(len, c);
                }
                Relax(d, ddx, ddz, inq, true, Inf, null);
                for (int k = a; k < b; k++)
                    if (float.IsPositiveInfinity(d[cells[k]])) dropped[cells[k]] = true;
                int cuts = 0;
                while (true)
                {
                    int p = -1;
                    float deep = cap;
                    for (int k = a; k < b; k++)
                    {
                        int c = cells[k];
                        if (!build[c] || cut[c] || dropped[c] || !(Deep(c) > deep)) continue;
                        deep = Deep(c); p = c;
                    }
                    if (p < 0) break;
                    if (cuts >= cutCap)
                    {
                        Fallbacks.Add(Fallbacks.QuarterStreets);
                        for (int k = a; k < b; k++)
                            if (Deep(cells[k]) > cap) dropped[cells[k]] = true;
                        break;
                    }
                    if (!Divide(q, p, false))
                    {
                        Fallbacks.Add(Fallbacks.StreetTries);
                        float x = Px(p), z = Pz(p);
                        for (int k = a; k < b; k++)
                        {
                            int c = cells[k];
                            float dx = Px(c) - x, dz = Pz(c) - z;
                            if (Deep(c) > cap && dx * dx + dz * dz <= cap * cap) dropped[c] = true;
                        }
                        continue;
                    }
                    cuts++;
                }
                short label = 0;
                int cutFrom = -1, cutSize = 0, stale = 0;
                for (int k = a; k < b; k++)
                {
                    int c = cells[k];
                    if (block[c] != -1 || !build[c] || cut[c] || dropped[c]) continue;
                    part.Clear(); part.Add(c);
                    block[c] = -2;
                    for (int i = 0; i < part.Count; i++)
                        for (int dir = 0; dir < 8; dir += 2)
                        {
                            int nb = part[i] + ring[dir];
                            if (!inq[nb] || block[nb] != -1 || !build[nb] || cut[nb] || dropped[nb]) continue;
                            block[nb] = -2; part.Add(nb);
                        }
                    int p = part.Count * CellM > longM ? Middle(longM, new Rng(Rng.Mix(qkey ^ ((ulong)(cuts + 1) * 0xC2B2AE3D27D4EB4FUL))).Range(0.4f, 0.6f)) : -1;
                    if (p >= 0)
                    {
                        stale = c == cutFrom && part.Count * 4 > cutSize * 3 ? stale + 1 : 0;
                        if (cuts >= cutCap) Fallbacks.Add(Fallbacks.QuarterStreets);
                        else if (stale >= MaxStale || !Divide(q, p, true)) Fallbacks.Add(Fallbacks.StreetTries);
                        else
                        {
                            cuts++;
                            cutFrom = c; cutSize = part.Count;
                            foreach (int at in part) block[at] = -1;
                            k--;
                            continue;
                        }
                    }
                    short id = part.Count >= BlockSliver ? label++ : (short)-3;
                    foreach (int at in part) block[at] = id;
                }
                for (int k = a; k < b; k++)
                {
                    int c = cells[k];
                    if (block[c] == -3) block[c] = -1;
                    inq[c] = false;
                }
                part.Clear();
            }

            bool Hill(int c) => c >= 0 && gx[c] * gx[c] + gz[c] * gz[c] > ObjectField.RoadGrade * ObjectField.RoadGrade;

            float Level(int c) => c < 0 ? 1f : LevelShare(gx[c] * gx[c] + gz[c] * gz[c]);

            float Deep(int c) => d[c] * Level(c);

            bool Cut(int q, int p)
            {
                float g2 = gx[p] * gx[p] + gz[p] * gz[p];
                if (g2 > GentleGrade * GentleGrade && Along(q, p)) return true;
                return Across(q, p);
            }

            bool Across(int q, int p)
            {
                float px = Px(p), pz = Pz(p);
                if (Trace(d, ddx, ddz, inq, true, px, pz, q, SnapM, float.NaN, float.NaN, out int j1) != Snapped) return false;
                leg.Clear();
                for (int k = path.Count - 2; k >= 0; k -= 2) { leg.Add(path[k]); leg.Add(path[k + 1]); }
                int at = leg.Count / 2 - 1;
                float ax = leg[0] - px, az = leg[1] - pz, al = (float)Math.Sqrt(ax * ax + az * az);
                if (al < 1e-3f) return false;
                ax /= al; az /= al;
                touched.Clear();
                if (!Hill(p)) Beyond(q, p, px, pz, ax, az);
                Smooth(leg, q, at);
                Unloop(leg, ref at);
                Stop(leg, at, 1, q);
                int had = leg.Count, met = Stop(leg, at, -1, q);
                if (met >= 0) { j1 = met; at -= (had - leg.Count) / 2; }
                if (Steep(leg))
                {
                    if (leg.Count == 2 * at + 2) return false;
                    leg.RemoveRange(2 * at + 2, leg.Count - 2 * at - 2);
                    if (Steep(leg)) return false;
                }
                Commit(leg, (short)q, StreetClass.Cross, j1);
                return true;
            }

            void Beyond(int q, int p, float px, float pz, float ax, float az)
            {
                touched.Add(p);
                e[p] = 0f; ex[p] = 0f; ez[p] = 0f;
                heap.Push(0f, p);
                See(e, ex, ez, inq, p, d[p] + 2f * JoinM, touched);
                Relax(e, ex, ez, inq, true, 4f * d[p] + 40f, touched);
                int best = -1, far = -1;
                float bs = Inf;
                foreach (int c in touched)
                {
                    if (!(d[c] <= 6f) || float.IsPositiveInfinity(e[c])) continue;
                    int v = Nearest(Px(c), Pz(c), JoinM, q);
                    if (v < 0) continue;
                    float dx = pts[2 * v] - px, dz = pts[2 * v + 1] - pz, len = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (len < 1e-3f) continue;
                    float cos = (dx * ax + dz * az) / len;
                    if (cos >= -0.1f) continue;
                    float rx = Px(c) - px, rz = Pz(c) - pz, jx = pts[2 * v] - Px(c), jz = pts[2 * v + 1] - Pz(c);
                    float reach = e[c] <= (float)Math.Sqrt(rx * rx + rz * rz) + Eps ? len : e[c] + (float)Math.Sqrt(jx * jx + jz * jz);
                    float score = reach / Math.Max(0.25f, -cos);
                    if (score < bs || (score == bs && (v < far || (v == far && c < best)))) { bs = score; best = c; far = v; }
                }
                if (far >= 0)
                {
                    float vx = pts[2 * far], vz = pts[2 * far + 1], ux = px - vx, uz = pz - vz, ul = (float)Math.Sqrt(ux * ux + uz * uz);
                    float sx = Px(best), sz = Pz(best);
                    for (float m = 1f; m <= JoinM && m < ul; m += 1f)
                    {
                        float wx = vx + ux / ul * m, wz = vz + uz / ul * m;
                        int c = CellAt(wx, wz);
                        if (c < 0 || !Good(e, inq, c) || !Clear(wx, wz, vx, vz)) continue;
                        sx = wx; sz = wz;
                        break;
                    }
                    if (Trace(e, ex, ez, inq, true, sx, sz, q, 0f, px, pz, out _) == Reached)
                    {
                        path.Insert(0, vz); path.Insert(0, vx);
                        for (int k = path.Count - 4; k >= 0; k -= 2)
                        {
                            leg.Add(path[k]); leg.Add(path[k + 1]);
                        }
                    }
                }
                foreach (int c in touched) e[c] = Inf;
                touched.Clear();
            }

            int Crossed(float ax, float az, float bx, float bz, int q)
            {
                const float Reach = 2f * StepM * 1.25f, Touch = -1e-3f;
                float mx = 0.5f * (ax + bx), mz = 0.5f * (az + bz), r = 0.5f * (float)Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az)) + Reach, first = Inf;
                int best = -1;
                for (int j = Math.Max(0, (int)((mz - r - oz) / CellM)); j <= Math.Min(side - 1, (int)((mz + r - oz) / CellM)); j++)
                    for (int i = Math.Max(0, (int)((mx - r - ox) / CellM)); i <= Math.Min(side - 1, (int)((mx + r - ox) / CellM)); i++)
                        for (int v = head[j * side + i]; v >= 0; v = next[v])
                        {
                            if (v == 0 || starts.BinarySearch(v) >= 0 || (pown[v] != -1 && pown[v] != q)) continue;
                            float x0 = pts[2 * v - 2], z0 = pts[2 * v - 1], x1 = pts[2 * v], z1 = pts[2 * v + 1];
                            if ((ax == x0 && az == z0) || (ax == x1 && az == z1) || (bx == x0 && bz == z0) || (bx == x1 && bz == z1)) continue;
                            if (!ObjectField.LegsCross(ax, az, bx, bz, x0, z0, x1, z1, out float x, out float z, Touch)) continue;
                            float far = (x - ax) * (x - ax) + (z - az) * (z - az);
                            if (!(far < first)) continue;
                            first = far;
                            best = (x - x0) * (x - x0) + (z - z0) * (z - z0) < (x - x1) * (x - x1) + (z - z1) * (z - z1) ? v - 1 : v;
                        }
                return best;
            }

            static void Unloop(List<float> p, ref int at)
            {
                for (int i = 0; i + 2 < p.Count / 2; i++)
                    for (int j = p.Count / 2 - 1; j > i + 1; j--)
                    {
                        float x = p[2 * i], z = p[2 * i + 1];
                        int from = i + 1, to = j;
                        if (p[2 * j] == x && p[2 * j + 1] == z) { }
                        else if (j + 1 < p.Count / 2 && ObjectField.LegsCross(x, z, p[2 * i + 2], p[2 * i + 3], p[2 * j], p[2 * j + 1], p[2 * j + 2], p[2 * j + 3], out x, out z))
                        {
                            p[2 * i + 2] = x; p[2 * i + 3] = z;
                            from = i + 2;
                        }
                        else continue;
                        p.RemoveRange(2 * from, 2 * (to - from + 1));
                        if (at > to) at -= to - from + 1; else if (at >= from) at = from - 1;
                        break;
                    }
            }

            int Stop(List<float> p, int from, int way, int q)
            {
                for (int i = from; i + way >= 0 && i + way < p.Count / 2; i += way)
                {
                    int to = i + way, met = -1;
                    for (int v; (v = Crossed(p[2 * i], p[2 * i + 1], p[2 * to], p[2 * to + 1], q)) >= 0 && v != met; met = v) { p[2 * to] = pts[2 * v]; p[2 * to + 1] = pts[2 * v + 1]; }
                    if (met < 0) continue;
                    if (way > 0) p.RemoveRange(2 * to + 2, p.Count - 2 * to - 2); else p.RemoveRange(0, 2 * to);
                    return met;
                }
                return -1;
            }

            void Smooth(List<float> p, int q, int at)
            {
                int m = p.Count / 2, lo = Math.Max(1, at - 5), hi = Math.Min(m - 2, at + 5);
                for (int round = 0; round < 3; round++)
                {
                    if (lo > hi) return;
                    float px = p[2 * lo - 2], pz = p[2 * lo - 1];
                    for (int i = lo; i <= hi; i++)
                    {
                        float x = p[2 * i], z = p[2 * i + 1], nx = (px + 2f * x + p[2 * i + 2]) / 4f, nz = (pz + 2f * z + p[2 * i + 3]) / 4f;
                        px = x; pz = z;
                        int c = CellAt(nx, nz);
                        if (c < 0 || quarter[c] != q) continue;
                        p[2 * i] = nx; p[2 * i + 1] = nz;
                    }
                }
            }

            bool Along(int q, int p)
            {
                float px = Px(p), pz = Pz(p);
                int ja = Level(q, px, pz, height[p], 1f), jb = -1, jl = -1;
                leg.Clear();
                for (int k = walk.Count - 2; k >= 0; k -= 2) { leg.Add(walk[k]); leg.Add(walk[k + 1]); }
                if (ja != Loop)
                {
                    jb = Level(q, px, pz, height[p], -1f);
                    for (int k = 2; k < walk.Count; k += 2) { leg.Add(walk[k]); leg.Add(walk[k + 1]); }
                }
                int from = 0;
                Unloop(leg, ref from);
                if (Length(leg) < ShortM) return false;
                bool link = ja < 0 && jb < 0;
                if (link)
                {
                    int low = 0;
                    float lv = Inf;
                    for (int k = 0; k < leg.Count; k += 2)
                    {
                        float v = Val(d, inq, leg[k], leg[k + 1]);
                        if (v < lv) { lv = v; low = k; }
                    }
                    if (Trace(d, ddx, ddz, inq, true, leg[low], leg[low + 1], q, SnapM, float.NaN, float.NaN, out jl) != Snapped) return false;
                }
                if (Steep(leg) || (link && Steep(path))) return false;
                Commit(leg, (short)q, StreetClass.Cross, ja >= 0 ? ja : Math.Max(jb, -1));
                if (link) Commit(path, (short)q, StreetClass.Cross, jl);
                return true;
            }

            int Level(int q, float x, float z, float h0, float sense)
            {
                float x0 = x, z0 = z, hx = 0f, hz = 0f, run = 0f;
                walk.Clear(); walk.Add(x); walk.Add(z);
                while (run < ContourM)
                {
                    if (run > 0f)
                    {
                        int v = Nearest(x, z, SnapM, q);
                        if (v >= 0)
                        {
                            walk.Add(pts[2 * v]); walk.Add(pts[2 * v + 1]);
                            return v;
                        }
                        if (run > 4f * StepM && (x - x0) * (x - x0) + (z - z0) * (z - z0) < StepM * StepM)
                        {
                            walk.Add(x0); walk.Add(z0);
                            return Loop;
                        }
                        if (Val(d, inq, x, z) * Level(CellAt(x, z)) < KeepOff * depth[q])
                        {
                            if (Trace(d, ddx, ddz, inq, true, x, z, q, SnapM, float.NaN, float.NaN, out int join) != Snapped) return -1;
                            for (int k = 2; k < path.Count; k += 2) { walk.Add(path[k]); walk.Add(path[k + 1]); }
                            return join;
                        }
                    }
                    if (Gradient(height, null, x, z, out float dx, out float dz, out _))
                    {
                        float g = (float)Math.Sqrt(dx * dx + dz * dz);
                        if (g >= 0.02f) { hx = -dz / g * sense; hz = dx / g * sense; }
                    }
                    if (hx == 0f && hz == 0f) return -1;
                    float nx = x + hx * StepM, nz = z + hz * StepM;
                    if (Gradient(height, null, nx, nz, out float ux, out float uz, out float nv))
                    {
                        float g2 = ux * ux + uz * uz;
                        if (g2 > 4e-4f)
                        {
                            float pull = (h0 - nv) / g2, sx = ux * pull, sz = uz * pull, sl = (float)Math.Sqrt(sx * sx + sz * sz);
                            if (sl > 0.7f) { sx *= 0.7f / sl; sz *= 0.7f / sl; }
                            nx += sx; nz += sz;
                        }
                    }
                    int c = CellAt(nx, nz);
                    if (c < 0 || !inq[c])
                    {
                        int v = Nearest(x, z, JoinM, q);
                        if (v < 0) return -1;
                        walk.Add(pts[2 * v]); walk.Add(pts[2 * v + 1]);
                        return v;
                    }
                    run += (float)Math.Sqrt((nx - x) * (nx - x) + (nz - z) * (nz - z));
                    x = nx; z = nz;
                    walk.Add(x); walk.Add(z);
                }
                Fallbacks.Add(Fallbacks.StreetTries);
                return -1;
            }

            public TownStreetPlan Finish()
            {
                var from = new int[starts.Count + 1];
                starts.CopyTo(from);
                from[starts.Count] = pts.Count / 2;
                var plan = new TownStreetPlan
                {
                    X = cx, Z = cz, OriginX = ox, OriginZ = oz, CellM = CellM, WantedM2 = wanted, BuiltM2 = built, ReachedM2 = reached, FlatM2 = flat, Side = side, Quarters = quarters,
                    Height = height, Cost = cost, Reach = t0, Kind = kind, Plot = plot, Extent = extent, Quarter = quarter, Block = block, QuarterDepth = depth,
                    Points = pts.ToArray(), SegClass = cls.ToArray(), StreetQuarter = owner.ToArray(), StreetStart = from
                };
                Prune(plan);
                Classify(plan, detail);
                Trim(plan);
                Graph(plan, null);
                plan.RasterBytes = bytes;
                return plan;
            }
        }
    }
}
