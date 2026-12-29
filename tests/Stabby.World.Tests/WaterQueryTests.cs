using System.Numerics;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Stabby.Lint;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Water")]
public class WaterQueryTests
{
    static string Repo => Linter.FindRepo(AppContext.BaseDirectory);

    static WaterQuery Query(TestWorlds.Placed s, CaveBrook[]? brooks = null) =>
        new WaterQuery(s.W, s.Detail, NearField.Lines(s.W), brooks, s.Field.LiquidPools());

    internal static int DeepSea(TestWorlds.Placed s)
    {
        var w = s.W;
        int n = w.Config.Size;
        float cm = w.Config.CellMeters;
        int sea = -1;
        for (int c = 0; c < n * n && sea < 0; c++) if (w.Sea[c] && s.Detail.Sample(c % n * cm, c / n * cm) < -2) sea = c;
        return sea;
    }

    internal static int InnerLake(TestWorlds.Placed s)
    {
        var w = s.W;
        int n = w.Config.Size;
        int lake = -1;
        for (int y = 1; y < n - 1 && lake < 0; y++)
            for (int x = 1; x < n - 1 && lake < 0; x++)
            {
                int id = LakeSheet.At(new WorldLakes(w), x, y);
                if (id < 0 || WaterQuery.LakeSwell(w.Config, w.Water.Lakes[id]) > 0) continue;
                bool inner = true;
                for (int j = -1; j <= 1; j++)
                    for (int i = -1; i <= 1; i++)
                        inner &= w.Water.Lake((y + j) * n + x + i) == id && WaterQuery.LakeHeight(w, x + i, y + j) == WaterQuery.LakeHeight(w, x, y);
                if (inner) lake = y * n + x;
            }
        return lake;
    }

    static IEnumerable<(RiverLine Line, int K, float Top, WaterSample Sample)> RiverHits(TestWorlds.Placed s, WaterQuery q)
    {
        foreach (var l in NearField.Lines(s.W))
            for (int k = WaterQuery.SlopeReach; k + WaterQuery.SlopeReach < l.X.Length; k += 5)
            {
                if (Array.Exists(l.Lip, a => Math.Abs(a - k) <= 1)) continue;
                float top = l.S[k] + WaterQuery.RiverLift;
                var r = q.Sample(l.X[k], l.Z[k], 0, top);
                if (r.Kind == WaterQuery.River) yield return (l, k, top, r);
            }
    }

