using System;

namespace Stabby.World
{
    public sealed class Wood
    {
        public static readonly string[] Kinds = { "sawn", "hewn" };
        public const int Sawn = 0, Hewn = 1;
        public int Kind;
        public float TileM = 2f, WideM = 1f, Line = 0.007f, Lines = 0.5f, Fibre = 0.3f, Bend = 0.01f, Blotch = 0.15f, Band = 0.1f;
        public float Cracks = 10f, CrackWidth = 0.005f, CrackDepth = 0.003f, Checks = 0.5f, Knots = 3f, KnotSize = 0.02f, Ridge = 0.0004f;
        public float BoardM = 0.24f, BoardLongM = 2.7f, GapM = 0.004f, Tone = 0.1f;
        public WoodAdze Adze;
        public WoodChar Charred;
    }

    public sealed class WoodAdze
    {
        public float Pitch = 0.08f, Wide = 0.17f, Depth = 0.004f, Edge = 0.3f;
    }

    public sealed class WoodChar
    {
        public float CellMin = 0.03f, CellMax = 0.065f, CrackWidth = 0.004f, Depth = 0.005f, Ash = 0.3f;
    }

    public static class WoodPatterns
    {
        public const float SlopeRange = 1f, Ring = 0.008f, Gap = 2.5f, Mean = 0.35f, Half = 0.5f;
        public const int Guard = 8;
        const int Kind = 0, Wide = 1, Long = 2, Line = 3, Lines = 4, Fibre = 5, Bend = 6, Blotch = 7, Band = 8, CrackDepth = 9, Checks = 10, Ridge = 11,
            AdzeLong = 12, AdzeWide = 13, AdzeDepth = 14, AdzeEdge = 15, CharRows = 16, CharWidth = 17, CharDepth = 18, CharAsh = 19, NormA = 20, NormB = 23, KnotCount = 26, CrackCount = 27, CharCount = 28, Lists = 29,
            KnotStride = 4, CrackStride = 6, CharStride = 1, Probe = 128;

        public static (float From, float Share) Strip(Wood w, bool burnt) => w.Charred == null ? (0, 1) : ((burnt ? Half : 0) + Guard / (float)StonePatterns.Size, Half - 2f * Guard / StonePatterns.Size);

        public static float Top(Wood w) => 0.0012f + w.CrackDepth + 2 * w.Ridge + (w.Adze?.Depth ?? 0);

