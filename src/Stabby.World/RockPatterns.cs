using System;

namespace Stabby.World
{
    public static class RockPatterns
    {
        public const int Size = 512;
        public const int Detail = 0, Speckle = 1, Pits = 2, Laminae = 3, Bands = 4, Cracks = 5, Streaks = 6, Polygons = 7;
        public static readonly string[] Globals = { "_StabbyRockDetailTex", "_StabbyPatSpeckle", "_StabbyPatPits", "_StabbyPatLaminae", "_StabbyPatBands", "_StabbyPatCracks", "_StabbyPatStreaks", "_StabbyPatPolygons" };
        public static readonly float[] TileM = { 2f, 0.5f, 1f, 1f, 1f, 1f, 1f, 1f };
        public static readonly float[] SlopeRange = { 4f, 1f, 2f, 2f, 2f, 2f, 1f, 2f };

        public const int CompositeSize = 1024, LineTaps = 4;
        public const float CompositeRange = 2f, Grain = 0.25f;
        static readonly int[] HalfWeights = { -1, -5, 15, 55, 55, 15, -5, -1 };
        public static readonly float[] PinkTint = { 1.2f, 0.95f, 0.86f }, WarmTint = { 0.95f, 0.66f, 0.4f };

        struct Sample
        {
            public float H, B, A;
        }

        struct Tap
        {
            public float X, Y, B, A;
        }

        public static int[] Slots(MaterialLibrary lib)
        {
            var slots = new int[MaterialLibrary.RockKindIds.Length];
            int n = 0;
            for (int k = 0; k < slots.Length; k++) slots[k] = lib.RockMaterial((RockKind)k)?.Pattern != null ? n++ : -1;
            return slots;
        }

        public static float[] Tint(float[] w) => w[0] >= w[4] * w[7] ? PinkTint : WarmTint;

        public static uint Composite(ReadOnlySpan<uint> src, ReadOnlySpan<float> w, bool wall, int x, int y, int size, int source = Size)
        {
            float u = (x + 0.5f) / size, v = (y + 0.5f) / size, m = 1, tint = 0, sx = 0, sy = 0;
            {
                var t = Source(src, source, Speckle, u, v);
                float sp = Math.Max(w[0], Grain);
                m *= 1 + sp * (1.7f * t.B - 0.85f);
                tint += w[0] * w[0] * t.A;
                sx += sp * t.X; sy += sp * t.Y;
            }
            if (w[1] > 0)
            {
                var t = Source(src, source, Pits, u, v);
                float k = Smooth(t.A, t.A + 0.06f, w[1]);
                m *= 1 - 0.4f * k * t.B;
                sx += k * t.X; sy += k * t.Y;
            }
            if (wall && w[2] > 0)
            {
                float lv = v + w[3] * (0.08f * (2 * Fbm(u, v, 3, 2, 801) - 1) + 0.02f * (2 * Fbm(u, v, 16, 2, 802) - 1));
                var t = Source(src, source, Laminae, u, lv);
                m *= 1 + w[2] * (0.18f * (t.B - 0.5f) - 0.35f * t.A);
                sx += w[2] * t.X; sy += w[2] * t.Y;
            }
            if (wall && w[4] > 0)
            {
                var t = Source(src, source, Bands, u, v);
                m *= 1 + w[4] * 0.6f * (t.B - 0.5f);
                tint += w[4] * w[7] * t.A;
                sx += w[4] * t.X; sy += w[4] * t.Y;
            }
            if (w[5] > 0)
            {
                var t = Source(src, source, Cracks, u, v);
                float k = Smooth(t.A - 0.1f, t.A + 0.05f, 1.5f * w[5]);
                m *= 1 - 0.65f * k * t.B;
                sx += k * t.X; sy += k * t.Y;
            }
            if (w[10] > 0)
            {
                var t = Source(src, source, Polygons, u, v);
                m *= 1 - 0.75f * w[10] * t.B;
                sx += w[10] * t.X; sy += w[10] * t.Y;
            }
            if (wall && w[6] > 0)
            {
                var t = Source(src, source, Streaks, u, v);
                m *= (1 - 0.3f * w[6] * t.B) * (1 + 0.1f * w[6] * t.A);
            }
            return Pack(0.5f + 0.5f * sx / CompositeRange, 0.5f + 0.5f * sy / CompositeRange, 0.5f * m, tint);
        }

