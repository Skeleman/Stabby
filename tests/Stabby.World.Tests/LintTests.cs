using Stabby.Lint;

namespace Stabby.World.Tests;

[Trait("Area", "Tools")]
public class LintTests
{
    [Fact]
    public void RepoPassesLint()
    {
        if (Environment.GetEnvironmentVariable("STABBY_LINTED") == "1") return;
        Assert.Empty(Linter.Check(Linter.FindRepo(AppContext.BaseDirectory)));
    }

    [Theory]
    [InlineData("float F() { return 1; } // why\n")]
    [InlineData("// why\nfloat F() { return 1; }\n")]
    [InlineData("float F() { return 1 /* why */; }\n")]
    [InlineData("Shader \"A/B\" { }\n/* a\n b */\n")]
    public void FlagsShaderComments(string text) => Assert.Single(Linter.ShaderCommentProblems("S.hlsl", text));

    [Theory]
    [InlineData("Shader \"Stabby/Clouds\" { }\n")]
    [InlineData("#include \"Packages/a//b.hlsl\"\nfloat F(float a) { return a / 2; }\n")]
    public void IgnoresShaderDivisionAndStrings(string text) => Assert.Empty(Linter.ShaderCommentProblems("S.shader", text));

    static List<string> Randomness(string body, Dictionary<string, string>? allow = null) =>
        Linter.RandomnessProblems("src/Stabby.World/Gen.cs",
            "class Gen { static void Place(GeneratedWorld w, WorldConfig c, float a) { " + body + " } public Gen(ulong worldSeed) { var r = Rng.Stream(worldSeed, \"gen\"); } }",
            allow ?? new Dictionary<string, string>());

    [Theory]
    [InlineData("float s = (float)Math.Sin(a);")]
    [InlineData("float t = MathF.Atan2(a, 1f);")]
    [InlineData("double p = Math.Pow(a, 2);")]
    [InlineData("var r = new System.Random(3);")]
    [InlineData("var r = Rng.Stream(w.Config.Seed ^ 7u, \"gen\");")]
    [InlineData("ulong h = Rng.Mix(c.Seed ^ 5u);")]
    [InlineData("var k = w.Config; uint s = (uint)k.Seed * 3u;")]
    [InlineData("var r = new Rng(0x1234u);")]
    [InlineData("var r = Rng.Stream(0, \"gen\");")]
    [InlineData("const uint WaveSeed = 0x3C6EF372u;")]
    public void FlagsRule5Randomness(string body) => Assert.Single(Randomness(body));

    [Theory]
    [InlineData("var r = Rng.Stream(w.Config.Seed, \"gen\");")]
    [InlineData("var r = Rng.Stream((ulong)c.Seed, \"gen\"); ulong item = Rng.Mix(r.NextU64() ^ 9u);")]
    [InlineData("var g = new Gen(w.Config.Seed);")]
    [InlineData("float p = FMath.Pow(a, 2f); float q = Math.Max(a, 1f);")]
    public void AcceptsNamedStreams(string body) => Assert.Empty(Randomness(body));

    [Fact]
    public void Rule5CoversOnlyGenerationPaths()
    {
        Assert.True(Linter.IsGeneration("src/Stabby.World/Towns.cs"));
        Assert.False(Linter.IsGeneration("src/Stabby.World/WorldChecks.cs"));
        Assert.False(Linter.IsGeneration("src/Stabby.World/Sky.cs"));
        Assert.False(Linter.IsGeneration("src/Stabby.Cli/Program.cs"));
    }

    [Fact]
    public void Rule5AllowListSilencesAMember() =>
        Assert.Empty(Randomness("float s = (float)Math.Sin(a) + (float)Math.Cos(a);", new Dictionary<string, string> { ["rule5:Gen.Place:trig"] = "reason" }));

    const string GameFile = "unity/Assets/Game/Sample.cs";

    static List<string> Metres(string body, Dictionary<string, string>? allow = null) =>
        Linter.MetreProblems(GameFile, "class Grass { float nearM = 5f, reach; int defs; void Draw(float3 a, float3 b, float d, float dist) { " + body + " } }",
            allow ?? new Dictionary<string, string>());

    [Theory]
    [InlineData("if (math.distance(a, b) < 80f) return;")]
    [InlineData("bool near = dist <= nearM;")]
    [InlineData("bool far = 25 < Vector3.Distance(a, b);")]
    [InlineData("bool on = (a - b).magnitude > 2.5f;")]
    public void FlagsMetreDistanceThresholds(string body) => Assert.Single(Metres(body));

