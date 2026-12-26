using System.Text;

namespace EditBear.Discovery.Symbols;

public class SearchUseCase(
    SymbolBinding binding,
    NameClassifier classifier,
    LookupFormatter formatter) : IUseCase<CompileScopeResult, LookupResult>
{
    public Result<LookupResult> Execute(CompileScopeResult scope)
    {
        var output = new StringBuilder();
        var bound = new BoundLookup(scope.Compilation, binding);
        var reports = new Dictionary<string, SelectorReport>();
        var names = new NameBatch(scope.Request, classifier);

        if (scope.Request.Selectors.Any(name => !name.Contains('.')))
        {
            foreach (var tree in scope.Sources)
            {
                names.Scan(tree);
            }
        }

        foreach (var selector in scope.Request.Selectors)
        {
            if (!reports.TryGetValue(selector, out var report))
            {
                report = selector.Contains('.')
                    ? Search(selector, scope, bound)
                    : names.Report(selector, formatter, scope.ReadFailure);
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

    private SelectorReport Search(
        string selector,
        LookupScope scope,
        BoundLookup bound)
    {
        var request = scope.Request;
        var hits = new LookupHits();
        var error = bound.Search(request, selector, scope, classifier, hits);

        var output = new StringBuilder();

        if (!request.CountOnly)
        {
            formatter.WriteHits(output, hits.Items, request.Verb == "callers");
        }

        var showTotal = error == null || !error.StartsWith("Ambiguous", StringComparison.Ordinal);

        if (showTotal)
        {
            formatter.WriteTotal(output, selector, hits.Count, bound.MemberCount);
        }

        return new SelectorReport { Text = output.ToString(), Error = error };
    }
}
