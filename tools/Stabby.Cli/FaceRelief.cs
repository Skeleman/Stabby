using System.Globalization;
using Stabby.World;

namespace Stabby.Cli;

static class FaceRelief
{
    const float SteepSlope = 1f, TallM = 80f, TallReachM = 120f, BareM = 1f, GullyM = 3f, GullyReachM = 60f, ChannelM2 = 20000f, FootSlope = 0.7f, FootReachM = 40f, LoneSpacingM = 600f, SummitM = 700f, SummitReachM = 300f;

    public static void Print(GeneratedWorld w, Action<string> o)
    {
        int n = w.Config.Size;
        float cm = w.Config.CellMeters;
        var h = new float[n * n];
        for (int i = 0; i < h.Length; i++) h[i] = w.Sea[i] ? 0 : w.HeightOf(i);
        float At(float[] a, float x, float y)
        {
            x = Math.Clamp(x, 0, n - 1.001f); y = Math.Clamp(y, 0, n - 1.001f);
            int ix = (int)x, iy = (int)y, i = iy * n + ix;
            float fx = x - ix, fy = y - iy;
            return (a[i] * (1 - fx) + a[i + 1] * fx) * (1 - fy) + (a[i + n] * (1 - fx) + a[i + n + 1] * fx) * fy;
        }
        var smooth = Blur(h, n, (int)Math.Round(60 / cm));
        var slope = new float[n * n];
        var steep = new bool[n * n];
        var tall = new bool[n * n];
        int rim = (int)(TallReachM / cm) + 12;
        long land = 0, steeps = 0, rocks = 0, talls = 0;
        for (int y = 1; y < n - 1; y++)
            for (int x = 1; x < n - 1; x++)
            {
                int i = y * n + x;
                if (w.Sea[i]) continue;
                land++;
                float gx = (h[i + 1] - h[i - 1]) / (2 * cm), gy = (h[i + n] - h[i - n]) / (2 * cm);
                slope[i] = MathF.Sqrt(gx * gx + gy * gy);
                steep[i] = slope[i] >= SteepSlope;
                if (!steep[i]) continue;
                steeps++;
                if (w.Loose == null || Regolith.Depth(w.Loose[i]) < BareM) rocks++;
            }
        int tr = (int)(TallReachM / cm);
        Parallel.For(rim, n - rim, y =>
        {
            for (int x = rim; x < n - rim; x++)
            {
                int i = y * n + x;
                if (!steep[i]) continue;
                float lo = float.MaxValue, hi = float.MinValue;
                for (int dy = -tr; dy <= tr; dy++)
                    for (int dx = -tr; dx <= tr; dx++)
                    {
                        if (dx * dx + dy * dy > tr * tr) continue;
                        float v = h[i + dy * n + dx];
                        lo = Math.Min(lo, v); hi = Math.Max(hi, v);
                    }
                tall[i] = hi - lo >= TallM * 2;
            }
        });
        var fine = new float[n * n];
        var wide = new float[n * n];
        var gully = new bool[n * n];
        var gx0 = new float[n * n];
        var gy0 = new float[n * n];
        Parallel.For(rim, n - rim, y =>
        {
            for (int x = rim; x < n - rim; x++)
            {
                int i = y * n + x;
                if (!tall[i]) continue;
                float gx = (smooth[i + 1] - smooth[i - 1]) / (2 * cm), gy = (smooth[i + n] - smooth[i - n]) / (2 * cm), g = MathF.Sqrt(gx * gx + gy * gy);
                if (g < 0.3f) continue;
                gx0[i] = gx / g; gy0[i] = gy / g;
                float tx = -gy / g, ty = gx / g, norm = 1 / MathF.Sqrt(1 + g * g);
                float Mean(float half)
                {
                    float sum = 0; int c = 0;
                    for (float s = -half; s <= half + 0.01f; s += half / 8) { sum += At(h, x + tx * s / cm, y + ty * s / cm); c++; }
                    return sum / c;
                }
                float small = Mean(12.5f), mid = Mean(50f), big = Mean(200f);
                fine[i] = (small - mid) * norm;
                wide[i] = (mid - big) * norm;
                float here = h[i], left = float.MinValue, right = float.MinValue;
                if (At(h, x + tx, y + ty) < here || At(h, x - tx, y - ty) < here) continue;
                for (float s = cm; s <= GullyReachM; s += cm)
                {
                    left = Math.Max(left, At(h, x - tx * s / cm, y - ty * s / cm));
                    right = Math.Max(right, At(h, x + tx * s / cm, y + ty * s / cm));
                }
                gully[i] = (Math.Min(left, right) - here) * norm >= GullyM;
            }
        });
        double f2 = 0, w2 = 0; long c2 = 0, gullies = 0;
        for (int i = 0; i < n * n; i++)
        {
            if (!tall[i]) continue;
            talls++;
            if (gx0[i] == 0 && gy0[i] == 0) continue;
            f2 += fine[i] * fine[i]; w2 += wide[i] * wide[i]; c2++;
            if (gully[i]) gullies++;
        }
        var tops = h.Where(v => v > 0).ToArray();
        Array.Sort(tops);
        o(Inv($"land height mean {tops.Average():F0} m, p90 {tops[(int)(0.9f * tops.Length)]:F0}, p99 {tops[(int)(0.99f * tops.Length)]:F0}, max {tops[tops.Length - 1]:F0}"));
        Summits(w, h, o);
        o(Inv($"land {land}, steep share {100.0 * steeps / land:F2}%, steep bare rock share {100.0 * rocks / land:F2}%, tall face cells {talls}"));
        o(Inv($"face relief rms across the wall: 25-100 m band {Math.Sqrt(f2 / Math.Max(1, c2)):F2} m, 100-400 m band {Math.Sqrt(w2 / Math.Max(1, c2)):F2} m"));
        o(Inv($"gullies {GullyM:F0} m deep or more: {1000.0 * gullies / (Math.Max(1, c2) * cm):F2} per km of face"));

        var sea = w.Sea.Dense();
        var filled = Drainage.Fill(h, sea, n, 1e-3f);
        var recv = Drainage.Receivers(filled, sea, n, cm);
        var stack = Drainage.Stack(recv, n);
        var ones = new float[n * n];
        Array.Fill(ones, cm * cm);
        var area = Drainage.Accumulate(stack, recv, ones);
        int crossings = 0, notched = 0;
        for (int i = 0; i < n * n; i++)
        {
            if (!tall[i] || area[i] < ChannelM2 || recv[i] == i || tall[recv[i]]) continue;
            crossings++;
            for (int d = -n; d <= n; d += n) for (int e = -1; e <= 1; e++) if (gully[i + d + e]) { notched++; d = n; break; }
        }
        o(Inv($"channels (over {ChannelM2 / 1e6:F2} km2) leaving a tall face: {crossings}, in a gully {notched}, {1000.0 * crossings / (Math.Max(1, c2) * cm):F2} per km of face"));

        var spaces = new List<float>();
        for (int y = rim; y < n - rim; y++)
            for (int x = rim; x < n - rim; x++)
            {
                int i = y * n + x;
                if (!gully[i]) continue;
                float px = x, py = y, dx = -gy0[i], dy = gx0[i];
                for (float s = 1; s * cm < LoneSpacingM; s++)
                {
                    px += dx; py += dy;
                    int jx = (int)MathF.Round(px), jy = (int)MathF.Round(py), j = jy * n + jx;
                    if (jx < rim || jy < rim || jx >= n - rim || jy >= n - rim || !tall[j]) break;
                    if (s * cm > 30 && (gully[j] || gully[j + 1] || gully[j - 1])) { spaces.Add(s * cm); break; }
                    if (gx0[j] != 0 || gy0[j] != 0) { dx = -gy0[j]; dy = gx0[j]; }
                }
            }
        if (spaces.Count > 0)
        {
            var sorted = spaces.OrderBy(v => v).ToArray();
            double mean = spaces.Average(), sd = Math.Sqrt(spaces.Average(v => (v - mean) * (v - mean)));
            o(Inv($"gully spacing: {spaces.Count} pairs, p10/p50/p90 {sorted[sorted.Length / 10]:F0}/{sorted[sorted.Length / 2]:F0}/{sorted[sorted.Length * 9 / 10]:F0} m, spread over mean {sd / mean:F2}"));
        }

        int axis = 0, diag = 0, joint = 0, off = 0, jointed = 0;
        var hist = new int[12];
        var joints = new Joints(w.Config.Seed);
        var rockMass = RockMass.Of(w);
        for (int y = rim; y < n - rim; y++)
            for (int x = rim; x < n - rim; x++)
            {
                int i = y * n + x;
                if (!gully[i]) continue;
                double xx = 0, yy = 0, xy = 0, m = 0, mx = 0, my = 0;
                for (int dy = -4; dy <= 4; dy++) for (int dx = -4; dx <= 4; dx++) if (gully[i + dy * n + dx]) { m++; mx += dx; my += dy; }
                if (m < 5) continue;
                mx /= m; my /= m;
                for (int dy = -4; dy <= 4; dy++) for (int dx = -4; dx <= 4; dx++) if (gully[i + dy * n + dx]) { xx += (dx - mx) * (dx - mx); yy += (dy - my) * (dy - my); xy += (dx - mx) * (dy - my); }
                if (Math.Sqrt((xx - yy) * (xx - yy) + 4 * xy * xy) < 0.7 * (xx + yy)) continue;
                double a = 0.5 * Math.Atan2(2 * xy, xx - yy) * 180 / Math.PI;
                if (a < 0) a += 180;
                hist[(int)(a / 15) % 12]++;
                double to90 = Math.Abs(a - 90 * Math.Round(a / 90));
                if (to90 < 7.5) axis++;
                if (to90 > 37.5) diag++;
                var form = rockMass.FormationAt(i, h[i]);
                double least = 90, turned = 90;
                foreach (var f in form.Fractures)
                {
                    if (f.Gentle) continue;
                    joints.Strike(f.StrikeDeg, out float jx, out float jz);
                    double s = Math.Atan2(jx, -jz) * 180 / Math.PI;
                    least = Math.Min(least, Turn(a - s)); turned = Math.Min(turned, Turn(a - s - 45));
                }
                jointed++;
                if (least < 15) joint++;
                if (turned < 15) off++;
            }
        if (jointed > 0)
        {
            o(Inv($"gully direction: {100.0 * axis / jointed:F0}% within 7.5 deg of the grid axes, {100.0 * diag / jointed:F0}% of the diagonals (17% each by chance), {100.0 * joint / jointed:F0}% within 15 deg of a joint set against {100.0 * off / jointed:F0}% of sets turned 45 deg"));
            o("gully direction by 15 deg: " + string.Join(" ", hist.Select(v => Inv($"{100.0 * v / jointed:F0}"))));
        }

        long foot = 0, covered = 0; double depth = 0;
        int fr = (int)MathF.Ceiling(FootReachM / cm);
        for (int y = rim; y < n - rim; y++)
            for (int x = rim; x < n - rim; x++)
            {
                int i = y * n + x;
                if (w.Sea[i] || slope[i] >= FootSlope) continue;
                bool under = false;
                for (int dy = -fr; dy <= fr && !under; dy++)
                    for (int dx = -fr; dx <= fr && !under; dx++)
                    {
                        int j = i + dy * n + dx;
                        under = tall[j] && h[j] > h[i] + 10;
                    }
                if (!under) continue;
                float d = w.Loose == null ? 0 : Regolith.Depth(w.Loose[i]);
                foot++;
                depth += d;
                if (d >= BareM) covered++;
            }
        o(Inv($"wall feet: {foot} cells, {100.0 * covered / Math.Max(1, foot):F0}% under {BareM:F0} m or more of loose ground, mean {depth / Math.Max(1, foot):F2} m"));
    }

