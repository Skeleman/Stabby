using System;
using System.Text.RegularExpressions;
using Stabby.Cache;
using Stabby.Content;
using Stabby.World;
using Xunit;

namespace Stabby.World.Tests;

[Trait("Area", "Materials")]
public class StonePatternsTests
{
    static readonly string Root = ContentLoader.FindContentRoot(AppContext.BaseDirectory);
    static readonly MaterialLibrary Materials = ContentLoader.LoadMaterials(Root);

    static uint[] Fill(SurfaceTexture t, bool backwards)
    {
        uint[] pixels = new uint[t.Length], scratch = new uint[t.Scratch];
        t.Fill(() => pixels, () => scratch, (count, row) => { for (int i = 0; i < count; i++) row(backwards ? count - 1 - i : i); });
        return pixels;
    }

    [Fact]
    public void StoneBedsBakeDeterministicVariedStonesMatchingTheirMaterialColour()
    {
        const int n = 128;
        var all = SurfaceTextures.All(Materials, 16);
        var made = all.Select(t => Fill(t, false)).ToArray();
        var back = all.Select(t => new uint[t.Length]).ToArray();
        ulong code = SurfaceTextures.CodeKey(f => File.ReadAllBytes(Path.Combine(Root, "..", "src", f)));
        var file = new MemoryStream();
        SurfaceTextures.Write(file, code, 8, all, i => () => made[i]);
        bool Load(byte[] bytes, ulong code, ulong materials) => SurfaceTextures.Read(new MemoryStream(bytes), code, materials, all, i => () => back[i]);
        long Computed(ulong key, bool read) => Fallbacks.Measure(() => Assert.Equal(read, SurfaceTextures.Held(Load(file.ToArray(), key, 8), all, i => () => back[i])))[Fallbacks.TextureComputed];
        Assert.Equal(all.Count, Computed(code + 1, false));
        Assert.Equal(made, back);
        Array.ForEach(back, Array.Clear);
        Assert.False(Load(file.ToArray(), code, 9), "read a file from other materials");
        Assert.False(Load(file.ToArray()[..^4], code, 8), "read a short file");
        Assert.Equal(0, Computed(code, true));
        Assert.Equal(made, back);
        var sources = string.Concat(SurfaceTextures.CodeFiles.Select(f => File.ReadAllText(Path.Combine(Root, "..", "src", f))));
        foreach (var type in CodeReach.Of([typeof(SurfaceTextures).GetMethod(nameof(SurfaceTextures.All))!]).Methods.Select(m => m.Split("::")[0].Split('.', '+')[2]).Distinct())
            Assert.True(Regex.IsMatch(sources, $@"\b(class|struct|enum|delegate \S+) {type}\b"), $"{type} fills the stored textures but its file is not in SurfaceTextures.CodeFiles");

        var stones = SurfaceTextures.Ground(Materials, StonePatterns.Size / n)[^1];
        var baked = Fill(stones, false);
        Assert.Equal(baked, Fill(stones, true));
        var beds = StonePatterns.Beds(Materials);
        int chain = RockPatterns.ChainLength(n);
        for (int slot = 0; slot < beds.Count; slot++)
        {
            var m = beds[slot];
            Assert.Equal(slot + 1, StonePatterns.Look(beds, m).Slot);
            var a = baked.AsSpan(2 * slot * chain, n * n);
            var r = baked.AsSpan((2 * slot + 1) * chain, n * n);
            double sr = 0, sg = 0, sb = 0, sl = 0, sl2 = 0, aoLo = 1, raised = 0;
            for (int i = 0; i < n * n; i++)
            {
                StonePatterns.Shade(a[i], r[i], out float cr, out float cg, out float cb);
                sr += cr; sg += cg; sb += cb;
                double l = 0.2126 * cr + 0.7152 * cg + 0.0722 * cb;
                sl += l; sl2 += l * l;
                aoLo = Math.Min(aoLo, (r[i] >> 24) / 255.0);
                if ((r[i] >> 16 & 255) > 32) raised++;
            }
            int N = n * n;
            if (m.Masonry?.Step > 0)
            {
                int level = 0;
                for (int y = 0, low = 0; y < n; y++, level = Math.Max(level, low), low = 0)
                    for (int x = 0; x < n; x++) low += (r[y * n + x] >> 16 & 255) < 64 ? 1 : 0;
                Assert.True(level < 0.8 * n, $"{m.Id} has a joint that runs level over {level} of {n} pixels");
            }
            double share = m.Daub?.Patches?.Share ?? 0;
            Assert.True(m.Daub == null ? raised > 0.4 * N : Math.Abs(raised / N - share) < 0.15, $"{m.Id} height or wear is set on {raised / N:F2} of the tile, the wear share is {share:F2}");
            double mean = sl / N, sd = Math.Sqrt(Math.Max(0, sl2 / N - mean * mean));
            Assert.True(sd > (m.Daub != null ? 0.05 : 0.25) * mean, $"{m.Id} too uniform: lum sd {sd:F3} of mean {mean:F3}");
            Assert.True(aoLo < (m.Daub != null ? 0.95 : 0.85), $"{m.Id} gaps never darken ({aoLo:F2})");
            double[] lin = { sr / N, sg / N, sb / N };
            if (m.Wood != null)
            {
                Assert.All(lin, c => Assert.InRange(c, 0.8 * WoodPatterns.Mean, 1.2 * WoodPatterns.Mean));
                continue;
            }
            for (int k = 0; k < 3; k++)
            {
                double x = (m.Color >> (16 - 8 * k) & 255) / 255.0;
                double want = x * (x * (x * 0.305306 + 0.682171) + 0.012523);
                Assert.True(Math.Abs(lin[k] - want) < 0.25 * want + 0.01, $"{m.Id} colour {m.Color:x6} channel {k}: bake mean {lin[k]:F3}, material {want:F3}");
            }
        }
        Assert.True(beds.Count(m => m.Daub == null && m.Masonry == null && m.Wood == null) >= 3, "fewer than three materials carry a stone bed");
        for (int kind = 0; kind < Masonry.Kinds.Length; kind++) Assert.Contains(Materials.Wall(kind), beds);
        for (int kind = 0; kind < Wood.Kinds.Length; kind++) Assert.Contains(Materials.Timber(kind), beds);
        foreach (string skin in SurfaceDetail.StuccoKinds) Assert.Contains(beds, m => m.Daub != null && m.Id == Materials.Kit[skin][0]);
    }
}
