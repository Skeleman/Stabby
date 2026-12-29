using System.Diagnostics;

namespace Stabby.World.Tests;

[Trait("Area", "Tools")]
public sealed class MainListTests : IDisposable
{
    readonly string root = Path.Combine(Path.GetTempPath(), $"main-list-{Guid.NewGuid():N}");
    readonly MainList.Job job = MainList.Of("bake", 4096, new Dictionary<string, string> { ["seed"] = "3", ["out"] = "x" });
    readonly MainList.Job bed = MainList.Of("bake", 88, new Dictionary<string, string> { ["seed"] = "3", ["town"] = "town" });
    int runs;

    string Store => Path.Combine(root, ".git", "stabby-known");
    string Daily => Path.Combine(root, ".git", "stabby-daily");

    public MainListTests()
    {
        Directory.CreateDirectory(root);
        Git(root, "init", "-q", "-b", "main");
        Put(root, "tools/Stabby.Cache/MainList.cs", "");
        Put(root, ".gitignore", "lanes/");
        Put(root, "content/materials.json", "{}");
        MainHas("a 1");
    }

    public void Dispose()
    {
        foreach (var f in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
        Directory.Delete(root, true);
    }

    static string Git(string cwd, params string[] args)
    {
        using var p = Process.Start(new ProcessStartInfo("git", ["-c", "user.name=t", "-c", "user.email=t@t", "-c", "core.autocrlf=false", .. args]) { WorkingDirectory = cwd, RedirectStandardOutput = true, RedirectStandardError = true })!;
        var text = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit();
        CpuMeter.Current?.Add(p.ExitTime - p.StartTime);
        Assert.True(p.ExitCode == 0, $"git {string.Join(" ", args)}: {text}");
        return text.Trim();
    }

    static void Put(string tree, string file, string text)
    {
        var path = Path.Combine(tree, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    void MainHas(params string[] defects)
    {
        Put(root, "src/Stabby.World/defects.txt", string.Join("\n", defects));
        Git(root, "add", "-A");
        Git(root, "commit", "-q", "--allow-empty", "-m", "main");
        Git(root, "update-ref", "refs/remotes/origin/main", "HEAD");
    }

    string Lane(string name)
    {
        var tree = Path.Combine(root, "lanes", name);
        Git(root, "worktree", "add", "-q", "-b", name, tree, "main");
        return tree;
    }

    MainList At(string tree) => new(tree, Store, _ => { }, (main, _) =>
    {
        runs++;
        At(main).Record(job, Found([.. File.ReadAllLines(Path.Combine(main, "src/Stabby.World/defects.txt")).Where(l => l != "")]));
    });

    static Dictionary<ulong, List<string>> Found(params string[] violations) => new() { [3] = [.. violations] };

    static void Same(MainList.Verdict v, string[] known, string[] fresh)
    {
        Assert.Equal(known, v.Known.GetValueOrDefault(3ul, []));
        Assert.Equal(fresh, v.Fresh.GetValueOrDefault(3ul, []));
    }

    [Fact]
    public void OnlyWhatMainHasIsKnownAndMainRunsOnce()
    {
        var lane = Lane("one");
        Same(At(lane).Judge(job, Found()), [], []);
        Assert.Equal(0, runs);
        Same(At(lane).Judge(job, Found("a 1", "b 2")), ["a 1"], ["b 2"]);
        Same(At(lane).Judge(job, Found("a 1", "a 1")), ["a 1"], ["a 1"]);
        Assert.Equal(1, runs);
    }

    [Fact]
    public void AViolationMainFixedIsNewAgain()
    {
        var old = Lane("old");
        MainHas("c 3");
        var merged = Lane("merged");
        Same(At(old).Judge(job, Found("a 1")), ["a 1"], []);
        Same(At(merged).Judge(job, Found("a 1", "c 3")), ["c 3"], ["a 1"]);
        Assert.Equal(2, runs);
    }

    [Fact]
    public void AnEditedListOrOtherContentHidesNothing()
    {
        var lane = Lane("edited");
        Same(At(lane).Judge(job, Found("a 1")), ["a 1"], []);
        var file = Assert.Single(Directory.GetFiles(Store, "bake-seed3-4096.txt", SearchOption.AllDirectories));
        File.AppendAllText(file, "b 2\n");
        Same(At(lane).Judge(job, Found("a 1", "b 2")), ["a 1"], ["b 2"]);
        Assert.Equal(2, runs);
        Put(lane, "content/materials.json", "{ }");
        Same(At(lane).Judge(job, Found("a 1")), [], ["a 1"]);
        Assert.Equal(2, runs);
    }

    [Fact]
    public void OnlyACleanTreeOfMainWritesTheList()
    {
        Same(At(Lane("lane")).Record(job, Found("b 2")), [], ["b 2"]);
        Git(root, "worktree", "add", "-q", "--detach", Daily, "main");
        Put(Daily, "src/Stabby.World/defects.txt", "b 2");
        Same(At(Daily).Record(job, Found("b 2")), [], ["b 2"]);
        Assert.False(Directory.Exists(Store));
    }

    [Fact]
    public void TheDailyFailsOnceOnANewViolationThenListsIt()
    {
        Git(root, "worktree", "add", "-q", "--detach", Daily, "main");
        Same(At(Daily).Record(job, Found("a 1")), [], ["a 1"]);
        Same(At(Daily).Record(job, Found("a 1")), ["a 1"], []);
        MainHas("a 1", "b 2");
        Git(Daily, "checkout", "-q", "--detach", "main");
        var stale = Assert.Single(At(Daily).Listed(false));
        Assert.Equal(["a 1"], stale.Violations);
        Same(At(Daily).Record(job, Found("a 1", "b 2")), ["a 1"], ["b 2"]);
        At(Daily).Record(bed, Found("a 1"));
        MainHas("b 2");
        Git(Daily, "checkout", "-q", "--detach", "main");
        Assert.Equal(["b 2"], At(Daily).Listed(true).Single(e => e.Job.Size == job.Size).Violations);
        Assert.Equal(1, runs);
        MainHas();
        Git(Daily, "checkout", "-q", "--detach", "main");
        Assert.Equal(bed.Size, Assert.Single(At(Daily).Listed(true)).Job.Size);
        Assert.Equal(2, runs);
    }
}
