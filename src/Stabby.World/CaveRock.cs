using System;

namespace Stabby.World
{
    public sealed class CaveRock
    {
        public const float FootM = 1f, SpanM = 11f, SampleM = 6f, DipMax = 0.6f, RoofBroken = 0.45f, JointBroken = 0.8f;
        const int DipReach = 2;

        static readonly CaveFabric[] Kinds =
        {
            new CaveFabric { Massive = 1f },
            new CaveFabric { Soluble = 0.9f },
            new CaveFabric(),
            new CaveFabric { Lava = 1f },
            new CaveFabric { Broken = 0.3f }
        };

        readonly RockMass rock;
        readonly int n;
        readonly float cm, dip;

        public CaveRock(GeneratedWorld w, float x, float z)
        {
            rock = RockMass.Of(w);
            n = w.Config.Size;
            cm = w.Config.CellMeters;
            dip = CaveFabric.PackDip(Dip(x, z, 1), Dip(x, z, n));
        }

        float Dip(float x, float z, int step)
        {
            int cx = Cell(x), cz = Cell(z), count = 0;
            var g = new float[(2 * DipReach + 1) * (2 * DipReach + 1)];
            for (int j = -DipReach; j <= DipReach; j++)
                for (int i = -DipReach; i <= DipReach; i++)
                {
                    int at = Clamp(cz + j) * n + Clamp(cx + i);
                    g[count++] = (rock.Offset(at + step) - rock.Offset(at - step)) / (2f * cm);
                }
            Array.Sort(g);
            return Math.Max(-DipMax, Math.Min(DipMax, g[count / 2]));
        }

        int Cell(float x) => Clamp((int)(x / cm));

        int Clamp(int c) => Math.Max(1, Math.Min(n - 2, c));

        public void Set(ref FeatureEdit e)
        {
            bool room = FeatureEdit.IsRoom(e.Shape);
            float lift = e.R * Features.CaveHollow;
            e.Bed = dip;
            e.P = At(e.Ax, e.Ay - lift, e.Az, 0f);
            e.T = At(e.Ax, e.Ay - lift + SpanM, e.Az, room ? RoofBroken : 0f);
            e.D = At(e.Bx, e.By - lift, e.Bz, 0f);
            e.Above = At(e.Bx, e.By - lift + SpanM, e.Bz, room ? RoofBroken : 0f);
        }

        float At(float x, float y, float z, float broken)
        {
            var sum = new CaveFabric();
            int own = rock.Block(Cell(z) * n + Cell(x));
            float apart = 0f, share = 1f / 27f;
            for (int c = -1; c <= 1; c++)
                for (int a = -1; a <= 1; a++)
                {
                    int i = Cell(z + c * SampleM) * n + Cell(x + a * SampleM);
                    if (rock.Block(i) != own) apart++;
                    for (int b = -1; b <= 1; b++) sum.Add(Kinds[(int)rock.RockAt(i, y + FootM + b * 0.5f * SampleM)], share);
                }
            sum.Broken = Math.Min(1f, sum.Broken + broken + JointBroken * Math.Min(1f, apart / 4f));
            return sum.Pack();
        }
    }

    public struct CaveFabric
    {
        public const int Steps = 31, DipSteps = 2047;

        public float Massive, Soluble, Lava, Broken;

        public float Bedded => Math.Max(0f, 1f - Massive - Soluble - Lava);

        public void Add(in CaveFabric o, float k)
        {
            Massive += k * o.Massive;
            Soluble += k * o.Soluble;
            Lava += k * o.Lava;
            Broken += k * o.Broken;
        }

        static int Step(float v) => (int)(Math.Max(0f, Math.Min(1f, v)) * Steps + 0.5f);

        public float Pack() => Step(Massive) | Step(Soluble) << 5 | Step(Lava) << 10 | Step(Broken) << 15;

        public static CaveFabric Unpack(float packed)
        {
            int v = (int)packed;
            const float k = 1f / Steps;
            return new CaveFabric { Massive = (v & 31) * k, Soluble = (v >> 5 & 31) * k, Lava = (v >> 10 & 31) * k, Broken = (v >> 15 & 31) * k };
        }

        public static float PackDip(float x, float z) => ((int)Math.Round(x * DipSteps) + DipSteps + 1) * 4096 + (int)Math.Round(z * DipSteps) + DipSteps + 1;

