namespace EditBear.Discovery.Symbols;

public class DefinitionSourcesOrchestrator(
    ParseDefinitionUseCase parseDefinition,
    ResolveProjectUseCase resolveProject,
    DiscoverFilesUseCase discoverFiles,
    PrepareLookupUseCase prepareLookup) : IOrchestrator<List<string>, PrepareLookupResult>
{
    public Result<PrepareLookupResult> Orchestrate(List<string> arguments)
    {
        // Parse the source position and optional calling project
        var parsed = parseDefinition.Execute(arguments);

        if (parsed is not Result<LookupRequest>.Success { Value: var request })
            return parsed.PropagateFailure<PrepareLookupResult>();

        if (request.Project != null)
            // Restrict binding to the caller and its direct project reference
            return resolveProject.Execute(request);

        // Search the current checkout when no project was specified
        var files = discoverFiles.Execute(request.FileSearch);

        // Select source files and the checkout's implicit imports
        return prepareLookup.Execute(files, request);
    }
}
