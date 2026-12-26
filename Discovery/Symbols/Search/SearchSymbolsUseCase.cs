using System.Text;

namespace EditBear.Discovery.Symbols;

public class SearchSymbolsUseCase(
    SymbolBinding binding,
    NameClassifier classifier,
    LookupFormatter formatter) : IUseCase<CompileScopeResult, LookupResult>
{
    public Result<LookupResult> Execute(CompileScopeResult scope)
    {
        // Match the bare names in a mixed batch in a single pass
        var names = ScanNames(scope);

        // Search each selector once and preserve the requested order
        var report = SearchSelectors(scope, names);
        var result = new LookupResult { Text = report.Text };

        if (report.Error != null)
        {
            return new Result<LookupResult>.Failure(report.Error, result);
        }

        return new Result<LookupResult>.Success(result);
    }

    private NameBatch ScanNames(CompileScopeResult scope)
    {
        var names = new NameBatch(scope.Request, classifier);

        if (scope.Request.Selectors.All(selector => selector.Contains('.')))
        {
            return names;
        }

        foreach (var tree in scope.Sources)
        {
            names.Scan(tree);
        }

        return names;
    }

    private SelectorReport SearchSelectors(CompileScopeResult scope, NameBatch names)
    {
        // Resolve qualified selectors against the same compilation
        var bound = new BoundLookup(scope.Compilation, binding);
        var output = new StringBuilder();
        var reports = new Dictionary<string, SelectorReport>();

        foreach (var selector in scope.Request.Selectors)
        {
            if (!reports.TryGetValue(selector, out var report))
            {
                report = selector.Contains('.')
                    ? SearchQualifiedSymbol(scope, selector, bound)
                    : names.Report(selector, formatter, scope.ReadFailure);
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

    private SelectorReport SearchQualifiedSymbol(CompileScopeResult scope, string selector, BoundLookup bound)
    {
        var request = scope.Request;
        var hits = new LookupHits();
        var error = bound.Search(request, selector, scope, classifier, hits);
        var output = new StringBuilder();

        if (!request.CountOnly)
        {
            formatter.WriteHits(output, hits.Items, request.Verb == "callers");
        }

        if (error == null || !error.StartsWith("Ambiguous", StringComparison.Ordinal))
        {
            formatter.WriteTotal(output, selector, hits.Count, bound.MemberCount);
        }

        return new SelectorReport { Text = output.ToString(), Error = error };
    }
}
