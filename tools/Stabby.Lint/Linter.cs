using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Text.RegularExpressions;

namespace Stabby.Lint;

public static class Linter
{
    public const string AllowFile = "lint-allow.txt";
    static readonly string[] Roots = { "src", "tools", "tests", "unity/Assets" };
    static readonly string[] Skip = { "/bin/", "/obj/", "/artifacts/" };
    const string GameDir = "unity/Assets/Game/";
    const string UnityDir = "unity/Assets/";
    public const string KitShader = "unity/Assets/Viewer/Shaders/ObjectPass.hlsl";
    public const string WorkersFile = "src/Stabby.World/Workers.cs";
    const string KitFunction = "float3 Built(";
    static readonly Regex Colour = new(@"float3\(\s*[0-9.]+f?\s*,\s*[0-9.]+f?\s*,\s*[0-9.]+f?\s*\)");
    static readonly Regex DotWeights = new(@"dot\([^()]*,\s*$");
    static readonly string[] BlockingMembers = { "Wait", "WaitAll", "WaitAny", "GetResult", "Sleep", "Complete", "CompleteAll", "CompleteAllTrackedJobs", "CompleteDependency" };
    static readonly string[] NativeMembers = { "linear", "gamma", "GammaToLinearSpace", "LinearToGammaSpace", "PerlinNoise" };
    static readonly string[] WorldDetailFiles = { "src/Stabby.World/Detail.cs", "src/Stabby.World/FoliageDefs.cs", "src/Stabby.World/ObjectDefs.cs" };
    static readonly string[] DistanceCalls = { "distance", "distancesq", "Distance", "RectDistance", "length", "lengthsq", "magnitude", "sqrMagnitude" };

    public static IEnumerable<string> SourceFiles(string repo) =>
        Roots.Select(r => Path.Combine(repo, r)).Where(Directory.Exists)
            .SelectMany(d => Directory.EnumerateFiles(d, "*.cs", SearchOption.AllDirectories))
            .Select(f => Path.GetRelativePath(repo, f).Replace(Path.DirectorySeparatorChar, '/'))
            .Where(f => !Skip.Any(s => ("/" + f).Contains(s, StringComparison.Ordinal)))
            .OrderBy(f => f, StringComparer.Ordinal);

