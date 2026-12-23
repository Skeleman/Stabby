using Stabby.Content;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Objects")]
public class DensityBudgetTests
{
    static readonly string Root = ContentLoader.FindContentRoot(AppContext.BaseDirectory);

    static Dictionary<string, (double Min, double Max)> Engine()
    {
        var file = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(Root).TrimEnd(Path.DirectorySeparatorChar))!, "tools", "perf", "density-budgets.txt");
        var limits = new Dictionary<string, (double, double)>();
        foreach (var line in File.ReadAllLines(file))
        {
            var f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (f.Length >= 4 && f[0] == "engine") limits[f[1]] = (double.Parse(f[2], System.Globalization.CultureInfo.InvariantCulture), double.Parse(f[3], System.Globalization.CultureInfo.InvariantCulture));
        }
        return limits;
    }

    static (long Scaled, long Fixed, long Sites, int Chunks) Count(ObjectField field, ObjectLibrary lib, int step)
    {
        int across = field.ChunksAcross;
        var picked = new List<(int X, int Z)>();
        for (int cz = step / 2; cz < across; cz += step)
            for (int cx = step / 2; cx < across; cx += step) picked.Add((cx, cz));
        var counts = new (long Scaled, long Fixed, long Sites)[picked.Count];
        int grade = field.GradeStepDef();
        Parallel.For(0, picked.Count, k =>
        {
            var (cx, cz) = picked[k];
            foreach (var o in field.Chunk(cx, cz))
            {
                if (o.Def == grade) continue;
                var d = lib.Objects[o.Def];
                if (d.Parts[0].Shape == ObjectPart.GradeStep) continue;
                if (d.Placement.EditMinSizeM <= 0 && d.Kind != ObjectLibrary.Structure) counts[k].Scaled++; else counts[k].Fixed++;
            }
            counts[k].Sites = field.Sites(cx, cz).Length;
        });
        return (counts.Sum(c => c.Scaled), counts.Sum(c => c.Fixed), counts.Sum(c => c.Sites), picked.Count);
    }

    [Fact]
    public void DoubleDensityDoublesScatterAndBarelyMovesStructures()
    {
        var p = TestWorlds.Place(14);
        var lib1 = TestWorlds.Objects;
        var lib2 = ContentLoader.LoadObjects(Root, TestWorlds.Biomes.Select(b => b.Id).ToList()).ScaleDensity(2f);
        var f2 = new ObjectField(p.W, p.Detail, p.Edits, lib2, p.Sites);
        var libHuge = ContentLoader.LoadObjects(Root, TestWorlds.Biomes.Select(b => b.Id).ToList());
        libHuge.Objects[0].Placement.SizeMaxM = 500f;
        var huge = new ObjectField(p.W, p.Detail, p.Edits, libHuge, p.Sites);
        Assert.Equal(p.Field.EditBins.Items, huge.EditBins.Items);
        Assert.Equal(p.Field.Rivers.Items, huge.Rivers.Items);
        var counted = new (long Scaled, long Fixed, long Sites, int Chunks)[2];
        Parallel.Invoke(() => counted[0] = Count(p.Field, lib1, 2), () => counted[1] = Count(f2, lib2, 2));
        var (a, b) = (counted[0], counted[1]);
        double ha = a.Chunks * (double)p.Field.ChunkMeters * p.Field.ChunkMeters / 10000.0;
        double perHa1 = (a.Scaled + a.Fixed) / ha, perHa2 = (b.Scaled + b.Fixed) / ha;
        double ratio = (double)b.Scaled / Math.Max(1, a.Scaled);
        var lim = Engine();
        string seen = $"1x {perHa1:F2}/ha, 2x {perHa2:F2}/ha, scatter ratio {ratio:F3}, fixed {a.Fixed}/{b.Fixed}, sites {a.Sites}/{b.Sites}";
        Assert.True(perHa1 >= lim["per_hectare_1x"].Min && perHa1 <= lim["per_hectare_1x"].Max, seen);
        Assert.True(perHa2 >= lim["per_hectare_2x"].Min && perHa2 <= lim["per_hectare_2x"].Max, seen);
        Assert.True(ratio >= lim["scatter_ratio_2x"].Min && ratio <= lim["scatter_ratio_2x"].Max, seen);
        double moved = Math.Max(Math.Abs(a.Fixed - b.Fixed) / (double)Math.Max(1, a.Fixed), Math.Abs(a.Sites - b.Sites) / (double)Math.Max(1, a.Sites));
        Assert.True(moved >= lim["fixed_change_2x"].Min && moved <= lim["fixed_change_2x"].Max, seen);
    }
}