    [Theory]
    [InlineData("if (math.distancesq(a, b) < 0.0001f) return;")]
    [InlineData("for (int i = 0; i < defs; i++) { }")]
    [InlineData("bool far = d > 80f;")]
    [InlineData("bool on = math.distance(a, b) < reach * 1.2f;")]
    [InlineData("bool on = Detail.ScreenSize(1f, math.distance(a, b), 935f) > 86.4f;")]
    public void IgnoresOtherComparisons(string body) => Assert.Empty(Metres(body));

    [Fact]
    public void AllowListSilencesAMember() =>
        Assert.Empty(Metres("if (math.distance(a, b) < 80f) return;", new Dictionary<string, string> { ["Grass.Draw"] = "reason" }));

    [Fact]
    public void FlagsBiomeIdStringsInWorldCode()
    {
        const string src = "class F { static readonly string[] Hot = { \"desert\", \"steppe\" }; string s = Rng.Stream(1, \"dunes-x\"); bool B(string id) => id == \"hamada\"; }";
        var ids = new HashSet<string>(StringComparer.Ordinal) { "desert", "steppe", "hamada" };
        Assert.Equal(3, Linter.BiomeIdProblems("src/Stabby.World/F.cs", src, ids, new Dictionary<string, string>()).Count);
        Assert.Equal(2, Linter.BiomeIdProblems("src/Stabby.World/F.cs", src, ids, new Dictionary<string, string> { ["F.cs:desert"] = "reason" }).Count);
    }

    [Fact]
    public void FlagsSiteFitConstantsOutsideContent()
    {
        const string src = "class F { public const float BonesReliefM = 1f, BonesRiverM = 40f; const float HullBuryM = 0.1f, LegFloatM = 0.2f; float WetFloatM = 1f; }";
        Assert.Equal(3, Linter.SiteFitProblems("src/Stabby.World/F.cs", src, new Dictionary<string, string>()).Count);
        Assert.Equal(2, Linter.SiteFitProblems("src/Stabby.World/F.cs", src, new Dictionary<string, string> { ["BonesReliefM"] = "reason" }).Count);
    }

    [Fact]
    public void OnlyDetailCodeIsChecked()
    {
        Assert.True(Linter.IsDetailCode(GameFile));
        Assert.True(Linter.IsDetailCode("src/Stabby.World/Detail.cs"));
        Assert.False(Linter.IsDetailCode("src/Stabby.World/Rivers.cs"));
        Assert.False(Linter.IsDetailCode("unity/Assets/Game/Editor/GameCapture.cs"));
    }

    static List<string> Colours(string body) =>
        Linter.ColourProblems(Linter.KitShader, "float3 Other() { return float3(0.1, 0.2, 0.3); }\nfloat3 Built(float3 a)\n{\n" + body + "\n}\nfloat3 After() { return float3(0.4, 0.5, 0.6); }");

    [Theory]
    [InlineData("return ToLinear(float3(0.42, 0.37, 0.30));")]
    [InlineData("float3 c = a.x < 0.5 ? float3(0.5, 0.4, 0.3) : a; return c;")]
    [InlineData("return lerp(a, float3(0.2f, 0.17f, 0.14f), 0.5);")]
    public void FlagsBuiltInColours(string body) => Assert.Single(Colours(body));

    [Theory]
    [InlineData("return ToLinear(_StabbyKitSrgb[3].rgb) * float3(0.95, 1.05, 0.9);")]
    [InlineData("return lerp(a, dot(a, float3(0.2126, 0.7152, 0.0722)), 0.2);")]
    [InlineData("if (a.x > 0) { a = a * float3(0.5, 0.47, 0.43); } return a;")]
    public void IgnoresKitColoursAndWeights(string body) => Assert.Empty(Colours(body));

    [Fact]
    public void MissingKitFunctionIsAProblem() => Assert.Single(Linter.ColourProblems(Linter.KitShader, "float3 Other() { return 0; }"));

    static List<string> Shader(string body, Dictionary<string, string>? allow = null) =>
        Linter.ShaderProblems("S.shader", "float3 Surf(float3 wp, float fp)\n{\n" + body + "\n}\n", allow ?? new Dictionary<string, string>());

    [Theory]
    [InlineData("float g = OrgNoise3(wp * 29 + 3.1, int3(0, 0, 0)).x;")]
    [InlineData("float w = OrgFade(73, fp);")]
    [InlineData("float4 n = OrgLN3(wp, 20.8, 1.7, fp);")]
    [InlineData("float s = frac(wp.x * 4);")]
    [InlineData("float s = sin(wp.y * 12);")]
    [InlineData("float s = floor(wp.y);")]
    public void FlagsPrivateDetail(string body) => Assert.Single(Shader(body));