    static SyntaxTree Parse(string text) =>
        CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.Latest, DocumentationMode.Parse));

    static IEnumerable<SyntaxTrivia> Comments(SyntaxNode root) =>
        root.DescendantTrivia(descendIntoTrivia: true).Where(t =>
            t.IsKind(SyntaxKind.SingleLineCommentTrivia) || t.IsKind(SyntaxKind.MultiLineCommentTrivia) ||
            t.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia) || t.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia));

    public static Dictionary<string, string> ReadAllow(string repo, List<string> problems)
    {
        var allow = new Dictionary<string, string>(StringComparer.Ordinal);
        var path = Path.Combine(repo, AllowFile);
        if (!File.Exists(path)) return allow;
        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            int sp = line.IndexOf(' ', StringComparison.Ordinal);
            if (sp < 0) { problems.Add($"{AllowFile}: '{line}' has no reason"); continue; }
            allow[line[..sp]] = line[(sp + 1)..].Trim();
        }
        return allow;
    }

    public static List<string> Check(string repo)
    {
        var problems = new List<string>();
        var allow = ReadAllow(repo, problems);
        var used = new HashSet<string>(StringComparer.Ordinal);
        var trees = SourceFiles(repo).Select(f => (File: f, Root: Parse(File.ReadAllText(Path.Combine(repo, f))).GetRoot())).ToList();
        var classes = ClassNames(trees.Select(t => t.Root));
        var handles = HandleTypes(trees.Where(t => IsRuntime(t.File)).Select(t => t.Root));
        var takers = SeedTakers(trees.Where(t => IsGeneration(t.File)).Select(t => t.Root));
        var biomeIds = BiomeIds(repo);
        foreach (var (file, root) in trees)
        {
            foreach (var c in Comments(root))
                problems.Add($"{file}:{c.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: comment (put reasons in the commit message)");
            if (IsRuntime(file))
            {
                foreach (var p in EcsProblems(file, root, allow, used, classes)) problems.Add(p);
                foreach (var p in MainThreadProblems(file, root, allow, used)) problems.Add(p);
                foreach (var p in TeardownProblems(file, root, allow, used, handles)) problems.Add(p);
            }
            if (file.StartsWith(UnityDir, StringComparison.Ordinal) && !file.Contains("/Editor/", StringComparison.Ordinal))
                foreach (var p in BlockingProblems(file, root, allow, used)) problems.Add(p);
            if (RunsInTheGame(file))
                foreach (var p in ThreadProblems(file, root, allow, used)) problems.Add(p);
            if (IsDetailCode(file))
                foreach (var p in MetreProblems(file, root, allow, used)) problems.Add(p);
            if (!file.StartsWith("tests/", StringComparison.Ordinal))
                foreach (var p in SiteFitProblems(file, root, allow, used)) problems.Add(p);
            if (IsGeneration(file))
                foreach (var p in RandomnessProblems(file, root, allow, used, takers)) problems.Add(p);
            if (file.StartsWith(WorldDir, StringComparison.Ordinal))
                foreach (var p in BiomeIdProblems(file, root, biomeIds, allow, used)) problems.Add(p);
        }
        foreach (var file in ShaderSources(repo))
            problems.AddRange(ShaderCommentProblems(file, File.ReadAllText(Path.Combine(repo, file))));
        foreach (var file in ShaderFiles(repo))
            problems.AddRange(ShaderProblems(file, File.ReadAllText(Path.Combine(repo, file)), allow, used));
        problems.AddRange(SharedShaderProblems(ShaderSources(repo).Select(f => (f, File.ReadAllText(Path.Combine(repo, f)))), allow, used));
        var kit = Path.Combine(repo, KitShader);
        if (File.Exists(kit)) problems.AddRange(ColourProblems(KitShader, File.ReadAllText(kit)));
        problems.AddRange(GenOnlyProblems(trees, allow, used));
        foreach (var key in allow.Keys.Where(k => !used.Contains(k) && !k.StartsWith(LoadKey, StringComparison.Ordinal)))
            problems.Add($"{AllowFile}: '{key}' matches nothing; remove it");
        return problems;
    }

    static readonly string[] ComponentInterfaces = { "IComponentData", "IBufferElementData", "ICleanupComponentData", "ICleanupBufferElementData" };
    static readonly string[] ManagedTypes = { "string", "object", "dynamic", "String", "Object", "List", "Dictionary", "HashSet", "Queue", "Stack", "Task", "Action", "Func", "StringBuilder", "Exception", "Mesh", "Material", "GameObject", "Transform", "Texture", "Texture2D", "Texture3D", "RenderTexture", "Camera", "Light", "GraphicsBuffer", "ComputeBuffer", "Shader" };
    static readonly string[] CopyMembers = { "ToEntityArray", "ToEntityListAsync", "ToComponentDataArray", "ToComponentDataListAsync", "ToArchetypeChunkArray", "ToArchetypeChunkListAsync" };
    static readonly string[] StructuralMembers = { "CreateEntity", "DestroyEntity", "AddComponent", "AddComponentData", "AddBuffer", "AddSharedComponent", "AddSharedComponentManaged", "RemoveComponent", "Instantiate", "CreateSingleton", "SetSharedComponent", "SetSharedComponentManaged" };
    static readonly Regex Once = new(@"\bonce\b", RegexOptions.IgnoreCase);
    static readonly Regex EngineApi = new(@"\b(Mesh|Light|GraphicsBuffer|URP|Input|GhostPrefabCreation|Camera|Entities Graphics|Texture|Texture2D|SetGlobalColor)(es|s)?\b");
    public const string Debt = "debt:";

    public static bool IsRuntime(string file) =>
        file.StartsWith(GameDir, StringComparison.Ordinal) && !file.Contains("/Editor/", StringComparison.Ordinal);

    public static HashSet<string> ClassNames(IEnumerable<SyntaxNode> roots) =>
        roots.SelectMany(r => r.DescendantNodes().OfType<ClassDeclarationSyntax>()).Select(c => c.Identifier.Text).ToHashSet(StringComparer.Ordinal);

    public static bool IsSystemReason(string reason) =>
        reason.StartsWith(Debt, StringComparison.Ordinal) || Once.IsMatch(reason) || EngineApi.IsMatch(reason);

    static string Unpaced(string file, int line, string key) =>
        $"{file}:{line}: {AllowFile} reason for {key} must say it runs once, name an engine API with no unmanaged form, or start with '{Debt}'";

    public static List<string> EcsProblems(string file, string text, Dictionary<string, string> allow)
    {
        var root = Parse(text).GetRoot();
        return EcsProblems(file, root, allow, new HashSet<string>(StringComparer.Ordinal), ClassNames(new[] { root })).ToList();
    }

    static string LastName(string type) => type[(type.LastIndexOf('.') + 1)..];

    static IEnumerable<string> EcsProblems(string file, SyntaxNode root, Dictionary<string, string> allow, HashSet<string> used, HashSet<string> classes)
    {
        bool Allowed(string key)
        {
            if (!allow.ContainsKey(key)) return false;
            used.Add(key);
            return true;
        }
        int LineOf(SyntaxNode n) => n.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
        foreach (var type in root.DescendantNodes().OfType<TypeDeclarationSyntax>())
        {
            var bases = type.BaseList?.Types.Select(b => b.Type.ToString()).ToList() ?? new List<string>();
            string name = type.Identifier.Text;
            int line = LineOf(type);
            bool allowed = Allowed(name);
            if (type is ClassDeclarationSyntax && bases.Any(b => b is "SystemBase" or "MonoBehaviour") && !allowed)
                yield return $"{file}:{line}: {name} is managed; make it a Burst ISystem or list it in {AllowFile} with a reason";
            if (type is ClassDeclarationSyntax && bases.Any(b => b is "SystemBase" or "MonoBehaviour") && allowed && !IsSystemReason(allow[name]))
                yield return Unpaced(file, line, name);
            if (type is StructDeclarationSyntax && bases.Contains("ISystem") && !allowed &&
                !type.AttributeLists.SelectMany(a => a.Attributes).Any(a => a.Name.ToString() is "BurstCompile" or "BurstCompileAttribute"))
                yield return $"{file}:{line}: ISystem {name} lacks [BurstCompile]";
            bool component = bases.Any(b => ComponentInterfaces.Contains(LastName(b)));
            if (component && type is ClassDeclarationSyntax && !allowed)
                yield return $"{file}:{line}: component {name} is a managed class; make it an unmanaged struct or list {name} in {AllowFile} with a reason";
            if (component && type is StructDeclarationSyntax)
                foreach (var (member, typeSyntax, at) in InstanceMembers(type))
                {
                    if (!IsManaged(typeSyntax, classes)) continue;
                    string key = $"{name}.{member}";
                    if (Allowed(key)) continue;
                    yield return $"{file}:{LineOf(at)}: component {name}.{member} is {typeSyntax}, a managed type; components must be unmanaged";
                }
        }
        foreach (var type in root.DescendantNodes().OfType<TypeDeclarationSyntax>())
        {
            var update = type.Members.OfType<MethodDeclarationSyntax>().FirstOrDefault(m => m.Identifier.Text == "OnUpdate");
            if (update == null) continue;
            string owner = type.Identifier.Text;
            foreach (var method in Reached(type, update))
                foreach (var call in method.DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    if (call.Expression is not MemberAccessExpressionSyntax m || !CopyMembers.Contains(m.Name.Identifier.Text)) continue;
                    string key = $"{owner}.{m.Name.Identifier.Text}";
                    if (Allowed(key))
                    {
                        if (!IsSystemReason(allow[key])) yield return Unpaced(file, LineOf(call), key);
                        continue;
                    }
                    yield return $"{file}:{LineOf(call)}: {m} copies a query every update; iterate with SystemAPI.Query or a job, or list {key} in {AllowFile} with a reason";
                }
        }
        foreach (var body in EntityLoopBodies(root))
            foreach (var call in body.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (call.Expression is not MemberAccessExpressionSyntax m || !StructuralMembers.Contains(m.Name.Identifier.Text)) continue;
                if (LastName(m.Expression.ToString()) != "EntityManager") continue;
                string owner = call.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.Text ?? "";
                string key = $"{owner}.{m.Name.Identifier.Text}";
                if (Allowed(key))
                {
                    if (!IsSystemReason(allow[key])) yield return Unpaced(file, LineOf(call), key);
                    continue;
                }
                yield return $"{file}:{LineOf(call)}: {m} is a structural change inside an entity loop; record it on an EntityCommandBuffer or list {key} in {AllowFile} with a reason";
            }
    }

    static IEnumerable<(string Name, TypeSyntax Type, SyntaxNode At)> InstanceMembers(TypeDeclarationSyntax type)
    {
        foreach (var member in type.Members)
        {
            if (member.Modifiers.Any(t => t.IsKind(SyntaxKind.StaticKeyword) || t.IsKind(SyntaxKind.ConstKeyword))) continue;
            if (member is FieldDeclarationSyntax f && !f.Modifiers.Any(t => t.IsKind(SyntaxKind.FixedKeyword)))
                foreach (var v in f.Declaration.Variables) yield return (v.Identifier.Text, f.Declaration.Type, f);
            if (member is PropertyDeclarationSyntax p && p.ExpressionBody == null && p.AccessorList != null &&
                p.AccessorList.Accessors.All(a => a.Body == null && a.ExpressionBody == null))
                yield return (p.Identifier.Text, p.Type, p);
        }
    }

    static bool IsManaged(TypeSyntax type, HashSet<string> classes) => type switch
    {
        ArrayTypeSyntax => true,
        NullableTypeSyntax n => IsManaged(n.ElementType, classes),
        PredefinedTypeSyntax p => p.Keyword.Text is "string" or "object" or "dynamic",
        QualifiedNameSyntax q => IsManaged(q.Right, classes),
        AliasQualifiedNameSyntax a => IsManaged(a.Name, classes),
        SimpleNameSyntax s => ManagedTypes.Contains(s.Identifier.Text) || classes.Contains(s.Identifier.Text),
        _ => false,
    };

    static IEnumerable<MethodDeclarationSyntax> Reached(TypeDeclarationSyntax type, MethodDeclarationSyntax start)
    {
        var methods = type.Members.OfType<MethodDeclarationSyntax>().ToLookup(m => m.Identifier.Text);
        var seen = new HashSet<MethodDeclarationSyntax> { start };
        var todo = new Queue<MethodDeclarationSyntax>(seen);
        while (todo.Count > 0)
        {
            var m = todo.Dequeue();
            yield return m;
            foreach (var call in m.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                string callee = call.Expression switch
                {
                    IdentifierNameSyntax i => i.Identifier.Text,
                    GenericNameSyntax g => g.Identifier.Text,
                    MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } t => t.Name.Identifier.Text,
                    _ => "",
                };
                foreach (var next in methods[callee])
                    if (seen.Add(next)) todo.Enqueue(next);
            }
        }
    }

    static IEnumerable<SyntaxNode> EntityLoopBodies(SyntaxNode root)
    {
        foreach (var loop in root.DescendantNodes().OfType<CommonForEachStatementSyntax>())
            if (loop.Expression.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>().Any(m => m.ToString().StartsWith("SystemAPI.Query", StringComparison.Ordinal)))
                yield return loop.Statement;
        foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (call.Expression is not MemberAccessExpressionSyntax { Name.Identifier.Text: "ForEach" } m) continue;
            var chain = m.Expression.ToString();
            if (!chain.StartsWith("Entities", StringComparison.Ordinal) || chain.Contains("WithStructuralChanges", StringComparison.Ordinal)) continue;
            foreach (var lambda in call.ArgumentList.Arguments.Select(a => a.Expression).OfType<LambdaExpressionSyntax>())
                yield return lambda.Body;
        }
    }

    public static List<string> MainThreadProblems(string file, string text, Dictionary<string, string> allow) =>
        MainThreadProblems(file, Parse(text).GetRoot(), allow, new HashSet<string>(StringComparer.Ordinal)).ToList();

    public static List<string> BlockingProblems(string file, string text, Dictionary<string, string> allow) =>
        BlockingProblems(file, Parse(text).GetRoot(), allow, new HashSet<string>(StringComparer.Ordinal)).ToList();

    static string? SystemOf(SyntaxNode node) =>
        node.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault(t => t.BaseList != null &&
            t.BaseList.Types.Select(b => LastName(b.Type.ToString())).Any(b => b is "ISystem" or "SystemBase"))?.Identifier.Text;

    static bool IsJobRun(InvocationExpressionSyntax call, MemberAccessExpressionSyntax m) =>
        m.Name.Identifier.Text == "Run" && LastName(m.Expression.ToString()) != "Task" &&
        call.ArgumentList.Arguments.Count <= 1 && call.ArgumentList.Arguments.All(a => a.RefKindKeyword.IsKind(SyntaxKind.None));

    static IEnumerable<string> MainThreadProblems(string file, SyntaxNode root, Dictionary<string, string> allow, HashSet<string> used)
    {
        foreach (var loop in root.DescendantNodes().OfType<CommonForEachStatementSyntax>())
        {
            if (!loop.Expression.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>().Any(m => m.ToString().StartsWith("SystemAPI.Query", StringComparison.Ordinal))) continue;
            var owner = SystemOf(loop);
            if (owner == null) continue;
            string key = $"{owner}.Query";
            int line = loop.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            if (allow.TryGetValue(key, out var why))
            {
                used.Add(key);
                if (!IsSystemReason(why)) yield return Unpaced(file, line, key);
                continue;
            }
            yield return $"{file}:{line}: foreach over SystemAPI.Query runs on the main thread; schedule an IJobEntity or IJobChunk or list {key} in {AllowFile} with a reason";
        }
        foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (call.Expression is not MemberAccessExpressionSyntax m || !IsJobRun(call, m)) continue;
            var owner = SystemOf(call);
            if (owner == null) continue;
            string key = $"{owner}.Run";
            int line = call.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            if (allow.TryGetValue(key, out var why))
            {
                used.Add(key);
                if (!IsSystemReason(why)) yield return Unpaced(file, line, key);
                continue;
            }
            yield return $"{file}:{line}: {m} runs a job on the main thread; schedule it or list {key} in {AllowFile} with a reason";
        }
    }

    public static HashSet<string> HandleTypes(IEnumerable<SyntaxNode> roots) =>
        Grow(new HashSet<string>(StringComparer.Ordinal) { "JobHandle", "Task" }, roots.SelectMany(r => r.DescendantNodes().OfType<TypeDeclarationSyntax>()).Where(t => !IsHidden(t)));

    static HashSet<string> LocalHandles(SyntaxNode root, HashSet<string> shared) =>
        Grow(new HashSet<string>(shared, StringComparer.Ordinal), root.DescendantNodes().OfType<TypeDeclarationSyntax>());

    static bool IsHidden(TypeDeclarationSyntax t) =>
        t.Parent is TypeDeclarationSyntax && !t.Modifiers.Any(m => m.IsKind(SyntaxKind.PublicKeyword) || m.IsKind(SyntaxKind.InternalKeyword));

    static HashSet<string> Grow(HashSet<string> handles, IEnumerable<TypeDeclarationSyntax> candidates)
    {
        var types = candidates.Where(t => !IsSystem(t)).ToList();
        bool grew = true;
        while (grew)
        {
            grew = false;
            foreach (var t in types)
                if (!handles.Contains(t.Identifier.Text) && InstanceMembers(t).Any(m => HoldsHandle(m.Type, handles)))
                    grew |= handles.Add(t.Identifier.Text);
        }
        return handles;
    }

    static bool IsSystem(TypeDeclarationSyntax t) =>
        t.BaseList != null && t.BaseList.Types.Select(b => LastName(b.Type.ToString())).Any(b => b is "ISystem" or "SystemBase");

    static bool HoldsHandle(TypeSyntax type, HashSet<string> handles) =>
        type.DescendantNodesAndSelf().OfType<SimpleNameSyntax>().Any(n => handles.Contains(n.Identifier.Text));

    public static List<string> TeardownProblems(string file, string text, Dictionary<string, string> allow)
    {
        var root = Parse(text).GetRoot();
        return TeardownProblems(file, root, allow, new HashSet<string>(StringComparer.Ordinal), HandleTypes(new[] { root })).ToList();
    }

    static IEnumerable<string> TeardownProblems(string file, SyntaxNode root, Dictionary<string, string> allow, HashSet<string> used, HashSet<string> shared)
    {
        var handles = LocalHandles(root, shared);
        foreach (var type in root.DescendantNodes().OfType<TypeDeclarationSyntax>().Where(IsSystem))
        {
            var destroy = type.Members.OfType<MethodDeclarationSyntax>().FirstOrDefault(m => m.Identifier.Text == "OnDestroy");
            var named = destroy == null ? new HashSet<string>(StringComparer.Ordinal) : TornDown(Reached(type, destroy));
            foreach (var (member, typeSyntax, at) in InstanceMembers(type))
            {
                if (!HoldsHandle(typeSyntax, handles) || named.Contains(member)) continue;
                string key = $"{type.Identifier.Text}.{member}";
                if (allow.ContainsKey(key)) { used.Add(key); continue; }
                int line = at.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                yield return $"{file}:{line}: {key} holds a pending job or task that OnDestroy never tears down; call JobPoll.Teardown or Owned.Release on it in OnDestroy or list {key} in {AllowFile} with a reason";
            }
        }
    }

    static readonly string[] TeardownMembers = { "Teardown", "Complete", "Dispose", "Release", "Finish" };

    static bool IsTeardown(InvocationExpressionSyntax call) => TeardownMembers.Contains(CalledName(call.Expression));

    static HashSet<string> TornDown(IEnumerable<MethodDeclarationSyntax> methods)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        void Add(SyntaxNode n) { foreach (var i in n.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>()) names.Add(i.Identifier.Text); }
        foreach (var m in methods)
        {
            foreach (var call in m.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(IsTeardown))
            {
                if (call.Expression is MemberAccessExpressionSyntax acc) Add(acc.Expression);
                else if (call.Expression is MemberBindingExpressionSyntax && call.Parent is ConditionalAccessExpressionSyntax cond) Add(cond.Expression);
                Add(call.ArgumentList);
            }
            foreach (var loop in m.DescendantNodes().OfType<CommonForEachStatementSyntax>())
                if (loop.Statement.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Any(IsTeardown)) Add(loop.Expression);
            foreach (var local in m.DescendantNodes().OfType<VariableDeclaratorSyntax>().Reverse())
                if (local.Initializer != null && names.Contains(local.Identifier.Text)) Add(local.Initializer.Value);
        }
        return names;
    }

    static IEnumerable<string> BlockingProblems(string file, SyntaxNode root, Dictionary<string, string> allow, HashSet<string> used)
    {
        foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (call.Expression is not MemberAccessExpressionSyntax m || !BlockingMembers.Contains(m.Name.Identifier.Text)) continue;
            string owner = call.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.Text ?? "";
            string key = $"{owner}.{m.Name.Identifier.Text}";
            int line = call.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            if (allow.TryGetValue(key, out var why))
            {
                used.Add(key);
                if (!IsSystemReason(why)) yield return Unpaced(file, line, key);
                continue;
            }
            yield return $"{file}:{line}: {m} blocks the main thread; poll IsCompleted instead or list {key} in {AllowFile} with a reason";
        }
        foreach (var acc in root.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
        {
            if (acc.Name.Identifier.Text != "Result" || acc.Parent is InvocationExpressionSyntax) continue;
            if (IsGuarded(acc)) continue;
            string owner = acc.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.Text ?? "";
            string key = $"{owner}.Result";
            int line = acc.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            if (allow.TryGetValue(key, out var why))
            {
                used.Add(key);
                if (!IsSystemReason(why)) yield return Unpaced(file, line, key);
                continue;
            }
            yield return $"{file}:{line}: {acc} may block; read Result only after an IsCompleted check in the same method";
        }
        foreach (var acc in root.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
        {
            string name = acc.Name.Identifier.Text;
            if (!NativeMembers.Contains(name)) continue;
            string owner = acc.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.Text ?? "";
            string key = $"{owner}.{name}";
            int line = acc.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            if (allow.TryGetValue(key, out var why))
            {
                used.Add(key);
                if (!IsSystemReason(why)) yield return Unpaced(file, line, key);
                continue;
            }
            yield return $"{file}:{line}: {acc} calls native engine code, unsafe on worker threads; use a managed version or list {key} in {AllowFile} with a reason";
        }
    }

    public static bool RunsInTheGame(string file) =>
        file.StartsWith(UnityDir, StringComparison.Ordinal) && !file.Contains("/Editor/", StringComparison.Ordinal) ||
        file.StartsWith("src/", StringComparison.Ordinal) && file != WorkersFile;

    public static List<string> ThreadProblems(string file, string text, Dictionary<string, string> allow) =>
        ThreadProblems(file, Parse(text).GetRoot(), allow, new HashSet<string>(StringComparer.Ordinal)).ToList();

    static IEnumerable<string> ThreadProblems(string file, SyntaxNode root, Dictionary<string, string> allow, HashSet<string> used)
    {
        foreach (var node in root.DescendantNodes())
        {
            var start = ThreadStart(node);
            if (start == null) continue;
            string owner = node.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.Text ?? "";
            string key = $"{owner}.{start}";
            if (allow.ContainsKey(key)) { used.Add(key); continue; }
            int line = node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            yield return $"{file}:{line}: {start} starts work outside the worker budget and can take the graphics thread's core; use Workers.Run, Workers.For or Workers.Invoke or list {key} in {AllowFile} with a reason";
        }
    }

    static string? ThreadStart(SyntaxNode node)
    {
        if (node is BaseObjectCreationExpressionSyntax made)
        {
            var type = made is ObjectCreationExpressionSyntax full ? full.Type : (made.Parent?.Parent?.Parent as VariableDeclarationSyntax)?.Type;
            string name = ((type as QualifiedNameSyntax)?.Right ?? type as SimpleNameSyntax)?.Identifier.Text ?? "";
            return name is "Thread" or "Timer" or "Task" ? name : null;
        }
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax m } call) return null;
        string member = m.Name.Identifier.Text;
        bool starts = LastName(m.Expression.ToString()) switch
        {
            "Task" => member == "Run",
            "Parallel" => true,
            "ThreadPool" => !member.StartsWith("Get", StringComparison.Ordinal),
            "Stopwatch" => false,
            _ => member is "StartNew" or "AsParallel" or "ConfigureAwait" ||
                member == "ContinueWith" && !call.ArgumentList.ToString().Contains("ExecuteSynchronously", StringComparison.Ordinal),
        };
        return starts ? member : null;
    }

    public static List<string> ColourProblems(string file, string text)
    {
        var problems = new List<string>();
        int start = text.IndexOf(KitFunction, StringComparison.Ordinal);
        if (start < 0) { problems.Add($"{file}: {KitFunction.TrimEnd('(')} not found"); return problems; }
        int open = text.IndexOf('{', start), depth = 0, end = open;
        for (; end < text.Length; end++)
        {
            if (text[end] == '{') depth++;
            else if (text[end] == '}' && --depth == 0) break;
        }
        foreach (Match m in Colour.Matches(text[..end], open))
        {
            var before = text[..m.Index].TrimEnd();
            if (before.EndsWith('*') || DotWeights.IsMatch(before)) continue;
            int line = text.AsSpan(0, m.Index).Count('\n') + 1;
            problems.Add($"{file}:{line}: {m.Value} is a built-in colour; name a library material in content/materials.json kit");
        }
        return problems;
    }

    public static IEnumerable<string> ShaderFiles(string repo) =>
        ShaderSources(repo).Where(f => !f.EndsWith(".compute", StringComparison.Ordinal) && !ShaderExempt.Contains(Path.GetFileName(f)));

    public static IEnumerable<string> ShaderSources(string repo)
    {
        var dir = Path.Combine(repo, UnityDir);
        if (!Directory.Exists(dir)) return Enumerable.Empty<string>();
        return Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories)
            .Where(f => ShaderExtensions.Any(e => f.EndsWith(e, StringComparison.Ordinal)))
            .Select(f => Path.GetRelativePath(repo, f).Replace(Path.DirectorySeparatorChar, '/'))
            .OrderBy(f => f, StringComparer.Ordinal);
    }

    public static List<string> ShaderCommentProblems(string file, string text)
    {
        var problems = new List<string>();
        int Line(int at) => text.AsSpan(0, at).Count('\n') + 1;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '"')
            {
                for (i++; i < text.Length && text[i] != '"' && text[i] != '\n'; i++)
                    if (text[i] == '\\') i++;
                continue;
            }
            if (c != '/' || i + 1 >= text.Length || (text[i + 1] != '/' && text[i + 1] != '*')) continue;
            problems.Add($"{file}:{Line(i)}: comment (put reasons in the commit message)");
            if (text[i + 1] == '/') { while (i < text.Length && text[i] != '\n') i++; }
            else
            {
                int end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = end < 0 ? text.Length : end + 1;
            }
        }
        return problems;
    }

    public const string SharedShader = "Common.hlsl";
    static readonly string[] ShaderExtensions = { ".shader", ".hlsl", ".compute" };
    static readonly string[] NoiseHomes = { SharedShader, "Organic.hlsl" };
    static readonly string[] EntryPoints = { "vert", "frag", "Vert", "Frag" };
    static readonly Regex PrivateNoise = new(@"Hash|Noise|Rand");
    static readonly (string Name, Regex Pattern)[] SharedConstants =
    {
        ("luma", new Regex(@"0\.2126\s*,\s*0\.7152\s*,\s*0\.0722|0\.3\s*,\s*0\.59\s*,\s*0\.11|0\.299\s*,\s*0\.587\s*,\s*0\.114")),
        ("bayer", new Regex(@"\b0\s*,\s*8\s*,\s*2\s*,\s*10\b")),
        ("ambient fallback", new Regex(@"0\.25\s*,\s*0\.24\s*,\s*0\.22|0\.45\s*,\s*0\.5\s*,\s*0\.58")),
    };
    public const string LiquidShader = "Liquid.hlsl";
    public const string LiquidConstants = "LiquidConsts.hlsl";
    static readonly string[] LiquidNames = { "_StabbyLiquid", "Liquid", "SlopeRange", "Gravity", "DischargeResponse", "FallTime", "LiquidSea", "LiquidLake", "LiquidPool", "SeaGate", "LakeGate", "DischargeOctaves", "IsSea", "IsOpen" };
    public const string AirLiquidShader = "AirLiquid.hlsl";
    static readonly Regex ReadsLiquid = new(@"#include\s+""[^""]*/Liquid\.hlsl""");
    static readonly Regex[] AirHeaders = { new(@"#include\s+""[^""]*/CaveSky\.hlsl"""), new(@"#include\s+""[^""]*/(?:Sky|Clouds)\.hlsl""") };
    static readonly Regex IncludesAir = new(@"#include\s+""[^""]*/AirLiquid\.hlsl""");
    static readonly Regex BareGravity = new(@"(?<![\w.])9\.81(?![\d])");
    static Regex LiquidDeclaration(string name) =>
        new(@"\b(?:float|half|int|uint|bool)[1-4]?(?:x[1-4])?\s+(?:[^;{}()=,]*(?:=[^;{}(),]*)?,)*?\s*" + Regex.Escape(name) + @"\s*[\[=;,()]");
    static readonly (string Name, Regex Pattern)[] LiquidDeclarations = LiquidNames.Select(n => (n, LiquidDeclaration(n))).ToArray();

    public static List<string> SharedShaderProblems(IEnumerable<(string File, string Text)> sources, Dictionary<string, string> allow) =>
        SharedShaderProblems(sources, allow, new HashSet<string>(StringComparer.Ordinal));

    static List<string> SharedShaderProblems(IEnumerable<(string File, string Text)> sources, Dictionary<string, string> allow, HashSet<string> used)
    {
        var problems = new List<string>();
        var defined = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        bool Allowed(string file, string name)
        {
            string key = $"shared:{file}:{name}";
            if (!allow.ContainsKey(key)) return false;
            used.Add(key);
            return true;
        }
        foreach (var (file, text) in sources)
        {
            bool home = Path.GetFileName(file) == SharedShader;
            foreach (var name in Function.Matches(text).Select(m => m.Groups[1].Value).Distinct().Where(n => !EntryPoints.Contains(n)))
            {
                if (!defined.TryGetValue(name, out var files)) defined[name] = files = new SortedSet<string>(StringComparer.Ordinal);
                files.Add(file);
                if (PrivateNoise.IsMatch(name) && !NoiseHomes.Contains(Path.GetFileName(file)) && !Allowed(file, name))
                    problems.Add($"{file}: {name} is a private hash or noise; use {SharedShader} or Organic.hlsl, or list shared:{file}:{name} in {AllowFile} with a reason");
            }
            string leaf = Path.GetFileName(file);
            if (leaf != LiquidConstants && BareGravity.IsMatch(text) && !Allowed(file, "9.81"))
                problems.Add($"{file}: bare 9.81; use Gravity or FallTime from {LiquidShader} or list shared:{file}:9.81 in {AllowFile} with a reason");
            if (ReadsLiquid.IsMatch(text) && !IncludesAir.IsMatch(text) && !AirHeaders.All(h => h.IsMatch(text)) && !Allowed(file, "air"))
                problems.Add($"{file}: reads _StabbyLiquid without the cave and fog headers; include {AirLiquidShader} or list shared:{file}:air in {AllowFile} with a reason");
            if (leaf != LiquidShader && leaf != LiquidConstants)
                foreach (var (name, pattern) in LiquidDeclarations)
                    if (pattern.IsMatch(text) && !Allowed(file, name))
                        problems.Add($"{file}: {name} is declared locally; include {LiquidShader} or list shared:{file}:{name} in {AllowFile} with a reason");
            if (home) continue;
            foreach (var (name, pattern) in SharedConstants)
                if (pattern.IsMatch(text) && !Allowed(file, name))
                    problems.Add($"{file}: {name} constant is written out; use the one in {SharedShader} or list shared:{file}:{name} in {AllowFile} with a reason");
        }
        foreach (var (name, files) in defined.Where(d => d.Value.Count > 1))
            foreach (var file in files.Where(f => Path.GetFileName(f) != SharedShader && !Allowed(f, name)))
                problems.Add($"{file}: {name} is also defined in {string.Join(", ", files.Where(f => f != file))}; keep one definition in {SharedShader} or list shared:{file}:{name} in {AllowFile} with a reason");
        return problems;
    }

    static readonly string[] ShaderExempt = { "Organic.hlsl", "Look.hlsl", "TerrainStitch.hlsl", "Contact.hlsl", "Wind.hlsl" };
    static readonly Regex NoiseCall = new(@"\b(OrgFade|OrgL2|OrgL3|OrgLN2|OrgLN3|OrgFbm2|OrgFbm3|OrgNoise2|OrgNoise3|OrgRL2|OrgRL3|OrgRP2|OrgRP3|NtL2|NtLN2|NtFbm2|NtNoise2|NtRL2)\(");
    static readonly Regex PatternCall = new(@"\b(floor|frac|step|sin|cos)\(");
    static readonly Regex Scaled = new(@"\*\s*(\d+(?:\.\d+)?)(?![\w.])");
    static readonly Regex Number = new(@"^\s*(\d+(?:\.\d+)?)\s*$");
    static readonly Regex Position = new(@"\b(wp|p|q|l|pos|positionWS|worldPos|lp|pw|qa|wa)\b");
    static readonly Regex Function = new(@"^\s*(?:inline\s+|static\s+)?(?:float|half|int|uint|bool|void|fixed)[1-4]?(?:x[1-4])?\s+(\w+)\s*\(", RegexOptions.Multiline);
    static readonly Regex PassStart = new(@"\bPass\s*\{");
    const double PrivateFrequency = 2.5;

    public static List<string> ShaderProblems(string file, string text, Dictionary<string, string> allow) =>
        ShaderProblems(file, text, allow, new HashSet<string>(StringComparer.Ordinal)).ToList();

    static IEnumerable<string> ShaderProblems(string file, string text, Dictionary<string, string> allow, HashSet<string> used)
    {
        text = DropShadowPasses(text);
        var funcs = Function.Matches(text).Select(m => (m.Index, m.Groups[1].Value)).ToList();
        string Key(int at) => $"{file}:{funcs.LastOrDefault(f => f.Index <= at).Value ?? ""}";
        int Line(int at) => text.AsSpan(0, at).Count('\n') + 1;
        foreach (Match m in NoiseCall.Matches(text))
        {
            var args = SplitArgs(text, m.Index + m.Length);
            if (args.Count == 0) continue;
            string name = m.Groups[1].Value;
            bool hit = name switch
            {
                "OrgFade" => IsHigh(args[0]),
                "OrgNoise2" or "OrgNoise3" or "NtNoise2" => Scaled.Matches(args[0]).Any(s => IsHigh(s.Groups[1].Value)),
                _ => args.Count > 1 && IsHigh(args[1]),
            };
            if (!hit) continue;
            string key = Key(m.Index);
            if (allow.ContainsKey(key)) { used.Add(key); continue; }
            yield return $"{file}:{Line(m.Index)}: {name} uses a private detail frequency; use OrgF(k)/OrgRungW(k) from Organic.hlsl or list {key} in {AllowFile} with a reason";
        }
        foreach (Match m in PatternCall.Matches(text))
        {
            var args = SplitArgs(text, m.Index + m.Length);
            string all = string.Join(",", args);
            if (!Position.IsMatch(all) || all.Contains("Org", StringComparison.Ordinal) || all.Contains("NtLN2(", StringComparison.Ordinal) || all.Contains("NtNoise2(", StringComparison.Ordinal)) continue;
            string key = Key(m.Index);
            if (allow.ContainsKey(key)) { used.Add(key); continue; }
            yield return $"{file}:{Line(m.Index)}: {m.Groups[1].Value} on a position draws a clean line; warp it with Organic.hlsl noise or list {key} in {AllowFile} with a reason";
        }
    }

    static bool IsHigh(string arg)
    {
        var m = Number.Match(arg);
        return m.Success && double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) >= PrivateFrequency;
    }

    static string DropShadowPasses(string text)
    {
        int at;
        while ((at = text.IndexOf("Name \"ShadowCaster\"", StringComparison.Ordinal)) >= 0)
        {
            var next = PassStart.Match(text, at);
            int end = next.Success ? next.Index : text.Length;
            text = text[..at] + new string('\n', text.AsSpan(at, end - at).Count('\n')) + text[end..];
        }
        return text;
    }

    static List<string> SplitArgs(string text, int start)
    {
        var args = new List<string>();
        var cur = new System.Text.StringBuilder();
        int depth = 0;
        for (int i = start; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '(' || c == '[') depth++;
            else if (c == ')' || c == ']')
            {
                if (depth == 0) { args.Add(cur.ToString()); return args; }
                depth--;
            }
            if (c == ',' && depth == 0) { args.Add(cur.ToString()); cur.Clear(); continue; }
            cur.Append(c);
        }
        return args;
    }

    public static bool IsDetailCode(string file) =>
        WorldDetailFiles.Contains(file) || file.StartsWith(GameDir, StringComparison.Ordinal) && !file.Contains("/Editor/", StringComparison.Ordinal);

    public static List<string> MetreProblems(string file, string text, Dictionary<string, string> allow) =>
        MetreProblems(file, Parse(text).GetRoot(), allow, new HashSet<string>(StringComparer.Ordinal)).ToList();

    const string WorldDir = "src/Stabby.World/";

    public static HashSet<string> BiomeIds(string repo)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var b in Stabby.Content.ContentLoader.LoadBiomes(Path.Combine(repo, "content")))
        {
            ids.Add(b.Id);
            foreach (var v in b.Variants) ids.Add(v.Id);
        }
        return ids;
    }

    public static List<string> BiomeIdProblems(string file, string text, HashSet<string> ids, Dictionary<string, string> allow) =>
        BiomeIdProblems(file, Parse(text).GetRoot(), ids, allow, new HashSet<string>(StringComparer.Ordinal)).ToList();

    static IEnumerable<string> BiomeIdProblems(string file, SyntaxNode root, HashSet<string> ids, Dictionary<string, string> allow, HashSet<string> used)
    {
        foreach (var lit in root.DescendantNodes().OfType<LiteralExpressionSyntax>().Where(l => l.IsKind(SyntaxKind.StringLiteralExpression)))
        {
            string value = lit.Token.ValueText;
            if (!ids.Contains(value)) continue;
            string key = Path.GetFileName(file) + ":" + value;
            if (allow.ContainsKey(key)) { used.Add(key); continue; }
            int line = lit.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            yield return $"{file}:{line}: \"{value}\" is a biome id; give the biome a tag in content/biomes.json and ask Biomes.Has, or list {key} in {AllowFile} with a reason";
        }
    }

    static readonly Regex SiteFitName = new(@".(ReliefM|BuryM|FloatM)$");

    public static List<string> SiteFitProblems(string file, string text, Dictionary<string, string> allow) =>
        SiteFitProblems(file, Parse(text).GetRoot(), allow, new HashSet<string>(StringComparer.Ordinal)).ToList();

    static IEnumerable<string> SiteFitProblems(string file, SyntaxNode root, Dictionary<string, string> allow, HashSet<string> used)
    {
        foreach (var field in root.DescendantNodes().OfType<FieldDeclarationSyntax>().Where(f => f.Modifiers.Any(SyntaxKind.ConstKeyword)))
            foreach (var v in field.Declaration.Variables)
            {
                string name = v.Identifier.Text;
                if (!SiteFitName.IsMatch(name)) continue;
                if (allow.ContainsKey(name)) { used.Add(name); continue; }
                int line = v.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                yield return $"{file}:{line}: {name} is a site-fit tolerance; put it in the landmark's placement.siteFit in content/objects.json or list {name} in {AllowFile} with a reason";
            }
    }

    static IEnumerable<string> MetreProblems(string file, SyntaxNode root, Dictionary<string, string> allow, HashSet<string> used)
    {
        foreach (var cmp in root.DescendantNodes().OfType<BinaryExpressionSyntax>())
        {
            if (!cmp.IsKind(SyntaxKind.LessThanExpression) && !cmp.IsKind(SyntaxKind.LessThanOrEqualExpression) &&
                !cmp.IsKind(SyntaxKind.GreaterThanExpression) && !cmp.IsKind(SyntaxKind.GreaterThanOrEqualExpression)) continue;
            ExpressionSyntax limit;
            if (IsDistance(cmp.Left)) limit = cmp.Right;
            else if (IsDistance(cmp.Right)) limit = cmp.Left;
            else continue;
            if (!IsMetres(limit)) continue;
            string owner = cmp.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.Text ?? "";
            string member = cmp.Ancestors().OfType<MemberDeclarationSyntax>().Select(MemberName).FirstOrDefault(n => n.Length > 0) ?? "";
            string key = $"{owner}.{member}";
            if (allow.ContainsKey(key)) { used.Add(key); continue; }
            int line = cmp.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            yield return $"{file}:{line}: {cmp} compares a distance with metres; use Detail.ScreenSize/Reach with a pixel threshold in content/ or list {key} in {AllowFile} with a reason";
        }
    }

    static readonly string[] NotGeneration = { "CreatureHerd.cs", "Sky.cs", "WorldFile.cs" };
    const string WorldSeed = "worldSeed";
    static readonly string[] MathTypes = { "Math", "MathF", "System.Math", "System.MathF" };
    static readonly string[] TrigMembers = { "Sin", "Cos", "Tan", "Asin", "Acos", "Atan", "Atan2", "Sinh", "Cosh", "Tanh", "SinCos" };
    static readonly string[] FMathMembers = { "Pow", "Exp", "Log", "Log2", "Log10" };
    static readonly string[] SeedCalls = { "Rng.Stream", "Rng.Mix" };

    public static bool IsGeneration(string file) =>
        file.StartsWith(WorldDir, StringComparison.Ordinal) && !file.EndsWith("Checks.cs", StringComparison.Ordinal) &&
        !NotGeneration.Contains(Path.GetFileName(file));

    public static List<string> RandomnessProblems(string file, string text, Dictionary<string, string> allow) =>
        RandomnessProblems(file, Parse(text).GetRoot(), allow, new HashSet<string>(StringComparer.Ordinal), SeedTakers(new[] { Parse(text).GetRoot() })).ToList();

    static HashSet<string> SeedTakers(IEnumerable<SyntaxNode> roots) =>
        roots.SelectMany(r => r.DescendantNodes().OfType<ParameterSyntax>())
            .Where(p => p.Identifier.Text == WorldSeed && p.Parent?.Parent is BaseMethodDeclarationSyntax)
            .Select(p => p.Parent!.Parent switch
            {
                ConstructorDeclarationSyntax c => c.Identifier.Text,
                MethodDeclarationSyntax m => m.Identifier.Text,
                _ => "",
            })
            .Where(n => n.Length > 0 && n != "Stream").ToHashSet(StringComparer.Ordinal);

    static IEnumerable<string> RandomnessProblems(string file, SyntaxNode root, Dictionary<string, string> allow, HashSet<string> used, HashSet<string> takers)
    {
        var hits = new List<(SyntaxNode At, string Owner, string What, string Fix)>();
        string Owner(SyntaxNode n)
        {
            string type = n.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.Text ?? "";
            string member = n.AncestorsAndSelf().OfType<MemberDeclarationSyntax>().Select(MemberName).FirstOrDefault(m => m.Length > 0) ?? "";
            return $"{type}.{member}";
        }
        foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (call.Expression is MemberAccessExpressionSyntax m && MathTypes.Contains(m.Expression.ToString()))
            {
                string name = m.Name.Identifier.Text;
                if (TrigMembers.Contains(name)) hits.Add((call, Owner(call), "trig", $"Math.{name} is trig; generation paths take no trig"));
                if (FMathMembers.Contains(name)) hits.Add((call, Owner(call), "fmath", $"Math.{name} goes through FMath.{name}"));
            }
            if (SeedCalls.Contains(call.Expression.ToString()) && call.ArgumentList.Arguments.Count > 0 && IsNumber(call.ArgumentList.Arguments[0].Expression))
                hits.Add((call, Owner(call), "literal-seed", $"{call.Expression} seeded a literal; open a named stream from the world seed"));
        }
        foreach (var create in root.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
        {
            string type = create is ObjectCreationExpressionSyntax o ? o.Type.ToString() : "";
            if (type is "Random" or "System.Random") hits.Add((create, Owner(create), "System.Random", "System.Random is banned; use Rng.Stream"));
            if (type == "Rng" && create.ArgumentList is { Arguments.Count: > 0 } a && IsNumber(a.Arguments[0].Expression))
                hits.Add((create, Owner(create), "literal-seed", "new Rng seeded with a literal; open a named stream from the world seed"));
        }
        foreach (var v in root.DescendantNodes().OfType<VariableDeclaratorSyntax>())
            if (v.Identifier.Text.Contains("Seed", StringComparison.OrdinalIgnoreCase) && v.Initializer != null && IsNumber(v.Initializer.Value) &&
                !(v.Parent?.Parent is FieldDeclarationSyntax f && !f.Modifiers.Any(m => m.IsKind(SyntaxKind.ConstKeyword) || m.IsKind(SyntaxKind.StaticKeyword))))
                hits.Add((v, $"{v.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.Text}.{v.Identifier.Text}", "literal-seed",
                    $"{v.Identifier.Text} is a literal seed shared by every world; open a named stream with Rng.Stream"));
        foreach (var seed in root.DescendantNodes().OfType<ExpressionSyntax>().Where(IsWorldSeed))
            if (!IsStreamSeed(seed, takers))
                hits.Add((seed, Owner(seed), "Config.Seed", $"{seed} is the raw world seed; pass it only as Rng.Stream's first argument or a {WorldSeed} parameter and derive items with Rng.Mix"));
        foreach (var (at, owner, what, fix) in hits)
        {
            string key = $"rule5:{owner}:{what}";
            if (allow.ContainsKey(key)) { used.Add(key); continue; }
            int line = at.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            yield return $"{file}:{line}: {fix} (rule 5), or list {key} in {AllowFile} with a reason";
        }
    }

    static ExpressionSyntax Bare(ExpressionSyntax e)
    {
        while (true)
        {
            if (e is ParenthesizedExpressionSyntax p) e = p.Expression;
            else if (e is CastExpressionSyntax c) e = c.Expression;
            else if (e is PrefixUnaryExpressionSyntax u && u.IsKind(SyntaxKind.UnaryMinusExpression)) e = u.Operand;
            else return e;
        }
    }

    static bool IsNumber(ExpressionSyntax e) => Bare(e).IsKind(SyntaxKind.NumericLiteralExpression);

    static bool IsWorldConfig(ExpressionSyntax e)
    {
        if (e is IdentifierNameSyntax { Identifier.Text: "Config" } || e is MemberAccessExpressionSyntax { Name.Identifier.Text: "Config" }) return true;
        if (e is not IdentifierNameSyntax id) return false;
        string name = id.Identifier.Text;
        foreach (var scope in e.Ancestors())
        {
            var declared = scope switch
            {
                BaseMethodDeclarationSyntax m => m.ParameterList.Parameters.Where(p => p.Identifier.Text == name).Select(p => p.Type),
                LocalFunctionStatementSyntax f => f.ParameterList.Parameters.Where(p => p.Identifier.Text == name).Select(p => p.Type),
                ParenthesizedLambdaExpressionSyntax l => l.ParameterList.Parameters.Where(p => p.Identifier.Text == name).Select(p => p.Type),
                BlockSyntax b => b.Statements.OfType<LocalDeclarationStatementSyntax>()
                    .Where(d => d.Declaration.Variables.Any(v => v.Identifier.Text == name)).Select(d => (TypeSyntax?)d.Declaration.Type),
                TypeDeclarationSyntax t => t.Members.OfType<FieldDeclarationSyntax>()
                    .Where(f => f.Declaration.Variables.Any(v => v.Identifier.Text == name)).Select(f => (TypeSyntax?)f.Declaration.Type)
                    .Concat(t.ParameterList?.Parameters.Where(p => p.Identifier.Text == name).Select(p => p.Type) ?? Enumerable.Empty<TypeSyntax?>()),
                _ => Enumerable.Empty<TypeSyntax?>(),
            };
            if (scope is BlockSyntax block)
                foreach (var v in block.Statements.OfType<LocalDeclarationStatementSyntax>().SelectMany(d => d.Declaration.Variables).Where(v => v.Identifier.Text == name))
                    if (v.Parent is VariableDeclarationSyntax { Type.IsVar: true } && v.Initializer != null) return IsWorldConfig(v.Initializer.Value);
            var type = declared.FirstOrDefault();
            if (type != null) return type.ToString() is "WorldConfig" or "Stabby.World.WorldConfig";
        }
        return false;
    }

    static bool IsWorldSeed(ExpressionSyntax e) => e switch
    {
        MemberAccessExpressionSyntax acc => acc.Name.Identifier.Text == "Seed" && IsWorldConfig(acc.Expression),
        IdentifierNameSyntax id => id.Identifier.Text == WorldSeed && !(id.Parent is MemberAccessExpressionSyntax m && m.Name == id),
        _ => false,
    } && e.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.Text != "Rng";

    static bool IsStreamSeed(ExpressionSyntax seed, HashSet<string> takers)
    {
        SyntaxNode n = seed;
        while (n.Parent is ParenthesizedExpressionSyntax or CastExpressionSyntax) n = n.Parent;
        if (n.Parent is not ArgumentSyntax arg || arg.Parent is not ArgumentListSyntax list) return false;
        return list.Parent switch
        {
            InvocationExpressionSyntax call => call.Expression.ToString() == "Rng.Stream" ? list.Arguments[0] == arg : takers.Contains(CalledName(call.Expression)),
            ObjectCreationExpressionSyntax create => takers.Contains(LastName(create.Type.ToString())),
            _ => false,
        };
    }

    static string MemberName(MemberDeclarationSyntax m) => m switch
    {
        MethodDeclarationSyntax x => x.Identifier.Text,
        PropertyDeclarationSyntax x => x.Identifier.Text,
        ConstructorDeclarationSyntax x => x.Identifier.Text,
        FieldDeclarationSyntax x => x.Declaration.Variables.First().Identifier.Text,
        _ => "",
    };

    static bool IsDistance(ExpressionSyntax e) =>
        !e.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Any(c => CalledName(c.Expression) == "ScreenSize") &&
        e.DescendantNodesAndSelf().Any(n => n switch
        {
            InvocationExpressionSyntax call => DistanceCalls.Contains(CalledName(call.Expression)),
            MemberAccessExpressionSyntax acc => acc.Name.Identifier.Text is "magnitude" or "sqrMagnitude",
            IdentifierNameSyntax id => IsDistanceName(id.Identifier.Text),
            _ => false,
        });

    static string CalledName(ExpressionSyntax e) => e switch
    {
        MemberAccessExpressionSyntax m => m.Name.Identifier.Text,
        MemberBindingExpressionSyntax b => b.Name.Identifier.Text,
        IdentifierNameSyntax i => i.Identifier.Text,
        _ => "",
    };

    static bool IsDistanceName(string n) =>
        n is "dist" or "distance" || n.EndsWith("Distance", StringComparison.Ordinal) || n.EndsWith("Dist", StringComparison.Ordinal);

    static bool IsMetres(ExpressionSyntax e) =>
        e.DescendantNodesAndSelf().Any(n => n switch
        {
            LiteralExpressionSyntax lit when lit.IsKind(SyntaxKind.NumericLiteralExpression) => !IsFactor(lit, e) && Math.Abs(Convert.ToDouble(lit.Token.Value, System.Globalization.CultureInfo.InvariantCulture)) >= 1,
            IdentifierNameSyntax id => IsMetreName(id.Identifier.Text),
            _ => false,
        });

    static bool IsFactor(SyntaxNode lit, SyntaxNode top) =>
        lit.Ancestors().TakeWhile(n => n != top.Parent).Any(n => n.IsKind(SyntaxKind.MultiplyExpression) || n.IsKind(SyntaxKind.DivideExpression));

    static bool IsMetreName(string n) =>
        n.Length > 1 && (n.EndsWith("Meters", StringComparison.Ordinal) || n.EndsWith("Metres", StringComparison.Ordinal) ||
        n[^1] == 'M' && char.IsLower(n[^2]));

    static bool IsGuarded(MemberAccessExpressionSyntax acc)
    {
        var body = acc.Ancestors().FirstOrDefault(a => a is BaseMethodDeclarationSyntax or AccessorDeclarationSyntax or LocalFunctionStatementSyntax);
        if (body == null) return false;
        string target = acc.Expression.ToString();
        return body.DescendantNodes().OfType<MemberAccessExpressionSyntax>()
            .Any(x => x.Name.Identifier.Text is "IsCompleted" or "IsCompletedSuccessfully" && x.Expression.ToString() == target && x.SpanStart < acc.SpanStart);
    }

    public static int Strip(string repo)
    {
        int removed = 0;
        foreach (var file in SourceFiles(repo))
        {
            var path = Path.Combine(repo, file);
            var text = File.ReadAllText(path);
            var tree = Parse(text);
            var lines = tree.GetText().Lines;
            var cuts = new List<(int Start, int End)>();
            foreach (var c in Comments(tree.GetRoot()))
            {
                var span = c.FullSpan;
                int first = lines.GetLineFromPosition(span.Start).LineNumber;
                int last = lines.GetLineFromPosition(Math.Max(span.Start, span.End - 1)).LineNumber;
                var lineStart = lines[first].Start;
                var lineEnd = lines[last].End;
                bool alone = text[lineStart..span.Start].Trim().Length == 0 && text[Math.Min(span.End, lineEnd)..lineEnd].Trim().Length == 0;
                if (alone) cuts.Add((lineStart, lines[last].EndIncludingLineBreak));
                else
                {
                    int s = span.Start;
                    while (s > lineStart && char.IsWhiteSpace(text[s - 1])) s--;
                    cuts.Add((s, Math.Min(span.End, lineEnd)));
                }
                removed++;
            }
            if (cuts.Count == 0) continue;
            var merged = cuts.OrderBy(c => c.Start).ToList();
            var sb = new System.Text.StringBuilder();
            int pos = 0;
            foreach (var (s, e) in merged)
            {
                if (e <= pos) continue;
                sb.Append(text, pos, Math.Max(0, s - pos));
                pos = Math.Max(pos, e);
            }
            sb.Append(text, pos, text.Length - pos);
            File.WriteAllText(path, sb.ToString());
        }
        return removed;
    }

    public const string GenOnlyFile = "src/Stabby.World/GenerationOnly.cs";
    public const string LoadKey = "load->";

    public static bool IsPlay(string file) =>
        file.StartsWith(UnityDir, StringComparison.Ordinal) && !file.Contains("/Editor/", StringComparison.Ordinal) &&
        !file.StartsWith(UnityDir + "CodeGen/", StringComparison.Ordinal);

    static List<string> ListedStrings(SyntaxNode root, string field) =>
        root.DescendantNodes().OfType<VariableDeclaratorSyntax>().Where(v => v.Identifier.Text == field)
            .SelectMany(v => v.DescendantNodes().OfType<LiteralExpressionSyntax>())
            .Where(l => l.IsKind(SyntaxKind.StringLiteralExpression)).Select(l => l.Token.ValueText).ToList();

    sealed class GenEntry
    {
        public string Name = "", Type = "", Member = "";
        public int Args = -1;
        public bool Instance;
    }

    public static List<string> GenOnlyProblems(IEnumerable<(string File, string Text)> files, Dictionary<string, string> allow) =>
        GenOnlyProblems(files.Select(f => (f.File, Parse(f.Text).GetRoot())).ToList(), allow, new HashSet<string>(StringComparer.Ordinal));

    public static List<string> GenOnlyProblems(IReadOnlyList<(string File, SyntaxNode Root)> trees, Dictionary<string, string> allow, HashSet<string> used)
    {
        var problems = new List<string>();
        var list = trees.FirstOrDefault(t => t.File == GenOnlyFile).Root;
        if (list == null) { problems.Add($"{GenOnlyFile}: missing; it lists the generation-only types and members"); return problems; }
        var world = trees.Where(t => t.File.StartsWith("src/", StringComparison.Ordinal)).ToList();
        var types = world.SelectMany(t => t.Root.DescendantNodes().OfType<TypeDeclarationSyntax>()).ToList();
        var typeNames = new HashSet<string>(ListedStrings(list, "Types"), StringComparer.Ordinal);
        foreach (var t in typeNames.Where(t => !types.Any(d => d.Identifier.Text == t)))
            problems.Add($"{GenOnlyFile}: lists type {t}, which is not declared in src");
        var entries = new List<GenEntry>();
        foreach (var name in ListedStrings(list, "Members"))
        {
            int dot = name.IndexOf('.');
            var e = new GenEntry { Name = name, Type = dot < 0 ? name : name[..dot], Member = dot < 0 ? "" : name[(dot + 1)..] };
            var owners = types.Where(d => d.Identifier.Text == e.Type).ToList();
            if (e.Member.StartsWith("new/", StringComparison.Ordinal) && int.TryParse(e.Member[4..], out int k))
            {
                e.Args = k;
                if (!owners.SelectMany(o => o.Members.OfType<ConstructorDeclarationSyntax>()).Any(c => c.ParameterList.Parameters.Count == k))
                    problems.Add($"{GenOnlyFile}: lists {name}, but {e.Type} has no constructor with {k} parameters");
            }
            else
            {
                var methods = owners.SelectMany(o => o.Members.OfType<MethodDeclarationSyntax>()).Where(m => m.Identifier.Text == e.Member).ToList();
                if (methods.Count == 0) { problems.Add($"{GenOnlyFile}: lists {name}, which is not declared in src"); continue; }
                e.Instance = methods.All(m => !m.Modifiers.Any(SyntaxKind.StaticKeyword));
                if (e.Instance && trees.SelectMany(t => t.Root.DescendantNodes().OfType<MethodDeclarationSyntax>())
                        .Any(m => m.Identifier.Text == e.Member && (m.Parent as TypeDeclarationSyntax)?.Identifier.Text != e.Type))
                    problems.Add($"{GenOnlyFile}: instance member {name} shares its name with another method, so play calls cannot be told apart; rename it");
            }
            entries.Add(e);
        }
        var trips = world.SelectMany(t => t.Root.DescendantNodes().OfType<InvocationExpressionSyntax>().Select(c => (t.File, Call: c)))
            .Where(x => x.Call.Expression is MemberAccessExpressionSyntax m && m.Name.Identifier.Text == "Ran" && m.Expression.ToString() == "GenerationOnly")
            .Select(x => (x.File, x.Call, Name: (x.Call.ArgumentList.Arguments.FirstOrDefault()?.Expression as LiteralExpressionSyntax)?.Token.ValueText ?? "")).ToList();
        foreach (var (file, call, name) in trips.Where(t => !entries.Any(e => e.Name == t.Name)))
            problems.Add($"{file}:{call.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: GenerationOnly.Ran(\"{name}\") names no entry of GenerationOnly.Members");
        foreach (var e in entries.Where(e => !trips.Any(t => t.Name == e.Name)))
            problems.Add($"{GenOnlyFile}: {e.Name} has no GenerationOnly.Ran(\"{e.Name}\") tripwire, so the load test cannot see it run");
        foreach (var (file, root) in trees.Where(t => IsPlay(t.File)))
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var node in root.DescendantNodes())
            {
                string? hit = node switch
                {
                    MemberAccessExpressionSyntax m => entries.FirstOrDefault(e => e.Args < 0 && e.Member == m.Name.Identifier.Text &&
                        (e.Instance || LastIdentifier(m.Expression) == e.Type))?.Name,
                    ObjectCreationExpressionSyntax o => entries.FirstOrDefault(e => e.Args >= 0 && LastName(o.Type.ToString()) == e.Type &&
                        (o.ArgumentList?.Arguments.Count ?? 0) == e.Args)?.Name,
                    _ => null,
                };
                if (hit == null && node is IdentifierNameSyntax ident && typeNames.Contains(ident.Identifier.Text) &&
                    !(ident.Parent is MemberAccessExpressionSyntax ma && ma.Name == ident)) hit = ident.Identifier.Text;
                if (hit == null) continue;
                string owner = node.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.Text ?? "";
                string member = node.Ancestors().OfType<MemberDeclarationSyntax>().Select(MemberName).FirstOrDefault(x => x.Length > 0) ?? "";
                string key = $"{owner}.{member}->{hit}";
                if (allow.ContainsKey(key)) { used.Add(key); continue; }
                int line = node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                if (seen.Add($"{line}:{hit}"))
                    problems.Add($"{file}:{line}: play code reaches generation-only {hit} (rule 16); load the baked result instead, or list {key} in {AllowFile} with a reason");
            }
        }
        return problems;
    }

    static string LastIdentifier(ExpressionSyntax e) => e switch
    {
        IdentifierNameSyntax i => i.Identifier.Text,
        MemberAccessExpressionSyntax m => m.Name.Identifier.Text,
        _ => "",
    };

    public static string FindRepo(string start)
    {
        var dir = new DirectoryInfo(start);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Stabby.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Stabby.slnx not found above " + start);
    }
}
