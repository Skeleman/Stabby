using Xunit.Abstractions;
using System.Text.Json;
using Stabby.Content;
using Stabby.World;

namespace Stabby.World.Tests;

[Trait("Area", "Caves")]
public class CaveTests : IClassFixture<CaveTests.Samples>
{
    public sealed class Samples
    {
        public Samples() => _ = (Mini.Halls.All, Mini.HotCaves.All, Mini.ReferenceHalls.All, Mini.ReferenceHotCaves.All);
    }

    readonly ITestOutputHelper output;

    public CaveTests(ITestOutputHelper output) => this.output = output;

    static readonly string Root = ContentLoader.FindContentRoot(AppContext.BaseDirectory);
    static readonly List<BiomeDef> Biomes = ContentLoader.LoadBiomes(Root);
    static readonly MaterialLibrary Materials = ContentLoader.LoadMaterials(Root);
    static readonly CaveLibrary Caves = ContentLoader.LoadCaves(Root);
    static readonly ObjectLibrary Objects = ContentLoader.LoadObjects(Root, Biomes.Select(b => b.Id).ToList());

    static (TestWorlds.Placed, ObjectField, ObjectInstance) FindCrystal()
    {
        var s = Faceted.Value;
        var field = s.Field;
        int across = field.ChunksAcross;
        foreach (var c in TestSeeds.CaveChunks(s.Edits, field, x => x.Shape == FeatureEdit.CrystalCell).Concat(TestSeeds.CaveChunks(s.Edits, field, x => true)))
            foreach (var o in field.CaveChunk(c % across, c / across))
                if (s.W.Objects.Objects[o.Def].Placement.Cave == ObjectField.CaveCrystal) return (s, field, o);
        throw new Xunit.Sdk.XunitException("no crystal");
    }

    static readonly Lazy<TestWorlds.Placed> Branched = new(() => Sandbox.Tunnels(chambers: true, rock: (RockKind.Limestone, 200f, 180f, 110f)).Place);
    static readonly Lazy<TestWorlds.Placed> Bridged = new(() => Sandbox.Hall().Place);
    static readonly Lazy<TestWorlds.Placed> Sunk = new(() => Sandbox.Sink(seed: 4).Place);
    static readonly Lazy<TestWorlds.Placed> Sprung = new(() => Enumerable.Range(1, 16).Select(k => Sandbox.Spring(seed: (ulong)k).Place)
        .FirstOrDefault(s => CaveBrooks.Build(s.W, s.Detail, s.Edits, s.Graphs).Any(b => b.End == CaveBrook.Spring && LeavesItsMouth(s, b)))
        ?? throw new Xunit.Sdk.XunitException("no spring sandbox seed 1-16 has a spring brook leaving its mouth"));
    static readonly Lazy<TestWorlds.Placed> Molten = new(() => Sandbox.Tunnels(chambers: true, obsidian: true, rainMm: 600f, seaTempC: 25f).Place);
    static readonly Lazy<TestWorlds.Placed> Faceted = new(() => Sandbox.Tunnels(chambers: true, crystal: true).Place);

    static (TestWorlds.Placed, CaveGraph) Find(Lazy<TestWorlds.Placed> box, Func<CaveGraph, bool> pick)
    {
        var s = box.Value;
        return (s, s.Graphs.First(pick));
    }

    static List<string> Check(TestWorlds.Placed s, FeatureEdit[] edits, CaveGraph[] graphs)
    {
        var e = new List<string>();
        WorldChecks.CheckCaves(s.W, s.Detail, edits, graphs, e);
        return e;
    }

    [Fact]
    public void SeedsGrowEveryClassAndPass()
    {
        var worlds = Mini.Each(Mini.ReferenceHalls, Mini.ReferenceHotCaves).ToArray();
        var seen = worlds.SelectMany(x => x.Place.Graphs).Select(g => g.Class).ToHashSet();
        foreach (var c in Caves.Classes) Assert.Contains(c.Id, seen);
        var s = Mini.ReferenceHalls.With("a hall cave with three mouths and a bridge", p => BridgedHall(p) != null);
        Assert.Empty(Check(s, s.Edits, s.Graphs));
        Assert.All(s.Graphs.Where(g => g.Class == "hall"), g => Assert.True(g.Nodes.Count(n => n.Entrance) >= 2));
        var e = new List<string>();
        var fed = new List<(TestWorlds.Placed Place, CaveBrook Brook)>();
        foreach (var (name, p) in worlds)
        {
            var brooks = CaveBrooks.Build(p.W, p.Detail, p.Edits, p.Graphs);
            WorldChecks.CheckCaveBrooks(p.W, p.Graphs, p.Edits, brooks, null, e, p.Detail);
            WorldChecks.CheckCaveBrookBanks(p.W, p.Detail, p.Edits, p.Graphs, brooks, e);
            Assert.True(e.Count == 0, $"{name}: {string.Join("; ", e)}");
            foreach (var b in brooks) if (b.End == CaveBrook.Pool && b.Source == CaveBrook.Wall) fed.Add((p, b));
        }
        var (box, brook) = fed[0];
        var low = (FeatureEdit[])box.Edits.Clone();
        low[Array.FindIndex(low, f => CaveBrooks.WallHole(f) && f.Ay == brook.LipY)].Ay -= brook.HeadLevel - brook.Points[(brook.Rows - 1) * CaveBrook.Stride + 1] + 1f;
        WorldChecks.CheckCaveBrooks(box.W, box.Graphs, low, CaveBrooks.Build(box.W, box.Detail, low, box.Graphs), null, e);
        Assert.DoesNotContain(e, m => m.Contains("flows uphill"));
    }

    static CaveGraph? BridgedHall(TestWorlds.Placed p) => p.Graphs.FirstOrDefault(g => g.Class == "hall" && g.Nodes.Count(n => n.Entrance) >= 3 && p.Edits.Any(x => x.Shape == FeatureEdit.Bridge && Features.TileOf(x, p.W.Config.CellMeters) == g.Tile));

