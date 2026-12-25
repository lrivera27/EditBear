namespace EditBear.Discovery.Symbols;

public class SymbolsOrchestrator(
    DiscoverFilesUseCase discoverFiles,
    ReadScopeUseCase read,
    CompileScopeUseCase compile,
    DefinitionUseCase definition,
    SearchUseCase search)
{
    public LookupResult Orchestrate(LookupRequest request, List<string> references)
    {
        var root = request.Verb == "definition" ? "." : request.Path;
        var directory = new DirectoryInfo(root);
        var scanScope = request.RequiresBinding ? SourceScope.Checkout : SourceScope.Workspace;
        var files = discoverFiles.Execute(directory, scanScope, request.ExcludeTests);
        var scope = read.Execute(request, files);
        if (scope.Error != null)
        {
            return new() { Error = scope.Error };
        }

        if (request.RequiresBinding)
        {
            var failure = compile.Execute(scope, references);
            if (failure != null)
            {
                return new() { Error = failure };
            }
        }

        if (request.Verb == "definition")
        {
            return definition.Execute(request, scope);
        }

        return search.Execute(request, scope);
    }
}
