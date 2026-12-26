namespace EditBear.Discovery.Symbols;

public class ParseDefinitionUseCase(List<string> references) : IUseCase<List<string>, LookupRequest>
{
    public Result<LookupRequest> Execute(List<string> args)
    {
        // Read a one-based line and column with an optional project
        if (args.Count is not (4 or 6) || args[0] != "definition" ||
            (args.Count == 6 && args[4] != "--project") ||
            !int.TryParse(args[2], out var line) || line <= 0 ||
            !int.TryParse(args[3], out var column) || column <= 0)
        {
            return new Result<LookupRequest>.Failure("Usage: definition File.cs line column [--project App.csproj]");
        }

        if (args.Count == 6 && references.Count > 0)
        {
            return new Result<LookupRequest>.Failure("--project cannot be used with --reference.");
        }

        // Keep the target file separate from the checkout root
        var request = new LookupRequest
        {
            Verb = args[0],
            Path = args[1],
            Line = line,
            Column = column,
            Project = args.Count == 6 ? args[5] : null
        };

        return new Result<LookupRequest>.Success(request);
    }
}
