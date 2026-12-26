using System;
using System.Linq;
using Stabby.World;
using Xunit;

namespace Stabby.World.Tests;

[Trait("Area", "Caves")]
public class GeoFieldsTests
{
    [Fact]
    public void GeoFieldsAreDeterministicAndHoldEveryRockKind()
    {
        var w = Mini.Main.Ground(1);
        var a = new GeoFields(w);
        var b = new GeoFields(w);
        Assert.Equal(a.Rock, b.Rock);
        Assert.Equal(a.Fertility, b.Fertility);
        Assert.Equal(a.SoilM, b.SoilM);
        var land = Enumerable.Range(0, a.Rock.Length).Where(i => !w.Sea[i]).ToArray();
        var counts = new int[GeoFields.KindCount];
        foreach (int i in land) counts[a.Rock[i]]++;
        bool volcanic = w.Sketch.Volcanoes.Count + w.Sketch.Hotspots.Count > 0;
        for (int k = 0; k < GeoFields.KindCount; k++)
            Assert.True(counts[k] > 0 || k == (int)RockKind.Basalt && !volcanic, $"kinds {string.Join(",", counts)}, volcanic {volcanic}");
        Assert.All(a.Fertility, f => Assert.InRange(f, 0f, 1f));
        Assert.Contains(land, i => a.Fertility[i] > 0.5f);
        int n = w.Config.Size;
        byte[] Mirrored(byte[] v, int per) => Enumerable.Range(0, v.Length).Select(i => v[(i / (n * per) * n + n - 1 - i / per % n) * per + i % per]).ToArray();
        var blocks = GeoFields.RockBlocks(w);
        var tones = SurfaceDetail.RockTones(blocks, n, w.Materials, out var mass);
        Assert.Equal(Mirrored(tones, 4), SurfaceDetail.RockTones(Mirrored(blocks, GeoFields.KindCount), n, w.Materials, out var turned));
        Assert.Equal(Mirrored(mass, 2), turned);
        Assert.Contains(mass, v => v > 0);
    }
}

[Trait("Area", "Caves")]
public class WallDetailTests
{
    [Fact]
    public void WallDetailFollowsRockAndWater()
    {
        var w = Mini.Main.Ground(1);
        var a = WallDetail.Field(w, out int m);
        Assert.Equal(a, WallDetail.Field(w, out _));
        Assert.Equal(m * m * 4, a.Length);
        var geo = GeoFields.Of(w);
        int n = w.Config.Size, f = n / m;
        int veins = 0, seeps = 0, cracks = 0, lime = 0;
        for (int k = 0; k < m * m; k++)
        {
            int ci = Math.Min(n - 1, (k / m) * f + f / 2) * n + Math.Min(n - 1, (k % m) * f + f / 2);
            if (w.Sea[ci]) continue;
            if (a[4 * k] > 40) veins++;
            if (a[4 * k + 1] > 100) seeps++;
            if (a[4 * k + 3] > 100) cracks++;
            if (geo.Rock[ci] == (byte)RockKind.Limestone) { lime++; Assert.Equal(255, a[4 * k + 2]); }
            if (geo.Rock[ci] == (byte)RockKind.Granite) Assert.Equal(0, a[4 * k + 2]);
        }
        Assert.True(veins > 0 && seeps > 0 && cracks > 0 && lime > 0, $"veins {veins} seeps {seeps} cracks {cracks} lime {lime}");
    }
}

[Trait("Area", "Caves")]
public class CaveRockTests
{
    [Fact]
    public void CavesFavourLimestoneAndBasaltAndAvoidShale()
    {
        RockKind[] strips = [RockKind.Limestone, RockKind.Shale, RockKind.Basalt, RockKind.Shale];
        var caves = new int[GeoFields.KindCount];
        Parallel.For(1, 4, seed =>
        {
            var box = Sandbox.Mounds(seed: (ulong)seed);
            var geo = GeoFields.Of(box.W);
            for (int i = 0; i < geo.Rock.Length; i++) geo.Rock[i] = (byte)strips[i % box.Size * strips.Length / box.Size];
            foreach (var g in Features.Rock(box.W, box.Detail).Caves)
            {
                if (Mines.IsMine(g)) continue;
                var m = g.Nodes.Find(x => x.Entrance) ?? g.Nodes[0];
                Interlocked.Increment(ref caves[(int)geo.RockAt(m.X, m.Z)]);
            }
        });
        int least = Math.Min(caves[(int)RockKind.Limestone], caves[(int)RockKind.Basalt]);
        double shale = 0.5 * caves[(int)RockKind.Shale];
        Assert.True(least >= 5 && least > 1.5 * shale, $"limestone {caves[(int)RockKind.Limestone]} and basalt {caves[(int)RockKind.Basalt]} caves against {shale} per strip of shale");
    }
}

[Trait("Area", "Objects")]
[Trait("Area", "Caves")]
public class PlantSoilTests
{
    [Fact]
    public void ForestZonesFollowRockAndFloodplains()
    {
        var w = Mini.Main.Ground(1);
        var geo = GeoFields.Of(w);
        int b = Biomes.IndexOf(w.Biomes, "temperate-forest");
        var zones = w.Zones;
        int M = Biomes.MaxVariants, conifer = Array.IndexOf(zones, "temperate-forest/conifer") - b * M, meadow = Array.IndexOf(zones, "temperate-forest/meadow") - b * M;
        var hard = new double[4];
        for (int i = 0; i < w.Biome.Cells; i++)
        {
            if (w.Biome[i] != b) continue;
            bool acid = geo.Rock[i] == (byte)RockKind.Granite || geo.Rock[i] == (byte)RockKind.Sandstone;
            bool flood = geo.Flood(i) > 0.5f;
            hard[acid ? 0 : 1] += 1; if (w.Variant[i] == conifer) hard[acid ? 2 : 3] += 1;
        }
        double onAcid = hard[2] / Math.Max(1, hard[0]), offAcid = hard[3] / Math.Max(1, hard[1]);
        Console.WriteLine($"conifer on granite/sandstone {onAcid:P1} of {hard[0]}, elsewhere {offAcid:P1} of {hard[1]}");
        var fl = new double[4];
        for (int i = 0; i < w.Biome.Cells; i++)
        {
            if (w.Biome[i] != b) continue;
            int k = geo.Flood(i) > 0.5f ? 0 : 1;
            fl[k] += 1; if (w.Variant[i] == meadow) fl[k + 2] += 1;
        }
        double onFlood = fl[2] / Math.Max(1, fl[0]), offFlood = fl[3] / Math.Max(1, fl[1]);
        Console.WriteLine($"meadow on floodplain {onFlood:P1} of {fl[0]}, elsewhere {offFlood:P1} of {fl[1]}");
        Assert.True(hard[0] > 0 && fl[0] > 0, "no granite or floodplain forest");
        Assert.True(onAcid > 1.5 * offAcid, $"conifer {onAcid:P1} vs {offAcid:P1}");
        Assert.True(onFlood > 1.5 * offFlood, $"meadow {onFlood:P1} vs {offFlood:P1}");
    }
}