        public static void UnpackDip(float packed, out float x, out float z)
        {
            int v = (int)packed;
            x = ((v >> 12) - DipSteps - 1) * (1f / DipSteps);
            z = ((v & 4095) - DipSteps - 1) * (1f / DipSteps);
        }
    }

    public partial struct FeatureEdit
    {
        public const float StepWideM = 0.6f, StepSlope = 2.2f, LeanShare = 0.5f;
        public const float BedM = 3f, BedOutM = 2.4f, LedgeRunM = 8f, BendM = 7f, BendSpanM = 27f, BlockM = 4f, BlockOutM = 1.6f;
        public const float SlabM = 9f, SlabOutM = 3.2f, CrackWideM = 2.2f, CrackDeepM = 1.9f, CrackShare = 0.5f;
        public const float ScoopM = 5f, ScoopOutM = 3.6f, PillarM = 4.5f, PillarOutM = 2.6f, PocketM = 1.6f, ColumnM = 3f, ColumnOutM = 1.6f, BenchM = 1.5f, DripM = 0.9f;
        public const float LumpShare = 0.4f, LipM = 2.4f, LipOutM = 2.4f, LipEdgeM = 0.25f, LipSkip = 0.3f, BusyM = 18f, CalmShare = 0.3f, FacetM = 2.6f, FacetOutM = 1.2f, CreaseSoft = 0.1f;

        public bool Fabricked => Natural && Bed != 0f && !Ice && !Obsidian;

        public CaveFabric FabricAt(float x, float y, float z)
        {
            float ex = Bx - Ax, ez = Bz - Az, ll = ex * ex + ez * ez;
            float t = ll > 0f ? Math.Max(0f, Math.Min(1f, ((x - Ax) * ex + (z - Az) * ez) / ll)) : 0f;
            return Fabric(t, y - Ay - t * (By - Ay) + HoleR);
        }

        CaveFabric Fabric(float t, float above)
        {
            float v = Smooth(0f, CaveRock.SpanM, above);
            var f = new CaveFabric();
            f.Add(CaveFabric.Unpack(P), (1f - t) * (1f - v));
            f.Add(CaveFabric.Unpack(T), (1f - t) * v);
            f.Add(CaveFabric.Unpack(D), t * (1f - v));
            f.Add(CaveFabric.Unpack(Above), t * v);
            return f;
        }

        static float Beds(uint seed, float s, float spacing, float most)
        {
            s /= spacing;
            int k = (int)Math.Floor(s);
            float cut = k + Break(seed, k), lo, hi;
            if (s < cut) { hi = cut; k--; lo = k + Break(seed, k); }
            else { lo = cut; hi = k + 1 + Break(seed, k + 1); }
            float own = most * (Unit(Hash(seed, k, 5, 1)) - 0.5f), rise = most * (Unit(Hash(seed, k + 1, 5, 1)) - 0.5f) - own, lean = LeanShare * most * Unit(Hash(seed, k, 9, 1));
            float wide = Math.Min(hi - lo, Math.Max(StepWideM, 1.5f * Math.Abs(rise - lean) / StepSlope) / spacing), step = Smooth(hi - wide, hi, s);
            return own + rise * step + lean * (1f - step) * (s - lo) / (hi - lo);
        }

        static float Ledges(uint seed, float s, float spacing, float most, float along, float across)
        {
            s /= spacing;
            int k = (int)Math.Floor(s);
            float cut = k + Break(seed, k), lo, hi;
            if (s < cut) { hi = cut; k--; lo = k + Break(seed, k); }
            else { lo = cut; hi = k + 1 + Break(seed, k + 1); }
            float own = Ledge(seed, k, most, along, across), rise = Ledge(seed, k + 1, most, along, across) - own;
            float wide = Math.Min(hi - lo, Math.Max(StepWideM, 1.5f * Math.Abs(rise) / StepSlope) / spacing);
            return own + rise * Smooth(hi - wide, hi, s);
        }

        static float Ledge(uint seed, int k, float most, float along, float across)
        {
            float v = Value(seed + (uint)k * 0x9E3779B1u, along / LedgeRunM, 0.5f, across / LedgeRunM);
            float own = Unit(Hash(seed, k, 5, 1));
            return (k & 1) == 0 ? -0.35f * most * own : most * ((0.5f + 0.5f * own) * Smooth(0.25f, 0.6f, v) - 0.25f);
        }