    [Theory]
    [InlineData("float4 g = OrgRL3(wp, OrgF(2), 3.1, 2);")]
    [InlineData("float w = OrgRungW(3, fp);")]
    [InlineData("float m = OrgNoise3(wp * 0.4 + 2, int3(0, 0, 0)).x;")]
    [InlineData("float s = sin(wp.y * 12 + OrgNoise3(wp, int3(0, 0, 0)).x * 3);")]
    [InlineData("float a = sin(_Time.y * 2);")]
    public void IgnoresSharedLadderAndMacro(string body) => Assert.Empty(Shader(body));

    [Fact]
    public void AllowListSilencesAFunction() =>
        Assert.Empty(Shader("float s = frac(wp.x * 4);", new Dictionary<string, string> { ["S.shader:Surf"] = "planks" }));

    [Fact]
    public void ShadowPassIsSkipped() =>
        Assert.Empty(Linter.ShaderProblems("S.shader", "Pass { Name \"ShadowCaster\"\nfloat3 F(float3 wp) { return frac(wp); }\n}", new Dictionary<string, string>()));

    static List<string> Shared(Dictionary<string, string>? allow, params (string, string)[] sources) =>
        Linter.SharedShaderProblems(sources, allow ?? new Dictionary<string, string>());

    [Fact]
    public void FunctionDefinedInTwoShaderFilesIsAProblem() =>
        Assert.Equal(2, Shared(null, ("A.shader", "float Fold(float x) { return x; }"), ("B.hlsl", "float Fold(float x) { return x; }")).Count);

    [Fact]
    public void CopyOfASharedHelperIsAProblemOnlyInTheCopy() =>
        Assert.Equal("A.compute", Assert.Single(Shared(null, ("Common.hlsl", "float3 ToLinear(float3 c) { return c; }"), ("A.compute", "float3 ToLinear(float3 c) { return c; }")))[..9]);

    [Fact]
    public void ShadowPassCopyIsAProblem() =>
        Assert.Single(Shared(null, ("Common.hlsl", "float Bayer(float2 p) { return 0; }"), ("A.shader", "Pass { Name \"ShadowCaster\"\nfloat Bayer(float2 p) { return 0; }\n}")));

    [Fact]
    public void EntryPointsAndOverloadsInOneFileAreFine() =>
        Assert.Empty(Shared(null, ("A.shader", "float4 frag(float4 p) { return p; }\nfloat Px(float a) { return a; }\nfloat Px(float a, float b) { return a; }"), ("B.shader", "float4 frag(float4 p) { return p; }")));

    [Theory]
    [InlineData("float l = dot(c, float3(0.2126, 0.7152, 0.0722));")]
    [InlineData("float l = dot(c, float3(0.3, 0.59, 0.11));")]
    [InlineData("static const float m[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };")]
    [InlineData("float3 amb = lerp(float3(0.25, 0.24, 0.22), float3(0.45, 0.5, 0.58), up);")]
    public void SharedConstantOutsideCommonIsAProblem(string body)
    {
        Assert.Single(Shared(null, ("A.shader", body)));
        Assert.Empty(Shared(null, ("Common.hlsl", body)));
    }

    [Theory]
    [InlineData("static const float SlopeRange = 0.1;")]
    [InlineData("static const float SwStart = 12, Gravity = 9.8;")]
    [InlineData("float4 _StabbyLiquid[160];")]
    [InlineData("float FallTime(float d) { return d; }")]
    [InlineData("bool IsSea(float k) { return k > 0.9; }")]
    public void LiquidNameDeclaredOutsideLiquidIsAProblem(string body)
    {
        Assert.Single(Shared(null, ("Water.shader", body)));
        Assert.Empty(Shared(null, ("Liquid.hlsl", body)));
    }

    [Fact]
    public void LiquidNamesInUseAreFine() =>
        Assert.Empty(Shared(null, ("Water.shader", "float t = FallTime(y) * Gravity;\nfloat4 c = Liquid(id, 9);\nfloat a = 19.81 + 0.981;")));

    [Fact]
    public void BareGravityIsAProblemOutsideTheGeneratedConstants()
    {
        Assert.Single(Shared(null, ("FallMist.shader", "float t = sqrt(2 * y / 9.81);")));
        Assert.Single(Shared(null, ("Liquid.hlsl", "float t = sqrt(2 * y / 9.81);")));
        Assert.Empty(Shared(null, ("LiquidConsts.hlsl", "static const float Gravity = 9.81;")));
        Assert.Empty(Shared(new Dictionary<string, string> { ["shared:FallMist.shader:9.81"] = "x" }, ("FallMist.shader", "float t = 9.81;")));
    }

