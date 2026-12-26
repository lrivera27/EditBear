namespace EditBear.Generation;

public class ParseImplementPropertiesUseCase : IUseCase<List<string>, ParseImplementPropertiesResult>
{
    public Result<ParseImplementPropertiesResult> Execute(List<string> arguments)
    {
        // Only a trailing constructor option is excluded from the destinations
        var constructor = arguments.LastOrDefault() == "--constructor";
        var end = constructor ? arguments.Count - 1 : arguments.Count;

        if (end < 2 || !arguments[0].EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
        {
            return new Result<ParseImplementPropertiesResult>.Failure(
                "Usage: implement Interface.cs Output.cs [Output.vb] [--constructor] --preview|--apply|--verify");
        }

        // Preserve output order for validation and generation
        var result = new ParseImplementPropertiesResult
        {
            Contract = new ReadPropertyContractRequest { Path = arguments[0] },
            Outputs = arguments[1..end],
            Constructor = constructor
        };

        return new Result<ParseImplementPropertiesResult>.Success(result);
    }
}
