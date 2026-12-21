using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Terrain")]
public class OutputPinTests : IClassFixture<DefaultWorldFixture>
{
    [Fact]
    public void DefaultWorldMatchesPinnedFingerprint()
    {
        var pin = TestSeeds.PinnedOutput() ?? throw new PreconditionUnmet($"seed-pins.txt has no output pin for generator {WorldConfig.GeneratorVersion}; run tools/scripts/pins.sh (check.sh runs it when seed-pins.txt is stale)");
        Assert.Equal((TestWorlds.DefaultSize, TestWorlds.DefaultSeed), (pin.Size, pin.Seed));
        var now = TestWorlds.Default.W.OutputFingerprint();
        Assert.True(pin.Hash == now,
            $"default world (seed {pin.Seed} at {pin.Size}) output changed under generator {WorldConfig.GeneratorVersion} without a version bump (rule 6): pinned {pin.Hash:x16}, now {now:x16}. " +
            "If the change is intended, bump WorldConfig.GeneratorVersion (tools/scripts/next-ids.sh gives the number) and run tools/scripts/pins.sh, which pins the new output with the seed pins. " +
            "If it is not intended, find the change that moved generation output. Never edit the output line by hand.");
    }
}
