using System;
using System.Threading.Tasks;

namespace Stabby.World
{
    public static class Aprons
    {
        public const float SourceSlope = 1f, FootSlope = 0.45f, Repose = 0.58f, ToeShare = 0.4f, Share = 0.2f, ShareSwing = 0.5f, ShareNoiseM = 900f, MinRiseM = 20f, MaxDropM = 28f, WalkM = 400f, MinRaiseM = 0.25f, PadM = 60f, FlowLoM2 = 2e5f, FlowHiM2 = Mesas.FlowAreaM2, FanCos = 0.5f;
        const int BlurCells = 3, SmoothPasses = 2;

        public static int Raise(WorldConfig c, WorldSketch s, bool[] sea, float[] h)
        {
            int n = c.Size;
            float cm = c.CellMeters;
            uint salt = Rng.Stream(c.Seed, "debris-aprons").NextU32();
            var skip = Skip(c, s);
            var bare = Bare(h, n, cm);
            var keep = Keep(n, Mesas.Flow(c, sea, h));
            var drop = new float[n * n];
            var foots = new float[n * n];
            var dirs = new float[2 * n * n];
            int walk = Math.Max(1, (int)(WalkM / cm));
            Parallel.For(1, n - 1, y =>
            {
                for (int x = 1; x < n - 1; x++)
                {
                    int i = y * n + x;
                    if (sea[i] || skip[i]) continue;
                    float gx = (h[i + 1] - h[i - 1]) / (2f * cm), gz = (h[i + n] - h[i - n]) / (2f * cm), g2 = gx * gx + gz * gz;
                    if (g2 < SourceSlope * SourceSlope) continue;
                    float g = (float)Math.Sqrt(g2), ux = gx / g, uz = gz / g;
                    float foot = End(h, n, x, y, -ux, -uz, -1f, walk, cm, out bool open), rim = End(h, n, x, y, ux, uz, 1f, walk, cm, out _), rise = rim - foot, d = h[i] - foot;
                    if (!open || rise < MinRiseM || d <= 0f) continue;
                    float share = Share * (1f + ShareSwing * Noise.Gradient(salt, x * cm / ShareNoiseM, y * cm / ShareNoiseM));
                    if (d > Math.Min(share * rise, MaxDropM)) continue;
                    drop[i] = d;
                    foots[i] = foot;
                    dirs[2 * i] = -ux;
                    dirs[2 * i + 1] = -uz;
                }
            });
            var add = new float[n * n];
            for (int y = 1; y < n - 1; y++)
                for (int x = 1; x < n - 1; x++)
                {
                    int i = y * n + x;
                    float d = drop[i];
                    if (d <= 0f) continue;
                    float len = d / (Repose * (1f - 0.5f * ToeShare)), toe = ToeShare * len, apex = h[i], foot = foots[i], ax = dirs[2 * i], az = dirs[2 * i + 1];
                    int r = (int)Math.Ceiling(len / cm);
                    for (int dy = -r; dy <= r; dy++)
                    {
                        int py = y + dy;
                        if (py < 0 || py >= n) continue;
                        for (int dx = -r; dx <= r; dx++)
                        {
                            int px = x + dx;
                            if (px < 0 || px >= n) continue;
                            float e = cm * (float)Math.Sqrt(dx * dx + dy * dy);
                            if (e >= len || (dx * ax + dy * az) * cm < FanCos * e) continue;
                            float u = Math.Max(0f, e - (len - toe));
                            float z = apex - Repose * e + 0.5f * Repose * u * u / toe;
                            int j = py * n + px;
                            z -= Math.Max(h[j], foot);
                            if (z > add[j]) add[j] = z;
                        }
                    }
                }
            var up = new float[n * n];
            var near = new float[n * n];
            Parallel.For(0, n * n, i =>
            {
                up[i] = h[i];
                if (sea[i] || skip[i] || bare[i] || add[i] <= 0f) return;
                up[i] = h[i] + add[i] * keep[i];
                near[i] = 1f;
            });
            var tmp = new float[n * n];
            Box(near, tmp, n, 1, n, 1);
            Box(tmp, near, n, n, 1, 1);
            for (int pass = 0; pass < SmoothPasses; pass++)
            {
                Box(up, tmp, n, 1, n, 1);
                Box(tmp, up, n, n, 1, 1);
                Parallel.For(0, n * n, i => up[i] = near[i] > 0f && !sea[i] && !skip[i] && !bare[i] ? Math.Max(h[i], up[i]) : h[i]);
            }
            int raised = 0;
            object gate = new object();
            Parallel.For(0, n, y =>
            {
                int k = 0;
                for (int i = y * n, end = i + n; i < end; i++)
                {
                    if (up[i] - h[i] >= MinRaiseM) k++;
                    h[i] = up[i];
                }
                lock (gate) raised += k;
            });
            return raised;
        }

