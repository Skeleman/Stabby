using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Stabby.Content;
using Stabby.World;

namespace Stabby.Cache;

public sealed class MainList(string repo, string store, Action<string> say, Action<string, string[]> runMain)
{
    public sealed record Job(string Command, int Size, string[] Options);
    public sealed record Verdict(string Commit, string Note, Dictionary<ulong, List<string>> Known, Dictionary<ulong, List<string>> Fresh);
    public sealed record Entry(Job Job, ulong Seed, string Commit, DateTime Time, string[] Violations);

    const string Format = "main-list 1", Source = "tools/Stabby.Cache/MainList.cs";
    static readonly string[] WorldPaths = ["src/Stabby.World", "src/Stabby.Content", "content", "tools/Stabby.Cli", "tools/Stabby.Cache", "Directory.Build.props", "Directory.Build.targets", "global.json"];
    static readonly string[] ContentFiles = [.. GroundBake.KeyFiles.Append("creatures.json").Select(f => "content/" + f)];
    static readonly HashSet<string> SameWorld = ["seed", "seeds", "from", "count", "size", "out", "scale", "poi", "errors", "jobs", "checks", "groups", "cache", "low-while", "work-baseline", "work-out", "work-sets", "violations", "record", "known"];
    static readonly TimeSpan RunLimit = TimeSpan.FromMinutes(20), KeepOld = TimeSpan.FromDays(14);

    public static MainList Here(Action<string> say)
    {
        var repo = Path.GetDirectoryName(ContentLoader.FindContentRoot(AppContext.BaseDirectory))!;
        var store = Path.Combine(WorldCache.CommonGitDir() ?? Path.Combine(repo, "out"), "stabby-known");
        return new MainList(repo, store, say, (tree, args) =>
        {
            var log = Path.Combine(store, "run.log");
            File.WriteAllText(log, "");
            if (Exec("dotnet", tree, log, ["build", "tools/Stabby.Cli", "-c", "Release", "-v", "q", "-nologo", "-nodeReuse:false", "-p:UseSharedCompilation=false"]).Code == 0)
                Exec("dotnet", tree, log, ["run", "--project", "tools/Stabby.Cli", "-c", "Release", "--no-build", "--", .. args]);
        });
    }

    public static Job Of(string command, int size, IReadOnlyDictionary<string, string> options) => new(command, size, [.. options.Where(o => !SameWorld.Contains(o.Key)).OrderBy(o => o.Key, StringComparer.Ordinal).SelectMany(o => new[] { "--" + o.Key, o.Key == "sketch" ? Path.GetFullPath(o.Value) : o.Value })]);

    public Verdict Judge(Job job, IReadOnlyDictionary<ulong, List<string>> found)
    {
        var hit = found.Where(f => f.Value.Count > 0).Select(f => f.Key).Order().ToList();
        if (hit.Count == 0) return new("", "", [], []);
        if (Git("merge-base", "HEAD", "origin/main") is not { } at) return AllNew(found, "main's list is not available: no origin/main here");
        if (Git(["diff", "--quiet", at, "--", .. ContentFiles]) == null) return AllNew(found, "main's list does not apply: content differs from main");
        var missing = hit.Where(s => Read(PathOf(at, job, s)) == null).ToList();
        var note = missing.Count > 0 ? Produce(at, job, missing) : "";
        return Split(found, at, note, s => Read(PathOf(at, job, s)));
    }

