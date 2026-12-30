using System;

namespace Stabby.World
{
    public interface IGroundHeight
    {
        float HeightAt(float x, float z);
    }

    public struct DetailGround : IGroundHeight
    {
        public TerrainDetail Detail;

        public float HeightAt(float x, float z) => Detail.Sample(x, z);
    }

    public static class Walk
    {
        public const float StepUp = 1.2f, ObjectStep = 0.6f, Height = 1.8f, Radius = 0.4f, FallSpeed = 25f, Probe = 0.2f, Reach = 64f, Skin = 0.02f;
        public const float Speed = 6f, SprintSpeed = Speed * 1.8f, JumpSpeed = 7f, Gravity = 20f, JumpRise = 0.5f * JumpSpeed * JumpSpeed / Gravity;
        const int SlideSteps = 8, SlideHalvings = 2;

        internal struct Column
        {
            public float X, Z, H, Slope;
            public bool Edited;
        }

        internal static Column At<TG, TE>(TG g, TE e, float x, float z, float s) where TG : struct, IGroundHeight where TE : struct, IEditList
        {
            var c = Foot(g, e, x, z, s);
            if (!c.Edited) c.Slope = SlopeAt(g, x, z, s);
            return c;
        }

        static Column Foot<TG, TE>(TG g, TE e, float x, float z, float s) where TG : struct, IGroundHeight where TE : struct, IEditList
        {
            var c = new Column { X = x, Z = z, H = g.HeightAt(x, z), Slope = 1f };
            for (int q = 0, n = e.Count; q < n && !c.Edited; q++)
            {
                var f = e.At(q);
                c.Edited = x >= f.MinX && x <= f.MaxX && z >= f.MinZ && z <= f.MaxZ;
            }
            if (c.Edited) c.Slope = SlopeAt(g, x, z, s);
            return c;
        }

        internal static float SlopeAt<TG>(TG g, float x, float z, float s) where TG : struct, IGroundHeight
            => Features.Slope(g.HeightAt(x + s, z), g.HeightAt(x - s, z), g.HeightAt(x, z + s), g.HeightAt(x, z - s), s);

        internal static float Density<TE>(TE e, Column c, float y) where TE : struct, IEditList
        {
            float d = (c.H - y) / c.Slope;
            return c.Edited ? Features.Edit(e, d, c.X, y, c.Z) : d;
        }

        public static float Solid<TG, TE>(TG g, TE e, float s, float x, float y, float z) where TG : struct, IGroundHeight where TE : struct, IEditList
            => Density(e, At(g, e, x, z, s), y);

        static float Floor<TE>(TE e, Column c, float top, float bottom) where TE : struct, IEditList
        {
            if (!c.Edited) return c.H >= bottom ? c.H : float.NegativeInfinity;
            float yp = top, dp = Density(e, c, top);
            if (dp >= 0) return float.NaN;
            for (float y = top - Probe; y >= bottom; y -= Probe)
            {
                float d = Density(e, c, y);
                if (d >= 0) return yp + (y - yp) * dp / (dp - d);
                yp = y; dp = d;
            }
            return float.NegativeInfinity;
        }

        public static float Surface<TG, TE>(TG g, TE e, float s, float x, float z, float top, float bottom) where TG : struct, IGroundHeight where TE : struct, IEditList
        {
            var c = Foot(g, e, x, z, s);
            if (!c.Edited) return c.H >= bottom ? c.H : bottom;
            bool adds = false;
            for (int q = 0, n = e.Count; q < n && !adds; q++)
            {
                var f = e.At(q);
                adds = f.Kind == FeatureEdit.Add && x >= f.MinX && x <= f.MaxX && z >= f.MinZ && z <= f.MaxZ;
            }
            float yp = top, dp = Density(e, c, top);
            if (dp >= 0) return top;
            float y = top - Probe;
            if (!adds)
            {
                while (y >= bottom && y > c.H) { yp = y; y -= Probe; }
                if (yp != top) dp = Density(e, c, yp);
            }
            for (; y >= bottom; y -= Probe)
            {
                float d = Density(e, c, y);
                if (d >= 0) return yp + (y - yp) * dp / (dp - d);
                yp = y; dp = d;
            }
            return bottom;
        }

