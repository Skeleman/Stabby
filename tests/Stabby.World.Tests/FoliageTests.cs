using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Objects")]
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
        int across = field.ChunksAcross, subs = field.FineSubs;
        float sub = field.ChunkMeters / subs;
        System.Threading.Tasks.Parallel.For(0, across * across * subs * subs, () => new List<ObjectInstance>(), (i, state, p) =>
        {
            int c = i / (subs * subs), s = i % (subs * subs), cx = c % across, cz = c / across;
            field.PlaceInto(cx, cz, p, 0f, cx * field.ChunkMeters + (s % subs + 0.5f) * sub, cz * field.ChunkMeters + (s / subs + 0.5f) * sub, sub * 0.25f);
            lock (seen)
            {
                foreach (var o in p) seen[o.Def] = true;
                if (wanted.All(d => seen[d])) state.Stop();
            }
            return p;
        }, _ => { });
        foreach (int d in wanted) Assert.True(seen[d], lib.Objects[d].Id);
        foreach (int d in wanted.Take(4)) Assert.True(field.Fine(d), lib.Objects[d].Id);
        Assert.DoesNotContain(field.Chunk(0, 0).Concat(field.Chunk(across / 2, across / 2)), o => field.Fine(o.Def));
    }
}
