using System.Diagnostics;
using System.Globalization;
using Stabby.World;

namespace Stabby.Cli;

public sealed class RouteStats
{
    public float Km;
    public int Samples, Walks;
    public float Median, P10, None, Discoveries, Settlements, Landforms, NearMedian, NearNone;
    public float StumbleMedian, StumbleP90, StumbleMax, BlindMax, NearBlindMax;
    public float View, ViewP10, Far, Relief, Biomes;
}

public sealed class CompositionRow
{
    public ulong Seed;
    public int Size;
    public long Ms;
    public int Discoveries, Settlements, Landforms, Hilltops, Trees;
    public RouteStats Road = new(), Trail = new();
    public float HillMedian, HillP10, HillNone;
    public float NearestMedian, NearestMax;
    public float ForestShare;
    public int Plots;
    public float TreesPerHa, ClearingShare, GladeShare, PlotsNoGlade, SightMedian, SightPlotP10, SightPlotP90, SightCapped;
    public float ForestRouteKm, EdgeMedian, TunnelShare, GapShare, GapsPerKm, ClosedRunMax, SideOpen;
}

public static class Composition
{
    public const float EyeM = 1.7f, ViewM = 3000f, SampleM = 100f, StepM = 20f, NearM = 40f, EndClearM = 15f;
    public const float DiscoveryTopM = 4f, TownTopM = 6f, SurfaceTopM = 1f;
    public const float HillWindowM = 600f, HillRiseM = 25f;
    public const int RecentSamples = 5, ViewRays = 8;
    public const float ViewStepM = 40f, NearViewM = 500f, GladeM = 20f, TunnelM = 3f, GapM = 15f;
    public const float MinWalkM = 500f;
    public const float PlotGridM = 120f, PlotM = 80f, ClearingM = 8f, ClearingGridM = 4f, SightCapM = 300f, SightOriginM = 20f, SightOriginReachM = 40f;
    public const int Plots = 32, SightRays = 16;
    public const float ForestWoods = 0.75f, CanopyStepM = 10f, SideCapM = 40f, SideOpenM = 30f, BucketM = 32f;

    sealed class Target
    {
        public int Kind;
        public float X, Z, Reach;
        public List<(float X, float Y, float Z)> Points = new();
    }

    struct Tree
    {
        public float X, Z, Trunk, Crown;
    }

    struct Sample
    {
        public float X, Z, Ux, Uz, At;
        public bool Hidden;
    }

    sealed class Trees
    {
        readonly ObjectField field;
        readonly bool[] tree;
        readonly bool[] loaded;
        readonly Dictionary<long, List<Tree>> buckets = new();
        readonly List<ObjectColumn> columns = new();
        readonly float chunkM;
        readonly int across;
        public int Count;

        public Trees(ObjectField field)
        {
            this.field = field;
            var lib = field.Library;
            tree = new bool[lib.Objects.Count];
            for (int d = 0; d < tree.Length; d++)
                foreach (var p in lib.Objects[d].Parts) tree[d] |= p.Shape == ObjectPart.Broadleaf || p.Shape == ObjectPart.Conifer;
            across = field.ChunksAcross;
            chunkM = field.ChunkMeters;
            loaded = new bool[across * across];
        }

        static long Key(int bx, int bz) => ((long)bx << 32) | (uint)bz;

        void Load(int cx, int cz)
        {
            if (loaded[cz * across + cx]) return;
            loaded[cz * across + cx] = true;
            foreach (var o in field.Chunk(cx, cz))
            {
                if (!tree[o.Def]) continue;
                columns.Clear();
                field.ColumnsOf(o, columns);
                float trunk = 0f, eye = o.Y + EyeM;
                foreach (var c in columns) if (c.Bottom <= eye && c.Top >= eye) trunk = Math.Max(trunk, c.R);
                var t = new Tree { X = o.X, Z = o.Z, Trunk = trunk, Crown = field.Footprint(o.Def) * o.Size };
                long key = Key((int)(o.X / BucketM), (int)(o.Z / BucketM));
                if (!buckets.TryGetValue(key, out var list)) buckets[key] = list = new List<Tree>();
                list.Add(t);
                Count++;
            }
        }

