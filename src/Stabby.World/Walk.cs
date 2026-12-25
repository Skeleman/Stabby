using System;

namespace Stabby.World
{
    public interface IGroundHeight
    {
        float HeightAt(float x, float z);
        bool Relief(float x, float z, ref ReliefTile tile);
        bool Rock(float x, float z, ref ReliefTile tile);
    }

    public struct DetailGround : IGroundHeight
    {
        public TerrainDetail Detail;
        public bool Walls;

        public float HeightAt(float x, float z) => Detail.Sample(x, z);

        public bool Relief(float x, float z, ref ReliefTile tile) => Walls && Detail.Wall(x, z, ref tile);

        public bool Rock(float x, float z, ref ReliefTile tile) => Walls && Detail.Rock(x, z, ref tile);
    }

    public static class Walk
    {
        public const float StepUp = 1.2f, Height = 1.8f, Radius = 0.4f, FallSpeed = 25f, Probe = 0.2f, Reach = 64f, Skin = 0.02f;
        const int SlideSteps = 8, SlideHalvings = 2;

        internal struct Column
        {
            public float X, Z, H;
            public Lie Slope;
            public bool Edited, Relieved;
        }

        internal static Column At<TG, TE>(TG g, TE e, float x, float z, float s, ref ReliefTile tile) where TG : struct, IGroundHeight where TE : struct, IEditList
        {
            float h = g.HeightAt(x, z);
            bool relieved = Relieved(g, x, z, h, ref tile);
            var c = Over(e, new Column { X = x, Z = z, H = h, Relieved = relieved, Slope = relieved ? tile.Lie : new Lie(1f, 0f, 0f) });
            if (c.Edited && !relieved) c.Slope = SlopeAt(g, x, z, s);
            return c;
        }

        internal static bool Relieved<TG>(TG g, float x, float z, float h, ref ReliefTile tile) where TG : struct, IGroundHeight => h > 0f && g.Relief(x, z, ref tile);

        internal static Column Over<TE>(TE e, Column c) where TE : struct, IEditList
        {
            float x = c.X, z = c.Z;
            for (int q = 0, n = e.Count; q < n && !c.Edited; q++)
            {
                var f = e.At(q);
                c.Edited = x >= f.MinX && x <= f.MaxX && z >= f.MinZ && z <= f.MaxZ;
            }
            return c;
        }

        internal static Lie SlopeAt<TG>(TG g, float x, float z, float s) where TG : struct, IGroundHeight
            => Lie.Of(g.HeightAt(x + s, z), g.HeightAt(x - s, z), g.HeightAt(x, z + s), g.HeightAt(x, z - s), s);

        internal static Column At<TG, TE>(TG g, TE e, float x, float z, float s) where TG : struct, IGroundHeight where TE : struct, IEditList
        {
            var tile = new ReliefTile();
            return At(g, e, x, z, s, ref tile);
        }

        internal static float Density<TE>(TE e, Column c, float y) where TE : struct, IEditList => Density(e, default, c, y);

        internal static float Density<TE>(TE e, in ReliefTile tile, Column c, float y) where TE : struct, IEditList
        {
            float d = c.Relieved ? Features.Level(c.H - y, c.Slope.L) : (c.H - y) / c.Slope.L;
            if (c.Relieved && (c.Edited || Math.Abs(c.H - y) <= RockRelief.Reach(tile.Edit, c.Slope.L))) d += RockRelief.At(tile.Edit, c.X, y, c.Z, c.Slope, c.H - y);
            return c.Edited ? Features.Edit(e, d, c.X, y, c.Z, false, c.Slope, c.H - y) : d;
        }

        public static float Solid<TG, TE>(TG g, TE e, float s, float x, float y, float z) where TG : struct, IGroundHeight where TE : struct, IEditList
        {
            var tiles = new ReliefTiles();
            return Solid(g, e, ref tiles, s, x, y, z);
        }

        public static float Solid<TG, TE>(TG g, TE e, ref ReliefTiles tiles, float s, float x, float y, float z) where TG : struct, IGroundHeight where TE : struct, IEditList
        {
            ref var tile = ref ReliefTiles.At(ref tiles, x, z);
            var c = At(g, e, x, z, s, ref tile);
            if (!c.Edited && !c.Relieved) c.Slope = SlopeAt(g, x, z, s);
            return Density(e, tile, c, y);
        }

        static float Above(Column c, float top) => c.Edited ? top : Math.Min(top, c.H + RockRelief.Most * c.Slope.L + Probe);

        static float Floor<TE>(TE e, in ReliefTile tile, Column c, float top, float bottom) where TE : struct, IEditList
        {
            if (!c.Edited && !c.Relieved) return c.H >= bottom ? c.H : float.NegativeInfinity;
            top = Above(c, top);
            float yp = top, dp = Density(e, tile, c, top);
            if (dp >= 0) return float.NaN;
            for (float y = top - Probe; y >= bottom; y -= Probe)
            {
                float d = Density(e, tile, c, y);
                if (d >= 0) return yp + (y - yp) * dp / (dp - d);
                yp = y; dp = d;
            }
            return float.NegativeInfinity;
        }

