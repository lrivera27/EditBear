namespace EditBear.Discovery;

public class FocusOrchestrator(
    ParseFocusArgumentsUseCase parseFocusArguments,
    ParseFocusQueryUseCase parseFocusQuery,
    DiscoverFilesUseCase discoverFiles,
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

        // Find matching implementation and test excerpts in the checkout
        var candidates = findFocusCandidates.Execute(query, files);

        // Select the strongest non-overlapping excerpts within each budget
        return selectFocusExcerpts.Execute(candidates);
    }
}