        public void Near(float x, float z, float r, List<Tree> output)
        {
            output.Clear();
            int c0 = Math.Max(0, (int)((x - r) / chunkM)), c1 = Math.Min(across - 1, (int)((x + r) / chunkM));
            int d0 = Math.Max(0, (int)((z - r) / chunkM)), d1 = Math.Min(across - 1, (int)((z + r) / chunkM));
            for (int cz = d0; cz <= d1; cz++)
                for (int cx = c0; cx <= c1; cx++) Load(cx, cz);
            int b0 = (int)Math.Floor((x - r) / BucketM), b1 = (int)Math.Floor((x + r) / BucketM);
            int e0 = (int)Math.Floor((z - r) / BucketM), e1 = (int)Math.Floor((z + r) / BucketM);
            for (int bz = e0; bz <= e1; bz++)
                for (int bx = b0; bx <= b1; bx++)
                    if (buckets.TryGetValue(Key(bx, bz), out var list)) output.AddRange(list);
        }
    }

    public static CompositionRow Measure(GeneratedWorld w)
    {
        var sw = Stopwatch.StartNew();
        var row = new CompositionRow { Seed = w.Config.Seed, Size = w.Config.Size };
        var detail = new TerrainDetail(w);
        var edits = Features.Place(w, detail, out _, out var sites, out _);
        var field = new ObjectField(w, detail, edits, w.Objects, sites);
        var segments = field.Roads();
        float worldM = w.Config.Size * w.Config.CellMeters;

        var targets = Targets(w, detail, field, edits, row);
        var roads = Walks(segments, false);
        var trails = Walks(segments, true);
        Route(w, detail, targets, roads, worldM, row.Road);
        Route(w, detail, targets, trails, worldM, row.Trail);
        var nearest = new List<float>();
        for (int a = 0; a < targets.Count; a++)
        {
            if (targets[a].Kind != 0) continue;
            float best = float.MaxValue;
            for (int b = 0; b < targets.Count; b++)
            {
                if (b == a || targets[b].Kind != 0) continue;
                float dx = targets[b].X - targets[a].X, dz = targets[b].Z - targets[a].Z;
                best = Math.Min(best, dx * dx + dz * dz);
            }
            if (best < float.MaxValue) nearest.Add((float)Math.Sqrt(best));
        }
        row.NearestMedian = Pick(nearest, 0.5f);
        row.NearestMax = Pick(nearest, 1f);

        var hillCounts = new List<float>();
        foreach (var (hx, hz) in Hilltops(w))
            hillCounts.Add(Visible(detail, targets, hx, hz, worldM).Count);
        row.Hilltops = hillCounts.Count;
        row.HillMedian = Pick(hillCounts, 0.5f);
        row.HillP10 = Pick(hillCounts, 0.1f);
        row.HillNone = Share(hillCounts, v => v == 0f);

        var trees = new Trees(field);
        Forest(w, field, trees, row);
        ForestRoads(field, trees, roads, trails, row);
        row.Ms = sw.ElapsedMilliseconds;
        return row;
    }

