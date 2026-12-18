using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class Structures
    {
        public const float WolfU = 1 / 12f;

        static void WolfDen(StructureLayout l, ulong key, in Frame root)
        {
            var rng = Rng.Stream(key, "wolf-den");
            var f = root;
            var mouth = Rng.Stream(key, "wolf-den-rocks");
            float mx = mouth.Range(-0.4f, 0.4f), gap = mouth.Range(1.4f, 1.8f);

            Touch(l, f, mx, 0, -1.3f, 0.8f);
            Touch(l, f, mx, 0, -2.1f, 0.7f);
            Touch(l, f, mx, 0, -0.2f, 1.3f);
            float ax0 = mx + rng.Range(-0.3f, 0.3f);
            Touch(l, f, ax0, 0, rng.Range(0.8f, 1.1f), rng.Range(1.6f, 2.0f));
            int trail = rng.Range(2, 4);
            float tx = ax0, tz = 1.4f;
            for (int i = 0; i < trail; i++)
            {
                tx += rng.Range(-0.5f, 0.5f);
                tz += rng.Range(0.8f, 1.1f);
                Touch(l, f, tx, 0, tz, rng.Range(0.9f, 1.3f) - 0.1f * i);
            }
            for (int side = -1; side <= 1; side += 2)
                Touch(l, f, mx + side * rng.Range(1.4f, 2.2f), 0, rng.Range(0.2f, 1.6f), rng.Range(0.6f, 0.9f));

            int stones = l.Pieces.Count, talus = rng.Range(3, 7);
            for (int i = 0; i < talus; i++)
            {
                int d = rng.Range(0, 16);
                float side = rng.NextFloat() < 0.5f ? -1 : 1, x = mx + side * (0.5f * gap + rng.Range(0.1f, 1.6f)), z = rng.Range(-1.0f, 0.2f), sz = rng.Range(0.12f, 0.32f);
                Rock(l, rng.NextU64(), f, x, -0.06f, z, sz * 1.3f, sz * 0.7f, sz, Cos16(d), Sin16(d), 0, i < 2 ? 2 : 1, rng.Range(-0.1f, 0.1f));
                Touch(l, f, x, -0.05f, z, 0.6f * sz);
            }
            Mossy(l, stones);

            int bones = l.Pieces.Count, longs = rng.Range(3, 6);
            for (int i = 0; i < longs; i++)
            {
                int d = rng.Range(0, 16);
                float x = mx + rng.Range(-1.8f, 1.8f), z = rng.Range(0.3f, 3f), d0 = rng.Range(0.05f, 0.08f);
                Log(l, rng.NextU64(), f, x, -0.4f * d0, z, rng.Range(0.3f, 0.6f), d0, Cos16(d), Sin16(d), Plaster, 0, i < 2 ? 1 : 0);
                Touch(l, f, x, -0.02f, z, 0.12f);
            }
            int ribs = rng.Range(2, 5);
            float rx = mx + rng.Range(-1.2f, 1.2f), rz = rng.Range(0.8f, 2.4f);
            int rd0 = rng.Range(0, 16);
            for (int i = 0; i < ribs; i++)
            {
                float t = (i - 0.5f * (ribs - 1)) * 0.09f, x = rx - Sin16(rd0) * t, z = rz + Cos16(rd0) * t;
                Log(l, rng.NextU64(), f, x, -0.01f, z, rng.Range(0.26f, 0.38f), 0.028f, Cos16(rd0 + rng.Range(-1, 2)), Sin16(rd0 + rng.Range(-1, 2)), Plaster, 0, 0);
            }
            Touch(l, f, rx, -0.02f, rz, 0.25f);
            int sd = rng.Range(0, 16);
            float sx = mx + rng.Range(-1.4f, 1.4f), sz2 = rng.Range(0.5f, 2.6f);
            Log(l, rng.NextU64(), f, sx, -0.03f, sz2, 0.2f, 0.15f, Cos16(sd + 4), Sin16(sd + 4), Plaster, 0, 1);
            Round(l, rng.NextU64(), f, sx, 0.13f, sz2, 0.17f, 0.1f, 0.24f, Plaster, GZ, RoundDome, 0, 1, Cos16(sd), Sin16(sd));
            Touch(l, f, sx, -0.02f, sz2, 0.16f);
            int discs = rng.Range(2, 5);
            for (int i = 0; i < discs; i++)
            {
                float x = sx + rng.Range(-0.6f, 0.6f), z = sz2 + rng.Range(-0.6f, 0.6f), dd = rng.Range(0.06f, 0.09f);
                Log(l, rng.NextU64(), f, x, -0.01f, z, dd, 0.05f, Cos16(sd + 2 * i), Sin16(sd + 2 * i), Plaster, 0, 0);
            }
            Drape(l, bones);

            if (rng.NextFloat() < 0.6f)
            {
                int d = rng.Range(0, 16), logs = l.Pieces.Count;
                float side = rng.NextFloat() < 0.5f ? -1 : 1, x = side * rng.Range(2.6f, 3.6f), z = rng.Range(1.4f, 2.8f), len = rng.Range(2.4f, 3.4f), dl = rng.Range(0.3f, 0.42f);
                Log(l, rng.NextU64(), f, x, -0.25f * dl, z, len, dl, Cos16(d), Sin16(d), Timber, 0, 2);
                Drape(l, logs);
                Mossy(l, logs);
                for (int e = -1; e <= 1; e++)
                {
                    float px = x + e * 0.4f * len * Cos16(d), pz = z + e * 0.4f * len * Sin16(d);
                    Touch(l, f, px, -0.05f, pz, 0.6f * dl);
                }
                Col(l, f, x, z, 0.5f * dl, 0, 0.75f * dl);
            }
        }
    }

    public sealed partial class ObjectField
    {
        public const float DenBoulderRM = 1.5f, DenHollowU = 2.8f, DenLeanM = 0.6f;
        public const int DenBoulderTries = 6;

        FeatureEdit[][] rockBins;

        FeatureEdit[][] Rocks()
        {
            var bins = System.Threading.Volatile.Read(ref rockBins);
            if (bins != null) return bins;
            var made = BinRocks(edits);
            return System.Threading.Interlocked.CompareExchange(ref rockBins, made, null) ?? made;
        }

        FeatureEdit[][] BinRocks(FeatureEdit[] all)
        {
            float span = WorldChunks.Size * cm;
            var lists = new List<FeatureEdit>[across * across];
            foreach (var e in all ?? Array.Empty<FeatureEdit>())
            {
                if (e.Shape != FeatureEdit.Boulder || e.Kind != FeatureEdit.Add) continue;
                int c = RockChunk(0.5f * (e.Ax + e.Bx), span) + across * RockChunk(0.5f * (e.Az + e.Bz), span);
                (lists[c] = lists[c] ?? new List<FeatureEdit>()).Add(e);
            }
            var bins = new FeatureEdit[lists.Length][];
            for (int c = 0; c < bins.Length; c++) bins[c] = lists[c]?.ToArray();
            return bins;
        }

        int RockChunk(float v, float span) => Math.Max(0, Math.Min(across - 1, (int)(v / span)));

        float RockGap(FeatureEdit e, float x, float z)
        {
            float dx = e.Bx - e.Ax, dz = e.Bz - e.Az, l2 = dx * dx + dz * dz;
            float t = l2 > 1e-8f ? Math.Max(0f, Math.Min(1f, ((x - e.Ax) * dx + (z - e.Az) * dz) / l2)) : 0f;
            float px = e.Ax + dx * t - x, pz = e.Az + dz * t - z;
            float h = 0.5f * (e.Ay + e.By) - GroundAt(detail, cm, 0.5f * (e.Ax + e.Bx), 0.5f * (e.Az + e.Bz));
            float foot = h < e.R ? (float)Math.Sqrt(e.R * e.R - Math.Max(0f, h) * Math.Max(0f, h)) : 0f;
            return (float)Math.Sqrt(px * px + pz * pz) - foot;
        }

        static void BackTurn(float bx, float bz, out float qa, out float qb)
        {
            qa = (float)Math.Sqrt(Math.Max(0, 0.5f * (1 - bz)));
            qb = (bx > 0 ? -1 : 1) * (float)Math.Sqrt(Math.Max(0, 0.5f * (1 + bz)));
        }

        bool SeekBoulder(int d, float size, ref float x, ref float z, float x0, float z0, float x1, float z1, out float qa, out float qb)
        {
            qa = 1; qb = 0;
            var bins = Rocks();
            float span = WorldChunks.Size * cm, rear = DenHollowU * Structures.WolfU * size;
            var near = new List<(float D, FeatureEdit E)>();
            for (int cz = RockChunk(z0, span); cz <= RockChunk(z1, span); cz++)
                for (int cx = RockChunk(x0, span); cx <= RockChunk(x1, span); cx++)
                {
                    var bin = bins[cz * across + cx];
                    if (bin == null) continue;
                    foreach (var e in bin)
                    {
                        float ex = 0.5f * (e.Ax + e.Bx), ez = 0.5f * (e.Az + e.Bz);
                        if (e.R < DenBoulderRM || ex < x0 || ez < z0 || ex > x1 || ez > z1) continue;
                        near.Add(((ex - x) * (ex - x) + (ez - z) * (ez - z), e));
                    }
                }
            near.Sort((a, b) => a.D != b.D ? a.D.CompareTo(b.D) : a.E.Ax != b.E.Ax ? a.E.Ax.CompareTo(b.E.Ax) : a.E.Az.CompareTo(b.E.Az));
            float best = float.MinValue, bx = 0, bz = 0, ux0 = 0, uz0 = 0;
            for (int i = 0; i < Math.Min(near.Count, DenBoulderTries) && best == float.MinValue; i++)
            {
                var e = near[i].E;
                float ex = 0.5f * (e.Ax + e.Bx), ez = 0.5f * (e.Az + e.Bz);
                for (int k = 0; k < 8; k++)
                {
                    FanDir(k, 0.70710678f, out float ux, out float uz);
                    float s = e.R;
                    for (int it = 0; it < 3; it++) s -= RockGap(e, ex + ux * s, ez + uz * s);
                    float ox = ex + ux * (s + rear), oz = ez + uz * (s + rear);
                    if (ox < x0 || oz < z0 || ox > x1 || oz > z1 || DenRockFault(d, size, ox, oz, -ux, -uz) != null) continue;
                    float fit = Fitness(WolfDen, ox, oz);
                    if (fit > best) { best = fit; bx = ox; bz = oz; ux0 = ux; uz0 = uz; }
                }
            }
            if (best == float.MinValue) return false;
            x = bx; z = bz;
            BackTurn(-ux0, -uz0, out qa, out qb);
            return true;
        }

        static void DenRearPoint(ObjectInstance o, out float x, out float z, out float bx, out float bz)
        {
            Rotate(o, 0, 0, -1, out bx, out _, out bz);
            float bl = (float)Math.Sqrt(bx * bx + bz * bz), rear = DenHollowU * Structures.WolfU * o.Size;
            bx /= bl; bz /= bl;
            x = o.X + bx * rear; z = o.Z + bz * rear;
        }

        public bool LeansOn(ObjectInstance o, FeatureEdit e)
        {
            DenRearPoint(o, out float x, out float z, out _, out _);
            return e.Shape == FeatureEdit.Boulder && RockGap(e, x, z) <= DenLeanM;
        }

        public bool DenBoulder(ObjectInstance o, out FeatureEdit rock)
        {
            rock = default;
            DenRearPoint(o, out float px, out float pz, out _, out _);
            float span = WorldChunks.Size * cm;
            var bins = Rocks();
            int cx = RockChunk(px, span), cz = RockChunk(pz, span);
            for (int z = Math.Max(0, cz - 1); z <= Math.Min(across - 1, cz + 1); z++)
                for (int x = Math.Max(0, cx - 1); x <= Math.Min(across - 1, cx + 1); x++)
                    foreach (var e in bins[z * across + x] ?? Array.Empty<FeatureEdit>())
                        if (e.R >= DenBoulderRM && e.R > rock.R && RockGap(e, px, pz) <= DenLeanM) rock = e;
            return rock.R > 0;
        }

        string DenRockFault(int d, float size, float ox, float oz, float bx, float bz)
        {
            float rear = DenHollowU * Structures.WolfU * size, px = ox + bx * rear, pz = oz + bz * rear, r = footprint[d] * size;
            float span = WorldChunks.Size * cm;
            var bins = Rocks();
            int reach = (int)Math.Ceiling((r + rear) / span) + 1, cx = RockChunk(ox, span), cz = RockChunk(oz, span);
            bool leans = false;
            for (int z = Math.Max(0, cz - reach); z <= Math.Min(across - 1, cz + reach); z++)
                for (int x = Math.Max(0, cx - reach); x <= Math.Min(across - 1, cx + reach); x++)
                {
                    var bin = bins[z * across + x];
                    if (bin == null) continue;
                    foreach (var e in bin)
                    {
                        if (e.MaxX < ox - r - rear || e.MinX > ox + r + rear || e.MaxZ < oz - r - rear || e.MinZ > oz + r + rear) continue;
                        float g = RockGap(e, px, pz);
                        if (g < -DenLeanM) return "digs into a boulder";
                        if (g <= DenLeanM) { leans |= e.R >= DenBoulderRM; continue; }
                        if (e.MaxX >= ox - r && e.MinX <= ox + r && e.MaxZ >= oz - r && e.MinZ <= oz + r) return "has a boulder inside it";
                    }
                }
            return leans ? null : "has no boulder at its back";
        }

        public string DenFault(ObjectInstance o)
        {
            DenRearPoint(o, out _, out _, out float bx, out float bz);
            return DenRockFault(o.Def, o.Size, o.X, o.Z, bx, bz);
        }
    }
}
