using System;

namespace Stabby.World
{
    public sealed class Joints
    {
        public const int MinSets = 2, MaxSets = 3;
        public const float SpacingLoM = 30f, SpacingHiM = 80f, CrossJitter = 0.35f, BlockScale = 4f, BlockWeight = 0.7f, WarpFrac = 0.2f;
        public readonly int Sets;
        public readonly float[] DirX = new float[MaxSets], DirZ = new float[MaxSets], SpacingM = new float[MaxSets];
        readonly uint seed;

        public Joints(ulong worldSeed)
        {
            var r = Rng.Stream(worldSeed, "rock-joints");
            Sets = r.Range(MinSets, MaxSets + 1);
            float x, z, l;
            do { x = r.Range(-1f, 1f); z = r.Range(-1f, 1f); l = x * x + z * z; } while (l < 0.05f || l > 1f);
            l = (float)Math.Sqrt(l);
            DirX[0] = x / l; DirZ[0] = z / l;
            for (int k = 1; k < Sets; k++)
            {
                float j = r.Range(-CrossJitter, CrossJitter), ax = k == 1 ? -DirZ[0] : DirX[0] - DirZ[0], az = k == 1 ? DirX[0] : DirZ[0] + DirX[0];
                float bx = ax + j * az, bz = az - j * ax, bl = (float)Math.Sqrt(bx * bx + bz * bz);
                DirX[k] = bx / bl; DirZ[k] = bz / bl;
            }
            for (int k = 0; k < Sets; k++) SpacingM[k] = r.Range(SpacingLoM, SpacingHiM);
            seed = r.NextU32();
        }

        public float Block(float xm, float zm, float cellM)
        {
            float sum = 0, total = 0;
            for (int s = 0; s < 2; s++)
            {
                float scale = s == 0 ? 1 : BlockScale, weight = s == 0 ? 1 : BlockWeight, finest = float.MaxValue;
                for (int k = 0; k < Sets; k++) finest = Math.Min(finest, SpacingM[k] * scale);
                total += weight;
                float fade = 1 - Grid.Smoothstep(0.25f * finest, 0.5f * finest, cellM);
                if (fade <= 0) continue;
                uint key = seed + (uint)s * 7919u;
                int a = 0, b = 0;
                for (int k = 0; k < Sets; k++)
                {
                    float sp = SpacingM[k] * scale, u = (xm * DirX[k] + zm * DirZ[k]) / sp;
                    u += WarpFrac * Noise.Gradient(key + (uint)k, xm / (BlockScale * sp), zm / (BlockScale * sp));
                    int cell = (int)Math.Floor(u);
                    if (k == 0) a = cell; else b = b * 92821 + cell;
                }
                sum += weight * fade * (Noise.Hash(key, a, b) * (2f / uint.MaxValue) - 1);
            }
            return total > 0 ? sum / total : 0;
        }
    }
}
