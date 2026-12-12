using System;

namespace Stabby.World
{
    public sealed class Joints
    {
        public const int MinSets = 2, MaxSets = 3;
        public const float SpacingLoM = 30f, SpacingHiM = 80f, CrossJitter = 0.35f;
        public readonly int Sets;
        public readonly float[] DirX = new float[MaxSets], DirZ = new float[MaxSets], SpacingM = new float[MaxSets];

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
        }
    }
}
