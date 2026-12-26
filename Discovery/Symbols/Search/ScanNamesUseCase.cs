using System.Text;
using Microsoft.CodeAnalysis;

namespace EditBear.Discovery.Symbols;

public class ScanNamesUseCase(
    LookupSourceFiles sourceFiles,
    NameClassifier classifier,
    LookupFormatter formatter) : IUseCase<DiscoverLookupFilesResult, LookupResult>
{
    public Result<LookupResult> Execute(DiscoverLookupFilesResult files)
    {
        var names = new NameBatch(files.Request, classifier);

        // Keep matches, never the entire source tree collection
        foreach (var parsed in sourceFiles.Read(files.Paths, false))
        {
            if (parsed is not Result<SyntaxTree>.Success { Value: var tree })
            {
                var error = ((Result<SyntaxTree>.Failure)parsed).Error;
                var partial = names.Report(files.Request.Selectors[0], formatter, error);

                return new Result<LookupResult>.Failure($"Search incomplete. {error}", partial.Text);
            }

            names.Scan(tree);
        }

        var output = new StringBuilder();

        foreach (var selector in files.Request.Selectors)
        {
            var report = names.Report(selector, formatter, null);
            output.Append(report.Text);
        }

        return new Result<LookupResult>.Success(new LookupResult { Text = output.ToString() });
    }
}
