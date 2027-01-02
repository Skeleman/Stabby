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
    public void EachRockKindNamesKnownTilesAndEachTileHasOneLook()
    {
        string json = File.ReadAllText(Path.Combine(Root, "materials.json"));
        var geology = ContentLoader.LoadGeology(Root);
        foreach (var (from, to, fault) in new[]
        {
            ("\"wall\": \"flaky\"", "\"wall\": \"scaly\"", "tiles.wall"),
            ("\"tiles\": { \"wall\": \"pitted\", \"top\": \"pitted\" }", "\"jointM\": 1", "tiles required"),
            ("\"family\": \"worn\"", "\"family\": \"flaky\"", "'worn' needs exactly one entry"),
            ("\"dark\": [0.86,", "\"dark\": [0,", "dark and light"),
            ("\"bedScale\": 0.65", "\"bedScale\": 9", "bedScale"),
        })
        {
            Assert.Contains(from, json);
            Assert.Contains(fault, Assert.Throws<InvalidDataException>(() => ContentLoader.ParseMaterials(json.Replace(from, to), "test", geology)).Message);
        }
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

        int rock = all.FindIndex(t => t.Name == "_StabbyRockTile"), side = RockTiles.Size / 16;
        Assert.Equal(made[rock], Fill(all[rock], true));
        for (int f = 0; f < RockTiles.Families; f++)
            Assert.InRange(made[rock].AsSpan(f * SurfaceTextures.ChainLength(side), side * side).ToArray().Average(p => 4 * Math.Pow((p >> 24) / 255.0, 2)), 0.9, 1.1);

        var mips = new uint[SurfaceTextures.ChainLength(2)];
        Assert.Equal(5, mips.Length);
        mips[0] = 0x04040404; mips[1] = 0x08080808; mips[2] = 0; mips[3] = 0x04040404;
        SurfaceTextures.Downsample(mips, 2, mips.AsSpan(4));
        Assert.Equal(0x04040404u, mips[4]);

        var stones = SurfaceTextures.Ground(Materials, StonePatterns.Size / n)[^1];
        var baked = Fill(stones, false);
        Assert.Equal(baked, Fill(stones, true));
        var beds = StonePatterns.Beds(Materials);
        int chain = SurfaceTextures.ChainLength(n);
        for (int slot = 0; slot < beds.Count; slot++)
        {
            var m = beds[slot];
            Assert.Equal(slot + 1, StonePatterns.Look(beds, m).Slot);
            var a = baked.AsSpan(2 * slot * chain, n * n);
            var r = baked.AsSpan((2 * slot + 1) * chain, n * n);
            double sr = 0, sg = 0, sb = 0, sl = 0, sl2 = 0, aoLo = 1;
            for (int i = 0; i < n * n; i++)
            {
                StonePatterns.Shade(a[i], r[i], out float cr, out float cg, out float cb);
                sr += cr; sg += cg; sb += cb;
                double l = 0.2126 * cr + 0.7152 * cg + 0.0722 * cb;
                sl += l; sl2 += l * l;
                aoLo = Math.Min(aoLo, (r[i] >> 24) / 255.0);
            }
            int N = n * n;
            double mean = sl / N, sd = Math.Sqrt(Math.Max(0, sl2 / N - mean * mean));
            Assert.True(sd > 0.25 * mean, $"{m.Id} stones too uniform: lum sd {sd:F3} of mean {mean:F3}");
            Assert.True(aoLo < 0.85, $"{m.Id} gaps never darken ({aoLo:F2})");
            double[] lin = { sr / N, sg / N, sb / N };
            for (int k = 0; k < 3; k++)
            {
                double x = (m.Color >> (16 - 8 * k) & 255) / 255.0;
                double want = x * (x * (x * 0.305306 + 0.682171) + 0.012523);
                Assert.True(Math.Abs(lin[k] - want) < 0.25 * want + 0.01, $"{m.Id} colour {m.Color:x6} channel {k}: bake mean {lin[k]:F3}, material {want:F3}");
            }
        }
        Assert.True(beds.Count >= 3, "fewer than three materials carry a stone bed");
    }
}