    [Fact]
    public void SamplesEachLiquidKind()
    {
        var s = Mini.Main.With("deep sea, an inner lake, a liquid pool and a river the query calls a river", p => DeepSea(p) >= 0 && InnerLake(p) >= 0 && p.Field.LiquidPools().Length > 0 && RiverHits(p, Query(p)).Any());
        var w = s.W;
        var q = Query(s);
        int n = w.Config.Size;
        float cm = w.Config.CellMeters;

        const float tall = 1.8f;
        static WaterArrays Water(TestWorlds.Placed p, CaveBrook[] brooks) => new(WaterParts.Of(p.W, p.Detail.Arrays, brooks), p.Detail.Arrays);
        static bool Touches(TestWorlds.Placed p, WaterArrays water, float x, float z, float foot) => WaterQuery.Touches(p.Detail.Cells, water, x, z, p.Detail.Sample(x, z), foot, tall);
        var water = Water(s, CaveBrooks.Build(w, s.Detail, s.Edits, s.Graphs));
        float clear = 1 + WaterSwell.PeakAmplitude(WaterSwell.Sea);
        void Wades(float x, float z, float top)
        {
            Assert.True(Touches(s, water, x, z, top - 0.5f), $"a figure wading at {x},{z} adds no wake");
            Assert.False(Touches(s, water, x, z, top + clear), $"a figure {clear} m over the water at {x},{z} adds a wake");
        }
        int peak = Array.IndexOf(w.Height, w.Height.Max());
        Assert.False(Touches(s, water, peak % n * cm, peak / n * cm, w.Height[peak]), "a figure on the highest ground adds a wake");

        int sea = DeepSea(s);
        Assert.True(sea >= 0, "no deep sea cell");
        Wades(sea % n * cm, sea / n * cm, WaterQuery.SeaLevel);
        var a = q.Sample(sea % n * cm, sea / n * cm, 3.7f);
        Assert.Equal(WaterQuery.Sea, a.Kind);
        Assert.Equal(WaterQuery.SeaLevel, a.Surface - a.Swell, 4);
        Assert.True(a.Depth > 0);

        int lake = InnerLake(s);
        Assert.True(lake >= 0, "no inner lake cell");
        float level = WaterQuery.LakeHeight(w, lake % n, lake / n);
        Wades(lake % n * cm, lake / n * cm, level);
        var b = q.Sample(lake % n * cm, lake / n * cm, 0, level);
        Assert.Equal(WaterQuery.Lake, b.Kind);
        Assert.Equal(level, b.Surface, 3);
        Assert.Equal(w.Water.Lakes[LakeSheet.At(new WorldLakes(w), lake % n, lake / n)].Liquid, b.Liquid);

        int hits = 0;
        foreach (var (l, k, top, r) in RiverHits(s, q))
        {
            hits++;
            Wades(l.X[k], l.Z[k], top);
            Assert.Equal(top, r.Surface, 3);
            Assert.Equal(l.Liquid, r.Liquid);
            float fx = l.X[k + 1] - l.X[k - 1], fz = l.Z[k + 1] - l.Z[k - 1];
            Assert.True(r.FlowX * fx + r.FlowZ * fz > 0, $"river flow runs upstream at {l.X[k]},{l.Z[k]}");
        }
        Assert.True(hits > 0, "no river sample");

        var pools = s.Field.LiquidPools();
        Assert.NotEmpty(pools);
        var p = pools[0];
        int m = Array.IndexOf(p.Wet, true);
        var c2 = q.Sample(p.NodeX(m % p.Nx), p.NodeZ(m / p.Nx), 0, p.Level);
        Assert.Equal(WaterQuery.Pool, c2.Kind);
        Assert.Equal(p.Level, c2.Surface);
        Assert.Equal(p.Level - p.Ground[m], c2.Depth, 4);
        Assert.True(WaterQuery.Touches(p.Record(), p.NodeX(m % p.Nx), p.NodeZ(m / p.Nx), p.Level - 0.5f, tall));
        Assert.False(WaterQuery.Touches(p.Record(), p.NodeX(m % p.Nx), p.NodeZ(m / p.Nx), p.Level + 2, tall));

        static CaveBrook[] Brooks(TestWorlds.Placed p) => CaveBrooks.Build(p.W, p.Detail, p.Edits, p.Graphs);
        var cave = Mini.Halls.With("a drawn cave brook", p => Brooks(p).Any(x => WaterQuery.Drawn(x) >= 3));
        var brooks = Brooks(cave);
        var brook = brooks.First(x => WaterQuery.Drawn(x) >= 3);
        int o = CaveBrook.Stride;
        var d = Query(cave, brooks).Sample(brook.Points[o], brook.Points[o + 2], 0, brook.Points[o + 1]);
        Assert.Equal(WaterQuery.Brook, d.Kind);
        Assert.Equal(brook.Points[o + 1], d.Surface, 4);
        Assert.Equal(CaveBrooks.DepthM, d.Depth);
        var under = Water(cave, brooks);
        for (int k = 0; k < WaterQuery.Drawn(brook); k++)
            Assert.True(Touches(cave, under, brook.Points[k * o], brook.Points[k * o + 2], brook.Points[k * o + 1] - CaveBrooks.DepthM), $"a figure wading at brook row {k} adds no wake");
    }