    public Verdict Record(Job job, IReadOnlyDictionary<ulong, List<string>> found)
    {
        if (!Path.GetFullPath(repo).StartsWith(Path.GetFullPath(Path.GetDirectoryName(store)!) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || Git("rev-parse", "HEAD") is not { } at || Git("merge-base", "--is-ancestor", at, "origin/main") == null || Git(["status", "--porcelain", "--", .. WorldPaths]) != "")
            return AllNew(found, "nothing recorded: only a clean checkout of main under the git directory writes main's list");
        var before = found.Keys.ToDictionary(s => s, s => Read(PathOf(at, job, s)) ?? Entries().Where(e => Same(e.Job, job) && e.Seed == s && Git("merge-base", "--is-ancestor", e.Commit, at) != null).MaxBy(e => e.Time));
        foreach (var (seed, list) in found) Write(PathOf(at, job, seed), new(job, seed, at, DateTime.UtcNow, [.. list.Select(OneLine)]));
        return Split(found, at, "", s => before[s]);
    }

    public List<Entry> Listed(bool refresh)
    {
        var at = Git("merge-base", "HEAD", "origin/main");
        if (refresh && at != null)
            foreach (var g in Newest().Where(e => (e.Violations.Length > 0 && Swept(e.Job) || Trended(e.Job)) && !File.Exists(PathOf(at, e.Job, e.Seed)) && (Sketch(e.Job) is not { } f || File.Exists(f))).GroupBy(e => JsonSerializer.Serialize(e.Job)).ToList())
                if (Produce(at, g.First().Job, [.. g.Select(e => e.Seed)]) is { Length: > 0 } note) say(note);
        return [.. Newest().Where(e => e.Violations.Length > 0).OrderBy(e => e.Job.Command, StringComparer.Ordinal).ThenBy(e => e.Job.Size).ThenBy(e => e.Seed)];
    }

    static bool Swept(Job job) => job.Command == "sweep" && job.Options.Length == 0;

    static bool Trended(Job job) => job.Command == "bake" && job.Size >= WorldConfig.GameSize && job.Options.Length == 0;

    IEnumerable<Entry> Newest() => Entries().GroupBy(e => (JsonSerializer.Serialize(e.Job), e.Seed)).Select(g => g.MaxBy(e => e.Time)!);

    string Produce(string at, Job job, List<ulong> seeds)
    {
        if (Git("cat-file", "-e", $"{at}:{Source}") == null) return $"main's list is not available: main {at[..8]} cannot write one yet";
        Directory.CreateDirectory(store);
        using var gate = Lock();
        if (gate == null) return $"main's list is not available: another job has held main's tree for {RunLimit.TotalMinutes:F0} min";
        seeds = [.. seeds.Where(s => Read(PathOf(at, job, s)) == null)];
        if (seeds.Count == 0) return "";
        say($"main's list lacks {job.Command} size {job.Size} seed {string.Join(",", seeds)}: running main {at[..8]} once");
        string tree = Path.Combine(store, "tree"), made = Path.Combine(store, "out");
        if ((Directory.Exists(tree) ? Exec("git", tree, null, ["checkout", "-q", "-f", "--detach", at]) : Exec("git", repo, null, ["worktree", "add", "-q", "--detach", tree, at])).Code != 0) return "main's list is not available: main's tree could not be checked out";
        foreach (var part in job.Command == "sweep" ? [string.Join(",", seeds)] : seeds.Select(s => s.ToString(CultureInfo.InvariantCulture)))
            runMain(tree, [job.Command, job.Command == "sweep" ? "--seeds" : "--seed", part, "--size", job.Size.ToString(CultureInfo.InvariantCulture), .. job.Options, .. job.Command == "sweep" ? Array.Empty<string>() : ["--out", Path.Combine(made, job.Command == "bake" ? "main.stabbymap" : "main")], "--record", "1"]);
        if (Directory.Exists(made)) Directory.Delete(made, true);
        return seeds.All(s => Read(PathOf(at, job, s)) != null) ? "" : $"main's list is not available: the run of main {at[..8]} wrote none (stabby-known/run.log in the git directory)";
    }

    public static Verdict AllNew(IReadOnlyDictionary<ulong, List<string>> found, string note) => Split(found, "", note, _ => null);

    static Verdict Split(IReadOnlyDictionary<ulong, List<string>> found, string at, string note, Func<ulong, Entry?> main)
    {
        var v = new Verdict(at, note, [], []);
        foreach (var (seed, list) in found)
        {
            var left = (main(seed)?.Violations ?? []).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
            foreach (var text in list)
            {
                bool known = left.TryGetValue(OneLine(text), out int n) && n > 0;
                if (known) left[OneLine(text)] = n - 1;
                var side = known ? v.Known : v.Fresh;
                if (!side.TryGetValue(seed, out var to)) side[seed] = to = [];
                to.Add(text);
            }
        }
        return v;
    }

    static string? Sketch(Job job) => Array.IndexOf(job.Options, "--sketch") is >= 0 and var i ? job.Options[i + 1] : null;

    static string OneLine(string s) => s.ReplaceLineEndings(" ");

    static bool Same(Job a, Job b) => JsonSerializer.Serialize(a) == JsonSerializer.Serialize(b);

    string PathOf(string commit, Job job, ulong seed)
    {
        var options = string.Join("\n", job.Options);
        if (Sketch(job) is { } f && File.Exists(f)) options = options.Replace(f, Hash(File.ReadAllText(f).ReplaceLineEndings("\n")));
        return Path.Combine(store, Hash(Git(["ls-tree", commit, "--", .. WorldPaths]) ?? "")[..12], string.Create(CultureInfo.InvariantCulture, $"{job.Command}-seed{seed}-{job.Size}{(options == "" ? "" : "-" + Hash(options)[..8])}.txt"));
    }

    IEnumerable<Entry> Entries() => Directory.Exists(store) ? Directory.EnumerateDirectories(store).Where(d => Path.GetFileName(d) is not ("tree" or "out")).SelectMany(d => Directory.EnumerateFiles(d, "*.txt")).Select(Read).OfType<Entry>() : [];

    static Entry? Read(string path)
    {
        try
        {
            var lines = File.ReadAllLines(path);
            if (lines.Length < 6 || lines[0] != Format || lines[1] != Hash(string.Join("\n", lines[2..]))) return null;
            var (job, seed) = (JsonSerializer.Deserialize<Job>(lines[4])!, ulong.Parse(lines[5], CultureInfo.InvariantCulture));
            return new(job, seed, lines[2], DateTime.Parse(lines[3], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind), lines[6..]);
        }
        catch (Exception e) when (e is IOException or JsonException or FormatException) { return null; }
    }

    void Write(string path, Entry e)
    {
        string[] body = [e.Commit, e.Time.ToString("O", CultureInfo.InvariantCulture), JsonSerializer.Serialize(e.Job), e.Seed.ToString(CultureInfo.InvariantCulture), .. e.Violations];
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = $"{path}.{Environment.ProcessId}.tmp";
        File.WriteAllText(temp, string.Join("\n", [Format, Hash(string.Join("\n", body)), .. body]) + "\n");
        for (int k = 0; ; k++)
            try { File.Move(temp, path, true); break; }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException && k < 20) { Thread.Sleep(100); }
        foreach (var d in Directory.EnumerateDirectories(store))
            if (new FileInfo(Path.Combine(d, Path.GetFileName(path))) is { Exists: true } old && DateTime.UtcNow - old.LastWriteTimeUtc > KeepOld) old.Delete();
    }