    static void Summits(GeneratedWorld w, float[] h, Action<string> o)
    {
        int n = w.Config.Size;
        float cm = w.Config.CellMeters;
        int r = (int)(SummitReachM / cm);
        var top = new List<(float y, float near, float far)>();
        for (int y = r; y < n - r; y++)
            for (int x = r; x < n - r; x++)
            {
                int i = y * n + x;
                if (h[i] < SummitM) continue;
                bool best = true;
                for (int dy = -r; dy <= r && best; dy++)
                    for (int dx = -r; dx <= r && best; dx++)
                        best = dx * dx + dy * dy > r * r || h[i + dy * n + dx] < h[i] || dx == 0 && dy == 0;
                if (!best) continue;
                float Ring(float m)
                {
                    float sum = 0;
                    for (int k = 0; k < 24; k++)
                    {
                        double a = k * Math.PI / 12;
                        sum += h[(int)Math.Round(y + Math.Sin(a) * m / cm) * n + (int)Math.Round(x + Math.Cos(a) * m / cm)];
                    }
                    return h[i] - sum / 24;
                }
                top.Add((h[i], Ring(50), Ring(150)));
            }
        if (top.Count == 0) return;
        var ten = top.OrderByDescending(t => t.y).Take(10).ToArray();
        o(Inv($"summits over {SummitM:F0} m: {top.Count}, ten highest mean {ten.Average(t => t.y):F0} m; mean drop {top.Average(t => t.near):F1} m at 50 m, {top.Average(t => t.far):F0} m at 150 m from the top"));
    }

    static double Turn(double d)
    {
        d = Math.Abs(d) % 180;
        return Math.Min(d, 180 - d);
    }

    static float[] Blur(float[] h, int n, int r)
    {
        var a = (float[])h.Clone();
        var b = new float[h.Length];
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (int s in new[] { 1, n })
            {
                Parallel.For(0, n, y =>
                {
                    for (int x = 0; x < n; x++)
                    {
                        float sum = 0;
                        for (int d = -r; d <= r; d++) sum += s == 1 ? a[y * n + Math.Clamp(x + d, 0, n - 1)] : a[Math.Clamp(y + d, 0, n - 1) * n + x];
                        b[y * n + x] = sum / (2 * r + 1);
                    }
                });
                (a, b) = (b, a);
            }
        }
        return a;
    }

    static string Inv(FormattableString s) => FormattableString.Invariant(s);
}
