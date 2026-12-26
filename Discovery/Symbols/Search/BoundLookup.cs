using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Text.RegularExpressions;

namespace EditBear.Discovery.Symbols;

public class BoundLookup(CSharpCompilation compilation, SymbolBinding binding)
{
    private readonly Dictionary<SyntaxTree, SemanticModel> _models = [];
    private readonly List<INamedTypeSymbol> _types = compilation.GetSymbolsWithName(_ => true, SymbolFilter.Type)
        .OfType<INamedTypeSymbol>().Where(type => !type.IsImplicitlyDeclared).ToList();

    public int MemberCount { get; private set; }

    public string? Search(
        LookupRequest request,
        string selector,
        LookupScope scope,
        NameClassifier classifier,
        LookupHits hits)
    {
        var targets = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        var error = Resolve(selector, request.Verb == "callers", targets);
        if (error != null)
        {
            return error;
        }

        MemberCount = targets.Count;
        ExpandContracts(targets);
        var names = targets.Select(symbol => symbol.Name).ToHashSet();
        foreach (var type in targets.OfType<INamedTypeSymbol>())
        {
            if (type.Name.EndsWith("Attribute", StringComparison.Ordinal))
            {
                names.Add(type.Name[..^9]);
            }
        }

        var problem = CheckDeclarations(targets);
        foreach (var tree in scope.Sources)
        {
            if (tree is not CSharpSyntaxTree)
            {
                problem ??= CheckVisualBasic(tree, names);
                continue;
            }

            problem ??= binding.CheckSource(tree);
            var model = Model(tree);
            foreach (var node in tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>())
            {
                if (!names.Contains(node.Identifier.ValueText))
                {
                    continue;
                }

                var info = model.GetSymbolInfo(node);
                var symbol = info.Symbol;
                if (symbol == null && info.CandidateReason == CandidateReason.MemberGroup
                    && info.CandidateSymbols.Length == 1
                    && node.Ancestors().OfType<InvocationExpressionSyntax>().FirstOrDefault()?.Expression.ToString() == "nameof")
                {
                    symbol = info.CandidateSymbols[0];
                }

                if (symbol == null)
                {
                    problem ??= Unresolved(node, info, targets);
                    continue;
                }

                if (symbol is IMethodSymbol { MethodKind: MethodKind.Constructor } constructor)
                {
                    symbol = constructor.ContainingType;
                }

                var target = binding.Normalize(symbol);
                if (!targets.Contains(target))
                {
                    continue;
                }

                var kind = classifier.Classify(node.Identifier);
                if (request.Verb == "callers" && kind != "Call")
                {
                    continue;
                }

                hits.Count++;

                if (request.CountOnly)
                {
                    continue;
                }

                var hit = classifier.Create(node.Identifier, kind, tree, request.Verb == "callers");
                hits.Items.Add(hit);
            }
        }

        problem ??= scope.ReadFailure;
        return problem == null ? null : $"Search incomplete. {problem}";
    }

    private SemanticModel Model(SyntaxTree tree)
    {
        if (!_models.TryGetValue(tree, out var model))
        {
            model = compilation.GetSemanticModel(tree);
            _models.Add(tree, model);
        }

        return model;
    }

    private string? Resolve(string selector, bool callers, HashSet<ISymbol> targets)
    {
        var parts = selector.Replace("@", "").Split('(', 2);
        var path = parts[0];
        var index = path.LastIndexOf('.');
        var owner = path[..index];
        var name = path[(index + 1)..];
        var wildcard = name.IndexOfAny(['*', '?']) >= 0;
        var pattern = Regex.Escape(name).Replace(@"\*", ".*").Replace(@"\?", ".");
        var match = new Regex($"^{pattern}$", RegexOptions.NonBacktracking);
        var owners = _types.Where(type => Matches(type, owner)).ToList();
        if (!callers && !wildcard && parts.Length == 1)
        {
            targets.UnionWith(_types.Where(type => Matches(type, path)));
        }

        foreach (var type in owners)
        {
            foreach (var member in type.GetMembers())
            {
                if (member.IsImplicitlyDeclared || !match.IsMatch(member.Name))
                {
                    continue;
                }

                if (member is not IMethodSymbol { MethodKind: MethodKind.Ordinary } &&
                    (callers || member is not (IFieldSymbol or IPropertySymbol { IsIndexer: false })))
                {
                    continue;
                }

                if (parts.Length > 1 && !Signature(member, parts[1][..^1]))
                {
                    continue;
                }

                targets.Add(member);
            }
        }

        if (targets.Count == 0)
        {
            return $"No matching declaration for {selector}.";
        }

        if (targets.Count > 1 && (!wildcard || owners.Count > 1 || targets.GroupBy(target => target.Name).Any(group => group.Count() > 1)))
        {
            var examples = targets.Select(target => $"'{target}'");
            var memberName = targets.First().Name;
            return $"Ambiguous C# member '{owner}.{memberName}'. Try {string.Join(" or ", examples)}.";
        }

        return null;
    }