    [Fact]
    public void LabyrinthDarkensAwayFromMouths()
    {
        var s = Mini.HotCaves.With("a labyrinth", p => p.Graphs.Any(g => g.Class == "labyrinth"));
        var g = s.Graphs.First(x => x.Class == "labyrinth");
        var reach = CaveLight.Distances(s.Edits, s.Graphs, s.W.Objects, s.Sites);
        float cm = s.W.Config.CellMeters, far = 0f, r = 0f;
        bool mouth = false;
        for (int q = 0; q < s.Edits.Length; q++)
        {
            var e = s.Edits[q];
            if (!CaveLight.Lit(e) || Features.TileOf(e, cm) != g.Tile) { if (!CaveLight.Lit(e)) Assert.Equal(0f, reach[2 * q] + reach[2 * q + 1]); continue; }
            Assert.True(reach[2 * q] < CaveLight.Unlit && reach[2 * q + 1] < CaveLight.Unlit);
            mouth |= reach[2 * q] == 0f || reach[2 * q + 1] == 0f;
            if (Math.Max(reach[2 * q], reach[2 * q + 1]) > far) { far = Math.Max(reach[2 * q], reach[2 * q + 1]); r = e.R; }
        }
        Assert.True(mouth);
        Assert.True(far > 4f * r, $"deepest point {far:F0} m from a mouth, tunnel R {r:F0} m");

        var d = Mini.Main.With("a dungeon linked to a cave", p => p.Graphs.Any(DungeonLinks.IsLink));
        var bare = (FeatureEdit[])d.Edits.Clone();
        for (int q = 0; q < bare.Length; q++)
            if (bare[q].VaultCarve) bare[q] = default;
        float[] own = CaveLight.Distances(d.Edits, null, d.W.Objects, d.Sites), all = CaveLight.Distances(d.Edits, d.Graphs, d.W.Objects, d.Sites), old = CaveLight.Distances(bare, d.Graphs, d.W.Objects, d.Sites);
        int mouths = 0;
        for (int q = 0; q < d.Edits.Length; q++)
        {
            var e = d.Edits[q];
            if (!e.VaultCarve)
            {
                Assert.Equal(BitConverter.SingleToInt32Bits(old[2 * q]), BitConverter.SingleToInt32Bits(all[2 * q]));
                Assert.Equal(BitConverter.SingleToInt32Bits(old[2 * q + 1]), BitConverter.SingleToInt32Bits(all[2 * q + 1]));
                continue;
            }
            Assert.True(CaveLight.Lit(e) && all[2 * q] <= own[2 * q] && all[2 * q + 1] <= own[2 * q + 1]);
            Assert.True(Math.Max(own[2 * q], own[2 * q + 1]) < CaveLight.Unlit, $"vault at {e.Ax:F0},{e.Ay:F0},{e.Az:F0} has no way to its portal");
            if (Math.Min(own[2 * q], own[2 * q + 1]) == 0f) { mouths++; continue; }
            double lit = Math.Exp(-0.5f * (own[2 * q] + own[2 * q + 1]) / CaveLight.Fall(e));
            Assert.True(lit < 0.5, $"vault at {e.Ax:F0},{e.Ay:F0},{e.Az:F0} past the portal room keeps {lit:F2} of the daylight at its middle");
        }
        Assert.Equal(d.Sites.Count(o => ObjectField.IsDungeon(d.W.Objects, o)), mouths);
    }

