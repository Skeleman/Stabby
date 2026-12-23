using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class MesaSketch
    {
        public float X, Z, Half, Top, Cap, Base, Hi, Spread, Tx, Tz, Flat;
        public uint Seed;
        public float[] L;
        public bool Butte;
    }

    public static class Mesas
    {
        public const float CliffGrade = 4.5f, OutlineNoise = 0.18f, NotchM = 7f;
        public const float FlowAreaM2 = 1.5e6f, ValleyMax = 0.2f, PedimentShare = 0.6f;
        public const float LipChance = 0.8f, LipMinR = 16f, LipMaxR = 22f, LipMinLength = 30f, LipMaxLength = 60f, LipMinT = 4f, LipMaxT = 8f, LipMinDrop = 25f, LipFlatM = 4f, LipRimM = 2f, LipStepM = 2f, LipReachM = 11.25f;

        public static void Lip(GeneratedWorld w, TerrainDetail detail, bool[] biomes, int tx, int ty, ref Rng r, List<FeatureEdit> output)
        {
            float roll = r.NextFloat(), radius = r.Range(LipMinR, LipMaxR), length = r.Range(LipMinLength, LipMaxLength), thick = r.Range(LipMinT, LipMaxT);
            if (roll >= LipChance) return;
            float cm = w.Config.CellMeters;
            int n = w.Config.Size, best = -1, bestDir = 0, cells = Features.TileCells(cm), margin = Features.MarginCells(cm), step = WorldConfig.StrideFor(cm, LipReachM);
            float run = step * cm, bestDrop = Math.Min(LipMinDrop, LipMinDrop / Features.ReferenceCellM * run);
            for (int y = ty * cells + margin; y < (ty + 1) * cells - margin; y++)
                for (int x = tx * cells + margin; x < (tx + 1) * cells - margin; x++)
                {
                    int i = y * n + x, b = w.Biome[i];
                    if (b < 0 || !biomes[b] || !Features.Dry(w, i)) continue;
                    for (int k = 0; k < 8; k += 2)
                    {
                        int to = step * (Grid.DY[k] * n + Grid.DX[k]), j = i + to, back = i - to;
                        float drop = w.Height[i] - w.Height[j];
                        if (drop > bestDrop && Math.Abs(w.Height[back] - w.Height[i]) <= LipFlatM && Features.Dry(w, j)) { bestDrop = drop; best = i; bestDir = k; }
                    }
                }
            if (best < 0) return;
            float gx = Grid.DX[bestDir], gz = Grid.DY[bestDir], bx = best % n, bz = best / n, top = detail.HeightAt(bx, bz);
            float y0 = top - thick - radius, foot = -1f;
            for (float d = 0f; d <= run; d += LipStepM)
                if (detail.HeightAt(bx + gx * d / cm, bz + gz * d / cm) <= y0) { foot = d; break; }
            if (foot < 0f) return;
            float axis = foot - 0.5f * radius, cx = bx + gx * axis / cm, cz = bz + gz * axis / cm;
            if (detail.HeightAt(cx - gx * radius / cm, cz - gz * radius / cm) < y0 + radius + thick - LipRimM) return;
            if (detail.HeightAt(bx + gx * (foot + radius) / cm, bz + gz * (foot + radius) / cm) > y0 - 0.3f * radius) return;
            float half = length * 0.5f;
            output.Add(new FeatureEdit
            {
                Kind = FeatureEdit.Carve, Shape = FeatureEdit.Lip, R = radius,
                Ax = cx * cm - gz * half, Az = cz * cm + gx * half, Ay = y0,
                Bx = cx * cm + gz * half, Bz = cz * cm - gx * half, By = y0,
            });
        }

        public static float Extent(MesaSketch b) => Outline(b) + OutlineNoise * b.Half + NotchM;

        public static float Outline(MesaSketch b)
        {
            float e = 0f;
            for (int k = 0; k < b.L.Length; k += 3)
            {
                float dx = b.L[k] - b.X, dz = b.L[k + 1] - b.Z;
                e = Math.Max(e, (float)Math.Sqrt(dx * dx + dz * dz) + b.L[k + 2]);
            }
            return e;
        }

        static float Core(MesaSketch b, float rise) => Extent(b) + rise / CliffGrade + b.Spread * rise;

        public static float Toe(MesaSketch b, float rise)
        {
            float fall = b.Top - b.Cap - b.Base;
            return b.Cap / CliffGrade + (fall > rise ? b.Spread * fall * (1f - (float)Math.Sqrt(rise / fall)) : 0f);
        }

        public static float Reach(MesaSketch b, float rise) => Core(b, rise) + (b.Flat > 0f ? PedimentShare : 0f) * b.Spread * rise;

        public static float Dist(MesaSketch b, float x, float z)
        {
            float d = float.MaxValue;
            for (int k = 0; k < b.L.Length; k += 3)
            {
                float dx = x - b.L[k], dz = z - b.L[k + 1];
                d = Math.Min(d, (float)Math.Sqrt(dx * dx + dz * dz) - b.L[k + 2]);
            }
            float f = 1f / (0.8f * b.Half);
            return d + OutlineNoise * b.Half * Noise.Fbm(b.Seed, x * f, z * f, 3) + NotchM * Noise.Fbm(b.Seed ^ 0x5BD1E995u, x / 40f, z / 40f, 2);
        }

        internal static float[] Flow(WorldConfig c, bool[] sea, float[] h)
        {
            int n = c.Size;
            float cm = c.CellMeters;
            var surface = Drainage.Fill(h, sea, n, 1e-3f);
            var recv = Drainage.Receivers(surface, sea, n, cm);
            var stack = Drainage.Stack(recv, n);
            var weight = new float[n * n];
            for (int i = 0; i < weight.Length; i++) weight[i] = cm * cm;
            return Drainage.Accumulate(stack, recv, weight);
        }

        internal static bool Wet(WorldConfig c, float[] flow, float x, float z, float reach)
        {
            int n = c.Size;
            float cm = c.CellMeters;
            int cx = (int)Math.Round(x / cm), cy = (int)Math.Round(z / cm), rr = (int)Math.Ceiling(reach / cm);
            for (int dy = -rr; dy <= rr; dy++)
                for (int dx = -rr; dx <= rr; dx++)
                {
                    if (dx * dx + dy * dy > rr * rr) continue;
                    int px = cx + dx, py = cy + dy;
                    if (px < 0 || py < 0 || px >= n || py >= n || flow[py * n + px] > FlowAreaM2) return true;
                }
            return false;
        }

    }
}
