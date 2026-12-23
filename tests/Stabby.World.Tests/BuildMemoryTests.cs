namespace Stabby.World.Tests;

[Trait("Area", "Tools")]
public class BuildMemoryTests
{
    const long G = 1L << 30;

    [Fact]
    public void FootprintCountsSharedArraysOnceAndSkipsSharedRoots()
    {
        var big = new float[1000];
        var lib = new int[5000];
        Assert.Equal(24 + 4000, Footprint.Of(big));
        long pair = Footprint.Of(new object[] { big, big, lib }, lib);
        Assert.Equal(24 + 3 * 8 + 24 + 4000, pair);
    }

    [Fact]
    public void FragilePinsAreTheLateOrOnlyHits()
    {
        var (late, lone) = (new Want("late", 256, _ => true), new Want("lone", 256, _ => true));
        var found = new Dictionary<Want, ulong>(ReferenceEqualityComparer.Instance) { [late] = 50, [lone] = 3 };
        var hits = Enumerable.Range(1, 64).ToDictionary(i => (ulong)i, i => new HashSet<Want>(ReferenceEqualityComparer.Instance));
        hits[50].Add(late);
        hits[3].Add(lone);
        var all = hits.Keys.ToHashSet();
        List<string> Fragile() => TestSeeds.Fragile(found, hits, new HashSet<Want>(ReferenceEqualityComparer.Instance), all, 256, 64).ToList();
        var lines = Fragile();
        Assert.Equal(2, lines.Count);
        Assert.Contains(lines, l => l.StartsWith("FRAGILE pin lone: seed 3 is the only one", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("FRAGILE pin late: seed 50 is in the last quarter of 1-64 at 256", StringComparison.Ordinal));
        all.Remove(40);
        Assert.Single(Fragile());
        all.Add(40);
        hits[9].Add(lone);
        Assert.StartsWith("FRAGILE pin late", Assert.Single(Fragile()), StringComparison.Ordinal);
    }

    [Fact]
    public void CleanPeaksReserveTheirPeakPlusAFifth()
    {
        Assert.Equal(3 * G + 3 * G / 5, BuildMemory.Need(3 * G));
        Assert.Equal(256L << 20, BuildMemory.Need(0));
    }

    [Fact]
    public void ReserveCoversTheLargerOfCleanAndProbePeaks()
    {
        Assert.Equal(BuildMemory.Need(5 * G), BuildMemory.Pick(new BuildMemory.Entry(2 * G, 5 * G), 1));
        Assert.Equal(BuildMemory.Need(4 * G), BuildMemory.Pick(new BuildMemory.Entry(4 * G, 0), 1));
        Assert.Equal(7, BuildMemory.Pick(null, 7));
    }

    [Fact]
    public void GrowthIsFlaggedOnlyPastAFifthOverThePreviousProbe()
    {
        Assert.True(BuildMemory.Grew(G, 2 * G));
        Assert.False(BuildMemory.Grew(G, G + G / 10));
        Assert.False(BuildMemory.Grew(0, 2 * G));
    }

    [Fact]
    public void OverlappedReadingsAreDroppedAndOnlyTheProbeMovesTheTrend()
    {
        var e = BuildMemory.Update(null, G, 0, true);
        Assert.Equal(new BuildMemory.Entry(G, G), e);
        Assert.Equal(e, BuildMemory.Update(e, 5 * G, 3, false));
        e = BuildMemory.Update(e, G / 2, 0, false);
        Assert.Equal(new BuildMemory.Entry(G / 2, G), e);
        Assert.Equal(new BuildMemory.Entry(2 * G, 2 * G), BuildMemory.Update(e, 2 * G, 0, true));
    }

    [Fact]
    public void OutOfMemoryInALoadFailsInsteadOfRebuilding()
    {
        var name = $"oom-{Guid.NewGuid():N}";
        bool built = false;
        WorldCache.FailLoad = name;
        try { Assert.Throws<OutOfMemoryException>(() => TestWorlds.Cached(name, 64, () => { built = true; return null!; })); }
        finally { WorldCache.FailLoad = null; }
        Assert.False(built);
    }

    [Fact]
    public void CancelledBuildFreesItsReservationOnlyAfterItsWorkEnds()
    {
        var key = $"cancel-{Guid.NewGuid():N}";
        using var cancel = new CancellationTokenSource();
        using var seen = new ManualResetEventSlim();
        using var finish = new ManualResetEventSlim();
        Exception? thrown = null;
        var work = new Thread(() =>
        {
            try
            {
                WorldBudget.Hold(key, 1L << 20, () =>
                {
                    cancel.Cancel();
                    while (!WorldBudget.Token.IsCancellationRequested) Thread.Yield();
                    seen.Set();
                    finish.Wait();
                    WorldBudget.Step("next");
                    return 0;
                }, cancel.Token);
            }
            catch (OperationCanceledException e) { thrown = e; }
        });
        work.Start();
        Assert.True(seen.Wait(TimeSpan.FromSeconds(60)));
        Assert.Equal(1, WorldBudget.Holding(key));
        finish.Set();
        work.Join();
        Assert.Equal(0, WorldBudget.Holding(key));
        Assert.NotNull(thrown);
    }

    [Fact]
    public void Probe()
    {
        if (!BuildMemory.Probing) return;
        foreach (var size in new[] { 256, 512, 1024, 2048 })
        {
            Settle();
            TestWorlds.Fresh(TestWorlds.DefaultSeed, size);
            Settle();
            TestWorlds.PassFor(TestWorlds.DefaultSeed, size);
        }
    }

    static void Settle()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }
}