    static List<Target> Targets(GeneratedWorld w, TerrainDetail detail, ObjectField field, FeatureEdit[] edits, CompositionRow row)
    {
        var list = new List<Target>();
        float cm = w.Config.CellMeters, worldM = w.Config.Size * cm;
        foreach (var o in field.Discoveries())
        {
            var t = new Target { Kind = 0, X = o.X, Z = o.Z };
            t.Points.Add((o.X, o.Y + DiscoveryTopM, o.Z));
            list.Add(t);
            row.Discoveries++;
        }
        foreach (var p in field.TownPlans())
        {
            list.Add(Ring(detail, 1, p.X, p.Z, p.Radius, 0.5f * p.Radius, TownTopM, worldM));
            row.Settlements++;
        }
        var groups = new Dictionary<(int, int), Target>();
        foreach (var e in edits)
        {
            if (!Landforms.Of(e.Shape) && e.Shape != FeatureEdit.SeaStack && e.Shape != FeatureEdit.Arch) continue;
            var key = (Features.TileOf(e, cm), e.Shape);
            float x = 0.5f * (e.MinX + e.MaxX), z = 0.5f * (e.MinZ + e.MaxZ);
            if (!groups.TryGetValue(key, out var t))
            {
                groups[key] = t = new Target { Kind = 2, X = x, Z = z };
                list.Add(t);
                row.Landforms++;
            }
            float ground = Ground(detail, x, z, worldM);
            float top = e.Kind == FeatureEdit.Add ? Math.Max(ground, Math.Max(e.Ay, e.By)) : ground;
            t.Points.Add((x, top + SurfaceTopM, z));
            float dx = x - t.X, dz = z - t.Z;
            t.Reach = Math.Max(t.Reach, (float)Math.Sqrt(dx * dx + dz * dz));
        }
        if (w.Sketch != null)
            foreach (var m in w.Sketch.Mesas)
            {
                list.Add(Ring(detail, 2, m.X, m.Z, m.Half, 0.6f * m.Half, SurfaceTopM, worldM));
                row.Landforms++;
            }
        if (w.Cones != null)
            foreach (var v in w.Cones)
            {
                var t = Ring(detail, 2, v.X, v.Z, 0.5f * v.Ro, 0.25f * v.Ro, SurfaceTopM, worldM);
                var outer = Ring(detail, 2, v.X, v.Z, 0.5f * v.Ro, 0.5f * v.Ro, SurfaceTopM, worldM);
                t.Points.AddRange(outer.Points);
                list.Add(t);
                row.Landforms++;
            }
        return list;
    }

    static Target Ring(TerrainDetail detail, int kind, float x, float z, float reach, float ring, float lift, float worldM)
    {
        var t = new Target { Kind = kind, X = x, Z = z, Reach = reach };
        t.Points.Add((x, Ground(detail, x, z, worldM) + lift, z));
        for (int k = 0; k < 8; k++)
        {
            double a = k * Math.PI / 4;
            float px = x + ring * (float)Math.Cos(a), pz = z + ring * (float)Math.Sin(a);
            t.Points.Add((px, Ground(detail, px, pz, worldM) + lift, pz));
        }
        return t;
    }

    static float Ground(TerrainDetail detail, float x, float z, float worldM)
    {
        float edge = worldM - 1f;
        return detail.Sample(Math.Min(edge, Math.Max(0f, x)), Math.Min(edge, Math.Max(0f, z)));
    }

    static List<int> Visible(TerrainDetail detail, List<Target> targets, float x, float z, float worldM)
    {
        var seen = new List<int>();
        float eye = Math.Max(0f, Ground(detail, x, z, worldM)) + EyeM;
        for (int i = 0; i < targets.Count; i++)
        {
            var t = targets[i];
            float dx = t.X - x, dz = t.Z - z, d = (float)Math.Sqrt(dx * dx + dz * dz);
            if (d - t.Reach > ViewM) continue;
            if (t.Kind == 1 && d <= t.Reach) { seen.Add(i); continue; }
            foreach (var p in t.Points)
                if (Sees(detail, x, eye, z, p.X, p.Y, p.Z, worldM)) { seen.Add(i); break; }
        }
        return seen;
    }

    static bool Sees(TerrainDetail detail, float ex, float ey, float ez, float tx, float ty, float tz, float worldM)
    {
        float dx = tx - ex, dz = tz - ez, dist = (float)Math.Sqrt(dx * dx + dz * dz);
        if (dist <= NearM) return true;
        if (dist > ViewM) return false;
        int steps = (int)Math.Ceiling(dist / StepM);
        for (int k = 1; k < steps; k++)
        {
            float t = k / (float)steps;
            if (dist * (1f - t) < EndClearM) break;
            if (Ground(detail, ex + dx * t, ez + dz * t, worldM) > ey + (ty - ey) * t) return false;
        }
        return true;
    }

