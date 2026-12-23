using Stabby.Content;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Mesh")]
[Trait("Area", "Caves")]
[Trait("Area", "Rock")]
public class FineGridTests
{
    static readonly string Root = ContentLoader.FindContentRoot(AppContext.BaseDirectory);
    static readonly List<BiomeDef> Biomes = ContentLoader.LoadBiomes(Root);
    static readonly MaterialLibrary Materials = ContentLoader.LoadMaterials(Root);
    static readonly ObjectLibrary Objects = ContentLoader.LoadObjects(Root, Biomes.Select(b => b.Id).ToList());
    static readonly CaveLibrary Caves = ContentLoader.LoadCaves(ContentLoader.FindContentRoot(AppContext.BaseDirectory));

    [Fact]
    [Trait("Tier", "T3")]
    public void FourKCellsPlaceFeaturesOnTheGrid()
    {
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(1, 3, s =>
        {
            var c = new WorldConfig { Seed = (ulong)s, Size = 256, CellMeters = WorldConfig.CellMetersFor(4096) };
            try
            {
                foreach (var v in WorldChecks.Run(TestWorlds.Cached($"fine4k-{s}-256", c.Size, () => WorldBudget.Generate(c, Biomes, Materials, null, null, Objects, Caves))))
                    if (v.StartsWith("feature edit", StringComparison.Ordinal)) failures.Add($"seed {s}: {v}");
            }
            catch (Exception x) { failures.Add($"seed {s}: {x.GetType().Name} {x.StackTrace?.Split('\n')[0]}"); }
        });
        Assert.True(failures.IsEmpty, string.Join("\n", failures.OrderBy(f => f)));
    }

    [Theory]
    [InlineData(2048)]
    [InlineData(4096)]
    public void TheWidestButteFitsAFeatureTile(int size)
    {
        float cm = WorldConfig.CellMetersFor(size), apron = Landforms.ButteApron * Landforms.ButteMaxSlope * Landforms.ButteMaxRise;
        var w = Sandbox.Flat(cells: (int)(720f / cm), cellMeters: cm).W;
        var anywhere = Enumerable.Repeat(true, w.BiomeIds.Length).ToArray();
        int site = Landforms.ButteSite(w, RockMass.Of(w), anywhere, 0, 0, Landforms.ButteReach(Landforms.ButteMaxCap, apron), Landforms.ButteFoot(Landforms.ButteMaxCap, apron), Landforms.ButteMaxRise);
        Assert.True(site >= 0, $"no room for the widest butte on flat dry ground at {cm} m cells");
    }
}