    [Fact]
    public void LiquidReaderNeedsTheCaveAndFogHeaders()
    {
        const string liquid = "#include \"Assets/Viewer/Shaders/Liquid.hlsl\"\n";
        Assert.Single(Shared(null, ("FallMist.shader", liquid)));
        Assert.Single(Shared(null, ("FallMist.shader", liquid + "#include \"Assets/Viewer/Shaders/CaveSky.hlsl\"\n")));
        Assert.Empty(Shared(null, ("FallMist.shader", liquid + "#include \"Assets/Viewer/Shaders/AirLiquid.hlsl\"\n")));
        Assert.Empty(Shared(null, ("Water.shader", liquid + "#include \"Assets/Viewer/Shaders/CaveSky.hlsl\"\n#include \"Assets/Viewer/Shaders/Clouds.hlsl\"\n")));
        Assert.Empty(Shared(new Dictionary<string, string> { ["shared:FallMist.shader:air"] = "x" }, ("FallMist.shader", liquid)));
    }

    [Fact]
    public void PrivateNoiseNeedsAReason()
    {
        const string text = "float StarHash(int3 q) { return 0; }";
        Assert.Single(Shared(null, ("Sky.shader", text)));
        Assert.Empty(Shared(null, ("Organic.hlsl", text)));
        Assert.Empty(Shared(new Dictionary<string, string> { ["shared:Sky.shader:StarHash"] = "integer star lattice" }, ("Sky.shader", text)));
    }

    [Fact]
    public void SharedAllowListSilencesADuplicate() =>
        Assert.Empty(Shared(new Dictionary<string, string> { ["shared:B.shader:ScreenPx"] = "own focal" },
            ("Common.hlsl", "float ScreenPx(float a, float b, float c) { return a; }"), ("B.shader", "float ScreenPx(float a, float b) { return a; }")));

    static List<string> Ecs(string code, Dictionary<string, string>? allow = null) =>
        Linter.EcsProblems(GameFile, code, allow ?? new Dictionary<string, string>());

    [Theory]
    [InlineData("struct Tag : IComponentData { public string Name; }")]
    [InlineData("struct Tag : IBufferElementData { public int[] Values; }")]
    [InlineData("struct Tag : Unity.Entities.ICleanupComponentData { public List<int> Items; }")]
    [InlineData("class Kit { } struct Tag : IComponentData { public Kit Value; }")]
    [InlineData("struct Tag : IComponentData { public Mesh Shape { get; set; } }")]
    [InlineData("class Tag : IComponentData { public int Value; }")]
    public void FlagsManagedComponents(string code) => Assert.Single(Ecs(code));

    [Theory]
    [InlineData("struct Tag : IComponentData { public int A; public float3 B; public Entity C; public FixedString64Bytes D; }")]
    [InlineData("struct Tag : IComponentData { public UnityObjectRef<Mesh> Shape; public BlobAssetReference<Kit> Blob; public static string Name; }")]
    [InlineData("struct Tag : IComponentData { public string Name => \"x\"; public const string Key = \"k\"; }")]
    [InlineData("struct Plain { public string Name; }")]
    public void IgnoresUnmanagedComponents(string code) => Assert.Empty(Ecs(code));

    [Fact]
    public void AllowListSilencesAManagedComponent() =>
        Assert.Empty(Ecs("class Tag : IComponentData { public int Value; }", new Dictionary<string, string> { ["Tag"] = "reason" }));

    const string Copying = "[BurstCompile] partial struct Sys : ISystem { EntityQuery q; [BurstCompile] public void OnUpdate(ref SystemState s) { Step(); } void Step() { var a = q.ToComponentDataArray<Tag>(Allocator.Temp); } }";

    [Theory]
    [InlineData("[BurstCompile] partial struct Sys : ISystem { EntityQuery q; [BurstCompile] public void OnUpdate(ref SystemState s) { var a = q.ToEntityArray(Allocator.Temp); } }")]
    [InlineData(Copying)]
    [InlineData("[BurstCompile] partial struct Sys : ISystem { EntityQuery q; [BurstCompile] public void OnUpdate(ref SystemState s) { this.Step(); } void Step() { var a = q.ToComponentDataListAsync<Tag>(Allocator.Temp, out var h); } }")]
    public void FlagsRecurringCopies(string code) => Assert.Single(Ecs(code));

    [Theory]
    [InlineData("[BurstCompile] partial struct Sys : ISystem { EntityQuery q; [BurstCompile] public void OnCreate(ref SystemState s) { var a = q.ToEntityArray(Allocator.Temp); } [BurstCompile] public void OnUpdate(ref SystemState s) { } }")]
    [InlineData("[BurstCompile] partial struct Sys : ISystem { EntityQuery q; [BurstCompile] public void OnUpdate(ref SystemState s) { } void Unused() { var a = q.ToEntityArray(Allocator.Temp); } }")]
    [InlineData("static class Tools { static void OnUpdate(EntityQuery q) { foreach (var t in SystemAPI.Query<RefRO<Tag>>()) { } } }")]
    public void IgnoresCopiesOutsideUpdate(string code) => Assert.Empty(Ecs(code));

