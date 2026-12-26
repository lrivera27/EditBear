namespace EditBear.Discovery;

public class ParseProjectMapUseCase : IUseCase<List<string>, DiscoverFilesRequest>
{
    private const string Usage = "Usage: map [directory]";

    public Result<DiscoverFilesRequest> Execute(List<string> arguments)
    {
        if (arguments is not (["map"] or ["map", _]))
        {
            return new Result<DiscoverFilesRequest>.Failure(Usage);
        }

        // Use the current workspace when the directory is omitted
        var path = arguments.Count == 2 ? arguments[1] : ".";

        if (!Directory.Exists(path))
        {
            return new Result<DiscoverFilesRequest>.Failure(Usage);
        }

        var request = new DiscoverFilesRequest { Path = path, Scope = SourceScope.Workspace };

        return new Result<DiscoverFilesRequest>.Success(request);
    }
}