    static void Route(GeneratedWorld w, TerrainDetail detail, List<Target> targets, List<List<(float X, float Z, bool Hidden)>> walks, float worldM, RouteStats r)
    {
        int n = w.Config.Size;
        float cm = w.Config.CellMeters, climb = 0f, km = 0f;
        int changes = 0;
        var counts = new List<float>();
        var nearCounts = new List<float>();
        var gaps = new List<float>();
        var typical = new List<float>();
        var longest = new List<float>();
        var rays = new float[ViewRays];
        var kinds = new float[3];
        foreach (var walk in walks)
        {
            float length = Length(walk), last = 0f, empty = 0f, nearEmpty = 0f, before = 0f;
            bool open = false;
            int biome = -1;
            var seen = new Dictionary<int, int>();
            var samples = Along(walk, SampleM);
            r.Km += length / 1000f;
            for (int k = 0; k < samples.Count; k++)
            {
                var s = samples[k];
                if (s.Hidden) { open = false; continue; }
                var visible = Visible(detail, targets, s.X, s.Z, worldM);
                counts.Add(visible.Count);
                bool fresh = false;
                int near = 0;
                foreach (int t in visible)
                {
                    kinds[targets[t].Kind]++;
                    float dx = targets[t].X - s.X, dz = targets[t].Z - s.Z;
                    if (Math.Sqrt(dx * dx + dz * dz) - targets[t].Reach <= NearViewM) near++;
                    if (k > 0 && (!seen.TryGetValue(t, out int at) || at < k - RecentSamples)) fresh = true;
                    seen[t] = k;
                }
                nearCounts.Add(near);
                if (visible.Count == 0) empty += SampleM;
                else { r.BlindMax = Math.Max(r.BlindMax, empty); empty = 0f; }
                if (near == 0) nearEmpty += SampleM;
                else { r.NearBlindMax = Math.Max(r.NearBlindMax, nearEmpty); nearEmpty = 0f; }
                if (fresh && length >= MinWalkM) { gaps.Add(s.At - last); last = s.At; }

                float h = Math.Max(0f, Ground(detail, s.X, s.Z, worldM));
                int here = w.Biome[Math.Min(n - 1, Math.Max(0, (int)(s.Z / cm))) * n + Math.Min(n - 1, Math.Max(0, (int)(s.X / cm)))];
                if (open)
                {
                    climb += Math.Abs(h - before);
                    km += SampleM / 1000f;
                    if (here != biome) changes++;
                }
                open = true;
                before = h;
                biome = here;
                for (int d = 0; d < ViewRays; d++)
                {
                    double a = (d + 0.5) * 2 * Math.PI / ViewRays;
                    float ux = (float)Math.Cos(a), uz = (float)Math.Sin(a), slope = float.MinValue, reach = 0f;
                    for (float m = ViewStepM; m <= ViewM; m += ViewStepM)
                    {
                        float x = s.X + ux * m, z = s.Z + uz * m;
                        if (x < 0f || z < 0f || x >= worldM || z >= worldM) { reach = ViewM; break; }
                        float rise = (Math.Max(0f, Ground(detail, x, z, worldM)) - h - EyeM) / m;
                        if (rise >= slope) { slope = rise; reach = m; }
                    }
                    rays[d] = reach;
                }
                Array.Sort(rays);
                typical.Add(0.5f * (rays[ViewRays / 2 - 1] + rays[ViewRays / 2]));
                longest.Add(rays[ViewRays - 1]);
            }
            r.BlindMax = Math.Max(r.BlindMax, empty);
            r.NearBlindMax = Math.Max(r.NearBlindMax, nearEmpty);
            if (length >= MinWalkM)
            {
                r.Walks++;
                if (length - last > 0f) gaps.Add(length - last);
            }
        }
        r.Samples = counts.Count;
        r.Median = Pick(counts, 0.5f);
        r.P10 = Pick(counts, 0.1f);
        r.None = Share(counts, v => v == 0f);
        r.Discoveries = kinds[0] / Math.Max(1, counts.Count);
        r.Settlements = kinds[1] / Math.Max(1, counts.Count);
        r.Landforms = kinds[2] / Math.Max(1, counts.Count);
        r.NearMedian = Pick(nearCounts, 0.5f);
        r.NearNone = Share(nearCounts, v => v == 0f);
        r.StumbleMedian = Pick(gaps, 0.5f);
        r.StumbleP90 = Pick(gaps, 0.9f);
        r.StumbleMax = Pick(gaps, 1f);
        r.View = Pick(typical, 0.5f);
        r.ViewP10 = Pick(typical, 0.1f);
        r.Far = Pick(longest, 0.5f);
        r.Relief = km > 0f ? climb / km : 0f;
        r.Biomes = km > 0f ? 10f * changes / km : 0f;
    }