    [Fact]
    public void SeaMouthsMarkThePlumeAndHideTheSeaUnderTheRibbon()
    {
        var w = Mini.Isle.Ground("a river mouth", g => WaterQuery.Mouths(g).Count > 0);
        var mouths = WaterQuery.Mouths(w);
        Assert.NotEmpty(mouths);
        var plume = WaterQuery.Plume(w, mouths);
        int n = w.Config.Size;
        float cm = w.Config.CellMeters;
        Assert.Equal(n * n * 4, plume.Length);
        foreach (var m in mouths)
        {
            int x = Math.Clamp((int)Math.Round(m.X / cm), 0, n - 1), y = Math.Clamp((int)Math.Round(m.Z / cm), 0, n - 1);
            Assert.True(plume[(y * n + x) * 4 + 2] > 128, $"mouth at {m.X:F0},{m.Z:F0} has no plume");
        }
        for (int c = 0; c < n * n; c++)
            if (w.Sea[c]) Assert.Equal(0, plume[c * 4 + 3]);
        RibbonEndsUnderThePlume(w, mouths, plume);
        var tiles = new TileAtlas(n, cm, i => WaterQuery.PlumeTile(plume, i));
        var atlas = new int[tiles.Side * tiles.Side];
        tiles.Fill((at, i) => atlas[at] = BitConverter.ToInt32(plume, 4 * i));
        int still = BitConverter.ToInt32(new byte[] { 128, 128, 0, 0 }, 0), t = tiles.Tile;
        for (int c = 0; c < n * n; c++)
        {
            int x = c % n, y = c / n, s = (int)tiles.Table[y / t * tiles.Across + x / t] - 1;
            int held = s < 0 ? still : atlas[(s / tiles.Per * (t + 1) + y % t) * tiles.Side + s % tiles.Per * (t + 1) + x % t];
            Assert.True(held == BitConverter.ToInt32(plume, 4 * c), $"cell {x},{y} lost its plume");
        }
        Assert.InRange(tiles.Held, 1, tiles.Table.Length - 1);
        foreach (float rainMm in new[] { 2e5f, 1e6f }) BanksStopAtTheOpenSea(rainMm);
        BedRunsOutToTheSeaFloor();
    }

