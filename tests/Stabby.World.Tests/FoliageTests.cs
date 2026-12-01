using Stabby.World;

namespace Stabby.World.Tests;

public class FoliageTests : IClassFixture<DefaultWorldFixture>
{
    static readonly string[] Ids = { "fern", "wildflowers-yellow", "wildflowers-white", "wildflowers-violet", "bush" };

    [Fact]
    public void UndergrowthPlacesInDefaultWorld()
    {
        var field = TestWorlds.Default.Field;
        var lib = field.Library;
        var wanted = Ids.Select(id => lib.Objects.FindIndex(d => d.Id == id)).ToArray();
        var seen = new bool[lib.Objects.Count];
        int across = field.ChunksAcross;
        System.Threading.Tasks.Parallel.For(0, across * across, (c, state) =>
        {
            var p = field.ChunkWithFine(c % across, c / across);
            lock (seen)
            {
                foreach (var o in p) seen[o.Def] = true;
                if (wanted.All(d => seen[d])) state.Stop();
            }
        });
        foreach (int d in wanted) Assert.True(seen[d], lib.Objects[d].Id);
        foreach (int d in wanted.Take(4)) Assert.True(field.Fine(d), lib.Objects[d].Id);
        Assert.DoesNotContain(field.Chunk(0, 0).Concat(field.Chunk(across / 2, across / 2)), o => field.Fine(o.Def));
    }
}
