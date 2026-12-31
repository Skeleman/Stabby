using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        const float WalkOffLineM = 0.2f, WalkBendCost = 0.6f, WalkSwayCost = 0.6f, WalkOverCost = 60f, WalkEndCost = 4f, WalkAimCos = 0.99905f, WalkAimSin = 0.04362f, WalkFitM = 0.125f, WalkHeadingM = 1.5f, WalkSameM = 0.05f;
        const int WalkAims = 9, WalkBeams = 64, WalkFitAcross = 2;
        static readonly float[] WalkFitLengths = { 1f, 0.97f, 0.94f };

        struct WalkBow
        {
            public float X, Z, Tx, Tz, Cost;
            public int From, Bend;
        }

        void WalkLine(List<float> px, List<float> pz, float[] x, float[] y, float[] z, int[] bends, float[] tx, float[] tz)
        {
            int n = x.Length - 1;
            var rocks = new Dictionary<(int, int), float>();
            float sx = x[0], sz = z[0], ex = x[n], ez = z[n], len = 0f, best = float.MaxValue;
            for (int i = 1; i <= n; i++) len += (float)Math.Sqrt((x[i] - x[i - 1]) * (x[i] - x[i - 1]) + (z[i] - z[i - 1]) * (z[i] - z[i - 1]));
            var gone = new float[px.Count];
            for (int i = 1; i < px.Count; i++) gone[i] = gone[i - 1] + (float)Math.Sqrt((px[i] - px[i - 1]) * (px[i] - px[i - 1]) + (pz[i] - pz[i - 1]) * (pz[i] - pz[i - 1]));
            float ax = x[1] - sx, az = z[1] - sz, al = (float)Math.Sqrt(ax * ax + az * az);
            (ax, az) = (ax / al, az / al);
            List<WalkBow>[] kept = null;
            int last = 0;
            foreach (float share in WalkFitLengths)
            {
                var beams = Fit(len * share / n);
                for (int k = 0; k < beams[n].Count; k++) if (beams[n][k].Cost < best) (best, kept, last) = (beams[n][k].Cost, beams, k);
            }
            for (int c = n, k = last; c >= 0; c--)
            {
                var s = kept[c][k];
                (x[c], z[c], tx[c], tz[c]) = (s.X, s.Z, s.Tx, s.Tz);
                if (c > 0) bends[c] = s.Bend;
                k = s.From;
            }
            float fx = x[n] - sx, fz = z[n] - sz, f2 = fx * fx + fz * fz, gx = ex - sx, gz = ez - sz, c0 = (fx * gx + fz * gz) / f2, s0 = (fx * gz - fz * gx) / f2, size = (float)Math.Sqrt(c0 * c0 + s0 * s0);
            for (int c = 0; c <= n; c++)
            {
                float dx = x[c] - sx, dz = z[c] - sz;
                (x[c], z[c]) = (sx + dx * c0 - dz * s0, sz + dx * s0 + dz * c0);
                (tx[c], tz[c]) = ((tx[c] * c0 - tz[c] * s0) / size, (tx[c] * s0 + tz[c] * c0) / size);
            }

            List<WalkBow>[] Fit(float step)
            {
                var beams = new List<WalkBow>[n + 1];
                beams[0] = new List<WalkBow>();
                for (int side = -1; side <= 1; side += 2)
                {
                    float hx = ax, hz = az;
                    for (int k = 0; k <= WalkAims; k++)
                    {
                        if (k > 0 || side < 0) beams[0].Add(new WalkBow { X = sx, Z = sz, Tx = hx, Tz = hz });
                        (hx, hz) = (hx * WalkAimCos - side * hz * WalkAimSin, hz * WalkAimCos + side * hx * WalkAimSin);
                    }
                }
                for (int c = 1; c <= n; c++)
                {
                    var next = new List<WalkBow>();
                    for (int k = 0; k < beams[c - 1].Count; k++)
                    {
                        var s = beams[c - 1][k];
                        for (int bend = -Structures.WalkBendMost; bend <= Structures.WalkBendMost; bend++)
                        {
                            float hx = s.Tx, hz = s.Tz;
                            Structures.WalkTurn(bend, ref hx, ref hz);
                            var to = new WalkBow { X = s.X + hx * step, Z = s.Z + hz * step, From = k, Bend = bend };
                            Structures.WalkTurn(bend, ref hx, ref hz);
                            (to.Tx, to.Tz) = (hx, hz);
                            float off = float.MaxValue;
                            for (int i = 1; i < px.Count; i++) if (gone[i] >= (c - 1) * gone[px.Count - 1] / n && gone[i - 1] <= (c + 1) * gone[px.Count - 1] / n) off = Math.Min(off, PointSegment2(to.X, to.Z, px[i - 1], pz[i - 1], px[i], pz[i]));
                            if (c == n) off = WalkEndCost * ((to.X - ex) * (to.X - ex) + (to.Z - ez) * (to.Z - ez));
                            to.Cost = s.Cost + Sq(off / (WalkOffLineM * WalkOffLineM)) + WalkBendCost * bend * bend + WalkSwayCost * (bend - s.Bend) * (bend - s.Bend) * (c > 1 ? 1f : 0f) + WalkOverCost * Math.Max(0f, Over(s, to, c));
                            next.Add(to);
                        }
                    }
                    next.Sort((a, b) => a.Cost != b.Cost ? a.Cost.CompareTo(b.Cost) : a.From != b.From ? a.From.CompareTo(b.From) : a.Bend.CompareTo(b.Bend));
                    var keep = beams[c] = new List<WalkBow>(WalkBeams);
                    foreach (var s in next)
                    {
                        if (keep.Count == WalkBeams) break;
                        bool same = false;
                        foreach (var o in keep) same |= s.Bend == o.Bend && Math.Abs(s.X - o.X) + Math.Abs(s.Z - o.Z) < WalkSameM && s.Tx * o.Tx + s.Tz * o.Tz > WalkAimCos;
                        if (!same) keep.Add(s);
                    }
                }
                return beams;
            }

            float Over(in WalkBow a, in WalkBow b, int c)
            {
                float dx = b.X - a.X, dz = b.Z - a.Z, l = (float)Math.Sqrt(dx * dx + dz * dz), px = dz / l * WalkHalfM / WalkFitAcross, pz = -dx / l * WalkHalfM / WalkFitAcross, over = 0f;
                for (int k = 1; k <= 2; k++)
                    for (int side = -WalkFitAcross; side <= WalkFitAcross; side++)
                    {
                        float t = 0.5f * k;
                        over = Math.Max(over, Rock(a.X + dx * t + px * side, a.Z + dz * t + pz * side) + WalkClearM - y[c - 1] - (y[c] - y[c - 1]) * t);
                    }
                return over;
            }

            float Rock(float wx, float wz)
            {
                var at = ((int)Math.Floor(wx / WalkFitM), (int)Math.Floor(wz / WalkFitM));
                if (!rocks.TryGetValue(at, out float h)) rocks[at] = h = WalkRock((at.Item1 + 0.5f) * WalkFitM, (at.Item2 + 0.5f) * WalkFitM);
                return h;
            }
        }
    }
}
