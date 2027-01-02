using System;

namespace Stabby.World
{
    public sealed class BorderShapes
    {
        public const int Size = 1024;
        public const float TuftM = 1024f / 25, CrumbM = 1024f / 600, TexelsPerCell = 2.4f, Range = 3, Lean = 0.35f;

        readonly int size;
        readonly bool crumbs;
        readonly float fade0;
        readonly float[] freq;
        readonly int[] cells;
        readonly float[][] gx, gy;

        BorderShapes(string stream, int size, float period, bool crumbs, params float[] freq)
        {
            this.size = size;
            this.crumbs = crumbs;
            this.freq = freq;
            fade0 = TexelsPerCell * period / Size;
            cells = new int[freq.Length];
            gx = new float[freq.Length][];
            gy = new float[freq.Length][];
            var r = Rng.Stream(0, stream);
            for (int k = 0; k < freq.Length; k++)
            {
                cells[k] = Math.Max(1, (int)(freq[k] * period + 0.5f));
                NoiseTextures.Lattice(r, cells[k], out gx[k], out gy[k]);
            }
        }

        static float Octave(MaterialLibrary lib, int k)
        {
            float f = 1 / lib.Look.DetailWavelengthM;
            for (; k > 0; k--) f *= lib.Look.DetailLacunarity;
            for (; k < 0; k++) f /= lib.Look.DetailLacunarity;
            return f;
        }

        public static BorderShapes Tufts(MaterialLibrary lib, int size) => new BorderShapes("border-tufts", size, TuftM, false, Octave(lib, -2), 1 / lib.Surface.Coats[SurfaceDetail.Grass].FeatureWavelengthM, Octave(lib, 0));

        public static BorderShapes Crumbs(MaterialLibrary lib, int size) => new BorderShapes("border-crumbs", size, CrumbM, true, Octave(lib, 1), Octave(lib, 2), Octave(lib, 3), Octave(lib, 4));

        public int Rows => 2 * size - 1;

        public void Row(int row, Span<uint> pixels)
        {
            int side = size, at = 0, mip = 0;
            for (; row >= side; side /= 2, mip++) { row -= side; at += side * side; }
            var line = pixels.Slice(at + row * side, side);
            Span<float> seen = stackalloc float[freq.Length], gain = stackalloc float[freq.Length];
            for (int k = 0; k < freq.Length; k++)
            {
                seen[k] = Math.Clamp(2.5f - 2.5f * freq[k] * fade0 * (1 << mip) * (Size / size), 0, 1);
                float x2 = (float)cells[k] * cells[k] / ((float)size * size);
                gain[k] = 2 * seen[k] * (1 + 3.29f * x2 * (1 + 1.974f * x2));
            }
            for (int x = 0; x < side; x++) line[x] = Pixel(seen, gain, (x + 0.5f) / side, (row + 0.5f) / side);
        }

        uint Pixel(Span<float> seen, Span<float> gain, float u, float v)
        {
            float a = 0, b = 0, c = 0, d = 0;
            for (int k = 0; k < freq.Length; k++)
            {
                float w = seen[k], p = 0, px = 0, py = 0;
                if (w > 0) NoiseTextures.Perlin(gx[k], gy[k], cells[k], u * cells[k], v * cells[k], out p, out px, out py);
                float keep = crumbs ? 1 - 0.5f * w : 1;
                a = keep * a + gain[k] * p;
                b = keep * b + Lean * gain[k] * px;
                c = keep * c + Lean * gain[k] * py;
                if (!crumbs && k == 1) d = gain[k] * p;
            }
            return Pack(a) | Pack(b) << 8 | Pack(c) << 16 | Pack(d) << 24;
        }

        static uint Pack(float v) => (uint)(128.5f + 127 * Math.Clamp(v / Range, -1, 1));

        public static float Unpack(uint pixel, int channel) => ((int)(pixel >> (8 * channel) & 255) - 128) * Range / 127;
    }
}
