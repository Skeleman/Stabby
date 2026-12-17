using Stabby.World;
using Xunit.Abstractions;

namespace Stabby.World.Tests;

[Trait("Area", "Towns")]
public class HouseholdNameTests
{
    readonly ITestOutputHelper output;

    public HouseholdNameTests(ITestOutputHelper output) => this.output = output;

    [Fact]
    public void HouseholdsCarryCultureNamesAndOwnedJobs()
    {
        var (_, _, _, field) = TestWorlds.Get(TestWorlds.DefaultSeed);
        var plans = field.TownPlans();
        var hs = field.Households();
        var peoples = TestWorlds.Objects.Peoples;
        var jobOf = new Dictionary<ulong, int>();
        float span = field.ChunkMeters;
        int across = field.ChunksAcross;
        var chunks = new HashSet<int>();
        foreach (var p in plans)
            foreach (var m in p.Members.Concat(p.Works))
                chunks.Add(Math.Min(across - 1, (int)(m.Z / span)) * across + Math.Min(across - 1, (int)(m.X / span)));
        foreach (int c in chunks)
            foreach (var o in field.Chunk(c % across, c / across))
            {
                int job = field.JobOf(o.Def, o.Variant);
                if (job != HouseholdJob.None) jobOf[o.Id] = job;
            }
        Assert.Null(ObjectField.NameJobFault(hs, peoples, jobOf));
        Assert.Contains(hs, h => h.Members.Exists(m => m.Job != HouseholdJob.Labourer && m.Job != HouseholdJob.None && m.Job != HouseholdJob.Farmer));
        int idle = 0, works = 0;
        foreach (var h in hs)
        {
            var kinds = new HashSet<int>();
            foreach (var id in h.Owned) if (jobOf.TryGetValue(id, out int j)) kinds.Add(j);
            works += kinds.Count;
            idle += Math.Max(0, kinds.Count - h.Members.Count(m => m.Age != HouseholdMember.Child));
        }
        output.WriteLine($"{hs.Length} households, {works} owned job kinds, {idle} beyond workers, jobs {string.Join(",", hs.SelectMany(h => h.Members).GroupBy(m => m.Job).OrderBy(g => g.Key).Select(g => HouseholdJob.Names[g.Key] + ":" + g.Count()))}");
        foreach (var g in hs.GroupBy(h => h.People).OrderBy(g => g.Key))
        {
            var h = g.First();
            var d = peoples[h.People];
            output.WriteLine(d.Id + ": " + string.Join("; ", h.Members.Select(m => $"{d.GivenNames[m.Given]} {d.FamilyNames[m.Family]} ({m.Age}, {HouseholdJob.Names[m.Job]})")));
        }
        var broken = new Household { People = 0, Family = 0, Home = hs[0].Home };
        broken.Members.Add(new HouseholdMember { Given = 0, Family = 0, Job = HouseholdJob.None });
        Assert.Contains("without a job", ObjectField.NameJobFault(new[] { broken }, peoples, jobOf));
    }
}