        static float Cracks(uint seed, float s, float spacing)
        {
            float q = s / spacing, deep = 0f;
            int k = (int)Math.Floor(q);
            for (int i = k - 1; i <= k + 1; i++)
            {
                if (Unit(Hash(seed, i, 7, 2)) > CrackShare) continue;
                float away = Math.Abs(q - i - Break(seed, i)) * spacing / CrackWideM;
                if (away < 1f) deep = Math.Max(deep, (1f - away) * (1f - away) * (1f + 2f * away));
            }
            return deep;
        }

        static float Break(uint seed, int k) => 0.1f + 0.8f * Unit(Hash(seed, k, 3, 7));

        static float Lobes(uint seed, float x, float y, float z, float spacing)
        {
            x /= spacing;
            y /= spacing;
            z /= spacing;
            int cx = (int)Math.Floor(x), cy = (int)Math.Floor(y), cz = (int)Math.Floor(z);
            float best = -9f;
            for (int c = 0; c < 8; c++)
            {
                int i = cx + (c & 1), j = cy + (c >> 1 & 1), k = cz + (c >> 2);
                uint h = Hash(seed, i, j, k);
                float dx = x - i, dy = y - j, dz = z - k, r = Math.Max(Math.Abs(dx), Math.Max(Math.Abs(dy), Math.Abs(dz)));
                dx -= 0.7f * (Byte(h, 0) - 0.5f);
                dy -= 0.7f * (Byte(h, 8) - 0.5f);
                dz -= 0.7f * (Byte(h, 16) - 0.5f);
                best = Math.Max(best, 0.5f * Byte(h, 24) - dx * dx - dy * dy - dz * dz - 1.5f * Smooth(0.7f, 1f, r));
            }
            return best;
        }

        static float Facet(uint seed, float x, float y, float z, float wide, float tall)
        {
            float a = 2f * Value(seed, x / wide, y / tall, z / wide) - 1f;
            return 0.5f - (float)Math.Sqrt(a * a + CreaseSoft);
        }

        static float Lips(uint seed, float s, float spacing, float most)
        {
            s /= spacing;
            int k = (int)Math.Floor(s);
            float cut = k + Break(seed, k), lo, hi;
            if (s < cut) { hi = cut; k--; lo = k + Break(seed, k); }
            else { lo = cut; hi = k + 1 + Break(seed, k + 1); }
            float own = Unit(Hash(seed, k, 5, 1)), lip = own < LipSkip ? 0f : most * (0.4f + 0.6f * own);
            float edge = Math.Min(hi - lo, Math.Max(LipEdgeM, 1.5f * lip / StepSlope) / spacing);
            return lip * Smooth(lo, lo + edge, s) * (1f - (s - lo) / (hi - lo)) - 0.35f * most;
        }

        static float Columns(uint seed, float x, float z)
        {
            x /= ColumnM;
            z /= ColumnM;
            int cx = (int)Math.Floor(x), cz = (int)Math.Floor(z);
            float best = 9f, second = 9f;
            uint own = 0;
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    uint h = Hash(seed, cx + i, 0, cz + j);
                    float dx = cx + i + 0.2f + 0.6f * Byte(h, 0) - x, dz = cz + j + 0.2f + 0.6f * Byte(h, 8) - z, d = dx * dx + dz * dz;
                    if (d < best) { second = best; best = d; own = h; }
                    else if (d < second) second = d;
                }
            return (Byte(own, 16) - 0.5f + 0.3f) * Smooth(0f, 1f, second - best) - 0.3f;
        }

