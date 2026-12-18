using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Objects")]
public class NaturalObjectTests
{
    static readonly ObjectLibrary Objects = TestWorlds.Objects;

    [Fact]
    public void LargeBouldersBecomeSolidEditsAndSmallOnesStayObjects()
    {
        var n = TestWorlds.NaturalDefault;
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
}
