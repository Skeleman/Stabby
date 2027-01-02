using System;

namespace Stabby.World
{
    public static class LeafCells
    {
        public const int Across = 4, BroadLeaves = 0, Needles = 1, ShrubLeaves = 2, Reeds = 3, Fronds = 4, Blooms = 5, Lances = 6, Feathers = 7, Rounds = 8, Tufts = 9, Spikes = 10, Sprays = 11, Fans = 12, Paddles = 13;
        public static readonly string[] Names = { "broad", "needle", "shrub", "reed", "frond", "bloom", "lance", "feather", "round", "tuft", "spike", "spray", "fan", "paddle" };
    }

    public static class LeafAtlas
    {
        public const int Size = 2048;
        const float ShadeRange = 1.5f;

        sealed class Canvas
        {
            public readonly int Side, Cell;
            public readonly float[] Shade, Hue, Twig, Alpha;
            public int Ox, Oy;
            public uint Seed;
            public float Petal;

            public Canvas(int side)
            {
                Side = side;
                Cell = side / LeafCells.Across;
                Shade = new float[side * side];
                Hue = new float[side * side];
                Twig = new float[side * side];
                Alpha = new float[side * side];
            }

            public void Stroke(float x0, float y0, float x1, float y1, float r0, float r1, float shade)
            {
                float lx = x1 - x0, ly = y1 - y0, len2 = Math.Max(lx * lx + ly * ly, 1e-8f);
                float pad = Math.Max(r0, r1) + 2f / Cell;
                Box(Math.Min(x0, x1) - pad, Math.Min(y0, y1) - pad, Math.Max(x0, x1) + pad, Math.Max(y0, y1) + pad, (x, y, i) =>
                {
                    float s = Math.Max(0, Math.Min(1, ((x - x0) * lx + (y - y0) * ly) / len2));
                    float dx = x - x0 - lx * s, dy = y - y0 - ly * s;
                    float r = r0 + (r1 - r0) * s;
                    float off = (float)Math.Sqrt(dx * dx + dy * dy);
                    float c = Coverage(off - r);
                    if (c <= 0) return;
                    float across = r > 0 ? dx * -ly + dy * lx : 0;
                    float lit = shade * (across > 0 ? 1.08f : 0.86f);
                    Put(i, c, lit, 0.5f, 1);
                });
            }

            public void Leaf(float bx, float by, float dirX, float dirY, float length, float halfWidth, float skew, float round, float serrate, float shade, float hue, float veins) =>
                Leaf(bx, by, dirX, dirY, length, halfWidth, skew, round, serrate, shade, hue, veins, 0, 0);

            public void Leaf(float bx, float by, float dirX, float dirY, float length, float halfWidth, float skew, float round, float serrate, float shade, float hue, float veins, float lobes, float lobeDepth)
            {
                float il = 1f / Math.Max((float)Math.Sqrt(dirX * dirX + dirY * dirY), 1e-6f);
                float fx = dirX * il, fy = dirY * il;
                float pad = halfWidth + 2f / Cell;
                float tx = bx + fx * length, ty = by + fy * length;
                uint seed = Seed++;
                Box(Math.Min(bx, tx) - pad, Math.Min(by, ty) - pad, Math.Max(bx, tx) + pad, Math.Max(by, ty) + pad, (x, y, i) =>
                {
                    float px = x - bx, py = y - by;
                    float s = (px * fx + py * fy) / length;
                    float t = px * -fy + py * fx;
                    if (s < -0.02f || s > 1.02f) return;
                    float sc = Math.Max(0, Math.Min(1, s));
                    float w = halfWidth * (float)FMath.Pow(Math.Max(0, Math.Sin(Math.PI * FMath.Pow(sc, skew))), round);
                    if (serrate > 0) w *= 1f - serrate * Math.Abs((float)Math.Sin(sc * 38f));
                    if (lobes > 0)
                    {
                        float ph = (float)Math.PI * (lobes * sc + (t > 0 ? 0.5f : 0f) + 0.25f);
                        float sinus = (float)FMath.Pow(Math.Abs(Math.Cos(ph)), 5);
                        w *= 1f - lobeDepth * sinus * Math.Min(1, sc * 5f) * Math.Min(1, (1 - sc) * 4f);
                    }
                    float edge = Math.Abs(t) - w;
                    float ends = Math.Max(-s, s - 1) * length;
                    float c = Coverage(Math.Max(edge, ends));
                    if (c <= 0) return;
                    float across = Math.Abs(t) / Math.Max(w, 1e-5f);
                    float rib = (float)FMath.Exp(-across * across * 90f);
                    float lateral = 0;
                    if (veins > 0)
                    {
                        float ph = sc * 9f - across * 2.2f;
                        float f = ph - (float)Math.Floor(ph);
                        lateral = (float)FMath.Exp(-(f - 0.5f) * (f - 0.5f) * 140f) * (1 - across) * veins;
                    }
                    float grain = Noise.Gradient(seed, x * 90f, y * 90f) * 0.08f + Noise.Gradient(seed ^ 0x9E37u, x * 260f, y * 260f) * 0.05f;
                    float rim = 0.82f + 0.18f * Math.Min(1, (1 - across) * 4f);
                    float fold = t > 0 ? 1.06f : 0.9f;
                    float lit = shade * fold * rim * (0.84f + 0.2f * sc) * (1 + grain) + 0.1f * rib + 0.06f * lateral;
                    Put(i, c, lit, hue + 0.04f * rib, Petal);
                });
            }

