using Stabby.Content;
using Stabby.World;

namespace Stabby.Cli;

static class RoadTiltTable
{
    static readonly string[] Kinds = ["trail", "country road", "town lane", "square", "yard", "garden path"];
    static readonly float[] Limits = [0.03f, 0.05f, 0.06f, 0.1f];

    public static int Run(string map, ulong seed, int size, int worst, bool place, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, ObjectLibrary objects, CaveLibrary caves, Action<string> say)
    {
        GeneratedWorld w;
        FeatureEdit[] edits;
        ObjectField field;
        ObjectField? builder = null;
        if (map != "" && !place)
        {
            w = WorldFile.Read(File.ReadAllBytes(map), biomes, materials).ReadyToPlace(objects, caves);
            var g = w.Bake?.Ground ?? throw new InvalidOperationException(map + " holds no baked ground");
            edits = g.Edits;
            field = new ObjectField(w, new TerrainDetail(w, g.Detail), edits, objects, g.Discoveries).Adopt(g.Field);
        }
        else
        {
            if (map == "")
            {
                var made = WorldGenerator.Generate(new WorldConfig { Seed = seed, Size = size, CellMeters = WorldConfig.GameCellMeters }, biomes, materials, null, null, objects, caves);
                w = WorldFile.Read(WorldFile.Write(made), biomes, materials).ReadyToPlace(objects, caves);
            }
            else w = WorldFile.Read(File.ReadAllBytes(map), biomes, materials).ReadyToPlace(objects, caves);
            var detail = new TerrainDetail(w);
            edits = Features.Place(w, detail, out _, out var sites, out _, out builder);
            field = new ObjectField(w, detail, edits, objects, sites);
        }
        Print(w, edits, field, builder ?? field, worst, say);
        return 0;
    }

    static int KindOf(in RoadSegment s) => s.Kind == RoadSegment.Yard ? 4 : s.Kind == RoadSegment.Path ? 5 : ObjectField.IsSquare(s) ? 3 : s.Kind == RoadSegment.Lane ? 2 : ObjectField.IsTrail(s) ? 0 : 1;

    static void Print(GeneratedWorld w, FeatureEdit[] edits, ObjectField field, ObjectField builder, int worst, Action<string> say)
    {
        var segs = field.Roads();
        var grid = new EditGrid(edits, w.Config.Size * w.Config.CellMeters);
        var tilts = WorldChecks.RoadTilts(grid, field).SelectMany(t => t).ToArray();
        say($"seed {w.Config.Seed} size {w.Config.Size} generator {WorldConfig.GeneratorVersion}: {segs.Length} road pieces, {edits.Length} ground edits, {edits.Count(e => e.PadRoad)} of them road beds, {edits.Count(e => e.Shape == FeatureEdit.Pad && !e.PadRoad && !e.Tread)} plots, {field.EdgeWalls.Count} wall pieces");
        say("| class | km | > 3 % | > 5 % | > 6 % | > 10 % | limit | over limit | natural over limit |");
        say("|---|---|---|---|---|---|---|---|---|");
        for (int c = 0; c < Kinds.Length; c++)
        {
            var own = tilts.Where(t => KindOf(segs[t.Seg]) == c).ToArray();
            float all = own.Sum(t => t.Span);
            if (all <= 0) continue;
            string Share(Func<RoadTilt, bool> over) => $"{100 * own.Where(over).Sum(t => t.Span) / all:F1} %";
            float most = ObjectField.TiltMost(segs[own[0].Seg]);
            say($"| {Kinds[c]} | {all / 1000:F1} | {string.Join(" | ", Limits.Select(l => Share(t => t.Tilt > l)))} | {100 * most:F0} % | {Share(t => t.Tilt > most)} | {Share(t => t.Natural > most)} |");
        }
        foreach (var c in new[] { 0, 1, 2 })
        {
            var steps = WorldChecks.RoadTilts(grid, field).Where(l => l.Count > 1 && KindOf(segs[l[0].Seg]) == c).SelectMany(l => l.Zip(l.Skip(1), (a, b) => Math.Abs(b.Surface - a.Surface) / a.Span)).ToArray();
            if (steps.Length == 0) continue;
            float limit = c == 0 ? ObjectField.TrailGrade : c == 1 ? ObjectField.RoadGrade : ObjectField.LaneStairGrade;
            say($"{Kinds[c]} along: over {100 * limit:F0} % on {100.0 * steps.Count(g => g > limit) / steps.Length:F2} % of {steps.Length} spots, steepest {100 * steps.Max():F0} %");
        }
        var squares = tilts.Where(t => KindOf(segs[t.Seg]) == 3).ToArray();
        if (squares.Length > 0) say($"squares: {squares.Length}, twist over 3 % on {squares.Count(t => t.Twist > 0.03f)}, worst {100 * squares.Max(t => t.Twist):F1} %");
        var errors = new List<string>();
        WorldChecks.CheckRoadsButBenchShare(w, grid, field, errors, out int hill, out int level);
        say($"on a slope: {level} of {hill} spots lie level across, {100.0 * level / Math.Max(1, hill):F1} %, the check wants {100 * WorldChecks.BenchShare:F0} %{string.Concat(errors.Select(x => "; " + x))}");
        var over = tilts.Where(t => t.Tilt > ObjectField.TiltMost(segs[t.Seg])).ToArray();
        say("");
        say("| class | why it is left | m | share of class |");
        say("|---|---|---|---|");
        var why = over.Select(t => (t, cause: builder.TiltCause(t))).ToArray();
        for (int c = 0; c < Kinds.Length; c++)
        {
            float all = tilts.Where(t => KindOf(segs[t.Seg]) == c).Sum(t => t.Span);
            foreach (var g in why.Where(q => KindOf(segs[q.t.Seg]) == c).GroupBy(q => q.cause).OrderByDescending(g => g.Sum(q => q.t.Span)))
                say($"| {Kinds[c]} | {g.Key} | {g.Sum(q => q.t.Span):F0} | {100 * g.Sum(q => q.t.Span) / all:F1} % |");
        }
        if (worst == 0) return;
        say("");
        foreach (var c in new[] { 1, 2, 3, 0 })
            foreach (var (t, cause) in why.Where(q => KindOf(segs[q.t.Seg]) == c).OrderByDescending(q => q.t.Tilt).DistinctBy(q => q.t.Seg).Take(worst))
                say($"{Kinds[c]} {t.X:F0},{t.Z:F0} seg {t.Seg} tilt {100 * t.Tilt:F1} % natural {100 * t.Natural:F1} % {cause}");
    }
}
