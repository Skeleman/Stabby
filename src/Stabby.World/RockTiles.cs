using System;

namespace Stabby.World
{
    public sealed class RockTiles
    {
        public const int Size = 512, Families = 7, Pitted = 0, Bedded = 1, Flaky = 2, Grainy = 3, Blocky = 4, Rubbly = 5, Worn = 6;
        public const float TileM = 2f, SlopeRange = 2f, HeightRange = 0.08f;
        const int Fine = 2;

        public static readonly string[] Names = { "pitted", "bedded", "flaky", "grainy", "blocky", "rubbly", "worn" };

        readonly int size, N;
        readonly float Step;
        readonly Action<int, Action<int>> rows;

        sealed class Plane
        {
            public float[] H, T;
            public uint Seed;
            public float Gain = 1;
        }

        RockTiles(int size, Action<int, Action<int>> rows)
        {
            this.size = size;
            this.rows = rows;
            N = size * Fine;
            Step = TileM / N;
        }

        public static void Fill(PixelSpan pixels, int first, int size, int family, Action<int, Action<int>> rows) => new RockTiles(size, rows).Draw(pixels, first, family);

        void Draw(PixelSpan pixels, int first, int family)
        {
            var p = new Plane { H = new float[N * N], T = new float[N * N], Seed = Scramble(0x9e3779b9u * (uint)(family + 1)) };
            switch (family)
            {
                case Pitted: Pit(p); break;
                case Bedded: Bed(p); break;
                case Flaky: Flake(p); break;
                case Grainy: Grain(p); break;
                case Blocky: Block(p); break;
                case Rubbly: Rubble(p); break;
                default: Wear(p); break;
            }
            Pack(p, pixels, first);
        }

        void Pit(Plane p)
        {
            uint s = p.Seed;
            p.Gain = 1.25f;
            Each(p, (x, y, i) =>
            {
                float wx = x + 0.03f * Fbm(s ^ 1, x, y, 0.25f, 3), wy = y + 0.03f * Fbm(s ^ 2, x, y, 0.25f, 3);
                float broad = Fbm(s ^ 3, wx, wy, 0.66f, 3), fine = Fbm(s ^ 5, x, y, 0.0313f, 4), speck = 0.4f * Dust(s ^ 7, i);
                float etch = Fbm(s ^ 4, wx, wy, 0.33f, 4) + 0.5f * broad + 0.12f * fine, low = Smooth(0.05f, 0.75f, etch), skin = Smooth(-0.05f, 0.06f, Fbm(s ^ 6, wx, wy, 0.25f, 6) - 0.3f * broad);
                p.H[i] = 0.01f * broad - 0.005f * low + 0.0035f * skin + 0.0006f * fine;
                p.T[i] = 1.12f - low * (0.2f - 0.1f * speck + 0.2f * fine) + 0.07f * skin + 0.1f * fine + 0.1f * speck + 0.05f * broad;
            });
            Hollows(p, s ^ 43, 0.2f, 0.95f, 0.02f, 0.07f, 0.026f, 0.32f, s ^ 31);
            Hollows(p, s ^ 12, 0.08f, 0.9f, 0.008f, 0.042f, 0.018f, 0.34f, s ^ 32);
            Hollows(p, s ^ 13, 0.04f, 0.6f, 0.004f, 0.016f, 0.007f, 0.36f, s ^ 33);
            Hollows(p, s ^ 14, 0.0222f, 0.1f, 0.003f, 0.007f, 0.002f, 0.4f, 0);
            Shade(p, 0.024f, 0.014f, 0.6f);
            Cracks(p, s ^ 21, 4, 0.9f, 0.0018f, 0.006f, 0.6f);
        }

