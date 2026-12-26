namespace EditBear.Discovery.Symbols;

public class ParseDefinitionUseCase(List<string> references) : IUseCase<List<string>, LookupRequest>
{
    private const int RequiredArgumentCount = 4;
    private const int WithProjectArgumentCount = 6;

    public Result<LookupRequest> Execute(List<string> args)
    {
        // Read a one-based line and column with an optional project
        var request = ParseRequest(args);

        if (request == null)
        {
            return new Result<LookupRequest>.Failure("Usage: definition File.cs line column [--project App.csproj]");
        }

        // Reject conflicting sources of assembly references
        if (request.Project != null && references.Count > 0)
        {
            return new Result<LookupRequest>.Failure("--project cannot be used with --reference.");
        }

        return new Result<LookupRequest>.Success(request);
    }

    private LookupRequest? ParseRequest(List<string> args)
    {
        if (args.Count is not (RequiredArgumentCount or WithProjectArgumentCount) || args[0] != "definition")
        {
            return null;
        }

        var hasProject = args.Count == WithProjectArgumentCount;

        if (hasProject && args[4] != "--project")
        {
            return null;
        }

        if (!int.TryParse(args[2], out var line) || line <= 0 ||
            !int.TryParse(args[3], out var column) || column <= 0)
        {
            return null;
        }

        // Keep the target file separate from the checkout root
        return new LookupRequest
        {
            Verb = args[0],
            Path = args[1],
            Line = line,
            Column = column,
            Project = hasProject ? args[5] : null
        };
    }
}
