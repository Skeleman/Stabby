namespace Stabby.World.Tests;

[Trait("Area", "Tools")]
public class BuildMemoryTests
{
    const long G = 1L << 30;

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
