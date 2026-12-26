using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Discovery.Symbols;

public class SearchSymbolsUseCase(SymbolBinding binding, NameClassifier classifier)
    : IUseCase<CompileScopeResult, LookupResult>
{
    private const string AttributeSuffix = "Attribute";

    public Result<LookupResult> Execute(CompileScopeResult scope)
    {
        // Match bare names once across the syntax trees in a mixed batch
        var names = ScanNames(scope);

        // Reuse declared types and semantic models within this compilation
        var types = scope.Compilation
            .GetSymbolsWithName(_ => true, SymbolFilter.Type)
            .OfType<INamedTypeSymbol>()
            .Where(type => !type.IsImplicitlyDeclared)
            .ToList();
        var models = scope.Compilation.SyntaxTrees.ToDictionary(
            tree => tree,
            tree => scope.Compilation.GetSemanticModel(tree));

        // Stop at the first failed selector, keeping earlier matches in request order
        return SearchSelectors(scope, names, types, models);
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
        CompileScopeResult scope,
        NameBatch names,
        List<INamedTypeSymbol> types,
        Dictionary<SyntaxTree, SemanticModel> models)
    {
        var result = new LookupResult { Callers = scope.Request.Verb == "callers" };
        var completed = new Dictionary<string, SelectorMatches>();

        foreach (var selector in scope.Request.Selectors)
        {
            if (completed.TryGetValue(selector, out var previous))
            {
                result.Matches.Add(previous);

                continue;
            }

            var search = selector.Contains('.')
                ? SearchQualifiedSymbol(scope, selector, types, models)
                : SearchBareName(names, selector, scope.ReadFailure);

            if (search is Result<SelectorMatches>.Success success)
            {
                completed.Add(selector, success.Value);
                result.Matches.Add(success.Value);

                continue;
            }

            if (search is Result<SelectorMatches>.Failure { PartialResult: { } partial })
                result.Matches.Add(partial);

            if (search is Result<SelectorMatches>.Failure failure)
                return new Result<LookupResult>.Failure(failure.Error, result);
        }

        return new Result<LookupResult>.Success(result);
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
        string selector,
        List<INamedTypeSymbol> types,
        Dictionary<SyntaxTree, SemanticModel> models)
    {
        var callers = scope.Request.Verb == "callers";
        var resolved = Resolve(selector, callers, types);

        if (resolved is not Result<HashSet<ISymbol>>.Success { Value: var declarations })
            return resolved.PropagateFailure<SelectorMatches>();

        var matches = new SelectorMatches { Selector = selector, MemberCount = declarations.Count };

        if (declarations.Count == 0)
            return new Result<SelectorMatches>.Failure($"No matching declaration for {selector}.", matches);

        var targets = ExpandContracts(declarations, types);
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

    private Result<HashSet<ISymbol>> Resolve(string selector, bool callers, List<INamedTypeSymbol> types)
    {
        var parts = selector
            .Replace("@", "")
            .Split('(', 2);
        var path = parts[0];
        var index = path.LastIndexOf('.');
        var owner = path[..index];
        var name = path[(index + 1)..];
        var signature = parts.Length > 1 ? parts[1][..^1] : null;
        var wildcard = name.IndexOfAny(['*', '?']) >= 0;
        var pattern = Regex
            .Escape(name)
            .Replace(@"\*", ".*")
            .Replace(@"\?", ".");
        var match = new Regex($"^{pattern}$", RegexOptions.NonBacktracking);
        var owners = types
            .Where(type => Matches(type, owner))
            .ToList();
        var targets = new HashSet<ISymbol>(SymbolEqualityComparer.Default);

        if (!callers && !wildcard && signature == null)
        {
            var namedTypes = types.Where(type => Matches(type, path));
            targets.UnionWith(namedTypes);
        }

        var members = owners.SelectMany(type => type.GetMembers());

        foreach (var member in members)
        {
            if (member.IsImplicitlyDeclared || !match.IsMatch(member.Name))
                continue;

            if (!IsSearchable(member, callers))
                continue;

            if (signature != null && !Signature(member, signature))
                continue;

            targets.Add(member);
        }

        if (!IsAmbiguous(targets, wildcard, owners.Count))
            return new Result<HashSet<ISymbol>>.Success(targets);

        var examples = targets.Select(target => $"'{target}'");
        var memberName = targets.First().Name;
        var error = $"Ambiguous C# member '{owner}.{memberName}'. Try {string.Join(" or ", examples)}.";

        return new Result<HashSet<ISymbol>>.Failure(error);
    }

    private bool Matches(INamedTypeSymbol type, string path)
    {
        var display = type.ToDisplayString();

        return type.Name == path || display == path || display.EndsWith("." + path, StringComparison.Ordinal);
    }

    private bool IsSearchable(ISymbol member, bool callers)
    {
        if (member is IMethodSymbol { MethodKind: MethodKind.Ordinary })
            return true;

        return !callers && member is IFieldSymbol or IPropertySymbol { IsIndexer: false };
    }

    private bool Signature(ISymbol member, string parameters)
    {
        if (member is not IMethodSymbol method)
            return false;

        var requested = parameters.Replace(" ", "");
        var full = method.Parameters.Select(p => p.Type.ToDisplayString());

        var fullSignature = string
            .Join(",", full)
            .Replace(" ", "");

        if (fullSignature == requested)
            return true;

        var simple = method.Parameters.Select(p => p.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat));

        var shortSignature = string
            .Join(",", simple)
            .Replace(" ", "");

        return shortSignature == requested;
    }

    private bool IsAmbiguous(HashSet<ISymbol> targets, bool wildcard, int ownerCount)
    {
        if (targets.Count <= 1)
            return false;

        if (!wildcard || ownerCount > 1)
            return true;

        return targets
            .GroupBy(target => target.Name)
            .Any(group => group.Count() > 1);
    }

    private HashSet<ISymbol> ExpandContracts(HashSet<ISymbol> declarations, List<INamedTypeSymbol> types)
    {
        var names = declarations
            .Select(symbol => symbol.Name)
            .ToHashSet();
        var related = ContractLinks(types, names);
        var targets = new HashSet<ISymbol>(declarations, SymbolEqualityComparer.Default);
        var queue = new Queue<ISymbol>(declarations);

        while (queue.TryDequeue(out var next))
        {
            if (!related.TryGetValue(next, out var neighbors))
                continue;

            foreach (var neighbor in neighbors)
            {
                if (targets.Add(neighbor))
                    queue.Enqueue(neighbor);
            }
        }

        return targets;
    }

    private Dictionary<ISymbol, HashSet<ISymbol>> ContractLinks(List<INamedTypeSymbol> types, HashSet<string> names)
    {
        var related = new Dictionary<ISymbol, HashSet<ISymbol>>(SymbolEqualityComparer.Default);

        foreach (var type in types)
        {
            var members = type
                .GetMembers()
                .Where(member => names.Contains(member.Name));

            foreach (var member in members)
            {
                var parent = member switch
                {
                    IMethodSymbol method => (ISymbol?)method.OverriddenMethod,
                    IPropertySymbol property => property.OverriddenProperty,
                    _ => null
                };
                Connect(member, parent);
            }

            var contracts = type.AllInterfaces
                .SelectMany(contract => contract.GetMembers())
                .Where(member => names.Contains(member.Name));

            foreach (var member in contracts)
            {
                var implementation = type.FindImplementationForInterfaceMember(member);
                Connect(member, implementation);
            }
        }

        return related;

        void Connect(ISymbol first, ISymbol? second)
        {
            if (second == null)
                return;

            var left = binding.Normalize(first);
            var right = binding.Normalize(second);
            related.TryAdd(left, new(SymbolEqualityComparer.Default));
            related.TryAdd(right, new(SymbolEqualityComparer.Default));
            related[left].Add(right);
            related[right].Add(left);
        }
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
