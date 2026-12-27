namespace EditBear.Discovery;

public class FocusOrchestrator(
    ParseFocusArgumentsUseCase parseFocusArguments,
    ParseFocusQueryUseCase parseFocusQuery,
    DiscoverFilesUseCase discoverFiles,
    PrepareFocusFilesUseCase prepareFocusFiles,
    FindFocusCandidatesUseCase findFocusCandidates,
    SelectFocusExcerptsUseCase selectFocusExcerpts) : IOrchestrator<List<string>, FocusResult>
{
    public Result<FocusResult> Orchestrate(List<string> arguments)
    {
        // Read the checkout root and the search terms or piped task
        var parsed = parseFocusArguments.Execute(arguments);

        if (parsed is not Result<FocusRequest>.Success { Value: var request })
            return parsed.PropagateFailure<FocusResult>();

        // Build a search query from explicit terms or a task description
        var query = parseFocusQuery.Execute(request);

        // Limit the search to the current checkout
        var files = discoverFiles.Execute(request.FileSearch);

        // Classify C# and Visual Basic files as implementation or test sources
        var sources = prepareFocusFiles.Execute(files, request);

        // Find the strongest matches in each source file
        var candidates = findFocusCandidates.Execute(query, sources);

        // Select the strongest non-overlapping excerpts within each budget
        return selectFocusExcerpts.Execute(candidates);
    }
}
