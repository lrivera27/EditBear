namespace EditBear.Discovery;

public class ParseProjectMapArgumentsUseCase : IUseCase<List<string>, DiscoverFilesRequest>
{
    private const string Usage = "Usage: map [directory]";

    public Result<DiscoverFilesRequest> Execute(List<string> arguments)
    {
        // Default to the current directory when no workspace is specified
        var path = arguments switch
        {
            ["map"] => ".",
            ["map", var directory] => directory,
            _ => null
        };

        if (!Directory.Exists(path))
        {
            return new Result<DiscoverFilesRequest>.Failure(Usage);
        }

        // Allow a workspace outside a checkout to include sibling repositories
        var request = new DiscoverFilesRequest { Path = path, Scope = SourceScope.Workspace };

        return new Result<DiscoverFilesRequest>.Success(request);
    }
}