    [Fact]
    public void AllowListSilencesACopy() =>
        Assert.Empty(Ecs(Copying, new Dictionary<string, string> { ["Sys.ToComponentDataArray"] = "copies each arrival once" }));

    [Fact]
    public void FlagsVagueCopyReasons() =>
        Assert.Single(Ecs(Copying, new Dictionary<string, string> { ["Sys.ToComponentDataArray"] = "copies a few states" }));

    const string Structural = "[BurstCompile] partial struct Sys : ISystem { [BurstCompile] public void OnUpdate(ref SystemState s) { foreach (var (t, e) in SystemAPI.Query<RefRO<Tag>>().WithEntityAccess()) s.EntityManager.DestroyEntity(e); } }";

    [Theory]
    [InlineData(Structural)]
    [InlineData("[BurstCompile] partial struct Sys : ISystem { [BurstCompile] public void OnUpdate(ref SystemState s) { foreach (var (t, e) in SystemAPI.Query<RefRO<Tag>>().WithEntityAccess()) { if (t.ValueRO.A > 0) s.EntityManager.AddComponent<Gone>(e); } } }")]
    [InlineData("partial class Sys : SystemBase { protected override void OnUpdate() { foreach (var (t, e) in SystemAPI.Query<RefRO<Tag>>().WithEntityAccess()) EntityManager.Instantiate(e); } }")]
    [InlineData("partial class Sys : SystemBase { protected override void OnUpdate() { Entities.ForEach((Entity e, in Tag t) => { EntityManager.RemoveComponent<Tag>(e); }).Run(); } }")]
    public void FlagsStructuralChangesInEntityLoops(string code) =>
        Assert.Single(Ecs(code, new Dictionary<string, string> { ["Sys"] = "registers meshes with Entities Graphics" }));

    [Theory]
    [InlineData("[BurstCompile] partial struct Sys : ISystem { [BurstCompile] public void OnUpdate(ref SystemState s) { var ecb = new EntityCommandBuffer(Allocator.Temp); foreach (var (t, e) in SystemAPI.Query<RefRO<Tag>>().WithEntityAccess()) ecb.DestroyEntity(e); ecb.Playback(s.EntityManager); } }")]
    [InlineData("[BurstCompile] partial struct Sys : ISystem { [BurstCompile] public void OnUpdate(ref SystemState s) { foreach (var (t, e) in SystemAPI.Query<RefRO<Tag>>().WithEntityAccess()) { } s.EntityManager.CreateEntity(); } }")]
    [InlineData("partial class Sys : SystemBase { protected override void OnUpdate() { Entities.WithStructuralChanges().ForEach((Entity e, in Tag t) => { EntityManager.RemoveComponent<Tag>(e); }).Run(); } }")]
    public void IgnoresBufferedOrOutsideStructuralChanges(string code) =>
        Assert.Empty(Ecs(code, new Dictionary<string, string> { ["Sys"] = "registers meshes with Entities Graphics" }));

    [Fact]
    public void AllowListSilencesAStructuralChange() =>
        Assert.Empty(Ecs(Structural, new Dictionary<string, string> { ["Sys.DestroyEntity"] = "destroys each entity once" }));

    const string Managed = "partial class Sys : SystemBase { protected override void OnUpdate() { } }";

    [Theory]
    [InlineData("builds the managed world")]
    [InlineData("streams regions near players")]
    [InlineData("mentions a mesh and a camera in lower case")]
    public void FlagsVagueSystemReasons(string reason) => Assert.Single(Ecs(Managed, new Dictionary<string, string> { ["Sys"] = reason }));

    [Theory]
    [InlineData("creates the ghost prefab once")]
    [InlineData("drives managed UnityEngine.Light objects")]
    [InlineData("dispatches compute on managed GraphicsBuffers")]
    [InlineData("registers meshes with Entities Graphics")]
    [InlineData("debt: rebuilds a managed list every frame")]
    public void AcceptsHonestSystemReasons(string reason) => Assert.Empty(Ecs(Managed, new Dictionary<string, string> { ["Sys"] = reason }));

    [Fact]
    public void FlagsVagueMonoBehaviourReasons() =>
        Assert.Single(Ecs("sealed class Scene : MonoBehaviour { }", new Dictionary<string, string> { ["Scene"] = "holds materials" }));

    static List<string> MainThread(string code, Dictionary<string, string>? allow = null) =>
        Linter.MainThreadProblems(GameFile, code, allow ?? new Dictionary<string, string>());

    const string Looping = "[BurstCompile] partial struct Sys : ISystem { [BurstCompile] public void OnUpdate(ref SystemState s) { foreach (var t in SystemAPI.Query<RefRW<Tag>>()) t.ValueRW.A++; } }";

