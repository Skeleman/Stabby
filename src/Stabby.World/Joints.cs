using System;

namespace Stabby.World
{
    public sealed class Joints
    {
        public const int MinSets = 2, MaxSets = 3;
        public const float SpacingLoM = 30f, SpacingHiM = 80f, CrossJitter = 0.35f, BodyTurn = 0.4f, BodyCrossLo = 0.17f, BodyCrossHi = 0.64f, BodyDipLo = 0.06f, BodyDipHi = 0.4f;
        public readonly int Sets;
        readonly uint bodySeed;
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
            bodySeed = Rng.Stream(worldSeed, "rock-joint-bodies").NextU32();
        }

        float Draw(int body, int use) => Noise.Hash(bodySeed, body, use) * (1f / uint.MaxValue);

        float Dip(int body, int use) => (Draw(body, use) < 0.5f ? -1f : 1f) * (BodyDipLo + (BodyDipHi - BodyDipLo) * Draw(body, use + 1));

        public void Body(int body, out float ax, out float az, out float bx, out float bz, out float dipA, out float dipB)
        {
            float t = BodyTurn * (2f * Draw(body, 0) - 1f), x = DirX[0] - t * DirZ[0], z = DirZ[0] + t * DirX[0], l = (float)Math.Sqrt(x * x + z * z);
            ax = x / l;
            az = z / l;
            float c = BodyCrossLo + (BodyCrossHi - BodyCrossLo) * Draw(body, 1), s = (Draw(body, 2) < 0.5f ? -1f : 1f) * (float)Math.Sqrt(1f - c * c);
            bx = ax * c - az * s;
            bz = az * c + ax * s;
            dipA = Dip(body, 3);
            dipB = Dip(body, 5);
        }
    }
}
