using Stabby.World;
using Xunit.Abstractions;

namespace Stabby.World.Tests;

public class HouseholdTests
{
    readonly ITestOutputHelper output;

    public HouseholdTests(ITestOutputHelper output) => this.output = output;

    [Fact]
    public void EveryTownHomeHoldsOneConsistentHousehold()
    {
        var (_, _, _, field) = TestWorlds.Get(TestWorlds.DefaultSeed);
        var plans = field.TownPlans();
        float span = field.ChunkMeters;
        int across = field.ChunksAcross;
        var chunks = new HashSet<int>();
        foreach (var p in plans)
            foreach (var m in p.Members.Concat(p.Works))
                chunks.Add(Math.Min(across - 1, (int)(m.Z / span)) * across + Math.Min(across - 1, (int)(m.X / span)));
        var loaded = TestWorlds.Chunks(field, chunks);
        var hs = field.Households();
        Assert.NotEmpty(hs);
        var present = new HashSet<ulong>();
        var homes = new HashSet<ulong>();
        foreach (var objects in loaded.Values)
            foreach (var o in objects)
            {
                present.Add(o.Id);
                if (field.IsHouse(o.Def)) homes.Add(o.Id);
            }
        int peoples = TestWorlds.Objects.Peoples.Count;
        Assert.Null(ObjectField.HouseholdFault(hs, plans.Length, peoples, present, homes));
        Assert.Contains(hs, h => h.Owned.Count > 1);
        Assert.Contains(hs, h => h.Members.Exists(m => m.Siblings.Count > 0));
        output.WriteLine($"{plans.Length} towns, {hs.Length} households, {hs.Sum(h => h.Members.Count)} people, {hs.Sum(h => h.Owned.Count - 1)} owned besides homes, peoples {string.Join(",", hs.GroupBy(h => h.People).OrderBy(g => g.Key).Select(g => g.Key + ":" + g.Count()))}");
        var broken = new Household { Town = 0, People = 0, Home = hs[0].Home };
        broken.Owned.Add(hs[0].Home);
        broken.Members.Add(new HouseholdMember { Partner = 1 });
        broken.Members.Add(new HouseholdMember());
        var swapped = (Household[])hs.Clone();
        swapped[0] = broken;
        Assert.Contains("not mutual", ObjectField.HouseholdFault(swapped, plans.Length, peoples, present, homes));
    }
}
