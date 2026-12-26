using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class TownStreets
    {
        public const float ShoreGrade = 0.35f, ShoreShare = 0.5f, ShoreBackM = 5f * CellM;

        static void Trim(TownStreetPlan p)
        {
            if (Array.IndexOf(p.Role, StreetClass.Waterside) < 0) return;
            var met = new Dictionary<long, int>();
            for (int i = 0; i < p.Points.Length / 2; i++)
            {
                long key = Weld(p.Points[2 * i], p.Points[2 * i + 1]);
                met.TryGetValue(key, out int had);
                met[key] = had + 1;
            }
            var pts = new List<float>();
            var cls = new List<StreetClass>();
            var own = new List<short>();
            var role = new List<StreetClass>();
            var from = new List<int>();
            for (int s = 0; s < p.Streets; s++)
            {
                int a = p.StreetStart[s], b = p.StreetStart[s + 1] - 1;
                float headT = 0f, tailT = 0f;
                if (p.Role[s] == StreetClass.Waterside && !(Held(p, met, ref a, ref headT, b, 1) && Held(p, met, ref b, ref tailT, a, -1))) continue;
                from.Add(pts.Count / 2); own.Add(p.StreetQuarter[s]); role.Add(p.Role[s]);
                for (int i = a; i <= b; i++)
                {
                    float t = i == a && headT > 0f ? headT : i == b && tailT > 0f ? -tailT : 0f;
                    int to = i + Math.Sign(t);
                    pts.Add(p.Points[2 * i] + (p.Points[2 * to] - p.Points[2 * i]) * Math.Abs(t)); pts.Add(p.Points[2 * i + 1] + (p.Points[2 * to + 1] - p.Points[2 * i + 1]) * Math.Abs(t));
                    cls.Add(p.SegClass[i < b || i == a ? i : i - 1]);
                }
            }
            from.Add(pts.Count / 2);
            p.Points = pts.ToArray(); p.SegClass = cls.ToArray(); p.StreetQuarter = own.ToArray(); p.Role = role.ToArray(); p.StreetStart = from.ToArray();
        }

        static bool Held(TownStreetPlan p, Dictionary<long, int> met, ref int end, ref float cut, int stop, int way)
        {
            float run = 0f;
            int first = -1;
            float firstT = 0f;
            for (int i = end; ; i += way)
            {
                if (met[Weld(p.Points[2 * i], p.Points[2 * i + 1])] > 1)
                {
                    end = i; cut = 0f;
                    return true;
                }
                if (i == stop) return false;
                int seg = way > 0 ? i : i - 1;
                float len = p.SegmentM(seg), ux = (p.Points[2 * (i + way)] - p.Points[2 * i]) / Math.Max(1e-4f, len), uz = (p.Points[2 * (i + way) + 1] - p.Points[2 * i + 1]) / Math.Max(1e-4f, len);
                int n = Math.Max(1, (int)Math.Ceiling(len / TownPlots.StepM));
                for (int k = 0; k < n; k++)
                {
                    float at = len * k / n;
                    if (p.SegClass[seg] != StreetClass.Waterside || !TownPlots.Fronts(p, p.Points[2 * i] + ux * at, p.Points[2 * i + 1] + uz * at, ux, uz)) { first = -1; run = 0f; continue; }
                    if (first < 0) { first = i; firstT = (float)k / n; }
                    run += len / n;
                    if (run < ShortM) continue;
                    end = first; cut = firstT;
                    return true;
                }
            }
        }

        sealed partial class Site
        {
            bool[] strand;

            bool Waterfront(TownWaterfront front)
            {
                if (front == null) return false;
                float roll = SideCapM + 2f * CellM, back = front.SetbackM, level = 0f;
                for (int c = 0; c < n; c++)
                {
                    mask[c] = kind[c] != TownStreetPlan.Out;
                    if (kind[c] != TownStreetPlan.Wet && kind[c] != TownStreetPlan.River) continue;
                    d[c] = 0f;
                    heap.Push(0f, c);
                }
                bool any = heap.Count > 0;
                int from = -1;
                if (any)
                {
                    Relax(d, ddx, ddz, mask, true, roll + CellM, null);
                    for (int c = 0; c < n; c++)
                    {
                        if (!mask[c] || !(d[c] >= SideCapM)) continue;
                        e[c] = Math.Max(0f, roll - d[c]);
                        heap.Push(e[c], c);
                    }
                    Relax(e, ex, ez, mask, true, roll + CellM, null);
                    float most = 0f;
                    for (float at = front.SetbackM; at <= front.SetbackM + ShoreBackM && most < ShoreShare; at += CellM)
                    {
                        float share = Share(front, roll - at, at);
                        if (share > most) { most = share; back = at; }
                    }
                    level = roll - back;
                    from = most > 0f ? Landing(front, level, back) : -1;
                }
                if (from >= 0)
                {
                    int first = starts.Count;
                    for (int way = -1; way <= 1; way += 2)
                    {
                        float left = front.ReachM;
                        for (int at = from; at >= 0 && left > 0f;) at = Along(front, level, back, way, at, ref left);
                    }
                    any = starts.Count > first;
                    if (any) Shore(back + CellM, level, first);
                }
                for (int c = 0; c < n; c++)
                {
                    mask[c] = false;
                    d[c] = Inf; ddx[c] = 0f; ddz[c] = 0f;
                    e[c] = Inf; ex[c] = 0f; ez[c] = 0f;
                }
                return any && from >= 0;
            }

            bool Bank(int c, float level)
            {
                float dx = Px(c) - cx, dz = Pz(c) - cz, reach = nominal + SideCapM;
                return kind[c] == TownStreetPlan.Land && pass[c] && t0[c] < Inf && Math.Abs(e[c] - level) < CellM && dx * dx + dz * dz <= reach * reach;
            }

            float Share(TownWaterfront front, float level, float back)
            {
                int low = 0, all = 0;
                for (int c = 0; c < n; c++)
                {
                    if (!Bank(c, level)) continue;
                    all++;
                    if (Low(front, Px(c), Pz(c), back)) low++;
                }
                return all == 0 ? 0f : (float)low / all;
            }

            int Landing(TownWaterfront front, float level, float back)
            {
                int best = -1;
                float bv = Inf;
                for (int c = 0; c < n; c++)
                {
                    if (!(t0[c] < bv) || !Bank(c, level) || !Low(front, Px(c), Pz(c), back)) continue;
                    bv = t0[c]; best = c;
                }
                if (best < 0) return -1;
                int laid = starts.Count;
                Lay(best);
                return starts.Count > laid ? starts[laid] : Nearest(Px(best), Pz(best), JoinM + ShortM, -1);
            }

            bool Low(TownWaterfront front, float x, float z, float back)
            {
                if (!Gradient(e, mask, x, z, out float dx, out float dz, out _)) return false;
                float g = (float)Math.Sqrt(dx * dx + dz * dz);
                if (g < 1e-4f) return false;
                dx /= g; dz /= g;
                float here = Fine(x, z), edge = ObjectField.RoadHalfM + front.EdgeM;
                return Math.Abs(here - Fine(x + dx * edge, z + dz * edge)) <= ObjectField.PadCapM - ObjectField.PlotCapSlackM && Math.Abs(here - Fine(x + dx * back, z + dz * back)) <= ShoreGrade * back;
            }

            int Along(TownWaterfront front, float level, float back, float sense, int from, ref float left)
            {
                float x = pts[2 * from], z = pts[2 * from + 1], hx = 0f, hz = 0f, run = 0f, steep = 0f;
                int joined = -1, good = 2;
                bool away = false;
                leg.Clear(); leg.Add(x); leg.Add(z);
                while (run < left && steep <= ShortM)
                {
                    float px = x, pz = z;
                    if (!March(e, mask, level, sense, ref x, ref z, ref hx, ref hz)) break;
                    float len = (float)Math.Sqrt((x - px) * (x - px) + (z - pz) * (z - pz));
                    run += len;
                    steep = Low(front, x, z, back) ? 0f : steep + len;
                    int near = Nearest(x, z, SnapM, -1);
                    away |= near < 0;
                    if (!away && run > SideCapM) break;
                    if (away && near >= 0 && steep == 0f)
                    {
                        joined = near;
                        leg.Add(pts[2 * near]); leg.Add(pts[2 * near + 1]);
                        good = leg.Count;
                        break;
                    }
                    leg.Add(x); leg.Add(z);
                    if (steep == 0f) good = leg.Count;
                }
                left -= run;
                leg.RemoveRange(good, leg.Count - good);
                if (Length(leg) < ShortM) return -1;
                Ease(leg);
                if (Steep(leg)) return -1;
                path.Clear();
                for (int k = leg.Count - 2; k >= 0; k -= 2) { path.Add(leg[k]); path.Add(leg[k + 1]); }
                Feed(Commit(path, -1, StreetClass.Waterside, from), from);
                return joined;
            }

            void Shore(float reach, float level, int first)
            {
                strand ??= Bools();
                int r = (int)(reach / CellM) + 1;
                for (int s = first; s < starts.Count; s++)
                    for (int v = starts[s]; v < End(s); v++)
                    {
                        int at = CellAt(pts[2 * v], pts[2 * v + 1]);
                        if (at < 0) continue;
                        for (int j = Math.Max(0, at / side - r); j <= Math.Min(side - 1, at / side + r); j++)
                            for (int i = Math.Max(0, at % side - r); i <= Math.Min(side - 1, at % side + r); i++)
                            {
                                int c = j * side + i;
                                float dx = Px(c) - pts[2 * v], dz = Pz(c) - pts[2 * v + 1];
                                if (dx * dx + dz * dz <= reach * reach && e[c] > level && e[c] < Inf) strand[c] = true;
                            }
                    }
            }
        }
    }
}