        public static float[] Build(Wood w, uint seed)
        {
            bool split = w.Charred != null;
            float wide = split ? w.WideM * Half * (1 - 2f * Guard / (Half * StonePatterns.Size)) : w.WideM;
            int knots = (int)MathF.Round(w.Knots * wide * w.TileM), cracks = (int)MathF.Round(w.Cracks * wide * w.TileM), columns = split ? Math.Max(3, (int)MathF.Round(2 * wide / (w.Charred.CellMin + w.Charred.CellMax))) : 0;
            var q = new float[Lists + knots * KnotStride + cracks * CrackStride + columns * CharStride];
            q[Kind] = w.Kind;
            q[Wide] = wide;
            q[Long] = w.TileM;
            q[Line] = Math.Max(4, MathF.Round(wide / w.Line));
            q[Lines] = w.Lines;
            q[Fibre] = w.Fibre;
            q[Bend] = w.Bend;
            q[Blotch] = w.Blotch;
            q[Band] = w.Band;
            q[CrackDepth] = w.CrackDepth;
            q[Checks] = w.Checks;
            q[Ridge] = w.Ridge;
            if (w.Adze != null)
            {
                q[AdzeLong] = MathF.Round(w.TileM / w.Adze.Pitch);
                q[AdzeWide] = Math.Max(2, MathF.Round(wide / w.Adze.Wide));
                q[AdzeDepth] = w.Adze.Depth;
                q[AdzeEdge] = w.Adze.Edge;
            }
            q[KnotCount] = knots;
            q[CrackCount] = cracks;
            q[CharCount] = columns;
            uint s = Noise.Hash(seed, 17, 5) | 1u;
            int at = Lists;
            for (int k = 0; k < knots; k++, at += KnotStride)
            {
                float best = -1;
                for (int t = 0; t < 12; t++)
                {
                    float x = wide * StonePatterns.Next(ref s), y = w.TileM * StonePatterns.Next(ref s), near = 9;
                    for (int j = 0; j < k; j++)
                    {
                        int o = Lists + j * KnotStride;
                        near = Math.Min(near, StoneLayouts.Length(Wrap(x - q[o], wide), Wrap(y - q[o + 1], w.TileM) * 0.6f));
                    }
                    if (near <= best) continue;
                    best = near;
                    q[at] = x;
                    q[at + 1] = y;
                }
                float n = StonePatterns.Next(ref s);
                q[at + 2] = w.KnotSize * (0.45f + 0.75f * n * n);
                q[at + 3] = StonePatterns.Next(ref s);
            }
            for (int k = 0; k < cracks; k++, at += CrackStride)
            {
                float n = StonePatterns.Next(ref s);
                q[at] = wide * (k + 0.1f + 0.8f * StonePatterns.Next(ref s)) / cracks;
                q[at + 1] = w.TileM * StonePatterns.Next(ref s);
                q[at + 2] = 0.06f + 0.42f * n * w.TileM * (0.4f + 0.6f * StonePatterns.Next(ref s));
                q[at + 3] = w.CrackWidth * (0.25f + 0.75f * n * n);
                q[at + 4] = 1 + MathF.Floor(900 * StonePatterns.Next(ref s));
                q[at + 5] = 0.006f * (StonePatterns.Next(ref s) - 0.5f);
            }
            if (split)
            {
                q[CharRows] = MathF.Round(2 * w.TileM / (w.Charred.CellMin + w.Charred.CellMax));
                q[CharWidth] = w.Charred.CrackWidth;
                q[CharDepth] = w.Charred.Depth;
                q[CharAsh] = w.Charred.Ash;
                float all = 0, run = 0;
                for (int k = 0; k < columns; k++) all += q[at + k] = w.Charred.CellMin + (w.Charred.CellMax - w.Charred.CellMin) * StonePatterns.Next(ref s);
                for (int k = 0; k < columns; k++)
                {
                    float c = q[at + k];
                    q[at + k] = run / all * wide;
                    run += c;
                }
            }
            for (int half = 0; half < (split ? 2 : 1); half++)
            {
                int o = half == 0 ? NormA : NormB;
                q[o] = q[o + 1] = q[o + 2] = 1;
                float r = 0, g = 0, b = 0;
                for (int j = 0; j < Probe; j++)
                    for (int i = 0; i < Probe; i++)
                    {
                        At(q, wide * (i + 0.5f) / Probe, w.TileM * (j + 0.5f) / Probe, w.WideM / StonePatterns.Size, half == 1, seed, out _, out float x, out float y, out float z, out _);
                        r += x;
                        g += y;
                        b += z;
                    }
                q[o] = Mean * Probe * Probe / r;
                q[o + 1] = Mean * Probe * Probe / g;
                q[o + 2] = Mean * Probe * Probe / b;
            }
            return q;
        }

        public static void Lay(ReadOnlySpan<float> bed, float u, float v, uint seed, out float h, out float r, out float g, out float b, out float mask)
        {
            var q = bed.Slice(StonePatterns.Stride);
            float wide = bed[StonePatterns.PTile], x = u * wide;
            bool burnt = false;
            if (q[CharCount] > 0)
            {
                burnt = u >= Half;
                x = (u - (burnt ? Half : 0)) * wide - Guard * wide / StonePatterns.Size;
            }
            At(q, x, v * q[Long], wide / StonePatterns.Size, burnt, seed, out h, out r, out g, out b, out mask);
            h = Math.Clamp(h / wide, 0, bed[StonePatterns.PTop]);
        }

        static void At(ReadOnlySpan<float> q, float x, float y, float px, bool burnt, uint seed, out float h, out float r, out float g, out float b, out float mask)
        {
            if (burnt) Burnt(q, x, y, px, seed + 700, out h, out r, out g, out b, out mask);
            else Plain(q, x, y, px, seed, out h, out r, out g, out b, out mask);
            int o = burnt ? NormB : NormA;
            r *= q[o];
            g *= q[o + 1];
            b *= q[o + 2];
        }

