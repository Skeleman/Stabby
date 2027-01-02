using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class StoneBed
    {
        public float TileM = 1f, SizeMin = 0.01f, SizeMax = 0.05f, Round, Fines = 0.3f, Relief = 1f, Gap = 1f;
        public uint[] Colors = { 0x808080u };
        public float[] Shares = { 1f };
        public uint FinesColor = 0x807060u;
        public float RoughLo = 0.7f, RoughHi = 0.9f, FinesRough = 0.85f;
        public LaidStones Laid;
    }

    public static class StonePatterns
    {
        public const int Size = 512, Layers = 5, MaxColors = 8, Stride = 20 + 4 * MaxColors;
        public const float SlopeRange = 3f;
        const int Planes = 7;
        const float Tau = 2 * MathF.PI;
        internal const int PTile = 0, PMin = 1, PMax = 2, PRound = 3, PFines = 4, PRelief = 5, PRoughLo = 6, PRoughHi = 7, PFinesRough = 8, PFinesC = 9, PCount = 12, PSeed = 13, PTop = 14, PGap = 15, PPalette = 16, PRange = PPalette + 4 * MaxColors, PRing = PRange + 1, PKind = PRing + 1, PAspect = PKind + 1;
        const int KindDaub = 1, KindMasonry = 2, KindWood = 3;

        public static List<LibraryMaterial> Beds(MaterialLibrary lib)
        {
            var beds = lib.GroundTable().FindAll(m => m.Ground.Stones != null);
            beds.AddRange(lib.Materials.FindAll(m => m.Stones != null || m.Daub != null || m.Masonry != null || m.Wood != null));
            return beds;
        }

        public static StoneBed BedOf(LibraryMaterial m) => m.Stones ?? m.Ground.Stones;

        public static float[] Params(LibraryMaterial m)
        {
            var p = new float[Stride];
            uint seed = 2166136261u;
            foreach (char c in m.Id ?? "") seed = (seed ^ c) * 16777619u;
            p[PSeed] = seed & 0xffff;
            p[PAspect] = 1;
            if (m.Daub != null)
            {
                p[PTile] = m.Daub.TileM;
                Lin(m.Color, p, PFinesC);
                p[PTop] = DaubPatterns.Top(m.Daub) / m.Daub.TileM;
                p[PGap] = DaubPatterns.Gap;
                p[PRange] = DaubPatterns.SlopeRange;
                p[PRing] = DaubPatterns.Ring;
                p[PKind] = KindDaub;
                return p;
            }
            if (m.Masonry != null)
            {
                p[PTile] = m.Masonry.TileM;
                p[PTop] = MasonryPatterns.Top(m.Masonry) / m.Masonry.TileM;
                p[PGap] = MasonryPatterns.Gap;
                p[PRange] = MasonryPatterns.SlopeRange;
                p[PRing] = MasonryPatterns.Ring;
                p[PKind] = KindMasonry;
                p[PCount] = Palette(m.Masonry.Colors, m.Masonry.Shares, p, PPalette);
                return p;
            }
            if (m.Wood != null)
            {
                p[PTile] = m.Wood.WideM;
                p[PAspect] = m.Wood.WideM / m.Wood.TileM;
                p[PTop] = WoodPatterns.Top(m.Wood) / m.Wood.WideM;
                p[PGap] = WoodPatterns.Gap;
                p[PRange] = WoodPatterns.SlopeRange;
                p[PRing] = WoodPatterns.Ring;
                p[PKind] = KindWood;
                return p;
            }
            var b = BedOf(m);
            p[PTile] = b.TileM;
            p[PMin] = b.SizeMin;
            p[PMax] = b.SizeMax;
            p[PRound] = b.Round;
            p[PFines] = b.Fines;
            p[PRelief] = b.Relief;
            p[PRoughLo] = b.RoughLo;
            p[PRoughHi] = b.RoughHi;
            p[PFinesRough] = b.FinesRough;
            Lin(b.FinesColor, p, PFinesC);
            p[PCount] = Palette(b.Colors, b.Shares, p, PPalette);
            p[PTop] = TopOf(p);
            p[PGap] = b.Gap;
            p[PRange] = SlopeRange;
            p[PRing] = b.Laid != null ? b.Laid.Gap : 0.5f * b.SizeMin;
            if (b.Laid != null) p[PTop] = Math.Max(p[PTop], StoneLayouts.Top(b.Laid) / b.TileM);
            return p;
        }

        public static float[] Plan(LibraryMaterial m)
        {
            var p = Params(m);
            var more = m.Daub != null ? DaubPatterns.Build(m.Daub, SeedOf(p)) : m.Masonry != null ? MasonryPatterns.Build(m.Masonry, SeedOf(p)) : m.Wood != null ? WoodPatterns.Build(m.Wood, SeedOf(p)) : BedOf(m).Laid is LaidStones laid ? StoneLayouts.Build(laid, p[PTile], SeedOf(p)) : Array.Empty<float>();
            Array.Resize(ref p, Stride + more.Length);
            more.CopyTo(p, Stride);
            return p;
        }

        public static (float Slot, float PerM, float TopM, float Slope) Look(List<LibraryMaterial> beds, LibraryMaterial m)
        {
            int slot = m == null ? -1 : beds.IndexOf(m);
            if (slot < 0) return default;
            var p = Params(m);
            return (slot + 1, 1 / p[PTile], TopM(p), p[PRange] / Math.Max(m.Ground?.Normal ?? 1f, 0.1f));
        }

        static uint SeedOf(ReadOnlySpan<float> p) => (uint)p[PSeed] * 7919u + 17u;

        public static float TopM(ReadOnlySpan<float> p) => p[PTop] * p[PTile];

        static float TopOf(ReadOnlySpan<float> p) => 0.5f * 1.15f * 0.65f * p[PRelief] * p[PMax] / p[PTile];

        internal static void Lin(uint c, float[] p, int o)
        {
            for (int k = 0; k < 3; k++)
            {
                float x = (c >> (16 - 8 * k) & 255) / 255f;
                p[o + k] = x * (x * (x * 0.305306f + 0.682171f) + 0.012523f);
            }
        }

        internal static int Palette(uint[] colors, float[] shares, float[] p, int o)
        {
            int n = Math.Min(colors.Length, MaxColors);
            float total = 0, run = 0;
            for (int k = 0; k < n; k++) total += k < shares.Length ? shares[k] : 1f;
            for (int k = 0; k < n; k++)
            {
                Lin(colors[k], p, o + 4 * k);
                run += k < shares.Length ? shares[k] : 1f;
                p[o + 4 * k + 3] = run / Math.Max(total, 1e-6f);
            }
            return n;
        }

        struct Stone
        {
            public uint Id;
            public float Lx, Ly, Rad, Tn;
        }

        public static void Row(ReadOnlySpan<float> p, int size, int y, Span<float> heights, Span<uint> albedo, Span<uint> relief)
        {
            for (int x = 0; x < size; x++)
            {
                Eval(p, x, y, size, out float h, out float r, out float g, out float b, out float rough, out float wear);
                relief[x] = Byte(wear) << 16;
                heights[x] = h;
                albedo[x] = Pack(MathF.Sqrt(Math.Max(r, 0)), MathF.Sqrt(Math.Max(g, 0)), MathF.Sqrt(Math.Max(b, 0)), rough);
            }
        }

        public static void Relief(ReadOnlySpan<float> p, ReadOnlySpan<float> heights, int size, int y, Span<uint> relief)
        {
            float top = p[PTop], k = size * 0.5f / p[PRange], flat = p[PAspect], ring = Math.Max(2f, p[PRing] / p[PTile] * size);
            for (int x = 0; x < size; x++)
            {
                float h = heights[y * size + x];
                float sx = (At(heights, size, x + 1, y) - At(heights, size, x - 1, y)) * k;
                float sy = (At(heights, size, x, y + 1) - At(heights, size, x, y - 1)) * k * flat;
                float occ = 0;
                for (int s = 1; s <= 2; s++)
                {
                    float d = ring * s;
                    for (int a = 0; a < 8; a++)
                    {
                        float ang = (a + 0.5f * s) * (MathF.PI / 4);
                        float dh = At(heights, size, x + (int)MathF.Round(d * Structures.TurnCos(ang)), y + (int)MathF.Round(d * flat * Structures.TurnSin(ang))) - h;
                        occ += Math.Clamp(dh * size / d, 0f, 1.5f);
                    }
                }
                float ao = 1 - p[PGap] * 0.55f * Math.Min(occ / 16f, 1f) * 1.6f;
                relief[x] = Pack(0.5f + 0.5f * sx, 0.5f + 0.5f * sy, p[PKind] == KindDaub ? (relief[x] >> 16 & 255) / 255f : h / top, Math.Clamp(ao, 0.3f, 1f));
            }
        }

        public static void Shade(uint albedo, uint relief, out float r, out float g, out float b)
        {
            float ao = (relief >> 24) / 255f;
            r = Sq(albedo) * ao;
            g = Sq(albedo >> 8) * ao;
            b = Sq(albedo >> 16) * ao;
        }

        static float Sq(uint c)
        {
            float x = (c & 255) / 255f;
            return x * x;
        }

        static float At(ReadOnlySpan<float> h, int size, int x, int y) => h[Mod(y, size) * size + Mod(x, size)];

        static void Eval(ReadOnlySpan<float> p, int x, int y, int size, out float h, out float r, out float g, out float b, out float rough, out float wear)
        {
            wear = 0;
            if (p[PKind] == KindDaub)
            {
                DaubPatterns.Lay(p, (x + 0.5f) / size, (y + 0.5f) / size, p[PTile] / size, SeedOf(p), out h, out r, out g, out b, out rough, out wear);
                return;
            }
            if (p[PKind] == KindMasonry)
            {
                MasonryPatterns.Lay(p, (x + 0.5f) / size, (y + 0.5f) / size, p[PTile] / size, SeedOf(p), out h, out r, out g, out b, out rough);
                return;
            }
            if (p[PKind] == KindWood)
            {
                WoodPatterns.Lay(p, (x + 0.5f) / size, (y + 0.5f) / size, SeedOf(p), out h, out r, out g, out b, out rough);
                return;
            }
            Scatter(p, x, y, size, out h, out r, out g, out b, out rough);
            if (p.Length > Stride) StoneLayouts.Lay(p, (x + 0.5f) / size, (y + 0.5f) / size, SeedOf(p), ref h, ref r, ref g, ref b, out rough);
        }

        static void Scatter(ReadOnlySpan<float> p, int x, int y, int size, out float h, out float r, out float g, out float b, out float rough)
        {
            float u = (x + 0.5f) / size, v = (y + 0.5f) / size, tile = p[PTile];
            uint seed = SeedOf(p);
            float smin = p[PMin] / tile, smax = p[PMax] / tile;
            int pf = Math.Max(4, (int)MathF.Round(0.6f / smin));
            float grit = 0.6f * Value(u, v, pf, seed + 1) + 0.4f * Value(u, v, pf * 3, seed + 2);
            float sand = Unit(Noise.Hash(seed + 3, x, y)), clump = Unit(Noise.Hash(seed + 4, x >> 1, y >> 1));
            h = smin * 0.12f * p[PRelief] * (grit + 0.35f * sand);
            float fv = (0.8f + 0.35f * (grit - 0.5f) + 0.25f * (sand - 0.5f)) * (clump < 0.08f ? 0.6f : clump > 0.95f ? 1.35f : 1f);
            r = p[PFinesC] * fv;
            g = p[PFinesC + 1] * fv;
            b = p[PFinesC + 2] * fv;
            rough = p[PFinesRough];
            var best = new Stone();
            float round = p[PRound], fines = p[PFines];
            float patch = 0.65f * Value(u, v, 4, seed + 9) + 0.35f * Value(u, v, 9, seed + 10);
            for (int l = 0; l < Layers; l++)
            {
                float t = l / (float)(Layers - 1), sl = smax * (float)FMath.Pow(smin / smax, t);
                int cells = Math.Max(1, (int)MathF.Round(1 / sl));
                float bare = Math.Clamp((patch - 0.58f) * 6f, 0f, 1f) * Math.Min(1f, 2f * fines);
                float occ = (1 - fines) * (0.72f + 0.2f * t) * (1 + 1.6f * fines * (patch - 0.5f)) * (1 - 0.85f * bare * (1 - 0.5f * t));
                float cx = u * cells, cy = v * cells;
                int ix = (int)MathF.Floor(cx), iy = (int)MathF.Floor(cy);
                uint ls = seed * 31u + (uint)l * 101u;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        uint s = Noise.Hash(ls, Mod(ix + dx, cells), Mod(iy + dy, cells));
                        if (Unit(s) > occ) continue;
                        float rad = 0.5f * (0.8f + 0.5f * Next(ref s)), asp = 1 + 0.7f * Next(ref s) * Next(ref s);
                        float qx = cx - (ix + dx + 0.5f + 0.8f * (Next(ref s) - 0.5f)), qy = cy - (iy + dy + 0.5f + 0.8f * (Next(ref s) - 0.5f));
                        if (qx * qx + qy * qy > rad * rad * asp * asp * 1.1f) continue;
                        float phi = Tau * Next(ref s), cs = Structures.TurnCos(phi), sn = Structures.TurnSin(phi);
                        float lx = (qx * cs + qy * sn) / asp, ly = -qx * sn + qy * cs;
                        float poly = 1e9f, a0 = Tau * Next(ref s);
                        int planes = 4 + (int)(Next(ref s) * (Planes - 3));
                        for (int k = 0; k < planes; k++)
                        {
                            float th = a0 + Tau * (k + 0.7f * (Next(ref s) - 0.5f)) / planes;
                            poly = Math.Min(poly, rad * (0.55f + 0.4f * Next(ref s)) - (lx * Structures.TurnCos(th) + ly * Structures.TurnSin(th)));
                        }
                        float len = MathF.Sqrt(lx * lx + ly * ly), ux = len > 1e-6f ? lx / len : 1, uy = len > 1e-6f ? ly / len : 0;
                        float w1 = Tau * Next(ref s), w2 = Tau * Next(ref s);
                        float s2 = 2 * ux * uy, c2 = ux * ux - uy * uy, s3 = uy * (3 - 4 * uy * uy), c3 = ux * (4 * ux * ux - 3);
                        float ell = rad * (0.92f + 0.07f * (s2 * Structures.TurnCos(w1) + c2 * Structures.TurnSin(w1)) + 0.04f * (s3 * Structures.TurnCos(w2) + c3 * Structures.TurnSin(w2))) - len;
                        float e = poly + (ell - poly) * round;
                        if (e <= 0) continue;
                        float tn = Math.Min(e / (0.75f * rad), 1f);
                        float facet = Math.Min(1f, 1.3f * tn), prof = facet + (MathF.Sqrt(tn * (2 - tn)) - facet) * round;
                        float tx = Next(ref s) - 0.5f, ty = Next(ref s) - 0.5f;
                        float hs = rad / cells * (0.3f + 0.35f * Next(ref s)) * p[PRelief] * prof * (1 + 0.5f * (tx * lx + ty * ly) / rad);
                        if (hs <= h) continue;
                        h = hs;
                        best = new Stone { Id = s | 1u, Lx = lx / rad, Ly = ly / rad, Rad = rad / cells, Tn = tn };
                    }
            }
            if (best.Id == 0) return;
            uint id = best.Id;
            float pick = Next(ref id);
            int n = (int)p[PCount], c = 0;
            while (c < n - 1 && pick > p[PPalette + 4 * c + 3]) c++;
            int o = PPalette + 4 * c;
            float val = 0.86f + 0.28f * Next(ref id), warm = 0.08f * (Next(ref id) - 0.5f);
            float gf = 3f + 4f * Next(ref id), spk = 0.5f * Next(ref id) * Next(ref id);
            uint gs = id;
            float grain = 0.6f * Lattice(best.Lx * gf, best.Ly * gf, gs) + 0.4f * Lattice(best.Lx * gf * 2.7f, best.Ly * gf * 2.7f, gs + 1);
            float tone = val * (0.86f + 0.28f * grain) * (1 + spk * (sand - 0.5f) * 1.6f);
            if (Next(ref id) < 0.15f)
            {
                float va = Tau * Next(ref id), vo = Next(ref id) - 0.5f;
                float d = MathF.Abs(best.Lx * Structures.TurnCos(va) + best.Ly * Structures.TurnSin(va) - vo);
                tone *= 1 + 0.35f * Math.Max(0, 1 - d / 0.06f);
            }
            tone *= 0.82f + 0.18f * Math.Min(1f, best.Tn * 3f);
            r = p[o] * tone * (1 + warm);
            g = p[o + 1] * tone;
            b = p[o + 2] * tone * (1 - warm);
            rough = p[PRoughLo] + (p[PRoughHi] - p[PRoughLo]) * Next(ref id) + 0.06f * (grain - 0.5f);
        }

        internal static float Next(ref uint s)
        {
            s ^= s << 13;
            s ^= s >> 17;
            s ^= s << 5;
            return (s >> 8) * (1f / 16777216f);
        }

        static float Unit(uint h) => (h >> 8) * (1f / 16777216f);

        internal static float Lattice(float x, float y, uint seed)
        {
            int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3 - 2 * fx);
            fy = fy * fy * (3 - 2 * fy);
            float a = Unit(Noise.Hash(seed, ix, iy)), b = Unit(Noise.Hash(seed, ix + 1, iy)), c = Unit(Noise.Hash(seed, ix, iy + 1)), d = Unit(Noise.Hash(seed, ix + 1, iy + 1));
            return (a + (b - a) * fx) * (1 - fy) + (c + (d - c) * fx) * fy;
        }

        internal static float Value(float u, float v, int period, uint seed) => Value(u * period, v * period, period, period, seed);

        internal static float Value(float x, float y, int across, int along, uint seed)
        {
            int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3 - 2 * fx);
            fy = fy * fy * (3 - 2 * fy);
            int x0 = Mod(ix, across), x1 = Mod(ix + 1, across), y0 = Mod(iy, along), y1 = Mod(iy + 1, along);
            float a = Unit(Noise.Hash(seed, x0, y0)), b = Unit(Noise.Hash(seed, x1, y0)), c = Unit(Noise.Hash(seed, x0, y1)), d = Unit(Noise.Hash(seed, x1, y1));
            return (a + (b - a) * fx) * (1 - fy) + (c + (d - c) * fx) * fy;
        }

        internal static int Mod(int a, int p) => ((a % p) + p) % p;

        static uint Pack(float r, float g, float b, float a) => Byte(r) | Byte(g) << 8 | Byte(b) << 16 | Byte(a) << 24;

        static uint Byte(float f) => (uint)MathF.Round(Math.Clamp(f, 0f, 1f) * 255f);
    }
}
