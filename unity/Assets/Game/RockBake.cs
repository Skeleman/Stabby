using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game
{
    public static class RockBake
    {
        const int MaxSlots = 8;

        public static void Register()
        {
            var tile = RockPatterns.TileM;
            var range = RockPatterns.SlopeRange;
            Shader.SetGlobalVector("_StabbyRockPatT0", new Vector4(tile[0], RockPatterns.CompositeSize, RockPatterns.CompositeRange, 0));
            Shader.SetGlobalVector("_StabbyRockPatT1", new Vector4(0, 0, 0, RockPatterns.Size));
            Shader.SetGlobalVector("_StabbyRockPatS0", new Vector4(range[0], 0, 0, 0));
            SurfaceBake.Register(RockPatterns.Globals[0], RockPatterns.Size, (pixels, size) => SurfaceBake.For(size, y => PatternRow(pixels.Span, 0, y, size)));
            var lib = ContentFiles.Materials(ContentFiles.MaterialsPath);
            var slots = RockPatterns.Slots(lib);
            int n = 0;
            var tint = new Vector4[MaxSlots];
            var flags = new Vector4[MaxSlots];
            var tone = new Vector4[MaxSlots];
            int stride = LibraryMaterial.PatternNames.Length;
            var weights = new float[MaxSlots * stride];
            for (int k = 0; k < slots.Length; k++)
            {
                if (slots[k] < 0 || slots[k] >= MaxSlots) continue;
                var mat = lib.RockMaterial((RockKind)k);
                var w = mat.Pattern;
                var t = RockPatterns.Tint(w);
                int s = slots[k];
                tint[s] = new Vector4(t[0], t[1], t[2], w[7]);
                flags[s] = new Vector4(Mathf.Max(w[2], w[4]), w[6], w[9], w[11]);
                tone[s] = Linear(mat.Color, w[8]);
                for (int i = 0; i < stride; i++) weights[s * stride + i] = w[i];
                n = Mathf.Max(n, s + 1);
            }
            Shader.SetGlobalVectorArray("_StabbyRockMat", tint);
            Shader.SetGlobalVectorArray("_StabbyRockMatB", flags);
            Shader.SetGlobalVectorArray("_StabbyRockMatC", tone);
            Shader.SetGlobalVector("_StabbyRockLichen", Linear(lib.Find("lichen-mat")?.Color ?? 0x808080u, 0.85f));
            Shader.SetGlobalVector("_StabbyRockLichenB", Linear(lib.Find("lichen-yellow")?.Color ?? 0x808080u, 0));
            if (n == 0) return;
            SurfaceBake.RegisterArray("_StabbyRockComp", RockPatterns.CompositeSize, 2 * n, (pixels, size) => Composite(pixels, size, 2 * n, weights));
        }

        static void Composite(SurfaceBake.Pixels pixels, int size, int slices, float[] weights)
        {
            int ss = RockPatterns.Size, extra = RockPatterns.Globals.Length - 1;
            var sources = SurfaceBake.Pixels.Alloc(extra * ss * ss);
            try
            {
                SurfaceBake.For(extra * ss, y => PatternRow(sources.Span, 1, y, ss));
                int chain = RockPatterns.ChainLength(size), stride = LibraryMaterial.PatternNames.Length;
                SurfaceBake.For(slices * size, i =>
                {
                    int slice = i / size, y = i % size, o = slice * chain + y * size;
                    var w = new System.ReadOnlySpan<float>(weights, slice / 2 * stride, stride);
                    var src = sources.Span;
                    var dst = pixels.Span;
                    for (int x = 0; x < size; x++) dst[o + x] = RockPatterns.Composite(src, w, (slice & 1) == 1, x, y, size);
                });
                SurfaceBake.For(slices, slice =>
                {
                    var span = pixels.Span.Slice(slice * chain, chain);
                    for (int o = 0, n = size; n > 1; o += n * n, n /= 2) RockPatterns.Downsample(span.Slice(o, n * n), n, span.Slice(o + n * n));
                });
            }
            finally { sources.Free(); }
        }

        static void PatternRow(System.Span<uint> pixels, int first, int y, int size)
        {
            int p = first + y / size, r = y % size, o = (p - first) * size * size + r * size;
            for (int x = 0; x < size; x++) pixels[o + x] = RockPatterns.Pixel(p, x, r, size);
        }

        static Vector4 Linear(uint c, float w) => new Vector4(Lin(c >> 16), Lin(c >> 8), Lin(c), w);

        static float Lin(uint c)
        {
            float x = (c & 255) / 255f;
            return x * (x * (x * 0.305306f + 0.682171f) + 0.012523f);
        }
    }
}
