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

        public void Strike(float deg, out float x, out float z) => RockRelief.Strike(DirX, DirZ, deg, out x, out z);

        public uint BodySeed => bodySeed;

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

        public JointSet Set(int body, FractureDef f, int index) => RockRelief.Set(bodySeed, DirX, DirZ, body, f.SpacingM, f.StrikeDeg, f.DipDeg, f.Spread, index);
    }
}
