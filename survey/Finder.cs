using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>A ref struct that is needed after an await, although it existed before it.</summary>
record Candidate(string Path, int Line, string Kind, string Type, string Text, string Project = "", string Targets = "");

/// <summary>
/// Finds spans and other ref structs that live across an await, with the control flow graph of the C# compiler library.
/// It reads source only. Types from NuGet packages are unknown to it, so it can miss code, for example a
/// <c>var</c> that holds a span returned by a package.
/// </summary>
static class Finder
{
    static readonly string[] Symbols = ["NET", "NETCOREAPP", "RELEASE", "TRACE", "NET11_0", "NET11_0_OR_GREATER",
        "NET10_0_OR_GREATER", "NET9_0_OR_GREATER", "NET8_0_OR_GREATER", "NET7_0_OR_GREATER", "NET6_0_OR_GREATER",
        "NET5_0_OR_GREATER", "NETCOREAPP3_1_OR_GREATER", "NETCOREAPP3_0_OR_GREATER"];

    static readonly CSharpParseOptions Options = new(LanguageVersion.Preview, DocumentationMode.None, preprocessorSymbols: Symbols);

    // .NET and ASP.NET Core, as loaded by this tool.
    static readonly MetadataReference[] References =
        [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(p => !Path.GetFileName(p).StartsWith("Microsoft.CodeAnalysis"))
            .Select(p => MetadataReference.CreateFromFile(p))];

    static readonly SyntaxTree ImplicitUsings = Parse("implicit.cs", """
        global using System; global using System.Collections.Generic; global using System.IO; global using System.Linq;
        global using System.Net.Http; global using System.Threading; global using System.Threading.Tasks;
        """);

    public static SyntaxTree Parse(string path, string text) => CSharpSyntaxTree.ParseText(text, Options, path);

    public static CSharpCompilation Compile(string name, IEnumerable<SyntaxTree> trees, IEnumerable<MetadataReference> projects) =>
        CSharpCompilation.Create(name, [ImplicitUsings, .. trees], [.. References, .. projects],
            new(OutputKind.ConsoleApplication, allowUnsafe: true));

    /// <param name="compilation">The project to search.</param>
    /// <param name="skip">Files that were already searched as part of another project.</param>
    public static (int AsyncBodies, List<Candidate> Candidates) Scan(CSharpCompilation compilation, HashSet<string> skip)
    {
        int bodies = 0;
        var found = new List<Candidate>();
        foreach (SyntaxTree tree in compilation.SyntaxTrees.Where(t => !skip.Contains(t.FilePath)))
        {
            SyntaxNode root = tree.GetRoot();
            if (!root.DescendantTokens().Any(t => t.IsKind(SyntaxKind.AwaitKeyword)))
                continue;

            SemanticModel model = compilation.GetSemanticModel(tree);
            foreach (SyntaxNode code in root.DescendantNodesAndSelf().Where(HasOwnGraph))
            {
                if (code.DescendantTokens().Any(t => t.IsKind(SyntaxKind.AwaitKeyword)) && Graph(model.GetOperation(code)) is { } graph)
                    Visit(graph, model.GetDeclaredSymbol(code) as IMethodSymbol, ref bodies, found);
            }
        }

        return (bodies, [.. found.DistinctBy(c => (c.Path, c.Line, c.Type))]);
    }

    static bool HasOwnGraph(SyntaxNode node) => node switch
    {
        BaseMethodDeclarationSyntax or AccessorDeclarationSyntax => true,
        CompilationUnitSyntax unit => unit.Members.Any(SyntaxKind.GlobalStatement),
        ArrowExpressionClauseSyntax { Parent: PropertyDeclarationSyntax or IndexerDeclarationSyntax } => true,
        EqualsValueClauseSyntax { Parent: PropertyDeclarationSyntax } => true,
        EqualsValueClauseSyntax { Parent.Parent.Parent: FieldDeclarationSyntax } => true,
        _ => false,
    };

    static ControlFlowGraph? Graph(IOperation? operation) => operation switch
    {
        IMethodBodyOperation o => ControlFlowGraph.Create(o),
        IConstructorBodyOperation o => ControlFlowGraph.Create(o),
        IFieldInitializerOperation o => ControlFlowGraph.Create(o),
        IPropertyInitializerOperation o => ControlFlowGraph.Create(o),
        IBlockOperation { Parent: null } o => ControlFlowGraph.Create(o),
        _ => null,
    };

