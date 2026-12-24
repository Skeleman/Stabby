using System;
using System.Collections.Generic;
using System.Linq;
using Stabby.World;
using Xunit;

namespace Stabby.World.Tests;

[Trait("Area", "Caves")]
public class DungeonLinkTests
{
    [Fact]
    public void BreachesPickAStubAndPointOutOfIt()
    {
        int breached = 0;
        for (ulong key = 1; key <= 200; key++)
        {
            var plan = Structures.DungeonLayout(key);
            var breaches = plan.Where(p => p.Breach).ToList();
            Assert.True(breaches.Count <= 1);
            Assert.All(breaches, p => Assert.True(p.Stub && p.Shape == ObjectPart.DungeonCollapse));
            Assert.Equal(breaches.Count == 1, Structures.DungeonBreach(key, out _, out _, out _, out _, out _));
            breached += breaches.Count;
        }
        Assert.InRange(breached, 20, 199);
    }

    [Fact]
    public void LinksStayDarkAndSurfacedOrStrayOnesAreCaught()
    {
        var p = Mini.Vents.With("a dungeon-cave link apart from road tunnels", p => Apart(p) >= 0);
        var (w, d, edits, graphs, sites) = (p.W, p.Detail, p.Edits, p.Graphs, p.Sites);
        int Tile(FeatureEdit x) => Features.TileOf(x, w.Config.CellMeters);
        var bored = graphs.Where(ObjectField.IsTunnel).Select(g => g.Tile).ToHashSet();
        var carved = edits.Where(x => !x.Link && x.CaveCarve).Select(Tile).ToHashSet();
        var dark = CaveLight.Distances(edits, graphs, w.Objects, sites);
        int unlit = 0;
        for (int q = 0; q < edits.Length; q++)
            if (edits[q].Link && CaveLight.Lit(edits[q]) && !bored.Contains(Tile(edits[q])) && !carved.Contains(Tile(edits[q])))
            {
                Assert.Equal(CaveLight.Unlit, Math.Min(dark[2 * q], dark[2 * q + 1]));
                unlit++;
            }
        Assert.True(unlit > 0, "no link carve apart from other caves");
        var e = new List<string>();
        WorldChecks.CheckDungeonLinks(w, d, edits, graphs, sites, e);
        Assert.Empty(e);
        int i = Apart(p);
        var raised = (FeatureEdit[])edits.Clone();
        raised[i].Ay += 200f;
        raised[i].By += 200f;
        WorldChecks.CheckDungeonLinks(w, d, raised, graphs, sites, e);
        Assert.Contains(e, m => m.Contains("opens to the surface"));
        var link = graphs.First(DungeonLinks.IsLink);
        e.Clear();
        WorldChecks.CheckDungeonLinks(w, d, edits, graphs.Select(g => g == link ? Shift(g) : g).ToArray(), sites, e);
        Assert.Contains(e, m => m.Contains("breach socket"));
    }

    static int Apart(TestWorlds.Placed p)
    {
        var bored = p.Graphs.Where(ObjectField.IsTunnel).Select(g => g.Tile).ToHashSet();
        return Array.FindIndex(p.Edits, x => x.Link && !bored.Contains(Features.TileOf(x, p.W.Config.CellMeters)));
    }

    static CaveGraph Shift(CaveGraph g)
    {
        var c = new CaveGraph { Class = g.Class, Tile = g.Tile };
        c.Nodes.AddRange(g.Nodes.Select(n => new CaveNode { X = n.X + 3f, Y = n.Y, Z = n.Z, Hx = n.Hx, Hz = n.Hz, Entrance = n.Entrance }));
        c.Edges.AddRange(g.Edges);
        return c;
    }
}