        static Tap Source(ReadOnlySpan<uint> src, int size, int p, float u, float v)
        {
            float fx = Wrap(u / TileM[p]) * size - 0.5f, fy = Wrap(v / TileM[p]) * size - 0.5f, x = 0, y = 0, b = 0, a = 0;
            int x0 = (int)MathF.Floor(fx), y0 = (int)MathF.Floor(fy), o = (p - 1) * size * size, mask = size - 1;
            float ax = fx - x0, ay = fy - y0;
            for (int j = 0; j < 4; j++)
            {
                float wt = ((j & 1) == 0 ? 1 - ax : ax) * ((j >> 1) == 0 ? 1 - ay : ay);
                uint c = src[o + (y0 + (j >> 1) & mask) * size + (x0 + (j & 1) & mask)];
                x += wt * (c & 255); y += wt * (c >> 8 & 255); b += wt * (c >> 16 & 255); a += wt * (c >> 24);
            }
            float r = SlopeRange[p] / 127.5f;
            return new Tap { X = (x - 127.5f) * r, Y = (y - 127.5f) * r, B = b / 255f, A = a / 255f };
        }

        public static int ChainLength(int size)
        {
            int n = 0;
            for (int s = size; s >= 1; s /= 2) n += s * s;
            return n;
        }

        public static void Downsample(ReadOnlySpan<uint> src, int size, Span<uint> dst)
        {
            int h = size / 2, mask = size - 1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < h; x++)
                {
                    uint r = 0;
                    for (int s = 0; s < 32; s += 8)
                    {
                        int sum = 1 << 13;
                        for (int j = 0; j < 8; j++)
                            for (int i = 0; i < 8; i++)
                                sum += HalfWeights[j] * HalfWeights[i] * (int)(src[(2 * y + j - 3 & mask) * size + (2 * x + i - 3 & mask)] >> s & 255);
                        r |= (uint)Math.Clamp(sum >> 14, 0, 255) << s;
                    }
                    dst[y * h + x] = r;
                }
        }

        public static uint Pixel(int pattern, int x, int y, int size)
        {
            int n = pattern == Laminae || pattern == Bands ? LineTaps : 1;
            float u = (x + 0.5f) / size, v = (y + 0.5f) / size, e = 0.5f / size, hx = 0, hy = 0, b = 0, a = 0;
            for (int i = 0; i < n; i++)
            {
                float o = (i + 0.5f - 0.5f * n) / (n * size);
                hx += Eval(pattern, Wrap(u + e), v + o).H - Eval(pattern, Wrap(u - e), v + o).H;
                hy += Eval(pattern, u + o, Wrap(v + e)).H - Eval(pattern, u + o, Wrap(v - e)).H;
                for (int j = 0; j < n; j++)
                {
                    var s = Eval(pattern, u + o, v + (j + 0.5f - 0.5f * n) / (n * size));
                    b += s.B; a += s.A;
                }
            }
            float k = 1f / (2 * e * n * TileM[pattern] * SlopeRange[pattern]);
            return Pack(0.5f + 0.5f * hx * k, 0.5f + 0.5f * hy * k, b / (n * n), a / (n * n));
        }

        static uint Pack(float r, float g, float b, float a) =>
            Byte(r) | Byte(g) << 8 | Byte(b) << 16 | Byte(a) << 24;

        static uint Byte(float f) => (uint)MathF.Round(Math.Clamp(f, 0f, 1f) * 255f);

        static float Wrap(float t) => t - MathF.Floor(t);

        static float Hash(int a, int b, int seed) => (Noise.Hash((uint)seed * 0x2545F491u + 0x68E31DA4u, a, b) >> 8) * (1f / 16777216f);

        static int Mod(int a, int p) => ((a % p) + p) % p;

        static float Smooth(float a, float b, float t)
        {
            float x = Math.Clamp((t - a) / (b - a), 0f, 1f);
            return x * x * (3 - 2 * x);
        }

