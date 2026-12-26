using System.Text;
using Microsoft.CodeAnalysis;

namespace EditBear.Discovery.Symbols;

public class SearchNamesUseCase(
    LookupSourceFiles sourceFiles,
    NameClassifier classifier,
    LookupFormatter formatter) : IUseCase<PrepareLookupResult, LookupResult>
{
    public Result<LookupResult> Execute(PrepareLookupResult files)
    {
        var request = files.Request;

        if (request.Selectors.Count == 0)
        {
            return new Result<LookupResult>.Failure("Expected at least one name.");
        }

        // Match all requested names before releasing each syntax tree
        var names = new NameBatch(request, classifier);
        var readAny = false;

        foreach (var parsed in sourceFiles.Read(files.Paths, onlyCSharp: false))
        {
            if (parsed is Result<SyntaxTree>.Failure failure)
            {
                return ReportIncompleteSearch(request, names, failure.Error, readAny);
            }

            if (parsed is Result<SyntaxTree>.Success success)
            {
                names.Scan(success.Value);
                readAny = true;
            }
        }

        // Report the matches in request order, including repeated names
        var text = BuildReport(request, names);
        var result = new LookupResult { Text = text };

        return new Result<LookupResult>.Success(result);
    }

    private Result<LookupResult> ReportIncompleteSearch(
        LookupRequest request,
        NameBatch names,
        string failure,
        bool readAny)
    {
        var error = $"Search incomplete. {failure}";

        if (!readAny)
        {
            return new Result<LookupResult>.Failure(error);
        }

        var report = names.Report(request.Selectors[0], formatter, failure);
        var partial = new LookupResult { Text = report.Text };

        return new Result<LookupResult>.Failure(error, partial);
    }

    private string BuildReport(LookupRequest request, NameBatch names)
    {
        var output = new StringBuilder();
        var reports = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var selector in request.Selectors)
        {
            if (!reports.TryGetValue(selector, out var report))
            {
                var matches = names.Report(selector, formatter, null);
                report = matches.Text;
                reports.Add(selector, report);
            }

            output.Append(report);
        }

        return output.ToString();
    }
}
