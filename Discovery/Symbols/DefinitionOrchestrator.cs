namespace EditBear.Discovery.Symbols;

public class DefinitionOrchestrator(
    DiscoverFilesUseCase discoverFiles,
    PrepareLookupUseCase prepareLookup,
    ReadScopeUseCase readScope,
    CompileScopeUseCase compileScope,
    DefinitionUseCase definition) : IOrchestrator<LookupRequest, LookupResult>
{
    public Result<LookupResult> Orchestrate(LookupRequest request)
    {
        // Prepare a lazy search of the current checkout
        var files = discoverFiles.Execute(request.FileSearch);

        // An explicit project selects its own sources without walking the checkout
        var sources = prepareLookup.Execute(files, request);

        // Parse the C# sources into syntax trees
        var scope = readScope.Execute(sources);

        // Compile the caller with its references
        var compiled = compileScope.Execute(scope);

        // Locate the definition at the requested line and column
        return definition.Execute(compiled);
    }
}
