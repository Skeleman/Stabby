using Stabby.World;

namespace Stabby.Cache;

public static class CliArgs
{
    const string Judged = "[--record 1] [--known 0]";

    static readonly (string Command, string Usage, string[] Keys)[] Commands =
    [
        ("gen", $"--seed N [--size 512] [--out dir] [--scale 3/2/1 by size] [--sketch file] [--rain mm] [--plates 0] [--poi 1] {Judged}",
            ["seed", "size", "out", "scale", "sketch", "rain", "plates", "poi", "record", "known"]),
        ("bake", $"[--seed 1] [--size 512] [--density 1] [--out file] [--sketch file] [--rain mm] [--plates 0] [--errors 1] [--town hamlet/village/town/city: the sandbox town ground] [--degrees 0] [--streets 1: the new town layout] [--cliffs cell-m] {Judged}",
            ["seed", "size", "density", "out", "sketch", "rain", "plates", "errors", "town", "degrees", "streets", "record", "known", "cliffs"]),
        ("sweep", $"[--from 1] [--count 100] [--seeds a,b,c] [--size 256] [--rain mm] [--plates 0] [--jobs N] [--checks 0] [--groups a,b] [--low-while file] [--decoded 1] [--cache 0] [--holds file] [--violations file] [--work-baseline file] [--work-out file] [--work-sets a,b] {Judged}",
            ["from", "count", "seeds", "size", "rain", "plates", "jobs", "checks", "groups", "low-while", "decoded", "cache", "holds", "violations", "work-baseline", "work-out", "work-sets", "record", "known"]),
        ("known", "[--refresh 1]", ["refresh"]),
        ("bake-costs", $"[--seed 1] [--size 512] [--density 1] [--out file] [--sketch file] [--rain mm] [--plates 0] [--errors 1] {Judged} (a bake that also prints time, items and limit hits by part)",
            ["seed", "size", "density", "out", "sketch", "rain", "plates", "errors", "record", "known"]),
        ("compose", "[--from 1] [--count 1] [--size 256] [--jobs 2] [--rain mm] [--plates 0]", ["from", "count", "size", "jobs", "rain", "plates"]),
        ("footprint", "[--seed 3] [--sizes 512] [--size N] [--worlds seed:size,...] [--jobs N] [--top 40] [--out file] [--rows file] [--log history --label x] [--table rows,rows] [--map file] [--rain mm] [--plates 0]",
            ["seed", "sizes", "size", "worlds", "jobs", "top", "out", "rows", "log", "label", "table", "map", "rain", "plates"]),
        ("ledger", "[--seed 3] [--size 512] [--rates 1,2,4] [--maps 1] [--scale 3/2/1 by size] [--out dir] [--rain mm] [--plates 0]",
            ["seed", "size", "rates", "maps", "scale", "out", "rain", "plates"]),
        ("sections", "[--seed 16] [--sizes 512,1024,2048] [--at x,y;x,y] [--lines 3] [--out dir] [--rain mm] [--plates 0]",
            ["seed", "sizes", "at", "lines", "out", "rain", "plates"]),
        ("geology", "[--seed 3] [--size 256] [--rain mm] [--plates 0] [--map file [--wall|--mesh-view|--relief-bench|--edits-near|--steep-chunks|--find-walls|--probe|--box|--line|--walls x,z,...] [--png file] [--step m] [--relief 1] [--edits 1] [--radius m] [--fov deg] [--aim deg] [--pick x,y] [--at x,z] [--r m] [--flat x,z] [--tile m]]",
            ["aim", "at", "box", "edits", "edits-near", "find-walls", "flat", "fov", "line", "map", "mesh-view", "pick", "plates", "png", "probe", "r", "radius", "rain", "relief", "relief-bench", "seed", "size", "steep-chunks", "step", "tile", "wall", "walls"]),
        ("grid", "--map file [--fingerprint file] [--features file] [--heights prefix] [--patch name,x,z,degrees,along,across,step;...] [--out prefix]",
            ["map", "fingerprint", "features", "heights", "patch", "out"]),
        ("creatures", $"[--map file,file] [--seed 3] [--size {WorldConfig.GameSize}]", ["map", "seed", "size"]),
        ("headroom", "[--only id,id] [--jobs 2] [--spots 4] (places on flat ground that a walker reaches by its feet but not with its whole body, by object kind)", ["only", "jobs", "spots"]),
        ("wall-trial", "--dump 1 [--seed 3] [--size 4096] [--dir dir] | [--dir dir] [--at x,z,m] [--base name=file;...] [--run a1,a2,b2] [--whole 1] [--poses name=pose;...] (offline test of finer rock wall storage)",
            ["dump", "seed", "size", "rain", "plates", "dir", "at", "base", "run", "whole", "poses"]),
        ("town-map", $"[--map file] [--seed 3] [--size {WorldConfig.GameSize}] [--out dir] [--degrees 12]", ["map", "seed", "size", "out", "degrees"]),
        ("thread-trace", "--log file [--minutes 5] [--name Stabby] [--id N] (Windows only)", ["log", "minutes", "name", "id"]),
        ("scenarios", "[--scan N] [--only name] [--out dir] [--rain mm] [--plates 0]", ["scan", "only", "out", "rain", "plates"]),
    ];

    public static IEnumerable<(string Command, string[] Keys)> Table => Commands.Select(c => (c.Command, c.Keys));

    public static bool TryParse(string[] args, Action<string> print, out Dictionary<string, string> opts, out int code)
    {
        opts = [];
        code = 0;
        var rest = args.Skip(1).ToArray();
        var known = Commands.Where(c => c.Command == args.FirstOrDefault()).ToArray();
        bool help = rest.Any(a => a is "--help" or "-h" or "help" or "/?");
        for (int i = 0; i + 1 < rest.Length; i += 2) opts[rest[i].TrimStart('-')] = rest[i + 1];
        bool wrong = known.Length == 0 || rest.Length % 2 == 1 || rest.Where((_, i) => i % 2 == 0).Any(a => !a.StartsWith('-'))
            || opts.Keys.Any(k => !known[0].Keys.Contains(k));
        if (!help && !wrong) return true;
        foreach (var (c, i) in (known.Length > 0 ? known : Commands).Select((c, i) => (c, i))) print($"{(i == 0 ? "usage:" : "      ")} stabby {c.Command} {c.Usage}");
        print("--rain stops after terrain and hydrology with uniform rainfall (no climate or biomes)");
        opts = [];
        code = help ? 0 : 2;
        return false;
    }
}