            float Coverage(float edgeCells) => Math.Max(0, Math.Min(1, 0.5f - edgeCells * Cell));

            void Put(int i, float c, float shade, float hue, float twig)
            {
                float keep = 1 - c;
                Shade[i] = Shade[i] * keep + shade * c;
                Hue[i] = Hue[i] * keep + hue * c;
                Twig[i] = Twig[i] * keep + twig * c;
                Alpha[i] = c + Alpha[i] * keep;
            }

            void Box(float x0, float y0, float x1, float y1, Action<float, float, int> paint)
            {
                int ix0 = Math.Max(0, (int)(x0 * Cell)), iy0 = Math.Max(0, (int)(y0 * Cell));
                int ix1 = Math.Min(Cell - 1, (int)(x1 * Cell) + 1), iy1 = Math.Min(Cell - 1, (int)(y1 * Cell) + 1);
                for (int y = iy0; y <= iy1; y++)
                    for (int x = ix0; x <= ix1; x++)
                        paint((x + 0.5f) / Cell, (y + 0.5f) / Cell, (Oy + y) * Side + Ox + x);
            }
        }

        public static void Fill(int size, Span<uint> pixels)
        {
            var cv = new Canvas(size);
            for (int cell = 0; cell < LeafCells.Across * LeafCells.Across; cell++)
            {
                cv.Ox = (cell % LeafCells.Across) * cv.Cell;
                cv.Oy = (cell / LeafCells.Across) * cv.Cell;
                cv.Seed = (uint)(cell * 977 + 13);
                var rng = new Rng(Rng.Mix(0xA7F00D5EEDUL + (ulong)cell));
                if (cell == LeafCells.BroadLeaves) Broad(cv, ref rng);
                else if (cell == LeafCells.Needles) Needles(cv, ref rng);
                else if (cell == LeafCells.ShrubLeaves) Shrub(cv, ref rng);
                else if (cell == LeafCells.Reeds) Reeds(cv, ref rng);
                else if (cell == LeafCells.Fronds) Frond(cv, ref rng);
                else if (cell == LeafCells.Blooms) Blooms(cv, ref rng);
                else if (cell == LeafCells.Lances) Lances(cv, ref rng);
                else if (cell == LeafCells.Feathers) Feathers(cv, ref rng);
                else if (cell == LeafCells.Rounds) Rounds(cv, ref rng);
                else if (cell == LeafCells.Tufts) Tufts(cv, ref rng);
                else if (cell == LeafCells.Spikes) Spikes(cv, ref rng);
                else if (cell == LeafCells.Sprays) Spray(cv, ref rng);
                else if (cell == LeafCells.Fans) Fan(cv, ref rng);
                else if (cell == LeafCells.Paddles) Paddle(cv, ref rng);
            }
            Mips(cv, pixels);
        }

        static void Twig(Canvas cv, ref Rng rng, float x0, float y0, float x1, float y1, float bow, float r0, float r1, int pieces, float[] xs, float[] ys)
        {
            float nx = -(y1 - y0), ny = x1 - x0;
            float px = x0, py = y0;
            for (int k = 1; k <= pieces; k++)
            {
                float s = k / (float)pieces;
                float b = bow * 4 * s * (1 - s);
                float qx = x0 + (x1 - x0) * s + nx * b, qy = y0 + (y1 - y0) * s + ny * b;
                cv.Stroke(px, py, qx, qy, r0 + (r1 - r0) * (s - 1f / pieces), r0 + (r1 - r0) * s, rng.Range(0.55f, 0.7f));
                px = qx; py = qy;
            }
            for (int k = 0; k < xs.Length; k++)
            {
                float s = k / (float)(xs.Length - 1);
                float b = bow * 4 * s * (1 - s);
                xs[k] = x0 + (x1 - x0) * s + nx * b;
                ys[k] = y0 + (y1 - y0) * s + ny * b;
            }
        }