    static void Visit(ControlFlowGraph graph, IMethodSymbol? method, ref int bodies, List<Candidate> found)
    {
        IOperation[] all = [.. graph.Blocks.SelectMany(Roots).SelectMany(r => r.DescendantsAndSelf())];
        if (all.OfType<IAwaitOperation>().Any())
        {
            bodies++;
            if (CanBeRuntimeAsync(method))
                Inspect(graph, found);
        }

        foreach (IMethodSymbol local in graph.LocalFunctions)
            Visit(graph.GetLocalFunctionControlFlowGraph(local), local, ref bodies, found);
        foreach (IFlowAnonymousFunctionOperation lambda in all.OfType<IFlowAnonymousFunctionOperation>())
            Visit(graph.GetAnonymousFunctionControlFlowGraph(lambda), lambda.Symbol, ref bodies, found);
    }

    // async void, async iterators and other task-like types still get a state machine, and the compiler checks those.
    static bool CanBeRuntimeAsync(IMethodSymbol? method) => method?.ReturnType is null or IErrorTypeSymbol
        or INamedTypeSymbol { Name: "Task" or "ValueTask", ContainingNamespace: { Name: "Tasks", ContainingNamespace.Name: "Threading" } };

    internal static IEnumerable<IOperation> Roots(BasicBlock block) =>
        block.BranchValue is null ? block.Operations : block.Operations.Append(block.BranchValue);

    // Backward liveness of ref struct locals and compiler temporaries. Whatever is live right after an await is a finding.
    static void Inspect(ControlFlowGraph graph, List<Candidate> found)
    {
        var flow = new Flow(graph);

        // Where each value was made, to point at the loop or the declaration rather than at the await.
        var origin = new Dictionary<object, IOperation>();
        IOperation[] all = [.. graph.Blocks.SelectMany(Roots).SelectMany(r => r.DescendantsAndSelf())];
        foreach (IOperation operation in all)
        {
            if (Written(operation) is { } key)
                origin.TryAdd(key, operation);
        }

        ILookup<CaptureId, IOperation> captures = all.OfType<IFlowCaptureOperation>().ToLookup(c => c.Id, c => c.Value);

        foreach (BasicBlock block in graph.Blocks)
        {
            Walk(block, flow.LiveAfter(block), (awaited, live) =>
            {
                foreach (object value in live)
                {
                    IOperation at = origin.GetValueOrDefault(value, awaited);
                    if (IsGuess(at, captures))
                        continue;
                    ITypeSymbol type = value is ILocalSymbol local ? local.Type : TypeOf(at)!;
                    if (IsReplacedBy(awaited, at, type))
                        continue;
                    SyntaxNode? loop = value is CaptureId ? at.Syntax.FirstAncestorOrSelf<CommonForEachStatementSyntax>() : null;
                    found.Add(Make(at.Syntax, loop is null ? "value" : "foreach", type));
                }

                foreach (IOperation operand in EvaluatedBefore(awaited, captures))
                    found.Add(Make(operand.Syntax, "operand", operand.Type!));
            });
        }
    }

