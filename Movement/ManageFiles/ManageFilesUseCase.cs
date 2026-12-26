namespace EditBear.Movement;

public class ManageFilesUseCase(MovementFiles files)
{
    public Result<MovementPlan> Execute(List<string> request)
    {
        var plan = new MovementPlan();

        try
        {
            var error = Plan(request, plan);

            return Result<MovementPlan>.FromValidation(plan, error);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return new Result<MovementPlan>.Failure(exception.Message);
        }
    }

    private string? Plan(List<string> request, MovementPlan plan)
    {
        var move = request[0] == "move-file";
        if (move && request.Count != 3)
        {
            return "Choose one source and one destination.";
        }

        var sources = move ? request[1..2] : request[1..];
        foreach (var source in sources)
        {
            var invalid = files.Validate(source, allowVisualBasic: true);
            if (invalid != null)
            {
                return invalid;
            }

            var failure = files.RemoveAfterWrite(source, plan);
            if (failure != null)
            {
                return failure;
            }
        }

        if (!move)
        {
            var unit = sources.Count == 1 ? "file" : "files";
            plan.Action = $"deleted {sources.Count} {unit}";
            return null;
        }

        var destination = request[2];
        var problem = files.Validate(destination, create: true, allowVisualBasic: true);
        if (problem != null)
        {
            return problem;
        }

        var extension = Path.GetExtension(destination);
        if (!extension.Equals(Path.GetExtension(request[1]), StringComparison.OrdinalIgnoreCase))
        {
            return "Keep the source extension.";
        }

        plan.CopyDestination = destination;
        plan.Action = "moved 1 file";
        return null;
    }
}