        static void Plain(ReadOnlySpan<float> q, float x, float y, float px, uint seed, out float h, out float r, out float g, out float b, out float mask)
        {
            float wide = q[Wide], tall = q[Long], grain = x + q[Bend] * (2 * Value(x, y, wide, tall, 0.22f, 0.6f, seed + 1) - 1) + 0.22f * q[Bend] * (2 * Value(x, y, wide, tall, 0.05f, 0.2f, seed + 2) - 1);
            float knot = 0, halo = 0, ring = 0, spoke = 0;
            for (int k = 0, at = Lists; k < (int)q[KnotCount]; k++, at += KnotStride)
            {
                float dx = Wrap(x - q[at], wide), dy = Wrap(y - q[at + 1], tall), rad = q[at + 2];
                float d2 = dx * dx + 0.3f * dy * dy, r2 = rad * rad;
                if (d2 > 60 * r2) continue;
                float fade = 1 - d2 / (60 * r2), d = MathF.Sqrt(d2) + 0.12f * rad * (2 * Value(x, y, wide, tall, 0.012f, 0.02f, seed + 3) - 1);
                if (d > rad) grain -= r2 * dx / Math.Max(d2, r2) * fade;
                halo = Math.Max(halo, fade * StoneLayouts.Clamp01(1.6f * rad / Math.Max(d, rad) - 0.35f));
                float inside = StoneLayouts.Clamp01((rad - d) / (1.2f * px) + 0.5f);
                if (inside <= knot) continue;
                knot = inside;
                ring = d / rad;
                float turn = 6.2831853f * q[at + 3], cs = Structures.TurnCos(turn), sn = Structures.TurnSin(turn), a = dx * cs + 0.55f * dy * sn, c = 0.55f * dy * cs - dx * sn;
                spoke = Math.Max(StoneLayouts.Clamp01(1.2f - MathF.Abs(c) / (0.1f * rad + 0.4f * px)), StoneLayouts.Clamp01(1.1f - MathF.Abs(a) / (0.07f * rad + 0.35f * px)) * (c > 0 ? 1 : 0)) * StoneLayouts.Clamp01(1.5f - 1.3f * ring);
            }
            float pitch = wide / q[Line], warp = 2.4f * Value(grain, y, wide, tall, 0.05f, 0.9f, seed + 5);
            float wave = grain / pitch + 2 * warp, saw = wave - MathF.Floor(wave);
            float lines = (saw < 0.7f ? saw / 0.7f : (1 - saw) / 0.3f) - 0.5f;
            lines = 0.55f * lines + 0.75f * (Value(grain, y, wide, tall, 0.6f * pitch, 0.35f, seed + 6) - 0.5f);
            float strong = 0.45f + 1.1f * Value(grain, y, wide, tall, 0.06f, 0.8f, seed + 7);
            float fibre = 0.6f * (Value(grain, y, wide, tall, 1.1f * px, 0.045f, seed + 8) - 0.5f) + 0.6f * (Value(grain, y, wide, tall, px, 0.014f, seed + 9) - 0.5f);
            float blotch = 0.6f * Value(x, y, wide, tall, 0.07f, 0.16f, seed + 11) + 0.4f * Value(grain, y, wide, tall, 0.018f, 0.06f, seed + 12) - 0.5f;
            float band = Value(grain, y, wide, tall, 0.035f, 1f, seed + 13) - 0.5f;
            float flake = StoneLayouts.Clamp01(4 * (blotch + 0.35f * fibre - 0.02f)) - 0.3f;
            float shade = 1 + 1.5f * q[Lines] * strong * lines + 1.5f * q[Fibre] * fibre + 1.2f * q[Blotch] * flake + 2 * q[Band] * band + 0.14f * halo;
            float warm = 0.05f * (band * 2 - lines) - 0.05f * flake;
            h = 0.0012f + q[CrackDepth] + q[Ridge] * (1 + 1.4f * strong * lines + 0.6f * fibre);

            if (q[AdzeDepth] > 0)
            {
                Adze(q, x, y, px, seed + 21, out float rise, out float lip, out float under);
                h += q[AdzeDepth] * rise;
                shade *= 1 + q[AdzeEdge] * (0.5f * (rise - 0.55f) + 0.55f * lip - 0.95f * under);
                warm += 0.03f * lip + 0.03f * under;
            }
            float crack = 0;
            for (int k = 0, at = Lists + (int)q[KnotCount] * KnotStride; k < (int)q[CrackCount]; k++, at += CrackStride)
            {
                float dy = Wrap(y - q[at + 1], tall), t = dy / q[at + 2];
                if (MathF.Abs(t) >= 1) continue;
                uint own = seed + 31 + (uint)q[at + 4];
                float off = Wrap(grain - q[at] - q[at + 5] * t, wide);
                if (MathF.Abs(off) > 0.02f) continue;
                off += 0.004f * (Value(0, y, wide, tall, wide, 0.11f, own) - 0.5f) + 0.0022f * (Value(0, y, wide, tall, wide, 0.021f, own + 1) - 0.5f);
                float open = q[at + 3] * MathF.Sqrt(1 - t * t) * (0.45f + 1.1f * Value(0, y, wide, tall, wide, 0.06f, own + 2));
                crack = Math.Max(crack, Thin(off, open, px));
            }
            if (q[Checks] > 0)
            {
                float cw = wide / MathF.Round(wide / 0.016f), ch = tall / MathF.Round(tall / 0.19f);
                int nx = (int)MathF.Round(wide / cw), ny = (int)MathF.Round(tall / ch), ix = (int)MathF.Floor(grain / cw), iy = (int)MathF.Floor(y / ch);
                for (int j = iy - 1; j <= iy + 1; j++)
                    for (int i = ix - 1; i <= ix + 1; i++)
                    {
                        uint s = Noise.Hash(seed + 41, StonePatterns.Mod(i, nx), StonePatterns.Mod(j, ny)) | 1u;
                        if (StonePatterns.Next(ref s) > q[Checks]) continue;
                        float cx = (i + StonePatterns.Next(ref s)) * cw, cy = (j + StonePatterns.Next(ref s)) * ch, half = ch * (0.15f + 0.75f * StonePatterns.Next(ref s)), t = (y - cy) / half;
                        if (MathF.Abs(t) >= 1) continue;
                        float off = grain - cx + 0.002f * (Value(0, y, wide, tall, wide, 0.03f, s) - 0.5f);
                        crack = Math.Max(crack, Thin(off, 0.0015f * (1 - t * t) * (0.5f + StonePatterns.Next(ref s)), px));
                    }
            }
            if (knot > 0)
            {
                float turn = ring * 4.5f, tone = 0.5f + 0.16f * (MathF.Abs(turn - MathF.Floor(turn) - 0.5f) * 4 - 1) + 0.3f * fibre;
                tone *= 1 - 0.55f * StoneLayouts.Clamp01((ring - 0.78f) * 5);
                shade += (tone - shade) * 0.9f * knot;
                warm += 0.07f * knot;
                crack = Math.Max(crack * (1 - knot), 0.5f * spoke * knot);
                h += knot * 0.0006f * (1 - ring);
            }
            h -= q[CrackDepth] * crack;
            shade = Math.Max(shade, 0.12f);
            float dark = 1 - 0.93f * crack;
            r = shade * (1 + warm) * dark;
            g = shade * dark;
            b = shade * (1 - 1.2f * warm) * dark;
            mask = 0;
        }

