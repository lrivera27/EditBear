namespace EditBear.Refactoring;

public class ParsePropagationUseCase : IUseCase<List<string>, ParsePropagationResult>
{
    public Result<ParsePropagationResult> Execute(List<string> arguments)
    {
        // Locate the mapping mode after the two classes and at least one property
        var map = arguments.FindIndex(argument => argument is "--map" or "--map-all");

        if (map < 4)
            return new Result<ParsePropagationResult>.Failure(ParsePropagationResult.InvalidArguments);

        // Only the --properties form accepts class names and automatic discovery
        var discover = arguments[map] == "--map-all";
        var multiple = arguments[3] == "--properties";
        var invalidSingle = !multiple && (map != 4 || discover);
        var missingProperties = multiple && map < 5;

        if (invalidSingle || missingProperties)
            return new Result<ParsePropagationResult>.Failure(ParsePropagationResult.InvalidArguments);

        // Preserve argument order for validation against the current project
        var set = arguments.IndexOf("--set", map);
        var end = set < 0 ? arguments.Count : set;
        var result = new ParsePropagationResult
        {
            Discover = discover,
            Multiple = multiple,
            Models = multiple ? arguments[1..3] : arguments[2..4],
            Declarations = multiple ? arguments[4..map] : arguments[1..2],
            Files = arguments[(map + 1)..end],
            Overrides = arguments[end..]
        };

        return new Result<ParsePropagationResult>.Success(result);
    }
}
