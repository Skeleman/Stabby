using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Objects")]
public class NaturalObjectTests
{
    static readonly ObjectLibrary Objects = TestWorlds.Objects;

    [Fact]
    public void LargeBouldersBecomeSolidEditsAndSmallOnesStayObjects()
    {
        var n = Mini.Main.Natural(1);
        var (w, detail, edits) = (n.W, n.Detail, n.Edits);
        Assert.Contains(edits, e => e.Shape == FeatureEdit.Boulder && e.Kind == FeatureEdit.Add);
        var field = new ObjectField(w, detail, edits, Objects);
        int big = Objects.Objects.FindIndex(o => o.Id == "large-boulder");
        float min = Objects.Objects[big].Placement.EditMinSizeM;
        int small = 0, a = field.ChunksAcross;
        var sizes = new float[a * a][];
        Parallel.For(0, a * a, c => sizes[c] = field.ChunkOf(c % a, c / a, big).Select(o => o.Size).ToArray());
        foreach (var size in sizes.SelectMany(s => s)) { Assert.True(size < min); small++; }
        Assert.True(small > 0);
    }

    [Fact]
    public void FallBouldersLieBelowTheirFallsAndThinTheScatter()
    {
        int landed = 0, scattered = 0;
        for (ulong seed = 1; seed <= Mini.Shared; seed++)
        {
            var n = Mini.Main.Natural(seed);
            var w = n.W;
            float cm = w.Config.CellMeters;
            var falls = w.Falls.Where(f => f.BoulderM3 > 0).ToArray();
            var rocks = n.Edits.Where(e => e.Shape == FeatureEdit.Boulder && e.Kind == FeatureEdit.Add).ToArray();
            var feet = n.Edits.Where(e => RockRemnants.Is(e.Shape)).ToArray();
            bool Shed(FeatureEdit e) => feet.Any(f => Near(e, 0.5f * (f.Ax + f.Bx), 0.5f * (f.Az + f.Bz), 2f * f.R + 40f) && Math.Abs(e.Ay - ObjectField.BoulderLift * e.R + e.Bed - RockRemnants.TopOf(f)) < 0.01f);
            var fallen = rocks.Where(e => e.Bed != 0 && !Shed(e)).ToArray();
            Assert.All(rocks.Where(Shed), e => Assert.Contains(feet, f => Near(e, f.Ax, f.Az, f.R + ObjectField.DebrisSpread * f.D + ObjectField.BoulderReach * e.R)));
            float most = ObjectField.FallClearM;
            foreach (var e in fallen)
                Assert.Contains(falls, f => Near(e, (f.Cell % w.Config.Size) * cm, (f.Cell / w.Config.Size) * cm, 1.3f * cm + 25f) && Math.Abs(e.Ay - ObjectField.BoulderLift * e.R + e.Bed - f.SourceY) < 0.01f);
            foreach (var e in rocks.Where(e => e.Bed == 0))
                Assert.DoesNotContain(fallen, f => Near(e, f.Ax, f.Az, 0.5f * most));
            landed += fallen.Length;
            if (fallen.Length > 0) scattered += rocks.Length - fallen.Length;
        }
        Assert.True(landed > 0 && scattered > 0, $"{landed} fallen boulders beside {scattered} scattered ones");
    }

    static bool Near(FeatureEdit e, float x, float z, float r) => (e.Ax - x) * (e.Ax - x) + (e.Az - z) * (e.Az - z) < r * r;
}
