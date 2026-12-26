using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;

namespace EditBear.Discovery.Symbols;

public class FindSymbolTargetsUseCase(SymbolBinding binding)
    : IUseCase<CompileScopeResult, IEnumerable<FindSymbolTargetsResult>>
{
    public Result<IEnumerable<FindSymbolTargetsResult>> Execute(CompileScopeResult scope)
    {
        // Discover the types once for every qualified selector in this compilation
        var types = scope.Compilation
            .GetSymbolsWithName(_ => true, SymbolFilter.Type)
            .OfType<INamedTypeSymbol>()
            .Where(type => !type.IsImplicitlyDeclared)
            .ToList();

        // Resolve one selector at a time so a failed search stops later work
        var targets = FindTargets(scope.Request, types);

        return new Result<IEnumerable<FindSymbolTargetsResult>>.Success(targets);
    }

    private IEnumerable<FindSymbolTargetsResult> FindTargets(LookupRequest request, List<INamedTypeSymbol> types)
    {
        var callers = request.Verb == "callers";

        foreach (var selector in request.Selectors.Distinct(StringComparer.Ordinal))
        {
            yield return selector.Contains('.')
                ? Resolve(selector, callers, types)
                : new FindSymbolTargetsResult { Selector = selector };
        }
    }

    private FindSymbolTargetsResult Resolve(string selector, bool callers, List<INamedTypeSymbol> types)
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

        var ambiguous = IsAmbiguous(targets, wildcard, owners.Count);
        var expand = targets.Count != 0 && !ambiguous;

        return new FindSymbolTargetsResult
        {
            Selector = selector,
            AmbiguousOwner = ambiguous ? owner : null,
            MemberCount = targets.Count,
            Symbols = expand ? ExpandContracts(targets, types) : targets
        };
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
}