        void Bed(Plane p)
        {
            uint s = p.Seed;
            p.Gain = 1.15f;
            var at = new float[96];
            int n = 0, bundle = 0;
            for (float y = 0; y < TileM && n < at.Length; n++)
            {
                at[n] = y;
                float r = Unit(Scramble(s + (uint)n * 0x9e3779b9u)), q = Unit(Scramble(s ^ 77 + (uint)n));
                if (bundle == 0) bundle = q < 0.55f ? 1 : -(2 + (int)(8 * (q - 0.55f)));
                y += bundle > 0 ? 0.05f + 0.11f * r * r : 0.01f + 0.026f * r;
                bundle -= Math.Sign(bundle);
            }
            if (TileM - at[n - 1] < 0.02f) n--;
            Each(p, (x, y, i) =>
            {
                float rag = Fbm(s ^ 13, x, y, 0.05f, 3), bend = 0.06f * Fbm(s ^ 3, x, y, 1f, 2) + 0.007f * Fbm(s ^ 4, x, y, 0.25f, 3) + 0.005f * rag + 0.014f * Jag(s ^ 15, x + 0.05f * rag, 0.17f) + 0.008f * Jag(s ^ 16, x, 0.07f), yy = y + bend, lap = MathF.Floor(yy / TileM) * TileM;
                int k = Array.BinarySearch(at, 0, n, yy - lap);
                if (k < 0) k = ~k - 1;
                float lo = at[k], hi = k + 1 < n ? at[k + 1] : TileM, d = Math.Min(yy - lap - lo, hi - yy + lap), up = (yy - lap - lo) / (hi - lo);
                uint id = Scramble(s ^ 99 + (uint)k), near = yy - lap - lo < hi - yy + lap ? id : Scramble(s ^ 99 + (uint)((k + 1) % n));
                float thin = 1 - Smooth(0.03f, 0.08f, hi - lo), broad = Fbm(s ^ 8, x, y, 0.5f, 3), face = Fbm(s ^ 9, x, y, 0.1f, 5), grain = 0.16f * Dust(s ^ 12, i);
                int across = 3 + (int)(5 * Unit(Scramble(id ^ 21)));
                float run = (x + 0.02f * rag + 0.25f * (up - 0.5f) * (hi - lo)) * across / TileM + Unit(id), cut = MathF.Floor(run), part = Unit(Key(id ^ 22, (int)cut, 0, across)), slip = Unit(Key(id ^ 22, (int)cut + 1, 0, across));
                float edge = run - cut, chip = (1 - Smooth(0, 0.006f + 0.01f * part, Math.Min(edge, 1 - edge) * TileM / across)) * Smooth(0.35f, 0.6f, Unit(Scramble(Key(id ^ 23, (int)(run + 0.5f), 0, across))));
                float stand = 0.008f * (Unit(id) - 0.5f) + 0.016f * (part - 0.5f) + 0.01f * Fbm(id, x, 0.37f, 0.5f, 4) + 0.004f * (slip - part) * Smooth(0.9f, 1f, edge);
                float open = Smooth(-0.1f, 0.45f, Fbm(near ^ 5, x, 0.61f, 0.25f, 4)), wide = 0.0015f + 0.004f * open, notch = open * (1 - Smooth(0, wide, d)), worn = 1 - Smooth(0, 0.02f, d);
                float lam = Streak(s ^ 5, x, yy, 0.66f, 0.0143f, 3) * Smooth(-0.1f, 0.35f, Fbm(s ^ 6, x, y, 0.33f, 3)), sx = x + 0.06f * face + 0.08f * broad, stain = Fbm(s ^ 7, sx, yy + 0.5f * sx, 0.29f, 2) + 0.5f * Streak(s ^ 18, sx, yy, 0.125f, 0.05f, 4);
                float rust = Smooth(0.15f, 0.75f, 0.55f * thin + 0.5f * (Unit(Scramble(id ^ 24)) - 0.45f) + 0.9f * stain + 0.35f * worn * open + 0.4f * rag + 0.2f * grain);
                float scab = Smooth(0.28f, 0.4f, Fbm(s ^ 17, x, y, 0.125f, 5) + 0.12f * grain) * Smooth(0f, 0.3f, stain + 0.3f * thin);
                p.H[i] = 0.7f * (stand * (1 - 0.3f * thin) + 0.006f * broad + 0.008f * face * (1 - 0.5f * thin) + 0.0016f * rag - 0.008f * notch - 0.004f * worn * open - 0.005f * thin + 0.001f * lam - 0.005f * chip + 0.007f * (0.5f - up) * (1 - thin) + 0.0006f * grain);
                p.T[i] = (1.2f + 0.22f * (Unit(Scramble(id ^ 3)) - 0.5f) + 0.12f * (part - 0.5f) + 0.28f * lam + 0.35f * grain + 0.2f * face + 0.15f * rag) * (1 - 0.42f * rust) * (1 - 0.35f * scab) * (1 - 0.5f * notch) * (1 - 0.3f * chip);
            });
            Hollows(p, s ^ 11, 0.33f, 0.45f, 0.015f, 0.04f, 0.012f, 0.35f);
            Shade(p, 0.01f, 0.006f, 0.55f);
        }

        void Flake(Plane p)
        {
            uint s = p.Seed;
            p.Gain = 1.35f;
            Each(p, (x, y, i) => { p.H[i] = -0.02f; p.T[i] = 0.9f; });
            Plates(p, s ^ 1, 120, 0.26f, 1.5f, 0.02f, 0.12f, 0.004f, 0.012f, 0.1f, 0.014f, 0.2f);
            Plates(p, s ^ 2, 36, 0.4f, 1.3f, 0.06f, 0.16f, 0.011f, 0.024f, 0.12f, 0.022f, 0.32f);
            Plates(p, s ^ 3, 16, 0.1f, 0.34f, 0.03f, 0.07f, 0.01f, 0.026f, 0.3f, 0.012f, 0.3f);
            Each(p, (x, y, i) =>
            {
                float soft = Fbm(s ^ 7, x, y, 0.0625f, 4), broad = Fbm(s ^ 8, x, y, 0.5f, 3), crust = Smooth(0.05f, 0.6f, Streak(s ^ 10, x, y, 0.33f, 0.125f, 6) + 0.4f * broad);
                p.H[i] += 0.0007f * soft + 0.006f * broad;
                p.T[i] = (p.T[i] + 0.12f * soft + 0.06f * broad + 0.1f * Dust(s ^ 9, i)) * (1 + 0.16f * crust);
            });
            Shade(p, 0.01f, 0.007f, 0.7f);
            Shade(p, 0.05f, 0.03f, 0.4f);
        }

