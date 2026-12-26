using System.Text;

namespace EditBear.Discovery.Symbols;

public class SearchNamesUseCase(NameSearch names)
    : IUseCase<ReadScopeResult, LookupResult>
{
    public Result<LookupResult> Execute(ReadScopeResult scope)
    {
        if (scope.Request.Selectors.Count == 0)
        {
            return new Result<LookupResult>.Failure("Expected at least one name.");
        }

        // Stop at the first incomplete name and omit its total
        if (scope.ReadFailure != null)
        {
            return ReportIncompleteSearch(scope, scope.ReadFailure);
        }

        // Search each distinct name once and keep the requested output order
        var text = BuildReport(scope);
        var result = new LookupResult { Text = text };

        return new Result<LookupResult>.Success(result);
    }

    private Result<LookupResult> ReportIncompleteSearch(ReadScopeResult scope, string failure)
    {
        var request = scope.Request;
        var text = request.CountOnly ? string.Empty : names.Search(scope, request.Selectors[0]);
        var partial = new LookupResult { Text = text };

        return new Result<LookupResult>.Failure($"Search incomplete. {failure}", partial);
    }

    private string BuildReport(ReadScopeResult scope)
    {
        var output = new StringBuilder();
        var reports = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var selector in scope.Request.Selectors)
        {
            if (!reports.TryGetValue(selector, out var report))
            {
                report = names.Search(scope, selector);
                reports.Add(selector, report);
            }

            output.Append(report);
        }

        return output.ToString();
    }
}
