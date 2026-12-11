using System.Reflection;
using Stabby.Content;

namespace Stabby.World.Tests;

public class ShedTests
{
    static T Copy<T>(T o) => (T)typeof(object).GetMethod("MemberwiseClone", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(o, null)!;

    [Fact]
    public void ShedWorldPlacesTheSameObjects()
    {
        var p = TestWorlds.Default;
        var lib = ContentLoader.LoadObjects(ContentLoader.FindContentRoot(AppContext.BaseDirectory), TestWorlds.Biomes.Select(b => b.Id).ToList());
        Assert.Contains(lib.Objects, d => d.Placement.RainMinMm > 0);
        float rain = p.W.Climate.PrecipitationMm.Average();
        foreach (var d in lib.Objects) d.Placement.RainMinMm = rain;
        var w = Copy(p.W);
        w.Water = Copy(p.W.Water);
        w.Shed();
        var full = new ObjectField(p.W, p.Detail, p.Edits, lib, p.Sites);
        var shed = new ObjectField(w, p.Detail, p.Edits, lib, p.Sites);
        int across = full.ChunksAcross;
        var ids = Enumerable.Range(0, across * across).Where(i => i % 2 == 0).ToArray();
        var before = TestWorlds.Chunks(full, ids);
        var after = TestWorlds.Chunks(shed, ids);
        var bad = new List<string>();
        foreach (int id in ids)
        {
            var a = before[id];
            var b = after[id];
            if (a.Length != b.Length) { bad.Add($"chunk {id}: {a.Length} objects before shedding, {b.Length} after"); continue; }
            for (int k = 0; k < a.Length; k++)
                if (a[k].Def != b[k].Def || a[k].X != b[k].X || a[k].Z != b[k].Z || a[k].Y != b[k].Y) { bad.Add($"chunk {id} object {k} differs after shedding"); break; }
        }
        Assert.True(bad.Count == 0, string.Join("\n", bad.Take(10)));
    }

    [Fact]
    public void PackRefusesAShedWorld()
    {
        var p = TestWorlds.Default;
        var w = Copy(p.W);
        w.Water = Copy(p.W.Water);
        w.Shed();
        Assert.Throws<InvalidOperationException>(() => WorldChunks.Pack(w, 0, 0));
        Assert.Throws<InvalidOperationException>(() => WorldChunks.Checksums(w));
    }
}
