namespace EditBear.Discovery;

public class FocusOrchestrator(
    ParseFocusQueryUseCase parseFocusQuery,
    DiscoverFilesUseCase discoverFiles,
    FocusUseCase focus)
{
    public FocusResult? Orchestrate(FocusRequest request)
    {
        // Build a search query from explicit terms or a task description
        var query = parseFocusQuery.Execute(request.Terms, request.Description);

        if (query == null)
        {
            return null;
        }

        // Limit the search to the current checkout
        var files = discoverFiles.Execute(request.Directory, SourceScope.Checkout);

        // Select the most relevant implementation and test excerpts
        return focus.Execute(request.Directory, query, files);
    }
}
