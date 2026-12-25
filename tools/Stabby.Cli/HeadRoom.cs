using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Stabby.World;

static class HeadRoom
{
    const float PlacesPerM = 4f, Margin = 1.5f, DeepM = -64f, RoomSlackM = 0.3f;

    struct Flat : IGroundHeight
    {
        public float H;

        public float HeightAt(float x, float z) => H;
        public bool Relief(float x, float z, ref ReliefTile tile) => false;
        public bool Rock(float x, float z, ref ReliefTile tile) => false;
    }

    readonly record struct Place(int X, int Z, float Y)
    {
        public float Wx => X / PlacesPerM;
        public float Wz => Z / PlacesPerM;
    }

    sealed class Result
    {
        public int Def, Variant, Hanging, Rooms, RoomsLost, Feet, Shut;
        public float Size;
        public List<(Place At, float Room)> Lost = new();
        public string Tag => $"v{Variant} size {Size.ToString("0.##", CultureInfo.InvariantCulture)}";
    }

    public static int Run(Dictionary<string, string> opts, ObjectLibrary lib)
    {
        string only = opts.GetValueOrDefault("only", "");
        int jobs = int.Parse(opts.GetValueOrDefault("jobs", "2"), CultureInfo.InvariantCulture), spots = int.Parse(opts.GetValueOrDefault("spots", "4"), CultureInfo.InvariantCulture);
        var shapes = PartShapes.Of(lib);
        var todo = new List<(int Def, int Variant, float Size)>();
        for (int d = 0; d < lib.Objects.Count; d++)
        {
            var def = lib.Objects[d];
            if (only.Length > 0 && !only.Split(',').Contains(def.Id) || !def.Parts.Any(p => lib.PartSolid(def, p))) continue;
            foreach (float size in new[] { def.Placement.SizeMinM, def.Placement.SizeMaxM }.Distinct())
                for (int v = 0; v < def.Variants; v++) todo.Add((d, v, size));
        }
        var all = new Result[todo.Count];
        Parallel.For(0, todo.Count, new ParallelOptions { MaxDegreeOfParallelism = jobs }, i => all[i] = Flood(lib, shapes, todo[i].Def, todo[i].Variant, todo[i].Size));
        Console.WriteLine("kind | blueprints | with parts overhead | places by feet | lost: too low | lost: cut off | rooms reached | rooms lost | least and most room under the part m");
        var kinds = all.GroupBy(r => r.Def).ToList();
        foreach (var k in kinds.Where(k => k.Any(r => r.Hanging > 0)))
        {
            var low = k.SelectMany(r => r.Lost).Where(l => l.Room < Walk.Height).Select(l => l.Room).ToList();
            Console.WriteLine($"{lib.Objects[k.Key].Id} | {k.Count()} | {k.Count(r => r.Hanging > 0)} | {k.Sum(r => r.Feet)} | {low.Count} | {k.Sum(r => r.Shut)} | {k.Sum(r => r.Rooms)} | {k.Sum(r => r.RoomsLost)} | {(low.Count == 0 ? "-" : $"{F(low.Min())} to {F(low.Max())}")}");
            foreach (var w in k.Where(r => r.Lost.Count > 0).OrderByDescending(r => r.Shut).ThenByDescending(r => r.Lost.Count).Take(only.Length > 0 ? int.MaxValue : 1))
            {
                Console.WriteLine($"  {(only.Length > 0 ? "" : "worst ")}{w.Tag}: {w.Lost.Count} lost, {w.Shut} cut off");
                foreach (var s in Spots(w.Lost).Take(spots)) Console.WriteLine("    " + s);
            }
        }
        var none = kinds.Where(k => k.All(r => r.Hanging == 0)).Select(k => lib.Objects[k.Key].Id).ToList();
        Console.WriteLine($"{kinds.Count} kinds, {all.Length} blueprints and sizes; no part overhead in {none.Count}: {string.Join(' ', none)}");
        return 0;
    }

    static string F(float m) => m.ToString("0.00", CultureInfo.InvariantCulture);

