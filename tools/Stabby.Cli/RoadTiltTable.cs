using System.Globalization;
using Stabby.Content;
using Stabby.World;

namespace Stabby.Cli;

static class RoadTiltTable
{
    static readonly string[] Kinds = ["trail", "country road", "town lane", "square", "yard", "garden path"];
    static readonly float[] Limits = [0.03f, 0.05f, 0.06f, 0.1f];

    public static int Run(string map, ulong seed, int count, int size, int worst, bool place, string near, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, ObjectLibrary objects, CaveLibrary caves, Action<string> say)
    {
        for (int k = 0; k < count; k++) Run(map.Replace("{seed}", $"{seed + (ulong)k}"), seed + (ulong)k, size, worst, place, near, biomes, materials, objects, caves, say);
        return 0;
    }

    static void Run(string map, ulong seed, int size, int worst, bool place, string near, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, ObjectLibrary objects, CaveLibrary caves, Action<string> say)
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
                var made = WorldGenerator.Generate(new WorldConfig { Seed = seed, Size = size, CellMeters = WorldConfig.CellMetersFor(size) }, biomes, materials, null, null, objects, caves);
                w = WorldFile.Read(WorldFile.Write(made), biomes, materials).ReadyToPlace(objects, caves);
            }
            else w = WorldFile.Read(File.ReadAllBytes(map), biomes, materials).ReadyToPlace(objects, caves);
            var detail = new TerrainDetail(w);
            edits = Features.Place(w, detail, out _, out var sites, out _, out builder);
            field = new ObjectField(w, detail, edits, objects, sites);
        }
        Print(w, edits, field, builder ?? field, worst, say);
        if (near != "") Near(field, near.Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray(), say);
    }

    const float SteepWalk = 0.7f;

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
            var steps = WorldChecks.RoadTilts(grid, field).Where(l => l.Count > 1 && KindOf(segs[l[0].Seg]) == c).SelectMany(l => l.Zip(l.Skip(1), (a, b) => (grade: Math.Abs(b.Surface - a.Surface) / a.Span, a, b))).OrderByDescending(q => q.grade).ToArray();
            if (steps.Length == 0) continue;
            float limit = c == 0 ? ObjectField.TrailGrade : c == 1 ? ObjectField.RoadGrade : ObjectField.LaneStairGrade;
            say($"{Kinds[c]} along: over {100 * limit:F0} % on {100.0 * steps.Count(q => q.grade > limit) / steps.Length:F2} % of {steps.Length} spots, steepest {100 * steps[0].grade:F0} %");
            foreach (var (grade, a, b) in steps.DistinctBy(q => q.a.Seg).Take(Math.Max(1, worst)))
            {
                float natural = Math.Abs(field.GroundAt(b.X, b.Z) - field.GroundAt(a.X, a.Z)) / a.Span;
                say($"  {a.X:F0},{a.Z:F0} seg {a.Seg}: {100 * grade:F0} %, natural {100 * natural:F0} %, {(a.Levelled && b.Levelled ? "bed" : "no bed")}, walked up and down: {(Walks(grid, field, segs[a.Seg], false) ? "yes" : "no")}, {(Walks(grid, field, segs[a.Seg], true) ? "yes" : "no")}");
            }
        }
        var steep = tilts.GroupBy(t => t.Seg).Where(g => KindOf(segs[g.Key]) < 3 && g.Zip(g.Skip(1), (a, b) => Math.Abs(b.Surface - a.Surface) / a.Span).Any(q => q > SteepWalk)).Select(g => g.Key).ToArray();
        var stuck = steep.Select(k => (k, up: Walks(grid, field, segs[k], false), down: Walks(grid, field, segs[k], true))).Where(q => !q.up || !q.down).ToArray();
        say($"seed {w.Config.Seed} walked: {steep.Length} stretches steeper than {100 * SteepWalk:F0} %, {stuck.Length} cannot be walked both ways");
        foreach (var (k, up, down) in stuck) say($"  stuck {Kinds[KindOf(segs[k])]} {k} at {segs[k].X0:F0},{segs[k].Z0:F0} > {segs[k].X1:F0},{segs[k].Z1:F0}: {(up ? "yes" : "no")}, {(down ? "yes" : "no")}");
        foreach (var (rise, grade, e) in edits.Where(e => e.PadRoad && !e.Tread && e.Kind == FeatureEdit.Carve).Select(e => (rise: Math.Abs(e.By - e.Ay), grade: Math.Abs(e.By - e.Ay) / MathF.Sqrt((e.Bx - e.Ax) * (e.Bx - e.Ax) + (e.Bz - e.Az) * (e.Bz - e.Az)), e)).Where(q => q.rise > 0.15f).OrderByDescending(q => q.grade).Take(worst))
            say($"bed of {Kinds[KindOf(segs[(int)e.P - 1])]} {e.P - 1} climbs {rise:F2} m at {100 * grade:F0} % at {e.Ax:F0},{e.Az:F0}");
        var squares = tilts.Where(t => KindOf(segs[t.Seg]) == 3).ToArray();
        if (squares.Length > 0) say($"squares: {squares.Length}, twist over 3 % on {squares.Count(t => t.Twist > 0.03f)}, worst {100 * squares.Max(t => t.Twist):F1} %");
        var forks = tilts.Where(t => t.Step > ObjectField.StepRiseMax).OrderByDescending(t => t.Step).ToArray();
        say($"seed {w.Config.Seed} two beds apart in one tread: {forks.Length} spots over {ObjectField.StepRiseMax:F2} m on {forks.Select(t => t.Seg).Distinct().Count()} stretches, {forks.Count(t => t.Step > ObjectField.BedStepMost)} over {ObjectField.BedStepMost:F0} m, worst {(forks.Length > 0 ? forks[0].Step : 0f):F2} m");
        foreach (var g in forks.GroupBy(t => t.Seg).Take(worst)) say($"  {g.First().X:F0},{g.First().Z:F0} seg {g.Key} {Kinds[KindOf(segs[g.Key])]}: {g.First().Step:F2} m, {g.Count()} spots");
        var ends = WorldChecks.BedEnds(grid, field).Where(q => q.Step > ObjectField.BedStepMost).OrderByDescending(q => q.Step).ToArray();
        say($"seed {w.Config.Seed} beds ending in a step over {ObjectField.BedStepMost:F0} m: {ends.Length}");
        foreach (var q in ends.DistinctBy(q => q.Seg).Take(worst)) say($"  {q.X:F0},{q.Z:F0} seg {q.Seg} {Kinds[KindOf(segs[q.Seg])]}: {q.Step:F2} m");
        var streets = WorldChecks.StreetFaults(grid, field);
        say($"seed {w.Config.Seed} street beds: {streets.Count(q => q.Steep)} steeper than {100 * ObjectField.RoadGrade:F0} %, {streets.Count(q => q.Climbs)} of them without steps, {streets.Count(q => q.Step > ObjectField.StepRiseMax)} over {ObjectField.StepRiseMax:F2} m from another in one tread, worst {streets.Select(q => q.Step).DefaultIfEmpty().Max():F2} m");
        foreach (var q in streets.OrderByDescending(q => Math.Max(q.Climb, q.Step)).Take(worst)) say($"  {q.X:F0},{q.Z:F0} seg {q.Seg}: climbs {100 * q.Climb:F0} %, step {q.Step:F2} m, rises {q.Rise:F2} m, steps on {100 * q.Stepped:F0} %");
        var errors = new List<string>();
        WorldChecks.CheckRoadsButBenchShare(w, grid, field, errors, out int hill, out int level);
        say($"seed {w.Config.Seed} on a slope: {level} of {hill} spots lie level across, {100.0 * level / Math.Max(1, hill):F1} %, the check wants {100 * WorldChecks.BenchShare:F0} %{string.Concat(errors.Select(x => "; " + x))}");
        Failing(segs, tilts, grid, builder, worst, say);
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

    static void Failing(RoadSegment[] segs, RoadTilt[] tilts, EditGrid grid, ObjectField builder, int worst, Action<string> say)
    {
        var bad = tilts.Where(t => ObjectField.Benched(segs[t.Seg]) && WorldChecks.OnSlope(segs[t.Seg], t, out bool level) && !level).Select(t => (t, cause: Cause(segs, t, grid, builder))).ToArray();
        say("");
        say("| spots that fail the check | class | count |");
        say("|---|---|---|");
        foreach (var g in bad.GroupBy(q => (q.cause, kind: KindOf(segs[q.t.Seg]))).OrderByDescending(g => g.Count()))
        {
            say($"| {g.Key.cause} | {Kinds[g.Key.kind]} | {g.Count()} |");
            foreach (var (t, _) in g.DistinctBy(q => q.t.Seg).Take(worst)) say($"  {t.X:F0},{t.Z:F0} seg {t.Seg} spots {g.Count(q => q.t.Seg == t.Seg)} tilt {100 * t.Tilt:F1} % natural {100 * t.Natural:F1} %");
        }
    }

    static string Cause(RoadSegment[] segs, in RoadTilt t, EditGrid grid, ObjectField builder)
    {
        string why = builder.TiltCause(t);
        if (why != "levelled bed, still tilts" && why != "no bed") return why;
        var s = segs[t.Seg];
        float dx = s.X1 - s.X0, dz = s.Z1 - s.Z0, len = MathF.Sqrt(dx * dx + dz * dz), ox = len > 0 ? s.HalfWidth * dz / len : 0f, oz = len > 0 ? -s.HalfWidth * dx / len : 0f;
        bool off = false, other = false, plot = false, tread = false, groove = false;
        for (int side = -1; side <= 1; side++)
        {
            float x = t.X + side * ox, z = t.Z + side * oz;
            var c = grid.Cell(x, z);
            bool on = false;
            for (int q = 0; q < c.Count; q++)
            {
                var f = c.At(q);
                groove |= f.Shape == FeatureEdit.Trail && f.Groove(x, z) > 0f;
                if (f.Shape != FeatureEdit.Pad || f.Kind != FeatureEdit.Carve || f.PadGap(x, z, out _) >= f.T) continue;
                tread |= f.Tread;
                plot |= !f.PadRoad && !f.Tread;
                on |= f.PadRoad && f.PadGap(x, z, out _) <= 0f;
                other |= f.PadRoad && f.P != t.Seg + 1;
            }
            off |= !on;
        }
        return why + (tread ? ", steps" : plot ? ", plot" : other ? ", another road's bed" : off ? t.Levelled ? ", edge off the bed" : ", none near" : groove ? ", trail hollow" : ", joint of two stretches");
    }

    static bool Walks(EditGrid grid, ObjectField field, in RoadSegment s, bool back)
    {
        var ground = new DetailGround { Detail = field.GroundDetail };
        var cols = ColumnRegions.For(field);
        int c0 = Chunk(Math.Min(s.X0, s.X1)), c1 = Chunk(Math.Max(s.X0, s.X1)), d0 = Chunk(Math.Min(s.Z0, s.Z1)), d1 = Chunk(Math.Max(s.Z0, s.Z1));
        for (int cz = d0; cz <= d1; cz++)
            for (int cx = c0; cx <= c1; cx++) cols.Put(ColumnRegion.Build(field, cz * field.ChunksAcross + cx));
        float px = back ? s.X1 : s.X0, pz = back ? s.Z1 : s.Z0, tx = back ? s.X0 : s.X1, tz = back ? s.Z0 : s.Z1, h = field.GroundAt(px, pz), stride = WorldChecks.WalkStride, fall = Walk.FallSpeed * stride / Walk.Speed;
        float py = Walk.Surface(ground, grid.Cell(px, pz), Features.LatticeStepM, px, pz, h + 7f, h - 7f), len = MathF.Sqrt((tx - px) * (tx - px) + (tz - pz) * (tz - pz));
        for (int k = 0; k < 2 * len / stride; k++)
        {
            float dx = tx - px, dz = tz - pz, l = MathF.Sqrt(dx * dx + dz * dz);
            if (l < 0.5f) return true;
            Walk.Step(ground, grid.Cell(px, pz), cols, Features.LatticeStepM, ref px, ref py, ref pz, stride * dx / l, stride * dz / l, fall);
        }
        return false;

        int Chunk(float m) => Math.Clamp((int)(m / field.ChunkMeters), 0, field.ChunksAcross - 1);
    }

    static void Near(ObjectField field, float[] at, Action<string> say)
    {
        bool In(float x, float z) => MathF.Abs(x - at[0]) < at[2] && MathF.Abs(z - at[1]) < at[2];
        var segs = field.Roads();
        for (int k = 0; k < segs.Length; k++)
            if (In(0.5f * (segs[k].X0 + segs[k].X1), 0.5f * (segs[k].Z0 + segs[k].Z1))) say($"seg {k} kind {segs[k].Kind} steps {segs[k].Steps} half {segs[k].HalfWidth:F2} {segs[k].X0:F1},{segs[k].Z0:F1} > {segs[k].X1:F1},{segs[k].Z1:F1}");
        for (int q = 0; q < field.EdgePads.Length; q++)
        {
            var e = field.EdgePads[q];
            if (e.MinX < at[0] + at[2] && e.MaxX > at[0] - at[2] && e.MinZ < at[1] + at[2] && e.MaxZ > at[1] - at[2]) say($"pad {q} road {e.P} {e.Ax:F2},{e.Ay:F2},{e.Az:F2} > {e.Bx:F2},{e.By:F2},{e.Bz:F2} W {e.W:F2} T {e.T:F2} H {e.H:F2} D {e.D:F2} cuts {e.PadCuts} fills {e.PadFills} tread {e.Tread}");
        }
        foreach (var o in field.EdgeWalls)
            if (In(o.Piece.X, o.Piece.Z)) { ObjectField.Rotate(o.Piece, 0.5f * ObjectField.WallWidth(o.Piece), 0, 0, out float x, out float y, out float z); say($"wall pad {o.Pad} side {o.Side} variant {o.Piece.Variant} size {o.Piece.Size:F2} {o.Piece.X - x:F2},{o.Piece.Y - y:F2},{o.Piece.Z - z:F2} > {o.Piece.X + x:F2},{o.Piece.Y + y:F2},{o.Piece.Z + z:F2}"); }
    }
}