        void Grain(Plane p)
        {
            uint s = p.Seed;
            p.Gain = 1.2f;
            Each(p, (x, y, i) =>
            {
                float wx = x + 0.005f * Fbm(s ^ 1, x, y, 0.0167f, 2), wy = y + 0.005f * Fbm(s ^ 2, x, y, 0.0167f, 2);
                Cell(s ^ 3, wx, wy, 0.0091f, 1f, out float f1, out float f2, out uint id);
                float ux = x + 0.16f * Fbm(s ^ 13, x, y, 0.5f, 3), uy = y + 0.16f * Fbm(s ^ 14, x, y, 0.5f, 3), patch = 0.55f * Fbm(s ^ 4, ux, uy, 1f, 7) + 0.3f * Fbm(s ^ 11, x, y, 0.08f, 4), broad = Fbm(s ^ 5, ux, uy, 0.66f, 3), kind = Unit(id), lum = Unit(Scramble(id ^ 77)), dust = 0.4f * Dust(s ^ 6, i);
                float crust = Smooth(-0.35f, 0.3f, patch + 0.1f * broad), knot = Fbm(s ^ 9, x, y, 0.0625f, 4);
                float mica = kind < 0.16f + 0.5f * knot ? 1 : 0, pale = Fbm(s ^ 10, x, y, 0.05f, 3) > -0.08f ? 1 : 0;
                float crystal = mica > 0 ? 0.24f + 0.2f * lum : pale > 0 ? 1.2f + 0.45f * lum : 0.8f + 0.45f * lum;
                float veil = 0.9f + 0.75f * dust + 0.25f * Fbm(s ^ 8, x, y, 0.0417f, 3) + 0.25f * (lum - 0.5f);
                p.T[i] = Mix(crystal, veil, (mica > 0 ? 0.45f : 0.85f) * crust) * (1 + 0.16f * Fbm(s ^ 12, ux, uy, 0.66f, 5)) + 0.05f * broad;
                p.H[i] = 0.01f * broad + 0.003f * patch + 0.0006f * (pale - mica) * (1 - 0.6f * crust) + 0.0012f * Fbm(s ^ 7, x, y, 0.0313f, 3);
            });
            Cracks(p, s ^ 21, 5, 0.6f, 0.0009f, 0.003f, 0.5f);
        }

        void Block(Plane p)
        {
            uint s = p.Seed;
            p.Gain = 1.2f;
            Each(p, (x, y, i) =>
            {
                float wx = x + 0.05f * Fbm(s ^ 1, x, y, 0.33f, 6), wy = y + 0.05f * Fbm(s ^ 2, x, y, 0.33f, 6);
                Cell(s ^ 3, wx, wy, 0.4f, 1f, out float f1, out float f2, out uint id);
                float gap = f2 - f1, wide = Math.Max(0.0004f, 0.0016f * (1 + 2f * Fbm(s ^ 4, x, y, 0.1f, 3))), open = 1 - Smooth(wide, 0.0015f + 1.4f * wide, gap), worn = 1 - Smooth(0, 0.02f, gap);
                float tx = Unit(Scramble(id ^ 1)) - 0.5f, ty = Unit(Scramble(id ^ 2)) - 0.5f, lift = Unit(Scramble(id ^ 3)) - 0.5f;
                float mott = Fbm(s ^ 5, x, y, 0.08f, 5), stain = Smooth(0.05f, 0.32f, mott + 0.5f * Fbm(s ^ 12, x, y, 0.0222f, 3) + 0.14f * Dust(s ^ 13, i) + 0.25f * Fbm(s ^ 10, x, y, 0.4f, 2)), fine = 0.4f * Dust(s ^ 6, i), broad = Fbm(s ^ 7, x, y, 0.5f, 2);
                p.H[i] = 0.006f * lift + 0.012f * (tx * Wave(x, 0.4f, s ^ 8) + ty * Wave(y, 0.4f, s ^ 9)) + 0.005f * broad + 0.0016f * Fbm(s ^ 11, x, y, 0.0625f, 4) - 0.002f * worn - 0.007f * open;
                p.T[i] = (0.74f + 0.34f * stain + 0.4f * fine + 0.2f * mott + 0.14f * lift) * (1 - 0.75f * open) * (1 - 0.12f * worn);
            });
            Hollows(p, s ^ 11, 0.0286f, 0.5f, 0.003f, 0.006f, 0.002f, 0.95f);
            Crusts(p, s ^ 41, 0.18f, 0.35f, 0.014f, 0.062f, 0.0014f, 1.9f);
        }