    [Theory]
    [InlineData(Looping)]
    [InlineData("partial class Sys : SystemBase { protected override void OnUpdate() { foreach (var (t, e) in SystemAPI.Query<RefRO<Tag>>().WithEntityAccess()) { } } }")]
    [InlineData("[BurstCompile] partial struct Sys : ISystem { public void OnUpdate(ref SystemState s) { new StepJob().Run(); } }")]
    [InlineData("partial class Sys : SystemBase { protected override void OnUpdate() { Entities.ForEach((ref Tag t) => t.A++).Run(); } }")]
    [InlineData("[BurstCompile] partial struct Sys : ISystem { EntityQuery q; public void OnUpdate(ref SystemState s) { new StepJob().Run(q); } }")]
    public void FlagsMainThreadLoops(string code) => Assert.Single(MainThread(code));

    [Theory]
    [InlineData("[BurstCompile] partial struct Sys : ISystem { public void OnUpdate(ref SystemState s) { s.Dependency = new StepJob().ScheduleParallel(s.Dependency); } }")]
    [InlineData("partial class Sys : SystemBase { Task<int> t; protected override void OnUpdate() { t = Task.Run(() => 1); } }")]
    [InlineData("[BurstCompile] partial struct Sys : ISystem { public void OnUpdate(ref SystemState s) { float r = Pose.Run(ref s, 1f); } }")]
    [InlineData("static class Tools { static void Each() { foreach (var t in SystemAPI.Query<RefRO<Tag>>()) { } new StepJob().Run(); } }")]
    public void IgnoresScheduledOrNonSystemWork(string code) => Assert.Empty(MainThread(code));

    [Fact]
    public void AllowListSilencesAMainThreadLoop() =>
        Assert.Empty(MainThread(Looping, new Dictionary<string, string> { ["Sys.Query"] = "debt: b/sim-jobs" }));

    [Theory]
    [InlineData("reads a handful of entities")]
    [InlineData("runs every frame")]
    public void FlagsVagueMainThreadReasons(string reason) =>
        Assert.Single(MainThread(Looping, new Dictionary<string, string> { ["Sys.Query"] = reason }));

    [Theory]
    [InlineData("completes each handle once, after IsCompleted", 0)]
    [InlineData("only after IsCompleted", 1)]
    public void CompleteReasonsMustSayHowOften(string reason, int problems) =>
        Assert.Equal(problems, Linter.BlockingProblems(GameFile, "[BurstCompile] partial struct Sys : ISystem { public void OnUpdate(ref SystemState s) { s.Dependency.Complete(); } }", new Dictionary<string, string> { ["Sys.Complete"] = reason }).Count);

    [Theory]
    [InlineData("[BurstCompile] partial struct Sys : ISystem { public void OnUpdate(ref SystemState s) { s.Dependency.Complete(); } }")]
    [InlineData("partial class Sys : SystemBase { protected override void OnUpdate() { EntityManager.CompleteAllTrackedJobs(); } }")]
    [InlineData("[BurstCompile] partial struct Sys : ISystem { public void OnUpdate(ref SystemState s) { s.CompleteDependency(); } }")]
    [InlineData("[BurstCompile] partial struct Sys : ISystem { NativeArray<JobHandle> h; public void OnUpdate(ref SystemState s) { JobHandle.CompleteAll(h); } }")]
    public void FlagsJobCompletes(string code) => Assert.Single(Linter.BlockingProblems(GameFile, code, new Dictionary<string, string>()));

    static List<string> Teardown(string code, Dictionary<string, string>? allow = null) =>
        Linter.TeardownProblems(GameFile, code, allow ?? new Dictionary<string, string>());

    const string Leaking = "partial class Sys : SystemBase { JobHandle scan; protected override void OnUpdate() { if (JobPoll.Done(scan)) scan = default; } protected override void OnDestroy() { } }";

    [Theory]
    [InlineData(Leaking)]
    [InlineData("partial class Sys : SystemBase { JobHandle scan; protected override void OnUpdate() { } }")]
    [InlineData("public struct Slot { JobHandle h; } [BurstCompile] partial struct Sys : ISystem { Slot slot; public void OnDestroy(ref SystemState s) { slot = default; } }")]
    [InlineData("sealed class Batch { public JobHandle Handle; public void Dispose() { } } partial class Sys : SystemBase { List<Batch> pending; protected override void OnUpdate() { } protected override void OnDestroy() { pending.Clear(); } }")]
    public void FlagsPendingJobsLeftAtTeardown(string code) => Assert.Single(Teardown(code));

