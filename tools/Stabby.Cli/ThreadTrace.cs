using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Stabby.Cli;

static class ThreadTrace
{
    const double LongS = 0.5, StarvedS = 0.2, ShownS = 0.05, RenameS = 0.5, EarlyS = 10;
    const int EveryMs = 100, Boost = 15, MaxLines = 40, MaxNames = 4;
    const int AllProcesses = 5, BufferTooSmall = unchecked((int)0xC0000004), ProcessBytes = 256, ThreadBytes = 80, QueryLimited = 0x0800;
    const string NoCore = "ready without a core", Suspended = "suspended", Worker = "work ";
    static readonly Regex HitchLine = new(@"Hitch (\d+) ms at frame (\d+), t ([\d.,]+) s.*, gc (\d+),.* (\w+)\s*$");

    [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int what, [Out] byte[] into, int size, out int need);
    [DllImport("kernel32.dll")] static extern IntPtr OpenThread(uint access, bool inherit, uint id);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr memory);
    [DllImport("kernelbase.dll")] static extern int GetThreadDescription(IntPtr thread, out IntPtr text);

    readonly record struct Row(uint Id, long Made, string State, uint Switches, int Priority, int Base);
    readonly record struct Sample(double At, string Main, bool Stopped, string[] Boosted);
    readonly record struct Wait((uint, long) Thread, string Name, int Base, uint Switches, double From, double To);
    readonly record struct Frame(double Read, double T, double S, string Text);

    public static int Run(string log, string name, int id, double minutes)
    {
        var clock = Stopwatch.StartNew();
        double Now() => clock.Elapsed.TotalSeconds;
        var since = DateTime.Now.AddSeconds(-EarlyS);
        var lines = new Lines(log, since);
        while (id == 0 && Now() < 60 * minutes)
            if ((id = Started(name, since)) == 0) Thread.Sleep(EveryMs);
        if (id == 0)
        {
            Console.WriteLine($"thread-trace: no process named {name} started; start the game after the trace");
            return 1;
        }
        var buffer = new byte[4 << 20];
        var names = new Dictionary<(uint, long), (string Name, double At)>();
        var ready = new Dictionary<uint, Wait>();
        var samples = new List<Sample>();
        var waits = new List<Wait>();
        var frames = new List<Frame>();
        var workers = new HashSet<string>();
        double born = 0;
        void End(Wait w) { if (w.To - w.From >= StarvedS) waits.Add(w); }
        void Hitches()
        {
            var added = lines.New();
            if (lines.Restarted) frames.Clear();
            foreach (var m in added.Select(l => HitchLine.Match(l)).Where(m => m.Success))
            {
                double s = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) / 1000, t = double.Parse(m.Groups[3].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
                if (s >= LongS) frames.Add(new(Now(), t, s, $"frame {m.Groups[2]}, t {S(t)}, {m.Groups[1]} ms, gc {m.Groups[4]}, {m.Groups[5]}"));
            }
        }
        while (Now() < 60 * minutes && Threads(ref buffer, id) is { } rows)
        {
            double at = Now();
            var main = rows.MinBy(r => r.Made);
            if (samples.Count == 0) born = at - (DateTime.UtcNow - DateTime.FromFileTimeUtc(main.Made)).TotalSeconds;
            var boosted = new List<string>();
            bool stopped = main.State == Suspended;
            foreach (var r in rows)
            {
                if (!names.TryGetValue((r.Id, r.Made), out var known) || known.Name == "" && at - known.At > RenameS) names[(r.Id, r.Made)] = known = (Name(r.Id), at);
                if (known.Name.StartsWith(Worker, StringComparison.Ordinal))
                {
                    workers.Add(known.Name);
                    stopped |= r.State == Suspended;
                    if (r.Priority >= Boost && r.Base < Boost) boosted.Add(known.Name);
                }
                if (r.Id == main.Id) continue;
                bool open = ready.Remove(r.Id, out var w);
                if (open && w.Switches == r.Switches) w = w with { To = at };
                else
                {
                    if (open) End(w);
                    w = new((r.Id, r.Made), "", r.Base, r.Switches, at, at);
                }
                if (r.State == NoCore) ready[r.Id] = w;
                else End(w);
            }
            samples.Add(new(at, main.State, stopped, boosted.ToArray()));
            Hitches();
            Thread.Sleep(EveryMs);
        }
        Hitches();
        foreach (var w in ready.Values) End(w);
        if (samples.Count < 2 || !lines.Any)
        {
            Console.WriteLine(samples.Count < 2 ? "thread-trace: the game ended before two samples" : "thread-trace: the game wrote nothing to the log file given with --log");
            return 1;
        }
        var named = waits.ConvertAll(w => w with { Name = names[w.Thread].Name is { Length: > 0 } known ? known : $"unnamed (priority {w.Base})" });
        foreach (var l in Report(samples, named, frames, workers.Count, born)) Console.WriteLine(l);
        return 0;
    }

    static int Started(string name, DateTime since)
    {
        foreach (var p in Process.GetProcessesByName(name))
            try { if (p.StartTime > since) return p.Id; }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception) { }
        return 0;
    }

    static IEnumerable<string> Report(List<Sample> samples, List<Wait> waits, List<Frame> frames, int workers, double born)
    {
        double shift = frames.Count == 0 ? 0 : frames.Min(f => f.Read - f.T), first = samples[0].At, last = samples[^1].At;
        double gap = samples.Zip(samples.Skip(1), (a, b) => b.At - a.At).Max();
        yield return $"thread-trace: {samples.Count} samples over {S(last - first)}, longest gap {S(gap)}; {workers} work threads; {frames.Count} frames of {S(LongS)} or more{(frames.Count > 0 ? $"; the log's clock starts {S(shift - born)} after the process" : "")}";
        yield return "whole run: " + Within(samples, waits, workers, first, last);
        var shown = frames.OrderByDescending(f => f.S).Take(MaxLines - 3).OrderBy(f => f.T).ToList();
        foreach (var f in shown) yield return $"{f.Text}: {Within(samples, waits, workers, f.T + shift - f.S, f.T + shift)}";
        if (shown.Count < frames.Count) yield return $"{frames.Count - shown.Count} shorter frames left out";
    }

    static string Within(List<Sample> samples, List<Wait> waits, int workers, double from, double to)
    {
        double Part(double a, double b) => Math.Min(b, to) - Math.Max(a, from);
        double stopped = 0;
        var main = new Dictionary<string, double>();
        var boosted = new SortedSet<string>();
        for (int i = 0; i + 1 < samples.Count; i++)
        {
            var s = samples[i];
            double part = Part(s.At, samples[i + 1].At);
            if (part <= 0) continue;
            main[s.Main] = main.GetValueOrDefault(s.Main) + part;
            if (s.Stopped) stopped += part;
            boosted.UnionWith(s.Boosted);
        }
        var held = waits.GroupBy(w => w.Name).Select(g => (Name: g.Key, S: g.Max(w => Part(w.From, w.To)))).Where(w => w.S >= StarvedS).OrderByDescending(w => w.S).ToLookup(w => w.Name.StartsWith(Worker, StringComparison.Ordinal));
        var others = held[false].Take(MaxNames).Select(w => $"{w.Name} {S(w.S)}");
        return $"main {string.Join(", ", main.Where(m => m.Value >= ShownS).OrderByDescending(m => m.Value).Select(m => $"{m.Key} {S(m.Value)}"))}; threads stopped by the collector {S(stopped)}; "
            + $"without a core for {S(StarvedS)} or longer: {held[true].Count()} of {workers} work threads{string.Concat(held[true].Select((w, i) => (i == 0 ? " (" : ", ") + S(w.S)))}{(held[true].Any() ? ")" : "")}{string.Concat(others.Select(o => ", " + o))}; "
            + $"priority {Boost} seen on {(boosted.Count == 0 ? "none" : string.Join(", ", boosted))}";
    }

    static string S(double seconds) => seconds.ToString("0.0#", CultureInfo.InvariantCulture) + " s";

    static List<Row>? Threads(ref byte[] all, int process)
    {
        int result, p = 0;
        while ((result = NtQuerySystemInformation(AllProcesses, all, all.Length, out int need)) == BufferTooSmall) all = new byte[need + (1 << 20)];
        if (result != 0) throw new InvalidOperationException($"thread query failed: {result:x}");
        for (int next; BitConverter.ToInt64(all, p + 80) != process; p += next)
            if ((next = BitConverter.ToInt32(all, p)) == 0) return null;
        var rows = new List<Row>();
        for (int q = p + ProcessBytes, end = q + ThreadBytes * BitConverter.ToInt32(all, p + 4); q < end; q += ThreadBytes)
            rows.Add(new((uint)BitConverter.ToInt64(all, q + 48), BitConverter.ToInt64(all, q + 16), State(BitConverter.ToInt32(all, q + 68), BitConverter.ToInt32(all, q + 72)),
                BitConverter.ToUInt32(all, q + 64), BitConverter.ToInt32(all, q + 56), BitConverter.ToInt32(all, q + 60)));
        return rows;
    }

    static string State(int state, int reason) => state switch
    {
        1 or 3 or 7 => NoCore,
        2 => "running",
        5 => reason switch
        {
            5 or 12 => Suspended,
            21 or 28 or 37 => "lock",
            0 or 7 or 26 or 27 or 29 or 34 or 35 or 36 => "kernel",
            6 or 13 => "handle",
            4 or 11 => "sleep",
            15 => "queue",
            2 or 9 => "page read",
            _ => $"wait {reason}",
        },
        _ => $"state {state}",
    };

    static string Name(uint id)
    {
        var thread = OpenThread(QueryLimited, false, id);
        if (thread == IntPtr.Zero) return "";
        try
        {
            if (GetThreadDescription(thread, out var text) < 0) return "";
            var name = Marshal.PtrToStringUni(text) ?? "";
            LocalFree(text);
            return name;
        }
        finally { CloseHandle(thread); }
    }

    sealed class Lines(string path, DateTime since)
    {
        long at = File.Exists(path) && File.GetLastWriteTime(path) < since ? new FileInfo(path).Length : 0;
        string rest = "";

        public bool Any { get; private set; }

        public bool Restarted { get; private set; }

        public string[] New()
        {
            Restarted = false;
            try
            {
                if (!File.Exists(path)) return [];
                using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (Restarted = s.Length < at) (at, rest) = (0, "");
                if (s.Length == at) return [];
                s.Position = at;
                var bytes = new byte[s.Length - at];
                s.ReadExactly(bytes);
                at += bytes.Length;
                Any = true;
                var lines = (rest + Encoding.UTF8.GetString(bytes)).Split('\n');
                rest = lines[^1];
                return lines[..^1];
            }
            catch (IOException) { return []; }
        }
    }
}
