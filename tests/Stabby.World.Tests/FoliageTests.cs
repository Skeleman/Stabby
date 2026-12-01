using Stabby.World;

namespace Stabby.World.Tests;

public class FoliageTests : IClassFixture<DefaultWorldFixture>
{
    [Fact]
    public void UndergrowthPlacesInDefaultWorld()
    {
        var field = TestWorlds.Default.Field;
        var lib = field.Library;
        var counts = new int[lib.Objects.Count];
        for (int cz = 0; cz < field.ChunksAcross; cz++)
            for (int cx = 0; cx < field.ChunksAcross; cx++)
                foreach (var o in field.Chunk(cx, cz)) counts[o.Def]++;
        foreach (var id in new[] { "fern", "wildflowers-yellow", "wildflowers-white", "wildflowers-violet", "bush" })
            Assert.True(counts[lib.Objects.FindIndex(d => d.Id == id)] > 0, id);
    }
}