        static void Adze(ReadOnlySpan<float> q, float x, float y, float px, uint seed, out float rise, out float lip, out float under)
        {
            float wide = q[Wide], tall = q[Long];
            int nx = (int)q[AdzeWide], ny = (int)q[AdzeLong];
            float cw = wide / nx, ch = tall / ny;
            x += 0.006f * (2 * Value(x, y, wide, tall, 0.045f, 0.09f, seed + 1) - 1);
            float ragged = 0.0075f * (2 * Value(x, y, wide, tall, 0.03f, 1f, seed + 2) - 1) + 0.003f * (2 * Value(x, y, wide, tall, 0.007f, 0.5f, seed + 3) - 1);
            int iy = (int)MathF.Floor(y / ch);
            rise = 0.3f;
            lip = under = 0;
            float above = 9, sharp = 0;
            for (int j = iy + 3; j >= iy - 3; j--)
            {
                float shift = 0.5f * (j & 1) + 0.3f * Unit(Noise.Hash(seed + 4, StonePatterns.Mod(j, ny), 3));
                int ix = (int)MathF.Floor(x / cw - shift);
                for (int i = ix - 1; i <= ix + 1; i++)
                {
                    uint s = Noise.Hash(seed + 5, StonePatterns.Mod(i, nx), StonePatterns.Mod(j, ny)) | 1u;
                    float cx = (i + shift + 0.5f + 0.35f * (StonePatterns.Next(ref s) - 0.5f)) * cw, cy = (j + 0.9f * (StonePatterns.Next(ref s) - 0.5f)) * ch;
                    float hw = cw * (0.6f + 0.5f * StonePatterns.Next(ref s)), t = (x - cx) / hw;
                    if (MathF.Abs(t) >= 1) continue;
                    float deep = ch * (0.3f + 0.5f * StonePatterns.Next(ref s)), front = cy - deep * (1 - t * t) + 0.5f * hw * (StonePatterns.Next(ref s) - 0.5f) * t + ragged, keen = StonePatterns.Next(ref s);
                    keen = (0.25f + 0.75f * keen) * StoneLayouts.Clamp01(3.2f * Value(x, y, wide, tall, 0.06f, 0.05f, seed + 6) - 0.7f);
                    if (y < front)
                    {
                        if (front - y < above)
                        {
                            above = front - y;
                            sharp = keen;
                        }
                        continue;
                    }
                    float back = (y - front) / (2.4f * ch);
                    if (back > 1.3f) continue;
                    rise = 1 - 0.75f * Math.Min(back, 1) - 0.12f * t * t;
                    lip = keen * StoneLayouts.Clamp01(1 - (y - front) / 0.018f);
                    under = sharp * StoneLayouts.Clamp01(1 - above / 0.014f);
                    return;
                }
            }
        }