    private bool Matches(INamedTypeSymbol type, string path)
    {
        var display = type.ToDisplayString();
        return type.Name == path || display == path || display.EndsWith("." + path, StringComparison.Ordinal);
    }

    private bool Signature(ISymbol member, string parameters)
    {
        if (member is not IMethodSymbol method)
        {
            return false;
        }

        var requested = parameters.Replace(" ", "");
        var full = method.Parameters.Select(p => p.Type.ToDisplayString());
        var simple = method.Parameters.Select(p => p.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat));
        return string.Join(",", full).Replace(" ", "") == requested || string.Join(",", simple).Replace(" ", "") == requested;
    }

    private void ExpandContracts(HashSet<ISymbol> targets)
    {
        var names = targets.Select(symbol => symbol.Name).ToHashSet();
        var related = new Dictionary<ISymbol, HashSet<ISymbol>>(SymbolEqualityComparer.Default);
        foreach (var type in _types)
        {
            foreach (var member in type.GetMembers().Where(member => names.Contains(member.Name)))
            {
                var parent = member switch
                {
                    IMethodSymbol method => (ISymbol?)method.OverriddenMethod,
                    IPropertySymbol property => property.OverriddenProperty,
                    _ => null
                };
                Connect(related, member, parent);
            }

            foreach (var contract in type.AllInterfaces)
            {
                foreach (var member in contract.GetMembers().Where(member => names.Contains(member.Name)))
                {
                    var implementation = type.FindImplementationForInterfaceMember(member);
                    Connect(related, member, implementation);
                }
            }
        }

        var queue = new Queue<ISymbol>(targets);
        while (queue.TryDequeue(out var next))
        {
            if (!related.TryGetValue(next, out var neighbors))
            {
                continue;
            }

            foreach (var neighbor in neighbors.Where(targets.Add))
            {
                queue.Enqueue(neighbor);
            }
        }
    }

    private void Connect(Dictionary<ISymbol, HashSet<ISymbol>> graph, ISymbol first, ISymbol? second)
    {
        if (second == null)
        {
            return;
        }

        var left = binding.Normalize(first);
        var right = binding.Normalize(second);
        graph.TryAdd(left, new(SymbolEqualityComparer.Default));
        graph.TryAdd(right, new(SymbolEqualityComparer.Default));
        graph[left].Add(right);
        graph[right].Add(left);
    }

    private string? CheckDeclarations(HashSet<ISymbol> targets)
    {
        foreach (var declaration in targets.SelectMany(symbol => symbol.DeclaringSyntaxReferences))
        {
            var model = Model(declaration.SyntaxTree);
            var diagnostic = model.GetDiagnostics(declaration.Span).FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
            if (diagnostic != null)
            {
                return $"{diagnostic}. For external types use --reference Library.dll.";
            }
        }

        return null;
    }

    private string? CheckVisualBasic(SyntaxTree tree, HashSet<string> names)
    {
        var possible = tree.GetRoot().DescendantTokens().Any(token =>
            names.Contains(token.ValueText.Trim('"'), StringComparer.OrdinalIgnoreCase));
        return possible ? $"Possible VB reference in {tree.FilePath}." : null;
    }

    private string? Unresolved(SimpleNameSyntax node, SymbolInfo info, HashSet<ISymbol> targets)
    {
        if (!info.CandidateSymbols.IsEmpty && !info.CandidateSymbols.Any(symbol => targets.Contains(binding.Normalize(symbol))))
        {
            return null;
        }

        var span = node.GetLocation().GetLineSpan();
        var file = Path.GetFullPath(span.Path);
        return $"Review unresolved '{node.Identifier.ValueText}' at {file}:{span.StartLinePosition.Line + 1}.";
    }
}