        public static float Surface<TG, TE>(TG g, TE e, float s, float x, float z, float top, float bottom) where TG : struct, IGroundHeight where TE : struct, IEditList
        {
            var tile = new ReliefTile();
            var c = At(g, e, x, z, s, ref tile);
            if (!c.Edited && !c.Relieved) return c.H >= bottom ? c.H : bottom;
            top = Above(c, top);
            bool adds = c.Relieved;
            for (int q = 0, n = e.Count; q < n && !adds; q++)
            {
                var f = e.At(q);
                adds = f.Kind == FeatureEdit.Add && x >= f.MinX && x <= f.MaxX && z >= f.MinZ && z <= f.MaxZ;
            }
            float yp = top, dp = Density(e, tile, c, top);
            if (dp >= 0) return top;
            float y = top - Probe;
            if (!adds)
            {
                while (y >= bottom && y > c.H) { yp = y; y -= Probe; }
                if (yp != top) dp = Density(e, tile, c, yp);
            }
            for (; y >= bottom; y -= Probe)
            {
                float d = Density(e, tile, c, y);
                if (d >= 0) return yp + (y - yp) * dp / (dp - d);
                yp = y; dp = d;
            }
            return bottom;
        }

        static bool Try<TG, TE, TO>(TG g, TE e, TO o, ref ReliefTiles tiles, float s, float y, float nx, float nz, float ux, float uz, float fall, out float ny) where TG : struct, IGroundHeight where TE : struct, IEditList where TO : struct, IColumnTable
        {
            ny = y;
            ref var tile = ref ReliefTiles.At(ref tiles, nx, nz);
            var c = At(g, e, nx, nz, s, ref tile);
            float top = y + StepUp;
            if (Density(e, tile, c, top) >= 0) return false;
            float f = Floor(e, tile, c, top, y - Reach);
            float feet = f >= y - fall ? f : y - fall;
            float rock = Obstacles.Top(o, nx, nz, Radius, feet, top, out float under);
            if (rock > top) return false;
            if (under < Math.Max(feet, rock) + Height) return false;
            if (rock > feet) feet = rock;
            if (Density(e, tile, c, feet + Height) >= 0 || Density(e, tile, c, feet + 0.5f * Height) >= 0) return false;
            float rx = nx + ux * Radius, rz = nz + uz * Radius;
            ref var ahead = ref ReliefTiles.At(ref tiles, rx, rz);
            var r = At(g, e, rx, rz, s, ref ahead);
            if (Density(e, ahead, r, top) >= 0 || Density(e, ahead, r, feet + Height) >= 0) return false;
            ny = feet;
            return true;
        }

        struct Spot
        {
            public float X, Y, Z;
        }

        static bool Turn<TG, TE, TO>(TG g, TE e, TO o, ref ReliefTiles tiles, float s, float x, float y, float z, float l, float ux, float uz, float t, float fall, out Spot to) where TG : struct, IGroundHeight where TE : struct, IEditList where TO : struct, IColumnTable
        {
            float q = 1f / (1f + t * t), cos = (1f - t * t) * q, sin = 2f * t * q, vx = cos * ux - sin * uz, vz = cos * uz + sin * ux;
            to = new Spot { X = x + l * cos * vx, Z = z + l * cos * vz };
            return Try(g, e, o, ref tiles, s, y, to.X, to.Z, vx, vz, fall, out to.Y);
        }

        static bool Slide<TG, TE, TO>(TG g, TE e, TO o, ref ReliefTiles tiles, float s, ref float x, ref float y, ref float z, float l, float ux, float uz, float fall) where TG : struct, IGroundHeight where TE : struct, IEditList where TO : struct, IColumnTable
        {
            for (int k = 1; k < SlideSteps; k++)
                for (int side = -1; side <= 1; side += 2)
                {
                    float open = side * k / (float)SlideSteps, shut = side * (k - 1) / (float)SlideSteps;
                    if (!Turn(g, e, o, ref tiles, s, x, y, z, l, ux, uz, open, fall, out var to)) continue;
                    for (int h = 0; h < SlideHalvings; h++)
                    {
                        float t = 0.5f * (open + shut);
                        if (Turn(g, e, o, ref tiles, s, x, y, z, l, ux, uz, t, fall, out var nearer)) { open = t; to = nearer; }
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
            var tiles = new ReliefTiles();
            return Step(g, e, o, ref tiles, s, ref x, ref y, ref z, dx, dz, fall);
        }

        public static bool Step<TG, TE, TO>(TG g, TE e, TO o, ref ReliefTiles tiles, float s, ref float x, ref float y, ref float z, float dx, float dz, float fall) where TG : struct, IGroundHeight where TE : struct, IEditList where TO : struct, IColumnTable
        {
            float l = (float)Math.Sqrt(dx * dx + dz * dz);
            if (l > 1e-6f)
            {
                float ux = dx / l, uz = dz / l;
                if (Try(g, e, o, ref tiles, s, y, x + dx, z + dz, ux, uz, fall, out float ny)) { x += dx; z += dz; y = ny; return true; }
                if (Slide(g, e, o, ref tiles, s, ref x, ref y, ref z, l, ux, uz, fall)) return true;
            }
            ref var tile = ref ReliefTiles.At(ref tiles, x, z);
            var c = At(g, e, x, z, s, ref tile);
            float rest = Obstacles.Top(o, x, z, Radius, y - Reach, y + StepUp);
            float f = Math.Max(Floor(e, tile, c, y + StepUp, y - Reach), rest <= y + StepUp ? rest : float.NegativeInfinity);
            if (!float.IsNaN(f)) y = f >= y - fall ? f : y - fall;
            if (l <= 1e-6f || Overhead(o, x, y, z) >= y + Height) return false;
            var low = new ColumnsBelow<TO> { Table = o, Top = y + StepUp };
            if (!Try(g, e, low, ref tiles, s, y, x + dx, z + dz, dx / l, dz / l, 0, out f)) return Slide(g, e, low, ref tiles, s, ref x, ref y, ref z, l, dx / l, dz / l, 0);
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
