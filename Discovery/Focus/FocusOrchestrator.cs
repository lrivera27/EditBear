namespace EditBear.Discovery;

public class FocusOrchestrator(
    ParseFocusQueryUseCase parseFocusQuery,
    DiscoverFilesUseCase<ParseFocusQueryResult> discoverFiles,
    FocusUseCase focus) : IOrchestrator<FocusRequest, FocusResult>
{
    public Result<FocusResult> Orchestrate(FocusRequest request)
    {
        // Build a search query from explicit terms or a task description
        var query = parseFocusQuery.Execute(request);

        // Limit the search to the current checkout
        var files = discoverFiles.Execute(query);

        // Select the most relevant implementation and test excerpts
        return focus.Execute(files);
    }
}