    // var x = Unknown.Create().Build(): when a call does not resolve, for example because a source generator writes
    // the type, the compiler library still offers a type from some method called Build.
    static bool IsGuess(IOperation made, ILookup<CaptureId, IOperation> captures) => made switch
    {
        IFlowCaptureOperation capture => captures[capture.Id].All(v => IsUnresolved(v, captures)),
        ISimpleAssignmentOperation { Syntax: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax { Type.IsVar: true } } } assignment
            => IsUnresolved(assignment.Value, captures),
        _ => false,
    };

    // A conditional value is a guess only when all its branches are.
    static bool IsUnresolved(IOperation value, ILookup<CaptureId, IOperation> captures) => value switch
    {
        IInvalidOperation => true,
        IFlowCaptureReferenceOperation reference => captures[reference.Id].All(v => IsUnresolved(v, captures)),
        IConversionOperation { IsImplicit: true } conversion => IsUnresolved(conversion.Operand, captures),
        _ => false,
    };

    static ITypeSymbol? TypeOf(IOperation operation) => operation is IFlowCaptureOperation c ? c.Value.Type : operation.Type;

    internal static void Walk(BasicBlock block, HashSet<object> live, Action<IAwaitOperation, HashSet<object>>? atAwait)
    {
        foreach (IOperation root in Roots(block).Reverse())
        {
            foreach (IOperation operation in PostOrder(root).Reverse())
            {
                if (operation is IAwaitOperation awaited)
                    atAwait?.Invoke(awaited, live);
                if (Written(operation) is { } written)
                    live.Remove(written);
                if (Read(operation) is { } read)
                    live.Add(read);
            }
        }
    }

    static IEnumerable<IOperation> PostOrder(IOperation operation) =>
        operation.ChildOperations.SelectMany(PostOrder).Append(operation);

    internal static object? Written(IOperation operation) => operation switch
    {
        ISimpleAssignmentOperation { Target: ILocalReferenceOperation { Local: { Type.IsSpanLike: true } local } } => local,
        IFlowCaptureOperation { Value.Type.IsSpanLike: true } capture => capture.Id,
        ILocalReferenceOperation { Local: { Type.IsSpanLike: true } local } reference when IsTarget(reference) => local,
        IDeclarationPatternOperation { DeclaredSymbol: ILocalSymbol { Type.IsSpanLike: true } local } => local,
        IRecursivePatternOperation { DeclaredSymbol: ILocalSymbol { Type.IsSpanLike: true } local } => local,
        IListPatternOperation { DeclaredSymbol: ILocalSymbol { Type.IsSpanLike: true } local } => local,
        _ => null,
    };

    static object? Read(IOperation operation) => operation switch
    {
        ILocalReferenceOperation { Local: { Type.IsSpanLike: true } local } reference
            when !(reference.Parent is ISimpleAssignmentOperation a && a.Target == reference) && !IsTarget(reference) => local,
        IFlowCaptureReferenceOperation { Type.IsSpanLike: true } reference
            when !IsSpanEnumeratorDispose(reference) => reference.Id,
        _ => null,
    };

    // M(out x), M(out var x), (x, y) = ...
    static bool IsTarget(IOperation reference) => reference.Parent switch
    {
        IArgumentOperation { Parameter.RefKind: RefKind.Out } or IDeclarationExpressionOperation => true,
        ITupleOperation tuple => tuple.Parent is IDeconstructionAssignmentOperation d && d.Target == tuple,
        _ => false,
    };

    // new T { A = await x }: when A is the only field, nothing of the new value has to survive the await.
    static bool IsReplacedBy(IAwaitOperation awaited, IOperation made, ITypeSymbol type) =>
        made is IFlowCaptureOperation { Value.Syntax: BaseObjectCreationExpressionSyntax { Initializer: { } initializer } }
        && initializer.Span.Contains(awaited.Syntax.Span) && type.GetMembers().OfType<IFieldSymbol>().Count(f => !f.IsStatic) == 1;

    // The graph disposes the enumerator of a span. The compiler turns that foreach into an index loop without Dispose.
    static bool IsSpanEnumeratorDispose(IOperation reference)
    {
        if (reference.Type is not { Name: "Enumerator", ContainingType: { Name: "Span" or "ReadOnlySpan", ContainingNamespace.Name: "System" } })
            return false;

        IOperation? parent = reference.Parent;
        while (parent is IConversionOperation)
            parent = parent.Parent;
        return parent is IInvocationOperation { TargetMethod.Name: "Dispose" };
    }

    // M(span, await x), span.M(await x), span[0] = await x: the left part is evaluated first and waits for the await.
    static IEnumerable<IOperation> EvaluatedBefore(IAwaitOperation awaited, ILookup<CaptureId, IOperation> captures)
    {
        for (IOperation child = awaited; child.Parent is { } parent; child = parent)
        {
            // The builder arguments of a collection expression come first in the tree but are evaluated last.
            if (parent is ICollectionExpressionOperation)
                continue;

            foreach (IOperation earlier in parent.ChildOperations.TakeWhile(c => c != child))
            {
                // The compiler reads "local.Field = await x" after the await, but not "span[0] = await x".
                bool isTarget = parent is ISimpleAssignmentOperation assignment && assignment.Target == earlier;
                IOperation? value = isTarget
                    ? SpanBehind(earlier)
                    : earlier is IArgumentOperation argument ? argument.Value : earlier;
                // In a call to an unknown method, the type of a text argument is only a guess.
                bool guessed = (value is not null && IsUnresolved(value, captures))
                    || (parent is IInvalidOperation && value?.Syntax is (LiteralExpressionSyntax or InterpolatedStringExpressionSyntax));
                if (value is { Type.IsSpanLike: true } && !guessed)
                    yield return value;
            }
        }
    }

    // The span in span[0] = ... and span[0].Field = ..., but not in local.Field = ... or spanOfObjects[0].Property = ...
    static IOperation? SpanBehind(IOperation target)
    {
        while (target is IMemberReferenceOperation { Instance: { Type: { } type } instance })
        {
            if (type.IsSpanLike)
                return target is IPropertyReferenceOperation ? instance : null;
            if (!type.IsValueType)
                return null;
            target = instance;
        }

        return null;
    }

    static Candidate Make(SyntaxNode at, string kind, ITypeSymbol type)
    {
        string text = string.Join(' ', at.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return new(at.SyntaxTree.FilePath, at.GetLocation().GetLineSpan().StartLinePosition.Line + 1, kind,
            type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat), text.Length > 200 ? text[..200] : text);
    }
}