    [Fact]
    public void HallWallNormalsFollowTheField()
    {
        List<string> Faults(Lazy<TestWorlds.Placed> box, Func<CaveGraph, bool> pick, Action<List<float>>? bend = null)
        {
            var (s, g) = Find(box, pick);
            var e = new List<string>();
            WorldChecks.CheckCaveNormals(s.W, s.Detail, new EditGrid(s.Edits, s.W.Config.Size * s.W.Config.CellMeters), new[] { g }, e, bend);
            return e;
        }
        static void Turn(List<float> verts)
        {
            var (sin, cos) = MathF.SinCos(5f * MathF.PI / 180f);
            for (int v = 0; v < verts.Count; v += 6)
            {
                var n = new System.Numerics.Vector3(verts[v + 3], verts[v + 4], verts[v + 5]);
                var side = System.Numerics.Vector3.Normalize(System.Numerics.Vector3.Cross(n, MathF.Abs(n.Y) < 0.9f ? System.Numerics.Vector3.UnitY : System.Numerics.Vector3.UnitX));
                n = cos * n + sin * side;
                (verts[v + 3], verts[v + 4], verts[v + 5]) = (n.X, n.Y, n.Z);
            }
        }
        foreach (var (box, pick, part) in new (Lazy<TestWorlds.Placed>, Func<CaveGraph, bool>, string)[]
        {
            (Bridged, g => g.Class == "hall", "the field gradient"),
            (Faceted, g => !DungeonLinks.IsLink(g), "the light of their sharp cells"),
        })
        {
            Assert.Empty(Faults(box, pick));
            Assert.Contains(Faults(box, pick, Turn), f => f.Contains($"miss {part} by a median 5", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void TunnelsAreNarrowFineAndVaried()
    {
        var widths = new HashSet<float>();
        foreach (var s in Mini.HotCaves.All)
            foreach (var g in s.Graphs.Where(g => !Mines.IsMine(g) && !DungeonLinks.IsLink(g) && !ObjectField.IsTunnel(g)))
                foreach (var edge in g.Edges)
                {
                    var c = Caves.Find(g.Class)!;
                    Assert.InRange(edge.R, c.RadiusMin, c.RadiusMax);
                    Assert.InRange(2f * edge.R * Features.CaveHollow, 4f, 6f);
                    widths.Add(edge.R);
                }
        Assert.True(widths.Count > 10);
        Assert.All(Mini.HotCaves.At(1).Edits.Where(x => x.Shape == FeatureEdit.Cave), x => Assert.True(x.Fine));
    }

    [Fact]
    public void PinchedTunnelIsTooNarrow()
    {
        var (s, g) = Find(Branched, TestSeeds.NaturalTunnels);
        var edge = g.Edges[g.Edges.Count - 1];
        var p = edge.Points;
        int m = (p.Length / 6) * 3;
        float mx = p[m], my = p[m + 1] + edge.R * 0.3f, mz = p[m + 2];
        var pinched = s.Edits.Select(x => x.Shape == FeatureEdit.Cave && Near(x, mx, my, mz) ? Pinch(x) : x).ToArray();
        Assert.Contains(Check(s, pinched, s.Graphs), v => v.Contains("too narrow"));
    }

    static FeatureEdit Pinch(FeatureEdit x)
    {
        x.R *= 0.3f;
        return x;
    }

    [Fact]
    public void FilledTunnelLeavesChambersUnreachable()
    {
        var (s, g) = Find(Branched, TestSeeds.InnerBranch);
        var edge = g.Edges.Find(x => !(g.Nodes[x.A].Entrance && g.Nodes[x.B].Entrance))!;
        var p = edge.Points;
        int m = (p.Length / 6) * 3;
        float mx = p[m], my = p[m + 1] + edge.R * 0.3f, mz = p[m + 2];
        var kept = s.Edits.Where(x => !(FeatureEdit.IsCaveCarve(x.Shape) && Near(x, mx, my, mz))).ToArray();
        Assert.True(kept.Length < s.Edits.Length);
        Assert.Contains(Check(s, kept, s.Graphs), v => v.Contains("not walkable from an entrance"));
    }

    static bool Near(FeatureEdit e, float x, float y, float z)
    {
        float ex = e.Bx - e.Ax, ey = e.By - e.Ay, ez = e.Bz - e.Az, px = x - e.Ax, py = y - e.Ay, pz = z - e.Az;
        float ll = ex * ex + ey * ey + ez * ez, t = ll > 0 ? Math.Clamp((px * ex + py * ey + pz * ez) / ll, 0f, 1f) : 0f;
        float qx = px - t * ex, qy = py - t * ey, qz = pz - t * ez;
        return qx * qx + qy * qy + qz * qz < (e.R + 4f) * (e.R + 4f);
    }

    [Fact]
    public void BridgeSunkInRockFails()
    {
        var (s, g) = Find(Bridged, g => g.Class == "hall");
        var edits = (FeatureEdit[])s.Edits.Clone();
        int k = Array.FindIndex(edits, x => x.Shape == FeatureEdit.Bridge && Features.TileOf(x, s.W.Config.CellMeters) == g.Tile);
        edits[k].Ay -= 200f;
        edits[k].By -= 200f;
        Assert.Contains(Check(s, edits, s.Graphs), v => v.StartsWith("rock bridge", StringComparison.Ordinal));
    }

    [Fact]
    public void CarveOverTheSeaFails()
    {
        var s = Branched.Value;
        int n = s.W.Config.Size, c = Array.IndexOf(s.W.Sea.Dense(), true);
        float cm = s.W.Config.CellMeters, x = c % n * cm, z = c / n * cm;
        var edits = (FeatureEdit[])s.Edits.Clone();
        int k = Array.FindIndex(edits, e => e.Shape == FeatureEdit.Cave);
        edits[k].Bx += x - edits[k].Ax;
        edits[k].Bz += z - edits[k].Az;
        edits[k].Ax = x;
        edits[k].Az = z;
        Assert.Contains(Check(s, edits, s.Graphs), v => v.Contains("breaks into the sea or a lake"));
    }

    static (TestWorlds.Placed, ObjectField, ObjectInstance) FindCave(int kind)
    {
        foreach (var t in CaveObjectsOf(kind)) return t;
        throw new Xunit.Sdk.XunitException("no cave object of kind " + kind);
    }

    static IEnumerable<(TestWorlds.Placed, ObjectField, ObjectInstance)> CaveObjectsOf(int kind)
    {
        var s = Branched.Value;
        var field = s.Field;
        int across = field.ChunksAcross;
        foreach (var c in TestSeeds.CaveChunks(s.Edits, field, x => true))
            foreach (var o in field.CaveChunk(c % across, c / across))
                if (s.W.Objects.Objects[o.Def].Placement.Cave == kind) yield return (s, field, o);
    }

    [Fact]
    public void UphillOrStrandedStreamFails()
    {
        var s = Sunk.Value;
        var streams = CaveBrooks.Build(s.W, s.Detail, s.Edits, s.Graphs);
        Assert.NotEmpty(streams);
        var x = streams[0];
        var up = Copy(x, x.End, x.Outlet);
        up.Points[up.Points.Length - CaveBrook.Stride + 1] = up.Points[1] + 1f;
        var e = new List<string>();
        WorldChecks.CheckCaveBrooks(s.W, s.Graphs, s.Edits, new[] { up }, null, e);
        Assert.Contains(e, m => m.Contains("flows uphill"));
        var lost = Copy(x, 7, -1);
        e.Clear();
        WorldChecks.CheckCaveBrooks(s.W, s.Graphs, s.Edits, new[] { lost }, null, e);
        Assert.Contains(e, m => m.Contains("no spring, pool or sink"));
        var high = Copy(x, CaveBrook.Pool, -1);
        int tail = high.Points.Length - CaveBrook.Stride;
        var pool = new LiquidPool { Kind = ObjectField.CavePool, X = high.Points[tail], Z = high.Points[tail + 2], Reach = 1f, Level = high.Points[tail + 1] - CaveBrooks.PoolSkimM };
        e.Clear();
        WorldChecks.CheckCaveBrooks(s.W, s.Graphs, s.Edits, new[] { high }, new[] { pool }, e);
        Assert.DoesNotContain(e, m => m.Contains("cave pool"));
        pool.Level -= CaveBrooks.DepthM + Underground.PoolDipM - CaveBrooks.PoolSkimM;
        WorldChecks.CheckCaveBrooks(s.W, s.Graphs, s.Edits, new[] { high }, new[] { pool }, e);
        Assert.Contains(e, m => m.Contains("above the cave pool"));
        var basin = new FeatureEdit { Ax = 20f, W = 8f, H = 1f, R = 0.5f };
        float rim = Underground.BasinReach(basin) - CaveBrooks.PoolInsetM, water = Underground.BasinLevel(basin) + CaveBrooks.PoolSkimM;
        foreach (int rows in new[] { 9, 17 })
        {
            var raw = new List<float>();
            for (int k = 0; k < rows; k++) raw.AddRange(new[] { k, 1f, 0f, 0.5f, 3f });
            float surface = 1f;
            CaveBrooks.Inlet(raw, basin, ref surface);
            int made = raw.Count / CaveBrooks.Raw, last = (made - 1) * CaveBrooks.Raw;
            Assert.Equal(rows + (int)Math.Ceiling(Math.Max(0f, basin.Ax - rim - (rows - 1))), made);
            Assert.True(basin.Ax - raw[last] <= rim + 1e-3f, $"{rows} rows end {basin.Ax - raw[last]:F2} m from the pool, outside its rim at {rim:F2}");
            Assert.Equal(water, raw[last + 1], 4);
            for (int k = 0; k < made; k++)
            {
                float y = raw[k * CaveBrooks.Raw + 1];
                if (k > 0) Assert.True(y <= raw[(k - 1) * CaveBrooks.Raw + 1], $"{rows} rows: row {k} rises");
                if (k < rows) Assert.Equal(basin.Ax - raw[k * CaveBrooks.Raw] <= rim ? water : 1f, y);
            }
        }
    }

    static CaveBrook Copy(CaveBrook x, int end, int outlet) => new CaveBrook
    {
        Graph = x.Graph, End = end, Outlet = outlet, Flow = x.Flow, Nodes = x.Nodes, Points = (float[])x.Points.Clone(), Fall = x.Fall, PoolR = x.PoolR, BasinX = x.BasinX, BasinZ = x.BasinZ, BasinReach = x.BasinReach, Tops = x.Tops,
        Source = x.Source, HeadX = x.HeadX, HeadZ = x.HeadZ, HeadReach = x.HeadReach, HeadLevel = x.HeadLevel, LipX = x.LipX, LipY = x.LipY, LipZ = x.LipZ,
    };

    [Fact]
    public void StreamWithoutAHeadSourceFails()
    {
        var s = Sunk.Value;
        var x = CaveBrooks.Build(s.W, s.Detail, s.Edits, s.Graphs)[0];
        var e = new List<string>();
        WorldChecks.CheckCaveBrooks(s.W, s.Graphs, s.Edits, new[] { x }, null, e);
        Assert.Empty(e);
        var bare = Copy(x, x.End, x.Outlet);
        bare.HeadReach = 0f;
        WorldChecks.CheckCaveBrooks(s.W, s.Graphs, s.Edits, new[] { bare }, null, e);
        Assert.Contains(e, m => m.Contains("begins on open floor"));
        var away = Copy(x, x.End, x.Outlet);
        away.HeadX += away.HeadReach + 2f * WorldChecks.StreamEndM;
        e.Clear();
        WorldChecks.CheckCaveBrooks(s.W, s.Graphs, s.Edits, new[] { away }, null, e);
        Assert.Contains(e, m => m.Contains("away from its source pool"));
        var g = s.Graphs.Single();
        var hole = s.Edits.Single(CaveBrooks.WallHole);
        var raw = Array.FindAll(s.Edits, f => f.Shape != FeatureEdit.Sink && !CaveBrooks.Channel(f));
        var n = g.Nodes[x.Nodes[0]];
        float ux = hole.Bx - hole.Ax, uz = hole.Bz - hole.Az, ul = MathF.Sqrt(ux * ux + uz * uz);
        var over = new CaveEdge { A = x.Nodes[0], B = x.Nodes[0], R = g.Edges[0].R, Points = new[] { n.X, n.Y, n.Z, hole.Ax + ux / ul, n.Y, hole.Az + uz / ul } };
        var walked = new CaveGraph { Class = g.Class, Tile = g.Tile, Nodes = g.Nodes, Edges = g.Edges.Append(over).ToList() };
        Assert.Null(Underground.Cramped(s.Detail, raw, walked, over));
        Assert.NotNull(Underground.Cramped(s.Detail, raw.Append(hole).ToArray(), walked, over));
        Assert.Contains(CaveBrooks.Heads(s.W, s.Detail, raw, s.Graphs), CaveBrooks.WallHole);
        Assert.All(CaveBrooks.Heads(s.W, s.Detail, raw, new[] { walked }), h => Assert.Null(Underground.Cramped(s.Detail, raw.Append(h).ToArray(), walked, over)));
        if (x.Source == CaveBrook.Upwell) return;
        e.Clear();
        WorldChecks.CheckCaveBrooks(s.W, s.Graphs, Array.FindAll(s.Edits, f => !CaveBrooks.WallHole(f) && !CaveBrooks.InflowHole(f)), new[] { x }, null, e);
        Assert.Contains(e, m => m.Contains("with no conduit"));
    }

    static bool LeavesItsMouth(TestWorlds.Placed s, CaveBrook b)
    {
        int st = CaveBrook.Stride, last = (b.Rows - 1) * st;
        if (b.Rows < 3) return false;
        var end = s.Graphs[b.Graph].Nodes[b.Nodes[b.Nodes.Length - 1]];
        return (end.X - b.Points[last - 2 * st]) * -end.Hx + (end.Z - b.Points[last - 2 * st + 2]) * -end.Hz > 0f;
    }

    [Fact]
    public void SpringRunningBackIntoItsMouthFails()
    {
        var s = Sprung.Value;
        var x = CaveBrooks.Build(s.W, s.Detail, s.Edits, s.Graphs).First(b => b.End == CaveBrook.Spring && LeavesItsMouth(s, b));
        int st = CaveBrook.Stride, last = (x.Rows - 1) * st;
        var back = Copy(x, x.End, x.Outlet);
        var end = s.Graphs[x.Graph].Nodes[x.Nodes[x.Nodes.Length - 1]];
        float ux = end.X - x.Points[last - 2 * st], uz = end.Z - x.Points[last - 2 * st + 2], ul = MathF.Sqrt(ux * ux + uz * uz);
        back.Points[last - st] = end.X + 0.6f * ux / ul;
        back.Points[last - st + 2] = end.Z + 0.6f * uz / ul;
        back.Points[last] = end.X + 0.2f * ux / ul;
        back.Points[last + 2] = end.Z + 0.2f * uz / ul;
        var e = new List<string>();
        WorldChecks.CheckCaveBrooks(s.W, s.Graphs, s.Edits, new[] { back }, null, e);
        Assert.Contains(e, m => m.Contains("runs back into its cave mouth"));
        var sunk = Copy(x, x.End, x.Outlet);
        sunk.Points[last + 1] -= 1f;
        e.Clear();
        WorldChecks.CheckCaveBrooks(s.W, s.Graphs, s.Edits, new[] { sunk }, null, e, s.Detail);
        Assert.Contains(e, m => m.Contains("lip outside its cave mouth"));
    }

    [Fact]
    public void SpringsWalledInOutsideTheirMouthAreDropped()
    {
        var box = Sandbox.Slope(20f);
        float mid = box.Span * 0.5f, level = Sandbox.BaseM + mid * (float)Math.Tan(20 * Math.PI / 180);
        var raw = new[] { mid - 2f, level, mid, 0.5f, 0.5f, mid, level, mid, 0.5f, 0.5f };
        Assert.True(CaveBrooks.Walled(box.W, box.Detail, raw, new CaveNode { X = mid, Y = level, Z = mid, Hx = -1f, Entrance = true }, level));
        Assert.False(CaveBrooks.Walled(box.W, box.Detail, raw, new CaveNode { X = mid, Y = level, Z = mid, Hx = 1f, Entrance = true }, level));
    }

    [Fact]
    public void SinkWithoutItsHoleFails()
    {
        var s = Sunk.Value;
        var x = CaveBrooks.Build(s.W, s.Detail, s.Edits, s.Graphs).First(b => b.End == CaveBrook.Sink);
        var bare = Array.FindAll(s.Edits, f => f.Shape != FeatureEdit.Sink || CaveBrooks.InflowHole(f) || CaveBrooks.WallHole(f));
        var e = new List<string>();
        WorldChecks.CheckCaveBrooks(s.W, s.Graphs, bare, new[] { x }, null, e);
        Assert.Contains(e, m => m.Contains("into no hole"));
    }

    [Fact]
    public void CaveFallsDropIntoTheirShaftPools()
    {
        int falls = 0, brooks = 0;
        foreach (var s in Mini.ReferenceHalls.All)
        {
            var all = CaveBrooks.Build(s.W, s.Detail, s.Edits, s.Graphs);
            brooks += all.Length;
            var pools = s.Field.CavePools();
            var e = new List<string>();
            WorldChecks.CheckCaveFalls(s.Detail, s.Edits, all, pools, e);
            Assert.True(e.Count == 0, string.Join("; ", e));
            foreach (var x in all)
            {
                if (x.End != CaveBrook.Plunge) continue;
                falls++;
                var bare = Array.FindAll(s.Edits, f => f.Shape != FeatureEdit.Sink || CaveBrooks.InflowHole(f) || CaveBrooks.WallHole(f));
                e.Clear();
                WorldChecks.CheckCaveFalls(s.Detail, bare, new[] { x }, null, e);
                Assert.Contains(e, m => m.Contains("leaves its carve") || m.Contains("no pool or basin"));
                e.Clear();
                WorldChecks.CheckCaveFalls(s.Detail, s.Edits, new[] { x }, Array.Empty<LiquidPool>(), e);
                Assert.Contains(e, m => m.Contains("drops into no water"));
            }
        }
        Console.WriteLine($"cave falls {falls} of {brooks} brooks");
        Assert.True(falls > 0 && falls * 3 <= brooks, $"{falls} falls in {brooks} brooks");
    }

    [Fact]
    public void ChamberPoolsSitInTheirCarveAndHallsHoldTheLargest()
    {
        int pools = 0, halls = 0;
        float hall = 0f, chamber = 0f;
        foreach (var s in Mini.Halls.All)
        {
            var field = s.Field;
            var e = new List<string>();
            var found = field.CavePools();
            WorldChecks.CheckCavePools(s.W, s.Detail, s.Edits, found, e);
            Assert.True(e.Count == 0, string.Join("; ", e));
            foreach (var p in found)
            {
                Assert.Equal(ObjectField.CavePool, p.Kind);
                pools++;
                bool big = s.Graphs.Any(g => g.Nodes.Any(n => n.Hall && (n.X - p.X) * (n.X - p.X) + (n.Z - p.Z) * (n.Z - p.Z) < 60f * 60f));
                if (big) { halls++; hall = Math.Max(hall, p.Reach); }
                else chamber = Math.Max(chamber, p.Reach);
            }
            Assert.Equal(found.Length, field.LiquidPools().Count(p => p.Kind == ObjectField.CavePool));
        }
        Assert.True(pools >= 2, $"{pools} cave pools over the cave worlds");
        Assert.True(halls > 0 && hall > chamber, $"{halls} hall pools, largest hall pool {hall:F1} m, largest chamber pool {chamber:F1} m");
    }

    [Fact]
    public void CavePoolKeepsItsWaterAroundAColumnAtItsCentre()
    {
        var s = Mini.Halls.With("a wide cave pool", p => p.Field.CavePools().Any(TestSeeds.Wide));
        var p = s.Field.CavePools().First(TestSeeds.Wide);
        var column = new FeatureEdit { Kind = FeatureEdit.Add, Shape = FeatureEdit.Speleothem, Ax = p.X, Az = p.Z, Bx = p.X, Bz = p.Z, R = 1.4f, Ay = p.Level + 4f, By = p.Floor - 1f, T = 0.5f, P = 0.55f };
        var found = new ObjectField(s.W, s.Detail, s.Edits.Append(column).ToArray(), s.W.Objects).CavePools();
        var q = Assert.Single(found, o => o.X == p.X && o.Z == p.Z);
        Assert.True(q.Ground[((int)Math.Round(p.Z / ObjectField.PoolStepM) - q.J0) * q.Nx + (int)Math.Round(p.X / ObjectField.PoolStepM) - q.I0] > q.Level, "column missing");
        Assert.InRange(q.WetCount, 1, p.WetCount - 1);
    }

    [Fact]
    public void CavePoolOutsideItsChamberOrLeakingFails()
    {
        var s = Branched.Value;
        var found = s.Field.CavePools();
        Assert.NotEmpty(found);
        var p = found[0];
        var leak = new LiquidPool { X = p.X, Z = p.Z, Reach = p.Reach, Level = p.Level, Floor = p.Floor, Kind = p.Kind, I0 = p.I0, J0 = p.J0, Nx = p.Nx, Nz = p.Nz, WetCount = p.WetCount, Leaks = true, Ground = p.Ground, Wet = p.Wet };
        var moved = new LiquidPool { X = p.X, Z = p.Z, Reach = p.Reach, Level = p.Level + 40f, Floor = p.Floor, Kind = p.Kind, I0 = p.I0, J0 = p.J0, Nx = p.Nx, Nz = p.Nz, WetCount = p.WetCount, Ground = p.Ground, Wet = p.Wet };
        var e = new List<string>();
        WorldChecks.CheckCavePools(s.W, s.Detail, s.Edits, new[] { leak }, e);
        Assert.Contains(e, m => m.Contains("leaks out"));
        e.Clear();
        WorldChecks.CheckCavePools(s.W, s.Detail, s.Edits, new[] { moved }, e);
        Assert.Contains(e, m => m.Contains("outside its carved chamber"));
    }

    [Fact]
    public void LargeDripstoneIsCaveRockOnlyWhereRockDissolves()
    {
        int hangs = 0, stands = 0;
        TestWorlds.Placed? seen = null;
        FeatureEdit drip = default;
        foreach (var s in Mini.Halls.All)
        {
            var bare = Array.FindAll(s.Edits, q => q.Shape != FeatureEdit.Speleothem);
            foreach (var q in s.Edits)
            {
                if (q.Shape != FeatureEdit.Speleothem || q.T != 1f) continue;
                Assert.True(Underground.Dissolves(bare, 0, bare.Length, q), $"speleothem at {q.Ax:F0},{q.Az:F0} in rock that does not dissolve");
                Assert.True(Math.Abs(q.By - q.Ay) >= Underground.DripEditM, "dripstone edit shorter than the object switch");
                if (q.Ay > q.By) hangs++; else stands++;
                if (seen == null) { seen = s; drip = q; }
            }
        }
        output.WriteLine($"{hangs} stalactite edits, {stands} stalagmite edits");
        Assert.True(hangs > 0 && stands > 0, $"{hangs} stalactite and {stands} stalagmite edits in the cave worlds");
        float cm = seen!.W.Config.CellMeters;
        int tile = Features.TileOf(drip, cm);
        var moved = Array.FindAll(seen.Edits, x => x.Shape != FeatureEdit.Shaft && Features.TileOf(x, cm) == tile);
        for (int i = 0; i < moved.Length; i++) if (moved[i].CaveCarve) { var c = moved[i]; c.P = c.T = c.D = c.Above = new CaveFabric { Massive = 1f }.Pack(); moved[i] = c; }
        Assert.Contains(Check(seen, moved, Array.FindAll(seen.Graphs, g => g.Tile == tile)), m => m.Contains("grows from rock that does not dissolve"));
    }

    [Fact]
    public void CaveObjectsAreCommonAndPass()
    {
        int tiles = 0, drips = 0, mites = 0, rubble = 0, columns = 0, flows = 0, carves = 0, soluble = 0;
        var contacts = new List<ObjectColumn>();
        foreach (var s in Mini.Halls.All)
        {
            var field = s.Field;
            foreach (var g in s.Graphs) if (!Mines.IsMine(g) && !DungeonLinks.IsLink(g)) tiles++;
            foreach (var c in s.Edits) if (c.CaveCarve && c.Fabricked) { carves++; if (Underground.Dissolves(c, 0.5f * (c.Ax + c.Bx), 0.5f * (c.Ay + c.By), 0.5f * (c.Az + c.Bz))) soluble++; }
            foreach (var x in s.Edits) if (x.Shape == FeatureEdit.Speleothem && x.T == 0f) flows++; else if (x.Shape == FeatureEdit.Speleothem && x.T == 1f && x.Ay < x.By) mites++; else if (x.Shape == FeatureEdit.Speleothem && x.T == 0.5f) columns++;
            foreach (var o in s.CaveObjects)
            {
                int kind = s.W.Objects.Objects[o.Def].Placement.Cave;
                if (kind == ObjectField.CaveStalactite && s.W.Objects.Objects[o.Def].Id != "soda-straw") drips++;
                else if (kind == ObjectField.CaveStalagmite) mites++;
                else if (kind == ObjectField.CaveColumn) columns++;
                else if (kind == ObjectField.CaveRubble) rubble++;
                string fault = field.CaveFault(o) ?? field.ContactFault(o, contacts);
                Assert.True(fault == null, fault);
            }
        }
        Assert.True(drips >= 8 * tiles, $"{drips} stalactites over {tiles} cave tiles");
        Assert.True(mites >= 4 * tiles, $"{mites} stalagmites over {tiles} cave tiles");
        Assert.True(rubble >= drips, $"{rubble} rubble stones for {drips} stalactites");
        float dissolving = tiles * (float)soluble / Math.Max(1, carves);
        Assert.True(4 * columns >= 3 * dissolving, $"{columns} columns over {dissolving:F0} cave tiles of rock that dissolves");
        Assert.True(flows >= dissolving, $"{flows} flowstones over {dissolving:F1} cave tiles of rock that dissolves ({soluble} of {carves} carves)");
    }

    [Fact]
    public void CaveLightsAreSporadicAndPass()
    {
        int tiles = 0, lit = 0, lights = 0, placed = 0, sky = 0, emitted = 0;
        foreach (var s in Mini.HotCaves.All)
        {
            var field = s.Field;
            tiles += s.Graphs.Length;
            var e = new List<string>();
            WorldChecks.CheckCaveLights(s.W, s.Edits, field, e);
            Assert.True(e.Count == 0, string.Join("; ", e));
            var litTiles = new HashSet<int>();
            for (int i = 0; i < field.CaveLightCount; i++)
            {
                var p = field.CaveLight(i);
                lights++;
                litTiles.Add(p.Tile);
                if (p.Kind == ObjectField.CaveSkylight) sky++;
                if (!field.CaveLightAt(i, out var o)) continue;
                if (placed++ > 0) continue;
                int cx = Math.Min(field.ChunksAcross - 1, (int)(o.X / field.ChunkMeters)), cz = Math.Min(field.ChunksAcross - 1, (int)(o.Z / field.ChunkMeters));
                foreach (var c in field.CaveChunk(cx, cz)) if (ObjectField.IsCaveLight(s.W.Objects.Objects[c.Def].Placement.Cave)) emitted++;
            }
            lit += litTiles.Count;
        }
        output.WriteLine($"cave lights: {lights} over {tiles} caves, {lit} lit ({100f * lit / Math.Max(1, tiles):F0}%), {sky} skylights, {placed} placed, {emitted} emitted near carves");
        Assert.True(lights <= Caves.LightMost * Math.Max(1, lit), $"{lights} lights over {lit} lit caves");
        Assert.True(lit > 0 && lit < tiles, $"{lit} of {tiles} caves lit");
        Assert.True(placed * 2 >= lights, $"{placed} of {lights} cave lights found a floor");
        Assert.True(emitted > 0, "no cave light reached a chunk");
    }

    [Fact]
    public void CaveLightOffTheFloorFails()
    {
        var field = Mini.HotCaves.With("a placed cave light", p => Enumerable.Range(0, p.Field.CaveLightCount).Any(k => p.Field.CaveLightAt(k, out _))).Field;
        int i = Enumerable.Range(0, field.CaveLightCount).First(k => field.CaveLightAt(k, out _));
        field.CaveLightAt(i, out var o);
        Assert.Null(field.CaveFault(o));
        o.Y += 1.5f;
        Assert.Contains("floats above the cave floor", field.CaveFault(o) ?? "");
    }

    [Fact]
    public void CaveObjectsMatchAcrossRuns()
    {
        var (s, _, _) = FindCave(ObjectField.CaveStalactite);
        var a = s.CaveObjects;
        var b = TestSeeds.CaveObjects(s.Edits, new ObjectField(s.W, s.Detail, s.Edits, s.W.Objects));
        Assert.Equal(a.Count, b.Count);
        for (int k = 0; k < a.Count; k++) Assert.True(a[k].Id == b[k].Id && a[k].X == b[k].X && a[k].Y == b[k].Y && a[k].Size == b[k].Size);
    }

    static TestWorlds.Placed Dripping => Mini.Halls.With("stalactites, stalagmites and columns", p => TestSeeds.CaveKinds(p).IsSupersetOf([ObjectField.CaveStalactite, ObjectField.CaveStalagmite, ObjectField.CaveColumn]));

    [Fact]
    public void StalagmiteInAPassageFails()
    {
        var s = Dripping;
        var field = s.Field;
        var o = s.CaveObjects.First(x => s.W.Objects.Objects[x.Def].Placement.Cave == ObjectField.CaveStalagmite);
        var p = s.Edits.Where(x => x.Kind == FeatureEdit.Carve && x.Shape == FeatureEdit.Cave && Underground.Dissolves(x, 0.5f * (x.Ax + x.Bx), 0.5f * (x.Ay + x.By), 0.5f * (x.Az + x.Bz))).OrderBy(x => (0.5f * (x.Ax + x.Bx) - o.X) * (0.5f * (x.Ax + x.Bx) - o.X) + (0.5f * (x.Az + x.Bz) - o.Z) * (0.5f * (x.Az + x.Bz) - o.Z)).First();
        o.X = 0.5f * (p.Ax + p.Bx); o.Z = 0.5f * (p.Az + p.Bz);
        var rock = new EditArray { Items = s.Edits };
        float ay = 0.5f * (p.Ay + p.By);
        o.Y = Walk.Surface(new DetailGround { Detail = s.Detail }, rock, Features.LatticeStepM, o.X, o.Z, ay, ay - 20f) - 0.1f * o.Size;
        Assert.Contains("blocks a cave passage", field.CaveFault(o) ?? "");
    }

    [Fact]
    public void LowStalactiteFails()
    {
        var faults = CaveObjectsOf(ObjectField.CaveStalactite).Select(t =>
        {
            var (s, field, o) = t;
            var rock = new EditArray { Items = s.Edits };
            float floor = Walk.Surface(new DetailGround { Detail = s.Detail }, rock, Features.LatticeStepM, o.X, o.Z, o.Y - o.Size, o.Y - o.Size - 40f);
            o.Size = o.Y - floor - 1f;
            return Underground.Dissolves(s.Edits, 0, s.Edits.Length, o.X, o.Y - 0.5f * o.Size, o.Z) ? field.CaveFault(o) : null;
        }).OfType<string>().Take(20).ToList();
        Assert.Contains(faults, m => m.Contains("hangs into the walking headroom"));
    }

    [Fact]
    public void CaveObjectsOffTheirRockLeaveNoStamp()
    {
        var kinds = new[] { ObjectField.CaveStalactite, ObjectField.CaveStalagmite, ObjectField.CaveColumn };
        var hits = new Dictionary<int, ObjectInstance>();
        var s = Dripping;
        foreach (var o in s.CaveObjects)
        {
            int k = s.W.Objects.Objects[o.Def].Placement.Cave;
            if (Array.IndexOf(kinds, k) >= 0 && !hits.ContainsKey(k)) hits[k] = o;
        }
        var lib = ContentLoader.LoadObjects(Root, Biomes.Select(b => b.Id).ToList());
        foreach (var o in hits.Values) lib.Objects[o.Def].Parts[0].OffsetY = 1.5f;
        var field = new ObjectField(s.W, s.Detail, s.Edits, lib);
        foreach (int kind in kinds)
        {
            if (!hits.TryGetValue(kind, out var o)) throw new Xunit.Sdk.XunitException("no cave object of kind " + kind);
            Assert.EndsWith(kind == ObjectField.CaveStalactite ? "leaves no ceiling contact stamp" : "leaves no contact stamp", field.ContactFault(o, new List<ObjectColumn>()) ?? "");
        }
    }

    [Fact]
    public void FloatingStalactiteFails()
    {
        var faults = CaveObjectsOf(ObjectField.CaveStalactite).Take(20).Select(t =>
        {
            var (_, field, o) = t;
            o.Y -= 0.6f * o.Size;
            return field.CaveFault(o) ?? "";
        }).ToList();
        Assert.Contains(faults, m => m.Contains("floats free of the ceiling"));
    }

    [Fact]
    public void IceCavesFormOnlyInColdGroundWithIcicles()
    {
        int ice = 0, icicles = 0, mites = 0;
        var s = Mini.ColdCaves.With("an ice cave with icicles and ice stalagmites", p => p.Graphs.Any(g => g.Ice) && TestSeeds.IceKinds(p).Count == 2);
        var e = new List<string>();
        WorldChecks.CheckCaveIce(s.W, s.Edits, s.Graphs, e);
        Assert.Empty(e);
        foreach (var g in s.Graphs.Where(g => g.Ice))
        {
            ice++;
            Assert.False(g.Crystal);
            Assert.True(Underground.EntranceTempC(s.W, g) <= Caves.IceMaxTempC);
        }
        foreach (var o in s.CaveObjects)
        {
            var pl = s.W.Objects.Objects[o.Def].Placement;
            if (pl.Cave != ObjectField.CaveStalactite && pl.Cave != ObjectField.CaveStalagmite) continue;
            float span = Features.TileCells(s.W.Config.CellMeters) * s.W.Config.CellMeters;
            int tile = (int)Math.Floor(o.Z / span) * 65536 + (int)Math.Floor(o.X / span);
            Assert.Equal(s.Graphs.Any(x => x.Tile == tile && x.Ice), pl.CaveIce);
            if (pl.CaveIce && pl.Cave == ObjectField.CaveStalactite) icicles++;
            else if (pl.CaveIce) mites++;
        }
        output.WriteLine($"{ice} ice caves, {icicles} icicles, {mites} ice stalagmites");
        Assert.True(ice > 0 && icicles > 0 && mites > 0, $"{ice} ice caves, {icicles} icicles, {mites} ice stalagmites");
    }

    [Fact]
    public void WarmWorldsGrowNoIceCaves()
    {
        var lib = ContentLoader.LoadCaves(Root);
        lib.IceChance = 1f;
        lib.IceMaxTempC = -60f;
        var box = Sandbox.Flat();
        box.W.Caves = lib;
        var g = Mouth(box);
        Assert.True(Underground.EntranceTempC(box.W, g) > lib.IceMaxTempC);
        g.Ice = true;
        var e = new List<string>();
        WorldChecks.CheckCaveIce(box.W, [], [g], e);
        Assert.Contains(e, m => m.Contains("warmer than"));
    }

    static CaveGraph Mouth(Sandbox box)
    {
        float mid = box.Span * 0.5f;
        var g = new CaveGraph { Class = "cavern" };
        g.Nodes.Add(new CaveNode { X = mid, Y = Sandbox.BaseM, Z = mid, Entrance = true });
        return g;
    }

    [Fact]
    public void ObsidianCavesFormInHotDryGroundWithLavaPools()
    {
        var s = Mini.HotCaves.With("an obsidian cave with a lava pool", p => p.Graphs.Any(g => g.Obsidian) && p.Field.CavePools().Any(p.Field.LavaPool));
        Assert.True(s.Graphs.Any(g => g.Obsidian), "no obsidian cave");
        var e = new List<string>();
        WorldChecks.CheckCaveObsidian(s.W, s.Edits, s.Graphs, e);
        Assert.Empty(e);
        var field = s.Field;
        float span = Features.TileCells(s.W.Config.CellMeters) * s.W.Config.CellMeters;
        int lava = 0, glow = 0, drips = 0;
        foreach (var p in field.CavePools())
        {
            int tile = (int)Math.Floor(p.Z / span) * 65536 + (int)Math.Floor(p.X / span);
            Assert.Equal(s.Graphs.Any(x => x.Tile == tile && x.Obsidian), field.LavaPool(p));
            if (field.LavaPool(p)) lava++;
        }
        Assert.True(lava > 0, "no lava pool");
        for (int i = 0; i < field.CaveLightCount; i++)
            if (field.CaveLight(i).Kind == ObjectField.CaveLava && field.CaveLightAt(i, out _)) glow++;
        Assert.True(glow > 0, $"{lava} lava pools but no lava glow");
        WorldChecks.CheckCaveLights(s.W, s.Edits, field, e);
        Assert.Empty(e);
        float cs = field.ChunkMeters;
        var seen = new HashSet<int>();
        foreach (var x in s.Edits)
        {
            if (!x.Obsidian || !x.CaveCarve) continue;
            int c = (int)(0.5f * (x.Az + x.Bz) / cs) * field.ChunksAcross + (int)(0.5f * (x.Ax + x.Bx) / cs);
            if (!seen.Add(c)) continue;
            foreach (var o in field.CaveChunk(c % field.ChunksAcross, c / field.ChunksAcross))
            {
                int kind = s.W.Objects.Objects[o.Def].Placement.Cave;
                if (kind != ObjectField.CaveStalactite && kind != ObjectField.CaveStalagmite && kind != ObjectField.CaveColumn) continue;
                string fault = field.CaveFault(o);
                Assert.True(fault == null || !fault.Contains("obsidian"), fault);
                if (fault == null) drips++;
            }
        }
        output.WriteLine($"{lava} lava pools, {glow} lava glows, {drips} dripstones beside obsidian");
    }

    [Fact]
    public void LavaPoolOnAPassageFails()
    {
        var s = Molten.Value;
        var rooms = s.Edits.Where(x => x.Kind == FeatureEdit.Carve && FeatureEdit.IsRoom(x.Shape)).ToList();
        int i = Array.FindIndex(s.Edits, x => x.Obsidian && Underground.PoolBasin(rooms, x));
        Assert.True(i >= 0, "the obsidian sandbox holds no lava pool");
        var room = rooms.First(r => Underground.InChamber(new[] { r }, s.Edits[i].Ax, Underground.BasinTop(s.Edits[i]), s.Edits[i].Az));
        var tunnel = s.Edits.First(x => x.Shape == FeatureEdit.Cave && (Near(x.Ax, x.Az, room.Ax, room.Az) || Near(x.Bx, x.Bz, room.Ax, room.Az)));
        float tx = Near(tunnel.Ax, tunnel.Az, room.Ax, room.Az) ? tunnel.Ax : tunnel.Bx, tz = tx == tunnel.Ax ? tunnel.Az : tunnel.Bz;
        var moved = (FeatureEdit[])s.Edits.Clone();
        moved[i].Ax = tx;
        moved[i].Az = tz;
        moved[i].Bx = moved[i].Ax;
        moved[i].Bz = moved[i].Az;
        var e = new List<string>();
        WorldChecks.CheckCaveObsidian(s.W, moved, s.Graphs, e);
        Assert.Contains(e, m => m.Contains("blocks a cave passage"));
    }

    static bool Near(float ax, float az, float bx, float bz) => Math.Abs(ax - bx) < 1e-2f && Math.Abs(az - bz) < 1e-2f;

    [Fact]
    public void WetWorldsGrowNoObsidianCaves()
    {
        var lib = ContentLoader.LoadCaves(Root);
        lib.ObsidianChance = 1f;
        lib.ObsidianMaxRainMm = 0f;
        var box = Sandbox.Flat();
        box.W.Caves = lib;
        var g = Mouth(box);
        Assert.False(Underground.Volcanic(box.W, lib, g));
        g.Obsidian = true;
        var e = new List<string>();
        WorldChecks.CheckCaveObsidian(box.W, [], [g], e);
        Assert.Contains(e, m => m.Contains("outside the hot, dry climate limits"));
    }

    [Fact]
    public async Task CrystalCavesCarveFacetedCellsLinedWithCrystals()
    {
        var s = Faceted.Value;
        var cells = s.Edits.Where(x => x.Kind == FeatureEdit.Carve && x.Shape == FeatureEdit.CrystalCell).ToArray();
        Assert.NotEmpty(cells);
        var problems = Task.Run(() => Check(s, s.Edits, s.Graphs));
        var field = s.Field;
        int floor = 0, wall = 0, ceiling = 0;
        var contacts = new List<ObjectColumn>();
        foreach (var o in s.CaveObjects)
        {
            if (s.W.Objects.Objects[o.Def].Placement.Cave != ObjectField.CaveCrystal) continue;
            float up = 1f - 2f * (o.Qx * o.Qx + o.Qz * o.Qz);
            if (up > 0.7f) floor++; else if (up < -0.7f) ceiling++; else wall++;
            string fault = field.CaveFault(o) ?? field.ContactFault(o, contacts);
            Assert.True(fault == null, fault);
        }
        Assert.Empty(await problems);
        Assert.True(floor > 0 && wall > 0 && ceiling > 0, $"crystals: {floor} floor, {wall} wall, {ceiling} ceiling");
        Assert.Contains(s.Graphs, x => x.Crystal);
    }

    [Fact]
    public void CrystalCellWallsAreFaceted()
    {
        var s = Faceted.Value;
        var c = s.Edits.First(x => x.Kind == FeatureEdit.Carve && x.Shape == FeatureEdit.CrystalCell);
        var round = c;
        round.Shape = FeatureEdit.CaveRoom;
        float most = 0f;
        for (int k = 0; k < 64; k++)
        {
            float a = k * 0.0981748f, x = 0.6f * c.R * Fold(a), z = 0.6f * c.R * Fold(a + 1.5707963f);
            c.Reach(c.Ax + x, c.Ay + 0.3f * c.R, c.Az + z, out float df);
            round.Reach(c.Ax + x, c.Ay + 0.3f * c.R, c.Az + z, out float dr);
            most = Math.Max(most, Math.Abs(df - dr));
        }
        Assert.True(most > 0.05f * c.R, $"faceted cell differs from a round room by only {most:F2} m");
    }

    static float Fold(float a) => MathF.Cos(a);

    [Fact]
    public void CrystalOffItsRockOrOutsideItsCellFails()
    {
        var (_, field, o) = FindCrystal();
        float ax = 2f * (o.Qx * o.Qy - o.Qw * o.Qz), ay = 1f - 2f * (o.Qx * o.Qx + o.Qz * o.Qz), az = 2f * (o.Qy * o.Qz + o.Qw * o.Qx);
        var free = o;
        free.X += ax * 1.5f; free.Y += ay * 1.5f; free.Z += az * 1.5f;
        Assert.Contains("floats free of the rock", field.CaveFault(free) ?? "");
        var buried = o;
        buried.X -= ax * 3f; buried.Y -= ay * 3f; buried.Z -= az * 3f;
        Assert.Contains("is buried in rock", field.CaveFault(buried) ?? "");
    }

    [Fact]
    public void SchemaMatchesContent()
    {
        using var schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "schemas", "caves.schema.json")));
        using var data = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "caves.json")));
        void Same(JsonElement sc, JsonElement d)
        {
            var names = d.EnumerateObject().Select(p => p.Name).ToList();
            Assert.Empty(sc.GetProperty("required").EnumerateArray().Select(e => e.GetString()!).Except(names));
            Assert.Empty(names.Except(sc.GetProperty("properties").EnumerateObject().Select(p => p.Name)));
        }
        var top = schema.RootElement;
        Same(top, data.RootElement);
        Assert.Equal(ContentLoader.CaveSchemaVersion, top.GetProperty("properties").GetProperty("schemaVersion").GetProperty("const").GetInt32());
        foreach (var c in data.RootElement.GetProperty("classes").EnumerateArray()) Same(top.GetProperty("$defs").GetProperty("class"), c);
    }

    [Fact]
    public void FallbackMustNameAPlainClass()
    {
        var json = "{\"schemaVersion\": 1, \"chance\": 0.3, \"classes\": [" +
            "{\"id\": \"a\", \"fallback\": \"b\", \"weight\": 1, \"nodes\": [1, 1], \"radius\": [30, 34], \"edge\": [60, 90], \"turn\": 0.5, \"warp\": 0.1, \"lumps\": 0.03, \"roomLumps\": 0.06}," +
            "{\"id\": \"b\", \"fallback\": \"a\", \"weight\": 1, \"nodes\": [1, 1], \"radius\": [30, 34], \"edge\": [60, 90], \"turn\": 0.5, \"warp\": 0.1, \"lumps\": 0.03, \"roomLumps\": 0.06}]}";
        Assert.Throws<InvalidDataException>(() => ContentLoader.ParseCaves(json, "caves.json"));
    }
}
