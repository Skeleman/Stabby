using System;

namespace Stabby.World
{
    public static class RockPatterns
    {
        public const int Size = 512;
        public const int Detail = 0, Speckle = 1, Pits = 2, Laminae = 3, Bands = 4, Cracks = 5, Streaks = 6;
        public static readonly string[] Globals = { "_StabbyRockDetailTex", "_StabbyPatSpeckle", "_StabbyPatPits", "_StabbyPatLaminae", "_StabbyPatBands", "_StabbyPatCracks", "_StabbyPatStreaks" };
        public static readonly float[] TileM = { 2f, 0.5f, 1f, 1f, 1f, 2f, 1f };
        public static readonly float[] SlopeRange = { 4f, 1f, 2f, 2f, 1f, 2f, 1f };

        struct Sample
        {
            public float H, B, A;
        }

        public static uint Pixel(int pattern, int x, int y, int size)
        {
            float u = (x + 0.5f) / size, v = (y + 0.5f) / size, e = 0.5f / size;
            var s = Eval(pattern, u, v);
            float hx = Eval(pattern, Wrap(u + e), v).H - Eval(pattern, Wrap(u - e), v).H;
            float hy = Eval(pattern, u, Wrap(v + e)).H - Eval(pattern, u, Wrap(v - e)).H;
            float k = 1f / (2 * e * TileM[pattern] * SlopeRange[pattern]);
            return Pack(0.5f + 0.5f * hx * k, 0.5f + 0.5f * hy * k, s.B, s.A);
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
            _ => EvalStreaks(u, v),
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
            Voronoi(wu, wv, 76, 211, out _, out float ea, out int ia, out _);
            Voronoi(wu, wv, 28, 221, out _, out float eb, out int ib, out _);
            float r = Hash(ia, 1, 231), h = Hash(ia, 2, 231), light, pink = 0;
            bool big = Hash(ib, 1, 241) < 0.28f && eb > 0.04f;
            if (big)
            {
                light = 0.6f + 0.1f * Hash(ib, 2, 241);
                pink = Hash(ib, 3, 241) < 0.6f ? 0.7f + 0.3f * Hash(ib, 4, 241) : 0.1f;
            }
            else if (r < 0.24f) light = 0.06f + 0.1f * h;
            else if (r < 0.55f) light = 0.68f + 0.15f * h;
            else { light = 0.5f + 0.15f * h; pink = Hash(ia, 3, 231) < 0.35f ? 0.5f + 0.3f * Hash(ia, 4, 231) : 0; }
            light += 0.1f * (Value(u, v, 300, 300, 251) - 0.5f);
            float height = 0.0005f * (big ? Hash(ib, 5, 241) : h) - 0.0004f * (1 - Smooth(0, 0.12f, big ? eb : ea));
            if (!big && Hash(ia, 5, 231) < 0.05f)
            {
                height -= 0.0012f * Smooth(0, 0.2f, ea);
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

        static Sample EvalBands(float u, float v)
        {
            const int sets = 16, lines = 120;
            float s = v * sets + 0.45f * (Fbm(u, v, 2, 2, 501) - 0.5f);
            int i = Mod((int)MathF.Floor(s), sets);
            float fs = s - MathF.Floor(s);
            float tilt = MathF.Round((Hash(i, 1, 511) - 0.5f) * 0.9f * lines) / lines;
            float lc = (v + tilt * u) * lines + 0.25f * (Value(u, v, 40, 40, 521) - 0.5f);
            float fl = lc - MathF.Floor(lc);
            float line = Smooth(0.72f, 0.95f, fl) * (0.4f + 0.6f * Value(u, v, 12, 24, 531));
            float h = -0.004f * (1 - Smooth(0, 0.1f, fs)) - 0.0025f * Hash(i, 2, 511) - 0.0005f * line;
            float tone = Hash(i, 3, 511) + (Hash(Mod(i + 1, sets), 3, 511) - Hash(i, 3, 511)) * Smooth(0.75f, 1, fs) + 0.35f * (Value(u, v, 5, 3, 541) - 0.5f);
            return new Sample { H = h, B = Math.Clamp(tone, 0, 1), A = line };
        }

        static Sample EvalCracks(float u, float v)
        {
            const int p = 6;
            float wu = u + 0.14f / p * (Fbm(u, v, 8, 3, 601) - 0.5f), wv = v + 0.14f / p * (Fbm(u, v, 8, 3, 611) - 0.5f);
            Voronoi(wu, wv, p, 621, out _, out float edge, out int a, out int b);
            float em = edge / p * TileM[Cracks], w = 0.003f + 0.004f * Value(u, v, 24, 24, 631);
            return new Sample { H = -0.008f * (1 - Smooth(0, 1.8f * w, em)), B = 1 - Smooth(0.3f * w, w, em), A = Hash(Math.Min(a, b), Math.Max(a, b), 641) };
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
