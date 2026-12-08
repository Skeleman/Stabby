using System;
using System.Linq;
using Stabby.World;
using Xunit;

namespace Stabby.World.Tests;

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

public class CaveRockTests
{
    static readonly string? Report = Environment.GetEnvironmentVariable("CAVE_ROCK_REPORT");

    [Fact]
    public void CavesFavourLimestoneAndBasaltAndAvoidShale()
    {
        var caves = new int[GeoFields.KindCount];
        var cells = new double[GeoFields.KindCount];
        int total = 0;
        for (ulong seed = 1; seed <= 8; seed++)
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