    static void RibbonEndsUnderThePlume(GeneratedWorld w, List<WaterQuery.Mouth> mouths, byte[] plume)
    {
        int n = w.Config.Size;
        float cm = w.Config.CellMeters, lift = WaterSwell.PlumeLift;
        var detail = new TerrainDetail(w);
        var lines = NearField.Lines(w);
        var query = new WaterQuery(w, detail, lines, null, Array.Empty<LiquidPool>());
        foreach (var m in mouths)
        {
            float x = m.X + 0.5f * cm * m.DirX, z = m.Z + 0.5f * cm * m.DirZ;
            int ix = (int)MathF.Floor(x / cm), iz = (int)MathF.Floor(z / cm);
            float u = x / cm - ix, v = z / cm - iz;
            float At(int dx, int dz) => plume[4 * ((iz + dz) * n + ix + dx) + 2] / 255f;
            float drawn = lift * ((At(0, 0) * (1 - u) + At(1, 0) * u) * (1 - v) + (At(0, 1) * (1 - u) + At(1, 1) * u) * v);
            var s = query.Sample(x, z, 0);
            Assert.True(drawn > 0.1f && s.Kind == WaterQuery.Sea && Math.Abs(s.Surface - s.Swell - drawn) < 0.01f, $"the water at the mouth {m.X:F0},{m.Z:F0} stands at {s.Surface - s.Swell:F2}, but it is drawn at {drawn:F2}");
        }
        var parts = WaterParts.Of(w, detail.Arrays, Array.Empty<CaveBrook>());
        int hidden = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            var line = parts.Lines[i];
            if (!line.Sea) continue;
            float along = 0, coast = 0.5f * (line.FadeTo + line.End);
            for (int k = 1; k < lines[i].X.Length; k++)
            {
                along += MathF.Sqrt(MathF.Pow(lines[i].X[k] - lines[i].X[k - 1], 2) + MathF.Pow(lines[i].Z[k] - lines[i].Z[k - 1], 2));
                int c = NearField.CellOf(lines[i].X[k], lines[i].Z[k], cm, n);
                if (along < line.FadeFrom || along >= coast || w.Sea[c]) continue;
                hidden++;
                Assert.True(plume[4 * c + 3] >= 250, $"the sea is drawn under river {i} at {lines[i].X[k]:F0},{lines[i].Z[k]:F0}, cover {plume[4 * c + 3]}");
            }
        }
        Assert.True(hidden > 0, "no river reaches the sea");
    }

    static void BanksStopAtTheOpenSea(float rainMm)
    {
        const float cm = Sandbox.CellMeters, shore = 160f, mid = 132f, landM = 3f;
        var box = Sandbox.Ground((x, z) => x >= shore ? -1f - 0.02f * (x - shore) : landM + 0.03f * (shore - x) + 0.05f * Math.Abs(z - mid), "temperate-forest", (x, _) => x >= shore, rainMm);
        int n = box.Size, first = (int)(shore / cm) + 2;
        Assert.Contains(box.W.Water.Rivers, r => r.Cells.Zip(r.Surface).Any(k => !box.W.Sea[k.First] && k.Second > 2f && k.First % n >= first - 3));
        GravelOnATidalBedIsCaught(box.W);
        for (int z = 1; z < n - 2; z++)
            for (int x = first; x < n - 2; x++)
                Assert.True(box.Detail.HeightAt(x + 0.5f, z + 0.5f) <= 0, $"rain {rainMm}: a river bank stands {box.Detail.HeightAt(x + 0.5f, z + 0.5f):F2} m out of the open sea at {x},{z}");
    }

    readonly struct WaterSheet : IWaterSink
    {
        public readonly List<WaterVertex> V = new();
        public readonly List<(int A, int B, int C)> T = new();
        public readonly List<WaterFoot> Feet = new();
        public WaterSheet() { }
        public int Vertices => V.Count;
        public void Add(in WaterVertex v) => V.Add(v);
        public void Triangle(int a, int b, int c, bool over) => T.Add((a, b, c));
        public void Foot(in WaterFoot f) => Feet.Add(f);

        public IEnumerable<int> Rows()
        {
            for (int i = 0; i + 1 < V.Count; i++)
                if (V[i].U == -1 && V[i + 1].U == 1 && V[i].Curt.Z == 0 && V[i + 1].Curt.Z == 0 && V[i].Reach.Z == V[i + 1].Reach.Z) yield return i;
        }

        public (Vector3, Vector3) Edge(int a, int b)
        {
            Vector3 p = new(V[a].X, V[a].Y, V[a].Z), q = new(V[b].X, V[b].Y, V[b].Z);
            return p.X < q.X || p.X == q.X && p.Z < q.Z ? (p, q) : (q, p);
        }
    }

    static List<(int Level, float X, float Z)> MixedNodes(float worldM, int least)
    {
        var nodes = new List<(int, float, float)>();
        void Split(int level, int x, int z)
        {
            float size = NearField.NodeSize(level);
            if (x * size >= worldM || z * size >= worldM) return;
            if (level == least || level < 7 && (x * 7 + z * 3 + level) % 3 == 0) { nodes.Add((level, x * size, z * size)); return; }
            for (int k = 0; k < 4; k++) Split(level - 1, 2 * x + (k & 1), 2 * z + (k >> 1));
        }
        int root = 0;
        while (NearField.NodeSize(root) < worldM) root++;
        Split(root, 0, 0);
        return nodes;
    }

    static void GroundJustUnderALakeHoldsItsWater(GeneratedWorld shared)
    {
        var w = ShedTests.Copy(shared);
        w.Height = [.. shared.Height];
        int n = w.Config.Size;
        int Lake(int i) => Enumerable.Range(0, 8).Select(k => w.Water.Lake(i + Grid.DY[k] * n + Grid.DX[k])).Max();
        int cell = Enumerable.Range(n + 1, n * (n - 2) - 2).First(i => i % n > 0 && i % n < n - 1 && !w.Sea[i] && !w.Water.IsRiver[i] && WaterQuery.LakeOf(w.Water, i) < 0 && Lake(i) >= 0);
        float was = w.Height[cell];
        w.Height[cell] = w.Water.Lakes[Lake(cell)].Level - 0.4f * WaterQuery.LakeLift;
        var e = new List<string>();
        WorldChecks.CheckBedGround(w, w.Ground, e);
        Assert.Equal(was, shared.Height[cell]);
        Assert.DoesNotContain(e, x => x.Contains("without its water"));
    }

    static void BedRunsOutToTheSeaFloor()
    {
        const float run = 2f, most = 0.35f, shore = 160f, mid = 132f;
        var box = Sandbox.Ground((x, z) => x >= shore ? -1f - 0.02f * (x - shore) : 0.7f + 0.02f * (shore - x) + 0.05f * Math.Abs(z - mid), "temperate-forest", (x, _) => x >= shore, 1e5f);
        var w = box.W;
        var detail = box.Detail;
        int n = w.Config.Size, mouths = 0;
        float cm = w.Config.CellMeters;
        foreach (var l in NearField.Lines(w))
        {
            int last = l.X.Length - 1, coast = last;
            bool AtSea(int k) => w.Sea[NearField.CellOf(l.X[k], l.Z[k], cm, n)];
            if (!AtSea(last)) continue;
            mouths++;
            while (coast > 0 && AtSea(coast - 1)) coast--;
            var bed = new List<float>();
            float to = 0, a = 0;
            for (int k = last; k > 0 && (k >= coast || to < 40f); k--)
            {
                float dx = l.X[k - 1] - l.X[k], dz = l.Z[k - 1] - l.Z[k], len = MathF.Sqrt(dx * dx + dz * dz);
                if (k < coast) to += len;
                for (; a < len; a++) bed.Add(detail.Sample(l.X[k] + dx / len * a, l.Z[k] + dz / len * a) - Math.Max(0, l.S[k] + (l.S[k - 1] - l.S[k]) * a / len));
                a -= len;
            }
            for (int i = (int)run; i < bed.Count; i++)
                Assert.True(bed[i] - bed[i - (int)run] <= most, $"the bed at the mouth {l.X[coast]:F0},{l.Z[coast]:F0} drops {bed[i] - bed[i - (int)run]:F2} m over {run} m");
        }
        Assert.True(mouths > 0, "no river reaches the sea");
    }

    static void GravelOnATidalBedIsCaught(GeneratedWorld w)
    {
        var e = new List<string>();
        WorldChecks.CheckBedGround(w, w.Ground, e);
        Assert.Empty(e);
        var ground = w.Ground.Dense();
        var level = WaterQuery.LevelGrid(w);
        int gravel = w.Materials.GroundTable().IndexOf(w.Materials.Find("gravel"));
        for (int i = 0; i < ground.Length; i++) if (level[i] > 0) ground[i] = (byte)gravel;
        WorldChecks.CheckBedGround(w, SparseBytes.Of(ground, w.Config.Size, w.Config.CellMeters), e);
        Assert.Contains("not sand like the sea bed", Assert.Single(e));
    }

    [Fact]
    public void WaterMeshesOfMixedLevelsMeet()
    {
        var s = Mini.Main.With("an inner lake and a river with a stored fall", p => InnerLake(p) >= 0 && NearField.Lines(p.W).Exists(l => l.Lip.Length > 0));
        var w = s.W;
        int n = w.Config.Size;
        float cm = w.Config.CellMeters, worldM = n * cm;
        var ground = s.Detail.Cells;
        var brooks = CaveBrooks.Build(w, s.Detail, s.Edits, s.Graphs);
        var parts = WaterParts.Of(w, s.Detail.Arrays, brooks);
        var water = new WaterArrays(parts, s.Detail.Arrays);

        var lines = NearField.Lines(w);
        Assert.Equal(lines.Count, parts.Lines.Length);
        int fades = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            var knots = new List<int>();
            for (int k = 1; k < lines[i].X.Length; k++) if (Array.IndexOf(lines[i].Lip, k - 1) >= 0 || NearField.StepFall(lines[i], k, out _, out _, out _, out _, out _)) knots.Add(k);
            Assert.Equal(knots, parts.Falls.Skip(parts.Lines[i].Fall).Take(parts.Lines[i].Falls).Select(f => f.Knot));
            Assert.Equal(lines[i].X.Length, parts.Lines[i].Knots);
            var line = parts.Lines[i];
            Assert.InRange(line.Drawn, 1, line.Knots - 1);
            if (!line.Mouth || line.MouthY == WaterQuery.SeaLevel) continue;
            fades++;
            Assert.InRange(line.FadeTo, line.FadeFrom, line.Total);
            for (int k = line.Drawn; k < line.Knots; k++)
                Assert.Equal(line.MouthY + WaterQuery.LakeLift, WaterQuery.LakeHeight(w, (int)MathF.Round(lines[i].X[k] / cm), (int)MathF.Round(lines[i].Z[k] / cm)), 0.01f);
        }
        Assert.True(fades > 0, "no river fades out under a lake");
        GroundJustUnderALakeHoldsItsWater(w);

        WaterSheet Mesh(IEnumerable<(int Level, float X, float Z)> nodes, bool scaled)
        {
            var to = new WaterSheet();
            foreach (var (level, x, z) in nodes)
            {
                float step = NearField.NodeStep(level);
                var box = WaterBox.Of(x, z, NearField.NodeSize(level), worldM);
                var scale = scaled ? new WaterScale { RowM = 0.5f * step, PxPerM = 10.8f / step, CurtainPx = 6, LipPx = 1.5f, MistPx = 4 } : WaterScale.Full;
                WaterMesh.Rivers(ground, water, box, scale, ref to);
                WaterMesh.Brooks(ground, water, box, scale, ref to);
            }
            return to;
        }
        static List<int> Triangles(WaterSheet m) => m.T.Select(t => HashCode.Combine(m.V[t.A], m.V[t.B], m.V[t.C])).Order().ToList();
        static HashSet<(Vector3, Vector3)> Open(WaterSheet m)
        {
            var uses = new Dictionary<(Vector3, Vector3), int>();
            foreach (var (a, b, c) in m.T)
                foreach (var e in new[] { m.Edge(a, b), m.Edge(b, c), m.Edge(c, a) }) uses[e] = uses.GetValueOrDefault(e) + 1;
            return m.Rows().Select(i => m.Edge(i, i + 1)).Where(e => uses.GetValueOrDefault(e) == 1).ToHashSet();
        }

        var nodes = MixedNodes(worldM, 1);
        var whole = Mesh(new[] { (20, 0f, 0f) }, false);
        Assert.NotEmpty(whole.Feet);
        Assert.Equal(Triangles(whole), Triangles(Mesh(nodes, false)));
        var mixed = Mesh(nodes, true);
        Assert.InRange(mixed.T.Count, 1, whole.T.Count - 1);
        Assert.Equal(Open(whole).OrderBy(e => e.Item1.X), Open(mixed).OrderBy(e => e.Item1.X));
        var sheets = new List<WaterSheet> { mixed };
        for (int i = 0; i < lines.Count; i++)
            foreach (var fall in parts.Falls.Skip(parts.Lines[i].Fall).Take(parts.Lines[i].Falls))
            {
                float x = lines[i].X[fall.Knot], z = lines[i].Z[fall.Knot], dx = lines[i].X[fall.Knot - 1] - x, dz = lines[i].Z[fall.Knot - 1] - z, size = NearField.NodeSize(6);
                bool wide = Math.Abs(dx) > Math.Abs(dz);
                sheets.Add(Mesh(new[] { 0, size }.Select(side => wide ? (6, x + 0.5f * dx - side, z - 0.5f * size) : (6, x - 0.5f * size, z + 0.5f * dz - side)), true));
            }
        foreach (var sheet in sheets)
        {
            var rows = new Dictionary<(Vector3, Vector3), (WaterVertex, WaterVertex)>();
            foreach (int i in sheet.Rows())
            {
                var row = (sheet.V[i], sheet.V[i + 1]);
                if (!rows.TryAdd(sheet.Edge(i, i + 1), row)) Assert.Equal(rows[sheet.Edge(i, i + 1)], row);
            }
            Assert.True(rows.Count < sheet.Rows().Count());
        }

        var lakes = new GroundLakes<NearArrays, WaterArrays>(ground, water);
        for (int c = 0; c < n * n; c++) Assert.Equal(WaterQuery.LakeHeight(w, c % n, c / n), LakeSheet.Height(lakes, c % n, c / n));
        foreach (var (level, x0, z0) in MixedNodes(worldM, 2))
        {
            float size = NearField.NodeSize(level), quad = size / 32;
            var sheet = new WaterSheet();
            LakeSheet.Sheet(lakes, x0, z0, quad, 32, ref sheet);
            var hits = new Dictionary<int, int>();
            foreach (var (a, b, c) in sheet.T)
            {
                WaterVertex p = sheet.V[a], q = sheet.V[b], r = sheet.V[c];
                for (int j = (int)MathF.Ceiling(Math.Min(p.Z, Math.Min(q.Z, r.Z)) / cm - 0.01f); j <= Math.Max(p.Z, Math.Max(q.Z, r.Z)) / cm; j++)
                    for (int i = (int)MathF.Ceiling(Math.Min(p.X, Math.Min(q.X, r.X)) / cm - 0.01f); i <= Math.Max(p.X, Math.Max(q.X, r.X)) / cm; i++)
                    {
                        float x = i * cm + 0.013f, z = j * cm + 0.027f, area = (q.X - p.X) * (r.Z - p.Z) - (q.Z - p.Z) * (r.X - p.X);
                        float u = ((x - p.X) * (r.Z - p.Z) - (z - p.Z) * (r.X - p.X)) / area, v = ((q.X - p.X) * (z - p.Z) - (q.Z - p.Z) * (x - p.X)) / area;
                        if (u < 0 || v < 0 || u + v >= 1) continue;
                        hits[j * n + i] = hits.GetValueOrDefault(j * n + i) + 1;
                    }
            }
            Assert.All(hits.Values, k => Assert.Equal(1, k));
            if (quad > cm) continue;
            for (int j = (int)MathF.Ceiling(z0 / cm - 0.001f); j < Math.Min(n, (z0 + size) / cm - 0.01f); j++)
                for (int i = (int)MathF.Ceiling(x0 / cm - 0.001f); i < Math.Min(n, (x0 + size) / cm - 0.01f); i++)
                    Assert.Equal(WaterQuery.LakeHeight(w, i, j) != float.MinValue, hits.ContainsKey(j * n + i));
        }
    }

    [Fact]
    public void CpuSwellMatchesShaderSwell()
    {
        var run = ShaderSwell();
        var parms = new[] { WaterSwell.Sea, WaterSwell.Lake };
        for (int k = 0; k < 6000; k++)
        {
            var p = parms[k & 1];
            float x = k * 3.71f - 4000, z = 2500 - k * 1.93f, t = k * 0.137f, depth = (k * 7 % 400) * 0.05f + 0.01f;
            float da = k * 0.61f, wa = k * 1.37f;
            float dirX = MathF.Cos(da), dirZ = MathF.Sin(da), wayX = MathF.Cos(wa), wayZ = MathF.Sin(wa);
            float spacing = new[] { 0.5f, 1f, 2f, 4f }[k / 2 % 4], sd = depth / WaterSwell.ShaderShoreSlope;
            float h = WaterSwell.Sample(p, x, z, t, depth, sd, dirX, dirZ, wayX, wayZ, spacing, WaterQuery.SwellLo, out float gx, out float gz, out float crest);
            var g = (float[])run.Invoke(null, new object[] { p.Height, p.Length, p.ShorePeriod, p.ShoreHeight, x, z, t, depth, sd, dirX, dirZ, wayX, wayZ, spacing, WaterQuery.SwellLo })!;
            float e = Math.Max(Math.Max(Math.Abs(h - g[0]), Math.Abs(crest - g[3])), Math.Max(Math.Abs(gx - g[1]), Math.Abs(gz - g[2])) / (1 + Math.Abs(gx) + Math.Abs(gz)));
            Assert.True(e < 2e-3f, $"cpu {h} {gx} {gz} {crest} vs shader {g[0]} {g[1]} {g[2]} {g[3]} at {x},{z} t {t} depth {depth}");
        }
    }

    static MethodInfo ShaderSwell()
    {
        var shader = File.ReadAllText(Path.Combine(Repo, "unity", "Assets", "Viewer", "Shaders", "Water.shader"));
        int a = shader.IndexOf("float SwWave(", StringComparison.Ordinal), b = shader.IndexOf("float2 ShoreWay(", StringComparison.Ordinal);
        Assert.True(a >= 0 && b > a, "shader swell functions not found");
        Assert.DoesNotMatch(@"\bway\s*\*\s*\(?\s*(GustDrift \* )?(t|StabbyTime)\b", shader);
        string body = shader[a..b];
        foreach (var v in new[] { "dg", "dwa", "dwb", "dka", "dkb", "dm", "ds" }) body = body.Replace(", " + v + ")", ", out " + v + ")");
        body = body.Replace("UNITY_BRANCH", "").Replace("UNITY_UNROLL", "");
        body = Regex.Replace(body, @"\bfloat(\w*)\s+(\w+)\(", "public static float$1 $2(");
        string consts = Regex.Replace(WaterSwell.Hlsl(), @"^#.*$", "", RegexOptions.Multiline);
        consts = Regex.Replace(consts, @"static const (\w+) (\w+)\[\d+\] = \{", "public static readonly $1[] $2 = {");
        consts = Regex.Replace(consts, @"static const float2 (\w+) =", "public static readonly float2 $1 =");
        var lean = Regex.Match(shader, @"static const float SwLeanPx = [^;]*;");
        Assert.True(lean.Success, "shader far lean constants not found");
        consts += Regex.Replace(lean.Value, @"\b(SwLean|SwFarCut) = [\d.]+", "$1 = 0") + "\n";
        consts = consts.Replace("static const", "public const");
        string code = Literals(consts + body);
        code = Regex.Replace(code, @"(?<![\w.])float2\(", "new float2(");
        string prelude = @"
using System;
public struct float2 { public float x, y; public float2(float a, float b) { x = a; y = b; }
  public static implicit operator float2(float v) => new float2(v, v);
  public static float2 operator +(float2 a, float2 b) => new float2(a.x + b.x, a.y + b.y);
  public static float2 operator -(float2 a, float2 b) => new float2(a.x - b.x, a.y - b.y);
  public static float2 operator -(float2 a) => new float2(-a.x, -a.y);
  public static float2 operator *(float2 a, float2 b) => new float2(a.x * b.x, a.y * b.y);
  public static float2 operator /(float2 a, float2 b) => new float2(a.x / b.x, a.y / b.y); }
public struct float4 { public float x, y, z, w; }
public static class S {
  const float TWO_PI = 6.28318530718f;
  static float frac(float v) => v - MathF.Floor(v);
  static float abs(float v) => MathF.Abs(v);
  static float saturate(float v) => Math.Clamp(v, 0f, 1f);
  static float min(float a, float b) => MathF.Min(a, b);
  static float max(float a, float b) => MathF.Max(a, b);
  static float pow(float a, float b) => MathF.Pow(a, b);
  static float sqrt(float v) => MathF.Sqrt(v);
  static float dot(float2 a, float2 b) => a.x * b.x + a.y * b.y;
  static float smoothstep(float a, float b, float v) { float u = saturate((v - a) / (b - a)); return u * u * (3 - 2 * u); }
  public static float[] Run(float ph, float pl, float pp, float pw, float x, float z, float t, float d, float sd, float dx, float dz, float wx, float wz, float s, float lo)
  {
    float h = Swell(new float4 { x = ph, y = pl, z = pp, w = pw }, new float2(x, z), t, d, sd, new float2(dx, dz), new float2(wx, wz), s, lo, out float2 g, out float c);
    return new[] { h, g.x, g.y, c };
  }
";
        string src = prelude + code + "\n}\n";
        var refs = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(f => MetadataReference.CreateFromFile(f));
        var comp = CSharpCompilation.Create("ShaderSwell", new[] { CSharpSyntaxTree.ParseText(src) }, refs, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var ms = new MemoryStream();
        var res = comp.Emit(ms);
        Assert.True(res.Success, string.Join("\n", res.Diagnostics.Where(x => x.Severity == DiagnosticSeverity.Error)) + "\n" + src);
        return Assembly.Load(ms.ToArray()).GetType("S")!.GetMethod("Run")!;
    }

    static string Literals(string s) => Regex.Replace(s, @"(?<![\w.])(\d+\.\d*(?:e-?\d+)?|\d+e-?\d+)(?![\w.])", "$1f");
}
