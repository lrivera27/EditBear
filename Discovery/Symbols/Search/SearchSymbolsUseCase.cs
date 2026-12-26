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
        // Resolve qualified selectors against the same compilation
        var bound = new BoundLookup(scope.Compilation, binding);
        var output = new StringBuilder();
        var reports = new Dictionary<string, SelectorReport>();

        // Search each selector once and preserve the requested order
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
                var partialOutput = output.ToString();

                return new Result<LookupResult>.Failure(report.Error, partialOutput);
            }
        }

        var result = new LookupResult { Text = output.ToString() };

        return new Result<LookupResult>.Success(result);
    }

    private SelectorReport Search(string selector, CompileScopeResult scope, BoundLookup bound)
    {
        if (!selector.Contains('.'))
        {
            return SearchName(scope, selector);
        }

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
