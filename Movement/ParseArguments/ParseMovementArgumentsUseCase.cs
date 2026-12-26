namespace EditBear.Movement;

public class ParseMovementArgumentsUseCase : IUseCase<List<string>, MovementRequest>
{
    public Result<MovementRequest> Execute(List<string> arguments)
    {
        // Require an explicit mode and at least one operand
        if (arguments is not [_, _, .., "--apply" or "--preview"])
            return new Result<MovementRequest>.Failure("End with --preview or --apply.");

        // Select the workflow and leave its operands in command-line order
        var verb = arguments[0];

        if (verb is not ("move-method" or "move-tests" or "move-type" or "move-file" or "delete-files"))
            return new Result<MovementRequest>.Failure("Unknown movement command.");

        var request = new MovementRequest
        {
            Verb = verb,
            Arguments = arguments[1..^1],
            Preview = arguments[^1] == "--preview"
        };

        return new Result<MovementRequest>.Success(request);
    }
}
