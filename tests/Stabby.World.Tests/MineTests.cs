using System;
using System.Collections.Generic;
using System.Linq;
using Stabby.World;
using Xunit;
using Xunit.Abstractions;

namespace Stabby.World.Tests;

[Trait("Area", "Caves")]
public class MineTests
{
    readonly ITestOutputHelper output;
    public MineTests(ITestOutputHelper o) { output = o; }

    static (GeneratedWorld w, TerrainDetail d, FeatureEdit[] edits, CaveGraph[] graphs, ObjectField field) Make()
    {
        var p = Mini.Main.At(1);
        return (p.W, p.Detail, p.Edits, p.Graphs, p.Field);
    }

    [Fact]
    public void MinesAreWalkableGridAlignedAndTimbered()
    {
        var (w, d, edits, graphs, field) = Make();
        var mines = graphs.Where(Mines.IsMine).ToArray();
        Assert.InRange(mines.Length, 1, Mines.Most);
        Assert.All(mines, m => Assert.True(m.Nodes[0].Entrance));
        Assert.Contains(edits, e => e.Shape == FeatureEdit.Mine && Mines.Vertical(e));
        var e = new List<string>();
        WorldChecks.CheckCaves(w, d, edits, graphs, e);
        WorldChecks.CheckMines(w, d, edits, graphs, e);
        Assert.Empty(e);
        var counts = new int[3];
        var contacts = new List<ObjectColumn>();
        var chunks = new HashSet<int>();
        float span = field.ChunkMeters;
        int across = field.ChunksAcross;
        foreach (var x in edits.Where(x => x.Shape == FeatureEdit.Mine))
            for (float t = 0; t <= 1f; t += 0.25f)
            {
                float px = x.Ax + (x.Bx - x.Ax) * t, pz = x.Az + (x.Bz - x.Az) * t;
                chunks.Add(Math.Min(across - 1, (int)(pz / span)) * across + Math.Min(across - 1, (int)(px / span)));
            }
        foreach (int c in chunks)
            foreach (var o in field.Chunk(c % across, c / across))
            {
                var def = w.Objects.Objects[o.Def];
                if (!ObjectField.IsMineKind(def.Placement.Cave)) continue;
                counts[def.Placement.Cave - ObjectField.CaveMineTimber]++;
                Assert.Null(field.CaveFault(o));
                Assert.Null(field.ContactFault(o, contacts));
                if (def.Placement.Cave != ObjectField.CaveMineTimber) continue;
                var lifted = o;
                lifted.Y += 0.5f;
                Assert.Contains("post floats above the floor", field.CaveFault(lifted));
            }
        output.WriteLine($"{mines.Length} mines, {counts[0]} timbers, {counts[1]} rails, {counts[2]} carts");
        Assert.True(counts[0] > 0 && counts[1] > 0, "mines need timbers and rails");
    }

    [Fact]
    public void NpcSitesStandClearInMines()
    {
        var (w, d, edits, graphs, field) = Make();
        var sites = NpcSites.Build(w, d, edits, graphs);
        Assert.Contains(sites, s => Mines.IsMine(graphs[s.Graph]));
        var e = new List<string>();
        WorldChecks.CheckNpcSites(w, d, edits, graphs, field, e);
        Assert.Empty(e);
    }
}
