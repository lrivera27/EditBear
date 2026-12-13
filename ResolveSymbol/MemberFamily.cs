using Microsoft.CodeAnalysis;

namespace EditBear.ResolveSymbol;

internal static class MemberFamily
{
    // One implementation can satisfy multiple contracts, including through a derived type
    public static HashSet<ISymbol> Find(ISymbol target, List<INamedTypeSymbol> types)
    {
        var family = new HashSet<ISymbol>(SymbolEqualityComparer.Default) { target };
        if (target is IFieldSymbol or INamedTypeSymbol)
        {
            return family;
        }

        var links = new Dictionary<ISymbol, HashSet<ISymbol>>(SymbolEqualityComparer.Default);
        foreach (var type in types)
        {
            foreach (var member in type.GetMembers(target.Name))
            {
                var overridden = member switch
                {
                    IMethodSymbol method => (ISymbol?)method.OverriddenMethod,
                    IPropertySymbol property => property.OverriddenProperty,
                    _ => null,
                };
                if (overridden != null)
                {
                    Connect(links, member, overridden);
                }
            }

            foreach (var contract in type.AllInterfaces)
            {
                foreach (var member in contract.GetMembers(target.Name))
                {
                    var implementation = type.FindImplementationForInterfaceMember(member);
                    if (implementation != null)
                    {
                        Connect(links, member, implementation);
                    }
                }
            }
        }

        var pending = new Queue<ISymbol>();
        pending.Enqueue(target);
        while (pending.TryDequeue(out var member))
        {
            if (!links.TryGetValue(member, out var related))
            {
                continue;
            }

            foreach (var next in related)
            {
                if (family.Add(next))
                {
                    pending.Enqueue(next);
                }
            }
        }

        return family;
    }

    public static ISymbol Definition(ISymbol symbol)
    {
        if (symbol is IMethodSymbol method)
        {
            method = method.ReducedFrom ?? method;
            return method.OriginalDefinition.PartialDefinitionPart ?? method.OriginalDefinition;
        }

        if (symbol is IPropertySymbol property)
        {
            return property.OriginalDefinition.PartialDefinitionPart ?? property.OriginalDefinition;
        }

        return symbol.OriginalDefinition;
    }

    public static ISymbol? BoundSymbol(SymbolInfo info)
    {
        if (info.CandidateReason == CandidateReason.MemberGroup && info.CandidateSymbols is [var only])
        {
            // nameof can name a method group without selecting an overload
            return only;
        }

        // Attribute names bind to the selected constructor
        if (info.Symbol is IMethodSymbol { MethodKind: MethodKind.Constructor } constructor)
        {
            return constructor.ContainingType;
        }

        return info.CandidateReason == CandidateReason.None ? info.Symbol : null;
    }

    private static void Connect(
        Dictionary<ISymbol, HashSet<ISymbol>> links,
        ISymbol first,
        ISymbol second)
    {
        var left = Definition(first);
        var right = Definition(second);
        Add(left, right);
        Add(right, left);

        void Add(ISymbol from, ISymbol to)
        {
            if (!links.TryGetValue(from, out var adjacent))
            {
                adjacent = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
                links.Add(from, adjacent);
            }

            adjacent.Add(to);
        }
    }
}
