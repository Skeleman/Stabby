using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class Masonry
    {
        public static readonly string[] Kinds = { "dressed", "rubble" };
        public const int Dressed = 0, Rubble = 1;
        public int Kind;
        public float TileM = 2f, BedM = 1f, Waver = 0.01f, HeightMin = 0.07f, HeightMax = 0.4f, LengthMin = 0.1f, LengthMax = 0.5f;
        public float Joint = 0.01f, JointVary = 0.5f, Slant = 0.05f, Cut = 0.1f, Chips = 0.005f, Ragged = 0.003f, Small;
        public float Proud = 0.01f, Facet = 0.5f, Tooling = 0.5f, Grain = 0.1f, Rim = 0.1f, Tone = 0.1f, Warm = 0.05f, Rough = 0.75f;
        public uint[] Colors = { 0x979184u };
        public float[] Shares = { 1f };
        public uint Mortar = 0x6a6761u;
        public MasonryGrowth[] Growths = Array.Empty<MasonryGrowth>();
    }

    public sealed class MasonryGrowth
    {
        public uint Color = 0xb8b4acu;
        public float Share = 0.1f, Size = 0.05f, Stones = 0.5f;
    }

    static class MasonryPatterns
    {
        public const float SlopeRange = 1.5f, Ring = 0.012f, Gap = 1.1f;
        public const int MaxGrowths = 4;
        const int HeapTries = 64;
        const float JointNear = 0.03f;
        const int Count = 0, Bed = 1, Chips = 2, Ragged = 3, Proud = 4, Facet = 5, Tooling = 6, Grain = 7, Rim = 8, Tone = 9, Warm = 10, GrowthCount = 12, MortarC = 13, Growth = 16, GrowthRec = 6, Head = Growth + GrowthRec * MaxGrowths;
        const int X = 0, Y = 1, ReachX = 2, ReachY = 3, Soft = 4, Id = 5, Draw = 6, First = 7, Cuts = 8, Wide = 9, Tall = 10, Rec = 11;
        const float Tau = 2 * MathF.PI;

        public static float Top(Masonry m) => 1.6f * m.Proud + 0.006f;

        struct Block
        {
            public float X, Y, W, H;
            public bool Loose;
        }

        public static float[] Build(Masonry m, uint seed)
        {
            uint s = Noise.Hash(seed, 5, 19) | 1u;
            int beds = Math.Max(1, (int)MathF.Round(m.TileM / m.BedM));
            float bed = m.TileM / beds;
            var blocks = new List<Block>();
            for (int k = 0; k < beds; k++)
            {
                int from = blocks.Count;
                if (m.Kind == Masonry.Dressed) Rows(m, bed, ref s, blocks);
                else Broken(m, bed, ref s, blocks);
                for (int i = from; i < blocks.Count; i++)
                {
                    var b = blocks[i];
                    b.Y += k * bed;
                    blocks[i] = b;
                }
            }
            var planes = new List<List<float>>();
            foreach (var b in blocks) planes.Add(Shape(m, b, ref s));
            if (m.Small > 0) Chinks(m, bed, blocks, planes, ref s);
            var q = new List<float>(new float[Head + Rec * blocks.Count]) { [Count] = blocks.Count, [Bed] = bed, [Chips] = m.Chips, [Ragged] = m.Ragged, [Proud] = m.Proud, [Facet] = m.Facet, [Tooling] = m.Tooling, [Grain] = m.Grain, [Rim] = m.Rim, [Tone] = m.Tone, [Warm] = m.Warm, [GrowthCount] = Math.Min(m.Growths.Length, MaxGrowths) };
            var c = new float[3];
            StonePatterns.Lin(m.Mortar, c, 0);
            for (int i = 0; i < 3; i++) q[MortarC + i] = c[i];
            for (int k = 0; k < (int)q[GrowthCount]; k++)
            {
                var g = m.Growths[k];
                int o = Growth + GrowthRec * k;
                StonePatterns.Lin(g.Color, c, 0);
                for (int i = 0; i < 3; i++) q[o + i] = c[i];
                q[o + 3] = g.Share;
                q[o + 4] = 1 / g.Size;
                q[o + 5] = g.Stones;
            }
            for (int k = 0; k < blocks.Count; k++)
            {
                var b = blocks[k];
                int o = Head + Rec * k;
                float x = b.X + 0.5f * b.W, half = 0.5f * b.W + 0.03f;
                x -= m.TileM * MathF.Floor(x / m.TileM);
                bool edge = x - half < 0 || x + half > m.TileM;
                float draw = StonePatterns.Next(ref s);
                q[o + X] = x;
                q[o + Y] = b.Y + 0.5f * b.H;
                q[o + ReachX] = half;
                q[o + ReachY] = 0.5f * b.H + 0.03f;
                q[o + Soft] = Math.Min(b.W, b.H) * (0.012f + 0.03f * StonePatterns.Next(ref s));
                q[o + Id] = edge ? 0.03f + 0.4f * draw : 0.56f + 0.41f * draw;
                q[o + Draw] = 1 + (int)(StonePatterns.Next(ref s) * 60000);
                q[o + First] = q.Count;
                q[o + Cuts] = planes[k].Count / 3;
                q[o + Wide] = b.W;
                q[o + Tall] = b.H;
                q.AddRange(planes[k]);
            }
            return q.ToArray();
        }

        static void Rows(Masonry m, float bed, ref uint s, List<Block> blocks)
        {
            float mean = 0.5f * (m.HeightMin + m.HeightMax), last = -1;
            int rows = Math.Max(1, (int)MathF.Round(bed / mean + 0.9f * (StonePatterns.Next(ref s) - 0.5f)));
            var high = new float[rows];
            float all = 0;
            for (int k = 0; k < rows; k++) all += high[k] = m.HeightMin + (m.HeightMax - m.HeightMin) * StonePatterns.Next(ref s);
            float y = 0;
            var below = new List<float>();
            for (int k = 0; k < rows; k++)
            {
                float h = high[k] * bed / all, start = m.TileM * StonePatterns.Next(ref s), x = 0;
                var cuts = new List<float>();
                while (x < m.TileM - 1e-4f)
                {
                    float w = 0, best = -1;
                    for (int t = 0; t < 8; t++)
                    {
                        float n = m.LengthMin + (m.LengthMax - m.LengthMin) * StonePatterns.Next(ref s), left = m.TileM - x - n;
                        if (left < m.LengthMin) n = left + n <= m.LengthMax ? m.TileM - x : 0.5f * (m.TileM - x);
                        float clear = m.TileM;
                        foreach (float o in below) clear = Math.Min(clear, MathF.Abs(Wrap(o - start - x - n, m.TileM)));
                        if (MathF.Abs(n - last) < 0.03f) clear *= 0.5f;
                        if (clear <= best) continue;
                        best = clear;
                        w = n;
                    }
                    blocks.Add(new Block { X = start + x, Y = y, W = w, H = h });
                    cuts.Add(start + x);
                    last = w;
                    x += w;
                }
                below = cuts;
                y += h;
            }
        }

        static void Broken(Masonry m, float bed, ref uint s, List<Block> blocks)
        {
            var best = new List<Block>();
            float least = float.MaxValue;
            for (int t = 0; t < HeapTries; t++)
            {
                var heap = new List<Block>();
                Heap(m, bed, ref s, heap);
                float run = JointRun(heap, m.TileM);
                if (run >= least) continue;
                least = run;
                best = heap;
            }
            blocks.AddRange(best);
        }

        static float JointRun(List<Block> blocks, float tile)
        {
            float longest = 0;
            foreach (var a in blocks)
            {
                float top = a.Y;
                for (bool grown = true; grown;)
                {
                    grown = false;
                    foreach (var b in blocks)
                    {
                        if (MathF.Abs(Wrap(b.X - a.X, tile)) > JointNear || b.Y > top + 1e-3f || b.Y + b.H < top + 1e-3f) continue;
                        top = b.Y + b.H;
                        grown = true;
                    }
                }
                longest = Math.Max(longest, top - a.Y);
            }
            return longest;
        }

        static void Heap(Masonry m, float bed, ref uint s, List<Block> blocks)
        {
            var line = new List<(float X, float W, float Y)> { (m.TileM * StonePatterns.Next(ref s), m.TileM, 0) };
            for (int n = 0; n < 400; n++)
            {
                int low = 0;
                for (int k = 1; k < line.Count; k++) if (line[k].Y < line[low].Y) low = k;
                var at = line[low];
                if (at.Y > bed - 1e-4f) return;
                float left = bed - at.Y, sideA = line[(low + line.Count - 1) % line.Count].Y, sideB = line[(low + 1) % line.Count].Y;
                float t = StonePatterns.Next(ref s), h = m.HeightMin + (m.HeightMax - m.HeightMin) * t * (0.35f + 0.65f * t), w = Math.Clamp(h * (1.05f + 1.7f * StonePatterns.Next(ref s)), m.LengthMin, m.LengthMax);
                if (line.Count > 1 && at.W < 1.3f * w)
                {
                    w = at.W;
                    h = Math.Min(h, Math.Max(w * 2.4f, m.HeightMin));
                }
                else if (at.W - w < m.LengthMin) w = 0.5f * at.W;
                float top = at.Y + h;
                if (line.Count > 1)
                {
                    float near = MathF.Abs(sideA - top) < MathF.Abs(sideB - top) ? sideA : sideB;
                    if (near > at.Y + 1e-4f && MathF.Abs(near - top) < 0.3f * h) top = near;
                }
                if (bed - top < m.HeightMin) top = left < 1.5f * m.HeightMax ? bed : at.Y + 0.5f * left;
                bool right = StonePatterns.Next(ref s) < 0.5f;
                float x = right ? at.X + at.W - w : at.X;
                blocks.Add(new Block { X = x, Y = at.Y, W = w, H = top - at.Y });
                line.RemoveAt(low);
                if (at.W - w > 1e-4f) line.Insert(low, (right ? at.X : at.X + w, at.W - w, at.Y));
                line.Insert(right && at.W - w > 1e-4f ? low + 1 : low, (x, w, top));
                for (int k = 0; k < line.Count && line.Count > 1; k++)
                {
                    int j = (k + 1) % line.Count;
                    if (MathF.Abs(line[k].Y - line[j].Y) > 1e-4f) continue;
                    line[k] = (line[k].X, line[k].W + line[j].W, line[k].Y);
                    line.RemoveAt(j);
                    k = -1;
                }
            }
        }

        static List<float> Shape(Masonry m, Block b, ref uint s)
        {
            var p = new List<float>();
            float hw = 0.5f * b.W, hh = 0.5f * b.H, least = 2 * Math.Min(hw, hh);
            for (int k = 0; k < 4; k++)
            {
                bool flat = (k & 1) == 1;
                float span = flat ? hw : hh, sign = k < 2 ? 1 : -1;
                float tilt = (flat ? m.Slant : 1.6f * m.Slant) * (StonePatterns.Next(ref s) + StonePatterns.Next(ref s) - 1);
                float inset = 0.5f * m.Joint * (1 + m.JointVary * (2 * StonePatterns.Next(ref s) - 1)) + 0.75f * MathF.Abs(tilt) * span;
                Plane(p, flat ? tilt * sign : sign, flat ? sign : tilt * sign, (flat ? hh : hw) - inset);
            }
            for (int k = 0; k < 4; k++)
            {
                if (StonePatterns.Next(ref s) > 0.75f) continue;
                float sx = k == 0 || k == 3 ? 1 : -1, sy = k < 2 ? 1 : -1, lean = 0.35f + 1.3f * StonePatterns.Next(ref s), cut = m.Cut * least * StonePatterns.Next(ref s);
                Plane(p, sx, sy * lean, hw + lean * hh - cut * (1 + lean));
            }
            return p;
        }

        static void Plane(List<float> p, float nx, float ny, float d)
        {
            float l = StoneLayouts.Length(nx, ny);
            p.Add(nx / l);
            p.Add(ny / l);
            p.Add(d / l);
        }

        static void Chinks(Masonry m, float bed, List<Block> blocks, List<List<float>> planes, ref uint s)
        {
            int big = blocks.Count;
            for (int n = 0; n < 6000; n++)
            {
                float x = m.TileM * StonePatterns.Next(ref s), y = m.TileM * StonePatterns.Next(ref s), edge = y - bed * MathF.Floor(y / bed);
                float room = Math.Min(edge, bed - edge) + 0.002f;
                if (room < 0.0175f) continue;
                for (int k = 0; k < blocks.Count && room > 0.0175f; k++)
                {
                    var b = blocks[k];
                    float dx = Wrap(x - b.X - 0.5f * b.W, m.TileM), dy = Wrap(y - b.Y - 0.5f * b.H, m.TileM);
                    if (MathF.Abs(dx) > 0.5f * b.W + room || MathF.Abs(dy) > 0.5f * b.H + room) continue;
                    float e = float.MaxValue;
                    var p = planes[k];
                    for (int f = 0; f < p.Count; f += 3) e = Math.Min(e, p[f + 2] - dx * p[f] - dy * p[f + 1]);
                    room = Math.Min(room, -e);
                }
                if (room < 0.0175f || StonePatterns.Next(ref s) > m.Small) continue;
                float r = room * 1.12f;
                blocks.Add(new Block { X = x - r, Y = y - r, W = 2 * r, H = 2 * r, Loose = true });
                var c = new List<float>();
                int sides = 4 + (int)(2.5f * StonePatterns.Next(ref s));
                float a0 = Tau * StonePatterns.Next(ref s);
                for (int j = 0; j < sides; j++)
                {
                    float th = a0 + Tau * (j + 0.6f * (StonePatterns.Next(ref s) - 0.5f)) / sides;
                    Plane(c, Structures.TurnCos(th), Structures.TurnSin(th), r * (0.66f + 0.25f * StonePatterns.Next(ref s)));
                }
                planes.Add(c);
            }
        }

        static float Wrap(float d, float tile) => d - tile * MathF.Round(d / tile);

        static int Nearest(ReadOnlySpan<float> q, float tile, float x, float y, out float e, out float lx, out float ly)
        {
            int best = -1;
            e = -1;
            lx = ly = 0;
            for (int k = 0, o = Head; k < (int)q[Count]; k++, o += Rec)
            {
                float dx = Wrap(x - q[o + X], tile), dy = Wrap(y - q[o + Y], tile);
                if (MathF.Abs(dx) > q[o + ReachX] || MathF.Abs(dy) > q[o + ReachY]) continue;
                int first = (int)q[o + First], end = first + 3 * (int)q[o + Cuts];
                float m = float.MaxValue, soft = q[o + Soft], sum = 0;
                for (int f = first; f < end; f += 3) m = Math.Min(m, q[f + 2] - dx * q[f] - dy * q[f + 1]);
                if (m <= e) continue;
                for (int f = first; f < end; f += 3)
                {
                    float over = q[f + 2] - dx * q[f] - dy * q[f + 1] - m;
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

        static float Fine(float x, float y, uint seed, int octaves, float gain)
        {
            float sum = 0, all = 0, w = 1;
            for (int k = 0; k < octaves; k++, x *= 2.13f, y *= 2.13f, w *= gain)
            {
                sum += w * StonePatterns.Lattice(x, y, seed + 17u * (uint)k);
                all += w;
            }
            return sum / all - 0.5f;
        }

        public static void Lay(ReadOnlySpan<float> bed, float u, float v, float px, uint seed, out float h, out float r, out float g, out float b, out float id)
        {
            var q = bed.Slice(StonePatterns.Stride);
            float tile = bed[StonePatterns.PTile], ragged = q[Ragged];
            float wx = StoneLayouts.Fbm(u, v, 9 * tile, seed + 31, 4, 0.6f), wy = StoneLayouts.Fbm(u, v, 9 * tile, seed + 47, 4, 0.6f);
            int k = Nearest(q, tile, u * tile + 4 * ragged * wx, v * tile + 2.6f * ragged * wy, out float e, out float lx, out float ly), o = Head + Rec * k;
            float nick = StoneLayouts.Fbm(u, v, 16 * tile, seed + 61, 3, 0.65f);
            e -= q[Chips] * (StoneLayouts.Clamp01(7 * nick - 0.35f) + 0.35f * StoneLayouts.Clamp01(0.5f + 3 * nick));
            float sand = StonePatterns.Value(u, v, (int)MathF.Round(118 * tile), seed + 71) - 0.5f, dust = StonePatterns.Value(u, v, (int)MathF.Round(250 * tile), seed + 72) - 0.5f;
            float slow = StoneLayouts.Fbm(u, v, 5 * tile, seed + 81, 4, 0.6f), lump = StoneLayouts.Fbm(u, v, 26 * tile, seed + 91, 3, 0.65f);
            float grit = 0.6f * sand + 0.6f * dust, top = bed[StonePatterns.PTop], proud = q[Proud];
            float shade = 1 + 0.5f * slow + 0.45f * lump + 0.5f * grit;
            r = q[MortarC] * shade * (1 + 0.1f * slow);
            g = q[MortarC + 1] * shade;
            b = q[MortarC + 2] * shade * (1 - 0.14f * slow);
            float fill = 0.0015f + proud * StoneLayouts.Clamp01(0.3f + 1.5f * slow + 0.6f * lump) * 0.5f + 0.0015f * lump + 0.0008f * grit;
            h = Math.Clamp(fill, 0, top * tile) / tile;
            id = 0.5f;
            float cover = StoneLayouts.Clamp01(0.5f + e / (1.6f * px));
            if (k < 0 || cover <= 0) return;
            e = Math.Max(e, 0);
            uint s = Noise.Hash(seed, (int)q[o + Draw], 3) | 1u;
            float least = Math.Min(q[o + Wide], q[o + Tall]), size = Math.Clamp(least / 0.12f, 0.25f, 1);
            float turn = Tau * (0.07f + 0.1f * StonePatterns.Next(ref s)) * (StonePatterns.Next(ref s) < 0.72f ? 1 : -1), cs = Structures.TurnCos(turn), sn = Structures.TurnSin(turn);
            float ax = lx * cs + ly * sn, ay = ly * cs - lx * sn, ox = 40 * StonePatterns.Next(ref s), oy = 40 * StonePatterns.Next(ref s);
            float tx = StonePatterns.Next(ref s) - 0.5f, ty = StonePatterns.Next(ref s) - 0.5f, tooled = q[Tooling] * (0.25f + 0.9f * StonePatterns.Next(ref s)), cleft = q[Facet] * (0.5f + StonePatterns.Next(ref s));
            float broad = Fine(lx * 9 + ox, ly * 11 + oy, seed + 101, 2, 0.5f), mid = Fine(lx * 30 + ox, ly * 34 + oy, seed + 111, 3, 0.62f), small = Fine(lx * 90 + ox, ly * 90 + oy, seed + 121, 3, 0.75f);
            float stroke = Fine((ax + 0.006f * mid) * 20 + ox, (ay + 0.012f * mid) * 105 + oy, seed + 131, 2, 0.6f);
            float ledge = Fine(lx * 7 + oy, (ly + 0.25f * lx * tx) * 20 + ox, seed + 141, 3, 0.55f) * 3.2f, step = ledge - MathF.Floor(ledge);
            step = MathF.Floor(ledge) + StoneLayouts.Clamp01((step - 0.78f) / 0.22f);
            float arris = StoneLayouts.Clamp01(e / 0.009f), dome = StoneLayouts.Clamp01(e / (0.5f * least));
            float up = proud * size * (0.72f * MathF.Sqrt(arris * (2 - arris)) + 0.28f * dome * (2 - dome));
            up += size * arris * (proud * 1.1f * (tx * lx / Math.Max(q[o + Wide], 0.05f) + ty * ly / Math.Max(q[o + Tall], 0.05f)) + cleft * (0.011f * broad + 0.0032f * step + 0.0035f * mid) + tooled * 0.0052f * stroke + 0.0017f * mid + 0.0014f * small);
            up = Math.Clamp(0.002f + up, 0, top * tile) / tile;
            cover *= StoneLayouts.Clamp01(0.6f + (up - h) * tile / 0.0016f);
            if (cover <= 0) return;
            h += (Math.Max(up, h) - h) * cover;
            id = q[o + Id];
            int c = StoneLayouts.Pick(bed, StonePatterns.PPalette, (int)bed[StonePatterns.PCount], StonePatterns.Next(ref s));
            float val = (float)FMath.Exp(q[Tone] * 1.7f * (StonePatterns.Next(ref s) + StonePatterns.Next(ref s) - 1)), warm = q[Warm] * (2 * StonePatterns.Next(ref s) - 1);
            float worn = q[Rim] * (1 - StoneLayouts.Clamp01(e / 0.011f)) * StoneLayouts.Clamp01(0.8f + 2 * lump);
            shade = val * (1 + 1.1f * q[Grain] * (1.5f * broad + 1.6f * mid + 1.9f * small + 1.1f * tooled * stroke + grit) + worn);
            float fr = bed[c] * shade * (1 + warm), fg = bed[c + 1] * shade, fb = bed[c + 2] * shade * (1 - warm);
            for (int n = 0; n < (int)q[GrowthCount]; n++)
            {
                int a = Growth + GrowthRec * n;
                float has = StonePatterns.Next(ref s), at = Fine(lx * q[a + 4] * 0.9f + oy + 7 * n, ly * q[a + 4] + ox, seed + 151 + 29u * (uint)n, 5, 0.72f);
                if (has > q[a + 5]) continue;
                float w = StoneLayouts.Clamp01((at - 0.27f * (1 - 2 * q[a + 3]) + 0.05f * (1 - has / q[a + 5])) * 9) * (0.55f + 0.6f * (0.5f + small));
                StoneLayouts.Toward(q, a, 1 + 0.5f * small + 0.25f * mid, StoneLayouts.Clamp01(w), ref fr, ref fg, ref fb);
            }
            r += (fr - r) * cover;
            g += (fg - g) * cover;
            b += (fb - b) * cover;
        }
    }
}
