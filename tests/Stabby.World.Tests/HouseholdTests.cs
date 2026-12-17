using Stabby.World;
using Xunit.Abstractions;

namespace Stabby.World.Tests;

[Trait("Area", "Towns")]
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
        var placed = new Dictionary<ulong, (float X, float Z)>();
        var homes = new HashSet<ulong>();
        var jobOf = new Dictionary<ulong, int>();
        foreach (var objects in loaded.Values)
            foreach (var o in objects)
            {
                placed[o.Id] = (o.X, o.Z);
                if (field.IsHouse(o.Def)) homes.Add(o.Id);
                int job = field.JobOf(o.Def, o.Variant);
                if (job != HouseholdJob.None) jobOf[o.Id] = job;
            }
        int peoples = TestWorlds.Objects.Peoples.Count;
        Assert.Null(ObjectField.HouseholdFault(hs, plans.Length, peoples, placed, homes, jobOf));
        Assert.Contains(hs, h => h.Owned.Count > 1);
        Assert.Contains(hs, h => h.Members.Exists(m => m.Siblings.Count > 0));
        output.WriteLine($"{plans.Length} towns, {hs.Length} households, {hs.Sum(h => h.Members.Count)} people, {hs.Sum(h => h.Owned.Count - 1)} owned besides homes, peoples {string.Join(",", hs.GroupBy(h => h.People).OrderBy(g => g.Key).Select(g => g.Key + ":" + g.Count()))}");
        var broken = new Household { Town = 0, People = 0, Home = hs[0].Home };
        broken.Owned.Add(hs[0].Home);
        broken.Members.Add(new HouseholdMember { Partner = 1 });
        broken.Members.Add(new HouseholdMember());
        var swapped = (Household[])hs.Clone();
        swapped[0] = broken;
        Assert.Contains("not mutual", ObjectField.HouseholdFault(swapped, plans.Length, peoples, placed, homes, jobOf));
        var holder = Array.FindIndex(hs, h => h.Owned.Count == 2 && hs.Count(o => o.Town == h.Town) > 1);
        Assert.True(holder >= 0);
        ulong item = hs[holder].Owned.Find(id => id != hs[holder].Home);
        float Far(Household h) { var a = placed[item]; var b = placed[h.Home]; return (a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z); }
        int far = Enumerable.Range(0, hs.Length).Where(i => i != holder && hs[i].Town == hs[holder].Town).OrderByDescending(i => Far(hs[i])).First();
        var shifted = hs.Select(h => { var c = new Household { Town = h.Town, People = h.People, Home = h.Home }; c.Owned.AddRange(h.Owned); c.Members.AddRange(h.Members); return c; }).ToArray();
        shifted[holder].Owned.Remove(item);
        shifted[far].Owned.Add(item);
        Assert.Contains("nearer household", ObjectField.HouseholdFault(shifted, plans.Length, peoples, placed, homes, jobOf));
    }
}
