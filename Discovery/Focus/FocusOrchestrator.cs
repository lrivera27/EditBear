namespace EditBear.Discovery;

public class FocusOrchestrator(
    ParseFocusArgumentsUseCase parseFocusArguments,
    ParseFocusQueryUseCase parseFocusQuery,
    DiscoverFilesUseCase discoverFiles,
    FocusUseCase focus) : IOrchestrator<List<string>, FocusResult>
{
    public Result<FocusResult> Orchestrate(List<string> arguments)
    {
        // Read the checkout root and the search terms or piped task
        var parsed = parseFocusArguments.Execute(arguments);

        if (parsed is not Result<FocusRequest>.Success { Value: var request })
        {
            return parsed.PropagateFailure<FocusResult>();
        }

        // Build a search query from explicit terms or a task description
        var query = parseFocusQuery.Execute(request);

        // Limit the search to the current checkout
        var files = discoverFiles.Execute(request.FileSearch);

        // Select the most relevant implementation and test excerpts
        return focus.Execute(query, files);
    }
}
