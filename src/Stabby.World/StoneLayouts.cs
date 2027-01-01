using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class LaidStones
    {
        public float SizeMin = 0.07f, SizeMax = 0.37f, Mean = 0.205f, Gap = 0.024f, Sink = 0.018f, Dome = 0.17f, Spread = 0.12f;
        public uint[] Patches = Array.Empty<uint>();
        public float[] PatchShares = Array.Empty<float>();
    }

    static class StoneLayouts
    {
        public const int MaxPatches = 4;
        const int Count = 0, Gap = 1, Sink = 2, Dome = 3, Spread = 4, PatchCount = 5, Patch = 6, Head = Patch + 4 * MaxPatches;
        const int X = 0, Y = 1, Wide = 2, Reach = 3, Cos = 4, Sin = 5, Squash = 6, Soft = 7, Tone = 8, Draw = 9, First = 10, Cuts = 11, Rec = 12;
        const int Tries = 260, MaxStones = 400, PitsPerM = 36;
        const float Over = 1.32f, Full = 0.24f, Tau = 2 * MathF.PI;

        public static float Top(LaidStones l) => l.Sink + 0.625f * l.Dome * Math.Min(l.SizeMax, Full) + 0.011f;

        public static float GapOf(ReadOnlySpan<float> bed) => bed[StonePatterns.Stride + Gap];

        public static float[] Build(LaidStones l, float tile, uint seed)
        {
            uint s = Noise.Hash(seed, 11, 7) | 1u;
            var size = new List<float>();
            for (float area = 0; area < 0.92f * tile * tile && size.Count < MaxStones;)
            {
                float d = Math.Clamp(l.Mean * (float)FMath.Exp(0.42f * Normal(ref s)), l.SizeMin, l.SizeMax);
                size.Add(d);
                area += MathF.PI / 4 * d * d;
            }
            size.Sort((a, b) => b.CompareTo(a));
            var at = new List<(float X, float Y, float D)>();
            foreach (float d in size)
            {
                (float X, float Y, float D) best = default;
                float snug = float.MaxValue;
                for (int k = 0; k < Tries; k++)
                {
                    float x = tile * StonePatterns.Next(ref s), y = tile * StonePatterns.Next(ref s), c = tile;
                    foreach (var o in at) c = Math.Min(c, Length(Wrap(o.X - x, tile), Wrap(o.Y - y, tile)) - 0.5f * (d + o.D));
                    if (c < -0.06f * d || c >= snug) continue;
                    snug = c;
                    best = (x, y, d);
                }
                if (snug < float.MaxValue) at.Add(best);
            }

            int patches = Math.Min(Math.Min(l.Patches.Length, l.PatchShares.Length), MaxPatches);
            var q = new List<float>(new float[Head + Rec * at.Count]) { [Count] = at.Count, [Gap] = l.Gap, [Sink] = l.Sink, [Dome] = l.Dome, [Spread] = l.Spread, [PatchCount] = patches };
            float total = 0, run = 0;
            for (int k = 0; k < patches; k++) total += l.PatchShares[k];
            for (int k = 0; k < patches; k++)
            {
                var c = new float[3];
                StonePatterns.Lin(l.Patches[k], c, 0);
                run += l.PatchShares[k];
                for (int i = 0; i < 3; i++) q[Patch + 4 * k + i] = c[i];
                q[Patch + 4 * k + 3] = run / Math.Max(total, 1e-6f);
            }
            for (int k = 0; k < at.Count; k++)
            {
                var (x, y, d) = at[k];
                float r = 0.5f * d * Over, phi = Tau * StonePatterns.Next(ref s), cs = Structures.TurnCos(phi), sn = Structures.TurnSin(phi);
                float sq = MathF.Sqrt(1 + 1.1f * (float)FMath.Pow(StonePatterns.Next(ref s), 1.2f) * Math.Clamp(1.25f - d / l.SizeMax, 0.3f, 1f));
                int o = Head + Rec * k, first = q.Count, planes = 3 + (int)(4 * StonePatterns.Next(ref s));
                q[o + X] = x;
                q[o + Y] = y;
                q[o + Wide] = d;
                q[o + Reach] = 4 * r * r;
                q[o + Cos] = cs;
                q[o + Sin] = sn;
                q[o + Squash] = sq;
                q[o + Soft] = r * (0.035f + 0.1f * StonePatterns.Next(ref s));
                q[o + Draw] = 1 + (int)(StonePatterns.Next(ref s) * 60000);
                q[o + Tone] = StonePatterns.Next(ref s);
                q[o + First] = first;
                float a0 = Tau * StonePatterns.Next(ref s);
                for (int j = 0; j < planes; j++)
                {
                    float th = a0 + Tau * (j + 0.7f * (StonePatterns.Next(ref s) - 0.5f)) / planes, ct = Structures.TurnCos(th), st = Structures.TurnSin(th);
                    q.Add(ct * cs / sq - st * sn * sq);
                    q.Add(ct * sn / sq + st * cs * sq);
                    q.Add(r * (0.56f + 0.025f * planes + 0.3f * StonePatterns.Next(ref s)));
                }
                for (int j = 0; j < at.Count; j++)
                {
                    float dx = Wrap(at[j].X - x, tile), dy = Wrap(at[j].Y - y, tile), far = Length(dx, dy), dj = at[j].D;
                    if (j == k || far > 0.85f * (d + dj) * Over + 0.02f) continue;
                    q.Add(dx / far);
                    q.Add(dy / far);
                    q.Add(0.5f * far + 0.125f * (d * d - dj * dj) / far - 0.5f * l.Gap);
                }
                q[o + Cuts] = (q.Count - first) / 3;
            }
            var all = q.ToArray();
            var edge = new bool[at.Count];
            for (int i = 0; i < 2 * StonePatterns.Size; i++)
            {
                float along = (i / 2 + 0.5f) / StonePatterns.Size;
                int k = Nearest(all, tile, seed, (i & 1) == 0 ? 0 : along, (i & 1) == 0 ? along : 0, out float e, out _, out _);
                if (k >= 0 && e > 0) edge[k] = true;
            }
            for (int k = 0; k < at.Count; k++)
            {
                int o = Head + Rec * k + Tone;
                all[o] = edge[k] ? 0.03f + 0.4f * all[o] : 0.56f + 0.41f * all[o];
            }
            return all;
        }

        static int Nearest(ReadOnlySpan<float> q, float tile, uint seed, float u, float v, out float e, out float lx, out float ly)
        {
            float x = u * tile + 0.016f * Fbm(u, v, 4.5f * tile, seed + 31, 3, 0.5f) + 0.009f * Fbm(u, v, 12 * tile, seed + 131, 3, 0.5f);
            float y = v * tile + 0.016f * Fbm(u, v, 4.5f * tile, seed + 47, 3, 0.5f) + 0.009f * Fbm(u, v, 12 * tile, seed + 147, 3, 0.5f);
            int best = -1;
            e = -1;
            lx = ly = 0;
            for (int k = 0, o = Head; k < (int)q[Count]; k++, o += Rec)
            {
                float dx = Wrap(x - q[o + X], tile), dy = Wrap(y - q[o + Y], tile);
                if (dx * dx + dy * dy > q[o + Reach]) continue;
                float sq = q[o + Squash], ax = (dx * q[o + Cos] + dy * q[o + Sin]) / sq, ay = (dy * q[o + Cos] - dx * q[o + Sin]) * sq;
                float round = 1.03f * 0.5f * q[o + Wide] * Over - Length(ax, ay), m = round, soft = q[o + Soft], sum = 0;
                int first = (int)q[o + First], end = first + 3 * (int)q[o + Cuts];
                for (int f = first; f < end; f += 3) m = Math.Min(m, q[f + 2] - dx * q[f] - dy * q[f + 1]);
                if (m <= e) continue;
                for (int f = first - 3; f < end; f += 3)
                {
                    float over = (f < first ? round : q[f + 2] - dx * q[f] - dy * q[f + 1]) - m;
                    if (over < 8 * soft) sum += (float)FMath.Exp(-over / soft);
                }
                m -= soft * (float)FMath.Log(sum);
                if (m <= e) continue;
                e = m;
                best = k;
                lx = dx;
                ly = dy;
            }
            return best;
        }

        public static void Lay(ReadOnlySpan<float> bed, float u, float v, uint seed, ref float h, ref float r, ref float g, ref float b, out float tone)
        {
            var q = bed.Slice(StonePatterns.Stride);
            float tile = bed[StonePatterns.PTile], sink = q[Sink];
            int k = Nearest(q, tile, seed, u, v, out float e, out float lx, out float ly), o = Head + Rec * k;
            tone = 0.25f;
            h += sink * (1 - Clamp01(0.2f - e / 0.03f)) / tile;
            float foot = 0.62f + 0.38f * Clamp01(-e / 0.018f);
            r *= foot;
            g *= foot;
            b *= foot;
            if (e <= 0) return;
            uint s = Noise.Hash(seed, (int)q[o + Draw], 3) | 1u;
            float d = q[o + Wide], half = 0.5f * d;
            u += StonePatterns.Next(ref s);
            v += StonePatterns.Next(ref s);
            float dome = 0.75f + 0.5f * StonePatterns.Next(ref s), tx = StonePatterns.Next(ref s) - 0.5f, ty = StonePatterns.Next(ref s) - 0.5f, pitted = StonePatterns.Next(ref s);
            float val = (float)FMath.Exp(q[Spread] * Math.Clamp(Normal(ref s), -1.7f, 1.7f)), warm = 0.05f * (StonePatterns.Next(ref s) - 0.5f);
            float t = Clamp01(e / (0.42f * half)), big = Clamp01(e / (0.9f * half));
            float lump = Fbm(u, v, 3.5f * tile, seed + 201, 2, 0.5f), mid = Fbm(u, v, 10 * tile, seed + 211, 3, 0.6f), fine = Fbm(u, v, 30 * tile, seed + 221, 3, 0.7f);
            float bl = Fbm(u, v, 4 * tile, seed + 231, 5, 0.62f), bl2 = Fbm(u, v, 5.5f * tile, seed + 241, 5, 0.66f), g3 = Fbm(u, v, 15 * tile, seed + 251, 4, 0.7f), sp = Fbm(u, v, 47.5f * tile, seed + 261, 2, 0.8f);
            float pit = pitted < 0.4f ? Pits(u, v, tile, seed + 271) * Clamp01((bl2 + 0.02f) * 12) : 0;
            float up = q[Dome] * 0.5f * Math.Min(d, Full) * dome * (0.72f * MathF.Sqrt(t * (2 - t)) + 0.28f * big * (2 - big)) * (1 + 0.5f * (tx * lx + ty * ly) / half);
            up += (0.022f * lump + 0.01f * mid + 0.0035f * fine) * Clamp01(1.5f * t) * Math.Clamp(d / 0.2f, 0.4f, 1f) - 0.002f * pit;
            up = Math.Min((up + sink) / tile, bed[StonePatterns.PTop]);
            if (up <= h) return;
            h = up;
            tone = q[o + Tone];
            int c = Pick(bed, StonePatterns.PPalette, (int)bed[StonePatterns.PCount], StonePatterns.Next(ref s));
            r = bed[c] * val * (1 + warm);
            g = bed[c + 1] * val;
            b = bed[c + 2] * val * (1 - warm);
            float k1 = Clamp01((bl + 0.45f * g3 - 0.16f * StonePatterns.Next(ref s)) * 20) * (0.45f + 0.45f * StonePatterns.Next(ref s));
            if (q[PatchCount] > 0) Toward(q, Pick(q, Patch, (int)q[PatchCount], StonePatterns.Next(ref s)), val, k1, ref r, ref g, ref b);
            float k2 = Clamp01((bl2 + 0.45f * g3 - 0.14f * StonePatterns.Next(ref s) - 0.03f) * 20) * (0.25f + 0.45f * StonePatterns.Next(ref s));
            Toward(bed, Pick(bed, StonePatterns.PPalette, (int)bed[StonePatterns.PCount], StonePatterns.Next(ref s)), val * (StonePatterns.Next(ref s) < 0.5f ? 0.72f : 1.18f), k2, ref r, ref g, ref b);
            float dark = StonePatterns.Next(ref s), shade = (1 + 0.55f * bl + 0.55f * g3 + 0.35f * sp) * (1 - 0.5f * pit) * (0.62f + 0.38f * Clamp01(3.5f * t));
            if (dark < 0.45f) shade *= 1 - (0.2f + 0.45f * StonePatterns.Next(ref s)) * Clamp01((sp + 0.5f * mid - 0.1f) * 9);
            r *= shade;
            g *= shade;
            b *= shade;
        }

        static int Pick(ReadOnlySpan<float> p, int first, int count, float draw)
        {
            int c = 0;
            while (c < count - 1 && draw > p[first + 4 * c + 3]) c++;
            return first + 4 * c;
        }

        static void Toward(ReadOnlySpan<float> p, int c, float val, float w, ref float r, ref float g, ref float b)
        {
            r += (p[c] * val - r) * w;
            g += (p[c + 1] * val - g) * w;
            b += (p[c + 2] * val - b) * w;
        }

        static float Pits(float u, float v, float tile, uint seed)
        {
            int cells = Math.Max(1, (int)MathF.Round(PitsPerM * tile));
            float x = u * cells, y = v * cells, cell = tile / cells, hit = 0;
            int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
            for (int j = iy - 1; j <= iy + 1; j++)
                for (int i = ix - 1; i <= ix + 1; i++)
                {
                    uint s = Noise.Hash(seed, StonePatterns.Mod(i, cells), StonePatterns.Mod(j, cells)) | 1u;
                    float n = StonePatterns.Next(ref s), dx = x - i - StonePatterns.Next(ref s), dy = y - j - StonePatterns.Next(ref s);
                    hit = Math.Max(hit, Clamp01(1.25f - Length(dx, dy) * cell / (0.0016f + 0.0042f * n * n)));
                }
            return hit;
        }

        static float Fbm(float u, float v, float cells, uint seed, int octaves, float gain)
        {
            float sum = 0, all = 0, w = 1;
            for (int k = 0; k < octaves; k++, cells *= 2.13f, w *= gain)
            {
                sum += w * StonePatterns.Value(u, v, Math.Max(1, (int)MathF.Round(cells)), seed + 17u * (uint)k);
                all += w;
            }
            return sum / all - 0.5f;
        }

        static float Normal(ref uint s)
        {
            float sum = 0;
            for (int k = 0; k < 6; k++) sum += StonePatterns.Next(ref s);
            return (sum - 3) * 1.41421f;
        }

        static float Wrap(float d, float tile) => d - tile * MathF.Round(d / tile);

        static float Length(float x, float y) => MathF.Sqrt(x * x + y * y);

        static float Clamp01(float x) => Math.Clamp(x, 0f, 1f);
    }
}