    static List<(float, float)> Hilltops(GeneratedWorld w)
    {
        var list = new List<(float, float)>();
        int n = w.Config.Size;
        float cm = w.Config.CellMeters;
        int r = Math.Max(2, (int)Math.Ceiling(HillWindowM / cm));
        for (int j = r; j < n - r; j++)
            for (int i = r; i < n - r; i++)
            {
                int c = j * n + i;
                if (w.Sea[c]) continue;
                float h = w.Height[c], low = h;
                bool top = true;
                for (int y = j - r; y <= j + r && top; y++)
                    for (int x = i - r; x <= i + r; x++)
                    {
                        int o = y * n + x;
                        if (o == c) continue;
                        float v = w.Height[o];
                        if (v > h || (v == h && o < c)) { top = false; break; }
                        low = Math.Min(low, v);
                    }
                if (top && h - low >= HillRiseM) list.Add((i * cm, j * cm));
            }
        return list;
    }

    static List<List<(float X, float Z, bool Hidden)>> Walks(RoadSegment[] segments, bool trail)
    {
        var mine = new List<RoadSegment>();
        foreach (var s in segments)
        {
            if (s.Kind == RoadSegment.Lane) continue;
            if (ObjectField.IsTrail(s) == trail) mine.Add(s);
        }
        static long Node(float x, float z) => ((long)(int)Math.Round(x * 4f) << 32) | (uint)(int)Math.Round(z * 4f);
        var at = new Dictionary<long, List<int>>();
        for (int i = 0; i < mine.Count; i++)
        {
            foreach (long key in new[] { Node(mine[i].X0, mine[i].Z0), Node(mine[i].X1, mine[i].Z1) })
            {
                if (!at.TryGetValue(key, out var list)) at[key] = list = new List<int>();
                list.Add(i);
            }
        }
        var used = new bool[mine.Count];
        var walks = new List<List<(float, float, bool)>>();
        var order = at.Keys.OrderBy(k => at[k].Count == 1 ? 0 : 1).ThenBy(k => k).ToList();
        foreach (long start in order)
        {
            while (true)
            {
                long node = start;
                float ux = 0f, uz = 0f;
                List<(float, float, bool)>? walk = null;
                while (true)
                {
                    int best = -1;
                    float bestDot = float.MinValue;
                    bool flip = false;
                    foreach (int i in at[node])
                    {
                        if (used[i]) continue;
                        var s = mine[i];
                        bool back = Node(s.X0, s.Z0) != node;
                        float dx = back ? s.X0 - s.X1 : s.X1 - s.X0, dz = back ? s.Z0 - s.Z1 : s.Z1 - s.Z0;
                        float len = (float)Math.Sqrt(dx * dx + dz * dz);
                        float dot = len > 0f ? (dx * ux + dz * uz) / len : 0f;
                        if (dot > bestDot) { bestDot = dot; best = i; flip = back; }
                    }
                    if (best < 0) break;
                    used[best] = true;
                    var e = mine[best];
                    float ax = flip ? e.X1 : e.X0, az = flip ? e.Z1 : e.Z0, bx = flip ? e.X0 : e.X1, bz = flip ? e.Z0 : e.Z1;
                    bool hidden = e.Kind == RoadSegment.Tunnel;
                    if (walk == null) walk = new List<(float, float, bool)> { (ax, az, hidden) };
                    walk.Add((bx, bz, hidden));
                    float l = (float)Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
                    if (l > 0f) { ux = (bx - ax) / l; uz = (bz - az) / l; }
                    node = Node(bx, bz);
                }
                if (walk == null) break;
                walks.Add(walk);
            }
        }
        return walks;
    }

    static float Length(List<(float X, float Z, bool Hidden)> walk)
    {
        float sum = 0f;
        for (int i = 1; i < walk.Count; i++)
            sum += (float)Math.Sqrt((walk[i].X - walk[i - 1].X) * (walk[i].X - walk[i - 1].X) + (walk[i].Z - walk[i - 1].Z) * (walk[i].Z - walk[i - 1].Z));
        return sum;
    }