        static void Broad(Canvas cv, ref Rng rng)
        {
            var xs = new float[9];
            var ys = new float[9];
            Twig(cv, ref rng, 0.5f, 0.0f, 0.5f, 0.56f, 0.05f, 0.012f, 0.005f, 8, xs, ys);
            for (int b = 0; b < 2; b++)
            {
                var sx = new float[5];
                var sy = new float[5];
                float dir = b == 0 ? -1 : 1;
                int k = 3 + b;
                Twig(cv, ref rng, xs[k], ys[k], xs[k] + dir * 0.18f, ys[k] + 0.2f, -dir * 0.06f, 0.007f, 0.004f, 4, sx, sy);
                OakCluster(cv, ref rng, sx[4], sy[4], dir * 0.75f, 0.75f, 4);
                OakLeaf(cv, ref rng, sx[2], sy[2], -dir * 0.3f, 1, 0.16f);
            }
            for (int k = 1; k < 7; k += 2)
                OakLeaf(cv, ref rng, xs[k], ys[k], (k % 4 == 1 ? -1 : 1) * 0.9f, 0.6f, 0.17f);
            OakCluster(cv, ref rng, xs[8], ys[8], 0.05f, 1, 5);
        }

        static void OakCluster(Canvas cv, ref Rng rng, float x, float y, float dirX, float dirY, int count)
        {
            float baseAng = (float)Math.Atan2(dirX, dirY);
            for (int n = 0; n < count; n++)
            {
                float a = baseAng + (n - (count - 1) * 0.5f) * 0.62f + rng.Range(-0.12f, 0.12f);
                float len = rng.Range(0.19f, 0.24f) * (n == count / 2 ? 1.1f : 1f);
                OakLeaf(cv, ref rng, x, y, (float)Math.Sin(a), (float)Math.Cos(a), len);
            }
        }

        static void OakLeaf(Canvas cv, ref Rng rng, float x, float y, float dx, float dy, float len)
        {
            float il = 1f / (float)Math.Sqrt(dx * dx + dy * dy);
            dx *= il; dy *= il;
            float stalk = 0.018f;
            cv.Stroke(x, y, x + dx * stalk, y + dy * stalk, 0.003f, 0.0025f, 0.6f);
            cv.Leaf(x + dx * stalk, y + dy * stalk, dx, dy, len, len * rng.Range(0.34f, 0.4f), 1.35f, 0.7f, 0, rng.Range(0.76f, 1.04f), rng.Range(0.47f, 0.53f), 0.8f, rng.Range(3.6f, 4.6f), rng.Range(0.5f, 0.62f));
        }

        static void Needles(Canvas cv, ref Rng rng)
        {
            var xs = new float[33];
            var ys = new float[33];
            Twig(cv, ref rng, 0.5f, 0.0f, 0.5f, 0.92f, 0.03f, 0.011f, 0.004f, 10, xs, ys);
            for (int side = 0; side < 2; side++)
            {
                var sx = new float[5];
                var sy = new float[5];
                float at = 0.3f + 0.25f * side;
                int k0 = (int)(at * 32);
                float dir = side == 0 ? -1 : 1;
                Twig(cv, ref rng, xs[k0], ys[k0], xs[k0] + dir * 0.3f, ys[k0] + 0.38f, -dir * 0.05f, 0.006f, 0.003f, 5, sx, sy);
                for (int n = 0; n < 60; n++)
                {
                    float s = rng.Range(0.05f, 1f) * 4f;
                    int a = Math.Min(3, (int)s);
                    float f = s - a;
                    float bx = sx[a] + (sx[a + 1] - sx[a]) * f, by = sy[a] + (sy[a + 1] - sy[a]) * f;
                    float lr = rng.NextFloat() < 0.5f ? -1 : 1;
                    float ang = rng.Range(0.5f, 1.1f);
                    float tx = sx[4] - sx[0], ty = sy[4] - sy[0];
                    float tl = (float)Math.Sqrt(tx * tx + ty * ty);
                    tx /= tl; ty /= tl;
                    float c = (float)Math.Cos(ang), sn = (float)Math.Sin(ang) * lr;
                    cv.Leaf(bx, by, tx * c - ty * sn, tx * sn + ty * c, rng.Range(0.07f, 0.11f), 0.0055f, 1, 0.25f, 0, rng.Range(0.7f, 1.05f), Hue(ref rng) - 0.05f, 0);
                }
            }
            for (int n = 0; n < 150; n++)
            {
                float s = rng.Range(0.04f, 1f);
                float fk = s * 32;
                int a = Math.Min(31, (int)fk);
                float f = fk - a;
                float bx = xs[a] + (xs[a + 1] - xs[a]) * f, by = ys[a] + (ys[a + 1] - ys[a]) * f;
                float lr = rng.NextFloat() < 0.5f ? -1 : 1;
                float ang = rng.Range(0.45f, 1.15f);
                float len = rng.Range(0.1f, 0.15f) * (1 - 0.35f * s);
                cv.Leaf(bx, by, lr * (float)Math.Sin(ang), (float)Math.Cos(ang), len, 0.0065f, 1, 0.25f, 0, rng.Range(0.68f, 1.05f), Hue(ref rng) - 0.05f, 0);
            }
        }