    static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();

    FileStream? Lock()
    {
        for (var sw = Stopwatch.StartNew(); sw.Elapsed < RunLimit; Thread.Sleep(500))
            try { return new FileStream(Path.Combine(store, "lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) { }
        return null;
    }

    string? Git(params string[] args) => Exec("git", repo, null, args) is (0, var text) ? text.Trim() : null;

    static (int Code, string Text) Exec(string exe, string cwd, string? log, string[] args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exe, args) { WorkingDirectory = cwd, RedirectStandardOutput = true, RedirectStandardError = true })!;
            string? text = null, errors = null;
            var readers = new[] { new Thread(() => text = ReadAll(p.StandardOutput)) { IsBackground = true }, new Thread(() => errors = ReadAll(p.StandardError)) { IsBackground = true } };
            foreach (var r in readers) r.Start();
            if (!p.WaitForExit(RunLimit)) p.Kill(true);
            p.WaitForExit();
            foreach (var r in readers) r.Join(TimeSpan.FromSeconds(30));
            if (text == null || errors == null) return (-1, "");
            if (log != null) File.AppendAllText(log, text + errors);
            return (p.ExitCode, text);
        }
        catch (System.ComponentModel.Win32Exception) { return (-1, ""); }
    }

    static string? ReadAll(StreamReader from)
    {
        try { return from.ReadToEnd(); }
        catch (Exception e) when (e is IOException or ObjectDisposedException) { return null; }
    }
}