        static bool[] Bare(float[] h, int n, float cm)
        {
            float drop = Features.MouthDropM(cm);
            var mouth = new bool[n * n];
            var bare = new bool[n * n];
            Parallel.For(1, n - 1, y =>
            {
                for (int x = 1; x < n - 1; x++)
                {
                    int i = y * n + x;
                    float gx = (h[i + 1] - h[i - 1]) / (2f * cm), gz = (h[i + n] - h[i - n]) / (2f * cm);
                    bare[i] = gx * gx + gz * gz >= Cliffs.FaceKeepSlope * Cliffs.FaceKeepSlope;
                    for (int k = 0; k < 8 && !mouth[i]; k++) mouth[i] = (h[i] - h[i + Grid.DY[k] * n + Grid.DX[k]]) / Grid.Dist[k] > drop;
                }
            });
            Parallel.For(1, n - 1, y =>
            {
                for (int x = 1; x < n - 1; x++)
                {
                    int i = y * n + x;
                    for (int dy = -1; dy <= 1 && !bare[i]; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                            if (mouth[i + dy * n + dx]) { bare[i] = true; break; }
                }
            });
            return bare;
        }

        static float[] Keep(int n, float[] flow)
        {
            var a = new float[n * n];
            for (int i = 0; i < a.Length; i++) a[i] = 1f - Grid.Smoothstep(FlowLoM2, FlowHiM2, flow[i]);
            var b = new float[n * n];
            for (int pass = 0; pass < 2; pass++)
            {
                Box(a, b, n, 1, n, BlurCells);
                Box(b, a, n, n, 1, BlurCells);
            }
            return a;
        }

        static void Box(float[] src, float[] dst, int n, int step, int line, int r)
        {
            Parallel.For(0, n, k =>
            {
                for (int t = 0; t < n; t++)
                {
                    float sum = 0f;
                    int cnt = 0;
                    for (int d = -r; d <= r; d++)
                    {
                        int u = t + d;
                        if (u < 0 || u >= n) continue;
                        sum += src[k * line + u * step];
                        cnt++;
                    }
                    dst[k * line + t * step] = sum / cnt;
                }
            });
        }

        static float End(float[] h, int n, int x, int y, float ux, float uz, float sign, int walk, float cm, out bool eased)
        {
            float last = h[y * n + x];
            eased = false;
            for (int k = 1; k <= walk; k++)
            {
                float fx = x + ux * k, fz = y + uz * k;
                if (fx < 0f || fz < 0f || fx > n - 1 || fz > n - 1) break;
                float v = At(h, n, fx, fz), step = sign * (v - last);
                if (step < FootSlope * cm)
                {
                    eased = step >= 0f;
                    break;
                }
                last = v;
            }
            return last;
        }

        static float At(float[] h, int n, float fx, float fz)
        {
            int x0 = Math.Min(n - 2, (int)fx), y0 = Math.Min(n - 2, (int)fz);
            float tx = fx - x0, tz = fz - y0;
            int i = y0 * n + x0;
            float a = h[i] + (h[i + 1] - h[i]) * tx, b = h[i + n] + (h[i + n + 1] - h[i + n]) * tx;
            return a + (b - a) * tz;
        }

        static bool[] Skip(WorldConfig c, WorldSketch s)
        {
            int n = c.Size;
            float cm = c.CellMeters;
            var skip = new bool[n * n];
            if (s.Landmark != null)
                for (int i = 0; i < skip.Length; i++) skip[i] = s.Landmark[i];
            foreach (var b in s.Mesas) Mark(skip, n, cm, b.X, b.Z, Mesas.Reach(b, b.Top - b.Base) + PadM, (px, pz) => Mesas.Dist(b, px, pz) <= Mesas.Reach(b, b.Top - b.Base) + PadM);
            foreach (var v in s.Volcanoes) Mark(skip, n, cm, v.X, v.Z, v.Ro + PadM, null);
            return skip;
        }

        static void Mark(bool[] skip, int n, float cm, float cx, float cz, float reach, Func<float, float, bool> inside)
        {
            int x0 = Math.Max(0, (int)Math.Floor((cx - reach) / cm)), x1 = Math.Min(n - 1, (int)Math.Ceiling((cx + reach) / cm));
            int y0 = Math.Max(0, (int)Math.Floor((cz - reach) / cm)), y1 = Math.Min(n - 1, (int)Math.Ceiling((cz + reach) / cm));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float px = x * cm, pz = y * cm, dx = px - cx, dz = pz - cz;
                    if (inside != null ? inside(px, pz) : dx * dx + dz * dz <= reach * reach) skip[y * n + x] = true;
                }
        }
    }
}