    static List<Sample> Along(List<(float X, float Z, bool Hidden)> walk, float step)
    {
        var list = new List<Sample>();
        float done = 0f, next = 0f;
        for (int i = 1; i < walk.Count; i++)
        {
            float dx = walk[i].X - walk[i - 1].X, dz = walk[i].Z - walk[i - 1].Z, len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len <= 0f) continue;
            while (next <= done + len)
            {
                float t = (next - done) / len;
                list.Add(new Sample { X = walk[i - 1].X + dx * t, Z = walk[i - 1].Z + dz * t, Ux = dx / len, Uz = dz / len, At = next, Hidden = walk[i].Hidden });
                next += step;
            }
            done += len;
        }
        return list;
    }

    static void Forest(GeneratedWorld w, ObjectField field, Trees trees, CompositionRow row)
    {
        int n = w.Config.Size;
        float cm = w.Config.CellMeters, worldM = n * cm;
        int land = 0, forest = 0;
        var cores = new List<(float, float)>();
        for (float z = SightCapM + PlotGridM; z < worldM - SightCapM - PlotGridM; z += PlotGridM)
            for (float x = SightCapM + PlotGridM; x < worldM - SightCapM - PlotGridM; x += PlotGridM)
            {
                int c = Math.Min(n - 1, (int)(z / cm)) * n + Math.Min(n - 1, (int)(x / cm));
                if (w.Sea[c]) continue;
                land++;
                float woods = field.Woods(x, z);
                if (woods >= 0.5f) forest++;
                if (woods >= 1f) cores.Add((x, z));
            }
        row.ForestShare = land > 0 ? forest / (float)land : 0f;
        var near = new List<Tree>();
        var sight = new List<float>();
        var plotSight = new List<float>();
        var density = new List<float>();
        long points = 0, clear = 0, glade = 0;
        int bare = 0;
        int plots = Math.Min(Plots, cores.Count);
        for (int p = 0; p < plots; p++)
        {
            var (cx, cz) = cores[(int)((p + 0.5f) * cores.Count / plots)];
            trees.Near(cx, cz, SightCapM + SightOriginReachM + 4f, near);
            int inside = 0;
            foreach (var t in near)
                if (t.Trunk > 0f && (t.X - cx) * (t.X - cx) + (t.Z - cz) * (t.Z - cz) <= PlotM * PlotM) inside++;
            density.Add(inside / ((float)Math.PI * PlotM * PlotM / 10000f));
            long plotPoints = 0, plotClear = 0, plotGlade = 0;
            for (float dz = -PlotM; dz <= PlotM; dz += ClearingGridM)
                for (float dx = -PlotM; dx <= PlotM; dx += ClearingGridM)
                {
                    if (dx * dx + dz * dz > PlotM * PlotM) continue;
                    plotPoints++;
                    float px = cx + dx, pz = cz + dz;
                    float best = float.MaxValue;
                    foreach (var t in near)
                        if (t.Trunk > 0f) best = Math.Min(best, (t.X - px) * (t.X - px) + (t.Z - pz) * (t.Z - pz));
                    if (best >= ClearingM * ClearingM) plotClear++;
                    if (best >= GladeM * GladeM) plotGlade++;
                }
            points += plotPoints;
            clear += plotClear;
            glade += plotGlade;
            if (plotGlade == 0) bare++;
            var mine = new List<float>();
            for (float dz = -SightOriginReachM; dz <= SightOriginReachM; dz += SightOriginM)
                for (float dx = -SightOriginReachM; dx <= SightOriginReachM; dx += SightOriginM)
                    for (int k = 0; k < SightRays; k++)
                    {
                        double a = (k + 0.5) * 2 * Math.PI / SightRays;
                        float free = Free(near, cx + dx, cz + dz, (float)Math.Cos(a), (float)Math.Sin(a), SightCapM);
                        if (free >= 0f) mine.Add(free);
                    }
            sight.AddRange(mine);
            if (mine.Count > 0) plotSight.Add(Pick(mine, 0.5f));
        }
        row.Plots = plots;
        row.TreesPerHa = Pick(density, 0.5f);
        row.ClearingShare = points > 0 ? clear / (float)points : 0f;
        row.GladeShare = points > 0 ? glade / (float)points : 0f;
        row.PlotsNoGlade = plots > 0 ? bare / (float)plots : 0f;
        row.SightMedian = Pick(sight, 0.5f);
        row.SightPlotP10 = Pick(plotSight, 0.1f);
        row.SightPlotP90 = Pick(plotSight, 0.9f);
        row.SightCapped = Share(sight, v => v >= SightCapM);
    }

    static float Free(List<Tree> near, float x, float z, float ux, float uz, float cap)
    {
        float free = cap;
        foreach (var t in near)
        {
            if (t.Trunk <= 0f) continue;
            float dx = t.X - x, dz = t.Z - z, along = dx * ux + dz * uz, d2 = dx * dx + dz * dz;
            if (d2 < t.Trunk * t.Trunk) return -1f;
            if (along <= 0f || along - t.Trunk >= free) continue;
            float off2 = d2 - along * along;
            if (off2 >= t.Trunk * t.Trunk) continue;
            free = Math.Min(free, along - (float)Math.Sqrt(t.Trunk * t.Trunk - off2));
        }
        return free;
    }

    static void ForestRoads(ObjectField field, Trees trees, List<List<(float X, float Z, bool Hidden)>> roads, List<List<(float X, float Z, bool Hidden)>> trails, CompositionRow row)
    {
        var near = new List<Tree>();
        var edges = new List<float>();
        int total = 0, tunnel = 0, open = 0, gaps = 0, side = 0;
        float longest = 0f;
        foreach (var walk in roads.Concat(trails))
        {
            bool was = true;
            float run = 0f;
            foreach (var s in Along(walk, CanopyStepM))
            {
                if (s.Hidden || field.Woods(s.X, s.Z) < ForestWoods) { was = true; longest = Math.Max(longest, run); run = 0f; continue; }
                trees.Near(s.X, s.Z, SideCapM + 4f, near);
                float edge = SideCapM;
                foreach (var t in near)
                    edge = Math.Min(edge, (float)Math.Sqrt((t.X - s.X) * (t.X - s.X) + (t.Z - s.Z) * (t.Z - s.Z)) - t.Crown);
                edges.Add(edge);
                total++;
                if (edge <= TunnelM) tunnel++;
                bool gap = edge >= GapM;
                if (gap)
                {
                    open++;
                    if (!was) gaps++;
                    longest = Math.Max(longest, run);
                    run = 0f;
                }
                else run += CanopyStepM;
                was = gap;
                float left = Free(near, s.X, s.Z, -s.Uz, s.Ux, SideCapM), right = Free(near, s.X, s.Z, s.Uz, -s.Ux, SideCapM);
                if (Math.Max(left, right) >= SideOpenM) side++;
            }
            longest = Math.Max(longest, run);
        }
        row.ForestRouteKm = total * CanopyStepM / 1000f;
        row.EdgeMedian = Pick(edges, 0.5f);
        row.TunnelShare = total > 0 ? tunnel / (float)total : 0f;
        row.GapShare = total > 0 ? open / (float)total : 0f;
        row.GapsPerKm = total > 0 ? gaps / row.ForestRouteKm : 0f;
        row.ClosedRunMax = longest;
        row.SideOpen = total > 0 ? side / (float)total : 0f;
        row.Trees = trees.Count;
    }

    static float Pick(List<float> values, float share)
    {
        if (values.Count == 0) return 0f;
        var sorted = values.ToArray();
        Array.Sort(sorted);
        return sorted[Math.Min(sorted.Length - 1, (int)Math.Round(share * (sorted.Length - 1)))];
    }

    static float Share(List<float> values, Func<float, bool> test)
    {
        if (values.Count == 0) return 0f;
        int hit = 0;
        foreach (float v in values) if (test(v)) hit++;
        return hit / (float)values.Count;
    }

    static string F(float v, string format = "0.#") => v.ToString(format, CultureInfo.InvariantCulture);

    static string Pct(float v) => (100f * v).ToString("0", CultureInfo.InvariantCulture) + "%";

    public static void Print(IReadOnlyList<CompositionRow> rows, Action<string> write)
    {
        write($"landmark visibility: discoveries + settlements + landforms with terrain line of sight within {F(ViewM / 1000f)} km, eye {F(EyeM)} m, trees ignored; near = those within {F(NearViewM)} m");
        write("seed size route | km | samples | median | p10 | see nothing | disc/town/landform per sample | near median | nothing near");
        foreach (var r in rows)
            foreach (var (name, t) in new[] { ("road", r.Road), ("trail", r.Trail) })
                write($"{r.Seed} {r.Size} {name} | {F(t.Km)} | {t.Samples} | {F(t.Median)} | {F(t.P10)} | {Pct(t.None)} | {F(t.Discoveries, "0.00")}/{F(t.Settlements, "0.00")}/{F(t.Landforms, "0.00")} | {F(t.NearMedian)} | {Pct(t.NearNone)}");
        write("");
        write("seed size | discoveries | settlements | landforms | hilltops | hill median | p10 | see nothing | nearest other discovery median m | max m");
        foreach (var r in rows)
            write($"{r.Seed} {r.Size} | {r.Discoveries} | {r.Settlements} | {r.Landforms} | {r.Hilltops} | {F(r.HillMedian)} | {F(r.HillP10)} | {Pct(r.HillNone)} | {F(r.NearestMedian, "0")} | {F(r.NearestMax, "0")}");
        write("");
        write($"stumble distance: walking metres between samples where a landmark not seen in the last {F(RecentSamples * SampleM)} m comes into view; blind = longest stretch with nothing in view, near blind = nothing within {F(NearViewM)} m");
        write("seed size route | walks | median m | p90 m | max m | blind m | near blind m");
        foreach (var r in rows)
            foreach (var (name, t) in new[] { ("road", r.Road), ("trail", r.Trail) })
                write($"{r.Seed} {r.Size} {name} | {t.Walks} | {F(t.StumbleMedian, "0")} | {F(t.StumbleP90, "0")} | {F(t.StumbleMax, "0")} | {F(t.BlindMax, "0")} | {F(t.NearBlindMax, "0")}");
        write("");
        write($"route views: farthest ground in view from eye height over {ViewRays} directions (capped at {F(ViewM / 1000f)} km, trees ignored); climb plus descent per km; biome changes per 10 km");
        write("seed size route | view median m | p10 m | longest direction median m | relief m/km | biome changes/10 km");
        foreach (var r in rows)
            foreach (var (name, t) in new[] { ("road", r.Road), ("trail", r.Trail) })
                write($"{r.Seed} {r.Size} {name} | {F(t.View, "0")} | {F(t.ViewP10, "0")} | {F(t.Far, "0")} | {F(t.Relief)} | {F(t.Biomes)}");
        write("");
        write($"forest openness: plots of {F(PlotM)} m radius in core forest; clearing = no trunk within {F(ClearingM)} m, glade = none within {F(GladeM)} m; trunk sightline capped at {F(SightCapM)} m");
        write("seed size | forest share of land | plots | trunks/ha | clearing area | glade area | plots without glade | sight median m | plot median p10..p90 m | rays at cap");
        foreach (var r in rows)
            write($"{r.Seed} {r.Size} | {Pct(r.ForestShare)} | {r.Plots} | {F(r.TreesPerHa)} | {Pct(r.ClearingShare)} | {Pct(r.GladeShare)} | {Pct(r.PlotsNoGlade)} | {F(r.SightMedian, "0")} | {F(r.SightPlotP10, "0")}..{F(r.SightPlotP90, "0")} | {Pct(r.SightCapped)}");
        write("");
        write($"forest routes (roads + trails in forest): distance from centreline to nearest crown edge; tunnel = within {F(TunnelM)} m, gap = none within {F(GapM)} m; side opening = a {F(SideOpenM)} m trunk-free sightline to one side");
        write("seed size | forest route km | crown edge median m | tunnel | gap | gaps/km | longest run without gap m | side opening | trees loaded");
        foreach (var r in rows)
            write($"{r.Seed} {r.Size} | {F(r.ForestRouteKm)} | {F(r.EdgeMedian)} | {Pct(r.TunnelShare)} | {Pct(r.GapShare)} | {F(r.GapsPerKm)} | {F(r.ClosedRunMax, "0")} | {Pct(r.SideOpen)} | {r.Trees}");
        write("");
        write("seed size | measure ms");
        foreach (var r in rows) write($"{r.Seed} {r.Size} | {r.Ms}");
    }
}
