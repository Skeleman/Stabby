using Stabby.Content;
using Stabby.World;

namespace Stabby.Cache;

enum CacheStage { Ground, Rock, Natural, Placed }

static class CacheContent
{
    internal static readonly string Root = ContentLoader.FindContentRoot(AppContext.BaseDirectory);
    internal static readonly List<BiomeDef> Biomes = ContentLoader.LoadBiomes(Root);
    internal static readonly MaterialLibrary Materials = ContentLoader.LoadMaterials(Root);
    internal static readonly ObjectLibrary Objects = ContentLoader.LoadObjects(Root, Biomes.Select(b => b.Id).ToList());
    internal static readonly CaveLibrary Caves = ContentLoader.LoadCaves(Root);

    internal static WorldConfig Config(ulong seed, int size) => new WorldConfig { Seed = seed, Size = size, CellMeters = WorldConfig.CellMetersFor(size) };
}

static class StageKeys
{
    internal static readonly string[] Unread = ["content/creatures.json", "content/sky.json", "content/schemas"];

    internal static readonly (int Version, string[] Content, object[] Externals)[] Own =
    [
        (1, ["content/biomes.json", "content/materials.json", "content/geology.json", "content/objects.json", "content/peoples.json", "content/scenarios"], [CacheContent.Biomes, CacheContent.Materials, CacheContent.Objects]),
        (1, ["content/caves.json"], [CacheContent.Caves]),
        (1, [], []),
        (1, [], []),
    ];
}