        void Rubble(Plane p)
        {
            uint s = p.Seed;
            Each(p, (x, y, i) =>
            {
                p.H[i] = -0.03f + 0.005f * Fbm(s ^ 2, x, y, 0.25f, 3) + 0.003f * 0.4f * Dust(s ^ 3, i);
                p.T[i] = 0.16f + 0.12f * Dust(s ^ 4, i);
            });
            Stones(p, s ^ 7, 460, 0.028f, 0.07f);
            Stones(p, s ^ 6, 3000, 0.014f, 0.03f);
            Stones(p, s ^ 5, 9000, 0.006f, 0.012f);
            Each(p, (x, y, i) =>
            {
                float f = Fbm(s ^ 8, x, y, 0.0313f, 4), g = 0.4f * Dust(s ^ 9, i);
                p.H[i] += 0.0016f * f;
                p.T[i] *= 1 + 0.3f * f + 0.7f * g;
            });
            Hollows(p, s ^ 11, 0.02f, 0.4f, 0.0025f, 0.005f, 0.0012f, 0.7f);
            Shade(p, 0.02f, 0.01f, 0.7f);
        }

        void Wear(Plane p)
        {
            uint s = p.Seed;
            Each(p, (x, y, i) =>
            {
                float u = x + 0.12f * Fbm(s ^ 1, x, y, 0.4f, 7), v = y + 0.12f * Fbm(s ^ 2, x, y, 0.4f, 7);
                float broad = Fbm(s ^ 3, u, v, 0.25f, 6), patch = Smooth(-0.15f, 0.3f, Fbm(s ^ 4, x, y, 0.5f, 3)), h = 0.018f * broad, edge = 0, tone = 0;
                for (int k = 0; k < 2; k++)
                {
                    float cell = k == 0 ? 0.25f : 0.1f;
                    Cell(s ^ (uint)(5 + k), u, v, cell, 1f, out float f1, out float f2, out uint id);
                    float gap = (f2 - f1) / cell, body = Smooth(0, 0.35f, gap), w = k == 0 ? 1 : patch, a = Unit(Scramble(id ^ 1)) - 0.5f, b = Unit(Scramble(id ^ 2)) - 0.5f, lift = Unit(Scramble(id ^ 3)) - 0.5f;
                    h += w * cell * (0.045f * lift * Smooth(0, 0.08f, gap) + 0.05f * body * (a * Fbm(s ^ (uint)(9 + k), x, y, cell, 2) + 0.5f * b) + 0.02f * body);
                    edge = Math.Max(edge, w * (1 - Smooth(0, 0.06f, gap)) * Smooth(-0.1f, 0.25f, Fbm(s ^ (uint)(13 + k), x, y, 0.25f, 3)));
                    tone += w * 0.16f * lift;
                }
                p.H[i] = h;
                p.T[i] = (1 + 0.6f * broad + tone + 0.6f * Fbm(s ^ 17, u, v, 0.125f, 6)) * (1 - 0.35f * edge);
            });
            Shade(p, 0.06f, 0.016f, 0.45f);
        }

        void Plates(Plane p, uint seed, int count, float wLo, float wHi, float tLo, float tHi, float hLo, float hHi, float dip, float chip, float vary)
        {
            for (int k = 0; k < count; k++)
            {
                uint r = Scramble(seed + (uint)k * 0x9e3779b9u);
                float cx = TileM * Unit(r), cy = TileM * ((k + Unit(Scramble(r ^ 1))) / count * 7f % 1f);
                float a = Unit(Scramble(r ^ 2)), half = 0.5f * (wLo + (wHi - wLo) * a * a), band = Smooth(-0.3f, 0.5f, Noise(p.Seed ^ 61, 0.3f, cy, 1, 7)), c = Unit(Scramble(r ^ 3)), thick = tLo + (tHi - tLo) * c * band;
                float rise = hLo + (hHi - hLo) * Unit(Scramble(r ^ 4)), lean = dip * (2 * Unit(Scramble(r ^ 5)) - 1), lum = vary * (2 * Unit(Scramble(r ^ 6)) - 1), skew = 1.8f * (Unit(Scramble(r ^ 7)) - 0.5f);
                float reach = 2.2f * thick, bow = Math.Min(0.1f, 0.24f * half) * (0.2f + Unit(Scramble(r ^ 8))), rough = Math.Min(chip, 0.12f * half);
                int i0 = (int)MathF.Floor((cx - 1.95f * half) / Step), i1 = (int)MathF.Ceiling((cx + 1.95f * half) / Step), j0 = (int)MathF.Floor((cy - 3 * rough - 1.95f * Math.Abs(lean) * half) / Step), j1 = (int)MathF.Ceiling((cy + reach + 3.1f * bow + 3 * rough + 1.95f * Math.Abs(lean) * half) / Step);
                for (int i = i0; i <= i1; i++)
                {
                    float x = (i + 0.5f) * Step, u = (x - cx) / half, q = Math.Min(1.4f, Math.Abs(u)), stand = rise * Math.Min(1.15f, Math.Max(0.25f, 0.75f + 1.1f * Fbm(seed ^ 95 + (uint)k, x, 0.53f, 0.3333f, 1))), edge = cy + lean * (x - cx) + bow * q * q * q + rough * (1.6f * Snag(seed ^ 91 + (uint)k, x, 0.2f) + 0.9f * Snag(seed ^ 92 + (uint)k, x, 0.07f) + 0.35f * Snag(seed ^ 93 + (uint)k, x, 0.0222f));
                    for (int j = j0; j <= j1; j++)
                    {
                        float y = (j + 0.5f) * Step, v = (y - edge) / reach;
                        if (v < 0 || v > 1) continue;
                        float end = (1 - Math.Abs(u + skew * v)) * half - Math.Min(0.05f, 0.3f * half) * (Snag(seed ^ 94 + (uint)k, y + 0.5f * x, 0.1f) + 0.15f * Snag(seed ^ 96 + (uint)k, y + 0.5f * x, 0.03f));
                        if (end < 0) continue;
                        float full = Smooth(0, 0.3f * half, end), h = stand * (1 - v) * (0.6f + 0.4f * full) - 0.02f;
                        int at = Wrap(j) * N + Wrap(i);
                        if (h <= p.H[at]) continue;
                        p.H[at] = h;
                        p.T[at] = 1 + lum * (0.3f + 0.7f * full) + 0.3f * (1 - Smooth(0.0015f, 0.005f, y - edge));
                    }
                }
            }
        }

