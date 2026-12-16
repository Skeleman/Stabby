namespace Stabby.World.Tests;

public class BuildMemoryTests
{
    const long G = 1L << 30;

    [Fact]
    public void SoloPeaksReserveTheirPeakPlusAFifthAndOverlappedOnesNeverExceedTheFormula()
    {
        Assert.Equal(3 * G + 3 * G / 5, BuildMemory.Need(new(3 * G, 0), 2 * G));
        Assert.Equal(2 * G, BuildMemory.Need(new(9 * G, 4), 2 * G));
        Assert.Equal(256L << 20, BuildMemory.Need(new(0, 0), 2 * G));
    }

    [Fact]
    public void GrowthIsFlaggedOnlyAgainstHistoryTakenWithNoLessOverlap()
    {
        Assert.True(BuildMemory.Grew(new(G, 2), new(2 * G, 1)));
        Assert.False(BuildMemory.Grew(new(G, 0), new(2 * G, 3)));
        Assert.False(BuildMemory.Grew(new(G, 0), new(G + G / 10, 0)));
        Assert.True(BuildMemory.Better(new(G, 3), new(2 * G, 3)));
        Assert.True(BuildMemory.Better(new(3 * G, 0), new(2 * G, 5)));
        Assert.False(BuildMemory.Better(new(G, 0), new(2 * G, 5)));
    }
}
