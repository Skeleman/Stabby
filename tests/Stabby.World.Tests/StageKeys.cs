namespace Stabby.World.Tests;

static class StageKeys
{
    internal static readonly string[] Unread = ["content/creatures.json", "content/sky.json", "content/schemas"];

    internal static readonly (int Version, string[] Content, object[] Externals)[] Own =
    [
        (1, ["content/biomes.json", "content/materials.json", "content/objects.json", "content/peoples.json", "content/scenarios"], [TestWorlds.Biomes, TestWorlds.Materials, TestWorlds.Objects]),
        (1, ["content/caves.json"], [TestWorlds.Caves]),
        (1, [], []),
    ];
}