    [Theory]
    [InlineData("partial class Sys : SystemBase { JobHandle scan; protected override void OnUpdate() { } protected override void OnDestroy() { JobPoll.Teardown(scan); } }")]
    [InlineData("sealed class Batch { public JobHandle Handle; public void Dispose() { } } partial class Sys : SystemBase { Batch batch; protected override void OnUpdate() { } protected override void OnDestroy() { batch?.Dispose(); } }")]
    [InlineData("partial class Sys : SystemBase { JobHandle scan; protected override void OnUpdate() { } protected override void OnDestroy() { Stop(); } void Stop() { scan.Complete(); } }")]
    [InlineData("public struct Slot { JobHandle h; public void Finish() { h.Complete(); } } [BurstCompile] partial struct Sys : ISystem { Slot slot; public void OnDestroy(ref SystemState s) { slot.Finish(); } }")]
    [InlineData("sealed class Batch { public JobHandle Handle; public void Dispose() { } } partial class Sys : SystemBase { List<Batch> pending; protected override void OnUpdate() { } protected override void OnDestroy() { foreach (var p in pending) { JobPoll.Teardown(p.Handle); p.Dispose(); } } }")]
    [InlineData("[BurstCompile] partial struct Sys : ISystem { public JobHandle Gpu; NativeArray<int> a; public void OnDestroy(ref SystemState s) { var dep = JobHandle.CombineDependencies(s.Dependency, Gpu); a.Dispose(dep); } }")]
    [InlineData("static class Tools { static JobHandle h; } struct Plain { JobHandle h; }")]
    public void AcceptsPendingJobsTornDown(string code) => Assert.Empty(Teardown(code));

    const string LeakingTask = "partial class Sys : SystemBase { Task<Mesh> build; protected override void OnUpdate() { build ??= Task.Run(() => new Mesh()); } protected override void OnDestroy() { } }";

    [Theory]
    [InlineData(LeakingTask)]
    [InlineData("partial class Sys : SystemBase { Task warm; protected override void OnUpdate() { } }")]
    [InlineData("partial class Sys : SystemBase { sealed class Gen { public Task<Blob> Fill; } Gen gen; protected override void OnUpdate() { } protected override void OnDestroy() { gen = null; } }")]
    [InlineData("partial class Sys : SystemBase { List<Task<Blob>> chunks; protected override void OnUpdate() { } protected override void OnDestroy() { chunks.Clear(); } }")]
    public void FlagsPendingTasksLeftAtTeardown(string code) => Assert.Single(Teardown(code));

    [Theory]
    [InlineData("partial class Sys : SystemBase { Task<Mesh> build; protected override void OnUpdate() { } protected override void OnDestroy() { Owned.Release(build, m => m.Dispose()); } }")]
    [InlineData("partial class Sys : SystemBase { sealed class Gen { public Task<Blob> Fill; } Gen gen; protected override void OnUpdate() { } protected override void OnDestroy() { if (gen != null) Owned.Release(gen.Fill, b => b.Dispose()); } }")]
    [InlineData("partial class Sys : SystemBase { List<Task<Blob>> chunks; protected override void OnUpdate() { } protected override void OnDestroy() { foreach (var t in chunks) Owned.Release(t, b => b.Dispose()); } }")]
    public void AcceptsPendingTasksReleased(string code) => Assert.Empty(Teardown(code));

    [Fact]
    public void AllowListSilencesALeftTask() =>
        Assert.Empty(Teardown(LeakingTask, new Dictionary<string, string> { ["Sys.build"] = "yields managed data the GC frees" }));

    [Fact]
    public void AllowListSilencesALeftJob() =>
        Assert.Empty(Teardown(Leaking, new Dictionary<string, string> { ["Sys.scan"] = "the job writes nothing the system owns" }));

    [Fact]
    public void OnlyRuntimeCodeGetsEcsChecks()
    {
        Assert.True(Linter.IsRuntime(GameFile));
        Assert.False(Linter.IsRuntime("unity/Assets/Game/Editor/GameCapture.cs"));
        Assert.False(Linter.IsRuntime("unity/Assets/Viewer/Viewer.cs"));
        Assert.True(Linter.RunsInTheGame("unity/Assets/Viewer/Viewer.cs"));
        Assert.True(Linter.RunsInTheGame("src/Stabby.World/Caves.cs"));
        Assert.False(Linter.RunsInTheGame("unity/Assets/Viewer/Editor/Tool.cs"));
        Assert.False(Linter.RunsInTheGame(Linter.WorkersFile));
        Assert.False(Linter.RunsInTheGame("tools/Stabby.Cli/Program.cs"));
    }