        static void Shrub(Canvas cv, ref Rng rng)
        {
            var main = new float[9];
            var mainY = new float[9];
            Twig(cv, ref rng, 0.5f, 0.0f, 0.48f, 0.78f, -0.05f, 0.011f, 0.004f, 8, main, mainY);
            for (int b = 0; b < 2; b++)
            {
                var bx = new float[6];
                var by = new float[6];
                float dir = b == 0 ? -1 : 1;
                int k = 3 + b;
                Twig(cv, ref rng, main[k], mainY[k], main[k] + dir * 0.3f, mainY[k] + 0.4f, dir * 0.04f, 0.007f, 0.003f, 5, bx, by);
                ShrubLeaves(cv, ref rng, bx, by, 9);
            }
            ShrubLeaves(cv, ref rng, main, mainY, 14);
        }

        static void ShrubLeaves(Canvas cv, ref Rng rng, float[] xs, float[] ys, int count)
        {
            for (int n = 0; n < count; n++)
            {
                float s = rng.Range(0.15f, 1f) * (xs.Length - 1);
                int a = Math.Min(xs.Length - 2, (int)s);
                float f = s - a;
                float bx = xs[a] + (xs[a + 1] - xs[a]) * f, by = ys[a] + (ys[a + 1] - ys[a]) * f;
                float lr = n % 2 == 0 ? -1 : 1;
                float ang = rng.Range(0.35f, 1.1f);
                float len = rng.Range(0.12f, 0.17f);
                cv.Leaf(bx, by, lr * (float)Math.Sin(ang), (float)Math.Cos(ang), len, len * rng.Range(0.26f, 0.32f), 0.85f, 0.75f, 0, rng.Range(0.7f, 1.05f), Hue(ref rng), 0.6f);
            }
        }

        static void Sprig(Canvas cv, ref Rng rng, float[] xs, float[] ys, int count, float from, float openLo, float openHi, float lenLo, float lenHi, float slimLo, float slimHi, float skew, float round, float serrate)
        {
            int last = xs.Length - 1;
            for (int n = 0; n < count; n++)
            {
                float s = (from + (1f - from) * (n + rng.NextFloat()) / count) * last;
                int a = Math.Min(last - 1, (int)s);
                float f = s - a, tx = xs[a + 1] - xs[a], ty = ys[a + 1] - ys[a];
                float open = (n % 2 == 0 ? -1 : 1) * rng.Range(openLo, openHi), len = rng.Range(lenLo, lenHi);
                cv.Leaf(xs[a] + tx * f, ys[a] + ty * f, tx - ty * open, ty + tx * open, len, len * rng.Range(slimLo, slimHi), skew, round, serrate, rng.Range(0.7f, 1.05f), Hue(ref rng), 0.6f);
            }
        }

        static void Lances(Canvas cv, ref Rng rng)
        {
            var xs = new float[13];
            var ys = new float[13];
            Twig(cv, ref rng, 0.5f, 0f, 0.5f, 0.85f, 0.05f, 0.007f, 0.0025f, 12, xs, ys);
            for (int b = 0; b < 6; b++)
            {
                var sx = new float[7];
                var sy = new float[7];
                float dir = b % 2 == 0 ? -1 : 1;
                int k = 1 + b + b / 2;
                Twig(cv, ref rng, xs[k], ys[k], xs[k] + dir * (0.27f - 0.025f * b), ys[k] + 0.33f - 0.02f * b, -dir * 0.05f, 0.004f, 0.002f, 6, sx, sy);
                Sprig(cv, ref rng, sx, sy, 15, 0.12f, 0.25f, 0.8f, 0.1f, 0.14f, 0.085f, 0.11f, 0.85f, 0.8f, 0);
            }
            Sprig(cv, ref rng, xs, ys, 26, 0.05f, 0.3f, 0.9f, 0.1f, 0.14f, 0.085f, 0.11f, 0.85f, 0.8f, 0);
        }

        static void Feathers(Canvas cv, ref Rng rng)
        {
            var xs = new float[17];
            var ys = new float[17];
            Twig(cv, ref rng, 0.5f, 0f, 0.5f, 0.88f, 0.03f, 0.008f, 0.003f, 16, xs, ys);
            for (int k = 1; k < 17; k++)
            {
                var sx = new float[7];
                var sy = new float[7];
                float dir = k % 2 == 0 ? -1 : 1, s = k / 16f, len = (0.24f + 0.56f * s * (1f - s)) * (1f - 0.55f * s * s) * rng.Range(0.9f, 1.1f);
                Twig(cv, ref rng, xs[k], ys[k], xs[k] + dir * len * 0.9f, ys[k] + len * rng.Range(0.3f, 0.55f), -dir * 0.06f, 0.0032f, 0.0015f, 6, sx, sy);
                Sprig(cv, ref rng, sx, sy, 30, 0.02f, 1f, 1.8f, 0.042f, 0.06f, 0.1f, 0.13f, 1f, 0.5f, 0);
            }
            Sprig(cv, ref rng, xs, ys, 30, 0.1f, 0.9f, 1.6f, 0.045f, 0.06f, 0.1f, 0.13f, 1f, 0.5f, 0);
        }