        float Structure(float x, float y, float z, in CaveFabric f, float up)
        {
            uint seed = RockSeed;
            CaveFabric.UnpackDip(Bed, out float gx, out float gz);
            float sharp = 1f - Coarse, whole = 1f - f.Broken;
            float w = 3f * (Value(seed ^ 0x1B56C4E9u, x / 9f, y / 9f, z / 9f) - 0.5f);
            float wx = x + w, wy = y + 0.5f * w, wz = z - w;
            float lump = Value(seed, wx / 6f, wy / 5f, wz / 6f), patch = Value(seed ^ 0x3956C25Bu, x / BendSpanM, y / BendSpanM, z / BendSpanM);
            float r = LumpShare * (1.6f + f.Massive + 0.2f * f.Soluble - 0.8f * f.Lava) * (lump - 0.5f);
            if (sharp <= 0f) return r;
            float level = y + gx * x + gz * z + BendM * (patch - 0.5f) + 0.35f * w, d = 0f;
            float ax = Unit(Hash(seed, 1, 0, 9)) - 0.5f, az = Unit(Hash(seed, 2, 0, 9)) - 0.5f, al = 1f / (float)Math.Sqrt(ax * ax + az * az + 1e-4f);
            ax *= al;
            az *= al;
            float s1 = 0.92f * (ax * wx + az * wz) + 0.4f * wy, s2 = 0.88f * (0.94f * (ax * wz - az * wx) + 0.34f * (ax * wx + az * wz)) - 0.47f * wy;
            float bedded = f.Bedded * whole, massive = f.Massive * whole, soluble = f.Soluble * whole, lava = f.Lava * whole;
            d += FacetOutM * ((massive + lava + f.Broken) * Facet(seed ^ 0x5851F42Du, wx, wy, wz, FacetM, 0.85f * FacetM) + bedded * Facet(seed ^ 0x6A09E667u, wx, wy, wz, 1.3f * FacetM, 0.5f * FacetM) - soluble * Facet(seed ^ 0x3C6EF372u, wx, wy, wz, 0.65f * FacetM, 0.65f * FacetM));
            if (bedded > 0.01f) d += bedded * (Lips(seed ^ 0x59F111F1u, level, LipM, LipOutM) + 0.5f * Ledges(seed ^ 0x2F2F1E33u, level, 3f * LipM, BedOutM, s1, s2));
            if (massive > 0.01f)
            {
                float slab = Beds(seed ^ 0xAB1C5ED5u, s1, SlabM, SlabOutM) + Beds(seed ^ 0x923F82A4u, s2, 1.3f * SlabM, SlabOutM);
                d += massive * (slab - CrackDeepM * Math.Max(Cracks(seed ^ 0xAB1C5ED5u, s1, SlabM), Cracks(seed ^ 0x923F82A4u, s2, 1.3f * SlabM)));
            }
            if (f.Broken > 0.01f) d += f.Broken * (Beds(seed ^ 0x12835B01u, level, BlockM, BlockOutM) + Beds(seed ^ 0x243185BEu, s1, 1.2f * BlockM, BlockOutM) + Beds(seed ^ 0x550C7DC3u, s2, 1.5f * BlockM, BlockOutM));
            if (soluble > 0.01f)
            {
                float pillar = Smooth(0.5f, 0.62f, patch), pocket = Value(seed ^ 0x80DEB1FEu, wx / 4f, wy / 3.5f, wz / 4f);
                if (pillar > 0.01f) d += soluble * pillar * PillarOutM * (Value(seed ^ 0xC67178F2u, wx / PillarM, wy / 16f, wz / PillarM) - 0.5f) * 1.6f;
                if (pillar < 0.99f) d -= soluble * (1f - pillar) * ScoopOutM * (Lobes(seed ^ 0x72BE5D74u, wx, 1.4f * wy, wz, ScoopM) + 0.15f);
                d -= soluble * PocketM * Smooth(0.55f, 0.95f, pocket);
            }
            if (lava > 0.01f)
            {
                float shelf = up + 1.6f * (lump - 0.5f);
                float column = Smooth(0.5f, 0.58f, patch) * Smooth(0f, 1.5f, up);
                if (column > 0.01f) d += lava * column * ColumnOutM * Columns(seed ^ 0x9BDC06A7u, x - 0.5f * gx * y, z - 0.5f * gz * y);
                if (column < 0.99f) d += lava * (1f - column) * (BenchM * Smooth(0.3f, 0.45f, patch) * Smooth(1.7f, 1.4f, shelf) + DripM * Smooth(3.4f, 4.4f, shelf) * Smooth(6f, 4.8f, shelf));
            }
            float busy = CalmShare + (1f - CalmShare) * Smooth(0.35f, 0.65f, Value(seed ^ 0x1F123BB5u, x / BusyM, y / BusyM, z / BusyM));
            return Math.Max(-ReliefLo, Math.Min(ReliefHi, r + sharp * busy * d));
        }
    }
}
