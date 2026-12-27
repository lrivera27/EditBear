namespace EditBear.Discovery.Symbols;

public class DefinitionOrchestrator(
    ReadScopeUseCase readScope,
    CompileScopeUseCase compileScope,
    DefinitionUseCase definition) : IOrchestrator<PrepareLookupResult, DefinitionResult>
{
    public Result<DefinitionResult> Orchestrate(PrepareLookupResult sources)
    {
        // Parse the C# sources into syntax trees
        var scope = readScope.Execute(sources);

        // Compile the caller with its references
        var compiled = compileScope.Execute(scope);

        // Locate the definition at the requested line and column
        return definition.Execute(compiled);
    }
}