        static void Spray(Canvas cv, ref Rng rng)
        {
            var xs = new float[9];
            var ys = new float[9];
            Twig(cv, ref rng, 0.5f, 0f, 0.47f, 0.78f, 0.09f, 0.007f, 0.0025f, 8, xs, ys);
            for (int b = 0; b < 5; b++)
            {
                var sx = new float[7];
                var sy = new float[7];
                float dir = b % 2 == 0 ? -1 : 1, len = rng.Range(0.28f, 0.4f) * (1f - 0.07f * b);
                int k = 1 + b + b / 2;
                Twig(cv, ref rng, xs[k], ys[k], xs[k] + dir * len, ys[k] + len * rng.Range(0.3f, 0.9f), dir * rng.Range(-0.1f, 0.1f), 0.0045f, 0.002f, 6, sx, sy);
                for (int c = 0; c < 2; c++)
                {
                    var tx = new float[4];
                    var ty = new float[4];
                    float off = c == 0 ? 1 : -1, run = rng.Range(0.12f, 0.19f);
                    int j = 2 + 2 * c;
                    Twig(cv, ref rng, sx[j], sy[j], sx[j] + dir * run * (0.5f - 0.4f * off), sy[j] + run * (0.5f + 0.5f * off), 0.05f * off, 0.003f, 0.0015f, 3, tx, ty);
                    Sprig(cv, ref rng, tx, ty, 16, 0.1f, 0.8f, 2f, 0.034f, 0.052f, 0.19f, 0.26f, 0.8f, 0.6f, 0);
                }
                Sprig(cv, ref rng, sx, sy, 32, 0.12f, 0.8f, 2f, 0.034f, 0.052f, 0.19f, 0.26f, 0.8f, 0.6f, 0);
            }
            Sprig(cv, ref rng, xs, ys, 30, 0.25f, 0.8f, 2f, 0.034f, 0.052f, 0.19f, 0.26f, 0.8f, 0.6f, 0);
        }

        static void Fan(Canvas cv, ref Rng rng)
        {
            const int blades = 27;
            const float turnX = 0.179786f, turnY = 0.983706f;
            float ax = 0.711473f, ay = -0.702713f;
            cv.Stroke(0.5f, 0f, 0.5f, 0.31f, 0.011f, 0.008f, 0.7f);
            for (int k = 0; k < blades; k++)
            {
                if (k > 0 && k % 2 == 0)
                {
                    float nx = ax * turnY - ay * turnX;
                    ay = ay * turnY + ax * turnX;
                    ax = nx;
                }
                float u = 1f - 2f * (k / 2) / (blades - 1f), side = k % 2 == 0 ? 1 : -1;
                float len = (0.68f - 0.28f * u) * rng.Range(0.92f, 1f);
                cv.Leaf(0.5f, 0.3f, side * ax, ay, len, len * 0.056f, 0.72f, 0.5f, 0, rng.Range(0.78f, 1.04f), Hue(ref rng), 0);
            }
        }

        static void Paddle(Canvas cv, ref Rng rng)
        {
            cv.Leaf(0.5f, 0.06f, 0f, 1f, 0.93f, 0.4f, 0.78f, 0.62f, 0, 0.92f, 0.5f, 1f, 5f, 0.1f);
            cv.Stroke(0.5f, 0f, 0.5f, 0.08f, 0.02f, 0.014f, 0.8f);
            cv.Leaf(0.5f, 0.04f, 0f, 1f, 0.9f, 0.012f, 0.6f, 0.3f, 0, 1.18f, 0.56f, 0);
        }

        static void Rounds(Canvas cv, ref Rng rng)
        {
            var xs = new float[9];
            var ys = new float[9];
            Twig(cv, ref rng, 0.5f, 0f, 0.5f, 0.82f, 0.07f, 0.006f, 0.002f, 8, xs, ys);
            for (int k = 1; k < 8; k++)
            {
                var sx = new float[5];
                var sy = new float[5];
                float dir = k % 2 == 0 ? -1 : 1, s = k / 8f, len = (0.16f + 0.9f * s * (1f - s)) * rng.Range(0.75f, 1.15f);
                Twig(cv, ref rng, xs[k], ys[k], xs[k] + dir * len, ys[k] + len * rng.Range(0.1f, 0.7f), dir * 0.05f, 0.0035f, 0.0015f, 4, sx, sy);
                Sprig(cv, ref rng, sx, sy, 7, 0.25f, 0.7f, 2f, 0.08f, 0.105f, 0.36f, 0.42f, 0.7f, 0.75f, 0.12f);
            }
            Sprig(cv, ref rng, xs, ys, 11, 0.3f, 0.7f, 2f, 0.08f, 0.105f, 0.36f, 0.42f, 0.7f, 0.75f, 0.12f);
        }

