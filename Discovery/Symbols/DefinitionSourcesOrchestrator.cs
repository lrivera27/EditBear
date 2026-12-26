namespace EditBear.Discovery.Symbols;

public class DefinitionSourcesOrchestrator(
    ParseDefinitionUseCase parseDefinition,
    ResolveCallerUseCase resolveCaller,
    ResolveLibraryUseCase resolveLibrary,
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
        {
            // Locate the caller's source files and its direct project reference
            var caller = resolveCaller.Execute(request);

            // Add the referenced library only after the caller is valid
            return resolveLibrary.Execute(caller, request);
        }

        // Search the current checkout when no project was specified
        var files = discoverFiles.Execute(request.FileSearch);

        // Select source files and the checkout's implicit imports
        return prepareLookup.Execute(files, request);
    }
}
