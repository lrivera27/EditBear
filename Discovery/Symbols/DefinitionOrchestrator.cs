namespace EditBear.Discovery.Symbols;

public class DefinitionOrchestrator(
    DiscoverLookupFilesUseCase discoverFiles,
    ReadScopeUseCase readScope,
    CompileScopeUseCase compileScope,
    DefinitionUseCase definition) : IOrchestrator<LookupRequest, LookupResult>
{
    public Result<LookupResult> Orchestrate(LookupRequest request)
    {
        // Select the source files needed to resolve the identifier
        return discoverFiles.Execute(request)
            // Parse the C# sources into syntax trees
            .Bind(readScope)
            // Compile the caller with its references
            .Bind(compileScope)
            // Locate the definition of the symbol at the requested line and column
            .Bind(definition);
    }
}
