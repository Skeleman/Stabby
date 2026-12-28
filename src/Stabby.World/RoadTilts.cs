using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public struct RoadTilt
    {
        public int Seg;
        public float X, Z, Span, Tilt, Natural, Twist, Surface;
        public bool Levelled;
    }

    public static partial class WorldChecks
    {
        public const float TiltStepM = 2f, TiltProbeM = 7f;
        const int SquareRays = 8;

        public static List<RoadTilt>[] RoadTilts(EditGrid grid, ObjectField field)
        {
            var segs = field.Roads();
            var found = new List<RoadTilt>[segs.Length];
            Workers.For(0, segs.Length, k => found[k] = ObjectField.Trodden(segs[k]) ? Tilts(grid, field, segs[k], k) : new List<RoadTilt>());
            return found;
        }

        static List<RoadTilt> Tilts(EditGrid grid, ObjectField field, in RoadSegment s, int k)
        {
            var list = new List<RoadTilt>();
            var ground = new DetailGround { Detail = field.GroundDetail };
            float dx = s.X1 - s.X0, dz = s.Z1 - s.Z0, len = (float)Math.Sqrt(dx * dx + dz * dz), half = s.HalfWidth;
            float At(float x, float z)
            {
                float h = field.GroundAt(x, z);
                return Walk.Surface(ground, grid.Cell(x, z), Features.LatticeStepM, x, z, h + TiltProbeM, h - TiltProbeM);
            }
            if (len <= 0f)
            {
                float tilt = Plane(s.X0, s.Z0, half, At, out _, out _, out float twist, out float mid), natural = Plane(s.X0, s.Z0, half, field.GroundAt, out _, out _, out _, out _);
                list.Add(new RoadTilt { Seg = k, X = s.X0, Z = s.Z0, Span = 2f * half, Tilt = tilt, Twist = twist, Natural = natural, Surface = mid, Levelled = OnRoadPad(grid, k, s.X0, s.Z0, out _) });
                return list;
            }
            int n = Math.Max(1, (int)Math.Round(len / TiltStepM));
            float ux = dx / len, uz = dz / len;
            for (int i = 0; i < n; i++)
            {
                float t = (i + 0.5f) * len / n, cx = s.X0 + ux * t, cz = s.Z0 + uz * t, lx = cx + uz * half, lz = cz - ux * half, rx = cx - uz * half, rz = cz + ux * half;
                list.Add(new RoadTilt
                {
                    Seg = k, X = cx, Z = cz, Span = len / n, Surface = At(cx, cz), Tilt = Math.Abs(At(rx, rz) - At(lx, lz)) / (2f * half),
                    Natural = Math.Abs(field.GroundAt(rx, rz) - field.GroundAt(lx, lz)) / (2f * half), Levelled = OnRoadPad(grid, k, cx, cz, out _),
                });
            }
            return list;
        }

        internal static float Plane(float x, float z, float r, Func<float, float, float> at, out float gx, out float gz, out float twist, out float mid)
        {
            var h = new float[SquareRays];
            float sum = 0f;
            gx = 0f; gz = 0f;
            for (int q = 0; q < SquareRays; q++)
            {
                float ox = Structures.Cos16(2 * q), oz = Structures.Sin16(2 * q);
                h[q] = at(x + r * ox, z + r * oz);
                gx += h[q] * ox; gz += h[q] * oz; sum += h[q];
            }
            gx *= 2f / (SquareRays * r); gz *= 2f / (SquareRays * r);
            mid = sum / SquareRays;
            twist = 0f;
            for (int q = 0; q < SquareRays; q++) twist = Math.Max(twist, Math.Abs(h[q] - mid - r * (gx * Structures.Cos16(2 * q) + gz * Structures.Sin16(2 * q))) / r);
            return (float)Math.Sqrt(gx * gx + gz * gz);
        }
    }
}