    [Theory]
    [InlineData("Task.Run(() => 1);", 1)]
    [InlineData("System.Threading.Tasks.Task.Factory.StartNew(() => { });", 1)]
    [InlineData("Parallel.For(0, 4, i => { }); Parallel.Invoke(() => { }, () => { });", 2)]
    [InlineData("var a = new Thread(() => { }) { IsBackground = true }; System.Threading.Thread b = new(() => { });", 2)]
    [InlineData("new System.Threading.Timer(_ => { }, null, 5, 5); new Task(() => { }).Start();", 2)]
    [InlineData("ThreadPool.QueueUserWorkItem(_ => { }); names.AsParallel();", 2)]
    [InlineData("build.ContinueWith(t => { }); await build.ConfigureAwait(false);", 2)]
    [InlineData("Workers.Run(\"map\", () => 1); Workers.For(0, 4, i => { }); Workers.Invoke(() => { });", 0)]
    [InlineData("var slots = new Task<int>[2]; Stopwatch.StartNew(); ThreadPool.GetMaxThreads(out _, out _); points.AsParallelWriter();", 0)]
    [InlineData("build.ContinueWith(t => { }, TaskContinuationOptions.ExecuteSynchronously);", 0)]
    [InlineData("new Timer(_ => { }, null, 5, 5);", 0, "Sampler.Timer")]
    public void WorkOutsideTheWorkerBudgetIsFlagged(string code, int problems, string allowed = "") =>
        Assert.Equal(problems, Linter.ThreadProblems(GameFile, $"class Sampler {{ async Task Go() {{ {code} }} }}", new Dictionary<string, string> { [allowed] = "reason" }).Count);

    [Fact]
    public void GenerationOnlyCallsInPlayCodeAreFlagged()
    {
        const string list = "class GenerationOnly { static string[] Types = { \"Erosion\" }; static string[] Members = { \"RockMass.Of\", \"World.Sketch\", \"Detail.new/1\" }; }";
        const string world = "class Erosion { } class RockMass { static RockMass Of(int w) { GenerationOnly.Ran(\"RockMass.Of\"); return null; } } " +
            "class World { void Sketch() { GenerationOnly.Ran(\"World.Sketch\"); } } class Detail { Detail(int w) { GenerationOnly.Ran(\"Detail.new/1\"); } Detail(int w, int s) { } }";
        const string play = "class Look { void Strata(World w) { RockMass.Of(1); w.Sketch(); new Detail(1, 2); } void Tones() { new Detail(1); Erosion.Run(); } }";
        var files = new[] { (Linter.GenOnlyFile, list), ("src/Stabby.World/X.cs", world), ("unity/Assets/Viewer/Look.cs", play), ("unity/Assets/Viewer/Editor/Tool.cs", play) };
        var problems = Linter.GenOnlyProblems(files, new Dictionary<string, string> { ["Look.Strata->World.Sketch"] = "reason" });
        Assert.Equal(3, problems.Count);
        Assert.Contains(problems, p => p.Contains("Look.Strata->RockMass.Of"));
        Assert.Contains(problems, p => p.Contains("Look.Tones->Detail.new/1"));
        Assert.Contains(problems, p => p.Contains("Look.Tones->Erosion"));
        var untripped = Linter.GenOnlyProblems(new[] { (Linter.GenOnlyFile, list), ("src/Stabby.World/X.cs", world.Replace("GenerationOnly.Ran(\"World.Sketch\");", "")) }, new Dictionary<string, string>());
        Assert.Equal([$"{Linter.GenOnlyFile}: World.Sketch has no GenerationOnly.Ran(\"World.Sketch\") tripwire, so the load test cannot see it run"], untripped);
    }

    [Fact]
    public void SweepImpactCoversEveryWorldFile()
    {
        var repo = Linter.FindRepo(AppContext.BaseDirectory);
        var lines = File.ReadAllLines(Path.Combine(repo, "tools", "scripts", "sweep-impact.txt"))
            .Where(l => l.Trim().Length > 0)
            .Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .ToList();
        var problems = new List<string>();
        foreach (var l in lines)
        {
            if (l.Length != 2) { problems.Add($"bad line: {string.Join(" ", l)}"); continue; }
            foreach (var g in l[1].Split(','))
                if (g != "all" && g != "skin" && !WorldChecks.Groups.Contains(g)) problems.Add($"{l[0]} names unknown group {g}");
        }
        var globs = lines.Where(l => l.Length == 2)
            .Select(l => new System.Text.RegularExpressions.Regex("^" + System.Text.RegularExpressions.Regex.Escape(l[0]).Replace(@"\*", ".*").Replace(@"\?", ".") + "$"))
            .ToList();
        foreach (var f in Directory.GetFiles(Path.Combine(repo, "src", "Stabby.World"), "*.cs"))
        {
            var rel = "src/Stabby.World/" + Path.GetFileName(f);
            if (!globs.Any(g => g.IsMatch(rel))) problems.Add($"{rel} has no line in sweep-impact.txt");
        }
        Assert.Empty(problems);
    }
}
