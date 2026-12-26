using System.Text;

namespace EditBear.Discovery.Symbols;

public class SearchSymbolsUseCase(
    SymbolBinding binding,
    NameClassifier classifier,
    LookupFormatter formatter,
    NameSearch names) : IUseCase<CompileScopeResult, LookupResult>
{
    public Result<LookupResult> Execute(CompileScopeResult scope)
    {
        // Search each selector once and preserve the requested order
        var report = SearchSelectors(scope);

        if (report.Error != null)
        {
            return new Result<LookupResult>.Failure(report.Error, report.Text);
        }

        var result = new LookupResult { Text = report.Text };

        return new Result<LookupResult>.Success(result);
    }

    private SelectorReport SearchSelectors(CompileScopeResult scope)
    {
        // Resolve qualified selectors against the same compilation
        var bound = new BoundLookup(scope.Compilation, binding);
        var output = new StringBuilder();
        var reports = new Dictionary<string, SelectorReport>();

        foreach (var selector in scope.Request.Selectors)
        {
            if (!reports.TryGetValue(selector, out var report))
            {
                report = Search(selector, scope, bound);
                reports.Add(selector, report);
            }

            output.Append(report.Text);

            if (report.Error != null)
            {
                return new SelectorReport { Text = output.ToString(), Error = report.Error };
            }
        }

        return new SelectorReport { Text = output.ToString() };
    }

    private SelectorReport Search(string selector, CompileScopeResult scope, BoundLookup bound)
    {
        return selector.Contains('.')
            ? SearchQualifiedSymbol(scope, selector, bound)
            : SearchName(scope, selector);
    }

    private SelectorReport SearchQualifiedSymbol(CompileScopeResult scope, string selector, BoundLookup bound)
    {
        var request = scope.Request;
        var hits = new List<NameHit>();
        var error = bound.Search(request, selector, scope, classifier, hits);
        var output = new StringBuilder();

        if (!request.CountOnly)
        {
            formatter.WriteHits(output, hits, request.Verb == "callers");
        }

        if (error == null || !error.StartsWith("Ambiguous", StringComparison.Ordinal))
        {
            formatter.WriteTotal(output, selector, hits.Count, bound.MemberCount);
        }

        return new SelectorReport { Text = output.ToString(), Error = error };
    }

    private SelectorReport SearchName(CompileScopeResult scope, string selector)
    {
        var text = names.Search(scope, selector);
        var error = scope.ReadFailure == null ? null : $"Search incomplete. {scope.ReadFailure}";

        return new SelectorReport { Text = text, Error = error };
    }
}
