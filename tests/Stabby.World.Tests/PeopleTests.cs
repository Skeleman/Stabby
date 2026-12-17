using System.Text.Json;
using Stabby.Content;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Towns")]
public class PeopleTests
{
    [Fact]
    public void PeoplesLoadWithEveryHabitatAndMatchTheSchema()
    {
        var peoples = TestWorlds.Objects.Peoples;
        foreach (var h in PeopleDef.Habitats) Assert.Contains(peoples, p => p.Habitat == h);
        var schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(ContentLoader.FindContentRoot(AppContext.BaseDirectory), "schemas", "peoples.schema.json")));
        Assert.Equal(ContentLoader.PeopleSchemaVersion, schema.RootElement.GetProperty("properties").GetProperty("schemaVersion").GetProperty("const").GetInt32());
        var styles = TestWorlds.Objects.Styles;
        var ids = TestWorlds.Biomes.Select(b => b.Id).ToList();
        var bad = new List<PeopleDef> { new PeopleDef { Id = "x", Habitat = PeopleDef.Surface, Family = "stone", Biomes = { ["no-such"] = 1 }, HouseholdMin = 4, HouseholdMax = 3, Elders = 2 } };
        var errors = PeopleDef.Validate(bad, ids, styles);
        Assert.Contains(errors, e => e.Contains("unknown biome"));
        Assert.Contains(errors, e => e.Contains("no town kit style"));
        Assert.Contains(errors, e => e.Contains("household size"));
        Assert.Contains(errors, e => e.Contains("household chances"));
        Assert.Contains(errors, e => e.Contains("given and family names"));
    }

    [Fact]
    public void TownsGetOneCapitalOnePrimaryPerPeopleAndMixes()
    {
        var (_, _, _, field) = TestWorlds.Get(TestWorlds.DefaultSeed);
        var plans = field.TownPlans();
        Assert.Null(ObjectField.PeopleRankFault(plans, TestWorlds.Objects.Peoples.Count));
        Assert.Single(plans, p => p.Rank == TownPlan.Capital);
        foreach (var p in plans)
        {
            Assert.True(p.People >= 0 && TestWorlds.Objects.Peoples[p.People].Habitat == PeopleDef.Surface);
            Assert.Equal(1f, p.Mix.Sum(), 3);
            if (p.Rank == TownPlan.Ordinary) Assert.Equal(1f, p.Mix[p.People]);
            else Assert.True(p.Mix[p.People] >= p.Mix.Max() - 1e-6f, $"town at {p.X:F0},{p.Z:F0} is not led by its people");
        }
    }
}
