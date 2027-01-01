using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class Daub
    {
        public float TileM = 2f, Grain = 0.1f, Tone = 0.08f, Wave = 0.0005f, Pits = 0.5f, Rough = 0.8f;
        public DaubStraw Straw;
        public DaubPatches Patches;
        public DaubCracks Cracks;
    }

    public sealed class DaubStraw
    {
        public float PerM2 = 400, LengthMin = 0.01f, LengthMax = 0.06f, WidthMin = 0.002f, WidthMax = 0.005f, Bent = 0.3f, Buried = 0.4f, Relief = 0.0006f;
        public uint[] Colors = { 0xcbb27au };
        public float[] Shares = { 1f };
    }

    public sealed class DaubPatches
    {
        public float Share = 0.08f, Size = 0.12f, Depth = 0.001f, Ragged = 0.5f, Soft = 0.1f, Grain = 0.2f, Rough = 0.8f, Plate;
        public uint Color = 0x8d7858u, Deep = 0x6e5a3cu;
    }

    public sealed class DaubCracks
    {
        public float Cell = 0.35f, Width = 0.0012f, Stretch = 1f, Share = 0.5f, Dark = 0.7f;
    }

    static class DaubPatterns
    {
        public const float SlopeRange = 0.5f, Ring = 0.006f, Gap = 3;
        const int Grain = 0, Tone = 1, Wave = 2, Pitted = 3, Rough = 4,
            StrawCells = 5, StrawCount = 6, StrawLo = 7, StrawHi = 8, StrawThin = 9, StrawWide = 10, StrawBent = 11, StrawBuried = 12, StrawRelief = 13, StrawColors = 14,
            PatchAt = 15, PatchCells = 16, PatchDepth = 17, PatchRagged = 18, PatchSoft = 19, PatchGrain = 20, PatchRough = 21, PatchPlate = 22, PatchColor = 23, DeepColor = 26,
            CrackX = 29, CrackY = 30, CrackWidth = 31, CrackShare = 32, CrackDark = 33, Straws = 34, Total = Straws + 4 * StonePatterns.MaxColors;
        const int Probe = 96;
        const float Tau = 2 * MathF.PI;

        public static float Top(Daub c) => 0.0022f + 2 * c.Wave + (c.Straw?.Relief ?? 0) + (c.Patches?.Depth ?? 0);

        public static float[] Build(Daub c, uint seed)
        {
            var q = new float[Total];
            q[Grain] = c.Grain;
            q[Tone] = c.Tone;
            q[Wave] = c.Wave;
            q[Pitted] = c.Pits;
            q[Rough] = c.Rough;
            if (c.Straw != null)
            {
                var s = c.Straw;
                int cells = Math.Max(3, (int)(c.TileM / (0.56f * s.LengthMax + s.WidthMax)));
                float cell = c.TileM / cells;
                q[StrawCells] = cells;
                q[StrawCount] = s.PerM2 * cell * cell;
                q[StrawLo] = s.LengthMin;
                q[StrawHi] = s.LengthMax;
                q[StrawThin] = s.WidthMin;
                q[StrawWide] = s.WidthMax;
                q[StrawBent] = s.Bent;
                q[StrawBuried] = s.Buried;
                q[StrawRelief] = s.Relief;
                q[StrawColors] = StonePatterns.Palette(s.Colors, s.Shares, q, Straws);
            }
            if (c.Patches != null)
            {
                var k = c.Patches;
                q[PatchCells] = c.TileM / k.Size;
                q[PatchDepth] = k.Depth;
                q[PatchRagged] = k.Ragged;
                q[PatchSoft] = k.Soft;
                q[PatchGrain] = k.Grain;
                q[PatchRough] = k.Rough;
                q[PatchPlate] = k.Plate > 0 ? Math.Max(3, MathF.Round(c.TileM / k.Plate)) : 0;
                StonePatterns.Lin(k.Color, q, PatchColor);
                StonePatterns.Lin(k.Deep, q, DeepColor);
                var field = new float[Probe * Probe];
                for (int i = 0; i < field.Length; i++) field[i] = Worn(q, (i % Probe + 0.5f) / Probe, (i / Probe + 0.5f) / Probe, c.TileM, seed);
                Array.Sort(field);
                q[PatchAt] = field[Math.Clamp((int)((1 - k.Share) * field.Length), 0, field.Length - 1)];
            }
            if (c.Cracks != null)
            {
                var k = c.Cracks;
                float side = MathF.Sqrt(k.Stretch);
                q[CrackX] = Math.Max(3, MathF.Round(c.TileM / k.Cell * side));
                q[CrackY] = Math.Max(3, MathF.Round(c.TileM / k.Cell / side));
                q[CrackWidth] = k.Width;
                q[CrackShare] = k.Share;
                q[CrackDark] = k.Dark;
            }
            return q;
        }

        public static void Lay(ReadOnlySpan<float> bed, float u, float v, float px, uint seed, out float h, out float r, out float g, out float b, out float rough)
        {
            var q = bed.Slice(StonePatterns.Stride);
            float tile = bed[StonePatterns.PTile], top = bed[StonePatterns.PTop];
            r = bed[StonePatterns.PFinesC];
            g = bed[StonePatterns.PFinesC + 1];
            b = bed[StonePatterns.PFinesC + 2];
            float slow = StoneLayouts.Fbm(u, v, 5 * tile, seed + 301, 4, 0.62f), mid = StoneLayouts.Fbm(u, v, 30 * tile, seed + 311, 2, 0.7f);
            float sand = StonePatterns.Value(u, v, (int)MathF.Round(110 * tile), seed + 321) - 0.5f, dust = StonePatterns.Value(u, v, (int)MathF.Round(256 * tile), seed + 322) - 0.5f;
            float grit = 0.55f * sand + 0.75f * dust;
            float up = 0.0012f + q[Wave] * (StoneLayouts.Fbm(u, v, 3 * tile, seed + 331, 2, 0.5f) * 3 + 1) + 0.0005f * mid + 0.0046f * q[Grain] * grit;
            float shade = 1 + q[Tone] * (1.6f * slow + 0.9f * mid) + q[Grain] * 2 * grit;
            rough = q[Rough] + 0.03f * grit + 0.02f * mid;
            float fleck = StonePatterns.Value(u, v, (int)MathF.Round(170 * tile), seed + 341);
            shade *= 1 - 2.2f * q[Grain] * StoneLayouts.Clamp01((fleck - 0.84f) * 9) + 1.6f * q[Grain] * StoneLayouts.Clamp01((0.15f - fleck) * 9);

            float worn = 0;
            if (q[PatchCells] > 0)
            {
                float craze = StoneLayouts.Fbm(u, v, 75 * tile, seed + 351, 2, 0.9f), soft = q[PatchSoft], from = 0.5f - q[PatchAt] / soft + 2.7f * craze + 0.9f * dust;
                bool plates = q[PatchPlate] > 0;
                int n = plates ? 2 : 1;
                for (int j = 0; j < n; j++)
                    for (int i = 0; i < n; i++)
                        worn += StoneLayouts.Clamp01(from + Worn(q, u + 0.5f * (i - 0.5f * (n - 1)) * px / tile, v + 0.5f * (j - 0.5f * (n - 1)) * px / tile, tile, seed) / soft) / (n * n);
                worn = worn * worn * (3 - 2 * worn);
                float w = worn * (1 - (plates ? 0.35f : 1) * (1 - StoneLayouts.Clamp01(0.62f + 1.1f * mid + 1.9f * StoneLayouts.Fbm(u, v, 9 * tile, seed + 352, 1, 1))));
                float inner = 1 + q[PatchGrain] * (3.2f * craze + 1.3f * grit) + q[Tone] * slow;
                r += (q[PatchColor] * inner - r) * w;
                g += (q[PatchColor + 1] * inner - g) * w;
                b += (q[PatchColor + 2] * inner - b) * w;
                up += worn * (0.0006f * craze - q[PatchDepth]);
                rough += worn * (q[PatchRough] - q[Rough] + 0.1f * craze);
                if (plates)
                {
                    float deep = worn * StoneLayouts.Clamp01((StonePatterns.Value(u, v, (int)MathF.Round(13 * tile), seed + 353) + 0.5f * StoneLayouts.Fbm(u, v, 45 * tile, seed + 354, 2, 0.8f) - 0.93f) * 12);
                    r += (q[DeepColor] * inner - r) * deep;
                    g += (q[DeepColor + 1] * inner - g) * deep;
                    b += (q[DeepColor + 2] * inner - b) * deep;
                    up -= 0.5f * q[PatchDepth] * deep;
                }
            }
            if (q[CrackX] > 0)
            {
                float crack = Crack(q, u, v, tile, px, seed) * (q[PatchPlate] > 0 ? 1 - 0.85f * worn : 1), dark = q[CrackDark] * crack;
                r *= 1 - 0.92f * dark;
                g *= 1 - dark;
                b *= 1 - Math.Min(1.12f * dark, 1f);
                up -= 0.0009f * crack;
            }
            if (q[Pitted] > 0)
            {
                float pit = StoneLayouts.Pits(u, v, tile, seed + 371) * StoneLayouts.Clamp01((StonePatterns.Value(u, v, (int)MathF.Round(22 * tile), seed + 372) - 1 + 0.5f * q[Pitted]) * 8);
                shade *= 1 - 0.55f * pit;
                up -= 0.0011f * pit;
            }
            r *= shade;
            g *= shade;
            b *= shade;
            if (q[StrawCells] > 0) Straw(q, u, v, tile, px, seed, worn, ref up, ref r, ref g, ref b, ref rough);
            h = Math.Clamp(up / tile, 0, top);
        }

        static float Worn(ReadOnlySpan<float> q, float u, float v, float tile, uint seed)
        {
            float cells = q[PatchCells], rag = q[PatchRagged];
            float big = StoneLayouts.Fbm(u, v, 0.55f * cells, seed + 401, 4, 0.55f);
            float crumb = StoneLayouts.Fbm(u, v, 9 * tile, seed + 411, 1, 1) + 0.5f;
            big += rag * (0.05f + 0.3f * crumb * crumb) * StoneLayouts.Fbm(u, v, 28 * tile, seed + 421, 3, 0.75f);
            big += 0.35f * StoneLayouts.Fbm(u, v, 2 * tile, seed + 404, 2, 0.5f);
            int n = (int)q[PatchPlate];
            if (n == 0) return big;
            return big + 0.26f * Plate(u, v, tile, n, seed + 423) + 0.17f * rag * crumb * crumb * Plate(u, v, tile, 4 * n, seed + 427);
        }

        static float Plate(float u, float v, float tile, int n, uint seed)
        {
            float bend = 0.03f * n / tile;
            float x = u * n + bend * StoneLayouts.Fbm(u, v, 16 * tile, seed, 3, 0.8f), y = v * n + bend * StoneLayouts.Fbm(u, v, 16 * tile, seed + 1, 3, 0.8f), near = 1e9f;
            int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
            uint own = 1;
            for (int j = iy - 1; j <= iy + 1; j++)
                for (int i = ix - 1; i <= ix + 1; i++)
                {
                    uint s = Noise.Hash(seed + 2, StonePatterns.Mod(i, n), StonePatterns.Mod(j, n)) | 1u;
                    float cx = i + 0.1f + 0.8f * StonePatterns.Next(ref s) - x, cy = j + 0.1f + 0.8f * StonePatterns.Next(ref s) - y, d = cx * cx + cy * cy;
                    if (d >= near) continue;
                    near = d;
                    own = s;
                }
            return StonePatterns.Next(ref own) - 0.5f;
        }

        static float Crack(ReadOnlySpan<float> q, float u, float v, float tile, float px, uint seed)
        {
            int nx = (int)q[CrackX], ny = (int)q[CrackY];
            float cw = tile / nx, ch = tile / ny;
            float x = u * nx + 0.55f * StoneLayouts.Fbm(u, v, 1.1f * nx, seed + 431, 2, 0.5f) + 0.026f / cw * StoneLayouts.Fbm(u, v, 24 * tile, seed + 433, 3, 0.6f);
            float y = v * ny + 0.55f * StoneLayouts.Fbm(u, v, 1.1f * ny, seed + 441, 2, 0.5f) + 0.026f / ch * StoneLayouts.Fbm(u, v, 24 * tile, seed + 443, 3, 0.6f);
            int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y), bi = 0, bj = 0;
            float bx = 0, by = 0, near = 1e9f;
            for (int j = iy - 1; j <= iy + 1; j++)
                for (int i = ix - 1; i <= ix + 1; i++)
                {
                    Centre(i, j, nx, ny, cw, ch, seed, out float cx, out float cy);
                    cx -= x * cw;
                    cy -= y * ch;
                    float d = cx * cx + cy * cy / (ch / cw * (ch / cw));
                    if (d >= near) continue;
                    near = d;
                    bx = cx;
                    by = cy;
                    bi = i;
                    bj = j;
                }
            uint own = Noise.Hash(seed + 451, StonePatterns.Mod(bi, nx), StonePatterns.Mod(bj, ny));
            float flat = cw / ch, hit = 0;
            for (int j = bj - 2; j <= bj + 2; j++)
                for (int i = bi - 2; i <= bi + 2; i++)
                {
                    if (i == bi && j == bj) continue;
                    uint other = Noise.Hash(seed + 451, StonePatterns.Mod(i, nx), StonePatterns.Mod(j, ny)), s = Noise.Hash(seed + 461, (int)(own ^ other), (int)(own + other)) | 1u;
                    Centre(i, j, nx, ny, cw, ch, seed, out float cx, out float cy);
                    cx -= x * cw;
                    cy -= y * ch;
                    float ex = cx - bx, ey = (cy - by) * flat, len = Math.Max(StoneLayouts.Length(ex, ey), 1e-5f);
                    float d = (0.5f * (cx + bx) * ex + 0.5f * (cy + by) * flat * ey) / len;
                    if (d > 3 * px + q[CrackWidth] || StonePatterns.Next(ref s) > q[CrackShare]) continue;
                    float wide = q[CrackWidth] * (0.45f + 1.1f * StonePatterns.Next(ref s)) * StoneLayouts.Clamp01(0.9f + 3.5f * StoneLayouts.Fbm(u, v, 6 * tile, seed + 471, 3, 0.7f));
                    hit = Math.Max(hit, Cover(d, wide, px));
                }
            return hit;
        }

        static void Centre(int i, int j, int nx, int ny, float cw, float ch, uint seed, out float x, out float y)
        {
            uint s = Noise.Hash(seed + 481, StonePatterns.Mod(i, nx), StonePatterns.Mod(j, ny)) | 1u;
            x = (i + 0.08f + 0.84f * StonePatterns.Next(ref s)) * cw;
            y = (j + 0.08f + 0.84f * StonePatterns.Next(ref s)) * ch;
        }

        static float Cover(float off, float wide, float px) => Math.Clamp((0.5f * wide + 0.42f * px - MathF.Abs(off)) / (0.84f * px), 0f, Math.Min(1f, 1.1f * wide / px));

        static void Straw(ReadOnlySpan<float> q, float u, float v, float tile, float px, uint seed, float worn, ref float up, ref float r, ref float g, ref float b, ref float rough)
        {
            int cells = (int)q[StrawCells], hits = 0;
            float cell = tile / cells, x = u * cells, y = v * cells;
            int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
            int room = 9 * (int)(q[StrawCount] * 1.65f + 1);
            Span<float> rank = stackalloc float[room], cover = stackalloc float[room], under = stackalloc float[room], lift = stackalloc float[room], tone = stackalloc float[room];
            Span<int> color = stackalloc int[room];
            for (int j = iy - 1; j <= iy + 1; j++)
                for (int i = ix - 1; i <= ix + 1; i++)
                {
                    uint s = Noise.Hash(seed + 501, StonePatterns.Mod(i, cells), StonePatterns.Mod(j, cells)) | 1u;
                    float thick = StonePatterns.Value((StonePatterns.Mod(i, cells) + 0.5f) / cells, (StonePatterns.Mod(j, cells) + 0.5f) / cells, Math.Max(2, (int)MathF.Round(4 * tile)), seed + 511);
                    int count = (int)(q[StrawCount] * (0.35f + 1.3f * thick) + StonePatterns.Next(ref s));
                    for (int k = 0; k < count; k++)
                    {
                        uint z = Noise.Hash(s, k, 5) | 1u;
                        float dx = (x - i - StonePatterns.Next(ref z)) * cell, dy = (y - j - StonePatterns.Next(ref z)) * cell, n = StonePatterns.Next(ref z);
                        float half = 0.5f * (q[StrawLo] + (q[StrawHi] - q[StrawLo]) * n * n);
                        if (dx * dx + dy * dy > (half + 3 * px) * (half + 3 * px)) continue;
                        float phi = Tau * StonePatterns.Next(ref z), cs = Structures.TurnCos(phi), sn = Structures.TurnSin(phi);
                        float a = dx * cs + dy * sn, c = dy * cs - dx * sn, wide = q[StrawThin] + (q[StrawWide] - q[StrawThin]) * StonePatterns.Next(ref z) * (0.4f + 0.6f * n);
                        if (MathF.Abs(a) > half + 2 * px) continue;
                        float t = Math.Clamp(a / half, -1f, 1f), kink = StonePatterns.Next(ref z), curve = StonePatterns.Next(ref z) - 0.5f;
                        if (kink < q[StrawBent]) c -= half * 1.1f * curve * Math.Max(0, t - 1.2f * (StonePatterns.Next(ref z) - 0.5f));
                        else c -= half * 0.14f * curve * (t * t - 0.33f);
                        wide *= 1 - 0.55f * StonePatterns.Next(ref z) * (0.5f + 0.5f * t);
                        float ends = Math.Clamp((half - MathF.Abs(a)) / px + 0.5f, 0f, 1f), rise = StonePatterns.Next(ref z), draw = StonePatterns.Next(ref z);
                        float sink = StoneLayouts.Clamp01((StonePatterns.Value(0.5f + 0.16f * t, 0.37f, 9, z) + 0.9f * rise - 1.45f * q[StrawBuried] * (1 - 0.7f * worn)) * 3.5f);
                        float seen = Cover(c, wide, px) * ends * sink, low = Cover(c + 0.55f * px + 0.5f * wide, 0.8f * px, px) * ends * sink * (sn * sn > 0.97f ? 0.3f : 1);
                        if (cs < 0) low = Cover(c - 0.55f * px - 0.5f * wide, 0.8f * px, px) * ends * sink;
                        if (seen < 0.02f && low < 0.02f) continue;
                        int at = hits++;
                        for (; at > 0 && rank[at - 1] > rise; at--)
                        {
                            rank[at] = rank[at - 1];
                            cover[at] = cover[at - 1];
                            under[at] = under[at - 1];
                            lift[at] = lift[at - 1];
                            tone[at] = tone[at - 1];
                            color[at] = color[at - 1];
                        }
                        rank[at] = rise;
                        cover[at] = seen;
                        under[at] = low;
                        lift[at] = q[StrawRelief] * (0.35f + 0.65f * rise);
                        tone[at] = (0.9f + 0.2f * draw) * (1 + 0.1f * Math.Clamp(2 * c / wide, -1f, 1f) * (cs < 0 ? -1 : 1));
                        color[at] = StoneLayouts.Pick(q, Straws, (int)q[StrawColors], StonePatterns.Next(ref z));
                    }
                }
            for (int k = 0; k < hits; k++)
            {
                float dark = 1 - 0.3f * under[k] * (1 - cover[k]);
                r *= dark;
                g *= dark;
                b *= dark;
                StoneLayouts.Toward(q, color[k], tone[k], cover[k], ref r, ref g, ref b);
                up += lift[k] * cover[k];
                rough += 0.02f * cover[k];
            }
        }
    }
}
