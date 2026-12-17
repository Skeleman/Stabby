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
        var w = TestWorlds.World(TestWorlds.DefaultSeed, TestWorlds.DefaultSize);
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
            Assert.True(k == (int)RockKind.Basalt ? counts[k] > 0 == volcanic : counts[k] > 0, $"kinds {string.Join(",", counts)}, volcanic {volcanic}");
        Assert.All(a.Fertility, f => Assert.InRange(f, 0f, 1f));
        Assert.Contains(land, i => a.Fertility[i] > 0.5f);
    }
}

[Trait("Area", "Caves")]
public class WallDetailTests
{
    [Fact]
    public void WallDetailFollowsRockAndWater()
    {
        var w = TestWorlds.World(TestWorlds.DefaultSeed, TestWorlds.DefaultSize);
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
    static readonly string? Report = Environment.GetEnvironmentVariable("CAVE_ROCK_REPORT");

    [Fact]
    [Trait("Category", "Sweep")]
    public void CavesFavourLimestoneAndBasaltAndAvoidShale()
    {
        var caves = new int[GeoFields.KindCount];
        var cells = new double[GeoFields.KindCount];
        int total = 0;
        for (ulong seed = 1; seed <= 24; seed++)
        {
            var p = TestWorlds.Place(seed, 512);
            var geo = GeoFields.Of(p.W);
            for (int i = 0; i < geo.Rock.Length; i++) if (!p.W.Sea[i]) cells[geo.Rock[i]]++;
            foreach (var g in p.Graphs)
            {
                if (Mines.IsMine(g) || DungeonLinks.IsLink(g)) continue;
                var m = g.Nodes.Find(x => x.Entrance) ?? g.Nodes[0];
                caves[(int)geo.RockAt(m.X, m.Z)]++;
                total++;
            }
        }
        double Dens(RockKind k) => cells[(int)k] > 0 ? caves[(int)k] * 1e5 / cells[(int)k] : 0;
        if (Report != null) System.IO.File.AppendAllText(Report, $"caves {string.Join(",", caves)} cells {string.Join(",", cells)} dens {string.Join(",", Enum.GetValues<RockKind>().Select(k => Dens(k).ToString("F1", System.Globalization.CultureInfo.InvariantCulture)))}\n");
        Assert.True(total >= 20, $"only {total} caves");
        Assert.True(Dens(RockKind.Limestone) > 1.5 * Dens(RockKind.Shale), $"limestone {Dens(RockKind.Limestone):F1} vs shale {Dens(RockKind.Shale):F1}");
    }
}

[Trait("Area", "Objects")]
[Trait("Area", "Caves")]
public class PlantSoilTests
{
    [Fact]
    public void ForestZonesFollowRockAndFloodplains()
    {
        var w = TestWorlds.World(TestWorlds.DefaultSeed, TestWorlds.DefaultSize);
        var geo = GeoFields.Of(w);
        int b = Biomes.IndexOf(w.Biomes, "temperate-forest");
        var zones = w.Zones;
        int M = Biomes.MaxVariants, conifer = Array.IndexOf(zones, "temperate-forest/conifer") - b * M, meadow = Array.IndexOf(zones, "temperate-forest/meadow") - b * M;
        var hard = new double[4];
        for (int i = 0; i < w.Biome.Length; i++)
        {
            if (w.Biome[i] != b) continue;
            bool acid = geo.Rock[i] == (byte)RockKind.Granite || geo.Rock[i] == (byte)RockKind.Sandstone;
            bool flood = geo.Flood(i) > 0.5f;
            hard[acid ? 0 : 1] += 1; if (w.Variant[i] == conifer) hard[acid ? 2 : 3] += 1;
        }
        double onAcid = hard[2] / Math.Max(1, hard[0]), offAcid = hard[3] / Math.Max(1, hard[1]);
        Console.WriteLine($"conifer on granite/sandstone {onAcid:P1} of {hard[0]}, elsewhere {offAcid:P1} of {hard[1]}");
        var fl = new double[4];
        for (int i = 0; i < w.Biome.Length; i++)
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