        static void Burnt(ReadOnlySpan<float> q, float x, float y, float px, uint seed, out float h, out float r, out float g, out float b, out float mask)
        {
            float wide = q[Wide], tall = q[Long];
            float bx = x + 0.007f * (2 * Value(x, y, wide, tall, 0.05f, 0.12f, seed + 1) - 1) + 0.0032f * (2 * Value(x, y, wide, tall, 0.013f, 0.022f, seed + 2) - 1);
            float by = y + 0.006f * (2 * Value(x, y, wide, tall, 0.04f, 0.08f, seed + 3) - 1) + 0.0036f * (2 * Value(x, y, wide, tall, 0.011f, 0.03f, seed + 4) - 1);
            int first = Lists + (int)q[KnotCount] * KnotStride + (int)q[CrackCount] * CrackStride, n = (int)q[CharCount], col = n - 1;
            bx -= wide * MathF.Floor(bx / wide);
            for (int k = 0; k < n; k++)
                if (bx < (k + 1 < n ? q[first + k + 1] : wide)) { col = k; break; }
            float lo = q[first + col], hi = col + 1 < n ? q[first + col + 1] : wide;
            float left = bx - lo - Open(q, col, y, tall, seed), right = hi - bx - Open(q, (col + 1) % n, y, tall, seed);
            int rows = (int)q[CharRows];
            float ch = tall / rows, fy = by / ch + 0.37f * col;
            int row = (int)MathF.Floor(fy);
            uint own = Noise.Hash(seed + 11, col, StonePatterns.Mod(row, rows));
            float low = Cut(row), high = Cut(row + 1);
            if (fy < low) { high = low; low = Cut(--row); }
            else if (fy > high) { low = high; high = Cut(++row + 1); }
            own = Noise.Hash(seed + 11, col, StonePatterns.Mod(row, rows)) | 1u;
            float down = (fy - low) * ch - Gape(row), up = (high - fy) * ch - Gape(row + 1);
            float side = Math.Min(left, right), end = Math.Min(down, up), edge = Math.Min(side, end);
            float splitAt = StonePatterns.Next(ref own);
            if (splitAt < 0.35f)
            {
                float mid = lo + (hi - lo) * (0.35f + 0.3f * StonePatterns.Next(ref own));
                edge = Math.Min(edge, MathF.Abs(bx - mid) - 0.0009f);
            }
            float tone = StonePatterns.Next(ref own), lean = StonePatterns.Next(ref own) - 0.5f;
            float fibre = 0.6f * (Value(x, y, wide, tall, 1.1f * px, 0.03f, seed + 5) - 0.5f) + 0.5f * (Value(x, y, wide, tall, px, 0.01f, seed + 6) - 0.5f);
            float cloud = Value(x, y, wide, tall, 0.03f, 0.05f, seed + 7) - 0.5f;
            float open = StoneLayouts.Clamp01(0.5f - edge / (1.1f * px));
            float round = StoneLayouts.Clamp01(edge / 0.007f);
            h = 0.0012f + q[CrackDepth] + q[AdzeDepth] * 0.3f - q[CharDepth] * 0.5f + q[CharDepth] * ((1 - open) * (0.35f + 0.65f * (1 - (1 - round) * (1 - round))) + 0.18f * lean * (left - right) / (hi - lo) + 0.1f * fibre);
            float shade = (0.72f + 0.5f * tone) * (1 + 0.5f * fibre + 0.5f * cloud) * (0.8f + 0.2f * round) * (1 - 0.94f * open);
            float fleck = 0.5f * Value(x, y, wide, tall, 0.02f, 0.035f, seed + 8) + 0.3f * Value(x, y, wide, tall, 0.007f, 0.014f, seed + 9) + 0.2f * Value(x, y, wide, tall, 0.0025f, 0.006f, seed + 10);
            float near = 0.16f * (1 - StoneLayouts.Clamp01(edge / 0.012f));
            mask = StoneLayouts.Clamp01((fleck + near - 0.86f + 0.5f * q[CharAsh]) * 14) * (1 - open) * (0.65f + 0.7f * (fibre + 0.5f));
            float rust = StoneLayouts.Clamp01((Value(x, y, wide, tall, 0.025f, 0.06f, seed + 12) - 0.86f) * 9) * (1 - open);
            r = shade * (1 + 0.6f * rust);
            g = shade * (1 + 0.1f * rust);
            b = shade * (1.03f - 0.2f * rust);

            float Cut(int at) => at + 0.72f * (Unit(Noise.Hash(seed + 13, col, StonePatterns.Mod(at, rows))) - 0.5f);
        }

        static float Gape(int row) => 0.0009f + 0.0012f * Unit(Noise.Hash(77, row, 3));

        static float Open(ReadOnlySpan<float> q, int col, float y, float tall, uint seed)
        {
            float n = Unit(Noise.Hash(seed + 14, col, 1));
            return q[CharWidth] * (0.25f + 0.75f * n * n) * (0.35f + 0.5f * Value(0, y, 1, tall, 1, 0.09f, seed + 15 + (uint)col));
        }

        static float Thin(float off, float wide, float px) => Math.Clamp((0.5f * Math.Max(wide, px) + 0.5f * px - MathF.Abs(off)) / px, 0f, 1f) * Math.Min(1f, wide / px);

        static float Value(float x, float y, float wide, float tall, float cellX, float cellY, uint seed)
        {
            int nx = Math.Max(1, (int)MathF.Round(wide / cellX)), ny = Math.Max(1, (int)MathF.Round(tall / cellY));
            return StonePatterns.Value(x / wide * nx, y / tall * ny, nx, ny, seed);
        }

        static float Unit(uint h) => (h >> 8) * (1f / 16777216f);

        static float Wrap(float d, float tile) => d - tile * MathF.Round(d / tile);
    }
}
