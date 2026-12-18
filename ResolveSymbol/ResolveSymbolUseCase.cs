using EditBear.EditSource;
using EditBear.Refactor;

namespace EditBear.ResolveSymbol;

internal class ResolveSymbolUseCase
{
    public List<SymbolLookup> Execute(
        List<string> selectors,
        RefactorProject project,
        bool expandPatterns = false,
        bool includeNameOf = true)
    {
        var resolver = new SymbolResolver(project);
        var results = new List<SymbolLookup>(selectors.Count);
        var unique = new OrderedDictionary<string, SymbolLookup>(StringComparer.Ordinal);
        foreach (var selector in selectors)
        {
            if (!unique.TryGetValue(selector, out var lookup))
            {
                var request = new MethodSelector(selector);
                lookup = expandPatterns && request.HasPattern ? resolver.SelectMembers(request) : resolver.Select(request);
                unique.Add(selector, lookup);
            }

            results.Add(lookup);
            if (lookup.Error.Length > 0)
            {
                break;
            }
        }

        var targets = unique.Values.SelectMany(item => item.Matches).ToList();
        resolver.CollectReferences(targets, includeNameOf);
        return results;
    }
}