    static Result Flood(ObjectLibrary lib, PartShapes shapes, int d, int variant, float size)
    {
        var def = lib.Objects[d];
        var o = new ObjectInstance { Def = d, Variant = variant, Y = -def.Placement.Sink * size, Qw = 1, Size = size };
        var list = new List<ObjectColumn>();
        ObjectField.AddColumns(lib, shapes, o, list);
        var r = new Result { Def = d, Variant = variant, Size = size };
        if (list.Count == 0) return r;
        int shape = def.Parts[0].Shape;
        ulong key = ObjectMeshes.Key(def.Id, 0, variant);
        var gate = new List<float>();
        if (shape == ObjectPart.Dungeon)
        {
            Structures.DungeonEntrance(out float gx, out float gy, out float gz);
            gate.AddRange(new[] { gx, gy, gz });
        }
        else if (ObjectPart.IsDungeon(shape)) Structures.DungeonPortals(new DungeonPiece { Shape = shape, C = 1, Scale = 1, Open = Structures.RoomOpenZ }, gate);
        var ground = new Flat { H = gate.Count > 0 ? DeepM : 0f };
        r.Hanging = list.Count(c => c.Bottom >= ground.H + Walk.StepUp);
        float u = size / Structures.DungeonSizeM(shape), pad = Walk.Radius + Margin;
        int x0 = (int)MathF.Floor((list.Min(c => c.X - c.R) - pad) * PlacesPerM), x1 = (int)MathF.Ceiling((list.Max(c => c.X + c.R) + pad) * PlacesPerM);
        int z0 = (int)MathF.Floor((list.Min(c => c.Z - c.R) - pad) * PlacesPerM), z1 = (int)MathF.Ceiling((list.Max(c => c.Z + c.R) + pad) * PlacesPerM);
        var table = ColumnRegions.Whole(list);
        var seeds = new List<Place>();
        if (gate.Count > 0)
        {
            int gx = (int)MathF.Round(gate[0] * u * PlacesPerM), gz = (int)MathF.Round((gate[2] * u + 0.5f) * PlacesPerM);
            float x = gx / PlacesPerM, y = gate[1] * u + 0.1f, z = gz / PlacesPerM;
            Walk.Step(ground, default(NoEdits), table, 1, ref x, ref y, ref z, 0, 0, Walk.Reach);
            seeds.Add(new Place(gx, gz, y));
        }
        else
        {
            for (int x = x0; x <= x1; x++) { seeds.Add(new Place(x, z0, 0)); seeds.Add(new Place(x, z1, 0)); }
            for (int z = z0; z <= z1; z++) { seeds.Add(new Place(x0, z, 0)); seeds.Add(new Place(x1, z, 0)); }
        }
        HashSet<Place> Reach(bool body)
        {
            var seen = new HashSet<Place>(seeds);
            var open = new Queue<Place>(seen);
            while (open.TryDequeue(out var p))
                for (int a = -1; a <= 1; a++)
                    for (int b = -1; b <= 1; b++)
                    {
                        int nx = p.X + a, nz = p.Z + b;
                        if (a == 0 && b == 0 || nx < x0 || nx > x1 || nz < z0 || nz > z1) continue;
                        float x = p.Wx, y = p.Y, z = p.Wz, tx = nx / PlacesPerM, tz = nz / PlacesPerM;
                        bool moved = body
                            ? Walk.Step(ground, default(NoEdits), table, 1, ref x, ref y, ref z, tx - x, tz - z, Walk.Reach)
                            : Walk.Step(ground, default(NoEdits), new ColumnsBelow<ColumnRegions> { Table = table, Top = y + Walk.StepUp }, 1, ref x, ref y, ref z, tx - x, tz - z, Walk.Reach);
                        if (!moved || x != tx || z != tz) continue;
                        var q = new Place(nx, nz, y);
                        if (seen.Add(q)) open.Enqueue(q);
                    }
            return seen;
        }
        var feet = Reach(false);
        r.Feet = feet.Count;
        var rooms = ObjectPart.IsStructure(shape) ? Structures.Template(shape, key) : null;
        var whole = r.Hanging > 0 ? Reach(true) : feet;
        foreach (var p in feet)
            if (!whole.Contains(p)) r.Lost.Add((p, Under(list, p.Wx, p.Wz, p.Y + Walk.StepUp) - p.Y));
        r.Shut = r.Lost.Count(l => l.Room >= Walk.Height);
        if (rooms == null) return r;
        for (int k = 0; k < rooms.Rooms.Length; k++)
        {
            var m = rooms.Rooms[k];
            bool In(Place p)
            {
                Structures.ToRoom(rooms.C, rooms.S, p.Wx / size, p.Wz / size, out float x, out float z);
                return Structures.InRoom(m, x, (p.Y - o.Y + RoomSlackM) / size, z);
            }
            if (!feet.Any(In)) continue;
            r.Rooms++;
            if (!whole.Any(In)) r.RoomsLost++;
        }
        return r;
    }

    static float Under(List<ObjectColumn> list, float x, float z, float from)
    {
        float low = float.PositiveInfinity;
        foreach (var c in list)
        {
            float dx = c.X - x, dz = c.Z - z, rr = Walk.Radius + c.R;
            if (dx * dx + dz * dz < rr * rr && c.Bottom >= from && c.Bottom < low) low = c.Bottom;
        }
        return low;
    }

    static IEnumerable<string> Spots(List<(Place At, float Room)> lost)
    {
        var by = lost.GroupBy(l => (l.At.X, l.At.Z)).ToDictionary(g => g.Key, g => g.ToList());
        var groups = new List<List<(Place At, float Room)>>();
        while (by.Count > 0)
        {
            var open = new Queue<(int X, int Z)>();
            var group = new List<(Place At, float Room)>();
            open.Enqueue(by.Keys.First());
            while (open.TryDequeue(out var c))
            {
                if (!by.Remove(c, out var here)) continue;
                group.AddRange(here);
                for (int a = -1; a <= 1; a++)
                    for (int b = -1; b <= 1; b++) if (by.ContainsKey((c.X + a, c.Z + b))) open.Enqueue((c.X + a, c.Z + b));
            }
            groups.Add(group);
        }
        foreach (var g in groups.OrderByDescending(g => g.Count))
        {
            var low = g.Where(l => l.Room < Walk.Height).ToList();
            string room = low.Count == 0 ? "head room everywhere" : $"{low.Count} too low, {F(low.Min(l => l.Room))} to {F(low.Max(l => l.Room))} m";
            yield return $"{g.Count} places at x {F(g.Min(l => l.At.Wx))} to {F(g.Max(l => l.At.Wx))}, z {F(g.Min(l => l.At.Wz))} to {F(g.Max(l => l.At.Wz))}, feet {F(g.Min(l => l.At.Y))} to {F(g.Max(l => l.At.Y))}: {room}, {g.Count - low.Count} cut off";
        }
    }
}
