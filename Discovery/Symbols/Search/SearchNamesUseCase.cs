using System.Text;

namespace EditBear.Discovery.Symbols;

public class SearchNamesUseCase(NameSearch names)
    : IUseCase<ReadScopeResult, LookupResult>
{
    public Result<LookupResult> Execute(ReadScopeResult scope)
    {
        var request = scope.Request;

        if (request.Selectors.Count == 0)
        {
            return new Result<LookupResult>.Failure("Expected at least one name.");
        }

        // Stop at the first incomplete name and omit its total
        if (scope.ReadFailure != null)
        {
            var partial = request.CountOnly ? string.Empty : names.Search(scope, request.Selectors[0]);

            return new Result<LookupResult>.Failure($"Search incomplete. {scope.ReadFailure}", partial);
        }

        // Search each distinct name once and keep the requested output order
        var text = BuildReport(scope);
        var result = new LookupResult { Text = text };

        return new Result<LookupResult>.Success(result);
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