        void Stones(Plane p, uint seed, int count, float lo, float hi)
        {
            Span<float> nx = stackalloc float[8], ny = stackalloc float[8], nd = stackalloc float[8], ns = stackalloc float[8];
            for (int k = 0; k < count; k++)
            {
                uint r = Scramble(seed + (uint)k * 0x9e3779b9u);
                float cx = TileM * Unit(r), cy = TileM * Unit(Scramble(r ^ 1)), q = Unit(Scramble(r ^ 2)), rad = lo + (hi - lo) * q * q, lum = Unit(Scramble(r ^ 3)), turn = 4 * Unit(Scramble(r ^ 4));
                float under = p.H[Wrap((int)(cy / Step)) * N + Wrap((int)(cx / Step))];
                if (under > -0.022f && (rad < 0.011f || Unit(Scramble(r ^ 5)) < 0.9f)) continue;
                for (int f = 0; f < 8; f++)
                {
                    float a = turn + 0.5f * (f + 0.6f * Unit(Scramble(r ^ (uint)(20 + f)))), part = a - MathF.Floor(a), t = part * (0.7854f + 0.2146f * part * part), along = (1 - t * t) / (1 + t * t), across = 2 * t / (1 + t * t);
                    int quarter = (int)a & 3;
                    nx[f] = quarter == 0 ? along : quarter == 1 ? -across : quarter == 2 ? -along : across;
                    ny[f] = quarter == 0 ? across : quarter == 1 ? along : quarter == 2 ? -across : -along;
                    nd[f] = rad * (0.68f + 0.36f * Unit(Scramble(r ^ (uint)(40 + f))));
                    ns[f] = 0.7f + 1.3f * Unit(Scramble(r ^ (uint)(60 + f)));
                }
                float top = Math.Max(under, -0.03f) + rad * (0.5f + 0.25f * Unit(Scramble(r ^ 6))), tx = 0.7f * (Unit(Scramble(r ^ 7)) - 0.5f), ty = 0.7f * (Unit(Scramble(r ^ 8)) - 0.5f);
                int i0 = (int)MathF.Floor((cx - 1.2f * rad) / Step), i1 = (int)MathF.Ceiling((cx + 1.2f * rad) / Step), j0 = (int)MathF.Floor((cy - 1.2f * rad) / Step), j1 = (int)MathF.Ceiling((cy + 1.2f * rad) / Step);
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        float x = (i + 0.5f) * Step - cx, y = (j + 0.5f) * Step - cy, inside = float.MaxValue, cap = float.MaxValue, rough = 0.05f * rad * Noise(seed ^ 33, x + cx, y + cy, 50, 50);
                        int side = 0;
                        for (int f = 0; f < 8; f++)
                        {
                            float d = nd[f] - nx[f] * x - ny[f] * y + rough;
                            inside = Math.Min(inside, d);
                            if (ns[f] * d < cap) { cap = ns[f] * d; side = f; }
                        }
                        if (inside < 0) continue;
                        float flat = top + tx * x + ty * y, slant = top - 0.5f * rad + 1.1f * cap, h = Math.Min(flat, slant), face = flat < slant ? 1.15f : 0.7f + 0.45f * Unit(Scramble(r ^ (uint)(80 + side)));
                        int at = Wrap(j) * N + Wrap(i);
                        if (h <= p.H[at]) continue;
                        p.H[at] = h;
                        p.T[at] = face * (0.8f + 0.9f * lum) * (0.35f + 0.65f * Smooth(0, 0.0015f + 0.12f * rad, inside)) * (rad < 0.011f ? 0.6f : 1);
                    }
            }
        }

