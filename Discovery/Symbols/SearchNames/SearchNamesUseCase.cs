using Microsoft.CodeAnalysis;

namespace EditBear.Discovery.Symbols;

public class SearchNamesUseCase(LookupSourceFiles sourceFiles, NameClassifier classifier)
    : IUseCase<PrepareLookupResult, LookupResult>
{
    public Result<LookupResult> Execute(PrepareLookupResult files)
    {
        var request = files.Request;

        if (request.Selectors.Count == 0)
            return new Result<LookupResult>.Failure("Expected at least one name.");

        // Match all requested names before releasing each syntax tree
        var names = new NameBatch(request, classifier);
        var readAny = false;

        foreach (var parsed in sourceFiles.Read(files.Paths, onlyCSharp: false))
        {
            if (parsed is Result<SyntaxTree>.Failure failure)
                return IncompleteSearch(request, names, failure.Error, readAny);

            if (parsed is Result<SyntaxTree>.Success success)
            {
                names.Scan(success.Value);
                readAny = true;
            }
        }

        // Preserve request order, including repeated names
        var matches = request.Selectors
            .Select(names.MatchesFor)
            .ToList();
        var result = new LookupResult { Matches = matches, Callers = request.Verb == "callers" };

        return new Result<LookupResult>.Success(result);
    }

    private Result<LookupResult> IncompleteSearch(
        LookupRequest request,
        NameBatch names,
        string failure,
        bool readAny)
    {
        var error = $"Search incomplete. {failure}";

        if (!readAny)
            return new Result<LookupResult>.Failure(error);

        var first = names.PartialMatchesFor(request.Selectors[0]);
        var partial = new LookupResult { Matches = [first], Callers = request.Verb == "callers" };

        return new Result<LookupResult>.Failure(error, partial);
    }
}
