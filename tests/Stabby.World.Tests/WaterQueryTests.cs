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
                int id = WaterQuery.LakeAt(w, x, y);
                if (id < 0 || WaterQuery.LakeSwell(w, x, y) > 0) continue;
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

        int sea = DeepSea(s);
        Assert.True(sea >= 0, "no deep sea cell");
        var a = q.Sample(sea % n * cm, sea / n * cm, 3.7f);
        Assert.Equal(WaterQuery.Sea, a.Kind);
        Assert.Equal(WaterQuery.SeaLevel, a.Surface - a.Swell, 4);
        Assert.True(a.Depth > 0);

        int lake = InnerLake(s);
        Assert.True(lake >= 0, "no inner lake cell");
        float level = WaterQuery.LakeHeight(w, lake % n, lake / n);
        var b = q.Sample(lake % n * cm, lake / n * cm, 0, level);
        Assert.Equal(WaterQuery.Lake, b.Kind);
        Assert.Equal(level, b.Surface, 3);
        Assert.Equal(w.Water.Lakes[WaterQuery.LakeAt(w, lake % n, lake / n)].Liquid, b.Liquid);

        int hits = 0;
        foreach (var (l, k, top, r) in RiverHits(s, q))
        {
            hits++;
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

        static CaveBrook[] Brooks(TestWorlds.Placed p) => CaveBrooks.Build(p.W, p.Detail, p.Edits, p.Graphs);
        var cave = Mini.Halls.With("a drawn cave brook", p => Brooks(p).Any(x => WaterQuery.Drawn(x) >= 3));
        var brooks = Brooks(cave);
        var brook = brooks.First(x => WaterQuery.Drawn(x) >= 3);
        int o = CaveBrook.Stride;
        var d = Query(cave, brooks).Sample(brook.Points[o], brook.Points[o + 2], 0, brook.Points[o + 1]);
        Assert.Equal(WaterQuery.Brook, d.Kind);
        Assert.Equal(brook.Points[o + 1], d.Surface, 4);
        Assert.Equal(CaveBrooks.DepthM, d.Depth);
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
    }

    [Fact]
    public void MeshBuilderReadsTheQueryLifts()
    {
        var src = File.ReadAllText(Path.Combine(Repo, "unity", "Assets", "Viewer", "WaterGeometry.cs"));
        foreach (var use in new[] { "WaterQuery.RiverLift", "WaterQuery.LakeHeight(", "WaterQuery.LakeSwell(", "WaterQuery.Current(", "WaterQuery.SeaStep", "WaterQuery.LakeSwellSplit" })
            Assert.Contains(use, src);
        foreach (var own in new[] { @"\bRiverLift\s*=", @"\bLakeLift\s*=", @"\bSeaStep\s*=", @"\bLakeSwellSplit\s*=", @"float\s+LakeHeight\s*\(" })
            Assert.False(Regex.IsMatch(src, own), $"WaterGeometry declares its own {own}");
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
        string body = shader[a..b];
        foreach (var v in new[] { "dg", "dwa", "dwb", "dka", "dkb", "ds" }) body = body.Replace(", " + v + ")", ", out " + v + ")");
        body = body.Replace("UNITY_BRANCH", "").Replace("UNITY_UNROLL", "");
        body = Regex.Replace(body, @"\bfloat(\w*)\s+(\w+)\(", "public static float$1 $2(");
        string consts = Regex.Replace(WaterSwell.Hlsl(), @"^#.*$", "", RegexOptions.Multiline);
        consts = Regex.Replace(consts, @"static const (\w+) (\w+)\[\d+\] = \{", "public static readonly $1[] $2 = {");
        consts = Regex.Replace(consts, @"static const float2 (\w+) =", "public static readonly float2 $1 =");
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
