namespace EditBear.Movement;

public class ParseMoveMethodUseCase : IUseCase<MoveMethodArguments, ParseMoveMethodResult>
{
    public Result<ParseMoveMethodResult> Execute(MoveMethodArguments request)
    {
        // Recognize trailing placement or caller options before counting selectors
        var args = request.Arguments;
        var callers = !request.Tests && args is [.., "--update-callers"];
        var placement = args is [_, _, _, .., "--before" or "--after", _];
        var end = args.Count - (placement ? 2 : callers ? 1 : 0);
        var missingOperand = end < 3;
        var multipleMethods = !request.Tests && end > 3;

        if (missingOperand || multipleMethods)
            return new Result<ParseMoveMethodResult>.Failure("Specify source, method selection and destination.");

        // Keep test selectors in request order for ambiguity and conflict checks
        var result = new ParseMoveMethodResult
        {
            Files = new ReadClassesRequest { Source = args[0], Destination = args[end - 1] },
            Selection = new MethodSelection
            {
                Tests = request.Tests,
                Selectors = args[1..(end - 1)],
                Anchor = placement ? args[^1] : null,
                Before = placement && args[^2] == "--before"
            },
            UpdateCallers = callers
        };

        return new Result<ParseMoveMethodResult>.Success(result);
    }
}
