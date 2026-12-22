using System;

namespace Stabby.World
{
    public struct JointSet
    {
        public float X, Z, Lean, SpacingM, Spread, SlopeX, SlopeZ;
    }

    public sealed class Joints
    {
        public const float StrikeSpreadDeg = 30f, DipSpreadDeg = 12f;
        public readonly float DirX, DirZ;
        readonly uint bodySeed;

        public Joints(ulong worldSeed)
        {
            var r = Rng.Stream(worldSeed, "rock-joints");
            float x, z, l;
            do { x = r.Range(-1f, 1f); z = r.Range(-1f, 1f); l = x * x + z * z; } while (l < 0.05f || l > 1f);
            l = (float)Math.Sqrt(l);
            DirX = x / l;
            DirZ = z / l;
            bodySeed = Rng.Stream(worldSeed, "rock-joint-bodies").NextU32();
        }

        float Draw(int body, int use) => Noise.Hash(bodySeed, body, use) * (1f / uint.MaxValue);

        public void Strike(float deg, out float x, out float z)
        {
            float t = FMath.Radians(deg), c = FMath.Cos(t), s = FMath.Sin(t);
            x = DirX * c - DirZ * s;
            z = DirZ * c + DirX * s;
        }

        public void Regional(GeologyLibrary g, out float x, out float z)
        {
            float sum = 0f;
            int count = 0;
            var col = g?.Column;
            if (col != null)
                foreach (var id in col.Formations)
                {
                    var f = g.Find(id);
                    if (f == null) continue;
                    int steep = 0;
                    foreach (var s in f.Fractures)
                        if (!s.Gentle && steep++ == 1) { sum += s.StrikeDeg; count++; }
                }
            Strike(count > 0 ? sum / count : 90f, out x, out z);
        }

        public JointSet Set(int body, FractureDef f, int index)
        {
            int use = 8 * index;
            var j = new JointSet { SpacingM = f.SpacingM, Spread = f.Spread };
            Strike(f.StrikeDeg + f.Spread * StrikeSpreadDeg * (2f * Draw(body, use) - 1f), out j.X, out j.Z);
            float side = Draw(body, use + 1) < 0.5f ? -1f : 1f, jitter = f.Spread * DipSpreadDeg * (2f * Draw(body, use + 2) - 1f);
            if (f.Gentle)
            {
                float d = FMath.Radians(Math.Max(0f, Math.Min(FractureDef.GentleDeg - 1f, f.DipDeg + jitter))), slope = side * FMath.Sin(d) / FMath.Cos(d);
                j.SlopeX = -j.Z * slope;
                j.SlopeZ = j.X * slope;
            }
            else
            {
                float d = FMath.Radians(Math.Max(FractureDef.GentleDeg, Math.Min(90f, f.DipDeg + jitter)));
                j.Lean = side * FMath.Cos(d) / FMath.Sin(d);
            }
            return j;
        }

        public void Body(int body, FormationDef f, float wx, float wz, out JointSet face, out JointSet end, out JointSet bed)
        {
            face = end = bed = default;
            int faceAt = -1, endAt = -1;
            float best = -1f;
            for (int k = 0; k < f.Fractures.Count; k++)
            {
                var j = Set(body, f.Fractures[k], k);
                if (f.Fractures[k].Gentle) { bed = j; continue; }
                float along = Math.Abs(j.X * wx + j.Z * wz);
                if (along > best)
                {
                    if (faceAt >= 0) { end = face; endAt = faceAt; }
                    best = along;
                    face = j;
                    faceAt = k;
                }
                else { end = j; endAt = k; }
            }
            if (endAt < 0) end = new JointSet { X = -face.Z, Z = face.X, SpacingM = face.SpacingM, Spread = 1f };
        }
    }
}