        static float Value(float u, float v, int px, int py, int seed)
        {
            float x = u * px, y = v * py;
            int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * fx * (fx * (fx * 6 - 15) + 10);
            fy = fy * fy * fy * (fy * (fy * 6 - 15) + 10);
            int x0 = Mod(ix, px), x1 = Mod(ix + 1, px), y0 = Mod(iy, py), y1 = Mod(iy + 1, py);
            float a = Hash(x0, y0, seed), b = Hash(x1, y0, seed), c = Hash(x0, y1, seed), d = Hash(x1, y1, seed);
            return (a + (b - a) * fx) * (1 - fy) + (c + (d - c) * fx) * fy;
        }

        static float Fbm(float u, float v, int p, int octaves, int seed)
        {
            float s = 0, w = 0.5f, t = 0;
            for (int k = 0; k < octaves; k++, p *= 2, w *= 0.55f) { s += w * Value(u, v, p, p, seed + k); t += w; }
            return s / t;
        }

        static void Voronoi(float u, float v, int p, int seed, out float f1, out float edge, out int id1, out int id2)
        {
            float x = u * p, y = v * p;
            int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
            float bx = 0, by = 0;
            f1 = 1e9f;
            id1 = 0;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int cx = Mod(ix + dx, p), cy = Mod(iy + dy, p);
                    float qx = ix + dx + 0.1f + 0.8f * Hash(cx, cy, seed) - x, qy = iy + dy + 0.1f + 0.8f * Hash(cx, cy, seed + 1) - y;
                    float d = qx * qx + qy * qy;
                    if (d < f1) { f1 = d; bx = qx; by = qy; id1 = cy * p + cx; }
                }
            f1 = MathF.Sqrt(f1);
            edge = 1e9f;
            id2 = id1;
            for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                {
                    int cx = Mod(ix + dx, p), cy = Mod(iy + dy, p);
                    if (cy * p + cx == id1) continue;
                    float qx = ix + dx + 0.1f + 0.8f * Hash(cx, cy, seed) - x, qy = iy + dy + 0.1f + 0.8f * Hash(cx, cy, seed + 1) - y;
                    float ox = qx - bx, oy = qy - by, l = MathF.Sqrt(ox * ox + oy * oy);
                    if (l < 1e-5f) continue;
                    float d = (0.5f * (bx + qx) * ox + 0.5f * (by + qy) * oy) / l;
                    if (d < edge) { edge = d; id2 = cy * p + cx; }
                }
        }

        static Sample Eval(int pattern, float u, float v) => pattern switch
        {
            Detail => EvalDetail(u, v),
            Speckle => EvalSpeckle(u, v),
            Pits => EvalPits(u, v),
            Laminae => EvalLaminae(u, v),
            Bands => EvalBands(u, v),
            Cracks => EvalCracks(u, v),
            Streaks => EvalStreaks(u, v),
            _ => EvalPolygons(u, v),
        };

        static Sample EvalDetail(float u, float v)
        {
            float wu = u + 0.04f * (Fbm(u, v, 4, 2, 131) - 0.5f), wv = v + 0.04f * (Fbm(u, v, 4, 2, 132) - 0.5f);
            float g = 2 * Fbm(wu, wv, 6, 2, 101) - 1, f = 2 * Fbm(wu, wv, 16, 2, 111) - 1, m = 2 * Fbm(u, v, 42, 1, 121) - 1;
            const float f0 = 2.857f, f1 = 7.714f, f2 = 20.83f;
            return new Sample { H = 1.6f * (g / f0 + 0.5f * f / f1 + 0.3f * m / f2), B = 0.5f + 0.8f * g, A = 0.5f + 0.8f * (0.6f * f + 0.4f * m) };
        }

        static Sample EvalSpeckle(float u, float v)
        {
            float wu = u + 0.004f * (Value(u, v, 64, 64, 201) - 0.5f), wv = v + 0.004f * (Value(u, v, 64, 64, 202) - 0.5f);
            Voronoi(wu + 0.01f * (Fbm(u, v, 8, 2, 203) - 0.5f), wv + 0.01f * (Fbm(u, v, 8, 2, 204) - 0.5f), 9, 261, out _, out _, out int ic, out _);
            float cl = Hash(ic, 1, 261), dark = cl < 0.3f ? 0.4f : 0.2f, pinkOdds = cl > 0.6f ? 0.75f : 0.35f;
            Voronoi(wu, wv, 20, 231, out _, out float eg, out int ig, out _);
            Voronoi(wu, wv, 36, 221, out _, out float el, out int il, out _);
            Voronoi(wu, wv, 84, 211, out _, out float em, out int im, out _);
            Voronoi(wu, wv, 190, 271, out _, out float es, out int iz, out _);
            int id, seed;
            float edge;
            if (Hash(ig, 1, 291) < 0.1f + 0.2f * cl && eg > 0.04f) { id = ig; seed = 241; edge = eg; }
            else if (Hash(il, 1, 241) < 0.3f + 0.2f * cl && el > 0.04f) { id = il; seed = 241; edge = el; }
            else if (Hash(im, 1, 251) < 0.5f && em > 0.05f) { id = im; seed = 251; edge = em; }
            else { id = iz; seed = 281; edge = es; }
            float r = Hash(id, 1, seed + 7), h = Hash(id, 2, seed + 7), light, pink = 0, raise;
            if (seed == 241) r = 0.15f + 0.85f * r;
            if (r < dark) { light = 0.05f + 0.1f * h; raise = -0.3f; }
            else if (r < dark + 0.3f) { light = 0.38f + 0.14f * h; raise = 1; }
            else
            {
                light = 0.66f + 0.18f * h;
                raise = 0.5f;
                if (Hash(id, 3, seed + 7) < pinkOdds) pink = 0.45f + 0.5f * Hash(id, 4, seed + 7);
            }
            light += 0.08f * (Value(u, v, 300, 300, 251) - 0.5f);
            float height = 0.0004f * raise * (0.5f + 0.5f * h) - 0.0004f * (1 - Smooth(0, 0.12f, edge));
            if (seed != 241 && Hash(id, 5, seed + 7) < 0.05f)
            {
                height -= 0.0012f * Smooth(0, 0.2f, edge);
                light *= 0.45f;
            }
            return new Sample { H = height, B = light, A = pink };
        }

        static readonly int[] PitCells = { 6, 14, 32, 80, 150 };
        static readonly float[] PitOdds = { 0.3f, 0.35f, 0.4f, 0.35f, 0.3f };

        static Sample EvalPits(float u, float v)
        {
            var s = new Sample { H = 0, B = 0, A = 1 };
            for (int k = 0; k < PitCells.Length; k++)
            {
                int p = PitCells[k];
                float wu = u + 0.3f / p * (Fbm(u, v, p * 2, 2, 301 + k) - 0.5f), wv = v + 0.3f / p * (Fbm(u, v, p * 2, 2, 311 + k) - 0.5f);
                Voronoi(wu, wv, p, 321 + 7 * k, out float f1, out _, out int id, out _);
                if (Hash(id, 1, 331 + k) > PitOdds[k]) continue;
                float rad = 0.15f + 0.25f * Hash(id, 2, 331 + k), t = f1 / rad;
                if (t >= 1) continue;
                float depth = 0.45f * rad / p * TileM[Pits], q = 1 - t * t, h = -depth * q * q;
                if (h < s.H) { s.H = h; s.B = Smooth(1, 0.55f, t); s.A = Hash(id, 3, 331 + k); }
            }
            return s;
        }

        static Sample EvalLaminae(float u, float v)
        {
            const int n = 56;
            float s = v * n + 1.6f * (Fbm(u, v, 3, 2, 401) - 0.5f) + 0.5f * (Value(u, v, 24, 12, 402) - 0.5f);
            int il = (int)MathF.Floor(s);
            float f = s - il;
            int key = Mod(il, n) * 2;
            if (Hash(Mod(il, n), 1, 411) < 0.45f) { key += f < 0.5f ? 0 : 1; f = f < 0.5f ? 2 * f : 2 * f - 1; }
            float rec = 0.0035f * (0.25f + 0.75f * Value(u, key * 0.37f, 10, 1000, 421 + key)) * (0.5f + Hash(key, 2, 411));
            float h = -rec * f * f;
            return new Sample { H = h, B = Hash(key, 3, 411), A = Smooth(0.7f, 1, f) * Math.Clamp(rec / 0.004f, 0, 1) };
        }

        static readonly float[] BandEdges = MakeBandEdges();

        static float[] MakeBandEdges()
        {
            var t = new System.Collections.Generic.List<float>();
            float sum = 0;
            for (int i = 0; sum < 1; i++)
            {
                float h = Hash(i, 0, 551), th = 0.01f + 0.07f * h * h;
                t.Add(th);
                sum += th;
            }
            var e = new float[t.Count + 1];
            for (int i = 0; i < t.Count; i++) e[i + 1] = e[i] + t[i] / sum;
            return e;
        }

        static Sample EvalBands(float u, float v)
        {
            float s = Wrap(v + 0.08f * (Fbm(u, v, 3, 3, 501) - 0.5f) + 0.025f * (Fbm(u, v, 9, 2, 503) - 0.5f) + 0.004f * (Value(u, v, 24, 8, 502) - 0.5f));
            int lo = 0, hi = BandEdges.Length - 1;
            while (hi - lo > 1) { int mid = (lo + hi) / 2; if (BandEdges[mid] <= s) lo = mid; else hi = mid; }
            int i = lo;
            float th = BandEdges[i + 1] - BandEdges[i], f = (s - BandEdges[i]) / th;
            float hd = Hash(i, 1, 511), crumb = Value(u, v, 40, 40, 512) - 0.5f + 0.6f * (Value(u, v, 110, 110, 573) - 0.5f), pinch = 0.35f + 1.3f * Fbm(u, v + 0.37f * i, 7, 2, 571), keep = 0.25f + 0.75f * Smooth(0.3f, 0.6f, Fbm(u, v + 0.53f * i, 5, 3, 572));
            float under = 1 - Smooth(0, (0.35f + 0.15f * crumb) * pinch, f), prof = (1 - under * under) * (1 - Smooth(1 - (0.28f - 0.1f * crumb) * pinch, 1, f)) * keep;
            float h = -0.0045f + prof * (0.0015f + 0.0035f * hd + 0.001f * (1 - hd) * crumb);
            float tone = 0.25f + 0.5f * Hash(i, 3, 511) + 0.3f * (Value(u, v, 5, 3, 541) - 0.5f) - 0.25f * under * under;
            if (th > 0.035f && Hash(i, 4, 511) < 0.6f)
            {
                const int lines = 160;
                float tilt = MathF.Round((Hash(i, 5, 511) - 0.5f) * 1.2f * lines) / lines;
                float lc = (s + tilt * u) * lines + 3f * (Fbm(u, v, 10, 2, 521) - 0.5f) + 0.8f * (Value(u, v, 40, 40, 522) - 0.5f);
                float line = Smooth(0.72f, 0.95f, lc - MathF.Floor(lc)) * Smooth(0.35f, 0.7f, Fbm(u, v, 12, 2, 531));
                h -= 0.0006f * line;
                tone -= 0.12f * line;
            }
            float sand = Value(u, v, 256, 256, 581) - 0.5f;
            tone += 0.16f * sand;
            h += 0.0003f * sand;
            float d = MathF.Min(f, 1 - f) * th, blot = Fbm(u, v, 5, 3, 561);
            float stain = 0.9f * (1 - Smooth(0, 0.012f, d)) * Smooth(0.3f, 0.65f, blot) + 0.3f * Smooth(0.6f, 0.8f, Fbm(u, v, 4, 3, 563)) + (Hash(i, 6, 511) < 0.2f ? 0.35f : 0);
            for (int k = 0; k < 3; k++)
            {
                if (Hash(i + 97 * k, 7, 553) > 0.55f) continue;
                float du = u - Hash(k, 1, 552) + 0.012f * (Fbm(u, v, 4, 3, 554 + k) - 0.5f);
                du = MathF.Abs(du - MathF.Round(du));
                float w = 0.002f + 0.003f * Value(u, v, 8, 30, 556);
                h -= 0.004f * (1 - Smooth(0, 3 * w, du));
                tone *= Smooth(0.3f * w, 1.5f * w, du) * 0.8f + 0.2f;
                stain += 0.4f * (1 - Smooth(w, 5 * w, du));
            }
            return new Sample { H = h, B = Math.Clamp(tone, 0, 1), A = Math.Clamp(stain, 0, 1) };
        }

        static Sample EvalCracks(float u, float v)
        {
            const int p = 3;
            float wu = u + 0.14f / p * (Fbm(u, v, 8, 3, 601) - 0.5f), wv = v + 0.14f / p * (Fbm(u, v, 8, 3, 611) - 0.5f);
            Voronoi(wu, wv, p, 621, out _, out float edge, out int a, out int b);
            float em = edge / p * TileM[Cracks], w = 0.003f + 0.004f * Value(u, v, 24, 24, 631);
            return new Sample { H = -0.008f * (1 - Smooth(0, 1.8f * w, em)), B = 1 - Smooth(0.3f * w, w, em), A = Hash(Math.Min(a, b), Math.Max(a, b), 641) };
        }

        static Sample EvalPolygons(float u, float v)
        {
            float crumb = Value(u, v, 90, 90, 633);
            float w = 0.0025f + 0.004f * Value(u, v, 20, 20, 631) + 0.002f * Smooth(0.5f, 0.8f, Value(u, v, 60, 60, 632));
            float h = 0, b = 0;
            for (int k = 0; k < 3; k++)
            {
                int p = k == 0 ? 3 : k == 1 ? 7 : 13;
                float wu = u + (0.22f * (Fbm(u, v, 4, 4, 601 + k) - 0.5f) + 0.05f * (Fbm(u, v, 32, 2, 602 + k) - 0.5f)) / p;
                float wv = v + (0.22f * (Fbm(u, v, 4, 4, 611 + k) - 0.5f) + 0.05f * (Fbm(u, v, 32, 2, 612 + k) - 0.5f)) / p;
                Voronoi(wu, wv, p, 621 + 4 * k, out _, out float e, out int a, out int c);
                float odds = k == 0 ? 0.78f : k == 1 ? 0.4f : 0.25f, region = k == 0 ? 1 : Smooth(0.3f + 0.1f * k, 0.6f + 0.1f * k, Fbm(u, v, 3, 2, 637 + k));
                float keep = (Hash(Math.Min(a, c), Math.Max(a, c), 641 + k) < odds ? 1 : 0) * region * (k == 0 ? 1 : Smooth(0.15f, 0.4f, Value(u, v, 8 + 6 * k, 8 + 6 * k, 636 + k)));
                float em = e / p, wk = w * (k == 0 ? 1 : k == 1 ? 0.7f : 0.45f);
                float core = keep * (1 - Smooth(0.3f * wk, wk, em)), halo = keep * (1 - Smooth(wk, 3.5f * wk, em));
                h -= keep * (k == 0 ? 0.012f : 0.007f) * (1 - Smooth(0, 1.6f * wk, em)) + 0.004f * halo * crumb;
                b = Math.Max(b, Math.Max(core, 0.3f * halo * (0.5f + crumb)));
            }
            return new Sample { H = h, B = b, A = 0 };
        }

        static Sample EvalStreaks(float u, float v)
        {
            float wu = u + 0.03f * (Fbm(u, v, 3, 3, 701) - 0.5f) + 0.006f * (Value(u, v, 6, 24, 702) - 0.5f);
            float n = 0.55f * Value(wu, v, 17, 3, 711) + 0.3f * Value(wu, v, 43, 5, 712) + 0.15f * Value(wu, v, 97, 7, 714);
            float uneven = Fbm(u, v, 3, 2, 713) * Smooth(0.25f, 0.7f, Value(wu, v, 11, 4, 715));
            float dark = Smooth(0.45f, 0.8f, n) * Math.Clamp(1.6f * uneven - 0.2f, 0, 1);
            float light = Smooth(0.55f, 0.8f, 0.6f * Value(wu, v, 23, 3, 721) + 0.4f * Value(wu, v, 51, 5, 723)) * Smooth(0.35f, 0.65f, Fbm(u, v, 3, 2, 722)) * (1 - dark);
            return new Sample { H = 0, B = dark, A = light };
        }
    }
}
