namespace EditBear.Discovery;

public class FocusOrchestrator(
    ParseFocusQueryUseCase parseFocusQuery,
    DiscoverFilesUseCase discoverFiles,
    FocusUseCase focus)
{
    public FocusResult? Orchestrate(FocusRequest request)
    {
        var query = parseFocusQuery.Execute(request.Terms, request.Description);
        if (query == null)
        {
            return null;
        }

        var files = discoverFiles.Execute(request.Directory, SourceScope.Checkout);
        return focus.Execute(request.Directory, query, files);
    }
}