        void Hollows(Plane p, uint seed, float cell, float share, float lo, float hi, float depth, float dark, uint clump = 0) => Each(p, (x, y, i) =>
        {
            float wx = x + 0.5f * hi * Fbm(seed ^ 51, x, y, 2f * hi, 3), wy = y + 0.5f * hi * Fbm(seed ^ 52, x, y, 2f * hi, 3);
            int across = Math.Max(1, (int)MathF.Round(TileM / cell));
            float size = TileM / across;
            int cx = (int)MathF.Floor(wx / size), cy = (int)MathF.Floor(wy / size);
            float sink = 0, rim = 0;
            for (int b = -1; b <= 1; b++)
                for (int a = -1; a <= 1; a++)
                {
                    uint r = Key(seed, cx + a, cy + b, across);
                    if (Unit(r) > share) continue;
                    float q = Unit(Scramble(r ^ 1)), px = (cx + a + 0.1f + 0.8f * Unit(Scramble(r ^ 2))) * size, py = (cy + b + 0.1f + 0.8f * Unit(Scramble(r ^ 3))) * size;
                    if (clump != 0)
                    {
                        float crowd = Smooth(-0.05f, 0.4f, Fbm(clump, px, py, 0.5f, 3));
                        if (Unit(r) > share * crowd) continue;
                        q *= 0.5f + 0.5f * crowd;
                    }
                    float rad = lo + (hi - lo) * q * q * (clump != 0 ? q : 1);
                    float ex = (wx - px) * (0.75f + 0.5f * Unit(Scramble(r ^ 4))), ey = (wy - py) * (0.75f + 0.5f * Unit(Scramble(r ^ 5))), d = MathF.Sqrt(ex * ex + ey * ey) / rad;
                    float deep = (0.55f + 0.45f * q) * (0.6f + 0.4f * Unit(Scramble(r ^ 6)));
                    if (d < 1) sink = Math.Max(sink, Smooth(0, 0.55f, 1 - d) * deep);
                    if (d < 1.5f) rim = Math.Max(rim, Smooth(0.5f, 0, Math.Abs(d - 1)) * deep);
                }
            p.H[i] += depth * (0.22f * rim * (1 - sink) - sink);
            p.T[i] *= (1 - dark * sink) * (1 + 0.3f * dark * rim * (1 - sink));
        });

        void Crusts(Plane p, uint seed, float cell, float share, float lo, float hi, float thick, float lum) => Each(p, (x, y, i) =>
        {
            float wx = x + 0.035f * Fbm(seed ^ 51, x, y, 0.0625f, 4), wy = y + 0.035f * Fbm(seed ^ 52, x, y, 0.0625f, 4);
            int across = Math.Max(1, (int)MathF.Round(TileM / cell));
            float size = TileM / across;
            int cx = (int)MathF.Floor(wx / size), cy = (int)MathF.Floor(wy / size);
            float on = 0;
            for (int b = -1; b <= 1; b++)
                for (int a = -1; a <= 1; a++)
                {
                    uint r = Key(seed, cx + a, cy + b, across);
                    if (Unit(r) > share) continue;
                    float q = Unit(Scramble(r ^ 1)), rad = lo + (hi - lo) * q * q, ex = wx - (cx + a + Unit(Scramble(r ^ 2))) * size, ey = wy - (cy + b + Unit(Scramble(r ^ 3))) * size;
                    on = Math.Max(on, Smooth(0, 0.1f, 1 - MathF.Sqrt(ex * ex + ey * ey) / rad));
                }
            on *= Smooth(-0.18f, 0.02f, Fbm(seed ^ 53, x, y, 0.0222f, 3));
            p.H[i] += thick * on;
            p.T[i] = Mix(p.T[i], lum + 0.9f * Dust(seed ^ 54, i), 0.95f * on);
        });

        void Cracks(Plane p, uint seed, int count, float length, float half, float depth, float dark)
        {
            var on = new float[N * N];
            void Walk(uint r, float x, float y, float dx, float dy, float reach, float wide, bool joined, int depthLeft)
            {
                const float stride = 0.0035f;
                int steps = (int)(reach / stride), turn = 0;
                float bend = 0, mx = dx, my = dy;
                for (int k = 0; k < steps; k++)
                {
                    float t = (k + 0.5f) / steps, w = wide * (joined ? 1 - t : Smooth(0, 0.35f, t) * (1 - t) * 1.5f);
                    if (--turn < 0)
                    {
                        r = Scramble(r + 0x9e3779b9u);
                        turn = 3 + (int)(14 * Unit(r));
                        bend = 1.3f * (Unit(Scramble(r ^ 1)) - 0.5f);
                        if (depthLeft > 0 && k > steps / 6 && Unit(Scramble(r ^ 2)) < 0.07f)
                        {
                            float side = Unit(Scramble(r ^ 3)) < 0.5f ? -1 : 1, lean = 0.5f + 0.9f * Unit(Scramble(r ^ 4)), bx = mx - side * lean * my, by = my + side * lean * mx, bl = 1 / MathF.Sqrt(bx * bx + by * by);
                            Walk(Scramble(r ^ 5), x, y, bx * bl, by * bl, reach * (1 - t) * (0.35f + 0.5f * Unit(Scramble(r ^ 6))), 0.8f * w, true, depthLeft - 1);
                        }
                    }
                    dx = mx - bend * my; dy = my + bend * mx;
                    float l = 1 / MathF.Sqrt(dx * dx + dy * dy);
                    x += dx * l * stride; y += dy * l * stride;
                    float far = 2.4f * w + 0.6f * Step;
                    int i0 = (int)MathF.Floor((x - far) / Step), i1 = (int)MathF.Ceiling((x + far) / Step), j0 = (int)MathF.Floor((y - far) / Step), j1 = (int)MathF.Ceiling((y + far) / Step);
                    for (int j = j0; j <= j1; j++)
                        for (int i = i0; i <= i1; i++)
                        {
                            float ex = (i + 0.5f) * Step - x, ey = (j + 0.5f) * Step - y, line = (1 - Smooth(0.6f * w, far, MathF.Sqrt(ex * ex + ey * ey))) * Math.Min(1, w / (0.35f * half));
                            int at = Wrap(j) * N + Wrap(i);
                            if (line > on[at]) on[at] = line;
                        }
                }
            }
            for (int k = 0; k < count; k++)
            {
                uint r = Scramble(seed + (uint)k * 0x9e3779b9u);
                float dx = Unit(Scramble(r ^ 2)) - 0.5f, dy = Unit(Scramble(r ^ 3)) - 0.5f, l = 1 / MathF.Sqrt(dx * dx + dy * dy + 1e-6f);
                Walk(Scramble(r ^ 4), TileM * Unit(r), TileM * Unit(Scramble(r ^ 1)), dx * l, dy * l, length * (0.5f + Unit(Scramble(r ^ 5))), half * (0.7f + 0.6f * Unit(Scramble(r ^ 6))), false, 2);
            }
            Each(p, (x, y, i) =>
            {
                p.H[i] -= depth * on[i];
                p.T[i] *= 1 - dark * on[i];
            });
        }