        static void Reeds(Canvas cv, ref Rng rng)
        {
            for (int k = 0; k < 15; k++)
            {
                float bx = rng.Range(0.12f, 0.88f), lean = (bx - 0.5f) * rng.Range(0.25f, 0.6f) + rng.Range(-0.08f, 0.08f);
                float len = rng.Range(0.55f, 0.97f);
                cv.Leaf(bx, 0f, lean, 1f, len, rng.Range(0.009f, 0.017f), 0.45f, 0.35f, 0, rng.Range(0.62f, 1f), Hue(ref rng), 0.4f);
            }
            for (int k = 0; k < 3; k++)
            {
                float bx = 0.3f + 0.2f * k + rng.Range(-0.06f, 0.06f), lean = rng.Range(-0.06f, 0.06f), top = rng.Range(0.78f, 0.95f);
                float hx = bx + lean * top, head = rng.Range(0.1f, 0.15f), r = rng.Range(0.014f, 0.019f);
                cv.Leaf(bx, 0f, lean, 1f, top, 0.0045f, 1f, 0.05f, 0, rng.Range(0.7f, 0.9f), Hue(ref rng), 0);
                cv.Stroke(hx - lean * head, top - head, hx, top - 0.01f, r * 0.85f, r, rng.Range(0.5f, 0.68f));
                cv.Stroke(hx, top - 0.01f, hx + lean * 0.05f, Math.Min(0.995f, top + 0.05f), 0.003f, 0.0015f, 0.6f);
            }
        }

        static void Frond(Canvas cv, ref Rng rng)
        {
            int pairs = 22;
            float bow = rng.Range(-0.03f, 0.03f);
            for (int k = 0; k < 12; k++)
            {
                float a = k / 12f, b = (k + 1) / 12f;
                cv.Leaf(0.5f + bow * 4f * a * (1 - a), a * 0.97f, bow * 4f * (1 - 2 * a) * 0.97f, 0.97f, 0.97f / 12f + 0.004f, 0.0075f * (1.1f - a), 1f, 0.05f, 0, 0.62f, 0.44f, 0);
            }
            for (int p = 0; p < pairs; p++)
            {
                float s = 0.05f + 0.9f * p / (pairs - 1f);
                float len = 0.44f * (float)FMath.Pow(Math.Sin(Math.PI * FMath.Pow(s, 0.75f)), 0.7f) * rng.Range(0.92f, 1.04f) + 0.02f;
                float ang = 1.22f - 0.4f * s;
                float hue = 0.47f + 0.08f * s + rng.Range(-0.03f, 0.03f);
                for (int side = -1; side <= 1; side += 2)
                {
                    float y = s * 0.97f + (side > 0 ? 0.012f : 0f), x = 0.5f + bow * 4f * s * (1 - s);
                    cv.Leaf(x, y, side * (float)Math.Sin(ang), (float)Math.Cos(ang), len, len * rng.Range(0.13f, 0.17f), 1.1f, 0.55f, 0, rng.Range(0.82f, 1.02f) - 0.12f * s, hue, 0.35f, rng.Range(7f, 10f), 0.5f);
                }
            }
        }

