using Stabby.Content;
using Stabby.Game;

namespace Stabby.World.Tests;

[Trait("Area", "Tools")]
public class PoolSizeTests
{
    [Fact]
    public void EmptyPoolsTrimAtOnceAndShrunkPoolsWait()
    {
        Assert.True(PoolSize.TrimDue(150000, 0, 0, PoolSize.TrimSeconds));
        Assert.Equal(64, PoolSize.Trimmed(0));
        Assert.False(PoolSize.TrimDue(150000, 2000, 0.1f, PoolSize.TrimSeconds));
        Assert.True(PoolSize.TrimDue(150000, 2000, PoolSize.TrimSeconds, PoolSize.TrimSeconds));
        Assert.Equal(3000, PoolSize.Trimmed(2000));
    }

    [Fact]
    public void OnlyAScreenArgumentKeepsTheWindowItAskedFor()
    {
        Assert.True(ScreenArgs.Given("Stabby.exe -screen-width 1280".Split(' ')));
        Assert.True(ScreenArgs.Given("Stabby.exe -Screen-Fullscreen 0".Split(' ')));
        Assert.False(ScreenArgs.Given("Stabby.exe -stabby-quality high -logFile a-screen-b".Split(' ')));
    }

    [Fact]
    public void BenchFilesReadTheirViewsAndNameTheirMistakes()
    {
        var f = BenchFile.Parse(File.ReadAllText(Path.Combine(ContentLoader.FindContentRoot(AppContext.BaseDirectory), "..", "docs", "perf", "bench-views.json")), "bench");
        Assert.Equal((300, 2, 5), (f.Frames, f.Repeats, f.Views.Count));
        var one = BenchFile.Parse("""{"views":[{"name":"a","walk":[1,2],"heading":60,"off":["water"],"keywords":["STABBY_TRIAL_A"]},{"name":"b","eye":[1,2,3],"lookAt":[4,5,6],"hour":21,"moon":0}]}""", "bench");
        Assert.Equal((1, 60f, BenchView.WalkEyeM, 12f, "water", "STABBY_TRIAL_A"), (one.Repeats, one.Views[0].Heading, one.Views[0].Up, one.Views[0].Hour, one.Views[0].Off[0], one.Views[0].Keywords[0]));
        Assert.Equal((21f, 0f, 6f), (one.Views[1].Hour, one.Views[1].Moon, one.Views[1].LookAt[2]));
        foreach (string bad in new[]
        {
            """{"views":[]}""", """{"views":[{"name":"a"}]}""", """{"views":[{"name":"a","walk":[1,2],"eye":[1,2,3],"lookAt":[4,5,6]}]}""", """{"views":[{"name":"a","walk":[1,2],"hight":3}]}""",
            """{"views":[{"name":"a","walk":[1,2]},{"name":"a","walk":[1,2]}]}""", """{"frames":0,"views":[{"name":"a","walk":[1,2]}]}"""
        }) Assert.Contains("bench", Assert.Throws<InvalidDataException>(() => BenchFile.Parse(bad, "bench")).Message);
        var build = BenchBuild.Parse(new BenchBuild { Commit = "abc+", Trials = { "STABBY_TRIAL_A" } }.ToString(), "build");
        Assert.Equal(("abc+", "STABBY_TRIAL_A"), (build.Commit, Assert.Single(build.Trials)));
    }

    [Fact]
    public void TrimmedPoolsDoNotTrimAgainUntilTheyShrinkFurther()
    {
        for (int need = 0; need < 100000; need += 997)
        {
            int held = PoolSize.Trimmed(need);
            Assert.True(held >= need);
            Assert.False(PoolSize.Oversized(held, need));
            Assert.False(PoolSize.Oversized(held, held / 2));
        }
    }
}
