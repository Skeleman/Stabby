using System;

namespace Stabby.World
{
    public readonly struct AreaKey : IEquatable<AreaKey>
    {
        public readonly ushort Value;

        public AreaKey(ushort value) { Value = value; }
        public AreaKey(int x, int z) { Value = (ushort)((z << 8) | x); }

        public int X => Value & 0xFF;
        public int Z => Value >> 8;

        public bool Equals(AreaKey o) => Value == o.Value;
        public override bool Equals(object obj) => obj is AreaKey k && k.Value == Value;
        public override int GetHashCode() => Value;
        public static bool operator ==(AreaKey a, AreaKey b) => a.Value == b.Value;
        public static bool operator !=(AreaKey a, AreaKey b) => a.Value != b.Value;
    }

    public static class AreaGrid
    {
        public const float CellM = 90f;
        public const int Across = 256;
        public const int SubAcross = 6;
        public const float SubM = CellM / SubAcross;
        public const int SubsAcrossWorld = Across * SubAcross;

        public static int CellCoord(float v)
        {
            int c = (int)Math.Floor(v / CellM);
            return c < 0 ? 0 : c >= Across ? Across - 1 : c;
        }

        public static bool Inside(float x, float z) =>
            x >= 0f && z >= 0f && x < WorldConfig.MapMeters && z < WorldConfig.MapMeters;

        public static AreaKey KeyOf(float x, float z) => new AreaKey(CellCoord(x), CellCoord(z));

        public static bool TryKeyOf(float x, float z, out AreaKey key)
        {
            key = KeyOf(x, z);
            return Inside(x, z);
        }

        public static float MinX(AreaKey k) => k.X * CellM;
        public static float MinZ(AreaKey k) => k.Z * CellM;
        public static float CentreX(AreaKey k) => (k.X + 0.5f) * CellM;
        public static float CentreZ(AreaKey k) => (k.Z + 0.5f) * CellM;

        public static bool Contains(AreaKey k, float x, float z) => KeyOf(x, z) == k;

        public static bool Neighbour(AreaKey k, int dx, int dz, out AreaKey n)
        {
            int x = k.X + dx, z = k.Z + dz;
            bool ok = x >= 0 && z >= 0 && x < Across && z < Across;
            n = ok ? new AreaKey(x, z) : k;
            return ok;
        }

        public static int SubCoord(float v)
        {
            int c = (int)Math.Floor(v / SubM);
            return c < 0 ? 0 : c >= SubsAcrossWorld ? SubsAcrossWorld - 1 : c;
        }

        public static byte SubOf(float x, float z)
        {
            int sx = SubCoord(x) % SubAcross, sz = SubCoord(z) % SubAcross;
            return (byte)(sz * SubAcross + sx);
        }

        public static int SubX(byte sub) => sub % SubAcross;
        public static int SubZ(byte sub) => sub / SubAcross;

        public static float DistanceSqToCell(AreaKey k, float x, float z)
        {
            float x0 = MinX(k), z0 = MinZ(k);
            float dx = x < x0 ? x0 - x : x > x0 + CellM ? x - x0 - CellM : 0f;
            float dz = z < z0 ? z0 - z : z > z0 + CellM ? z - z0 - CellM : 0f;
            return dx * dx + dz * dz;
        }

        public static AreaDisc Disc(float x, float z, float reachM, int marginCells) =>
            new AreaDisc(x, z, reachM + Math.Max(0, marginCells) * CellM);
    }

    public struct AreaDisc
    {
        readonly float x, z, radiusSq;
        readonly int x0, x1, z1;
        int cx, cz;

        public AreaDisc(float x, float z, float radiusM)
        {
            float r = Math.Max(0f, radiusM);
            this.x = x;
            this.z = z;
            radiusSq = r * r;
            x0 = AreaGrid.CellCoord(x - r);
            x1 = AreaGrid.CellCoord(x + r);
            z1 = AreaGrid.CellCoord(z + r);
            cx = x0 - 1;
            cz = AreaGrid.CellCoord(z - r);
        }

        public bool Next(out AreaKey key)
        {
            while (cz <= z1)
            {
                while (++cx <= x1)
                {
                    var k = new AreaKey(cx, cz);
                    if (AreaGrid.DistanceSqToCell(k, x, z) <= radiusSq) { key = k; return true; }
                }
                cx = x0 - 1;
                cz++;
            }
            key = default;
            return false;
        }
    }
}