        static void Blooms(Canvas cv, ref Rng rng)
        {
            for (int k = 0; k < 9; k++)
            {
                float bx = rng.Range(0.1f, 0.9f), lean = (bx - 0.5f) * rng.Range(0.4f, 0.9f);
                float len = rng.Range(0.22f, 0.45f);
                cv.Leaf(bx, 0f, lean, 1f, len, rng.Range(0.012f, 0.02f), 0.6f, 0.45f, 0, rng.Range(0.6f, 0.9f), Hue(ref rng), 0.4f);
            }
            int stems = 9;
            var hx = new float[stems];
            var hy = new float[stems];
            for (int k = 0; k < stems; k++)
            {
                float bx = 0.12f + 0.76f * (k + rng.Range(0.1f, 0.9f)) / stems, lean = (bx - 0.5f) * rng.Range(0.1f, 0.35f) + rng.Range(-0.05f, 0.05f), top = rng.Range(0.62f, 0.95f);
                cv.Leaf(bx, 0f, lean, 1f, top, 0.005f, 1f, 0.05f, 0, rng.Range(0.62f, 0.82f), Hue(ref rng), 0);
                for (int l = 0; l < 2; l++)
                {
                    float at = rng.Range(0.2f, 0.55f) * top, side = l == 0 ? -1 : 1;
                    cv.Leaf(bx + lean * at, at, side * 0.8f, 0.6f, rng.Range(0.06f, 0.1f), 0.012f, 0.9f, 0.6f, 0, rng.Range(0.7f, 0.95f), Hue(ref rng), 0.3f);
                }
                hx[k] = bx + lean * top;
                hy[k] = top;
            }
            cv.Petal = 1;
            for (int k = 0; k < stems; k++)
            {
                int kind = k % 3;
                if (kind == 0)
                {
                    int n = rng.Range(11, 15);
                    float len = rng.Range(0.05f, 0.07f), turn = rng.NextFloat();
                    for (int p = 0; p < n; p++)
                    {
                        float a = 6.2831853f * (p + turn) / n, dx = (float)Math.Cos(a), dy = (float)Math.Sin(a) * 0.42f;
                        cv.Leaf(hx[k], hy[k], dx, dy, len * (0.75f + 0.25f * Math.Abs(dx)), len * 0.2f, 0.8f, 0.6f, 0, (dy > 0 ? 1.02f : 0.82f) * rng.Range(0.92f, 1.04f), 0.5f, 0.25f);
                    }
                    cv.Petal = 0;
                    cv.Leaf(hx[k] - 0.012f, hy[k], 1f, 0.05f, 0.024f, 0.009f, 1f, 0.8f, 0, 0.75f, 0.9f, 0);
                    cv.Petal = 1;
                }
                else if (kind == 1)
                {
                    for (int p = 0; p < 9; p++)
                    {
                        float y = hy[k] - 0.012f * p, w = 0.022f * (1 - p / 12f);
                        cv.Leaf(hx[k], y, -1f, 0.35f, w, w * 0.6f, 1f, 0.8f, 0, rng.Range(0.78f, 1.02f), 0.5f, 0);
                        cv.Leaf(hx[k], y - 0.004f, 1f, 0.35f, w, w * 0.6f, 1f, 0.8f, 0, rng.Range(0.78f, 1.02f), 0.5f, 0);
                    }
                }
                else
                {
                    for (int p = 0; p < 14; p++)
                    {
                        float ox = rng.Range(-0.042f, 0.042f), oy = rng.Range(-0.014f, 0.016f) - ox * ox * 5f, r = rng.Range(0.01f, 0.015f);
                        cv.Leaf(hx[k] + ox - r, hy[k] + oy, 1f, 0.1f, 2 * r, r * 0.9f, 1f, 0.9f, 0, rng.Range(0.8f, 1.05f) * (oy > 0 ? 1.05f : 0.88f), 0.5f, 0);
                    }
                }
            }
            cv.Petal = 0;
        }

        static void Blade(Canvas cv, float x, float y, float lean, float droop, float length, float halfWidth, float shade, float hue)
        {
            const int pieces = 7;
            for (int k = 0; k < pieces; k++)
            {
                float s = k / (float)pieces, run = lean + droop * s * s, rise = 1f - Math.Abs(droop) * 0.55f * s * s;
                float il = length / pieces / (float)Math.Sqrt(run * run + rise * rise), dx = run * il, dy = rise * il;
                float w = halfWidth * (float)FMath.Pow(1f - 0.94f * s, 0.7f) * (0.7f + 0.3f * Math.Min(1f, s * 5f));
                cv.Leaf(x, y, dx, dy, length / pieces * 1.12f, w, 1f, 0.08f, 0, shade * (0.8f + 0.3f * s), hue, 0);
                x += dx;
                y += dy;
            }
        }

        static void Tufts(Canvas cv, ref Rng rng)
        {
            for (int k = 0; k < 34; k++)
            {
                float side = 2f * (k + rng.NextFloat()) / 34f - 1f, tall = rng.NextFloat(), lean = 0.26f * side + rng.Range(-0.2f, 0.2f);
                bool bent = k % 4 == 1;
                float droop = bent ? (rng.NextFloat() < 0.5f ? -1f : 1f) * rng.Range(1.3f, 2f) : rng.Range(-0.35f, 0.35f) + 0.35f * side;
                float len = (0.3f + 0.58f * tall) * (1f - 0.2f * Math.Abs(lean)) * (bent ? 0.85f : 1f);
                Blade(cv, 0.5f + 0.17f * side, 0f, lean, droop, len, rng.Range(0.0055f, 0.0095f), rng.Range(0.62f, 1.02f), Hue(ref rng));
            }
            for (int k = 0; k < 5; k++)
            {
                float side = 2f * (k + rng.NextFloat()) / 5f - 1f, x = 0.5f + 0.13f * side, lean = 0.16f * side + rng.Range(-0.18f, 0.18f), top = rng.Range(0.62f, 0.96f), hue = Hue(ref rng);
                float il = 1f / (float)Math.Sqrt(1f + lean * lean), nod = lean < 0 ? -1f : 1f;
                cv.Leaf(x, 0f, lean, 1f, top, 0.004f, 1f, 0.05f, 0, rng.Range(0.75f, 0.95f), hue, 0);
                for (int p = 0; p < 12; p++)
                {
                    float at = top * (1f - 0.017f * p), turn = p % 2 == 0 ? 0.5f : -0.3f;
                    cv.Leaf(x + lean * il * at, at * il, lean + turn * nod, 1f, 0.03f + 0.0014f * p, 0.0055f, 0.8f, 0.6f, 0, rng.Range(0.9f, 1.15f), hue, 0);
                }
            }
        }

