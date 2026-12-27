using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Discovery.Symbols;

public class SearchSymbolsUseCase(SymbolBinding binding, NameClassifier classifier)
    : IUseCase<SearchSymbolsRequest, LookupResult>
{
    private const string AttributeSuffix = "Attribute";

    public Result<LookupResult> Execute(SearchSymbolsRequest request)
    {
        var scope = request.Scope;

        // Match bare names once across the syntax trees in a mixed batch
        var names = ScanNames(scope);

        // Reuse semantic models only within this compilation
        var models = scope.Compilation.SyntaxTrees.ToDictionary(
            tree => tree,
            tree => scope.Compilation.GetSemanticModel(tree));

        // Stop at the first failed selector and keep earlier hits in request order
        return SearchSelectors(request, names, models);
    }

    private NameBatch ScanNames(CompileScopeResult scope)
    {
        var names = new NameBatch(scope.Request, classifier);

        if (scope.Request.Selectors.All(selector => selector.Contains('.')))
            return names;

        foreach (var tree in scope.Sources)
        {
            names.Scan(tree);
        }

        return names;
    }

    private Result<LookupResult> SearchSelectors(
        SearchSymbolsRequest request,
        NameBatch names,
        Dictionary<SyntaxTree, SemanticModel> models)
    {
        var scope = request.Scope;
        var completed = new Dictionary<string, SelectorMatches>();

        foreach (var target in request.Targets)
        {
            var search = target.MemberCount == null
                ? SearchBareName(names, target.Selector, scope.ReadFailure)
                : SearchQualifiedSymbol(scope, target, models);

            if (search is Result<SelectorMatches>.Failure failure)
            {
                var partial = OrderedMatches(scope.Request, completed, failure.PartialResult);

                return new Result<LookupResult>.Failure(failure.Error, partial);
            }

            if (search is Result<SelectorMatches>.Success success)
                completed.Add(target.Selector, success.Value);
        }

        var result = OrderedMatches(scope.Request, completed);

        if (result.Matches.Count != scope.Request.Selectors.Count)
            return new Result<LookupResult>.Failure("Expected search targets for every selector.");

        return new Result<LookupResult>.Success(result);
    }

    private LookupResult OrderedMatches(
        LookupRequest request,
        Dictionary<string, SelectorMatches> completed,
        SelectorMatches? partial = null)
    {
        var result = new LookupResult { Callers = request.Verb == "callers" };

        foreach (var selector in request.Selectors)
        {
            if (!completed.TryGetValue(selector, out var matches))
                break;

            result.Matches.Add(matches);
        }

        if (partial != null)
            result.Matches.Add(partial);

        return result;
    }

    private Result<SelectorMatches> SearchBareName(NameBatch names, string selector, string? readFailure)
    {
        if (readFailure != null)
        {
            var partial = names.PartialMatchesFor(selector);

            return new Result<SelectorMatches>.Failure($"Search incomplete. {readFailure}", partial);
        }

        var matches = names.MatchesFor(selector);

        return new Result<SelectorMatches>.Success(matches);
    }

    private Result<SelectorMatches> SearchQualifiedSymbol(
        CompileScopeResult scope,
        FindSymbolTargetsResult target,
        Dictionary<SyntaxTree, SemanticModel> models)
    {
        var targets = target.Symbols;

        if (target.AmbiguousOwner is { } owner)
        {
            var examples = targets.Select(symbol => $"'{symbol}'");
            var memberName = targets.First().Name;
            var error = $"Ambiguous C# member '{owner}.{memberName}'. Try {string.Join(" or ", examples)}.";

            return new Result<SelectorMatches>.Failure(error);
        }

        var matches = new SelectorMatches { Selector = target.Selector, MemberCount = target.MemberCount };

        if (target.MemberCount == 0)
            return new Result<SelectorMatches>.Failure($"No matching declaration for {target.Selector}.", matches);

        var callers = scope.Request.Verb == "callers";
        var names = ReferenceNames(targets);
        var problem = CheckDeclarations(targets, models);

        foreach (var tree in scope.Sources)
        {
            if (tree is not CSharpSyntaxTree)
            {
                problem ??= CheckVisualBasic(tree, names);

                continue;
            }

            problem ??= binding.CheckSource(tree);
            var model = models[tree];

            foreach (var node in ReferenceCandidates(tree, names))
            {
                var info = model.GetSymbolInfo(node);
                var symbol = ReferencedSymbol(node, info);

                if (symbol == null)
                {
                    problem ??= Unresolved(node, info, targets);

                    continue;
                }

                if (!targets.Contains(symbol))
                    continue;

                var kind = classifier.Classify(node.Identifier);

                if (callers && kind != "Call")
                    continue;

                matches.Count++;

                if (scope.Request.CountOnly)
                    continue;

                var hit = classifier.Create(node.Identifier, kind, tree, callers);
                matches.Hits.Add(hit);
            }
        }

        problem ??= scope.ReadFailure;

        if (problem == null)
            return new Result<SelectorMatches>.Success(matches);

        matches.IsPartial = true;

        return new Result<SelectorMatches>.Failure($"Search incomplete. {problem}", matches);
    }

    private HashSet<string> ReferenceNames(HashSet<ISymbol> targets)
    {
        var names = targets
            .Select(symbol => symbol.Name)
            .ToHashSet();

        foreach (var type in targets.OfType<INamedTypeSymbol>())
        {
            if (type.Name.EndsWith(AttributeSuffix, StringComparison.Ordinal))
                names.Add(type.Name[..^AttributeSuffix.Length]);
        }

        return names;
    }

    private string? CheckDeclarations(HashSet<ISymbol> targets, Dictionary<SyntaxTree, SemanticModel> models)
    {
        foreach (var declaration in targets.SelectMany(symbol => symbol.DeclaringSyntaxReferences))
        {
            var diagnostic = models[declaration.SyntaxTree]
                .GetDiagnostics(declaration.Span)
                .FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);

            if (diagnostic != null)
                return $"{diagnostic}. For external types use --reference Library.dll.";
        }

        return null;
    }

    private string? CheckVisualBasic(SyntaxTree tree, HashSet<string> names)
    {
        var tokens = tree
            .GetRoot()
            .DescendantTokens();

        foreach (var token in tokens)
        {
            var name = token.ValueText.Trim('"');

            if (names.Contains(name, StringComparer.OrdinalIgnoreCase))
                return $"Possible VB reference in {tree.FilePath}.";
        }

        return null;
    }

    private IEnumerable<SimpleNameSyntax> ReferenceCandidates(SyntaxTree tree, HashSet<string> names)
    {
        return tree
            .GetRoot()
            .DescendantNodes()
            .OfType<SimpleNameSyntax>()
            .Where(node => names.Contains(node.Identifier.ValueText));
    }

    private ISymbol? ReferencedSymbol(SimpleNameSyntax node, SymbolInfo info)
    {
        var symbol = info.Symbol;

        if (symbol == null && IsSingleNameOfMember(node, info))
            symbol = info.CandidateSymbols[0];

        if (symbol is IMethodSymbol { MethodKind: MethodKind.Constructor } constructor)
            symbol = constructor.ContainingType;

        return symbol == null ? null : binding.Normalize(symbol);
    }

    private bool IsSingleNameOfMember(SimpleNameSyntax node, SymbolInfo info)
    {
        if (info.CandidateReason != CandidateReason.MemberGroup || info.CandidateSymbols.Length != 1)
            return false;

        var invocation = node
            .Ancestors()
            .OfType<InvocationExpressionSyntax>()
            .FirstOrDefault();

        return invocation?.Expression.ToString() == "nameof";
    }

    private string? Unresolved(SimpleNameSyntax node, SymbolInfo info, HashSet<ISymbol> targets)
    {
        var unrelated = !info.CandidateSymbols.IsEmpty && !info.CandidateSymbols
            .Select(binding.Normalize)
            .Any(targets.Contains);

        if (unrelated)
            return null;

        var span = node
            .GetLocation()
            .GetLineSpan();
        var file = Path.GetFullPath(span.Path);

        return $"Review unresolved '{node.Identifier.ValueText}' at {file}:{span.StartLinePosition.Line + 1}.";
    }
}