        void Shade(Plane p, float reach, float full, float dark)
        {
            int steps = (int)(reach / Step);
            var h = (float[])p.H.Clone();
            rows(N, j =>
            {
                for (int i = 0; i < N; i++)
                {
                    float at = h[j * N + i], most = 0;
                    for (int k = 1; k <= steps; k++) most = Math.Max(most, (h[Wrap(j + k) * N + i] - at) * (1 - (float)k / (steps + 1)));
                    p.T[j * N + i] *= 1 - dark * Smooth(0.08f, 1f, most / full);
                }
            });
        }

        void Pack(Plane p, PixelSpan pixels, int first)
        {
            double sum = 0, mid = 0;
            foreach (float t in p.T) sum += Math.Max(0, t);
            foreach (float h in p.H) mid += h;
            float gain = (float)(p.T.Length / sum), zero = (float)(mid / p.H.Length);
            rows(size, j =>
            {
                var o = pixels().Slice(first + j * size, size);
                for (int i = 0; i < size; i++)
                {
                    float sx = 0, sy = 0, h = 0, t = 0;
                    for (int b = 0; b < Fine; b++)
                        for (int a = 0; a < Fine; a++)
                        {
                            int x = i * Fine + a, y = j * Fine + b;
                            sx += p.H[y * N + Wrap(x + 1)] - p.H[y * N + Wrap(x - 1)];
                            sy += p.H[Wrap(y + 1) * N + x] - p.H[Wrap(y - 1) * N + x];
                            h += p.H[y * N + x] - zero;
                            t += Math.Max(0.04f, 1 + p.Gain * (Math.Max(0, p.T[y * N + x]) * gain - 1));
                        }
                    const float per = 1f / (Fine * Fine);
                    o[i] = Byte(0.5f + 0.5f * Soft(sx * per / (2 * Step)) / SlopeRange) | Byte(0.5f + 0.5f * Soft(sy * per / (2 * Step)) / SlopeRange) << 8 | Byte(0.5f + h * per / HeightRange) << 16 | Byte(0.5f * MathF.Sqrt(t * per)) << 24;
                }
            });
        }

        static float Soft(float s) => s / (1 + Math.Abs(s) / SlopeRange);
        static uint Byte(float v) => (uint)(Math.Min(1, Math.Max(0, v)) * 255 + 0.5f);
        int Wrap(int i) => i & (N - 1);
        static float Mix(float a, float b, float t) => a + (b - a) * t;
        static float Smooth(float a, float b, float x) { float t = Math.Min(1, Math.Max(0, (x - a) / (b - a))); return t * t * (3 - 2 * t); }
        static uint Scramble(uint h) { h ^= h >> 16; h *= 0x7feb352du; h ^= h >> 15; h *= 0x846ca68bu; return h ^ h >> 16; }
        float Dust(uint seed, int i) => 2 * Unit(Scramble((uint)((i / N / Fine) * size + i % N / Fine) * 0x9e3779b9u ^ seed * 0x85ebca6bu)) - 1;
        static float Unit(uint h) => (h >> 8) * (1f / 16777216f);
        static uint Key(uint seed, int x, int y, int across) => Scramble((uint)((y % across + across) % across * 7919 + (x % across + across) % across) * 0x9e3779b9u ^ seed * 0x85ebca6bu);
        static float Wave(float x, float cell, uint seed) => 2 * Noise(seed, x, 0.11f, Math.Max(2, (int)MathF.Round(TileM / cell)), 3);

        void Each(Plane p, Action<float, float, int> at) => rows(N, j =>
        {
            for (int i = 0; i < N; i++) at((i + 0.5f) * Step, (j + 0.5f) * Step, j * N + i);
        });