        static void Spikes(Canvas cv, ref Rng rng)
        {
            const int stems = 11;
            for (int k = 0; k < stems; k++)
            {
                float side = 2f * (k + rng.Range(0.15f, 0.85f)) / stems - 1f, x = 0.5f + 0.27f * side, lean = 0.24f * side + rng.Range(-0.06f, 0.06f);
                float top = rng.Range(0.68f, 0.96f) * (1f - 0.18f * side * side), il = 1f / (float)Math.Sqrt(1f + lean * lean), head = rng.Range(0.24f, 0.34f);
                cv.Leaf(x, 0f, lean, 1f, top, 0.0055f, 1f, 0.05f, 0, rng.Range(0.7f, 0.95f), Hue(ref rng), 0);
                cv.Petal = 1;
                for (int p = 0; p < 13; p++)
                {
                    float at = top - head * (1f - p / 12f), w = 0.03f * (1.1f - 0.6f * p / 12f);
                    for (int s = -1; s <= 1; s += 2)
                        cv.Leaf(x + lean * il * at, at * il + 0.006f * s, lean + 1.1f * s, 1f, w, w * 0.42f, 0.9f, 0.7f, 0, rng.Range(0.76f, 1.08f), 0.5f, 0);
                }
                cv.Petal = 0;
            }
        }

        static float Hue(ref Rng rng)
        {
            float h = rng.Range(0.36f, 0.64f);
            return rng.NextFloat() < 0.07f ? rng.Range(0.75f, 0.9f) : h;
        }

        static void Mips(Canvas cv, Span<uint> pixels)
        {
            int levels = 1;
            for (int s = cv.Side; s > 1; s >>= 1) levels++;
            int n = cv.Side;
            float[] r = cv.Shade, g = cv.Hue, b = cv.Twig, a = cv.Alpha;
            var target = new float[LeafCells.Across * LeafCells.Across];
            for (int level = 0; level < levels; level++)
            {
                if (level > 0)
                {
                    int m = n / 2;
                    for (int y = 0; y < m; y++)
                        for (int x = 0; x < m; x++)
                        {
                            int o = y * m + x;
                            float sa = 0, sr = 0, sg = 0, sb = 0;
                            for (int k = 0; k < 4; k++)
                            {
                                int i = (2 * y + (k >> 1)) * n + 2 * x + (k & 1);
                                sa += a[i]; sr += r[i] * a[i]; sg += g[i] * a[i]; sb += b[i] * a[i];
                            }
                            float inv = sa > 1e-5f ? 1f / sa : 0;
                            r[o] = sr * inv; g[o] = sg * inv; b[o] = sb * inv; a[o] = sa * 0.25f;
                        }
                    n = m;
                }
                var px = pixels.Slice(0, n * n);
                pixels = pixels.Slice(n * n);
                int across = LeafCells.Across, cellN = Math.Max(1, n / across);
                for (int c = 0; c < across * across; c++)
                {
                    int ox = (c % across) * cellN, oy = (c / across) * cellN;
                    if (n < across) { ox = 0; oy = 0; cellN = n; }
                    float scale = 1;
                    if (level == 0) target[c] = Covered(a, n, ox, oy, cellN, 1);
                    else
                    {
                        float lo = 0.25f, hi = 8f;
                        for (int it = 0; it < 18; it++)
                        {
                            float mid = 0.5f * (lo + hi);
                            if (Covered(a, n, ox, oy, cellN, mid) < target[c]) lo = mid; else hi = mid;
                        }
                        scale = 0.5f * (lo + hi);
                    }
                    for (int y = oy; y < oy + cellN; y++)
                        for (int x = ox; x < ox + cellN; x++)
                        {
                            int i = y * n + x;
                            px[i] = Byte(r[i] / ShadeRange) | Byte(g[i]) << 8 | Byte(b[i]) << 16 | Byte(a[i] * scale) << 24;
                        }
                    if (n < across) break;
                }
            }
        }

        static float Covered(float[] a, int n, int ox, int oy, int cellN, float scale)
        {
            int count = 0;
            for (int y = oy; y < oy + cellN; y++)
                for (int x = ox; x < ox + cellN; x++)
                    if (a[y * n + x] * scale >= 0.5f) count++;
            return count / (float)(cellN * cellN);
        }

        static uint Byte(float v) => (uint)Math.Max(0, Math.Min(255, (int)(v * 255f + 0.5f)));
    }
}
