namespace EditBear.Discovery.Symbols;

public class SearchSymbolsRequest
    : ICombinedRequest<CompileScopeResult, IEnumerable<FindSymbolTargetsResult>, SearchSymbolsRequest>
{
    public required CompileScopeResult Scope { get; set; }
    public required IEnumerable<FindSymbolTargetsResult> Targets { get; set; }

    public static SearchSymbolsRequest From(CompileScopeResult scope, IEnumerable<FindSymbolTargetsResult> targets)
    {
        return new SearchSymbolsRequest { Scope = scope, Targets = targets };
    }
}