        static float Jag(uint seed, float x, float cell)
        {
            int across = Math.Max(1, (int)MathF.Round(TileM / cell));
            float g = x * across / TileM;
            int i = (int)MathF.Floor(g);
            float t = g - i;
            return Mix(Unit(Key(seed, i, 0, across)), Unit(Key(seed, i + 1, 0, across)), Smooth(0.2f, 0.8f, t)) - 0.5f;
        }

        static float Snag(uint seed, float x, float cell)
        {
            int across = Math.Max(1, (int)MathF.Round(TileM / cell));
            float g = x * across / TileM;
            int i = (int)MathF.Floor(g);
            float a = 0.5f * Unit(Key(seed, i, 1, across)), t = g - i;
            return Mix(Unit(Key(seed, i, 0, across)), Unit(Key(seed, i + 1, 0, across)), Math.Min(1, Math.Max(0, (t - a) / (1 - a)))) - 0.5f;
        }

        static float Fbm(uint seed, float x, float y, float cell, int octaves) => Fbm(seed, x, y, Math.Max(1, (int)MathF.Round(TileM / cell)), Math.Max(1, (int)MathF.Round(TileM / cell)), octaves);
        static float Streak(uint seed, float x, float y, float cellX, float cellY, int octaves) => Fbm(seed, x, y, Math.Max(1, (int)MathF.Round(TileM / cellX)), Math.Max(1, (int)MathF.Round(TileM / cellY)), octaves);

        static float Fbm(uint seed, float x, float y, int px, int py, int octaves)
        {
            float sum = 0, amp = 1;
            for (int o = 0; o < octaves; o++)
            {
                sum += amp * Noise(seed + (uint)o * 0x51ed27u, x, y, px << o, py << o);
                amp *= 0.5f;
            }
            return sum;
        }

        static float Noise(uint seed, float x, float y, int px, int py)
        {
            float gx = x * px / TileM, gy = y * py / TileM;
            int ix = (int)MathF.Floor(gx), iy = (int)MathF.Floor(gy);
            float fx = gx - ix, fy = gy - iy, ux = fx * fx * fx * (fx * (fx * 6 - 15) + 10), uy = fy * fy * fy * (fy * (fy * 6 - 15) + 10);
            return 1.4f * Mix(Mix(Dot(seed, ix, iy, px, py, fx, fy), Dot(seed, ix + 1, iy, px, py, fx - 1, fy), ux), Mix(Dot(seed, ix, iy + 1, px, py, fx, fy - 1), Dot(seed, ix + 1, iy + 1, px, py, fx - 1, fy - 1), ux), uy);
        }

        static float Dot(uint seed, int x, int y, int px, int py, float fx, float fy)
        {
            uint h = Scramble((uint)((y % py + py) % py * 7919 + (x % px + px) % px) * 0x9e3779b9u ^ seed * 0x85ebca6bu);
            float a = (h & 0xffff) * (4f / 65536f) - 2, b = 1 - Math.Abs(a);
            float gy = Math.Abs(a) > 1 ? (a > 0 ? 2 - a : -2 - a) : a, gx = b;
            float len = 1f / MathF.Sqrt(gx * gx + gy * gy + 1e-9f);
            return (gx * fx + gy * fy) * len;
        }

        static void Cell(uint seed, float x, float y, float cell, float jitter, out float f1, out float f2, out uint id) => Cell(seed, x, y, cell, jitter, out f1, out f2, out id, out _);

        static void Cell(uint seed, float x, float y, float cell, float jitter, out float f1, out float f2, out uint id, out uint other)
        {
            int across = Math.Max(2, (int)MathF.Round(TileM / cell));
            float size = TileM / across, gx = x / size, gy = y / size;
            int ix = (int)MathF.Floor(gx), iy = (int)MathF.Floor(gy);
            f1 = f2 = float.MaxValue; id = other = 0;
            float nx = 0, ny = 0;
            for (int b = -2; b <= 2; b++)
                for (int a = -2; a <= 2; a++)
                {
                    uint r = Key(seed, ix + a, iy + b, across);
                    float dx = ix + a + 0.5f + jitter * (Unit(Scramble(r ^ 1)) - 0.5f) - gx, dy = iy + b + 0.5f + jitter * (Unit(Scramble(r ^ 2)) - 0.5f) - gy, d = dx * dx + dy * dy;
                    if (d < f1) { f1 = d; id = r; nx = dx; ny = dy; }
                }
            for (int b = -2; b <= 2; b++)
                for (int a = -2; a <= 2; a++)
                {
                    uint r = Key(seed, ix + a, iy + b, across);
                    if (r == id) continue;
                    float dx = ix + a + 0.5f + jitter * (Unit(Scramble(r ^ 1)) - 0.5f) - gx, dy = iy + b + 0.5f + jitter * (Unit(Scramble(r ^ 2)) - 0.5f) - gy;
                    float ex = dx - nx, ey = dy - ny, d = (0.5f * (dx + nx) * ex + 0.5f * (dy + ny) * ey) / MathF.Sqrt(ex * ex + ey * ey);
                    if (d < f2) { f2 = d; other = r; }
                }
            f1 = MathF.Sqrt(f1) * size;
            f2 = f1 + f2 * size;
        }
    }
}