        static bool Try<TG, TE, TO>(TG g, TE e, TO o, float s, float y, float nx, float nz, float ux, float uz, float fall, out float ny) where TG : struct, IGroundHeight where TE : struct, IEditList where TO : struct, IColumnTable
        {
            ny = y;
            var c = Foot(g, e, nx, nz, s);
            float top = y + StepUp;
            if (Density(e, c, top) >= 0) return false;
            float f = Floor(e, c, top, y - Reach);
            float feet = f >= y - fall ? f : y - fall;
            float rock = Obstacles.Top(o, nx, nz, Radius, feet, top, out float under);
            if (rock > y + ObjectStep) return false;
            if (under < Math.Max(feet, rock) + Height) return false;
            if (rock > feet) feet = rock;
            if (Density(e, c, feet + Height) >= 0 || Density(e, c, feet + 0.5f * Height) >= 0) return false;
            var r = Foot(g, e, nx + ux * Radius, nz + uz * Radius, s);
            if (Density(e, r, top) >= 0 || Density(e, r, feet + Height) >= 0) return false;
            ny = feet;
            return true;
        }

        struct Spot
        {
            public float X, Y, Z;
        }

        static bool Turn<TG, TE, TO>(TG g, TE e, TO o, float s, float x, float y, float z, float l, float ux, float uz, float t, float fall, out Spot to) where TG : struct, IGroundHeight where TE : struct, IEditList where TO : struct, IColumnTable
        {
            float q = 1f / (1f + t * t), cos = (1f - t * t) * q, sin = 2f * t * q, vx = cos * ux - sin * uz, vz = cos * uz + sin * ux;
            to = new Spot { X = x + l * cos * vx, Z = z + l * cos * vz };
            return Try(g, e, o, s, y, to.X, to.Z, vx, vz, fall, out to.Y);
        }

        static bool Slide<TG, TE, TO>(TG g, TE e, TO o, float s, ref float x, ref float y, ref float z, float l, float ux, float uz, float fall) where TG : struct, IGroundHeight where TE : struct, IEditList where TO : struct, IColumnTable
        {
            for (int k = 1; k < SlideSteps; k++)
                for (int side = -1; side <= 1; side += 2)
                {
                    float open = side * k / (float)SlideSteps, shut = side * (k - 1) / (float)SlideSteps;
                    if (!Turn(g, e, o, s, x, y, z, l, ux, uz, open, fall, out var to)) continue;
                    for (int h = 0; h < SlideHalvings; h++)
                    {
                        float t = 0.5f * (open + shut);
                        if (Turn(g, e, o, s, x, y, z, l, ux, uz, t, fall, out var nearer)) { open = t; to = nearer; }
                        else shut = t;
                    }
                    x = to.X; y = to.Y; z = to.Z;
                    return true;
                }
            return false;
        }

        public static bool Step<TG, TE>(TG g, TE e, float s, ref float x, ref float y, ref float z, float dx, float dz, float fall) where TG : struct, IGroundHeight where TE : struct, IEditList
            => Step(g, e, default(NoColumns), s, ref x, ref y, ref z, dx, dz, fall);

        public static bool Step<TG, TE, TO>(TG g, TE e, TO o, float s, ref float x, ref float y, ref float z, float dx, float dz, float fall) where TG : struct, IGroundHeight where TE : struct, IEditList where TO : struct, IColumnTable
        {
            float l = (float)Math.Sqrt(dx * dx + dz * dz);
            if (l > 1e-6f)
            {
                float ux = dx / l, uz = dz / l;
                if (Try(g, e, o, s, y, x + dx, z + dz, ux, uz, fall, out float ny)) { x += dx; z += dz; y = ny; return true; }
                if (Slide(g, e, o, s, ref x, ref y, ref z, l, ux, uz, fall)) return true;
            }
            var c = Foot(g, e, x, z, s);
            float f = Math.Max(Floor(e, c, y + StepUp, y - Reach), Obstacles.Rest(o, x, z, y, out bool grazes));
            if (!float.IsNaN(f)) y = f >= y - fall ? f : y - fall;
            if (grazes && l > 1e-6f && l < 2 * Skin)
            {
                float k = 2 * Skin / l, ux = dx / l, uz = dz / l;
                if (Try(g, e, o, s, y, x + k * dx, z + k * dz, ux, uz, 0, out f)) { x += k * dx; z += k * dz; y = f; return true; }
                if (Slide(g, e, o, s, ref x, ref y, ref z, 2 * Skin, ux, uz, 0)) return true;
            }
            if (l <= 1e-6f || Overhead(o, x, y, z) >= y + Height) return false;
            var low = new ColumnsBelow<TO> { Table = o, Top = y + StepUp };
            if (!Try(g, e, low, s, y, x + dx, z + dz, dx / l, dz / l, 0, out f)) return Slide(g, e, low, s, ref x, ref y, ref z, l, dx / l, dz / l, 0);
            x += dx; z += dz; y = f;
            return true;
        }

        public static float Overhead<TO>(TO o, float x, float y, float z) where TO : struct, IColumnTable
        {
            Obstacles.Top(o, x, z, Radius - Skin, y, y + StepUp, out float under);
            return under;
        }
    }
}
